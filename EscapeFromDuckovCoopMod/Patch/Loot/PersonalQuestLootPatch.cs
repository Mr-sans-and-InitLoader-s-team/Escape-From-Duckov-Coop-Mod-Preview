using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Duckov.Quests;
using ItemStatsSystem;

namespace EscapeFromDuckovCoopMod.Patch.Loot;

// The host's spawn marker only means that its own scene object was created.
[HarmonyPatch]
internal static class QuestSpawnKeyPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.PropertyGetter(typeof(SpawnItemForTask), "SpawnKey");
        yield return AccessTools.PropertyGetter(typeof(SpawnPrefabForTask), "SpawnKey");
    }

    private static void Postfix(int __result) => PersonalQuestLoot.RememberKey(__result);
}

[HarmonyPatch]
internal static class QuestItemDropPatch
{
    private static MethodBase TargetMethod() => AccessTools.Method(typeof(SpawnItemForTask), "SpawnItem")
        .GetCustomAttribute<AsyncStateMachineAttribute>().StateMachineType.GetMethod("MoveNext",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
        instructions.MethodReplacer(AccessTools.Method(typeof(ItemExtensions), nameof(ItemExtensions.Drop),
            new[] { typeof(Item), typeof(Vector3), typeof(bool), typeof(Vector3), typeof(float) }),
            AccessTools.Method(typeof(QuestItemDropPatch), nameof(Spawn)));

    private static DuckovItemAgent Spawn(Item item, Vector3 position, bool rigidbody, Vector3 direction, float angle)
    {
        // The original task creates a local pickup, including items without a Quest tag.
        var previous = ItemNet.InNetworkDrop;
        try
        {
            ItemNet.InNetworkDrop = true;
            return item.Drop(position, rigidbody, direction, angle);
        }
        finally { ItemNet.InNetworkDrop = previous; }
    }
}

[HarmonyPatch(typeof(SpawnPrefabForTask), "Spawn")]
internal static class PersonalQuestLootPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.operand is MethodInfo method && method.DeclaringType == typeof(UnityEngine.Object) &&
                method.Name == nameof(UnityEngine.Object.Instantiate) && method.ReturnType == typeof(GameObject))
                instruction.operand = AccessTools.Method(typeof(PersonalQuestLootPatch), nameof(Instantiate));
            yield return instruction;
        }
    }

    private static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        var previous = PersonalQuestLoot.Spawning;
        try
        {
            // LootBoxLoader.Awake registers the inventory during Instantiate.
            PersonalQuestLoot.Spawning = true;
            var spawned = UnityEngine.Object.Instantiate(prefab, position, rotation);
            PersonalQuestLoot.Observe(spawned);
            return spawned;
        }
        finally { PersonalQuestLoot.Spawning = previous; }
    }
}
