using System.Reflection;

namespace EscapeFromDuckovCoopMod;

// These callbacks bypass InputManager.InputActived, including reload and inventory quick-use.
[HarmonyPatch]
internal static class CrawlActionBlock
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(CharacterMainControl), nameof(CharacterMainControl.StartAction));
        yield return AccessTools.Method(typeof(CharacterMainControl), nameof(CharacterMainControl.CanEditInventory));
        yield return AccessTools.Method(typeof(CharacterMainControl), nameof(CharacterMainControl.UseItem));
    }

    [HarmonyPriority(Priority.First)]
    private static bool Prefix(CharacterMainControl __instance) => !RescueMotion.Blocks(__instance);
}

[HarmonyPatch]
internal static class CrawlMenuBlock
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(CharacterInputControl), nameof(CharacterInputControl.OnUIInventoryInput));
        yield return AccessTools.Method(typeof(CharacterInputControl), nameof(CharacterInputControl.OnUIMapInput));
        yield return AccessTools.Method(typeof(CharacterInputControl), nameof(CharacterInputControl.OnUIQuestViewInput));
    }

    private static bool Prefix() => !RescueMotion.BlockMenus;
}

[HarmonyPatch(typeof(CA_Interact), nameof(CA_Interact.SearchInteractableAround))]
internal static class CrawlInteractionBlock
{
    private static bool Prefix(CA_Interact __instance) => !RescueMotion.Blocks(__instance.characterController);
}

[HarmonyPatch(typeof(InputManager), "UpdateCursor")]
internal static class CrawlLook
{
    private static bool Prefix()
    {
        if (!RescueMotion.Looking || !Application.isFocused) return true;
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
        return false;
    }
}
