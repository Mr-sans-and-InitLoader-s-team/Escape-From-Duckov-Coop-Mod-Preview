using System.Collections;
using Saves;
using TMPro;
using UnityEngine.UI;
using Colors = EscapeFromDuckovCoopMod.MModUI.ModernColors;
using Glass = EscapeFromDuckovCoopMod.MModUI.GlassTheme;
using static EscapeFromDuckovCoopMod.CoopModeCard;

namespace EscapeFromDuckovCoopMod;

internal sealed class RoomPanel
{
    private readonly MModUI _ui;
    private readonly MModUIComponents _parts;
    private readonly CanvasGroup _browser, _page;
    private readonly RectTransform _scroll, _members;
    private readonly Transform _standalone;
    private readonly TMP_Text _title, _count, _mode, _transport, _save, _hint, _action;
    private Coroutine _transition;
    private bool _showRoom;

    internal static bool Hosting => NetService.Instance is { networkStarted: true, IsServer: true } ||
        SteamLobbyManager.Instance is { IsInLobby: true, IsHost: true };
    internal static bool Joined => NetService.Instance?.connectedPeer?.ConnectionState == ConnectionState.Connected;
    internal static bool InSession => Hosting || Joined || ConnectionRecovery.Pending ||
        NetService.Instance?.isConnecting == true || SteamLobbyManager.Instance is { IsInLobby: true } or { IsLobbyRequestPending: true };
    internal bool ShowingRoom => _showRoom;
    internal bool Visible => _page.gameObject.activeSelf;

    internal RoomPanel(MModUI ui, MModUIComponents parts, GameObject playerScroll)
    {
        _ui = ui;
        _parts = parts;
        _browser = parts.ConnectionPage.AddComponent<CanvasGroup>();
        _scroll = (RectTransform)playerScroll.transform;
        _standalone = _scroll.parent;
        var root = Rect("RoomPage", parts.MainPanel.transform, Vector2.zero, Vector2.zero);
        root.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
        _page = root.gameObject.AddComponent<CanvasGroup>();

        var roster = Card(root, "RoomMembers", 684, 636, -232, 28);
        Heading(roster, "Members", "ui.room.members", 390, -123, 278);
        _count = Caption(roster, "MemberCount", 208, 214, 278, TextAlignmentOptions.Right);
        _count.fontStyle = FontStyles.Bold;
        _count.color = Colors.Primary;
        _members = Rect("MemberList", roster, new Vector2(656, 550), new Vector2(0, -28));
        _members.gameObject.AddComponent<VerticalLayoutGroup>();

        var footer = ui.CreateStatusBar(root);
        Place(footer.transform, 684, 44, -232, -324);
        ui.CreateText("Status", footer.transform, CoopLocalization.Get("ui.room.hideHint"), 14, Colors.TextSecondary);
        PanelShortcutHint.Create(ui, footer.transform);

        var details = Card(root, "RoomDetails", 446, 340, 351, 176);
        _title = Heading(details, "RoomTitle", "ui.room.details", 394, 0, 130);
        _title.richText = false;
        _title.overflowMode = TextOverflowModes.Ellipsis;
        _mode = Value(details, "CoopMode", "ui.mode.current", 56);
        _transport = Value(details, "Transport", "ui.transport.label", -20);
        _save = Value(details, "Save", "ui.room.progress", -96);

        var controls = Card(root, "RoomControls", 446, 128, 351, -72);
        Heading(controls, "QuickActions", "ui.actions.quickActions", 394, 0, 32);
        Place(ui.CreateModernButton("RoomBackups", controls, CoopLocalization.Get("ui.backups.title"),
            ui.OpenSaveBackups, height: 44).transform, 192, 44, -102, -20);
        Place(ui.CreateModernButton("RoomSettings", controls, CoopLocalization.Get("ui.actions.settings"),
            ui.ToggleAISyncSettings, height: 44).transform, 192, 44, 102, -20);

        var exit = Card(root, "RoomExit", 446, 196, 351, -248);
        _hint = Text("Hint", exit, "", 17, Colors.TextSecondary, new Vector2(394, 90), new Vector2(0, 37), TextAlignmentOptions.Left);
        _hint.enableAutoSizing = true;
        _hint.fontSizeMin = 14;
        _hint.fontSizeMax = 17;
        var button = ui.CreateModernButton("LeaveRoom", exit, "", () => ui.RequestRoomExit(), color: Colors.Error, height: 56, fontSize: 20);
        Place(button.transform, 394, 56, 0, -45);
        _action = button.GetComponentInChildren<TMP_Text>();
        root.gameObject.SetActive(false);
    }

