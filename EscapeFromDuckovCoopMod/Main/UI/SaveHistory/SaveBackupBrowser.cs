using System.IO;
using Saves;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Colors = EscapeFromDuckovCoopMod.MModUI.ModernColors;
using Glass = EscapeFromDuckovCoopMod.MModUI.GlassTheme;

namespace EscapeFromDuckovCoopMod;

internal sealed partial class SaveBackupBrowser : MonoBehaviour
{
    private MModUI _ui;
    private Transform _panel, _list, _details;
    private TMP_Text _slotLabel, _activeLabel, _message;
    private Button _regular, _raid, _restore, _previousSlot, _nextSlot;
    private int[] _slots;
    private int _slotIndex;
    private bool _beforeRaid, _available;
    private SaveBackupPreview _preview;
    private int Slot => _slots[_slotIndex];
    private static string Text(string key, params object[] args) => CoopLocalization.Get("ui.backups." + key, args);

    internal static SaveBackupBrowser Open(MModUI ui, Transform canvas)
    {
        var browser = Shade(canvas, "BackupBrowser").AddComponent<SaveBackupBrowser>();
        browser._ui = ui;
        browser.Build();
        return browser;
    }

    private void Build()
    {
        _panel = Panel(transform, "BackupPanel", 1192, 800);
        Label(_panel, "Title", Text("title"), 28, 16, 540, 48, 28, true);
        _activeLabel = Label(_panel, "Current", "", 670, 20, 430, 40, 17, false, TextAlignmentOptions.Right);
        ActionButton(_panel, "Close", "×", Back, 1126, 20, 40, 40, 24);
        var left = Card(_panel, "History", 24, 82, 298, 620);
        _slotLabel = Label(left, "SourceSlot", "", 54, 12, 190, 46, 19, true, TextAlignmentOptions.Center);
        _previousSlot = ActionButton(left, "PreviousSlot", "<", () => ChangeSlot(-1), 12, 14, 40, 40);
        _nextSlot = ActionButton(left, "NextSlot", ">", () => ChangeSlot(1), 246, 14, 40, 40);
        _regular = ActionButton(left, "SessionBackups", Text("regular"), () => ListFiles(false), 12, 68, 132, 38);
        _raid = ActionButton(left, "RaidBackups", Text("raid"), () => ListFiles(true), 154, 68, 132, 38);
        _list = Area(left, "Files", 12, 122, 274, 490);
        _details = Area(_panel, "Preview", 344, 82, 822, 620);
        _message = Label(_panel, "Status", "", 30, 724, 880, 52, 16);
        _restore = ActionButton(_panel, "Restore", Text("restore"), ChooseDestination, 934, 724, 232, 52, 18);
        Highlight(_restore, true);
        _available = SaveBackupRestore.Available;
        try
        {
            RefreshSlots(SavesSystem.CurrentSlot);
            ChangeSlot(0);
        }
        catch (Exception e) { ReportError(e); }
        _panel.GetComponent<CanvasGroup>().alpha = 0f;
        _ui.StartCoroutine(_ui.AnimatePanel(_panel.gameObject, true));
    }

    private void Update()
    {
        if (!_ui.showUI || SceneLoader.IsSceneLoading) { Destroy(gameObject); return; }
        var available = SaveBackupRestore.Available;
        if (_available == available) return;
        _available = available;
        if (_dialog) Back();
        UpdateStatus();
    }

    private void OnDestroy()
    {
        _preview = null;
        _pending = null;
        _items.Clear();
    }

    internal void Back()
    {
        if (_dialog)
        {
            Destroy(_dialog);
            _pending = null;
            _panel.GetComponent<CanvasGroup>().interactable = true;
        }
        else Destroy(gameObject);
    }

    private void RefreshSlots(int source)
    {
        _slots = CoopSaveBackup.Slots();
        _slotIndex = Math.Max(0, Array.IndexOf(_slots, source));
        _previousSlot.gameObject.SetActive(_slots.Length > 1);
        _nextSlot.gameObject.SetActive(_slots.Length > 1);
        _activeLabel.text = Text("current", SavesSystem.CurrentSlot);
    }

    private void ChangeSlot(int step)
    {
        if (_slots == null) return;
        _slotIndex = (_slotIndex + step + _slots.Length) % _slots.Length;
        _slotLabel.text = Text("slot", Slot);
        ListFiles(false);
    }

