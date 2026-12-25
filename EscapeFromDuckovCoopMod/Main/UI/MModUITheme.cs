using System;
using EscapeFromDuckovCoopMod.Utils;
using UnityEngine;

namespace EscapeFromDuckovCoopMod;

public enum UIThemeMode
{
    White = 0,
    Black = 1,
    Spring = 2,
    Summer = 3
}

internal static class MModUITheme
{
    private static UIThemeMode _preferredMode = UIThemeMode.White;
    internal static bool IsSpringFestival { get; set; } = CnyUtil.IsChuxiOrSpringFestivalToday();
    internal static UIThemeMode CurrentMode => IsSpringFestival ? UIThemeMode.Spring : _preferredMode;

    internal static UIThemeMode NormalizeMode(UIThemeMode mode)
    {
        if (!Enum.IsDefined(typeof(UIThemeMode), mode))
            return UIThemeMode.White;

        return mode;
    }

    internal static bool SetThemeMode(UIThemeMode mode)
    {
        var previous = CurrentMode;
        _preferredMode = NormalizeMode(mode);
        return CurrentMode != previous;
    }

    internal static bool UseChineseNewYearTheme => CurrentMode == UIThemeMode.Spring;
    internal static bool IsDarkTheme => CurrentMode == UIThemeMode.Black;
    internal static bool IsSummerTheme => CurrentMode == UIThemeMode.Summer;
    internal static bool ShouldShowNewYearDecorations => UseChineseNewYearTheme;

    internal static Color Primary => UseChineseNewYearTheme
        ? new Color(0.80f, 0.13f, 0.18f, 1f)
        : IsSummerTheme
            ? new Color(0.06f, 0.58f, 0.90f, 1f)
        : IsDarkTheme
            ? new Color(0.49f, 0.84f, 0.98f, 1f)
            : new Color(0.31f, 0.52f, 0.84f, 1f);

    internal static Color PrimaryHover => UseChineseNewYearTheme
        ? new Color(0.88f, 0.18f, 0.24f, 1f)
        : IsSummerTheme
            ? new Color(0.12f, 0.72f, 1f, 1f)
        : IsDarkTheme
            ? new Color(0.66f, 0.9f, 1f, 1f)
            : new Color(0.41f, 0.62f, 0.92f, 1f);

    internal static Color PrimaryActive => UseChineseNewYearTheme
        ? new Color(0.68f, 0.09f, 0.14f, 1f)
        : IsSummerTheme
            ? new Color(0.02f, 0.42f, 0.76f, 1f)
        : IsDarkTheme
            ? new Color(0.37f, 0.74f, 0.91f, 1f)
            : new Color(0.22f, 0.40f, 0.70f, 1f);

