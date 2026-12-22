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

using Duckov.MiniMaps;
using Duckov.Scenes;
using Duckov.Utilities;
using ItemStatsSystem;
using Saves;
using UnityEngine.AI;

namespace EscapeFromDuckovCoopMod;

public static class CreateRemoteCharacter
{
    private static NetService Service => NetService.Instance;
    private static bool IsServer => Service != null && Service.IsServer;
    private static NetManager netManager => Service?.netManager;
    private static NetDataWriter writer => Service?.writer;
    private static NetPeer connectedPeer => Service?.connectedPeer;
    private static PlayerStatus localPlayerStatus => Service?.localPlayerStatus;
    private static bool networkStarted => Service != null && Service.networkStarted;
    private static Dictionary<NetPeer, GameObject> remoteCharacters => Service?.remoteCharacters;
    private static Dictionary<NetPeer, PlayerStatus> playerStatuses => Service?.playerStatuses;
    private static Dictionary<string, GameObject> clientRemoteCharacters => Service?.clientRemoteCharacters;
    private static readonly HashSet<NetPeer> ServerSpawnPending = new();
    private static readonly HashSet<string> ClientSpawnPending = new(StringComparer.Ordinal);

    public static async UniTask<GameObject> CreateRemoteCharacterAsync(NetPeer peer, Vector3 position, Quaternion rotation, string customFaceJson)
    {
        if (SceneLoader.IsSceneLoading || !LevelManager.LevelInited) return null;
        if (remoteCharacters.TryGetValue(peer, out var existing) && existing != null) return existing;
        if (!ServerSpawnPending.Add(peer)) return null;

        Debug.Log(peer + " CreateRemoteCharacterAsync");
        try
        {
            var levelManager = LevelManager.Instance;
            if (levelManager == null || levelManager.MainCharacter == null) return null;

            var itemLoaded = await Coopbase.LoadOrCreateCharacterItemInstance();
            if (!networkStarted || peer.ConnectionState != ConnectionState.Connected || SceneLoader.IsSceneLoading ||
                !LevelManager.LevelInited || LevelManager.Instance != levelManager)
            {
                if (itemLoaded) UnityEngine.Object.Destroy(itemLoaded.gameObject);
                return null;
            }
            var playerP = Traverse.Create(levelManager).Field<CharacterModel>("characterModel").Value;
            var player = await levelManager.CharacterCreator.CreateCharacter(itemLoaded, playerP, position, rotation);
            if (!networkStarted || peer.ConnectionState != ConnectionState.Connected || SceneLoader.IsSceneLoading ||
                !LevelManager.LevelInited || LevelManager.Instance != levelManager)
            {
                if (player) UnityEngine.Object.Destroy(player.gameObject);
                return null;
            }
            var instance = player.gameObject;
            var characterModel = instance.GetComponent<CharacterMainControl>();

            // Traverse.Create(characterModel).Field<Item>("characterItem").Value = itemLoaded;
            characterModel.SetItem(itemLoaded);

            //  cInventory = CharacterMainControl.Main.CharacterItem.Inventory;
            //  Traverse.Create(characterModel.CharacterItem).Field<Inventory>("inventory").Value = cInventory;

            var cmc = instance.GetComponent<CharacterMainControl>();
            COOPManager.StripAllHandItems(cmc);

            var w = new SimplePointOfInterest();

            //cmc.SetTeam(Teams.middle);

            // Debug.Log(peer.EndPoint.ToString() + " CreateRemoteCharacterForClient");
            // 统一设置初始位姿
            instance.transform.SetPositionAndRotation(position, rotation);

            MakeRemotePhysicsPassive(instance);

            CustomFace.StripAllCustomFaceParts(instance);

            if (playerStatuses.TryGetValue(peer, out var latestFace) && !string.IsNullOrEmpty(latestFace.CustomFaceJson))
                customFaceJson = latestFace.CustomFaceJson;
            CustomFace.Client_ApplyFaceIfAvailable(Service.GetPlayerId(peer), instance, customFaceJson);

            if (playerStatuses.TryGetValue(peer, out var st1) && !string.IsNullOrEmpty(st1.PlayerName))
            {
                var playerIcon = Traverse.Create(levelManager).Field<Sprite>("characterMapIcon").Value;
                Color cA = new Color(0f, 1f, 0f, 0.5f);     // 半透明绿

                CreateMapElement(characterModel, cA, playerIcon, st1.PlayerName);
            }
            else
            {
                var playerIcon = Traverse.Create(levelManager).Field<Sprite>("characterMapIcon").Value;
                Color cA = new Color(0f, 1f, 0f, 0.5f);     // 半透明绿

                CreateMapElement(characterModel, cA, playerIcon, "Player");
            }

            try
            {
                var cm = characterModel.characterModel;

                COOPManager.ChangeArmorModel(cm, null);
                COOPManager.ChangeHelmatModel(cm, null);
                COOPManager.ChangeFaceMaskModel(cm, null);
                COOPManager.ChangeBackpackModel(cm, null);
                COOPManager.ChangeHeadsetModel(cm, null);
            }
            catch
            {
            }


            instance.AddComponent<RemoteReplicaTag>();
            var anim = instance.GetComponentInChildren<Animator>(true);
            if (anim)
            {
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.updateMode = AnimatorUpdateMode.Normal;
            }

            var h = instance.GetComponentInChildren<Health>(true);
            if (h) h.autoInit = false; // ★ 阻止 Start()->Init() 把血直接回满
            instance.AddComponent<AutoRequestHealthBar>(); // 你已有就不要重复
            // 主机创建完后立刻挂监听并推一次
            HealthTool.Server_HookOneHealth(peer, instance);
            instance.AddComponent<HostForceHealthBar>();
            if (playerStatuses.TryGetValue(peer, out var nameStatus))
                HealthBarNameDisplay.TryRefreshRemoteCharacter(instance, Service.GetPlayerId(peer), nameStatus.SteamName);

            RPCPlayer.AttachPlayerPositionInterpolator(instance)?.Push(position, rotation);
            RPCPlayer.AttachPlayerAnimationInterpolator(instance); // 先挂上，样本由后续网络包填
            cmc.gameObject.SetActive(false);
            remoteCharacters[peer] = instance;
            cmc.gameObject.SetActive(true);
            instance.AddComponent<BunkerGuestHider>();
            RemoteLoadoutReplay.ForHost(peer, instance);
            ColdBuffSync.ApplyPending(Service.GetPlayerId(peer), cmc);

            COOPManager.FriendlyFire?.OnRemoteCharacterCreated(cmc);
            ModApiEvents.RaisePlayerSpawned(cmc, NetService.Instance?.GetPlayerId(peer), false);

            if (IsServer)
            {
                var distanceField = Traverse.Create(SetActiveByPlayerDistance.Instance).Field<float>("distance");
                var originalDistance = distanceField.Value;
                var hasForceSpawnModel = false;

                foreach (var entry in CoopSyncDatabase.AI.Entries)
                {
                    if (entry == null)
                        continue;

                    if (AISyncService.IsForceSpawnModel(entry.ModelName))
                    {
                        distanceField.Value = 3000f;
                        hasForceSpawnModel = true;
                        break;
                    }
                }

                if (hasForceSpawnModel)
                {
                    UniTask.Void(async () =>
                    {
                        await UniTask.Delay(5000);
                        distanceField.Value = originalDistance;
                    });
                }
                else
                {
                    distanceField.Value = originalDistance;
                }
            }

            return instance;
        }
        finally
        {
            ServerSpawnPending.Remove(peer);
        }
    }

