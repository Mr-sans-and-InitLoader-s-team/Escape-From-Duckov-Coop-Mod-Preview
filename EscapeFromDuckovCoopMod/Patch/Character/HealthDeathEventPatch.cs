using System.Reflection;
using System.Reflection.Emit;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(Health), nameof(Health.Hurt))]
internal static class HealthDeathEventPatch
{
    private static readonly HashSet<MethodInfo> Reported = new();

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var death = AccessTools.Field(typeof(Health), nameof(Health.OnDead));
        var invoke = AccessTools.Method(typeof(Action<Health, DamageInfo>), "Invoke");
        var dispatch = AccessTools.Method(typeof(HealthDeathEventPatch), nameof(Dispatch));
        // OnHurt uses the same delegate type. Only replace the invocation loaded from OnDead.
        var loadingDeath = false;
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Ldsfld)
                loadingDeath = instruction.LoadsField(death);
            if (loadingDeath && instruction.Calls(invoke))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = dispatch;
                loadingDeath = false;
            }
            yield return instruction;
        }
    }

    internal static void Dispatch(Action<Health, DamageInfo> handlers, Health health, DamageInfo info)
    {
        foreach (Action<Health, DamageInfo> callback in handlers.GetInvocationList())
        {
            try { callback(health, info); }
            catch (Exception ex)
            {
                var method = callback.Method;
                if (Reported.Add(method))
                    CoopSessionLog.Write("AI", $"Health.OnDead listener {method.DeclaringType?.FullName}.{method.Name} failed: {ex}");
            }
        }
    }
}
