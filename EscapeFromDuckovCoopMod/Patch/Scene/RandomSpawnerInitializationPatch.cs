using System.Reflection;
using System.Runtime.ExceptionServices;
using Duckov.Scenes;
using HarmonyLib;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(RandomCharacterSpawner), nameof(RandomCharacterSpawner.StartSpawn))]
internal static class RandomSpawnerInitializationPatch
{
    private static readonly FieldInfo SpawnerComponentField =
        AccessTools.Field(typeof(CharacterSpawnerRoot), "spawnerComponent");
    private static readonly FieldInfo InitedField =
        AccessTools.Field(typeof(CharacterSpawnerRoot), "inited");
    private static readonly MethodInfo InitMethod =
        AccessTools.Method(typeof(CharacterSpawnerRoot), "Init");
    private static readonly MethodInfo RootStartSpawnMethod =
        AccessTools.Method(typeof(CharacterSpawnerRoot), "StartSpawn");

    private static bool Prefix(RandomCharacterSpawner __instance)
    {
        var service = NetService.Instance;
        if (service == null || !service.networkStarted || AIScenePolicy.IsBase)
            return true;

        if (!service.IsServer)
        {
            AISpawnerTriggerNet.Client_RequestStart(__instance);
            return false;
        }

        if (!__instance || __instance.spawnerRoot)
            return true;

        if (SceneLoader.IsSceneLoading || !LevelManager.LevelInited)
            return true;

        var root = __instance.GetComponentInParent<CharacterSpawnerRoot>();
        if (!root || !root.enabled || !root.gameObject.activeInHierarchy ||
            SpawnerComponentField == null || InitedField == null || InitMethod == null || RootStartSpawnMethod == null ||
            !ReferenceEquals(SpawnerComponentField.GetValue(root), __instance) ||
            InitedField.GetValue(root) is not bool inited || inited)
            return true;

        if (InvokeRootMethod(InitMethod, root) is not bool initialized)
            return true;
        if (!initialized)
            return false;

        if (!root || !__instance || !ReferenceEquals(__instance.spawnerRoot, root))
            return false;

        InvokeRootMethod(RootStartSpawnMethod, root);
        return false;
    }

    private static object InvokeRootMethod(MethodInfo method, CharacterSpawnerRoot root)
    {
        try
        {
            return method.Invoke(root, null);
        }
        catch (TargetInvocationException exception) when (exception.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }
}
