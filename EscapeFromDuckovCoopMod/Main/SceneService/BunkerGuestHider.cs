using System.Collections.Generic;
using Duckov.Scenes;

namespace EscapeFromDuckovCoopMod;

/// <summary>
/// Hides remote player replicas while the local player is in the bunker, so co-op
/// mates do not walk around inside someone else's hideout. Visuals and health bars
/// are restored as soon as the setting is disabled or the group leaves the bunker.
/// </summary>
internal sealed class BunkerGuestHider : MonoBehaviour
{
    private static readonly HashSet<Health> HiddenHealth = new();
    private MultiSceneCore _scene;
    private bool _inBunker;
    private GameObject _hiddenModel;
    private Health _health;
    private bool _hidden;

    internal static bool IsHidden(Health health) => HiddenHealth.Contains(health);

    private void OnEnable() => Update();
    private void OnDisable() => SetHidden(false);

    private void Update()
    {
        var scene = MultiSceneCore.Instance;
        if (!ReferenceEquals(_scene, scene))
        {
            _scene = scene;
            _inBunker = scene && MultiSceneCore.MainSceneID == SceneInfoCollection.BaseSceneID;
        }
        SetHidden(_inBunker && BunkerVisibility.Hidden);
    }

    private void SetHidden(bool hide)
    {
        if (_hidden == hide) return;
        _hidden = hide;
        if (hide)
        {
            var character = GetComponent<CharacterMainControl>();
            var model = character.characterModel;
            if (model && model.gameObject.activeSelf)
            {
                _hiddenModel = model.gameObject;
                _hiddenModel.SetActive(false);
            }

            var force = GetComponent<HostForceHealthBar>();
            if (force) force.enabled = false;
            _health = character.Health;
            if (!_health) return;
            HiddenHealth.Add(_health);
            // The pooled health bar owns the name label and outlives the model.
            HealthM.SuppressHealthBar(_health);
            return;
        }

        if (_hiddenModel) _hiddenModel.SetActive(true);
        _hiddenModel = null;
        HiddenHealth.Remove(_health);
        if (!_health || _health.IsDead) return;
        _health.showHealthBar = true;
        if (_health.isActiveAndEnabled) _health.RequestHealthBar();
    }
}
