using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class MoscowMapTests
    {
        [Test]
        public void Moscow_IsValid()
        {
            var map = TestCities.Moscow();
            var errors = map.Validate(new GameConfig().MaxRoadLength);
            Assert.IsEmpty(errors, string.Join("\n", errors));
            Assert.AreEqual(17, map.Districts.Count);
            Assert.AreEqual(3, map.Districts.Count(d => d.IsExpansion), "Зеленоград, Некрасовка, Троицк");
            Assert.AreEqual(66, map.Locations.Count);
            Assert.GreaterOrEqual(map.Contracts.Count, 30);
            Assert.Greater(map.River.Count, 5, "Москва-река нужна для отрисовки");
        }

        [Test]
        public void Moscow_AllLocationsConnected()
        {
            var map = TestCities.Moscow();
            var first = map.Locations[0].Id;
            var seen = new HashSet<string> { first };
            var stack = new Stack<string>();
            stack.Push(first);
            while (stack.Count > 0)
            {
                var location = stack.Pop();
                foreach (var road in map.RoadsAt(location))
                {
                    var next = road.OtherEnd(location);
                    if (seen.Add(next)) stack.Push(next);
                }
            }
            Assert.AreEqual(map.Locations.Count, seen.Count);
        }

        [Test]
        public void Moscow_BridgesAreSteel()
        {
            var map = TestCities.Moscow();
            var bridges = map.Roads.Where(r => r.IsBridge).ToList();
            Assert.GreaterOrEqual(bridges.Count, 10, "Через Москву-реку должно быть много мостов");
        }

        [Test]
        public void Moscow_DeckMatchesDemand()
        {
            // Карт каждого ресурса должно хватать хотя бы на четверть дорог этого типа (за партию строится меньше половины карты).
            var map = TestCities.Moscow();
            var config = new GameConfig();
            for (int r = 0; r < ResourceInfo.Building.Length; r++)
            {
                var resource = ResourceInfo.Building[r];
                // Считаем дороги, открытые с начала партии (районы-расширения открываются не сразу).
                int demand = map.Roads.Where(x => x.Resource == resource
                                                  && !map.GetDistrict(map.DistrictOf(x.A)).IsExpansion
                                                  && !map.GetDistrict(map.DistrictOf(x.B)).IsExpansion).Sum(x => x.Length);
                Assert.GreaterOrEqual(config.CardsPerResource[r] * 4, demand, ResourceInfo.RussianName(resource));
            }
        }
    }

    /// <summary>Сотни случайных партий: не зависают, не теряют карты, корректно заканчиваются.</summary>
    public class SimulationTests
    {
        [Test]
        public void RandomGamesOnMoscow_AlwaysFinish([Values(2, 3, 4, 5)] int players)
        {
            var map = TestCities.Moscow();
            int completedTotal = 0, contractsTotal = 0, tolls = 0;

            for (int seed = 0; seed < 30; seed++)
            {
                var names = Enumerable.Range(1, players).Select(i => "Бот " + i).ToList();
                var game = new Game(map, names, null, seed);
                var bot = new RandomBot(seed);

                int steps = 0;
                while (game.Phase != GamePhase.GameOver)
                {
                    var result = bot.Act(game);
                    Assert.IsTrue(result.Success, $"seed {seed}, шаг {steps}: {result.Error}");
                    Assert.AreEqual(game.Config.TotalCards, game.Debug_CountAllCards(), $"seed {seed}: карты потерялись");
                    Assert.Less(++steps, 5000, $"seed {seed}: партия зависла");
                }

                Assert.AreEqual(players, game.Result.Ranking.Count);
                Assert.IsNotEmpty(game.Result.Winners);
                // Плата за проезд только перекладывает очки: сколько заплатили, столько и получили.
                Assert.AreEqual(game.Result.Ranking.Sum(s => s.TollsPaid), game.Result.Ranking.Sum(s => s.TollsEarned));

                completedTotal += game.Result.Ranking.Sum(s => s.CompletedContracts);
                contractsTotal += game.Result.Ranking.Sum(s => s.CompletedContracts + s.FailedContracts);
                tolls += game.Result.Ranking.Sum(s => s.TollsPaid);
            }
            Debug.Log($"{players} игрока(ов): выполнено контрактов {completedTotal} из {contractsTotal}, плата за проезд всего {tolls}.");
        }
    }

    public class BalanceLabTests
    {
        [TestCase(BalanceMode.Classic, BalancePolicy.Mixed, TestName = "Лаборатория_воспроизводит_классику")]
        [TestCase(BalanceMode.Cooperative, BalancePolicy.Smart, TestName = "Лаборатория_воспроизводит_кооператив")]
        [TestCase(BalanceMode.Magnate, BalancePolicy.Logistics, TestName = "Лаборатория_воспроизводит_Магната")]
        public void SeriesIsDeterministicAndReportsEconomy(BalanceMode mode, BalancePolicy policy)
        {
            var options = new BalanceRunOptions { mode = mode, policy = policy, firstSeed = 62, matches = 2 };
            CityMap map = mode == BalanceMode.Magnate ? null : TestCities.Moscow();
            var report = BalanceSimulation.Run(options, map);
            Assert.AreEqual(JsonUtility.ToJson(report), JsonUtility.ToJson(BalanceSimulation.Run(options, map)));
            Assert.AreEqual(2, report.completed);
            Assert.AreEqual(0, report.actionLimitReached + report.noProgress + report.rejectedActions + report.generationFailed);
            Assert.AreEqual(3, report.matches[0].seats.Length);
            Assert.Greater(report.meanActions, 0);
            if (mode == BalanceMode.Cooperative)
            {
                Assert.That(report.seatWins, Is.Empty);
                Assert.AreEqual(2, report.teamWins.trials);
                Assert.AreEqual(report.matches.Count(match => match.teamWon), report.teamWins.wins);
            }
            else
            {
                Assert.IsTrue(report.seatWins.All(rate => rate.trials == 2 &&
                    rate.lower95 <= rate.rate + 1e-12 && rate.rate <= rate.upper95 + 1e-12));
                Assert.IsTrue(report.matches.All(match => match.seats.Any(seat => seat.won)));
            }
            if (mode == BalanceMode.Classic)
            {
                Assert.AreEqual("Smart", report.matches[0].seats[2].policy);
                Assert.AreEqual("Smart", report.matches[1].seats[0].policy);
                Assert.IsTrue(report.matches.All(match => match.seats.Sum(seat => seat.tollsPaid) ==
                    match.seats.Sum(seat => seat.tollsEarned)));
            }
            if (mode == BalanceMode.Magnate)
            {
                Assert.AreEqual("generated", report.options.mapId);
                Assert.Greater(report.matches.Sum(match => match.seats.Sum(seat => seat.deliveries)), 0);
            }
        }

        [Test, Description("Отмечает лимит действий и сохраняет прерванную серию без побед из незавершённых партий.")]
        public void BoundedAndCancelledRunsDoNotCountAsCompleted()
        {
            var options = new BalanceRunOptions { policy = BalancePolicy.Random, matches = 3, actionLimit = 1 };
            var report = BalanceSimulation.Run(options, TestCities.Moscow(), (processed, _) => processed == 1);
            Assert.IsTrue(report.cancelled);
            Assert.AreEqual(1, report.matches.Length);
            Assert.AreEqual(1, report.actionLimitReached);
            Assert.AreEqual(1, report.matches[0].actions);
            Assert.AreEqual(0, report.completed);
            Assert.IsTrue(report.seatWins.All(rate => rate.trials == 0));
            Assert.AreNotSame(options, report.options);
        }

        [Test, Description("Отклоняет переполнение диапазона seed и несовместимую с режимом политику.")]
        public void InvalidRunOptionsAreRejectedBeforeSimulation()
        {
            var map = TestCities.Moscow();
            Assert.Throws<System.ArgumentOutOfRangeException>(() => BalanceSimulation.Run(
                new BalanceRunOptions { firstSeed = int.MaxValue, matches = 2 }, map));
            Assert.Throws<System.ArgumentException>(() => BalanceSimulation.Run(
                new BalanceRunOptions { mode = BalanceMode.Magnate, policy = BalancePolicy.Random }, null));
        }

        [Test, Description("Повторяет одинаковые seed на всех местах и считает интервал по блокам.")]
        public void PairedRunsRotateTheSmartBotAndAreDeterministic()
        {
            var map = TestCities.Moscow();
            var options = new BalanceRunOptions { policy = BalancePolicy.Mixed, firstSeed = 62, matches = 2 };
            var report = BalanceSimulation.RunPaired(options, map);
            Assert.AreEqual(JsonUtility.ToJson(report), JsonUtility.ToJson(BalanceSimulation.RunPaired(options, map)));
            Assert.AreEqual(2, report.completedBlocks);
            Assert.AreEqual(6, report.completedMatches);
            Assert.IsTrue(report.hasScoreInterval);
            Assert.LessOrEqual(report.scoreLower95, report.meanScoreDifference);
            Assert.GreaterOrEqual(report.scoreUpper95, report.meanScoreDifference);
            foreach (var block in report.blocks)
            {
                CollectionAssert.AreEqual(new[] { block.seed, block.seed, block.seed }, block.rotations.Select(row => row.seed));
                CollectionAssert.AreEqual(new[] { 0, 1, 2 }, block.rotations.Select(row => row.seats.Single(seat => seat.policy == "Smart").seat));
                double mean = block.rotations.Average(row =>
                    row.seats.Single(seat => seat.policy == "Smart").score -
                    row.seats.Where(seat => seat.policy == "Random").Average(seat => seat.score));
                Assert.AreEqual(mean, block.scoreDifference, 1e-9);
            }
        }

        [Test, Description("Сохраняет незавершённый блок, исключает его из оценок и ограничивает общее число перестановок.")]
        public void PairedIncompleteBlocksDoNotContributeToTheEstimate()
        {
            var map = TestCities.Moscow();
            var options = new BalanceRunOptions { policy = BalancePolicy.Mixed, players = 5, matches = 2, actionLimit = 1 };
            var report = BalanceSimulation.RunPaired(options, map, (processed, _) => processed == 1);
            Assert.IsTrue(report.cancelled);
            Assert.AreEqual(0, report.completedBlocks);
            Assert.AreEqual(0, report.completedMatches);
            Assert.IsFalse(report.hasScoreInterval);
            Assert.AreEqual(5, report.blocks.Single().rotations.Length);
            Assert.IsTrue(report.blocks.Single().rotations.All(row => row.status == "action-limit"));
            options.matches = 13;
            Assert.Throws<System.ArgumentOutOfRangeException>(() => BalanceSimulation.RunPaired(options, map));
        }

        [Test, Description("Штатные умные боты в контрольной серии дают нулевую разницу и равную долю побед по местам.")]
        public void StandardSmartComparisonIsNeutralAfterRotations()
        {
            var options = new BalanceRunOptions { policy = BalancePolicy.Smart, matches = 2, firstSeed = 62 };
            var report = BalanceSimulation.RunSmartComparison(options, TestCities.Moscow(), BalanceSmartVariant.Standard);
            Assert.AreEqual(2, report.completedBlocks);
            Assert.AreEqual(0d, report.meanScoreDifference, 1e-9);
            Assert.AreEqual(1d / options.players, report.meanSmartWinShare, 1e-9);
            Assert.AreEqual("Smart-Standard", report.challengerPolicy);
            Assert.IsTrue(report.blocks.All(block => block.rotations.All(row =>
                row.seats.Count(seat => seat.policy == "Smart") == options.players - 1)));
        }

        [TestCase(BalanceSmartVariant.CompactNetworks, "Lambda", 1.1f, TestName = "Лаборатория_проверяет_штраф_за_длину_сети")]
        [TestCase(BalanceSmartVariant.OwnRoads, "ForeignCost", 3.5f, TestName = "Лаборатория_проверяет_цену_чужих_дорог")]
        [TestCase(BalanceSmartVariant.ReserveBuilder, "PieceReserve", 4f)]
        [TestCase(BalanceSmartVariant.Expansionist, "PieceReserve", 0f)]
        [TestCase(BalanceSmartVariant.RiskAverse, "UseLuck", 0f)]
        [TestCase(BalanceSmartVariant.NoTrades, "UseTrades", 0f)]
        [TestCase(BalanceSmartVariant.NoUpgrades, "UseUpgrades", 0f)]
        [TestCase(BalanceSmartVariant.MinimumContracts, "MinimumContractsOnly", 1f)]
        [TestCase(BalanceSmartVariant.BlindResources, "PreferBlindResources", 1f)]
        public void SmartCandidateRunsAreReproducibleAndRecordTheirParameter(BalanceSmartVariant variant, string parameter, float value)
        {
            var options = new BalanceRunOptions { policy = BalancePolicy.Smart, players = 2, matches = 1, firstSeed = 62 };
            var map = TestCities.Moscow();
            var report = BalanceSimulation.RunSmartComparison(options, map, variant);
            Assert.AreEqual(JsonUtility.ToJson(report), JsonUtility.ToJson(BalanceSimulation.RunSmartComparison(options, map, variant)));
            Assert.AreEqual(1, report.completedBlocks);
            Assert.AreEqual(parameter, report.adjustedParameter);
            Assert.AreEqual(value, report.adjustedValue);
            CollectionAssert.AreEqual(new[] { 0, 1 }, report.blocks.Single().rotations.Select(row =>
                row.seats.Single(seat => seat.policy == report.challengerPolicy).seat));
        }
    }

    public class SaveTests
    {
        [Test]
        public void SaveAndLoad_RestoresSameState([Values(0, 10, 60)] int steps)
        {
            var map = TestCities.Moscow();
            var game = new Game(map, new[] { "Аня", "Борис", "Вера" }, null, 5);
            var bot = new RandomBot(5);
            for (int i = 0; i < steps && game.Phase != GamePhase.GameOver; i++)
                Assert.IsTrue(bot.Act(game).Success);
            if (game.Phase == GamePhase.GameOver) Assert.Ignore("Партия закончилась раньше");

            string json = JsonUtility.ToJson(game.CreateSave());
            var restored = Game.FromSave(map, JsonUtility.FromJson<GameSaveData>(json));

            Assert.AreEqual(json, JsonUtility.ToJson(restored.CreateSave()));
            Assert.AreEqual(restored.Config.TotalCards, restored.Debug_CountAllCards());

            int guard = 0;
            while (restored.Phase != GamePhase.GameOver)
            {
                Assert.IsTrue(bot.Act(restored).Success);
                Assert.Less(++guard, 5000);
            }
        }

        [Test]
        public void Load_WithUnknownRoad_Throws()
        {
            var map = TestCities.Moscow();
            var save = new Game(map, new[] { "Аня", "Борис" }, null, 1).CreateSave();
            save.players[0].roads = new[] { "нет-такой" };
            Assert.Throws<System.FormatException>(() => Game.FromSave(map, save));
        }
    }
}
