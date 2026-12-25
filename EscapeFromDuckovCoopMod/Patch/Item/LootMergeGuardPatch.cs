using System.Reflection;
using System.Reflection.Emit;
using ItemStatsSystem;

namespace EscapeFromDuckovCoopMod;

[HarmonyPatch]
internal static class LootMergeGuardPatch
{
    private enum MergeResult { Continue, Separate, Stop }

    private static readonly AccessTools.FieldRef<Item, int> StackLimit = AccessTools.FieldRefAccess<Item, int>("maxStackCount");
    private static bool Enabled => CoopAISettings.ActiveGeneral.StackSafetyCheckEnabled;
    private static int _lastWarningType;
    private static float _nextWarning;

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(ItemUtilities), nameof(ItemUtilities.AddAndMerge));
        yield return AccessTools.Method(typeof(PlayerStorage), nameof(PlayerStorage.Push));
    }

    private static void Warn(Item item)
    {
        if (_lastWarningType == item.TypeID && Time.unscaledTime < _nextWarning) return;
        _lastWarningType = item.TypeID;
        _nextWarning = Time.unscaledTime + 5f;
        TravelNotice.Show(CoopLocalization.Get("ui.settings.stackSafetyCheck.warning", item.DisplayName));
    }

    // A patched getter can advertise stacking while the native count setter still rejects it.
    private static bool CanStack(Item item) => item.Stackable && StackLimit(item) > 1;

    private static MergeResult TryCombine(Item target, Item item)
    {
        if (!Enabled)
        {
            target.Combine(item);
            return MergeResult.Continue;
        }

        if (target == item)
        {
            Warn(item);
            return MergeResult.Stop;
        }

        if (!CanStack(target) || !CanStack(item))
        {
            Warn(item);
            return MergeResult.Separate;
        }

        var before = item.StackCount;
        target.Combine(item);
        if (item.StackCount < before) return MergeResult.Continue;

        Warn(item);
        // Storage receives detached items. Keep its native free-slot / incoming buffer fallback.
        return item.InInventory == null && !item.IsBeingDestroyed ? MergeResult.Separate : MergeResult.Stop;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var stackable = AccessTools.PropertyGetter(typeof(Item), nameof(Item.Stackable));
        var combine = AccessTools.Method(typeof(Item), nameof(Item.Combine));
        var code = instructions.ToList();
        var check = code.FindIndex(i => i.Calls(stackable));
        var merge = code.FindIndex(i => i.Calls(combine));
        if (check < 0 || merge <= check + 2) return code;
        var separate = code[check + 1];
        var loop = code[check + 2];
        if (separate.opcode != OpCodes.Brfalse_S && separate.opcode != OpCodes.Brfalse) return code;
        if (loop.opcode != OpCodes.Br_S && loop.opcode != OpCodes.Br) return code;

        code[merge].opcode = OpCodes.Call;
        code[merge].operand = AccessTools.Method(typeof(LootMergeGuardPatch), nameof(TryCombine));
        // Continue and Separate reuse the native branches. Stop exits without detaching the source.
        var branches = new[] { (Label)loop.operand, (Label)separate.operand };
        code.Insert(++merge, new CodeInstruction(OpCodes.Switch, branches));
        if (__originalMethod.DeclaringType == typeof(ItemUtilities))
            code.Insert(++merge, new CodeInstruction(OpCodes.Ldc_I4_0));
        code.Insert(++merge, new CodeInstruction(OpCodes.Ret));
        return code;
    }
}
