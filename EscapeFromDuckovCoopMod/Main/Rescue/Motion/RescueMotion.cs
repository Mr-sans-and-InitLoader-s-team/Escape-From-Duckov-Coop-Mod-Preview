using Duckov.UI;
using ItemStatsSystem;
using UnityEngine.InputSystem;

namespace EscapeFromDuckovCoopMod;

internal static class RescueMotion
{
    private static readonly AccessTools.FieldRef<InputManager, HashSet<GameObject>> Blockers =
        AccessTools.FieldRefAccess<InputManager, HashSet<GameObject>>("blockInputSources");
    private static CharacterMainControl _owner;
    private static Item _held;
    private static CrawlCamera _camera;
    private static AimMarker _aimMarker;
    private static float _markerAlpha;
    private static float _yaw, _sensitivity;

    internal static bool Blocks(CharacterMainControl actor) => ReferenceEquals(actor, _owner) && _owner;
    internal static bool BlockMenus => _owner;
    internal static bool Crawling => _camera && _camera.enabled;
    internal static bool Looking { get; private set; }

    internal static void Pose(CharacterMainControl actor, bool prone, bool expired) =>
        CrawlPose.Set(actor, prone, expired);

    internal static void UpdateLocal(CharacterMainControl actor, bool prone, bool expired, CharacterMainControl dragger)
    {
        if (!actor || !prone || actor != _owner) Release();
        if (!actor || !prone) return;
        if (!_owner)
        {
            if (View.ActiveView) View.ActiveView.Close();
            if (actor.CurrentAction is Action_FishingV2 fishing)
                Traverse.Create(fishing).Field("needStopAction").SetValue(true);
            if (actor.CurrentAction) actor.CurrentAction.StopAction();
            actor.RefreshInteractTarget();
            actor.Trigger(false, false, false);
            actor.SetMoveInput(Vector3.zero);
            actor.SetRunInput(false);
            actor.SetAdsInput(false);
            _held = actor.CurrentHoldItemAgent ? actor.CurrentHoldItemAgent.Item : null;
            if (_held) actor.ChangeHoldItem(null);
            _owner = actor;
            _yaw = actor.modelRoot.eulerAngles.y;
            _sensitivity = Duckov.Options.OptionsManager.MouseSensitivity * .012f;
            _aimMarker = UnityEngine.Object.FindObjectOfType<AimMarker>();
            if (_aimMarker && _aimMarker.rootCanvasGroup)
            {
                _markerAlpha = _aimMarker.rootCanvasGroup.alpha;
                _aimMarker.rootCanvasGroup.alpha = 0;
            }
        }

        InputManager.DisableInput(actor.gameObject);
        var input = LevelManager.Instance.InputManager;
        Looking = !expired && input && Blockers(input).Count == 1 && !GameManager.Paused &&
            !(PauseMenu.Instance && PauseMenu.Instance.Shown) && MModUI.Instance?.IsChatTyping() != true;
        if (expired) StopCamera();
        else if (!_camera && GameCamera.Instance && GameCamera.Instance.mainVCam)
        {
            _camera = GameCamera.Instance.mainVCam.gameObject.AddComponent<CrawlCamera>();
            _camera.Subject = actor;
        }

        var velocity = Vector3.zero;
        if (Looking)
        {
            var delta = Mouse.current?.delta.ReadValue() ?? Vector2.zero;
            delta *= _sensitivity;
            _yaw += delta.x;
            if (_camera) _camera.Pitch = Mathf.Clamp(_camera.Pitch - delta.y, -55f, 80f);
            var axis = Vector2.ClampMagnitude(input.MoveAxisInput, 1);
            velocity = Quaternion.Euler(0, _yaw, 0) * new Vector3(axis.x, 0, axis.y) * .72f;
        }
        if (dragger && !expired)
        {
            var line = dragger.transform.position - actor.transform.position;
            line.y = 0;
            velocity = line.normalized * Mathf.Clamp((line.magnitude - .85f) * 9, 0, 8);
        }
        // Keep native gravity, collision sweeps and position replication, even while being dragged.
        // FogOfWarManager needs a direction. Stay inside the native 0.6 m auto-aim threshold.
        var forward = Quaternion.Euler(0, _yaw, 0) * Vector3.forward;
        actor.SetAimPoint(actor.transform.position + forward * .5f);
        actor.movementControl.ForceTurnTo(forward);
        actor.SetForceMoveVelocity(velocity);
    }

    private static void StopCamera()
    {
        if (!_camera) return;
        _camera.enabled = false;
        UnityEngine.Object.Destroy(_camera);
        _camera = null;
    }

    private static void Release()
    {
        if (ReferenceEquals(_owner, null)) return;
        var actor = _owner;
        _owner = null;
        Looking = false;
        StopCamera();
        if (_aimMarker && _aimMarker.rootCanvasGroup) _aimMarker.rootCanvasGroup.alpha = _markerAlpha;
        _aimMarker = null;
        if (actor && LevelManager.Instance && LevelManager.Instance.InputManager)
        {
            InputManager.ActiveInput(actor.gameObject);
            actor.SetForceMoveVelocity(Vector3.zero);
            if (_held && !_held.IsBeingDestroyed && !actor.CurrentHoldItemAgent && actor.Health && !actor.Health.IsDead &&
                _held.GetRoot() == actor.CharacterItem && !SceneLoader.IsSceneLoading)
                actor.ChangeHoldItem(_held);
        }
        _held = null;
    }

    internal static void Reset()
    {
        Release();
        CrawlPose.ResetAll();
    }
}
