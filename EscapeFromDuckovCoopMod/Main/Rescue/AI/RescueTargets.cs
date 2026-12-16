using NodeCanvas.Tasks.Actions;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch]
internal static class RescueTargets
{
    // Only the host simulates enemies. A scene change can replace a player's character.
    private static readonly Dictionary<string, CharacterMainControl> Hidden = new();

    internal static void Track(string id, CharacterMainControl actor)
    {
        if (actor) Hidden[id] = actor;
        else Hidden.Remove(id);
    }

    internal static void Reset() => Hidden.Clear();

    internal static bool Ignored(CharacterMainControl actor) =>
        Hidden.Count != 0 && actor && Hidden.ContainsValue(actor);

    private static bool Ignored(DamageReceiver receiver) =>
        Hidden.Count != 0 && receiver && receiver.health && Ignored(receiver.health.TryGetCharacter());

    private static bool Ignored(Transform target)
    {
        if (Hidden.Count == 0 || !target) return false;
        foreach (var actor in Hidden.Values)
            if (actor && target.IsChildOf(actor.transform)) return true;
        return false;
    }

    // DoSearch compares distance before selecting the nearest candidate. Reject even at distance zero.
    [HarmonyPostfix, HarmonyPatch(typeof(CharacterMainControl), nameof(CharacterMainControl.VisableDistanceFactor), MethodType.Getter)]
    private static void Visibility(CharacterMainControl __instance, ref float __result)
    {
        if (Ignored(__instance)) __result = -1;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(AICharacterController), "OnSound")]
    private static bool Hear(AISound sound) => sound.soundType == SoundTypes.grenadeDropSound || !Ignored(sound.fromCharacter);

    [HarmonyPrefix, HarmonyPatch(typeof(AICharacterController), "OnHurt")]
    private static bool NoticeHit(DamageInfo dmgInfo) => !Ignored(dmgInfo.fromCharacter);

    [HarmonyPrefix, HarmonyPatch(typeof(AICharacterController), nameof(AICharacterController.SetNoticedToTarget))]
    private static bool Notice(DamageReceiver target) => !Ignored(target);

    [HarmonyPrefix, HarmonyPatch(typeof(AICharacterController), nameof(AICharacterController.SetTarget))]
    private static bool Aim(Transform _aimTarget) => !Ignored(_aimTarget);

    [HarmonyPrefix, HarmonyPatch(typeof(AICharacterController), "Update")]
    private static void BeforeUpdate(AICharacterController __instance, AI_PathControl ___pathControl, ref float __state)
    {
        if (Hidden.Count == 0) return;
        Release(__instance, ___pathControl);
        // Native forced pursuit bypasses vision and replaces an existing target with Main.
        if (__instance.forceTracePlayerDistance > .5f && Ignored(CharacterMainControl.Main))
        {
            __state = __instance.forceTracePlayerDistance;
            __instance.forceTracePlayerDistance = 0;
        }
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(AICharacterController), "Update")]
    private static void AfterUpdate(AICharacterController __instance, AI_PathControl ___pathControl, ref DamageReceiver ___cachedSearchedEnemy, float __state)
    {
        if (__state > 0) __instance.forceTracePlayerDistance = __state;
        if (Hidden.Count == 0) return;
        // A follower can inherit its leader's previous target inside Update.
        Release(__instance, ___pathControl);
        if (Ignored(___cachedSearchedEnemy)) ___cachedSearchedEnemy = null;
    }

    private static void Release(AICharacterController ai, AI_PathControl path)
    {
        if (Ignored(ai.NoticeFromCharacter)) ai.noticed = false;
        if (Ignored(ai.lastDamageInfo.fromCharacter)) ai.hurtTimeMarker = float.NegativeInfinity;
        bool lost = Ignored(ai.searchedEnemy);
        if (lost) ai.searchedEnemy = null;
        if (Ignored(ai.aimTarget)) ai.aimTarget = null;
        if (!lost || ai.aimTarget || !path || !path.controller) return;
        if (path.WaitingForPathResult && path.seeker) path.seeker.CancelCurrentPathRequest();
        path.StopMove();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SearchEnemyAround), "OnSearchFinished")]
    private static void ForgetPrevious(SearchEnemyAround __instance, DamageReceiver dmgReceiver)
    {
        if (Hidden.Count != 0 && !dmgReceiver && !__instance.setNullIfNotFound && Ignored(__instance.result?.value))
            __instance.result.value = null;
    }

    private static bool Enemy(AICharacterController ai) =>
        ai && ai.CharacterMainControl && Team.IsEnemy(ai.CharacterMainControl.Team, Teams.player);

    [HarmonyPrefix, HarmonyPatch(typeof(TraceTarget), "OnExecute")]
    private static bool StartTrace(TraceTarget __instance) => Trace(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(TraceTarget), "OnUpdate")]
    private static bool Trace(TraceTarget __instance)
    {
        if (Hidden.Count == 0 || !__instance.traceTargetTransform || !Ignored(__instance.centerTransform?.value) ||
            !Enemy(__instance.agent)) return true;
        __instance.EndAction(false);
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(AimToPlayer), "OnUpdate")]
    private static bool AimMain(AimToPlayer __instance)
    {
        if (Hidden.Count == 0 || !Ignored(CharacterMainControl.Main) || !Enemy(__instance.agent)) return true;
        __instance.EndAction(false);
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FindMainCharacter), "OnExecute")]
    private static bool StartFindMain(FindMainCharacter __instance) => FindMain(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(FindMainCharacter), "OnUpdate")]
    private static bool FindMain(FindMainCharacter __instance)
    {
        if (Hidden.Count == 0 || !Ignored(CharacterMainControl.Main) || !Enemy(__instance.agent)) return true;
        __instance.mainCharacter.value = null;
        __instance.EndAction(false);
        return false;
    }
}
