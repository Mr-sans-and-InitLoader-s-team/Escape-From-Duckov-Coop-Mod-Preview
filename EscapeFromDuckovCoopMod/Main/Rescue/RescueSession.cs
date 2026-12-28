using Duckov.Scenes;
using static EscapeFromDuckovCoopMod.RescuePhase;

namespace EscapeFromDuckovCoopMod;

internal static partial class RescueSession
{
    internal const float Seconds = 45;
    internal static float AidSeconds(bool expired) => expired ? 16 : 8;

    private sealed class Patient
    {
        internal RescueRpc State;
        internal string ReconnectKey;
        internal float Deadline, Started;
        internal bool Finished;
        internal RescueInteraction Prompt;
        internal bool Downed => State.Phase is Down or Body;
        internal float Remaining => State.Phase == Down ? Mathf.Max(0, Deadline - Time.unscaledTime) : 0;
    }

    private static readonly Dictionary<string, Patient> Players = new();
    private static readonly Dictionary<string, Patient> DisconnectedPlayers = new();
    private static readonly string ReconnectKey = Guid.NewGuid().ToString("N");
    private static NetService Net => NetService.Instance;
    private static string Self => Net.localPlayerStatus.EndPoint;
    private static CharacterMainControl _actor;
    private static Patient _local;
    private static DamageInfo _damage;
    private static int _round, _join;
    private static float _resend;
    private static bool _awaitingFall, _watching, _finalizing, _pendingDeath;
    internal static bool Active => _round != 0 && _local != null && Net?.networkStarted == true &&
        (Net.IsServer ? Players.Count > 1 : Net.connectedPeer?.ConnectionState == ConnectionState.Connected);
    internal static bool LocalDown => _awaitingFall || _local?.Downed == true;
    internal static bool LocalExpired => _local?.State.Phase == Body;
    internal static int LocalLoss => _local?.State.Loss ?? 0;
    internal static bool Protects(Health health) => LocalDown && _actor && _actor == CharacterMainControl.Main && health == _actor.Health;

    internal static bool IsBody(string id) => id != null && Players.TryGetValue(id, out var p) &&
        p.State.Phase is Body or Dead;

    internal static bool IsBody(CharacterMainControl actor)
    {
        if (Players.Count == 0) return false;
        if (actor == _actor) return LocalExpired;
        foreach (var p in Players.Values)
            if (p.State.Phase is Body or Dead && p.State.Target != Self && Actor(p.State.Target) == actor) return true;
        return false;
    }

    private static CharacterMainControl Actor(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (id == Self) return _actor;
        GameObject go = null;
        if (!Net.IsServer) Net.clientRemoteCharacters.TryGetValue(id, out go);
        else if (Net.TryGetPeerByPlayerId(id, out var peer)) Net.remoteCharacters.TryGetValue(peer, out go);
        return go ? go.GetComponent<CharacterMainControl>() : null;
    }

    private static PlayerStatus Status(string id)
    {
        if (id == Self) return Net.localPlayerStatus;
        if (!Net.IsServer) return Net.clientPlayerStatuses.GetValueOrDefault(id);
        return Net.TryGetPeerByPlayerId(id, out var peer) ? Net.playerStatuses[peer] : null;
    }

