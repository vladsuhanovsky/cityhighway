using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CityHighways.Core;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class MagnateExpandedBalanceTests
    {
        const string Plan = "stage10-magnate-expanded-v1";
        const int FirstSeed = 16000, Seeds = 64;
        [Serializable]
        public sealed class Shard
        {
            public int version = 1, difficulty;
            public string planId = Plan;
            public BalanceRunReport[] reports;
        }

        static BalanceRunOptions Options(MagnateDifficulty difficulty, int players, bool preview,
            int firstSeed, int matches) => new BalanceRunOptions
        {
            mode = BalanceMode.Magnate, policy = BalancePolicy.Logistics,
            magnateDifficulty = difficulty, players = players, firstSeed = firstSeed, matches = matches,
            magnateTrafficPolicy = preview ? MagnateTrafficPolicy.PriorityAdmission : MagnateTrafficPolicy.LegacyGridlock,
            magnateProductionChains = preview, magnateProductionBacklog = preview,
            magnateSpecializedProduction = preview, magnateDynamicCityDemand = preview
        };

        [TestCase(MagnateDifficulty.Easy, 2)]
        [TestCase(MagnateDifficulty.Normal, 3)]
        [TestCase(MagnateDifficulty.Hard, 4)]
        [TestCase(MagnateDifficulty.Expert, 5)]
        public void ExpandedDiagnosticsCoverOpeningAndInfrastructure(MagnateDifficulty difficulty, int players)
        {
            var a = BalanceSimulation.Run(Options(difficulty, players, false, 15999, 1), null);
            var b = BalanceSimulation.Run(Options(difficulty, players, true, 15999, 1), null);
            Assert.AreEqual(1, a.completed);
            Assert.AreEqual(1, b.completed);
            var x = a.matches.Single(); var y = b.matches.Single();
            Assert.AreEqual(x.mapSeed, y.mapSeed);
            Assert.AreEqual(x.mapName, y.mapName);
            Assert.AreEqual(x.hubCount, y.hubCount);
            foreach (var m in new[] { x, y })
            {
                CollectionAssert.AreEquivalent(Enumerable.Range(0, players), m.seats.Select(s => s.openingOrder));
                Assert.AreEqual(m.initialTruckCount, m.seats.Sum(s => s.startingHubs.Length));
                Assert.LessOrEqual(m.seats.Sum(s => s.hubsOwned), m.hubCount);
                Assert.LessOrEqual(m.hubGrowthLevels, 4 * m.hubCount);
                Assert.IsTrue(m.seats.All(s => s.highwaysOwned <= s.roadsOwned && s.reputation >= 0 && s.reputation <= 120));
                Assert.AreEqual(m.jamStops + m.oversizedStops, m.seats.Sum(s => s.jams));
            }
            for (int i = 0; i < players; i++)
                CollectionAssert.AreEqual(x.seats[i].startingHubs, y.seats[i].startingHubs);
        }

        [Test, Timeout(10800000)]
        public void RunOptInExpandedBalanceShard()
        {
            string[] args = Environment.GetCommandLineArgs();
            int marker = Array.IndexOf(args, "-cityHighwaysMagnateExpanded");
            if (marker < 0) Assert.Ignore("Expanded Magnate balance runs only in its dedicated workflow.");
            Assert.IsTrue(marker + 1 < args.Length && int.TryParse(args[marker + 1], out _));
            int difficulty = int.Parse(args[marker + 1]);
            Assert.IsTrue(difficulty >= 0 && difficulty <= 3);
            var reports = new List<BalanceRunReport>();
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "artifacts", "magnate-expanded"));
            Directory.CreateDirectory(directory);
            string output = Path.Combine(directory, $"shard-{difficulty}.json");
            foreach (int players in new[] { 2, 3, 4, 5 })
            foreach (bool preview in new[] { false, true })
            {
                var report = BalanceSimulation.Run(Options((MagnateDifficulty)difficulty, players, preview, FirstSeed, Seeds), null);
                reports.Add(report);
                // Preserve completed cells even if a later simulation fails or times out.
                File.WriteAllText(output, JsonUtility.ToJson(new Shard
                    { difficulty = difficulty, reports = reports.ToArray() }, true));
                TestContext.WriteLine($"{difficulty}/{players}/preview={preview}: {report.completed}/{Seeds} complete.");
            }
            Assert.AreEqual(8, reports.Count);
            Assert.AreEqual(512, reports.Sum(r => r.completed));
        }
    }
}
