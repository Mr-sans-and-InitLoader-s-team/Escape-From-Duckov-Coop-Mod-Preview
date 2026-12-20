using System;
using System.Linq;
using Duckov.Scenes;
using Duckov.Utilities;
using Saves;

namespace EscapeFromDuckovCoopMod;

/// <summary>
/// Hideout visits for independent co-op: the visited player sends a read-only snapshot
/// of their home data (buildings, showcases, consoles, shops), the visitor applies it
/// as a temporary save overlay and restores their own home on exit. Progression and
/// inventory are never part of the snapshot, so a visit cannot change anyone's save.
/// </summary>
public static class HomeVisit
{
    private const byte KindRequest = 0;
    private const byte KindSnapshot = 1;
    private const byte KindDenied = 2;

    private static readonly string[] ExactKeys = { "BuildingData", "GamingConsoleData", "BitcoinMiner_Data" };
    private static readonly string[] PrefixKeys = { "Item/Showcase_", "StockShop_", "ConstructionSite_" };

    private static string _visitingPid;
    private static string _visitingName;
    private static string _pendingRequestPid;
    private static float _pendingRequestDeadline;
    private static float _nextRequestTime;

    public static bool Active => !string.IsNullOrEmpty(_visitingPid);
    public static string VisitingName => _visitingName ?? string.Empty;

    public static void Tick()
    {
        if (Active)
        {
            var service = NetService.Instance;
            if (service == null || !service.networkStarted || !IsPlayerKnown(service, _visitingPid))
                EndVisit();
            return;
        }

        if (_pendingRequestPid == null) return;
        if (Time.unscaledTime <= _pendingRequestDeadline) return;
        _pendingRequestPid = null;
        MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.noResponse"));
    }

    public static void RequestVisit(string targetPid, string targetName)
    {
        var service = NetService.Instance;
        if (service == null || !service.networkStarted)
        {
            MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.unavailable"));
            return;
        }
        if (Active || SharedHomeSave.OverlayActive)
        {
            MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.alreadyVisiting"));
            return;
        }
        if (!InBaseScene)
        {
            MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.needBunker"));
            return;
        }
        if (string.IsNullOrEmpty(targetPid) || Time.unscaledTime < _nextRequestTime) return;
        _nextRequestTime = Time.unscaledTime + 2f;

        var localPid = service.GetPlayerId(null);
        if (string.Equals(targetPid, localPid, StringComparison.OrdinalIgnoreCase)) return;

        var message = new HomeVisitRpc
        {
            Kind = KindRequest,
            SourcePid = localPid,
            SourceName = OwnName(service),
            TargetPid = targetPid
        };
        _pendingRequestPid = targetPid;
        _pendingRequestDeadline = Time.unscaledTime + 12f;

        if (service.IsServer)
        {
            if (service.TryGetPeerByPlayerId(targetPid, out var peer))
                CoopTool.SendRpcTo(peer, in message);
            else
            {
                _pendingRequestPid = null;
                MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.noResponse"));
            }
        }
        else CoopTool.SendRpc(in message);

        MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.requestSent", string.IsNullOrEmpty(targetName) ? targetPid : targetName));
    }

    public static void EndVisit()
    {
        if (!Active) return;
        _visitingPid = null;
        _visitingName = null;
        try
        {
            SharedHomeSave.Restore();
        }
        catch (Exception e)
        {
            Debug.LogError("[HomeVisit] Restore failed: " + e);
        }
        SharedHomeSave.SkipSafeInventoryClear = false;
        MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.visitEnded"));
    }

    public static void Handle(RpcContext context, HomeVisitRpc message)
    {
        var service = context.Service;
        if (service == null || !service.networkStarted) return;

        var localPid = service.GetPlayerId(null);
        var targetPid = message.TargetPid ?? string.Empty;
        var forMe = string.Equals(targetPid, localPid, StringComparison.OrdinalIgnoreCase);

        if (context.IsServer && !forMe)
        {
            if (service.TryGetPeerByPlayerId(targetPid, out var peer))
            {
                var relayed = message;
                if (message.Kind == KindRequest && string.IsNullOrEmpty(relayed.SourcePid))
                    relayed.SourcePid = service.GetPlayerId(context.Sender);
                if (string.IsNullOrEmpty(relayed.SourceName))
                    relayed.SourceName = service.ResolvePeerDisplayName(context.Sender, relayed.SourcePid);
                CoopTool.SendRpcTo(peer, in relayed);
            }
            return;
        }

        if (!forMe) return;

        switch (message.Kind)
        {
            case KindRequest:
                ReceiveRequest(service, message.SourcePid, message.SourceName, localPid);
                break;
            case KindSnapshot:
                if (string.Equals(_pendingRequestPid, message.SourcePid, StringComparison.OrdinalIgnoreCase))
                    _pendingRequestPid = null;
                ApplyVisit(message.Data, message.SourcePid, message.SourceName);
                break;
            case KindDenied:
                if (string.Equals(_pendingRequestPid, message.SourcePid, StringComparison.OrdinalIgnoreCase))
                    _pendingRequestPid = null;
                MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.denied", string.IsNullOrEmpty(message.SourceName) ? message.SourcePid : message.SourceName));
                break;
        }
    }

