using Duckov.Utilities;
using ItemStatsSystem;
using TMPro;
using UnityEngine.UI;

namespace EscapeFromDuckovCoopMod;

internal sealed partial class SaveBackupBrowser
{
    private readonly Button[] _tabs = new Button[4];
    private readonly (Image icon, TMP_Text name, TMP_Text description)[] _cells = new (Image, TMP_Text, TMP_Text)[15];
    private readonly List<(int id, string name, Sprite icon, string description)> _items = new();
    private readonly List<int> _matches = new();
    private TMP_InputField _search;
    private TMP_Text _pageLabel, _empty;
    private Button _previous, _next;
    private int _page;

    private void ShowPreview()
    {
        var played = _preview.Played;
        var values = new[]
        {
            (_preview.Level.HasValue ? Text("level") : "EXP", _preview.Level?.ToString() ?? _preview.Experience?.ToString("N0")),
            (Text("day"), _preview.Day?.ToString()),
            (Text("time"), played.HasValue ? $"{(long)played.Value.TotalHours}:{played.Value.Minutes:00}:{played.Value.Seconds:00}" : null),
            (Text("quests"), _preview.Quests?.ToString()),
            (Text("money"), _preview.Money?.ToString("N0"))
        };
        for (var i = 0; i < values.Length; i++)
        {
            var card = Card(_details, "Progress" + i, i * 166, 0, 158, 88);
            Label(card, "Label", values[i].Item1, 12, 9, 134, 25, 15);
            Label(card, "Value", values[i].Item2 ?? "—", 12, 36, 134, 40, 23, true);
        }

        var keys = new[] { "storage", "gear", "bag", "safe" };
        for (var i = 0; i < _tabs.Length; i++)
        {
            var tab = i;
            var count = _preview.Items[i]?.Count.ToString() ?? "—";
            if (i == 0 && _preview.Capacity.HasValue) count += "/" + _preview.Capacity;
            _tabs[i] = ActionButton(_details, keys[i], Text(keys[i]) + "  " + count, () => SelectTab(tab),
                i == 0 ? 0 : 192 + (i - 1) * 122, 108, i == 0 ? 184 : 114, 42);
        }
        _search = _ui.CreateModernInputField("Search", _details, Text("search"), "");
        Place(_search.transform, 566, 108, 256, 42);
        _search.onValueChanged.AddListener(Filter);

        // Reuse a single page even for warehouses with hundreds of occupied slots.
        for (var i = 0; i < _cells.Length; i++)
        {
            var card = Card(_details, "Item" + i, i % 3 * 277, 168 + i / 3 * 79, 268, 71);
            var icon = Area(card, "Icon", 10, 10, 51, 51).gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            var name = Label(card, "Name", "", 72, 7, 186, 32, 16, true);
            var description = Label(card, "Details", "", 72, 39, 186, 24, 14);
            _cells[i] = (icon, name, description);
        }
        _empty = Label(_details, "Empty", "", 26, 254, 770, 128, 18, false, TextAlignmentOptions.Center);
        _previous = ActionButton(_details, "PreviousPage", "<", () => ShowPage(_page - 1), 262, 574, 48, 42);
        _pageLabel = Label(_details, "Page", "", 318, 574, 186, 42, 16, true, TextAlignmentOptions.Center);
        _next = ActionButton(_details, "NextPage", ">", () => ShowPage(_page + 1), 512, 574, 48, 42);
        SelectTab(0);
    }

    private void SelectTab(int index)
    {
        for (var i = 0; i < _tabs.Length; i++) Highlight(_tabs[i], i == index);
        _search.SetTextWithoutNotify("");
        _items.Clear();
        var rows = _preview.Items[index];
        if (rows != null)
        {
            foreach (var (position, item) in rows)
            {
                var meta = ItemAssetsCollection.GetMetaData(item.typeID);
                var name = string.IsNullOrWhiteSpace(meta.DisplayNameKey) ? "ID " + item.typeID : meta.DisplayName;
                var detail = position + "   ×" + item.StackCount;
                var durability = item.variables.Find(v => v.Key == "Durability" && v.DataType == CustomDataType.Float);
                if (durability != null) detail += "   " + Text("durability", durability.GetFloat().ToString("0.#"));
                _items.Add((item.typeID, name, meta.icon ? meta.icon : GameplayDataSettings.UIStyle.FallbackItemIcon, detail));
            }
        }
        _empty.text = Text(rows == null ? "missing" : _items.Count == 0 ? "empty" : "noMatches");
        Filter("");
    }

    private void Filter(string query)
    {
        query = query.Trim();
        _matches.Clear();
        for (var i = 0; i < _items.Count; i++)
            if (query.Length == 0 || _items[i].name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                _items[i].id.ToString() == query) _matches.Add(i);
        ShowPage(0);
    }

    private void ShowPage(int page)
    {
        var pages = (_matches.Count + _cells.Length - 1) / _cells.Length;
        _page = Mathf.Clamp(page, 0, Math.Max(0, pages - 1));
        _pageLabel.text = pages == 0 ? "" : $"{_page + 1}   /   {pages}";
        _previous.interactable = _page > 0;
        _next.interactable = _page + 1 < pages;
        _empty.gameObject.SetActive(pages == 0);
        for (var i = 0; i < _cells.Length; i++)
        {
            var row = _page * _cells.Length + i;
            var cell = _cells[i];
            cell.name.transform.parent.gameObject.SetActive(row < _matches.Count);
            if (row >= _matches.Count) continue;
            var item = _items[_matches[row]];
            cell.icon.sprite = item.icon;
            cell.icon.enabled = item.icon;
            cell.name.text = item.name;
            cell.description.text = item.description;
        }
    }
}
