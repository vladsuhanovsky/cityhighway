using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Presentation;
using UnityEditor;
using UnityEngine;

public static class ProfileRoadWorkerHumanoidAudit
{
    [MenuItem("City Highways/Profile/Audit Road Worker Humanoid")]
    public static void Audit() => AuditPaths(new[] { false, true }.Select(female => ProfileRoadWorkerTrial.AssetPath(female, false)));

    [MenuItem("City Highways/Profile/Audit Scenario V2 GLB Humanoid")]
    public static void AuditScenario() => AuditPaths(new[] { false, true }.Select(female =>
        ProfileScenarioIntake.GlbTrialPath(female, ProfileScenarioIntake.GlbTrial.Base)));

    public static bool TryBuildAvatar(GameObject clone, out Avatar avatar, out string report, bool calibrateReferencePose = false) =>
        ProfileScenarioAvatarBuilder.TryBuildAvatar(clone, out avatar, out report, calibrateReferencePose);

    static void AuditPaths(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!ProfileRoadWorkerTrial.TryInspect(asset, out _, out var error))
            { Debug.LogWarning(path + ": " + error); continue; }
            PreviewRenderUtility preview = null;
            Avatar avatar = null;
            GameObject clone = null;
            try
            {
                preview = new PreviewRenderUtility();
                clone = preview.InstantiatePrefabInScene(asset);
                foreach (var a in clone.GetComponentsInChildren<Animator>(true)) a.enabled = false;
                foreach (var a in clone.GetComponentsInChildren<Animation>(true)) a.enabled = false;
                bool valid = TryBuildAvatar(clone, out avatar, out var report, path.StartsWith(ProfileScenarioIntake.Root, StringComparison.Ordinal));
                if (valid) Debug.Log(path + ": " + report); else Debug.LogWarning(path + ": " + report);
            }
            catch (Exception ex) { Debug.LogWarning(path + ": Humanoid audit failed: " + ex.Message); }
            finally
            {
                if (clone != null) UnityEngine.Object.DestroyImmediate(clone);
                if (avatar != null) UnityEngine.Object.DestroyImmediate(avatar);
                preview?.Cleanup();
            }
        }
    }
}
