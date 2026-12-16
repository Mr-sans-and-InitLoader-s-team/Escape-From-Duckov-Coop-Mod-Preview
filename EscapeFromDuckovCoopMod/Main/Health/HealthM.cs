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

using Cysharp.Threading.Tasks;
using Duckov.UI;
using Duckov.Utilities;
using ItemStatsSystem;
using LiteNetLib;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ConstrainedExecution;
using Unity.VisualScripting;
using UnityEngine;
using static Unity.Burst.Intrinsics.X86.Avx;

namespace EscapeFromDuckovCoopMod;

public class HealthM : MonoBehaviour
{
    private const float CLIENT_SEND_INTERVAL = 0.05f; // 20Hz
    private const float SERVER_SEND_INTERVAL = 0.05f;
    private const float SERVER_DAMAGE_REQUEST_INTERVAL = 0.05f; // 20Hz per sender->target

    public static HealthM Instance;

    private readonly Dictionary<string, (float max, float cur)> _playerSnapshots = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, float> _srvNextBroadcast = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, float> _srvNextDamageRequestBySenderTarget = new(StringComparer.Ordinal);

    private (float max, float cur) _cliLastSentHp;
    private float _cliNextSendHp;
    private float _cliNextHeartbeat;

    private readonly LocalPlayerDeathReport _localDeathReport = new();
    private readonly PlayerDeathReportGate<CoopPeer> _deathReports = new();

    private NetService Service => NetService.Instance;
    private bool IsServer => Service != null && Service.IsServer;
    private bool networkStarted => Service != null && Service.networkStarted;

    private Dictionary<NetPeer, GameObject> remoteCharacters => Service?.remoteCharacters;
    private Dictionary<string, GameObject> clientRemoteCharacters => Service?.clientRemoteCharacters;

    private MethodInfo _miCmcOnDead;

    public void Init()
    {
        Instance = this;
    }

    internal bool IsKnownPlayerAlive(string playerId, GameObject remote)
    {
        if (RescueSession.IsBody(playerId)) return false;
        if (_playerSnapshots.TryGetValue(playerId, out var snapshot)) return snapshot.cur > 0.0001f;
        return remote && LocalPlayerManager.Instance.IsAlive(remote.GetComponent<CharacterMainControl>());
    }

    public void NotifyLocalHealthChanged(Health health, DamageInfo? damage)
    {
        if (!networkStarted || health == null) return;
        var main = CharacterMainControl.Main;
        if (!main || main.Health != health) return;
        // OnHealthChange runs inside Hurt before the game's non-raid death
        // protection restores 1 HP. Do not publish that intermediate lethal value.
        if (!health.IsDead && health.CurrentHealth <= 0f) return;
        if (IsServer)
            Server_BroadcastHostSnapshot(health, damage);
        else
            Client_SendSnapshot(health, damage);
    }

    private void Update()
    {
        if (!networkStarted) return;

        if (Time.time < _cliNextHeartbeat) return;
        _cliNextHeartbeat = Time.time + 3f;

        var main = CharacterMainControl.Main;
        var health = main ? main.Health : null;
        if (!health) return;

        if (IsServer) Server_BroadcastHostSnapshot(health, null);
        else Client_SendSnapshot(health, null, true);
    }

    private void Client_SendSnapshot(Health health, DamageInfo? damage, bool force = false)
    {
        var peer = Service?.connectedPeer;
        if (peer == null || peer.ConnectionState != ConnectionState.Connected) return;

        var (max, cur) = ReadHealth(health);
        if (max <= 0f) return;
        if (!health.IsDead && cur <= 0f) return;
        _localDeathReport.Observe(health, health.IsDead, cur);
        var now = Time.time;
        force |= damage.HasValue;

        if (!force)
        {
            if (Mathf.Approximately(max, _cliLastSentHp.max) && Mathf.Approximately(cur, _cliLastSentHp.cur))
                if (now < _cliNextSendHp) return;
        }

        var rpc = new PlayerHealthReportRpc
        {
            MaxHealth = max,
            CurrentHealth = cur,
            HasDamage = damage.HasValue,
            Damage = DamageForwardPayload.FromDamageInfo(damage),
            LifeId = _localDeathReport.LifeId,
            IsDead = health.IsDead,
            Buffs = Buff_.CaptureLocal()
        };

        CoopTool.SendRpc(in rpc);

        _cliLastSentHp = (max, cur);
        _cliNextSendHp = now + CLIENT_SEND_INTERVAL;

    }

