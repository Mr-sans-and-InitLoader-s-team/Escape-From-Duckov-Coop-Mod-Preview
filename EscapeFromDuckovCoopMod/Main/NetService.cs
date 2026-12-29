// Escape-From-Duckov-Coop-Mod-Preview
// Copyright (C) 2025  Mr.sans and InitLoader's team
//
// This program is not a free software.
// It's distributed under a license based on AGPL-3.0,
// with strict additional restrictions:
//  YOU MUST NOT use this software for commercial purposes.
//  YOU MUST NOT use this software to run a headless game server.
//  YOU MUST include a conspicuous notice of attribution to
//  Mr-sans-and-InitLoader-s-team/Escape-From-Duckov-Coop-Mod-Preview as the original author.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using LiteNetLib;
using Steamworks;
using UnityEngine;

namespace EscapeFromDuckovCoopMod;

public enum NetworkTransportMode
{
    Direct,
    SteamP2P
}

public class NetService : MonoBehaviour, ICoopNetworkListener, IModNetworkService
{
    public static NetService Instance;
    public int port = 9050;
    public List<string> hostList = new();
    public bool isConnecting;
    public string status = "";
    public string manualIP = "127.0.0.1";
    public string manualPort = "9050";
    public bool networkStarted;
    private string _selfNetworkId;
    public float broadcastTimer;
    public float broadcastInterval = 5f;
    public float syncTimer;
    public float syncInterval = 0.015f; // =========== Mod开发者注意现在是TI版本也就是满血版无同步延迟，0.03 ~33ms ===================

    public readonly HashSet<int> _dedupeShotFrame = new(); // 本帧已发过的标记

    // 客户端：按 endPoint(玩家ID) 管理
    public readonly Dictionary<string, PlayerStatus> clientPlayerStatuses = new();
    public readonly Dictionary<string, GameObject> clientRemoteCharacters = new();

    //服务器主机玩家管理
    public readonly Dictionary<NetPeer, PlayerStatus> playerStatuses = new();
    public readonly Dictionary<NetPeer, GameObject> remoteCharacters = new();
    public NetPeer connectedPeer;
    public HashSet<string> hostSet = new();

    //本地玩家状态
    public PlayerStatus localPlayerStatus;

    public NetManager netManager;
    public NetDataWriter writer;
    public bool IsServer { get; private set; }
    public bool NetworkStarted => networkStarted;
    public NetworkTransportMode TransportMode { get; private set; } = NetworkTransportMode.Direct;
    public SteamLobbyOptions LobbyOptions { get; private set; } = SteamLobbyOptions.CreateDefault();
    private readonly Dictionary<string, float> _playerInvincibleUntil = new(StringComparer.OrdinalIgnoreCase);

    public void OnEnable()
    {
        Instance = this;
        ModNetworkApi.SetBackend(new NetServiceModNetworkBackend(this));
        if (SteamP2PLoader.Instance != null)
        {
            SteamP2PLoader.Instance.UseSteamP2P = TransportMode == NetworkTransportMode.SteamP2P;
        }
    }

    public void SetTransportMode(NetworkTransportMode mode)
    {
        if (TransportMode == mode)
            return;

        if (networkStarted) StopNetwork();
        TransportMode = mode;

        if (SteamP2PLoader.Instance != null)
        {
            SteamP2PLoader.Instance.UseSteamP2P = mode == NetworkTransportMode.SteamP2P;
        }

        if (mode != NetworkTransportMode.SteamP2P && SteamLobbyManager.Instance != null)
        {
            SteamLobbyManager.Instance.LeaveLobby();
        }

    }

    public void ConfigureLobbyOptions(SteamLobbyOptions? options)
    {
        LobbyOptions = options ?? SteamLobbyOptions.CreateDefault();

        if (SteamLobbyManager.Instance != null)
        {
            SteamLobbyManager.Instance.UpdateLobbySettings(LobbyOptions);
        }
    }

    public string ResolveLocalPlayerName()
    {
        var steamName = ResolveLocalSteamName();
        if (!string.IsNullOrEmpty(steamName))
            return steamName;

        return IsServer ? "Host" : "Client";
    }

