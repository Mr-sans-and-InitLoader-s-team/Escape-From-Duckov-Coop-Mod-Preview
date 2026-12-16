using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EscapeFromDuckovCoopMod;

internal sealed class CoopModeCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    private Image _border, _selection;
    private RectTransform _surface;
    private CoopModePreview _preview;
    private CanvasGroup _details, _summary;
    private RectTransform _scrim;
    private Color _accent, _buttonColor;
    private float _amount, _detailAmount, _showDetailsAt;
    private bool _hovered, _focused, _active;

    internal static Button Create(Transform parent, bool shared, Vector2 position, Action<bool> select, CoopModePortrait settings)
    {
        var rect = Rect(shared ? "SharedCoopCard" : "IndependentCoopCard", parent, new Vector2(500, 760), position);
        var card = rect.gameObject.AddComponent<CoopModeCard>();
        card._accent = shared ? MModUI.ModernColors.Success : MModUI.ModernColors.Primary;
        var hitArea = rect.gameObject.AddComponent<Image>();
        hitArea.color = Color.clear;
        card._surface = Rect("Surface", rect, rect.sizeDelta, Vector2.zero);
        card._border = card._surface.gameObject.AddComponent<Image>();
        card._border.raycastTarget = false;
        MModUI.StyleCardImage(card._border, MModUI.ModernColors.InputBorder);
        var shadow = card._surface.gameObject.AddComponent<Shadow>();
        shadow.effectColor = MModUI.ModernColors.Shadow;
        shadow.effectDistance = new Vector2(0, -8);
        var background = Rect("Background", card._surface, new Vector2(496, 756), Vector2.zero);
        var cardColor = MModUI.GlassTheme.CardBg;
        MModUI.StyleCardImage(background.gameObject.AddComponent<Image>(), new Color(cardColor.r, cardColor.g, cardColor.b, .97f));
        background.GetComponent<Image>().raycastTarget = false;
        background.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        var button = rect.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.targetGraphic = hitArea;
        button.onClick.AddListener(() => select(shared));

        var atmosphere = Rect("PortraitBackdrop", background, new Vector2(496, 756), Vector2.zero);
        atmosphere.gameObject.AddComponent<CoopModeBackdrop>().Initialize(settings.backdrop, cardColor);
        var portrait = Rect("DuckPair", background, new Vector2(492, 500), new Vector2(0, 48));
        var image = portrait.gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        card._preview = portrait.gameObject.AddComponent<CoopModePreview>();
        card._preview.Initialize(image, shared, settings);
        card._scrim = Rect("BottomScrim", background, new Vector2(496, 298), Vector2.zero);
        card._scrim.anchorMin = card._scrim.anchorMax = new Vector2(.5f, 0);
        card._scrim.pivot = new Vector2(.5f, 0);
        card._scrim.anchoredPosition = Vector2.zero;
        var scrim = card._scrim.gameObject.AddComponent<CoopModeCardScrim>();
        scrim.color = new Color(cardColor.r, cardColor.g, cardColor.b, 1);
        scrim.raycastTarget = false;
        var key = shared ? "shared" : "independent";
        Text("Number", background, shared ? "02" : "01", 17, card._accent, new Vector2(40, 44), new Vector2(194, 332), TextAlignmentOptions.MidlineRight);
        var title = LocalizedText("ModeTitle", background, $"ui.coopMode.{key}.title", 28, MModUI.ModernColors.TextPrimary,
            new Vector2(380, 44), new Vector2(-24, 332), TextAlignmentOptions.MidlineLeft);
        title.fontStyle = FontStyles.Bold;
        title.enableAutoSizing = true;
        title.fontSizeMin = 18;
        title.fontSizeMax = 28;
        title.enableWordWrapping = false;
        LocalizedText("Tag", background, $"ui.coopMode.{key}.tag", 16, MModUI.ModernColors.TextSecondary,
            new Vector2(428, 30), new Vector2(0, 292), TextAlignmentOptions.MidlineLeft);

        var summary = Rect("Summary", background, new Vector2(428, 144), new Vector2(0, -208));
        card._summary = summary.gameObject.AddComponent<CanvasGroup>();
        LocalizedText("SummaryText", summary, $"ui.coopMode.{key}.summary", 19,
            MModUI.ModernColors.TextPrimary, summary.sizeDelta, Vector2.zero, TextAlignmentOptions.Left).lineSpacing = 12;
        var details = Rect("Details", background, new Vector2(428, 228), new Vector2(0, -165));
        card._details = details.gameObject.AddComponent<CanvasGroup>();
        card._details.alpha = 0;
        card._details.blocksRaycasts = false;
        LocalizedText("Description", details, $"ui.coopMode.{key}.detail", 18,
            MModUI.ModernColors.TextPrimary, details.sizeDelta, Vector2.zero, TextAlignmentOptions.Left).lineSpacing = 2;
        var selection = Rect("Select", background, new Vector2(428, 48), new Vector2(0, -324));
        card._selection = selection.gameObject.AddComponent<Image>();
        card._buttonColor = MModUITheme.IsDarkTheme ? card._accent : MModUI.ModernColors.Primary;
        MModUI.StyleControlImage(card._selection, card._buttonColor);
        card._selection.raycastTarget = false;
        LocalizedText("SelectLabel", selection, "ui.coopMode.select", 20,
            MModUI.ModernColors.PrimaryText, new Vector2(420, 44), Vector2.zero, TextAlignmentOptions.Center);
        return button;
    }

    private void Update()
    {
        var active = _hovered || _focused;
        if (_active != active)
        {
            _active = active;
            _showDetailsAt = Time.unscaledTime + .38f;
            _preview.SetHovered(active);
        }

        var target = active ? 1f : 0f;
        if (_amount != target)
        {
            _amount = Mathf.MoveTowards(_amount, target, Time.unscaledDeltaTime * 6);
            var eased = Mathf.SmoothStep(0, 1, _amount);
            _surface.anchoredPosition = Vector2.up * (7 * eased);
            _border.color = Color.Lerp(MModUI.ModernColors.InputBorder, _accent, eased);
            _selection.color = Color.Lerp(_buttonColor, MModUI.ModernColors.PrimaryHover, eased * .65f);
        }

        var details = active && Time.unscaledTime >= _showDetailsAt ? 1f : 0f;
        if (_detailAmount == details) return;
        _detailAmount = Mathf.MoveTowards(_detailAmount, details, Time.unscaledDeltaTime * 5);
        _summary.alpha = Mathf.Clamp01(1 - _detailAmount * 2);
        _details.alpha = Mathf.Clamp01(_detailAmount * 2 - 1);
        _scrim.sizeDelta = new Vector2(496, Mathf.SmoothStep(298, 412, _detailAmount));
    }

    public void OnPointerEnter(PointerEventData eventData) => _hovered = true;
    public void OnPointerExit(PointerEventData eventData) => _hovered = false;
    public void OnSelect(BaseEventData eventData) => _focused = true;
    public void OnDeselect(BaseEventData eventData) => _focused = false;

    internal static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 position)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    internal static TMP_Text Text(string name, Transform parent, string content, int size, Color color,
        Vector2 area, Vector2 position, TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft)
    {
        var label = Rect(name, parent, area, position).gameObject.AddComponent<TextMeshProUGUI>();
        label.text = content;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.raycastTarget = false;
        label.enableWordWrapping = true;
        label.lineSpacing = 8;
        return label;
    }

    internal static TMP_Text LocalizedText(string name, Transform parent, string key, int size, Color color,
        Vector2 area, Vector2 position, TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft)
    {
        var label = CoopLocalizedText.Bind(Text(name, parent, string.Empty, size, color, area, position, alignment), key);
        label.enableAutoSizing = true;
        label.fontSizeMin = size * .8f;
        label.fontSizeMax = size;
        return label;
    }
}
