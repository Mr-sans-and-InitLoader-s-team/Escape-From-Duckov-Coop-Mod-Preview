using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace EscapeFromDuckovCoopMod;

internal sealed class CoopModeSelectionUI : MonoBehaviour
{
    private Canvas _canvas;
    private MModUI _ui;
    private GameObject _root;
    private int _menu = -1;
    private bool _chosen;
    private bool _manual;
    private int _manualScene;
    private Title _title;
    private readonly List<(Light Light, int Mask)> _sceneLights = new();

    internal void Bind(Canvas canvas, MModUI ui) { _canvas = canvas; _ui = ui; }

    internal bool IsOpen => _root;

    internal static bool CanChoose => NetService.Instance?.networkStarted != true &&
        NetService.Instance?.isConnecting != true && SteamLobbyManager.Instance?.IsInLobby != true &&
        SteamLobbyManager.Instance?.IsLobbyRequestPending != true && !SceneLoader.IsSceneLoading && !ConnectionRecovery.Pending;

    internal void Show()
    {
        if (!CanChoose || _root || !_canvas) return;
        _manual = true;
        _manualScene = SceneManager.GetActiveScene().handle;
        Open();
    }

    private void Update()
    {
        var menu = SharedHomeEntry.MainMenuSceneActive;
        var handle = SceneManager.GetActiveScene().handle;
        if (menu && _menu != handle)
        {
            _menu = handle;
            _chosen = false;
            _title = FindObjectOfType<Title>();
        }
        if (menu && _title && _title.gameObject.activeInHierarchy)
        {
            Close();
            _ui.HideConnectionPanel();
            _manual = false;
            return;
        }
        if (!CanChoose || _manual && _manualScene != SceneManager.GetActiveScene().handle || !menu && !_manual)
        {
            Close();
            _manual = false;
            if (!menu) _menu = -1;
            return;
        }
        if (_manual) return;
        if (!_chosen && !_root && _canvas) Open();
    }

    private void Open()
    {
        _ui.HideConnectionPanel();
        UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if ((light.cullingMask & CoopModePreview.LayerMask) == 0) continue;
            _sceneLights.Add((light, light.cullingMask));
            light.cullingMask &= ~CoopModePreview.LayerMask;
        }
        _root = CoopModeCard.Rect("CoopModeSelection", _canvas.transform, Vector2.zero, Vector2.zero).gameObject;
        var rect = (RectTransform)_root.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;
        var backdrop = MModUI.ModernColors.BgDark;
        var presentation = CoopModePresentation.Load();
        var atmosphere = CoopModeCard.Rect("MenuBackdrop", rect, Vector2.zero, Vector2.zero);
        atmosphere.anchorMin = Vector2.zero;
        atmosphere.anchorMax = Vector2.one;
        var background = atmosphere.gameObject.AddComponent<CoopModeBackdrop>();
        background.Initialize(presentation.menuBackdrop, backdrop);
        background.raycastTarget = true;
        var content = CoopModeCard.Rect("Content", rect, new Vector2(1160, 980), Vector2.zero);
        CoopModeCard.LocalizedText("Eyebrow", content, "ui.coopMode.eyebrow", 13,
            MModUI.ModernColors.TextTertiary, new Vector2(1100, 24), new Vector2(0, 450), TMPro.TextAlignmentOptions.Center).characterSpacing = 5;
        CoopModeCard.LocalizedText("Title", content, "ui.coopMode.title", 36,
            MModUI.ModernColors.TextPrimary, new Vector2(1100, 60), new Vector2(0, 400), TMPro.TextAlignmentOptions.Center);
        var independent = CoopModeCard.Create(content, false, new Vector2(-270, -20), Choose, presentation.independent);
        var shared = CoopModeCard.Create(content, true, new Vector2(270, -20), Choose, presentation.shared);
        content.gameObject.AddComponent<CoopModeSelectionContent>().Init(rect, independent, shared);
        CoopModeCard.LocalizedText("Hint", content, "ui.coopMode.hint", 16,
            MModUI.ModernColors.TextSecondary, new Vector2(1120, 48), new Vector2(0, -447), TMPro.TextAlignmentOptions.Center);
    }

    private void Choose(bool shared)
    {
        if (!CanChoose) return;
        SharedHome.SetEnabled(shared);
        _chosen = true;
        Close();
        _ui.ShowConnectionPanel();
        _manual = false;
    }

    private void Close()
    {
        if (_root) Destroy(_root);
        foreach (var source in _sceneLights) if (source.Light) source.Light.cullingMask = source.Mask;
        _sceneLights.Clear();
    }

    private void OnDestroy() => Close();
}

internal sealed class CoopModeSelectionContent : MonoBehaviour
{
    private RectTransform _parent;
    private Button _independent, _shared;

    internal void Init(RectTransform parent, Button independent, Button shared)
    {
        _parent = parent;
        OnRectTransformDimensionsChange();
        _independent = independent;
        _shared = shared;
        independent.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = shared };
        shared.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = independent };
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.LeftArrow)) _independent.Select();
        else if (Input.GetKeyDown(KeyCode.RightArrow)) _shared.Select();
        else if (Input.GetKeyDown(KeyCode.Tab))
        {
            var events = UnityEngine.EventSystems.EventSystem.current;
            if (events && events.currentSelectedGameObject == _independent.gameObject) _shared.Select();
            else _independent.Select();
        }
    }

    private void OnRectTransformDimensionsChange()
    {
        if (!_parent) return;
        var size = _parent.rect.size;
        transform.localScale = Vector3.one * Mathf.Min(1, size.x / 1200, size.y / 1000);
    }
}
