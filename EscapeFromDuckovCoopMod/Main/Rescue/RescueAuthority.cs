using Duckov.Scenes;
using static EscapeFromDuckovCoopMod.RescueAction;
using static EscapeFromDuckovCoopMod.RescuePhase;

namespace EscapeFromDuckovCoopMod;

internal static partial class RescueSession
{
    private static Patient Register(string id)
    {
        if (!Players.TryGetValue(id, out var player))
        {
            player = new Patient { State = new RescueRpc { Action = Snapshot, Target = id, Round = _round } };
            Players.Add(id, player);
        }
        return player;
    }

    internal static void Handle(RpcContext context, RescueRpc msg)
    {
        if (_join == 0 || context.Sender == null || context.Sender.ConnectionState != ConnectionState.Connected) return;
        if (context.IsServer)
        {
            if (!Net.playerStatuses.TryGetValue(context.Sender, out var status) || string.IsNullOrEmpty(status?.EndPoint) ||
                status.EndPoint == Self) return;
            var sender = status.EndPoint;
            if (msg.Action == Join)
            {
                if (!MultiSceneCore.MainScene.HasValue || msg.Target != MultiSceneCore.MainSceneID || !_actor) return;
                if (!Guid.TryParseExact(msg.ReconnectKey, "N", out _)) return;
                var key = context.Sender.SteamId + "/" + msg.ReconnectKey;
                if (!Players.TryGetValue(sender, out var player))
                {
                    // Direct connections can acquire a new UDP port during automatic reconnection.
                    if (DisconnectedPlayers.Remove(key, out player))
                    {
                        player.State.Target = sender;
                        Players.Add(sender, player);
                    }
                    else player = Register(sender);
                    player.ReconnectKey = key;
                }
                CoopTool.SendRpcTo(context.Sender, new RescueRpc { Action = Welcome, Round = _round, Life = msg.Life, Target = sender });
                foreach (var p in Players.Values)
                {
                    var current = p.State;
                    current.Remaining = p.Remaining;
                    CoopTool.SendRpcTo(context.Sender, current);
                }
                var joined = player.State;
                joined.Remaining = player.Remaining;
                CoopTool.SendRpc(joined, context.Sender);
            }
            else if (msg.Round == _round && Players.ContainsKey(sender)) Decide(sender, msg);
            return;
        }

        if (context.Sender != Net.connectedPeer || string.IsNullOrEmpty(msg.Target)) return;
        if (msg.Action == Welcome && msg.Life == _join && msg.Target == Self)
        {
            _round = msg.Round;
            return;
        }
        if (_round == 0 || msg.Round != _round) return;
        if (msg.Action == Leave) Forget(msg.Target);
        if (msg.Action == Snapshot && msg.Loss <= 3 && msg.Phase <= Dead) Apply(msg);
    }

    internal static void Request(RescueAction action, string id)
    {
        if (_round == 0 || !Players.TryGetValue(id, out var p)) return;
        int life = p.State.Life + (_awaitingFall && action == RescueAction.GiveUp ? 1 : 0);
        var message = new RescueRpc { Action = action, Target = id, Round = _round, Life = life };
        if (Net.IsServer) Decide(Self, message);
        else CoopTool.SendRpc(message);
    }

    private static void Publish(RescueRpc state)
    {
        CoopTool.SendRpc(state);
        Apply(state);
    }

