using System.Linq;
using System.Collections.Generic;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CityHighways.Tests
{
    public sealed class ProfileScenarioIntakeTests
    {
        [TestCase(0, "front", 180f)]
        [TestCase(1, "right", 270f)]
        [TestCase(2, "back", 0f)]
        [TestCase(3, "left", 90f)]
        public void VisualReviewUsesStableCameraDirectionsAndNames(int index, string name, float yaw)
        {
            var view = ProfileScenarioIntake.VisualReviewViews[index];
            Assert.AreEqual(name, view.Name);
            Assert.AreEqual(yaw, view.Yaw);
            Assert.AreEqual("full-" + name + ".png", view.PngName(false));
            Assert.AreEqual("head-" + name + ".png", view.PngName(true));
        }

        [Test]
        public void VisualReviewPlanHasEightUniqueArchiveEntries()
        {
            var views = ProfileScenarioIntake.VisualReviewViews;
            Assert.AreEqual(4, views.Count);
            var names = views.SelectMany(v => new[] { v.PngName(false), v.PngName(true) }).ToArray();
            Assert.AreEqual(8, names.Length);
            Assert.AreEqual(8, names.Distinct(System.StringComparer.Ordinal).Count());
        }

        [TestCase("RW07_Lens", true)]
        [TestCase("RW07_Frame", false)]
        [TestCase("rw07_lens", false)]
        [TestCase("RW07_LensOther", false)]
        [TestCase(null, false)]
        public void ReviewLensMaterialNameIsExact(string name, bool expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.IsReviewLensMaterialName(name));
        }

        [Test]
        public void ReviewLensUsesTransparentBlendWithoutDepthWrites()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            Assert.IsNotNull(shader);
            var material = new Material(shader);
            try
            {
                Assert.IsTrue(ProfileScenarioIntake.TryConfigureReviewLens(material));
                Assert.AreEqual(.2f, material.GetColor("_BaseColor").a, .0001f);
                Assert.AreEqual(1f, material.GetFloat("_Surface"));
                Assert.AreEqual(0f, material.GetFloat("_ZWrite"));
                Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.SrcAlpha, material.GetFloat("_SrcBlend"));
                Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha, material.GetFloat("_DstBlend"));
                Assert.AreEqual((int)UnityEngine.Rendering.RenderQueue.Transparent, material.renderQueue);
                Assert.AreEqual("Transparent", material.GetTag("RenderType", false));
                Assert.IsFalse(material.GetShaderPassEnabled("DepthOnly"));
            }
            finally { Object.DestroyImmediate(material); }
        }

        [Test]
        public void ReviewLensRejectsNull()
        {
            Assert.IsFalse(ProfileScenarioIntake.TryConfigureReviewLens(null));
        }

        [TestCase("FH02", 497)]
        [TestCase("FH04", 977)]
        public void HairMotionReviewMatchesAuditedOutfits(string hair, int expected)
        {
            Assert.IsTrue(ProfileScenarioIntake.TryHairMotionReviewWear(true, hair, out var wear));
            Assert.AreEqual(expected, (int)wear);
            Assert.AreEqual(wear, ProfileScenarioIntake.VisibleTrialWear(wear, true));
        }

        [TestCase(false, "FH02")]
        [TestCase(true, "FH01")]
        [TestCase(true, null)]
        public void HairMotionReviewRejectsOtherBodiesOrStyles(bool female, string hair)
        {
            Assert.IsFalse(ProfileScenarioIntake.TryHairMotionReviewWear(female, hair, out var wear));
            Assert.AreEqual(ProfileScenarioIntake.TrialWear.None, wear);
        }

        [Test]
        public void OnlyRebuiltVestAndAccessoryTrialsAreStaticOnly()
        {
            foreach (ProfileScenarioIntake.GlbTrial trial in System.Enum.GetValues(typeof(ProfileScenarioIntake.GlbTrial)))
                Assert.AreEqual(trial == ProfileScenarioIntake.GlbTrial.WardrobeVestRebuildStatic || trial == ProfileScenarioIntake.GlbTrial.WardrobeAccessoryRebuildStatic,
                    ProfileScenarioIntake.IsStaticOnlyTrial(trial), trial.ToString());
        }

        [Test]
        public void ManifestContainsTwoBodiesAndAllTwentyThreeModules()
        {
            var entries = ProfileScenarioIntake.Entries;
            Assert.AreEqual(25, entries.Count);
            Assert.AreEqual(25, entries.Select(e => e.Id).Distinct().Count());
            Assert.AreEqual(25, entries.Select(e => e.ScenarioId).Distinct().Count());
            Assert.AreEqual(2, entries.Count(e => e.Kind == ProfileScenarioIntake.Slot.Body));
            Assert.AreEqual(10, entries.Count(e => e.Kind == ProfileScenarioIntake.Slot.Hair));
            Assert.AreEqual(4, entries.Count(e => e.Kind == ProfileScenarioIntake.Slot.Beard));
            Assert.AreEqual(2, entries.Count(e => e.Kind == ProfileScenarioIntake.Slot.Moustache));
            Assert.AreEqual(7, entries.Count(e => e.Id.StartsWith("RW")));
            foreach (var e in entries)
            {
                Assert.IsTrue(e.LocalPath.StartsWith("Assets/CityHighwaysLicensedArt/ScenarioV2/Source/"));
                Assert.IsFalse(e.LocalPath.Contains(".."));
                Assert.IsTrue(e.ScenarioId.StartsWith("asset_"));
                Assert.AreEqual(e.Kind == ProfileScenarioIntake.Slot.Body ? "fbx" : "glb", e.Extension);
                Assert.AreSame(e, ProfileScenarioIntake.Find(e.Id));
            }
        }

        [Test]
        public void CompatibilityDoesNotExposeBeardsOrMaleHairToFemaleTrial()
        {
            Assert.IsTrue(ProfileScenarioIntake.Find("MH01").Fits(CharacterCatalog.Male));
            Assert.IsFalse(ProfileScenarioIntake.Find("MH01").Fits(CharacterCatalog.Female));
            Assert.IsTrue(ProfileScenarioIntake.Find("FH01").Fits(CharacterCatalog.Female));
            Assert.IsFalse(ProfileScenarioIntake.Find("B01-v2").Fits(CharacterCatalog.Female));
            Assert.IsTrue(ProfileScenarioIntake.Find("RW04").Fits(CharacterCatalog.Male));
            Assert.IsTrue(ProfileScenarioIntake.Find("RW04").Fits(CharacterCatalog.Female));
            Assert.IsFalse(ProfileScenarioIntake.Find("RW04").Fits("unknown"));
            Assert.IsNull(ProfileScenarioIntake.Find("../unexpected"));
        }

        [Test]
        public void EveryScenarioSourceHasKnownCatalogSlot()
        {
            foreach (var source in ProfileScenarioIntake.Entries)
                Assert.IsTrue(CharacterCatalog.IsKnownSlot(ProfileScenarioIntake.CatalogSlot(source.Kind)), source.Id);
            Assert.IsNull(ProfileScenarioIntake.CatalogSlot((ProfileScenarioIntake.Slot)999));
        }

        [TestCase("B01-v2", "beard", "m", "m", true)]
        [TestCase("B01-v2", "moustache", "m", "m", false)]
        [TestCase("B01-v2", "beard", "", "m", false)]
        [TestCase("B01-v2", "beard", "f", "f", false)]
        [TestCase("ST01", "moustache", "m", "m", true)]
        [TestCase("RW01", "outer", "", "m", true)]
        [TestCase("RW01", "top", "", "m", false)]
        [TestCase("RW04", "hat", "", "f", true)]
        [TestCase("RW05", "shoes", "", "f", true)]
        [TestCase("RW06", "gloves", "", "f", true)]
        [TestCase("RW07", "glasses", "", "unknown", false)]
        [TestCase("missing", "beard", "m", "m", false)]
        public void CandidateMappingRequiresExplicitSlotAndGender(string source, string slot,
            string itemGender, string characterGender, bool expected)
        {
            var item = new CharacterItem { id = "test_candidate", slot = slot, gender = itemGender };
            Assert.AreEqual(expected, ProfileScenarioIntake.TryCheckCatalogCandidate(source, item, characterGender, out var error));
            if (!expected) Assert.IsNotEmpty(error);
        }

        [Test]
        public void MappingDoesNotRegisterUnapprovedSourceAsCatalogItem()
        {
            Assert.IsFalse(ProfileScenarioIntake.TryCheckCatalogMapping("B01-v2", "B01-v2", "m", out var error));
            Assert.IsNotEmpty(error);
            Assert.IsNull(CharacterCatalog.Item("B01-v2"));
            Assert.IsFalse(ProfileScenarioIntake.TryCheckCatalogCandidate("MH01", null, "m", out _));
        }

        [Test]
        public void OnlyHeadAccessoriesCanUseRigidHeadSocket()
        {
            foreach (ProfileScenarioIntake.Slot slot in System.Enum.GetValues(typeof(ProfileScenarioIntake.Slot)))
            {
                bool expected = slot == ProfileScenarioIntake.Slot.Hair ||
                    slot == ProfileScenarioIntake.Slot.Beard ||
                    slot == ProfileScenarioIntake.Slot.Moustache ||
                    slot == ProfileScenarioIntake.Slot.Headwear ||
                    slot == ProfileScenarioIntake.Slot.Glasses;
                Assert.AreEqual(expected, ProfileScenarioIntake.TryRigidBone(slot, out var bone));
                if (expected) Assert.AreEqual(HumanBodyBones.Head, bone);
            }
        }

        [TestCase("m", 13)]
        [TestCase("f", 7)]
        [TestCase("unknown", 0)]
        public void BatchFittingSelectsOnlyCompatibleHeadItems(string gender, int count)
        {
            var entries = ProfileScenarioIntake.CompatibleRigidEntries(gender).ToArray();
            Assert.AreEqual(count, entries.Length);
            Assert.AreEqual(count, entries.Select(e => e.Id).Distinct().Count());
            Assert.IsTrue(entries.All(e => e.Fits(gender) &&
                ProfileScenarioIntake.TryRigidBone(e.Kind, out _)));
            Assert.IsFalse(entries.Any(e => e.Id == "RW01" || e.Id == "RW05" || e.Id == "RW06"));
        }

        [TestCase(false, ProfileScenarioIntake.GlbTrial.Base, "Source/M03-3.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Base, "Source/F01-B3-v2.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.Hair, "FittedTrials/M03-3_HairFit.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Hair, "FittedTrials/F01-B3-v2_HairFit.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.Hardhat, "FittedTrials/M03-3_HardhatFit.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Hardhat, "FittedTrials/F01-B3-v2_HardhatFit.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.Trousers, "FittedTrials/M03-3_TrousersTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Trousers, "FittedTrials/F01-B3-v2_TrousersTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.Workwear, "FittedTrials/M03-3_WorkwearTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Workwear, "FittedTrials/F01-B3-v2_WorkwearTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.Boots, "FittedTrials/M03-3_BootsTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Boots, "FittedTrials/F01-B3-v2_BootsTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.Gloves, "FittedTrials/M03-3_GlovesTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Gloves, "FittedTrials/F01-B3-v2_GlovesTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.Vest, "FittedTrials/M03-3_VestTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Vest, "FittedTrials/F01-B3-v2_VestTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.Glasses, "FittedTrials/M03-3_GlassesTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Glasses, "FittedTrials/F01-B3-v2_GlassesTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.Wardrobe, "FittedTrials/M03-3_WardrobeTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.Wardrobe, "FittedTrials/F01-B3-v2_WardrobeTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeLite, "FittedTrials/M03-3_WardrobeLiteTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeLite, "FittedTrials/F01-B3-v2_WardrobeLiteTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeLOD1, "FittedTrials/M03-3_WardrobeLOD1Trial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeLOD1, "FittedTrials/F01-B3-v2_WardrobeLOD1Trial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeLOD2, "FittedTrials/M03-3_WardrobeLOD2Trial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeLOD2, "FittedTrials/F01-B3-v2_WardrobeLOD2Trial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeFitReview, "FittedTrials/M03-3_WardrobeFitReviewTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeFitReview, "FittedTrials/F01-B3-v2_WardrobeFitReviewTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeLiteFitReview, "FittedTrials/M03-3_WardrobeLiteFitReviewTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeLiteFitReview, "FittedTrials/F01-B3-v2_WardrobeLiteFitReviewTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobePpeReview, "FittedTrials/M03-3_WardrobePpeReviewTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobePpeReview, "FittedTrials/F01-B3-v2_WardrobePpeReviewTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeVestReview, "FittedTrials/M03-3_WardrobeVestReviewTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeVestReview, "FittedTrials/F01-B3-v2_WardrobeVestReviewTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants, "FittedTrials/M03-3_WardrobeHeadVariantsTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants, "FittedTrials/F01-B3-v2_WardrobeHeadVariantsTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeGloveFitReview, "FittedTrials/M03-3_WardrobeGloveFitReviewTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeGloveFitReview, "FittedTrials/F01-B3-v2_WardrobeGloveFitReviewTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeVestRefinement, "FittedTrials/M03-3_WardrobeVestRefinementTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeVestRefinement, "FittedTrials/F01-B3-v2_WardrobeVestRefinementTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeHeadFitReview, "FittedTrials/M03-3_WardrobeHeadFitReviewTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeHeadFitReview, "FittedTrials/F01-B3-v2_WardrobeHeadFitReviewTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeHairFitReview, "FittedTrials/M03-3_WardrobeHairFitReviewTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeHairFitReview, "FittedTrials/F01-B3-v2_WardrobeHairFitReviewTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeHeadDetailReview, "FittedTrials/M03-3_WardrobeHeadDetailReviewTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeHeadDetailReview, "FittedTrials/F01-B3-v2_WardrobeHeadDetailReviewTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeSkinIndexReview, "FittedTrials/M03-3_WardrobeSkinIndexReviewTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeSkinIndexReview, "FittedTrials/F01-B3-v2_WardrobeSkinIndexReviewTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeHairMotionCandidate, "FittedTrials/M03-3_WardrobeHairMotionCandidateTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeHairMotionCandidate, "FittedTrials/F01-B3-v2_WardrobeHairMotionCandidateTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeWorkwearMotionCandidate, "FittedTrials/M03-3_WardrobeWorkwearMotionCandidateTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeWorkwearMotionCandidate, "FittedTrials/F01-B3-v2_WardrobeWorkwearMotionCandidateTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeVestRebuildStatic, "FittedTrials/M03-3_WardrobeVestRebuildStaticTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeVestRebuildStatic, "FittedTrials/F01-B3-v2_WardrobeVestRebuildStaticTrial.glb")]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeAccessoryRebuildStatic, "FittedTrials/M03-3_WardrobeAccessoryRebuildStaticTrial.glb")]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeAccessoryRebuildStatic, "FittedTrials/F01-B3-v2_WardrobeAccessoryRebuildStaticTrial.glb")]
        public void GlbTrialPathsMatchLocalArchive(bool female, ProfileScenarioIntake.GlbTrial trial, string suffix)
        {
            Assert.AreEqual(ProfileScenarioIntake.Root + suffix, ProfileScenarioIntake.GlbTrialPath(female, trial));
        }

        [TestCase("RW02_SkinnedTrial", "Jacket / RW02")]
        [TestCase("RW03_SkinnedTrial", "Trousers / RW03")]
        [TestCase("Head", null)]
        [TestCase("RW03_SkinnedTrial_bone", null)]
        [TestCase(null, null)]
        [TestCase("RW05_Left_BootTrial", "Boots / RW05")]
        [TestCase("RW05_Right_BootTrial", "Boots / RW05")]
        [TestCase("RW06_Left_GloveTrial", "Gloves / RW06")]
        [TestCase("RW06_Right_GloveTrial", "Gloves / RW06")]
        [TestCase("Feet_CoverageTrial", null)]
        [TestCase("RW01_VestExtractTrial", "Vest / RW01")]
        [TestCase("RW07_FitTrial", "Glasses / RW07")]
        [TestCase("RW07_FitTrial_bone", null)]
        public void WorkwearGroupingUsesExactNodeNames(string name, string expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.WorkwearGroup(name));
        }

        [TestCase(true, true, true, true, false)]
        [TestCase(true, true, false, true, true)]
        [TestCase(true, false, true, true, true)]
        [TestCase(true, false, false, true, true)]
        [TestCase(true, true, true, false, true)]
        [TestCase(false, true, true, true, false)]
        [TestCase(false, false, false, false, false)]
        public void FeetCoverageFollowsBothBootsAndBodyVisibility(bool body, bool left, bool right,
            bool mask, bool expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.ShowFeetCoverage(body, left, right, mask));
        }

        [Test]
        public void ExternalMotionSetRejectsEmptyAssignment()
        {
            Assert.IsFalse(ProfileScenarioIntake.TryMotionSet(null, null, null, out var clips, out var error));
            Assert.IsEmpty(clips);
            StringAssert.Contains("at least one", error);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void IdleWalkReviewRejectsMissingSlot(int missing)
        {
            var clip = new AnimationClip();
            try
            {
                var idle = missing == 0 || missing == 2 ? null : clip;
                var walk = missing == 1 || missing == 2 ? null : clip;
                Assert.IsFalse(ProfileScenarioIntake.TryIdleWalkMotionSet(idle, walk, out var clips, out var error));
                Assert.IsEmpty(clips);
                StringAssert.Contains("both Idle and Walk", error);
            }
            finally { Object.DestroyImmediate(clip); }
        }

        [Test]
        public void IdleWalkReviewRejectsGenericClips()
        {
            var clip = new AnimationClip();
            try
            {
                Assert.IsFalse(ProfileScenarioIntake.TryIdleWalkMotionSet(clip, clip, out var clips, out var error));
                Assert.IsEmpty(clips);
                StringAssert.Contains("Idle", error);
            }
            finally { Object.DestroyImmediate(clip); }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void CompleteMotionSetRejectsMissingSlot(int missing)
        {
            var clip = new AnimationClip();
            try
            {
                var assigned = new[] { clip, clip, clip };
                assigned[missing] = null;
                Assert.IsFalse(ProfileScenarioIntake.TryCompleteMotionSet(assigned[0], assigned[1],
                    assigned[2], out var clips, out var error));
                Assert.IsEmpty(clips);
                StringAssert.Contains("all three", error);
            }
            finally { Object.DestroyImmediate(clip); }
        }

        [Test]
        public void CompleteMotionSetRejectsGenericClips()
        {
            var clip = new AnimationClip();
            try
            {
                Assert.IsFalse(ProfileScenarioIntake.TryCompleteMotionSet(clip, clip, clip,
                    out var clips, out var error));
                Assert.IsEmpty(clips);
                StringAssert.Contains("Idle", error);
            }
            finally { Object.DestroyImmediate(clip); }
        }

        [TestCase(0, "Idle")]
        [TestCase(1, "Walk")]
        [TestCase(2, "Run")]
        public void ExternalMotionSetRejectsInvalidClipInEverySlot(int slot, string label)
        {
            var clip = new AnimationClip();
            try
            {
                var assigned = new AnimationClip[3];
                assigned[slot] = clip;
                Assert.IsFalse(ProfileScenarioIntake.TryMotionSet(assigned[0], assigned[1], assigned[2],
                    out var clips, out var error));
                Assert.IsEmpty(clips);
                StringAssert.Contains(label, error);
            }
            finally { Object.DestroyImmediate(clip); }
        }

        [TestCase(true, .9f, .3f, .2f, false)]
        [TestCase(false, .9f, .3f, 1f, true)]
        [TestCase(false, .2f, .3f, .5f, false)]
        [TestCase(false, .8f, -.3f, .8f, false)]
        public void PreviewPhaseHandlesLoopAndOneShot(bool repeat, float start, float delta, float expected, bool finished)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.AdvancePreviewPhase(start, delta, repeat, out var end), .00001f);
            Assert.AreEqual(finished, end);
        }

        [Test]
        public void ReferenceCalibrationAlignsArmsAndLegsWithoutChangingLocalOffsets()
        {
            var root = new GameObject("Synthetic A pose");
            var bones = new Dictionary<string, Transform>();
            Transform Add(string name, Transform parent, Vector3 position)
            {
                var t = new GameObject(name).transform;
                t.SetParent(parent, false);
                t.localPosition = position;
                bones.Add(name, t);
                return t;
            }
            try
            {
                foreach (var side in new[] {"Left", "Right"})
                {
                    float sign = side == "Left" ? -1f : 1f;
                    var arm = Add(side + "UpperArm", root.transform, new Vector3(sign * .2f, 1.4f, 0));
                    var elbow = Add(side + "LowerArm", arm, new Vector3(sign * .2f, -.25f, 0));
                    Add(side + "Hand", elbow, new Vector3(sign * .16f, -.2f, .03f));
                    var thigh = Add(side + "UpperLeg", root.transform, new Vector3(sign * .1f, .9f, 0));
                    var knee = Add(side + "LowerLeg", thigh, new Vector3(sign * .03f, -.4f, 0));
                    Add(side + "Foot", knee, new Vector3(sign * .02f, -.4f, 0));
                }
                var positions = bones.ToDictionary(x => x.Key, x => x.Value.localPosition);
                Assert.IsTrue(ProfileScenarioIntake.TryCalibrateReferencePose(bones, Vector3.up, out var error), error);
                foreach (var side in new[] {"Left", "Right"})
                {
                    Vector3 target = side == "Left" ? Vector3.left : Vector3.right;
                    Assert.Less(Vector3.Angle(bones[side + "LowerArm"].position - bones[side + "UpperArm"].position, target), .1f);
                    Assert.Less(Vector3.Angle(bones[side + "Hand"].position - bones[side + "LowerArm"].position, target), .1f);
                    Assert.Less(Vector3.Angle(bones[side + "Foot"].position - bones[side + "LowerLeg"].position, Vector3.down), .1f);
                }
                foreach (var bone in bones) Assert.AreEqual(positions[bone.Key], bone.Value.localPosition);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ReferenceCalibrationRejectsIncompleteSkeleton()
        {
            var bones = new Dictionary<string, Transform>();
            Assert.IsFalse(ProfileScenarioIntake.TryCalibrateReferencePose(bones, Vector3.up, out var error));
            StringAssert.Contains("missing limb bones", error);
        }

        [TestCase(0, 17, 0f)]
        [TestCase(8, 17, .5f)]
        [TestCase(16, 17, 1f)]
        public void DiagnosticSamplesIncludeEndpoints(int index, int count, float expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.DiagnosticSamplePhase(index, count), .00001f);
        }

        [Test]
        public void DiagnosticSamplesRejectInvalidRange()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ProfileScenarioIntake.DiagnosticSamplePhase(0, 1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ProfileScenarioIntake.DiagnosticSamplePhase(17, 17));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ProfileScenarioIntake.DiagnosticSamplePhase(-1, 17));
        }

        [TestCase(1f, 1f, 1f, false)]
        [TestCase(1f, .5f, .5f, false)]
        [TestCase(1f, 2f, 2f, false)]
        [TestCase(1f, .49f, .49f, true)]
        [TestCase(1f, 2.01f, 2.01f, true)]
        [TestCase(1f, 0f, 0f, true)]
        public void DiagnosticRatioFlagsStretchAndCompression(float rest, float sample, float expected, bool flagged)
        {
            Assert.IsTrue(ProfileScenarioIntake.TryDiagnosticRatio(rest, sample, out var ratio));
            Assert.AreEqual(expected, ratio, .00001f);
            Assert.AreEqual(flagged, ProfileScenarioIntake.IsDiagnosticStretch(ratio));
        }

        [TestCase(0f, 1f)]
        [TestCase(.000001f, 1f)]
        [TestCase(1f, -1f)]
        [TestCase(float.NaN, 1f)]
        [TestCase(1f, float.PositiveInfinity)]
        [TestCase(1f, float.NaN)]
        public void DiagnosticRatioRejectsUnusableLengths(float rest, float sample)
        {
            Assert.IsFalse(ProfileScenarioIntake.TryDiagnosticRatio(rest, sample, out _));
        }

        [Test]
        public void DiagnosticVertexChecksEveryCoordinate()
        {
            Assert.IsTrue(ProfileScenarioIntake.IsFiniteDiagnostic(Vector3.zero));
            Assert.IsFalse(ProfileScenarioIntake.IsFiniteDiagnostic(new Vector3(float.NaN, 0f, 0f)));
            Assert.IsFalse(ProfileScenarioIntake.IsFiniteDiagnostic(new Vector3(0f, float.PositiveInfinity, 0f)));
            Assert.IsFalse(ProfileScenarioIntake.IsFiniteDiagnostic(new Vector3(0f, 0f, float.NegativeInfinity)));
        }

        static ProfileSurfaceCrossingAudit.Triangle CrossingBase() =>
            new ProfileSurfaceCrossingAudit.Triangle(new Vector3(-1,-1,0), new Vector3(1,-1,0), new Vector3(0,1,0));

        static ProfileSurfaceCrossingAudit.Triangle CrossingProbe(float x, float y) =>
            new ProfileSurfaceCrossingAudit.Triangle(new Vector3(x,y,-1), new Vector3(x,y,1), new Vector3(x,y+.4f,1));

        [Test]
        public void CrossingDetectsBothTriangleOrdersAndReversedWinding()
        {
            var a = CrossingBase();
            var b = CrossingProbe(0f, -.3f);
            Assert.IsTrue(ProfileSurfaceCrossingAudit.Crosses(a,b));
            Assert.IsTrue(ProfileSurfaceCrossingAudit.Crosses(b,a));
            Assert.IsTrue(ProfileSurfaceCrossingAudit.Crosses(a,
                new ProfileSurfaceCrossingAudit.Triangle(b.C,b.B,b.A)));
        }

        [Test]
        public void DirectionalCountsMeasureEachSurfaceWithoutCountingPairs()
        {
            var a = new ProfileSurfaceCrossingAudit.Surface(new[] { CrossingBase() });
            var b = new ProfileSurfaceCrossingAudit.Surface(new[] {
                CrossingProbe(0f,-.3f), CrossingProbe(.1f,-.3f), CrossingProbe(2f,-.3f),
                new ProfileSurfaceCrossingAudit.Triangle(Vector3.zero,Vector3.zero,Vector3.zero)
            });
            Assert.AreEqual(1, a.CountCrossingTriangles(b));
            Assert.AreEqual(2, b.CountCrossingTriangles(a));
            Assert.AreEqual(1, b.InvalidCount);
            var empty = new ProfileSurfaceCrossingAudit.Surface(new ProfileSurfaceCrossingAudit.Triangle[0]);
            Assert.AreEqual(0, empty.CountCrossingTriangles(a));
            Assert.AreEqual(0, a.CountCrossingTriangles(empty));
        }

        [Test]
        public void FingerAuditCoversBothSegmentsOfAllTenFingers()
        {
            var pairs = ProfileScenarioIntake.FingerDiagnosticPairs();
            Assert.AreEqual(20, pairs.Length);
            Assert.AreEqual(20, pairs.Distinct().Count());
            foreach (string side in new[] { "Left", "Right" })
                foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
                {
                    var prefix = side + finger;
                    Assert.IsTrue(pairs.Any(p => p.Item1.ToString() == prefix + "Proximal" &&
                        p.Item2.ToString() == prefix + "Intermediate"));
                    Assert.IsTrue(pairs.Any(p => p.Item1.ToString() == prefix + "Intermediate" &&
                        p.Item2.ToString() == prefix + "Distal"));
                }
        }

        [TestCase("Jacket / RW02", "Trousers / RW03", true)]
        [TestCase("Jacket / RW02", "Gloves / RW06", true)]
        [TestCase("Vest / RW01", "Trousers / RW03", true)]
        [TestCase("Vest / RW01", "Gloves / RW06", true)]
        [TestCase("Trousers / RW03", "Boots / RW05", true)]
        [TestCase("Gloves / RW06", "Gloves / RW06", false)]
        [TestCase("Vest / RW01", "Jacket / RW02", false)]
        [TestCase("Hair", "Hardhat / RW04", false)]
        [TestCase("Boots / RW05", "Gloves / RW06", false)]
        [TestCase(null, "Vest / RW01", false)]
        public void WorkwearInterfacePolicyIsSymmetricAndLimitedToRelevantPairs(string a, string b, bool expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.IsWorkwearInterface(a, b));
            Assert.AreEqual(expected, ProfileScenarioIntake.IsWorkwearInterface(b, a));
        }

        [TestCase("Hair", true)]
        [TestCase("Beard", true)]
        [TestCase("Moustache", true)]
        [TestCase("Hardhat / RW04", true)]
        [TestCase("Glasses / RW07", true)]
        [TestCase("Jacket / RW02", false)]
        [TestCase("Body / other", false)]
        [TestCase(null, false)]
        public void HeadReviewRecognizesOnlyKnownHeadGroups(string group, bool expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.IsHeadReviewGroup(group));
        }

        [TestCase("Hair", "Glasses / RW07", true)]
        [TestCase("Hardhat / RW04", "Glasses / RW07", true)]
        [TestCase("Beard", "Moustache", true)]
        [TestCase("Hair", "Beard", true)]
        [TestCase("Hair", "Hardhat / RW04", false)]
        [TestCase("Glasses / RW07", "Glasses / RW07", false)]
        [TestCase("Hardhat / RW04", "Jacket / RW02", false)]
        [TestCase(null, "Hair", false)]
        public void HeadReviewInterfaceIsSymmetricAndExcludesCoveredHairAndSameGroup(string a, string b, bool expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.IsHeadReviewInterface(a, b));
            Assert.AreEqual(expected, ProfileScenarioIntake.IsHeadReviewInterface(b, a));
        }

        [TestCase("Hair", "Jacket / RW02", true)]
        [TestCase("Hair", "Vest / RW01", true)]
        [TestCase("Beard", "Jacket / RW02", true)]
        [TestCase("Beard", "Vest / RW01", true)]
        [TestCase("Hair", "Gloves / RW06", false)]
        [TestCase("Hair", "Hair", false)]
        [TestCase("Hardhat / RW04", "Vest / RW01", false)]
        [TestCase("Moustache", "Jacket / RW02", false)]
        [TestCase(null, "Hair", false)]
        public void HeadClothingInterfacesAreSymmetricAndLimitedToCollarPairs(string a, string b, bool expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.IsHeadClothingInterface(a, b));
            Assert.AreEqual(expected, ProfileScenarioIntake.IsHeadClothingInterface(b, a));
        }

        [Test]
        public void ExpandedHeadBankClassificationIsExact()
        {
            foreach (ProfileScenarioIntake.GlbTrial trial in System.Enum.GetValues(typeof(ProfileScenarioIntake.GlbTrial)))
                Assert.AreEqual(trial == ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants ||
                    trial == ProfileScenarioIntake.GlbTrial.WardrobeGloveFitReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeVestRefinement || trial == ProfileScenarioIntake.GlbTrial.WardrobeHeadFitReview ||
                    trial == ProfileScenarioIntake.GlbTrial.WardrobeHairFitReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeHeadDetailReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeSkinIndexReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeHairMotionCandidate || trial == ProfileScenarioIntake.GlbTrial.WardrobeWorkwearMotionCandidate || trial == ProfileScenarioIntake.GlbTrial.WardrobeVestRebuildStatic || trial == ProfileScenarioIntake.GlbTrial.WardrobeAccessoryRebuildStatic,
                    ProfileScenarioIntake.HasExpandedHeadVariants(trial), trial.ToString());
        }

        [Test]
        public void CrossingCentroidBoundsCountEachAffectedTriangleOnceAndTransformFrame()
        {
            var a = CrossingBase();
            var hit = CrossingProbe(0f, -.3f);
            var far = CrossingProbe(10f, -.3f);
            var source = new ProfileSurfaceCrossingAudit.Surface(new[] { a });
            var target = new ProfileSurfaceCrossingAudit.Surface(new[] { hit, hit, far });
            var offset = new Vector3(3f, -2f, 4f);
            var frame = Matrix4x4.Translate(offset);
            Assert.AreEqual(1, source.CountCrossingTriangles(target, frame, out var bounds));
            Assert.AreEqual(source.CountCrossingTriangles(target), 1);
            Assert.That(Vector3.Distance(bounds.center, (a.A + a.B + a.C) / 3f + offset), Is.LessThan(.00001f));
            Assert.AreEqual(Vector3.zero, bounds.size);
            Assert.AreEqual(2, target.CountCrossingTriangles(source, frame, out var reverse));
            Assert.That(Vector3.Distance(reverse.center, (hit.A + hit.B + hit.C) / 3f + offset), Is.LessThan(.00001f));
        }

        [Test]
        public void CrossingCentroidBoundsExcludeNoncrossingAndInvalidTriangles()
        {
            var a = CrossingBase();
            var source = new ProfileSurfaceCrossingAudit.Surface(new[] { a });
            var target = new ProfileSurfaceCrossingAudit.Surface(new[] { CrossingProbe(10f, -.3f),
                new ProfileSurfaceCrossingAudit.Triangle(Vector3.zero, Vector3.zero, Vector3.zero) });
            Assert.AreEqual(0, source.CountCrossingTriangles(target, Matrix4x4.identity, out var bounds));
            Assert.AreEqual(Vector3.zero, bounds.size);
            Assert.AreEqual(1, target.InvalidCount);
        }

        [Test]
        public void CrossingRejectsOverlappingBoundsWithoutSurfaceIntersection()
        {
            var a = CrossingBase();
            var b = CrossingProbe(.9f,.8f);
            Assert.IsTrue(a.Bounds.Intersects(b.Bounds));
            Assert.IsFalse(ProfileSurfaceCrossingAudit.Crosses(a,b));
        }

        [Test]
        public void CrossingIgnoresCoplanarAndTouchOnlyContacts()
        {
            var a = CrossingBase();
            Assert.IsFalse(ProfileSurfaceCrossingAudit.Crosses(a,a));
            var touching = new ProfileSurfaceCrossingAudit.Triangle(
                new Vector3(0,0,0), new Vector3(0,0,1), new Vector3(0,.5f,1));
            Assert.IsFalse(ProfileSurfaceCrossingAudit.Crosses(a,touching));
        }

        [Test]
        public void CrossingRejectsDegenerateAndNonfiniteTriangles()
        {
            var zero = new ProfileSurfaceCrossingAudit.Triangle(Vector3.zero, Vector3.zero, Vector3.zero);
            var nan = new ProfileSurfaceCrossingAudit.Triangle(new Vector3(float.NaN,0,0), Vector3.right, Vector3.up);
            var surface = new ProfileSurfaceCrossingAudit.Surface(new[] { zero, nan, CrossingBase() });
            Assert.AreEqual(2, surface.InvalidCount);
            Assert.AreEqual(1, surface.ValidCount);
            Assert.IsFalse(surface.CrossesAny(zero));
            Assert.IsTrue(surface.CrossesAny(CrossingProbe(0f,-.3f)));
        }

        [Test]
        public void CrossingHierarchyFindsHitsAcrossMultipleLeaves()
        {
            var tris = Enumerable.Range(0, 40).Select(i =>
            {
                var a = CrossingBase();
                var offset = new Vector3(i*4,0,0);
                return new ProfileSurfaceCrossingAudit.Triangle(a.A+offset,a.B+offset,a.C+offset);
            }).ToArray();
            var surface = new ProfileSurfaceCrossingAudit.Surface(tris);
            Assert.AreEqual(40, surface.ValidCount);
            Assert.IsTrue(surface.CrossesAny(CrossingProbe(0,-.3f)));
            Assert.IsTrue(surface.CrossesAny(CrossingProbe(156,-.3f)));
            Assert.IsFalse(surface.CrossesAny(CrossingProbe(2,-.3f)));
            Assert.IsFalse(new ProfileSurfaceCrossingAudit.Surface(new ProfileSurfaceCrossingAudit.Triangle[0])
                .CrossesAny(CrossingProbe(0,-.3f)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HelmetAndVestSuppressWithoutUnequipping(bool female)
        {
            var requested = ProfileScenarioIntake.DefaultTrialWear |
                ProfileScenarioIntake.TrialWear.Hardhat | ProfileScenarioIntake.TrialWear.Vest;
            var visible = ProfileScenarioIntake.VisibleTrialWear(requested, female);
            Assert.AreEqual(0, (int)(visible & ProfileScenarioIntake.TrialWear.Hair));
            Assert.AreEqual(0, (int)(visible & ProfileScenarioIntake.TrialWear.Jacket));
            Assert.AreEqual(ProfileScenarioIntake.DefaultTrialWear,
                ProfileScenarioIntake.VisibleTrialWear(requested &
                    ~(ProfileScenarioIntake.TrialWear.Hardhat | ProfileScenarioIntake.TrialWear.Vest), female));
        }

        [Test]
        public void TrialWearNormalizesUnsupportedGenderItemsAndUnknownBits()
        {
            var raw = ProfileScenarioIntake.TrialWear.All | (ProfileScenarioIntake.TrialWear)2048;
            Assert.AreEqual(ProfileScenarioIntake.TrialWear.All, ProfileScenarioIntake.NormalizeTrialWear(raw, false));
            Assert.AreEqual(ProfileScenarioIntake.TrialWear.All &
                ~(ProfileScenarioIntake.TrialWear.Beard | ProfileScenarioIntake.TrialWear.Moustache),
                ProfileScenarioIntake.NormalizeTrialWear(raw, true));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CombinedWardrobeRequiresEveryExpectedGroup(bool female)
        {
            var groups = new[] {"Body / other", "Hair", "Hardhat / RW04", "Glasses / RW07",
                "Jacket / RW02", "Trousers / RW03", "Boots / RW05", "Gloves / RW06", "Vest / RW01"}.ToList();
            if (!female) groups.AddRange(new[] {"Beard", "Moustache"});
            Assert.IsTrue(ProfileScenarioIntake.TrialWearIsComplete(groups, female));
            foreach (var group in groups.ToArray())
                Assert.IsFalse(ProfileScenarioIntake.TrialWearIsComplete(groups.Where(g => g != group), female), group);
        }

        [TestCase("MH01_FitTrial", "Hair")]
        [TestCase("MH03_FitTrial", "Hair")]
        [TestCase("FH04_FitTrial", "Hair")]
        [TestCase("B04_FitTrial", "Beard")]
        [TestCase("ST02_FitTrial", "Moustache")]
        [TestCase("MH02_FitTrial", "Hair")]
        [TestCase("FH01_FitTrial", "Hair")]
        [TestCase("B01_FitTrial", "Beard")]
        [TestCase("ST01_FitTrial", "Moustache")]
        [TestCase("RW04_FitTrial", "Hardhat / RW04")]
        public void CombinedWardrobeRecognizesExactHeadModuleNames(string node, string group)
        {
            Assert.AreEqual(group, ProfileScenarioIntake.WorkwearGroup(node));
            Assert.AreNotEqual(ProfileScenarioIntake.TrialWear.None, ProfileScenarioIntake.TrialWearForGroup(group));
        }

        [TestCase(2048, 2048, 16777216L)]
        [TestCase(1024, 1024, 4194304L)]
        [TestCase(512, 256, 524288L)]
        public void TextureBudgetUsesRgba32BaseLevel(int width, int height, long bytes)
        {
            Assert.AreEqual(bytes, ProfileScenarioIntake.EstimateRgba32Bytes(width, height));
        }

        [TestCase(0, 65000, 0)]
        [TestCase(65000, 65000, 0)]
        [TestCase(53244, 20000, 63)]
        [TestCase(62797, 20000, 69)]
        [TestCase(53244, 5000, 91)]
        [TestCase(62797, 5000, 93)]
        public void GeometryBudgetRoundsRequiredReductionUp(long triangles, int target, int expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.RequiredReductionPercent(triangles, target));
        }

        [Test]
        public void BudgetRejectsInvalidInputs()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ProfileScenarioIntake.EstimateRgba32Bytes(0, 1024));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ProfileScenarioIntake.RequiredReductionPercent(-1, 20000));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ProfileScenarioIntake.RequiredReductionPercent(100, 0));
        }

        [TestCase(false, 11)]
        [TestCase(true, 5)]
        public void HeadVariantBankRequiresEveryCompatibleId(bool female, int count)
        {
            var ids = new[] { "Hair", "Beard", "Moustache" }
                .SelectMany(group => ProfileScenarioIntake.HeadVariantIds(group, female)).ToArray();
            Assert.AreEqual(count, ids.Length);
            Assert.IsTrue(ProfileScenarioIntake.HeadVariantsComplete(ids, female));
            Assert.IsFalse(ProfileScenarioIntake.HeadVariantsComplete(ids.Skip(1), female));
            Assert.IsFalse(ProfileScenarioIntake.HeadVariantsComplete(ids.Concat(new[] { female ? "MH02" : "FH01" }), female));
            Assert.IsTrue(ids.All(id => ProfileScenarioIntake.HeadVariantId(id + "_FitTrial") == id));
            Assert.IsNull(ProfileScenarioIntake.HeadVariantId("MH99_FitTrial"));
        }

        [Test]
        public void HeadVariantSelectionIsExclusiveAndHelmetHidesButDoesNotEraseHair()
        {
            var hair = ProfileScenarioIntake.TrialWear.Hair;
            var hat = ProfileScenarioIntake.TrialWear.Hardhat;
            Assert.IsTrue(ProfileScenarioIntake.ShowHeadVariant("Hair", false, "MH04", "MH04", hair));
            Assert.IsFalse(ProfileScenarioIntake.ShowHeadVariant("Hair", false, "MH04", "MH02", hair));
            Assert.IsFalse(ProfileScenarioIntake.ShowHeadVariant("Hair", false, "MH04", "MH04", hair | hat));
            Assert.IsTrue(ProfileScenarioIntake.ShowHeadVariant("Hair", false, "MH04", "MH04", hair));
            Assert.AreEqual("FH01", ProfileScenarioIntake.NormalizeHeadVariant("Hair", true, "MH04"));
            Assert.IsNull(ProfileScenarioIntake.NormalizeHeadVariant("Beard", true, "B01"));
            Assert.IsFalse(ProfileScenarioIntake.ShowHeadVariant("Beard", true, "B01", "B01", ProfileScenarioIntake.TrialWear.All));
            Assert.IsTrue(ProfileScenarioIntake.ShowHeadVariant("Moustache", false, "ST02", "ST02", ProfileScenarioIntake.TrialWear.All));
            Assert.IsFalse(ProfileScenarioIntake.ShowHeadVariant("Moustache", false, "ST02", "ST01", ProfileScenarioIntake.TrialWear.All));
        }

        [TestCase(0f, ProfileScenarioIntake.GlbTrial.WardrobeLOD2)]
        [TestCase(.059f, ProfileScenarioIntake.GlbTrial.WardrobeLOD2)]
        [TestCase(.06f, ProfileScenarioIntake.GlbTrial.WardrobeLOD1)]
        [TestCase(.199f, ProfileScenarioIntake.GlbTrial.WardrobeLOD1)]
        [TestCase(.2f, ProfileScenarioIntake.GlbTrial.WardrobeLite)]
        [TestCase(1f, ProfileScenarioIntake.GlbTrial.WardrobeLite)]
        public void WardrobeRecommendationUsesProvisionalScreenHeightBands(float height, ProfileScenarioIntake.GlbTrial expected)
        {
            Assert.AreEqual(expected, ProfileScenarioIntake.RecommendWardrobeTrial(height));
            Assert.IsTrue(ProfileScenarioIntake.IsWardrobeTrial(expected));
        }

        [Test]
        public void WardrobeRecommendationRejectsInvalidHeight()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ProfileScenarioIntake.RecommendWardrobeTrial(-.1f));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ProfileScenarioIntake.RecommendWardrobeTrial(float.NaN));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ProfileScenarioIntake.RecommendWardrobeTrial(float.PositiveInfinity));
        }

        [Test]
        public void WardrobeTrialQualityClassificationIncludesOnlyCombinedModels()
        {
            var combined = new[] { ProfileScenarioIntake.GlbTrial.Wardrobe, ProfileScenarioIntake.GlbTrial.WardrobeLite,
                ProfileScenarioIntake.GlbTrial.WardrobeLOD1, ProfileScenarioIntake.GlbTrial.WardrobeLOD2,
                ProfileScenarioIntake.GlbTrial.WardrobeFitReview, ProfileScenarioIntake.GlbTrial.WardrobeLiteFitReview,
                ProfileScenarioIntake.GlbTrial.WardrobePpeReview, ProfileScenarioIntake.GlbTrial.WardrobeVestReview, ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants, ProfileScenarioIntake.GlbTrial.WardrobeGloveFitReview, ProfileScenarioIntake.GlbTrial.WardrobeVestRefinement, ProfileScenarioIntake.GlbTrial.WardrobeHeadFitReview,
                ProfileScenarioIntake.GlbTrial.WardrobeHairFitReview, ProfileScenarioIntake.GlbTrial.WardrobeHeadDetailReview, ProfileScenarioIntake.GlbTrial.WardrobeSkinIndexReview, ProfileScenarioIntake.GlbTrial.WardrobeHairMotionCandidate, ProfileScenarioIntake.GlbTrial.WardrobeWorkwearMotionCandidate, ProfileScenarioIntake.GlbTrial.WardrobeVestRebuildStatic, ProfileScenarioIntake.GlbTrial.WardrobeAccessoryRebuildStatic };
            foreach (ProfileScenarioIntake.GlbTrial trial in System.Enum.GetValues(typeof(ProfileScenarioIntake.GlbTrial)))
                Assert.AreEqual(combined.Contains(trial), ProfileScenarioIntake.IsWardrobeTrial(trial), trial.ToString());
            foreach (var trial in combined) Assert.IsNotEmpty(ProfileScenarioIntake.WardrobeTrialLabel(trial));
            foreach (ProfileScenarioIntake.GlbTrial trial in System.Enum.GetValues(typeof(ProfileScenarioIntake.GlbTrial)))
                Assert.AreEqual(trial == ProfileScenarioIntake.GlbTrial.WardrobeFitReview ||
                    trial == ProfileScenarioIntake.GlbTrial.WardrobeLiteFitReview || trial == ProfileScenarioIntake.GlbTrial.WardrobePpeReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeVestReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants || trial == ProfileScenarioIntake.GlbTrial.WardrobeGloveFitReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeVestRefinement || trial == ProfileScenarioIntake.GlbTrial.WardrobeHeadFitReview ||
                    trial == ProfileScenarioIntake.GlbTrial.WardrobeHairFitReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeHeadDetailReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeSkinIndexReview || trial == ProfileScenarioIntake.GlbTrial.WardrobeHairMotionCandidate || trial == ProfileScenarioIntake.GlbTrial.WardrobeWorkwearMotionCandidate || trial == ProfileScenarioIntake.GlbTrial.WardrobeVestRebuildStatic || trial == ProfileScenarioIntake.GlbTrial.WardrobeAccessoryRebuildStatic,
                    ProfileScenarioIntake.IsFitReviewTrial(trial));
        }

        [Test]
        public void InvalidAnimatorAndNonHumanoidClipAreRejected()
        {
            var root = new GameObject("Synthetic avatar");
            var clip = new AnimationClip();
            try
            {
                Assert.IsFalse(ProfileScenarioIntake.TryGetHead(null, out _));
                Assert.IsFalse(ProfileScenarioIntake.TryGetHead(root.AddComponent<Animator>(), out _));
                Assert.IsFalse(ProfileScenarioIntake.ValidHumanoidClip(null));
                Assert.IsFalse(ProfileScenarioIntake.ValidHumanoidClip(clip));
            }
            finally
            {
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(root);
            }
        }
    }
}
