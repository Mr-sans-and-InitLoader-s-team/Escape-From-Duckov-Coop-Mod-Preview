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

using Duckov.Scenes;
using Duckov.Utilities;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using System;
using UnityEngine.SceneManagement;

namespace EscapeFromDuckovCoopMod;

public class LocalPlayerManager : MonoBehaviour
{
    public static LocalPlayerManager Instance;

    // —— 外观缓存（避免发空&避免被空覆盖）——
    public string _lastGoodFaceJson;

    public readonly Dictionary<string, (ItemAgent_Gun gun, Transform muzzle)> _gunCacheByShooter = new();

    // 缓存：武器TypeID -> 枪口火Prefab（可能为null）
    public readonly Dictionary<int, GameObject> _muzzleFxCacheByWeaponType = new();

    // weaponTypeId(= Item.TypeID) -> projectile prefab
    public readonly Dictionary<int, Projectile> _projCacheByWeaponType = new();

    // 正在执行“补发死亡”的 OnDead 触发（仅作上下文标记，便于补丁识别来源）
    internal bool _cliInEnsureSelfDeathEmit;

    private bool _cliSelfDeathFired;
    private float _localInvincibleUntil;
    private const float ClientInvincibleDuration = 15f;
    private const float LoadoutSyncRetryDuration = 1.25f;
    private const float LoadoutSyncRetryInterval = 0.50f;
    private float _loadoutSyncUntil;
    private float _nextLoadoutSyncTime;
    private int _loadoutSyncRequestSeq;
    private int _activeSceneHandle;
    private int _activeBuildIndex;
    private string _activeSceneId;
    private int _loggedLoadoutSyncRequestSeq;
    private readonly LoadoutContextTracker _loadoutContext = new();

    private NetService Service => NetService.Instance;
    private bool IsServer => Service != null && Service.IsServer;
    private NetManager netManager => Service?.netManager;
    private NetDataWriter writer => Service?.writer;

    private NetPeer connectedPeer => Service?.connectedPeer;

    //public PlayerStatus LocalPlayerStatus => Service?.localPlayerStatus;
    private bool networkStarted => Service != null && Service.networkStarted;
    private int port => Service?.port ?? 0;
    private Dictionary<NetPeer, GameObject> remoteCharacters => Service?.remoteCharacters;
    private Dictionary<string, GameObject> clientRemoteCharacters => Service?.clientRemoteCharacters;

    public void Init()
    {
        Instance = this;
    }

    public void InitializeLocalPlayer()
    {
        _loadoutContext.Update(false, null, null);
        var bool1 = ComputeIsInGame(out var ids);
        var selfId = Service != null
            ? Service.GetSelfNetworkId()
            : (IsServer ? $"Host:{port}" : $"Client:{Guid.NewGuid().ToString().Substring(0, 8)}");

        var resolvedName = Service != null ? Service.ResolveLocalPlayerName() : (IsServer ? "Host" : "Client");
        var steamName = Service != null ? Service.ResolveLocalSteamName() : string.Empty;

        Service.localPlayerStatus = new PlayerStatus
        {
            EndPoint = selfId,
            PlayerName = resolvedName,
            SteamName = steamName,
            Latency = 0,
            IsInGame = bool1,
            LastIsInGame = bool1,
            Position = Vector3.zero,
            Rotation = Quaternion.identity,
            SceneId = ids,
            CustomFaceJson = CustomFace.LoadLocalCustomFaceJson(),
        };
        _localInvincibleUntil = 0f;
        RequestFullLoadoutSync(LoadoutSyncRetryDuration);
    }

    public bool IsLocalInvincible()
    {
        return Time.time < _localInvincibleUntil;
    }

