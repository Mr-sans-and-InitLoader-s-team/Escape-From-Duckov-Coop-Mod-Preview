using System.Reflection;
using Duckov.MiniGames.BubblePoppers;
using Duckov.MiniGames.GoldMiner;
using Duckov.MiniGames.MouseDodger;
using Duckov.MiniGames.SnakeForces;
using Saves;

namespace EscapeFromDuckovCoopMod;

// The four arcade quest types read the saved record directly and never report a task delta.
[HarmonyPatch]
internal static class SharedHomeQuestScores
{
    internal static bool IsRecord(string key) => key is "MiniGame/Snake/HighScore" or "MiniGame/MouseDodge/HighScore"
        or "MiniGame/GoldMiner/HighLevel" or "MiniGame/BubblePopper/HighLevel";

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.PropertySetter(typeof(SnakeForce), nameof(SnakeForce.HighScore));
        yield return AccessTools.PropertySetter(typeof(MouseDodger), nameof(MouseDodger.HighScore));
        yield return AccessTools.PropertySetter(typeof(GoldMiner), nameof(GoldMiner.HighLevel));
        yield return AccessTools.PropertySetter(typeof(BubblePopper), nameof(BubblePopper.HighLevel));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var save = typeof(SavesSystem).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "Save" && m.IsGenericMethodDefinition && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(int));
        return instructions.MethodReplacer(save, AccessTools.Method(typeof(SharedHomeQuestScores), nameof(SaveRecord)));
    }

    private static void SaveRecord(string key, int value)
    {
        if (SharedHome.Guest && !SharedHome.Applying && IsRecord(key))
        {
            SharedHome.Request("questRecord", new { key, value });
            return;
        }
        SavesSystem.Save(key, value);
        SharedHome.MarkDirty();
    }

    internal static void Update(string key, int value)
    {
        if (IsRecord(key) && value > SavesSystem.Load<int>(key)) SavesSystem.Save(key, value);
    }
}
