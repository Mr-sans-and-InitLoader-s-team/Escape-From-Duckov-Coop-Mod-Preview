using Duckov.Scenes;
using FMODUnity;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EscapeFromDuckovCoopMod;

internal sealed class RescueImpact : MonoBehaviour
{
    private static readonly bool Silent = Environment.GetCommandLineArgs().Any(
        arg => string.Equals(arg, "-noaudio", StringComparison.OrdinalIgnoreCase));
    private static RescueImpact _active;
    private VolumeProfile _profile;
    private UniversalAdditionalCameraData _camera;
    private bool _postWasOff, _maskWasEmpty;
    private LensDistortion _lens;
    private DepthOfField _blur;
    private ChromaticAberration _fringe;
    private float _start;
    private bool _rising, _critical;
    private float _remaining;
    private int _lastBeat = -1;
    private FMOD.Studio.EventInstance _beep;

    internal static bool Audible => !Silent && RuntimeManager.IsInitialized &&
        RuntimeManager.CoreSystem.getOutput(out var output) == FMOD.RESULT.OK &&
        output is not (FMOD.OUTPUTTYPE.NOSOUND or FMOD.OUTPUTTYPE.NOSOUND_NRT);

    internal static void Play(Transform root, CharacterMainControl actor, bool local, bool rising)
    {
        if (actor && Audible)
        {
            // The rescue event already arrived on each peer. Don't retransmit its sound.
            var position = actor.transform.position;
            CoopCombatAudio.TryPlayOneShot(rising ? "Char/Footstep/dash" : "SFX/Combat/Hit/death_organic", position);
            if (local || (CharacterMainControl.Main && (CharacterMainControl.Main.transform.position - position).sqrMagnitude < 100))
                CoopCombatAudio.TryPlayOneShot(rising ? "Char/Footstep/footstep_organic_light" : "Char/Footstep/footstep_organic_heavy", position);
        }

        if (local) Begin(root, rising, 0);
    }

    internal static void Critical(Canvas canvas, float seconds)
    {
        if (!canvas || seconds <= 0 || seconds > 10)
        {
            if (_active && _active._critical) Stop();
            return;
        }
        if (!_active || !_active._critical) Begin(canvas.transform, false, seconds);
        else _active._remaining = seconds;
    }

    private static void Begin(Transform root, bool rising, float seconds)
    {
        Stop();
        var effect = new GameObject("RescueImpact");
        effect.transform.SetParent(root, false);
        _active = effect.AddComponent<RescueImpact>();
        _active._rising = rising;
        _active._start = Time.unscaledTime;
        _active._critical = seconds > 0;
        _active._remaining = seconds;
        if (_active._critical && Audible && Duckov.AudioManager.TryCreateEventInstance("SFX/Special/Radar/Beep", out _active._beep))
            _active._beep.setVolume(.75f);
        _active.AddEffects();
        _active.Update();
    }

    private void AddEffects()
    {
        if (!GameCamera.Instance || !GameCamera.Instance.renderCamera ||
            !GameCamera.Instance.renderCamera.TryGetComponent(out _camera)) return;
        _postWasOff = !_camera.renderPostProcessing;
        _maskWasEmpty = _camera.volumeLayerMask.value == 0;
        if (_postWasOff) _camera.renderPostProcessing = true;
        if (_maskWasEmpty) _camera.volumeLayerMask = 1;
        var layer = 0;
        while ((_camera.volumeLayerMask.value & (1 << layer)) == 0) layer++;
        gameObject.layer = layer;
        var volume = gameObject.AddComponent<Volume>();
        volume.priority = 1000;
        volume.isGlobal = true;
        _profile = volume.profile;
        _blur = _profile.Add<DepthOfField>();
        _blur.mode.Override(DepthOfFieldMode.Gaussian);
        _blur.gaussianStart.Override(.05f);
        _lens = _profile.Add<LensDistortion>();
        _fringe = _profile.Add<ChromaticAberration>();
    }

    private void Update()
    {
        var age = Time.unscaledTime - _start;
        if (SceneLoader.IsSceneLoading || (MultiSceneCore.Instance && MultiSceneCore.Instance.IsLoading) ||
            age >= (_critical ? 11 : 2.5f))
        {
            Stop();
            return;
        }

        if (_critical)
        {
            // One local, non-spatial FMOD event. Match the heartbeat without replaying missed beeps.
            var beat = Mathf.FloorToInt(10 - _remaining + Mathf.Max(0, 3 - _remaining));
            if (beat > _lastBeat && _beep.isValid()) _beep.start();
            _lastBeat = Mathf.Max(beat, _lastBeat);
        }
        if (!_profile) return;
        var strength = _critical ? Mathf.SmoothStep(1, 0, _remaining / 10) : Mathf.SmoothStep(1, 0, age / 2.5f);
        _blur.gaussianEnd.Override(.55f / Mathf.Max(.001f, strength * strength));
        _blur.gaussianMaxRadius.Override(Mathf.Lerp(.5f, _rising ? .8f : 1.45f, strength));
        _fringe.intensity.Override((_rising ? .18f : .42f) * strength);
        _lens.intensity.Override((_rising ? .10f : .24f) * strength * Mathf.Cos(age * (_critical ? 4 : 8)));
        _lens.center.Override(new Vector2(.5f + .08f * Mathf.Sin(age * 6), .5f + .06f * Mathf.Cos(age * 6)));
    }

    internal static void Stop()
    {
        if (!_active) return;
        _active.gameObject.SetActive(false);
        Destroy(_active.gameObject);
        _active = null;
    }

    private void OnDisable()
    {
        if (_beep.isValid())
        {
            _beep.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
            _beep.release();
            _beep.clearHandle();
        }
        if (!_camera) return;
        if (_postWasOff) _camera.renderPostProcessing = false;
        if (_maskWasEmpty && _camera.volumeLayerMask.value == 1) _camera.volumeLayerMask = 0;
    }

    private void OnDestroy()
    {
        if (!_profile) return;
        foreach (var component in _profile.components) Destroy(component);
        Destroy(_profile);
    }
}
