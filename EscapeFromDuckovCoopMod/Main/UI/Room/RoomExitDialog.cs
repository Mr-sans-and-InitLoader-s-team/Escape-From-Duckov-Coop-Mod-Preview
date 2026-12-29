using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Colors = EscapeFromDuckovCoopMod.MModUI.ModernColors;
using static EscapeFromDuckovCoopMod.CoopModeCard;

namespace EscapeFromDuckovCoopMod;

internal sealed class RoomExitDialog : MonoBehaviour
{
    private CanvasGroup _main;
    private Func<bool> _current;

    internal static RoomExitDialog Open(MModUI ui, GameObject main, NetworkTransportMode? switchTo)
    {
        var service = ui.Service;
        var transport = service.TransportMode;
        var network = service.netManager;
        var host = RoomPanel.Hosting;
        var peer = service.connectedPeer;
        var joined = RoomPanel.Joined;
        var shared = SharedHome.Enabled;
        var waiting = !host && !joined;
        var lobby = SteamLobbyManager.Instance?.CurrentLobbyId;
        var mask = Rect("RoomExitDialog", main.transform.parent, Vector2.zero, Vector2.zero);
        mask.anchorMin = Vector2.zero;
        mask.anchorMax = Vector2.one;
        mask.gameObject.AddComponent<Image>().color = new Color(.035f, .065f, .11f, .64f);
        var dialog = mask.gameObject.AddComponent<RoomExitDialog>();
        dialog._main = main.GetComponent<CanvasGroup>();
        dialog._main.interactable = false;
        EventSystem.current?.SetSelectedGameObject(null);
        // A late confirmation must never close a replacement room or a completed reconnect.
        dialog._current = () => ui && ui.showUI && service && ui.Service == service && service.netManager == network &&
            service.TransportMode == transport && RoomPanel.InSession && host == RoomPanel.Hosting &&
            shared == SharedHome.Enabled && lobby == SteamLobbyManager.Instance?.CurrentLobbyId &&
            (host || peer == service.connectedPeer && joined == RoomPanel.Joined);

        var action = CoopLocalization.Get(host ? "ui.room.close" : waiting ? "ui.room.cancelJoin" : "ui.steam.leaveLobby");
        var title = switchTo.HasValue
            ? CoopLocalization.Get("ui.room.switchTitle", CoopLocalization.Get(switchTo == NetworkTransportMode.Direct
                ? "ui.transport.mode.direct" : "ui.transport.mode.steam")) : action;
        var description = CoopLocalization.Get(host ? "ui.room.closeWarning" : waiting ? "ui.room.cancelWarning"
            : shared ? "ui.room.sharedWarning" : "ui.room.leaveWarning");
        if (switchTo.HasValue) description = CoopLocalization.Get("ui.room.switchWarning") + "\n" + description;

        var box = ui.CreateModernPanel("ConfirmRoomExit", mask, new Vector2(650, 294), Vector2.zero);
        RoomPanel.Place(box.transform, 650, 294, 0, 0);
        var tint = MModUI.GlassTheme.PanelBg;
        tint.a = .99f;
        box.GetComponent<Image>().color = tint;
        var icon = Rect("WarningIcon", box.transform, new Vector2(42, 42), new Vector2(-273, 94));
        MModUI.StylePillImage(icon.gameObject.AddComponent<Image>(), Colors.Error);
        Text("Warning", icon, "!", 26, Color.white, icon.sizeDelta, Vector2.zero, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
        var heading = Text("Title", box.transform, title, 25, Colors.TextPrimary, new Vector2(528, 48), new Vector2(30, 94), TextAlignmentOptions.Left);
        heading.fontStyle = FontStyles.Bold;
        heading.enableAutoSizing = true;
        heading.fontSizeMin = 17;
        heading.fontSizeMax = 25;
        var body = Text("Consequences", box.transform, description, 18, Colors.TextSecondary, new Vector2(588, 114), new Vector2(0, 6), TextAlignmentOptions.Left);
        body.enableAutoSizing = true;
        body.fontSizeMin = 15;
        body.fontSizeMax = 18;
        var cancel = ui.CreateModernButton("CancelExit", box.transform, CoopLocalization.Get("ui.backups.cancel"), dialog.Cancel, height: 50, fontSize: 17);
        RoomPanel.Place(cancel.transform, 228, 50, -180, -91);
        var confirm = ui.CreateModernButton("ConfirmExit", box.transform, switchTo.HasValue ? CoopLocalization.Get("ui.room.confirmSwitch") : action, () =>
        {
            if (!dialog || !dialog.isActiveAndEnabled) return;
            var valid = dialog._current();
            dialog.Cancel();
            if (valid) ui.ConfirmRoomExit(switchTo);
        }, color: Colors.Error, height: 50, fontSize: 17);
        RoomPanel.Place(confirm.transform, 344, 50, 122, -91);
        box.GetComponent<CanvasGroup>().alpha = 0;
        ui.StartCoroutine(ui.AnimatePanel(box, true));
        return dialog;
    }

    private void Update()
    {
        if (!_current()) Cancel();
    }

    internal void Cancel()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void OnDisable()
    {
        if (_main) _main.interactable = true;
    }
}
