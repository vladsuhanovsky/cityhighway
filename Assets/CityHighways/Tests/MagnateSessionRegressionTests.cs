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

        [TestCase(62, TestName = "Полная_партия_Магната_на_seed_62")]
        [TestCase(109, TestName = "Полная_партия_Магната_на_seed_109")]
        [TestCase(114, TestName = "Полная_партия_Магната_на_seed_114")]
        public void CustomRiverCitiesSupportFullMagnateMatches(int seed)
        {
            LogisticsGame CreateMatch()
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
                var config = MagnateConfig.For(MagnateDifficulty.Normal);
                config.RandomFirstPlayer = true;
                return new LogisticsGame(city,new[] { "Bot 1", "Bot 2", "Bot 3" },
                    new[] { true,true,true },seed,config);
            }

            var a = CreateMatch();
            var reports = AssertCompletesDeterministically(a,CreateMatch());
            Assert.AreEqual(a.Config.Rounds,reports.Count);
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
        public void FleetUpgradeValidatesOwnerPhaseBudgetHubAndCargo()
        {
            var config = new MagnateConfig { FleetUpgrades = true, OpeningBuildRound = true,
                TrucksPerPlayer = 2, SpawnChance = 0, EventChance = 0 };
            var game = new LogisticsGame(CityGenerator.Generate(42), new[] { "A", "B" }, new[] { false, false }, 42, config);
            var truck = game.Trucks.First(t => t.Owner == 0);
            Assert.IsNotNull(game.UpgradeTruck(truck.Id));
            Assert.IsFalse(truck.SpeedUpgraded);
            game.FinishBuild();
            game.FinishBuild();
            var own = game.Trucks.First(t => t.Owner == game.CurrentPlayerIndex);
            var other = game.Trucks.First(t => t.Owner != game.CurrentPlayerIndex);
            Assert.IsNotNull(game.UpgradeTruck(other.Id));
            Assert.IsNotNull(game.UpgradeTruck(-1));
            int initial = game.CurrentPlayer.BuildPoints;
            string hub = own.Location;
            own.Location = game.Map.Locations.First(l => game.HubAt(l.Id) == null).Id;
            Assert.IsNotNull(game.UpgradeTruck(own.Id));
            own.Location = hub;
            own.Cargo = "test";
            Assert.IsNotNull(game.UpgradeTruck(own.Id));
            own.Cargo = null;
            own.PlannedCargo = "test";
            Assert.IsNotNull(game.UpgradeTruck(own.Id));
            own.PlannedCargo = null;
            game.CurrentPlayer.BuildPoints = MagnateConfig.FleetUpgradeCost - 1;
            Assert.IsNotNull(game.UpgradeTruck(own.Id));
            game.CurrentPlayer.BuildPoints = initial;
            config.FleetUpgrades = false;
            Assert.IsNotNull(game.UpgradeTruck(own.Id));
            config.FleetUpgrades = true;
            int baseSpeed = game.SpeedOf(own);
            Assert.IsNull(game.UpgradeTruck(own.Id));
            Assert.AreEqual(initial - MagnateConfig.FleetUpgradeCost, game.CurrentPlayer.BuildPoints);
            Assert.AreEqual(baseSpeed + MagnateConfig.FleetSpeedBonus, game.SpeedOf(own));
            Assert.AreEqual(game.SpeedOf(CargoKind.Heavy) + MagnateConfig.FleetSpeedBonus, game.SpeedOfForTruck(CargoKind.Heavy, own));
            Assert.AreEqual(game.SpeedOf(CargoKind.Heavy), game.SpeedOfForTruck(CargoKind.Heavy, other));
            Assert.IsTrue(own.SpeedUpgraded);
            Assert.IsNotNull(game.UpgradeTruck(own.Id));
            Assert.AreEqual(1, game.FleetUpgradesPurchased);
            Assert.AreEqual(MagnateConfig.FleetUpgradeCost, game.FleetUpgradeSpending);
            game.FinishBuild();
            Assert.IsNotNull(game.UpgradeTruck(game.Trucks.First(t => t.Owner == game.CurrentPlayerIndex && t != own).Id));
        }

        [Test]
        public void UpgradedTruckCrossesRoadOutsideOrdinarySpeedBudget()
        {
            var city = CityGenerator.Generate(42);
            var config = new MagnateConfig
            {
                FleetUpgrades = true, OpeningBuildRound = false, Rounds = 2,
                TrucksPerPlayer = 1, MaxTrucksPerPlayer = 1, SpawnChance = 0, EventChance = 0,
                CapacityStreet = 2, CapacityWide = 2, CapacityHighway = 2
            };
            var game = new LogisticsGame(city, new[] { "A", "B" }, new[] { false, false }, 42, config);
            var upgraded = game.Trucks.Single(t => t.Owner == 0);
            var ordinary = game.Trucks.Single(t => t.Owner == 1);
            Assert.AreEqual(0, game.CurrentPlayerIndex);
            Assert.IsNull(game.UpgradeTruck(upgraded.Id));
            var road = game.Map.Roads.Where(r => game.IsPublic(r.Id) && game.Allowed(r, null) && r.Length >= 3)
                .OrderBy(r => r.Length).ThenBy(r => r.Id, StringComparer.Ordinal).First();
            config.TruckSpeed = road.Length - 1;
            upgraded.Location = road.A;
            ordinary.Location = road.A;
            for (int i = 0; i < game.Players.Count; i++)
            {
                game.FinishBuild();
                var truck = game.Trucks.Single(t => t.Owner == game.CurrentPlayerIndex);
                Assert.IsNull(game.PlanTruck(truck.Id, null, road.B));
                CollectionAssert.AreEqual(new[] { road.Id }, truck.Route);
                game.FinishPlanning();
            }
            Assert.AreEqual(road.B, upgraded.Location);
            Assert.AreEqual(road.A, ordinary.Location);
            Assert.AreEqual(1, game.LastReport.Traversals[road.Id]);
            Assert.AreEqual(1, game.LastReport.Traffic[road.Id]);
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

        [TestCase(MagnateTrafficPolicy.LegacyGridlock, false, false, false)]
        [TestCase(MagnateTrafficPolicy.PriorityAdmission, false, false, false)]
        [TestCase(MagnateTrafficPolicy.LegacyGridlock, true, false, false)]
        [TestCase(MagnateTrafficPolicy.PriorityAdmission, true, false, false)]
        [TestCase(MagnateTrafficPolicy.PriorityAdmission, true, true, false)]
        [TestCase(MagnateTrafficPolicy.PriorityAdmission, false, false, true)]
        [TestCase(MagnateTrafficPolicy.PriorityAdmission, true, true, true)]
        public void MagnateLabExperimentsRemainDeterministicAndBounded(MagnateTrafficPolicy policy, bool chains, bool backlog, bool fleet)
        {
            var options = new BalanceRunOptions
            {
                mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics, players = 3,
                firstSeed = 42, matches = 2, magnateTrafficPolicy = policy, magnateProductionChains = chains,
                magnateProductionBacklog = backlog, magnateFleetUpgrades = fleet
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
                Assert.AreEqual(row.fleetUpgradesPurchased * MagnateConfig.FleetUpgradeCost, row.fleetUpgradeSpending);
                Assert.LessOrEqual(row.fleetUpgradesPurchased, options.players * MagnateConfig.For(options.magnateDifficulty).MaxTrucksPerPlayer);
                if (!chains) Assert.AreEqual(0, row.productionStarted);
                if (!backlog) Assert.AreEqual(0, row.productionOutputsDeferred);
                if (!fleet) Assert.AreEqual(0, row.fleetUpgradesPurchased);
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
        public void RunOptInMagnateFollowupMatrix()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-cityHighwaysMagnateFollowup") < 0)
                Assert.Ignore("The Magnate follow-up matrix is opt-in; use the dedicated workflow.");
            var variants = new[]
            {
                (traffic: MagnateTrafficPolicy.LegacyGridlock, chains: false, backlog: false, fleet: false),
                (traffic: MagnateTrafficPolicy.PriorityAdmission, chains: false, backlog: false, fleet: false),
                (traffic: MagnateTrafficPolicy.PriorityAdmission, chains: true, backlog: false, fleet: false),
                (traffic: MagnateTrafficPolicy.PriorityAdmission, chains: true, backlog: true, fleet: false),
                (traffic: MagnateTrafficPolicy.PriorityAdmission, chains: false, backlog: false, fleet: true)
            };
            var reports = new List<BalanceRunReport>();
            foreach (var difficulty in new[] { MagnateDifficulty.Normal, MagnateDifficulty.Hard })
            foreach (int players in new[] { 2, 5 })
            foreach (var variant in variants)
            {
                var report = BalanceSimulation.Run(new BalanceRunOptions
                {
                    mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics, magnateDifficulty = difficulty,
                    players = players, firstSeed = 13000, matches = 8,
                    magnateTrafficPolicy = variant.traffic, magnateProductionChains = variant.chains,
                    magnateProductionBacklog = variant.backlog, magnateFleetUpgrades = variant.fleet
                }, null);
                reports.Add(report);
                TestContext.WriteLine($"{difficulty}/{players}/{variant}: {report.completed}/8 complete.");
            }
            var matrix = new MagnateExperimentMatrix
            {
                planId = "stage10-magnate-followup-v1", reports = reports.ToArray()
            };
            var folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath,
                "..", "artifacts", "magnate-followup"));
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "matrix.json"),
                UnityEngine.JsonUtility.ToJson(matrix, true));
            Assert.AreEqual(20, reports.Count);
            Assert.AreEqual(160, reports.Sum(r => r.completed));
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

        [TestCase(2, false)]
        [TestCase(5, false)]
        [TestCase(2, true)]
        [TestCase(5, true)]
        public void MixedFleetStartsWithEqualClassCountsAndNoExtraRandomDraws(int seats, bool enabled)
        {
            LogisticsGame CreateFleet(bool mixed)
            {
                var config = new MagnateConfig { SpecializedFleet = mixed };
                var names = Enumerable.Range(0, seats).Select(i => "Bot " + i).ToArray();
                return new LogisticsGame(CityGenerator.Generate(42), names, Enumerable.Repeat(true, seats).ToArray(), 42, config);
            }
            var control = CreateFleet(false);
            var game = CreateFleet(enabled);
            CollectionAssert.AreEqual(control.Trucks.Select(t => (t.Id, t.Owner, t.Location)),
                game.Trucks.Select(t => (t.Id, t.Owner, t.Location)));
            CollectionAssert.AreEqual(control.AllCargo.OrderBy(c=>c.Id).Select(c=>(c.Id,c.Kind,c.From,c.To,c.Value)),
                game.AllCargo.OrderBy(c=>c.Id).Select(c=>(c.Id,c.Kind,c.From,c.To,c.Value)));
            for (int p = 0; p < seats; p++)
                CollectionAssert.AreEqual(enabled
                    ? new[] { MagnateTruckClass.Standard, MagnateTruckClass.Express, MagnateTruckClass.HeavyHauler }
                    : new[] { MagnateTruckClass.Standard, MagnateTruckClass.Standard, MagnateTruckClass.Standard },
                    game.Trucks.Where(t => t.Owner == p).Select(t => t.VehicleClass));
        }

        [Test]
        public void MixedFleetSpeedAndRestrictionsPreserveRoadRequirements()
        {
            var game = new LogisticsGame(CityGenerator.Generate(42), new[] { "A", "B" }, new[] { false, false },
                42, new MagnateConfig { SpecializedFleet = true, OpeningBuildRound = false, EventChance = 0 });
            var standard = game.Trucks.First(t => t.Owner == 0 && t.VehicleClass == MagnateTruckClass.Standard);
            var express = game.Trucks.First(t => t.Owner == 0 && t.VehicleClass == MagnateTruckClass.Express);
            var heavy = game.Trucks.First(t => t.Owner == 0 && t.VehicleClass == MagnateTruckClass.HeavyHauler);
            Assert.AreEqual(game.SpeedOf(CargoKind.Regular), game.SpeedOfForTruck(CargoKind.Regular, standard));
            Assert.AreEqual(game.SpeedOf(CargoKind.Perishable) + 1, game.SpeedOfForTruck(CargoKind.Perishable, express));
            Assert.AreEqual(game.SpeedOf((CargoKind?)null) + 1, game.SpeedOfForTruck(null, express));
            Assert.AreEqual(game.SpeedOf(CargoKind.Heavy) + 2, game.SpeedOfForTruck(CargoKind.Heavy, heavy));
            Assert.AreEqual(game.SpeedOf(CargoKind.Regular) - 1, game.SpeedOfForTruck(CargoKind.Regular, heavy));
            Assert.IsFalse(game.CanCarry(express, CargoKind.Heavy));
            Assert.IsFalse(game.CanCarry(express, CargoKind.Oversized));
            Assert.IsTrue(game.CanCarry(standard, CargoKind.Heavy));
            Assert.IsTrue(game.CanCarry(heavy, CargoKind.Heavy));
            var narrow = game.Map.Roads.First(r => game.IsBuilt(r.Id) && !game.IsWide(r));
            Assert.IsFalse(game.Allowed(narrow, CargoKind.Heavy));
            game.Config.SpecializedFleet = false;
            Assert.IsTrue(game.CanCarry(express, CargoKind.Heavy));
            Assert.AreEqual(game.SpeedOf(CargoKind.Heavy), game.SpeedOfForTruck(CargoKind.Heavy, heavy));
        }

        [Test]
        public void ExpressRejectsHeavyCargoWithoutChangingPlanAndHaulerDeliversIt()
        {
            var config = new MagnateConfig { SpecializedFleet = true, OpeningBuildRound = false,
                TrucksPerPlayer = 3, TruckSpeed = 100, SpawnChance = 1, EventChance = 0 };
            var game = new LogisticsGame(CityGenerator.Generate(42), new[] { "A", "B" }, new[] { false, false }, 42, config);
            var express = game.Trucks.First(t => t.Owner == 0 && t.VehicleClass == MagnateTruckClass.Express);
            var heavy = game.Trucks.First(t => t.Owner == 0 && t.VehicleClass == MagnateTruckClass.HeavyHauler);
            var road = game.Map.Roads.Where(r => game.IsPublic(r.Id) && game.Allowed(r, CargoKind.Heavy))
                .OrderBy(r=>r.Length).ThenBy(r=>r.Id, StringComparer.Ordinal).First();
            var cargo = game.AllCargo.OrderBy(c=>c.Id, StringComparer.Ordinal).First();
            cargo.Kind = CargoKind.Heavy;
            cargo.From = road.A;
            cargo.To = road.B;
            express.Location = heavy.Location = road.A;
            game.FinishBuild();
            Assert.IsNotNull(game.PlanTruck(express.Id, cargo.Id, cargo.To));
            Assert.IsNull(express.PlannedCargo);
            Assert.AreEqual(0, express.Route.Count);
            Assert.AreEqual(-1, cargo.Truck);
            Assert.IsNull(game.PlanTruck(heavy.Id, cargo.Id, cargo.To));
            game.FinishPlanning();
            game.FinishBuild();
            game.FinishPlanning();
            Assert.AreEqual(road.B, heavy.Location);
            Assert.AreEqual(road.A, express.Location);
            Assert.AreEqual(1, game.FleetDeliveriesByClass[(int)MagnateTruckClass.HeavyHauler]);
            Assert.AreEqual(1, game.FleetHeavyDeliveriesByClass[(int)MagnateTruckClass.HeavyHauler]);
            Assert.AreEqual(0, game.FleetHeavyDeliveriesByClass[(int)MagnateTruckClass.Express]);
            Assert.AreEqual(1, game.FleetDeliveriesByClass.Sum());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MixedFleetSimulationsRepeatAndConserveClassDeliveries(bool mixed)
        {
            var options = new BalanceRunOptions
            {
                mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics, players = 3, firstSeed = 42, matches = 2,
                magnateTrafficPolicy = MagnateTrafficPolicy.PriorityAdmission, magnateProductionChains = true,
                magnateProductionBacklog = true, magnateSpecializedProduction = true, magnateDynamicCityDemand = true,
                magnateSpecializedFleet = mixed
            };
            var a = BalanceSimulation.Run(options, null);
            var b = BalanceSimulation.Run(options, null);
            Assert.AreEqual(2, a.completed);
            Assert.AreEqual(UnityEngine.JsonUtility.ToJson(a), UnityEngine.JsonUtility.ToJson(b));
            foreach (var row in a.matches)
            {
                Assert.AreEqual(row.seats.Sum(s => s.deliveries), row.fleetDeliveriesByClass.Sum());
                Assert.AreEqual(0, row.fleetHeavyDeliveriesByClass[(int)MagnateTruckClass.Express]);
                for (int i = 0; i < 3; i++)
                    Assert.LessOrEqual(row.fleetHeavyDeliveriesByClass[i] + row.fleetPerishableDeliveriesByClass[i], row.fleetDeliveriesByClass[i]);
                if (!mixed) Assert.AreEqual(0, row.fleetDeliveriesByClass.Skip(1).Sum());
            }
        }

        [Test]
        public void MixedFleetOptionCannotLeakIntoClassic()
        {
            Assert.Throws<ArgumentException>(() => BalanceSimulation.Run(
                new BalanceRunOptions { magnateSpecializedFleet = true }, TestCities.Small()));
        }

        [Test, Timeout(1800000)]
        public void RunOptInMagnateMixedFleetMatrix()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-cityHighwaysMagnateMixedFleet") < 0)
                Assert.Ignore("The Magnate mixed fleet matrix is opt-in; use the dedicated workflow.");
            var reports = new List<BalanceRunReport>();
            foreach (var difficulty in new[] { MagnateDifficulty.Normal, MagnateDifficulty.Hard })
            foreach (int players in new[] { 2, 5 })
            foreach (bool mixed in new[] { false, true })
            {
                var report = BalanceSimulation.Run(new BalanceRunOptions
                {
                    mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics, magnateDifficulty = difficulty,
                    players = players, firstSeed = 15000, matches = 8,
                    magnateTrafficPolicy = MagnateTrafficPolicy.PriorityAdmission,
                    magnateProductionChains = true, magnateProductionBacklog = true,
                    magnateSpecializedProduction = true, magnateDynamicCityDemand = true,
                    magnateSpecializedFleet = mixed
                }, null);
                reports.Add(report);
                TestContext.WriteLine($"{difficulty}/{players}/mixed={mixed}: {report.completed}/8 complete.");
            }
            var matrix = new MagnateExperimentMatrix
            {
                planId = "stage10-magnate-mixed-fleet-v1", reports = reports.ToArray()
            };
            var folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath,
                "..", "artifacts", "magnate-mixed-fleet"));
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "matrix.json"),
                UnityEngine.JsonUtility.ToJson(matrix, true));
            Assert.AreEqual(8, reports.Count);
            Assert.AreEqual(64, reports.Sum(r => r.completed));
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
