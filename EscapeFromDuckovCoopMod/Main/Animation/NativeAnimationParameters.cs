using System.Runtime.CompilerServices;

namespace EscapeFromDuckovCoopMod;

internal static class NativeAnimationParameters
{
    private sealed class Parameters
    {
        internal RuntimeAnimatorController Controller;
        internal bool RightHandOut;
    }

    private static readonly int RightHandOutHash = Animator.StringToHash("RightHandOut");
    private static readonly ConditionalWeakTable<Animator, Parameters> Cache = new();

    internal static bool ReadRightHandOut(Animator animator)
    {
        if (!animator || !animator.isInitialized || !animator.runtimeAnimatorController) return false;
        var parameters = Cache.GetValue(animator, _ => new Parameters());
        var controller = animator.runtimeAnimatorController;
        if (parameters.Controller != controller)
        {
            parameters.Controller = controller;
            parameters.RightHandOut = animator.parameters.Any(p => p.nameHash == RightHandOutHash && p.type == AnimatorControllerParameterType.Bool);
        }
        return parameters.RightHandOut && animator.GetBool(RightHandOutHash);
    }
}
