using System.Collections.Generic;
using UnityEngine.Events;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(OnTriggerEnterEvent), "OnEvent")]
internal static class AISpawnerActivationPatch
{
    private sealed class RootCapture
    {
        internal CharacterSpawnerRoot Root;
        internal int SpawnerGuid;
        internal Vector3 Position;
    }

    private sealed class TargetCapture
    {
        internal GameObject Target;
        internal bool WasActiveInHierarchy;
        internal Vector3 TriggerPosition;
        internal RootCapture[] Roots;
    }

    private static void Prefix(
        OnTriggerEnterEvent __instance,
        GameObject other,
        bool enter,
        ref List<TargetCapture> __state)
    {
        __state = null;
        var mod = ModBehaviourF.Instance;
        var main = CharacterMainControl.Main;
        if (!enter || mod == null || !mod.networkStarted || mod.IsServer || AIScenePolicy.IsBase ||
            !__instance || !other || !main || other != main.gameObject)
            return;

        UnityEvent unityEvent = __instance.DoOnTriggerEnter;
        if (unityEvent == null)
            return;

        var captures = new List<TargetCapture>();
        var seenTargets = new HashSet<int>();
        var triggerPosition = __instance.transform.position;
        var listenerCount = unityEvent.GetPersistentEventCount();
        for (var i = 0; i < listenerCount; i++)
        {
            if (unityEvent.GetPersistentMethodName(i) != nameof(GameObject.SetActive) ||
                !AISpawnerActivationNet.HasSetActiveTrueListener(unityEvent, i) ||
                unityEvent.GetPersistentTarget(i) is not GameObject target || !target ||
                !seenTargets.Add(target.GetInstanceID()))
                continue;

            var wasActive = target.activeInHierarchy;
            var roots = target.GetComponentsInChildren<CharacterSpawnerRoot>(true);
            var rootCaptures = new List<RootCapture>(roots.Length);
            foreach (var root in roots)
            {
                if (!root)
                    continue;

                rootCaptures.Add(new RootCapture
                {
                    Root = root,
                    SpawnerGuid = root.SpawnerGuid,
                    Position = root.transform.position
                });
            }

            if (rootCaptures.Count == 0)
                continue;

            captures.Add(new TargetCapture
            {
                Target = target,
                WasActiveInHierarchy = wasActive,
                TriggerPosition = triggerPosition,
                Roots = rootCaptures.ToArray()
            });
        }

        if (captures.Count > 0)
            __state = captures;
    }

    private static void Postfix(List<TargetCapture> __state)
    {
        if (__state == null)
            return;

        foreach (var capture in __state)
        {
            if (!capture.Target || capture.WasActiveInHierarchy || !capture.Target.activeInHierarchy)
                continue;

            foreach (var root in capture.Roots)
            {
                if (root.Root)
                    AISpawnerActivationNet.Client_Request(
                        root.Root,
                        root.SpawnerGuid,
                        root.Position,
                        capture.TriggerPosition);
            }
        }
    }
}
