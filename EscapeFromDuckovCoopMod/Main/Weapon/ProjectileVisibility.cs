namespace EscapeFromDuckovCoopMod;

internal enum ShotDetail { Hidden, Normal, Priority }

internal static class ProjectileVisibility
{
    private static readonly Plane[] Frustum = new Plane[6];
    private static int _frame = -1;
    private static Camera _camera;

    internal static ShotDetail ForObserver(in WeaponFireEventRpc shot, Vector3 observer, float range, bool local = false)
    {
        if (!shot.IsFake || !shot.HasPayload || shot.Payload.explosionRange > 0f || shot.Payload.explosionDamage > 0f ||
            shot.Payload.traceAbility > 0f || shot.Payload.traceTarget ||
            !(shot.Distance > 0f) || !(shot.Speed > 0f) || !(shot.Direction.sqrMagnitude > 1e-8f))
            return ShotDetail.Priority;

        // Use the finite path, not just the gun. Project onto the ground so gravity cannot hide an incoming round.
        var offset = observer - shot.MuzzlePosition;
        var direction = shot.Direction;
        offset.y = direction.y = 0f;
        direction.Normalize();
        var along = Mathf.Clamp(Vector3.Dot(offset, direction), 0f, shot.Distance);
        var sqrDistance = (offset - direction * along).sqrMagnitude;
        var margin = 12f + 12f * along / shot.Speed;
        if (!(sqrDistance > margin * margin)) return ShotDetail.Priority;
        if (range > 0f && sqrDistance > range * range) return ShotDetail.Hidden;

        var radius = AdaptiveDetail.Radius;
        if (local && radius > 0f && sqrDistance > radius * radius && OutsideView(in shot))
            return ShotDetail.Hidden;
        return ShotDetail.Normal;
    }

    private static bool OutsideView(in WeaponFireEventRpc shot)
    {
        var gameCamera = GameCamera.Instance;
        var camera = gameCamera ? gameCamera.renderCamera : null;
        if (!camera || !camera.isActiveAndEnabled) return false;
        if (_frame != Time.frameCount || _camera != camera)
        {
            _frame = Time.frameCount;
            _camera = camera;
            GeometryUtility.CalculateFrustumPlanes(camera, Frustum);
        }
        var path = new Bounds(shot.MuzzlePosition, Vector3.one);
        path.Encapsulate(shot.MuzzlePosition + shot.Direction.normalized * shot.Distance);
        return !GeometryUtility.TestPlanesAABB(Frustum, path);
    }
}
