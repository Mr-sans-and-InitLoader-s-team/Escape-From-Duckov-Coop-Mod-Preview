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
            if (!snapshot.Load("Created", false) || snapshot.GetKeys().Length == 1) return;

            Store(SavesSystem.CurrentSlot, bytes);
        }
        catch (Exception e)
        {
            CoopSessionLog.Write("Save", $"Pre-session backup failed: {e}");
            Debug.LogWarning($"[Coop] Pre-session backup failed: {e.Message}");
        }
    }

    private static string Root => Path.Combine(SavesSystem.GetFullPathToSavesFolder(), "CoopBackups");

    private static IEnumerable<FileInfo> HistoryFiles(int slot)
    {
        var directory = Path.Combine(Root, Path.GetFileNameWithoutExtension(SavesSystem.GetSaveFileName(slot)));
        return Enumerable.Range(1, History).Select(i => new FileInfo(Path.Combine(directory, i + ".sav")));
    }

    internal static int[] Slots()
    {
        var slots = new SortedSet<int> { SavesSystem.CurrentSlot };
        foreach (var root in new[] { Root, RaidItemCheckpoint.Root })
        {
            if (!Directory.Exists(root)) continue;
            foreach (var path in Directory.EnumerateDirectories(root, "Save_*"))
            {
                var name = Path.GetFileName(path);
                if (int.TryParse(name.Substring(5), out var slot) && slot > 0 &&
                    name == Path.GetFileNameWithoutExtension(SavesSystem.GetSaveFileName(slot))) slots.Add(slot);
            }
        }
        return slots.ToArray();
    }

    internal static FileInfo[] List(int slot, bool raid)
    {
        var directory = new DirectoryInfo(RaidItemCheckpoint.DirectoryFor(slot));
        var files = raid
            ? directory.Exists ? directory.EnumerateFiles("*.before-raid") : Enumerable.Empty<FileInfo>()
            : HistoryFiles(slot).Where(f => f.Exists);
        return files.OrderByDescending(f => f.LastWriteTimeUtc).Take(History).ToArray();
    }

    internal static void Store(int slot, byte[] bytes, string keep = null)
    {
        var oldest = HistoryFiles(slot).Where(f => f.FullName != keep)
            .OrderBy(f => f.Exists).ThenBy(f => f.LastWriteTimeUtc).First();
        Directory.CreateDirectory(oldest.DirectoryName);
        var temp = oldest.FullName + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            if (oldest.Exists) File.Replace(temp, oldest.FullName, null);
            else File.Move(temp, oldest.FullName);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        CoopSessionLog.Write("Save", $"Backed up {SavesSystem.GetSaveFileName(slot)} to CoopBackups/{oldest.Directory.Name}/{oldest.Name}");
    }
}
