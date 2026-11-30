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

    // The returned Avatar is temporary and owned by the caller. Build only on
    // an isolated preview clone, never on a source asset or live character.
    public static bool TryBuildAvatar(GameObject clone, out Avatar avatar, out string report, bool calibrateReferencePose = false)
    {
        avatar = null;
        report = "";
        if (!ProfileRoadWorkerTrial.TryInspect(clone, out _, out var error))
        { report = error; return false; }
        Transform[] poseNodes = null;
        Quaternion[] originalRotations = null;
        Vector3[] originalPositions = null, originalScales = null;
        try
        {
            var boneSet = new HashSet<Transform>();
            foreach (var skin in clone.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var bone in skin.bones)
                    for (var t = bone; t != null; t = t.parent)
                    {
                        boneSet.Add(t);
                        if (t == clone.transform) break;
                    }
            var ordered = clone.GetComponentsInChildren<Transform>(true).Where(boneSet.Contains).ToArray();
            if (ordered.Select(t => t.name).Distinct(StringComparer.Ordinal).Count() != ordered.Length)
                throw new InvalidOperationException("Duplicate skeleton transform names.");
            var names = ordered.ToDictionary(t => t.name, StringComparer.Ordinal);
            var human = new List<HumanBone>();
            var missing = new List<string>();
            string[] trait = HumanTrait.BoneName;
            for (int i = 0; i < trait.Length; i++)
            {
                string name = trait[i];
                if (names.TryGetValue(name.Replace(" ", ""), out var bone))
                    human.Add(new HumanBone { humanName = name, boneName = bone.name,
                        limit = new HumanLimit { useDefaultValues = true } });
                else if (HumanTrait.RequiredBone(i)) missing.Add(name);
            }
            if (missing.Count != 0)
            { report = "Missing required bones: " + string.Join(", ", missing); return false; }
            // The authored bind pose remains intact. Build the Avatar against a
            // temporary, approximately neutral T reference, then restore the clone.
            if (calibrateReferencePose)
            {
                poseNodes = ordered;
                originalRotations = ordered.Select(t => t.localRotation).ToArray();
                originalPositions = ordered.Select(t => t.localPosition).ToArray();
                originalScales = ordered.Select(t => t.localScale).ToArray();
                if (!ProfileScenarioIntake.TryCalibrateReferencePose(names, clone.transform.up, out var calibrationError))
                { report = calibrationError; return false; }
            }
            var desc = new HumanDescription {
                human = human.ToArray(),
                skeleton = ordered.Select(t => new SkeletonBone { name = t.name, position = t.localPosition,
                    rotation = t.localRotation, scale = t.localScale }).ToArray(),
                upperArmTwist = .5f, lowerArmTwist = .5f, upperLegTwist = .5f, lowerLegTwist = .5f,
                armStretch = .05f, legStretch = .05f, feetSpacing = 0f, hasTranslationDoF = false
            };
            avatar = AvatarBuilder.BuildHumanAvatar(clone, desc);
            bool valid = avatar != null && avatar.isValid && avatar.isHuman;
            report = "Mapped " + human.Count + " human bones; temporary Humanoid Avatar valid: " + valid +
                ". " + (calibrateReferencePose ? "Temporary arm/leg T-reference calibration applied. " : "") +
                "Rest pose, hand twist and retargeting require visual verification.";
            if (valid) return true;
            if (avatar != null) UnityEngine.Object.DestroyImmediate(avatar);
            avatar = null;
            return false;
        }
        catch (Exception ex)
        {
            if (avatar != null) UnityEngine.Object.DestroyImmediate(avatar);
            avatar = null;
            report = "Avatar build failed: " + ex.Message;
            return false;
        }
        finally
        {
            if (poseNodes != null && originalRotations != null)
                for (int i = 0; i < poseNodes.Length; i++)
                {
                    poseNodes[i].localPosition = originalPositions[i];
                    poseNodes[i].localRotation = originalRotations[i];
                    poseNodes[i].localScale = originalScales[i];
                }
        }
    }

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
