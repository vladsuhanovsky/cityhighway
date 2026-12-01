#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wear = CityHighways.Presentation.ProfileScenarioIntake.TrialWear;
using Trial = CityHighways.Presentation.ProfileScenarioIntake.GlbTrial;

namespace CityHighways.Presentation
{
    // Local review only. Never resolves a file from player data or maps trial
    // clothing onto purchased catalog items.
    public static class ProfileScenarioWardrobePreview
    {
        public static string PreferenceKey(bool female) =>
            "CityHighways.ScenarioV2.Wardrobe." + (female ? "f" : "m");

        public static Color HairTint(int index)
        {
            switch (index)
            {
                case 1: return new Color(.35f,.35f,.35f);
                case 2: return new Color(1f,.72f,.48f);
                case 3: return new Color(.72f,.83f,1f);
                default: return Color.white;
            }
        }

        public static string[] CandidatePaths(bool female) => new[] {
            ProfileScenarioIntake.GlbTrialPath(female, Trial.WardrobeLite),
            ProfileScenarioIntake.GlbTrialPath(female, Trial.Wardrobe)
        };

        static bool HasAncestor(Transform node, Transform root, string name)
        {
            for (var t = node; t != null; t = t.parent)
            {
                if (t.name == name) return true;
                if (t == root) break;
            }
            return false;
        }

        public static string Group(Transform node, Transform root, bool female)
        {
            if (node == null || root == null || (node != root && !node.IsChildOf(root))) return null;
            bool body = false;
            for (var t = node; t != null; t = t.parent)
            {
                if (t.name == ProfileScenarioIntake.FeetCoverageNode) return "Feet coverage";
                if (t.name == "Mesh_0") body = true;
                string variant = ProfileScenarioIntake.HeadVariantId(t.name);
                // The old fixed demo must never render an entire variant bank.
                if (variant != null && (female ? variant != "FH01" :
                    variant != "MH02" && variant != "B01" && variant != "ST01")) return null;
                string group = ProfileScenarioIntake.WorkwearGroup(t.name);
                if (group != null) return group;
                if (t == root) break;
            }
            return body ? "Body / other" : null;
        }

        public static bool TryValidate(GameObject model, bool female, out string error)
        {
            if (!ProfileRoadWorkerTrial.TryInspect(model, out _, out error)) return false;
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (model.GetComponentsInChildren<Renderer>(true).Length != skins.Length ||
                model.GetComponentsInChildren<Animation>(true).Length != 0)
            { error = "Expected skinned-only combined wardrobe without legacy animation."; return false; }
            var groups = skins.Select(r => Group(r.transform, model.transform, female)).ToArray();
            if (groups.Any(g => g == null) || !groups.Contains("Feet coverage") ||
                !ProfileScenarioIntake.TrialWearIsComplete(groups, female))
            { error = "Missing or unexpected combined wardrobe module."; return false; }
            foreach (var name in new[] { ProfileScenarioIntake.LeftBootNode, ProfileScenarioIntake.RightBootNode,
                "RW06_Left_GloveTrial", "RW06_Right_GloveTrial" })
                if (!skins.Any(s => HasAncestor(s.transform, model.transform, name)))
                { error = "Missing paired wardrobe module: " + name; return false; }
            foreach (var skin in skins)
                for (var t = skin.transform; t != null && t != model.transform; t = t.parent)
                    if (!t.gameObject.activeSelf)
                    { error = "Inactive imported module hierarchy: " + skin.name; return false; }
            return true;
        }

        public static bool TryLoad(bool female, out GameObject model, out string error)
        {
            model = null; error = "No local combined wardrobe imported.";
            foreach (var path in CandidatePaths(female))
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null) continue;
                if (TryValidate(asset, female, out error))
                { model = asset; return true; }
            }
            return false;
        }

        public static bool TryApply(GameObject model, bool female, Wear requested, int tint, out string error)
        {
            if (model == null || EditorUtility.IsPersistent(model))
            { error = "Only a disposable preview clone may be changed."; return false; }
            if (!TryValidate(model, female, out error)) return false;
            var visible = ProfileScenarioIntake.VisibleTrialWear(requested, female);
            bool boots = (visible & Wear.Boots) != 0;
            foreach (var animator in model.GetComponentsInChildren<Animator>(true))
            {
                animator.enabled = false; animator.runtimeAnimatorController = null;
                animator.applyRootMotion = false; animator.fireEvents = false;
            }
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string group = Group(skin.transform, model.transform, female);
                var flag = ProfileScenarioIntake.TrialWearForGroup(group);
                skin.enabled = group == "Body / other" || (group == "Feet coverage" ?
                    ProfileScenarioIntake.ShowFeetCoverage(true, boots, boots, true) : (visible & flag) != 0);
                skin.updateWhenOffscreen = true;
                if ((flag & (Wear.Hair | Wear.Beard | Wear.Moustache)) == 0) continue;
                var materials = skin.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (material == null) continue;
                    string property = material.HasProperty("_BaseColor") ? "_BaseColor" :
                        material.HasProperty("_Color") ? "_Color" : null;
                    if (property == null) continue;
                    var block = new MaterialPropertyBlock();
                    skin.GetPropertyBlock(block, i);
                    var color = material.GetColor(property);
                    var multiplier = HairTint(tint);
                    block.SetColor(property, new Color(color.r * multiplier.r, color.g * multiplier.g,
                        color.b * multiplier.b, color.a));
                    skin.SetPropertyBlock(block, i);
                }
            }
            return true;
        }

        // One-time rest geometry framing, avoiding importer armature bounds.
        public static bool TryGeometryBounds(GameObject model, Transform space, out Bounds bounds)
        {
            bounds = default;
            if (model == null || space == null) return false;
            var baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            bool found = false;
            try
            {
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled) continue;
                    skin.BakeMesh(baked, false);
                    var matrix = space.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                    foreach (var vertex in baked.vertices)
                    {
                        var v = matrix.MultiplyPoint3x4(vertex);
                        if (!ProfileScenarioIntake.IsFiniteDiagnostic(v)) return false;
                        if (!found) { bounds = new Bounds(v, Vector3.zero); found = true; }
                        else bounds.Encapsulate(v);
                    }
                }
                return found;
            }
            finally
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(baked);
                else UnityEngine.Object.DestroyImmediate(baked);
            }
        }
    }
}
#endif
