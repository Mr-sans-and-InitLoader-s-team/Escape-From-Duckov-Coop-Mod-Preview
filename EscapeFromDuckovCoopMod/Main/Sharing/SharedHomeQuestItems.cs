using Duckov.Quests.Tasks;
using ItemStatsSystem;
using Newtonsoft.Json.Linq;

namespace EscapeFromDuckovCoopMod;

internal static class SharedHomeQuestItems
{
    internal static void SubmitPersonal(SubmitItems task)
    {
        if (!task.Master || !task.Master.Active || task.IsFinished() || !SharedHomeStorage.CanTransfer) return;
        SharedHomeInventoryTransaction.Request("questSubmit", new { quest = task.Master.ID, task = task.ID }).Forget();
    }

    internal static bool Execute(JObject args, Item character, Inventory safe)
    {
        var task = SharedHomeActions.FindActiveTask(args) as SubmitItems;
        if (!task || task.IsFinished() || !SharedHomeStorage.CanTransfer) return false;
        // Resolve the remaining amount on the host only after the guest inventory has loaded.
        return SharedHomeInventoryTransaction.WithInventories(character, safe, () =>
        {
            var before = task.GenerateSaveData();
            foreach (var item in ItemUtilities.FindAllBelongsToPlayer(i => i && i.TypeID == task.ItemTypeID)
                         .OrderBy(i => SharedHomeStorage.IsShared(i.InInventory)))
            {
                task.Submit(item);
                if (task.IsFinished()) break;
            }
            return !Equals(before, task.GenerateSaveData());
        });
    }
}
