using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CityHighways.Core;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class MagnateOrderConfirmationTests
    {
        const string Plan = "stage10-magnate-order-heldout-v1";
        const int Seed = 16100, Count = 32;
        [Serializable]
        public sealed class Shard
        {
            public int version = 1, difficulty;
            public string planId = Plan;
            public BalanceRunReport[] reports;
        }

        static BalanceRunOptions Options(int difficulty, int players, bool rotate, int seed, int count) =>
            new BalanceRunOptions
            {
                mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics,
                magnateDifficulty = (MagnateDifficulty)difficulty, players = players,
                firstSeed = seed, matches = count,
                magnateTrafficPolicy = MagnateTrafficPolicy.PriorityAdmission,
                magnateProductionChains = true, magnateProductionBacklog = true,
                magnateSpecializedProduction = true, magnateDynamicCityDemand = true,
                magnateRotateOrder = rotate
            };

        [TestCase(3)]
        [TestCase(5)]
        public void LabRotationPreservesInitialConditionsAndCompletes(int players)
        {
            var a = BalanceSimulation.Run(Options(1, players, false, 16099, 1), null);
            var b = BalanceSimulation.Run(Options(1, players, true, 16099, 1), null);
            Assert.AreEqual(1, a.completed);
            Assert.AreEqual(1, b.completed);
            Assert.IsFalse(a.options.magnateRotateOrder);
            Assert.IsTrue(b.options.magnateRotateOrder);
            var x = a.matches.Single(); var y = b.matches.Single();
            Assert.AreEqual(x.mapSeed, y.mapSeed);
            Assert.AreEqual(x.rounds, y.rounds);
            Assert.AreEqual(x.initialTruckCount, y.initialTruckCount);
            CollectionAssert.AreEqual(x.seats.Select(s => s.openingOrder), y.seats.Select(s => s.openingOrder));
            for (int i = 0; i < players; i++)
                CollectionAssert.AreEqual(x.seats[i].startingHubs, y.seats[i].startingHubs);
            Assert.IsTrue(MagnateConfig.For(MagnateDifficulty.Normal).CatchUpOrder);
        }

        [Test]
        public void RotationIsNotAvailableInOtherModes()
        {
            Assert.Throws<ArgumentException>(() => BalanceSimulation.Run(
                new BalanceRunOptions { mode = BalanceMode.Classic, magnateRotateOrder = true }, null));
        }

        [Test, Timeout(7200000)]
        public void RunOptInOrderConfirmationShard()
        {
            var args = Environment.GetCommandLineArgs();
            int marker = Array.IndexOf(args, "-cityHighwaysMagnateOrder");
            if (marker < 0) Assert.Ignore("Held-out order experiment is opt-in.");
            Assert.IsTrue(marker + 1 < args.Length && int.TryParse(args[marker + 1], out _));
            int difficulty = int.Parse(args[marker + 1]);
            Assert.IsTrue(difficulty >= 0 && difficulty <= 3);
            var reports = new List<BalanceRunReport>();
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "artifacts", "magnate-order"));
            Directory.CreateDirectory(directory);
            string output = Path.Combine(directory, $"shard-{difficulty}.json");
            foreach (int players in new[] { 3, 5 })
            foreach (bool rotate in new[] { false, true })
            {
                var report = BalanceSimulation.Run(Options(difficulty, players, rotate, Seed, Count), null);
                reports.Add(report);
                File.WriteAllText(output, JsonUtility.ToJson(new Shard
                    { difficulty = difficulty, reports = reports.ToArray() }, true));
                TestContext.WriteLine($"{difficulty}/{players}/rotate={rotate}: {report.completed}/{Count} complete.");
            }
            Assert.AreEqual(4, reports.Count);
            Assert.AreEqual(128, reports.Sum(r => r.completed));
        }
    }
}