    internal void NotifyLocalDeadLootReady(Health health)
    {
        // Native CharacterDieTask records the death before transferring its items to a tomb.
        // Health can already be zero before that record exists.
        NotifyLocalHealthChanged(health, null);
        if (!networkStarted || IsServer || health == null || CharacterMainControl.Main?.Health != health) return;
        if (_localDeathReport.TryReport(health.IsDead, health.CurrentHealth))
            Client_SendDeadLoot(health, _localDeathReport.LifeId);
    }

    private void Client_SendDeadLoot(Health health, string lifeId)
    {
        var main = CharacterMainControl.Main;
        if (main == null || main.Health != health || !health.IsDead || health.CurrentHealth > 0f) return;
        var w = new NetDataWriter();
        w.Put((byte)Op.PLAYER_DEAD_LOOT_SPAWN);
        w.Put(lifeId);

        Debug.Log($"[Client Report Dead] Writing Op: {(byte)Op.PLAYER_DEAD_LOOT_SPAWN}");

        w.PutV3cm(main.transform.position);
        var inventory = main.CharacterItem.Inventory;
        var items = new List<Item>();

        foreach (var slot in main.CharacterItem.Slots)
        {
            var item = slot.Content;
            if (item != null && !item.Tags.Contains(GameplayDataSettings.Tags.DestroyOnLootBox) &&
                !item.Tags.Contains(GameplayDataSettings.Tags.DontDropOnDeadInSlot) && !item.Sticky)
                items.Add(item);
        }

        if (inventory != null)
        {
            foreach (var item in inventory)
            {
                if (item != null && !item.Tags.Contains(GameplayDataSettings.Tags.DestroyOnLootBox)) items.Add(item);
            }
        }

        Debug.Log($"Sending {items.Count} items to server");

        w.Put(items.Count);
        foreach (var item in items)
        {
            ItemTool.WriteItemSnapshot(w, ItemTool.MakeSnapshot(item));
        }
    
        w.Put(CorpseRecovery.GetLocalRecordId(main));
        w.Put(SharedHomeLoadouts.LocalIdentity());
        CoopTool.SendReliable(w);
        Debug.Log($"Reporting Death message to server!");
    }


    private void Server_BroadcastHostSnapshot(Health health, DamageInfo? damage)
    {
        var service = Service;
        if (service == null) return;
        var playerId = service.GetPlayerId(null);
        if (string.IsNullOrEmpty(playerId)) return;

        var (max, cur) = ReadHealth(health);
        if (max <= 0f) return;


        BroadcastPlayerSnapshot(playerId, max, cur, damage.HasValue ? DamageForwardPayload.FromDamageInfo(damage) : (DamageForwardPayload?)null, null, Buff_.CaptureLocal());
    }

    private static (float max, float cur) ReadHealth(Health health)
    {
        float max = health.MaxHealth;
        float cur = health.CurrentHealth;

        return (max, cur);
    }

    private void BroadcastPlayerSnapshot(string playerId, float max, float cur, DamageForwardPayload? damage, NetPeer excludePeer, PlayerBuffState[] buffs = null)
    {
        if (!IsServer || string.IsNullOrEmpty(playerId) || max <= 0f) return;

        _playerSnapshots[playerId] = (max, cur);
        _srvNextBroadcast[playerId] = Time.time + SERVER_SEND_INTERVAL;

        var rpc = new PlayerHealthBroadcastRpc
        {
            PlayerId = playerId,
            MaxHealth = max,
            CurrentHealth = cur,
            HasDamage = damage.HasValue,
            Damage = damage ?? default,
            Buffs = buffs
        };

        CoopTool.SendRpc(in rpc, excludePeer);
    }

    public void Server_HandlePlayerHealthReport(NetPeer sender, PlayerHealthReportRpc message)
    {
        if (!IsServer || sender == null) return;

        _deathReports.Observe(sender, message.LifeId, message.IsDead && message.CurrentHealth <= 0f);

        var service = Service;
        var playerId = service?.GetPlayerId(sender);
        if (string.IsNullOrEmpty(playerId)) return;

        var max = Mathf.Max(1f, message.MaxHealth);
        var cur = Mathf.Clamp(message.CurrentHealth, 0f, max);


        if (remoteCharacters != null && remoteCharacters.TryGetValue(sender, out var go) && go)
            ApplyHealthAndEnsureBar(go, max, cur);
        else
        {
            _playerSnapshots[playerId] = (max, cur);

            Server_TrySpawnMissingRemote(sender, playerId, max, cur);
        }

        COOPManager.Buff?.ReceiveSnapshot(playerId, message.Buffs);
        BroadcastPlayerSnapshot(playerId, max, cur, message.HasDamage ? message.Damage : (DamageForwardPayload?)null, sender, message.Buffs);
    }

