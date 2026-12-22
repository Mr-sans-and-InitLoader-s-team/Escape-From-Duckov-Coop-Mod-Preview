using ItemStatsSystem;
using ItemStatsSystem.Stats;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch(typeof(UsageUtilities))]
internal static class RescueMedical
{
    private const int LargeKit = 15;
    private const int MediumKit = 16;
    private const int SmallKit = 17;
    private static Stat _maxHealth;
    private static Modifier _penalty;

    internal static void Apply(CharacterMainControl actor, int lostQuarters, bool justRevived)
    {
        if (!actor || actor != CharacterMainControl.Main || !actor.Health || !actor.CharacterItem) return;
        var stat = actor.CharacterItem.GetStat("MaxHealth");
        if (stat == null) return;

        var loss = Mathf.Clamp(lostQuarters, 0, 3);
        if (stat != _maxHealth || loss == 0) Reset();
        if (loss > 0)
        {
            // Apply after equipment and buffs, without changing the character's saved base stat.
            if (_penalty == null)
            {
                _maxHealth = stat;
                _penalty = new Modifier(ModifierType.PercentageMultiply, -loss * 0.25f, true, 10000, typeof(RescueMedical));
                stat.AddModifier(_penalty);
            }
            else _penalty.Value = -loss * 0.25f;
        }

        var health = actor.Health;
        var max = health.MaxHealth;
        if (justRevived && !health.IsDead) health.SetHealth(max / (4 - loss));
        else if (health.CurrentHealth > max) health.SetHealth(max);
    }

    internal static void Reset()
    {
        _penalty?.RemoveFromTarget();
        _penalty = null;
        _maxHealth = null;
    }

    private static bool IsLocalKit(Item item, object user) =>
        item && item.TypeID is LargeKit or MediumKit or SmallKit && RescueSession.Active &&
        user is CharacterMainControl actor && actor && actor == CharacterMainControl.Main;

    private static bool CanRepair(Item item) => item.TypeID != SmallKit && RescueSession.LocalLoss > 0;

    [HarmonyPostfix, HarmonyPatch(nameof(UsageUtilities.IsUsable))]
    private static void CheckKit(Item item, object user, ref bool __result)
    {
        if (!IsLocalKit(item, user)) return;
        var health = ((CharacterMainControl)user).Health;
        __result = !RescueSession.LocalDown && health && !health.IsDead && item.Durability > 0f &&
                   (__result || CanRepair(item));
    }

    [HarmonyPrefix, HarmonyPatch(nameof(UsageUtilities.Use))]
    private static bool UseKit(Item item, object user, out Health __state)
    {
        __state = null;
        if (!IsLocalKit(item, user)) return true;
        var health = ((CharacterMainControl)user).Health;
        if (RescueSession.LocalDown || !health || health.IsDead || item.Durability <= 0f) return false;
        if (RescueSession.LocalLoss <= 0) return true;
        if (CanRepair(item) && !RescueSession.Repair(item.TypeID == LargeKit)) return false;
        __state = health;
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(nameof(UsageUtilities.Use))]
    private static void FinishKit(Item item, Health __state)
    {
        if (!__state) return;
        // Preserve native status-effect removal. CA_UseItem destroys the exhausted kit once.
        if (item.Durability > 0f) item.Durability = 0f;
        __state.SetHealth(__state.MaxHealth);
    }
}
