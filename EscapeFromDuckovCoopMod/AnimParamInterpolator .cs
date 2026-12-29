// Escape-From-Duckov-Coop-Mod-Preview
// Copyright (C) 2025  Mr.sans and InitLoader's team
//
// This program is not a free software.
// It's distributed under a license based on AGPL-3.0,
// with strict additional restrictions:
//  YOU MUST NOT use this software for commercial purposes.
//  YOU MUST NOT use this software to run a headless game server.
//  YOU MUST include a conspicuous notice of attribution to
//  Mr-sans-and-InitLoader-s-team/Escape-From-Duckov-Coop-Mod-Preview as the original author.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.

using Duckov.Scenes;

namespace EscapeFromDuckovCoopMod;

public class AnimParamInterpolator : MonoBehaviour
{
    [Header("时间窗")] //不用注释了这都看不懂的话就 nim
    public float interpolationBackTime = 0.12f;

    public float maxExtrapolate = 0.08f;

    [Header("平滑")] public float paramSmoothTime = 0.07f;

    public float minHoldTime = 0.08f;

    [Header("状态过渡（可选）")] public float crossfadeDuration = 0.05f;
    public float stateSwitchConfirmTime = 0.06f;

    public int crossfadeLayer;
    private readonly List<AnimSample> _buf = new(64);

    private Animator anim;
    private RuntimeAnimatorController _parameterController;
    private readonly Dictionary<int, AnimatorControllerParameterType> _parameterTypes = new();
    private bool _parametersCached;

    private float curSpeed, curDirX, curDirY;
    private int hMoveSpeed, hDirX, hDirY, hHand, hGunReady, hRightHandOut, hDashing, hAttack, hVehicleType;
    private bool lastGunReady, lastDashing, lastAttack;
    private int lastHand;
    private int lastStateHash = -1;
    private float lastStateNorm;
    private int pendingStateHash = -1;
    private double pendingStateSince;
    private double tGun, tDash, tAtk;
    private double tHand;
    private double tState;
    private float vSpeed, vDirX, vDirY;
    private int lastVehicleType;
    private double tVehicle;
    private bool _distantIdle;
    private double _fullRateUntil, _nextIdleUpdate;

    //sans这个类你就不用看你了，你不会的
    private void Awake()
    {
        if (!anim && GetComponentInChildren<RemoteReplicaTag>())
        {
            if (!anim) anim = GetComponentInChildren<CharacterMainControl>(true)?.characterModel?.GetComponentInChildren<CharacterAnimationControl>()?.animator;
            if (!anim) anim = GetComponentInChildren<CharacterMainControl>(true)?.characterModel?.GetComponentInChildren<CharacterAnimationControl_MagicBlend>()?.animator;
        }
        if (!anim) anim = GetComponentInChildren<Animator>(true);
        if (anim) anim.applyRootMotion = false;
        if (anim)
        {
            try
            {
                var st = anim.GetCurrentAnimatorStateInfo(crossfadeLayer);
                lastStateHash = st.shortNameHash;
                lastStateNorm = st.normalizedTime;
            }
            catch
            {
            }
        }

        hMoveSpeed = Animator.StringToHash("MoveSpeed");
        hDirX = Animator.StringToHash("MoveDirX");
        hDirY = Animator.StringToHash("MoveDirY");
        hHand = Animator.StringToHash("HandState");
        hGunReady = Animator.StringToHash("GunReady");
        hRightHandOut = Animator.StringToHash("RightHandOut");
        hDashing = Animator.StringToHash("Dashing");
        hAttack = Animator.StringToHash("Attack");
        hVehicleType = Animator.StringToHash("VehicleType");
    }