    public bool Server_CanSpawnDeathLoot(CoopPeer peer, string lifeId) => IsServer && networkStarted &&
        peer?.ConnectionState == ConnectionState.Connected && _deathReports.CanConsume(peer, lifeId);

    public bool Server_ConsumeDeathLoot(CoopPeer peer, string lifeId) => Server_CanSpawnDeathLoot(peer, lifeId) &&
        _deathReports.TryConsume(peer, lifeId);

    public void ForgetDeathReports(CoopPeer peer) => _deathReports.Remove(peer);

    public void ResetDeathReports()
    {
        HealthSyncDiagnostics.Reset();
        _localDeathReport.Reset();
        _deathReports.Clear();
        _playerSnapshots.Clear();
        _srvNextBroadcast.Clear();
        _srvNextDamageRequestBySenderTarget.Clear();
        _cliLastSentHp = default;
        _cliNextSendHp = _cliNextHeartbeat = 0f;
    }

    public void Server_HandlePlayerDamageRequest(NetPeer sender, PlayerDamageRequestRpc message)
    {
        if (!IsServer || sender == null) return;
        var service = Service;
        if (service == null) return;
        if (string.IsNullOrEmpty(message.TargetPlayerId)) return;
        if (service.IsPlayerInvincible(message.TargetPlayerId)) return;

        var now = Time.unscaledTime;
        if (_srvNextDamageRequestBySenderTarget.Count > 2048)
        {
            foreach (var entry in _srvNextDamageRequestBySenderTarget.Where(e => now >= e.Value).Take(256).ToList())
                _srvNextDamageRequestBySenderTarget.Remove(entry.Key);
        }

        var key = $"{sender.Id}:{message.TargetPlayerId}";
        if (_srvNextDamageRequestBySenderTarget.TryGetValue(key, out var nextAllowed) && now < nextAllowed)
            return;
        _srvNextDamageRequestBySenderTarget[key] = now + SERVER_DAMAGE_REQUEST_INTERVAL;

        LocalHitKillFx.RememberLastBaseDamage(message.Damage.DamageValue);

        // Host self hurt
        if (service.IsSelfId(message.TargetPlayerId))
        {
            Server_ApplyDamageToHost(message.Damage).Forget();
            return;
        }

        // Forward to the owning peer so他们按本地路径结算
        if (service.TryGetPeerByPlayerId(message.TargetPlayerId, out var targetPeer) && targetPeer != null)
        {
            var forward = new PlayerDamageForwardRpc
            {
                PlayerId = message.TargetPlayerId,
                Damage = message.Damage
            };

            CoopTool.SendRpcTo(targetPeer, in forward);
        }
    }

    public void Client_HandlePlayerHealthBroadcast(PlayerHealthBroadcastRpc message)
    {
        if (IsServer || string.IsNullOrEmpty(message.PlayerId)) return;
        if (Service != null && Service.IsSelfId(message.PlayerId)) return;
        COOPManager.Buff?.ReceiveSnapshot(message.PlayerId, message.Buffs);

        var max = Mathf.Max(1f, message.MaxHealth);
        var cur = Mathf.Clamp(message.CurrentHealth, 0f, max);
        _playerSnapshots[message.PlayerId] = (max, cur);

        if (clientRemoteCharacters != null && clientRemoteCharacters.TryGetValue(message.PlayerId, out var go) && go)
            ApplyHealthAndEnsureBar(go, max, cur);
        else
        {
            CoopTool._cliPendingRemoteHp[message.PlayerId] = (max, cur);

            Client_TrySpawnMissingRemote(message.PlayerId, max, cur);
        }
    }

    public void Client_HandlePlayerDamageForward(PlayerDamageForwardRpc message)
    {
        if (IsServer) return;
        var service = Service;
        if (service == null) return;
        if (!service.IsSelfId(message.PlayerId)) return;
        if (LocalPlayerManager.Instance != null && LocalPlayerManager.Instance.IsLocalInvincible())
            return;
        Client_ApplyForwardedDamage(message.Damage).Forget();
    }

