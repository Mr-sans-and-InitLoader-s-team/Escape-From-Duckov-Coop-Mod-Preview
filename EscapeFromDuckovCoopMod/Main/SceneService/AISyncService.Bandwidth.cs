using System;
using System.Collections.Generic;

namespace EscapeFromDuckovCoopMod;

public sealed partial class AISyncService
{
    private const int ReliableBacklog = 16;
    // Each observer keeps its own last transmitted pose.
    private readonly Dictionary<NetPeer, Dictionary<int, (AIStateUpdateRpc State, bool Moving)>> _distantStates = new();
    private readonly Dictionary<NetPeer, List<AIStateUpdateRpc>> _frameStates = new();
    private float _reliablePriorityUntil;

    internal bool MergeRepeatedUpdates => Settings.LowBandwidthMode || Time.unscaledTime < _reliablePriorityUntil;

    private void CheckReliableBacklog(float now)
    {
        // Health and death use the ordered queue. Leave it room to drain on a saturated host uplink.
        if (Settings.LowBandwidthMode) return;
        // Wait for latency to recover before resuming full traffic, or the queue immediately fills again.
        var excessPing = now < _reliablePriorityUntil ? 40 : 80;
        foreach (var pair in Service.playerStatuses)
        {
            var queued = Service.netManager.GetReliableQueueLength(pair.Key);
            var player = pair.Value;
            if (queued < 0 || player == null) continue;

            // The send queue excludes packets already waiting for an acknowledgement.
            var ping = pair.Key.Ping;
            if (ping > 0 && (player.BestDirectPing == 0 || ping < player.BestDirectPing))
                player.BestDirectPing = ping;
            if (queued >= ReliableBacklog || player.BestDirectPing > 0 && ping >= player.BestDirectPing + excessPing)
                _reliablePriorityUntil = now + 8f;
        }
    }

    private void QueueFrameState(NetPeer peer, in AIStateUpdateRpc state)
    {
        if (!_frameStates.TryGetValue(peer, out var states)) _frameStates[peer] = states = new(AIStateBatchRpc.Limit);
        states.Add(state);
        if (states.Count == AIStateBatchRpc.Limit) SendFrameStates(peer, states);
    }

    private static void SendFrameStates(NetPeer peer, List<AIStateUpdateRpc> states)
    {
        if (states.Count == 0) return;
        var writer = RpcWriterPool.Rent();
        try
        {
            writer.Put((byte)Op.AI_STATE_BATCH);
            new AIStateBatchRpc { States = states }.Serialize(writer);
            peer.Send(writer, DeliveryMethod.Unreliable);
            AITraffic.RecordState(peer, writer.Length, states.Count);
        }
        finally
        {
            states.Clear();
            RpcWriterPool.Return(writer);
        }
    }

    private void ForgetDistantState(int id)
    {
        foreach (var poses in _distantStates.Values) poses.Remove(id);
    }

    private bool CanReduceDistantState(AISyncEntry entry, in AIStateUpdateRpc state)
    {
        var ai = entry.Controller;
        if (!ai || state.IsAttacking || state.IsDashing ||
            entry.Status != AIStatus.Active || entry.IsVehicle || entry.Team == Teams.player) return false;

        return IsOrdinaryEnemy(entry, ai.CharacterMainControl);
    }

    private bool IsOrdinaryEnemy(AISyncEntry entry, CharacterMainControl character)
    {
        var key = entry.CharacterPresetKey;
        return character && !character.isVehicle && character.characterPreset &&
               !character.isBossCharacter && !character.characterPreset.isBoss &&
               !string.IsNullOrEmpty(key) && key.IndexOf("Boss", StringComparison.OrdinalIgnoreCase) < 0 &&
               !IsForceSpawnModel(entry.ModelName) && !HasNativeArea(key);
    }

    private bool DeferDistantState(NetPeer peer, PlayerStatus player, AICharacterController ai, in AIStateUpdateRpc state, bool moving)
    {
        var observer = AIObservationAnchor.PeerPosition(peer, player);
        var distanceSq = (observer - state.Position).sqrMagnitude;
        var far = distanceSq > 120f * 120f;
        var crowded = Service.playerStatuses.Count > 1;
        // A fight across the map may be distant to a bystander, never to its actual target.
        var targeted = ai.searchedEnemy || ai.aimTarget;
        _distantStates.TryGetValue(peer, out var poses);
        if (distanceSq <= (crowded ? 32f * 32f : 60f * 60f) || targeted && (!far || !crowded ||
            ai.searchedEnemy && (ai.searchedEnemy.transform.position - observer).sqrMagnitude <= 60f * 60f ||
            ai.aimTarget && (ai.aimTarget.position - observer).sqrMagnitude <= 60f * 60f))
        {
            poses?.Remove(state.Id);
            return false;
        }

        if (poses == null) _distantStates[peer] = poses = new();
        var distantGroup = far && crowded;
        if (poses.TryGetValue(state.Id, out var previous) && (moving == previous.Moving || distantGroup))
        {
            var last = previous.State;
            var interval = far ? 0.15f : 0.1f;
            if (distantGroup || peer.Ping >= 150 || Service.netManager.GetReliableQueueLength(peer) >= ReliableBacklog)
                interval = far ? 0.2f : 0.15f;
            if (!moving) interval = far ? 0.25f : 0.2f;
            if (state.Timestamp - last.Timestamp < interval &&
                state.CurrentHealth == last.CurrentHealth && state.ActiveWeaponTypeId == last.ActiveWeaponTypeId &&
                state.StateHash == last.StateHash && state.GunReady == last.GunReady &&
                state.HandState == last.HandState && state.RightHandOut == last.RightHandOut &&
                (state.Position - last.Position).sqrMagnitude <= (distantGroup ? 1.5f * 1.5f : moving ? 1f : 0.0001f) &&
                Quaternion.Angle(state.Rotation, last.Rotation) < (distantGroup ? 20f : far ? 12f : 8f))
                return true;
        }

        poses[state.Id] = (state, moving);
        return false;
    }
}
