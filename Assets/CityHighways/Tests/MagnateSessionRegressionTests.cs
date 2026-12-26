using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public class MagnateSessionRegressionTests
    {
        [TestCase(MagnateDifficulty.Easy, 2, true)]
        [TestCase(MagnateDifficulty.Normal, 3, false)]
        [TestCase(MagnateDifficulty.Hard, 2, true)]
        [TestCase(MagnateDifficulty.Expert, 3, true)]
        public void ShortBotMatchTerminatesAndRemainsDeterministic(MagnateDifficulty difficulty, int seats, bool opening)
        {
            const int seed = 42;
            var a = Create(difficulty, seats, opening, seed);
            var b = Create(difficulty, seats, opening, seed);
            AssertCompletesDeterministically(a,b);
        }

        static LogisticsGame RiverMatch(int seed, MagnateDifficulty difficulty)
        {
            var settings = new CityDiagnosticSettings
            {
                version = CityDiagnosticSettings.RiverVersion,
                tributaries = 2,
                meanderPercent = CityDiagnosticSettings.MaxMeanderPercent
            };
            var city = CityGenerator.GenerateCustomDiagnostic(seed,settings);
            Assert.AreEqual(seed,city.Seed);
            Assert.AreEqual(3,city.Map.Rivers.Count);
            var config = MagnateConfig.For(difficulty);
            config.RandomFirstPlayer = true;
            return new LogisticsGame(city,new[] { "Bot 1", "Bot 2", "Bot 3" },
                new[] { true,true,true },seed,config);
        }

        [TestCase(62)]
        [TestCase(109)]
        [TestCase(114)]
        public void ExpertMatchRewardsOnlyTopScores(int seed)
        {
            var game = RiverMatch(seed, MagnateDifficulty.Expert);
            AssertCompletesDeterministically(game, RiverMatch(seed, MagnateDifficulty.Expert));
            int best = game.Players.Max(p => p.Score);
            for (int seat = 0; seat < game.Players.Count; seat++)
            {
                var facts = CityHighways.Presentation.GameFacts.Of(game, seat);
                Assert.AreEqual(MagnateDifficulty.Expert, facts.Difficulty);
                Assert.AreEqual(game.Players[seat].Score == best, facts.Won);
                CampaignTerminalAuditTests.AuditRewards(facts, "expert-" + seed, seat);
            }
        }

        [TestCase(62, TestName = "Полная_партия_Магната_на_seed_62")]
        [TestCase(109, TestName = "Полная_партия_Магната_на_seed_109")]
        [TestCase(114, TestName = "Полная_партия_Магната_на_seed_114")]
        public void CustomRiverCitiesSupportFullMagnateMatches(int seed)
        {
            LogisticsGame CreateMatch() => RiverMatch(seed, MagnateDifficulty.Normal);
            var a = CreateMatch();
            var reports = AssertCompletesDeterministically(a,CreateMatch());
            Assert.AreEqual(a.Config.Rounds,reports.Count);
            for (int seat = 0; seat < a.Players.Count; seat++)
                CampaignTerminalAuditTests.AuditRewards(CityHighways.Presentation.GameFacts.Of(a, seat),
                    "magnate-" + seed, seat);
            int deliveries = reports.Sum(report => report.Moves.Count(move => move.Delivered != null));
            int bridgeCrossings = 0;
            foreach (var move in reports.SelectMany(report => report.Moves))
                for (int i = 1; i < move.Stops.Count; i++)
                {
                    var road = a.Map.RoadsAt(move.Stops[i - 1]).FirstOrDefault(r => r.Connects(move.Stops[i]));
                    Assert.IsNotNull(road,$"Переезд без дороги: {move.Stops[i - 1]} → {move.Stops[i]}");
                    if (road.IsBridge) bridgeCrossings++;
                }
            Assert.Greater(deliveries,0,"За партию должен быть доставлен хотя бы один груз.");
            Assert.Greater(bridgeCrossings,0,"За партию хотя бы одна фура должна проехать по мосту.");
            TestContext.WriteLine($"Seed {seed}. Раунды перевозок {reports.Count}, доставки {deliveries}, " +
                $"проезды по мостам {bridgeCrossings}.");
        }

        [TestCase(MagnateTrafficPolicy.LegacyGridlock, 0, 2)]
        [TestCase(MagnateTrafficPolicy.PriorityAdmission, 1, 1)]
        public void CapacityPrototypeAdmitsOnlyReservedTruck(MagnateTrafficPolicy policy, int expectedCrossings, int expectedStops)
        {
            var city = CityGenerator.Generate(42);
            var config = new MagnateConfig
            {
                OpeningBuildRound = false, Rounds = 2, TrucksPerPlayer = 1, MaxTrucksPerPlayer = 1,
                TruckSpeed = 100, CapacityStreet = 1, CapacityWide = 1, CapacityHighway = 1,
                SpawnChance = 0, EventChance = 0, TrafficPolicy = policy
            };
            var game = new LogisticsGame(city, new[] { "A", "B" }, new[] { false, false }, 42, config);
            var road = game.Map.Roads.Where(r => game.Allowed(r, null))
                .OrderBy(r => r.Length).ThenBy(r => r.Id, StringComparer.Ordinal).First();
            foreach (var truck in game.Trucks) truck.Location = road.A;
            string first = null;
            for (int i = 0; i < 2; i++)
            {
                game.FinishBuild();
                var truck = game.Trucks.Single(t => t.Owner == game.CurrentPlayerIndex);
                Assert.IsNull(game.PlanTruck(truck.Id, null, road.B));
                if (first == null) first = truck.Route.First();
                Assert.AreEqual(first, truck.Route.First());
                game.FinishPlanning();
            }
            var report = game.LastReport;
            Assert.AreEqual(2, report.Traffic[first]);
            Assert.AreEqual(1, report.Capacities[first]);
            Assert.IsTrue(report.OverCapacity.Contains(first));
            Assert.AreEqual(expectedCrossings, report.Traversals.TryGetValue(first, out int actual) ? actual : 0);
            Assert.AreEqual(expectedStops, report.Moves.Count(move => move.StoppedBefore == first && move.Reason == StopReason.Jam));
            if (expectedCrossings == 1)
                Assert.Greater(report.Moves.Single(move => move.Truck == game.Trucks.Single(t => t.Owner == 0).Id).Stops.Count, 1);
        }

        [TestCase(false, false, false)]
        [TestCase(true, false, false)]
        [TestCase(true, true, true)]
        [TestCase(true, true, false)]
        public void ProductionInputCreatesExactlyOneBoundedOutput(bool fullProcessor, bool backlog, bool freeSlot)
        {
            var city = CityGenerator.Generate(42);
            LogisticsGame game = null;
            Cargo input = null;
            // Keep the map fixed, vary only cargo seeds; choose a concrete fixture with
            // a free/full processor to exercise both branches rather than relying on bot luck.
            for (int seed = 0; seed < 64 && input == null; seed++)
            {
                var config = new MagnateConfig
                {
                    OpeningBuildRound = false, Rounds = 5, TrucksPerPlayer = 1, MaxTrucksPerPlayer = 1,
                    TruckSpeed = 1000, SpawnChance = .7, EventChance = 0, ProductionChains = true,
                    ProductionBacklog = backlog, CargoLifetime = 99,
                    CatchUpOrder = false
                };
                game = new LogisticsGame(city, new[] { "A", "B" }, new[] { false, false }, seed, config);
                input = game.AllCargo.Where(c => c.ProductionLeg == 1)
                    .OrderBy(c => c.Id, StringComparer.Ordinal)
                    .FirstOrDefault(c => game.HubAt(c.To) != null &&
                        (game.WaitingAt(c.To).Count() >= 1 + game.HubAt(c.To).Level) == fullProcessor);
            }
            Assert.IsNotNull(input, "No fixture with the required processor load");
            Assert.AreEqual(CargoKind.Regular, input.Kind);
            Assert.AreNotEqual(input.From, input.To);
            Assert.IsNull(game.HubAt(input.FinalDestination));
            Assert.Greater(game.ProductionStarted, 0);
            game.Config.SpawnChance = 0;
            var truck = game.Trucks.Single(t => t.Owner == 0);
            truck.Location = input.From;
            FinishRoundWithCargo(game, truck, input);
            Assert.AreEqual(1, game.ProductionInputsDelivered);
            Assert.IsNull(game.GetCargo(input.Id));
            var outputs = game.AllCargo.Where(c => c.ProductionId == input.ProductionId && c.ProductionLeg == 2).ToArray();
            Assert.AreEqual(fullProcessor ? 0 : 1, outputs.Length);
            Assert.AreEqual(fullProcessor ? 0 : 1, game.ProductionOutputsReleased);
            Assert.AreEqual(fullProcessor && !backlog ? 1 : 0, game.ProductionOutputsDiscarded);
            Assert.AreEqual(fullProcessor && backlog ? 1 : 0, game.ProductionOutputsPending);
            Assert.AreEqual(fullProcessor && backlog ? 1 : 0, game.ProductionOutputsDeferred);
            if (fullProcessor && !backlog) return;
            if (fullProcessor && backlog)
            {
                if (freeSlot)
                {
                    Assert.IsNull(game.UpgradeHub(input.To));
                    FinishIdleRound(game);
                    outputs = game.AllCargo.Where(c => c.ProductionId == input.ProductionId && c.ProductionLeg == 2).ToArray();
                    Assert.AreEqual(1, outputs.Length);
                    Assert.AreEqual(0, game.ProductionOutputsPending);
                    Assert.AreEqual(0, game.ProductionOutputsDiscarded);
                }
                else
                {
                    FinishIdleRound(game);
                    Assert.AreEqual(1, game.ProductionOutputsPending);
                    FinishIdleRound(game);
                    Assert.AreEqual(0, game.ProductionOutputsPending);
                    Assert.AreEqual(1, game.ProductionOutputsDiscarded);
                    Assert.AreEqual(0, game.ProductionOutputsReleased);
                    return;
                }
            }
            var output = outputs.Single();
            Assert.AreEqual(fullProcessor ? 3 : 2, output.SpawnRound);
            Assert.AreEqual(input.To, output.From);
            Assert.AreEqual(input.FinalDestination, output.To);
            Assert.AreEqual(CargoKind.Fragile, output.Kind);
            Assert.AreNotEqual(input.Id, output.Id);
            FinishRoundWithCargo(game, truck, output);
            Assert.AreEqual(1, game.ProductionCompleted);
            Assert.IsFalse(game.AllCargo.Any(c => c.ProductionId == input.ProductionId));
            Assert.AreEqual(1, game.ProductionOutputsReleased);
        }

        static void FinishIdleRound(LogisticsGame game)
        {
            for (int i = 0; i < game.Players.Count; i++)
            {
                game.FinishBuild();
                game.FinishPlanning();
            }
        }

        [Test]
        public void RetiredFleetUpgradeOptionFailsExplicitly()
        {
            Assert.Throws<ArgumentException>(() => BalanceSimulation.Run(new BalanceRunOptions
            {
                mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics, magnateFleetUpgrades = true
            }, null));
        }

        static void FinishRoundWithCargo(LogisticsGame game, Truck truck, Cargo cargo)
        {
            for (int i = 0; i < game.Players.Count; i++)
            {
                game.FinishBuild();
                if (game.CurrentPlayerIndex == truck.Owner)
                    Assert.IsNull(game.PlanTruck(truck.Id, cargo.Id, cargo.To));
                game.FinishPlanning();
            }
            Assert.IsTrue(game.LastReport.Moves.Any(move => move.Truck == truck.Id && move.Delivered == cargo.Id));
        }

        [TestCase(HubKind.Airport, CargoKind.Perishable)]
        [TestCase(HubKind.Port, CargoKind.Heavy)]
        [TestCase(HubKind.Station, CargoKind.Fragile)]
        public void ProcessorRecipeUsesDestinationHubType(HubKind kind, CargoKind expected)
        {
            Assert.AreEqual(expected, LogisticsGame.ProcessorOutput(kind));
        }

        [Test]
        public void SpecializedProductionFreezesRecipeOnInputAndReleasesMatchingOutput()
        {
            LogisticsGame game = null;
            Cargo input = null;
            for (int seed = 0; seed < 64 && input == null; seed++)
            {
                var config = new MagnateConfig
                {
                    OpeningBuildRound = false, Rounds = 3, TrucksPerPlayer = 1, MaxTrucksPerPlayer = 1,
                    TruckSpeed = 1000, SpawnChance = .7, EventChance = 0, ProductionChains = true,
                    SpecializedProduction = true, CatchUpOrder = false
                };
                game = new LogisticsGame(CityGenerator.Generate(42), new[] { "A", "B" }, new[] { false, false }, seed, config);
                foreach (var candidate in game.AllCargo.Where(c => c.ProductionLeg == 1))
                    Assert.AreEqual(LogisticsGame.ProcessorOutput(game.HubAt(candidate.To).Kind), candidate.ProductionOutputKind);
                input = game.AllCargo.Where(c => c.ProductionLeg == 1 && c.ProductionOutputKind != CargoKind.Fragile)
                    .OrderBy(c => c.Id, StringComparer.Ordinal)
                    .FirstOrDefault(c => game.WaitingAt(c.To).Count() < 1 + game.HubAt(c.To).Level);
            }
            Assert.IsNotNull(input, "Expected a non-fragile recipe with room at the processor");
            game.Config.SpawnChance = 0;
            var truck = game.Trucks.Single(t => t.Owner == 0);
            truck.Location = input.From;
            FinishRoundWithCargo(game, truck, input);
            var output = game.AllCargo.Single(c => c.ProductionId == input.ProductionId && c.ProductionLeg == 2);
            Assert.AreEqual(input.ProductionOutputKind, output.Kind);
            Assert.AreEqual(input.To, output.From);
            Assert.AreEqual(input.FinalDestination, output.To);
            Assert.AreEqual(2, output.SpawnRound);
            Assert.AreEqual(1, game.ProductionReleasedByKind[(int)output.Kind]);
            Assert.AreEqual(1, game.ProductionReleasedByKind.Sum());
            Assert.AreEqual(0, game.ProductionCompletedByKind.Sum());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DistrictDemandOnlyGrowsAfterDeliveriesAndCapsAtTwo(bool enabled)
        {
            var config = new MagnateConfig
            {
                OpeningBuildRound = false, Rounds = 9, TrucksPerPlayer = 1, MaxTrucksPerPlayer = 1,
                TruckSpeed = 1000, SpawnChance = 1, EventChance = 0, DynamicCityDemand = enabled,
                CatchUpOrder = false, CargoLifetime = 99
            };
            var game = new LogisticsGame(CityGenerator.Generate(42), new[] { "A", "B" }, new[] { false, false }, 42, config);
            var target = game.Map.Locations.First(l => game.HubAt(l.Id) == null);
            var district = game.Map.DistrictOf(target.Id);
            var truck = game.Trucks.Single(t => t.Owner == 0);
            for (int count = 0; count < 7; count++)
            {
                int before = enabled ? Math.Min(2, count / 3) : 0;
                Assert.AreEqual(before, game.DistrictDemandLevel(district));
                Assert.AreEqual(1 + before, game.DestinationDemandWeight(target.Id));
                var cargo = game.AllCargo.Where(c => c.Truck < 0).OrderBy(c => c.Id, StringComparer.Ordinal).First();
                // Isolate demand behavior from randomized cargo restrictions/destinations.
                cargo.Kind = CargoKind.Regular;
                cargo.To = target.Id;
                truck.Location = cargo.From;
                FinishRoundWithCargo(game, truck, cargo);
                int after = enabled ? Math.Min(2, (count + 1) / 3) : 0;
                Assert.AreEqual(after, game.DistrictDemandLevel(district));
            }
            Assert.AreEqual(enabled ? 1 : 0, game.DevelopedDistricts);
            Assert.AreEqual(enabled ? 2 : 0, game.DistrictGrowthLevels);
            Assert.AreEqual(enabled ? 4 : 0, game.DeliveriesToDevelopedDistricts);
            Assert.AreEqual(7, game.Players[0].Delivered);
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void SpecializationAndDemandAreDeterministicAndAccounted(bool specialized, bool demand)
        {
            var options = new BalanceRunOptions
            {
                mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics, players = 3,
                firstSeed = 42, matches = 2, magnateTrafficPolicy = MagnateTrafficPolicy.PriorityAdmission,
                magnateProductionChains = true, magnateProductionBacklog = true,
                magnateSpecializedProduction = specialized, magnateDynamicCityDemand = demand
            };
            var a = BalanceSimulation.Run(options, null);
            var b = BalanceSimulation.Run(options, null);
            Assert.AreEqual(2, a.completed);
            Assert.AreEqual(UnityEngine.JsonUtility.ToJson(a), UnityEngine.JsonUtility.ToJson(b));
            foreach (var row in a.matches)
            {
                Assert.AreEqual(row.productionOutputsReleased, row.productionReleasedByKind.Sum());
                Assert.AreEqual(row.productionCompleted, row.productionCompletedByKind.Sum());
                Assert.AreEqual(row.productionInputsDelivered, row.productionOutputsReleased + row.productionOutputsDiscarded);
                Assert.AreEqual(0, row.productionOutputsPending);
                foreach (CargoKind kind in Enum.GetValues(typeof(CargoKind)))
                {
                    int i = (int)kind;
                    Assert.LessOrEqual(row.productionCompletedByKind[i], row.productionReleasedByKind[i]);
                    if (kind != CargoKind.Fragile && (!specialized || (kind != CargoKind.Heavy && kind != CargoKind.Perishable)))
                        Assert.AreEqual(0, row.productionReleasedByKind[i]);
                }
                Assert.That(row.districtGrowthLevels, Is.InRange(row.developedDistricts, 2 * row.developedDistricts));
                Assert.LessOrEqual(row.deliveriesToDevelopedDistricts, row.seats.Sum(s => s.deliveries));
                if (!demand)
                {
                    Assert.AreEqual(0, row.developedDistricts);
                    Assert.AreEqual(0, row.districtGrowthLevels);
                    Assert.AreEqual(0, row.deliveriesToDevelopedDistricts);
                }
            }
        }

        [Test]
        public void NewExperimentsValidateModeAndSpecializationDependency()
        {
            var options = new BalanceRunOptions { magnateDynamicCityDemand = true };
            Assert.Throws<ArgumentException>(() => BalanceSimulation.Run(options, TestCities.Small()));
            options.magnateDynamicCityDemand = false;
            options.magnateSpecializedProduction = true;
            options.mode = BalanceMode.Magnate;
            options.policy = BalancePolicy.Logistics;
            Assert.Throws<ArgumentException>(() => BalanceSimulation.Run(options, null));
        }

        [TestCase(MagnateTrafficPolicy.LegacyGridlock, false, false)]
        [TestCase(MagnateTrafficPolicy.PriorityAdmission, false, false)]
        [TestCase(MagnateTrafficPolicy.LegacyGridlock, true, false)]
        [TestCase(MagnateTrafficPolicy.PriorityAdmission, true, false)]
        [TestCase(MagnateTrafficPolicy.PriorityAdmission, true, true)]
        public void MagnateLabExperimentsRemainDeterministicAndBounded(MagnateTrafficPolicy policy, bool chains, bool backlog)
        {
            var options = new BalanceRunOptions
            {
                mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics, players = 3,
                firstSeed = 42, matches = 2, magnateTrafficPolicy = policy, magnateProductionChains = chains,
                magnateProductionBacklog = backlog
            };
            var a = BalanceSimulation.Run(options, null);
            var b = BalanceSimulation.Run(options, null);
            Assert.AreEqual(2, a.completed);
            Assert.AreEqual(UnityEngine.JsonUtility.ToJson(a), UnityEngine.JsonUtility.ToJson(b));
            foreach (var row in a.matches)
            {
                Assert.Greater(row.intendedTraversals, 0);
                Assert.That(row.actualTraversals, Is.InRange(0, row.intendedTraversals));
                Assert.That(row.productionCompleted, Is.InRange(0, row.productionOutputsReleased));
                Assert.AreEqual(row.productionInputsDelivered, row.productionOutputsReleased + row.productionOutputsDiscarded);
                Assert.LessOrEqual(row.productionInputsDelivered, row.productionStarted);
                Assert.AreEqual(0, row.productionOutputsPending);
                Assert.LessOrEqual(row.productionOutputsDeferred, row.productionInputsDelivered);
                if (!chains) Assert.AreEqual(0, row.productionStarted);
                if (!backlog) Assert.AreEqual(0, row.productionOutputsDeferred);
                Assert.AreEqual(0, row.fleetUpgradesPurchased);
                Assert.AreEqual(0, row.fleetUpgradeSpending);
            }
        }

        [Test]
        public void MagnateExperimentOptionsAreRejectedOutsideMagnate()
        {
            var options = new BalanceRunOptions { magnateProductionChains = true };
            Assert.Throws<ArgumentException>(() => BalanceSimulation.Run(options, TestCities.Small()));
            options.magnateProductionChains = false;
            options.magnateTrafficPolicy = MagnateTrafficPolicy.PriorityAdmission;
            Assert.Throws<ArgumentException>(() => BalanceSimulation.Run(options, TestCities.Small()));
            options.mode = BalanceMode.Magnate;
            options.policy = BalancePolicy.Logistics;
            options.magnateTrafficPolicy = (MagnateTrafficPolicy)99;
            Assert.Throws<ArgumentException>(() => BalanceSimulation.Run(options, null));
            options.magnateTrafficPolicy = MagnateTrafficPolicy.LegacyGridlock;
            options.magnateProductionBacklog = true;
            Assert.Throws<ArgumentException>(() => BalanceSimulation.Run(options, null));
        }

        [Serializable]
        public sealed class MagnateExperimentMatrix
        {
            public int version = 1;
            public string planId = "stage10-magnate-prototype-v1";
            public BalanceRunReport[] reports;
        }

        [Test, Timeout(900000)]
        public void RunOptInMagnatePrototypeMatrix()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-cityHighwaysMagnatePrototype") < 0)
                Assert.Ignore("The Magnate prototype matrix is opt-in; use the dedicated workflow.");
            var reports = new List<BalanceRunReport>();
            foreach (var difficulty in new[] { MagnateDifficulty.Normal, MagnateDifficulty.Hard })
            foreach (int players in new[] { 2, 5 })
            foreach (var traffic in new[] { MagnateTrafficPolicy.LegacyGridlock, MagnateTrafficPolicy.PriorityAdmission })
            foreach (bool production in new[] { false, true })
            {
                var report = BalanceSimulation.Run(new BalanceRunOptions
                {
                    mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics, magnateDifficulty = difficulty,
                    players = players, firstSeed = 12000, matches = 4,
                    magnateTrafficPolicy = traffic, magnateProductionChains = production
                }, null);
                reports.Add(report);
                TestContext.WriteLine($"{difficulty}/{players}/{traffic}/{production}: {report.completed}/4 complete.");
            }
            var matrix = new MagnateExperimentMatrix { reports = reports.ToArray() };
            var folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath,
                "..", "artifacts", "magnate-prototype"));
            System.IO.Directory.CreateDirectory(folder);
            var path = System.IO.Path.Combine(folder, "matrix.json");
            // Export even if a game failed; the independent validator will refuse an incomplete grid.
            System.IO.File.WriteAllText(path, UnityEngine.JsonUtility.ToJson(matrix, true));
            Assert.AreEqual(16, reports.Count);
            Assert.AreEqual(64, reports.Sum(r => r.completed));
        }

        [Test, Timeout(1800000)]
        public void RunOptInMagnateCityDemandMatrix()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-cityHighwaysMagnateCityDemand") < 0)
                Assert.Ignore("The Magnate city demand matrix is opt-in; use the dedicated workflow.");
            var reports = new List<BalanceRunReport>();
            foreach (var difficulty in new[] { MagnateDifficulty.Normal, MagnateDifficulty.Hard })
            foreach (int players in new[] { 2, 5 })
            foreach (bool specialized in new[] { false, true })
            foreach (bool demand in new[] { false, true })
            {
                var report = BalanceSimulation.Run(new BalanceRunOptions
                {
                    mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics, magnateDifficulty = difficulty,
                    players = players, firstSeed = 14000, matches = 6,
                    magnateTrafficPolicy = MagnateTrafficPolicy.PriorityAdmission,
                    magnateProductionChains = true, magnateProductionBacklog = true,
                    magnateSpecializedProduction = specialized, magnateDynamicCityDemand = demand
                }, null);
                reports.Add(report);
                TestContext.WriteLine($"{difficulty}/{players}/specialized={specialized}/demand={demand}: {report.completed}/6 complete.");
            }
            var matrix = new MagnateExperimentMatrix
            {
                planId = "stage10-magnate-city-demand-v1", reports = reports.ToArray()
            };
            var folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath,
                "..", "artifacts", "magnate-city-demand"));
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "matrix.json"),
                UnityEngine.JsonUtility.ToJson(matrix, true));
            Assert.AreEqual(16, reports.Count);
            Assert.AreEqual(96, reports.Sum(r => r.completed));
        }

        static LogisticsGame CreateRecordedMatch(int seats = 2, bool economy = true, bool opening = true,
            MagnateDifficulty difficulty = MagnateDifficulty.Normal, bool recording = true)
        {
            var cfg = MagnateConfig.For(difficulty);
            cfg.OpeningBuildRound = opening;
            cfg.RandomFirstPlayer = true;
            cfg.TrafficPolicy = economy ? MagnateTrafficPolicy.PriorityAdmission : MagnateTrafficPolicy.LegacyGridlock;
            cfg.ProductionChains = cfg.ProductionBacklog = cfg.SpecializedProduction = cfg.DynamicCityDemand = economy;
            return new LogisticsGame(CityGenerator.Generate(42), Enumerable.Range(0, seats).Select(i => "Company " + i).ToArray(),
                Enumerable.Repeat(true, seats).ToArray(), 197, cfg, recording);
        }

        static MagnateCommandCheckpoint WireCopy(MagnateCommandCheckpoint checkpoint) =>
            UnityEngine.JsonUtility.FromJson<MagnateCommandCheckpoint>(UnityEngine.JsonUtility.ToJson(checkpoint));

        [TestCase(2, false, MagnateDifficulty.Normal)]
        [TestCase(2, true, MagnateDifficulty.Hard)]
        [TestCase(5, true, MagnateDifficulty.Normal)]
        public void RecordedMatchRestoresAtBuildAndPlanAndFinishesIdentically(int seats, bool economy, MagnateDifficulty difficulty)
        {
            var original = CreateRecordedMatch(seats, economy, true, difficulty);
            var rng = new Random(71);
            // Real bot commands, including planned-traffic maps, not direct fixture mutation.
            for (int step = 0; step < seats * 5; step++) Step(original, rng);
            Assert.AreEqual(MagnatePhase.Build, original.Phase);
            var restoredBuild = LogisticsGame.RestoreCommandCheckpoint(WireCopy(original.CaptureCommandCheckpoint()));
            Assert.AreEqual(original.ReportRunId, restoredBuild.ReportRunId);
            Assert.AreEqual(original.CheckpointFingerprint(), restoredBuild.CheckpointFingerprint());
            Step(original, rng);
            Assert.AreEqual(MagnatePhase.Plan, original.Phase);
            var restored = LogisticsGame.RestoreCommandCheckpoint(WireCopy(original.CaptureCommandCheckpoint()));
            Assert.AreEqual(original.ReportRunId, restored.ReportRunId);
            Assert.AreEqual(original.CheckpointFingerprint(), restored.CheckpointFingerprint());
            // The bot decision RNG is separate from the simulation RNG. Supply the
            // same future command policy stream; UI bot RNG restoration is not implemented.
            var a = new Random(93);
            var b = new Random(93);
            int steps = 0;
            while (original.Phase != MagnatePhase.GameOver && steps++ < 2 * seats * original.TotalRounds)
            {
                Step(original, a);
                Step(restored, b);
                Assert.AreEqual(original.CheckpointFingerprint(), restored.CheckpointFingerprint());
            }
            Assert.AreEqual(MagnatePhase.GameOver, original.Phase);
            Assert.AreEqual(original.ReportRunId, restored.ReportRunId);
            var terminal = LogisticsGame.RestoreCommandCheckpoint(WireCopy(restored.CaptureCommandCheckpoint()));
            Assert.AreEqual(original.CheckpointFingerprint(), terminal.CheckpointFingerprint());
            Assert.AreEqual(original.ReportRunId, terminal.ReportRunId);
            Assert.AreEqual(original.TotalRounds - 1, original.Reports.Count);
            CheckReports(original, restored);
            CheckReports(original, terminal);
        }

        static void CheckReports(LogisticsGame expected, LogisticsGame replay)
        {
            CollectionAssert.AreEqual(expected.Reports.Select(r => r.Round), replay.Reports.Select(r => r.Round));
            Assert.AreSame(replay.LastReport, replay.Reports.Last());
            foreach (var report in replay.Reports)
            {
                var original = expected.Reports.Single(r => r.Round == report.Round);
                Assert.AreEqual(replay.Players.Count, report.Companies.Count);
                CollectionAssert.AreEqual(original.Companies.Select(c => (c.Company, c.ScoreBefore, c.ScoreAfter,
                    c.TollIn, c.TollOut, c.HubIn, c.ReputationChange, c.InfluenceChange)),
                    report.Companies.Select(c => (c.Company, c.ScoreBefore, c.ScoreAfter,
                    c.TollIn, c.TollOut, c.HubIn, c.ReputationChange, c.InfluenceChange)));
                CollectionAssert.AreEqual(original.Moves.Select(m => (m.Truck, m.Company, m.DeliveryPoints, m.OrderPoints,
                    m.HubPaid, m.MissedPickup, m.Replacement, string.Join(",", m.CrossedRoads))),
                    report.Moves.Select(m => (m.Truck, m.Company, m.DeliveryPoints, m.OrderPoints,
                    m.HubPaid, m.MissedPickup, m.Replacement, string.Join(",", m.CrossedRoads))));
                foreach (var change in report.Companies)
                {
                    int trips = report.Moves.Where(m => m.Company == change.Company)
                        .Sum(m => m.Points + m.OrderPoints - m.HubPaid);
                    Assert.AreEqual(change.ScoreChange, trips + change.TollIn + change.HubIn);
                }
                Assert.AreEqual(report.Companies.Sum(c => c.HubIn), report.Moves.Sum(m => m.HubPaid));
                Assert.AreEqual(report.Companies.Sum(c => c.TollIn), report.Companies.Sum(c => c.TollOut));
                Assert.AreEqual(report.Traversals.Values.Sum(), report.Moves.Sum(m => m.CrossedRoads.Count));
                foreach (var move in report.Moves)
                    Assert.AreEqual(move.Stops.Count - 1, move.CrossedRoads.Count);
            }
            foreach (var player in replay.Players)
                Assert.AreEqual(player.Score, replay.Reports.Last().Companies[player.Index].ScoreAfter);
        }

        [Test]
        public void RecordingDoesNotChangeLegacyOrEconomyGameplay()
        {
            foreach (bool economy in new[] { false, true })
            {
                var recorded = CreateRecordedMatch(economy: economy);
                var plain = CreateRecordedMatch(economy: economy, recording: false);
                var a = new Random(71); var b = new Random(71);
                for (int i = 0; i < 10; i++)
                {
                    Step(recorded, a); Step(plain, b);
                    Assert.AreEqual(recorded.CheckpointFingerprint(), plain.CheckpointFingerprint());
                }
                Assert.IsEmpty(plain.Reports);
                Assert.IsNotEmpty(recorded.Reports);
                Assert.Throws<InvalidOperationException>(() => plain.CaptureCommandCheckpoint());
                Assert.Greater(recorded.CaptureCommandCheckpoint().commands.Length, 0);
            }
        }

        [Test]
        public void RejectedCommandsAreNotRecordedAndCaptureDoesNotAliasLiveState()
        {
            var game = CreateRecordedMatch(opening: false);
            var first = game.CaptureCommandCheckpoint();
            Assert.IsNotNull(game.BuildOrUpgrade("missing-road"));
            Assert.IsNotNull(game.UpgradeHub("missing-hub"));
            game.ClearTruck(-1);
            game.FinishPlanning();
            Assert.AreEqual(0, game.CaptureCommandCheckpoint().commands.Length);
            game.FinishBuild();
            var truck = game.Trucks.First(t => t.Owner == game.CurrentPlayerIndex);
            var target = game.Map.RoadsAt(truck.Location).First(r => game.IsPublic(r.Id)).OtherEnd(truck.Location);
            var planned = new Dictionary<string, int>();
            var road = game.Map.RoadsAt(truck.Location).First(r => game.IsPublic(r.Id));
            planned[road.Id] = 2;
            Assert.IsNull(game.PlanTruck(truck.Id, null, target, planned));
            planned[road.Id] = 25;
            game.ClearTruck(truck.Id);
            var data = game.CaptureCommandCheckpoint();
            Assert.AreEqual(3, data.commands.Length);
            Assert.AreEqual(MagnateCommandKind.PlanTruck, data.commands[1].kind);
            Assert.AreEqual(2, data.commands[1].planned[0].count);
            var copy = game.CaptureCommandCheckpoint();
            copy.commands[1].planned[0].count = 9;
            copy.config.HubUpgradeCost[2] = 999;
            copy.names[0] = "changed";
            Assert.AreEqual(2, game.CaptureCommandCheckpoint().commands[1].planned[0].count);
            Assert.AreNotEqual(999, game.Config.HubUpgradeCost[2]);
            Assert.AreNotEqual("changed", game.Players[0].Name);
            Assert.AreEqual(0, first.commands.Length);
            Assert.AreEqual(game.CheckpointFingerprint(), LogisticsGame.RestoreCommandCheckpoint(WireCopy(data)).CheckpointFingerprint());
        }

        [TestCase("future")]
        [TestCase("bad-id")]
        [TestCase("map")]
        [TestCase("initial")]
        [TestCase("final")]
        [TestCase("boundary")]
        [TestCase("invalid-command")]
        [TestCase("config")]
        [TestCase("too-many")]
        [TestCase("null-entry")]
        public void MalformedCheckpointFailsWithoutChangingLiveGame(string flaw)
        {
            var game = CreateRecordedMatch();
            game.FinishBuild();
            var before = game.CheckpointFingerprint();
            var checkpoint = game.CaptureCommandCheckpoint();
            switch (flaw)
            {
                case "future": checkpoint.version++; break;
                case "bad-id": checkpoint.runId = "bad"; break;
                case "map": checkpoint.mapSeed++; break;
                case "initial": checkpoint.initialFingerprint = new string('0', 64); break;
                case "final": checkpoint.finalFingerprint = new string('0', 64); break;
                case "boundary": checkpoint.commands[0].seat = (checkpoint.commands[0].seat + 1) % 2; break;
                case "invalid-command": checkpoint.commands[0].kind = MagnateCommandKind.BuildRoad; checkpoint.commands[0].id = "missing"; break;
                case "config": checkpoint.config.Rounds = 100000; break;
                case "too-many": checkpoint.commands = new MagnateRecordedCommand[MagnateCommandCheckpoint.MaxCommands + 1]; break;
                case "null-entry": checkpoint.commands[0] = null; break;
            }
            Assert.Throws<System.IO.InvalidDataException>(() => LogisticsGame.RestoreCommandCheckpoint(checkpoint));
            Assert.AreEqual(before, game.CheckpointFingerprint());
        }

        [Test]
        public void UnrecordedStateMutationIsDetectedRatherThanSilentlyLost()
        {
            var game = CreateRecordedMatch();
            game.Players[0].Score += 17;
            Assert.Throws<System.IO.InvalidDataException>(() =>
                LogisticsGame.RestoreCommandCheckpoint(game.CaptureCommandCheckpoint()));
        }

        static List<RoundReport> AssertCompletesDeterministically(LogisticsGame a,LogisticsGame b)
        {
            var rngA = new Random(71);
            var rngB = new Random(71);
            int limit = 2 * a.Players.Count * a.TotalRounds + 1;
            int steps = 0;
            bool sawPlanning = false;
            var reports = new List<RoundReport>();
            while (a.Phase != MagnatePhase.GameOver && steps < limit)
            {
                Assert.AreEqual(a.Phase, b.Phase);
                Assert.AreEqual(a.CurrentPlayerIndex, b.CurrentPlayerIndex);
                sawPlanning |= a.Phase == MagnatePhase.Plan;
                Step(a, rngA);
                Step(b, rngB);
                AssertState(a, b);
                AssertReferences(a);
                if (a.LastReport != null && (reports.Count == 0 || reports[reports.Count - 1].Round != a.LastReport.Round))
                {
                    Assert.IsNotNull(b.LastReport);
                    Assert.AreEqual(a.LastReport.Round,b.LastReport.Round);
                    CollectionAssert.AreEqual(a.LastReport.Moves.Select(m =>
                        (m.Truck,m.Delivered,m.StoppedBefore,m.Reason,m.Points,string.Join(",",m.Stops))),
                        b.LastReport.Moves.Select(m =>
                        (m.Truck,m.Delivered,m.StoppedBefore,m.Reason,m.Points,string.Join(",",m.Stops))));
                    reports.Add(a.LastReport);
                }
                steps++;
            }
            Assert.IsTrue(sawPlanning);
            Assert.AreEqual(MagnatePhase.GameOver, a.Phase, "bounded match did not terminate");
            Assert.AreEqual(a.TotalRounds, a.Round);
            Assert.AreEqual(a.TotalRounds, a.LastReport.Round);
            Assert.AreEqual(GamePhase.GameOver, a.Board.Phase);
            // Phase completion commands must be inert after game over.
            a.FinishBuild();
            a.FinishPlanning();
            AssertState(a, b);
            return reports;
        }

        static LogisticsGame Create(MagnateDifficulty difficulty, int seats, bool opening, int seed)
        {
            var config = MagnateConfig.For(difficulty);
            config.Rounds = 3;
            config.TrucksPerPlayer = 2;
            config.OpeningBuildRound = opening;
            config.RandomFirstPlayer = true;
            var names = Enumerable.Range(0, seats).Select(i => "Bot " + i).ToArray();
            return new LogisticsGame(CityGenerator.Generate(seed), names,
                Enumerable.Repeat(true, seats).ToArray(), seed, config);
        }

        static void Step(LogisticsGame game, Random rng)
        {
            if (game.Phase == MagnatePhase.Build) LogisticsBot.Build(game, rng);
            else if (game.Phase == MagnatePhase.Plan) LogisticsBot.Plan(game, rng);
            else Assert.Fail("Unexpected terminal state");
        }

        static void AssertState(LogisticsGame a, LogisticsGame b)
        {
            Assert.AreEqual(a.Round, b.Round);
            Assert.AreEqual(a.Phase, b.Phase);
            Assert.AreEqual(a.CurrentPlayerIndex, b.CurrentPlayerIndex);
            CollectionAssert.AreEqual(a.TurnOrder, b.TurnOrder);
            CollectionAssert.AreEqual(a.Players.Select(p => (p.Score, p.BuildPoints, p.Influence, p.Reputation, p.Delivered)),
                b.Players.Select(p => (p.Score, p.BuildPoints, p.Influence, p.Reputation, p.Delivered)));
            CollectionAssert.AreEqual(a.Hubs.Select(h => (h.LocationId, h.Owner, h.Level)),
                b.Hubs.Select(h => (h.LocationId, h.Owner, h.Level)));
            CollectionAssert.AreEqual(a.Trucks.Select(t => (t.Id, t.Owner, t.Location, t.Cargo, t.PlannedCargo, t.Target, string.Join(",", t.Route))),
                b.Trucks.Select(t => (t.Id, t.Owner, t.Location, t.Cargo, t.PlannedCargo, t.Target, string.Join(",", t.Route))));
            CollectionAssert.AreEqual(a.AllCargo.OrderBy(c => c.Id).Select(c => (c.Id, c.Kind, c.From, c.To, c.Truck, c.SpawnRound)),
                b.AllCargo.OrderBy(c => c.Id).Select(c => (c.Id, c.Kind, c.From, c.To, c.Truck, c.SpawnRound)));
            CollectionAssert.AreEqual(a.Map.Roads.Select(r => a.Board.GetRoadOwner(r.Id)),
                b.Map.Roads.Select(r => b.Board.GetRoadOwner(r.Id)));
        }

        static void AssertReferences(LogisticsGame game)
        {
            Assert.AreEqual(game.Trucks.Count, game.Trucks.Select(t => t.Id).Distinct().Count());
            foreach (var truck in game.Trucks)
            {
                Assert.IsNotNull(game.Map.GetLocation(truck.Location));
                Assert.That(truck.Owner, Is.InRange(0, game.Players.Count - 1));
                foreach (string road in truck.Route) Assert.IsNotNull(game.Map.GetRoad(road));
                if (truck.Cargo != null)
                {
                    var cargo = game.GetCargo(truck.Cargo);
                    Assert.IsNotNull(cargo);
                    Assert.AreEqual(truck.Id, cargo.Truck);
                }
            }
            foreach (var cargo in game.AllCargo.Where(c => c.Truck >= 0))
                Assert.IsTrue(game.Trucks.Any(t => t.Id == cargo.Truck && t.Cargo == cargo.Id));
        }
    }
}
