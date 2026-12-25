namespace EscapeFromDuckovCoopMod;

public sealed partial class AISyncSettingsUI
{
    private void BuildDangerousOptionsPage(Transform nav, Transform pages)
    {
        const string key = "dangerousOptions";
        var title = CoopLocalization.Get("ui.settings.nav.dangerousOptions");
        var page = CreatePage(key, pages);
        CreateNavButton(nav, key, title);
        var section = CreateSection(page, title, CoopLocalization.Get("ui.settings.dangerousOptions.subtitle"), false, key);
        CreateBoolField(section, CoopLocalization.Get("ui.settings.stackSafetyCheck"),
            () => _workingGeneral.StackSafetyCheckEnabled, v => _workingGeneral.StackSafetyCheckEnabled = v,
            false, _defaultGeneral.StackSafetyCheckEnabled, CoopLocalization.Get("ui.settings.stackSafetyCheck.desc"));
    }
}
