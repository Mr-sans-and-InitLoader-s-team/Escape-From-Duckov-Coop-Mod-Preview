using Duckov.Quests;
using Duckov.Quests.Tasks;
using Duckov.Scenes;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(TaskEventEmitter), nameof(TaskEventEmitter.EmitEvent))]
internal static class QuestSpawnerClearedPatch
{
    private static void Postfix(TaskEventEmitter __instance, string ___eventKey)
    {
        var service = NetService.Instance;
        if (service == null || !service.networkStarted || !service.IsServer || SharedHome.Active) return;
        var root = __instance.GetComponent<CharacterSpawnerRoot>();
        var scene = MultiSceneCore.Instance?.SceneInfo?.ID;
        if (!root || !IsClearEvent(root, __instance) || string.IsNullOrEmpty(scene)) return;
        var rpc = new QuestSpawnerClearedRpc { SceneId = scene, SpawnerGuid = root.SpawnerGuid, EventKey = ___eventKey };
        CoopTool.SendRpc(in rpc);
    }

    internal static void Receive(RpcContext context, QuestSpawnerClearedRpc rpc)
    {
        if (context.IsServer || SharedHome.Enabled || !QuestManager.Instance || string.IsNullOrEmpty(rpc.SceneId) ||
            MultiSceneCore.Instance?.SceneInfo?.ID != rpc.SceneId || !QuestManager.Instance.ActiveQuests
                .SelectMany(q => q.Tasks).OfType<QuestTask_TaskEvent>().Any(t => t.EventKey == rpc.EventKey && !t.IsFinished())) return;
        foreach (var root in UnityEngine.Object.FindObjectsByType<CharacterSpawnerRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (root.SpawnerGuid != rpc.SpawnerGuid) continue;
            var emitter = root.GetComponent<TaskEventEmitter>();
            if (!emitter || !IsClearEvent(root, emitter) || (string)AccessTools.Field(typeof(TaskEventEmitter), "eventKey")
                .GetValue(emitter) != rpc.EventKey) continue;
            // Only replay the quest callbacks wired to this spawner, never its other world actions.
            var cleared = root.OnAllDeadEvent;
            for (var i = 0; i < cleared.GetPersistentEventCount(); i++)
                if (cleared.GetPersistentTarget(i) is SaveDataBoolProxy flag && flag.gameObject == root.gameObject &&
                    cleared.GetPersistentMethodName(i) == nameof(SaveDataBoolProxy.Save)) flag.Save();
            emitter.EmitEvent();
            return;
        }
    }

    private static bool IsClearEvent(CharacterSpawnerRoot root, TaskEventEmitter emitter)
    {
        var cleared = root.OnAllDeadEvent;
        for (var i = 0; cleared != null && i < cleared.GetPersistentEventCount(); i++)
            if (cleared.GetPersistentTarget(i) == emitter && cleared.GetPersistentMethodName(i) == nameof(TaskEventEmitter.EmitEvent)) return true;
        return false;
    }
}
