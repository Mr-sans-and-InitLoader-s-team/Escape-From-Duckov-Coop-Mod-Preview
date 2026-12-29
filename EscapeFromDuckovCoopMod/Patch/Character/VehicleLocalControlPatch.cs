using HarmonyLib;
using UnityEngine;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(InputManager), nameof(InputManager.SetMoveInput))]
internal static class VehicleLocalControlPatch
{
    [HarmonyPostfix]
    private static void Postfix(InputManager __instance)
    {
        var vehicle = __instance.ControllingCharacter;
        if (!vehicle || !vehicle.isVehicle || NetService.Instance?.networkStarted != true)
            return;

        // Keep the native input axis for handoff without accelerating the passenger's replica.
        var status = SendLocalVehicleStatus.Instance;
        if (status && status.TryGetLocalVehicleInfo(out var id, out var mounted) && mounted == vehicle &&
            status.HasVehicleAuthority(id) && !status.IsLocalAuthorityForVehicle(id))
            vehicle.SetMoveInput(Vector3.zero);
    }
}