    public bool ComputeIsInGame(out string sceneId)
    {
        sceneId = null;

        // 1) LevelManager/主角存在才算“进了关卡”
        var lm = LevelManager.Instance;
        if (lm == null || lm.MainCharacter == null)
        {
            return false;
        }

        // 2) 优先尝试从 MultiSceneCore 的“当前子场景”取 id
        //    注意：不要用 MultiSceneCore.SceneInfo，它是根据 core 自己所在的主场景算的！
        try
        {
            var core = MultiSceneCore.Instance;
            if (core != null)
            {
                // 反编译环境下常见：sub scene 的 id 就是 SubSceneEntry.sceneID
                // 这里用“当前激活子场景”的 BuildIndex 反查 ID，或直接通过 ActiveSubScene 名称兜底。
                var active = SceneManager.GetActiveScene();
                if (active.IsValid())
                {
                    // 通过 buildIndex -> SceneInfoCollection 查询 ID（能查到的话）
                    var buildIndex = active.buildIndex;
                    if (active.handle != _activeSceneHandle || buildIndex != _activeBuildIndex || string.IsNullOrEmpty(_activeSceneId))
                    {
                        _activeSceneId = SceneInfoCollection.GetSceneID(buildIndex);
                        _activeSceneHandle = active.handle;
                        _activeBuildIndex = buildIndex;
                    }
                    sceneId = string.IsNullOrEmpty(_activeSceneId) ? active.name : _activeSceneId;
                }
            }
        }
        catch
        {
            /* 忽略反射/反编译异常 */
        }

        // 3) 如果还是没拿到，尝试识别 Base
        if (string.IsNullOrEmpty(sceneId))
            // Base 作为“家/大厅”，仍视为在游戏里，并归一成固定ID，便于双方比对
            // （常规工程里 Base 的常量是 "Base"）
        {
            sceneId = SceneInfoCollection.BaseSceneID; // "Base"
        }

        // 4) 只要有一个非空 sceneId，就认为“在游戏中”
        return !string.IsNullOrEmpty(sceneId);
    }

    public List<EquipmentSyncData> GetLocalEquipment()
    {
        var equipmentList = new List<EquipmentSyncData>();
        var equipmentController = CharacterMainControl.Main?.EquipmentController;
        if (equipmentController == null)
        {
            return equipmentList;
        }

        var slotNames = new[] { "armorSlot", "helmatSlot", "faceMaskSlot", "backpackSlot", "headsetSlot" };
        var slotHashes = new[]
        {
            CharacterEquipmentController.armorHash, CharacterEquipmentController.helmatHash, CharacterEquipmentController.faceMaskHash,
            CharacterEquipmentController.backpackHash, CharacterEquipmentController.headsetHash
        };

        for (var i = 0; i < slotNames.Length; i++)
        {
            try
            {
                var slotField = Traverse.Create(equipmentController).Field<Slot>(slotNames[i]);
                if (slotField.Value == null)
                {
                    continue;
                }

                var slot = slotField.Value;
                var itemId = slot?.Content != null ? slot.Content.TypeID.ToString() : "";
                equipmentList.Add(new EquipmentSyncData { SlotHash = slotHashes[i], ItemId = itemId });
            }
            catch (Exception ex)
            {
                Debug.LogError($"获取槽位 {slotNames[i]} 时发生错误: {ex.Message}");
            }
        }

        return equipmentList;
    }

    public List<WeaponSyncData> GetLocalWeapons()
    {
        var weaponList = new List<WeaponSyncData>();
        var mainControl = CharacterMainControl.Main;
        if (mainControl == null)
        {
            return weaponList;
        }

        try
        {
            var rangedWeapon = mainControl.GetGun();
            weaponList.Add(new WeaponSyncData
            {
                SlotHash = (int)HandheldSocketTypes.normalHandheld,
                ItemId = rangedWeapon != null ? rangedWeapon.Item.TypeID.ToString() : "",
                Snapshot = rangedWeapon != null ? ItemTool.MakeSnapshot(rangedWeapon.Item) : default
            });

            var meleeWeapon = mainControl.GetMeleeWeapon();
            weaponList.Add(new WeaponSyncData
            {
                SlotHash = (int)HandheldSocketTypes.meleeWeapon,
                ItemId = meleeWeapon != null ? meleeWeapon.Item.TypeID.ToString() : "",
                Snapshot = meleeWeapon != null ? ItemTool.MakeSnapshot(meleeWeapon.Item) : default
            });
        }
        catch (Exception ex)
        {
            Debug.LogError($"获取本地武器数据时发生错误: {ex.Message}");
        }

        return weaponList;
    }

