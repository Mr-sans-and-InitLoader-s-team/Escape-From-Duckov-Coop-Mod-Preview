namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(LevelManager), nameof(LevelManager.NotifySaveBeforeLoadScene))]
internal static class HomeVisitBeforeTravel
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix()
    {
        if (HomeVisit.Active) HomeVisit.Reset();
    }
}

[HarmonyPatch(typeof(CA_Interact), nameof(CA_Interact.SearchInteractableAround))]
internal static class HomeVisitInteraction
{
    private static bool Prefix(CA_Interact __instance)
    {
        if (!SharedHomeSave.Visiting || __instance.characterController != CharacterMainControl.Main) return true;
        __instance.RefreshInteractTarget();
        return false;
    }
}

[HarmonyPatch(typeof(InteractableBase), nameof(InteractableBase.StartInteract))]
internal static class HomeVisitReadOnly
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(CharacterMainControl __0) =>
        !SharedHomeSave.Visiting || __0 != CharacterMainControl.Main;
}