    public string ResolvePeerDisplayName(NetPeer peer, string fallback)
    {
        var steamName = ResolvePeerSteamName(peer, null);
        if (!string.IsNullOrEmpty(steamName))
            return steamName;

        return fallback;
    }

    private string _localSteamName;
    private float _nextSteamNameCheck;

    internal string PollLocalSteamName() =>
        _localSteamName != null && Time.unscaledTime < _nextSteamNameCheck ? _localSteamName : ResolveLocalSteamName();

    public string ResolveLocalSteamName()
    {
        _nextSteamNameCheck = Time.unscaledTime + 1f;
        _localSteamName = string.Empty;
        if (!SteamManager.Initialized)
            return string.Empty;

        try
        {
            return _localSteamName = SanitizeSteamName(SteamFriends.GetPersonaName());
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[NetService] Failed to query Steam persona name: {ex}");
            return string.Empty;
        }
    }

    public string ResolvePeerSteamName(NetPeer peer, string fallback)
    {
        if (peer != null && peer.SteamId != 0 && SteamManager.Initialized)
        {
            var steamId = new CSteamID(peer.SteamId);
            if (steamId != CSteamID.Nil)
            {
                try
                {
                    var persona = SanitizeSteamName(SteamFriends.GetFriendPersonaName(steamId));
                    if (!string.IsNullOrEmpty(persona))
                        return persona;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[NetService] Failed to resolve peer Steam persona: {ex}");
                }
            }
        }

        return SanitizeSteamName(fallback);
    }

    private static string SanitizeSteamName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        name = name.Trim();
        return string.Equals(name, "[unknown]", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : name;
    }

    public void OnPeerConnected(NetPeer peer)
    {
        if (!IsServer) CoopSaveBackup.BeforeSession();
        CoopSessionLog.Write("Connection", $"Connected peer={peer.EndPoint} role={(IsServer ? "host" : "client")} shared={SharedHome.Enabled}");
        Debug.Log(CoopLocalization.Get("net.connectionSuccess", peer.EndPoint.ToString()));
        connectedPeer = peer;

        if (!IsServer)
        {
            ConnectionRecovery.Connected();
            if (SceneNet.Instance != null) SceneNet.Instance._sceneReadySidSent = null;
            status = CoopLocalization.Get("net.connectedTo", peer.EndPoint.ToString());
            isConnecting = false;
            Send_ClientStatus.Instance.SendClientStatusUpdate();
            LocalPlayerManager.Instance?.RequestFullLoadoutSync();
            if (!SceneLoader.IsSceneLoading && LevelManager.LevelInited)
                COOPManager.ItemNet?.Client_RequestDropSnapshot();
        }

        if (!playerStatuses.ContainsKey(peer))
        {
            playerStatuses[peer] = new PlayerStatus
            {
                EndPoint = peer.EndPoint.ToString(),
                PlayerName = ResolvePeerDisplayName(peer, IsServer ? $"Player_{peer.Id}" : "Host"),
                SteamName = ResolvePeerSteamName(peer, string.Empty),
                Latency = peer.Ping,
                IsInGame = false,
                LastIsInGame = false,
                Position = Vector3.zero,
                Rotation = Quaternion.identity,
                CustomFaceJson = null
            };
        }

        if (IsServer) SendLocalPlayerStatus.Instance.SendPlayerStatusUpdate();

        if (IsServer)
        {
            HealthM.Instance?.Server_SendAllSnapshotsTo(peer);
            COOPManager.FriendlyFire?.OnPeerConnected(peer);
            SharedHome.PeerConnected(peer);
            BunkerVisibility.SendTo(peer);
            if (!SharedHome.Enabled) LateJoinScene.SendDestination(peer).Forget();
        }

        ModNetworkApi.NotifyPeerConnected(peer);
        ColdBuffSync.PublishAllLocal();
    }