    private static async UniTaskVoid Server_ApplyDamageToHost(DamageForwardPayload payload)
    {
        var buff = payload.BuffId != 0
            ? await COOPManager.ResolveBuffAsync(payload.WeaponItemId, payload.BuffId)
            : null;
        var main = CharacterMainControl.Main;
        var health = main ? main.GetComponentInChildren<Health>(true) : null;
        var receiver = main ? main.mainDamageReceiver : null;
        if (!receiver && main)
            receiver = main.GetComponentInChildren<DamageReceiver>(true);
        if (!health || !receiver)
            return;

        health.Hurt(payload.ToDamageInfo(null, receiver, buff));
    }

    private static async UniTaskVoid Client_ApplyForwardedDamage(DamageForwardPayload payload)
    {
        var buff = payload.BuffId != 0
            ? await COOPManager.ResolveBuffAsync(payload.WeaponItemId, payload.BuffId)
            : null;
        var main = CharacterMainControl.Main;
        var health = main ? main.GetComponentInChildren<Health>(true) : null;
        if (!health)
            return;

        var receiver = main.mainDamageReceiver;
        if (!receiver)
            receiver = main.GetComponentInChildren<DamageReceiver>(true);
        health.Hurt(payload.ToDamageInfo(null, receiver, buff));
    }

    public void Server_ApplyCachedHealth(NetPeer peer, GameObject instance)
    {
        if (!IsServer || instance == null) return;
        var service = Service;
        var playerId = service?.GetPlayerId(peer);
        if (string.IsNullOrEmpty(playerId)) return;
        if (!_playerSnapshots.TryGetValue(playerId, out var snap)) return;
        var health = instance.GetComponent<CharacterMainControl>()?.Health;
        var state = RemoteHealthState.Get(health);
        if (state?.HasSnapshot == true && state.MaxHealth == snap.max && state.CurrentHealth == snap.cur) return;
       // Debug.Log("Server_ApplyCachedHealth "+ snap.max+" "+snap.cur);
        ApplyHealthAndEnsureBar(instance, snap.max, snap.cur);
    }

    public void Server_EnsureAllHealthHooks()
    {
        if (!IsServer || !networkStarted) return;

        if (remoteCharacters != null)
            foreach (var kv in remoteCharacters)
                if (kv.Value)
                    Server_ApplyCachedHealth(kv.Key, kv.Value);
    }

    public void Server_SendAllSnapshotsTo(NetPeer peer)
    {
        if (!IsServer || peer == null) return;

        foreach (var kv in _playerSnapshots)
        {
            var playerId = kv.Key;
            if (string.IsNullOrEmpty(playerId))
                continue;

            var (max, cur) = kv.Value;
            var rpc = new PlayerHealthBroadcastRpc
            {
                PlayerId = playerId,
                MaxHealth = max,
                CurrentHealth = cur,
                HasDamage = false,
                Damage = default
            };

            CoopTool.SendRpcTo(peer, in rpc);
        }
    }

    private static IEnumerator EnsureBarRoutine(Health h, int attempts, float interval)
    {
        for (var i = 0; i < attempts; i++)
        {
            if (h == null) yield break;
            if (!ShouldShowHealthBar(h))
            {
                SuppressHealthBar(h);
                yield break;
            }

            if (NetService.Instance.IsServer)
            {
                if (h.TryGetCharacter().aiCharacterController == null)
                {
                    h.showHealthBar = true;
                }
            }
            if (!NetService.Instance.IsServer)
            {
                h.showHealthBar = true;
            }
            h.RequestHealthBar();
            h.OnMaxHealthChange?.Invoke(h);
            h.OnHealthChange?.Invoke(h);

            yield return new WaitForSeconds(interval);
        }
    }

