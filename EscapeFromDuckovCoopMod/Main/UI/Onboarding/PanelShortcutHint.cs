using TMPro;
using UnityEngine.UI;
using static EscapeFromDuckovCoopMod.CoopModeCard;

namespace EscapeFromDuckovCoopMod;

internal static class PanelShortcutHint
{
    internal static string Key(MModUI ui) => ui.toggleUIKey == KeyCode.Equals ? "=" : ui.toggleUIKey.ToString();

    internal static RectTransform Create(MModUI ui, Transform parent, bool highlighted = false)
    {
        var caption = CoopLocalization.Get("ui.hint.toggleUI", string.Empty).Trim();
        var rect = Rect("PanelShortcut", parent, new Vector2(150, 32), Vector2.zero);
        var image = rect.gameObject.AddComponent<Image>();
        MModUI.StyleControlImage(image, Color.white);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(ui.ToggleConnectionPanel);
        var accent = MModUITheme.Primary;
        MModUI.ApplyButtonColors(button, highlighted ? accent : new Color(accent.r, accent.g, accent.b, .12f));
        var keycap = Rect("Keycap", rect, new Vector2(31, 24), Vector2.zero);
        var ink = highlighted ? MModUITheme.PrimaryText : MModUITheme.TextPrimary;
        MModUI.StyleToggleBoxImage(keycap.gameObject.AddComponent<Image>(), highlighted ? MModUITheme.PrimaryText : accent);
        var key = Text("Key", keycap, Key(ui), 20, highlighted ? accent : MModUITheme.PrimaryText,
            new Vector2(31, 32), Vector2.zero, TextAlignmentOptions.Center);
        key.fontStyle = FontStyles.Bold;
        key.enableWordWrapping = false;
        key.enableAutoSizing = true;
        key.fontSizeMin = 10;
        key.fontSizeMax = 20;
        var label = Text("Action", rect, caption, 15, ink, new Vector2(180, 26), new Vector2(18, 0), TextAlignmentOptions.Center);
        label.enableWordWrapping = false;
        label.rectTransform.sizeDelta = new Vector2(label.preferredWidth + 4, 26);
        rect.sizeDelta = new Vector2(label.rectTransform.sizeDelta.x + 56, 32);
        keycap.anchoredPosition = new Vector2(21 - rect.sizeDelta.x / 2, 0);

        if (!highlighted)
        {
            var slot = Rect("ShortcutSlot", parent, rect.sizeDelta, Vector2.zero);
            slot.gameObject.AddComponent<LayoutElement>().minWidth = rect.sizeDelta.x;
            rect.SetParent(slot, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, .5f);
            rect.anchoredPosition = Vector2.zero;
        }
        return rect;
    }
}
