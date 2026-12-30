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
using System;
using System.Collections.Generic;

namespace EscapeFromDuckovCoopMod;

public class SendLocalPlayerStatus : MonoBehaviour
{
    public static SendLocalPlayerStatus Instance;

    private NetService Service => NetService.Instance;
    private bool IsServer => Service != null && Service.IsServer;
    private NetManager netManager => Service?.netManager;
    private NetDataWriter writer => Service?.writer;
    private NetPeer connectedPeer => Service?.connectedPeer;
    private PlayerStatus localPlayerStatus => Service?.localPlayerStatus;
    private bool networkStarted => Service != null && Service.networkStarted;
    private Dictionary<NetPeer, PlayerStatus> playerStatuses => Service?.playerStatuses;
    private Vector3 _lastSentPosition;
    private double _lastSentTime;
    private int _lastPlayerStatusSignature;
    private bool _hasLastPlayerStatusSignature;
    private float _nextVehiclePositionLogTime;

    public void Init()
    {
        Instance = this;
    }

    public void SendPlayerStatusUpdate()
    {
        if (!IsServer) return;

        if(LevelManager.Instance == null || MultiSceneCore.Instance == null) return;

        var statuses = new List<PlayerStatusPayload>();

        var localEquipment = LocalPlayerManager.Instance.GetLocalEquipment();
        var localWeapons = LocalPlayerManager.Instance.GetLocalWeapons();
        var localSteamName = Service.ResolveLocalSteamName();
        localPlayerStatus.SteamName = localSteamName;
        if (!string.IsNullOrEmpty(localSteamName))
            localPlayerStatus.PlayerName = localSteamName;
        localPlayerStatus.EquipmentList = localEquipment;
        localPlayerStatus.WeaponList = localWeapons;

        statuses.Add(new PlayerStatusPayload
        {
            PlayerId = localPlayerStatus.EndPoint,
            PlayerName = localPlayerStatus.PlayerName,
            SteamName = localPlayerStatus.SteamName,
            Latency = 0,
            IsInGame = localPlayerStatus.IsInGame,
            Position = localPlayerStatus.Position,
            Rotation = localPlayerStatus.Rotation,
            SceneId = localPlayerStatus.SceneId,
            CustomFaceJson = localPlayerStatus.CustomFaceJson,
            Equipment = localEquipment.ToArray(),
            Weapons = localWeapons.ToArray()
        });

        foreach (var kvp in playerStatuses)
        {
            var st = kvp.Value;
            if (st == null) continue;

            var equipmentList = st.EquipmentList ?? new List<EquipmentSyncData>();
            var weaponList = st.WeaponList ?? new List<WeaponSyncData>();

            statuses.Add(new PlayerStatusPayload
            {
                PlayerId = st.EndPoint,
                PlayerName = st.PlayerName,
                SteamName = st.SteamName,
                Latency = st.Latency,
                IsInGame = st.IsInGame,
                Position = st.Position,
                Rotation = st.Rotation,
                SceneId = st.SceneId,
                CustomFaceJson = st.CustomFaceJson,
                Equipment = equipmentList.ToArray(),
                Weapons = weaponList.ToArray()
            });
        }

        var rpc = new PlayerStatusUpdateRpc
        {
            Players = statuses.ToArray()
        };

        var signature = ComputePlayerStatusesSignature(statuses);
        if (_hasLastPlayerStatusSignature && _lastPlayerStatusSignature == signature)
            return;

        _hasLastPlayerStatusSignature = true;
        _lastPlayerStatusSignature = signature;

        CoopTool.SendRpc(in rpc);
    }


