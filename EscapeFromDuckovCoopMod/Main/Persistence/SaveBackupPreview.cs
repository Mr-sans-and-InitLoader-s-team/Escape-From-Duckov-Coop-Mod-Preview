using System.IO;
using Duckov;
using Duckov.Economy;
using Duckov.Quests;
using ItemStatsSystem;
using ItemStatsSystem.Data;

namespace EscapeFromDuckovCoopMod;

internal sealed class SaveBackupPreview
{
    internal readonly int Slot;
    internal readonly FileInfo Source;
    internal readonly byte[] Bytes;
    internal readonly long? Day, Money, Experience;
    internal readonly TimeSpan? Played;
    internal readonly int? Quests, Level, Capacity;
    internal readonly List<(string position, ItemTreeData.DataEntry item)>[] Items = new List<(string, ItemTreeData.DataEntry)>[4];
    internal bool Complete => Items[0] != null && Items[1] != null;
    internal bool MissingItems { get; private set; }

    internal SaveBackupPreview(int slot, FileInfo source)
    {
        Slot = slot;
        Source = source;
        Bytes = File.ReadAllBytes(source.FullName);
        // Parse a detached copy. Previewing another slot must never switch the game's save or instantiate items.
        var data = new ES3File(Bytes);
        if (!data.Load("Created", false)) throw new InvalidDataException("Missing save header");
        if (data.KeyExists("GameClock"))
        {
            var clock = Traverse.Create(data.Load("GameClock"));
            Day = clock.Field("days").GetValue<long>();
            Played = TimeSpan.FromTicks(clock.Field("realTimePlayedTicks").GetValue<long>());
        }
        if (data.KeyExists("EXP_Value"))
        {
            Experience = data.Load<long>("EXP_Value");
            if (EXPManager.Instance) Level = EXPManager.Instance.LevelFromExp(Experience.Value);
        }
        if (data.KeyExists("QuestData")) Quests = data.Load<QuestManager.SaveData>("QuestData").completedQuests?.Count;
        if (data.KeyExists("EconomyData")) Money = data.Load<EconomyManager.SaveData>("EconomyData").money;

        var storage = data.Load<InventoryData>("Inventory/PlayerStorage", null);
        Capacity = storage?.capacity;
        Items[0] = Inventory(storage);
        Items[3] = Inventory(data.Load<InventoryData>("Inventory/Inventory_Safe", null));
        var character = data.Load<ItemTreeData>("Item/MainCharacterItemData", null);
        if (character == null) return;
        var root = character.RootData ?? throw new InvalidDataException("Missing character");
        var entries = character.entries.ToDictionary(e => e.instanceID);
        MissingItems |= character.entries.Any(e => e != root && !ItemAssetsCollection.GetPrefab(e.typeID));
        var prefab = ItemAssetsCollection.GetPrefab(root.typeID);
        Items[1] = root.slotContents.Select(pair =>
        {
            var label = prefab && prefab.Slots ? prefab.Slots.GetSlot(pair.slot)?.DisplayName : null;
            if (string.IsNullOrEmpty(label) || label == "?") label = pair.slot;
            else if (!string.IsNullOrEmpty(pair.slot) && char.IsDigit(pair.slot[^1]) && !char.IsDigit(label[^1]))
                label += " " + new string(pair.slot.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());
            return (label, entries[pair.instanceID]);
        }).ToList();
        Items[2] = root.inventory.OrderBy(e => e.position).Select(e => ("#" + (e.position + 1), entries[e.instanceID])).ToList();
    }

    private List<(string, ItemTreeData.DataEntry)> Inventory(InventoryData inventory)
    {
        if (inventory == null) return null;
        MissingItems |= inventory.entries.Any(e => e.itemTreeData.entries.Any(i => !ItemAssetsCollection.GetPrefab(i.typeID)));
        return inventory.entries.OrderBy(e => e.inventoryPosition).Select(e => ("#" + (e.inventoryPosition + 1),
            e.itemTreeData.RootData ?? throw new InvalidDataException("Missing inventory item"))).ToList();
    }
}
