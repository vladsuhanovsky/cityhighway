using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Tests
{
    public sealed class MainMenuStyleTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void ReplayReviewNeedsTheActualFinalResultAndIndexesEachRound(bool coop)
        {
            var setup = new GameSetup { magnate = false, cooperative = coop, mapResourcePath = GameSetup.Maps[0].Path };
            var map = CityHighwaysApp.LoadMap(setup.mapResourcePath);
            var config = new CityHighways.Core.GameConfig();
            if (coop) config.MakeCooperative();
            var game = new CityHighways.Core.Game(map, new[] { "Sam", "Alex" }, config, 42);
            var bot = new CityHighways.Core.SmartBot(42);
            for (int i = 0; game.Phase != CityHighways.Core.GamePhase.GameOver && i < 3000; i++)
                Assert.IsTrue(bot.Act(game).Success);
            Assert.AreEqual(CityHighways.Core.GamePhase.GameOver, game.Phase);
            var file = Replays.Capture(game, setup, 12, false, 1);
            file.humans[1] = true;
            Assert.IsTrue(MatchReport.Matches(game, file));
            Assert.IsTrue(Replays.TryPackReport(file, out var packed));
            Assert.AreEqual(Replays.Pack(file), packed);
            file.start.players[0] = "Other";
            Assert.IsFalse(MatchReport.Matches(game, file));
            file.start.players[0] = file.players[0];
            file.start.config.Cooperative = !coop;
            Assert.IsFalse(MatchReport.Matches(game, file));
            file.start.config.Cooperative = coop;
            ReplayReview Read()
            {
                var result = new ReplayReview(file, map);
                result.Advance(1);
                Assert.AreEqual(1, result.Position);
                Assert.IsFalse(result.CanLaunch(file));
                while (!result.Done) result.Advance();
                return result;
            }

            var valid = Read();
            Assert.IsTrue(valid.CanLaunch(file), valid.Status);
            Assert.Greater(valid.Count, 1);
            Assert.AreEqual(valid.Count + 1, valid.Timeline().Length);
            for (int round = 1; round <= valid.Count; round++)
            {
                int position = valid.StartOf(round);
                Assert.AreEqual(round, valid.RoundAt(position));
                Assert.AreEqual(round - 1, valid.RoundAt(position - 1));
            }
            Assert.AreEqual(-1, valid.StartOf(valid.Count + 1));
            file.scores[0]++;
            Assert.IsFalse(MatchReport.Matches(game, file));
            Assert.IsFalse(valid.CanLaunch(file));
            Assert.AreEqual(ReplayReview.Result.ScoreMismatch, Read().State);
            file.scores[0]--;
            file.won = !file.won;
            Assert.AreEqual(ReplayReview.Result.ScoreMismatch, Read().State);
            file.won = !file.won;
            file.turns++;
            Assert.AreEqual(ReplayReview.Result.ScoreMismatch, Read().State);
            file.turns--;
            file.authorSeat = -1;
            var anonymous = Read();
            Assert.AreEqual(ReplayReview.Result.UnknownAuthor, anonymous.State);
            Assert.AreEqual(valid.Count, anonymous.Count);
            Assert.IsFalse(anonymous.CanLaunch(file));
            file.authorSeat = 1;
            System.Array.Resize(ref file.history, file.Actions - 1);
            var shortFile = Read();
            Assert.AreEqual(ReplayReview.Result.Unfinished, shortFile.State);
            Assert.IsFalse(shortFile.CanLaunch(file));
            file.history[file.Actions - 1] = new CityHighways.Core.GameCommand { kind = "broken" };
            var broken = Read();
            Assert.AreEqual(ReplayReview.Result.InvalidCommand, broken.State);
            Assert.AreEqual(file.Actions - 1, broken.Position);
            Assert.IsNull(broken.Timeline());
        }

        [Test]
        public void MatchReportTracksOnlyItsOwnUploadAndForgetsItOnSteamSwitch()
        {
            var report = new MatchReport("classic:one");
            var accepted = new SocialCloud.ReportResponse
            {
                best = 173, improved = true,
                club = new SocialCloud.ReportClub { amount = 40, kind = "roads", closed = true }
            };
            report.Update("classic:two", MatchReport.Stage.Accepted, accepted);
            Assert.AreEqual(MatchReport.Stage.Queued, report.State);
            report.Update("classic:one", MatchReport.Stage.Sending);
            report.Update("classic:one", MatchReport.Stage.Accepted);
            Assert.AreEqual(MatchReport.Stage.Sending, report.State);
            report.Update("classic:one", MatchReport.Stage.Retry);
            Assert.AreEqual(MatchReport.Stage.Retry, report.State);
            report.Update("classic:one", MatchReport.Stage.Accepted, accepted);
            report.Update("classic:one", MatchReport.Stage.Retry);
            Assert.AreEqual(MatchReport.Stage.Accepted, report.State);
            StringAssert.Contains("173", report.Caption());
            StringAssert.Contains("+40", report.Caption());
            var box = new VisualElement();
            report.AddTo(box);
            Assert.AreEqual(report.Caption(), box.Q<Label>("match-report-status").text);
            report.SwitchAccount();
            report.Update("classic:one", MatchReport.Stage.Accepted, accepted);
            Assert.AreEqual(MatchReport.Stage.Switched, report.State);
            StringAssert.DoesNotContain("173", report.Caption());
            StringAssert.DoesNotContain("+40", report.Caption());
        }

        [Test]
        public void MatchReportDistinguishesPersonalBestsFromWeeklyCredit()
        {
            var accepted = new SocialCloud.ReportResponse
            {
                best = 187,
                club = new SocialCloud.ReportClub { kind = "cargo", amount = 37 }
            };
            var magnate = new MatchReport("magnate:id", magnate: true);
            magnate.Update("magnate:id", MatchReport.Stage.Accepted, accepted);
            StringAssert.Contains("+37", magnate.Caption());
            StringAssert.DoesNotContain("187", magnate.Caption());
            var coop = new MatchReport("coop:id", personalOnly: true);
            coop.Update("coop:id", MatchReport.Stage.Accepted, accepted);
            StringAssert.DoesNotContain("+37", coop.Caption());
            StringAssert.Contains("187", coop.Caption());
        }

        [Test]
        public void TooLargeReplayDoesNotProduceAnUpload()
        {
            var file = new ReplayFile { scenario = new string('x', Replays.MaxCloudReplayJsonBytes + 1) };
            Assert.IsFalse(Replays.TryPackReport(file, out var encoded));
            Assert.IsNull(encoded);
            file.scenario = "";
            file.history = new CityHighways.Core.GameCommand[Replays.MaxCloudReplayActions + 1];
            Assert.IsFalse(Replays.TryPackReport(file, out encoded));
            Assert.IsNull(encoded);
        }

        internal static Ghost RaidFixture()
        {
            var entry = new Replays.Entry { id = "board-001", mode = "coop", mapPath = GameSetup.Maps[0].Path,
                map = "Москва", author = "Alex", authorScore = 48, won = true, scenarioCode = 2, coopDifficulty = 2 };
            var ghost = Ghost.FromEntry(entry, false);
            ghost.Replay = new ReplayFile
            {
                id = entry.id, mode = entry.mode, mapPath = entry.mapPath, map = entry.map, author = entry.author,
                authorScore = entry.authorScore, won = true, authorSeat = 1,
                players = new[] { "Sam", "Alex" }, humans = new[] { false, true }, scores = new[] { 22, 48 },
                start = new CityHighways.Core.GameStartInfo
                {
                    players = new[] { "Sam", "Alex" }, characters = new[] { 0, (int)CityHighways.Core.Characters.Draft },
                    config = new CityHighways.Core.GameConfig { Cooperative = true, Scenario = 1, CoopDifficulty = 2 }
                },
                history = new[] { new CityHighways.Core.GameCommand { kind = CityHighways.Core.GameCommand.PassKind, player = 0 } }
            };
            return ghost;
        }

        [Test]
        public void RaidUsesOriginalSeatAndRulesWithoutChangingPreferences()
        {
            var ghost = RaidFixture();
            Assert.AreEqual(RecordRaid.Issue.None, RecordRaid.Check(ghost));
            var original = new GameSetup { scenario = 5, turnSeconds = 90, sound = false, campaignMission = "old" };
            var setup = RecordRaid.Setup(ghost.Replay, "Sam", original);
            Assert.AreEqual(GameMode.Coop, setup.Mode);
            Assert.AreEqual(1, setup.scenario);
            Assert.AreEqual(2, setup.coopDifficulty);
            Assert.AreEqual(90, setup.turnSeconds);
            Assert.IsFalse(setup.sound);
            Assert.IsTrue(string.IsNullOrEmpty(setup.campaignMission));
            Assert.IsTrue(setup.players[0].isBot);
            Assert.AreNotEqual("Sam", setup.players[0].name);
            Assert.IsFalse(setup.players[1].isBot);
            Assert.AreEqual("Sam", setup.players[1].name);
            Assert.AreEqual("Alex", ghost.Replay.start.players[1]);
            Assert.AreEqual(5, original.scenario);
            Assert.AreEqual("old", original.campaignMission);
        }

        [Test]
        public void RaidRequiresTheRecordedHumanSeatAndScoreEvenWhenReplayIsReadable()
        {
            var ghost = RaidFixture();
            var file = ghost.Replay;
            file.authorSeat = -1;
            Assert.IsTrue(ReplayLocalSanity.IsReadable(file));
            Assert.AreEqual(RecordRaid.Issue.Seat, RecordRaid.Check(ghost));
            file.authorSeat = 0;
            Assert.AreEqual(RecordRaid.Issue.Seat, RecordRaid.Check(ghost));
            file.authorSeat = 1;
            file.humans = null;
            Assert.AreEqual(RecordRaid.Issue.Seat, RecordRaid.Check(ghost));
            file.humans = new[] { false, true };
            file.scores[1] = 50;
            Assert.AreEqual(RecordRaid.Issue.Score, RecordRaid.Check(ghost));
            file.scores[1] = 48;
            file.history = new CityHighways.Core.GameCommand[0];
            Assert.AreEqual(RecordRaid.Issue.Missing, RecordRaid.Check(ghost));
        }

        [Test]
        public void RaidRejectsStaleMapDifficultyScenarioAndRetiredBoards()
        {
            var ghost = RaidFixture();
            var file = ghost.Replay;
            file.start.config.CoopDifficulty = 0;
            Assert.AreEqual(RecordRaid.Issue.Record, RecordRaid.Check(ghost));
            file.start.config.CoopDifficulty = 2;
            file.start.config.Scenario = 0;
            Assert.AreEqual(RecordRaid.Issue.Record, RecordRaid.Check(ghost));
            file.start.config.Scenario = 1;
            file.start.config.Cooperative = false;
            Assert.AreEqual(RecordRaid.Issue.Rules, RecordRaid.Check(ghost));
            file.start.config.Cooperative = true;
            file.mapPath = GameSetup.Maps[1].Path;
            Assert.AreEqual(RecordRaid.Issue.Record, RecordRaid.Check(ghost));
            file.mapPath = GameSetup.RetiredBerlin;
            Assert.AreEqual(RecordRaid.Issue.Map, RecordRaid.Check(ghost));
            file.mapPath = ghost.MapPath;
            file.start.characters[1] = 100;
            Assert.AreEqual(RecordRaid.Issue.Rules, RecordRaid.Check(ghost));
        }

        [Test]
        public void CachedReplayCannotSwitchToAnotherAuthorOrSteamSession()
        {
            var ghost = RaidFixture();
            ghost.Replay.author = "Someone else";
            string failure = null;
            ghost.LoadReplay(_ => Assert.Fail("wrong recording"), error => failure = error);
            Assert.IsNotEmpty(failure);
            ghost.Source = "self";
            ghost.RecordId = 19;
            ghost.SteamOwner = null;
            Assert.AreEqual(RecordRaid.Issue.Session, RecordRaid.Check(ghost));
        }

        [TestCase(GameMode.Magnate, 0)]
        [TestCase(GameMode.Magnate, 1)]
        [TestCase(GameMode.Classic, 0)]
        [TestCase(GameMode.Classic, 1)]
        [TestCase(GameMode.Coop, 0)]
        [TestCase(GameMode.Coop, 1)]
        public void TourPointsToLegalControlsForEveryExercise(GameMode mode, int task)
        {
            var player = new PlayerProfile();
            var practice = new BookPractice(player);
            var lesson = practice.Select(mode, task);
            for (int step = 0; step < 8 && !lesson.Complete; step++)
            {
                string key = ModeTour.NextAction(lesson);
                switch (key)
                {
                    case "road-3": Assert.IsTrue(lesson.EditRoad(3)); break;
                    case "road-4": Assert.IsTrue(lesson.EditRoad(4)); break;
                    case "ally": Assert.IsTrue(lesson.AllyTurn()); break;
                    case "dispatch": Assert.IsTrue(lesson.Dispatch()); break;
                    case "finish": lesson.AdvanceTravel(1); break;
                    default: Assert.Fail(key); break;
                }
            }
            Assert.IsTrue(lesson.Complete);
            Assert.AreEqual("next", ModeTour.NextAction(lesson));
            Assert.AreEqual(0, ModeAccess.Progress(player, mode));
            Assert.IsTrue(practice.Record(lesson));
            Assert.AreEqual(1, practice.Score(mode));
        }

        [Test]
        public void TourCanRecoverAfterAnExpiredOrderOrAnUndo()
        {
            var lesson = new BookLesson(GameMode.Coop);
            lesson.Reset(1);
            Assert.IsTrue(lesson.WaitRound());
            Assert.IsTrue(lesson.WaitRound());
            Assert.IsTrue(lesson.Failed);
            Assert.AreEqual("undo", ModeTour.NextAction(lesson));
            Assert.IsTrue(lesson.Undo());
            Assert.AreEqual("road-3", ModeTour.NextAction(lesson));
            Assert.IsTrue(lesson.EditRoad(3));
            Assert.AreEqual("ally", ModeTour.NextAction(lesson));
            Assert.IsTrue(lesson.Undo());
            Assert.AreEqual("road-3", ModeTour.NextAction(lesson));
        }

        [Test]
        public void RecordPickerWrapsAndPreservesOnlyTheSameRulesAndSession()
        {
            var a = new Ghost { RecordId = 12, RuleCode = 4, Source = "friend", SteamGeneration = 3 };
            var b = new Ghost { RecordId = 18, Source = "club" };
            var self = new Ghost { Source = "self", ReplayId = "saved" };
            var board = new[] { b, self, a };
            var refreshed = new Ghost { RecordId = 12, RuleCode = 4, Source = "friend", SteamGeneration = 3 };
            Assert.AreEqual(-1, GhostBannerRequest.Selection(new Ghost[0], a, 1));
            Assert.AreEqual(0, GhostBannerRequest.Selection(board, null, 0));
            Assert.AreEqual(2, GhostBannerRequest.Selection(board, refreshed, 0));
            Assert.AreEqual(0, GhostBannerRequest.Selection(board, a, 1));
            Assert.AreEqual(2, GhostBannerRequest.Selection(board, b, -1));
            Assert.AreEqual(1, GhostBannerRequest.Selection(board, b, 1));
            refreshed.RuleCode++;
            Assert.AreEqual(0, GhostBannerRequest.Selection(board, refreshed, 0));
            refreshed.RuleCode--;
            refreshed.SteamGeneration++;
            Assert.AreEqual(0, GhostBannerRequest.Selection(board, refreshed, 0));
            Assert.AreEqual(0, GhostBannerRequest.Selection(new[] { self }, self, -1));
        }

        [Test]
        public void RecordComparisonRefreshFollowsAccountsAcrossNewIdsAndChangedRanks()
        {
            SocialCloud.RecordInfo Record(string who, long id, int score) => new SocialCloud.RecordInfo
            {
                playerId = who, id = id, mode = "coop", mapPath = GameSetup.Maps[0].Path,
                score = score, ruleCode = 5, name = "Same"
            };
            var a = Record("a", 1, 50);
            var b = Record("b", 2, 70);
            var c = Record("c", 3, 10);
            var memory = new RecordStandings.Memory();
            var initial = RecordStandings.Cloud(new[] { a, b, c }, false)[a];
            var selection = memory.Open(initial);
            selection.Opponent = new RecordStandings.Snapshot(initial.Rows[0]);
            Assert.AreEqual("", selection.Original.Changes(initial.Rows[initial.Index]));

            var newer = Record("a", 41, 90);
            var rival = Record("b", 69, 82);
            rival.name = "Renamed";
            var refreshed = RecordStandings.Cloud(new[] { c, rival, newer }, false);
            memory.Refresh(refreshed.Values);
            var table = refreshed[newer];
            Assert.AreSame(selection, memory.Get(table));
            Assert.IsNull(memory.Get(refreshed[c]));
            Assert.AreEqual(1, table.Rank);
            Assert.AreEqual(1, selection.FindOpponent(table));
            Assert.AreEqual(69, table.Rows[1].CreateGhost().RecordId);
            StringAssert.Contains("+40", selection.Original.Changes(table.Rows[table.Index]));
            StringAssert.Contains("+12", selection.Opponent.Value.Changes(table.Rows[1]));

            // The replacement has the old record id and name but a different account.
            var replacement = Record("d", 2, 82);
            var changed = RecordStandings.Cloud(new[] { c, newer, replacement }, false);
            memory.Refresh(changed.Values);
            Assert.IsTrue(selection.Missing);
            Assert.IsFalse(selection.Opponent.HasValue);
            Assert.AreEqual(-1, selection.FindOpponent(changed[newer]));
            memory.Refresh(refreshed.Values);
            Assert.AreEqual(-1, selection.FindOpponent(table));
            memory.Close(table);
            Assert.IsNull(memory.Get(table));
        }

        [Test]
        public void RecordComparisonRefreshKeepsEachModeBoardAndDifficultySeparate()
        {
            var memory = new RecordStandings.Memory();
            RecordStandings Table(string mode, int scenario, int difficulty, int map)
            {
                Replays.Entry Record(string name) => new Replays.Entry
                {
                    author = name, mode = mode, scenarioCode = scenario + 1,
                    coopDifficulty = difficulty, mapPath = GameSetup.Maps[map].Path
                };
                var a = Record("A");
                return RecordStandings.Local(new[] { a, Record("B") })[a];
            }
            var original = Table("coop", 1, 0, 0);
            var saved = memory.Open(original);
            Assert.IsNull(memory.Get(Table("classic", 1, 0, 0)));
            Assert.IsNull(memory.Get(Table("coop", 1, 1, 0)));
            Assert.IsNull(memory.Get(Table("coop", 2, 0, 0)));
            Assert.IsNull(memory.Get(Table("coop", 1, 0, 1)));
            Assert.AreSame(saved, memory.Get(Table("coop", 1, 0, 0)));
            var classic = memory.Open(Table("classic", 1, 0, 0));
            Assert.AreSame(classic, memory.Get(Table("classic", 1, 2, 0)));
            memory.Refresh(new[] { original });
            Assert.IsNull(memory.Get(Table("classic", 1, 0, 0)));
            memory.Clear();
            Assert.IsNull(memory.Get(original));
        }

        [Test]
        public void RecordComparisonTargetsFirstHigherTierWithoutSkippingTiedScores()
        {
            Replays.Entry Result(string author, int points) => new Replays.Entry
            {
                author = author, id = "game" + author, authorScore = points, scenarioCode = 1,
                mode = "classic", mapPath = GameSetup.Maps[0].Path
            };
            var a = Result("A", int.MaxValue);
            var b = Result("B", int.MaxValue);
            var c = Result("C", 60);
            var d = Result("D", 60);
            var e = Result("E", int.MinValue);
            var table = RecordStandings.Local(new[] { e, d, b, c, a }, "c");
            Assert.AreEqual(1, table[a].RivalIndex);
            Assert.AreEqual(0, table[b].RivalIndex);
            Assert.AreEqual(0L, table[b].Difference(0));
            Assert.AreEqual(0, table[d].RivalIndex);
            Assert.AreEqual(2, table[e].RivalIndex);
            Assert.AreEqual(4294967295L, table[e].Difference(0));
            Assert.AreEqual(-4294967295L, table[a].Difference(4));
            var selected = table[e].Rows[table[e].RivalIndex];
            var ghost = selected.CreateGhost();
            Assert.AreEqual("gameC", ghost.ReplayId);
            Assert.AreEqual("self", ghost.Source);
            Assert.AreEqual("local", table[c].Rows[0].CreateGhost().Source);
            Assert.AreNotSame(ghost, selected.CreateGhost());
            Assert.AreEqual(1, RecordStandings.Local(new[] { a, e })[a].RivalIndex);
        }

        [Test]
        public void RecordComparisonKeepsCloudIdentityAndRulesWhenNamesAndScoresMatch()
        {
            SocialCloud.RecordInfo Result(string account, long id) => new SocialCloud.RecordInfo
            {
                playerId = account, id = id, name = "<b>Same</b>", mode = "coop", ruleCode = 6,
                mapPath = GameSetup.Maps[0].Path, score = 73, seats = 4, won = true, date = "2026-02-01"
            };
            var first = Result("a", 19);
            var other = Result("b", 117);
            var input = new[] { other, first };
            var club = RecordStandings.Cloud(input, false, true, "b");
            var me = club[first].Rows[1].CreateGhost();
            Assert.AreEqual(117, me.RecordId);
            Assert.AreEqual("self", me.Source);
            Assert.AreEqual(6, me.RuleCode);
            Assert.AreEqual(4, me.Seats);
            Assert.AreEqual(other.date, me.Date);
            Assert.IsTrue(me.Won);
            Assert.IsNull(me.Replay);
            var member = club[other].Rows[0].CreateGhost();
            Assert.AreEqual(19, member.RecordId);
            Assert.AreEqual("club", member.Source);
            var friend = RecordStandings.Cloud(input, false)[first].Rows[1].CreateGhost();
            Assert.AreEqual("friend", friend.Source);
            Assert.AreEqual(me.RecordId, friend.RecordId);
        }

        [Test]
        public void RecordComparisonRanksTiesAndCountsEachAccountOnce()
        {
            SocialCloud.RecordInfo Result(string owner, int points, bool win = true) => new SocialCloud.RecordInfo
            {
                playerId = owner, name = "Same", score = points, won = win,
                mode = "classic", ruleCode = 1, mapPath = GameSetup.Maps[0].Path
            };
            var a = Result("a", int.MaxValue, false);
            var b = Result("b", int.MaxValue);
            var c = Result("c", -7);
            var d = Result("d", -7);
            var last = Result("e", int.MinValue);
            var other = Result("a", -10);
            var records = new[] { other, c, last, b, d, a, Result("", 12), null };
            var standings = RecordStandings.Cloud(records, false);
            Assert.AreEqual(5, standings.Count);
            Assert.IsFalse(standings.ContainsKey(other));
            Assert.AreSame(standings[a].Rows, standings[last].Rows);
            Assert.AreEqual(1, standings[b].Rank);
            Assert.IsNull(standings[b].NextGap);
            Assert.AreEqual(3, standings[c].Rank);
            Assert.AreEqual(3, standings[d].Rank);
            Assert.AreEqual(2147483654L, standings[d].NextGap);
            Assert.AreEqual(4294967295L, standings[last].Gap);
            Assert.AreEqual(2147483641L, standings[last].NextGap);
            var wins = RecordStandings.Cloud(records, true);
            Assert.IsFalse(wins.ContainsKey(a));
            Assert.AreEqual(4, wins[other].Rank);
            Assert.AreEqual(3L, wins[other].NextGap);
        }

        [Test]
        public void RecordComparisonRequiresKnownRulesAndExactBoardEvenForArchives()
        {
            SocialCloud.RecordInfo Result(string owner, string path, int code, string mode = "coop") =>
                new SocialCloud.RecordInfo { playerId = owner, mode = mode, ruleCode = code, mapName = "City", mapPath = path };
            string paris = GameSetup.RetiredParis, berlin = GameSetup.RetiredBerlin;
            var first = Result("a", paris, 1);
            var second = Result("b", paris, 1);
            var standings = RecordStandings.Cloud(new[]
            {
                first, second, Result("c", berlin, 1), Result("d", paris, 2), Result("e", paris, 4),
                Result("f", paris, 1, "classic"), Result("g", paris, 0), Result("h", paris, 0),
                Result("i", "Unknown", 1), Result("j", "Unknown", 1),
                Result("k", paris, 2, "classic"), Result("l", paris, 2, "classic")
            }, false);
            Assert.AreEqual(2, standings.Count);
            Assert.AreEqual(1, standings[first].Rank);
            Assert.AreEqual(1, standings[second].Rank);
        }

        [Test]
        public void RecordComparisonLocalUsesTheBestEligibleReplayAndIgnoresClassicTier()
        {
            Replays.Entry Result(string author, int points, int tier, string mode = "classic", bool win = true) =>
                new Replays.Entry { author = author, mode = mode, authorScore = points, won = win,
                    mapPath = GameSetup.Maps[0].Path, scenarioCode = 1, coopDifficulty = tier };
            var a = Result("Alex", 55, 2, win: false);
            var b = Result("alex", 15, 0);
            var c = Result("Chris", 36, 1);
            var records = new[] { a, b, c, Result("D", 120, 0, "coop"), Result("E", 150, 1, "coop") };
            var standings = RecordStandings.Local(RecordFilters.LocalLeaders(records, false));
            Assert.AreEqual(2, standings.Count);
            Assert.AreEqual(2, standings[c].Rank);
            Assert.AreEqual(19L, standings[c].Gap);
            var wins = RecordStandings.Local(RecordFilters.LocalLeaders(records, true));
            Assert.AreEqual(2, wins.Count);
            Assert.AreEqual(1, wins[c].Rank);
            Assert.AreEqual(21L, wins[b].Gap);
        }

        [Test]
        public void RecordFiltersAgreeWithReplayRulesAcrossOfficialMaps()
        {
            var filters = new RecordFilters();
            var cloud = new SocialCloud.RecordInfo();
            var local = new Replays.Entry();
            for (int i = 0; i < GameSetup.Maps.Length; i++)
            for (int scenario = 0; scenario < CityHighways.Core.Scenarios.All.Count; scenario++)
            for (int difficulty = -1; difficulty < 3; difficulty++)
            {
                cloud.mode = local.mode = difficulty < 0 ? "classic" : "coop";
                cloud.mapPath = local.mapPath = GameSetup.Maps[i].Path;
                cloud.ruleCode = 1 + scenario * 3 + Mathf.Max(0, difficulty);
                local.scenarioCode = scenario + 1;
                local.coopDifficulty = Mathf.Max(0, difficulty);
                filters.SelectMode(cloud.mode);
                filters.Map = i;
                filters.Scenario = scenario;
                filters.Difficulty = difficulty;
                Assert.IsTrue(SocialReplayMatch.SameRules(cloud, scenario, local.coopDifficulty));
                Assert.IsTrue(filters.Matches(cloud));
                Assert.IsTrue(filters.Matches(local));
                filters.Map = (i + 1) % GameSetup.Maps.Length;
                Assert.IsFalse(filters.Matches(cloud));
                Assert.IsFalse(filters.Matches(local));
                filters.Map = i;
                filters.Scenario++;
                Assert.IsFalse(filters.Matches(cloud));
                Assert.IsFalse(filters.Matches(local));
                if (difficulty < 0) continue;
                filters.Scenario = scenario;
                filters.Difficulty = (difficulty + 1) % 3;
                Assert.IsFalse(filters.Matches(cloud));
                Assert.IsFalse(filters.Matches(local));
            }
        }

        [TestCase(GameSetup.RetiredParis, RecordFilters.Paris, "Paris", "Париж")]
        [TestCase(GameSetup.RetiredBerlin, RecordFilters.Berlin, "Berlin", "Берлин")]
        public void ArchivedRecordKeepsItsOwnCityAndRulesWithoutOfferingARaid(string path, int id,
            string english, string russian)
        {
            string language = LocalizationService.Language;
            try
            {
                var filter = new RecordFilters { Map = id };
                var local = new Replays.Entry { mapPath = path, mode = "coop", coopDifficulty = 2, scenarioCode = 2 };
                var cloud = new SocialCloud.RecordInfo { mapPath = path, mode = "coop", ruleCode = 6 };
                Assert.IsTrue(filter.Matches(cloud));
                Assert.IsTrue(filter.Matches(local));
                Assert.AreEqual(id, RecordFilters.MapIndex(path.ToUpperInvariant()));
                Assert.AreEqual(russian, CityHighwaysApp.LoadMap(path).Name);
                Assert.IsFalse(RecordRaid.SupportsMap(path));
                var ghost = RaidFixture();
                ghost.Replay.mapPath = path;
                Assert.AreEqual(RecordRaid.Issue.Map, RecordRaid.Check(ghost));
                foreach (string code in new[] { "ru", "en" })
                {
                    LocalizationService.SetLanguage(code, savePreference: false);
                    string name = RecordFilters.BoardTitle(path, "wrong");
                    StringAssert.Contains(code == "ru" ? russian : english, name);
                    StringAssert.Contains(code == "ru" ? "Архив" : "Archive", name);
                    StringAssert.DoesNotContain("wrong", name);
                }

                filter.Scenario = 1;
                filter.Difficulty = 2;
                foreach (int selected in new[] { id, RecordFilters.Archive, RecordFilters.Any, RecordFilters.Other,
                    RecordFilters.Active, 0, id == RecordFilters.Paris ? RecordFilters.Berlin : RecordFilters.Paris })
                {
                    filter.Map = selected;
                    bool match = selected == id || selected == RecordFilters.Archive || selected == RecordFilters.Any;
                    Assert.AreEqual(match, filter.Matches(local));
                    Assert.AreEqual(match, filter.Matches(cloud));
                }
                filter.Map = id;
                filter.Difficulty = 1;
                Assert.IsFalse(filter.Matches(local));
                Assert.IsFalse(filter.Matches(cloud));
                filter.Difficulty = RecordFilters.Any;
                filter.Scenario = RecordFilters.Archive;
                Assert.IsFalse(filter.Matches(cloud));
                cloud.ruleCode = 0;
                Assert.IsTrue(filter.Matches(cloud));
                filter.Reset();
                Assert.IsTrue(filter.Matches(local));
                Assert.IsTrue(filter.Matches(cloud));
            }
            finally { LocalizationService.SetLanguage(language, savePreference: false); }
        }

        [Test]
        public void UnknownBoardsNeverEnterTheOfficialArchiveOrCurrentMapSelection()
        {
            var filter = new RecordFilters();
            foreach (string path in new[] { null, "", "custom", "CityHighways/Maps/paris-copy", GameSetup.TutorialMap })
            {
                var record = new SocialCloud.RecordInfo { mapPath = path, mode = "classic", ruleCode = 1 };
                Assert.IsFalse(RecordRaid.SupportsMap(path));
                filter.Map = RecordFilters.Archive;
                Assert.IsFalse(filter.Matches(record));
                filter.Map = RecordFilters.Active;
                Assert.IsFalse(filter.Matches(record));
                filter.Map = RecordFilters.Other;
                Assert.IsTrue(filter.Matches(record));
            }
            foreach (var map in GameSetup.Maps)
            {
                var record = new SocialCloud.RecordInfo { mapPath = map.Path, mode = "classic", ruleCode = 1 };
                Assert.IsTrue(RecordRaid.SupportsMap(map.Path));
                filter.Map = RecordFilters.Archive;
                Assert.IsFalse(filter.Matches(record));
                filter.Map = RecordFilters.Active;
                Assert.IsTrue(filter.Matches(record));
            }
        }

        [Test]
        public void LegacyRecordsDoNotInheritDefaultRulesOrTheReplacementMap()
        {
            var record = new SocialCloud.RecordInfo { mode = "classic", mapPath = GameSetup.RetiredBerlin };
            var filter = new RecordFilters();
            Assert.IsTrue(filter.Matches(record));
            filter.Scenario = 0;
            Assert.IsFalse(filter.Matches(record));
            filter.Scenario = RecordFilters.Archive;
            Assert.IsTrue(filter.Matches(record));
            for (int i = 0; i < GameSetup.Maps.Length; i++)
            {
                filter.Map = i;
                Assert.IsFalse(filter.Matches(record));
            }
            filter.Map = RecordFilters.Archive;
            Assert.IsTrue(filter.Matches(record));
            record.ruleCode = 1;
            Assert.IsFalse(filter.Matches(record));
            filter.Reset();
            Assert.IsTrue(filter.Matches(record));
            foreach (int bad in new[] { -1, 2, 3, int.MaxValue })
            {
                record.ruleCode = bad;
                Assert.IsFalse(filter.Matches(record));
            }
            filter.SelectMode("coop");
            filter.Difficulty = 2;
            filter.SelectMode("classic");
            Assert.AreEqual(RecordFilters.Any, filter.Difficulty);
        }

        [Test]
        public void ClubOwnerUsesTheAccountEvenWhenTwoPlayersShareAName()
        {
            var record = new SocialCloud.RecordInfo { name = "Alex", playerId = "22" };
            Assert.IsFalse(RecordFilters.IsMine(record, "11"));
            Assert.IsTrue(RecordFilters.IsMine(record, "22"));
            record.name = "Renamed";
            Assert.IsTrue(RecordFilters.IsMine(record, "22"));
            record.playerId = "";
            Assert.IsFalse(RecordFilters.IsMine(record, ""));
            Assert.IsFalse(RecordFilters.IsMine(null, "22"));
        }

        [Test]
        public void BestVictoryIsSelectedBeforeComparingScoresAndSeparatelyForEachTier()
        {
            Replays.Entry Make(int score, bool won, int difficulty) => new Replays.Entry
            {
                author = "Sam", mode = "coop", mapPath = "A", scenarioCode = 1, authorScore = score,
                won = won, coopDifficulty = difficulty
            };
            var entries = new[] { Make(90, false, 1), Make(68, true, 1), Make(70, true, 1),
                Make(50, true, 2), Make(150, true, 3), null };
            var all = RecordFilters.LocalLeaders(entries, false);
            var wins = RecordFilters.LocalLeaders(entries, true);
            Assert.AreEqual(2, all.Count);
            Assert.AreEqual(2, wins.Count);
            Assert.AreSame(entries[0], all.Find(e => e.coopDifficulty == 1));
            Assert.AreSame(entries[2], wins.Find(e => e.coopDifficulty == 1));
            Assert.AreSame(entries[3], wins.Find(e => e.coopDifficulty == 2));
        }

        [Test]
        public void LearningRecommendationPrioritizesReadyMatchesAndSkipsUnlockedModes()
        {
            var owner = new PlayerProfile();
            Assert.AreEqual(GameMode.Magnate, ModeAccess.Recommended(owner));
            ModeAccess.Solve(owner, GameMode.Classic, 1);
            Assert.AreEqual(GameMode.Classic, ModeAccess.Recommended(owner));
            Assert.AreEqual(1, LearningSteps.TaskNumber(owner, GameMode.Classic));
            ModeAccess.Solve(owner, GameMode.Coop, 0);
            ModeAccess.Solve(owner, GameMode.Coop, 1);
            Assert.AreEqual(GameMode.Coop, ModeAccess.Recommended(owner));
            Assert.IsFalse(ModeAccess.Finish(owner, GameMode.Coop, false));
            Assert.AreEqual(2, ModeAccess.Progress(owner, GameMode.Coop));
            Assert.IsTrue(ModeAccess.Finish(owner, GameMode.Coop, true));
            Assert.AreEqual(GameMode.Classic, ModeAccess.Recommended(owner));
            ModeAccess.Solve(owner, GameMode.Classic, 0);
            ModeAccess.Finish(owner, GameMode.Classic, false);
            Assert.AreEqual(GameMode.Magnate, ModeAccess.Recommended(owner));
            ModeAccess.Solve(owner, GameMode.Magnate, 0);
            ModeAccess.Solve(owner, GameMode.Magnate, 1);
            ModeAccess.Finish(owner, GameMode.Magnate, false);
            Assert.IsNull(ModeAccess.Recommended(owner));
            Assert.AreEqual(GameMode.Magnate, ModeAccess.Recommended(new PlayerProfile()));
        }

        [TestCase(GameMode.Magnate, 0)]
        [TestCase(GameMode.Classic, 1)]
        [TestCase(GameMode.Coop, 0)]
        public void LearningStepsAndBookResumeTheMissingExercise(GameMode mode, int completed)
        {
            var owner = new PlayerProfile();
            ModeAccess.Solve(owner, mode, completed);
            var practice = new BookPractice(owner);
            practice.Select(mode, completed);
            Assert.AreEqual(PlayerBookView.LessonPage(mode), practice.Resume(mode));
            Assert.AreEqual(1 - completed, practice.Current(mode).Scenario);
            var steps = LearningSteps.Build(owner, mode);
            Assert.AreEqual(3, steps.childCount);
            StringAssert.StartsWith("✓", steps.Q<Label>("learning-step-" + completed).text);
            Assert.AreEqual(Theme.Gold, steps.Q<Label>("learning-step-" + (1 - completed)).style.color.value);
            Assert.IsFalse(practice.Trained(mode));
            Assert.IsFalse(ModeAccess.Ready(owner, mode));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SetupKeepsCitizenPortraitSeparateFromRole(bool cooperative)
        {
            var setup = new GameSetup { magnate = false, cooperative = cooperative };
            setup.players.Add(new PlayerSlot("Owner", false));
            var seat = MainMenuView.PlayerCard(setup, 0, _ => { }, _ => { }, PixelCitizen.Find("builder"), _ => { });
            var portrait = seat.Q<Button>("seat-citizen-0");
            Assert.IsNotNull(portrait);
            Assert.IsTrue(string.IsNullOrEmpty(portrait.text));
            Assert.IsNotNull(portrait.Q<CitizenPortrait>());
            var name = seat.Q<TextField>("seat-name-0");
            Assert.AreSame(name.parent, portrait.parent);
            Assert.AreEqual(name.parent.IndexOf(name) - 1, name.parent.IndexOf(portrait));
            Assert.AreEqual(36, portrait.style.width.value.value);
            Assert.IsNotNull(seat.Q("seat-owner"));
            Assert.IsNotEmpty(portrait.tooltip);
            Assert.IsNotNull(seat.Q<Button>("seat-character-0").Q<CharacterIcon>());
        }

        [Test]
        public void ResourceCardsClearLabelsAndCountsOnConcealment()
        {
            var card = new CardView(78, 108, true);
            foreach (CityHighways.Core.Resource resource in System.Enum.GetValues(typeof(CityHighways.Core.Resource)))
            {
                card.Set(resource, 18, true);
                Assert.AreEqual(resource, card.Resource);
                var labels = card.Query<Label>().ToList();
                Assert.IsTrue(labels.Exists(label => label.text == Palette.CardTitle(resource)));
                Assert.IsTrue(labels.Exists(label => label.text == "18"));
                card.ShowBack();
                Assert.IsNull(card.Resource);
                Assert.IsTrue(labels.TrueForAll(label => string.IsNullOrEmpty(label.text)));
                card.Set(resource);
                Assert.IsFalse(labels.Exists(label => label.text == "18"));
                card.Set(null);
                Assert.IsNull(card.Resource);
                Assert.IsTrue(labels.TrueForAll(label => string.IsNullOrEmpty(label.text)));
            }
        }

        [TestCase(GameMode.Classic)]
        [TestCase(GameMode.Coop)]
        [TestCase(GameMode.Magnate)]
        public void MatchRulesStartWithForwardNavigationAndNoModeSwitch(GameMode mode)
        {
            var config = new CityHighways.Core.GameConfig();
            if (mode == GameMode.Coop) config = config.MakeCooperative();
            var root = MenuRulesPage.BuildForGame(config, () => { }, mode);
            Assert.IsNull(root.Q<VisualElement>("rules-mode-tabs"));
            Assert.IsNotNull(root.Q<Button>("gamepad-rules-next"));
            Assert.IsNull(root.Q<Button>("gamepad-rules-previous"));
            Assert.IsNotNull(root.Q<VisualElement>("gamepad-rules-section-0"));
        }

        [Test]
        public void GreetingPreviewDoesNotOverwriteProfileUntilConfirmed()
        {
            var profile = new PlayerProfile { pixelCitizen = "builder", citizenGreeting = "bow", wallet = 20 };
            Assert.AreEqual("bow", MenuProfilePage.GreetingChoice(profile, null));
            Assert.AreEqual("bow", MenuProfilePage.GreetingChoice(profile, "unknown"));
            Assert.AreEqual("off", MenuProfilePage.GreetingChoice(profile, "off"));
            Assert.AreEqual("heart", MenuProfilePage.GreetingChoice(profile, "heart"));
            Assert.AreEqual("bow", profile.citizenGreeting);
            Assert.IsNull(Profiles.SetGreeting(profile, "salute", () => true));
            Assert.IsNotNull(Profiles.SetGreeting(profile, "heart", () => false));
            Assert.AreEqual("salute", PixelCitizen.Greeting(profile));
            Assert.IsNull(Profiles.SetGreeting(profile, "heart", () => true));
            Assert.AreEqual("heart", MenuProfilePage.GreetingChoice(profile, null));
            Assert.AreEqual("builder", profile.pixelCitizen);
            Assert.AreEqual(20, profile.wallet);
        }

        [Test]
        public void EachGreetingHasItsOwnFramesAndInvalidFramesFallBack()
        {
            var look = PixelCitizen.Find("builder").WithAccessory("lantern");
            var used = new System.Collections.Generic.HashSet<int>();
            foreach (var key in PixelCitizen.Greetings)
            {
                if (key == "off") continue;
                var frames = new System.Collections.Generic.HashSet<int>();
                for (int tick = 0; tick < 12; tick++)
                {
                    int frame = PixelCitizen.GreetingFrame(key, (tick + .5f) / 10f, false);
                    if (frame < -1) frames.Add(frame);
                }
                Assert.AreEqual(3, frames.Count);
                foreach (int frame in frames) Assert.IsTrue(used.Add(frame));
            }
            Assert.AreEqual(PixelCitizen.GreetingPoseCount, used.Count);
            Assert.AreSame(look.Pixels(-1), look.PortraitPixels(-2 - used.Count));
            Assert.AreSame(look.Pixels(-1), look.PortraitPixels(int.MinValue));
        }

        [Test]
        public void RecentResultsUseDisjointWindowsAndWideTotals()
        {
            var games = new System.Collections.Generic.List<(GameStat game, PlayerStat me)>();
            Assert.AreEqual(0, StatsView.Recent(games, 5, 0).count);
            foreach (int total in new[] { -30, -10, 0, int.MaxValue, int.MaxValue })
                games.Add((new GameStat(), new PlayerStat { total = total, winner = total > 0 }));
            var latest = StatsView.Recent(games, 2, 0);
            var prior = StatsView.Recent(games, 2, 2);
            Assert.AreEqual(2, latest.wins);
            Assert.AreEqual((double)int.MaxValue, latest.average);
            Assert.AreEqual(-5d, prior.average);
            Assert.AreEqual(0, prior.wins);
            Assert.AreEqual(1, StatsView.Recent(games, 2, 4).count);
            Assert.AreEqual(0, StatsView.Recent(games, 2, 7).count);
        }

        [Test]
        public void CollectionDistinguishesOwnedMissingAndEquipped()
        {
            Assert.IsTrue(MenuProfilePage.InventoryMatches(MenuProfilePage.InventoryState.All, false, false));
            Assert.IsTrue(MenuProfilePage.InventoryMatches(MenuProfilePage.InventoryState.Missing, false, false));
            Assert.IsFalse(MenuProfilePage.InventoryMatches(MenuProfilePage.InventoryState.Missing, true, false));
            Assert.IsTrue(MenuProfilePage.InventoryMatches(MenuProfilePage.InventoryState.Owned, true, false));
            Assert.IsFalse(MenuProfilePage.InventoryMatches(MenuProfilePage.InventoryState.Equipped, true, false));
            Assert.IsTrue(MenuProfilePage.InventoryMatches(MenuProfilePage.InventoryState.Equipped, true, true));
        }

        [Test]
        public void ItemOddsFollowCaseFallbackAndExcludeNonCandidates()
        {
            var kind = new ContainerKind { Odds = new[] { 0, 40, 35, 25 } };
            var a = new LootItem { Id = "a", Value = 1 };
            var b = new LootItem { Id = "b", Value = 1 };
            var pool = new System.Collections.Generic.List<LootItem> { a, b };
            var weights = Containers.EffectiveOdds(pool, kind);
            Assert.AreEqual(100, weights[(int)a.Level]);
            Assert.AreEqual(50d, Containers.DropPercent(weights, a, pool));
            pool.Remove(b);
            Assert.AreEqual(100d, Containers.DropPercent(weights, a, pool));
            Assert.AreEqual(0d, Containers.DropPercent(weights, b, pool));
            pool.Clear();
            Assert.AreEqual(0d, Containers.DropPercent(weights, a, pool));
            CollectionAssert.AreEqual(new[] { 0, 40, 35, 25 }, kind.Odds);
        }

        [Test]
        public void InvitationPasteAcceptsOnlySingleValuesAndValidPorts()
        {
            Assert.IsTrue(MenuInvitation.TryValue("  AbCD23\r\n", 8, false, out var code));
            Assert.AreEqual("AbCD23", code);
            foreach (string value in new[] { "", "CODE TEST", "123456789", "https://test", "code\n123" })
                Assert.IsFalse(MenuInvitation.TryValue(value, 8, false, out _), value);
            foreach (string value in new[] { "127.0.0.1", "192.168.1.1:27777", "host.local:65535", "HOST:1" })
                Assert.IsTrue(MenuInvitation.TryValue(value, 64, true, out _), value);
            foreach (string value in new[] { " ", ":80", "host:0", "host:65536", "host:foo",
                "host:", "host:1:2", "http://host", "a b", "host\nsecret", "host/path" })
                Assert.IsFalse(MenuInvitation.TryValue(value, 64, true, out _), value);
        }

        [Test]
        public void ClubDirectoryNeverOffersInvalidOrFullEntries()
        {
            Assert.IsFalse(MenuClubPage.HasVacancy(-1));
            Assert.IsTrue(MenuClubPage.HasVacancy(1));
            Assert.IsTrue(MenuClubPage.HasVacancy(29));
            Assert.IsFalse(MenuClubPage.HasVacancy(30));
            Assert.IsFalse(MenuClubPage.HasVacancy(31));
        }

        [Test]
        public void SettingsHistoryPreservesSoundAndQualityAndBranchesAfterUndo()
        {
            var history = new MenuSettingsPage.ChangeHistory();
            Assert.IsFalse(history.Move(false));
            Assert.IsFalse(history.Move(true));
            history.Record(("start", true, 3));
            history.Record(("start", true, 3));
            Assert.IsFalse(history.CanUndo);
            history.Record(("start", false, 3));
            history.Record(("preset", false, 1));
            Assert.IsTrue(history.Move(false));
            Assert.AreEqual(("start", false, 3), history.Current);
            Assert.IsTrue(history.Move(true));
            Assert.AreEqual(("preset", false, 1), history.Current);
            Assert.IsTrue(history.Move(false));
            history.Record(("adjusted", false, 2));
            Assert.IsFalse(history.CanRedo);
            Assert.IsTrue(history.Move(false));
            Assert.IsTrue(history.Move(false));
            Assert.AreEqual(("start", true, 3), history.Current);
            Assert.IsFalse(history.CanUndo);
        }

        [Test]
        public void SettingsHistoryCapsUndoDepthAndResetsAfterOutsideChanges()
        {
            var history = new MenuSettingsPage.ChangeHistory();
            for (int i = 0; i <= 25; i++) history.Record((i.ToString(), true, 2));
            int changes = 0;
            while (history.Move(false)) changes++;
            Assert.AreEqual(20, changes);
            Assert.AreEqual("5", history.Current.json);
            history.Record(("5", true, 2), external: true);
            Assert.IsTrue(history.CanRedo);
            history.Record(("outside", false, 1), external: true);
            Assert.IsFalse(history.CanRedo);
            Assert.IsFalse(history.CanUndo);
        }

        [Test]
        public void LobbyCapacityExcludesUnusableRooms()
        {
            Assert.AreEqual(0, MenuOnlinePage.FreeSeats(null, 1, 4));
            Assert.AreEqual(0, MenuOnlinePage.FreeSeats(" ", 1, 4));
            Assert.AreEqual(0, MenuOnlinePage.FreeSeats("room", -1, 4));
            Assert.AreEqual(0, MenuOnlinePage.FreeSeats("room", 4, 4));
            Assert.AreEqual(0, MenuOnlinePage.FreeSeats("room", 7, 4));
            Assert.AreEqual(3, MenuOnlinePage.FreeSeats("room", 1, 4));
        }

        [Test]
        public void RecordFiltersKeepClassicAndCoopSeparate()
        {
            Assert.IsTrue(MenuClubPage.MatchesRecordMode("", "coop"));
            Assert.IsTrue(MenuClubPage.MatchesRecordMode("classic", "classic"));
            Assert.IsFalse(MenuClubPage.MatchesRecordMode("coop", "classic"));
            Assert.IsFalse(MenuClubPage.MatchesRecordMode("classic", "coop"));
        }

        [Test]
        public void DistrictHitTestScalesAndRejectsOutsideCoordinates()
        {
            Assert.AreEqual(-1, MenuProfilePage.DistrictPlot(0, 0));
            Assert.AreEqual(-1, MenuProfilePage.DistrictPlot(-1, 320));
            Assert.AreEqual(-1, MenuProfilePage.DistrictPlot(float.NaN, 320));
            Assert.AreEqual(0, MenuProfilePage.DistrictPlot(79.9f, 320));
            Assert.AreEqual(1, MenuProfilePage.DistrictPlot(80, 320));
            Assert.AreEqual(2, MenuProfilePage.DistrictPlot(330, 660));
            Assert.AreEqual(3, MenuProfilePage.DistrictPlot(659, 660));
            Assert.AreEqual(-1, MenuProfilePage.DistrictPlot(660, 660));
        }

        [Test]
        public void WeatherMotionSettingsOverrideOnlyWeather()
        {
            foreach (bool reduced in new[] { false, true })
            foreach (int mode in new[] { -1, 0, 1, 2, 99 })
            {
                var display = new DisplaySettings { reducedMotion = reduced, menuTrafficMode = 2,
                    menuWeather = "outfit", menuWeatherMotion = mode };
                var preview = new MainMenuView.SceneryOptions(display);
                Assert.AreEqual(mode == 1 || mode == 2 ? mode : 0, preview.WeatherMotion);
                Assert.AreEqual(mode == 1 || (mode != 2 && !reduced), DisplaySettings.WeatherMoves(mode, reduced));
                preview.WeatherMotion = 1;
                Assert.AreEqual(mode, display.menuWeatherMotion);
                preview.CopyTo(display);
                Assert.IsTrue(DisplaySettings.WeatherMoves(display.menuWeatherMotion, reduced));
                Assert.AreEqual(reduced, display.reducedMotion);
                Assert.AreEqual("outfit", display.menuWeather);
                Assert.IsTrue(display.PauseMenuTraffic);
            }
        }

        [Test]
        public void AllOutfitSeasonsFallAndWrapOnBothSurfaces()
        {
            foreach (string key in new[] { "rain", "snow", "autumn" })
            {
                var look = PixelCitizen.Find("builder").SeasonalLook(key);
                string weather = MenuHighwayOverlay.WeatherFor("outfit", look);
                Assert.AreEqual(key, weather);
                float t = MenuHighwayOverlay.AdvanceWeather(0, .24f, true, weather);
                for (int i = 0; i < 80; i++)
                {
                    var p = MenuHighwayOverlay.Particle(i, 1280, 720, 0, weather);
                    var q = MenuHighwayOverlay.Particle(i, 1280, 720, t, weather);
                    float dy = Mathf.Repeat(q.y - p.y, 720);
                    Assert.IsTrue(dy > 0 && dy < 150);
                    var a = MenuProfilePage.WeatherPoint(i, 220, 0, weather);
                    var b = MenuProfilePage.WeatherPoint(i, 220, t, weather);
                    int delta = (b.y - a.y + 78) % 78;
                    Assert.IsTrue(delta > 0 && delta < 32);
                }
            }
        }

        [Test]
        public void WeatherClockIgnoresInvalidFramesAndClearSkies()
        {
            foreach (float dt in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, 0, -2 })
                Assert.AreEqual(12, MenuHighwayOverlay.AdvanceWeather(12, dt, true, "snow"));
            Assert.AreEqual(12, MenuHighwayOverlay.AdvanceWeather(12, .5f, false, "rain"));
            Assert.AreEqual(12, MenuHighwayOverlay.AdvanceWeather(12, .5f, true, "clear"));
            Assert.AreEqual(12.5f, MenuHighwayOverlay.AdvanceWeather(12, .5f, true, "rain"));
        }

        [Test]
        public void DistrictCarsReturnOnlyAfterClearingTheEdge()
        {
            Assert.AreEqual(16, MenuProfilePage.DistrictCar(16, 0));
            Assert.AreEqual(48, MenuProfilePage.DistrictCar(16, 1));
            Assert.AreEqual(-16, MenuProfilePage.DistrictCar(0, 10));
            Assert.AreEqual(0, MenuProfilePage.DistrictCar(0, 10.5f));
        }

        [Test]
        public void PinnedOneGameGoalWinsUntilCompletedThenFallsBack()
        {
            var profile = new PlayerProfile { pinnedAchievement = "single" };
            var single = new Achievement { Id = "single", Reward = 1 };
            var near = new Achievement { Id = "near", Progress = _ => 9, Target = 10, Reward = 50 };
            var choices = new[] { near, single };
            Assert.AreSame(single, MenuProfilePage.NextGoal(profile, choices));
            profile.achievements.Add("single");
            Assert.AreSame(near, MenuProfilePage.NextGoal(profile, choices));
            profile.pinnedAchievement = "gone";
            Assert.AreSame(near, MenuProfilePage.NextGoal(profile, choices));
        }

        [Test]
        public void GoalSaveRejectsUnavailableIdsAndRollsBackOnFailure()
        {
            var p = new PlayerProfile { wallet = 25, citizenGoal = "astronaut" };
            Assert.IsFalse(Profiles.SetAchievementGoal(p, "unknown", () => true));
            Assert.IsTrue(Profiles.SetAchievementGoal(p, "first_win", () => true));
            Assert.IsFalse(Profiles.SetAchievementGoal(p, "first_contract", () => false));
            Assert.AreEqual("first_win", p.pinnedAchievement);
            Assert.AreEqual("astronaut", p.citizenGoal);
            Assert.AreEqual(25, p.wallet);
            Assert.IsTrue(Profiles.SetAchievementGoal(p, null, () => true));
            Assert.IsNull(p.pinnedAchievement);
            p.achievements.Add("first_win");
            Assert.IsFalse(Profiles.SetAchievementGoal(p, "first_win", () => true));
            p.cloudBanned = true;
            Assert.IsFalse(Profiles.SetAchievementGoal(p, "first_contract", () => true));
        }

        [Test]
        public void AnimatedOutfitWeatherRepaintsWithPausedTrafficAndReducedMotion()
        {
            bool before = Ui.ReducedMotion;
            try
            {
                Ui.ReducedMotion = true;
                var road = new MenuHighwayOverlay { Citizen = PixelCitizen.Find("builder").SeasonalLook("snow"),
                    Weather = "outfit", WeatherMotion = 1 };
                road.Tick(.5f, true);
                Assert.AreEqual(.5f, road.WeatherTime);
                Assert.AreEqual(0, road.TrafficTime);
                road.WeatherMotion = 0;
                road.Tick(.5f, true);
                Assert.AreEqual(.5f, road.WeatherTime);
                Assert.IsFalse(road.WeatherMoving);
                Ui.ReducedMotion = false;
                road.Tick(.5f, true);
                Assert.AreEqual(1, road.WeatherTime);
                road.Citizen = PixelCitizen.Find("builder").WithAccessory("phones");
                road.Tick(.5f, true);
                Assert.AreEqual(1, road.WeatherTime);
            }
            finally { Ui.ReducedMotion = before; }
        }

        [Test]
        public void MenuWeatherFollowsEquippedAccessoryOnlyInOutfitMode()
        {
            foreach (var item in PixelCitizen.All)
            {
                foreach (string key in MenuProfilePage.StreetWeather)
                {
                    var look = item.SeasonalLook(key);
                    Assert.AreEqual(key, MenuHighwayOverlay.WeatherFor("outfit", look));
                    Assert.AreEqual("rain", MenuHighwayOverlay.WeatherFor("rain", look));
                    Assert.AreEqual("clear", MenuHighwayOverlay.WeatherFor("invalid", look));
                }
                Assert.AreEqual("clear", MenuHighwayOverlay.WeatherFor("outfit", item.WithAccessory("phones")));
            }
            Assert.AreEqual("clear", MenuHighwayOverlay.WeatherFor("outfit", null));
        }

        [Test]
        public void WeatherPreviewCyclesWithoutWritingUntilApply()
        {
            var source = new DisplaySettings { menuWeather = null };
            var preview = new MainMenuView.SceneryOptions(source);
            Assert.AreEqual("clear", preview.Weather);
            foreach (string key in new[] { "rain", "snow", "autumn", "outfit", "clear" })
            {
                preview.NextWeather();
                Assert.AreEqual(key, preview.Weather);
                Assert.IsNull(source.menuWeather);
            }
            preview.NextWeather();
            preview.CopyTo(source);
            Assert.AreEqual("rain", source.menuWeather);
            Assert.AreEqual("rain", new MainMenuView.SceneryOptions(source).Weather);
            preview.Weather = "unknown";
            preview.CopyTo(source);
            Assert.AreEqual("clear", source.menuWeather);
        }

        [Test]
        public void MenuParticlesStayOnScreenAndPauseDeterministically()
        {
            foreach (var size in new[] { (800, 600), (1920, 1080), (3440, 1440) })
            foreach (string kind in new[] { "rain", "snow", "autumn" })
            for (int i = 0; i < 520; i++)
            {
                var point = MenuHighwayOverlay.Particle(i, size.Item1, size.Item2, 19.25f, kind);
                Assert.AreEqual(point, MenuHighwayOverlay.Particle(i, size.Item1, size.Item2, 19.25f, kind));
                Assert.GreaterOrEqual(point.x, 0f);
                Assert.GreaterOrEqual(point.y, 0f);
                Assert.Less(point.x, (float)size.Item1);
                Assert.Less(point.y, (float)size.Item2);
            }
        }

        [Test]
        public void SeasonalLooksWorkForEveryCharacterWithoutBuying()
        {
            var profile = new PlayerProfile { pixelCitizen = "builder", wallet = 99 };
            foreach (var item in PixelCitizen.All)
            {
                var old = item.Painted("ice").WithAccessory("flag");
                Assert.AreSame(old, old.SeasonalLook("clear"));
                Assert.AreSame(old, old.SeasonalLook("unknown"));
                Assert.AreEqual("amber+hood", old.SeasonalLook("rain").StyleKey);
                Assert.AreEqual("plum+beanie", old.SeasonalLook("snow").StyleKey);
                Assert.AreEqual("lagoon+leaf", old.SeasonalLook("autumn").StyleKey);
                foreach (string key in MenuProfilePage.StreetWeather)
                {
                    var next = old.SeasonalLook(key);
                    Assert.AreEqual(old.Id, next.Id);
                    Assert.AreEqual(old.Available(profile), next.Available(profile));
                }
            }
            Assert.AreEqual(99, profile.wallet);
            Assert.AreEqual("builder", profile.pixelCitizen);
        }

        [Test]
        public void WeatherParticlesStayInsideSceneAndRepeatForPausedTime()
        {
            foreach (string key in new[] { "rain", "snow", "autumn" })
            foreach (int width in new[] { 1, 80, 320, 960 })
            for (int seed = 0; seed < 100; seed++)
            {
                var point = MenuProfilePage.WeatherPoint(seed, width, 15.3f, key);
                Assert.AreEqual(point, MenuProfilePage.WeatherPoint(seed, width, 15.3f, key));
                Assert.That(point.x, Is.InRange(0, width - 1));
                Assert.That(point.y, Is.InRange(0, 77));
            }
        }

        [Test]
        public void QuickStylePreservesCitizenWalletAndPresets()
        {
            var p = new PlayerProfile { pixelCitizen = "builder", wallet = 67 };
            p.citizenPresets.Add("builder/ice");
            foreach (var gear in PixelCitizen.CaseGear) p.owned.Add(PixelCitizen.GearId(gear));
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < PixelCitizen.Looks.Length; i++)
            {
                var old = PixelCitizen.Selected(p);
                var choice = old.TryLook(i);
                Assert.IsTrue(seen.Add(choice.StyleKey));
                Assert.IsTrue(MainMenuView.QuickMatch(p, choice, -1, 3,
                    MenuSearchBar.Terms(choice.AccessoryTitle), i));
                Assert.IsFalse(MainMenuView.QuickMatch(p, choice, -1, 0, new string[0], i));
                Assert.IsNull(MainMenuView.ApplyQuickStyle(p, old, i, choice, () => true));
                Assert.AreSame(choice, PixelCitizen.Selected(p));
                Assert.AreEqual("builder", p.pixelCitizen);
                Assert.AreEqual(67, p.wallet);
                Assert.AreEqual("builder/ice", p.citizenPresets[0]);
            }
            Assert.AreEqual(16, seen.Count);
        }

        [Test]
        public void QuickStyleRejectsStaleLockedAndMismatchedChoices()
        {
            var p = new PlayerProfile { pixelCitizen = "student", wallet = 150 };
            var old = PixelCitizen.Selected(p);
            var robot = PixelCitizen.Find("robot");
            int writes = 0;
            bool Save() { writes++; return true; }
            Assert.IsNotNull(MainMenuView.ApplyQuickStyle(p, old, 0, robot.TryLook(0), Save));
            Assert.IsNotNull(MainMenuView.ApplyQuickStyle(p, old, 1, old.TryLook(0), Save));
            Assert.IsNotNull(MainMenuView.ApplyQuickStyle(p, old, -1, old, Save));
            p.pixelCitizen = "builder";
            Assert.IsNotNull(MainMenuView.ApplyQuickStyle(p, old, 0, old.TryLook(0), Save));
            Assert.AreEqual(0, writes);
            Assert.AreEqual(150, p.wallet);
            Assert.AreEqual("builder", p.pixelCitizen);
        }

        [Test]
        public void QuickStyleFailedSaveRestoresExactLook()
        {
            var p = new PlayerProfile { pixelCitizen = "courier" };
            p.citizenPaints.Add("courier/ice+phones");
            p.owned.Add(PixelCitizen.GearId("camera"));
            var old = PixelCitizen.Selected(p);
            Assert.AreEqual("ice+phones", old.StyleKey);
            int writes = 0;
            Assert.IsNotNull(MainMenuView.ApplyQuickStyle(p, old, 6, old.TryLook(6), () => { writes++; return false; }));
            Assert.AreEqual(1, writes);
            Assert.AreSame(old, PixelCitizen.Selected(p));
        }

        [Test]
        public void StreetPreviewTurnsAndGreetsWithinThePavement()
        {
            foreach (float width in new[] { 48f, 160f, 640f, 1300f })
            {
                bool left = false, right = false, greeted = false;
                for (int i = 0; i < 250; i++)
                {
                    var p = MenuProfilePage.StreetPose(width, i * .1f, false);
                    Assert.GreaterOrEqual(p.center, 11.99f);
                    Assert.LessOrEqual(p.center, width - 11.99f);
                    if (p.greeting >= 0)
                    {
                        Assert.AreEqual(width - 16f, p.center, .01f);
                        Assert.Less(p.greeting, PixelCitizen.GreetingDuration);
                        greeted = true;
                    }
                    else if (p.reverse) left = true;
                    else right = true;
                }
                Assert.IsTrue(left && right && greeted);
            }
        }

        [Test]
        public void StreetPreviewHonorsPauseAndTinyLayouts()
        {
            foreach (float t in new[] { 0f, .5f, 5f, 39f })
            {
                var frozen = MenuProfilePage.StreetPose(240, t, true);
                var tiny = MenuProfilePage.StreetPose(20, t, false);
                Assert.IsTrue(frozen.still && tiny.still);
                Assert.AreEqual(120f, frozen.center);
                Assert.AreEqual(10f, tiny.center);
                Assert.AreEqual(-1f, frozen.greeting);
                Assert.AreEqual(-1f, tiny.greeting);
            }
        }

        [Test]
        public void NewsCanCombineCharacterStoriesAndBookmarks()
        {
            var state = new MainMenuView.ArchiveFilter { Characters = true, Query = "город" };
            Assert.IsFalse(state.Accepts("menu.news.highways", true));
            Assert.IsTrue(state.Accepts("menu.news.city_team", false));
            state.Pinned = true;
            Assert.IsFalse(state.Accepts("menu.news.city_team", false));
            Assert.IsTrue(state.Accepts("menu.news.street_preview", true));
            state.Characters = false;
            Assert.IsTrue(state.Accepts("menu.news.highways", true));
            Assert.AreEqual("город", state.Query);
        }

        [Test]
        public void CityTeamHasDistinctCharactersAndUnlocks()
        {
            var profile = new PlayerProfile { wallet = 100 };
            var team = new System.Collections.Generic.HashSet<string>();
            foreach (string id in PixelCitizen.CityTeam)
            {
                var look = PixelCitizen.Find(id);
                Assert.IsTrue(team.Add(id));
                Assert.AreEqual(id, look.Id);
                Assert.IsFalse(look.Available(profile));
                Assert.IsTrue(look.CaseOnly);
                Assert.IsTrue(MenuProfilePage.MatchesFilter(look, profile, 6));
                Assert.IsFalse(MenuProfilePage.MatchesFilter(look, profile, 5));
                Assert.IsFalse(MenuProfilePage.MatchesFilter(look, profile, 3));
                Assert.IsFalse(MenuProfilePage.MatchesFilter(look, profile, 2));
                Assert.IsFalse(look.GoalReady(profile));
                Assert.IsTrue(look.Painted("ice").WithAccessory("hood").CaseOnly);
            }
            Assert.AreEqual(5, team.Count);
            Assert.AreEqual(5, System.Array.FindAll(PixelCitizen.All, c => c.CaseOnly).Length);
        }

        [Test]
        public void StyleSetsReplaceBothPartsWithoutChangingIdentityOrAccess()
        {
            var profile = new PlayerProfile { wallet = 100, pixelCitizen = "builder" };
            foreach (var citizen in PixelCitizen.All)
            {
                var source = citizen.Painted("lagoon").WithAccessory("flag");
                var styles = new System.Collections.Generic.HashSet<string>();
                for (int i = 0; i < PixelCitizen.Looks.Length; i++)
                {
                    var look = source.TryLook(i);
                    Assert.IsTrue(styles.Add(look.StyleKey));
                    Assert.AreEqual(PixelCitizen.Looks[i].paint, look.ColorKey);
                    Assert.AreEqual(PixelCitizen.Looks[i].gear, look.AccessoryKey);
                    Assert.AreSame(look, citizen.TryLook(i));
                    Assert.AreEqual(citizen.Id, look.Id);
                    Assert.AreEqual(citizen.Available(profile), look.Available(profile));
                    Assert.AreEqual(citizen.Price, look.Price);
                }
                Assert.AreSame(source, source.TryLook(-1));
                Assert.AreSame(source, source.TryLook(PixelCitizen.Looks.Length));
                Assert.AreEqual("lagoon+flag", source.StyleKey);
            }
            Assert.AreEqual(100, profile.wallet);
            Assert.AreEqual("builder", profile.pixelCitizen);
        }

        [Test]
        public void BulletinSearchMatchesDatesAndTextAcrossFields()
        {
            bool Match(string query, bool saved, bool only) => MainMenuView.MatchesBulletin(
                "Город приветствует", "Жест героя", "Выберите поклон или взмах", "24.12.2026",
                MenuSearchBar.Terms(query), saved, only);
            Assert.IsTrue(Match("  ГОРОД   24.12   поклон ", false, false));
            Assert.IsTrue(Match("жест взмах", true, true));
            Assert.IsTrue(Match("", false, false));
            Assert.IsFalse(Match("город", false, true));
            Assert.IsFalse(Match("город 25.12", true, true));
            Assert.IsFalse(Match("abc", false, false));
        }

        [Test]
        public void CollectionTracksCoverAllNonStarterCharactersOnce()
        {
            var profile = new PlayerProfile();
            var levels = MenuProfilePage.ProgressTrack(profile, false);
            var shop = MenuProfilePage.ProgressTrack(profile, true);
            var ids = new System.Collections.Generic.HashSet<string>();
            int last = 0;
            foreach (var look in levels)
            {
                Assert.Greater(look.Level, 1);
                Assert.AreEqual(0, look.Price);
                Assert.GreaterOrEqual(look.Level, last);
                last = look.Level;
                Assert.IsTrue(ids.Add(look.Id));
            }
            last = 0;
            foreach (var look in shop)
            {
                Assert.Greater(look.Price, 0);
                Assert.GreaterOrEqual(look.Price, last);
                last = look.Price;
                Assert.IsTrue(ids.Add(look.Id));
            }
            foreach (var look in PixelCitizen.All)
                Assert.AreEqual(look.Price > 0 || look.Level > 1, ids.Contains(look.Id));
        }

        [Test]
        public void CollectionProgressUsesBalanceWithoutAutoPurchasing()
        {
            var p = new PlayerProfile { wallet = 25, games = 5, pixelCitizen = "builder" };
            var shop = MenuProfilePage.ProgressTrack(p, true);
            Assert.AreEqual("skater", shop[0].Id);
            Assert.AreEqual(0, shop[0].GoalCost - shop[0].GoalProgress(p));
            Assert.IsFalse(shop[0].Available(p));
            Assert.AreEqual(25, p.wallet);
            Assert.AreEqual("builder", p.pixelCitizen);
            Assert.AreEqual("surveyor", MenuProfilePage.ProgressTrack(p, false)[0].Id);
            Assert.IsNull(Profiles.ChooseCitizen(p, "skater", true, () => true));
            shop = MenuProfilePage.ProgressTrack(p, true);
            Assert.AreEqual("musician", shop[0].Id);
            Assert.AreEqual("skater", shop[shop.Length - 1].Id);
            Assert.AreEqual(30, shop[0].GoalCost - shop[0].GoalProgress(p));
        }

        [Test]
        public void GreetingPreferenceIsIndependentOfEquipmentAndWallet()
        {
            var profile = new PlayerProfile { wallet = 25, pixelCitizen = "builder" };
            Assert.AreEqual("wave", PixelCitizen.Greeting(profile));
            Assert.IsNull(Profiles.SetGreeting(profile, "bow", () => true));
            Assert.IsNotNull(Profiles.SetGreeting(profile, "cheer", () => false));
            Assert.AreEqual("bow", PixelCitizen.Greeting(profile));
            Assert.IsNotNull(Profiles.SetGreeting(profile, "bad", () => true));
            Assert.AreEqual("builder", profile.pixelCitizen);
            Assert.AreEqual(25, profile.wallet);
            Assert.IsEmpty(profile.owned);
            Assert.IsNull(Profiles.ChooseCitizen(profile, "student", false, () => true, "ice", "lantern"));
            Assert.AreEqual("bow", PixelCitizen.Greeting(profile));
            Assert.IsNull(Profiles.SetGreeting(profile, "off", () => true));
            Assert.AreEqual("off", PixelCitizen.Greeting(profile));
            profile.cloudBanned = true;
            Assert.IsNotNull(Profiles.SetGreeting(profile, "wave", () => true));
            Assert.AreEqual("off", PixelCitizen.Greeting(profile));
            Assert.AreEqual("wave", PixelCitizen.Greeting(new PlayerProfile { citizenGreeting = "old" }));
        }

        [Test]
        public void GreetingTimelinesReturnToRestAndHonorReducedMotion()
        {
            var poses = new System.Collections.Generic.HashSet<int>();
            foreach (string key in PixelCitizen.Greetings)
            {
                Assert.AreEqual(-1, PixelCitizen.GreetingFrame(key, 0, false));
                Assert.AreEqual(-1, PixelCitizen.GreetingFrame(key, PixelCitizen.GreetingDuration, false));
                Assert.AreEqual(-1, PixelCitizen.GreetingFrame(key, float.NaN, false));
                Assert.AreEqual(-1, PixelCitizen.GreetingFrame(key, float.PositiveInfinity, false));
                for (int i = 0; i < 120; i++)
                {
                    Assert.AreEqual(-1, PixelCitizen.GreetingFrame(key, i / 100f, true));
                    int frame = PixelCitizen.GreetingFrame(key, i / 100f, false);
                    if (key == "off") Assert.AreEqual(-1, frame);
                    if (frame < -1) poses.Add(frame);
                }
            }
            Assert.AreEqual(15, poses.Count);
            Assert.AreEqual(-1, PixelCitizen.GreetingFrame("unknown", .4f, false));
        }

        [Test]
        public void EveryGreetingFitsEveryAccessoryAndLeavesTheWalkFramesUntouched()
        {
            foreach (var item in PixelCitizen.All)
            foreach (var paint in PixelCitizen.Colors)
            foreach (string gear in PixelCitizen.Accessories)
            {
                var look = item.Painted(paint.key).WithAccessory(gear);
                var rest = look.Pixels(-1);
                var walk = look.Pixels(0);
                for (int pose = -2; pose >= -1 - PixelCitizen.GreetingPoseCount; pose--)
                {
                    var image = look.PortraitPixels(pose);
                    Assert.AreEqual(PixelCitizen.Width * PixelCitizen.Height, image.Length);
                    Assert.AreSame(image, look.PortraitPixels(pose));
                    Assert.IsFalse(System.Linq.Enumerable.SequenceEqual(rest, image), look.StyleKey);
                }
                Assert.AreSame(rest, look.PortraitPixels(-1));
                Assert.AreSame(walk, look.PortraitPixels(PixelCitizen.Frames));
            }
        }

        [Test]
        public void SidewalkGesturesOnlyPlayAtRest()
        {
            int waves = 0;
            bool playing = false;
            float last = -1;
            var path = new HomePromenade(1920, 1080, 385);
            for (int i = 0; i < 5400; i++)
            {
                var pose = MenuHighwayOverlay.SampleWalk(path.Center, path.Width, path.Unit, i / 60f, default, false);
                float center = pose.center, time = pose.greeting;
                bool still = pose.still, reverse = pose.reverse;
                if (time >= 0)
                {
                    Assert.IsTrue(still);
                    Assert.IsFalse(reverse);
                    Assert.Less(time, PixelCitizen.GreetingDuration + .001f);
                    if (!playing) waves++;
                    else Assert.AreEqual(last, center, .001f);
                }
                last = center;
                playing = time >= 0;
            }
            Assert.That(waves, Is.InRange(2, 5));
        }

        [Test]
        public void AccessoryFramesFitTheCityAtlasAndAreCached()
        {
            foreach (var item in PixelCitizen.All)
            foreach (var color in PixelCitizen.Colors)
            {
                var painted = item.Painted(color.key);
                foreach (string gear in PixelCitizen.Accessories)
                {
                    var look = painted.WithAccessory(gear);
                    Assert.AreSame(look, item.WithAccessory(gear).Painted(color.key));
                    Assert.AreSame(painted, look.WithAccessory("none"));
                    Assert.AreEqual(painted.Price, look.Price);
                    Assert.AreEqual(painted.Level, look.Level);
                    for (int step = -1; step < PixelCitizen.Frames; step++)
                    {
                        var frame = look.Pixels(step);
                        Assert.AreEqual(PixelCitizen.Width * PixelCitizen.Height, frame.Length);
                        Assert.AreSame(frame, look.Pixels(step));
                        if (gear != "none") Assert.IsFalse(System.Linq.Enumerable.SequenceEqual(frame, painted.Pixels(step)));
                    }
                }
            }
        }

        [Test]
        public void OldColorAndPresetTokensRemainCompatible()
        {
            var p = new PlayerProfile { pixelCitizen = "builder" };
            p.citizenPaints.Add("builder/ice");
            p.citizenPresets.Add("builder/plum");
            var old = PixelCitizen.Selected(p);
            Assert.AreEqual("ice", old.ColorKey);
            Assert.AreEqual("none", old.AccessoryKey);
            var preset = PixelCitizen.Preset(p, 0);
            Assert.AreEqual("plum", preset.StyleKey);
            Assert.IsNull(Profiles.ChooseCitizen(p, "builder", false, () => true, accessory: "flag"));
            Assert.AreEqual("ice+flag", PixelCitizen.Selected(p).StyleKey);
            Assert.IsNull(Profiles.WearCitizenPreset(p, 0, preset, () => true));
            Assert.AreSame(preset, PixelCitizen.Selected(p));
            CollectionAssert.AreEqual(new[] { "builder/plum" }, p.citizenPaints);
        }

        [Test]
        public void GearAndColorRoundTripAcrossSlotsAndProfiles()
        {
            var p = new PlayerProfile { wallet = 25 };
            var look = PixelCitizen.Find("skater").Painted("sunset").WithAccessory("scarf");
            Assert.IsNotNull(Profiles.ChooseCitizen(p, "skater", false, () => true, "sunset", "scarf"));
            Assert.IsNull(Profiles.ChooseCitizen(p, "skater", true, () => true, "sunset", "scarf"));
            Assert.AreSame(look, PixelCitizen.Selected(p));
            Assert.IsNull(Profiles.SaveCitizenPreset(p, 1, null, look, () => true));
            Assert.IsNull(Profiles.ChooseCitizen(p, "skater", false, () => true, "forest"));
            Assert.AreEqual("forest+scarf", PixelCitizen.Selected(p).StyleKey);
            Assert.IsNull(Profiles.ChooseCitizen(p, "skater", false, () => true, accessory: "case"));
            Assert.AreEqual("forest+case", PixelCitizen.Selected(p).StyleKey);
            Assert.IsNull(Profiles.WearCitizenPreset(p, 1, look, () => true));
            Assert.AreSame(look, PixelCitizen.Selected(p));
            Assert.AreEqual(0, p.wallet);
            Assert.AreEqual(1, p.history.Count);
            Assert.IsNull(PixelCitizen.Preset(new PlayerProfile(), 1));
            Assert.IsTrue(MainMenuView.QuickMatch(p, look, 1, 2, MenuSearchBar.Terms(look.AccessoryTitle)));
        }

        [Test]
        public void InvalidOrFailedGearChangesDoNotSpendOrOverwrite()
        {
            var p = new PlayerProfile { wallet = 100 };
            Assert.IsNotNull(Profiles.ChooseCitizen(p, "robot", true, () => true, "ice", "broken"));
            Assert.IsNotNull(Profiles.ChooseCitizen(p, "robot", true, () => false, "plum", "lantern"));
            Assert.AreEqual(100, p.wallet);
            Assert.IsEmpty(p.owned);
            Assert.IsNull(Profiles.ChooseCitizen(p, "builder", false, () => true, "ice", "lantern"));
            Assert.IsNotNull(Profiles.ChooseCitizen(p, "builder", false, () => false, "original", "none"));
            Assert.AreEqual("ice+lantern", PixelCitizen.Selected(p).StyleKey);
            p.citizenPresets.AddRange(new[] { "builder/ice+unknown", "builder/ice+", "builder/ice+case+flag" });
            for (int i = 0; i < 3; i++) Assert.IsNull(PixelCitizen.Preset(p, i));
        }

        [Test]
        public void QuickLookSearchCombinesColorWithUnlockedFavoritesAndSlots()
        {
            var p = new PlayerProfile();
            var item = PixelCitizen.Find("student").Painted("ice");
            var words = MenuSearchBar.Terms(item.OutfitLabel.ToUpperInvariant());
            Assert.IsTrue(MainMenuView.QuickMatch(p, item, 0, 0, words));
            Assert.IsFalse(MainMenuView.QuickMatch(p, item.Painted("forest"), 0, 0, words));
            Assert.IsFalse(MainMenuView.QuickMatch(p, item, 0, 1, words));
            p.favoriteCitizens.Add(item.Id);
            Assert.IsTrue(MainMenuView.QuickMatch(p, item, 0, 1, words));
            Assert.IsTrue(MainMenuView.QuickMatch(p, item, 0, 2, words));
            Assert.IsFalse(MainMenuView.QuickMatch(p, item, -1, 2, words));
            Assert.IsFalse(MainMenuView.QuickMatch(p, PixelCitizen.Find("robot"), 1, 0, new string[0]));
        }

        [Test]
        public void PresetPreservesExactColorWithoutEquipping()
        {
            var p = new PlayerProfile { wallet = 25, pixelCitizen = "builder", citizenPresets = null };
            var look = PixelCitizen.Find("student").Painted("ice");
            Assert.IsNull(Profiles.SaveCitizenPreset(p, 2, null, look, () => true));
            Assert.AreSame(look, PixelCitizen.Preset(p, 2));
            Assert.IsNull(PixelCitizen.Preset(p, 1));
            Assert.AreEqual("builder", p.pixelCitizen);
            Assert.AreEqual("original", PixelCitizen.Find("student").Saved(p).ColorKey);
            Assert.IsNull(Profiles.ChooseCitizen(p, "student", false, () => true, "forest"));
            Assert.AreSame(look, PixelCitizen.Preset(p, 2));
            Assert.IsNull(Profiles.WearCitizenPreset(p, 2, look, () => true));
            Assert.AreSame(look, PixelCitizen.Selected(p));
            Assert.AreEqual(25, p.wallet);
            Assert.IsEmpty(p.owned);
        }

        [Test]
        public void PresetsRejectLockedCorruptAndStaleLooks()
        {
            var p = new PlayerProfile { wallet = 100 };
            var paid = PixelCitizen.Find("robot");
            var free = PixelCitizen.Find("builder");
            p.citizenPresets.AddRange(new[] { "robot/ice", "builder/missing", "gone", "student/ice" });
            for (int i = -1; i < 5; i++) Assert.IsNull(PixelCitizen.Preset(p, i));
            Assert.IsNotNull(Profiles.SaveCitizenPreset(p, 0, null, paid, () => true));
            Assert.IsNotNull(Profiles.SaveCitizenPreset(p, 3, null, free, () => true));
            Assert.IsNotNull(Profiles.WearCitizenPreset(p, 0, paid.Painted("ice"), () => true));
            Assert.IsNull(Profiles.SaveCitizenPreset(p, 1, null, free, () => true));
            Assert.IsNotNull(Profiles.SaveCitizenPreset(p, 1, null, free.Painted("ice"), () => true));
            Assert.IsNotNull(Profiles.WearCitizenPreset(p, 1, free.Painted("ice"), () => true));
            Assert.AreSame(free, PixelCitizen.Preset(p, 1));
            Assert.AreEqual(100, p.wallet);
            Assert.IsEmpty(p.owned);
        }

        [Test]
        public void PresetRollbackKeepsOtherSlotsAndActiveColor()
        {
            var p = new PlayerProfile();
            var a = PixelCitizen.Find("courier").Painted("plum");
            var b = a.Painted("forest");
            Assert.IsNull(Profiles.SaveCitizenPreset(p, 0, null, a, () => true));
            Assert.IsNull(Profiles.SaveCitizenPreset(p, 1, null, b, () => true));
            Assert.IsNull(Profiles.WearCitizenPreset(p, 0, a, () => true));
            Assert.IsNotNull(Profiles.WearCitizenPreset(p, 1, b, () => false));
            Assert.AreSame(a, PixelCitizen.Selected(p));
            Assert.IsNotNull(Profiles.SaveCitizenPreset(p, 0, a, b, () => false));
            Assert.IsNotNull(Profiles.SaveCitizenPreset(p, 1, b, null, () => false));
            Assert.AreSame(a, PixelCitizen.Preset(p, 0));
            Assert.AreSame(b, PixelCitizen.Preset(p, 1));
            Assert.IsNull(Profiles.SaveCitizenPreset(p, 0, a, null, () => true));
            Assert.IsNull(PixelCitizen.Preset(p, 0));
            Assert.AreSame(a, PixelCitizen.Selected(p));
            Assert.AreSame(b, PixelCitizen.Preset(p, 1));
            Assert.IsNull(PixelCitizen.Preset(new PlayerProfile(), 1));
        }

        [Test]
        public void PresetCannotBypassLostOwnershipOrCloudBan()
        {
            var p = new PlayerProfile();
            var paid = PixelCitizen.Find("robot");
            p.owned.Add(paid.Ownership);
            Assert.IsNull(Profiles.SaveCitizenPreset(p, 0, null, paid, () => true));
            p.cloudBanned = true;
            Assert.IsNotNull(Profiles.WearCitizenPreset(p, 0, paid, () => true));
            Assert.IsNotNull(Profiles.SaveCitizenPreset(p, 0, paid, null, () => true));
            p.cloudBanned = false;
            p.owned.Clear();
            Assert.IsNull(PixelCitizen.Preset(p, 0));
            Assert.IsNotNull(Profiles.WearCitizenPreset(p, 0, paid, () => true));
        }

        [Test]
        public void GoalDoesNotPurchaseAndFollowsWallet()
        {
            var p = new PlayerProfile { wallet = 24, pixelCitizen = "builder" };
            Assert.IsNull(Profiles.SetCitizenGoal(p, "skater", () => true));
            var item = PixelCitizen.Goal(p);
            Assert.AreEqual(24, item.GoalProgress(p));
            Assert.IsFalse(item.GoalReady(p));
            p.wallet = 50;
            Assert.IsTrue(item.GoalReady(p));
            Assert.AreEqual(25, item.GoalProgress(p));
            Assert.IsFalse(item.Available(p));
            Assert.AreEqual("builder", p.pixelCitizen);
            p.wallet = 10;
            Assert.IsFalse(item.GoalReady(p));
            Assert.IsNull(Profiles.SetCitizenGoal(p, null, () => true));
            Assert.IsNull(PixelCitizen.Goal(p));
            Assert.AreEqual(10, p.wallet);
        }

        [Test]
        public void GoalSurvivesFailedPurchaseAndClearsAfterSuccess()
        {
            var p = new PlayerProfile { wallet = 25 };
            Assert.IsNull(Profiles.SetCitizenGoal(p, "skater", () => true));
            Assert.IsNotNull(Profiles.SetCitizenGoal(p, "captain", () => false));
            Assert.IsNotNull(Profiles.ChooseCitizen(p, "skater", true, () => false, "plum"));
            Assert.AreEqual("skater", p.citizenGoal);
            Assert.AreEqual(25, p.wallet);
            Assert.IsNull(Profiles.ChooseCitizen(p, "skater", true, () => true, "plum"));
            Assert.IsNull(p.citizenGoal);
            Assert.AreEqual(0, p.wallet);
            Assert.AreEqual("plum", PixelCitizen.Selected(p).ColorKey);
            Assert.IsNotNull(Profiles.SetCitizenGoal(p, "skater", () => true));
        }

        [Test]
        public void LevelGoalUnlocksWithoutEquipping()
        {
            var p = new PlayerProfile { games = 4, pixelCitizen = "builder" };
            Assert.IsNull(Profiles.SetCitizenGoal(p, "driver", () => true));
            var item = PixelCitizen.Goal(p);
            Assert.AreEqual(80, item.GoalProgress(p));
            Assert.AreEqual(100, item.GoalCost);
            Assert.IsFalse(item.GoalReady(p));
            p.games++;
            Assert.IsTrue(item.GoalReady(p));
            Assert.AreEqual("builder", PixelCitizen.Selected(p).Id);
            Assert.IsNull(Profiles.ChooseCitizen(p, "driver", false, () => true));
            Assert.IsNull(PixelCitizen.Goal(p));
        }

        [Test]
        public void GoalIsScopedToItsProfileAndRejectsBadIds()
        {
            var p = new PlayerProfile { citizenGoal = "unknown" };
            var other = new PlayerProfile();
            Assert.IsNull(PixelCitizen.Goal(p));
            Assert.IsNotNull(Profiles.SetCitizenGoal(p, "unknown", () => true));
            Assert.IsNotNull(Profiles.SetCitizenGoal(p, "builder", () => true));
            Assert.IsNull(Profiles.SetCitizenGoal(p, "diver", () => true));
            Assert.IsNull(PixelCitizen.Goal(other));
            p.cloudBanned = true;
            Assert.IsNotNull(Profiles.SetCitizenGoal(p, null, () => true));
            Assert.AreEqual("diver", p.citizenGoal);
        }

        [Test]
        public void FavoritesNeverUnlockOrCharge()
        {
            var p = new PlayerProfile { wallet = 100, pixelCitizen = "builder" };
            Assert.IsNull(Profiles.SetCitizenFavorite(p, "astronaut", true, () => true));
            Assert.IsNull(Profiles.SetCitizenFavorite(p, "astronaut", true, () => false));
            Assert.IsNotNull(Profiles.SetCitizenFavorite(p, "unknown", true, () => true));
            Assert.AreEqual(100, p.wallet);
            Assert.AreEqual("builder", p.pixelCitizen);
            Assert.IsFalse(PixelCitizen.Find("astronaut").Available(p));
            Assert.IsTrue(MenuProfilePage.MatchesFilter(PixelCitizen.Find("astronaut"), p, 4));
            CollectionAssert.AreEqual(new[] { "astronaut" }, p.favoriteCitizens);
            Assert.IsNull(Profiles.SetCitizenFavorite(p, "astronaut", false, () => true));
            Assert.AreEqual(0, p.favoriteCitizens.Count);
        }

        [Test]
        public void FailedFavoriteRestoresOldSave()
        {
            var p = new PlayerProfile { favoriteCitizens = null };
            Assert.IsNotNull(Profiles.SetCitizenFavorite(p, "diver", true, () => false));
            Assert.IsNull(p.favoriteCitizens);
            Assert.IsNull(Profiles.SetCitizenFavorite(p, "diver", true, () => true));
            Assert.IsNotNull(Profiles.SetCitizenFavorite(p, "diver", false, () => false));
            CollectionAssert.AreEqual(new[] { "diver" }, p.favoriteCitizens);
            p.cloudBanned = true;
            Assert.IsNotNull(Profiles.SetCitizenFavorite(p, "diver", false, () => true));
        }

        [Test]
        public void SetupListsUnlockedStarsFirstWithTheirColors()
        {
            var p = new PlayerProfile();
            p.favoriteCitizens.AddRange(new[] { "robot", "gardener", "gardener", "lost", "mayor" });
            Assert.IsNull(Profiles.ChooseCitizen(p, "gardener", false, () => true, "forest"));
            var choices = new System.Collections.Generic.List<PixelCitizen>(PixelCitizen.QuickChoices(p));
            Assert.AreEqual(4, choices.Count);
            Assert.AreEqual("gardener", choices[0].Id);
            Assert.AreEqual("forest", choices[0].ColorKey);
            Assert.AreEqual("builder", choices[1].Id);
            Assert.IsTrue(choices.TrueForAll(c => c.Available(p)));
        }

        [Test]
        public void AffordableFilterExcludesOwnedAndLevelRewards()
        {
            var p = new PlayerProfile { wallet = 29 };
            var musician = PixelCitizen.Find("musician");
            Assert.IsFalse(MenuProfilePage.MatchesFilter(musician, p, 5));
            p.wallet = 30;
            Assert.IsTrue(MenuProfilePage.MatchesFilter(musician, p, 5));
            Assert.IsFalse(MenuProfilePage.MatchesFilter(PixelCitizen.Find("captain"), p, 5));
            Assert.IsNull(Profiles.ChooseCitizen(p, musician.Id, true, () => true));
            p.wallet = 100;
            Assert.IsFalse(MenuProfilePage.MatchesFilter(musician, p, 5));
            Assert.IsTrue(MenuProfilePage.MatchesFilter(musician, p, 1));
        }

        [Test]
        public void LevelGoalsUseActualXpThresholds()
        {
            var p = new PlayerProfile { games = 4 };
            Assert.AreEqual(20, PixelCitizen.Find("driver").RemainingXp(p));
            p.games++;
            Assert.AreEqual(0, PixelCitizen.Find("driver").RemainingXp(p));
            for (int level = 2; level <= 12; level++)
            {
                int xp = ProfileLevel.StartXp(level);
                Assert.AreEqual(level - 1, ProfileLevel.Of(xp - 1, out _, out _));
                Assert.AreEqual(level, ProfileLevel.Of(xp, out _, out _));
            }
        }

        [Test]
        public void AllCitizenVariantsHaveUniqueFrontSprites()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var item in PixelCitizen.All)
            foreach (var color in PixelCitizen.Colors)
            {
                var painted = item.Painted(color.key);
                var bytes = new System.Collections.Generic.List<byte>();
                foreach (var pixel in painted.Pixels(-1))
                {
                    bytes.Add(pixel.r);
                    bytes.Add(pixel.g);
                    bytes.Add(pixel.b);
                    bytes.Add(pixel.a);
                }
                Assert.IsTrue(seen.Add(System.Convert.ToBase64String(bytes.ToArray())), item.Id + "/" + color.key);
            }
            Assert.AreEqual(PixelCitizen.All.Length * PixelCitizen.Colors.Length, seen.Count);
        }

        [Test]
        public void ColorsFollowEachCitizenAndNeverChargeTwice()
        {
            var p = new PlayerProfile { wallet = 25 };
            Assert.IsNull(Profiles.ChooseCitizen(p, "skater", true, () => true, "forest"));
            Assert.AreEqual(0, p.wallet);
            Assert.IsNull(Profiles.ChooseCitizen(p, "builder", false, () => true, "ice"));
            Assert.AreEqual("ice", PixelCitizen.Selected(p).ColorKey);
            Assert.IsNull(Profiles.ChooseCitizen(p, "skater", false, () => true));
            Assert.AreEqual("forest", PixelCitizen.Selected(p).ColorKey);
            Assert.IsNull(Profiles.ChooseCitizen(p, "skater", false, () => true, "original"));
            CollectionAssert.AreEqual(new[] { "builder/ice" }, p.citizenPaints);
            Assert.AreEqual(0, p.wallet);
            Assert.AreEqual(1, p.owned.Count);
        }

        [Test]
        public void ProfileSnapshotRetainsColorAfterAnotherSelection()
        {
            var p = new PlayerProfile();
            Assert.IsNull(Profiles.ChooseCitizen(p, "builder", false, () => true, "forest"));
            var snapshot = ProfileAppearance.FromProfile(p);
            Assert.IsNull(Profiles.ChooseCitizen(p, "builder", false, () => true, "ice"));
            Assert.AreEqual("forest", snapshot.Citizen.ColorKey);
            Assert.AreEqual("ice", ProfileAppearance.FromProfile(p).Citizen.ColorKey);
        }

        [Test]
        public void FailedRecolorOrPurchaseKeepsPreviousPaint()
        {
            var p = new PlayerProfile { wallet = 25, citizenPaints = null };
            Assert.AreEqual("original", PixelCitizen.Selected(p).ColorKey);
            Assert.IsNull(Profiles.ChooseCitizen(p, "builder", false, () => true, "plum"));
            Assert.IsNotNull(Profiles.ChooseCitizen(p, "builder", false, () => false, "ice"));
            Assert.IsNotNull(Profiles.ChooseCitizen(p, "skater", false, () => true, "lagoon"));
            Assert.IsNotNull(Profiles.ChooseCitizen(p, "skater", true, () => false, "lagoon"));
            Assert.IsNotNull(Profiles.ChooseCitizen(p, "skater", true, () => true, "unknown"));
            Assert.AreEqual(25, p.wallet);
            Assert.AreEqual(0, p.owned.Count);
            Assert.AreEqual("builder", p.pixelCitizen);
            Assert.AreEqual("plum", PixelCitizen.Selected(p).ColorKey);
            CollectionAssert.AreEqual(new[] { "builder/plum" }, p.citizenPaints);
        }

        [Test]
        public void PaintVariantsReuseFramesAndKeepUnlockRules()
        {
            foreach (var item in PixelCitizen.All)
            foreach (var color in PixelCitizen.Colors)
            {
                var painted = item.Painted(color.key);
                Assert.AreSame(painted, item.Painted(color.key));
                Assert.AreSame(item, painted.Painted("missing"));
                Assert.AreEqual(color.key, painted.ColorKey);
                Assert.AreEqual(item.Price, painted.Price);
                Assert.AreEqual(item.Level, painted.Level);
                Assert.AreEqual(item.Ownership, painted.Ownership);
                Assert.AreSame(painted.Pixels(0), painted.Pixels(0));
            }
        }

        [Test]
        public void MissionFiltersSeparateProgressFromSearch()
        {
            var unlocked = CampaignMenuPolicy.MissionState.Available;
            var locked = CampaignMenuPolicy.MissionState.Locked;
            var finished = CampaignMenuPolicy.MissionState.Completed;
            bool Match(MainMenuView.MissionFilter filter, CampaignMenuPolicy.MissionState state, int medal,
                string query = "") => MainMenuView.MatchesMission(filter, state, medal,
                    "02 Amsterdam Через каналы Across the canals Кооператив", MenuSearchBar.Terms(query));

            Assert.IsTrue(Match(MainMenuView.MissionFilter.All, locked, 0, "  КАНАЛЫ    amsterdam "));
            Assert.IsFalse(Match(MainMenuView.MissionFilter.All, finished, 2, "каналы Москва"));
            Assert.IsTrue(Match(MainMenuView.MissionFilter.Playable, unlocked, 0));
            Assert.IsTrue(Match(MainMenuView.MissionFilter.Playable, finished, 3));
            Assert.IsFalse(Match(MainMenuView.MissionFilter.Playable, locked, 0));
            Assert.IsTrue(Match(MainMenuView.MissionFilter.Locked, locked, 0, "02"));
            Assert.IsFalse(Match(MainMenuView.MissionFilter.Locked, unlocked, 0));
            Assert.IsFalse(Match(MainMenuView.MissionFilter.Improve, unlocked, 0));
            Assert.IsFalse(Match(MainMenuView.MissionFilter.Improve, locked, 0));
            Assert.IsFalse(Match(MainMenuView.MissionFilter.Improve, finished, 3));
            Assert.IsTrue(Match(MainMenuView.MissionFilter.Improve, finished, 2, "Across AMSTERDAM"));
            Assert.IsTrue(Match(MainMenuView.MissionFilter.Improve, finished, 1));
            Assert.IsFalse(Match((MainMenuView.MissionFilter)100, finished, 1));
        }

        [Test]
        public void DailySummaryIgnoresMissingScoresButIncludesZeroAndKeepsNewestTie()
        {
            var empty = MainMenuView.WeekSummary(null);
            Assert.AreEqual(0, empty.played);
            Assert.AreEqual(-1, empty.bestIndex);
            var results = MainMenuView.WeekSummary(new int?[] { null, -1, 0, null, 0, -5, null });
            Assert.AreEqual(4, results.played);
            Assert.AreEqual(2, results.bestIndex);
            Assert.AreEqual(-6L, results.total);
            var negative = MainMenuView.WeekSummary(new int?[] { null, -100, -11 });
            Assert.AreEqual(2, negative.bestIndex);
            var large = MainMenuView.WeekSummary(new int?[] { int.MaxValue, int.MaxValue, null });
            Assert.AreEqual(2L * int.MaxValue, large.total);
            Assert.AreEqual(0, large.bestIndex);
        }

        [Test]
        public void BookReferenceOnlyExistsForModeChapters()
        {
            foreach (GameMode mode in new[] { GameMode.Classic, GameMode.Coop, GameMode.Magnate })
                Assert.AreEqual(mode, PlayerBookView.ChapterMode(PlayerBookView.LessonPage(mode)));
            Assert.IsNull(PlayerBookView.ChapterMode(-1));
            Assert.IsNull(PlayerBookView.ChapterMode(0));
            Assert.IsNull(PlayerBookView.ChapterMode(PlayerBookView.PageCount - 1));
            Assert.IsNull(PlayerBookView.ChapterMode(PlayerBookView.PageCount));
        }

        [Test]
        public void TutorialDeckMaintainsSelectedCardAcrossWidthAndProfileChanges()
        {
            var cards = new VisualElement();
            var deck = new MainMenuView.TutorialDeck(cards);
            var classic = new VisualElement { userData = GameMode.Classic };
            var coop = new VisualElement { userData = GameMode.Coop };
            var magnate = new VisualElement { userData = GameMode.Magnate };
            cards.Add(classic);
            cards.Add(coop);
            cards.Add(magnate);
            deck.Update(true, false, false, true);
            deck.Resize(939);
            Assert.IsTrue(deck.Compact);
            Assert.AreEqual(GameMode.Classic, deck.Selected);
            Assert.AreEqual(DisplayStyle.Flex, classic.style.display.value);
            Assert.AreEqual(DisplayStyle.None, coop.style.display.value);
            deck.Select(GameMode.Coop);
            Assert.AreEqual(DisplayStyle.Flex, coop.style.display.value);
            Assert.AreEqual(DisplayStyle.None, classic.style.display.value);
            deck.Resize(940);
            Assert.IsFalse(deck.Compact);
            Assert.AreEqual(DisplayStyle.Flex, classic.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, magnate.style.display.value);
            deck.Resize(720);
            Assert.AreEqual(GameMode.Coop, deck.Selected);
            Assert.AreSame(coop, cards[1]);
            deck.Update(false, false, false, true);
            Assert.AreEqual(GameMode.Magnate, deck.Selected);
            Assert.AreEqual(DisplayStyle.None, coop.style.display.value);
        }

        [Test]
        public void MenuSizingUsesPanelUnitsAndKeepsHomeCentered()
        {
            foreach (var (w, h) in new[] { (1280, 720), (1280, 800), (1920, 1080), (2560, 1080), (3440, 1440) })
            foreach (float factor in new[] { 1f, 1.25f, 1.5f })
            {
                float width = w / factor;
                float host = MenuViewport.PageWidth(width, false);
                Assert.LessOrEqual(host, width * .96f);
                Assert.LessOrEqual(host, 1380f);
                Assert.AreEqual(System.Math.Min(host, 1120f), MenuViewport.PageWidth(width, true));
                float players = MenuViewport.PlayerHeight(h / factor - 170, 530);
                Assert.That(players, Is.InRange(360f, 530f));
            }
            Assert.AreEqual(1380f, MenuViewport.PageWidth(3440, false));
            Assert.AreEqual(1120f, MenuViewport.PageWidth(float.NaN, true));
            Assert.AreEqual(530f, MenuViewport.PlayerHeight(float.NaN, 530));
            Assert.AreEqual(450f, MenuViewport.PlayerHeight(460, 530));
        }

        [Test]
        public void StackingHonorsThemedWidthsAndExactGaps()
        {
            foreach (float sidebar in new[] { 240f, 312f, 420f, 520f })
            {
                float boundary = sidebar + 540 + 14;
                Assert.IsTrue(MenuViewport.Stack(boundary - .1f, sidebar, 540, 14));
                Assert.IsFalse(MenuViewport.Stack(boundary, sidebar, 540, 14));
                Assert.IsFalse(MenuViewport.Stack(boundary + 1, sidebar, 540, 14));
            }
            Assert.IsFalse(MenuViewport.Stack(0, 360, 500, 10));
        }

        [Test]
        public void VisitorsStayOutsideFooterAndUseDisjointRotations()
        {
            foreach (var (w, h) in new[] { (800, 600), (1280, 720), (1280, 800), (1920, 1080), (3440, 1440) })
            foreach (float news in new[] { 360f, 410f })
            {
                var path = new HomePromenade(w, h, news);
                float margin = HomePromenade.GuestLane(path.Width);
                float unit = path.RearUnit;
                Assert.Less(margin * 2, path.Width);
                int seen = 0;
                for (int tick = 0; tick < 2400; tick++)
                for (int side = 0; side < 2; side++)
                {
                    int slot = MenuHighwayOverlay.VisitorPose(side, 5, margin, unit, tick / 5f, false,
                        out float x, out _, out float greet);
                    if (slot < 0) continue;
                    Assert.Less(slot, 5);
                    Assert.AreEqual(side, slot % 2);
                    Assert.LessOrEqual(x + unit * PixelCitizen.Width * .5f, margin - 10);
                    Assert.Less(greet, PixelCitizen.GreetingDuration);
                    seen |= 1 << slot;
                }
                Assert.AreEqual(w < 1280 ? 0 : 31, seen);
            }
        }

        [Test]
        public void ReducedVisitorsStandStillAndMissingSlotsStayEmpty()
        {
            for (int count = 0; count <= 5; count++)
            for (int side = 0; side <= 1; side++)
            {
                int first = MenuHighwayOverlay.VisitorPose(side, count, 200, 3, 0, true,
                    out float start, out bool flipped, out float greeting);
                int later = MenuHighwayOverlay.VisitorPose(side, count, 200, 3, 120, true,
                    out float end, out bool facing, out float pose);
                Assert.AreEqual(count > side ? side : -1, first);
                Assert.AreEqual(first, later);
                Assert.AreEqual(start, end);
                Assert.AreEqual(flipped, facing);
                Assert.AreEqual(-1f, greeting);
                Assert.AreEqual(-1f, pose);
            }
            Assert.AreEqual(-1, MenuHighwayOverlay.VisitorPose(0, 5, 65, 2, 0, false, out _, out _, out _));
            Assert.IsFalse(HomePromenade.FitsGuests(0, 2));
        }

        [Test]
        public void WalkerTargetAvoidsBothCornersAtAllSpeeds()
        {
            foreach (var (w, h) in new[] { (420, 820), (800, 600), (1280, 720), (1280, 800),
                (1440, 768), (1920, 1080), (2560, 1080), (3440, 1440) })
            foreach (float news in new[] { 360f, 410f })
            foreach (int pace in new[] { 0, 1, 2 })
            {
                var path = new HomePromenade(w, h, news);
                var options = new WalkOptions(pace, 0, false);
                Assert.AreEqual(path.Left, (18 + 480) * path.Scale, .01f);
                Assert.AreEqual(w - (news + 18) * path.Scale, path.Right, .01f);
                float half = path.Unit * 8;
                float travel = path.Width - 2 * half - 16;
                float duration = MenuHighwayOverlay.Crossing(travel, options);
                float min = w, max = 0;
                for (int i = 0; i <= 150; i++)
                {
                    var p = MenuHighwayOverlay.SampleWalk(path.Center, path.Width, path.Unit,
                        (duration * 2 + 1.75f) * i / 150, options, false);
                    float x = path.Left + path.Scale * path.ButtonLeft(p.center);
                    float end = x + path.Scale * HomePromenade.TargetWidth;
                    Assert.GreaterOrEqual(x, path.Left - .01f);
                    Assert.LessOrEqual(end, path.Right + .01f);
                    Assert.LessOrEqual(x, p.center - half + .01f);
                    Assert.GreaterOrEqual(end, p.center + half - .01f);
                    min = System.Math.Min(min, p.center);
                    max = System.Math.Max(max, p.center);
                }
                Assert.AreEqual(path.Left + half + 8, min, .02f);
                Assert.AreEqual(path.Right - half - 8, max, .02f);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void SecondaryMenuPagesUsePaceAndStopToGreetEvenWithTrafficPaused(int pace)
        {
            bool before = Ui.ReducedMotion;
            try
            {
                Ui.ReducedMotion = false;
                var options = new WalkOptions(pace, 0, true);
                var road = new MenuHighwayOverlay { Walk = options, BetweenCards = false };
                float crossing = MenuHighwayOverlay.Crossing(800 - PixelCitizen.Width * 2 - 16, options);
                road.Tick(1, true);
                Assert.AreEqual(400 + 80 * options.Speed, road.StreetPosition(800, 2).center, .01f);
                road.Tick(crossing * .5f - 1 + .3f, true);
                var pose = road.StreetPosition(800, 2);
                Assert.IsTrue(pose.still);
                Assert.AreEqual(.3f, pose.greeting, .01f);
                road.Tick(PixelCitizen.GreetingDuration, true);
                Assert.IsTrue(road.StreetPosition(800, 2).reverse);
                Ui.ReducedMotion = true;
                Assert.IsTrue(road.StreetPosition(800, 2).still);
                var settings = new DisplaySettings { reducedMotion = true };
                new WalkOptions(pace, 0, true, 0, true).CopyTo(settings);
                road.Walk = settings.Walk.ToggleGuest("mechanic");
                Assert.IsTrue(settings.reducedMotion);
                Assert.IsFalse(road.StreetPosition(800, 2).still);
            }
            finally { Ui.ReducedMotion = before; }
        }

        [Test]
        public void ChangingPaceKeepsPositionDirectionAndGreeting()
        {
            var old = new WalkOptions(1, 0, false);
            var next = new WalkOptions(2, 0, false);
            for (float time = 0; time < 45; time += .137f)
            {
                var a = MenuHighwayOverlay.SampleWalk(400, 800, 2, time, old, false);
                float mapped = MenuHighwayOverlay.ChangePace(time, 800, 2, old, next);
                var b = MenuHighwayOverlay.SampleWalk(400, 800, 2, mapped, next, false);
                Assert.AreEqual(a.center, b.center, .01f);
                Assert.AreEqual(a.reverse, b.reverse);
                Assert.AreEqual(a.greeting, b.greeting, .001f);
            }
        }

        [Test]
        public void WalkOptionsValidateDefaultsAndPreserveUnrelatedSettings()
        {
            Assert.AreEqual(default(WalkOptions), new WalkOptions(-1, int.MaxValue, false));
            var settings = new DisplaySettings { menuWeather = "rain", menuWeatherMotion = 2, menuTrafficMode = 1 };
            Assert.AreEqual("park", settings.Walk.DecorKey);
            Assert.AreEqual("normal", settings.Walk.PaceKey);
            float normal = MenuHighwayOverlay.Crossing(760, settings.Walk);
            Assert.Greater(MenuHighwayOverlay.Crossing(760, new WalkOptions(1, 0, false)), normal);
            Assert.Less(MenuHighwayOverlay.Crossing(760, new WalkOptions(2, 0, false)), normal);
            for (int decor = 0; decor < 4; decor++)
            for (int pace = 0; pace < 3; pace++)
            {
                var options = new WalkOptions(pace, decor, true);
                options.CopyTo(settings);
                Assert.AreEqual(options, settings.Walk);
                Assert.IsTrue(settings.menuSoloWalk);
                Assert.AreEqual(decor, settings.menuSidewalk);
                Assert.AreEqual(pace, settings.menuWalkPace);
            }
            default(WalkOptions).CopyTo(settings);
            Assert.IsFalse(settings.menuSoloWalk);
            Assert.AreEqual("rain", settings.menuWeather);
            Assert.AreEqual(2, settings.menuWeatherMotion);
            Assert.AreEqual(1, settings.menuTrafficMode);
        }

        [Test]
        public void GuestInvitationsFollowIdsAcrossRosterChanges()
        {
            var roster = System.Array.ConvertAll(PixelCitizen.CityTeam, PixelCitizen.Find);
            var options = default(WalkOptions);
            Assert.AreSame(roster, options.Guests(roster));
            foreach (var actor in roster)
            {
                options = options.ToggleGuest(actor.Id);
                Assert.IsFalse(options.Invited(actor.Id));
                Assert.IsFalse(System.Array.Exists(options.Guests(roster), p => p.Id == actor.Id));
            }
            Assert.IsEmpty(options.Guests(roster));
            Assert.AreEqual(options, options.ToggleGuest("unknown"));
            options = options.ToggleGuest("mechanic").ToggleGuest("painter");
            var reversed = (PixelCitizen[])roster.Clone();
            System.Array.Reverse(reversed);
            var invited = options.Guests(reversed);
            Assert.AreEqual(2, invited.Length);
            Assert.AreEqual("painter", invited[0].Id);
            Assert.AreEqual("mechanic", invited[1].Id);
            Assert.IsEmpty(options.Guests(new[] { PixelCitizen.Find("dispatcher") }));
            Assert.IsEmpty(new WalkOptions(0, 0, true, options.HiddenGuests).Guests(roster));
            var settings = new DisplaySettings();
            options.CopyTo(settings);
            Assert.AreEqual(options, settings.Walk);
            Assert.IsEmpty(settings.Walk.Guests(null));
        }

        [Test]
        public void WalkPreferencesSurviveJsonAndOldSavesGetDefaultStreet()
        {
            var legacy = DisplaySettings.FromJson("{\"menuWeather\":\"snow\"}");
            Assert.AreEqual(default(WalkOptions), legacy.Walk);
            var options = new WalkOptions(2, 1, true).ToggleGuest("botanist");
            options.CopyTo(legacy);
            var restored = DisplaySettings.FromJson(JsonUtility.ToJson(legacy));
            Assert.AreEqual(options, restored.Walk);
            Assert.AreEqual("snow", restored.menuWeather);
            var copy = new DisplaySettings();
            copy.CopyFrom(restored);
            Assert.AreEqual(options, copy.Walk);
        }

        [Test]
        public void PressingWalkerDoesNotStopWeatherOrTraffic()
        {
            bool old = Ui.ReducedMotion;
            try
            {
                Ui.ReducedMotion = false;
                var road = new MenuHighwayOverlay { BetweenCards = true, Weather = "rain", WeatherMotion = 1 };
                var path = new HomePromenade(1920, 1080, 380);
                road.Tick(1f, false);
                var first = road.HeroPosition(path);
                road.HoldWalker = true;
                road.Tick(.5f, false);
                Assert.AreEqual(first.center, road.HeroPosition(path).center);
                Assert.AreEqual(1.5f, road.WeatherTime, .001f);
                road.HoldWalker = false;
                road.Tick(.5f, true);
                Assert.Greater(road.HeroPosition(path).center, first.center);
                Ui.ReducedMotion = true;
                road.Tick(.5f, false);
                Assert.AreEqual(path.Center, road.HeroPosition(path).center);
                Assert.IsTrue(road.HeroPosition(path).still);
            }
            finally { Ui.ReducedMotion = old; }
        }

        [Test]
        public void ProfileGridKeepsIncompleteRowsAtTheSameWidth()
        {
            Assert.AreEqual(1, MenuProfilePage.ProfileGrid.Columns(216, 4));
            Assert.AreEqual(1, MenuProfilePage.ProfileGrid.Columns(535, 4));
            Assert.AreEqual(2, MenuProfilePage.ProfileGrid.Columns(536, 4));
            Assert.AreEqual(3, MenuProfilePage.ProfileGrid.Columns(804, 4));
            Assert.AreEqual(3, MenuProfilePage.ProfileGrid.Columns(1380, 3));
            Assert.AreEqual(4, MenuProfilePage.ProfileGrid.Columns(1380, 4));
        }

        [Test]
        public void ResourceCardsFitShortAndNarrowHandsWithoutLosingTheirCount()
        {
            foreach (float height in new[] { 50f, 72f, 120f })
            foreach (float slot in new[] { 40f, 56f, 65f, 66f, 74f, 86f, 104f })
            {
                var fit = ResourceChip.Layout(slot, height);
                Assert.LessOrEqual(fit.art * 44 / 32 + 8, height);
                Assert.LessOrEqual(fit.art + (fit.badge ? 6 : 36), slot);
                Assert.AreEqual(slot < 66, fit.badge);
                Assert.AreEqual(slot >= 86, fit.pips);
                Assert.IsFalse(fit.pips && fit.badge);
                Assert.Greater(fit.art, 20f);
            }
            Assert.AreEqual(42, ResourceChip.Layout(104, 72).art);
        }

        [Test]
        public void BotPixelsFollowTheSeatAndRemainDistinctWithoutAProfile()
        {
            var ids = new System.Collections.Generic.HashSet<string>();
            for (int seat = 0; seat < 5; seat++)
            {
                var look = PixelCitizen.BotPortrait(seat);
                Assert.IsNotNull(look);
                Assert.AreSame(look, PixelCitizen.BotPortrait(seat));
                Assert.IsTrue(ids.Add(look.Id));
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BotSetupUsesAPixelPortraitAndKeepsTheRolePicker(bool coop)
        {
            var setup = GameSetup.CreateDefault();
            setup.magnate = false;
            setup.cooperative = coop;
            var card = MainMenuView.PlayerCard(setup, 1, _ => { }, _ => { });
            Assert.IsNotNull(card.Q<CitizenPortrait>("seat-bot-portrait-1"));
            Assert.IsNull(card.Q<Button>("seat-citizen-1"));
            Assert.IsNotNull(card.Q<Button>("seat-character-1").Q<CharacterIcon>());
            var saved = new GameSetup { mapResourcePath = GameSetup.RetiredBerlin };
            Assert.AreNotEqual(GameSetup.MapOf(saved.mapResourcePath).DisplayTitle, MainMenuView.SaveMapTitle(saved));
            Assert.AreEqual(GameSetup.RetiredBerlin, saved.mapResourcePath);
        }

        [Test]
        public void HandCountsRemainPrivateAcrossResponsiveLayoutChanges()
        {
            var chip = new ResourceChip(CityHighways.Core.Resource.Steel);
            foreach (float slot in new[] { 104f, 56f, 72f, 90f })
            {
                chip.Fit(slot, 72);
                chip.Set(14, false);
                Assert.AreEqual("14", chip.Q<Label>("hand-count").text);
                chip.Set(14, true);
                Assert.AreEqual("?", chip.Q<Label>("hand-count").text);
                Assert.AreEqual(CityHighways.Core.Resource.Steel, chip.Q<CardView>().Resource);
            }
        }

        [Test]
        public void SettingsReviewIgnoresRoundTripsAndKeepsTheOriginalBaseline()
        {
            var display = new DisplaySettings { volume = .4f };
            var review = new SettingsReview(display, true, 2);
            var history = new MenuSettingsPage.ChangeHistory();
            for (int i = 0; i < 32; i++)
            {
                display.volume = i / 100f;
                history.Record((i.ToString(), true, 2));
            }
            var changes = review.Compare(display, true, 2);
            Assert.AreEqual(1, changes.Count);
            Assert.AreEqual("volume", changes[0].Id);
            Assert.AreEqual("40%", changes[0].Before);
            Assert.AreEqual("31%", changes[0].After);
            display.volume = .4f;
            Assert.IsEmpty(review.Compare(display, true, 2));
            Assert.AreEqual("31%", changes[0].After);
        }

        [Test]
        public void SettingsReviewRestoresResolutionAsOnePairWithoutTouchingFullscreen()
        {
            var display = new DisplaySettings { width = 1280, height = 800, fullscreen = false };
            var review = new SettingsReview(display, false, 1);
            display.width = 2560;
            display.height = 1080;
            display.fullscreen = true;
            var changes = review.Compare(display, false, 1);
            Assert.AreEqual(2, changes.Count);
            var size = changes.Find(c => c.Id == "resolution");
            Assert.AreEqual("1280 × 800", size.Before);
            Assert.AreEqual("2560 × 1080", size.After);
            review.Revert(new[] { size }, display, false, 1);
            Assert.AreEqual(1280, display.width);
            Assert.AreEqual(800, display.height);
            Assert.IsTrue(display.fullscreen);
            Assert.AreEqual("fullscreen", review.Compare(display, false, 1)[0].Id);
        }

        [Test]
        public void SettingsReviewRestoresOnlySelectedAudioFieldsAndTheSetupSwitch()
        {
            var display = new DisplaySettings { volume = 0, musicVolume = .7f };
            var review = new SettingsReview(display, false, 1);
            display.volume = 1;
            display.musicEnabled = true;
            display.musicVolume = 0;
            display.uiSounds = false;
            display.reducedMotion = true;
            var audio = review.Compare(display, true, 1).FindAll(c => c.Group == SettingsGroup.Sound);
            Assert.AreEqual(5, audio.Count);
            var restored = review.Revert(audio, display, true, 1);
            Assert.IsFalse(restored.sound);
            Assert.IsFalse(display.musicEnabled);
            Assert.AreEqual(0f, display.volume);
            Assert.AreEqual(.7f, display.musicVolume);
            Assert.IsTrue(display.uiSounds);
            Assert.IsTrue(display.reducedMotion);
            Assert.AreEqual(1, review.Compare(display, restored.sound, restored.quality).Count);
        }

        [Test]
        public void SettingsReviewPreservesAutomaticQualityAndItsActualLevelSeparately()
        {
            var display = new DisplaySettings { quality = -1 };
            var review = new SettingsReview(display, true, 2);
            Assert.AreEqual("quality", review.Compare(display, true, 0)[0].Id);
            display.quality = 2;
            var explicitLevel = review.Compare(display, true, 2);
            Assert.AreEqual(1, explicitLevel.Count);
            display.quality = 0;
            var changed = review.Compare(display, false, 0);
            var result = review.Revert(changed.FindAll(c => c.Group == SettingsGroup.Screen), display, false, 0);
            Assert.IsFalse(result.sound);
            Assert.AreEqual(-1, display.quality);
            Assert.AreEqual(2, result.quality);
            Assert.AreEqual("sound", review.Compare(display, result.sound, result.quality)[0].Id);
        }

        [Test]
        public void SettingsReviewSeparatesWeatherTrafficAndMovementOverrides()
        {
            var display = new DisplaySettings { menuWeather = "outfit", menuTrafficMode = 1, menuWeatherMotion = 2 };
            var review = new SettingsReview(display, true, 0);
            display.menuWeather = "snow";
            display.menuTrafficMode = 2;
            display.menuWeatherMotion = 1;
            display.reducedMotion = true;
            var changes = review.Compare(display, true, 0);
            var access = changes.FindAll(c => c.Group == SettingsGroup.Access);
            Assert.AreEqual(3, access.Count);
            review.Revert(access, display, true, 0);
            Assert.AreEqual("snow", display.menuWeather);
            Assert.AreEqual(1, display.menuTrafficMode);
            Assert.AreEqual(2, display.menuWeatherMotion);
            Assert.IsFalse(display.reducedMotion);
            review.Revert(review.Compare(display, true, 0), display, true, 0);
            Assert.AreEqual("outfit", display.menuWeather);
        }

        [Test]
        public void SettingsReviewKeepsWalkGuestsIndependentOfPaceDecorAndSolo()
        {
            var display = new DisplaySettings();
            new WalkOptions(2, 1, true, 9).CopyTo(display);
            var review = new SettingsReview(display, true, 1);
            new WalkOptions(0, 0, false).CopyTo(display);
            var changes = review.Compare(display, true, 1);
            Assert.AreEqual(4, changes.Count);
            review.Revert(changes.FindAll(c => c.Id == "guests"), display, true, 1);
            Assert.AreEqual(new WalkOptions(0, 0, false, 9), display.Walk);
            review.Revert(review.Compare(display, true, 1), display, true, 1);
            Assert.AreEqual(new WalkOptions(2, 1, true, 9), display.Walk);
        }

        [Test]
        public void SettingsReviewGroupsGameOptionsAndScalesWithoutCrossingSections()
        {
            var display = new DisplaySettings();
            var review = new SettingsReview(display, true, 1);
            display.tiltedBoard = display.showMinimap = display.city3D = false;
            display.city3DQuality = 0;
            display.tiltDegrees = 45;
            display.uiScale = 1.2f;
            display.minimapScale = 1.3f;
            display.mapTooltipScale = .9f;
            display.accessiblePlayerColors = display.showOwnerMarkers = true;
            var changes = review.Compare(display, true, 1);
            Assert.AreEqual(10, changes.Count);
            review.Revert(changes.FindAll(c => c.Group == SettingsGroup.Gameplay), display, true, 1);
            Assert.IsTrue(display.tiltedBoard && display.showMinimap && display.city3D);
            Assert.AreEqual(38f, display.tiltDegrees);
            Assert.AreEqual(2, display.city3DQuality);
            Assert.AreEqual(1.3f, display.minimapScale);
            Assert.AreEqual(5, review.Compare(display, true, 1).Count);
        }

        [Test]
        public void SettingsReviewKeepsUniqueIdsAndReturnsAllScreenPreferences()
        {
            var display = new DisplaySettings();
            var review = new SettingsReview(display, true, 1);
            display.menuLight = 2;
            display.menuPalette = 2;
            display.menuKeyArt = display.menuFestive = true;
            display.cameraSpeed = 2;
            display.zoomSpeed = 0;
            display.invertTilt = true;
            display.leftDragRotates = display.smoothCamera = false;
            var changes = review.Compare(display, true, 1);
            var ids = new System.Collections.Generic.HashSet<string>();
            Assert.AreEqual(9, changes.Count);
            foreach (var change in changes)
            {
                Assert.AreEqual(SettingsGroup.Screen, change.Group);
                Assert.IsTrue(ids.Add(change.Id));
                Assert.IsNotEmpty(change.Caption);
            }
            review.Revert(changes, display, true, 1);
            Assert.IsEmpty(review.Compare(display, true, 1));
        }

        [Test]
        public void SocialDirectorySortCycleKeepsEveryChoiceReachable()
        {
            var order = SocialDirectory.Order.Name;
            order = SocialDirectory.Next(order);
            Assert.AreEqual(SocialDirectory.Order.Space, order);
            order = SocialDirectory.Next(order);
            Assert.AreEqual(SocialDirectory.Order.Active, order);
            Assert.AreEqual(SocialDirectory.Order.Name, SocialDirectory.Next(order));
        }

        [Test]
        public void RoomOrderingKeepsFullAndBrokenRoomsBelowJoinableOnes()
        {
            var rooms = new[]
            {
                new CityHighways.Net.OpenLobby { Id = "full", Name = "A", Players = 5, MaxPlayers = 5 },
                new CityHighways.Net.OpenLobby { Id = "busy", Name = "C", Players = 3, MaxPlayers = 4 },
                new CityHighways.Net.OpenLobby { Id = " ", Name = "B", Players = 0, MaxPlayers = 5 },
                new CityHighways.Net.OpenLobby { Id = "large", Name = "Z", Players = 1, MaxPlayers = 5 },
                new CityHighways.Net.OpenLobby { Id = "small", Name = "b", Players = 1, MaxPlayers = 3 }
            };
            var names = MenuOnlinePage.Rooms(rooms, SocialDirectory.Order.Name);
            Assert.AreEqual("small", names[0].Id);
            Assert.AreEqual("busy", names[1].Id);
            Assert.AreEqual("large", names[2].Id);
            var active = MenuOnlinePage.Rooms(rooms, SocialDirectory.Order.Active);
            Assert.AreEqual("busy", active[0].Id);
            Assert.AreEqual("small", active[1].Id);
            Assert.AreEqual("full", active[3].Id);
            var space = MenuOnlinePage.Rooms(rooms, SocialDirectory.Order.Space);
            Assert.AreEqual("large", space[0].Id);
            Assert.AreEqual("small", space[1].Id);
            Assert.AreEqual("busy", space[2].Id);
            Assert.AreEqual("full", rooms[0].Id);
        }

        [Test]
        public void RoomValidationSeparatesFullGamesFromInvalidEntries()
        {
            var room = new CityHighways.Net.OpenLobby { Id = "r", Players = 4, MaxPlayers = 4 };
            Assert.IsTrue(MenuOnlinePage.ValidRoom(room));
            Assert.AreEqual(0, MenuOnlinePage.FreeSeats(room.Id, room.Players, room.MaxPlayers));
            room.Players++;
            Assert.IsFalse(MenuOnlinePage.ValidRoom(room));
            room.Players = -1;
            Assert.IsFalse(MenuOnlinePage.ValidRoom(room));
            room.Players = 0;
            room.MaxPlayers = 0;
            Assert.IsFalse(MenuOnlinePage.ValidRoom(room));
            room.MaxPlayers = 4;
            room.Id = " ";
            Assert.IsFalse(MenuOnlinePage.ValidRoom(room));
            room.Id = "ok";
            Assert.IsTrue(MenuOnlinePage.ValidRoom(room));
            Assert.AreEqual(4, MenuOnlinePage.FreeSeats(room.Id, room.Players, room.MaxPlayers));
        }

        [Test]
        public void ClubDirectoryRespectsGroupSizeAndRejectsBrokenMembershipCounts()
        {
            var empty = new SocialCloud.ClubBrief { id = "1", name = "Z", members = 0 };
            var active = new SocialCloud.ClubBrief { id = "2", name = "A", members = 27 };
            var nearlyFull = new SocialCloud.ClubBrief { id = "3", name = "B", members = 29 };
            var clubs = new[]
            {
                null, new SocialCloud.ClubBrief { members = 0 },
                new SocialCloud.ClubBrief { id = "4", members = -1 },
                new SocialCloud.ClubBrief { id = "5", members = 31 },
                new SocialCloud.ClubBrief { id = "6", members = 30 }, empty, active, nearlyFull
            };
            var all = MenuClubPage.DirectoryEntries(clubs, SocialDirectory.Order.Name, false, 3);
            Assert.AreEqual(7, all.Length);
            Assert.AreSame(active, all[0]);
            var group = MenuClubPage.DirectoryEntries(clubs, SocialDirectory.Order.Space, true, 3);
            CollectionAssert.AreEqual(new[] { empty, active }, group);
            var one = MenuClubPage.DirectoryEntries(clubs, SocialDirectory.Order.Active, true, 0);
            CollectionAssert.AreEqual(new[] { nearlyFull, active, empty }, one);
            var entire = MenuClubPage.DirectoryEntries(clubs, SocialDirectory.Order.Space, true, 30);
            CollectionAssert.AreEqual(new[] { empty }, entire);
            Assert.AreEqual(0, MenuClubPage.ClubFree(null));
            Assert.AreEqual(3, MenuClubPage.ClubFree(active));
        }

        [Test]
        public void DirectoryTiesRetainIncomingOrderAndDoNotRemoveDuplicateTitles()
        {
            var rooms = new[]
            {
                new CityHighways.Net.OpenLobby { Id = "two", Name = "Home", Players = 2, MaxPlayers = 5 },
                new CityHighways.Net.OpenLobby { Id = "one", Name = "HOME", Players = 2, MaxPlayers = 5 }
            };
            foreach (SocialDirectory.Order order in System.Enum.GetValues(typeof(SocialDirectory.Order)))
            {
                var sorted = MenuOnlinePage.Rooms(rooms, order);
                Assert.AreEqual(2, sorted.Length);
                Assert.AreEqual("two", sorted[0].Id);
                Assert.AreEqual("one", sorted[1].Id);
            }
        }

        [Test]
        public void InviteLimitsRejectOversizedValuesBeforeAnyJoinAttempt()
        {
            foreach (int limit in new[] { MenuInvitation.RoomLimit, MenuInvitation.ClubLimit })
            {
                var exact = new string('A', limit);
                Assert.IsTrue(MenuInvitation.TryValue(" " + exact + "\r\n", limit, false, out var code));
                Assert.AreEqual(exact, code);
                Assert.IsFalse(MenuInvitation.TryValue(exact + "B", limit, false, out _));
                Assert.IsFalse(MenuInvitation.TryValue("bad code", limit, false, out _));
            }
            Assert.IsTrue(MenuInvitation.TryValue(" host.local:27777 ", MenuInvitation.LanLimit, true, out var host));
            Assert.AreEqual("host.local:27777", host);
            Assert.IsFalse(MenuInvitation.TryValue("host.local:80000", MenuInvitation.LanLimit, true, out _));
        }

        [Test]
        public void OnlyDeviceReplaysCanBeUsedWithoutAnOnlineAccount()
        {
            Assert.IsTrue(MenuClubPage.LocalRecord("local"));
            Assert.IsTrue(MenuClubPage.LocalRecord("self"));
            Assert.IsFalse(MenuClubPage.LocalRecord("friend"));
            Assert.IsFalse(MenuClubPage.LocalRecord("club"));
            Assert.IsFalse(MenuClubPage.LocalRecord(null));
        }

        [Test]
        public void ProfileJournalUsesOwnerIdAndNeverCreditsNamesGuestsOrBots()
        {
            var owner = new PlayerStat { kind = "human", playerId = "ABC", name = "Old name", total = 31, winner = true };
            var guest = new PlayerStat { kind = "human", playerId = "abc", name = "Updated", guest = true, total = 999 };
            var archived = new PlayerStat { kind = "human", name = "Updated", total = 400 };
            var robot = new PlayerStat { kind = "smart", playerId = "abc", total = 880 };
            var other = new PlayerStat { kind = "human", playerId = "different", name = "Updated", total = 92 };
            var games = new[]
            {
                null, new GameStat(), new GameStat { results = new[] { guest, robot, archived, other } },
                new GameStat { results = new[] { guest, archived, null, owner, owner } },
                new GameStat { results = new[] { other, new PlayerStat
                    { kind = "human", playerId = "abc", name = "Updated", total = 11 } } }
            };
            var journal = new ProfileJournal(games, "abc");
            var classic = journal.For(GameMode.Classic);
            Assert.AreEqual(2, journal.Count);
            Assert.AreEqual(2, classic.Played);
            Assert.AreEqual(1, classic.Wins);
            Assert.AreEqual(31, classic.High);
            Assert.AreEqual(21d, classic.Average);
            Assert.AreEqual(0, new ProfileJournal(games, null).Count);
            Assert.AreEqual(0, new ProfileJournal(games, " ").Count);
            Assert.AreEqual(0, new ProfileJournal(null, "abc").Count);
            Assert.AreEqual(999, guest.total);
            Assert.AreEqual("abc", guest.playerId);
        }

        [Test]
        public void ProfileJournalSeparatesModesAndKeepsNegativeHighScores()
        {
            GameStat Match(string mode, bool coop, int score) => new GameStat
            {
                mode = mode, coop = coop, date = "2026-12-24 12:00",
                results = new[] { new PlayerStat
                {
                    playerId = "p", kind = "human", total = score, completedContracts = 3, delivered = 8
                } }
            };
            var journal = new ProfileJournal(new[]
            {
                Match(null, true, -37), Match("coop", true, -20),
                Match("magnate", false, 47), Match("classic", false, 50)
            }, "p");
            Assert.AreEqual(4, journal.Count);
            var team = journal.For(GameMode.Coop);
            Assert.AreEqual(-20, team.High);
            Assert.AreEqual(-28.5, team.Average);
            Assert.AreEqual(6, team.Completed);
            Assert.AreEqual(3, journal.For(GameMode.Classic).Completed);
            Assert.AreEqual(8, journal.For(GameMode.Magnate).Completed);
            Assert.AreEqual("2026-12-24 12:00", team.LastDate);
        }

        [Test]
        public void ProfileRecordsUseTheFullLogAndSkipTies()
        {
            GameStat Score(int value, string mode = "classic", string id = "me") => new GameStat
            {
                mode = mode, results = new[] { new PlayerStat { kind = "human", playerId = id, total = value } }
            };
            var games = new[]
            {
                Score(-21), Score(-21), Score(-30), Score(-9), Score(99, "classic", "other"),
                Score(0), Score(-30, "magnate"), Score(0), Score(1)
            };
            var records = ProfileJournal.Records(games, "id:me");
            CollectionAssert.AreEquivalent(new[] { games[0], games[3], games[5], games[6], games[8] }, records);
            var filtered = StatsView.HistoryMatches(new System.Collections.Generic.List<GameStat>(games),
                g => g != games[0] && records.Contains(g));
            CollectionAssert.AreEqual(new[] { games[8], games[6], games[5], games[3] }, filtered);
            Assert.IsEmpty(ProfileJournal.Records(games, "id:missing"));
        }

        [Test]
        public void ProfileJournalUsesWideRunningTotals()
        {
            var game = new GameStat { results = new[] { new PlayerStat
                { playerId = "me", kind = "human", total = int.MaxValue, completedContracts = int.MaxValue } } };
            var journal = new ProfileJournal(new[] { game, game }, "me");
            var results = journal.For(GameMode.Classic);
            Assert.AreEqual(int.MaxValue * 2L, results.Score);
            Assert.AreEqual((double)int.MaxValue, results.Average);
            Assert.AreEqual(int.MaxValue * 2L, results.Completed);
            Assert.AreEqual(0, journal.For(GameMode.Magnate).Average);
        }

        [Test]
        public void PersonalHistoryFiltersKeepOtherCriteriaAndExcludeNonparticipants()
        {
            var scope = StatsView.HistoryFilter.Personal | StatsView.HistoryFilter.Online;
            var filter = StatsView.ToggleHistory(scope, StatsView.HistoryFilter.Wins);
            filter = StatsView.ToggleHistory(filter, StatsView.HistoryFilter.Losses);
            Assert.AreEqual(scope | StatsView.HistoryFilter.Losses, filter);
            var loss = new PlayerStat();
            var win = new PlayerStat { winner = true };
            Assert.IsFalse(StatsView.MatchesResult(filter, null, false));
            Assert.IsFalse(StatsView.MatchesResult(filter, win, false));
            Assert.IsTrue(StatsView.MatchesResult(filter, loss, false));
            filter = StatsView.ToggleHistory(filter, StatsView.HistoryFilter.Records);
            Assert.IsFalse(StatsView.MatchesResult(filter, loss, false));
            Assert.IsTrue(StatsView.MatchesResult(filter, loss, true));
            filter = StatsView.ToggleHistory(filter, StatsView.HistoryFilter.Wins);
            Assert.AreEqual(scope | StatsView.HistoryFilter.Wins | StatsView.HistoryFilter.Records, filter);
            filter = StatsView.ToggleHistory(filter, StatsView.HistoryFilter.Wins);
            Assert.AreEqual(scope | StatsView.HistoryFilter.Records, filter);
            Assert.AreEqual(StatsView.HistoryFilter.All, StatsView.ToggleHistory(filter, StatsView.HistoryFilter.All));
        }

        [Test]
        public void HistoryPeriodsAreExclusiveAndUseInclusiveCutoffs()
        {
            var now = new System.DateTime(2026, 12, 24, 10, 0, 0);
            var month = StatsView.ToggleHistory(StatsView.HistoryFilter.Week, StatsView.HistoryFilter.Month);
            var week = StatsView.ToggleHistory(month, StatsView.HistoryFilter.Week);
            Assert.AreEqual(StatsView.HistoryFilter.Month, month);
            Assert.AreEqual(StatsView.HistoryFilter.Week, week);
            bool Includes(StatsView.HistoryFilter filter, string date) =>
                StatsView.IncludesGame(filter, new GameStat { date = date }, false, false, now);
            Assert.IsTrue(Includes(month, "2026-11-24 10:00"));
            Assert.IsFalse(Includes(month, "2026-11-24 09:59"));
            Assert.IsFalse(Includes(week, "2026-11-24 10:00"));
            Assert.IsTrue(Includes(week, "2026-12-17 10:00"));
            Assert.IsFalse(Includes(month, "2026-12-24 10:01"));
            Assert.IsFalse(Includes(month, "unknown"));
            Assert.IsTrue(Includes(StatsView.HistoryFilter.All, "unknown"));
        }

        [Test]
        public void ExperienceBreakdownMatchesLevelAndRewardRules()
        {
            var profile = new PlayerProfile { games = 5, wins = 2, dailyTotal = 1 };
            profile.achievements.Add("first");
            var xp = new MenuProfilePage.Experience(profile);
            Assert.AreEqual(xp.Total, xp.Games + xp.Wins + xp.Achievements + xp.Dailies);
            Assert.AreEqual(ProfileLevel.Xp(profile), xp.Total);
            Assert.AreEqual(ProfileLevel.StartXp(xp.Level + 1), xp.Total + xp.Remaining);
            profile.wins = profile.dailyTotal = 0;
            profile.achievements = null;
            var boundary = new MenuProfilePage.Experience(profile);
            Assert.AreEqual(2, boundary.Level);
            Assert.AreEqual(0, boundary.Into);
            Assert.AreEqual(150, boundary.Remaining);
            Assert.AreEqual(100, new MenuProfilePage.Experience(null).Remaining);
        }

        [Test]
        public void CitizenProgressFiltersIncludeCasesWithoutBuyingOrChangingTheOutfit()
        {
            var profile = new PlayerProfile { wallet = 99, games = 5, pixelCitizen = "builder" };
            profile.owned.Add("citizen/skater");
            profile.owned.Add("citizen/mechanic");
            var ids = new System.Collections.Generic.HashSet<string>();
            foreach (MenuProfilePage.CitizenTrack track in System.Enum.GetValues(typeof(MenuProfilePage.CitizenTrack)))
            {
                var entries = MenuProfilePage.ProgressTrack(profile, track, true);
                foreach (var item in entries)
                {
                    Assert.IsFalse(item.Available(profile));
                    Assert.IsTrue(ids.Add(item.Id));
                    Assert.AreEqual(track == MenuProfilePage.CitizenTrack.Cases, item.CaseOnly);
                }
            }
            foreach (var item in PixelCitizen.All)
                Assert.AreEqual(!item.Available(profile), ids.Contains(item.Id), item.Id);
            Assert.IsFalse(ids.Contains("driver"));
            Assert.IsTrue(ids.Contains("surveyor"));
            Assert.AreEqual(99, profile.wallet);
            Assert.AreEqual("builder", profile.pixelCitizen);
            Assert.AreEqual(2, profile.owned.Count);
        }

        [Test]
        public void CaseTrackChoosesTheHighestActualChanceAndSkipsOwnedItems()
        {
            var p = new PlayerProfile { wallet = 100 };
            var pool = Containers.Pool(p);
            var cases = MenuProfilePage.ProgressTrack(p, MenuProfilePage.CitizenTrack.Cases, true);
            Assert.AreEqual(5, cases.Length);
            foreach (var item in cases)
            {
                var target = pool.Find(x => x.Id == item.Ownership);
                var (source, chance) = MenuProfilePage.CitizenSource(p, pool, item);
                Assert.IsNotNull(source);
                Assert.Greater(chance, 0);
                var eligible = Containers.Candidates(p, pool, (int)target.Level);
                foreach (var kind in Containers.Kinds)
                {
                    double actual = Containers.DropPercent(Containers.EffectiveOdds(pool, kind), target, eligible);
                    Assert.LessOrEqual(actual, chance);
                    if (actual == chance) Assert.GreaterOrEqual(kind.Price, source.Price);
                }
                Assert.AreEqual(0, p.owned.Count);
            }
            foreach (var item in cases) p.owned.Add(item.Ownership);
            Assert.IsEmpty(MenuProfilePage.ProgressTrack(p, MenuProfilePage.CitizenTrack.Cases, true));
            Assert.IsNull(MenuProfilePage.CitizenSource(p, pool, cases[0]).source);
            Assert.AreEqual(100, p.wallet);
        }

        [Test]
        public void MenuUnlocksStopAtFiftyAndUnreadStoriesRemainIndependent()
        {
            for (int level = 1; level < 70; level++)
                Assert.AreEqual(System.Math.Min(10, level / 5), MainMenuView.Milestones(level));
            Assert.AreEqual(0, MainMenuView.NextUnread(3, 0));
            Assert.AreEqual(1, MainMenuView.NextUnread(3, 4));
            Assert.AreEqual(2, MainMenuView.NextUnread(3, 6));
            Assert.AreEqual(3, MainMenuView.NextUnread(3, 7));
            Assert.AreEqual(0, MainMenuView.NextUnread(4, 7));
            Assert.AreEqual(-1f, MenuHighwayOverlay.RaceTime(49, 21, false));
            Assert.AreEqual(-1f, MenuHighwayOverlay.RaceTime(50, 21, true));
            Assert.AreEqual(3f, MenuHighwayOverlay.RaceTime(50, 21, false));
            Assert.AreEqual(-1f, MenuHighwayOverlay.RaceTime(50, 28, false));
            Assert.AreEqual(3f, MenuHighwayOverlay.RaceTime(55, 86, false));
        }

        [Test]
        public void NetworkLooksRoundTripOnlyKnownCitizensAndStyles()
        {
            foreach (var citizen in PixelCitizen.All)
            {
                var painted = citizen.TryLook(1);
                Assert.AreSame(painted, PixelCitizen.FromNetwork(painted.NetworkLook));
            }
            foreach (var invalid in new[] { null, "", "hat=old", "pixel:builder", "pixel:builder:unknown",
                "pixel:unknown:original", "pixel:builder:original+fake", "pixel:builder:" + new string('x', 100) })
                Assert.IsNull(PixelCitizen.FromNetwork(invalid));
        }

        [Test]
        public void NicknamesRejectMarkupAndBrokenText()
        {
            Assert.IsNull(Profiles.ValidateNickname("  Город 42 "));
            Assert.IsNull(Profiles.ValidateNickname("Driver🚚"));
            foreach (var invalid in new[] { "", "  ", "<b>John</b>", "12345678901234567", "one\ntwo", "bad\ud800" })
                Assert.IsNotNull(Profiles.ValidateNickname(invalid));
        }

        [Test]
        public void EachModeNeedsBothExercisesThenItsOwnTrainingResult()
        {
            foreach (var mode in new[] { GameMode.Classic, GameMode.Coop, GameMode.Magnate })
            {
                var old = new PlayerProfile { coopTrainingCompleted = true, playerBookVersion = PlayerBookView.Version };
                Assert.IsFalse(ModeAccess.Open(old, mode));
                Assert.IsFalse(ModeAccess.Finish(old, mode, true));
                Assert.IsFalse(ModeAccess.Solve(old, mode, -1));
                Assert.IsFalse(ModeAccess.Solve(old, mode, 2));
                Assert.IsTrue(ModeAccess.Solve(old, mode, 1));
                Assert.IsFalse(ModeAccess.Solve(old, mode, 1));
                Assert.IsFalse(ModeAccess.Finish(old, mode, true));
                Assert.IsTrue(ModeAccess.Solve(old, mode, 0));
                Assert.IsTrue(ModeAccess.Ready(old, mode));
                Assert.IsFalse(ModeAccess.Open(old, mode));
                if (mode == GameMode.Coop) Assert.IsFalse(ModeAccess.Finish(old, mode, false));
                Assert.IsTrue(ModeAccess.Finish(old, mode, mode == GameMode.Coop));
                Assert.IsFalse(ModeAccess.Finish(old, mode, true));
                foreach (var other in new[] { GameMode.Classic, GameMode.Coop, GameMode.Magnate })
                {
                    Assert.AreEqual(mode == other, ModeAccess.Open(old, other));
                    Assert.AreEqual(mode == other, ModeAccess.Ready(old, other));
                }
                Assert.IsFalse(ModeAccess.Open(new PlayerProfile(), mode));
            }
        }

        [Test]
        public void ReopenedBookResumesTheMissingExerciseForItsOwner()
        {
            var owner = new PlayerProfile();
            var first = new BookPractice(owner, (mode, index) => ModeAccess.Solve(owner, mode, index));
            var lesson = first.Current(GameMode.Classic);
            Assert.IsFalse(first.Record(lesson));
            Assert.AreEqual(0, owner.modeLessons);
            lesson.EditRoad(1);
            Assert.IsTrue(first.Record(lesson));
            var reopened = new BookPractice(owner, (mode, index) => ModeAccess.Solve(owner, mode, index));
            Assert.AreEqual(1, reopened.Total);
            var next = reopened.Current(GameMode.Classic);
            Assert.AreEqual(1, next.Scenario);
            next.EditRoad(3);
            next.EditRoad(4);
            Assert.IsTrue(reopened.Record(next));
            Assert.IsTrue(ModeAccess.Ready(owner, GameMode.Classic));
            Assert.IsFalse(ModeAccess.Open(owner, GameMode.Classic));
            Assert.AreEqual(0, new BookPractice(new PlayerProfile()).Total);
            Assert.AreEqual(2, new BookPractice(owner).NextPage());
        }

        [Test]
        public void BookPracticeKeepsAllSixExercisesIndependent()
        {
            var book = new BookPractice();
            Assert.AreEqual(1, book.NextPage());
            var first = book.Current(GameMode.Classic);
            Assert.IsFalse(book.Record(first));
            Assert.IsTrue(first.EditRoad(1));
            Assert.IsTrue(book.Record(first));
            Assert.IsFalse(book.Record(first));
            Assert.AreEqual(1, book.Total);
            Assert.AreEqual(1, book.NextPage());
            var other = book.Current(GameMode.Classic);
            Assert.AreEqual(1, other.Scenario);
            Assert.AreNotSame(first, other);
            Assert.IsFalse(other.CanUndo);
            other.EditRoad(3);
            var team = book.Select(GameMode.Coop, 1);
            team.WaitRound();
            Assert.AreEqual(1, team.Remaining);
            Assert.AreSame(other, book.Current(GameMode.Classic));
            Assert.AreEqual(1, other.Road(3));
            Assert.AreEqual(0, first.Road(3));
            Assert.AreSame(first, book.Select(GameMode.Classic, 0));
            Assert.IsTrue(first.Undo());
            Assert.IsFalse(first.Complete);
            Assert.AreEqual(1, book.Score(GameMode.Classic));
            Assert.AreEqual(0, book.Score(GameMode.Coop));
            Assert.AreEqual(0, book.Score(GameMode.Magnate));
            Assert.AreEqual(1, book.Current(GameMode.Coop).Remaining);
        }

        [Test]
        public void BookPracticeAdvancesInReadingOrderAndDoesNotCreditAnotherBook()
        {
            var book = new BookPractice();
            var another = new BookPractice();
            int count = 0;
            foreach (var mode in new[] { GameMode.Classic, GameMode.Coop, GameMode.Magnate })
            {
                for (int scenario = 0; scenario < BookPractice.Exercises; scenario++)
                {
                    Assert.AreEqual(PlayerBookView.LessonPage(mode), book.NextPage());
                    var exercise = book.Current(mode);
                    Assert.AreEqual(scenario, exercise.Scenario);
                    if (mode == GameMode.Classic && scenario == 0) exercise.EditRoad(1);
                    else
                    {
                        if (exercise.CanEdit(3)) exercise.EditRoad(3);
                        if (exercise.CanEdit(4)) exercise.EditRoad(4);
                        if (mode == GameMode.Coop) exercise.AllyTurn();
                        if (mode == GameMode.Magnate)
                        {
                            exercise.Dispatch();
                            Assert.IsFalse(book.Record(exercise));
                            exercise.AdvanceTravel(1);
                        }
                    }
                    Assert.IsTrue(exercise.Complete);
                    Assert.IsFalse(another.Record(exercise));
                    Assert.IsTrue(book.Record(exercise));
                    Assert.AreEqual(++count, book.Total);
                    exercise.Reset(scenario);
                    Assert.IsTrue(book.Solved(mode, scenario));
                }
                Assert.AreEqual(BookPractice.Exercises, book.Score(mode));
            }
            Assert.AreEqual(BookPractice.Count, book.Total);
            Assert.AreEqual(PlayerBookView.PageCount - 1, book.NextPage());
            Assert.AreEqual(0, another.Total);
        }

        [Test]
        public void BookPracticeUndoRestoresDeadlineCrisisAndAlly()
        {
            var lesson = new BookLesson(GameMode.Coop);
            lesson.Reset(1);
            int start = lesson.Crisis;
            Assert.IsFalse(lesson.AllyTurn());
            Assert.IsFalse(lesson.EditRoad(4));
            Assert.IsFalse(lesson.CanUndo);
            lesson.WaitRound();
            lesson.WaitRound();
            Assert.AreEqual(BookLesson.Advice.Recover, lesson.Suggestion);
            Assert.IsFalse(lesson.WaitRound());
            Assert.IsTrue(lesson.Undo());
            Assert.IsFalse(lesson.Failed);
            Assert.AreEqual(1, lesson.Remaining);
            Assert.AreEqual(start, lesson.Crisis);
            lesson.EditRoad(3);
            Assert.AreEqual(BookLesson.Advice.AskAlly, lesson.Suggestion);
            lesson.AllyTurn();
            Assert.Less(lesson.Crisis, start);
            lesson.Undo();
            Assert.IsTrue(lesson.CanAlly);
            Assert.AreEqual(start, lesson.Crisis);
            Assert.AreEqual(0, lesson.Road(4));
            lesson.Undo();
            Assert.AreEqual(0, lesson.Edits);
            Assert.AreEqual(BookLesson.Advice.BuildTogether, lesson.Suggestion);
            lesson.Undo();
            Assert.AreEqual(2, lesson.Remaining);
            Assert.IsFalse(lesson.Undo());
        }

        [Test]
        public void BookPracticeCanRetryDeliveryWithoutLosingTheRoute()
        {
            var lesson = new BookLesson(GameMode.Magnate);
            lesson.Reset(1);
            Assert.AreEqual(BookLesson.Advice.Compare, lesson.Suggestion);
            Assert.IsTrue(lesson.SelectRoute(BookLesson.Upper));
            Assert.IsFalse(lesson.CanUndo);
            Assert.IsTrue(lesson.SelectRoute(BookLesson.Lower));
            Assert.IsTrue(lesson.Dispatch());
            Assert.IsFalse(lesson.SelectRoute(BookLesson.Upper));
            Assert.IsFalse(lesson.Dispatch());
            Assert.AreEqual(1, lesson.TravelRound);
            lesson.AdvanceTravel(.5f);
            lesson.Paused = true;
            Assert.AreEqual(BookLesson.Advice.EnRoute, lesson.Suggestion);
            Assert.IsTrue(lesson.Undo());
            Assert.IsFalse(lesson.Paused);
            Assert.AreEqual(0, lesson.TravelRound);
            Assert.AreEqual(0f, lesson.Travel);
            Assert.AreEqual(BookLesson.Lower, lesson.SelectedRoute);
            Assert.IsTrue(lesson.ReadyToDispatch);
            lesson.Dispatch();
            lesson.AdvanceTravel(1);
            Assert.AreEqual(lesson.RouteRounds(BookLesson.Lower), lesson.TravelRound);
            Assert.AreEqual(BookLesson.Advice.Finished, lesson.Suggestion);
            lesson.Undo();
            Assert.IsFalse(lesson.Delivered);
            Assert.IsTrue(lesson.ReadyToDispatch);
            lesson.Undo();
            Assert.AreEqual(BookLesson.Upper, lesson.SelectedRoute);
            Assert.IsFalse(lesson.CanUndo);
        }

        [Test]
        public void BookPracticeHintsExplainMissingRoadsAndOwnership()
        {
            var lesson = new BookLesson(GameMode.Classic);
            Assert.AreEqual(BookLesson.Advice.Connect, lesson.Suggestion);
            Assert.AreEqual(1, lesson.OpenRoads(BookLesson.Upper));
            Assert.AreEqual(2, lesson.OpenRoads(BookLesson.Lower));
            lesson.EditRoad(0);
            lesson.EditRoad(1);
            lesson.EditRoad(1);
            Assert.AreEqual(BookLesson.Advice.TakeOwnership, lesson.Suggestion);
            lesson.Reset(1);
            Assert.AreEqual(BookLesson.Advice.AvoidToll, lesson.Suggestion);
            var strict = new BookLesson(GameMode.Classic,
                new CityHighways.Core.GameConfig { MaxForeignRoadsPerContract = 1 });
            strict.Reset(1);
            Assert.AreEqual(BookLesson.Advice.ReduceForeign, strict.Suggestion);
            strict.ShowHint = true;
            strict.Reset(1);
            Assert.IsFalse(strict.ShowHint);
        }

        [Test]
        public void BookPracticeHistoryIsBoundedAndResetIsLocal()
        {
            var lesson = new BookLesson(GameMode.Classic);
            for (int i = 0; i < 80; i++) lesson.EditRoad(2);
            int steps = 0;
            while (lesson.Undo()) steps++;
            Assert.AreEqual(32, steps);
            Assert.AreEqual(48, lesson.Edits);
            lesson.EditRoad(1);
            lesson.Reset(0);
            Assert.AreEqual(0, lesson.Edits);
            Assert.IsFalse(lesson.CanUndo);
            Assert.IsFalse(lesson.Undo());
        }

        [Test]
        public void BookPracticeMapHitTestingScalesAndRejectsHiddenRoads()
        {
            var classic = new BookLesson(GameMode.Classic);
            var team = new BookLesson(GameMode.Coop);
            foreach (float width in new[] { 260, 440, 720, 1050 })
            {
                var size = new Vector2(width, 206);
                int Hit(float x, float y, BookLesson lesson) =>
                    BookLessonView.HitRoad(Vector2.Scale(new Vector2(x, y), size), size, lesson);
                Assert.AreEqual(0, Hit(.22f, .34f, classic));
                Assert.AreEqual(1, Hit(.5f, .20f, classic));
                Assert.AreEqual(2, Hit(.78f, .34f, classic));
                Assert.AreEqual(3, Hit(.295f, .63f, team));
                Assert.AreEqual(4, Hit(.705f, .63f, team));
                Assert.AreEqual(-1, Hit(.5f, .20f, team));
                Assert.AreEqual(-1, Hit(.5f, .78f, classic));
                Assert.AreEqual(-1, Hit(.09f, .48f, classic));
                Assert.AreEqual(-1, Hit(.5f, .48f, classic));
                Assert.AreEqual(-1, Hit(-.01f, .5f, team));
            }
        }

        [Test]
        public void RoadDemoBuildsEachPieceBeforeShowingTheHighway()
        {
            const int pieces = 4;
            float buildEnd = pieces * RoadBuildAnimation.PieceTime;
            for (int i = 0; i < pieces; i++)
            {
                var frame = RoadBuildAnimation.Sample(pieces, true, (i + .5f) * RoadBuildAnimation.PieceTime);
                Assert.AreEqual(i, frame.Stage);
                Assert.AreEqual(i, frame.Built);
                Assert.AreEqual(.5f, frame.Fraction, .0001f);
                Assert.IsFalse(frame.Highway);
            }
            var road = RoadBuildAnimation.Sample(pieces, true, buildEnd);
            Assert.AreEqual(pieces, road.Built);
            Assert.IsFalse(road.Highway);
            var upgraded = RoadBuildAnimation.Sample(pieces, true, buildEnd + RoadBuildAnimation.Hold);
            Assert.IsTrue(upgraded.Highway);
            Assert.AreEqual(pieces, upgraded.Built);
            Assert.AreEqual(pieces + 1, upgraded.Stage);
            float duration = RoadBuildAnimation.Duration(pieces, true);
            Assert.AreEqual(1f, RoadBuildAnimation.Sample(pieces, true, duration - .1f).Glow);
            Assert.AreEqual(0, RoadBuildAnimation.Sample(pieces, true, duration).Stage);
        }

        [Test]
        public void RoadDemoRespectsDisabledUpgradesAndInvalidTime()
        {
            foreach (float t in new[] { -1, float.NaN, float.PositiveInfinity })
                Assert.AreEqual(0, RoadBuildAnimation.Sample(0, true, t).Stage);
            for (int pieces = 1; pieces <= 6; pieces++)
            {
                float duration = RoadBuildAnimation.Duration(pieces, false);
                Assert.AreEqual(pieces, RoadBuildAnimation.Sample(pieces, false, duration - .01f).Stage);
                for (int i = 0; i <= 160; i++)
                    Assert.IsFalse(RoadBuildAnimation.Sample(pieces, false, i * .1f).Highway);
            }
        }

        [Test]
        public void TollDemoRejectsGapsAndCountsRivalHighwaysOnce()
        {
            var config = new CityHighways.Core.GameConfig
            {
                MaxForeignRoadsPerContract = 1, TollPerRoad = 3, RushHourTollMultiplier = 4
            };
            var roads = new[] { 1, 2, 3, 1, 0 };
            var top = RuleSandbox.Quote(config, roads, 0, 3);
            var bottom = RuleSandbox.Quote(config, roads, 3, 2);
            Assert.AreEqual(RuleSandbox.RouteStatus.TooManyRivals, top.Status);
            Assert.AreEqual(RuleSandbox.RouteStatus.Incomplete, bottom.Status);
            Assert.AreEqual(-1, RuleSandbox.BestRoute(top, bottom));
            roads[4] = 3;
            bottom = RuleSandbox.Quote(config, roads, 3, 2);
            Assert.AreEqual(1, bottom.Rivals);
            Assert.AreEqual(12, bottom.Fee);
            Assert.AreEqual(1, RuleSandbox.BestRoute(top, bottom));
            roads[3] = 2;
            Assert.AreEqual(RuleSandbox.RouteStatus.NoOwnedRoad, RuleSandbox.Quote(config, roads, 3, 2).Status);
        }

        [Test]
        public void TollDemoChoosesTheCheapestEligiblePath()
        {
            var config = new CityHighways.Core.GameConfig();
            var roads = new[] { 1, 1, 2, 1, 2 };
            int Winner() => RuleSandbox.BestRoute(RuleSandbox.Quote(config, roads, 0, 3),
                RuleSandbox.Quote(config, roads, 3, 2));
            Assert.AreEqual(0, Winner());
            roads[2] = 3;
            Assert.AreEqual(1, Winner());
            roads[2] = 1;
            Assert.AreEqual(0, Winner());
            roads[0] = 0;
            Assert.AreEqual(1, Winner());
        }

        [Test]
        public void HighwayDemoPreservesPastTollsAndJamFees()
        {
            var config = new CityHighways.Core.GameConfig
            {
                TollPerRoad = 3, RushHourTollMultiplier = 3, JamThreshold = 2, JamFee = 4, UpgradePoints = 5
            };
            var onset = new RuleSandbox.HighwayReport(config, 3, 2, -1);
            Assert.IsTrue(onset.Jammed);
            Assert.AreEqual(0, onset.Lost);
            Assert.AreEqual(7, onset.Next);
            var before = new RuleSandbox.HighwayReport(config, 3, 3, -1);
            var now = new RuleSandbox.HighwayReport(config, 3, 3, 3);
            Assert.AreEqual(2, now.Cards);
            Assert.AreEqual(before.Points + 5, now.Points);
            Assert.AreEqual(before.Income, now.Income);
            Assert.AreEqual(4, now.Lost);
            Assert.IsFalse(now.Jammed);
            Assert.AreEqual(9, now.Next);
            var later = new RuleSandbox.HighwayReport(config, 3, 5, 3);
            Assert.AreEqual(27, later.Income);
            Assert.AreEqual(4, later.Lost);
            var early = new RuleSandbox.HighwayReport(config, 3, 5, 0);
            Assert.AreEqual(45, early.Income);
            Assert.AreEqual(0, early.Lost);
        }

        [Test]
        public void HighwayDemoHandlesNoJamsAndNoUpgrades()
        {
            var config = new CityHighways.Core.GameConfig { JamThreshold = 0, UpgradeEnabled = false };
            for (int i = 1; i <= config.MaxRoadLength; i++)
            {
                var report = new RuleSandbox.HighwayReport(config, i, 8, 0);
                Assert.AreEqual(i / 2 + i % 2, report.Cards);
                Assert.IsFalse(report.Jammed);
                Assert.IsFalse(report.Upgraded);
                Assert.AreEqual(8 * config.TollPerRoad, report.Income);
                Assert.AreEqual(0, report.Lost);
                Assert.AreEqual(config.PointsForLength(i), report.Points);
            }
        }

        [Test]
        public void WalkerStaysBetweenFooterCardsAtEveryTurn()
        {
            foreach (float news in new[] { 360f, 385f, 410f })
            foreach (var (w, h) in new[] { (800, 600), (1280, 720), (1280, 800), (1920, 1080), (3440, 1440) })
            {
                var path = new HomePromenade(w, h, news);
                float scale = path.Scale;
                float width = MainMenuView.FooterWidth(w / scale, news) * scale;
                float left = (w - width) / 2 + MainMenuView.ProfileWidth * scale;
                float right = (w + width) / 2 - news * scale;
                bool turned = false, paused = false;
                for (int i = 0; i < 300; i++)
                {
                    var pose = MenuHighwayOverlay.SampleWalk(path.Center, path.Width, path.Unit, i * .12f, default, false);
                    float x = pose.center, unit = path.Unit;
                    bool reverse = pose.reverse, still = pose.still;
                    Assert.GreaterOrEqual(x - 8 * unit, left);
                    Assert.LessOrEqual(x + 8 * unit, right);
                    turned |= reverse;
                    paused |= still;
                }
                if (w >= 1280) Assert.IsTrue(turned && paused);
                float center = MenuHighwayOverlay.SampleWalk(path.Center, path.Width, path.Unit, 99, default, true).center;
                Assert.AreEqual((left + right) / 2, center, .01f);
            }
        }

        [Test]
        public void CharactersUnlockAtExactLevelAndInvalidLookFallsBack()
        {
            var profile = new PlayerProfile { pixelCitizen = "unknown" };
            Assert.AreEqual("builder", PixelCitizen.Selected(profile).Id);
            profile.pixelCitizen = "driver";
            profile.games = 4;
            Assert.AreEqual("builder", PixelCitizen.Selected(profile).Id);
            Assert.IsNotNull(Profiles.ChooseCitizen(profile, "driver", true, () => true));
            profile.games = 5;
            Assert.AreEqual("driver", PixelCitizen.Selected(profile).Id);
            Assert.IsNull(Profiles.ChooseCitizen(profile, "gardener", false, () => true));
            Assert.AreEqual("gardener", PixelCitizen.Selected(profile).Id);
            Assert.IsEmpty(profile.owned);
            Assert.IsEmpty(profile.history);
        }

        [Test]
        public void CharactersRequireConfirmationAndChargeOnlyOnce()
        {
            var profile = new PlayerProfile { wallet = 25 };
            Assert.IsNotNull(Profiles.ChooseCitizen(profile, "skater", false, () => true));
            Assert.IsNotNull(Profiles.ChooseCitizen(profile, "robot", true, () => true));
            Assert.IsNotNull(Profiles.ChooseCitizen(profile, "unknown", true, () => true));
            Assert.AreEqual(25, profile.wallet);
            Assert.IsNull(Profiles.ChooseCitizen(profile, "skater", true, () => true));
            Assert.AreEqual(0, profile.wallet);
            Assert.AreEqual(-25, profile.history[0].amount);
            Assert.IsNull(Profiles.ChooseCitizen(profile, "courier", false, () => true));
            Assert.IsNull(Profiles.ChooseCitizen(profile, "skater", true, () => true));
            Assert.AreEqual(1, profile.history.Count);
            CollectionAssert.AreEqual(new[] { "citizen/skater" }, profile.owned);
            Assert.AreEqual("skater", PixelCitizen.Selected(profile).Id);
        }

        [Test]
        public void FailedCitizenPurchaseRestoresHistoryAndSelection()
        {
            var profile = new PlayerProfile { wallet = 100, pixelCitizen = "courier" };
            profile.owned.Add("legacy");
            var owned = profile.owned;
            var history = profile.history;
            Assert.IsNotNull(Profiles.ChooseCitizen(profile, "robot", true, () => false));
            Assert.AreEqual(100, profile.wallet);
            Assert.AreSame(owned, profile.owned);
            Assert.AreSame(history, profile.history);
            Assert.AreEqual("courier", profile.pixelCitizen);
            Assert.IsNotNull(Profiles.ChooseCitizen(profile, "student", false, () => false));
            Assert.AreEqual("courier", profile.pixelCitizen);
        }

        [Test]
        public void CitizenSpritesHaveDistinctPortraitsAndWalkingFrames()
        {
            var names = new System.Collections.Generic.HashSet<string>();
            var faces = new System.Collections.Generic.HashSet<string>();
            int free = 0, levels = 0, paid = 0, cases = 0;
            foreach (var citizen in PixelCitizen.All)
            {
                Assert.IsTrue(names.Add(citizen.Id));
                if (citizen.CaseOnly) cases++;
                else if (citizen.Price > 0) paid++;
                else if (citizen.Level > 1) levels++;
                else free++;
                var face = new System.Text.StringBuilder();
                foreach (var c in citizen.Pixels(-1)) face.Append(c.r).Append(',').Append(c.g).Append(',').Append(c.b);
                Assert.IsTrue(faces.Add(face.ToString()));
                for (int i = 0; i < PixelCitizen.Frames; i++)
                {
                    var pixels = citizen.Pixels(i);
                    Assert.AreEqual(16 * 24, pixels.Length);
                    Assert.IsTrue(System.Array.Exists(pixels, p => p.a > 0));
                    Assert.AreSame(pixels, citizen.Pixels(i + PixelCitizen.Frames));
                }
                CollectionAssert.AreNotEqual(citizen.Pixels(0), citizen.Pixels(2));
            }
            Assert.AreEqual(4, free);
            Assert.AreEqual(10, levels);
            Assert.AreEqual(10, paid);
            Assert.AreEqual(5, cases);
        }

        [Test]
        public void SceneryPreviewOnlyCommitsVisualOptionsOnApply()
        {
            var original = new DisplaySettings { menuPalette = 2, menuLight = 1, menuKeyArt = true,
                menuTrafficMode = 0, reducedMotion = true };
            var preview = new MainMenuView.SceneryOptions(original);
            Assert.IsTrue(preview.Paused);
            preview.Palette = 1;
            preview.Light = 2;
            preview.Artwork = false;
            preview.Festive = true;
            preview.Traffic = 1;
            Assert.IsFalse(preview.Paused);
            Assert.AreEqual(2, original.menuPalette);
            Assert.AreEqual(1, original.menuLight);
            Assert.IsTrue(original.menuKeyArt);
            Assert.IsFalse(original.menuFestive);
            Assert.IsTrue(original.PauseMenuTraffic);
            preview.CopyTo(original);
            Assert.AreEqual(1, original.menuPalette);
            Assert.AreEqual(2, original.menuLight);
            Assert.IsFalse(original.menuKeyArt);
            Assert.IsTrue(original.menuFestive);
            Assert.IsTrue(original.reducedMotion);
            Assert.IsFalse(original.PauseMenuTraffic);
        }

        [Test]
        public void PreviewTrafficMatchesEveryMotionSetting()
        {
            foreach (bool reduced in new[] { true, false })
                for (int i = 0; i <= 2; i++)
                {
                    var value = new DisplaySettings { reducedMotion = reduced, menuTrafficMode = i };
                    Assert.AreEqual(value.PauseMenuTraffic, new MainMenuView.SceneryOptions(value).Paused);
                }
        }

        [Test]
        public void MapDiagramKeepsAspectAndPadding()
        {
            foreach (float width in new[] { 70f, 160f, 205f, 440f })
            {
                var min = MainMenuView.CityDiagram.Project(0, 0, width, 106);
                var max = MainMenuView.CityDiagram.Project(1, 1, width, 106);
                Assert.GreaterOrEqual(min.x, 6.99f);
                Assert.GreaterOrEqual(min.y, 6.99f);
                Assert.AreEqual(width, min.x + max.x, 0.001f);
                Assert.AreEqual(106, min.y + max.y, 0.001f);
                Assert.AreEqual(BoardLayout.WorldWidth / BoardLayout.WorldDepth,
                    (max.x - min.x) / (max.y - min.y), 0.001f);
            }
        }

        [Test]
        public void RoadSupplyHasStableLimitsAndAutoMode()
        {
            Assert.AreEqual(0, MainMenuView.StepPieces(0, -1));
            Assert.AreEqual(0, MainMenuView.StepPieces(15, -1));
            Assert.AreEqual(15, MainMenuView.StepPieces(0, 1));
            Assert.AreEqual(40, MainMenuView.StepPieces(40, 1));
            Assert.AreEqual(0, MainMenuView.StepPieces(-10, 1));
            for (int n = 15; n <= 35; n += 5)
                Assert.AreEqual(n, MainMenuView.StepPieces(MainMenuView.StepPieces(n, 1), -1));
        }

        [Test]
        public void SetupListsDescribeTheRules()
        {
            Assert.AreEqual("1:30", MainMenuView.TimerTitle(90));
            Assert.AreEqual(LocalizationService.Get("menu.new_game.no_timer"), MainMenuView.TimerTitle(0));
            foreach (CityHighways.Core.MagnateDifficulty level in System.Enum.GetValues(typeof(CityHighways.Core.MagnateDifficulty)))
            {
                var rules = CityHighways.Core.MagnateConfig.For(level);
                var text = MainMenuView.MagnateDetails(level);
                StringAssert.Contains("+" + rules.BuildPointsPerRound, text);
                StringAssert.Contains((int)System.Math.Round(rules.RewardMultiplier * 100) + "%", text);
            }
            Assert.AreNotEqual(MainMenuView.CoopDetails(0, 2), MainMenuView.CoopDetails(0, 5));
            Assert.AreNotEqual(MainMenuView.CoopDetails(1, 3), MainMenuView.CoopDetails(2, 3));
        }

        [Test]
        public void DisconnectRejectsReplacedOrMovedSeat()
        {
            var guest = new CityHighways.Net.NetSeat { name = "Guest" };
            var roster = new[] { new CityHighways.Net.NetSeat(), guest };
            Assert.IsFalse(MenuOnlinePage.CanRemoveSeat(roster, 0, roster[0]));
            Assert.IsTrue(MenuOnlinePage.CanRemoveSeat(roster, 1, guest));
            Assert.IsFalse(MenuOnlinePage.CanRemoveSeat(roster, 2, guest));
            roster[1] = new CityHighways.Net.NetSeat { name = guest.name };
            Assert.IsFalse(MenuOnlinePage.CanRemoveSeat(roster, 1, guest));
        }

        [Test]
        public void TutorialShortcutSkipsCompletedModes()
        {
            Assert.AreEqual(GameMode.Magnate, MainMenuView.NextLesson(false, true, true));
            Assert.AreEqual(GameMode.Classic, MainMenuView.NextLesson(true, false, false));
            Assert.AreEqual(GameMode.Coop, MainMenuView.NextLesson(true, true, false));
            Assert.IsNull(MainMenuView.NextLesson(true, true, true));
        }

        [Test]
        public void StylePreviewCombinesSlotsWithoutSpendingOrEquipping()
        {
            var profile = new PlayerProfile { wallet = 25, title = "original" };
            var picks = new System.Collections.Generic.Dictionary<ShopKind, ShopItem>();
            var emblem = new ShopItem("badge", ShopKind.Emblem, "Badge", 20);
            var title = new ShopItem("title", ShopKind.Title, "Title", 15);
            var frame = new ShopItem("frame", ShopKind.Frame, "Frame", 500, exclusive: true);
            MenuProfilePage.ToggleStyle(picks, emblem);
            MenuProfilePage.ToggleStyle(picks, title);
            MenuProfilePage.ToggleStyle(picks, frame);
            Assert.AreEqual(3, picks.Count);
            Assert.AreEqual(35L, MenuProfilePage.StyleCost(profile, picks.Values));
            var reward = new ShopItem("reward", ShopKind.Title, "Reward", 80, mastery: true);
            MenuProfilePage.ToggleStyle(picks, reward);
            Assert.AreSame(reward, picks[ShopKind.Title]);
            Assert.AreEqual(20L, MenuProfilePage.StyleCost(profile, picks.Values));
            MenuProfilePage.ToggleStyle(picks, reward);
            Assert.IsFalse(picks.ContainsKey(ShopKind.Title));
            Assert.AreSame(emblem, picks[ShopKind.Emblem]);
            Assert.AreEqual("original", profile.title);
            Assert.AreEqual(25, profile.wallet);
            Assert.IsEmpty(profile.owned);
            Assert.IsEmpty(profile.history);
        }

        [Test]
        public void StyleFiltersRespectPriceOwnershipAndRewards()
        {
            var profile = new PlayerProfile { wallet = 15 };
            var item = new ShopItem("one", ShopKind.Title, "Title", 15);
            var reward = new ShopItem("two", ShopKind.Frame, "Frame", 1, mastery: true);
            Assert.IsTrue(MenuProfilePage.MatchesStyle(profile, item, MenuProfilePage.StyleFilter.Affordable));
            Assert.IsFalse(MenuProfilePage.MatchesStyle(profile, reward, MenuProfilePage.StyleFilter.Affordable));
            Assert.IsTrue(MenuProfilePage.MatchesStyle(profile, reward, MenuProfilePage.StyleFilter.Rewards));
            profile.wallet--;
            Assert.IsFalse(MenuProfilePage.MatchesStyle(profile, item, MenuProfilePage.StyleFilter.Affordable));
            profile.owned.Add(item.Id);
            profile.Equip(item.Kind, item.Id);
            Assert.IsTrue(MenuProfilePage.MatchesStyle(profile, item, MenuProfilePage.StyleFilter.Owned));
            Assert.IsTrue(MenuProfilePage.MatchesStyle(profile, item, MenuProfilePage.StyleFilter.Equipped));
            Assert.AreEqual(0L, MenuProfilePage.StyleCost(profile, new[] { item }));
        }

        [TestCase(0, 0, 0, 0)]
        [TestCase(12, 1, 0, 12)]
        [TestCase(13, 1, 12, 13)]
        [TestCase(400, int.MaxValue, 396, 400)]
        [TestCase(400, -1, 0, 12)]
        public void MenuPageClampsBothEnds(int count, int page, int start, int end)
        {
            var window = MenuPager.Window(count, 12, page);
            Assert.AreEqual(start, window.start);
            Assert.AreEqual(end, window.end);
        }

        [Test]
        public void RuleSearchKeepsAllMatchesAndPrefersExactTitles()
        {
            var index = new System.Collections.Generic.List<(int section, string text)>();
            for (int i = 0; i < 45; i++) index.Add((i, "Route " + i + " through the city"));
            index.Add((7, "City route"));
            index.Add((7, "City route"));
            index.Add((8, "City route"));
            index.Add((9, "City only"));
            var hits = RulesView.SearchRules(index, "city ROUTE");
            Assert.AreEqual(47, hits.Count);
            Assert.AreEqual(7, hits[0].section);
            Assert.AreEqual(8, hits[1].section);
            Assert.AreEqual(44, hits[46].section);
        }

        [TestCase("all", "2026 125", true)]
        [TestCase("income", "shop", false)]
        [TestCase("spent", "SHOP jacket", true)]
        [TestCase("shop", "23.12", false)]
        [TestCase("daily", "", false)]
        public void WalletUsesSourceSignAndSearch(string filter, string query, bool expected)
        {
            var entry = new WalletEntry { time = "2026-12-23 09:00", amount = -125, source = "shop" };
            Assert.AreEqual(expected, MenuProfilePage.MatchesWallet(entry, filter, MenuSearchBar.Terms(query), "Shop", "Jacket"));
        }

        [TestCase(0f, "—")]
        [TestCase(-1f, "—")]
        [TestCase(float.NaN, "—")]
        [TestCase(float.PositiveInfinity, "—")]
        [TestCase(3661.9f, "01:01:01")]
        [TestCase(90000f, "25:00:00")]
        public void SaveTimeDoesNotWrapAtMidnight(float seconds, string expected) =>
            Assert.AreEqual(expected, MainMenuView.SaveDuration(seconds));

        [Test]
        public void UnknownSaveMapIsNotPresentedAsFirstCity()
        {
            var setup = new GameSetup { mapResourcePath = "unlisted-map" };
            Assert.AreNotEqual(GameSetup.Maps[0].DisplayTitle, MainMenuView.SaveMapTitle(setup));
            setup.mapResourcePath = GameSetup.Maps[1].Path;
            Assert.AreEqual(GameSetup.Maps[1].DisplayTitle, MainMenuView.SaveMapTitle(setup));
        }

        [TestCase("Камера и масштаб", " МАСШ кам ", true)]
        [TestCase("Camera rotation speed", "speed  CAM", true)]
        [TestCase("Camera rotation speed", "speed music", false)]
        [TestCase(null, "   ", true)]
        [TestCase(null, "online", false)]
        public void SearchRequiresEveryWord(string text, string query, bool expected) =>
            Assert.AreEqual(expected, MenuSearchBar.Matches(text, MenuSearchBar.Terms(query)));

        [TestCase(true, true, "city", true)]
        [TestCase(false, true, "city", false)]
        [TestCase(false, false, "night CITY", true)]
        [TestCase(true, false, "other", false)]
        public void LobbyFilterCombinesNameAndAvailability(bool canJoin, bool onlyFree, string query, bool expected) =>
            Assert.AreEqual(expected, MenuOnlinePage.MatchesLobby("City at night", canJoin, onlyFree, MenuSearchBar.Terms(query)));

        [TestCase("Победа в городе", " ПОБЕДА ", true)]
        [TestCase("Build a bridge", "BRIDGE", true)]
        [TestCase("Build a bridge", "tunnel", false)]
        [TestCase("Build a bridge", "  ", true)]
        public void GoalSearchIgnoresCaseAndOuterSpaces(string text, string query, bool expected) =>
            Assert.AreEqual(expected, MenuProfilePage.MatchesGoal(text, query));

        [Test]
        public void GoalUsesRelativeProgressThenRewardAndSkipsUnlocked()
        {
            var profile = new PlayerProfile();
            var a = new Achievement { Id = "a", Progress = _ => 40, Target = 100, Reward = 20 };
            var b = new Achievement { Id = "b", Progress = _ => 1, Target = 2, Reward = 1 };
            var c = new Achievement { Id = "c", Progress = _ => 2, Target = 4, Reward = 2 };
            var goals = new[] { a, b, c, new Achievement { Id = "single", Reward = 100 } };
            Assert.AreSame(c, MenuProfilePage.NextGoal(profile, goals));
            profile.achievements.Add(c.Id);
            Assert.AreSame(b, MenuProfilePage.NextGoal(profile, goals));
            profile.achievements.Add(b.Id);
            profile.achievements.Add(a.Id);
            Assert.IsNull(MenuProfilePage.NextGoal(profile, goals));
        }

        [TestCase(GameMode.Classic, 1)]
        [TestCase(GameMode.Coop, 2)]
        [TestCase(GameMode.Magnate, 3)]
        public void TutorialOpensMatchingBookLesson(GameMode mode, int expected)
        {
            Assert.AreEqual(expected, PlayerBookView.LessonPage(mode));
            var page = new PlayerBookPage(new UnityEngine.UIElements.VisualElement(), () => { }, _ => { });
            page.Open(new PlayerProfile(), expected);
            Assert.AreEqual(expected, page.CurrentPage);
            page.Close();
        }

        [TestCase(0, 4, true)]
        [TestCase(3, 4, true)]
        [TestCase(4, 4, false)]
        [TestCase(5, 4, false)]
        [TestCase(-1, 4, false)]
        [TestCase(0, 0, false)]
        public void LobbySeatAvailability(int players, int capacity, bool available) =>
            Assert.AreEqual(available, MenuOnlinePage.HasFreeSeat(players, capacity));

        [TestCase(false)]
        [TestCase(true)]
        public void MapAndScenarioChoiceChangeOnlyTheirOwnField(bool cooperative)
        {
            var setup = new GameSetup { magnate = false, cooperative = cooperative, scenario = 0 };
            int last = GameSetup.Maps.Length - 1;
            Assert.IsTrue(MainMenuView.SelectSetupChoice(setup, true, last));
            Assert.AreEqual(GameSetup.Maps[last].Path, setup.mapResourcePath);
            Assert.AreEqual(0, setup.scenario);
            Assert.IsTrue(MainMenuView.SelectSetupChoice(setup, false, 1));
            Assert.AreEqual(1, setup.scenario);
            Assert.AreEqual(GameSetup.Maps[last].Path, setup.mapResourcePath);
            Assert.AreEqual(cooperative, setup.cooperative);
        }

        [Test]
        public void SetupPickerRejectsInvalidAndGeneratedCitySelections()
        {
            var setup = new GameSetup { magnate = true, scenario = 2, mapResourcePath = "saved" };
            Assert.IsFalse(MainMenuView.SelectSetupChoice(setup, true, 0));
            Assert.IsFalse(MainMenuView.SelectSetupChoice(setup, false, 0));
            setup.magnate = false;
            Assert.IsFalse(MainMenuView.SelectSetupChoice(setup, true, GameSetup.Maps.Length));
            Assert.IsFalse(MainMenuView.SelectSetupChoice(setup, false, -1));
            Assert.AreEqual(2, setup.scenario);
            Assert.AreEqual("saved", setup.mapResourcePath);
        }

        [TestCase(true, true, true, "2026-12-16 12:00", true)]
        [TestCase(false, true, true, "2026-12-20 12:00", false)]
        [TestCase(true, false, true, "2026-12-20 12:00", false)]
        [TestCase(true, true, false, "2026-12-20 12:00", false)]
        [TestCase(true, true, true, "2026-12-16 11:59", false)]
        [TestCase(true, true, true, "2026-12-23 12:01", false)]
        [TestCase(true, true, true, "", false)]
        public void HistoryIntersectsFilters(bool won, bool online, bool replay, string date, bool expected)
        {
            var game = new GameStat { online = online, date = date };
            var filter = StatsView.HistoryFilter.Wins | StatsView.HistoryFilter.Online |
                StatsView.HistoryFilter.Week | StatsView.HistoryFilter.Replay;
            var now = new System.DateTime(2026, 12, 23, 12, 0, 0);
            Assert.AreEqual(expected, StatsView.IncludesGame(filter, game, won, replay, now));
            Assert.IsTrue(StatsView.IncludesGame(StatsView.HistoryFilter.All, game, won, replay, now));
        }

        [TestCase("marina 2026 париж", true)]
        [TestCase("marina 2025", false)]
        [TestCase("  пАриЖ ", true)]
        [TestCase("ari", true)]
        [TestCase("23.12", true)]
        [TestCase("2026-12", true)]
        [TestCase("   ", true)]
        [TestCase("Moscow", false)]
        public void SearchHistoryByMapPlayerAndDate(string term, bool found)
        {
            var game = new GameStat { map = "Париж", date = "2026-12-23 09:15",
                results = new[] { new PlayerStat { name = "Marina" } } };
            Assert.AreEqual(found, StatsView.MatchesQuery(game, term));
        }

        [TestCase(1280, 720, false)]
        [TestCase(960, 600, false)]
        [TestCase(959, 720, true)]
        [TestCase(1280, 599, true)]
        public void PresetCardsAdaptToPanelSize(int width, int height, bool compact)
        {
            Assert.AreEqual(compact, MenuSettingsPage.CompactPresets(width, height));
        }

        [TestCase(DisplaySettings.Preset.LowEnd)]
        [TestCase(DisplaySettings.Preset.Esports)]
        [TestCase(DisplaySettings.Preset.Cinematic)]
        public void PresetIndicatorReflectsActualOptions(DisplaySettings.Preset preset)
        {
            var settings = new DisplaySettings();
            settings.ApplyPreset(preset);
            settings.width = 1280;
            settings.volume = .35f;
            foreach (DisplaySettings.Preset other in System.Enum.GetValues(typeof(DisplaySettings.Preset)))
                Assert.AreEqual(preset == other, MenuSettingsPage.MatchesPreset(settings, other));
            settings.showMinimap = !settings.showMinimap;
            Assert.IsFalse(MenuSettingsPage.MatchesPreset(settings, preset));
        }

        [TestCase(1280, 720)]
        [TestCase(1280, 800)]
        [TestCase(1920, 1080)]
        [TestCase(3440, 1440)]
        [TestCase(800, 600)]
        public void FooterCardsFitBelowHighway(int width, int height)
        {
            float scale = MainMenuView.FooterScale(width, height);
            float space = MenuRoadDeparture.FooterSpace(height);
            Assert.LessOrEqual(MenuRoadDeparture.FooterHeight * scale, space + .01f);
            Assert.LessOrEqual(space, 100f);
            Assert.AreEqual(height, MenuRoadDeparture.RoadTopY(height) + height * MenuRoadDeparture.RoadHeight + space, .01f);
            float row = MainMenuView.FooterWidth(width / scale);
            Assert.LessOrEqual((row + 36f) * scale, width + .01f);
            Assert.AreEqual(18f * scale, (width - row * scale) / 2, .01f);
            Assert.GreaterOrEqual(row - 480f - MainMenuView.BulletinWidth, HomePromenade.MinimumGap - .01f);
            if (width >= 1280) Assert.Greater((row - 480 - MainMenuView.BulletinWidth) * scale, 400f);
        }

        [TestCase(0, false, true)]
        [TestCase(0, true, false)]
        [TestCase(1, true, true)]
        [TestCase(1, false, true)]
        [TestCase(2, false, false)]
        [TestCase(2, true, false)]
        public void MenuTrafficCanMoveIndependentlyOfTransitions(int mode, bool reduced, bool moving)
        {
            var settings = new DisplaySettings { menuTrafficMode = mode, reducedMotion = reduced };
            var restored = DisplaySettings.FromJson(JsonUtility.ToJson(settings));
            var highway = new MenuHighwayOverlay();
            highway.Tick(0.5f, restored.PauseMenuTraffic);
            Assert.AreEqual(moving, highway.TrafficTime > 0f);
            Assert.AreEqual(reduced, restored.reducedMotion);
            float before = highway.TrafficTime;
            highway.Tick(0.5f, true);
            Assert.AreEqual(before, highway.TrafficTime);
            highway.Tick(0.5f, false);
            Assert.Greater(highway.TrafficTime, before);
        }

        [Test]
        public void ExistingReducedMotionSettingsKeepTrafficStill()
        {
            var settings = DisplaySettings.FromJson("{\"reducedMotion\":true}");
            Assert.IsTrue(settings.PauseMenuTraffic);
        }

        [Test]
        public void ShippedStyleCanBeOpenedAsAResourcesAsset()
        {
            var style = MainMenuStyle.Current;
            Assert.IsNotNull(style,
                "MainMenuStyle.asset must be under Resources/CityHighways/UI.");
        }

        [Test]
        public void MissingStyleHasBackwardsCompatibleFallbacks()
        {
            Assert.AreEqual(480f, MenuHomeActionLayout.WidthFor(null));
            Assert.AreEqual(58f, MenuHomeActionLayout.PrimaryHeightFor(null));
            Assert.AreEqual(46f, MenuHomeActionLayout.SecondaryHeightFor(null));
            Assert.AreEqual(4f, MenuHomeActionLayout.InsidePairGapFor(null));
            Assert.AreEqual(12f, MenuHomeActionLayout.BetweenGroupsGapFor(null));
            Assert.AreEqual(17f, MenuHomeActionLayout.SecondaryFontSizeFor(null));
        }

        [Test]
        public void IndependentEditorChangesFlowIntoRuntimeMetrics()
        {
            var style = ScriptableObject.CreateInstance<MainMenuStyle>();
            try
            {
                style.buttonWidth = 530f;
                style.primaryHeight = 64f;
                style.secondaryHeight = 38f;
                style.insidePairGap = 6f;
                style.betweenGroupsGap = 15f;
                style.secondaryFontSize = 19f;
                Assert.AreEqual(530f, MenuHomeActionLayout.WidthFor(style));
                Assert.AreEqual(64f, MenuHomeActionLayout.PrimaryHeightFor(style));
                Assert.AreEqual(38f, MenuHomeActionLayout.SecondaryHeightFor(style));
                Assert.AreEqual(6f, MenuHomeActionLayout.InsidePairGapFor(style));
                Assert.AreEqual(15f, MenuHomeActionLayout.BetweenGroupsGapFor(style));
                Assert.AreEqual(19f, MenuHomeActionLayout.SecondaryFontSizeFor(style));
            }
            finally { Object.DestroyImmediate(style); }
        }

        [Test]
        public void InvalidManualAssetEditsAreClamped()
        {
            var style = ScriptableObject.CreateInstance<MainMenuStyle>();
            try
            {
                style.buttonWidth = -999f;
                style.primaryHeight = 999f;
                style.secondaryHeight = -2f;
                style.insidePairGap = -10f;
                style.betweenGroupsGap = 900f;
                style.secondaryFontSize = 99f;
                Assert.AreEqual(320f, MenuHomeActionLayout.WidthFor(style));
                Assert.AreEqual(85f, MenuHomeActionLayout.PrimaryHeightFor(style));
                Assert.AreEqual(30f, MenuHomeActionLayout.SecondaryHeightFor(style));
                Assert.AreEqual(0f, MenuHomeActionLayout.InsidePairGapFor(style));
                Assert.AreEqual(30f, MenuHomeActionLayout.BetweenGroupsGapFor(style));
                Assert.AreEqual(24f, MenuHomeActionLayout.SecondaryFontSizeFor(style));
            }
            finally { Object.DestroyImmediate(style); }
        }

        [Test]
        public void RealAssetUsesSameRuntimeValues()
        {
            var style = MainMenuStyle.Current;
            Assert.IsNotNull(style);
            Assert.AreEqual(MenuHomeActionLayout.WidthFor(style), MenuHomeActionLayout.Width);
            Assert.AreEqual(MenuHomeActionLayout.PrimaryHeightFor(style),
                MenuHomeActionLayout.PrimaryHeight);
            Assert.AreEqual(MenuHomeActionLayout.SecondaryHeightFor(style),
                MenuHomeActionLayout.SecondaryHeight);
        }

        [Test]
        public void EditorCanChangeTitleAndNewsDimensionsWithoutCodeUpdates()
        {
            Assert.That(MenuHomeActionLayout.LogoFontSize, Is.InRange(42f, 90f));
            Assert.That(MenuHomeActionLayout.SubtitleFontSize, Is.InRange(12f, 25f));
            Assert.That(MenuHomeActionLayout.NewsWidth, Is.InRange(450f, 1000f));
            Assert.That(MenuHomeActionLayout.NewsMinHeight, Is.InRange(36f, 90f));
            Assert.That(MenuHomeActionLayout.NewsBottomGap, Is.InRange(0f, 32f));
        }

        [Test]
        public void CenterVeilAllowsUserToRemoveDarkening()
        {
            Assert.AreEqual(0f, MenuLegibilityVeil.Opacity(0.5f, 0.5f, 0f), 0.0001f);
            Assert.Greater(MenuLegibilityVeil.Opacity(0.5f, 0.5f, 0.7f),
                MenuLegibilityVeil.Opacity(0.5f, 0.5f, 0.2f));
        }

        [Test]
        public void CenterVeilOpacityIsClampedToReasonableLimits()
        {
            Assert.AreEqual(MenuLegibilityVeil.Opacity(0.5f, 0.5f, 0.8f),
                MenuLegibilityVeil.Opacity(0.5f, 0.5f, 99f), 0.0001f);
            Assert.AreEqual(0f, MenuLegibilityVeil.Opacity(0.5f, 0.5f, -1f), 0.0001f);
        }
    }
}