    internal static void Tick()
    {
        if (Net?.networkStarted != true || SharedHomeEntry.MainMenuSceneActive)
        {
            if (_join != 0) Reset();
            return;
        }
        var level = LevelManager.Instance;
        if (!level || !LevelManager.AfterInit || !MultiSceneCore.Instance || MultiSceneCore.Instance.IsLoading ||
            SceneLoader.IsSceneLoading || string.IsNullOrEmpty(Net.localPlayerStatus?.EndPoint)) return;
        if (!level.IsRaidMap)
        {
            if (_join == 0) return;
            if (level.IsBaseLevel && SharedHome.Guest && !SharedHomeLoadouts.Ready) return;
            Reset();
            var health = level.IsBaseLevel && level.MainCharacter ? level.MainCharacter.Health : null;
            if (health && !health.IsDead && health.CurrentHealth < health.MaxHealth)
                health.SetHealth(health.MaxHealth);
            return;
        }
        var main = CharacterMainControl.Main;
        if (!main || !main.Health) return;
        if (_join == 0)
        {
            _actor = main;
            _join = Guid.NewGuid().GetHashCode() | 1;
            if (Net.IsServer)
            {
                _round = _join;
                _local = Register(Self);
            }
        }
        else if (_actor != main)
        {
            // A map swap during the same raid can recreate the local character.
            ClearPresentation();
            _actor = main;
            if (LocalLoss > 0) RescueMedical.Apply(main, LocalLoss, false);
            if (LocalDown) main.Health.SetHealth(1);
        }
        if (_round == 0)
        {
            if (Time.unscaledTime >= _resend && Net.connectedPeer?.ConnectionState == ConnectionState.Connected)
            {
                _resend = Time.unscaledTime + 2;
                CoopTool.SendRpc(new RescueRpc { Action = RescueAction.Join, Life = _join, Target = MultiSceneCore.MainSceneID, ReconnectKey = ReconnectKey });
            }
            return;
        }

        if (Net.IsServer) HostTick();
        if (_local == null) return;
        if (_pendingDeath)
        {
            if (!main.Health.IsDead) CommitDeath(main.Health);
            _pendingDeath = !main.Health.IsDead;
        }
        if (LocalExpired && !Spectator.Instance._spectatorActive && Time.unscaledTime >= _resend)
        {
            _resend = Time.unscaledTime + 1;
            if (Spectator.Instance.TryEnterSpectatorOnDeath(_damage)) _watching = true;
        }
        if (LocalDown && !LocalExpired && Input.GetKeyDown(KeyCode.C) &&
            MModUI.Instance?.IsChatTyping() != true) GiveUp();

        RescueFeedback.Local(LocalDown, LocalExpired, _awaitingFall ? Seconds : _local.Remaining);
        RescueMotion.UpdateLocal(main, LocalDown, LocalExpired, _local.State.Dragging ? Actor(_local.State.Helper) : null);
        foreach (var pair in Players)
        {
            var id = pair.Key;
            var p = pair.Value;
            if (!p.Downed) continue;
            var actor = Actor(id);
            if (Net.IsServer) RescueTargets.Track(id, actor);
            var expired = p.State.Phase == Body;
            if (actor) RescueMotion.Pose(actor, true, expired);
            if (id == Self) continue;
            RescueFeedback.Mark(id, actor, true, expired, p.Remaining);
            bool allowed = !LocalDown && !main.Health.IsDead && actor && actor.gameObject.activeInHierarchy &&
                Status(id)?.SceneId == Net.localPlayerStatus.SceneId &&
                (string.IsNullOrEmpty(p.State.Helper) || p.State.Helper == Self);
            if (!allowed) RemovePrompt(p);
            else if (!p.Prompt)
                p.Prompt = RescueInteraction.Create(actor, id, expired, p.State.Dragging);
        }
    }

    // Called after armor, difficulty and resistances, before Health.Hurt commits a death.
    internal static bool TryDown(Health health, DamageInfo damage)
    {
        if (_finalizing || !Active || !_actor || health != _actor.Health || health.IsDead || health.MaxHealth <= 0 ||
            _actor != CharacterMainControl.Main || !LevelManager.Instance.IsRaidMap) return false;
        _damage = damage;
        RaidItemRecovery.Discard();
        if (LocalLoss == 3)
        {
            Request(RescueAction.Fall, Self);
            return false;
        }
        health.SetHealth(1);
        _awaitingFall = true;
        Request(RescueAction.Fall, Self);
        return true;
    }

    internal static void GiveUp()
    {
        if (LocalDown && !LocalExpired) Request(RescueAction.GiveUp, Self);
    }

    internal static bool Repair(bool full)
    {
        if (!Active || LocalDown || LocalLoss <= 0 || !_actor || _actor.Health.IsDead) return false;
        Request(full ? RescueAction.FullKit : RescueAction.Kit, Self);
        if (!Net.IsServer)
        {
            // Health and item use are owner-authoritative. Apply before the native heal clamps to MaxHealth.
            _local.State.Loss = (byte)(full ? 0 : LocalLoss - 1);
            RescueMedical.Apply(_actor, LocalLoss, false);
        }
        return true;
    }

