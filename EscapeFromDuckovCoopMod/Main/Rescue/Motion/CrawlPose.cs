namespace EscapeFromDuckovCoopMod;

[DefaultExecutionOrder(10000)]
internal sealed class CrawlPose : MonoBehaviour
{
    private static readonly HashSet<CrawlPose> Active = new();
    private readonly (Transform joint, Quaternion rotation)[] _restore = new (Transform, Quaternion)[8];
    private CharacterMainControl _actor;
    private Transform _model, _head;
    private Transform _leftArm, _rightArm, _leftLeg, _rightLeg;
    private bool _prone, _expired;
    private int _count;
    private Vector3 _position, _previous;
    private float _weight, _phase, _stride;

    internal static void Set(CharacterMainControl actor, bool prone, bool expired)
    {
        if (!actor || (!prone && Active.Count == 0)) return;
        if (!actor.TryGetComponent<CrawlPose>(out var pose))
        {
            if (!prone) return;
            pose = actor.gameObject.AddComponent<CrawlPose>();
            pose._actor = actor;
            pose._previous = actor.transform.position;
            Active.Add(pose);
        }
        pose._prone = prone;
        pose._expired = expired;
    }

    internal static void ResetAll()
    {
        foreach (var pose in Active.ToArray())
            if (pose) pose.Finish();
    }

    private void Bind(CharacterModel model)
    {
        _model = model.transform;
        _head = model.HelmatSocket ? model.HelmatSocket.parent : null;
        var chest = _head && _head.name == "Head" ? _head.parent : null;
        _leftArm = chest ? chest.Find("UpperArm.L") : null;
        _rightArm = chest ? chest.Find("UpperArm.R") : null;
        var pelvis = _model.Find("CustomFaceInstance/Armature/Root/Pelvis");
        _leftLeg = pelvis ? pelvis.Find("Thigh.L") : null;
        _rightLeg = pelvis ? pelvis.Find("Thigh.R") : null;
    }

    // Restore before the next animation pass, including frames when the animator was culled.
    private void Update() => Restore();

    private void Restore()
    {
        if (_count == 0) return;
        if (_model) _model.localPosition = _position;
        while (_count > 0)
        {
            var (joint, rotation) = _restore[--_count];
            if (joint) joint.localRotation = rotation;
        }
    }

    private void LateUpdate()
    {
        if (!_actor || !_actor.characterModel || !_actor.modelRoot)
        {
            Finish();
            return;
        }
        if (_model != _actor.characterModel.transform) Bind(_actor.characterModel);
        var dt = Time.deltaTime;
        _weight = Mathf.MoveTowards(_weight, _prone ? 1 : 0, dt / (_prone ? .42f : .68f));
        if (!_prone && _weight == 0)
        {
            Finish();
            return;
        }

        var travel = transform.position - _previous;
        _previous = transform.position;
        travel.y = 0;
        var distance = _expired ? 0 : Mathf.Min(travel.magnitude, dt);
        _phase += distance * 9f;
        _stride = Mathf.MoveTowards(_stride, distance > dt * .05f ? 1 : 0, dt * 6);
        var reach = _expired ? 0 : Mathf.Sin(_phase) * _stride;
        var lift = _expired ? 0 : Mathf.Cos(_phase) * _stride;
        var blend = Mathf.SmoothStep(0, 1, _weight);
        var breath = _expired ? 0 : Mathf.Sin(Time.time * 3.6f) * .008f;
        var facing = _actor.modelRoot.rotation;
        // Rotate the visual child only. The replicated facing and the movement capsule stay upright.
        _position = _model.localPosition;
        _model.localPosition += new Vector3(.023f * reach, .225f + breath, -.42f) * blend;
        Rotate(_model, facing * Quaternion.Euler(_expired ? 91 : 85, 4 * reach, 3 * lift), blend);
        if (_head) Rotate(_head, facing * Quaternion.Euler(_expired ? 49 : 11, _expired ? -42 : 0, -5 * reach), blend);
        Stroke(_leftArm, _leftLeg, -1, reach, lift, facing, blend);
        Stroke(_rightArm, _rightLeg, 1, -reach, -lift, facing, blend);
    }

    private void Stroke(Transform arm, Transform leg, int side, float reach, float lift, Quaternion facing, float blend)
    {
        if (arm && arm.childCount > 0)
        {
            var elbow = arm.GetChild(0);
            Point(arm, elbow, facing * new Vector3(side * .15f, -.94f, .76f + reach * 1.02f), blend);
            if (elbow.childCount > 0)
                Point(elbow, elbow.GetChild(0), facing * new Vector3(-side * .4f, -.7f + .52f * lift, 1f), blend);
        }
        if (leg && leg.childCount > 0)
            Point(leg, leg.GetChild(0), facing * new Vector3(side * .32f, -.7f - .4f * lift, -1 + .35f * reach), blend);
    }

    private void Point(Transform joint, Transform end, Vector3 direction, float blend) =>
        Rotate(joint, Quaternion.FromToRotation(end.position - joint.position, direction) * joint.rotation, blend);

    private void Rotate(Transform joint, Quaternion rotation, float blend)
    {
        _restore[_count++] = (joint, joint.localRotation);
        joint.rotation = Quaternion.Slerp(joint.rotation, rotation, blend);
    }

    private void Finish()
    {
        enabled = false;
        Destroy(this);
    }

    private void OnDisable() => Restore();
    private void OnDestroy() => Active.Remove(this);
}
