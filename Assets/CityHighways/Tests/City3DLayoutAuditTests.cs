using System;
using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class City3DLayoutAuditTests
    {
        [Test]
        public void SegmentCrossingsAndCollinearOverlapHaveZeroDistance()
        {
            Assert.AreEqual(0f, City3DLayoutAudit.SegmentDistance(Vector2.zero, Vector2.right,
                new Vector2(.5f, -1f), new Vector2(.5f, 1f)), 1e-6f);
            Assert.AreEqual(0f, City3DLayoutAudit.SegmentDistance(Vector2.zero, Vector2.right,
                new Vector2(.5f, 0f), new Vector2(2f, 0f)), 1e-6f);
        }

        [Test]
        public void ParallelAndDegenerateSegmentsHaveCorrectDistance()
        {
            Assert.AreEqual(2f, City3DLayoutAudit.SegmentDistance(Vector2.zero, Vector2.right,
                new Vector2(0f, 2f), new Vector2(1f, 2f)), 1e-6f);
            Assert.AreEqual(1f, City3DLayoutAudit.SegmentDistance(Vector2.up, Vector2.up,
                Vector2.zero, Vector2.right), 1e-6f);
        }

        [Test]
        public void FootprintDetectsCrossingAndInteriorSegments()
        {
            var corners = new[] { new Vector2(-1f,-1f), new Vector2(1f,-1f),
                new Vector2(1f,1f), new Vector2(-1f,1f) };
            Assert.AreEqual(0f, City3DLayoutAudit.PolygonSegmentDistance(corners, new Vector2(-2f,0f), new Vector2(2f,0f)), 1e-6f);
            Assert.AreEqual(0f, City3DLayoutAudit.PolygonSegmentDistance(corners, Vector2.zero, Vector2.right), 1e-6f);
            Assert.AreEqual(.2f, City3DLayoutAudit.PolygonSegmentDistance(corners, new Vector2(-2f,1.2f), new Vector2(2f,1.2f)), 1e-6f);
        }

        [TestCase(8f, true)]
        [TestCase(90f, false)]
        [TestCase(180f, false)]
        public void CrosswalkEnvelopesDetectAcuteRisk(float angle, bool expected)
        {
            var other = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            Assert.AreEqual(expected, City3DLayoutAudit.CrosswalkEnvelopesOverlap(Vector2.right, other,
                City3DScene.RoadWidth / 2f, City3DScene.CrosswalkNear, City3DScene.CrosswalkFar));
        }

        [TestCase(1)]
        [TestCase(7)]
        [TestCase(42)]
        [TestCase(2026)]
        public void GeneratedSeedProducesReproducible3DFootprintDiagnostics(int seed)
        {
            var report = CitySeedDiagnostics.Run(seed, true);
            Assert.IsTrue(report.Passed, string.Join("; ", report.issues));
            Assert.AreEqual(2, report.schema);
            Assert.IsNotNull(report.layout3D);
            Assert.AreEqual(report.hubs.Length, report.layout3D.hubFootprints.Length);
            Assert.IsFalse(report.layout3D.warnings.Any(w => w.code == "crosswalk-envelope-overlap"));
            Assert.Greater(report.layout3D.crosswalksDrawn, 0);
            Assert.Greater(report.layout3D.legacyOverlapPairs, 0);
            Assert.Greater(report.layout3D.crosswalksSuppressed, 0);
            Assert.AreEqual(report.layout3D.crosswalkCandidates, report.layout3D.crosswalksDrawn + report.layout3D.crosswalksSuppressed);
            Assert.IsNotEmpty(report.layout3D.preparedRivers);
            foreach (var hub in report.layout3D.hubFootprints)
                Assert.AreEqual(4, hub.corners.Length);
            var next = CitySeedDiagnostics.Run(seed, true);
            Assert.AreEqual(JsonUtility.ToJson(report.layout3D), JsonUtility.ToJson(next.layout3D));
            // Warnings are baseline evidence, not an established generator rejection rule.
            // Preserve every sampled report (including clean ones) as CI evidence.
            CitySeedDiagnostics.Write(report, Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "artifacts", "city-3d-layout")));
        }

        [Test]
        public void DefaultTopologyAuditDoesNotRun3DPlanning()
        {
            var report = CitySeedDiagnostics.Run(42);
            Assert.IsTrue(report.Passed);
            Assert.AreEqual(1, report.schema);
            Assert.IsNull(report.layout3D);
        }

        [TestCase(0, 75, TestName = "Геометрия_3D_основной_реки")]
        [TestCase(1, 100, TestName = "Геометрия_3D_реки_с_одним_притоком")]
        [TestCase(2, 125, TestName = "Геометрия_3D_реки_с_двумя_притоками")]
        public void CustomRiverBatchAuditsPreparedWaterAndTransport(int tributaries, int meander)
        {
            const int first = 100, count = 16;
            var settings = new CityDiagnosticSettings { version = CityDiagnosticSettings.RiverVersion,
                tributaries = tributaries, meanderPercent = meander };
            var batch = CitySeedBatchReport.BeginCustom(first,count,true,settings);
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath,"..","artifacts",
                "city-3d-layout","custom-v2"));
            string firstAudit = null;
            foreach (int seed in CitySeedBatch.Seeds(first,count))
            {
                var report = batch.RunSeed(seed);
                Assert.IsTrue(report.Passed,$"Seed {seed}: {string.Join(", ",report.issues)}");
                var audit = report.layout3D;
                Assert.IsNotNull(audit,$"Seed {seed}");
                Assert.AreEqual(tributaries + 1,audit.preparedRivers.Length,$"Seed {seed}");
                CollectionAssert.AreEquivalent(report.hubs.Select(h => h.Split(':')[0]),
                    audit.hubFootprints.Select(h => h.id),$"Seed {seed}");
                Assert.IsTrue(audit.hubFootprints.All(h => h.corners.Length == 4),$"Seed {seed}");
                Assert.IsFalse(audit.warnings.Any(w => w.code == "bridge-without-water" ||
                    w.code == "hub-marker-bank-overlap"),$"Seed {seed}");

                var main = audit.preparedRivers[0].points.Select(p => HubPlacement.World(p.x,p.y)).ToArray();
                foreach (var river in audit.preparedRivers.Skip(1))
                {
                    var end = river.points.Last();
                    var confluence = HubPlacement.World(end.x,end.y);
                    float gap = Enumerable.Range(1,main.Length - 1).Min(i =>
                        City3DLayoutAudit.PointSegmentDistance(confluence,main[i - 1],main[i]));
                    Assert.That(gap,Is.InRange(0.001f,audit.waterHalfWidth),$"Устье притока, seed {seed}");
                }

                if (seed == first) firstAudit = JsonUtility.ToJson(audit);
                batch.Add(report,CitySeedDiagnostics.Write(report,directory));
            }

            var archived = CitySeedBatchArchive.Read(batch.Write(directory));
            Assert.AreEqual(count,archived.Generated);
            Assert.AreEqual(firstAudit,JsonUtility.ToJson(archived.RunSeed(first).layout3D));
            TestContext.WriteLine($"Профиль {tributaries}/{meander}%, карт {archived.Generated}, " +
                $"карт с предупреждениями {archived.Warned}. " +
                string.Join(", ",archived.rows.SelectMany(row => row.warningCodes).GroupBy(code => code)
                    .OrderBy(group => group.Key,StringComparer.Ordinal).Select(group => group.Key + ": " + group.Count())));
        }

        [TestCase(109, TestName = "Порт_на_сухой_площадке_seed_109")]
        [TestCase(114, TestName = "Порт_на_сухой_площадке_seed_114")]
        public void CustomRiverPortFootprintsStayBeyondTheEmbankment(int seed)
        {
            var settings = new CityDiagnosticSettings { version = CityDiagnosticSettings.RiverVersion,
                tributaries = 2, meanderPercent = CityDiagnosticSettings.MaxMeanderPercent };
            var report = CitySeedDiagnostics.RunCustom(seed,settings,true);
            Assert.IsTrue(report.Passed,string.Join(", ",report.issues));
            Assert.AreEqual(seed,report.actualSeed);
            string port = report.hubs.Single(h => h.EndsWith(":Port",StringComparison.Ordinal)).Split(':')[0];
            var audit = report.layout3D;
            var footprint = audit.hubFootprints.Single(h => h.id == port).corners
                .Select(p => HubPlacement.World(p.x,p.y)).ToArray();
            float gap = audit.preparedRivers.Min(river =>
            {
                var points = river.points.Select(p => HubPlacement.World(p.x,p.y)).ToArray();
                return Enumerable.Range(1,points.Length - 1).Min(i =>
                    City3DLayoutAudit.PolygonSegmentDistance(footprint,points[i - 1],points[i]));
            });
            Assert.GreaterOrEqual(gap,audit.bankHalfWidth,$"Seed {seed}, порт {port}");
        }

        [Test(Description = "Устье на seed 62 не продолжает русло к дороге после слияния.")]
        public void CustomRiverJoinDoesNotExtendTowardNearbyRoad()
        {
            const int seed = 62;
            var settings = new CityDiagnosticSettings { version = CityDiagnosticSettings.RiverVersion,
                tributaries = 2, meanderPercent = CityDiagnosticSettings.MaxMeanderPercent };
            var report = CitySeedDiagnostics.RunCustom(seed,settings,true);
            Assert.IsTrue(report.Passed,string.Join(", ",report.issues));
            Assert.AreEqual(seed,report.actualSeed);
            var road = report.roads.Single(r => r.id == "r039");
            var from = report.locations.Single(p => p.id == road.from);
            var to = report.locations.Single(p => p.id == road.to);
            var a = HubPlacement.World(from.x,from.y);
            var b = HubPlacement.World(to.x,to.y);
            var audit = report.layout3D;
            float gap = audit.preparedRivers.Min(river =>
            {
                var points = river.points.Select(p => HubPlacement.World(p.x,p.y)).ToArray();
                return Enumerable.Range(1,points.Length - 1).Min(i => City3DLayoutAudit.SegmentDistance(a,b,points[i - 1],points[i]));
            });
            Assert.GreaterOrEqual(gap,audit.waterHalfWidth + audit.roadHalfWidth);
        }
    }
}
