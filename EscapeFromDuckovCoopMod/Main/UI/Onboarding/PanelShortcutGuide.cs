using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static EscapeFromDuckovCoopMod.CoopModeCard;

namespace EscapeFromDuckovCoopMod;

internal sealed class PanelShortcutGuide : MonoBehaviour
{
    private const string Seen = "EscapeFromDuckovCoopMod.PanelShortcutSeen";
    private RectTransform _root, _hint, _focus, _card, _key;
    private CanvasGroup _group;
    private Image _shade, _halo;
    private TMP_Text _step, _title, _details;
    private string _shortcut;
    private float _started, _changed, _exit = -1;
    private bool _hidden, _completed;
    private Vector2 _origin;

    internal static PanelShortcutGuide Begin(MModUI ui, Transform canvas, RectTransform hint)
    {
        if (!hint || PlayerPrefs.GetInt(Seen, 0) != 0) return null;
        var root = Rect("PanelShortcutGuide", canvas, Vector2.zero, Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        var guide = root.gameObject.AddComponent<PanelShortcutGuide>();
        try
        {
            guide.Build(ui, root, hint);
            return guide;
        }
        catch (Exception e)
        {
            Destroy(root.gameObject);
            Debug.LogWarning($"[Coop] Could not open shortcut guide: {e}");
            return null;
        }
    }

    private void Build(MModUI ui, RectTransform root, RectTransform hint)
    {
        _root = root;
        _hint = hint;
        _shortcut = PanelShortcutHint.Key(ui);
        _started = _changed = Time.unscaledTime;
        _group = gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 0;
        _shade = gameObject.AddComponent<Image>();
        EventSystem.current?.SetSelectedGameObject(null);

        _focus = Rect("Spotlight", root, Vector2.zero, Vector2.zero);
        _halo = Box("Glow", _focus, hint.sizeDelta, Vector2.zero, MModUITheme.Primary);
        Box("Rim", _focus, hint.sizeDelta + new Vector2(10, 10), Vector2.zero, MModUITheme.PrimaryText);
        PanelShortcutHint.Create(ui, _focus, true);

        _card = Rect("Callout", _focus, new Vector2(494, 172), Vector2.up * 137);
        var paper = MModUITheme.BgLight;
        var accent = MModUITheme.UseChineseNewYearTheme ? MModUITheme.ButtonBg : MModUITheme.Primary;
        var background = _card.gameObject.AddComponent<Image>();
        MModUI.StyleCardImage(background, paper);
        var shadow = _card.gameObject.AddComponent<Shadow>();
        shadow.effectDistance = Vector2.down * 6;
        shadow.effectColor = MModUITheme.Shadow;
        var arrow = Rect("Pointer", _card, new Vector2(19, 19), Vector2.down * 85);
        arrow.localEulerAngles = Vector3.forward * 45;
        arrow.gameObject.AddComponent<Image>().color = paper;

        var keyInk = MModUITheme.UseChineseNewYearTheme ? MModUITheme.ButtonText : MModUITheme.PrimaryText;
        var counter = Box("Progress", _card, new Vector2(64, 30), new Vector2(-190, 54), accent);
        _step = Text("Step", counter.transform, "1 / 2", 16, keyInk, counter.rectTransform.sizeDelta,
            Vector2.zero, TextAlignmentOptions.Center);
        _step.fontStyle = FontStyles.Bold;
        LocalizedText("GuideName", _card, "ui.guide.shortcut", 16, MModUITheme.TextSecondary,
            new Vector2(222, 30), new Vector2(-30, 54), TextAlignmentOptions.Left);
        var skip = ui.CreateModernButton("SkipGuide", _card, CoopLocalization.Get("ui.guide.skip"), Skip,
            110, MModUITheme.InputBg, 36, 16);
        var skipRect = (RectTransform)skip.transform;
        skipRect.sizeDelta = new Vector2(110, 36);
        skipRect.anchoredPosition = new Vector2(170, 53);
        skip.GetComponentInChildren<TMP_Text>().color = MModUITheme.TextSecondary;
        skip.navigation = new Navigation { mode = Navigation.Mode.None };

        var baseColor = Color.Lerp(accent, Color.black, .22f);
        Box("KeyBase", _card, new Vector2(82, 72), new Vector2(-181, -25), baseColor);
        var face = Box("KeyFace", _card, new Vector2(82, 70), new Vector2(-181, -17), accent);
        _key = face.rectTransform;
        face.raycastTarget = true;
        var press = face.gameObject.AddComponent<Button>();
        press.targetGraphic = face;
        press.navigation = new Navigation { mode = Navigation.Mode.None };
        press.onClick.AddListener(ui.ToggleConnectionPanel);
        var symbol = Text("Key", _key, _shortcut, 48, keyInk, _key.sizeDelta, Vector2.zero, TextAlignmentOptions.Center);
        symbol.fontStyle = FontStyles.Bold;
        symbol.enableAutoSizing = true;
        symbol.fontSizeMin = 13;
        symbol.fontSizeMax = 48;
        symbol.enableWordWrapping = false;
        _title = Text("Title", _card, "", 26, MModUITheme.TextPrimary, new Vector2(341, 40), new Vector2(53, 4), TextAlignmentOptions.Left);
        _title.fontStyle = FontStyles.Bold;
        _title.enableAutoSizing = true;
        _title.fontSizeMin = 18;
        _title.fontSizeMax = 26;
        _title.enableWordWrapping = false;
        _details = Text("Details", _card, "", 19, Color.Lerp(MModUITheme.TextSecondary, MModUITheme.TextPrimary, .4f),
            new Vector2(341, 58), new Vector2(53, -40), TextAlignmentOptions.Left);
        _details.enableAutoSizing = true;
        _details.fontSizeMin = 15;
        _details.fontSizeMax = 19;
        SetCopy();
    }

    private static Image Box(string name, Transform parent, Vector2 size, Vector2 position, Color color)
    {
        var image = Rect(name, parent, size, position).gameObject.AddComponent<Image>();
        MModUI.StyleControlImage(image, color);
        image.raycastTarget = false;
        return image;
    }

    private void SetCopy()
    {
        _title.text = CoopLocalization.Get(_hidden ? "ui.guide.show" : "ui.guide.hide");
        _details.text = CoopLocalization.Get(_hidden ? "ui.guide.again" : "ui.guide.try", _shortcut);
    }

    internal void OnToggle(bool visible)
    {
        if (_exit >= 0) return;
        if (visible) { Finish(true); return; }
        _hidden = true;
        _changed = Time.unscaledTime;
        _step.text = "2 / 2";
        SetCopy();
    }

    internal void Skip() => Finish(false);

    private void Finish(bool completed)
    {
        if (_exit >= 0) return;
        _completed = completed;
        _exit = Time.unscaledTime;
        _group.blocksRaycasts = _group.interactable = false;
        PlayerPrefs.SetInt(Seen, 1);
        PlayerPrefs.Save();
    }

    private void LateUpdate()
    {
        if (!_hint || !SharedHomeEntry.MainMenuSceneActive)
        {
            Destroy(gameObject);
            return;
        }

        var now = Time.unscaledTime;
        var reveal = Mathf.SmoothStep(0, 1, (now - _started - .16f) / .25f);
        var dismiss = _exit < 0 ? 0 : Mathf.SmoothStep(0, 1, (now - _exit) / (_completed ? .34f : .18f));
        if (dismiss >= 1) { Destroy(gameObject); return; }
        _group.alpha = reveal * (1 - dismiss);
        if (!_hidden || _completed) _origin = _root.InverseTransformPoint(_hint.TransformPoint(_hint.rect.center));
        var shift = _hidden ? Mathf.SmoothStep(0, 1, (now - _changed) / .32f) : 0;
        if (_completed) shift *= 1 - dismiss;
        var point = Vector2.Lerp(_origin, Vector2.down * 110, shift);
        var bounds = _root.rect;
        point.x = Mathf.Clamp(point.x, bounds.xMin + 263, bounds.xMax - 263);
        point.y = Mathf.Clamp(point.y, bounds.yMin + 45, bounds.yMax - 252);
        _focus.anchoredPosition = point;
        _shade.color = new Color(.01f, .035f, .085f, Mathf.Lerp(.64f, .42f, shift));
        var wave = .5f + .5f * Mathf.Sin((now - _started) * 4);
        _halo.rectTransform.sizeDelta = _hint.sizeDelta + Vector2.one * (19 + 12 * wave);
        _halo.canvasRenderer.SetAlpha(.65f - .4f * wave);
        _card.anchoredPosition = Vector2.up * (135 + 4 * wave + 12 * (1 - reveal + dismiss));
        var press = Mathf.PingPong(now - _changed, .825f);
        var depth = Mathf.SmoothStep(0, 1, (press - .6f) / .2f);
        if (_hidden) depth = Mathf.Max(depth, Mathf.SmoothStep(1, 0, (now - _changed) / .22f));
        _key.anchoredPosition = new Vector2(-181, -17 - 7 * depth);
    }
}
