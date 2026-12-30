namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(Movement), nameof(Movement.UpdateMovement))]
internal static class RemoteAiMotion
{
    // The passive replica already follows the host in LateUpdate. Leave its hit colliders enabled.
    private static bool Prefix(Movement __instance)
    {
        var net = NetService.Instance;
        if (net == null || !net.networkStarted || net.IsServer || __instance.forceMove) return true;
        var character = __instance.characterController;
        if (!character || !character.TryGetComponent<RemoteAIReplicaTag>(out var tag)) return true;
        var driver = tag.PoseDriver;
        return !driver || !driver.isActiveAndEnabled || !driver.HasSamples ||
               character.isVehicle || character.isBossCharacter || character.Team == Teams.player;
    }
}
