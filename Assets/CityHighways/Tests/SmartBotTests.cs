using System.Linq;
using CityHighways.Core;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class BotPlannerTests
    {
        static Game Fresh() => TestCities.Started(TestCities.Small());

        [Test]
        public void Planner_UsesForeignBridge_WhenCheaperThanDetour()
        {
            var game = Fresh();
            game.Debug_GiveRoad(1, "r3"); // чужой мост Центр — Юг

            var path = new BotPlanner(game, 0, 2.5f).ShortestPath(game.Map.GetContract("k1"), null);

            CollectionAssert.AreEquivalent(new[] { "r2", "r3" }, path.Select(r => r.Id).ToArray(),
                "Построить 1 участок и заплатить за мост дешевле, чем объезд в 6 участков");
        }

        [Test]
        public void Planner_BuildsDetour_WhenTollIsExpensive()
        {
            var game = Fresh();
            game.Debug_GiveRoad(1, "r3");

            var path = new BotPlanner(game, 0, 10f).ShortestPath(game.Map.GetContract("k1"), null);

            Assert.IsFalse(path.Any(r => r.Id == "r3"), "При дорогом проезде бот строит объезд");
            Assert.AreEqual(6, path.Sum(r => r.Length));
        }

        [Test]
        public void Planner_PathAlwaysHasOwnOrNewRoad()
        {
            var game = Fresh();
            game.Debug_GiveRoad(1, "r1");
            game.Debug_GiveRoad(1, "r3"); // путь n1-c1-s1 целиком чужой — так контракт не засчитают

            var path = new BotPlanner(game, 0, 2.5f).ShortestPath(game.Map.GetContract("k1"), null);

            Assert.IsTrue(path.Any(r => game.GetRoadOwner(r.Id) != 1), "В пути должна быть своя (или будущая своя) дорога");
            Assert.LessOrEqual(path.Count(r => game.GetRoadOwner(r.Id) == 1), game.Config.MaxForeignRoadsPerContract);
        }

        [Test]
        public void Plan_CountsRoadsToBuildAndTolls()
        {
            var game = Fresh();
            game.Debug_GiveRoad(1, "r3");

            var plan = new BotPlanner(game, 0, 2.5f).BuildPlan(new[] { game.Map.GetContract("k1") });

            Assert.AreEqual(1, plan.PiecesNeeded);
            Assert.AreEqual(game.Config.TollPerRoad, plan.TollsExpected);
            Assert.AreEqual("r2", plan.RoadsToBuild.Single().Id);
        }
    }

    public class ClassicBotFactoryTests
    {
        static void AssertSameSettings(SmartBot expected, SmartBot actual, float lambda, float foreignCost)
        {
            Assert.AreEqual(lambda, actual.Lambda);
            Assert.AreEqual(foreignCost, actual.ForeignCost);
            Assert.AreEqual(expected.PieceReserve, actual.PieceReserve);
            Assert.AreEqual(expected.EndgamePieces, actual.EndgamePieces);
            Assert.AreEqual(expected.Comfort, actual.Comfort);
            Assert.AreEqual(expected.OverflowPenalty, actual.OverflowPenalty);
            Assert.AreEqual(expected.UseLuck, actual.UseLuck);
            Assert.AreEqual(expected.LuckDeficit, actual.LuckDeficit);
            Assert.AreEqual(expected.LuckHand, actual.LuckHand);
            Assert.AreEqual(expected.UseTrades, actual.UseTrades);
            Assert.AreEqual(expected.UseUpgrades, actual.UseUpgrades);
            Assert.AreEqual(expected.MinimumContractsOnly, actual.MinimumContractsOnly);
            Assert.AreEqual(expected.PreferBlindResources, actual.PreferBlindResources);
        }

        [Test]
        public void StandardAndTrainingPreserveLegacySlotPolicies()
        {
            var legacy = new SmartBot(42);
            var standard = ClassicBotFactory.Create(42, ClassicBotDifficulty.Standard) as SmartBot;
            Assert.IsNotNull(standard);
            AssertSameSettings(legacy, standard, legacy.Lambda, legacy.ForeignCost);
            Assert.IsInstanceOf<RandomBot>(ClassicBotFactory.Create(42, ClassicBotDifficulty.Training));
            var slot = new CityHighways.Presentation.PlayerSlot();
            Assert.IsInstanceOf<SmartBot>(slot.CreateBot(42));
            slot.botLevel = CityHighways.Presentation.BotLevel.Random;
            Assert.IsInstanceOf<RandomBot>(slot.CreateBot(42));
            slot.botLevel = (CityHighways.Presentation.BotLevel)999;
            Assert.IsInstanceOf<SmartBot>(slot.CreateBot(42));
        }

        [TestCase(ClassicBotPersonality.Balanced, 0.7f, 2.5f)]
        [TestCase(ClassicBotPersonality.CompactNetworks, 1.1f, 2.5f)]
        [TestCase(ClassicBotPersonality.OwnRoads, 0.7f, 3.5f)]
        public void ExperimentalPersonalityOnlyChangesItsOwnWeights(ClassicBotPersonality personality, float lambda, float cost)
        {
            var legacy = new SmartBot(42);
            var bot = ClassicBotFactory.CreateExperimental(42, personality);
            AssertSameSettings(legacy, bot, lambda, cost);
            bot.Lambda = 99f;
            AssertSameSettings(legacy, ClassicBotFactory.CreateExperimental(42, personality), lambda, cost);
            AssertSameSettings(legacy, (SmartBot)ClassicBotFactory.Create(42, ClassicBotDifficulty.Standard),
                legacy.Lambda, legacy.ForeignCost);
        }

        [TestCase(ClassicBotPersonality.ReserveBuilder, 4, true)]
        [TestCase(ClassicBotPersonality.Expansionist, 0, true)]
        [TestCase(ClassicBotPersonality.RiskAverse, 2, false)]
        public void AdditionalPersonalitiesPreserveUnrelatedSettings(ClassicBotPersonality personality, int reserve, bool luck)
        {
            var bot = ClassicBotFactory.CreateExperimental(42, personality);
            var expected = new SmartBot(42) { PieceReserve = reserve, UseLuck = luck };
            AssertSameSettings(expected, bot, expected.Lambda, expected.ForeignCost);
        }

        [TestCase(ClassicBotSkillTrial.Full, true, true)]
        [TestCase(ClassicBotSkillTrial.NoTrades, false, true)]
        [TestCase(ClassicBotSkillTrial.NoUpgrades, true, false)]
        public void CapabilityTrialIsIndependentOfPersonality(ClassicBotSkillTrial trial, bool trades, bool upgrades)
        {
            var bot = ClassicBotFactory.CreateExperimental(42, ClassicBotPersonality.CompactNetworks, trial);
            var expected = new SmartBot(42) { UseTrades = trades, UseUpgrades = upgrades };
            AssertSameSettings(expected, bot, ClassicBotFactory.CompactNetworkLambda, expected.ForeignCost);
            AssertSameSettings(new SmartBot(42), (SmartBot)ClassicBotFactory.Create(42, ClassicBotDifficulty.Standard), 0.7f, 2.5f);
        }

        [TestCase(ClassicBotSkillTrial.MinimumContracts, true, false)]
        [TestCase(ClassicBotSkillTrial.BlindResources, false, true)]
        public void DecisionTrialsChangeOnlyTheirOwnToggle(ClassicBotSkillTrial trial, bool minimum, bool blind)
        {
            var expected = new SmartBot(42) { MinimumContractsOnly = minimum, PreferBlindResources = blind };
            var bot = ClassicBotFactory.CreateExperimental(42, ClassicBotPersonality.Balanced, trial);
            AssertSameSettings(expected, bot, 0.7f, 2.5f);
            AssertSameSettings(new SmartBot(42), (SmartBot)ClassicBotFactory.Create(42, ClassicBotDifficulty.Standard), 0.7f, 2.5f);
        }

        [Test]
        public void MinimumContractsKeepsExactlyTheRequiredInitialCount()
        {
            var game = new Game(TestCities.Moscow(), new[] { "Bot 1", "Bot 2" }, null, 83);
            var bot = ClassicBotFactory.CreateExperimental(42, ClassicBotPersonality.Balanced, ClassicBotSkillTrial.MinimumContracts);
            int selections = 0;
            for (int step = 0; step < 10 && game.Phase == GamePhase.SetupContracts; step++)
            {
                var player = game.Players[game.ActingPlayerIndex];
                bool selecting = player.CharacterOffer.Count == 0;
                int required = System.Math.Min(game.Config.InitialContractsMinKeep, player.PendingContracts.Count);
                int before = player.Contracts.Count;
                var result = bot.Act(game);
                Assert.IsTrue(result.Success, result.Error);
                if (selecting)
                {
                    Assert.AreEqual(before + required, player.Contracts.Count);
                    selections++;
                }
            }
            Assert.AreEqual(2, selections);
        }

        [Test]
        public void BlindResourcesUsesDeckForSecondCard()
        {
            var game = TestCities.Started(TestCities.Small());
            Assert.IsTrue(game.DrawCardFromDeck().Success);
            Assert.AreEqual(GamePhase.DrawingSecondCard, game.Phase);
            Assert.Greater(game.DeckCount + game.DiscardCount, 0);
            int seat = game.ActingPlayerIndex;
            var bot = ClassicBotFactory.CreateExperimental(42, ClassicBotPersonality.Balanced, ClassicBotSkillTrial.BlindResources);
            var result = bot.Act(game);
            Assert.IsTrue(result.Success, result.Error);
            Assert.AreEqual(GameCommand.DrawCardFromDeck(seat).kind, game.History.Last().kind);
            Assert.AreEqual(seat, game.History.Last().player);
        }

        [Test]
        public void UnknownSkillTrialIsRejected()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                ClassicBotFactory.CreateExperimental(42, ClassicBotPersonality.Balanced, (ClassicBotSkillTrial)999));
        }

        [Test]
        public void InvalidFactoryIdentifiersAreRejected()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                ClassicBotFactory.Create(42, (ClassicBotDifficulty)999));
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                ClassicBotFactory.CreateExperimental(42, (ClassicBotPersonality)999));
        }

        [TestCase(ClassicBotPersonality.ReserveBuilder, ClassicBotSkillTrial.Full)]
        [TestCase(ClassicBotPersonality.Expansionist, ClassicBotSkillTrial.NoTrades)]
        [TestCase(ClassicBotPersonality.RiskAverse, ClassicBotSkillTrial.NoUpgrades)]
        [TestCase(ClassicBotPersonality.Balanced, ClassicBotSkillTrial.MinimumContracts)]
        [TestCase(ClassicBotPersonality.Balanced, ClassicBotSkillTrial.BlindResources)]
        public void ExperimentalActionsRemainReplayAndSaveCompatible(ClassicBotPersonality personality, ClassicBotSkillTrial trial)
        {
            var map = TestCities.Moscow();
            var game = new Game(map, new[] { "Bot 1", "Bot 2" }, null, 73);
            var bots = new IBot[] { ClassicBotFactory.CreateExperimental(31, personality, trial), new SmartBot(32) };
            int steps = 0;
            while (game.Phase != GamePhase.GameOver && steps++ < 5000)
            {
                var result = bots[game.ActingPlayerIndex].Act(game);
                Assert.IsTrue(result.Success, result.Error);
            }
            Assert.AreEqual(GamePhase.GameOver, game.Phase);
            string expected = JsonUtility.ToJson(game.CreateSave());
            var replay = Game.Replay(map, game.StartInfo, game.History);
            Assert.AreEqual(expected, JsonUtility.ToJson(replay.CreateSave()));
            int cut = game.History.Count / 2;
            var partial = Game.Replay(map, game.StartInfo, game.History.Take(cut));
            var loaded = Game.Load(map, JsonUtility.FromJson<GameSaveData>(JsonUtility.ToJson(partial.CreateSave())));
            Assert.IsTrue(loaded.CanReplay);
            foreach (var command in game.History.Skip(cut))
                Assert.IsTrue(loaded.Execute(command).Success);
            Assert.AreEqual(expected, JsonUtility.ToJson(loaded.CreateSave()));
        }

        [TestCase(ClassicBotDifficulty.Standard)]
        [TestCase(ClassicBotDifficulty.Training)]
        public void FactoryMatchesLegacySeededGame(ClassicBotDifficulty difficulty)
        {
            var map = TestCities.Moscow();
            var names = new[] { "Bot 1", "Bot 2" };
            var expected = new Game(map, names, null, 83);
            var actual = new Game(map, names, null, 83);
            var oldBots = Enumerable.Range(0, 2).Select(i => difficulty == ClassicBotDifficulty.Standard
                ? (IBot)new SmartBot(19 + i) : new RandomBot(19 + i)).ToArray();
            var newBots = Enumerable.Range(0, 2).Select(i => ClassicBotFactory.Create(19 + i, difficulty)).ToArray();
            int steps = 0;
            while (expected.Phase != GamePhase.GameOver && steps < 5000)
            {
                Assert.AreEqual(expected.ActingPlayerIndex, actual.ActingPlayerIndex);
                var a = oldBots[expected.ActingPlayerIndex].Act(expected);
                var b = newBots[actual.ActingPlayerIndex].Act(actual);
                Assert.AreEqual(a.Success, b.Success);
                Assert.AreEqual(a.Error, b.Error);
                Assert.IsTrue(a.Success, a.Error);
                Assert.AreEqual(expected.Phase, actual.Phase);
                Assert.AreEqual(expected.TurnNumber, actual.TurnNumber);
                steps++;
            }
            Assert.AreEqual(GamePhase.GameOver, expected.Phase);
            Assert.AreEqual(GamePhase.GameOver, actual.Phase);
            CollectionAssert.AreEqual(expected.Result.Ranking.Select(s => s.PlayerIndex).ToArray(),
                actual.Result.Ranking.Select(s => s.PlayerIndex).ToArray());
            CollectionAssert.AreEqual(expected.Result.Ranking.Select(s => s.Total).ToArray(),
                actual.Result.Ranking.Select(s => s.Total).ToArray());
        }
    }

    public class SmartBotTests
    {
        [Test]
        public void SmartBots_PlayLegalGamesToTheEnd([Values(2, 3, 4, 5)] int players)
        {
            var map = TestCities.Moscow();
            int completed = 0, total = 0, tolls = 0;
            for (int seed = 0; seed < 15; seed++)
            {
                var game = new Game(map, Enumerable.Range(1, players).Select(i => "Бот " + i).ToList(), null, seed);
                var bots = Enumerable.Range(0, players).Select(i => (IBot)new SmartBot(seed * 10 + i)).ToArray();

                int steps = 0;
                while (game.Phase != GamePhase.GameOver)
                {
                    var result = bots[game.ActingPlayerIndex].Act(game);
                    Assert.IsTrue(result.Success, $"seed {seed}, шаг {steps}: {result.Error}");
                    Assert.AreEqual(game.Config.TotalCards, game.Debug_CountAllCards());
                    Assert.Less(++steps, 5000, $"seed {seed}: партия зависла");
                }
                completed += game.Result.Ranking.Sum(s => s.CompletedContracts);
                total += game.Result.Ranking.Sum(s => s.CompletedContracts + s.FailedContracts);
                tolls += game.Result.Ranking.Sum(s => s.TollsPaid);
            }
            Debug.Log($"{players} умных бота: выполнено контрактов {completed} из {total}, плата за проезд {tolls}.");
            Assert.GreaterOrEqual(completed, total * 8 / 10, "Умные боты должны выполнять большинство контрактов");
        }

        [Test]
        public void SmartBot_BeatsRandomBot()
        {
            var map = TestCities.Moscow();
            const int games = 40;
            int wins = 0, completed = 0, total = 0;

            for (int seed = 0; seed < games; seed++)
            {
                int smartSeat = seed % 2;
                var bots = new IBot[2];
                bots[smartSeat] = new SmartBot(seed);
                bots[1 - smartSeat] = new RandomBot(seed);

                var game = new Game(map, new[] { "Игрок 1", "Игрок 2" }, null, seed);
                int steps = 0;
                while (game.Phase != GamePhase.GameOver && steps++ < 5000)
                    Assert.IsTrue(bots[game.ActingPlayerIndex].Act(game).Success);

                var smart = game.Result.Ranking.First(s => s.PlayerIndex == smartSeat);
                var random = game.Result.Ranking.First(s => s.PlayerIndex != smartSeat);
                if (smart.Total > random.Total) wins++;
                completed += smart.CompletedContracts;
                total += smart.CompletedContracts + smart.FailedContracts;
            }

            Debug.Log($"Умный бот выиграл {wins} из {games}, выполнил контрактов {completed} из {total}.");
            Assert.GreaterOrEqual(wins, games * 85 / 100);
        }
    }
}
