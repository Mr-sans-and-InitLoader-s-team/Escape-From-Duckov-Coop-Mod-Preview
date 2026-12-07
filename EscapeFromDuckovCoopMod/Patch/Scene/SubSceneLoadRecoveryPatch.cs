using Duckov.Scenes;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(MultiSceneCore), "LoadSubScene")]
internal static class SubSceneLoadRecoveryPatch
{
    private sealed class LoadOwner
    {
        internal readonly SceneNet Scenes = SceneNet.Instance;
        internal readonly int Generation = SceneNet.Instance?.NetworkGeneration ?? -1;
    }

    private static readonly Dictionary<MultiSceneCore, LoadOwner> Owners = new();
    private static readonly System.Reflection.FieldInfo Loading = AccessTools.Field(typeof(MultiSceneCore), "isLoading");

    private static void Prefix(MultiSceneCore __instance, out LoadOwner __state)
    {
        __state = null;
        if (NetService.Instance?.networkStarted != true || __instance.IsLoading || SceneLoader.IsSceneLoading) return;
        __state = new LoadOwner();
        Owners[__instance] = __state;
    }

    private static void Postfix(MultiSceneCore __instance, LoadOwner __state, ref UniTask<bool> __result)
    {
        if (__state != null) __result = Complete(__instance, __state, __result);
    }

    private static async UniTask<bool> Complete(MultiSceneCore core, LoadOwner owner, UniTask<bool> task)
    {
        var succeeded = false;
        try
        {
            succeeded = await task;
            return succeeded;
        }
        finally
        {
            if (Owners.TryGetValue(core, out var current) && ReferenceEquals(current, owner))
            {
                Owners.Remove(core);
                if (!succeeded && core)
                {
                    Loading?.SetValue(core, false);
                    if (NetService.Instance?.IsServer == true && owner.Scenes && owner.Scenes == SceneNet.Instance &&
                        owner.Generation == owner.Scenes.NetworkGeneration)
                        owner.Scenes.Server_ClearLoadInProgress();
                    CoopSessionLog.Write("Scene", "Sub-scene load failed; released loading state for retry");
                }
            }
        }
    }
}
