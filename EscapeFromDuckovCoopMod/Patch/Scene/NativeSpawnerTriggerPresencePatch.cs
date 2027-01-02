using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Duckov.Scenes;
using HarmonyLib;
using LiteNetLib;
using UnityEngine;

namespace EscapeFromDuckovCoopMod;

internal static class NativeSpawnerTriggerPresence
{
    private sealed class TriggerState
    {
        internal readonly HashSet<CharacterSpawnerRoot> Roots = new();
        internal readonly Dictionary<Collider, GameObject> RemoteColliders = new();
        internal readonly List<Collider> StaleColliders = new();
    }

    private static readonly ConditionalWeakTable<OnTriggerEnterEvent, TriggerState> States = new();

    internal static void RegisterRoot(CharacterSpawnerRoot root)
    {
        if (root && root.needTrigger && root.trigger)
            States.GetValue(root.trigger, _ => new TriggerState()).Roots.Add(root);
    }

    internal static void UnregisterRoot(CharacterSpawnerRoot root)
    {
        if (!root || !root.trigger || !States.TryGetValue(root.trigger, out var state))
            return;

        state.Roots.Remove(root);
        if (state.Roots.Count == 0)
            state.RemoteColliders.Clear();
    }

    internal static void RecordEnter(OnTriggerEnterEvent trigger, Collider collider)
    {
        if (!trigger || ReferenceEquals(collider, null) || !States.TryGetValue(trigger, out var state) || state.Roots.Count == 0)
            return;

        var service = NetService.Instance;
        if (!IsServerSession(service) || AIScenePolicy.IsBase)
            return;

        var owner = FindConnectedRemote(collider, service);
        if (owner)
            state.RemoteColliders[collider] = owner;
    }

    internal static void RecordExit(OnTriggerEnterEvent trigger, Collider collider)
    {
        if (!trigger || ReferenceEquals(collider, null) || !States.TryGetValue(trigger, out var state))
            return;

        state.RemoteColliders.Remove(collider);
    }

    internal static void CheckNeedOfTrigger(CharacterSpawnerRoot root, ref bool result)
    {
        if (!root || !root.trigger)
            return;

        var state = States.GetValue(root.trigger, _ => new TriggerState());
        if (root.needTrigger)
            state.Roots.Add(root);
        else
            state.Roots.Remove(root);

        var service = NetService.Instance;
        if (!IsServerSession(service) || state.Roots.Count == 0)
        {
            state.RemoteColliders.Clear();
            return;
        }

        var canCountPresence = root.needTrigger && root.trigger.enabled && root.trigger.gameObject.activeInHierarchy &&
            LevelManager.LevelInited && !SceneLoader.IsSceneLoading && !AIScenePolicy.IsBase;
        var hasRemote = HasCurrentRemoteOverlap(root, state, service, canCountPresence);
        if (!result && canCountPresence && hasRemote)
            result = true;
    }

    private static bool IsServerSession(NetService service) =>
        service != null && service.networkStarted && service.IsServer;

    private static GameObject FindConnectedRemote(Collider collider, NetService service)
    {
        if (!collider || !collider.enabled || !collider.gameObject.activeInHierarchy || service.remoteCharacters == null)
            return null;

        for (var current = collider.transform; current; current = current.parent)
        {
            foreach (var pair in service.remoteCharacters)
            {
                if (pair.Key != null && pair.Key.ConnectionState == ConnectionState.Connected && pair.Value == current.gameObject)
                    return pair.Value;
            }
        }

        return null;
    }

    private static bool HasCurrentRemoteOverlap(CharacterSpawnerRoot root, TriggerState state, NetService service, bool canCountPresence)
    {
        if (state.RemoteColliders.Count == 0) return false;

        var sceneId = canCountPresence && root.RelatedScene >= 0
            ? SceneInfoCollection.GetSceneID(root.RelatedScene)
            : null;

        var hasRemote = false;
        state.StaleColliders.Clear();
        foreach (var pair in state.RemoteColliders)
        {
            if (!IsLiveRemoteCollider(pair.Key, pair.Value, service, out var peer))
            {
                state.StaleColliders.Add(pair.Key);
                continue;
            }

            if (canCountPresence && !string.IsNullOrEmpty(sceneId) &&
                IsEligibleRemoteForScene(peer, pair.Value, sceneId, service))
                hasRemote = true;
        }

        foreach (var collider in state.StaleColliders)
            state.RemoteColliders.Remove(collider);

        return hasRemote;
    }

    private static bool IsLiveRemoteCollider(Collider collider, GameObject remote, NetService service, out NetPeer ownerPeer)
    {
        ownerPeer = null;
        if (!collider || !collider.enabled || !collider.gameObject.activeInHierarchy || !remote || !remote.activeInHierarchy ||
            !IsChildOf(collider.transform, remote.transform) || service.remoteCharacters == null)
            return false;

        foreach (var pair in service.remoteCharacters)
        {
            if (pair.Key == null || pair.Key.ConnectionState != ConnectionState.Connected || pair.Value != remote)
                continue;

            ownerPeer = pair.Key;
            return true;
        }

        return false;
    }

    internal static bool IsEligibleRemoteForScene(NetPeer peer, GameObject remote, string sceneId, NetService service)
    {
        if (service.playerStatuses == null || !service.playerStatuses.TryGetValue(peer, out var status) || status == null ||
            !status.IsInGame || !string.Equals(status.SceneId, sceneId, StringComparison.Ordinal) ||
            !SharedHomeCompatibility.Allows(peer))
            return false;

        var character = remote.GetComponent<CharacterMainControl>();
        return character && character.Health && !character.Health.IsDead;
    }

    private static bool IsChildOf(Transform child, Transform parent)
    {
        for (var current = child; current; current = current.parent)
        {
            if (current == parent)
                return true;
        }

        return false;
    }
}

[HarmonyPatch(typeof(CharacterSpawnerRoot), "Awake")]
internal static class NativeSpawnerRootTriggerRegistrationPatch
{
    private static void Postfix(CharacterSpawnerRoot __instance) => NativeSpawnerTriggerPresence.RegisterRoot(__instance);
}

[HarmonyPatch(typeof(CharacterSpawnerRoot), "OnDestroy")]
internal static class NativeSpawnerRootTriggerCleanupPatch
{
    private static void Prefix(CharacterSpawnerRoot __instance) => NativeSpawnerTriggerPresence.UnregisterRoot(__instance);
}

[HarmonyPatch(typeof(CharacterSpawnerRoot), "CheckNeedOfTrigger")]
internal static class NativeSpawnerRootTriggerCheckPatch
{
    private static void Postfix(CharacterSpawnerRoot __instance, ref bool __result) =>
        NativeSpawnerTriggerPresence.CheckNeedOfTrigger(__instance, ref __result);
}

[HarmonyPatch(typeof(OnTriggerEnterEvent), "OnTriggerEnter")]
internal static class NativeSpawnerTriggerEnterPatch
{
    private static void Postfix(OnTriggerEnterEvent __instance, Collider other) =>
        NativeSpawnerTriggerPresence.RecordEnter(__instance, other);
}

[HarmonyPatch(typeof(OnTriggerEnterEvent), "OnTriggerExit")]
internal static class NativeSpawnerTriggerExitPatch
{
    private static void Postfix(OnTriggerEnterEvent __instance, Collider other) =>
        NativeSpawnerTriggerPresence.RecordExit(__instance, other);
}