    public static async UniTask CreateRemoteCharacterForClient(string playerId, Vector3 position, Quaternion rotation, string customFaceJson)
    {
        if (SceneLoader.IsSceneLoading || !LevelManager.LevelInited) return;
        if (NetService.Instance.IsSelfId(playerId)) return; // ★ 不给自己创建“远程自己”
        if (clientRemoteCharacters.ContainsKey(playerId) && clientRemoteCharacters[playerId] != null) return;
        if (!ClientSpawnPending.Add(playerId)) return;

        Debug.Log(playerId + " CreateRemoteCharacterForClient");

        try
        {
            var levelManager = LevelManager.Instance;
            if (levelManager == null || levelManager.MainCharacter == null) return;

            var connection = connectedPeer;
            var itemLoaded = await Coopbase.LoadOrCreateCharacterItemInstance();
            if (!networkStarted || connectedPeer != connection || connection?.ConnectionState != ConnectionState.Connected ||
                SceneLoader.IsSceneLoading || !LevelManager.LevelInited || LevelManager.Instance != levelManager ||
                !Service.clientPlayerStatuses.ContainsKey(playerId))
            {
                if (itemLoaded) UnityEngine.Object.Destroy(itemLoaded.gameObject);
                return;
            }
            var playerP = Traverse.Create(levelManager).Field<CharacterModel>("characterModel").Value;
            var player = await levelManager.CharacterCreator.CreateCharacter(itemLoaded, playerP, position, rotation);
            if (!networkStarted || connectedPeer != connection || connection?.ConnectionState != ConnectionState.Connected ||
                SceneLoader.IsSceneLoading || !LevelManager.LevelInited || LevelManager.Instance != levelManager ||
                !Service.clientPlayerStatuses.ContainsKey(playerId))
            {
                if (player) UnityEngine.Object.Destroy(player.gameObject);
                return;
            }
            var instance = player.gameObject;
            var characterModel = instance.GetComponent<CharacterMainControl>();

        // Traverse.Create(characterModel).Field<Item>("characterItem").Value = itemLoaded;
        characterModel.SetItem(itemLoaded);

        var cmc = instance.GetComponent<CharacterMainControl>();
        COOPManager.StripAllHandItems(cmc);

        instance.transform.SetPositionAndRotation(position, rotation);

        var cmc0 = instance.GetComponentInChildren<CharacterMainControl>(true);
        if (cmc0 && cmc0.modelRoot)
        {
            var e = rotation.eulerAngles;
            cmc0.modelRoot.transform.rotation = Quaternion.Euler(0f, e.y, 0f);
        }

        //cmc.SetTeam(Teams.middle);

        MakeRemotePhysicsPassive(instance);
        CustomFace.StripAllCustomFaceParts(instance);

        // 如果入参为空，尽量从已知状态或待应用表拿，再应用（允许为空；为空时后续状态更新会补）
        if (NetService.Instance.clientPlayerStatuses.TryGetValue(playerId, out var currentFace) && !string.IsNullOrEmpty(currentFace.CustomFaceJson))
            customFaceJson = currentFace.CustomFaceJson;
        if (string.IsNullOrEmpty(customFaceJson))
        {
            if (NetService.Instance.clientPlayerStatuses.TryGetValue(playerId, out var st) && !string.IsNullOrEmpty(st.CustomFaceJson))
                customFaceJson = st.CustomFaceJson;
            else if (CustomFace._cliPendingFace.TryGetValue(playerId, out var pending) && !string.IsNullOrEmpty(pending))
                customFaceJson = pending;
        }

        if (NetService.Instance.clientPlayerStatuses.TryGetValue(playerId, out var st1) && !string.IsNullOrEmpty(st1.PlayerName))
        {
            var playerIcon = Traverse.Create(levelManager).Field<Sprite>("characterMapIcon").Value;
            Color cA = new Color(0f, 1f, 0f, 0.5f);     // 半透明绿

            CreateMapElement(characterModel, cA, playerIcon, st1.PlayerName);
        }
        else
        {
            var playerIcon = Traverse.Create(levelManager).Field<Sprite>("characterMapIcon").Value;
            Color cA = new Color(0f, 1f, 0f, 0.5f);     // 半透明绿

            CreateMapElement(characterModel, cA, playerIcon, "Player");
        }
   


        CustomFace.Client_ApplyFaceIfAvailable(playerId, instance, customFaceJson);


        try
        {
            var cm = characterModel.characterModel;

            COOPManager.ChangeArmorModel(cm, null);
            COOPManager.ChangeHelmatModel(cm, null);
            COOPManager.ChangeFaceMaskModel(cm, null);
            COOPManager.ChangeBackpackModel(cm, null);
            COOPManager.ChangeHeadsetModel(cm, null);
        }
        catch
        {
        }

        instance.AddComponent<RemoteReplicaTag>();
        var anim = instance.GetComponentInChildren<Animator>(true);
        if (anim)
        {
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.updateMode = AnimatorUpdateMode.Normal;
        }

        var h = cmc.Health;
        if (h) h.autoInit = false;
        instance.AddComponent<AutoRequestHealthBar>();
        CoopTool.Client_ApplyPendingRemoteIfAny(playerId, instance);
        if (NetService.Instance.clientPlayerStatuses.TryGetValue(playerId, out var nameStatus))
            HealthBarNameDisplay.TryRefreshRemoteCharacter(instance, playerId, nameStatus.SteamName);

        RPCPlayer.AttachPlayerPositionInterpolator(instance)?.Push(position, rotation);
        RPCPlayer.AttachPlayerAnimationInterpolator(instance);
        cmc.gameObject.SetActive(false);
        clientRemoteCharacters[playerId] = instance;
        cmc.gameObject.SetActive(true);
        instance.AddComponent<BunkerGuestHider>();
        RemoteLoadoutReplay.ForClient(playerId, instance);
        ColdBuffSync.ApplyPending(playerId, cmc);

            COOPManager.FriendlyFire?.OnRemoteCharacterCreated(cmc);
            ModApiEvents.RaisePlayerSpawned(cmc, playerId, false);
        }
        finally
        {
            ClientSpawnPending.Remove(playerId);
        }
    }

