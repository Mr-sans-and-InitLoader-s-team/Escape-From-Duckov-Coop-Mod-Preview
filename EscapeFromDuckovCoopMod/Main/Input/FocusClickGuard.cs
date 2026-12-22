using System;
using System.Reflection;
using UnityEngine.InputSystem;
using HarmonyLib;

namespace EscapeFromDuckovCoopMod;

/// <summary>
/// Swallows left mouse clicks for a short window after the game window regains focus,
/// so returning from the desktop (or a long load) does not fire the weapon on the
/// first click that only meant to focus the window.
/// </summary>
public static class FocusClickGuard
{
    public const float DefaultSuppressSeconds = 1.2f;

    private static float _suppressUntil = -999f;

    private static bool Enabled => CoopAISettings.ActiveGeneral.FocusClickGuardEnabled;

    public static void NotifyFocusRegained()
    {
        if (!Enabled) return;
        _suppressUntil = Time.unscaledTime + DefaultSuppressSeconds;
    }

    public static bool ShouldBlock(int button)
    {
        if (button != 0) return false;
        if (!Enabled) return false;
        if (Time.unscaledTime >= _suppressUntil) return false;
        return CharacterMainControl.Main != null;
    }
}

// The game fires through the Input System, independently of legacy mouse polling.
[HarmonyPatch(typeof(CharacterInputControl), nameof(CharacterInputControl.OnPlayerTriggerInputUsingMouseKeyboard))]
internal static class FocusTriggerGuard
{
    private static bool _blockedPress;

    private static bool Prefix(InputAction.CallbackContext __0)
    {
        if (__0.control is not { device: Mouse mouse } control || control != mouse.leftButton) return true;
        if (__0.started) _blockedPress = FocusClickGuard.ShouldBlock(0);
        if (!_blockedPress) return true;
        if (__0.canceled) _blockedPress = false;
        return false;
    }
}

internal sealed class FocusClickGuardRunner : MonoBehaviour
{
    private const string HarmonyId = "DETF_COOP.FocusClickGuard";
    private static bool _patched;

    private bool _wasFocused = true;

    private void Awake()
    {
        TryPatch();
    }

    private void Update()
    {
        var focused = Application.isFocused;
        if (focused && !_wasFocused) FocusClickGuard.NotifyFocusRegained();
        _wasFocused = focused;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus) FocusClickGuard.NotifyFocusRegained();
    }

    private void OnApplicationPause(bool paused)
    {
        if (!paused) FocusClickGuard.NotifyFocusRegained();
    }

    private static void TryPatch()
    {
        if (_patched) return;
        _patched = true;

        try
        {
            var harmony = new Harmony(HarmonyId);
            var prefix = new HarmonyMethod(typeof(FocusClickGuardRunner), nameof(GetMouseButtonPrefix));

            foreach (var name in new[] { nameof(Input.GetMouseButtonDown), nameof(Input.GetMouseButton) })
            {
                var original = typeof(Input).GetMethod(name, BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(int) }, null);
                if (original == null)
                {
                    Debug.LogWarning($"[FocusClickGuard] Could not resolve Input.{name}(int); click guard inactive.");
                    continue;
                }

                harmony.Patch(original, prefix: prefix);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[FocusClickGuard] Patching failed, click guard inactive: {e.Message}");
        }
    }

    private static bool GetMouseButtonPrefix(int button, ref bool __result)
    {
        if (!FocusClickGuard.ShouldBlock(button)) return true;
        __result = false;
        return false;
    }
}
