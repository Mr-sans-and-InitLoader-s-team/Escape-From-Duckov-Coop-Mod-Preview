using Duckov.Scenes;
using Saves;

namespace EscapeFromDuckovCoopMod;

internal static class CoopSessionSave
{
    internal static bool OwnsSave => !SharedHome.Guest && !SharedHomeSave.OverlayActive && !SharedHome.Reloading &&
        !SharedHomeLoadouts.Restoring && !SharedHomeDisplays.Loading && !SavesSystem.IsSaving;

    internal static bool StorageReady => !PlayerStorage.Instance ||
        PlayerStorage.Instance.HasInitialized() && !PlayerStorage.Loading && !PlayerStorage.TakingItem && PlayerStorage.Inventory &&
        !PlayerStorage.Inventory.Loading && !SharedHomeStorage.Sorting;

    internal static bool CanCollect => !SceneLoader.IsSceneLoading && LevelManager.LevelInited &&
        MultiSceneCore.Instance && !MultiSceneCore.Instance.IsLoading && StorageReady;

    internal static void Collect()
    {
        var main = CharacterMainControl.Main;
        if (main && main.CharacterItem && main.Health && !main.Health.IsDead && LevelConfig.SaveCharacter)
            LevelManager.Instance.NotifySaveBeforeLoadScene(false);
        else SavesSystem.CollectSaveData();
    }

    internal static bool Commit(string reason, bool allowCached = false)
    {
        if (!OwnsSave) return false;
        try
        {
            var live = CanCollect;
            if (live) Collect();
            // A new zone can have registered save callbacks but still contain empty inventories.
            else if (!allowCached || !ES3File.cachedFiles.TryGetValue(SavesSystem.CurrentFilePath, out var cache) ||
                !cache.KeyExists("Created") || !cache.Load<bool>("Created")) return false;
            SavesSystem.SaveFile(false);
            if (reason != "checkpoint")
                CoopSessionLog.Write("Save", $"Saved slot={SavesSystem.CurrentSlot} reason={reason} live={live}");
            return true;
        }
        catch (Exception e)
        {
            CoopSessionLog.Write("Save", $"Failed to save {reason}: {e}");
            Debug.LogError($"[Coop] Failed to save {reason}: {e.Message}");
            return false;
        }
    }
}
