using System.Collections.Generic;
using Duckov.Scenes;
using Duckov.Utilities;

namespace EscapeFromDuckovCoopMod;

/// <summary>
/// Hides remote player replicas while the local player is in the bunker, so co-op
/// mates do not walk around inside someone else's hideout. Visuals and health bars
/// are restored as soon as the setting is disabled or the group leaves the bunker.
/// </summary>
internal sealed class BunkerGuestHider : MonoBehaviour
{
    private const float RefreshInterval = 0.5f;

    private readonly List<CharacterMainControl> _replicas = new();

    private float _nextScan;
    private float _nextApply;

    private void OnDisable()
    {
        Apply(hide: false);
    }

    private void Update()
    {
        var now = Time.unscaledTime;

        if (now >= _nextScan)
        {
            _nextScan = now + RefreshInterval * 4f;
            ScanReplicas();
        }

        if (now < _nextApply) return;
        _nextApply = now + RefreshInterval;

        var hide = CoopAISettings.ActiveGeneral.HideGuestsInBunker
                   && MultiSceneCore.Instance != null
                   && MultiSceneCore.MainSceneID == SceneInfoCollection.BaseSceneID;
        Apply(hide);
    }

    private void ScanReplicas()
    {
        _replicas.Clear();

        foreach (var cmc in UnityEngine.Object.FindObjectsOfType<CharacterMainControl>(true))
        {
            if (!cmc || cmc.IsMainCharacter) continue;
            if (!cmc.GetComponent<RemoteReplicaTag>()) continue;
            _replicas.Add(cmc);
        }
    }

    private void Apply(bool hide)
    {
        for (var i = _replicas.Count - 1; i >= 0; i--)
        {
            var cmc = _replicas[i];
            if (!cmc)
            {
                _replicas.RemoveAt(i);
                continue;
            }

            var model = cmc.characterModel;
            if (model)
            {
                var target = !hide;
                if (model.gameObject.activeSelf != target)
                    model.gameObject.SetActive(target);
            }

            if (!hide)
            {
                SetHostForceHealthBar(cmc, true);
                SetShowHealthBar(cmc, true);
                continue;
            }

            SetHostForceHealthBar(cmc, false);
            SetShowHealthBar(cmc, false);
        }
    }

    private static void SetHostForceHealthBar(CharacterMainControl cmc, bool enabled)
    {
        var force = cmc.GetComponent<HostForceHealthBar>();
        if (force && force.enabled != enabled) force.enabled = enabled;
    }

    private static void SetShowHealthBar(CharacterMainControl cmc, bool show)
    {
        try
        {
            var health = cmc.GetComponentInChildren<Health>(true);
            if (health && health.showHealthBar != show) health.showHealthBar = show;
        }
        catch
        {
        }
    }
}
