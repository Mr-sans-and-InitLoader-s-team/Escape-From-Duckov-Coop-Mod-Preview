using Duckov.Scenes;
using ItemStatsSystem;
using Saves;

namespace EscapeFromDuckovCoopMod;

internal static class RaidItemRecovery
{
    private static readonly SharedHomeCharacterContext Context = new(typeof(LevelManager), typeof(LevelConfig));
    private static RaidItemCheckpoint _active;
    private static RaidItemCheckpoint _pending;
    private static ES3File _live;
    private static LevelManager _ended;
    private static Inventory _bag, _safe;
    private static float _next;

    private static bool Personal => !SharedHomeSave.OverlayActive && !SharedHome.Reloading &&
        !SharedHomeLoadouts.Restoring && !(NetService.Instance?.networkStarted == true && SharedHome.Enabled);

    internal static void Tick()
    {
        if (!RescueSession.Active || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 3f;
        Capture();
    }

    private static void Watch(ref Inventory previous, Inventory next)
    {
        if (previous == next) return;
        if (previous) previous.onContentChanged -= Changed;
        previous = next;
        if (next) next.onContentChanged += Changed;
    }

    private static void Changed(Inventory inventory, int slot)
    {
        // Capture after the whole move, not halfway between the source and destination callbacks.
        if (!inventory.Loading && slot >= 0 && !inventory.GetItemAt(slot)) _next = 0;
    }

    private static void Capture()
    {
        try
        {
            var level = LevelManager.Instance;
            if (!Personal || !level || level == _ended || !level.IsRaidMap || !LevelManager.AfterInit || SceneLoader.IsSceneLoading ||
                !MultiSceneCore.Instance || MultiSceneCore.Instance.IsLoading ||
                Context.Read(level) != "MainCharacterItemData") return;
            var main = CharacterMainControl.Main;
            if (!main || !main.Health || !main.CharacterItem || !main.CharacterItem.Inventory) return;
            if (RescueSession.LocalDown || main.Health.IsDead || main.Health.CurrentHealth <= 0 ||
                Spectator.Instance.IsLocalDeathPending || Spectator.Instance._spectatorActive)
            {
                Discard();
                return;
            }
            if (main.CharacterItem.Inventory.Loading || !SharedHomeSafeInventory.Ready) return;
            if (!ES3File.cachedFiles.TryGetValue(SavesSystem.CurrentFilePath, out var cache)) return;
            Watch(ref _bag, main.CharacterItem.Inventory);
            Watch(ref _safe, LevelConfig.SavePet ? PetProxy.PetInventory : null);
            if (_active == null || _active.Slot != SavesSystem.CurrentFilePath || _live != cache)
            {
                _active = new RaidItemCheckpoint();
                _live = cache;
            }
            _active.Capture(main.CharacterItem);
        }
        catch (Exception e) { Debug.LogWarning($"[RaidItems] Checkpoint failed: {e}"); }
    }

    internal static void Disconnected()
    {
        if (_bag && CharacterMainControl.Main?.CharacterItem?.Inventory == _bag)
        {
            Capture();
            Watch(ref _bag, null);
            Watch(ref _safe, null);
            _next = 0;
        }
    }

    internal static void Saved()
    {
        // Native in-raid saves (including corpse updates) establish a new recovery baseline.
        if (_active == null || _active.Slot != SavesSystem.CurrentFilePath || !Personal) return;
        _active = null;
        _next = 0;
    }

    internal static void EndRaid()
    {
        _ended = LevelManager.Instance;
        Discard();
    }

    internal static void Discard()
    {
        Watch(ref _bag, null);
        Watch(ref _safe, null);
        try { if (_active != null && _active.Slot == SavesSystem.CurrentFilePath) _active.Discard(); }
        catch (Exception e) { Debug.LogWarning($"[RaidItems] Could not discard checkpoint: {e}"); }
        _active = null;
    }

    internal static void BeforeLoad()
    {
        try
        {
            if (!Personal || !LevelConfig.IsBaseLevel || !LevelConfig.SaveCharacter) return;
            // A live scene transfer already collected newer items, even when saveToFile was false.
            SavesSystem.KeyExisits("Created");
            if (!ES3File.cachedFiles.TryGetValue(SavesSystem.CurrentFilePath, out var cache) || cache == _live) return;
            _live = cache;
            _pending = null;
            _active = null;
            var checkpoint = new RaidItemCheckpoint();
            if (!checkpoint.Restore(cache)) return;
            _live = ES3File.cachedFiles[checkpoint.Slot];
            _pending = checkpoint;
        }
        catch (Exception e) { Debug.LogWarning($"[RaidItems] Restore skipped: {e}"); }
    }

    internal static void LevelReady()
    {
        var pending = _pending;
        _pending = null;
        if (pending == null || pending.Slot != SavesSystem.CurrentFilePath || !Personal || !LevelConfig.IsBaseLevel ||
            !ES3File.cachedFiles.TryGetValue(SavesSystem.CurrentFilePath, out var cache) || cache != _live) return;
        try
        {
            pending.CommitRestore();
            TravelNotice.Show(CoopLocalization.Get("net.raidItemsRecovered"));
        }
        catch (Exception e) { Debug.LogWarning($"[RaidItems] Could not finalize restore: {e}"); }
    }
}
