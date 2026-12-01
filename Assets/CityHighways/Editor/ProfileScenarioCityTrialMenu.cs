using CityHighways.Presentation;
using UnityEditor;

public static class ProfileScenarioCityTrialMenu
{
    const string MenuPath = "City Highways/Profile/Enable local Scenario V2 city trial";

    [MenuItem(MenuPath)]
    static void Toggle()
    {
        bool enabled = !EditorPrefs.GetBool(ProfileScenarioCityTrial.PreferenceKey, false);
        EditorPrefs.SetBool(ProfileScenarioCityTrial.PreferenceKey, enabled);
        EditorUtility.DisplayDialog("Scenario V2 city trial",
            enabled ? "Enabled for the next city session. Requires a complete mapping of the owned outfit, the expanded local GLB and reviewed Idle/Walk clips. One character only; not production art." :
            "Disabled for the next city session.", "OK");
    }

    const string LodMenu = "City Highways/Profile/Enable local Scenario V2 body LOD";

    [MenuItem(LodMenu)]
    static void ToggleLod()
    {
        bool enabled = !EditorPrefs.GetBool(ProfileScenarioBodyLod.PreferenceKey, false);
        EditorPrefs.SetBool(ProfileScenarioBodyLod.PreferenceKey, enabled);
        EditorUtility.DisplayDialog("Scenario V2 body LOD",
            enabled ? "Enabled for the next local city trial. Requires the original HeadVariants and WardrobeLODTrial GLBs. Only body/feet are switched; visual and animated quality are experimental." :
            "Disabled for the next city session.", "OK");
    }

    [MenuItem(LodMenu, true)]
    static bool ValidateLod()
    {
        UnityEditor.Menu.SetChecked(LodMenu, EditorPrefs.GetBool(ProfileScenarioBodyLod.PreferenceKey, false));
        return !EditorApplication.isPlayingOrWillChangePlaymode;
    }

    [MenuItem(MenuPath, true)]
    static bool Validate()
    {
        UnityEditor.Menu.SetChecked(MenuPath, EditorPrefs.GetBool(ProfileScenarioCityTrial.PreferenceKey, false));
        return !EditorApplication.isPlayingOrWillChangePlaymode;
    }
}
