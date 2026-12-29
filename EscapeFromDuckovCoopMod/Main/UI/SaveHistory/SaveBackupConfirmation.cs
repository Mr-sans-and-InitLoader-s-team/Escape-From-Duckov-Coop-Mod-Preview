using Saves;
using TMPro;
using UnityEngine.UI;

namespace EscapeFromDuckovCoopMod;

internal sealed partial class SaveBackupBrowser
{
    private GameObject _dialog;
    private SaveBackupRestore _pending;
    private TMP_Text _target, _warning;
    private Button _confirm;
    private readonly List<Button> _targets = new();

    private void ChooseDestination()
    {
        if (_dialog || _preview?.Complete != true || !SaveBackupRestore.Available) return;
        var slots = SaveBackupRestore.Targets();
        _panel.GetComponent<CanvasGroup>().interactable = false;
        _dialog = Shade(transform, "RestoreDialog");
        var extra = _preview.MissingItems ? 54 : 0;
        var panel = Panel(_dialog.transform, "ConfirmPanel", 680, 468 + extra);
        Label(panel, "Title", Text("choose"), 30, 20, 620, 44, 25, true);
        Label(panel, "Source", Text("source", Slot, _preview.Source.LastWriteTime.ToString("yyyy-MM-dd  HH:mm:ss")),
            30, 72, 620, 36, 17);
        Label(panel, "Current", Text("current", SavesSystem.CurrentSlot), 30, 114, 620, 32, 16, true);
        _targets.Clear();
        var width = 628f / slots.Length;
        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            _targets.Add(ActionButton(panel, "Target" + slot, slot.ToString(), () => SelectDestination(slot),
                30 + width * i, 158, width - 8, 48, 19));
        }
        var summary = Card(panel, "Destination", 30, 226, 620, 144 + extra);
        _target = Label(summary, "Summary", "", 18, 10, 584, 44, 18, true);
        _warning = Label(summary, "Notice", "", 18, 54, 584, 78, 16);
        if (_preview.MissingItems)
            Label(summary, "UnknownItems", Text("missingItems"), 18, 132, 584, 54, 16, true).color = MModUI.ModernColors.Error;
        ActionButton(panel, "Cancel", Text("cancel"), Back, 30, 390 + extra, 244, 50, 17);
        _confirm = ActionButton(panel, "Confirm", "", Confirm, 290, 390 + extra, 360, 50, 17);
        Highlight(_confirm, true);
        SelectDestination(SavesSystem.CurrentSlot);
    }

    private void SelectDestination(int slot)
    {
        foreach (var button in _targets) Highlight(button, button.name == "Target" + slot);
        _pending = null;
        _confirm.interactable = false;
        _confirm.GetComponentInChildren<TMP_Text>().text = Text("confirm", slot);
        try
        {
            _pending = new SaveBackupRestore(_preview, slot);
            var progress = _pending.Day.HasValue ? Text("day") + " " + _pending.Day + "  ·  " : "";
            _target.text = Text("slot", slot) + "    " +
                (_pending.Empty ? Text("vacant") : progress + _pending.Modified.ToString("yyyy-MM-dd  HH:mm:ss"));
            _warning.text = Text(_pending.Empty ? "create" : "overwrite", slot);
            _confirm.interactable = true;
        }
        catch (Exception e)
        {
            _target.text = Text("slot", slot);
            _warning.text = Text("error");
            ReportError(e);
        }
    }

    private void Confirm()
    {
        if (_pending == null) return;
        _confirm.interactable = false;
        var request = _pending;
        Back();
        try
        {
            if (!request.Confirm())
            {
                ListFiles(_beforeRaid);
                UpdateStatus(Text("changed"));
                return;
            }
            RefreshSlots(_preview.Slot);
            ListFiles(_beforeRaid, _preview.Source.FullName);
            UpdateStatus(Text("success", request.Target));
        }
        catch (Exception e) { ReportError(e); }
    }
}
