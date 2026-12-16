using Cinemachine;
using UnityEngine.Rendering;

namespace EscapeFromDuckovCoopMod;

internal sealed class CrawlCamera : CinemachineExtension
{
    internal CharacterMainControl Subject;
    internal float Pitch = 28f;
    private const float Forward = .17f;
    private const float Height = .46f;
    private const float Near = .10f;
    private Transform _head;
    private Vector3 _scale;
    private Camera _rendering;
    private float _start;

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage,
        ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || !Subject || !Subject.modelRoot) return;
        var facing = Subject.modelRoot.rotation;
        var fall = Mathf.SmoothStep(0, 1, (Time.time - _start) / .42f);
        var eye = Subject.transform.position + facing * new Vector3(0, Mathf.Lerp(.9f, Height, fall), Forward);
        state.PositionCorrection = eye - state.RawPosition;
        state.OrientationCorrection = Quaternion.Inverse(state.RawOrientation) * facing * Quaternion.Euler(Pitch, 0, 0);
        state.Lens.NearClipPlane = Near;
        state.Lens.FieldOfView = 78f;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        _start = Time.time;
        RenderPipelineManager.beginCameraRendering += HideHead;
        RenderPipelineManager.endCameraRendering += ShowHead;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= HideHead;
        RenderPipelineManager.endCameraRendering -= ShowHead;
        Restore();
    }

    // The face, body and arms share one skinned mesh. Hide only the head bone during this camera's draw.
    private void HideHead(ScriptableRenderContext context, Camera camera)
    {
        if (_rendering || !Subject || !GameCamera.Instance || camera != GameCamera.Instance.renderCamera) return;
        if (!_head && Subject.characterModel && Subject.characterModel.HelmatSocket)
            _head = Subject.characterModel.HelmatSocket.parent;
        if (!_head || _head.name != "Head") return;
        _rendering = camera;
        _scale = _head.localScale;
        _head.localScale = _scale * .001f;
    }

    private void ShowHead(ScriptableRenderContext context, Camera camera)
    {
        if (camera == _rendering) Restore();
    }

    private void Restore()
    {
        if (_rendering && _head) _head.localScale = _scale;
        _rendering = null;
    }
}
