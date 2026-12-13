#if UNITY_EDITOR
using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using Wear = CityHighways.Presentation.ProfileScenarioIntake.TrialWear;

namespace CityHighways.Tests
{
    public sealed class ProfileScenarioWardrobePreviewTests
    {
        [TestCase(false, "M03-3")]
        [TestCase(true, "F01-B3-v2")]
        public void CandidatePathsPreferFullGeometryLiteAndStayWithinLocalArt(bool female, string name)
        {
            var paths = ProfileScenarioWardrobePreview.CandidatePaths(female);
            CollectionAssert.AreEqual(new[] {
                ProfileScenarioIntake.Root + "FittedTrials/" + name + "_WardrobeLiteTrial.glb",
                ProfileScenarioIntake.Root + "FittedTrials/" + name + "_WardrobeTrial.glb"
            }, paths);
        }

        [TestCase(false, "m")]
        [TestCase(true, "f")]
        public void ExistingEditorPreferencesAreSharedPerBody(bool female, string gender)
        {
            Assert.AreEqual("CityHighways.ScenarioV2.Wardrobe." + gender,
                ProfileScenarioWardrobePreview.PreferenceKey(female));
        }

        [TestCase(false, "MH04_FitTrial", null)]
        [TestCase(true, "FH04_FitTrial", null)]
        [TestCase(false, "MH02_FitTrial", "Hair")]
        [TestCase(true, "FH01_FitTrial", "Hair")]
        [TestCase(true, "MH02_FitTrial", null)]
        [TestCase(false, "FH01_FitTrial", null)]
        [TestCase(true, "B01_FitTrial", null)]
        [TestCase(false, "RW02_SkinnedTrial", "Jacket / RW02")]
        [TestCase(false, "Feet_CoverageTrial", "Feet coverage")]
        [TestCase(false, "unknown_module", null)]
        public void ExactAncestorGroupingRejectsUnrecognizedOrIncompatibleModules(bool female, string name, string expected)
        {
            var root = new GameObject("Local demo root");
            try
            {
                var group = new GameObject(name);
                group.transform.SetParent(root.transform, false);
                var rendererNode = new GameObject("Imported primitive");
                rendererNode.transform.SetParent(group.transform, false);
                Assert.AreEqual(expected, ProfileScenarioWardrobePreview.Group(rendererNode.transform, root.transform, female));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void LocalSelectionChangesOnlyRenderersAndRejectsIncompleteClone()
        {
            var root = new GameObject("Local demo root");
            var mesh = new Mesh();
            mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right };
            mesh.triangles = new[] { 0,1,2 };
            mesh.bindposes = new[] { Matrix4x4.identity };
            mesh.boneWeights = Enumerable.Range(0,3).Select(_ => new BoneWeight { weight0 = 1f }).ToArray();
            try
            {
                var names = new[] { "Mesh_0", "Feet_CoverageTrial", "MH02_FitTrial", "B01_FitTrial",
                    "ST01_FitTrial", "RW04_FitTrial", "RW01_VestExtractTrial", "RW07_FitTrial",
                    "RW02_SkinnedTrial", "RW03_SkinnedTrial", "RW05_Left_BootTrial", "RW05_Right_BootTrial",
                    "RW06_Left_GloveTrial", "RW06_Right_GloveTrial" };
                var skins = names.ToDictionary(n => n, n =>
                {
                    var child = new GameObject(n);
                    child.transform.SetParent(root.transform, false);
                    var skin = child.AddComponent<SkinnedMeshRenderer>();
                    skin.sharedMesh = mesh;
                    skin.rootBone = root.transform; skin.bones = new[] { root.transform };
                    return skin;
                });
                Assert.IsTrue(ProfileScenarioWardrobePreview.TryApply(root, false, Wear.Hair | Wear.Hardhat | Wear.Boots, 2, out var error), error);
                Assert.IsTrue(skins["Mesh_0"].enabled);
                Assert.IsFalse(skins["Feet_CoverageTrial"].enabled);
                Assert.IsFalse(skins["MH02_FitTrial"].enabled);
                Assert.IsTrue(skins["RW04_FitTrial"].enabled);
                Assert.IsTrue(skins["RW05_Left_BootTrial"].enabled);
                Assert.IsTrue(skins["RW05_Right_BootTrial"].enabled);
                Assert.IsTrue(ProfileScenarioWardrobePreview.TryApply(root, false, Wear.Hair, 0, out error), error);
                Assert.IsTrue(skins["MH02_FitTrial"].enabled);
                Assert.IsTrue(skins["Feet_CoverageTrial"].enabled);
                Assert.IsFalse(skins["RW04_FitTrial"].enabled);
                Assert.IsTrue(skins.Values.All(s => s.gameObject.activeSelf && s.sharedMesh == mesh));
                Object.DestroyImmediate(skins["RW06_Right_GloveTrial"].gameObject);
                Assert.IsFalse(ProfileScenarioWardrobePreview.TryApply(root, false, Wear.Hardhat, 0, out error));
                Assert.IsTrue(skins["MH02_FitTrial"].enabled);
                Assert.IsFalse(skins["RW04_FitTrial"].enabled);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(mesh); }
        }

        [TestCase(false, "M03-3")]
        [TestCase(true, "F01-B3-v2")]
        public void ExpandedPathRemainsExplicitAndSeparateFromFixedFallback(bool female, string name)
        {
            string expected = ProfileScenarioIntake.Root + "FittedTrials/" + name + "_WardrobeHeadVariantsTrial.glb";
            Assert.AreEqual(expected, ProfileScenarioWardrobePreview.ExpandedPath(female));
            CollectionAssert.DoesNotContain(ProfileScenarioWardrobePreview.CandidatePaths(female), expected);
        }

        [TestCase(false, "M03-3")]
        [TestCase(true, "F01-B3-v2")]
        public void CorrectedGloveBankIsSeparateFromExistingDefaultAndCityPaths(bool female, string name)
        {
            string expected = ProfileScenarioIntake.Root + "FittedTrials/" + name + "_WardrobeGloveFitReviewTrial.glb";
            Assert.AreEqual(expected, ProfileScenarioWardrobePreview.GloveReviewPath(female));
            Assert.AreNotEqual(ProfileScenarioWardrobePreview.ExpandedPath(female), expected);
            CollectionAssert.DoesNotContain(ProfileScenarioWardrobePreview.CandidatePaths(female), expected);
        }

        [Test]
        public void ReviewBankListContainsAllExpandedBanksOnceInOrder()
        {
            var banks = ProfileScenarioWardrobePreview.ReviewBanks;
            var expected = System.Enum.GetValues(typeof(ProfileScenarioIntake.GlbTrial))
                .Cast<ProfileScenarioIntake.GlbTrial>().Where(b => ProfileScenarioIntake.HasExpandedHeadVariants(b) &&
                    !ProfileScenarioIntake.IsStaticOnlyTrial(b)).ToArray();
            CollectionAssert.AreEqual(expected, banks);
            Assert.AreEqual(ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants, banks[0]);
            Assert.AreEqual(ProfileScenarioIntake.GlbTrial.WardrobeWorkwearMotionCandidate, banks[banks.Count - 1]);
            foreach (bool english in new[] { false, true })
            {
                var labels = banks.Select(b => ProfileScenarioWardrobePreview.ReviewBankLabel(b, english)).ToArray();
                Assert.IsTrue(labels.All(s => !string.IsNullOrWhiteSpace(s)));
                Assert.AreEqual(labels.Length, labels.Distinct().Count());
            }
        }

        [TestCase(true, "REJECTED")]
        [TestCase(false, "ОТКЛОНЕНО")]
        public void RejectedWorkwearCandidateIsExplicitlyLabeled(bool english, string warning)
        {
            StringAssert.Contains(warning, ProfileScenarioWardrobePreview.ReviewBankLabel(
                ProfileScenarioIntake.GlbTrial.WardrobeWorkwearMotionCandidate, english));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InstalledReviewBanksAreFilteredByExactBodyPathAndRemainSeparateFromFallback(bool female)
        {
            var original = ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants;
            var latest = ProfileScenarioIntake.GlbTrial.WardrobeWorkwearMotionCandidate;
            var installed = new[] { ProfileScenarioIntake.GlbTrialPath(female, original),
                ProfileScenarioIntake.GlbTrialPath(female, latest),
                ProfileScenarioIntake.GlbTrialPath(!female, ProfileScenarioIntake.GlbTrial.WardrobeHairMotionCandidate) };
            CollectionAssert.AreEqual(new[] { original, latest },
                ProfileScenarioWardrobePreview.AvailableReviewBanks(female, path => installed.Contains(path)));
            CollectionAssert.IsEmpty(ProfileScenarioWardrobePreview.AvailableReviewBanks(female, null));
            Assert.AreEqual(installed[0], ProfileScenarioWardrobePreview.ExpandedPath(female));
            CollectionAssert.DoesNotContain(ProfileScenarioWardrobePreview.CandidatePaths(female), installed[1]);
        }

        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeVestRebuildStatic)]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeVestRebuildStatic)]
        [TestCase(false, ProfileScenarioIntake.GlbTrial.WardrobeAccessoryRebuildStatic)]
        [TestCase(true, ProfileScenarioIntake.GlbTrial.WardrobeAccessoryRebuildStatic)]
        public void StaticBankCannotBeLoadedInAnimatedProfile(bool female, ProfileScenarioIntake.GlbTrial trial)
        {
            CollectionAssert.DoesNotContain(ProfileScenarioWardrobePreview.ReviewBanks, trial);
            Assert.IsFalse(ProfileScenarioWardrobePreview.TryLoadExpandedReview(female, trial, out var model, out var error));
            Assert.IsNull(model);
            StringAssert.Contains("Static-only", error);
        }

        [Test]
        public void ExplicitExpandedLoaderRejectsNonExpandedTrialBeforeAssetLookup()
        {
            Assert.IsFalse(ProfileScenarioWardrobePreview.TryLoadExpandedReview(false,
                ProfileScenarioIntake.GlbTrial.WardrobeLOD2, out var model, out var error));
            Assert.IsNull(model);
            Assert.IsNotEmpty(error);
        }

        [TestCase(false, "MH04_FitTrial", "Hair", "MH04")]
        [TestCase(true, "FH04_FitTrial", "Hair", "FH04")]
        [TestCase(false, "B04_FitTrial", "Beard", "B04")]
        [TestCase(true, "B04_FitTrial", null, "B04")]
        [TestCase(true, "MH04_FitTrial", null, "MH04")]
        public void ExpandedGroupingAcceptsOnlyBodyCompatibleVariants(bool female, string name, string expected, string id)
        {
            var root = new GameObject("Root");
            try
            {
                var node = new GameObject(name);
                node.transform.SetParent(root.transform, false);
                var primitive = new GameObject("Primitive");
                primitive.transform.SetParent(node.transform, false);
                Assert.AreEqual(expected, ProfileScenarioWardrobePreview.Group(primitive.transform, root.transform, female, true));
                Assert.AreEqual(id, ProfileScenarioWardrobePreview.VariantOf(primitive.transform, root.transform));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ExpandedSelectionRequiresFullBankAndKeepsAnimatorAndMeshInstances()
        {
            var root = new GameObject("Local expanded demo");
            var mesh = new Mesh();
            mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right };
            mesh.triangles = new[] { 0,1,2 };
            mesh.bindposes = new[] { Matrix4x4.identity };
            mesh.boneWeights = Enumerable.Range(0,3).Select(_ => new BoneWeight { weight0 = 1f }).ToArray();
            try
            {
                var names = new[] { "Mesh_0", "Feet_CoverageTrial", "RW04_FitTrial",
                    "RW01_VestExtractTrial", "RW07_FitTrial", "RW02_SkinnedTrial", "RW03_SkinnedTrial",
                    "RW05_Left_BootTrial", "RW05_Right_BootTrial", "RW06_Left_GloveTrial", "RW06_Right_GloveTrial" }
                    .Concat(new[] { "Hair", "Beard", "Moustache" }
                        .SelectMany(group => ProfileScenarioIntake.HeadVariantIds(group, false))
                        .Select(id => id + "_FitTrial"));
                var skins = names.ToDictionary(n => n, n =>
                {
                    var child = new GameObject(n);
                    child.transform.SetParent(root.transform, false);
                    var skin = child.AddComponent<SkinnedMeshRenderer>();
                    skin.sharedMesh = mesh;
                    skin.rootBone = root.transform;
                    skin.bones = new[] { root.transform };
                    return skin;
                });
                var animator = root.AddComponent<Animator>();
                animator.enabled = true;
                var choices = new System.Collections.Generic.Dictionary<string,string> {
                    ["Hair"] = "MH04", ["Beard"] = "B03", ["Moustache"] = "ST02" };
                var wear = Wear.Hair | Wear.Beard | Wear.Moustache;
                Assert.IsFalse(ProfileScenarioWardrobePreview.TryValidate(root, false, out _));
                Assert.IsTrue(ProfileScenarioWardrobePreview.TryApplySelection(root, false, wear, 0,
                    out var error, true, choices), error);
                Assert.IsTrue(animator.enabled);
                Assert.IsTrue(skins["MH04_FitTrial"].enabled);
                Assert.IsTrue(skins["B03_FitTrial"].enabled);
                Assert.IsTrue(skins["ST02_FitTrial"].enabled);
                Assert.IsFalse(skins["MH02_FitTrial"].enabled);
                Assert.IsFalse(skins["B01_FitTrial"].enabled);
                Assert.IsFalse(skins["ST01_FitTrial"].enabled);
                Assert.IsTrue(ProfileScenarioWardrobePreview.TryApplySelection(root, false, wear | Wear.Hardhat,
                    0, out error, true, choices), error);
                Assert.IsFalse(skins["MH04_FitTrial"].enabled);
                Assert.IsTrue(skins["RW04_FitTrial"].enabled);
                Assert.IsTrue(ProfileScenarioWardrobePreview.TryApplySelection(root, false, wear, 0,
                    out error, true, choices), error);
                Assert.IsTrue(skins["MH04_FitTrial"].enabled);
                Assert.IsFalse(skins["RW04_FitTrial"].enabled);
                Assert.IsTrue(animator.enabled);
                Assert.IsTrue(skins.Values.All(s => s.sharedMesh == mesh && s.gameObject.activeSelf));
                Object.DestroyImmediate(skins["MH05_FitTrial"].gameObject);
                Assert.IsFalse(ProfileScenarioWardrobePreview.TryApplySelection(root, false, wear | Wear.Hardhat,
                    0, out error, true, choices));
                Assert.IsTrue(skins["MH04_FitTrial"].enabled);
                Assert.IsFalse(skins["RW04_FitTrial"].enabled);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(mesh); }
        }

        [TestCase(false, ProfileScenarioIntake.RoadWorkerReview.Starter)]
        [TestCase(true, ProfileScenarioIntake.RoadWorkerReview.Starter)]
        [TestCase(false, ProfileScenarioIntake.RoadWorkerReview.Gloves)]
        [TestCase(true, ProfileScenarioIntake.RoadWorkerReview.Gloves)]
        [TestCase(false, ProfileScenarioIntake.RoadWorkerReview.Vest)]
        [TestCase(true, ProfileScenarioIntake.RoadWorkerReview.Vest)]
        [TestCase(false, ProfileScenarioIntake.RoadWorkerReview.HairAndGlasses)]
        [TestCase(true, ProfileScenarioIntake.RoadWorkerReview.HairAndGlasses)]
        public void RoadWorkerKitsKeepBodyAndApplyPairedGearWithReversibleCoverage(
            bool female, ProfileScenarioIntake.RoadWorkerReview preset)
        {
            var root = new GameObject("Local road worker kit test");
            var mesh = new Mesh();
            mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right };
            mesh.triangles = new[] { 0,1,2 };
            mesh.bindposes = new[] { Matrix4x4.identity };
            mesh.boneWeights = Enumerable.Range(0,3).Select(_ => new BoneWeight { weight0 = 1f }).ToArray();
            try
            {
                var names = new[] { "Mesh_0", "Feet_CoverageTrial", "RW04_FitTrial",
                    "RW01_VestExtractTrial", "RW07_FitTrial", "RW02_SkinnedTrial", "RW03_SkinnedTrial",
                    "RW05_Left_BootTrial", "RW05_Right_BootTrial", "RW06_Left_GloveTrial", "RW06_Right_GloveTrial" }
                    .Concat(new[] { "Hair", "Beard", "Moustache" }
                        .SelectMany(group => ProfileScenarioIntake.HeadVariantIds(group, female))
                        .Select(id => id + "_FitTrial"));
                var skins = names.ToDictionary(n => n, n =>
                {
                    var child = new GameObject(n);
                    child.transform.SetParent(root.transform, false);
                    var skin = child.AddComponent<SkinnedMeshRenderer>();
                    skin.sharedMesh = mesh;
                    skin.rootBone = root.transform;
                    skin.bones = new[] { root.transform };
                    return skin;
                });
                var animator = root.AddComponent<Animator>();
                animator.enabled = true;
                var hair = female ? "FH04" : "MH04";
                var choices = new System.Collections.Generic.Dictionary<string,string> { ["Hair"] = hair };
                var wear = ProfileScenarioIntake.RoadWorkerReviewWear(preset);
                bool gloves = preset == ProfileScenarioIntake.RoadWorkerReview.Gloves || preset == ProfileScenarioIntake.RoadWorkerReview.Vest;
                bool helmet = preset != ProfileScenarioIntake.RoadWorkerReview.HairAndGlasses;
                bool vest = preset == ProfileScenarioIntake.RoadWorkerReview.Vest;
                Assert.IsTrue(ProfileScenarioWardrobePreview.TryApplySelection(root, female, wear, 2,
                    out var error, true, choices), error);
                Assert.IsTrue(skins["Mesh_0"].enabled);
                Assert.IsFalse(skins["Feet_CoverageTrial"].enabled);
                Assert.AreEqual(helmet, skins["RW04_FitTrial"].enabled);
                Assert.IsTrue(skins["RW07_FitTrial"].enabled);
                Assert.IsTrue(skins["RW03_SkinnedTrial"].enabled);
                Assert.IsTrue(skins["RW05_Left_BootTrial"].enabled);
                Assert.IsTrue(skins["RW05_Right_BootTrial"].enabled);
                Assert.AreEqual(gloves, skins["RW06_Left_GloveTrial"].enabled);
                Assert.AreEqual(gloves, skins["RW06_Right_GloveTrial"].enabled);
                Assert.AreEqual(vest, skins["RW01_VestExtractTrial"].enabled);
                Assert.AreEqual(!vest, skins["RW02_SkinnedTrial"].enabled);
                Assert.IsTrue((wear & Wear.Jacket) != 0);
                Assert.IsTrue((wear & Wear.Hair) != 0);
                Assert.AreEqual(!helmet, skins[hair + "_FitTrial"].enabled);
                Assert.IsTrue(ProfileScenarioWardrobePreview.TryApplySelection(root, female,
                    wear & ~(Wear.Vest | Wear.Hardhat | Wear.Boots), 2, out error, true, choices), error);
                Assert.IsTrue(skins["RW02_SkinnedTrial"].enabled);
                Assert.IsFalse(skins["RW01_VestExtractTrial"].enabled);
                Assert.IsTrue(skins[hair + "_FitTrial"].enabled);
                Assert.IsFalse(skins["RW04_FitTrial"].enabled);
                Assert.IsFalse(skins["RW05_Left_BootTrial"].enabled);
                Assert.IsFalse(skins["RW05_Right_BootTrial"].enabled);
                Assert.IsTrue(skins["Feet_CoverageTrial"].enabled);
                Assert.IsTrue(animator.enabled);
                Assert.IsTrue(skins.Values.All(s => s.gameObject.activeSelf && s.sharedMesh == mesh));
                Assert.AreEqual(hair, choices["Hair"]);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void UnknownRoadWorkerPresetIsRejected()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                ProfileScenarioIntake.RoadWorkerReviewWear((ProfileScenarioIntake.RoadWorkerReview)99));
        }

        [Test]
        public void LocalMotionRejectsMissingAndGenericClipsWithoutAddingAnimator()
        {
            var model = new GameObject("Local motion rejection");
            var idle = new AnimationClip();
            var walk = new AnimationClip();
            try
            {
                idle.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0,0,1,1));
                walk.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0,0,1,2));
                Assert.IsFalse(ProfileScenarioMotionPreferences.IsUsable(null));
                Assert.IsFalse(ProfileScenarioMotionPreferences.IsUsable(idle));
                Assert.IsFalse(ProfileScenarioMotionPreview.TryCreate(model, idle, walk, out var player, out var error));
                Assert.IsNull(player);
                Assert.IsNotEmpty(error);
                Assert.IsNull(model.GetComponent<Animator>());
                Assert.IsFalse(ProfileScenarioMotionPreview.TryCreate(model, null, null, out player, out error));
                Assert.IsNull(player);
                Assert.IsNull(model.GetComponent<Animator>());
            }
            finally { Object.DestroyImmediate(model); Object.DestroyImmediate(idle); Object.DestroyImmediate(walk); }
        }

        [Test]
        public void SharedAvatarBuilderRejectsMissingSkinnedModelWithoutCreatingAvatar()
        {
            var model = new GameObject("Missing skeleton");
            try
            {
                var before = model.transform.localRotation;
                Assert.IsFalse(ProfileScenarioAvatarBuilder.TryBuildAvatar(model, out var avatar, out var report, true));
                Assert.IsNull(avatar);
                Assert.IsNotEmpty(report);
                Assert.AreEqual(before, model.transform.localRotation);
                Assert.IsNull(model.GetComponent<Animator>());
            }
            finally { Object.DestroyImmediate(model); }
        }

        [Test]
        public void UnknownTintFallsBackToOriginal()
        {
            Assert.AreEqual(Color.white, ProfileScenarioWardrobePreview.HairTint(-1));
            Assert.AreEqual(Color.white, ProfileScenarioWardrobePreview.HairTint(100));
            Assert.AreNotEqual(Color.white, ProfileScenarioWardrobePreview.HairTint(1));
        }
    }
}
#endif