    private static void Apply(RescueRpc state)
    {
        var id = state.Target;
        var p = Register(id);
        var previous = p.State;
        bool local = id == Self;
        if (local) _local = p;
        p.State = state;
        p.Deadline = Time.unscaledTime + state.Remaining;
        if (state.Phase != previous.Phase || state.Dragging != previous.Dragging)
        {
            if (state.Phase == Body && p.Prompt && p.Prompt.Interacting && !previous.Dragging)
                p.Prompt.ExtendToRevival();
            else RemovePrompt(p);
        }
        if (previous.Helper == Self && state.Helper != Self) RemovePrompt(p);
        var actor = Actor(id);
        if (Net.IsServer) RescueTargets.Track(id, p.Downed ? actor : null);
        bool revived = previous.Phase is Down or Body && state.Phase == Standing;
        if (local)
        {
            _awaitingFall = false;
            if (state.Phase != Body) StopWatching();
            if (revived || state.Loss != previous.Loss)
                RescueMedical.Apply(actor, state.Loss, revived);
            if (p.Downed && actor && actor.Health && !actor.Health.IsDead) actor.Health.SetHealth(1);
            if (state.Phase == Body && !_watching)
                _watching = Spectator.Instance.TryEnterSpectatorOnDeath(_damage);
        }
        if (state.Phase == previous.Phase) return;
        if (!p.Downed && actor) RescueMotion.Pose(actor, false, false);
        string kind = state.Phase switch { Down => "down", Body => "expired", Dead => "dead", _ => "revived" };
        RescueFeedback.Event(id, Status(id)?.PlayerName ?? id, actor, local, kind);
        CoopSessionLog.Write("Rescue", $"player={id} phase={state.Phase} life={state.Life} loss={state.Loss}");
        if (local && state.Phase == Dead)
        {
            // The fourth hit is already inside Hurt. A wipe can also arrive during a level load.
            _pendingDeath = true;
            if (actor && actor.Health && !actor.Health.IsDead && actor.Health.CurrentHealth > 0)
                CommitDeath(actor.Health);
        }
    }

    private static void CommitDeath(Health health)
    {
        // A team wipe must execute the game's own tomb, equipment, quest and settlement logic exactly once.
        var hit = _damage;
        hit.damageValue = health.MaxHealth + 1;
        hit.ignoreDifficulty = hit.ignoreArmor = true;
        hit.critRate = hit.bleedChance = hit.buffChance = 0;
        hit.damageType = DamageTypes.realDamage;
        hit.elementFactors = new() { new ElementFactor(ElementTypes.physics, 1f) };
        bool invincible = health.Invincible;
        _finalizing = true;
        try { health.SetInvincible(false); health.Hurt(hit); }
        finally { _finalizing = false; if (health) health.SetInvincible(invincible); }
    }

    private static void StopWatching()
    {
        if (!_watching) return;
        _watching = false;
        if (Spectator.Instance)
        {
            Spectator.Instance.EndSpectatorAndShowClosure();
            Spectator.Instance._spectateList.Clear();
        }
        if (_actor && GameCamera.Instance) GameCamera.Instance.SetTarget(_actor);
    }

    private static void RemovePrompt(Patient p)
    {
        if (p.Prompt) p.Prompt.Dismiss();
        p.Prompt = null;
    }

    internal static void Reset()
    {
        _round = _join = 0;
        _resend = 0;
        _awaitingFall = false;
        _pendingDeath = false;
        ClearPresentation();
        RescueTargets.Reset();
        Players.Clear();
        DisconnectedPlayers.Clear();
        _local = null;
        _actor = null;
        _damage = default;
    }

    private static void ClearPresentation()
    {
        StopWatching();
        foreach (var p in Players.Values) RemovePrompt(p);
        RescueMotion.Reset();
        RescueMedical.Reset();
        RescueFeedback.Reset();
    }
}

[HarmonyPatch(typeof(Health), nameof(Health.Hurt))]
internal static class RescueDamageGuard
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(Health __instance) => !RescueSession.Protects(__instance);
}

[HarmonyPatch(typeof(Health), nameof(Health.CurrentHealth), MethodType.Setter)]
internal static class RescueHealthGuard
{
    private static void Prefix(Health __instance, ref float value)
    {
        if (RescueSession.Protects(__instance)) value = 1;
    }
}