    public void OnPeerDisconnected(NetPeer peer, DisconnectInfo disconnectInfo)
    {
        CoopSessionLog.Write("Connection", $"Disconnected peer={peer.EndPoint} reason={disconnectInfo.Reason}");
        var returnToMenu = SharedHome.Guest;
        var disconnectedNetwork = netManager;
        var roomClosed = !IsServer && peer == connectedPeer && disconnectedNetwork?.RoomClosedBy == peer;
        if (IsServer || connectedPeer == peer) RaidItemRecovery.Disconnected();
        SharedHomeCompatibility.PeerDisconnected(peer);
        SharedHomeTransfer.PeerDisconnected(peer);
        TeleporterTravel.PeerDisconnected(peer);
        SharedHomeStorage.PeerDisconnected(peer);
        SharedHomeCostTakers.PeerDisconnected(peer);
        if (!ConnectionRecovery.IsStopping)
        {
            if (IsServer && SharedHome.Active) SharedHome.SaveAfterDisconnect();
            else if (!SharedHome.Enabled && (IsServer || connectedPeer == peer))
                CoopSessionSave.Commit("peer-disconnected", true);
        }
        SharedHomeLoadouts.PeerDisconnected(peer);
        var sceneVote = SceneNet.Instance;
        if (IsServer && sceneVote != null && sceneVote.sceneVoteActive && sceneVote.sceneParticipantIds.Contains(GetPlayerId(peer)))
            sceneVote.CancelVote();
        ColdBuffSync.Forget(GetPlayerId(peer));
        RescueSession.Disconnected(peer);
        HealthM.Instance?.ForgetDeathReports(peer);
        KazooSync.PeerDisconnected(peer);
        Debug.Log(CoopLocalization.Get("net.disconnected", peer.EndPoint.ToString(), disconnectInfo.Reason.ToString()));
        if (!IsServer)
        {
            TeleporterSpawnEntry.Reset();
            if (roomClosed || disconnectInfo.Reason == DisconnectReason.ConnectionRejected) ConnectionRecovery.Cancel();
            else ConnectionRecovery.Begin(returnToMenu);
            status = CoopLocalization.Get(roomClosed ? "ui.room.closed" : "net.connectionLost");
            if (roomClosed) TravelNotice.Show(returnToMenu ? CoopLocalization.Get("ui.room.returning") : status);
            else if (!returnToMenu && !ConnectionRecovery.IsStopping) MModUI.Instance?.ShowDisconnectNotice(false);
            HomeVisit.Reset();
            BunkerVisibility.Reset();
            SharedHome.Reset();
            isConnecting = false;

            foreach (var kvp in clientRemoteCharacters)
            {
                if (kvp.Value != null)
                    Destroy(kvp.Value);
            }
            clientRemoteCharacters.Clear();
            clientPlayerStatuses.Clear();
            RPCPlayer.ClearVehicleRiders();
            PlayerPositionOrder.Clear();
            CoopTool._cliPendingRemoteHp.Clear();
            _localSteamName = null;
            CustomFace.ResetCache();
            SceneNet.Instance?._cliLastSceneIdByPlayer.Clear();
        }

        if (connectedPeer == peer) connectedPeer = null;

        if (playerStatuses.ContainsKey(peer))
        {
            var _st = playerStatuses[peer];
            if (_st != null && !string.IsNullOrEmpty(_st.EndPoint))
            {
                RPCPlayer.ForgetVehicleRider(_st.EndPoint, true);
                PlayerPositionOrder.Forget(_st.EndPoint);
                _playerInvincibleUntil.Remove(_st.EndPoint);
                SceneNet.Instance?._cliLastSceneIdByPlayer.Remove(_st.EndPoint);
          
            }
            playerStatuses.Remove(peer);
        }

        if (remoteCharacters.ContainsKey(peer) && remoteCharacters[peer] != null)
        {
            Destroy(remoteCharacters[peer]);
            remoteCharacters.Remove(peer);
        }

        COOPManager.LootNet?.Server_RemoveViewer(peer);
        SceneM._srvPeerScene.Remove(peer);

        COOPManager.AI?.Server_OnPeerDisconnected(peer);

        if (IsServer) SendLocalPlayerStatus.Instance.SendPlayerStatusUpdate();

        ModNetworkApi.NotifyPeerDisconnected(peer);

        if (returnToMenu) SharedHomeDisconnect.ReturnToMenu(this, disconnectedNetwork, roomClosed);
        else if (roomClosed) FinishRoomClose(disconnectedNetwork).Forget();
    }

    private async UniTaskVoid FinishRoomClose(NetManager disconnectedNetwork)
    {
        // Stop only after the transport has finished dispatching the disconnect callback.
        await UniTask.NextFrame();
        if (this && netManager == disconnectedNetwork && !IsServer && !isConnecting && connectedPeer == null)
            StopNetwork();
    }