    private static void MakeRemotePhysicsPassive(GameObject go)
    {
        if (!go) return;

        // 1) 典型运动/导航组件：关掉使其不再自行挪动
        var nma = go.GetComponentInChildren<NavMeshAgent>(true);
        if (nma) nma.enabled = false;

        var cc = go.GetComponentInChildren<CharacterController>(true);
        if (cc) cc.enabled = false; // 命中体积通常有独立 collider，不依赖 CC

        // 2) 刚体改为运动由我们驱动
        var rb = go.GetComponentInChildren<Rigidbody>(true);
        if (rb)
        {
            rb.isKinematic = true;
            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        // 3) 确保 Animator 不做 root motion（动画仍会更新）
        var anim = go.GetComponentInChildren<Animator>(true);
        if (anim) anim.applyRootMotion = false;

        // 其它你项目里会“推进角色”的脚本，可按名称做兜底反射关闭
        foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (!mb) continue;
            var n = mb.GetType().Name;
            // 只关闭明显与移动/导航相关的
            if (n.Contains("Locomotion") || n.Contains("Movement") || n.Contains("Motor"))
            {
                var beh = mb as Behaviour;
                if (beh) beh.enabled = false;
            }
        }
    }

    public static void CreateMapElement(CharacterMainControl mainCharacter,Color color,Sprite characterMapIcon,string Name)
    {
        if (MultiSceneCore.Instance != null)
        {
            SimplePointOfInterest simplePointOfInterest = mainCharacter.gameObject.AddComponent<SimplePointOfInterest>();
            simplePointOfInterest.Color = color;
            simplePointOfInterest.ShadowColor = color;
            simplePointOfInterest.ShadowDistance = 0f;
            simplePointOfInterest.Setup(characterMapIcon, Name, followActiveScene: true);
        }
    }


}
