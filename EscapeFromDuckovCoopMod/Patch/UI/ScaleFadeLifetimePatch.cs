using Duckov.UI.Animations;
using System.Reflection;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch]
internal static class ScaleFadeLifetimePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(ScaleFade), "HideTask");
        yield return AccessTools.Method(typeof(ScaleFade), "ShowTask");
    }

    private static bool Prefix(ScaleFade __instance, ref UniTask __result)
    {
        if (__instance) return true;
        __result = UniTask.CompletedTask;
        return false;
    }
}