    internal static Color PrimaryText => IsDarkTheme ? new Color(0.025f, 0.082f, 0.12f, 1f) : new Color(1f, 1f, 1f, 0.96f);
    internal static Color BgDark => UseChineseNewYearTheme ? new Color(0.23f, 0.23f, 0.23f, 1f) : IsSummerTheme ? new Color(0.70f, 0.90f, 0.98f, 1f) : IsDarkTheme ? new Color(0.025f, 0.067f, 0.096f, 1f) : new Color(0.92f, 0.95f, 0.98f, 1f);
    internal static Color BgMedium => UseChineseNewYearTheme ? new Color(0.27f, 0.27f, 0.27f, 1f) : IsSummerTheme ? new Color(0.82f, 0.95f, 1f, 1f) : IsDarkTheme ? new Color(0.052f, 0.112f, 0.15f, 1f) : new Color(0.96f, 0.975f, 0.99f, 1f);
    internal static Color BgLight => UseChineseNewYearTheme ? new Color(0.32f, 0.32f, 0.32f, 1f) : IsSummerTheme ? new Color(1f, 1f, 1f, 1f) : IsDarkTheme ? new Color(0.09f, 0.175f, 0.222f, 1f) : new Color(1f, 1f, 1f, 1f);
    internal static Color TextPrimary => IsDarkTheme ? new Color(0.93f, 0.976f, 1f, 1f) : UseChineseNewYearTheme ? new Color(1f, 1f, 1f, 0.96f) : IsSummerTheme ? new Color(0.02f, 0.18f, 0.32f, 0.96f) : new Color(0.10f, 0.12f, 0.16f, 0.96f);
    internal static Color TextSecondary => UseChineseNewYearTheme ? new Color(1f, 1f, 1f, 0.84f) : IsSummerTheme ? new Color(0.07f, 0.30f, 0.46f, 0.88f) : IsDarkTheme ? new Color(0.76f, 0.856f, 0.908f, 0.96f) : new Color(0.30f, 0.35f, 0.43f, 0.88f);
    internal static Color TextTertiary => UseChineseNewYearTheme ? new Color(1f, 1f, 1f, 0.66f) : IsSummerTheme ? new Color(0.12f, 0.42f, 0.58f, 0.78f) : IsDarkTheme ? new Color(0.64f, 0.76f, 0.819f, 0.94f) : new Color(0.47f, 0.53f, 0.62f, 0.78f);
    internal static Color Success => UseChineseNewYearTheme ? new Color(0.45f, 0.75f, 0.50f, 1f) : IsSummerTheme ? new Color(0.13f, 0.70f, 0.58f, 1f) : IsDarkTheme ? new Color(0.44f, 0.85f, 0.73f, 1f) : new Color(0.20f, 0.63f, 0.43f, 1f);
    internal static Color Warning => UseChineseNewYearTheme ? new Color(0.90f, 0.75f, 0.35f, 1f) : IsSummerTheme ? new Color(1f, 0.79f, 0.18f, 1f) : IsDarkTheme ? new Color(1f, 0.79f, 0.47f, 1f) : new Color(0.84f, 0.58f, 0.20f, 1f);
    internal static Color Error => UseChineseNewYearTheme ? new Color(0.85f, 0.45f, 0.40f, 1f) : IsSummerTheme ? new Color(0.93f, 0.36f, 0.32f, 1f) : IsDarkTheme ? new Color(1f, 0.55f, 0.58f, 1f) : new Color(0.82f, 0.30f, 0.34f, 1f);
    internal static Color Info => UseChineseNewYearTheme ? new Color(0.55f, 0.65f, 0.80f, 1f) : IsSummerTheme ? new Color(0.02f, 0.56f, 0.92f, 1f) : IsDarkTheme ? new Color(0.49f, 0.84f, 0.98f, 1f) : new Color(0.36f, 0.54f, 0.78f, 1f);
    internal static Color InputBg => UseChineseNewYearTheme ? new Color(0.33f, 0.33f, 0.33f, 1f) : IsSummerTheme ? new Color(1f, 1f, 1f, 0.86f) : IsDarkTheme ? new Color(0.022f, 0.07f, 0.103f, 0.93f) : new Color(1f, 1f, 1f, 0.78f);
    internal static Color InputBorder => UseChineseNewYearTheme ? new Color(0.42f, 0.42f, 0.42f, 1f) : IsSummerTheme ? new Color(0.20f, 0.67f, 0.96f, 0.44f) : IsDarkTheme ? new Color(0.54f, 0.801f, 0.908f, 0.28f) : new Color(0.74f, 0.79f, 0.86f, 0.62f);
    internal static Color Divider => UseChineseNewYearTheme ? new Color(1f, 1f, 1f, 0.24f) : IsSummerTheme ? new Color(0.06f, 0.48f, 0.76f, 0.18f) : IsDarkTheme ? new Color(0.62f, 0.86f, 0.96f, 0.16f) : new Color(0.43f, 0.49f, 0.58f, 0.16f);
    internal static Color GlassBg => UseChineseNewYearTheme ? new Color(0.80f, 0.13f, 0.18f, 0.75f) : IsSummerTheme ? new Color(0.68f, 0.90f, 1f, 0.70f) : IsDarkTheme ? new Color(0.032f, 0.091f, 0.128f, 0.78f) : new Color(1f, 1f, 1f, 0.54f);
    internal static Color Shadow => new(0f, 0f, 0f, UseChineseNewYearTheme ? 0.25f : IsDarkTheme ? 0.24f : IsSummerTheme ? 0.16f : 0.12f);

