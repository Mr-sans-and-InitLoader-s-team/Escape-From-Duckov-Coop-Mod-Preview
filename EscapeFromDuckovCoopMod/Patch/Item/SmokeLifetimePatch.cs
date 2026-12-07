using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch]
internal static class SmokeLifetimePatch
{
    private static MethodBase TargetMethod() => AccessTools.Method(typeof(FowSmoke), "UpdateSmoke")
        .GetCustomAttribute<AsyncStateMachineAttribute>().StateMachineType.GetMethod("MoveNext",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    private static UniTask EndOfFrame(MonoBehaviour runner) => runner
        ? UniTask.WaitForEndOfFrame(runner) : UniTask.CompletedTask;

    private static GameObject GameObject(Component runner) => runner ? runner.gameObject : null;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var wait = AccessTools.Method(typeof(UniTask), nameof(UniTask.WaitForEndOfFrame), new[] { typeof(MonoBehaviour) });
        var safe = AccessTools.Method(typeof(SmokeLifetimePatch), nameof(EndOfFrame));
        var gameObject = AccessTools.PropertyGetter(typeof(Component), nameof(Component.gameObject));
        var safeGameObject = AccessTools.Method(typeof(SmokeLifetimePatch), nameof(GameObject));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(wait))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = safe;
            }
            else if (instruction.Calls(gameObject))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = safeGameObject;
            }
            yield return instruction;
        }
    }
}
