using ItemStatsSystem;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(ItemUtilities), nameof(ItemUtilities.FindAllBelongsToPlayer))]
internal static class SharedHomeInventoryCostScopePatch
{
    private static bool Prefix(Predicate<Item> predicate, ref List<Item> __result)
    {
        if (!SharedHomeInventoryTransaction.TryFindItems(predicate, out var items)) return true;
        __result = items;
        return false;
    }
}

[HarmonyPatch(typeof(Duckov.Quests.Tasks.SubmitItems), nameof(Duckov.Quests.Tasks.SubmitItems.Submit))]
internal static class SharedHomeReturnAttachmentPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
        instructions.MethodReplacer(AccessTools.Method(typeof(ItemUtilities), nameof(ItemUtilities.SendToPlayerCharacter)),
            AccessTools.Method(typeof(SharedHomeReturnAttachmentPatch), nameof(Return)));

    private static bool Return(Item item, bool dontMerge) =>
        SharedHomeInventoryTransaction.ReturnDetachedItem(item, dontMerge) || ItemUtilities.SendToPlayerCharacter(item, dontMerge);
}

[HarmonyPatch(typeof(ItemUtilities), nameof(ItemUtilities.SendToPlayer))]
internal static class SharedHomeInventoryDetachedItemPatch
{
    private static bool Prefix(Item item, bool dontMerge) => !SharedHomeInventoryTransaction.ReturnDetachedItem(item, dontMerge);
}
