namespace EscapeFromDuckovCoopMod;

// Use the game's proximity query, selection wheel, binding, cancellation and progress HUD.
internal sealed class RescueInteraction : InteractableBase
{
    private static readonly AccessTools.FieldRef<InteractableBase, float> Duration =
        AccessTools.FieldRefAccess<InteractableBase, float>("interactTime");
    private static readonly AccessTools.FieldRef<InteractableBase, List<InteractableBase>> Others =
        AccessTools.FieldRefAccess<InteractableBase, List<InteractableBase>>("otherInterablesInGroup");

    private string _id;
    private RescueAction _action;
    private bool _started;

    internal static RescueInteraction Create(CharacterMainControl actor, string id, bool expired, bool dragging)
    {
        var go = new GameObject("TeamRescue");
        go.SetActive(false);
        go.transform.SetParent(actor.transform, false);
        var area = go.AddComponent<SphereCollider>();
        area.center = Vector3.up * .5f;
        area.radius = 1.5f;
        area.isTrigger = true;
        var primary = go.AddComponent<RescueInteraction>();
        primary.Setup(id, dragging ? RescueAction.Release : RescueAction.Begin, expired);
        if (!expired && !dragging)
        {
            var child = new GameObject("Drag");
            child.transform.SetParent(go.transform, false);
            var drag = child.AddComponent<RescueInteraction>();
            drag.Setup(id, RescueAction.Drag);
            primary.interactableGroup = true;
            Others(primary).Add(drag);
        }
        go.SetActive(true);
        return primary;
    }

    internal void ExtendToRevival()
    {
        // The native progress HUD reads this duration each frame. Keep the elapsed timer.
        Duration(this) = RescueSession.AidSeconds(true);
        interactableGroup = false;
        Others(this).Clear();
    }

    private void Setup(string id, RescueAction action, bool expired = false)
    {
        _id = id;
        _action = action;
        Others(this) = new List<InteractableBase>();
        Duration(this) = action == RescueAction.Begin ? RescueSession.AidSeconds(expired) : .15f;
        zoomIn = false;
        interactMarkerOffset = Vector3.up * .8f;
        bool zh = CoopLocalization.GetCurrentLanguage() == "zh-CN";
        InteractName = action switch
        {
            RescueAction.Drag => zh ? "拖拽" : "Drag",
            RescueAction.Release => zh ? "放下" : "Release",
            _ => zh ? "救起" : "Revive"
        };
    }

    protected override void Awake()
    {
        base.Awake();
        MarkerActive = false;
    }

    protected override bool IsInteractable() => !RescueSession.LocalDown && isActiveAndEnabled;

    protected override void OnInteractStart(CharacterMainControl character)
    {
        if (_action != RescueAction.Begin || character != CharacterMainControl.Main) return;
        _started = true;
        RescueSession.Request(RescueAction.Begin, _id);
    }

    protected override void OnUpdate(CharacterMainControl character, float deltaTime)
    {
        if ((character.transform.position - transform.position).sqrMagnitude > 2.25f * 2.25f) StopInteract();
    }

    protected override void OnInteractFinished()
    {
        if (!interactCharacter || interactCharacter != CharacterMainControl.Main) return;
        _started = false;
        var finish = RescueSession.IsBody(_id) ? RescueAction.FinishBody : RescueAction.Finish;
        RescueSession.Request(_action == RescueAction.Begin ? finish : _action, _id);
    }

    protected override void OnInteractStop()
    {
        if (!_started) return;
        _started = false;
        RescueSession.Request(RescueAction.Cancel, _id);
    }

    internal void Dismiss()
    {
        _started = false;
        if (Interacting) StopInteract();
        if (CharacterMainControl.Main && CharacterMainControl.Main.interactAction.MasterInteractableAround == this)
            CharacterMainControl.Main.RefreshInteractTarget();
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}

// Rescue prompts already contain translated text, not a key in the game's language table.
[HarmonyPatch(typeof(InteractableBase), nameof(InteractableBase.InteractName), MethodType.Getter)]
internal static class RescuePromptText
{
    private static bool Prefix(InteractableBase __instance, ref string __result)
    {
        if (__instance is not RescueInteraction) return true;
        __result = __instance._overrideInteractNameKey;
        return false;
    }
}
