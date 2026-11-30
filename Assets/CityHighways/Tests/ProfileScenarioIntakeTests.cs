using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CityHighways.Tests
{
    public sealed class ProfileScenarioIntakeTests
    {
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
