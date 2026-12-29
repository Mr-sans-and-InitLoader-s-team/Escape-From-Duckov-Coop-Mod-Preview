namespace EscapeFromDuckovCoopMod;

[HarmonyPatch]
internal static class RaidItemRecoveryPatch
{
    // The safe may start loading before the character, depending on scene initialization order.
    [HarmonyPrefix, HarmonyPatch(typeof(PetProxy), "Start")]
    private static void BeforeSafe() => RaidItemRecovery.BeforeLoad();

    [HarmonyPrefix, HarmonyPatch(typeof(LevelManager), "Start")]
    private static void BeforeLoad() => RaidItemRecovery.BeforeLoad();

    [HarmonyPrefix, HarmonyPatch(typeof(LevelManager), "OnMainCharacterDie")]
    private static void OnDeath() => RaidItemRecovery.EndRaid();

    [HarmonyPrefix, HarmonyPatch(typeof(LevelManager), nameof(LevelManager.NotifyEvacuated))]
    private static void OnEvacuated() => RaidItemRecovery.EndRaid();

    [HarmonyPostfix, HarmonyPatch(typeof(Saves.SavesSystem), nameof(Saves.SavesSystem.SaveFile))]
    private static void AfterSave() => RaidItemRecovery.Saved();
}