    public void ForceSetHealth(
        Health h,
        float max,
        float cur,
        bool ensureBar = true,
        float? bodyArmor = null,
        float? headArmor = null,
        bool exactMax = false)
    {
        if (!h) return;
        if (float.IsNaN(max) || float.IsInfinity(max) || max <= 0f ||
            float.IsNaN(cur) || float.IsInfinity(cur)) return;

        if (RemoteHealthState.TryApply(h, max, cur))
        {
            var replicaCharacter = h.TryGetCharacter();
            ApplyArmorStats(replicaCharacter ? replicaCharacter.CharacterItem : null, bodyArmor, headArmor);
            if (ensureBar) EnsureHealthBar(h);
            return;
        }

        var nowMax = h.MaxHealth;
        var defMax = (int)(HealthTool.FI_defaultMax?.GetValue(h) ?? 0);
        var character = h.TryGetCharacter();
        var characterItemInstance = character ? character.CharacterItem : null;

        var shouldApplyMax = max > 0f &&
                             (nowMax <= 0f ||
                              defMax <= 0 ||
                              max > nowMax + 0.0001f ||
                              (exactMax && Mathf.Abs(nowMax - max) > 0.0001f));

        if (shouldApplyMax)
        {
            HealthTool.FI_defaultMax?.SetValue(h, Mathf.RoundToInt(max));
            if (characterItemInstance != null)
            {
                var stat = characterItemInstance.GetStat("MaxHealth".GetHashCode());
                if (stat != null)
                {
                    stat.BaseValue = max;
                }
                ApplyArmorStats(characterItemInstance, bodyArmor, headArmor);
            }

            HealthTool.FI_lastMax?.SetValue(h, -12345f);
            _ = h.MaxHealth;
            h.OnMaxHealthChange?.Invoke(h);
        }
        else
        {
            if (characterItemInstance != null)
                ApplyArmorStats(characterItemInstance, bodyArmor, headArmor);
        }

        var effMax = h.MaxHealth;
        var targetCur = exactMax && max > 0f ? Mathf.Clamp(cur, 0f, max) : cur;

        if (effMax > 0f && targetCur > effMax + 0.0001f)
        {
            HealthTool.FI__current?.SetValue(h, targetCur);

            h.OnHealthChange?.Invoke(h);
        }
        else
        {
            h.SetHealth(targetCur);
            h.OnHealthChange?.Invoke(h);
        }

        if (ensureBar) EnsureHealthBar(h);
    }

    private void EnsureHealthBar(Health h)
    {
        if (!ShouldShowHealthBar(h))
        {
            SuppressHealthBar(h);
            return;
        }

        if (NetService.Instance.IsServer)
        {
            if (h.TryGetCharacter().aiCharacterController == null)
            {
                h.showHealthBar = true;
            }
        }
        if (!NetService.Instance.IsServer)
        {
            h.showHealthBar = true;
        }

        h.RequestHealthBar();

        StartCoroutine(EnsureBarRoutine(h, 2, 0.1f));
    }

    private static void ApplyArmorStats(Item characterItemInstance, float? bodyArmor, float? headArmor)
    {
        if (characterItemInstance == null) return;

        if (bodyArmor.HasValue)
        {
            Item item = characterItemInstance;
            var stat = item.GetStat("BodyArmor".GetHashCode());
            if (stat != null)
                Traverse.Create(stat).Field<float>("cachedValue").Value = bodyArmor.Value;
        }

        if (headArmor.HasValue)
        {
            Item item = characterItemInstance;
            var stat = item.GetStat("HeadArmor".GetHashCode());
            if (stat != null)
                Traverse.Create(stat).Field<float>("cachedValue").Value = headArmor.Value;
        }
    }

    public void ApplyHealthAndEnsureBar(GameObject go, float max, float cur)
    {
        if (!go) return;
        
        var cmc = go.GetComponent<CharacterMainControl>();
        var h = cmc ? cmc.Health : null;
        if (!cmc || !h) return;

        h.autoInit = false;
      //  Debug.Log("ApplyHealthAndEnsureBar "+cmc.Health.MaxHealth);
        HealthTool.BindHealthToCharacter(h, cmc);

        var clampedCur = Mathf.Max(0f, cur);
        ForceSetHealth(h, max, clampedCur, false, exactMax: true);

        if (!ShouldShowHealthBar(h))
        {
            SuppressHealthBar(h);
            EnsureRemoteDeathState(cmc, h, clampedCur);
            return;
        }

        if(NetService.Instance.IsServer)
        {
            if(cmc.aiCharacterController == null)
            {
                h.showHealthBar = true;
            }
        }
        if(!NetService.Instance.IsServer)
        {
            h.showHealthBar = true;
        }
        h.RequestHealthBar();
        h.OnMaxHealthChange?.Invoke(h);
        h.OnHealthChange?.Invoke(h);

        StartCoroutine(EnsureBarRoutine(h, 2, 0.25f));

        EnsureRemoteDeathState(cmc, h, clampedCur);
    }