    private void ListFiles(bool raid, string selected = null)
    {
        if (_slots == null) return;
        _beforeRaid = raid;
        Highlight(_regular, !raid);
        Highlight(_raid, raid);
        Clear(_list);
        Clear(_details);
        _preview = null;
        UpdateStatus();
        try
        {
            var files = CoopSaveBackup.List(Slot, raid);
            if (files.Length == 0)
            {
                Label(_details, "Empty", Text("noBackups"), 30, 220, 762, 120, 20, false, TextAlignmentOptions.Center);
                return;
            }
            Button choice = null;
            FileInfo source = null;
            for (var i = 0; i < files.Length; i++)
            {
                var file = files[i];
                var caption = file.LastWriteTime.ToString("yyyy-MM-dd   HH:mm:ss") + "\n<size=85%>" +
                    (i == 0 ? Text("latest") + "    " : "") + $"{file.Length / 1024f:N1} KB</size>";
                Button row = null;
                row = ActionButton(_list, file.Name, caption, () => SelectFile(file, row), 0, i * 98, 274, 84, 17);
                if (i == 0 || file.FullName == selected) { choice = row; source = file; }
            }
            SelectFile(source, choice);
        }
        catch (Exception e) { ReportError(e); }
    }

    private void SelectFile(FileInfo file, Button choice)
    {
        foreach (var button in _list.GetComponentsInChildren<Button>()) Highlight(button, button == choice);
        Clear(_details);
        _preview = null;
        try
        {
            file.Refresh();
            _preview = new SaveBackupPreview(Slot, file);
            ShowPreview();
            UpdateStatus();
        }
        catch (Exception e)
        {
            Clear(_details);
            _preview = null;
            Label(_details, "Unreadable", Text("invalid"), 30, 220, 762, 120, 20, true, TextAlignmentOptions.Center);
            ReportError(e);
        }
    }

    private void UpdateStatus(string message = null)
    {
        _restore.interactable = _available && _preview?.Complete == true;
        _message.color = Colors.TextSecondary;
        _message.text = message ?? (!_available ? Text("offline") : _preview != null && !_preview.Complete ? Text("incomplete") : Text("hint"));
    }

    private void ReportError(Exception e)
    {
        CoopSessionLog.Write("Save", $"Backup browser: {e}");
        UpdateStatus(Text("error"));
        _message.color = Colors.Error;
    }

    private static GameObject Shade(Transform parent, string name)
    {
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.rectTransform.anchorMin = Vector2.zero;
        image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.sizeDelta = Vector2.zero;
        image.color = new Color(.035f, .065f, .11f, .7f);
        return image.gameObject;
    }

    private Transform Panel(Transform parent, string name, float width, float height)
    {
        var panel = _ui.CreateModernPanel(name, parent, new Vector2(width, height), Vector2.zero);
        var rect = (RectTransform)panel.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
        rect.anchoredPosition = Vector2.zero;
        var color = Glass.PanelBg;
        color.a = .98f;
        panel.GetComponent<Image>().color = color;
        return rect;
    }

    private static void Place(Transform node, float x, float y, float width, float height)
    {
        var rect = (RectTransform)node;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static Transform Area(Transform parent, string name, float x, float y, float width, float height)
    {
        var node = new GameObject(name, typeof(RectTransform)).transform;
        node.SetParent(parent, false);
        Place(node, x, y, width, height);
        return node;
    }

    private static Transform Card(Transform parent, string name, float x, float y, float width, float height)
    {
        var node = Area(parent, name, x, y, width, height);
        MModUI.StyleCardImage(node.gameObject.AddComponent<Image>(), Color.Lerp(Glass.CardBg, Colors.Primary, .085f));
        return node;
    }

    private static TMP_Text Label(Transform parent, string name, string text, float x, float y, float width, float height,
        int size, bool bold = false, TextAlignmentOptions alignment = TextAlignmentOptions.Left)
    {
        var label = Area(parent, name, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
        label.text = text;
        label.color = bold ? Colors.TextPrimary : Colors.TextSecondary;
        label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        label.enableAutoSizing = true;
        label.fontSizeMin = 12;
        label.fontSizeMax = size;
        label.alignment = alignment;
        label.enableWordWrapping = true;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.richText = false;
        label.raycastTarget = false;
        return label;
    }

    private Button ActionButton(Transform parent, string name, string text, UnityEngine.Events.UnityAction click,
        float x, float y, float width, float height, int size = 16)
    {
        var button = _ui.CreateModernButton(name, parent, text, click, width, Glass.ButtonBg, height, size);
        Place(button.transform, x, y, width, height);
        return button;
    }

    private static void Highlight(Button button, bool active) =>
        MModUI.ApplyButtonColors(button, active ? Colors.Primary : Glass.ButtonBg);

    private static void Clear(Transform parent)
    {
        foreach (Transform child in parent)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }
}