    public void SendPositionUpdate()
    {
        if (localPlayerStatus == null || !networkStarted) return;

        var main = CharacterMainControl.Main;
        if (!main) return;

        var source = ResolveLocalControlSource(main);
        if (!source) source = main;

        var tr = source.transform;
        var mr = source.modelRoot ? source.modelRoot.transform : null;

        var pos = tr.position;
        var fwd = mr ? mr.forward : tr.forward;
        if (fwd.sqrMagnitude < 1e-12f) fwd = Vector3.forward;
        var vehicleId = ResolveLocalVehicleId(source, main);

        var now = Time.unscaledTimeAsDouble;
        var vel = Vector3.zero;
        if (_lastSentTime > 0d)
        {
            var dt = now - _lastSentTime;
            if (dt > 1e-6) vel = (pos - _lastSentPosition) / (float)dt;
        }

        _lastSentPosition = pos;
        _lastSentTime = now;

        var rpc = new PlayerPositionUpdateRpc
        {
            EndPoint = localPlayerStatus.EndPoint,
            Position = pos,
            Forward = fwd,
            Velocity = vel,
            Timestamp = now,
            VehicleId = vehicleId,
            SpectatingPlayerId = AIObservationAnchor.SpectatedPlayerId()
        };

        LogVehiclePositionSend(vehicleId, source, pos);
        if (!IsServer || localPlayerStatus.PoseRelay.Send(in rpc)) CoopTool.SendRpc(in rpc);
    }

    public void SendEquipmentUpdate(EquipmentSyncData equipmentData)
    {
        if (localPlayerStatus == null || !networkStarted) return;

        if (localPlayerStatus.EquipmentList == null)
            localPlayerStatus.EquipmentList = new List<EquipmentSyncData>();
        UpsertEquipment(localPlayerStatus.EquipmentList, equipmentData.SlotHash, equipmentData.ItemId ?? string.Empty);

        var rpc = new EquipmentUpdateRpc
        {
            PlayerId = localPlayerStatus.EndPoint,
            SlotHash = equipmentData.SlotHash,
            ItemId = equipmentData.ItemId ?? string.Empty
        };

        CoopTool.SendRpc(in rpc);
    }


    public void SendWeaponUpdate(WeaponSyncData weaponSyncData)
    {
        if (localPlayerStatus == null || !networkStarted) return;

        if (localPlayerStatus.WeaponList == null)
            localPlayerStatus.WeaponList = new List<WeaponSyncData>();
        UpsertWeapon(localPlayerStatus.WeaponList, weaponSyncData.SlotHash, weaponSyncData.ItemId ?? string.Empty, weaponSyncData.Snapshot);

        var rpc = new WeaponUpdateRpc
        {
            PlayerId = localPlayerStatus.EndPoint,
            SlotHash = weaponSyncData.SlotHash,
            ItemId = weaponSyncData.ItemId ?? string.Empty,
            Snapshot = weaponSyncData.Snapshot
        };

        CoopTool.SendRpc(in rpc);
    }

    public void SendAnimationStatus()
    {
        if (!networkStarted) return;

        var mainControl = CharacterMainControl.Main;
        if (mainControl == null) return;

        var source = ResolveLocalControlSource(mainControl);
        if (!source) source = mainControl;

        var anim = ResolveLocalAnimator(source);
        if (anim == null) return;

        var state = anim.GetCurrentAnimatorStateInfo(0);
        var stateHash = state.shortNameHash;
        var normTime = state.normalizedTime;

        var rpc = new PlayerAnimationSyncRpc
        {
            PlayerId = localPlayerStatus?.EndPoint,
            MoveSpeed = anim.GetFloat("MoveSpeed"),
            MoveDirX = anim.GetFloat("MoveDirX"),
            MoveDirY = anim.GetFloat("MoveDirY"),
            IsDashing = anim.GetBool("Dashing"),
            IsAttacking = anim.GetBool("Attack"),
            HandState = anim.GetInteger("HandState"),
            GunReady = anim.GetBool("GunReady"),
            RightHandOut = NativeAnimationParameters.ReadRightHandOut(anim),
            VehicleType = mainControl.ridingVehicleType > 0 ? mainControl.ridingVehicleType : anim.GetInteger("VehicleType"),
            StateHash = stateHash,
            NormTime = normTime
        };

        if (!IsServer || localPlayerStatus == null || localPlayerStatus.PoseRelay.Send(in rpc)) CoopTool.SendRpc(in rpc);
    }

    private static CharacterMainControl ResolveLocalControlSource(CharacterMainControl mainControl)
    {
        var level = LevelManager.Instance;
        var controlling = level != null ? level.ControllingCharacter : null;
        if (controlling != null && controlling != mainControl && controlling.isVehicle)
            return controlling;

        return mainControl;
    }

