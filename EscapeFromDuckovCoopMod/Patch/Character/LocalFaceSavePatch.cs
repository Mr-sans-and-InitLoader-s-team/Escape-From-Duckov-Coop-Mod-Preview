namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(CustomFaceManager), nameof(CustomFaceManager.SaveSettingToMainCharacter))]
internal static class LocalFaceSavePatch
{
    private static void Postfix() => CustomFace.InvalidateLocalFace();
}
