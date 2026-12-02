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

        // Explicit editor-only comparison order. Do not use this as a fallback
        // or runtime asset priority: the original bank remains the default.
        public static IReadOnlyList<Trial> ReviewBanks { get; } = Array.AsReadOnly(new[]
        {
            Trial.WardrobeHeadVariants, Trial.WardrobeGloveFitReview, Trial.WardrobeVestRefinement,
            Trial.WardrobeHeadFitReview, Trial.WardrobeHairFitReview, Trial.WardrobeHeadDetailReview,
            Trial.WardrobeSkinIndexReview, Trial.WardrobeHairMotionCandidate, Trial.WardrobeWorkwearMotionCandidate
        });

        public static Trial[] AvailableReviewBanks(bool female, Func<string, bool> exists)
        {
            if (exists == null) return Array.Empty<Trial>();
            return ReviewBanks.Where(t => exists(ProfileScenarioIntake.GlbTrialPath(female, t))).ToArray();
        }

        public static string ReviewBankLabel(Trial trial, bool english)
        {
            switch (trial)
            {
                case Trial.WardrobeHeadVariants: return english ? "Original bank" : "Исходный комплект";
                case Trial.WardrobeGloveFitReview: return english ? "Glove fit" : "Посадка перчаток";
                case Trial.WardrobeVestRefinement: return english ? "Vest refinement" : "Посадка жилета";
                case Trial.WardrobeHeadFitReview: return english ? "Head fit" : "Посадка каски";
                case Trial.WardrobeHairFitReview: return english ? "Hair fit" : "Посадка волос";
                case Trial.WardrobeHeadDetailReview: return english ? "Head detail" : "Детали головы";
                case Trial.WardrobeSkinIndexReview: return english ? "Skin index" : "Индексы скиннинга";
                case Trial.WardrobeHairMotionCandidate: return english ? "Hair motion (experimental)" : "Волосы в движении (эксп.)";
                case Trial.WardrobeWorkwearMotionCandidate: return english ? "Workwear motion (REJECTED)" : "Одежда в движении (ОТКЛОНЕНО)";
                default: throw new ArgumentOutOfRangeException(nameof(trial));
            }
        }

        public static string ExpandedPath(bool female) =>
            ProfileScenarioIntake.GlbTrialPath(female, Trial.WardrobeHeadVariants);

        public static string GloveReviewPath(bool female) =>
            ProfileScenarioIntake.GlbTrialPath(female, Trial.WardrobeGloveFitReview);

        public static bool TryLoadGloveReview(bool female, out GameObject model, out string error) =>
            TryLoadExpandedReview(female, Trial.WardrobeGloveFitReview, out model, out error);

        public static bool TryLoadExpandedReview(bool female, Trial trial, out GameObject model, out string error)
        {
            model = null;
            if (ProfileScenarioIntake.IsStaticOnlyTrial(trial))
            { error = "Static-only bank: use the modular wardrobe editor, not the animated profile demo."; return false; }
            if (!ProfileScenarioIntake.HasExpandedHeadVariants(trial))
            { error = "Expected an expanded local review bank."; return false; }
            model = AssetDatabase.LoadAssetAtPath<GameObject>(ProfileScenarioIntake.GlbTrialPath(female, trial));
            if (model == null) { error = "Import the selected local review archive first."; return false; }
            if (TryValidate(model, female, out error, true)) return true;
            model = null;
            return false;
        }

        public static string VariantOf(Transform node, Transform root)
        {
            if (node == null || root == null || (node != root && !node.IsChildOf(root))) return null;
            for (var t = node; t != null; t = t.parent)
            {
                string id = ProfileScenarioIntake.HeadVariantId(t.name);
                if (id != null) return id;
                if (t == root) break;
            }
            return null;
        }

        static bool HasAncestor(Transform node, Transform root, string name)
        {
            for (var t = node; t != null; t = t.parent)
            {
                if (t.name == name) return true;
                if (t == root) break;
            }
            return false;
        }

        public static string Group(Transform node, Transform root, bool female, bool expanded = false)
        {
            if (node == null || root == null || (node != root && !node.IsChildOf(root))) return null;
            bool body = false;
            for (var t = node; t != null; t = t.parent)
            {
                if (t.name == ProfileScenarioIntake.FeetCoverageNode) return "Feet coverage";
                if (t.name == "Mesh_0") body = true;
                string variant = ProfileScenarioIntake.HeadVariantId(t.name);
                string group = ProfileScenarioIntake.WorkwearGroup(t.name);
                if (variant != null && (expanded ?
                    Array.IndexOf(ProfileScenarioIntake.HeadVariantIds(group, female), variant) < 0 :
                    (female ? variant != "FH01" : variant != "MH02" && variant != "B01" && variant != "ST01"))) return null;
                if (group != null) return group;
                if (t == root) break;
            }
            return body ? "Body / other" : null;
        }

        public static bool TryValidate(GameObject model, bool female, out string error, bool expanded = false)
        {
            if (!ProfileRoadWorkerTrial.TryInspect(model, out _, out error)) return false;
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (model.GetComponentsInChildren<Renderer>(true).Length != skins.Length ||
                model.GetComponentsInChildren<Animation>(true).Length != 0)
            { error = "Expected skinned-only combined wardrobe without legacy animation."; return false; }
            var groups = skins.Select(r => Group(r.transform, model.transform, female, expanded)).ToArray();
            if (expanded && !ProfileScenarioIntake.HeadVariantsComplete(skins.Select(r => VariantOf(r.transform, model.transform)).Where(id => id != null), female))
            { error = "Incomplete expanded head variant bank."; return false; }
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

        // Only the explicit local demo may prefer the expanded bank. Older
        // fixed variants remain the fallback and retain their original contract.
        public static bool TryLoadProfile(bool female, out GameObject model, out bool expanded, out string error)
        {
            expanded = false;
            var bank = AssetDatabase.LoadAssetAtPath<GameObject>(ExpandedPath(female));
            if (bank != null)
            {
                if (TryValidate(bank, female, out var bankError, true))
                { model = bank; expanded = true; error = null; return true; }
                Debug.LogWarning("Scenario V2 expanded bank rejected; trying fixed preview: " + bankError);
            }
            return TryLoad(female, out model, out error);
        }

        public static bool TryApply(GameObject model, bool female, Wear requested, int tint, out string error,
            bool expanded = false, IReadOnlyDictionary<string,string> choices = null)
        {
            if (!TryApplySelection(model, female, requested, tint, out error, expanded, choices)) return false;
            foreach (var animator in model.GetComponentsInChildren<Animator>(true))
            {
                animator.enabled = false; animator.runtimeAnimatorController = null;
                animator.applyRootMotion = false; animator.fireEvents = false;
            }
            return true;
        }

        // Selection changes only renderer visibility/tint, not the Animator
        // or transforms. A running local preview graph can keep its phase.
        public static bool TryApplySelection(GameObject model, bool female, Wear requested, int tint, out string error,
            bool expanded, IReadOnlyDictionary<string,string> choices)
        {
            if (model == null || EditorUtility.IsPersistent(model))
            { error = "Only a disposable preview clone may be changed."; return false; }
            if (!TryValidate(model, female, out error, expanded)) return false;
            var visible = ProfileScenarioIntake.VisibleTrialWear(requested, female);
            bool boots = (visible & Wear.Boots) != 0;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string group = Group(skin.transform, model.transform, female, expanded);
                var flag = ProfileScenarioIntake.TrialWearForGroup(group);
                skin.enabled = group == "Body / other" || (group == "Feet coverage" ?
                    ProfileScenarioIntake.ShowFeetCoverage(true, boots, boots, true) : (visible & flag) != 0);
                if (expanded && (flag & (Wear.Hair | Wear.Beard | Wear.Moustache)) != 0)
                {
                    string selected = null;
                    choices?.TryGetValue(group, out selected);
                    skin.enabled = ProfileScenarioIntake.ShowHeadVariant(group, female, selected,
                        VariantOf(skin.transform, model.transform), requested);
                }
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
