using System;
using System.IO;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class BalanceExportContractTests
    {
        [Test]
        public void RealUnityExportsMatchMatrixContract()
        {
            // Fixed smoke seeds are deliberately disjoint from all confirmation ranges.
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "artifacts", "balance-contract"));
            string run = Path.Combine(root, Guid.NewGuid().ToString("N"));
            var map = CityHighwaysApp.LoadMap("CityHighways/Maps/berlin");
            var complete = new BalanceMatrixExport(Path.Combine(run, "complete"));
            foreach (int players in new[] { 2, 5 })
            foreach (BalanceSmartVariant variant in Enum.GetValues(typeof(BalanceSmartVariant)))
            {
                var options = new BalanceRunOptions { mapId = "berlin", scenario = ScenarioKind.Standard,
                    players = players, firstSeed = 8100, matches = 2 };
                var report = BalanceSimulation.RunSmartComparison(options, map, variant);
                Assert.AreEqual(2, report.completedBlocks);
                Assert.AreEqual(2 * players, report.completedMatches);
                Assert.IsTrue(report.hasScoreInterval);
                complete.Append(report, variant);
            }
            var limited = new BalanceMatrixExport(Path.Combine(run, "limited"));
            var shortOptions = new BalanceRunOptions { mapId = "berlin", players = 2,
                firstSeed = 8200, matches = 2, actionLimit = 1 };
            var shortReport = BalanceSimulation.RunSmartComparison(shortOptions, map, BalanceSmartVariant.Standard);
            Assert.AreEqual(0, shortReport.completedBlocks);
            Assert.AreEqual(0, shortReport.completedMatches);
            Assert.IsFalse(shortReport.hasScoreInterval);
            limited.Append(shortReport, BalanceSmartVariant.Standard);
            var cancelled = new BalanceMatrixExport(Path.Combine(run, "cancelled"));
            var cancelOptions = new BalanceRunOptions { mapId = "berlin", players = 2,
                firstSeed = 8300, matches = 2 };
            var cancelReport = BalanceSimulation.RunSmartComparison(cancelOptions, map, BalanceSmartVariant.Standard, (index, total) => index == 1);
            Assert.IsTrue(cancelReport.cancelled);
            Assert.AreEqual(1, cancelReport.completedBlocks);
            cancelled.Append(cancelReport, BalanceSmartVariant.Standard);
            Assert.Throws<IOException>(() => new BalanceMatrixExport(complete.DirectoryPath));
            Assert.Throws<IOException>(() => limited.Append(shortReport, BalanceSmartVariant.Standard));
            Debug.Log("Balance export contract: " + run);
        }
    }
}