    internal void Refresh(bool immediate = false)
    {
        var active = InSession;
        if (_showRoom != active || immediate && _transition != null)
        {
            _showRoom = active;
            if (_transition != null) _ui.StopCoroutine(_transition);
            _transition = null;
            if (immediate) Swap(active);
            else _transition = _ui.StartCoroutine(Transition(active));
        }
        if (!active) return;

        var host = Hosting;
        var waiting = !host && !Joined;
        var shared = SharedHome.Enabled;
        var steam = _ui.TransportMode == NetworkTransportMode.SteamP2P;
        _parts.ModeIndicator.color = waiting ? Colors.Warning : Colors.Success;
        _parts.ModeText.text = CoopLocalization.Get(waiting ? "ui.status.connecting" : host ? "ui.room.host" : "ui.status.connected");
        var title = CoopLocalization.Get("ui.room.details");
        _mode.text = CoopLocalization.Get(waiting ? "ui.status.connecting" : shared ? "ui.coopMode.shared.title" : "ui.coopMode.independent.title");
        _transport.text = CoopLocalization.Get(steam ? "ui.transport.mode.steam" : "ui.transport.mode.direct");
        _save.text = waiting ? "—" : shared && !host ? CoopLocalization.Get("ui.room.hostSave") : CoopLocalization.Get("ui.backups.slot", SavesSystem.CurrentSlot);
        _hint.text = CoopLocalization.Get(waiting ? "ui.status.connecting" : host ? "ui.room.closeHint" : shared ? "ui.room.sharedHint" : "ui.room.independentHint");
        _action.text = CoopLocalization.Get(host ? "ui.room.close" : waiting ? "ui.room.cancelJoin" : "ui.steam.leaveLobby");
        var count = host ? 1 + (_ui.Service.netManager?.ConnectedPeersCount ?? 0) : 1 + _ui.Service.clientPlayerStatuses.Count;
        var lobby = SteamLobbyManager.Instance;
        if (steam && lobby && lobby.IsInLobby && lobby.TryGetLobbyInfo(lobby.CurrentLobbyId, out var info))
        {
            if (!string.IsNullOrWhiteSpace(info.LobbyName)) title = info.LobbyName;
            _count.text = $"{count} / {info.MaxMembers}";
        }
        else _count.text = waiting ? "—" : count.ToString();
        _title.text = title;
    }

    private IEnumerator Transition(bool enter)
    {
        if (!enter) yield return Fade(_page, false);
        if (!_page) yield break;
        Swap(enter);
        yield return Fade(enter ? _page : _browser, true);
        _transition = null;
    }

    private static IEnumerator Fade(CanvasGroup group, bool show)
    {
        group.interactable = false;
        var start = show ? 0f : group.alpha;
        for (var t = 0f; group && t < 1; t += Time.unscaledDeltaTime / .15f)
        {
            group.alpha = Mathf.SmoothStep(start, show ? 1f : 0f, t);
            yield return null;
        }
        if (!group) yield break;
        group.alpha = show ? 1 : 0;
        group.interactable = show;
    }

    private void Swap(bool enter)
    {
        _parts.ConnectionPage.SetActive(!enter);
        _page.gameObject.SetActive(enter);
        var current = enter ? _page : _browser;
        current.alpha = 1;
        current.interactable = true;
        _ui.showPlayerStatusWindow = false;
        _parts.PlayerStatusPanel.SetActive(false);
        _scroll.GetComponent<Image>().enabled = !enter;
        _scroll.SetParent(enter ? _members : _standalone, false);
        _ui.RebuildPlayerList();
    }

    private static RectTransform Card(RectTransform root, string name, float w, float h, float x, float y)
    {
        var rect = Rect(name, root, new Vector2(w, h), new Vector2(x, y));
        MModUI.StyleCardImage(rect.gameObject.AddComponent<Image>(), Glass.CardBg);
        return rect;
    }

    internal static void Place(Transform node, float w, float h, float x, float y)
    {
        var rect = (RectTransform)node;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
    }

    private static TMP_Text Caption(Transform parent, string name, float w, float x, float y, TextAlignmentOptions alignment)
    {
        var label = Text(name, parent, "", 20, Colors.TextPrimary, new Vector2(w, 36), new Vector2(x, y), alignment);
        label.enableWordWrapping = false;
        label.enableAutoSizing = true;
        label.fontSizeMin = 14;
        label.fontSizeMax = 20;
        return label;
    }

    private static TMP_Text Heading(Transform parent, string name, string key, float w, float x, float y)
    {
        var label = Caption(parent, name, w, x, y, TextAlignmentOptions.Left);
        label.fontStyle = FontStyles.Bold;
        return CoopLocalizedText.Bind(label, key);
    }

    private static TMP_Text Value(Transform parent, string name, string key, float y)
    {
        LocalizedText(name + "Label", parent, key, 15, Colors.TextSecondary, new Vector2(394, 24), new Vector2(0, y + 18), TextAlignmentOptions.Left);
        return Caption(parent, name, 394, 0, y - 12, TextAlignmentOptions.Left);
    }
}
