using Duckov;
using Duckov.BlackMarkets;
using Duckov.Economy;
using Duckov.PerkTrees;
using Duckvo.Beacons;

namespace EscapeFromDuckovCoopMod;

internal static class SharedHomeProgress
{
    internal static Teams KillCreditTeam(CharacterMainControl character)
    {
        if (SharedHome.Active && NetService.Instance.IsServer && CoopTool.TryGetPeerForCharacter(character) != null) return Teams.player;
        return character.Team;
    }
    internal static void Init()
    {
        EXPManager.onExpChanged += _ => SharedHome.MarkDirty();
        EconomyManager.OnMoneyChanged += (_, _) => SharedHome.MarkDirty();
        EconomyManager.OnItemUnlockStateChanged += _ => SharedHome.MarkDirty();
        Perk.OnPerkUnlockConfirmed += _ => SharedHome.MarkDirty();
        CraftingManager.OnFormulaUnlocked += _ => SharedHome.MarkDirty();
        BeaconManager.OnBeaconUnlocked += (_, _) =>
        {
            SharedHome.MarkDirty();
            if (SharedHome.Active) TeleporterDepartureView.RefreshDestinations();
        };
        BlackMarket.onRefreshChanceChanged += _ => SharedHome.MarkDirty();
        PlayerStorage.OnPlayerStorageChange += (_, _, _) => SharedHome.MarkDirty();
        PlayerStorage.OnTakeBufferItem += SharedHome.MarkDirty;
        PlayerStorage.OnItemAddedToBuffer += _ => SharedHome.MarkDirty();
        CraftingManager.OnItemCrafted += (_, _) => SharedHome.MarkDirty();
        LevelManager.OnLevelInitialized += SharedHome.MarkDirty;
        Health.OnDead += OnDead;
    }
    private static void OnDead(Health victim, DamageInfo damage)
    {
        if (!SharedHome.Active || !NetService.Instance.IsServer || !victim || victim.team == Teams.player) return;
        var attacker = damage.fromCharacter;
        if (!attacker || attacker == CharacterMainControl.Main) return;
        if (CoopTool.TryGetPeerForCharacter(attacker) == null) return;
        var character = victim.TryGetCharacter();
        if (character && character.characterPreset && !string.IsNullOrEmpty(character.characterPreset.nameKey))
            SavesCounter.AddKillCount(character.characterPreset.nameKey);
        if (character && character.CharacterItem) EXPManager.AddExp(character.CharacterItem.GetInt("Exp"));
        SharedHome.MarkDirty();
    }
}
