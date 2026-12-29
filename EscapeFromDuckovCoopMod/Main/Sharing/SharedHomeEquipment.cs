using ItemStatsSystem;
using ItemStatsSystem.Data;
using ItemStatsSystem.Items;

namespace EscapeFromDuckovCoopMod;

internal static class SharedHomeEquipment
{
    internal static async UniTask LoadInto(ItemTreeData data, Item target, Func<bool> current, SharedHomePendingItems pendingItems = null)
    {
        var root = data?.RootData;
        if (root == null || !target) throw new InvalidOperationException("Shared character equipment is unavailable");
        var entries = data.entries.ToDictionary(e => e.instanceID);
        var incoming = new List<(Item Item, string Slot, int Position)>();
        var visited = new HashSet<int> { root.instanceID };
        var attached = false;
        ItemTreeData Subtree(int id)
        {
            var tree = new ItemTreeData { rootInstanceID = id };
            void Add(int next)
            {
                if (!visited.Add(next)) throw new InvalidOperationException("Shared item tree contains a cycle or duplicate");
                if (!entries.TryGetValue(next, out var entry)) throw new InvalidOperationException("Shared item tree is incomplete");
                tree.entries.Add(entry);
                foreach (var slot in entry.slotContents) Add(slot.instanceID);
                foreach (var item in entry.inventory) Add(item.instanceID);
            }
            Add(id);
            return tree;
        }
        try
        {
            foreach (var slot in root.slotContents)
            {
                if (string.IsNullOrEmpty(slot.slot)) throw new InvalidOperationException("Missing shared equipment slot key");
                var item = await ItemTreeData.InstantiateAsync(Subtree(slot.instanceID));
                if (!item) throw new InvalidOperationException("Unable to restore shared equipment");
                incoming.Add((item, slot.slot, -1));
            }
            foreach (var entry in root.inventory)
            {
                if (entry.position < 0 || entry.position > 16383) throw new InvalidOperationException("Invalid shared inventory position");
                var item = await ItemTreeData.InstantiateAsync(Subtree(entry.instanceID));
                if (!item) throw new InvalidOperationException("Unable to restore shared inventory item");
                incoming.Add((item, null, entry.position));
            }
            if (!target || !current()) return;
            SharedHome.Apply(() =>
            {
                var inv = target.Inventory;
                var main = CharacterMainControl.Main;
                var held = main?.CurrentHoldItemAgent?.Item;
                if (!target.Slots) target.CreateSlotsComponent();
                var stackCopies = pendingItems == null ? null : new List<(Item Source, Item Copy)>();
                var added = pendingItems?.DetachAdded(target, stackCopies);
                var oldSlots = target.Slots.Where(s => s.Content).Select(s => (Slot: s, Item: s.Content)).ToList();
                var oldBag = inv.Content.ToArray();
                var capacity = inv.Capacity;
                var wasLoading = inv.Loading;
                var newSlots = new List<Slot>();
                var unequipped = new List<(Item Item, string Slot)>();
                inv.Loading = true;
                try
                {
                    main?.ChangeHoldItem(null);
                    // Native unique-slot checks must see the incoming loadout, never the outgoing totems.
                    foreach (var old in oldSlots) old.Slot.Unplug();
                    foreach (var old in oldBag) if (old) old.Detach();

                    var required = root.inventory.Select(e => e.position + 1).DefaultIfEmpty(0).Max();
                    inv.SetCapacity(Math.Max(capacity, required));
                    foreach (var entry in incoming)
                    {
                        if (entry.Slot == null)
                        {
                            if (inv.GetItemAt(entry.Position) || !inv.AddAt(entry.Item, entry.Position))
                                throw new InvalidOperationException("Failed to restore shared inventory position " + entry.Position);
                            continue;
                        }
                        var slot = target.Slots.GetSlot(entry.Slot);
                        if (slot == null)
                        {
                            slot = new Slot(entry.Slot);
                            target.Slots.Add(slot);
                            newSlots.Add(slot);
                        }
                        if (slot.Content || !slot.CanPlug(entry.Item) || !slot.Plug(entry.Item, out _))
                            unequipped.Add((entry.Item, entry.Slot));
                    }
                    // Reserve saved bag positions first. A backpack change can affect the next capacity update.
                    foreach (var entry in unequipped)
                    {
                        var limit = main && main.CharacterItem == target ? Mathf.RoundToInt(main.InventoryCapacity) : inv.Capacity;
                        if (limit > inv.Capacity) inv.SetCapacity(limit);
                        var position = inv.GetFirstEmptyPosition();
                        if (position < 0 || position >= limit || !inv.AddAt(entry.Item, position))
                            throw new InvalidOperationException($"No free inventory space for incompatible slot {entry.Slot} (item {entry.Item.TypeID})");
                        CoopSessionLog.Write("SharedHome", $"Unequipped {entry.Slot}, item {entry.Item.TypeID} placed at inventory {position}");
                    }
                    inv.lockedIndexes.Clear();
                    if (root.inventorySortLocks != null) inv.lockedIndexes.AddRange(root.inventorySortLocks);
                    attached = true;
                    foreach (var old in oldSlots) old.Item.DestroyTree();
                    foreach (var old in oldBag) if (old) old.DestroyTree();
                }
                catch when (!attached)
                {
                    // Restoring the original stack also restores the units gained while waiting.
                    if (stackCopies != null)
                        foreach (var (source, copy) in stackCopies)
                            if (source && !source.IsBeingDestroyed && added.Remove(copy)) copy.DestroyTree();
                    foreach (var entry in incoming) if (entry.Item) entry.Item.Detach();
                    foreach (var slot in newSlots) target.Slots.Remove(slot);
                    inv.SetCapacity(capacity);
                    foreach (var old in oldSlots) if (!old.Slot.Content) old.Slot.Plug(old.Item, out _);
                    for (var i = 0; i < oldBag.Length; i++)
                        if (oldBag[i] && !oldBag[i].InInventory) inv.AddAt(oldBag[i], i);
                    if (held) main.ChangeHoldItem(held);
                    throw;
                }
                finally
                {
                    try { if (added != null) SharedHomePendingItems.Restore(added, inv); }
                    finally { inv.Loading = wasLoading; }
                }
            });
        }
        finally
        {
            if (!attached)
                foreach (var entry in incoming)
                    if (entry.Item) entry.Item.DestroyTree();
        }
    }
}
