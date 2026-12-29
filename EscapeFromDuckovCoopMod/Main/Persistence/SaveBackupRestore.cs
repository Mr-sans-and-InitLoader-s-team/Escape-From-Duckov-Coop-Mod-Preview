using System.IO;
using Duckov.UI.MainMenu;
using Saves;

namespace EscapeFromDuckovCoopMod;

internal sealed class SaveBackupRestore
{
    internal static bool Available => SharedHomeEntry.MainMenuSceneActive && CoopSessionSave.OwnsSave &&
        !ConnectionRecovery.Pending && NetService.Instance?.networkStarted != true && NetService.Instance?.isConnecting != true &&
        SteamLobbyManager.Instance?.IsInLobby != true && SteamLobbyManager.Instance?.IsLobbyRequestPending != true;

    private readonly SaveBackupPreview _preview;
    private readonly string _path;
    private readonly byte[] _before;
    private readonly int _active;
    internal readonly int Target;
    internal readonly bool Empty;
    internal readonly DateTime Modified;
    internal readonly long? Day;

    internal static int[] Targets() => UnityEngine.Object.FindObjectsOfType<SaveSlotSelectionButton>(true)
        .Select(button => Traverse.Create(button).Field("index").GetValue<int>())
        .Append(SavesSystem.CurrentSlot).Where(i => i > 0).Distinct().OrderBy(i => i).ToArray();

    internal SaveBackupRestore(SaveBackupPreview preview, int target)
    {
        _preview = preview;
        Target = target;
        _active = SavesSystem.CurrentSlot;
        _path = Path.Combine(SavesSystem.GetFullPathToSavesFolder(), SavesSystem.GetSaveFileName(target));
        if (!File.Exists(_path))
        {
            Empty = true;
            return;
        }
        _before = File.ReadAllBytes(_path);
        Modified = File.GetLastWriteTime(_path);
        try
        {
            var data = new ES3File(_before);
            Empty = data.KeyExists("Created") && data.GetKeys().Length == 1;
            if (data.KeyExists("GameClock")) Day = Traverse.Create(data.Load("GameClock")).Field("days").GetValue<long>();
        }
        catch (Exception e) { CoopSessionLog.Write("Save", $"Cannot read target slot {target}: {e.Message}"); }
    }

    internal bool Confirm()
    {
        // Both files can change while the confirmation dialog is open, including by backup rotation.
        if (!Available || !_preview.Complete || _active != SavesSystem.CurrentSlot ||
            !File.Exists(_preview.Source.FullName) || !File.ReadAllBytes(_preview.Source.FullName).SequenceEqual(_preview.Bytes) ||
            File.Exists(_path) != (_before != null) || _before != null && !File.ReadAllBytes(_path).SequenceEqual(_before)) return false;

        Directory.CreateDirectory(SavesSystem.GetFullPathToSavesFolder());
        var temp = _path + "." + Guid.NewGuid().ToString("N");
        var rollback = temp + ".previous";
        var key = SavesSystem.GetFilePath(Target);
        ES3File.cachedFiles.TryGetValue(key, out var previousCache);
        try
        {
            File.WriteAllBytes(temp, _preview.Bytes);
            if (_before != null) File.Replace(temp, _path, rollback);
            else File.Move(temp, _path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }

        try
        {
            if (_before != null && !File.ReadAllBytes(rollback).SequenceEqual(_before))
                throw new IOException("Destination changed during replacement");
            // This also refreshes Continue, the save selector, quests and other native save listeners.
            SavesSystem.SetFile(Target);
            if (SavesSystem.CurrentSlot != Target || !ES3File.cachedFiles[key].Load("Created", false) ||
                !File.ReadAllBytes(_path).SequenceEqual(_preview.Bytes))
                throw new IOException("Game did not load the selected save");
            if (!Empty && !_before.SequenceEqual(_preview.Bytes))
                CoopSaveBackup.Store(Target, _before, _preview.Source.FullName);
        }
        catch
        {
            if (_before != null) File.Replace(rollback, _path, null);
            else File.Delete(_path);
            if (previousCache != null) ES3File.cachedFiles[key] = previousCache;
            else ES3File.cachedFiles.Remove(key);
            SavesSystem.SetFile(_active);
            throw;
        }

        // An interrupted raid must not put newer carried items back over an explicit restore.
        try
        {
            new RaidItemCheckpoint().Discard();
            if (File.Exists(rollback)) File.Delete(rollback);
        }
        catch (Exception e) { CoopSessionLog.Write("Save", $"Restore cleanup failed: {e}"); }
        CoopSessionLog.Write("Save", $"Restored slot={Target} from slot={_preview.Slot}/{_preview.Source.Name}");
        return true;
    }
}