    private void Server_TrySpawnMissingRemote(NetPeer peer, string playerId, float max, float cur)
    {
        if (!IsServer || !networkStarted || Service == null || peer == null) return;
        if (cur <= 0f || max <= 0f) return; // 不生成死亡/无效角色
        if (remoteCharacters != null && remoteCharacters.TryGetValue(peer, out var existing) && existing) return;

        if (!Service.playerStatuses.TryGetValue(peer, out var st) || st == null || !st.IsInGame) return;

        var mySceneId = Service.localPlayerStatus != null ? Service.localPlayerStatus.SceneId : null;
        if (string.IsNullOrEmpty(mySceneId))
            LocalPlayerManager.Instance.ComputeIsInGame(out mySceneId);
        if (!Spectator.AreSameMap(mySceneId, st.SceneId)) return;

        var pos = st.Position;
        var rot = st.Rotation;
        if (!IsFinite(pos) || !IsFinite(rot)) return;

        CreateRemoteCharacter.CreateRemoteCharacterAsync(peer, pos, rot, st.CustomFaceJson).Forget();
    }

    private void Client_TrySpawnMissingRemote(string playerId, float max, float cur)
    {
        if (IsServer || !networkStarted || Service == null || string.IsNullOrEmpty(playerId)) return;
        if (cur <= 0f || max <= 0f) return; // 不生成死亡/无效角色
        if (clientRemoteCharacters != null && clientRemoteCharacters.TryGetValue(playerId, out var existing) && existing) return;

        if (!Service.clientPlayerStatuses.TryGetValue(playerId, out var st) || st == null || !st.IsInGame) return;

        var mySceneId = Service.localPlayerStatus != null ? Service.localPlayerStatus.SceneId : null;
        if (string.IsNullOrEmpty(mySceneId))
            LocalPlayerManager.Instance.ComputeIsInGame(out mySceneId);
        if (!Spectator.AreSameMap(mySceneId, st.SceneId)) return;

        var pos = st.Position;
        var rot = st.Rotation;
        if (!IsFinite(pos) || !IsFinite(rot)) return;

        CreateRemoteCharacter.CreateRemoteCharacterForClient(playerId, pos, rot, st.CustomFaceJson).Forget();
    }

    private static bool IsFinite(Vector3 value)
    {
        return !(float.IsNaN(value.x) || float.IsNaN(value.y) || float.IsNaN(value.z) ||
                 float.IsInfinity(value.x) || float.IsInfinity(value.y) || float.IsInfinity(value.z));
    }

    private static bool IsFinite(Quaternion value)
    {
        return !(float.IsNaN(value.x) || float.IsNaN(value.y) || float.IsNaN(value.z) || float.IsNaN(value.w) ||
                 float.IsInfinity(value.x) || float.IsInfinity(value.y) || float.IsInfinity(value.z) || float.IsInfinity(value.w));
    }

    public void ForceRemoteOnDead(CharacterMainControl cmc)
    {
        if (cmc == null || cmc == CharacterMainControl.Main) return;

        var h = cmc.Health;
        if (h == null) return;

        if (cmc.Health.CurrentHealth <= 0)
        {
            GameObject.Destroy(cmc.gameObject);
        }

    }

    private void EnsureRemoteDeathState(CharacterMainControl cmc, Health h, float cur)
    {
        if (cmc == null || h == null) return;
        if (cmc == CharacterMainControl.Main) return; // 自己的死亡流程由本地逻辑处理

        var id = cmc.GetInstanceID();

        if(cur <= 0)
        {
            GameObject.Destroy(cmc.gameObject);
        }

    }

  
    private static bool ShouldShowHealthBar(Health h)
    {
        return h && !IsVehicleHealth(h);
    }

    public static bool IsVehicleHealth(Health h)
    {
        if (!h)
            return false;

        try
        {
            var cmc = h.TryGetCharacter();
            return cmc && cmc.isVehicle;
        }
        catch
        {
            return false;
        }
    }

    public static void SuppressHealthBar(Health h)
    {
        if (!h)
            return;

        try
        {
            h.showHealthBar = false;
        }
        catch
        {
        }

        try
        {
            var manager = HealthBarManager.Instance;
            if (manager == null)
                return;

            var getActive = AccessTools.DeclaredMethod(typeof(HealthBarManager), "GetActiveHealthBar", new[] { typeof(Health) });
            var healthBar = getActive?.Invoke(manager, new object[] { h }) as HealthBar;
            if (healthBar == null)
                return;

            var release = AccessTools.DeclaredMethod(typeof(HealthBar), "Release");
            release?.Invoke(healthBar, null);
        }
        catch
        {
        }
    }
}
