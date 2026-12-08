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