    private static void ReceiveRequest(NetService service, string sourcePid, string sourceName, string localPid)
    {
        if (string.IsNullOrEmpty(sourcePid) || string.Equals(sourcePid, localPid, StringComparison.OrdinalIgnoreCase)) return;
        if (string.IsNullOrEmpty(sourceName)) sourceName = sourcePid;

        if (Active || !CoopAISettings.ActiveGeneral.AllowHomeVisits)
        {
            SendKind(service, localPid, sourcePid, KindDenied, null);
            return;
        }

        var snapshot = CaptureSnapshot();
        MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.guestArrived", sourceName));
        SendKind(service, localPid, sourcePid, KindSnapshot, snapshot);
    }

    private static void SendKind(NetService service, string localPid, string targetPid, byte kind, byte[] data)
    {
        var message = new HomeVisitRpc
        {
            Kind = kind,
            SourcePid = localPid,
            SourceName = OwnName(service),
            TargetPid = targetPid,
            Data = data
        };
        if (service.IsServer)
        {
            if (service.TryGetPeerByPlayerId(targetPid, out var peer))
                CoopTool.SendRpcTo(peer, in message);
        }
        else CoopTool.SendRpc(in message);
    }

    private static void ApplyVisit(byte[] data, string sourcePid, string sourceName)
    {
        if (string.IsNullOrEmpty(sourcePid)) return;
        if (string.IsNullOrEmpty(sourceName)) sourceName = sourcePid;

        if (SharedHomeSave.OverlayActive)
        {
            MModUI.ShowTip(CoopLocalization.Get(Active ? "ui.homeVisit.alreadyVisiting" : "ui.homeVisit.unavailable"));
            return;
        }
        if (!InBaseScene)
        {
            MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.needBunker"));
            return;
        }
        if (data == null || data.Length == 0)
        {
            MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.empty", sourceName));
            return;
        }

        try
        {
            SharedHomeSave.ClearApplyCache();
            SharedHomeSave.SkipSafeInventoryClear = true;
            SharedHome.Apply(() => SharedHomeSave.Apply(data));
        }
        catch (Exception e)
        {
            Debug.LogError("[HomeVisit] Apply failed: " + e);
            try
            {
                SharedHomeSave.Restore();
            }
            catch (Exception restoreError)
            {
                Debug.LogError("[HomeVisit] Restore after failed apply failed: " + restoreError);
            }
            SharedHomeSave.SkipSafeInventoryClear = false;
            MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.failed"));
            return;
        }

        _visitingPid = sourcePid;
        _visitingName = sourceName;
        MModUI.ShowTip(CoopLocalization.Get("ui.homeVisit.visiting", sourceName), 6f);
    }

    private static bool InBaseScene => MultiSceneCore.Instance != null &&
        string.Equals(MultiSceneCore.MainSceneID, SceneInfoCollection.BaseSceneID, StringComparison.OrdinalIgnoreCase);

    private static bool IsPlayerKnown(NetService service, string pid)
    {
        if (string.IsNullOrEmpty(pid)) return false;
        if (service.IsServer) return service.playerStatuses == null ||
            service.playerStatuses.Any(kvp =>
                string.Equals(kvp.Value?.EndPoint, pid, StringComparison.OrdinalIgnoreCase));
        return service.clientPlayerStatuses.ContainsKey(pid);
    }

    private static string OwnName(NetService service) =>
        service.ResolvePeerDisplayName(null, service.localPlayerStatus?.PlayerName ?? service.ResolveLocalPlayerName());

    private static byte[] CaptureSnapshot()
    {
        try
        {
            SavesSystem.CollectSaveData();
            if (!ES3File.cachedFiles.TryGetValue(SavesSystem.CurrentFilePath, out var source)) return null;

            var selected = new ES3File(false);
            foreach (var key in source.GetKeys())
            {
                if (!IsHomeKey(key)) continue;
                selected.Save(key, source.Load(key));
            }
            return selected.GetKeys().Length == 0 ? null : selected.LoadRawBytes();
        }
        catch (Exception e)
        {
            Debug.LogError("[HomeVisit] Capture failed: " + e);
            return null;
        }
    }

    private static bool IsHomeKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        foreach (var exact in ExactKeys)
            if (key == exact) return true;
        foreach (var prefix in PrefixKeys)
            if (key.StartsWith(prefix)) return true;
        return false;
    }
}
