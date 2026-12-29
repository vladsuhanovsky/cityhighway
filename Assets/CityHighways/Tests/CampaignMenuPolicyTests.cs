using System;
using System.IO;
using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class CampaignMenuPolicyTests
    {
        const string OwnerA = "local:0123456789abcdef0123456789abcdef";
        static SaveFile MissionSave(int index)
        {
            var mission = CampaignCatalog.All[index];
            var setup = mission.CreateSetup("Company", OwnerA, false);
            var game = new CityHighways.Core.Game(CityHighwaysApp.LoadMap(mission.Map), setup.PlayerNames(),
                setup.CreateConfig(), mission.Seed, setup.ResolveCharacters(new Random(mission.Seed)));
            return new SaveFile { matchId = "test", setup = setup, game = game.CreateSave(), savedAt = "12.03.2026 10:20" };
        }

        static int[] MissionIndices => Enumerable.Range(0, CampaignCatalog.All.Count).ToArray();

        [TestCaseSource(nameof(MissionIndices))]
        public void InspectionLoadsWithoutRotatingOrDisclosingOtherOwners(int index)
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var file = MissionSave(index);
                var mission = CampaignCatalog.All[index];
                Assert.IsTrue(GameSetup.Maps.Any(city => city.Path == mission.Map), mission.Id);
                Assert.IsFalse(GameSetup.Retired(mission.Map), mission.Id);
                Assert.AreEqual(mission.Map, file.setup.mapResourcePath);
                Assert.IsTrue(mission.Matches(file.setup));
                file.setup.mapResourcePath = GameSetup.RetiredParis;
                Assert.IsFalse(mission.Matches(file.setup));
                file.setup.mapResourcePath = mission.Map;
                SaveFileStorage.Write(path, file);
                var before = File.ReadAllText(path);
                var row = CampaignCheckpointReview.Read(path, OwnerA, index);
                Assert.IsTrue(row.Available);
                Assert.AreEqual(file.game.turnNumber, row.Turn);
                Assert.AreEqual(file.setup.campaignMission, row.Mission.Id);
                Assert.IsFalse(CampaignCheckpointReview.Read(path, OwnerB, index).Available);
                Assert.IsNull(CampaignCheckpointReview.Difference(row,
                    CampaignCheckpointReview.Read(SaveFileStorage.BackupPath(path), OwnerA, index)));
                Assert.IsFalse(File.Exists(SaveFileStorage.BackupPath(path)));
                Assert.AreEqual(before, File.ReadAllText(path));
                file.matchId = "another";
                SaveFileStorage.Write(path, file);
                var next = CampaignCheckpointReview.Read(path, OwnerA, index);
                Assert.AreNotEqual(CampaignCheckpointReview.Difference(row, row),
                    CampaignCheckpointReview.Difference(row, next));
            }
            finally { SaveFileStorage.Delete(path); }
        }

        [Test]
        public void ReviewRejectsFutureFormatsWrongSeedsAndFinishedGames()
        {
            var file = MissionSave(0);
            bool Supported() => CampaignCheckpointReview.Supported(file, OwnerA, OwnerA, 0);
            Assert.IsTrue(Supported());
            file.savedAt = "<size=900>invalid";
            file.playSeconds = float.NaN;
            Assert.IsFalse(CampaignCheckpointReview.TimeLine(file).Contains("<"));
            file.game.version++;
            Assert.IsFalse(Supported());
            file.game.version--;
            file.game.start.seed++;
            Assert.IsFalse(Supported());
            file.game.start = null;
            Assert.IsTrue(Supported());
            file.game.phase = (int)CityHighways.Core.GamePhase.GameOver;
            Assert.IsFalse(Supported());
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DiscardRechecksBothFilesEvenIfSizeAndTimestampAreUnchanged(bool replaceBackup)
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            string backup = SaveFileStorage.BackupPath(path);
            try
            {
                File.WriteAllText(path, "old");
                var first = new SaveFileStorage.CampaignSlot(path, OwnerA);
                File.WriteAllText(backup, "old");
                Assert.Throws<InvalidDataException>(() => first.Discard(OwnerA));
                var pair = new SaveFileStorage.CampaignSlot(path, OwnerA);
                Assert.Throws<InvalidDataException>(() => pair.Discard(OwnerB));
                string target = replaceBackup ? backup : path;
                var timestamp = File.GetLastWriteTimeUtc(target);
                File.WriteAllText(target, "new");
                File.SetLastWriteTimeUtc(target, timestamp);
                Assert.Throws<InvalidDataException>(() => pair.Discard(OwnerA));
                Assert.AreEqual("new", File.ReadAllText(target));
                Assert.AreEqual("old", File.ReadAllText(replaceBackup ? path : backup));
                new SaveFileStorage.CampaignSlot(path, OwnerA).Discard(OwnerA);
                Assert.IsFalse(CampaignMenuPolicy.SlotExists(path));
            }
            finally { SaveFileStorage.Delete(path); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MissionBriefingTracksOnlyTheRequiredModesTraining(bool cooperative)
        {
            var mission = CampaignCatalog.All.First(m => m.Coop == cooperative);
            int index = CampaignCatalog.Index(mission.Id);
            var player = new PlayerProfile();
            var mode = cooperative ? GameMode.Coop : GameMode.Classic;
            var other = cooperative ? GameMode.Classic : GameMode.Coop;
            CampaignMenuPolicy.BriefingAction Next() =>
                CampaignMenuPolicy.NextAction(mission, index, false, OwnerA, OwnerA, player);
            ModeAccess.Solve(player, other, 0);
            ModeAccess.Solve(player, other, 1);
            ModeAccess.Finish(player, other, true);
            Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Exercises, Next());
            ModeAccess.Solve(player, mode, 1);
            Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Exercises, Next());
            ModeAccess.Solve(player, mode, 0);
            Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Training, Next());
            if (cooperative)
            {
                Assert.IsFalse(ModeAccess.Finish(player, mode, false));
                Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Training, Next());
            }
            Assert.IsTrue(ModeAccess.Finish(player, mode, cooperative));
            Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Launch, Next());
            Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Checkpoint,
                CampaignMenuPolicy.NextAction(mission, index, true, OwnerA, OwnerA, player));
        }

        [Test]
        public void BriefingCannotSkipMissionOrderOrReplaceAnExistingCheckpoint()
        {
            var player = new PlayerProfile();
            foreach (var mission in CampaignCatalog.All)
            {
                int index = CampaignCatalog.Index(mission.Id);
                Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Checkpoint,
                    CampaignMenuPolicy.NextAction(mission, 0, true, OwnerA, OwnerA, player));
                Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Unavailable,
                    CampaignMenuPolicy.NextAction(mission, index, false, OwnerA, null, player));
                if (index > 0)
                    Assert.AreEqual(CampaignMenuPolicy.BriefingAction.PreviousMission,
                        CampaignMenuPolicy.NextAction(mission, index - 1, false, OwnerA, OwnerA, player));
            }
            Assert.AreEqual(0, player.modeLessons);
            Assert.AreEqual(0, player.modeTraining);
        }

        [Test]
        public void BriefingGuardsAlsoApplyToReplaysAndInvalidProgress()
        {
            var player = new PlayerProfile { modeLessons = 63, modeTraining = 7 };
            int all = CampaignCatalog.All.Count;
            foreach (var mission in CampaignCatalog.All)
            {
                Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Launch,
                    CampaignMenuPolicy.NextAction(mission, all, false, OwnerA, OwnerA, player));
                foreach (int invalid in new[] { -1, all + 1 })
                    Assert.AreEqual(CampaignMenuPolicy.BriefingAction.Unavailable,
                        CampaignMenuPolicy.NextAction(mission, invalid, false, OwnerA, OwnerA, player));
            }
        }

        [TestCase(0)]
        [TestCase(4)]
        [TestCase(8)]
        [TestCase(12)]
        public void EachMissionHasOneProgressSegmentAndOnlyTheCurrentOneIsGold(int completed)
        {
            var medals = CampaignStorage.BestMedals(completed, null);
            var progress = MainMenuView.CampaignProgress(completed, medals);
            Assert.AreEqual(CampaignCatalog.All.Count, progress.childCount);
            for (int i = 0; i < progress.childCount; i++)
            {
                var mission = CampaignCatalog.All[i];
                var segment = progress[i];
                Assert.AreEqual("campaign-progress-" + mission.Id, segment.name);
                StringAssert.Contains(CampaignText.MissionTitle(mission), segment.tooltip);
                Assert.AreEqual(i == completed, segment.style.backgroundColor.value == Theme.Gold);
            }
        }

        [Test]
        public void ChapterSummaryCountsOnlyFinishedMissionsInTheRightChapter()
        {
            var first = CampaignCatalog.All[0];
            var own = CampaignMenuPolicy.ChapterProgress(first.Coop, 1, new[] { 3, 3 });
            var other = CampaignMenuPolicy.ChapterProgress(!first.Coop, 1, new[] { 3, 3 });
            Assert.AreEqual(CampaignCatalog.All.Count, own.total + other.total);
            Assert.AreEqual(1, own.finished);
            Assert.AreEqual(1, own.gold);
            Assert.AreEqual(0, other.finished);
            Assert.AreEqual(0, other.gold);
            Assert.AreEqual(0, CampaignMenuPolicy.ChapterProgress(first.Coop, 1, null).gold);
        }

        [Test]
        public void MedalSummaryCountsOnlyCompletedMissions()
        {
            int[] medals = { 1, 2, 3, 3, 0, 3 };
            Assert.AreEqual(2, CampaignMenuPolicy.MedalCount(medals, 5, 3));
            Assert.AreEqual(1, CampaignMenuPolicy.MedalCount(medals, 9, 2));
            Assert.AreEqual(0, CampaignMenuPolicy.MedalCount(medals, 6, 0));
            Assert.AreEqual(0, CampaignMenuPolicy.MedalCount(null, 0, 1));
        }

        [Test]
        public void DailyPracticeFeedbackComparesWithoutAwardingRecords()
        {
            StringAssert.Contains("+9", DailyMatch.PracticeText(19, 10, true));
            StringAssert.Contains("-5", DailyMatch.PracticeText(-5, 0, false));
            StringAssert.Contains("Разница: 0", DailyMatch.PracticeText(7, 7, false));
            StringAssert.Contains("No saved score", DailyMatch.PracticeText(1, null, true));
        }

        [Test]
        public void DailyRetriesReproduceAllListedMatchHistories()
        {
            for (int day = 0; day < GameSetup.Maps.Length; day++)
            {
                var daily = new DailyMatch(DateTimeOffset.UnixEpoch.AddDays(day), OwnerA);
                var path = Path.Combine(UnityEngine.Application.dataPath, "CityHighways/Resources", daily.MapPath + ".json");
                string json = File.ReadAllText(path);
                CityHighways.Core.Game Play(DailyMatch deal)
                {
                    var setup = deal.Create("Player", false);
                    var map = UnityEngine.JsonUtility.FromJson<CityHighways.Core.CityMapDto>(json).ToMap();
                    var game = new CityHighways.Core.Game(map, setup.PlayerNames(), setup.CreateConfig(), deal.Seed,
                        setup.ResolveCharacters(new Random(deal.Seed ^ 0x5bd1e995)));
                    var bots = Enumerable.Range(0, 3).Select(i => setup.CreateBotForSeat(i, deal.BotSeed(i))).ToArray();
                    for (int i = 0; i < 2500 && game.Result == null; i++)
                    {
                        var action = bots[game.ActingPlayerIndex].Act(game);
                        Assert.IsTrue(action.Success, action.Error);
                    }
                    Assert.IsNotNull(game.Result, daily.MapPath);
                    return game;
                }
                var first = Play(daily);
                var retry = Play(daily);
                var archive = Play(daily.Archive(DateTimeOffset.UnixEpoch.AddDays(day + 1), OwnerA));
                Assert.AreEqual(first.History.Count, archive.History.Count);
                for (int i = 0; i < first.History.Count; i++)
                    Assert.IsTrue(CityHighways.Core.GameRedo.SameCommand(first.History[i], archive.History[i]), daily.MapPath);
                Assert.AreEqual(first.History.Count, retry.History.Count);
                for (int i = 0; i < first.History.Count; i++)
                    Assert.IsTrue(CityHighways.Core.GameRedo.SameCommand(first.History[i], retry.History[i]), daily.MapPath);
            }
        }

        const string OwnerB = "local:1123456789abcdef0123456789abcdef";

        [Test]
        public void DailyUtcBoundaryIsSharedAcrossProfilesAndTimeZones()
        {
            var time = new DateTimeOffset(2026, 12, 31, 23, 58, 0, TimeSpan.Zero);
            var first = new DailyMatch(time, OwnerA);
            var second = new DailyMatch(time.ToOffset(TimeSpan.FromHours(3)), OwnerB);
            Assert.AreEqual(first.Seed, second.Seed);
            Assert.AreEqual(first.MapPath, second.MapPath);
            Assert.AreEqual(first.BotSeed(1), second.BotSeed(1));
            Assert.AreNotEqual(first.BotSeed(1), first.BotSeed(2));
            Assert.AreNotEqual(first.Seed, new DailyMatch(time.AddMinutes(2), OwnerA).Seed);
            Assert.AreEqual("2026-12-31", first.Day);
        }

        [Test]
        public void DailyRotationCoversOfficialMapsOnly()
        {
            var maps = Enumerable.Range(0, GameSetup.Maps.Length).Select(i => new DailyMatch(DateTimeOffset.UnixEpoch.AddDays(i), OwnerA).MapPath);
            CollectionAssert.AreEquivalent(GameSetup.Maps.Select(m => m.Path), maps);
            CollectionAssert.DoesNotContain(maps.ToArray(), GameSetup.RetiredBerlin);
            CollectionAssert.DoesNotContain(maps.ToArray(), GameSetup.RetiredParis);
            CollectionAssert.AreEquivalent(new[] { "CityHighways/Maps/moscow", "CityHighways/Maps/amsterdam",
                "CityHighways/Maps/chongqing" }, maps);
            Assert.AreEqual("custom/city", GameSetup.NewGameMap("custom/city"));
        }

        [Test]
        public void DailyRotationDoesNotReuseScoresFromAnotherMap()
        {
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                string folder = Path.Combine(root, "daily-v1");
                Directory.CreateDirectory(folder);
                for (int i = 0; i < 20; i++)
                {
                    var date = DateTimeOffset.UnixEpoch.AddDays(i);
                    var match = new DailyMatch(date, OwnerA);
                    string original = Path.Combine(folder, match.Day + ".txt");
                    File.WriteAllText(original, "99");
                    int previous = (int)(date.UtcDateTime.Ticks / TimeSpan.TicksPerDay % 5);
                    bool same = previous < GameSetup.Maps.Length && GameSetup.Maps[previous].Path == match.MapPath;
                    Assert.IsTrue(match.TryScore(root, 12, out var best));
                    Assert.AreEqual(same ? 99 : 12, best);
                    Assert.AreEqual("99", File.ReadAllText(original));
                }
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void DailySetupIsIsolatedAndCannotSwitchProfileOrRules()
        {
            var daily = new DailyMatch(DateTimeOffset.UnixEpoch, OwnerA);
            var setup = daily.Create("Alex", false);
            Assert.IsTrue(daily.CanStart(setup, OwnerA));
            Assert.IsFalse(daily.CanStart(setup, OwnerB));
            Assert.IsFalse(SaveSystem.AllowsCheckpoint(setup));
            Assert.AreEqual(3, setup.PlayerNames().Distinct().Count());
            Assert.IsFalse(daily.Record(OwnerB, 100, out _));
            setup.scenario = 1;
            Assert.IsFalse(daily.CanStart(setup, OwnerA));
        }

        [Test]
        public void DailyBestSurvivesRetryAndIsolatedFromNextDay()
        {
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                var match = new DailyMatch(DateTimeOffset.UnixEpoch, OwnerA);
                Assert.IsTrue(match.TryScore(root, -5, out var best));
                Assert.AreEqual(-5, best);
                Assert.IsTrue(match.TryScore(root, 70, out best));
                Assert.IsTrue(match.TryScore(root, 15, out best));
                Assert.AreEqual(70, best);
                Assert.IsTrue(new DailyMatch(DateTimeOffset.UnixEpoch.AddDays(1), OwnerA).TryScore(root, null, out best));
                Assert.IsNull(best);
                var file = Directory.GetFiles(root, "*.txt", SearchOption.AllDirectories).Single();
                File.WriteAllText(file, "broken");
                Assert.IsFalse(match.TryScore(root, 100, out _));
                Assert.AreEqual("broken", File.ReadAllText(file));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void DailyHistoryUsesUtcAndKeepsMissingDaysAcrossNewYear()
        {
            var match = new DailyMatch(new DateTimeOffset(2027, 1, 2, 1, 0, 0, TimeSpan.FromHours(3)), OwnerA);
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                Assert.IsTrue(match.TryScore(root, 0, out _));
                Assert.IsTrue(match.DaysAgo(2).TryScore(root, -4, out _));
                Assert.IsTrue(match.DaysAgo(7).TryScore(root, 99, out _));
                var rows = match.Week(root);
                Assert.AreEqual(7, rows.Length);
                Assert.AreEqual("2027-01-01", rows[0].match.Day);
                Assert.AreEqual("2026-12-26", rows[6].match.Day);
                Assert.IsTrue(rows.All(r => r.readable && r.match.Owner == OwnerA));
                CollectionAssert.AreEqual(new int?[] { 0, null, -4, null, null, null, null }, rows.Select(r => r.score));
                File.WriteAllText(Path.Combine(root, "daily-v1", match.ScoreFile), "bad");
                rows = match.Week(root);
                Assert.IsFalse(rows[0].readable);
                Assert.AreEqual(-4, rows[2].score);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void DailyFeedbackDistinguishesFirstImprovedEqualAndLowerScores()
        {
            StringAssert.Contains("Первый результат", DailyMatch.ResultText(-2, null, false));
            StringAssert.Contains("+10", DailyMatch.ResultText(8, -2, false));
            StringAssert.Contains("Matched best", DailyMatch.ResultText(8, 8, true));
            StringAssert.Contains("Gap: 5", DailyMatch.ResultText(3, 8, true));
            StringAssert.Contains("4294967295", DailyMatch.ResultText(int.MaxValue, int.MinValue, true));
        }

        [Test]
        public void ArchiveUsesSixPreviousUtcDaysAndRequiresTheSameProfile()
        {
            var now = new DateTimeOffset(2027, 1, 1, 2, 0, 0, TimeSpan.FromHours(3));
            var today = new DailyMatch(now, OwnerA);
            Assert.IsNull(today.Archive(now, OwnerA));
            Assert.IsNull(today.DaysAgo(-1).Archive(now, OwnerA));
            Assert.IsNull(today.DaysAgo(7).Archive(now, OwnerA));
            Assert.IsNull(today.DaysAgo(1).Archive(now, OwnerB));
            for (int i = 1; i <= 6; i++)
            {
                var original = today.DaysAgo(i);
                var archived = original.Archive(now, OwnerA);
                Assert.IsTrue(archived.IsArchive);
                Assert.IsFalse(original.IsArchive);
                Assert.AreEqual(original.Seed, archived.Seed);
                Assert.AreEqual(original.MapPath, archived.MapPath);
                Assert.AreEqual(original.BotSeed(2), archived.BotSeed(2));
                var setup = archived.Create("Player", true);
                Assert.IsTrue(archived.CanStart(setup, OwnerA));
                Assert.IsFalse(SaveSystem.AllowsCheckpoint(setup));
                Assert.IsFalse(archived.Record(OwnerA, 100, out _));
            }
        }

        [Test]
        public void ArchiveCannotCreateOrImprovePastRecords()
        {
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                var day = new DailyMatch(DateTimeOffset.UnixEpoch, OwnerA);
                var archived = day.Archive(DateTimeOffset.UnixEpoch.AddDays(1), OwnerA);
                Assert.IsFalse(archived.TryScore(root, 99, out _));
                Assert.IsFalse(Directory.Exists(root));
                Assert.IsTrue(day.TryScore(root, 42, out _));
                Assert.IsFalse(archived.TryScore(root, 99, out _));
                Assert.IsTrue(archived.TryScore(root, null, out var best));
                Assert.AreEqual(42, best);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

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
