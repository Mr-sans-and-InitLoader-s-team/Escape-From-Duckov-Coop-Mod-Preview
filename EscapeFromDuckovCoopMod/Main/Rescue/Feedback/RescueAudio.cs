using System.IO;
using FMOD.Studio;
using FMODUnity;

namespace EscapeFromDuckovCoopMod;

internal static class RescueAudio
{
    private static bool _wasDown;
    private static EventInstance _cue;

    internal static void Transition(string kind)
    {
        // A reconnect can start at the body snapshot. Only a witnessed bleed-out should sound.
        var flatline = _wasDown && kind == "expired";
        _wasDown = kind == "down";
        if (kind == "dead") return;
        Stop();
        if ((!flatline && kind != "revived") || !RescueImpact.Audible) return;

        var folder = Path.GetDirectoryName(typeof(RescueAudio).Assembly.Location);
        if (string.IsNullOrEmpty(folder)) return;
        var file = Path.Combine(folder, "Assets", "Rescue", flatline ? "Flatline.wav" : "Recovery.wav");
        if (!File.Exists(file)) return;

        // Posting without a world emitter keeps this cue local. The game owns the FMOD release.
        _cue = Duckov.AudioManager.PostCustomSFX(file) ?? default;
        FollowListener();
    }

    internal static void FollowListener()
    {
        // The native custom sound is spatial. Keep it centered when spectating another player.
        if (!_cue.isValid()) return;
        if (RuntimeManager.StudioSystem.getListenerAttributes(0, out var listener) == FMOD.RESULT.OK)
            _cue.set3DAttributes(listener);
    }

    private static void Stop()
    {
        if (_cue.isValid()) _cue.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        _cue = default;
    }

    internal static void Reset()
    {
        _wasDown = false;
        Stop();
    }
}