    public void OnNetworkError(IPEndPoint endPoint, SocketError socketError)
    {
        Debug.LogError(CoopLocalization.Get("net.networkError", socketError, endPoint.ToString()));
    }

    public void OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channelNumber, DeliveryMethod deliveryMethod)
    {
        ModBehaviourF.Instance.OnNetworkReceive(peer, reader, channelNumber, deliveryMethod);
    }

    public void OnNetworkReceiveUnconnected(IPEndPoint remoteEndPoint, NetPacketReader reader, UnconnectedMessageType messageType)
    {
        var msg = reader.GetString();

        if (IsServer && msg == "DISCOVER_REQUEST")
        {
            writer.Reset();
            writer.Put("DISCOVER_RESPONSE");
            netManager.SendUnconnectedMessage(writer, remoteEndPoint);
        }
        else if (!IsServer && msg == "DISCOVER_RESPONSE")
        {
            var hostInfo = remoteEndPoint.Address + ":" + port;
            if (!hostSet.Contains(hostInfo))
            {
                hostSet.Add(hostInfo);
                hostList.Add(hostInfo);
                Debug.Log(CoopLocalization.Get("net.hostDiscovered", hostInfo));
            }
        }
    }

    public void OnNetworkLatencyUpdate(NetPeer peer, int latency)
    {
        if (playerStatuses.ContainsKey(peer))
            playerStatuses[peer].Latency = latency;
    }

    public void OnConnectionRequest(ConnectionRequest request)
    {
        if (IsServer)
        {
            string clientVersion = null;
            bool hasValidKey = false;

            if (request.Data != null)
            {
                try
                {
                    var key = request.Data.GetString();
                    hasValidKey = key == "gameKey";

                    if (request.Data.AvailableBytes > 0)
                    {
                        clientVersion = request.Data.GetString();
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[NetService] 解析连接请求数据时出错: {ex}");
                }
            }

            if (!hasValidKey)
            {
                request.Reject();
                return;
            }

            if (string.IsNullOrEmpty(clientVersion))
            {
                status = CoopLocalization.Get("net.clientVersionUnknown");
                Debug.LogWarning(status);
                MModUI.ShowTip(status);
                request.Reject();
                return;
            }

            if (!string.Equals(clientVersion, BuildInfo.ModVersion, StringComparison.Ordinal))
            {
                status = CoopLocalization.Get("net.clientVersionMismatch", clientVersion, BuildInfo.ModVersion);
                Debug.LogWarning(status);
                MModUI.ShowTip(status);
                request.Reject();
                return;
            }

            request.Accept();
        }
        else
        {
            request.Reject();
        }
    }

    public void StartNetwork(bool isServer, bool keepSteamLobby = false)
    {
        if (!isServer && !SharedHomeConnectionEntry.Check()) return;
        if (!IndependentSessionEntry.Check(CoopAISettings.ActiveGeneral.PrivateSharedHome)) return;
        if (isServer) StopNetwork(!keepSteamLobby);
        else ConnectionRecovery.Cleanup(() => StopNetwork(!keepSteamLobby));
        IsServer = isServer;
        NetDiagnostics.Instance.Reset();
        PerformanceDiagnostics.Instance.Reset();
        writer = new NetDataWriter();
        if (TransportMode == NetworkTransportMode.SteamP2P && !SteamManager.Initialized)
        {
            status = CoopLocalization.Get("net.steamUnavailable");
            Debug.LogError(status);
            IsServer = false;
            return;
        }
        netManager = TransportMode == NetworkTransportMode.SteamP2P
            ? new SteamSocketsTransport(this, IsServer, BuildInfo.ModVersion, IsSteamLobbyMember)
            : new LiteNetTransport(this);
        if (!netManager.Start(IsServer ? port : 0))
        {
            status = CoopLocalization.Get("net.startFailed");
            Debug.LogError(status);
            netManager.Stop();
            netManager = null;
            IsServer = false;
            return;
        }
        if (isServer) CoopSaveBackup.BeforeSession();
        CoopTool.HideAllTargetObjects(isServer);
        if (SceneNet.Instance != null) SceneNet.Instance._sceneReadySidSent = null;

        _selfNetworkId = ComputeSelfNetworkId();
        networkStarted = true;
        CoopSessionLog.Write("Connection", $"Started role={(IsServer ? "host" : "client")} transport={TransportMode} version={BuildInfo.ModVersion}");
        status = CoopLocalization.Get("net.networkStarted");
        hostList.Clear();
        hostSet.Clear();
        isConnecting = false;
        connectedPeer = null;

        playerStatuses.Clear();
        remoteCharacters.Clear();
        clientPlayerStatuses.Clear();
        clientRemoteCharacters.Clear();
        RPCPlayer.ClearVehicleRiders();
        PlayerPositionOrder.Clear();
        _playerInvincibleUntil.Clear();
        CoopSyncDatabase.AI.Clear();
        COOPManager.AI?.Reset();
        COOPManager.FriendlyFire?.OnNetworkStarted(IsServer);
        SharedHome.NetworkStarted();
        CustomFace.ResetCache();

        LocalPlayerManager.Instance.InitializeLocalPlayer();
        if (!IsServer && TransportMode == NetworkTransportMode.Direct) CoopTool.SendBroadcastDiscovery();
        var main = CharacterMainControl.Main;
        if (main) ModApiEvents.RaisePlayerSpawned(main, GetSelfNetworkId(), true);
        if (IsServer)
        {
            ItemAgent_Gun.OnMainCharacterShootEvent -= COOPManager.WeaponHandle.Host_OnMainCharacterShoot;
            ItemAgent_Gun.OnMainCharacterShootEvent += COOPManager.WeaponHandle.Host_OnMainCharacterShoot;
        }


        if (TransportMode == NetworkTransportMode.SteamP2P && IsServer && !keepSteamLobby &&
            SteamLobbyManager.Instance != null && !SteamLobbyManager.Instance.IsInLobby)
            SteamLobbyManager.Instance.CreateLobby(LobbyOptions);
    }

    private bool IsSteamLobbyMember(ulong steamId)
    {
        var lobby = SteamLobbyManager.Instance;
        if (lobby == null || !lobby.IsInLobby || !lobby.IsHost) return false;
        var count = SteamMatchmaking.GetNumLobbyMembers(lobby.CurrentLobbyId);
        for (var i = 0; i < count; i++)
            if (SteamMatchmaking.GetLobbyMemberByIndex(lobby.CurrentLobbyId, i).m_SteamID == steamId)
                return true;
        return false;
    }

    public void ConnectToSteamHost(CSteamID host)
    {
        if (!SharedHomeConnectionEntry.Check()) return;
        if (!IndependentSessionEntry.Check(CoopAISettings.ActiveGeneral.PrivateSharedHome)) return;
        ConnectionRecovery.RecordSteam(host);
        SetTransportMode(NetworkTransportMode.SteamP2P);
        StartNetwork(false, keepSteamLobby: true);
        if (!networkStarted || netManager is not SteamSocketsTransport steam) return;
        try
        {
            isConnecting = true;
            status = CoopLocalization.Get("net.connectingTo", host.ToString(), "Steam");
            steam.Connect(host.m_SteamID);
        }
        catch (Exception ex)
        {
            isConnecting = false;
            status = CoopLocalization.Get("net.connectionFailed");
            Debug.LogError($"[SteamSockets] Connect failed: {ex}");
        }
    }

    private void OnApplicationQuit()
    {
        if (networkStarted && (IsServer || !SharedHome.Enabled)) StopNetwork();
    }

    public void StopNetwork(bool leaveSteamLobby = true) => StopNetworkCore(leaveSteamLobby, false);

    internal void LeaveRoom() => StopNetworkCore(true, true);

    private void StopNetworkCore(bool leaveSteamLobby, bool intentional)
    {
        if (networkStarted) CoopSessionLog.Write("Connection", $"Stopping role={(IsServer ? "host" : "client")}");
        using var stopping = ConnectionRecovery.Stopping();
        var returnToMenu = SharedHome.Guest;
        var disconnectedNetwork = netManager;
        LateJoinScene.Reset();
        SpectatorTravel.Reset();
        LocalAppearanceTravel.Reset();
        HomeVisit.Reset();
        BunkerVisibility.Reset();
        if (networkStarted && !SharedHome.Enabled && (IsServer || connectedPeer != null))
            CoopSessionSave.Commit("independent-stop", true);
        SharedHome.Reset();
        CorpseRecovery.StopNetwork();
        TeleporterTravel.Reset();
        TeleporterSpawnEntry.Reset();
        SceneNet.Instance?.ResetNetworkState();
        ColdBuffSync.Reset();
        COOPManager.Buff?.Reset();
        HealthM.Instance?.ResetDeathReports();
        RescueSession.Reset();
        KazooSync.Reset();
        if (netManager != null && netManager.IsRunning)
        {
            netManager.ClosingRoom = intentional && IsServer;
            netManager.Stop();
            Debug.Log(CoopLocalization.Get("net.networkStopped"));
        }

        netManager = null;
        IsServer = false;
        networkStarted = false;
        isConnecting = false;
        if (SceneNet.Instance != null) SceneNet.Instance._sceneReadySidSent = null;
        connectedPeer = null;

        if (leaveSteamLobby && TransportMode == NetworkTransportMode.SteamP2P && SteamLobbyManager.Instance != null)
        {
            SteamLobbyManager.Instance.LeaveLobby();
        }

        playerStatuses.Clear();
        clientPlayerStatuses.Clear();
        PlayerPositionOrder.Clear();
        SceneM._srvPeerScene.Clear();

        localPlayerStatus = null;
        _localSteamName = null;
        _selfNetworkId = null;

        foreach (var kvp in remoteCharacters)
            if (kvp.Value != null)
                Destroy(kvp.Value);
        remoteCharacters.Clear();

        foreach (var kvp in clientRemoteCharacters)
            if (kvp.Value != null)
                Destroy(kvp.Value);
        clientRemoteCharacters.Clear();

        NetDiagnostics.Instance.Reset();
        PerformanceDiagnostics.Instance.Reset();

        ItemAgent_Gun.OnMainCharacterShootEvent -= COOPManager.WeaponHandle.Host_OnMainCharacterShoot;
        if (returnToMenu) SharedHomeDisconnect.ReturnToMenu(this, disconnectedNetwork, intentional);
    }

    public void ConnectToHost(string ip, int port)
    {
        if (!SharedHomeConnectionEntry.Check()) return;
        if (!IndependentSessionEntry.Check(CoopAISettings.ActiveGeneral.PrivateSharedHome)) return;
        // 基础校验
        if (string.IsNullOrWhiteSpace(ip))
        {
            status = CoopLocalization.Get("net.ipEmpty");
            isConnecting = false;
            return;
        }

        if (port <= 0 || port > 65535)
        {
            status = CoopLocalization.Get("net.invalidPort");
            isConnecting = false;
            return;
        }

        if (IsServer)
        {
            Debug.LogWarning(CoopLocalization.Get("net.serverModeCannotConnect"));
            return;
        }

        if (isConnecting)
        {
            Debug.LogWarning(CoopLocalization.Get("net.alreadyConnecting"));
            return;
        }

        ConnectionRecovery.RecordDirect(ip, port);

        //如未启动或仍在主机模式，则切到"客户端网络"
        if (netManager == null || !netManager.IsRunning || IsServer || !networkStarted)
            try
            {
                StartNetwork(false); // 启动/切换到客户端模式
            }
            catch (Exception e)
            {
                Debug.LogError(CoopLocalization.Get("net.clientNetworkStartFailed", e));
                status = CoopLocalization.Get("net.clientNetworkStartFailedStatus");
                isConnecting = false;
                return;
            }

        // 二次确认
        if (netManager == null || !netManager.IsRunning)
        {
            status = CoopLocalization.Get("net.clientNotStarted");
            isConnecting = false;
            return;
        }

        try
        {
            status = CoopLocalization.Get("net.connectingTo", ip, port);
            isConnecting = true;

            // 若已有连接，先断开（以免残留状态）
            try
            {
                connectedPeer?.Disconnect();
            }
            catch
            {
            }

            connectedPeer = null;

            if (writer == null) writer = new NetDataWriter();

            writer.Reset();
            writer.Put("gameKey");
            writer.Put(BuildInfo.ModVersion);
            netManager.Connect(ip, port, writer);
        }
        catch (Exception ex)
        {
            Debug.LogError(CoopLocalization.Get("net.connectionFailedLog", ex));
            status = CoopLocalization.Get("net.connectionFailed");
            isConnecting = false;
            connectedPeer = null;
        }
    }


    public string GetSelfNetworkId()
    {
        if (string.IsNullOrEmpty(_selfNetworkId))
            _selfNetworkId = ComputeSelfNetworkId();

        return _selfNetworkId;
    }

    public bool IsSelfId(string id)
    {
        var mine = localPlayerStatus?.EndPoint;
        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(mine) && id == mine)
            return true;

        var networkId = GetSelfNetworkId();
        return !string.IsNullOrEmpty(id) && id == networkId;
    }

    public string GetPlayerId(NetPeer peer)
    {
        if (peer == null)
        {
            if (localPlayerStatus != null && !string.IsNullOrEmpty(localPlayerStatus.EndPoint))
                return localPlayerStatus.EndPoint; // 例如 "Host:9050"
            return $"Host:{port}";
        }

        if (playerStatuses != null && playerStatuses.TryGetValue(peer, out var st) && !string.IsNullOrEmpty(st.EndPoint))
            return st.EndPoint;
        return peer.EndPoint.ToString();
    }

    public void GrantPlayerInvincibility(string playerId, float durationSeconds)
    {
        if (string.IsNullOrEmpty(playerId))
            return;

        var until = Time.time + Mathf.Max(0f, durationSeconds);
        _playerInvincibleUntil[playerId] = until;
    }

    public bool IsPlayerInvincible(string playerId)
    {
        if (string.IsNullOrEmpty(playerId))
            return false;

        if (_playerInvincibleUntil.TryGetValue(playerId, out var until))
        {
            if (Time.time < until)
                return true;

            _playerInvincibleUntil.Remove(playerId);
        }

        return false;
    }

    public bool TryGetPeerByPlayerId(string playerId, out NetPeer peer)
    {
        peer = null;
        if (string.IsNullOrEmpty(playerId) || playerStatuses == null)
            return false;

        foreach (var kvp in playerStatuses)
        {
            var status = kvp.Value;
            if (status != null && !string.IsNullOrEmpty(status.EndPoint) &&
                string.Equals(status.EndPoint, playerId, StringComparison.OrdinalIgnoreCase))
            {
                peer = kvp.Key;
                return true;
            }
        }

        return false;
    }

    public bool TryGetPlayerId(CharacterMainControl cmc, out string playerId)
    {
        playerId = null;
        if (cmc == null) return false;

        if (IsServer)
        {
            foreach (var kvp in remoteCharacters)
            {
                var go = kvp.Value;
                if (go != null && cmc.transform.IsChildOf(go.transform))
                {
                    playerId = GetPlayerId(kvp.Key);
                    return !string.IsNullOrEmpty(playerId);
                }
            }
        }
        else
        {
            foreach (var kvp in clientRemoteCharacters)
            {
                var go = kvp.Value;
                if (go != null && cmc.transform.IsChildOf(go.transform))
                {
                    playerId = kvp.Key;
                    return true;
                }
            }
        }

        return false;
    }

    public bool KickPlayer(string playerId)
    {
        if (!IsServer || netManager == null || !netManager.IsRunning)
            return false;

        if (TryGetPeerByPlayerId(playerId, out var peer) && peer != null)
        {
            peer.Disconnect();
            return true;
        }

        return false;
    }

    private string ComputeSelfNetworkId()
    {
        if (TransportMode == NetworkTransportMode.SteamP2P && SteamManager.Initialized)
            return $"Steam:{SteamUser.GetSteamID().m_SteamID}";

        if (IsServer)
            return $"Host:{port}";

        try
        {
            if (netManager != null && netManager.LocalPort > 0)
            {
                var ip = NetUtils.GetLocalIp(LocalAddrType.IPv4);
                if (ip != null)
                    return $"{ip}:{netManager.LocalPort}";
            }
        }
        catch
        {
        }

        return localPlayerStatus != null && !string.IsNullOrEmpty(localPlayerStatus.EndPoint)
            ? localPlayerStatus.EndPoint
            : $"Client:{Guid.NewGuid().ToString().Substring(0, 8)}";
    }
}