    private void LateUpdate()
    {
        if (!anim || _buf.Count == 0) return;
        var now = Time.unscaledTimeAsDouble;
        if (_distantIdle && AdaptiveDetail.Radius > 0f && now >= _fullRateUntil)
        {
            if (now < _nextIdleUpdate) return;
            _nextIdleUpdate = now + .1;
        }
        if(LevelManager.Instance == null || MultiSceneCore.Instance == null) return;
        var serverLoading = NetService.Instance.IsServer && SceneNet.Instance.IsServerLoadInProgress();
        if (serverLoading)
        {
            return;
        }

        CacheParameters();
        var renderT = Time.unscaledTimeAsDouble - interpolationBackTime;
        var i = 0;
        while (i < _buf.Count && _buf[i].t < renderT) i++;

        AnimSample a, b;
        var t01 = 0f;
        if (i == 0)
        {
            a = b = _buf[0];
        }
        else if (i < _buf.Count)
        {
            a = _buf[i - 1];
            b = _buf[i];
            t01 = (float)((renderT - a.t) / Math.Max(1e-6, b.t - a.t));
            if (i > 1) _buf.RemoveRange(0, i - 1);
        }
        else
        {
            a = b = _buf[_buf.Count - 1];
            var dt = Math.Min(maxExtrapolate, renderT - b.t);
            if (_buf.Count >= 2)
            {
                var p = _buf[_buf.Count - 2];
                var ds = (b.speed - p.speed) / (float)Math.Max(1e-6, b.t - p.t);
                var dx = (b.dirX - p.dirX) / (float)Math.Max(1e-6, b.t - p.t);
                var dy = (b.dirY - p.dirY) / (float)Math.Max(1e-6, b.t - p.t);
                b.speed += ds * (float)dt;
                b.dirX += dx * (float)dt;
                b.dirY += dy * (float)dt;
            }
        }

        var targetSpeed = Mathf.LerpUnclamped(a.speed, b.speed, t01);
        var targetDirX = Mathf.LerpUnclamped(a.dirX, b.dirX, t01);
        var targetDirY = Mathf.LerpUnclamped(a.dirY, b.dirY, t01);

        curSpeed = Mathf.SmoothDamp(curSpeed, targetSpeed, ref vSpeed, paramSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        curDirX = Mathf.SmoothDamp(curDirX, targetDirX, ref vDirX, paramSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        curDirY = Mathf.SmoothDamp(curDirY, targetDirY, ref vDirY, paramSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);

        TrySetFloat(hMoveSpeed, curSpeed);
        TrySetFloat(hDirX, curDirX);
        TrySetFloat(hDirY, curDirY);

        var desiredHand = t01 < 0.5f ? a.hand : b.hand;
        if (desiredHand != lastHand && now - tHand >= minHoldTime)
        {
            TrySetInt(hHand, desiredHand);
            lastHand = desiredHand;
            tHand = now;
        }

        var desiredVehicle = t01 < 0.5f ? a.vehicleType : b.vehicleType;
        if (desiredVehicle != lastVehicleType && now - tVehicle >= minHoldTime)
        {
            TrySetInt(hVehicleType, desiredVehicle);
            lastVehicleType = desiredVehicle;
            tVehicle = now;
        }

        var desiredGun = t01 < 0.5f ? a.gunReady : b.gunReady;
        TrySetBool(hRightHandOut, t01 < 0.5f ? a.rightHandOut : b.rightHandOut);
        if (desiredGun != lastGunReady && now - tGun >= minHoldTime)
        {
            TrySetBool(hGunReady, desiredGun);
            lastGunReady = desiredGun;
            tGun = now;
        }

        var desiredDash = t01 < 0.5f ? a.dashing : b.dashing;
        if (desiredDash != lastDashing && now - tDash >= minHoldTime)
        {
            TrySetBool(hDashing, desiredDash);
            lastDashing = desiredDash;
            tDash = now;
        }

        var desiredAtk = t01 < 0.5f ? a.attack : b.attack;
        if (desiredAtk != lastAttack && now - tAtk >= minHoldTime)
        {
            TrySetBool(hAttack, desiredAtk);
            lastAttack = desiredAtk;
            tAtk = now;
        }

        var desiredState = -1;
        var desiredNorm = 0f;
        if (a.stateHash != -1 || b.stateHash != -1)
        {
            desiredState = t01 < 0.5f ? a.stateHash : b.stateHash;
            desiredNorm = t01 < 0.5f ? a.normTime : b.normTime;
            if (desiredState != -1 && desiredState != lastStateHash && now - tState >= minHoldTime)
            {
                if (pendingStateHash != desiredState)
                {
                    pendingStateHash = desiredState;
                    pendingStateSince = now;
                    return;
                }

                if (now - pendingStateSince < stateSwitchConfirmTime)
                    return;

                var currentState = anim.GetCurrentAnimatorStateInfo(crossfadeLayer);
                if (currentState.shortNameHash != desiredState)
                {
                    var normalizedOffset = Mathf.Repeat(desiredNorm, 1f);
                    anim.CrossFade(desiredState, crossfadeDuration, crossfadeLayer, normalizedOffset);
                }

                lastStateHash = desiredState;
                lastStateNorm = desiredNorm;
                tState = now;
                pendingStateHash = -1;
            }
            else if (desiredState == lastStateHash)
            {
                pendingStateHash = -1;
            }
        }
    }

    internal void PushAI(AnimSample s, bool distant)
    {
        // Keep every sample and wake immediately for transitions. Position interpolation runs independently.
        var last = _buf.Count > 0 ? _buf[_buf.Count - 1] : default;
        _distantIdle = distant && _buf.Count > 0 && !s.dashing && !s.attack && s.vehicleType == 0 &&
            s.speed == 0f && s.dirX == last.dirX && s.dirY == last.dirY && s.gunReady == last.gunReady &&
            s.stateHash == last.stateHash && s.hand == last.hand && s.rightHandOut == last.rightHandOut;
        if (!_distantIdle) _fullRateUntil = Time.unscaledTimeAsDouble + .5;
        Push(s);
    }

    public void Push(AnimSample s, double when = -1)
    {
        if (when < 0) when = Time.unscaledTimeAsDouble;
        s.t = when;

        if (_buf.Count > 0)
        {
            var last = _buf[_buf.Count - 1];
            if (s.t < last.t - 0.01 || s.t - last.t > 1.0) _buf.Clear();
        }

        _buf.Add(s);
        if (_buf.Count > 64) _buf.RemoveAt(0);
    }

    private void CacheParameters()
    {
        var controller = anim.runtimeAnimatorController;
        if (controller is AnimatorOverrideController overrides) controller = overrides.runtimeAnimatorController;
        if (_parametersCached && _parameterController == controller) return;
        _parameterController = controller;
        _parametersCached = true;
        _parameterTypes.Clear();
        foreach (var parameter in anim.parameters) _parameterTypes[parameter.nameHash] = parameter.type;
    }

    private void TrySetBool(int hash, bool v)
    {
        if (!anim) return;
        if (_parameterTypes.TryGetValue(hash, out var type) && type == AnimatorControllerParameterType.Bool)
            anim.SetBool(hash, v);
    }

    private void TrySetInt(int hash, int v)
    {
        if (!anim) return;
        if (_parameterTypes.TryGetValue(hash, out var type) && type == AnimatorControllerParameterType.Int)
            anim.SetInteger(hash, v);
    }

    private void TrySetFloat(int hash, float v)
    {
        if (!anim) return;
        if (_parameterTypes.TryGetValue(hash, out var type) && type == AnimatorControllerParameterType.Float)
            anim.SetFloat(hash, v);
    }
}

public static class AnimInterpUtil
{
    public static AnimParamInterpolator Attach(GameObject go)
    {
        if (!go) return null;
        var it = go.GetComponent<AnimParamInterpolator>();
        if (!it) it = go.AddComponent<AnimParamInterpolator>();
        return it;
    }
}