    public void Main_OnHoldAgentChanged(DuckovItemAgent obj)
    {
        if (obj == null)
        {
            return;
        }

        var itemId = obj.Item?.TypeID.ToString() ?? "";
        var slotHash = obj.handheldSocket;

        // 这里用实际在手里的组件来判定是不是“枪/弓”
        var gunAgent = obj as ItemAgent_Gun;
        if (gunAgent != null)
        {
            int typeId;
            if (int.TryParse(itemId, out typeId))
            {
                // 从在手的 Agent 读取设置，比从 ItemSetting_XXX 猜更稳（弓也适用）
                var setting = gunAgent.GunItemSetting; // 弓也会挂在这（反编译看得到）
                var pfb = setting != null && setting.bulletPfb != null
                    ? setting.bulletPfb
                    : GameplayDataSettings.Prefabs.DefaultBullet;

                _projCacheByWeaponType[typeId] = pfb;
                _muzzleFxCacheByWeaponType[typeId] = setting != null ? setting.muzzleFxPfb : null;
            }
        }

        // 原有：发送玩家手持武器变更（保持不变）
        var weaponData = new WeaponSyncData
        {
            SlotHash = (int)slotHash,
            ItemId = itemId,
            Snapshot = obj.Item ? ItemTool.MakeSnapshot(obj.Item) : default
        };
        SendLocalPlayerStatus.Instance.SendWeaponUpdate(weaponData);
    }

    public void SendWeaponAttachmentSnapshot(Item weapon, int slotHash)
    {
        var service = NetService.Instance;
        if (service == null || !service.networkStarted) return;
        if (weapon == null || slotHash == 0) return;

        var data = new WeaponSyncData
        {
            SlotHash = slotHash,
            ItemId = weapon.TypeID.ToString(),
            Snapshot = ItemTool.MakeSnapshot(weapon)
        };

        SendLocalPlayerStatus.Instance?.SendWeaponUpdate(data);
    }

    public void ModBehaviour_onSlotContentChanged(Slot obj)
    {
        if (!networkStarted || Service.localPlayerStatus == null || !Service.localPlayerStatus.IsInGame)
        {
            return;
        }

        if (obj == null)
        {
            return;
        }

        var itemId1 = "";
        if (obj.Content != null)
        {
            itemId1 = obj.Content.TypeID.ToString();
        }

        //联机项目早期做出来的
        var slotHash1 = obj.GetHashCode();
        if (obj.Key == "Helmat")
        {
            slotHash1 = 200;
        }

        if (obj.Key == "Armor")
        {
            slotHash1 = 100;
        }

        if (obj.Key == "FaceMask")
        {
            slotHash1 = 300;
        }

        if (obj.Key == "Backpack")
        {
            slotHash1 = 400;
        }

        if (obj.Key == "Head")
        {
            slotHash1 = 500;
        }

        var equipmentData1 = new EquipmentSyncData { SlotHash = slotHash1, ItemId = itemId1 };
        SendLocalPlayerStatus.Instance.SendEquipmentUpdate(equipmentData1);
    }