    private static void Decide(string sender, RescueRpc request)
    {
        if (!Players.TryGetValue(request.Target, out var p) || request.Life != p.State.Life) return;
        var state = p.State;
        state.Remaining = p.Remaining;
        if (sender == request.Target)
        {
            switch (request.Action)
            {
                case Fall when state.Phase == Standing:
                    state.Phase = state.Loss == 3 ? Dead : Down;
                    state.Life++;
                    state.Remaining = state.Phase == Down ? Seconds : 0;
                    break;
                case RescueAction.GiveUp when state.Phase == Down:
                    Expire(p);
                    return;
                case Kit or FullKit when state.Phase == Standing && state.Loss > 0:
                    state.Loss = (byte)(request.Action == FullKit ? 0 : state.Loss - 1);
                    break;
                default: return;
            }
            Publish(state);
            return;
        }

        if (!p.Downed) return;
        switch (request.Action)
        {
            case Begin:
            case Drag:
                if (!string.IsNullOrEmpty(state.Helper) || !Near(sender, state.Target, 2.25f) ||
                    request.Action == Drag && state.Phase != Down) return;
                foreach (var other in Players.Values)
                    if (other.State.Helper == sender) return;
                state.Helper = sender;
                state.Dragging = request.Action == Drag;
                p.Started = Time.unscaledTime;
                p.Finished = false;
                break;
            case Cancel when !state.Dragging && state.Helper == sender:
            case Release when state.Dragging && state.Helper == sender:
                state.Helper = null;
                state.Dragging = false;
                break;
            case Finish when !state.Dragging && state.Helper == sender:
            case FinishBody when !state.Dragging && state.Helper == sender:
                // A delayed eight-second completion cannot revive an already expired player.
                if ((request.Action == FinishBody) != (state.Phase == Body))
                {
                    state.Helper = null;
                    break;
                }
                // Both the native interact action and the host timer must finish.
                p.Finished = true;
                return;
            default: return;
        }
        Publish(state);
    }

    private static bool Near(string helper, string target, float distance)
    {
        if (!Players.TryGetValue(helper, out var p) || p.State.Phase != Standing) return false;
        var a = Actor(helper);
        var b = Actor(target);
        if (!a || !b || !a.Health || a.Health.IsDead || a.Health.CurrentHealth <= 0 || !a.gameObject.activeInHierarchy ||
            !b.gameObject.activeInHierarchy || (a.transform.position - b.transform.position).sqrMagnitude > distance * distance) return false;
        var scene = Status(helper)?.SceneId;
        return !string.IsNullOrEmpty(scene) && scene == Status(target)?.SceneId;
    }

    private static void Expire(Patient p)
    {
        var state = p.State;
        state.Phase = Body;
        state.Remaining = 0;
        if (state.Dragging || p.Finished) state.Helper = null;
        state.Dragging = false;
        Publish(state);
    }

    private static void HostTick()
    {
        bool allDead = true, hasBody = false;
        foreach (var p in Players.Values)
        {
            if (p.State.Phase == Down && p.Remaining <= 0) Expire(p);
            var s = p.State;
            if (!string.IsNullOrEmpty(s.Helper))
            {
                var elapsed = Time.unscaledTime - p.Started;
                var required = AidSeconds(s.Phase == Body);
                if (!Near(s.Helper, s.Target, s.Dragging ? 4f : 2.5f) || !s.Dragging && elapsed > required + 4)
                {
                    s.Remaining = p.Remaining;
                }
                else if (!s.Dragging && p.Finished && elapsed >= required)
                {
                    s.Phase = Standing;
                    s.Loss++;
                    s.Remaining = 0;
                }
                else
                {
                    allDead = false;
                    continue;
                }
                s.Helper = null;
                s.Dragging = false;
                Publish(s);
            }
            if (s.Phase is Standing or Down) allDead = false;
            if (s.Phase == Body) hasBody = true;
        }
        if (allDead && hasBody) SettleUnrescued();
    }

    internal static void SettleUnrescued()
    {
        foreach (var p in Players.Values)
        {
            if (!p.Downed) continue;
            var s = p.State;
            s.Phase = Dead;
            s.Dragging = false;
            s.Helper = null;
            s.Remaining = 0;
            Publish(s);
        }
    }

    internal static void Disconnected(NetPeer peer)
    {
        if (!Net.IsServer) { Reset(); return; }
        var id = Net.GetPlayerId(peer);
        if (!Players.TryGetValue(id, out var p) || string.IsNullOrEmpty(p.ReconnectKey)) return;
        Forget(id);
        p.State.Helper = null;
        p.State.Dragging = false;
        DisconnectedPlayers[p.ReconnectKey] = p;
        CoopTool.SendRpc(new RescueRpc { Action = Leave, Round = _round, Target = id });
    }

    private static void Forget(string id)
    {
        if (!Players.Remove(id, out var p)) return;
        RescueTargets.Track(id, null);
        RemovePrompt(p);
        RescueFeedback.Mark(id, null, false, false, 0);
        var actor = Actor(id);
        if (actor) RescueMotion.Pose(actor, false, false);
    }
}
