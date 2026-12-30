namespace EscapeFromDuckovCoopMod;

// The server consumes every input. Coalesce only redundant relays, never changes of action.
internal struct PlayerPoseRelay
{
    private const float RepeatWindow = 0.025f;
    private PlayerPositionUpdateRpc _position;
    private PlayerAnimationSyncRpc _animation;
    private float _positionUntil, _animationUntil, _lastPosition, _lastAnimation;

    internal bool Send(in PlayerPositionUpdateRpc value)
    {
        var now = Time.unscaledTime;
        if (COOPManager.AI?.MergeRepeatedUpdates != true || value.VehicleId != 0 || _position.VehicleId != 0 ||
            value.EndPoint != _position.EndPoint || value.SpectatingPlayerId != _position.SpectatingPlayerId ||
            (value.Forward - _position.Forward).sqrMagnitude > 0.000001f)
            _positionUntil = now + 0.15f;
        else if (value.Velocity.sqrMagnitude > 0.0001f || value.Position != _position.Position)
        {
            if (NetService.Instance.playerStatuses.Count > 1 && value.Timestamp > _position.Timestamp &&
                value.Timestamp - _position.Timestamp < RepeatWindow &&
                (value.Position - _position.Position).sqrMagnitude < 0.15f * 0.15f &&
                Vector3.Dot(value.Velocity.normalized, _position.Velocity.normalized) > 0.999f)
                return false;
            _positionUntil = now + 0.15f;
        }
        else if (now >= _positionUntil && now - _lastPosition < 0.1f)
            return false;
        _lastPosition = now;
        _position = value;
        return true;
    }

    internal bool Send(in PlayerAnimationSyncRpc value)
    {
        var now = Time.unscaledTime;
        if (COOPManager.AI?.MergeRepeatedUpdates != true || value.IsAttacking || value.IsDashing || value.VehicleType != 0 ||
            value.PlayerId != _animation.PlayerId || value.StateHash != _animation.StateHash ||
            Mathf.Abs(value.MoveDirX - _animation.MoveDirX) > 0.005f || Mathf.Abs(value.MoveDirY - _animation.MoveDirY) > 0.005f ||
            value.HandState != _animation.HandState || value.GunReady != _animation.GunReady ||
            value.RightHandOut != _animation.RightHandOut || value.NormTime < _animation.NormTime ||
            _animation.IsAttacking || _animation.IsDashing || value.MoveSpeed != _animation.MoveSpeed || _animation.VehicleType != 0)
            _animationUntil = now + 0.15f;
        else if (value.MoveSpeed != 0f)
        {
            if (NetService.Instance.playerStatuses.Count > 1 && now - _lastAnimation < 0.05f) return false;
            _animationUntil = now + 0.15f;
        }
        else if (now >= _animationUntil && now - _lastAnimation < 0.1f)
            return false;
        _lastAnimation = now;
        _animation = value;
        return true;
    }
}
