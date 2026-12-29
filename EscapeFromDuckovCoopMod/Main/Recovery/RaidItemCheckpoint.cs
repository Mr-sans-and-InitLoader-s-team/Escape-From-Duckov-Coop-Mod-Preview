using System.IO;
using System.Security.Cryptography;
using ItemStatsSystem;
using ItemStatsSystem.Data;
using Saves;

namespace EscapeFromDuckovCoopMod;

internal sealed class RaidItemCheckpoint
{
    private const string CharacterKey = "Item/MainCharacterItemData";
    private const string SafeKey = "Inventory/Inventory_Safe";
    private readonly string _directory;
    private readonly string _save;
    private readonly string _path;
    private string _revision;
    private byte[] _last;
    internal readonly string Slot = SavesSystem.CurrentFilePath;

    internal static string Root => Path.Combine(Application.persistentDataPath, "CoopRecovery", SavesSystem.SavesFolder);
    internal static string DirectoryFor(int slot) => Path.Combine(Root, Path.GetFileNameWithoutExtension(SavesSystem.GetSaveFileName(slot)));

    internal RaidItemCheckpoint()
    {
        _directory = DirectoryFor(SavesSystem.CurrentSlot);
        _save = Path.Combine(Application.persistentDataPath, Slot);
        _path = Path.Combine(_directory, "carried.es3");
    }

    // SaveFile(false) can change the file without changing the game's SaveTime.
    private string Revision()
    {
        using var stream = File.OpenRead(_save);
        using var hash = SHA256.Create();
        return File.GetLastWriteTimeUtc(_save).Ticks + "-" + Convert.ToBase64String(hash.ComputeHash(stream));
    }

    internal void Capture(Item character)
    {
        if (_revision == null)
        {
            if (!File.Exists(_save)) return;
            Directory.CreateDirectory(_directory);
            var backup = Path.Combine(_directory, File.GetLastWriteTimeUtc(_save).Ticks + ".before-raid");
            if (!File.Exists(backup)) File.Copy(_save, backup);
            foreach (var old in Directory.GetFiles(_directory, "*.before-raid").OrderByDescending(x => x).Skip(5))
                File.Delete(old);
            _revision = Revision();
        }
        var snapshot = new ES3File(false);
        snapshot.Save("revision", _revision);
        snapshot.Save(CharacterKey, ItemTreeData.FromItem(character));
        // Both inventories must describe the same instant when transferring items between them.
        if (LevelConfig.SavePet) snapshot.Save(SafeKey, InventoryData.FromInventory(PetProxy.PetInventory));
        var bytes = snapshot.LoadRawBytes();
        if (_last != null && _last.SequenceEqual(bytes)) return;
        var temp = _path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        if (File.Exists(_path)) File.Replace(temp, _path, null);
        else File.Move(temp, _path);
        _last = bytes;
    }

    internal void Discard()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    internal bool Restore(ES3File current)
    {
        if (!File.Exists(_path) || !File.Exists(_save)) return false;
        var snapshot = new ES3File(File.ReadAllBytes(_path));
        _revision = snapshot.Load<string>("revision");
        if (_revision != Revision())
        {
            Discard();
            return false;
        }

        var tree = snapshot.Load<ItemTreeData>(CharacterKey);
        if (!Valid(tree) || !current.KeyExists(CharacterKey) ||
            current.Load<ItemTreeData>(CharacterKey)?.RootTypeID != tree.RootTypeID) return false;
        var safe = snapshot.KeyExists(SafeKey) ? snapshot.Load<InventoryData>(SafeKey) : null;
        if (safe != null && (!LevelConfig.SavePet || safe.entries.Any(e => !Valid(e.itemTreeData)))) return false;

        // Let the game's regular load path instantiate each item once, including locked positions.
        var restored = new ES3File(current.LoadRawBytes(), current.settings);
        restored.Save(CharacterKey, tree);
        if (safe != null) restored.Save(SafeKey, safe);
        ES3File.cachedFiles[Slot] = restored;
        return true;
    }

    internal void CommitRestore()
    {
        SavesSystem.SaveFile();
        // A save prefix can skip the write while other inventories are still loading.
        if (Revision() == _revision) throw new IOException("Save file was not updated");
        Discard();
    }

    private static bool Valid(ItemTreeData data) => data?.RootData != null &&
        data.entries.All(entry => ItemAssetsCollection.GetPrefab(entry.typeID));
}
