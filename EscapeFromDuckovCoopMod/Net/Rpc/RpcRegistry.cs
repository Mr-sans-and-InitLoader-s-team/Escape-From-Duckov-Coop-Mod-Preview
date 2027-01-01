using System.Collections.Generic;
using System.Reflection;
using LiteNetLib.Utils;

namespace EscapeFromDuckovCoopMod;

public static class RpcRegistry
{
    private static readonly Dictionary<Op, RpcDescriptor> _byOp = new();
    private static readonly Dictionary<Type, RpcDescriptor> _byType = new();
    private static bool _initialized;

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        Register<PlayerPositionUpdateRpc>(RPCPlayer.HandlePlayerPositionUpdate);
        Register<PlayerAnimationSyncRpc>(RPCPlayer.HandlePlayerAnimationSync);
        Register<ClientStatusUpdateRpc>(RPCPlayer.HandleClientStatusUpdate);
        Register<PlayerStatusUpdateRpc>(RPCPlayer.HandlePlayerStatusUpdate);
        Register<PlayerFriendlyFireStateRpc>(RPCPlayer.HandleFriendlyFireState);
        Register<VehicleTransformSyncRpc>(RPCVehicle.HandleVehicleTransformSync);
        Register<VehicleControlRequestRpc>(RPCVehicle.HandleVehicleControlRequest);
        Register<VehicleControlDecisionRpc>(RPCVehicle.HandleVehicleControlDecision);
        Register<VehicleAuthorityStateRpc>(RPCVehicle.HandleVehicleAuthorityState);
        Register<VehicleItemStateRpc>(RPCVehicle.HandleVehicleItemState);
        Register<EquipmentUpdateRpc>(RPCPlayer.HandleEquipmentUpdate);
        Register<WeaponUpdateRpc>(RPCPlayer.HandleWeaponUpdate);
        Register<WeaponFireRequestRpc>(RPCWeapon.HandleFireRequest);
        Register<WeaponFireEventRpc>(RPCWeapon.HandleFireEvent);
        Register<MeleeSwingRequestRpc>(RPCWeapon.HandleMeleeSwingRequest);
        Register<MeleeSwingBroadcastRpc>(RPCWeapon.HandleMeleeSwingBroadcast);
        Register<PlayerHealthReportRpc>(RPCHealth.HandlePlayerHealthReport);
        Register<RescueRpc>(RescueSession.Handle);
        Register<PlayerHealthBroadcastRpc>(RPCHealth.HandlePlayerHealthBroadcast);
        Register<PlayerDamageForwardRpc>(RPCHealth.HandlePlayerDamageForward);
        Register<PlayerDamageRequestRpc>(RPCHealth.HandlePlayerDamageRequest);
        Register<PlayerBuffReportRpc>(RPCHealth.HandlePlayerBuffReport);
        Register<PlayerBuffBroadcastRpc>(RPCHealth.HandlePlayerBuffBroadcast);
        Register<ChatSendRequestRpc>(RPCChat.HandleChatSend);
        Register<ChatMessageRpc>(RPCChat.HandleChatMessage);
        Register<AudioEventRpc>(RPCAudio.HandleAudioEvent);
        Register<FootstepRpc>(FootstepSync.Handle);
        Register<KazooStateRpc>(KazooSync.Handle);
        Register<SceneVoteStartRpc>(RPCScene.HandleSceneVoteStart);
        Register<TeleporterFlowRpc>(TeleporterTravel.Handle);
        Register<SceneVoteRequestRpc>(RPCScene.HandleSceneVoteRequest);
        Register<SceneReadySetRpc>(RPCScene.HandleSceneReadySet);
        Register<SceneBeginLoadRpc>(RPCScene.HandleSceneBeginLoad);
        Register<SceneSpawnEntryRpc>(TeleporterSpawnEntry.Handle);
        Register<SceneJoinRpc>(LateJoinScene.Handle);
        Register<SceneVoteCancelRpc>(RPCScene.HandleSceneVoteCancel);
        Register<SpectatorForceEndRpc>(RPCScene.HandleSpectatorForceEnd);
        Register<EnvSnapshotRequestRpc>(RPCEnvironment.HandleSnapshotRequest);
        Register<EnvClockStateRpc>(RPCEnvironment.HandleClockState);
        Register<EnvWeatherStateRpc>(RPCEnvironment.HandleWeatherState);
        Register<EnvLootChunkRpc>(RPCEnvironment.HandleLootChunk);
        Register<EnvDoorChunkRpc>(RPCEnvironment.HandleDoorChunk);
        Register<EnvDestructibleStateRpc>(RPCEnvironment.HandleDestructibleState);
        Register<EnvExplosiveOilBarrelStateRpc>(RPCEnvironment.HandleExplosiveOilBarrelState);
        Register<EnvLevelDataBoolRpc>(RPCEnvironment.HandleLevelDataBool);
        Register<EnvLevelDataBoolSnapshotRpc>(LevelDataBoolSnapshot.Apply);
        Register<QuestSpawnerClearedRpc>(QuestSpawnerClearedPatch.Receive);
        Register<StarterLootContextRpc>(PersonalStarterLoot.ReceiveContext);
        Register<DeadLootVisibilityRpc>(CorpseRecovery.ApplyVisibility);
        Register<InteractableFinishRequestRpc>(RPCEnvironment.HandleInteractableFinishRequest);
        Register<LotteryBoxStateRpc>(RPCEnvironment.HandleLotteryBoxState);
        Register<EnvExitSnapshotRequestRpc>(RPCEnvironment.HandleExitSnapshotRequest);
        Register<EnvExitSnapshotRpc>(RPCEnvironment.HandleExitSnapshot);
        Register<EnvDestructibleHealthReportRpc>(RPCEnvironment.HandleDestructibleHealthReport);
        Register<DeadLootSpawnRpc>(RPCLoot.HandleDeadLootSpawn);
        Register<CorpseInventoryRpc>(RPCLoot.HandleCorpseInventory);
        Register<CorpseSpawnRequestRpc>(RPCLoot.HandleCorpseSpawnRequest);
        Register<SharedHomeRpc>(SharedHome.Handle);
        Register<BunkerVisibilityRpc>(BunkerVisibility.Receive);
        Register<HomeVisitRpc>(HomeVisit.Handle);
        Register<LootOpenRequestRpc>(RPCLoot.HandleLootOpenRequest);
        Register<LootStateRpc>(RPCLoot.HandleLootState);
        Register<LootPutRequestRpc>(RPCLoot.HandleLootPutRequest);
        Register<LootTakeRequestRpc>(RPCLoot.HandleLootTakeRequest);
        Register<LootStackRequestRpc>(RPCLoot.HandleLootSplitRequest);
        Register<LootSlotPlugRequestRpc>(RPCLoot.HandleLootSlotPlugRequest);
        Register<LootSlotUnplugRequestRpc>(RPCLoot.HandleLootSlotUnplugRequest);
        Register<LootSlotSnapshotRpc>(RPCLoot.HandleLootSlotSnapshot);
        Register<LootPutOkRpc>(RPCLoot.HandleLootPutOk);
        Register<LootTakeOkRpc>(RPCLoot.HandleLootTakeOk);
        Register<LootDenyRpc>(RPCLoot.HandleLootDeny);
        Register<ItemDropRequestRpc>(RPCItem.HandleDropRequest);
        Register<ItemSpawnRpc>(RPCItem.HandleSpawn);
        Register<ItemPickupRequestRpc>(RPCItem.HandlePickupRequest);
        Register<ItemDespawnRpc>(RPCItem.HandleDespawn);
        Register<ItemDropSnapshotRequestRpc>(RPCItem.HandleDropSnapshotRequest);
        Register<ItemDropSnapshotChunkRpc>(RPCItem.HandleDropSnapshotChunk);
        Register<AISnapshotRequestRpc>(RPCAI.HandleSnapshotRequest);
        Register<AISnapshotChunkRpc>(RPCAI.HandleSnapshotChunk);
        Register<AIActivationRequestRpc>(RPCAI.HandleActivationRequest);
        Register<AISpawnerTriggerRequestRpc>(RPCAI.HandleSpawnerTriggerRequest);
        Register<AIActivationStateRpc>(RPCAI.HandleActivationState);
        Register<AISpawnRpc>(RPCAI.HandleSpawn);
        Register<AIDespawnRpc>(RPCAI.HandleDespawn);
        Register<AIStateUpdateRpc>(RPCAI.HandleStateUpdate);
        Register<AIStateBatchRpc>(AIStateBatchRpc.Handle);
        Register<AIHealthReportRpc>(RPCAI.HandleHealthReport);
        Register<AIHealthBroadcastRpc>(RPCAI.HandleHealthBroadcast);
        Register<AIBuffReportRpc>(RPCAI.HandleBuffReport);
        Register<AIBuffBroadcastRpc>(RPCAI.HandleBuffBroadcast);
        Register<AIPopTextRpc>(RPCAI.HandlePopText);
        Register<AISoundEventRpc>(RPCAI.HandleSoundEvent);
        Register<AIPostSoundRpc>(RPCAI.HandleVoiceSound);
        Register<ModApiMessageRpc>(RPCModApi.HandleModApiMessage);
        Register<ModApiReplayRequestRpc>(RPCModApi.HandleModApiReplayRequest);
        Register<DamageStatsSyncRpc>(RPCDiagnostics.HandleDamageStats);
        Register<DamageStatsReportRpc>(RPCDiagnostics.HandleDamageReport);
    }

    public static void Register<T>(Action<RpcContext, T> handler)
        where T : struct, IRpcMessage
    {
        var type = typeof(T);
        var attr = type.GetCustomAttribute<RpcAttribute>();
        if (attr == null)
            throw new InvalidOperationException($"Rpc message {type.FullName} missing RpcAttribute");

        var descriptor = new RpcDescriptor(
            attr.Op,
            attr.Delivery,
            attr.Direction,
            type,
            (context, reader) =>
            {
                var message = new T();
                message.Deserialize(reader);
                handler(context, message);
            });

        if (_byOp.ContainsKey(attr.Op))
            throw new InvalidOperationException($"Rpc opcode {attr.Op} already registered");

        _byOp[attr.Op] = descriptor;
        _byType[type] = descriptor;
    }

    public static bool TryHandle(Op op, RpcContext context, NetPacketReader reader)
    {
        EnsureInitialized();

        if (!_byOp.TryGetValue(op, out var descriptor))
            return false;

        if (context.IsServer && op != Op.SHARED_HOME && !SharedHomeCompatibility.Allows(context.Sender)) return true;
        descriptor.Invoker(context, reader);
        return true;
    }

    public static RpcDescriptor GetDescriptor<T>() where T : struct, IRpcMessage
    {
        EnsureInitialized();

        var type = typeof(T);
        if (_byType.TryGetValue(type, out var descriptor))
            return descriptor;

        throw new InvalidOperationException($"Rpc message {type.FullName} not registered");
    }

    private static void EnsureInitialized()
    {
        if (!_initialized) Initialize();
    }
}
