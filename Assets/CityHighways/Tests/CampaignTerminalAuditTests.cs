using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class CampaignTerminalAuditTests
    {
        // Evaluate terminal facts on a fresh profile only. Campaign play itself grants no ordinary rewards.
        internal static void AuditRewards(GameFacts facts, string source, int seat)
        {
            var profile = new PlayerProfile { games = 1, wins = facts.Won ? 1 : 0 };
            var date = new System.DateTime(2026, 1, 1);
            var outcome = Achievements.Apply(profile, facts, date);
            var ids = outcome.Unlocked.Select(a => a.Id).ToArray();
            CollectionAssert.AllItemsAreUnique(ids);
            Assert.AreEqual(outcome.Reward, profile.wallet);
            Assert.AreEqual(outcome.Reward, profile.earnedTotal);
            Assert.AreEqual(outcome.Reward, profile.history.Sum(e => e.amount));
            Assert.AreEqual(!facts.Magnate && facts.Won, ids.Contains("first_win"));
            Assert.AreEqual(facts.Cooperative && facts.Won, ids.Contains("coop_win"));
            Assert.AreEqual(!facts.Magnate && facts.Completed > 0, ids.Contains("first_contract"));
            Assert.AreEqual(facts.Magnate && facts.Delivered > 0, ids.Contains("mg_first"));
            Assert.AreEqual(facts.Magnate && facts.Won, ids.Contains("mg_win"));
            if (facts.Magnate)
            {
                Assert.IsFalse(outcome.DailyDone);
                Assert.AreEqual(facts.Won && facts.Difficulty == MagnateDifficulty.Expert, ids.Contains("mg_expert"));
            }
            int entries = profile.history.Count;
            var repeat = Achievements.Apply(profile, facts, date);
            Assert.AreEqual(0, repeat.Reward);
            Assert.AreEqual(entries, profile.history.Count);
            Assert.AreEqual(outcome.Reward, profile.wallet);
            TestContext.WriteLine($"RewardAudit {source} seat={seat} won={facts.Won} " +
                $"achievements={string.Join(",", ids)} daily={outcome.DailyDone} reward={outcome.Reward}");
        }

        [Test]
        public void MountainRoutesContractSample()
        {
            var mission = CampaignCatalog.All.Single(m => m.Id == "mission-03");
            Assert.AreEqual(CampaignGoal.Contracts, mission.Goal);
            var map = CityHighwaysApp.LoadMap(mission.Map);
            Assert.AreEqual(2, mission.Seats);
            // Cross the original pair and all six samples. Only bot decisions vary.
            for (int own = 0; own <= 6; own++)
            for (int rival = 0; rival <= 6; rival++)
            {
                var setup = mission.CreateSetup("Tester", Owner, false);
                var game = new Game(map, setup.PlayerNames(), setup.CreateConfig(), mission.Seed,
                    setup.ResolveCharacters(new System.Random(mission.Seed)));
                int seed = unchecked(mission.Seed * 397 + 71 + own * 101);
                int opponent = unchecked(mission.Seed * 397 + 72 + rival * 101);
                var bots = Enumerable.Range(0, mission.Seats).Select(i =>
                    ClassicBotFactory.Create(i == 0 ? seed : opponent, ClassicBotDifficulty.Standard)).ToArray();
                int actions = 0;
                var opening = new System.Collections.Generic.List<string>();
                var seen = new System.Collections.Generic.HashSet<string>();
                while (game.Phase != GamePhase.GameOver && actions < 5000)
                {
                    var action = bots[game.ActingPlayerIndex].Act(game);
                    for (int seat = 0; seat < mission.Seats; seat++)
                    {
                        foreach (var road in game.Players[seat].Roads)
                        {
                            string key = $"{seat}:{road.Id}";
                            if (seen.Add(key)) opening.Add($"{actions + 1}@{key}");
                        }
                    }
                    Assert.IsTrue(action.Success, $"seed={seed} rival={opponent} step={actions} {action.Error}");
                    actions++;
                }
                Assert.AreEqual(GamePhase.GameOver, game.Phase, $"seed={seed}");
                var facts = GameFacts.Of(game, 0);
                Assert.AreEqual(facts.Won && facts.Completed >= mission.Target, mission.Passed(game));
                var other = GameFacts.Of(game, 1);
                TestContext.WriteLine($"OpeningAudit seed={seed} rival={opponent} roads={string.Join("|", opening.Take(6))} " +
                    $"built={facts.RoadsBuilt} rivalBuilt={other.RoadsBuilt} completed={facts.Completed}");
                TestContext.WriteLine($"RouteAudit seed={seed} rival={opponent} completed={facts.Completed} " +
                    $"piecesLeft={game.Players[0].RoadPieces} rivalPiecesLeft={game.Players[1].RoadPieces} " +
                    $"roads={string.Join("|", opening)}");
                TestContext.WriteLine($"ContractAudit seed={seed} rival={opponent} rivalCompleted={other.Completed} " +
                    $"score={facts.Total} rivalScore={other.Total} completed={facts.Completed} failed={facts.Failed} " +
                    $"won={facts.Won} passed={mission.Passed(game)} actions={actions}");
            }
        }

        const string Owner = "local:abcdefabcdefabcdefabcdefabcdefab";

        [Test, Explicit("Seeded three-policy co-op comparison, 1440 matches")]
        public void CompareCoopLeadPolicies() => ComparePolicies(false);

        [Test, Explicit("Held-out co-op policy comparison, 3456 matches")]
        public void CompareHeldOutCoopLeadPolicies() => ComparePolicies(true);

        [Test, Explicit("Hard seat scaling: 3456 paired games, test-only overrides")]
        public void CompareHardSeatScaling() => ComparePolicies(true, true);

        [Test, Explicit("Mixed Hard team with one rotating training bot, 3456 games")]
        public void CompareMixedHardScaling() => ComparePolicies(true, true, true);

        [Test, Explicit("Matched smart and mixed teams across three difficulties, 6912 games")]
        public void CompareTeamCompositions() => ComparePolicies(true, false, false, true);

        static void ComparePolicies(bool heldOut, bool scaling = false, bool mixed = false, bool controls = false)
        {
            foreach (string city in new[] { "berlin", "paris", "moscow", "amsterdam" })
            {
                var map = CityHighwaysApp.LoadMap("CityHighways/Maps/" + city);
                foreach (var scenario in new[] { ScenarioKind.Standard, ScenarioKind.RepairYear, ScenarioKind.GreaterMoscow })
                foreach (var difficulty in controls ? new[] { CoopDifficultyKind.Easy, CoopDifficultyKind.Normal, CoopDifficultyKind.Hard } : scaling ? new[] { CoopDifficultyKind.Hard } : new[] { CoopDifficultyKind.Normal, CoopDifficultyKind.Hard })
                foreach (int count in heldOut ? new[] { 2, 3, 4, 5 } : new[] { 2, 3, 5 })
                {
                    int start = mixed || controls ? 21120 : scaling ? 20100 : heldOut ? 19100 : scenario == ScenarioKind.Standard ? 18100 : scenario == ScenarioKind.RepairYear ? 18200 : 18300;
                    for (int seed = start; seed < start + (heldOut ? 12 : scenario == ScenarioKind.Standard ? 4 : 8); seed++)
                    foreach (int mode in scaling || controls ? new[] { 0, 2 } : new[] { 0, 1, 2 })
                    for (int trial = 0; trial < (controls ? 2 : scaling ? 3 : 1); trial++)
                    {
                        var config = CooperativeDifficulty.Apply(Scenarios.Apply(new GameConfig(), scenario), difficulty);
                        int delta = count == 2 ? -1 : count - 2;
                        if (scaling && trial == 1) config.CoopOrdersToWinByPlayers[count] += delta;
                        if (scaling && trial == 2) config.CoopCrisisMax -= delta;
                        var game = new Game(map, Enumerable.Range(1, count).Select(i => "P" + i).ToArray(), config, seed);
                        bool training = mixed || (controls && trial == 1);
                        var bots = Enumerable.Range(0, count).Select(i => ClassicBotFactory.Create(seed * 397 + i + 71,
                            training && i == seed % count ? ClassicBotDifficulty.Training : ClassicBotDifficulty.Standard)).ToArray();
                        var plan = new CoopOrderPlan();
                        string previous = "";
                        int actions = 0;
                        while (game.Phase != GamePhase.GameOver && actions < 5000)
                        {
                            string ids = string.Join(",", game.CityOrders.Select(o => o.Contract.Id));
                            if (mode > 0 && previous != ids)
                            {
                                previous = ids;
                                var advice = new CoopRouteAdvice(game, -1);
                                plan = plan.SuggestLeads(game.CityOrders, game.Players.Select(p => p.RoadPieces).ToArray(),
                                    mode == 1 ? null : (System.Func<string, int, bool>)advice.Eligible);
                                foreach (var bot in bots.OfType<SmartBot>()) bot.OrderPriority = plan.Priority;
                            }
                            var action = bots[game.ActingPlayerIndex].Act(game);
                            Assert.IsTrue(action.Success, action.Error);
                            actions++;
                        }
                        Assert.AreEqual(GamePhase.GameOver, game.Phase);
                        TestContext.WriteLine($"{city},{scenario},{difficulty},{count},{seed},{mode},{game.CoopWon},{game.OrdersDone},{game.OrdersFailed},{game.Crisis},{actions}" + (controls || mixed ? $",{trial},{training},{game.Crisis >= game.CrisisMax}" : scaling ? $",{trial}" : ""));
                    }
                }
            }
        }

        [TestCase("berlin", CoopDifficultyKind.Easy)]
        [TestCase("berlin", CoopDifficultyKind.Normal)]
        [TestCase("berlin", CoopDifficultyKind.Hard)]
        [TestCase("paris", CoopDifficultyKind.Easy)]
        [TestCase("paris", CoopDifficultyKind.Normal)]
        [TestCase("paris", CoopDifficultyKind.Hard)]
        public void NewCityCoopReachesTerminalStateAtEveryDifficulty(string city, CoopDifficultyKind difficulty)
        {
            var map = CityHighwaysApp.LoadMap("CityHighways/Maps/" + city);
            var report = BalanceSimulation.Run(new BalanceRunOptions
            {
                mode = BalanceMode.Cooperative, policy = BalancePolicy.Smart, mapId = city,
                scenario = ScenarioKind.Standard, coopDifficulty = difficulty, players = 3,
                firstSeed = 17100, matches = 1
            }, map);
            Assert.AreEqual(1, report.completed, city + "/" + difficulty);
            Assert.AreEqual(0, report.rejectedActions);
            Assert.AreEqual(0, report.actionLimitReached);
            var row = report.matches.Single();
            Assert.AreEqual("GameOver", row.phase);
            Assert.AreEqual(3, row.seats.Length);
            TestContext.WriteLine($"coop/{city}/{difficulty} actions={row.actions} won={row.teamWon} outcome={row.detail}");
        }
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        [TestCase(7)]
        [TestCase(8)]
        [TestCase(9)]
        [TestCase(10)]
        [TestCase(11)]
        public void ActualMissionCompletesAndDebriefMatchesReplay(int index)
        {
            var mission = CampaignCatalog.All[index];
            var setup = mission.CreateSetup("Tester", Owner, false);
            var map = CityHighwaysApp.LoadMap(mission.Map);
            var game = new Game(map, setup.PlayerNames(), setup.CreateConfig(), mission.Seed,
                setup.ResolveCharacters(new System.Random(mission.Seed)));
            Assert.IsFalse(mission.Evaluate(game).Finished);
            Assert.IsFalse(mission.Passed(game));
            Assert.IsNotEmpty(CampaignText.LiveGoal(mission, game));
            var bots = Enumerable.Range(0, mission.Seats).Select(seat =>
                ClassicBotFactory.Create(unchecked(mission.Seed * 397 + seat + 71), ClassicBotDifficulty.Standard)).ToArray();
            int actions = 0;
            while (game.Phase != GamePhase.GameOver && actions < 5000)
            {
                if (actions % 12 == 0 && game.Phase == GamePhase.AwaitingAction)
                {
                    var live = new CampaignMissionPanel.Progress(mission, game);
                    Assert.IsFalse(live.Final);
                    Assert.AreEqual(0, live.Earned);
                    Assert.AreEqual(mission.Coop ? mission.Seats : 1, live.Companies.Count);
                    foreach (var company in live.Companies)
                    {
                        if (!mission.Coop) Assert.AreEqual(0, company.seat);
                        var contracts = game.Players[company.seat].Contracts;
                        Assert.AreEqual(contracts.Count, company.done + company.remaining);
                        Assert.AreEqual(contracts.Count(c => game.CheckContract(company.seat, c).Completed), company.done);
                    }
                }
                if (mission.Coop && actions % 12 == 0 && game.Phase == GamePhase.AwaitingAction)
                {
                    var forecast = game.NextCrisis;
                    Assert.AreEqual(game.CityOrders.Count(o => o.RoundsLeft <= 1), forecast.Due);
                    Assert.AreEqual(game.Crisis + forecast.Growth + forecast.ExpiryCost, forecast.Projected);
                    var hidden = new CoopRouteAdvice(game, -1);
                    var current = new CoopRouteAdvice(game, game.CurrentPlayerIndex);
                    foreach (var order in game.CityOrders)
                    {
                        string id = order.Contract.Id;
                        var roads = CoopRouteAdvice.MissingRoads(game, order.Contract);
                        Assert.AreEqual(roads.Count, roads.Select(r => r.Id).Distinct().Count());
                        foreach (var road in roads)
                        {
                            Assert.IsNull(game.GetRoadOwner(road.Id));
                            Assert.IsTrue(game.Players.Any(p => game.CanPlanRoad(p.Index, road.Id)));
                        }
                        Assert.AreEqual(roads.Any(r => game.CanBuildRoadFree(r.Id) || game.GetPaymentOptions(r.Id).Count > 0), current.Ready(id));
                        Assert.IsFalse(hidden.Ready(id));
                        if (current.Ready(id)) Assert.IsTrue(current.Eligible(id, game.CurrentPlayerIndex));
                        for (int i = 0; i < mission.Seats; i++)
                            Assert.AreEqual(hidden.Eligible(id, i), current.Eligible(id, i));
                    }
                }
                var action = bots[game.ActingPlayerIndex].Act(game);
                Assert.IsTrue(action.Success, mission.Id + " action " + actions + ": " + action.Error);
                actions++;
            }
            Assert.AreEqual(GamePhase.GameOver, game.Phase, mission.Id);
            for (int seat = 0; seat < game.Players.Count; seat++)
            {
                var facts = GameFacts.Of(game, seat);
                Assert.AreEqual(mission.Coop, facts.Cooperative);
                if (mission.Coop) Assert.AreEqual(game.Result.TeamWon, facts.Won, mission.Id);
                AuditRewards(facts, mission.Id, seat);
            }
            var outcome = mission.Evaluate(game);
            bool victory = mission.Coop ? game.Result.TeamWon : game.Result.Winners.Any(w => w.PlayerIndex == 0);
            bool objective = true;
            int actual = 0;
            switch (mission.Goal)
            {
                case CampaignGoal.Contracts:
                    actual = game.Result.Ranking.Single(s => s.PlayerIndex == 0).CompletedContracts;
                    objective = actual >= mission.Target; break;
                case CampaignGoal.Bridges:
                    actual = game.Players[0].Roads.Count(r => r.IsBridge);
                    objective = actual >= mission.Target; break;
                case CampaignGoal.RoadPieces:
                    actual = game.Players[0].Roads.Sum(r => r.Length);
                    objective = actual >= mission.Target; break;
                case CampaignGoal.TeamCrisis:
                    actual = game.Crisis;
                    objective = actual <= mission.Target; break;
            }
            Assert.IsTrue(outcome.Finished);
            Assert.AreEqual(victory, outcome.Victory);
            Assert.AreEqual(mission.Goal != CampaignGoal.Win, outcome.HasObjective);
            Assert.AreEqual(objective, outcome.ObjectiveMet);
            Assert.AreEqual(actual, outcome.Actual);
            Assert.AreEqual(actual, mission.CurrentAmount(game), mission.Id);
            if (outcome.HasObjective)
                StringAssert.Contains(actual.ToString(), CampaignText.LiveGoal(mission, game));
            Assert.AreEqual(victory && objective, outcome.Passed);
            Assert.AreEqual(outcome.Passed, mission.Passed(game));
            var save = game.CreateSave();
            var replay = Game.Replay(map, save.start, save.history);
            Assert.IsTrue(game.SameGameState(replay));
            if (mission.Coop)
            {
                Assert.AreEqual(game.OrdersDone, replay.OrdersDone);
                Assert.AreEqual(game.OrdersFailed, replay.OrdersFailed);
                Assert.AreEqual(game.Crisis, replay.Crisis);
                foreach (var member in game.Result.Ranking)
                {
                    int seat = member.PlayerIndex;
                    var roads = game.Players[seat].Roads;
                    var restored = replay.Players[seat].Roads;
                    Assert.AreEqual(roads.Count, restored.Count);
                    Assert.AreEqual(roads.Sum(r => r.Length), restored.Sum(r => r.Length));
                    Assert.AreEqual(roads.Count(r => r.IsBridge), restored.Count(r => r.IsBridge));
                    var score = replay.Result.Ranking.Single(r => r.PlayerIndex == seat);
                    Assert.AreEqual(member.CompletedContracts, score.CompletedContracts);
                    Assert.AreEqual(member.Total, score.Total);
                }
            }
            Assert.AreEqual(mission.Medal(game), mission.Medal(replay));
            var final = new CampaignMissionPanel.Progress(mission, game);
            var restoredProgress = new CampaignMissionPanel.Progress(mission, replay);
            var counted = game.Result.Ranking.Where(s => mission.Coop || s.PlayerIndex == 0).ToArray();
            Assert.IsTrue(final.Final);
            Assert.AreEqual(counted.Sum(s => s.CompletedContracts), final.Completed);
            Assert.AreEqual(counted.Sum(s => s.FailedContracts), final.Remaining);
            Assert.AreEqual(mission.Medal(game), final.Earned);
            Assert.AreEqual(final.Earned, restoredProgress.Earned);
            CollectionAssert.AreEqual(final.Companies, restoredProgress.Companies);
            Assert.AreEqual(mission.Passed(game), !string.IsNullOrEmpty(CampaignText.MedalFeedback(mission, game)));
            var after = mission.Evaluate(replay);
            Assert.AreEqual(outcome.Passed, after.Passed);
            Assert.AreEqual(outcome.Victory, after.Victory);
            Assert.AreEqual(outcome.Actual, after.Actual);
            Assert.AreEqual(outcome.ObjectiveMet, after.ObjectiveMet);
            var wrongMode = CampaignCatalog.All.First(m => m.Coop != mission.Coop);
            Assert.IsFalse(wrongMode.Evaluate(game).Finished);
            Assert.IsFalse(wrongMode.Passed(game));
            int completed = index;
            Assert.AreEqual(outcome.Passed ? index + 1 : index,
                outcome.Passed ? CampaignCatalog.Advance(mission.Id, completed) : completed);
            string old = LocalizationService.Language;
            try
            {
                foreach (string language in new[] { "ru", "en" })
                {
                    LocalizationService.SetLanguage(language, savePreference: false);
                    string text = CampaignText.Debrief(mission, outcome);
                    Assert.IsNotEmpty(text);
                    if (outcome.HasObjective) StringAssert.Contains(outcome.Actual.ToString(), text);
                    StringAssert.Contains(outcome.Victory ? (language == "en" ? "achieved" : "выполнено") :
                        (language == "en" ? "not achieved" : "не выполнено"), text);
                }
            }
            finally { LocalizationService.SetLanguage(old, savePreference: false); }
            TestContext.WriteLine($"{mission.Id} mode={(mission.Coop ? "coop" : "classic")} difficulty={mission.Difficulty} actions={actions} victory={outcome.Victory} objective={outcome.ObjectiveMet} actual={outcome.Actual}/{outcome.Target} passed={outcome.Passed}");
        }
    }
}
