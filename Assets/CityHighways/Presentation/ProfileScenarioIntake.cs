using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CityHighways.Presentation
{
    // Intake IDs are deliberately distinct from live CharacterCatalog IDs.
    // These sources are not equipable until fitted, reviewed and explicitly mapped.
    public static class ProfileScenarioIntake
    {
        public const string Root = "Assets/CityHighwaysLicensedArt/ScenarioV2/";

        // Stable camera directions and archive names shared by the preview UI,
        // export and tests. Camera-facing directions are in preview world axes.
        public readonly struct VisualReviewView
        {
            public readonly string Name;
            public readonly float Yaw;
            public VisualReviewView(string name, float yaw) { Name = name; Yaw = yaw; }
            public string PngName(bool head) => (head ? "head-" : "full-") + Name + ".png";
        }

        public static IReadOnlyList<VisualReviewView> VisualReviewViews { get; } =
            Array.AsReadOnly(new[]
            {
                new VisualReviewView("front", 180f),
                new VisualReviewView("right", 270f),
                new VisualReviewView("back", 0f),
                new VisualReviewView("left", 90f)
            });
        // Exact authored lens material, scoped to the glasses renderer by the caller.
        public static bool IsReviewLensMaterialName(string name) =>
            string.Equals(name, "RW07_Lens", StringComparison.Ordinal);

        // Configure a NEW, preview-owned URP Unlit material; never pass imported
        // materials here. Unlit deliberately removes lighting/reflection variables.
        public static bool TryConfigureReviewLens(Material material)
        {
            if (material == null || material.shader == null ||
                material.shader.name != "Universal Render Pipeline/Unlit") return false;
            var required = new[] { "_BaseColor", "_Surface", "_Blend", "_SrcBlend",
                "_DstBlend", "_SrcBlendAlpha", "_DstBlendAlpha", "_ZWrite", "_Cull", "_AlphaClip" };
            if (required.Any(property => !material.HasProperty(property))) return false;
            material.SetColor("_BaseColor", new Color(.7f, .85f, .96f, .2f));
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);
            material.SetFloat("_AlphaClip", 0f);
            if (material.HasProperty("_AlphaToMask")) material.SetFloat("_AlphaToMask", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.DisableKeyword("_ALPHAMODULATE_ON");
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("DepthNormals", false);
            material.SetShaderPassEnabled("DepthNormalsOnly", false);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return true;
        }

        public enum Slot { Body, Hair, Beard, Moustache, Outer, Top, Bottom, Headwear, Footwear, Gloves, Glasses }
        public sealed class Entry
        {
            public string Id { get; }
            public Slot Kind { get; }
            public string Gender { get; }
            public string ScenarioId { get; }
            public string Extension { get; }
            public string LocalPath => Root + "Source/" + Id + "." + Extension;
            public string SourceUrl => "https://app.scenario.com/assets?openAssetId=" + ScenarioId;
            internal Entry(string id, Slot kind, string gender, string scenarioId, string extension = "glb")
            { Id = id; Kind = kind; Gender = gender; ScenarioId = scenarioId; Extension = extension; }
            public bool Fits(string gender) =>
                (gender == CharacterCatalog.Male || gender == CharacterCatalog.Female) &&
                (Gender.Length == 0 || Gender == gender);
        }

        public static IReadOnlyList<Entry> Entries { get; } = Array.AsReadOnly(new Entry[]
        {
            new Entry("M03-3", Slot.Body, "m", "asset_H91SWRqKc24N4PetHTdeVF8D", "fbx"),
            new Entry("F01-B3-v2", Slot.Body, "f", "asset_ji3kuqGaU78PUBpHteskJuKs", "fbx"),
            new Entry("MH01", Slot.Hair, "m", "asset_bMgmKRidBxhoSjp9FoMi6fVC"),
            new Entry("MH02", Slot.Hair, "m", "asset_ftBvb3aqmxbGwiJh34rqBZL4"),
            new Entry("MH03", Slot.Hair, "m", "asset_v5xukqefFj5FcbHjNxbFpjUq"),
            new Entry("MH04", Slot.Hair, "m", "asset_8gMbwkhoBaqm8KiVgWAy4y1F"),
            new Entry("MH05", Slot.Hair, "m", "asset_jMAew5HfdNFwxKxCcf6Cyt23"),
            new Entry("FH01", Slot.Hair, "f", "asset_bN5YXgvQfXaR1UKQqnR1tkzp"),
            new Entry("FH02", Slot.Hair, "f", "asset_NNfq8T1VM7nWet9pBYH4HTdj"),
            new Entry("FH03", Slot.Hair, "f", "asset_K5CayPD6fARbsSriSrit4rQU"),
            new Entry("FH04", Slot.Hair, "f", "asset_XjLQK6UdweHgtpe7FDUoJxAx"),
            new Entry("FH05", Slot.Hair, "f", "asset_uxzsTSVyqaMQa4trX6qn5V6b"),
            new Entry("B01-v2", Slot.Beard, "m", "asset_NmjYMox6FcSVdXm1nHMCguE9"),
            new Entry("B02", Slot.Beard, "m", "asset_6D4DApZi7m7Hq791P2ck7nSA"),
            new Entry("B03", Slot.Beard, "m", "asset_baHy8sZ9Ev88cjFy3eia6iY1"),
            new Entry("B04", Slot.Beard, "m", "asset_FMD4nTXMWxxG65LyK9m6WPhK"),
            new Entry("ST01", Slot.Moustache, "m", "asset_YQUtrbtWXdSQ6dQcgbjrrv57"),
            new Entry("ST02", Slot.Moustache, "m", "asset_MjmBRAAZwddRRXxCBT5vMzCg"),
            new Entry("RW01", Slot.Outer, "", "asset_VgdajybcsegKhjoxh3Zie8SK"),
            new Entry("RW02", Slot.Top, "", "asset_Sbn8qpULATQdXjYQVD22ua5m"),
            new Entry("RW03", Slot.Bottom, "", "asset_aTWkH2GpU5qqHERywGxiVGWY"),
            new Entry("RW04", Slot.Headwear, "", "asset_N6mxrF78YRSE9CM54MFyidau"),
            new Entry("RW05", Slot.Footwear, "", "asset_qFJhiuc3jQkVxjWnwD9d1WLT"),
            new Entry("RW06", Slot.Gloves, "", "asset_xZSBcsg3nqqfVPhtYxWmyozN"),
            new Entry("RW07", Slot.Glasses, "", "asset_8oDzaayKJx9HzDd5Q5UAXhKg"),
        });

        // GLB fitting archive: original rigged source plus separately calibrated local trials.
        public enum GlbTrial { Base, Hair, Hardhat, Trousers, Workwear, Boots, Gloves, Vest, Glasses, Wardrobe, WardrobeLite, WardrobeLOD1, WardrobeLOD2, WardrobeFitReview, WardrobeLiteFitReview, WardrobePpeReview, WardrobeVestReview, WardrobeHeadVariants, WardrobeGloveFitReview, WardrobeVestRefinement, WardrobeHeadFitReview, WardrobeHairFitReview, WardrobeHeadDetailReview, WardrobeSkinIndexReview, WardrobeHairMotionCandidate, WardrobeWorkwearMotionCandidate, WardrobeVestRebuildStatic, WardrobeAccessoryRebuildStatic }

        public static string GlbTrialPath(bool female, GlbTrial trial)
        {
            string body = female ? "F01-B3-v2" : "M03-3";
            switch (trial)
            {
                case GlbTrial.Base: return Root + "Source/" + body + ".glb";
                case GlbTrial.Hair: return Root + "FittedTrials/" + body + "_HairFit.glb";
                case GlbTrial.Hardhat: return Root + "FittedTrials/" + body + "_HardhatFit.glb";
                case GlbTrial.Trousers: return Root + "FittedTrials/" + body + "_TrousersTrial.glb";
                case GlbTrial.Workwear: return Root + "FittedTrials/" + body + "_WorkwearTrial.glb";
                case GlbTrial.Boots: return Root + "FittedTrials/" + body + "_BootsTrial.glb";
                case GlbTrial.Gloves: return Root + "FittedTrials/" + body + "_GlovesTrial.glb";
                case GlbTrial.Vest: return Root + "FittedTrials/" + body + "_VestTrial.glb";
                case GlbTrial.Glasses: return Root + "FittedTrials/" + body + "_GlassesTrial.glb";
                case GlbTrial.Wardrobe: return Root + "FittedTrials/" + body + "_WardrobeTrial.glb";
                case GlbTrial.WardrobeLite: return Root + "FittedTrials/" + body + "_WardrobeLiteTrial.glb";
                case GlbTrial.WardrobeLOD1: return Root + "FittedTrials/" + body + "_WardrobeLOD1Trial.glb";
                case GlbTrial.WardrobeLOD2: return Root + "FittedTrials/" + body + "_WardrobeLOD2Trial.glb";
                case GlbTrial.WardrobeFitReview: return Root + "FittedTrials/" + body + "_WardrobeFitReviewTrial.glb";
                case GlbTrial.WardrobeLiteFitReview: return Root + "FittedTrials/" + body + "_WardrobeLiteFitReviewTrial.glb";
                case GlbTrial.WardrobePpeReview: return Root + "FittedTrials/" + body + "_WardrobePpeReviewTrial.glb";
                case GlbTrial.WardrobeVestReview: return Root + "FittedTrials/" + body + "_WardrobeVestReviewTrial.glb";
                case GlbTrial.WardrobeHeadVariants: return Root + "FittedTrials/" + body + "_WardrobeHeadVariantsTrial.glb";
                case GlbTrial.WardrobeGloveFitReview: return Root + "FittedTrials/" + body + "_WardrobeGloveFitReviewTrial.glb";
                case GlbTrial.WardrobeVestRefinement: return Root + "FittedTrials/" + body + "_WardrobeVestRefinementTrial.glb";
                case GlbTrial.WardrobeHeadFitReview: return Root + "FittedTrials/" + body + "_WardrobeHeadFitReviewTrial.glb";
                case GlbTrial.WardrobeHairFitReview: return Root + "FittedTrials/" + body + "_WardrobeHairFitReviewTrial.glb";
                case GlbTrial.WardrobeHeadDetailReview: return Root + "FittedTrials/" + body + "_WardrobeHeadDetailReviewTrial.glb";
                case GlbTrial.WardrobeSkinIndexReview: return Root + "FittedTrials/" + body + "_WardrobeSkinIndexReviewTrial.glb";
                case GlbTrial.WardrobeHairMotionCandidate: return Root + "FittedTrials/" + body + "_WardrobeHairMotionCandidateTrial.glb";
                case GlbTrial.WardrobeWorkwearMotionCandidate: return Root + "FittedTrials/" + body + "_WardrobeWorkwearMotionCandidateTrial.glb";
                case GlbTrial.WardrobeVestRebuildStatic: return Root + "FittedTrials/" + body + "_WardrobeVestRebuildStaticTrial.glb";
                case GlbTrial.WardrobeAccessoryRebuildStatic: return Root + "FittedTrials/" + body + "_WardrobeAccessoryRebuildStaticTrial.glb";
                default: throw new ArgumentOutOfRangeException(nameof(trial));
            }
        }

        // Exact names of the authored workwear nodes; no substring matching on bones.
        public static bool HasExpandedHeadVariants(GlbTrial trial) =>
            trial == GlbTrial.WardrobeHeadVariants || trial == GlbTrial.WardrobeGloveFitReview || trial == GlbTrial.WardrobeVestRefinement || trial == GlbTrial.WardrobeHeadFitReview ||
            trial == GlbTrial.WardrobeHairFitReview || trial == GlbTrial.WardrobeHeadDetailReview || trial == GlbTrial.WardrobeSkinIndexReview || trial == GlbTrial.WardrobeHairMotionCandidate || trial == GlbTrial.WardrobeWorkwearMotionCandidate || trial == GlbTrial.WardrobeVestRebuildStatic || trial == GlbTrial.WardrobeAccessoryRebuildStatic;

        // The rebuilt vest has a temporary rigid Chest binding. Never expose it in motion review or profile demo.
        public static bool IsStaticOnlyTrial(GlbTrial trial) => trial == GlbTrial.WardrobeVestRebuildStatic || trial == GlbTrial.WardrobeAccessoryRebuildStatic;

        public static string[] HeadVariantIds(string group, bool female)
        {
            switch (group)
            {
                case "Hair": return female ? new[] { "FH01", "FH02", "FH03", "FH04", "FH05" } :
                    new[] { "MH02", "MH01", "MH03", "MH04", "MH05" };
                case "Beard": return female ? Array.Empty<string>() : new[] { "B01", "B02", "B03", "B04" };
                case "Moustache": return female ? Array.Empty<string>() : new[] { "ST01", "ST02" };
                default: return Array.Empty<string>();
            }
        }

        public static string HeadVariantId(string nodeName)
        {
            if (string.IsNullOrEmpty(nodeName) || !nodeName.EndsWith("_FitTrial", StringComparison.Ordinal)) return null;
            string id = nodeName.Substring(0, nodeName.Length - "_FitTrial".Length);
            foreach (var group in new[] { "Hair", "Beard", "Moustache" })
                foreach (bool female in new[] { false, true })
                    if (Array.IndexOf(HeadVariantIds(group, female), id) >= 0) return id;
            return null;
        }

        public static string NormalizeHeadVariant(string group, bool female, string selected)
        {
            var ids = HeadVariantIds(group, female);
            return Array.IndexOf(ids, selected) >= 0 ? selected : ids.Length > 0 ? ids[0] : null;
        }

        public static bool HeadVariantsComplete(IEnumerable<string> found, bool female)
        {
            if (found == null) return false;
            var expected = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in new[] { "Hair", "Beard", "Moustache" })
                foreach (var id in HeadVariantIds(group, female)) expected.Add(id);
            return expected.SetEquals(found);
        }

        public static bool ShowHeadVariant(string group, bool female, string selected, string variant, TrialWear requested)
        {
            if (variant == null) return false;
            var flag = TrialWearForGroup(group);
            return flag != TrialWear.None && (VisibleTrialWear(requested, female) & flag) != 0 &&
                variant == NormalizeHeadVariant(group, female, selected);
        }

        public static string WorkwearGroup(string nodeName)
        {
            switch (nodeName)
            {
                case "MH01_FitTrial": case "MH02_FitTrial": case "MH03_FitTrial": case "MH04_FitTrial": case "MH05_FitTrial":
                case "FH01_FitTrial": case "FH02_FitTrial": case "FH03_FitTrial": case "FH04_FitTrial": case "FH05_FitTrial": return "Hair";
                case "B01_FitTrial": case "B02_FitTrial": case "B03_FitTrial": case "B04_FitTrial": return "Beard";
                case "ST01_FitTrial": case "ST02_FitTrial": return "Moustache";
                case "RW04_FitTrial": return "Hardhat / RW04";
                case "RW01_VestExtractTrial": return "Vest / RW01";
                case "RW07_FitTrial": return "Glasses / RW07";
                case "RW02_SkinnedTrial": return "Jacket / RW02";
                case "RW03_SkinnedTrial": return "Trousers / RW03";
                case "RW05_Left_BootTrial":
                case "RW05_Right_BootTrial": return "Boots / RW05";
                case "RW06_Left_GloveTrial":
                case "RW06_Right_GloveTrial": return "Gloves / RW06";
                default: return null;
            }
        }

        // Local diagnostic selection, deliberately separate from live Outfit and
        // ownership. These flags refer to the fitted prototype variants only.
        [Flags]
        public enum TrialWear
        {
            None = 0, Hair = 1, Beard = 2, Moustache = 4, Hardhat = 8,
            Glasses = 16, Jacket = 32, Trousers = 64, Boots = 128,
            Gloves = 256, Vest = 512, All = 1023
        }

        public const TrialWear DefaultTrialWear = TrialWear.Hair | TrialWear.Jacket |
            TrialWear.Trousers | TrialWear.Boots;

        // Shared review presets for the trial editor and the local game profile.
        // These are not catalog IDs, ownership grants, or certified PPE.
        public enum RoadWorkerReview { Starter, Gloves, Vest, HairAndGlasses }

        // Match the exact previously audited female outfits, not the general
        // road-worker presets (which hide hair under the helmet).
        public static bool TryHairMotionReviewWear(bool female, string hairId, out TrialWear wear)
        {
            wear = TrialWear.None;
            if (!female || (hairId != "FH02" && hairId != "FH04")) return false;
            wear = TrialWear.Hair | TrialWear.Glasses | TrialWear.Trousers | TrialWear.Boots | TrialWear.Gloves |
                (hairId == "FH02" ? TrialWear.Jacket : TrialWear.Vest);
            return true;
        }

        public static TrialWear RoadWorkerReviewWear(RoadWorkerReview preset)
        {
            var starter = DefaultTrialWear | TrialWear.Hardhat | TrialWear.Glasses;
            switch (preset)
            {
                case RoadWorkerReview.HairAndGlasses: return starter & ~TrialWear.Hardhat;
                case RoadWorkerReview.Starter: return starter;
                case RoadWorkerReview.Gloves: return starter | TrialWear.Gloves;
                // Keep the jacket selected underneath so removing the vest
                // restores it. The existing conservative coverage rule hides it.
                case RoadWorkerReview.Vest: return starter | TrialWear.Gloves | TrialWear.Vest;
                default: throw new ArgumentOutOfRangeException(nameof(preset));
            }
        }

        // Only relevant clothing interfaces. Paired gloves/boots do not
        // compare against their other half; covered modules are excluded by caller.
        public static bool IsHeadReviewGroup(string group)
        {
            switch (TrialWearForGroup(group))
            {
                case TrialWear.Hair: case TrialWear.Beard: case TrialWear.Moustache:
                case TrialWear.Hardhat: case TrialWear.Glasses: return true;
                default: return false;
            }
        }

        // Head review includes co-visible distinct groups. Hair and helmet
        // are mutually exclusive under the existing trial coverage policy.
        public static bool IsHeadReviewInterface(string a, string b)
        {
            if (!IsHeadReviewGroup(a) || !IsHeadReviewGroup(b)) return false;
            var x = TrialWearForGroup(a); var y = TrialWearForGroup(b);
            return x != y && (x | y) != (TrialWear.Hair | TrialWear.Hardhat);
        }

        // Long hair and facial hair may reach the collar or upper torso.
        // Visibility is enforced by the caller; never compare hidden garments.
        public static bool IsHeadClothingInterface(string a, string b)
        {
            var pair = TrialWearForGroup(a) | TrialWearForGroup(b);
            return pair == (TrialWear.Hair | TrialWear.Jacket) ||
                pair == (TrialWear.Hair | TrialWear.Vest) ||
                pair == (TrialWear.Beard | TrialWear.Jacket) ||
                pair == (TrialWear.Beard | TrialWear.Vest);
        }

        public static bool IsWorkwearInterface(string a, string b)
        {
            var x = TrialWearForGroup(a);
            var y = TrialWearForGroup(b);
            if (x == y || x == TrialWear.None || y == TrialWear.None) return false;
            switch (x | y)
            {
                case TrialWear.Jacket | TrialWear.Trousers:
                case TrialWear.Jacket | TrialWear.Gloves:
                case TrialWear.Vest | TrialWear.Trousers:
                case TrialWear.Vest | TrialWear.Gloves:
                case TrialWear.Trousers | TrialWear.Boots:
                    return true;
                default: return false;
            }
        }

        public static TrialWear TrialWearForGroup(string group)
        {
            switch (group)
            {
                case "Hair": return TrialWear.Hair;
                case "Beard": return TrialWear.Beard;
                case "Moustache": return TrialWear.Moustache;
                case "Hardhat / RW04": return TrialWear.Hardhat;
                case "Glasses / RW07": return TrialWear.Glasses;
                case "Jacket / RW02": return TrialWear.Jacket;
                case "Trousers / RW03": return TrialWear.Trousers;
                case "Boots / RW05": return TrialWear.Boots;
                case "Gloves / RW06": return TrialWear.Gloves;
                case "Vest / RW01": return TrialWear.Vest;
                default: return TrialWear.None;
            }
        }

        public static TrialWear NormalizeTrialWear(TrialWear requested, bool female) =>
            requested & (female ? TrialWear.All & ~(TrialWear.Beard | TrialWear.Moustache) : TrialWear.All);

        // Conservative preview only: hat hides unfitted hair and vest replaces
        // jacket visually. The underlying selections remain intact.
        public static TrialWear VisibleTrialWear(TrialWear requested, bool female)
        {
            var visible = NormalizeTrialWear(requested, female);
            if ((visible & TrialWear.Hardhat) != 0) visible &= ~TrialWear.Hair;
            if ((visible & TrialWear.Vest) != 0) visible &= ~TrialWear.Jacket;
            return visible;
        }

        public static bool TrialWearIsComplete(IEnumerable<string> groups, bool female)
        {
            if (groups == null) return false;
            var names = new HashSet<string>(groups, StringComparer.Ordinal);
            if (!names.Contains("Body / other")) return false;
            var found = TrialWear.None;
            foreach (var group in names) found |= TrialWearForGroup(group);
            return found == NormalizeTrialWear(TrialWear.All, female);
        }

        // Provisional per-character planning targets, not platform performance guarantees.
        public const int ProfileTriangleTarget = 65000;
        public const int CityNearTriangleTarget = 20000;
        public const int CityFarTriangleTarget = 5000;

        // Suggested screen-height bands for manual comparison only. No
        // production LODGroup or automatic switching is installed here.
        public const float NearScreenHeight = .20f;
        public const float FarScreenHeight = .06f;

        public static GlbTrial RecommendWardrobeTrial(float relativeHeight)
        {
            if (float.IsNaN(relativeHeight) || float.IsInfinity(relativeHeight) || relativeHeight < 0f)
                throw new ArgumentOutOfRangeException(nameof(relativeHeight));
            if (relativeHeight >= NearScreenHeight) return GlbTrial.WardrobeLite;
            if (relativeHeight >= FarScreenHeight) return GlbTrial.WardrobeLOD1;
            return GlbTrial.WardrobeLOD2;
        }

        public static bool IsWardrobeTrial(GlbTrial trial) =>
            trial == GlbTrial.Wardrobe || trial == GlbTrial.WardrobeLite ||
            trial == GlbTrial.WardrobeLOD1 || trial == GlbTrial.WardrobeLOD2 || IsFitReviewTrial(trial);

        // Unity Humanoid exposes three bones per finger (no fingertip end
        // bone). Audit the two mapped inter-joint lengths, not fingertip reach.
        public static (HumanBodyBones, HumanBodyBones)[] FingerDiagnosticPairs()
        {
            var pairs = new List<(HumanBodyBones, HumanBodyBones)>();
            foreach (string side in new[] { "Left", "Right" })
                foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
                {
                    var prefix = side + finger;
                    var proximal = (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), prefix + "Proximal");
                    var intermediate = (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), prefix + "Intermediate");
                    var distal = (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), prefix + "Distal");
                    pairs.Add((proximal, intermediate));
                    pairs.Add((intermediate, distal));
                }
            return pairs.ToArray();
        }

        public static bool IsFitReviewTrial(GlbTrial trial) =>
            trial == GlbTrial.WardrobeFitReview || trial == GlbTrial.WardrobeLiteFitReview || trial == GlbTrial.WardrobePpeReview || trial == GlbTrial.WardrobeVestReview || HasExpandedHeadVariants(trial);

        public static string WardrobeTrialLabel(GlbTrial trial)
        {
            switch (trial)
            {
                case GlbTrial.Wardrobe: return "2K original";
                case GlbTrial.WardrobeLite: return "1K original geometry";
                case GlbTrial.WardrobeLOD1: return "LOD1 diagnostic";
                case GlbTrial.WardrobeLOD2: return "LOD2 diagnostic";
                case GlbTrial.WardrobeFitReview: return "2K fit review";
                case GlbTrial.WardrobeLiteFitReview: return "1K fit review";
                case GlbTrial.WardrobePpeReview: return "1K PPE fit review";
                case GlbTrial.WardrobeVestReview: return "1K vest fit review";
                case GlbTrial.WardrobeHeadVariants: return "1K head variants";
                case GlbTrial.WardrobeGloveFitReview: return "1K glove fit review";
                case GlbTrial.WardrobeVestRefinement: return "1K vest refinement";
                case GlbTrial.WardrobeHeadFitReview: return "1K head fit review";
                case GlbTrial.WardrobeHairFitReview: return "1K hair fit review";
                case GlbTrial.WardrobeHeadDetailReview: return "1K head detail review";
                case GlbTrial.WardrobeSkinIndexReview: return "1K skin index review";
                case GlbTrial.WardrobeHairMotionCandidate: return "1K hair motion candidate";
                case GlbTrial.WardrobeWorkwearMotionCandidate: return "1K workwear motion candidate";
                case GlbTrial.WardrobeVestRebuildStatic: return "Vest rebuild (2K vest / static only)";
                case GlbTrial.WardrobeAccessoryRebuildStatic: return "Accessory rebuild (static only)";
                default: throw new ArgumentOutOfRangeException(nameof(trial));
            }
        }

        public static long EstimateRgba32Bytes(int width, int height)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException();
            return checked((long)width * height * 4);
        }

        public static int RequiredReductionPercent(long triangles, int target)
        {
            if (triangles < 0 || target <= 0) throw new ArgumentOutOfRangeException();
            return triangles <= target ? 0 : (int)Math.Ceiling(100d * (triangles - target) / triangles);
        }

        public const string FeetCoverageNode = "Feet_CoverageTrial";
        public const string LeftBootNode = "RW05_Left_BootTrial";
        public const string RightBootNode = "RW05_Right_BootTrial";

        // A missing/hidden boot must never hide the underlying body surface.
        // Body visibility is still controlled independently by the isolated trial.
        public static bool ShowFeetCoverage(bool bodyVisible, bool leftBootVisible,
            bool rightBootVisible, bool maskEnabled) =>
            bodyVisible && !(maskEnabled && leftBootVisible && rightBootVisible);

        public static Entry Find(string id)
        {
            foreach (var e in Entries) if (e.Id == id) return e;
            return null;
        }

        // Source slot names are not persisted catalog keys. Require an explicit
        // author-reviewed item mapping; this API never registers or sells art.
        public static string CatalogSlot(Slot kind)
        {
            switch (kind)
            {
                case Slot.Body: return "body";
                case Slot.Hair: return "hair";
                case Slot.Beard: return "beard";
                case Slot.Moustache: return "moustache";
                case Slot.Outer: return "outer";
                case Slot.Top: return "top";
                case Slot.Bottom: return "bottom";
                case Slot.Headwear: return "hat";
                case Slot.Footwear: return "shoes";
                case Slot.Gloves: return "gloves";
                case Slot.Glasses: return "glasses";
                default: return null;
            }
        }

        public static bool TryCheckCatalogMapping(string sourceId, string catalogId, string gender, out string error)
        {
            return TryCheckCatalogCandidate(sourceId, CharacterCatalog.Item(catalogId), gender, out error);
        }

        public static bool TryCheckCatalogCandidate(string sourceId, CharacterItem item, string gender, out string error)
        {
            error = null;
            var source = Find(sourceId);
            if (source == null || !source.Fits(gender))
            { error = "Unknown or incompatible Scenario source: " + sourceId; return false; }
            if (item == null || string.IsNullOrEmpty(item.id) || !item.Fits(gender) || item.slot != CatalogSlot(source.Kind))
            { error = "Catalog item must match source slot and character gender."; return false; }
            // Male/female-specific art must not be assigned to an item sold as
            // universal unless a matching source is provided for each body.
            if (source.Gender.Length != 0 && item.gender != source.Gender)
            { error = "Gender-specific source requires a gender-specific catalog item."; return false; }
            return true;
        }

        // Long hair may require additional skinning later. Clothing must not be
        // attached as a rigid mesh merely to pass this trial.
        public static bool TryRigidBone(Slot slot, out HumanBodyBones bone)
        {
            bone = HumanBodyBones.Head;
            return slot == Slot.Hair || slot == Slot.Beard || slot == Slot.Moustache ||
                slot == Slot.Headwear || slot == Slot.Glasses;
        }

        public static IEnumerable<Entry> CompatibleRigidEntries(string gender)
        {
            foreach (var e in Entries)
                if (e.Fits(gender) && TryRigidBone(e.Kind, out _))
                    yield return e;
        }

        public static bool ValidHumanoidClip(AnimationClip clip) =>
            clip != null && !clip.legacy && clip.humanMotion && clip.length > .001f;

        // Allow a partial set so a single downloaded motion can be tested first.
        // Never silently accept a generic clip as a retargeted humanoid motion.
        public static bool TryMotionSet(AnimationClip idle, AnimationClip walk, AnimationClip run,
            out AnimationClip[] clips, out string error)
        {
            clips = Array.Empty<AnimationClip>();
            error = null;
            var input = new[] { idle, walk, run };
            var labels = new[] { "Idle", "Walk", "Run" };
            var selected = new List<AnimationClip>();
            for (int i = 0; i < input.Length; i++)
            {
                if (input[i] == null) continue;
                if (!ValidHumanoidClip(input[i]))
                { error = labels[i] + " must be a non-legacy Humanoid clip with positive duration."; return false; }
                if (selected.Contains(input[i]))
                { error = "Assign different clips to different motion slots."; return false; }
                selected.Add(input[i]);
            }
            if (selected.Count == 0)
            { error = "Assign at least one imported Humanoid clip."; return false; }
            clips = selected.ToArray();
            return true;
        }

        // Idle and Walk are the two looping motions used by the local profile demo.
        // Run is deliberately excluded from this explicit partial acceptance batch.
        public static bool TryIdleWalkMotionSet(AnimationClip idle, AnimationClip walk,
            out AnimationClip[] clips, out string error)
        {
            clips = Array.Empty<AnimationClip>();
            if (idle == null || walk == null)
            { error = "Assign both Idle and Walk slots."; return false; }
            return TryMotionSet(idle, walk, null, out clips, out error);
        }

        // Batch review requires all three explicit motion slots, unlike single-clip preview.
        public static bool TryCompleteMotionSet(AnimationClip idle, AnimationClip walk, AnimationClip run,
            out AnimationClip[] clips, out string error)
        {
            clips = Array.Empty<AnimationClip>();
            if (idle == null || walk == null || run == null)
            { error = "Assign all three Idle, Walk and Run slots."; return false; }
            return TryMotionSet(idle, walk, run, out clips, out error);
        }

        // Only align major limb directions; preserve authored bone lengths and use
        // shortest-arc rotations to avoid arbitrary axial twist. This is a trial
        // reference, not a substitute for a manually approved Avatar/T-pose.
        public static bool TryCalibrateReferencePose(IReadOnlyDictionary<string, Transform> bones,
            Vector3 up, out string error)
        {
            error = null;
            var required = new[] { "LeftUpperArm", "LeftLowerArm", "LeftHand",
                "RightUpperArm", "RightLowerArm", "RightHand",
                "LeftUpperLeg", "LeftLowerLeg", "LeftFoot",
                "RightUpperLeg", "RightLowerLeg", "RightFoot" };
            if (bones == null || up.sqrMagnitude < .0001f ||
                required.Any(name => !bones.TryGetValue(name, out var t) || t == null))
            { error = "Cannot calibrate reference: missing limb bones or up axis."; return false; }
            up.Normalize();
            Vector3 left = Vector3.ProjectOnPlane(
                bones["LeftUpperArm"].position - bones["RightUpperArm"].position, up);
            if (left.sqrMagnitude < .0001f)
            { error = "Cannot calibrate reference: shoulder axis is degenerate."; return false; }
            left.Normalize();
            // Preflight every chain before touching transforms.
            foreach (var side in new[] { "Left", "Right" })
                foreach (var pair in new[] { new[] {"UpperArm", "LowerArm"}, new[] {"LowerArm", "Hand"},
                    new[] {"UpperLeg", "LowerLeg"}, new[] {"LowerLeg", "Foot"} })
                {
                    var a = bones[side + pair[0]];
                    var b = bones[side + pair[1]];
                    if (!b.IsChildOf(a) || (b.position - a.position).sqrMagnitude < .00000001f)
                    { error = "Cannot calibrate reference: invalid chain " + a.name; return false; }
                }
            foreach (var side in new[] { "Left", "Right" })
            {
                Vector3 outward = side == "Left" ? left : -left;
                Align(bones[side + "UpperArm"], bones[side + "LowerArm"], outward);
                Align(bones[side + "LowerArm"], bones[side + "Hand"], outward);
                // Preserve the nearer palm normal (up/down) while making the
                // wrist axis straight and palm plane approximately horizontal.
                if (bones.TryGetValue(side + "MiddleProximal", out var middle) && middle != null &&
                    bones.TryGetValue(side + "IndexProximal", out var index) && index != null &&
                    bones.TryGetValue(side + "LittleProximal", out var little) && little != null)
                {
                    var hand = bones[side + "Hand"];
                    if (middle.IsChildOf(hand) && index.IsChildOf(hand) && little.IsChildOf(hand) &&
                        (middle.position - hand.position).sqrMagnitude > .00000001f)
                    {
                        Align(hand, middle, outward);
                        Vector3 normal = Vector3.Cross(outward, index.position - little.position);
                        if (normal.sqrMagnitude > .00000001f && Mathf.Abs(Vector3.Dot(normal.normalized, up)) > .1f)
                        {
                            Vector3 target = Vector3.Dot(normal, up) > 0f ? up : -up;
                            hand.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(normal, target, outward), outward) * hand.rotation;
                        }
                    }
                }
                Align(bones[side + "UpperLeg"], bones[side + "LowerLeg"], -up);
                Align(bones[side + "LowerLeg"], bones[side + "Foot"], -up);
            }
            return true;
        }
    
        static void Align(Transform bone, Transform child, Vector3 target)
        {
            bone.rotation = Quaternion.FromToRotation(child.position - bone.position, target) * bone.rotation;
        }

        // Diagnostic thresholds, not garment acceptance criteria. Very short
        // rest edges are ignored to avoid dividing by near-zero lengths.
        public const float MinimumDiagnosticEdge = .00001f;
        public static bool IsFiniteDiagnostic(Vector3 v) =>
            !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
            !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
            !float.IsNaN(v.z) && !float.IsInfinity(v.z);

        public static bool TryDiagnosticRatio(float rest, float sampled, out float ratio)
        {
            ratio = 0f;
            if (float.IsNaN(rest) || float.IsInfinity(rest) || rest < MinimumDiagnosticEdge ||
                float.IsNaN(sampled) || float.IsInfinity(sampled) || sampled < 0f) return false;
            ratio = sampled / rest;
            return !float.IsNaN(ratio) && !float.IsInfinity(ratio);
        }

        public static bool IsDiagnosticStretch(float ratio) => ratio > 2f || ratio < .5f;

        public static float DiagnosticSamplePhase(int index, int count)
        {
            if (count < 2) throw new ArgumentOutOfRangeException(nameof(count));
            if (index < 0 || index >= count) throw new ArgumentOutOfRangeException(nameof(index));
            return (float)index / (count - 1);
        }

        public static float AdvancePreviewPhase(float current, float delta, bool repeat, out bool finished)
        {
            float next = Mathf.Clamp01(current) + Mathf.Max(0f, delta);
            finished = !repeat && next >= 1f;
            return repeat ? Mathf.Repeat(next, 1f) : Mathf.Clamp01(next);
        }

        public static bool TryGetHead(Animator animator, out Transform head)
        {
            head = null;
            if (animator == null || animator.avatar == null || !animator.avatar.isValid ||
                !animator.avatar.isHuman) return false;
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            return head != null;
        }
    }
}
