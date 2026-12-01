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
