using System.IO;
using Saves;

namespace EscapeFromDuckovCoopMod;

internal static class CoopSaveBackup
{
    private const int History = 5;

    internal static void BeforeSession()
    {
        if (ConnectionRecovery.Pending || !CoopSessionSave.OwnsSave) return;
        try
        {
            var root = SavesSystem.GetFullPathToSavesFolder();
            var name = SavesSystem.GetSaveFileName(SavesSystem.CurrentSlot);
            var path = Path.Combine(root, name);
            byte[] bytes;
            if (CoopSessionSave.CanCollect)
            {
                // Include changes made in the bunker without replacing the original disk save.
                CoopSessionSave.Collect();
                bytes = ES3File.cachedFiles[SavesSystem.CurrentFilePath].LoadRawBytes();
            }
            else
            {
                if (!File.Exists(path)) return;
                bytes = File.ReadAllBytes(path);
            }
            var snapshot = new ES3File(bytes);
            if (!snapshot.KeyExists("Created") || !snapshot.Load<bool>("Created")) return;

            var directory = Path.Combine(root, "CoopBackups", Path.GetFileNameWithoutExtension(name));
            Directory.CreateDirectory(directory);
            var oldest = Enumerable.Range(1, History)
                .Select(i => new FileInfo(Path.Combine(directory, i + ".sav")))
                .OrderBy(file => file.Exists).ThenBy(file => file.LastWriteTimeUtc).First();
            var temp = oldest.FullName + ".tmp";
            File.WriteAllBytes(temp, bytes);
            if (oldest.Exists) File.Replace(temp, oldest.FullName, null);
            else File.Move(temp, oldest.FullName);
            CoopSessionLog.Write("Save", $"Backed up {name} to CoopBackups/{Path.GetFileNameWithoutExtension(name)}/{oldest.Name}");
        }
        catch (Exception e)
        {
            CoopSessionLog.Write("Save", $"Pre-session backup failed: {e}");
            Debug.LogWarning($"[Coop] Pre-session backup failed: {e.Message}");
        }
    }
}