    public void UpdatePlayerStatuses()
    {
        if (netManager == null || !netManager.IsRunning || Service.localPlayerStatus == null)
        {
            return;
        }

        var bool1 = ComputeIsInGame(out var ids);
        var currentIsInGame = bool1;
        var levelManager = LevelManager.Instance;
        var loadoutContextChanged = _loadoutContext.Update(currentIsInGame, ids, levelManager != null ? levelManager.MainCharacter : null);
        Service.localPlayerStatus.SceneId = ids;

        if (Service.localPlayerStatus.IsInGame != currentIsInGame || loadoutContextChanged)
        {
            Service.localPlayerStatus.IsInGame = currentIsInGame;
            Service.localPlayerStatus.LastIsInGame = currentIsInGame;

            if (levelManager != null && levelManager.MainCharacter != null)
            {
                Service.localPlayerStatus.Position = levelManager.MainCharacter.transform.position;
                Service.localPlayerStatus.Rotation = levelManager.MainCharacter.modelRoot.transform.rotation;
                Service.localPlayerStatus.CustomFaceJson = CustomFace.LoadLocalCustomFaceJson();
            }

            if (currentIsInGame && levelManager != null)
                // 不再二次创建本地主角；只做 Scene 就绪上报，由主机撮合同图远端创建
            {
                SceneNet.Instance.TrySendSceneReadyOnce();
                RequestFullLoadoutSync(LoadoutSyncRetryDuration);
            }

            if (currentIsInGame && !IsServer)
            {
                _localInvincibleUntil = Time.time + ClientInvincibleDuration;
            }


            if (!IsServer)
            {
                Send_ClientStatus.Instance.SendClientStatusUpdate();
            }
            else
            {
                SendLocalPlayerStatus.Instance.SendPlayerStatusUpdate();
            }
        }
        else if (currentIsInGame && levelManager != null && levelManager.MainCharacter != null)
        {
            Service.localPlayerStatus.Position = levelManager.MainCharacter.transform.position;
            Service.localPlayerStatus.Rotation = levelManager.MainCharacter.modelRoot.transform.rotation;
        }

        if (currentIsInGame)
        {
            var face = CustomFace.PollLocalFace();
            var faceChanged = Service.localPlayerStatus.CustomFaceJson != face;
            Service.localPlayerStatus.CustomFaceJson = face;
            var steamName = Service.PollLocalSteamName();
            Service.localPlayerStatus.SteamName = steamName;
            if (!string.IsNullOrEmpty(steamName))
                Service.localPlayerStatus.PlayerName = steamName;
            if (faceChanged)
            {
                if (IsServer) SendLocalPlayerStatus.Instance.SendPlayerStatusUpdate();
                else Send_ClientStatus.Instance.SendClientStatusUpdate();
            }
        }

        TickPendingLoadoutSync();
    }

    public void RequestFullLoadoutSync(float retrySeconds = LoadoutSyncRetryDuration)
    {
        if (!networkStarted || Service?.localPlayerStatus == null)
            return;

        var now = Time.unscaledTime;
        var until = now + Mathf.Max(0.1f, retrySeconds);
        if (until > _loadoutSyncUntil)
        {
            _loadoutSyncUntil = until;
            _loadoutSyncRequestSeq++;
        }

        _nextLoadoutSyncTime = 0f;
    }

    private void TickPendingLoadoutSync()
    {
        if (!networkStarted || Service?.localPlayerStatus == null)
            return;

        var now = Time.unscaledTime;
        if (now > _loadoutSyncUntil || now < _nextLoadoutSyncTime)
            return;

        _nextLoadoutSyncTime = now + LoadoutSyncRetryInterval;
        SendFullLoadoutSnapshot();
    }