    internal static Color PanelBg => UseChineseNewYearTheme ? new Color(0.80f, 0.13f, 0.18f, 0.96f) : IsSummerTheme ? new Color(0.62f, 0.87f, 0.98f, 0.92f) : IsDarkTheme ? new Color(0.021f, 0.061f, 0.093f, 0.91f) : new Color(1f, 1f, 1f, 0.62f);
    internal static Color CardBg => UseChineseNewYearTheme ? new Color(0.73f, 0.10f, 0.15f, 0.95f) : IsSummerTheme ? new Color(1f, 1f, 1f, 0.72f) : IsDarkTheme ? new Color(0.040f, 0.094f, 0.14f, 0.74f) : new Color(1f, 1f, 1f, 0.56f);
    internal static Color ButtonBg => UseChineseNewYearTheme ? new Color(0.96f, 0.82f, 0.18f, 0.98f) : IsSummerTheme ? new Color(1f, 0.86f, 0.24f, 0.96f) : IsDarkTheme ? new Color(0.146f, 0.249f, 0.305f, 0.96f) : new Color(1f, 1f, 1f, 0.72f);
    internal static Color ButtonHover => UseChineseNewYearTheme ? new Color(1f, 0.88f, 0.30f, 1f) : IsSummerTheme ? new Color(1f, 0.92f, 0.42f, 1f) : IsDarkTheme ? new Color(0.188f, 0.324f, 0.39f, 1f) : new Color(0.88f, 0.93f, 1f, 0.90f);
    internal static Color ButtonActive => UseChineseNewYearTheme ? new Color(0.88f, 0.72f, 0.10f, 1f) : IsSummerTheme ? new Color(0.95f, 0.70f, 0.10f, 1f) : IsDarkTheme ? new Color(0.115f, 0.22f, 0.28f, 1f) : new Color(0.78f, 0.86f, 0.96f, 0.96f);
    internal static Color ButtonText => UseChineseNewYearTheme ? new Color(0.28f, 0.16f, 0.02f, 0.98f) : IsSummerTheme ? new Color(0.02f, 0.18f, 0.32f, 0.98f) : IsDarkTheme ? new Color(1f, 1f, 1f, 0.96f) : new Color(1f, 1f, 1f, 0.96f);
    internal static Color GlassInputBg => UseChineseNewYearTheme ? new Color(0.66f, 0.08f, 0.13f, 0.96f) : IsSummerTheme ? new Color(1f, 1f, 1f, 0.78f) : IsDarkTheme ? new Color(0.021f, 0.065f, 0.096f, 0.95f) : new Color(1f, 1f, 1f, 0.68f);
    internal static Color Accent => UseChineseNewYearTheme ? new Color(0.80f, 0.13f, 0.18f, 1f) : IsSummerTheme ? new Color(1f, 0.78f, 0.16f, 1f) : IsDarkTheme ? new Color(0.49f, 0.84f, 0.98f, 1f) : new Color(0.52f, 0.68f, 0.90f, 1f);
    internal static Color GlassText => IsDarkTheme ? new Color(0.93f, 0.976f, 1f, 1f) : UseChineseNewYearTheme ? new Color(1f, 1f, 1f, 0.96f) : IsSummerTheme ? new Color(0.02f, 0.18f, 0.32f, 0.96f) : new Color(0.10f, 0.12f, 0.16f, 0.96f);
    internal static Color GlassTextSecondary => UseChineseNewYearTheme ? new Color(1f, 1f, 1f, 0.82f) : IsSummerTheme ? new Color(0.07f, 0.30f, 0.46f, 0.84f) : IsDarkTheme ? new Color(0.76f, 0.856f, 0.908f, 0.96f) : new Color(0.30f, 0.35f, 0.43f, 0.86f);
    internal static Color GlassDivider => UseChineseNewYearTheme ? new Color(1f, 1f, 1f, 0.14f) : IsSummerTheme ? new Color(0.06f, 0.48f, 0.76f, 0.16f) : IsDarkTheme ? new Color(0.62f, 0.86f, 0.96f, 0.15f) : new Color(0.36f, 0.42f, 0.50f, 0.14f);
    internal static Color ViewportBg => UseChineseNewYearTheme ? new Color(0.70f, 0.09f, 0.14f, 0.98f) : IsSummerTheme ? new Color(0.78f, 0.93f, 1f, 0.44f) : IsDarkTheme ? new Color(0.025f, 0.069f, 0.089f, 0.46f) : new Color(1f, 1f, 1f, 0.32f);
}
