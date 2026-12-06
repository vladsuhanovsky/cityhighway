using CityHighways.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Text;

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

    const string PreflightMenu = "City Highways/Profile/Check local Scenario V2 city readiness";

    [MenuItem(PreflightMenu)]
    static void Preflight()
    {
        var report = new StringBuilder("Scenario V2 local city technical preflight (default outfits only)\n");
        report.AppendLine("Uses original expanded bank; no fallback, no production approval.");
        foreach (bool female in new[]{false,true})
        {
            string gender = female ? CharacterCatalog.Female : CharacterCatalog.Male;
            report.AppendLine("\n" + gender + ": " + ProfileScenarioWardrobePreview.ExpandedPath(female));
            Scene scene = default;
            try
            {
                scene = EditorSceneManager.NewPreviewScene();
                var root = new GameObject("Scenario city preflight (temporary)");
                SceneManager.MoveGameObjectToScene(root,scene);
                bool ok = CityProfileWalker.TryCheckLocalScenarioTrial(
                    ProfileAppearance.FromOutfit(Outfit.DefaultFor(gender)),root.transform,out var diagnostic);
                report.AppendLine((ok ? "TECHNICAL PASS: " : "BLOCKED: ") + diagnostic);
            }
            catch (System.Exception ex) { report.AppendLine("BLOCKED: " + ex.Message); }
            finally { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); }
        }
        report.AppendLine("\nVisual approval and rights review remain separate. Static-only or rejected replacement banks are not selected.");
        string result = report.ToString();
        Debug.Log(result);
        if (EditorUtility.DisplayDialog("Scenario V2 city readiness",result,"Copy report","Close"))
            EditorGUIUtility.systemCopyBuffer = result;
    }

    [MenuItem(PreflightMenu,true)]
    static bool ValidatePreflight() => !EditorApplication.isPlayingOrWillChangePlaymode;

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
