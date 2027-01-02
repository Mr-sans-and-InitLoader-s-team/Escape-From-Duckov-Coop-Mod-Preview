using System.Reflection;
using Duckov.Quests.Tasks;

namespace EscapeFromDuckovCoopMod;

internal static class AiQuestCredit
{
    internal const int MaxEvidence = 64;
    private sealed class Contribution
    {
        internal NetPeer Peer;
        internal CharacterMainControl Attacker;
        internal readonly Dictionary<(int Weapon, bool Headshot), DamageInfo> Hits = new();
    }

    private static readonly Dictionary<int, List<Contribution>> Hits = new();
    private static readonly HashSet<int> Dead = new();
    private static readonly MethodInfo NativeKillTask = AccessTools.Method(typeof(QuestTask_KillCount), "Health_OnDead");
    private static readonly FieldInfo DeathHandlers = AccessTools.Field(typeof(Health), "OnDead");
    private static Health _clientVictim;
    private static DamageInfo[] _clientEvidence;
    [ThreadStatic] private static bool _applying;
    [ThreadStatic] internal static bool ReplayingReplicaDeath;

    internal static void Reset()
    {
        Hits.Clear();
        Dead.Clear();
        _clientVictim = null;
        _clientEvidence = null;
    }

    internal static void CleanupDeaths()
    {
        foreach (var id in Dead) Hits.Remove(id);
        Dead.Clear();
    }

    internal static void Forget(int id)
    {
        Hits.Remove(id);
        Dead.Remove(id);
    }

    internal static void Record(int id, DamageInfo damage)
    {
        var service = NetService.Instance;
        var attacker = damage.fromCharacter;
        if (service == null || !service.IsServer || !attacker || damage.finalDamage <= 0f || Dead.Contains(id)) return;
        NetPeer peer = null;
        if (attacker != CharacterMainControl.Main)
        {
            peer = CoopTool.TryGetPeerForCharacter(attacker);
            if (peer == null) return;
        }
        if (!Hits.TryGetValue(id, out var players)) Hits[id] = players = new();
        // A respawn can replace the character while its connection is still the same.
        var contribution = players.FirstOrDefault(p => p.Peer == peer);
        if (contribution == null)
            players.Add(contribution = new Contribution { Peer = peer });
        contribution.Attacker = attacker;
        var key = (damage.fromWeaponItemID, damage.crit > 0);
        if (contribution.Hits.Count == MaxEvidence && !contribution.Hits.ContainsKey(key))
            contribution.Hits.Remove(contribution.Hits.Keys.First());
        contribution.Hits[key] = damage;
    }

    internal static void Publish(AISyncEntry entry, DamageInfo? death)
    {
        if (death.HasValue) Record(entry.Id, death.Value);
        if (!Dead.Add(entry.Id) || !Hits.TryGetValue(entry.Id, out var players)) return;
        var victim = entry.Controller ? entry.Controller.CharacterMainControl : null;
        foreach (var player in players)
        {
            var peer = player.Peer;
            if (peer == null || peer.ConnectionState != ConnectionState.Connected) continue;
            var killer = death.HasValue && death.Value.fromCharacter == player.Attacker;
            if (SharedHome.Active && !killer) continue;
            var evidence = SharedHome.Active ? null : player.Hits.Values.Select(d => DamageForwardPayload.FromDamageInfo(d)).ToArray();
            var message = new AIHealthBroadcastRpc
            {
                Id = entry.Id, MaxHealth = entry.MaxHealth, CurrentHealth = entry.CurrentHealth,
                BodyArmor = entry.BodyArmor, HeadArmor = entry.HeadArmor, IsDead = true,
                HasDamage = true, Damage = killer ? DamageForwardPayload.FromDamageInfo(death.Value) : evidence[0],
                KillerCredit = killer, AssistCredit = !killer, QuestEvidence = evidence,
                VictimNameKey = victim && victim.characterPreset ? victim.characterPreset.nameKey : string.Empty,
                VictimTeam = victim && victim.Health ? victim.Health.team : entry.Team
            };
            CoopTool.SendRpcTo(peer, in message);
        }
    }

    internal static bool AllowNativeTask(QuestTask_KillCount task, Health victim)
    {
        if (_applying) return true;
        if (victim == _clientVictim && _clientEvidence != null)
        {
            ApplyTask(task, victim, _clientEvidence);
            return false;
        }
        var service = NetService.Instance;
        var character = victim ? victim.TryGetCharacter() : null;
        var controller = character ? character.aiCharacterController : null;
        if (service == null || !service.IsServer || !controller ||
            !CoopSyncDatabase.AI.TryGet(controller, out var entry) || !Hits.TryGetValue(entry.Id, out var players)) return true;
        var evidence = players.Where(p => SharedHome.Active || p.Peer == null)
            .SelectMany(p => p.Hits.Values.Select(hit =>
            {
                hit.fromCharacter = p.Attacker;
                return hit;
            })).ToArray();
        if (evidence.Length > 0) ApplyTask(task, victim, evidence);
        return false;
    }

    private static void ApplyTask(QuestTask_KillCount task, Health victim, DamageInfo[] evidence)
    {
        var before = task.GenerateSaveData();
        var previous = _applying;
        try
        {
            _applying = true;
            foreach (var damage in evidence)
            {
                NativeKillTask.Invoke(task, new object[] { victim, damage });
                if (!Equals(before, task.GenerateSaveData())) break;
            }
        }
        finally { _applying = previous; }
    }

    internal static void ApplyClient(Health victim, DamageInfo[] evidence, Action killEvent)
    {
        var previousVictim = _clientVictim;
        var previousEvidence = _clientEvidence;
        try
        {
            _clientVictim = victim;
            _clientEvidence = evidence;
            if (killEvent != null) killEvent();
            else if (DeathHandlers.GetValue(null) is Action<Health, DamageInfo> handlers)
                foreach (var callback in handlers.GetInvocationList())
                {
                    if (callback.Target is not QuestTask_KillCount task || !task) continue;
                    try { ApplyTask(task, victim, evidence); }
                    catch (Exception ex) { CoopSessionLog.Write("AI", $"Assist task failed: {ex}"); }
                }
        }
        finally
        {
            _clientVictim = previousVictim;
            _clientEvidence = previousEvidence;
        }
    }
}