    private static int ResolveLocalVehicleId(CharacterMainControl source, CharacterMainControl mainControl)
    {
        if (source != null && source.isVehicle)
        {
            var vehicleId = SendLocalVehicleStatus.ResolveVehicleId(source);
            if (vehicleId != 0)
                return vehicleId;
        }

        if (mainControl == null || mainControl.ridingVehicleType <= 0)
            return 0;

        return SendLocalVehicleStatus.FindNearestVehicleId(mainControl.transform.position, 12f);
    }

    private void LogVehiclePositionSend(int vehicleId, CharacterMainControl source, Vector3 position)
    {
        if (vehicleId == 0 || Time.unscaledTime < _nextVehiclePositionLogTime)
            return;

        _nextVehiclePositionLogTime = Time.unscaledTime + 3f;
        CoopPerfLog.AppendEvent(
            "vehicle-pos-send",
            $"role={(IsServer ? "server" : "client")} vehicle={vehicleId} source={(source ? source.name : "null")} pos={position.x:0.0},{position.y:0.0},{position.z:0.0}");
    }

    private static Animator ResolveLocalAnimator(CharacterMainControl mainControl)
    {
        if (mainControl == null)
            return null;

        var model = mainControl.characterModel ? mainControl.characterModel.gameObject : null;
        if (model == null && mainControl.modelRoot)
            model = mainControl.modelRoot.Find("0_CharacterModel_Custom_Template(Clone)")?.gameObject;
        if (model == null)
            return null;

        var magic = model.GetComponent<CharacterAnimationControl_MagicBlend>();
        if (magic != null && magic.animator != null)
            return magic.animator;

        var basic = model.GetComponent<CharacterAnimationControl>();
        if (basic != null && basic.animator != null)
            return basic.animator;

        return model.GetComponentInChildren<Animator>(true);
    }

    private static int ComputePlayerStatusesSignature(List<PlayerStatusPayload> statuses)
    {
        statuses.Sort((a, b) => string.CompareOrdinal(a.PlayerId ?? string.Empty, b.PlayerId ?? string.Empty));

        var hash = new HashCode();
        hash.Add(statuses.Count);

        for (var i = 0; i < statuses.Count; i++)
        {
            var st = statuses[i];
            hash.Add(st.PlayerId ?? string.Empty);
            hash.Add(st.PlayerName ?? string.Empty);
            hash.Add(st.SteamName ?? string.Empty);
            hash.Add(st.Latency);
            hash.Add(st.IsInGame);
            hash.Add(st.Position);
            hash.Add(st.Rotation);
            hash.Add(st.SceneId ?? string.Empty);
            hash.Add(st.CustomFaceJson ?? string.Empty);

            if (st.Equipment != null)
            {
                hash.Add(st.Equipment.Length);
                for (var e = 0; e < st.Equipment.Length; e++)
                {
                    hash.Add(st.Equipment[e].SlotHash);
                    hash.Add(st.Equipment[e].ItemId ?? string.Empty);
                }
            }
            else
            {
                hash.Add(0);
            }

            if (st.Weapons != null)
            {
                hash.Add(st.Weapons.Length);
                for (var w = 0; w < st.Weapons.Length; w++)
                {
                    hash.Add(st.Weapons[w].SlotHash);
                    hash.Add(st.Weapons[w].ItemId ?? string.Empty);
                }
            }
            else
            {
                hash.Add(0);
            }
        }

        return hash.ToHashCode();
    }

    private static void UpsertEquipment(List<EquipmentSyncData> equipment, int slotHash, string itemId)
    {
        for (var i = 0; i < equipment.Count; i++)
        {
            if (equipment[i].SlotHash != slotHash) continue;
            equipment[i].ItemId = itemId;
            return;
        }

        equipment.Add(new EquipmentSyncData { SlotHash = slotHash, ItemId = itemId });
    }

    private static void UpsertWeapon(List<WeaponSyncData> weapons, int slotHash, string itemId, ItemSnapshot snapshot)
    {
        for (var i = 0; i < weapons.Count; i++)
        {
            if (weapons[i].SlotHash != slotHash) continue;
            weapons[i].ItemId = itemId;
            weapons[i].Snapshot = snapshot;
            return;
        }

        weapons.Add(new WeaponSyncData { SlotHash = slotHash, ItemId = itemId, Snapshot = snapshot });
    }
}
