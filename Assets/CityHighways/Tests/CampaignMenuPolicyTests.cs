using System;
using System.IO;
using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class CampaignMenuPolicyTests
    {
        [TestCase(false, 10, 0, 1, 0)]
        [TestCase(true, 0, 0, 1, 1)]
        [TestCase(true, 1, 0, 1, 2)]
        [TestCase(true, 2, 0, 1, 3)]
        [TestCase(true, 2, 1, 1, 2)]
        [TestCase(true, 2, 0, 3, 1)]
        [TestCase(true, 3, 0, 3, 2)]
        [TestCase(true, 6, 0, 3, 3)]
        [TestCase(true, 8, 1, 4, 2)]
        public void MedalThresholds(bool won, int done, int failed, int seats, int expected)
        {
            Assert.AreEqual(expected, CampaignMission.MedalTier(won, done, failed, seats));
        }

        [Test]
        public void MedalMigrationIgnoresLockedAndInvalidAwards()
        {
            CollectionAssert.AreEqual(new[] {1,1,0}, CampaignStorage.BestMedals(2, null).Take(3));
            CollectionAssert.AreEqual(new[] {3,1,0}, CampaignStorage.BestMedals(2, new[] {3,9,3}).Take(3));
        }

        const string Owner = "local:abcdefabcdefabcdefabcdefabcdefab";
        const string Other = "local:12345678901234567890123456789012";

        [TestCase("mission-01", false, true, false, "mission-01")]
        [TestCase("mission-01", false, true, true, null)]
        [TestCase("mission-08", true, true, true, "mission-09")]
        [TestCase("mission-08", true, false, true, null)]
        [TestCase("mission-08", true, false, false, null)]
        [TestCase("mission-12", true, true, true, null)]
        [TestCase("mission-12", true, true, false, "mission-12")]
        [TestCase("missing", true, true, true, null)]
        public void ResultActionsRespectSaveAndChapterBoundaries(string id, bool passed, bool saved, bool next, string expected)
        {
            Assert.AreEqual(expected, CampaignMenuPolicy.ResultMission(id, passed, saved, next)?.Id);
        }

        [TestCase("mission-01", 0, CampaignMenuPolicy.MissionState.Available)]
        [TestCase("mission-02", 0, CampaignMenuPolicy.MissionState.Locked)]
        [TestCase("mission-01", 1, CampaignMenuPolicy.MissionState.Completed)]
        [TestCase("mission-09", 8, CampaignMenuPolicy.MissionState.Available)]
        [TestCase("mission-12", 12, CampaignMenuPolicy.MissionState.Completed)]
        [TestCase("missing", 12, CampaignMenuPolicy.MissionState.Locked)]
        public void MissionCardStatusUsesExistingSequentialProgress(string id, int completed, CampaignMenuPolicy.MissionState state)
        {
            Assert.AreEqual(state, CampaignMenuPolicy.State(id, completed));
            Assert.AreEqual(state != CampaignMenuPolicy.MissionState.Locked,
                CampaignMenuPolicy.CanLaunch(id, completed, false, Owner, Owner));
            Assert.IsFalse(CampaignMenuPolicy.CanLaunch(id, completed, true, Owner, Owner));
            Assert.IsFalse(CampaignMenuPolicy.CanLaunch(id, completed, false, Owner, Other));
            Assert.IsFalse(CampaignMenuPolicy.CanLaunch(id, completed, false, "local:invalid", "local:invalid"));
        }

        [TestCase("primary")]
        [TestCase("backup")]
        [TestCase("both")]
        public void EvenUnreadableFilesReserveTheCampaignSlot(string kind)
        {
            string root = Path.Combine(Path.GetTempPath(), "campaign-menu-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "checkpoint.json");
            try
            {
                Assert.IsFalse(CampaignMenuPolicy.SlotExists(path));
                if (kind != "backup") File.WriteAllText(path, "unreadable");
                if (kind != "primary") File.WriteAllText(SaveFileStorage.BackupPath(path), "unreadable");
                Assert.IsTrue(CampaignMenuPolicy.SlotExists(path));
                Assert.IsFalse(CampaignMenuPolicy.CanLaunch("mission-01", 0,
                    CampaignMenuPolicy.SlotExists(path), Owner, Owner));
                SaveFileStorage.Delete(path);
                Assert.IsFalse(CampaignMenuPolicy.SlotExists(path));
                Assert.IsTrue(CampaignMenuPolicy.CanLaunch("mission-01", 0, false, Owner, Owner));
            }
            finally { Directory.Delete(root, true); }
        }

        [TestCase("valid", true)]
        [TestCase("changed-profile", false)]
        [TestCase("no-game", false)]
        [TestCase("wrong-seed", false)]
        [TestCase("matching-seed", true)]
        [TestCase("foreign-save", false)]
        [TestCase("locked", false)]
        [TestCase("changed-rules", false)]
        [TestCase("missing", false)]
        public void ResumeRequiresCurrentOwnerAndUnlockedExactSetup(string kind, bool expected)
        {
            var setup = CampaignCatalog.All[1].CreateSetup("Tester", Owner, false);
            var file = new SaveFile { setup = setup, game = new CityHighways.Core.GameSaveData() };
            string active = Owner;
            int completed = 1;
            switch (kind)
            {
                case "no-game": file.game = null; break;
                case "wrong-seed":
                case "matching-seed":
                    file.game.start = new CityHighways.Core.GameStartInfo { seed = CampaignCatalog.All[1].Seed + (kind == "wrong-seed" ? 1 : 0) };
                    break;
                case "changed-profile": active = Other; break;
                case "foreign-save": setup.campaignOwner = Other; break;
                case "locked": completed = 0; break;
                case "changed-rules": setup.roadPieces++; break;
                case "missing": file = null; break;
            }
            Assert.AreEqual(expected, CampaignMenuPolicy.CanResume(file, Owner, active, completed));
        }

        [TestCase("ru")]
        [TestCase("en")]
        public void EveryMissionHasDistinctBriefingAndCatalogDerivedStartConditions(string language)
        {
            string previous = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                var briefings = CampaignCatalog.All.Select(CampaignText.Briefing).ToArray();
                Assert.AreEqual(12, briefings.Distinct().Count());
                Assert.IsTrue(briefings.All(s => !string.IsNullOrWhiteSpace(s)));
                foreach (var mission in CampaignCatalog.All)
                {
                    StringAssert.Contains(mission.Pieces.ToString(), CampaignText.StartingRules(mission));
                    StringAssert.Contains((mission.Seats - 1).ToString(), CampaignText.StartingRules(mission));
                    Assert.IsNotEmpty(CampaignText.MissionDetails(mission));
                    Assert.IsNotEmpty(CampaignText.Goal(mission));
                    Assert.AreNotEqual(CampaignText.Goal(mission), CampaignText.Briefing(mission));
                }
            }
            finally { LocalizationService.SetLanguage(previous, savePreference: false); }
        }
    }
}