    public void SendFullLoadoutSnapshot()
    {
        if (!networkStarted || Service?.localPlayerStatus == null || SendLocalPlayerStatus.Instance == null)
            return;

        if (CharacterMainControl.Main == null)
            return;

        var equipment = GetLocalEquipment();
        var weapons = GetLocalWeapons();

        Service.localPlayerStatus.EquipmentList = equipment;
        Service.localPlayerStatus.WeaponList = weapons;

        if (!IsServer && Send_ClientStatus.Instance != null)
            Send_ClientStatus.Instance.SendClientStatusUpdate();

        for (var i = 0; i < equipment.Count; i++)
            SendLocalPlayerStatus.Instance.SendEquipmentUpdate(equipment[i]);

        for (var i = 0; i < weapons.Count; i++)
            SendLocalPlayerStatus.Instance.SendWeaponUpdate(weapons[i]);

        if (_loggedLoadoutSyncRequestSeq != _loadoutSyncRequestSeq)
        {
            _loggedLoadoutSyncRequestSeq = _loadoutSyncRequestSeq;
            CoopPerfLog.AppendEvent("loadout",
                $"sync player={Service.localPlayerStatus.EndPoint} equipment={equipment.Count} weapons={weapons.Count} inGame={Service.localPlayerStatus.IsInGame}");
        }
    }

    public bool IsAlive(CharacterMainControl cmc)
    {
        if (!cmc)
        {
            return false;
        }

        try
        {
            return cmc.Health != null && cmc.Health.CurrentHealth > 0.0001f && !RescueSession.IsBody(cmc);
        }
        catch
        {
            return false;
        }
    }
    public void Client_EnsureSelfDeathEvent(Health h, CharacterMainControl cmc)
    {
        if (!h || !cmc)
        {
            return;
        }

        var cur = 1f;
        try
        {
            cur = h.CurrentHealth;
        }
        catch
        {
        }

        // 血量 > 0 ：视为复活/回血，清空所有“本轮死亡”相关标记
        if (cur > 1e-3f)
        {
            _cliSelfDeathFired = false;
            _cliInEnsureSelfDeathEmit = false; //清上下文
            return;
        }

        // 防重入：本地本轮只补发一次 OnDead
        if (!h.IsDead) return;
        if (_cliSelfDeathFired)
        {
            return;
        }

        try
        {
            var di = new DamageInfo
            {
                isFromBuffOrEffect = false,
                damageValue = 0f,
                finalDamage = 0f,
                damagePoint = cmc.transform.position,
                damageNormal = Vector3.up,
                fromCharacter = null
            };

            // 标记：这次 OnDead 来源于“补发”
            _cliInEnsureSelfDeathEmit = true;

            // 关键：补发死亡事件 -> 触发 CharacterMainControl.OnDead(.)
            h.OnDeadEvent?.Invoke(di);

            _cliSelfDeathFired = true;
        }
        finally
        {
            _cliInEnsureSelfDeathEmit = false; // 收尾
        }
    }

    public void UpdateRemoteCharacters()
    {
        if (IsServer)
        {
            foreach (var kvp in remoteCharacters)
            {
                var go = kvp.Value;
                if (!go)
                {
                    continue;
                }

                RPCPlayer.AttachPlayerPositionInterpolator(go); // 确保有组件；具体位置更新由 NetInterpolator 驱动
            }
        }
        else
        {
            foreach (var kvp in clientRemoteCharacters)
            {
                var go = kvp.Value;
                if (!go)
                {
                    continue;
                }

                RPCPlayer.AttachPlayerPositionInterpolator(go);
            }
        }
    }
}

public class PlayerStatus
{
    internal AITraffic AiTraffic;
    internal bool SupportsPackedAi;
    internal int BestDirectPing;
    internal PlayerPoseRelay PoseRelay;
    public string SceneId;
    private NetService Service => NetService.Instance;

    public int Latency { get; set; }
    public bool IsInGame { get; set; }
    public string EndPoint { get; set; }
    public string PlayerName { get; set; }
    public string SteamName { get; set; }
    public bool LastIsInGame { get; set; }
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; }
    public Vector3 Velocity { get; set; }
    public string SpectatingPlayerId { get; set; }
    public string CustomFaceJson { get; set; }
    public List<EquipmentSyncData> EquipmentList { get; set; } = new();
    public List<WeaponSyncData> WeaponList { get; set; } = new();
}
