using System;
using System.Collections.Generic;
using System.Reflection;
using Duckov.Scenes;
using UnityEngine.Events;

namespace EscapeFromDuckovCoopMod;

internal static class AISpawnerActivationNet
{
    internal const byte RequestFlag = 2;

    private const byte TargetKindRoot = 0;
    private const float RootPositionTolerance = 6f;
    private const float TriggerPositionTolerance = 0.25f;
    private const float TriggerBoundsPadding = 6f;
    private const BindingFlags PersistentReflectionFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly FieldInfo PersistentCallsField =
        typeof(UnityEventBase).GetField("m_PersistentCalls", PersistentReflectionFlags);
    private static readonly MethodInfo GetPersistentCallMethod = PersistentCallsField?.FieldType.GetMethod(
        "GetListener",
        PersistentReflectionFlags,
        null,
        new[] { typeof(int) },
        null);
    private static readonly PropertyInfo PersistentCallModeProperty =
        GetPersistentCallMethod?.ReturnType.GetProperty("mode", PersistentReflectionFlags);
    private static readonly PropertyInfo PersistentCallArgumentsProperty =
        GetPersistentCallMethod?.ReturnType.GetProperty("arguments", PersistentReflectionFlags);
    private static readonly PropertyInfo PersistentBoolArgumentProperty =
        PersistentCallArgumentsProperty?.PropertyType.GetProperty("boolArgument", PersistentReflectionFlags);

    private sealed class ActivationTarget
    {
        internal OnTriggerEnterEvent Trigger;
        internal Collider Collider;
        internal GameObject Target;
        internal CharacterSpawnerRoot Root;
    }

    internal static void Client_Request(CharacterSpawnerRoot root, int spawnerGuid, Vector3 rootPosition, Vector3 triggerPosition)
    {
        var mod = ModBehaviourF.Instance;
        if (mod == null || !mod.networkStarted || mod.IsServer || !root)
            return;

        var sceneId = MultiSceneCore.MainSceneID;
        if (string.IsNullOrEmpty(sceneId))
            return;

        var request = new AISpawnerTriggerRequestRpc
        {
            SpawnerGuid = spawnerGuid,
            Position = rootPosition,
            SceneId = sceneId,
            TargetKind = TargetKindRoot,
            ComponentPath = string.Empty,
            Flags = RequestFlag,
            TriggerPosition = triggerPosition
        };

        CoopTool.SendRpc(in request);
    }

    internal static void Server_Handle(RpcContext context, AISpawnerTriggerRequestRpc message)
    {
        var service = context.Service;
        if (!context.IsServer || service == null || context.Sender == null ||
            !SharedHomeCompatibility.Allows(context.Sender) || message.Flags != RequestFlag ||
            message.TargetKind != TargetKindRoot || !string.IsNullOrEmpty(message.ComponentPath) ||
            !IsFinite(message.Position) || !IsFinite(message.TriggerPosition))
            return;

        var sceneId = MultiSceneCore.MainSceneID;
        var playerSceneId = string.IsNullOrEmpty(MultiSceneCore.ActiveSubSceneID)
            ? sceneId : MultiSceneCore.ActiveSubSceneID;
        if (string.IsNullOrEmpty(sceneId) ||
            !string.Equals(message.SceneId, sceneId, StringComparison.Ordinal) ||
            service.playerStatuses == null ||
            !service.playerStatuses.TryGetValue(context.Sender, out var status) || status == null ||
            !status.IsInGame || !IsFinite(status.Position) ||
            !string.Equals(status.SceneId, playerSceneId, StringComparison.Ordinal))
            return;

        ActivationTarget match = null;
        var matchCount = 0;
        foreach (var candidate in FindActivationTargets(message))
        {
            match = candidate;
            matchCount++;
            if (matchCount > 1)
                return;
        }

        if (matchCount != 1 || !match.Trigger || !match.Collider || !match.Target || !match.Root)
            return;

        var peerPosition = status.Position;
        var allowedBounds = match.Collider.bounds;
        allowedBounds.Expand(TriggerBoundsPadding * 2f);
        if (!allowedBounds.Contains(peerPosition))
            return;

        if (match.Target.activeSelf)
            return;

        try
        {
            match.Target.SetActive(true);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[AISpawnerActivation] SetActive failed guid={message.SpawnerGuid}: {ex.Message}");
        }
    }

    internal static bool HasSetActiveTrueListener(UnityEvent unityEvent, int index)
    {
        if (unityEvent == null || PersistentCallsField == null || GetPersistentCallMethod == null ||
            PersistentCallModeProperty == null || PersistentCallArgumentsProperty == null ||
            PersistentBoolArgumentProperty == null)
            return false;

        try
        {
            if (unityEvent.GetPersistentListenerState(index) == UnityEventCallState.Off)
                return false;

            var persistentCalls = PersistentCallsField.GetValue(unityEvent);
            var persistentCall = GetPersistentCallMethod.Invoke(persistentCalls, new object[] { index });
            if (persistentCall == null || PersistentCallModeProperty.GetValue(persistentCall) is not PersistentListenerMode.Bool)
                return false;

            var arguments = PersistentCallArgumentsProperty.GetValue(persistentCall);
            return arguments != null && PersistentBoolArgumentProperty.GetValue(arguments) is true;
        }
        catch
        {
            return false;
        }
    }

    private static IEnumerable<ActivationTarget> FindActivationTargets(AISpawnerTriggerRequestRpc message)
    {
        OnTriggerEnterEvent[] triggers;
        try
        {
            triggers = UnityEngine.Object.FindObjectsByType<OnTriggerEnterEvent>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
        }
        catch
        {
            triggers = Array.Empty<OnTriggerEnterEvent>();
        }
        if (triggers == null)
            yield break;

        var seen = new HashSet<string>();
        foreach (var trigger in triggers)
        {
            if (!trigger || !trigger.enabled || !trigger.gameObject.activeInHierarchy ||
                (trigger.transform.position - message.TriggerPosition).sqrMagnitude >
                TriggerPositionTolerance * TriggerPositionTolerance)
                continue;

            var collider = trigger.GetComponent<Collider>();
            var unityEvent = trigger.DoOnTriggerEnter;
            if (!collider || !collider.enabled || !collider.isTrigger || unityEvent == null)
                continue;

            var listenerCount = unityEvent.GetPersistentEventCount();
            for (var i = 0; i < listenerCount; i++)
            {
                if (unityEvent.GetPersistentMethodName(i) != nameof(GameObject.SetActive) ||
                    !HasSetActiveTrueListener(unityEvent, i) ||
                    unityEvent.GetPersistentTarget(i) is not GameObject target || !target)
                    continue;

                var roots = target.GetComponentsInChildren<CharacterSpawnerRoot>(true);
                foreach (var root in roots)
                {
                    if (!root || (message.SpawnerGuid != 0 && root.SpawnerGuid != message.SpawnerGuid) ||
                        (root.transform.position - message.Position).sqrMagnitude >
                        RootPositionTolerance * RootPositionTolerance)
                        continue;

                    var key = $"{trigger.GetInstanceID()}|{target.GetInstanceID()}|{root.GetInstanceID()}";
                    if (!seen.Add(key))
                        continue;

                    yield return new ActivationTarget
                    {
                        Trigger = trigger,
                        Collider = collider,
                        Target = target,
                        Root = root
                    };
                }
            }
        }
    }

    private static bool IsFinite(Vector3 position) =>
        IsFinite(position.x) && IsFinite(position.y) && IsFinite(position.z);

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
