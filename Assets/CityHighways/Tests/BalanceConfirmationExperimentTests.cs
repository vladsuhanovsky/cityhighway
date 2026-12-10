using System;
using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    /// <summary>Opt-in only. Ordinary CI never runs the confirmation seed ranges.</summary>
    public sealed class BalanceConfirmationExperimentTests
    {
        [Serializable]
        public sealed class Plan
        {
            public int version, blocks, actionLimit, minimumMeanScoreEffect;
            public string id, purpose;
            public string[] maps, scenarios, variants;
            public int[] seats, firstSeeds;
        }

        static Plan ReadPlan()
        {
            var path = Path.Combine(Application.dataPath, "..", "Docs", "AI_BALANCE_CONFIRMATION_PLAN.json");
            var plan = JsonUtility.FromJson<Plan>(File.ReadAllText(path));
            Assert.AreEqual(1, plan.version);
            Assert.AreEqual("stage9-confirmation-v1", plan.id);
            Assert.AreEqual(5, plan.minimumMeanScoreEffect);
            CollectionAssert.AreEqual(new[] { "berlin", "paris" }, plan.maps);
            CollectionAssert.AreEqual(new[] { "Standard", "Elections" }, plan.scenarios);
            CollectionAssert.AreEqual(new[] { "Standard", "CompactNetworks", "OwnRoads" }, plan.variants);
            CollectionAssert.AreEqual(new[] { 2, 5 }, plan.seats);
            CollectionAssert.AreEqual(new[] { 2400, 3400, 4400 }, plan.firstSeeds);
            Assert.AreEqual(12, plan.blocks);
            Assert.AreEqual(BalanceSimulation.MaxActions, plan.actionLimit);
            return plan;
        }

        [Test]
        public void ConfirmationPlanIsFrozenBeforeExperiment()
        {
            var plan = ReadPlan();
            Assert.AreEqual(1008, plan.maps.Length * plan.scenarios.Length * plan.variants.Length * plan.blocks * plan.seats.Sum());
        }

        static Plan ReadExplorationPlan()
        {
            var path = Path.Combine(Application.dataPath, "..", "Docs", "AI_BALANCE_EXPLORATION_PLAN.json");
            var plan = JsonUtility.FromJson<Plan>(File.ReadAllText(path));
            Assert.AreEqual(1, plan.version);
            Assert.AreEqual("stage9-exploration-v1", plan.id);
            Assert.AreEqual("exploratory", plan.purpose);
            Assert.AreEqual(5, plan.minimumMeanScoreEffect);
            CollectionAssert.AreEqual(new[] { "amsterdam", "chongqing" }, plan.maps);
            CollectionAssert.AreEqual(new[] { "Standard" }, plan.scenarios);
            CollectionAssert.AreEqual(new[] { "Standard", "CompactNetworks", "OwnRoads", "ReserveBuilder",
                "Expansionist", "RiskAverse", "NoTrades", "NoUpgrades" }, plan.variants);
            CollectionAssert.AreEqual(new[] { 3, 4 }, plan.seats);
            CollectionAssert.AreEqual(new[] { 5400, 6400, 7400 }, plan.firstSeeds);
            Assert.AreEqual(8, plan.blocks);
            Assert.AreEqual(BalanceSimulation.MaxActions, plan.actionLimit);
            return plan;
        }

        [Test]
        public void ExplorationPlanIsSeparateAndFrozen()
        {
            var plan = ReadExplorationPlan();
            Assert.AreEqual(896, plan.maps.Length * plan.scenarios.Length * plan.variants.Length * plan.blocks * plan.seats.Sum());
            var previous = ReadPlan();
            Assert.IsFalse(plan.firstSeeds.Any(a => previous.firstSeeds.Any(b => a < b + previous.blocks && b < a + plan.blocks)));
        }

        [Test, Timeout(900000)]
        public void RunOneOptInExplorationRange()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-cityHighwaysExplorationSeed");
            if (index < 0) Assert.Ignore("Exploratory calibration is opt-in; use the dedicated workflow.");
            Assert.IsTrue(index + 1 < args.Length, "Missing exploration seed");
            Assert.IsTrue(int.TryParse(args[index + 1], out int seed), "Invalid exploration seed");
            var plan = ReadExplorationPlan();
            CollectionAssert.Contains(plan.firstSeeds, seed);
            RunRange(plan, seed, "balance-exploration", 896);
        }

        static Plan ReadDecisionsPlan()
        {
            var path = Path.Combine(Application.dataPath, "..", "Docs", "AI_BALANCE_DECISIONS_PLAN.json");
            var plan = JsonUtility.FromJson<Plan>(File.ReadAllText(path));
            Assert.AreEqual(1, plan.version);
            Assert.AreEqual("stage9-decisions-v1", plan.id);
            Assert.AreEqual("exploratory", plan.purpose);
            Assert.AreEqual(5, plan.minimumMeanScoreEffect);
            CollectionAssert.AreEqual(new[] { "moscow", "paris" }, plan.maps);
            CollectionAssert.AreEqual(new[] { "Standard" }, plan.scenarios);
            CollectionAssert.AreEqual(new[] { 2, 5 }, plan.seats);
            CollectionAssert.AreEqual(new[] { "Standard", "MinimumContracts", "BlindResources" }, plan.variants);
            CollectionAssert.AreEqual(new[] { 9400, 10400, 11400 }, plan.firstSeeds);
            Assert.AreEqual(12, plan.blocks);
            Assert.AreEqual(BalanceSimulation.MaxActions, plan.actionLimit);
            return plan;
        }

        [Test]
        public void DecisionPlanIsSeparateAndFrozen()
        {
            var plan = ReadDecisionsPlan();
            Assert.AreEqual(504, plan.maps.Length * plan.scenarios.Length * plan.variants.Length * plan.blocks * plan.seats.Sum());
            foreach (var previous in new[] { ReadPlan(), ReadExplorationPlan() })
                Assert.IsFalse(plan.firstSeeds.Any(a => previous.firstSeeds.Any(b => a < b + previous.blocks && b < a + plan.blocks)));
        }

        [Test, Timeout(900000)]
        public void RunOneOptInDecisionRange()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-cityHighwaysDecisionSeed");
            if (index < 0) Assert.Ignore("Decision calibration is opt-in; use the dedicated workflow.");
            Assert.IsTrue(index + 1 < args.Length, "Missing decision seed");
            Assert.IsTrue(int.TryParse(args[index + 1], out int seed), "Invalid decision seed");
            var plan = ReadDecisionsPlan();
            CollectionAssert.Contains(plan.firstSeeds, seed);
            RunRange(plan, seed, "balance-decisions", 504);
        }

        // Full seed range is intentionally much larger than an ordinary unit test.
        // CI measured 196 s for seed 4400; keep the Unity timeout explicit and bounded.
        [Test, Timeout(900000)]
        public void RunOneOptInConfirmationRange()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-cityHighwaysConfirmationSeed");
            if (index < 0) Assert.Ignore("Independent confirmation is opt-in; use the dedicated workflow.");
            Assert.IsTrue(index + 1 < args.Length, "Missing experiment seed");
            Assert.IsTrue(int.TryParse(args[index + 1], out int seed), "Invalid experiment seed");
            var plan = ReadPlan();
            CollectionAssert.Contains(plan.firstSeeds, seed);
            RunRange(plan, seed, "balance-confirmation", 1008);
        }

        static void RunRange(Plan plan, int seed, string folder, int expected)
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "artifacts", folder, "Matrix-" + seed));
            var export = new BalanceMatrixExport(path);
            int completed = 0;
            foreach (string mapId in plan.maps)
            {
                var map = CityHighwaysApp.LoadMap("CityHighways/Maps/" + mapId);
                foreach (string scenario in plan.scenarios)
                foreach (int players in plan.seats)
                foreach (string variant in plan.variants)
                {
                    var options = new BalanceRunOptions { mapId = mapId, players = players,
                        scenario = (ScenarioKind)Enum.Parse(typeof(ScenarioKind), scenario),
                        firstSeed = seed, matches = plan.blocks, actionLimit = plan.actionLimit };
                    var kind = (BalanceSmartVariant)Enum.Parse(typeof(BalanceSmartVariant), variant);
                    var report = BalanceSimulation.RunSmartComparison(options, map, kind);
                    export.Append(report, kind);
                    completed += report.completedMatches;
                    Debug.Log($"{plan.id} {seed}: {mapId}/{scenario}/{players}/{variant}: {report.completedMatches}/{players * plan.blocks}, cumulative {completed}/{expected}.");
                }
            }
            Assert.AreEqual(expected, completed, "Incomplete experiment range; preserve raw reports, do not infer balance.");
        }
    }
}
