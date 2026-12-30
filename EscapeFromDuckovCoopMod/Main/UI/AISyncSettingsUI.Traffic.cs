using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EscapeFromDuckovCoopMod;

public sealed partial class AISyncSettingsUI
{
    private void BuildTrafficSection(Transform parent)
    {
        var title = CoopLocalization.Get("ui.aiSettings.traffic.title");
        var hint = CoopLocalization.Get("ui.aiSettings.traffic.hint");
        var section = CreateSection(parent, title, hint, false, "aiSync");
        var heading = section.Find("Header/Title").GetComponent<TMP_Text>();
        heading.GetComponent<LayoutElement>().preferredWidth = -1f;
        heading.margin = new Vector4(0, 0, 30f, 0);
        heading.alignment = TextAlignmentOptions.MidlineLeft;
        var icon = new GameObject("TrafficInfo", typeof(Image)).GetComponent<Image>();
        icon.transform.SetParent(heading.transform, false);
        MModUI.StylePillImage(icon, WithAlpha(MModUI.ModernColors.Primary, 0.22f));
        icon.type = Image.Type.Simple;
        icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = icon.rectTransform.pivot = new Vector2(1f, 0.5f);
        icon.rectTransform.anchoredPosition = Vector2.zero;
        icon.rectTransform.sizeDelta = new Vector2(20f, 20f);
        var glyph = CreateText("Info", icon.transform, "i", 14, MModUI.ModernColors.TextPrimary, FontStyles.Bold);
        glyph.alignment = TextAlignmentOptions.Center;
        glyph.rectTransform.sizeDelta = icon.rectTransform.sizeDelta;
        glyph.raycastTarget = false;
        AddTooltipHandlers(heading.gameObject, hint, () =>
        {
            var rates = AITraffic.FormatRates();
            return string.IsNullOrEmpty(rates) ? CoopLocalization.Get("ui.aiSettings.traffic.empty") :
                CoopLocalization.Get("ui.aiSettings.traffic.subtitle") + "\n\n" + rates;
        });

        BuildNetworkFields(section, title);
        var toggle = CreateBoolField(section, CoopLocalization.Get("ui.aiSettings.lowBandwidthMode"),
            () => _workingSettings.LowBandwidthMode, v => _workingSettings.LowBandwidthMode = v,
            true, _defaultSettings.LowBandwidthMode, CoopLocalization.Get("ui.aiSettings.lowBandwidthMode.desc"));
        toggle.name = "LowBandwidthMode";
    }

    private GameObject _networkMenu;

    private void BuildNetworkFields(Transform section, string title)
    {
        var fields = new[] { NetworkFields.Upload, NetworkFields.Download, NetworkFields.Latency,
            NetworkFields.States, NetworkFields.Snapshots };
        var labels = System.Array.ConvertAll(fields, field =>
            CoopLocalization.Get("ui.aiSettings.traffic." + field.ToString().ToLowerInvariant()));
        var row = CreateFieldRow(section, CoopLocalization.Get("ui.aiSettings.traffic.overlay"), false,
            null, title + " " + string.Join(" ", labels));
        var list = CreateNetworkMenu();
        Button dropdown = null;
        dropdown = CreateFieldButton(row, "NetworkDropdown", "", Open);
        dropdown.GetComponent<LayoutElement>().preferredWidth = Mathf.Clamp(72f + string.Join(" · ", labels).Length * 8f, 380f, 560f);
        var caption = PrepareLabel(dropdown);
        caption.enableAutoSizing = true;
        caption.fontSizeMin = 12f;
        caption.fontSizeMax = 14f;
        caption.overflowMode = TextOverflowModes.Ellipsis;
        var arrow = CreateDropdownItemLabel(dropdown.transform);
        arrow.alignment = TextAlignmentOptions.MidlineRight;
        arrow.text = "▼";
        arrow.fontSize = 12f;
        arrow.rectTransform.offsetMax = new Vector2(-14f, 0f);
        arrow.raycastTarget = false;
        var checks = new Toggle[fields.Length];
        CreateResetButton(row, () => Select(NetworkFields.Default));

        for (var i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            void ToggleField() => Select(_workingGeneral.NetworkOverlay ^ field);
            var item = CreateFieldButton(list, "Network" + field, labels[i], ToggleField);
            PrepareLabel(item);
            var check = MModUI.Instance.CreateModernToggle("Selected", item.transform, false);
            var rect = (RectTransform)check.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-22f, 0f);
            rect.sizeDelta = new Vector2(20f, 20f);
            check.onValueChanged.AddListener(_ => ToggleField());
            checks[i] = check;
        }
        Refresh();

        void Open()
        {
            HideTooltip();
            // The settings canvas is nested and its own rect can be smaller than the screen.
            ((RectTransform)_networkMenu.transform).sizeDelta = ((RectTransform)_canvas.rootCanvas.transform).rect.size;
            var anchor = (RectTransform)dropdown.transform;
            list.position = anchor.TransformPoint(new Vector2(anchor.rect.xMin, anchor.rect.yMin - 6f));
            list.sizeDelta = new Vector2(anchor.rect.width, 204f);
            _networkMenu.SetActive(true);
        }

        void Select(NetworkFields selection)
        {
            // Applying AI settings would restart the snapshot timers for a local display change.
            _workingGeneral.NetworkOverlay = CoopAISettings.ActiveGeneral.NetworkOverlay = selection;
            Refresh();
        }

        void Refresh()
        {
            var selected = new List<string>();
            for (var i = 0; i < fields.Length; i++)
            {
                var on = (_workingGeneral.NetworkOverlay & fields[i]) != 0;
                checks[i].SetIsOnWithoutNotify(on);
                if (on) selected.Add(labels[i]);
            }
            caption.text = selected.Count == 0 ? CoopLocalization.Get("ui.aiSettings.traffic.versionOnly") :
                string.Join(" · ", selected);
        }

        static TMP_Text PrepareLabel(Button button)
        {
            var text = button.GetComponentInChildren<TMP_Text>();
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.rectTransform.offsetMin = new Vector2(14, 4);
            text.rectTransform.offsetMax = new Vector2(-40, -4);
            return text;
        }
    }

    private RectTransform CreateNetworkMenu()
    {
        // The game's TMP dropdown closes after each selection. Keep this list open until dismissed.
        _networkMenu = new GameObject("NetworkMenu", typeof(Image));
        _networkMenu.transform.SetParent(_canvas.transform, false);
        _networkMenu.SetActive(false);
        var blocker = _networkMenu.GetComponent<Image>();
        blocker.color = Color.clear;
        var dismiss = _networkMenu.AddComponent<Button>();
        dismiss.transition = Selectable.Transition.None;
        dismiss.onClick.AddListener(() => _networkMenu.SetActive(false));

        var list = new GameObject("NetworkOptions", typeof(Image)).GetComponent<Image>();
        list.transform.SetParent(_networkMenu.transform, false);
        list.rectTransform.pivot = new Vector2(0, 1);
        MModUI.StyleControlImage(list, MModUI.ModernColors.BgMedium);
        MModUI.AddControlChrome(list.gameObject, MModUI.ModernColors.InputBorder, MModUI.ModernColors.Shadow, new Vector2(0f, -3f));
        var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(8, 8, 8, 8);
        layout.spacing = 4;
        return list.rectTransform;
    }
}