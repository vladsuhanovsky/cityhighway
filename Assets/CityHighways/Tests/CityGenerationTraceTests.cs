using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class CityGenerationTraceTests
    {
        [TestCase(0)]
        [TestCase(42)]
        [TestCase(-17)]
        [TestCase(int.MaxValue)]
        public void StandardTracePreservesOriginalLayout(int seed)
        {
            var plain = CityGenerator.Generate(seed);
            var trace = new List<CityGenerationAttempt>();
            var traced = CityGenerator.Generate(seed, trace);
            AssertSameCity(plain, traced);
            Assert.That(trace.Count, Is.InRange(1, CityGenerator.StandardAttemptLimit));
            AssertTrace(trace, seed, "standard", traced);
        }

        [TestCase(42)]
        [TestCase(-17)]
        public void StandardDiagnosticPresetPreservesLayout(int seed)
        {
            AssertSameCity(CityGenerator.Generate(seed),
                CityGenerator.GenerateDiagnostic(seed,CityDiagnosticLayout.Standard));
        }

        [TestCase(CityDiagnosticLayout.Compact,20,25,1,2,1)]
        [TestCase(CityDiagnosticLayout.Regional,28,35,2,2,2)]
        public void ExperimentalPresetIsReproducibleAndBounded(CityDiagnosticLayout preset,
            int minimum,int maximum,int airports,int stations,int ports)
        {
            // Search a small fixed corpus; failure is allowed on individual
            // seeds but at least one usable city per preset must be demonstrated.
            int successful = 0;
            foreach (int seed in new[]{42,17,2026})
            {
                var report = CitySeedDiagnostics.RunPreset(seed,preset);
                string id = CityGenerator.DiagnosticProfileId(preset);
                Assert.AreEqual(id,report.generationProfile);
                Assert.That(report.attempts.Length,Is.InRange(1,CityGenerator.StandardAttemptLimit));
                Assert.IsTrue(report.attempts.All(a=>a.profile == id));
                for (int i = 0; i < report.attempts.Length; i++)
                    Assert.AreEqual(unchecked(seed+i*CityGenerator.AttemptSeedStride),report.attempts[i].seed);
                if (!report.generated)
                {
                    Assert.AreEqual(CityGenerator.StandardAttemptLimit,report.attempts.Length);
                    Assert.IsFalse(report.attempts.Any(a=>a.outcome == "accepted"));
                    continue;
                }
                Assert.IsTrue(report.Passed,string.Join("; ",report.issues));
                Assert.That(report.locations.Length,Is.InRange(minimum,maximum));
                Assert.AreEqual(airports,report.hubs.Count(h=>h.EndsWith(":Airport",StringComparison.Ordinal)));
                Assert.AreEqual(stations,report.hubs.Count(h=>h.EndsWith(":Station",StringComparison.Ordinal)));
                Assert.AreEqual(ports,report.hubs.Count(h=>h.EndsWith(":Port",StringComparison.Ordinal)));
                Assert.AreEqual("accepted",report.attempts.Last().outcome);
                var repeated = CitySeedDiagnostics.RunPreset(seed,preset);
                Assert.AreEqual(CitySeedDiagnostics.LayoutJson(report),CitySeedDiagnostics.LayoutJson(repeated));
                var restored = JsonUtility.FromJson<CitySeedReport>(JsonUtility.ToJson(report));
                Assert.AreEqual(id,restored.generationProfile);
                successful++;
            }
            Assert.Greater(successful,0,"Experimental preset must generate at least one valid city in the fixed corpus.");
        }

        [TestCase(CityDiagnosticLayout.Compact)]
        [TestCase(CityDiagnosticLayout.Regional)]
        public void ExperimentalSeedRangeProducesConsistentBatch(CityDiagnosticLayout preset)
        {
            // Fixed corpus; failed seeds are evidence too, not silently replaced.
            var batch = CitySeedBatchReport.Begin(100,8,false,preset);
            foreach (int seed in CitySeedBatch.Seeds(100,8))
            {
                var report = CitySeedDiagnostics.RunPreset(seed,preset);
                if (report.generated) Assert.IsTrue(report.Passed,string.Join("; ",report.issues));
                batch.Add(report,null);
            }
            CitySeedBatchArchive.Validate(batch);
            Assert.IsTrue(batch.Complete);
            Assert.Greater(batch.Generated,0);
            TestContext.WriteLine(batch.ProfileId + ": passed " + (batch.Completed-batch.Failed) +
                "/" + batch.Completed + ", shifted " + batch.Fallback + ", attempts " + batch.TotalAttempts);
        }

        [TestCase(0,2,1,24,20,80)]
        [TestCase(3,2,1,24,20,80)]
        [TestCase(1,0,1,24,20,80)]
        [TestCase(1,4,1,24,20,80)]
        [TestCase(1,2,0,24,20,80)]
        [TestCase(1,2,3,24,20,80)]
        [TestCase(1,2,1,15,12,80)]
        [TestCase(1,2,1,46,20,80)]
        [TestCase(1,2,1,24,11,80)]
        [TestCase(1,2,1,24,25,80)]
        [TestCase(1,2,1,24,20,59)]
        [TestCase(1,2,1,24,20,101)]
        public void InvalidCustomSettingsAreRejectedBeforeGeneration(int airports,int stations,int ports,
            int target,int minimum,int spread)
        {
            var settings = new CityDiagnosticSettings { airports = airports, stations = stations,
                ports = ports, targetLocations = target, minimumLocations = minimum, spreadPercent = spread };
            Assert.IsFalse(settings.TryValidate(out var error));
            Assert.IsNotEmpty(error);
            var trace = new List<CityGenerationAttempt>();
            Assert.Throws<ArgumentException>(()=>CityGenerator.GenerateCustomDiagnostic(42,settings,trace));
            Assert.IsEmpty(trace);
            var report = CitySeedDiagnostics.RunCustom(42,settings);
            Assert.IsFalse(report.generated);
            Assert.IsFalse(report.Passed);
            Assert.IsEmpty(report.attempts);
            Assert.AreEqual(CityDiagnosticSettings.ProfileId,report.generationProfile);
            Assert.IsNotEmpty(report.issues);
        }

        [TestCase(1,1,1,16,12,60)]
        [TestCase(2,3,2,45,45,100)]
        public void ValidCustomParameterBoundsAreAccepted(int airports,int stations,int ports,
            int target,int minimum,int spread)
        {
            var settings = new CityDiagnosticSettings { airports = airports, stations = stations,
                ports = ports, targetLocations = target, minimumLocations = minimum, spreadPercent = spread };
            Assert.IsTrue(settings.TryValidate(out _));
        }

        [Test]
        public void CustomGenerationRetainsExactParametersAndDeterminism()
        {
            var settings = new CityDiagnosticSettings();
            int generated = 0;
            foreach (int seed in new[]{42,17,2026})
            {
                var report = CitySeedDiagnostics.RunCustom(seed,settings);
                Assert.AreEqual(CityDiagnosticSettings.ProfileId,report.generationProfile);
                Assert.That(report.attempts.Length,Is.InRange(1,CityGenerator.StandardAttemptLimit));
                Assert.IsTrue(report.attempts.All(a=>a.profile == CityDiagnosticSettings.ProfileId));
                if (!report.generated)
                {
                    Assert.AreEqual(CityGenerator.StandardAttemptLimit,report.attempts.Length);
                    continue;
                }
                Assert.IsTrue(report.Passed,string.Join("; ",report.issues));
                Assert.That(report.locations.Length,Is.InRange(settings.minimumLocations,settings.targetLocations));
                Assert.AreEqual(settings.airports,report.hubs.Count(h=>h.EndsWith(":Airport",StringComparison.Ordinal)));
                Assert.AreEqual(settings.stations,report.hubs.Count(h=>h.EndsWith(":Station",StringComparison.Ordinal)));
                Assert.AreEqual(settings.ports,report.hubs.Count(h=>h.EndsWith(":Port",StringComparison.Ordinal)));
                var restored = JsonUtility.FromJson<CitySeedReport>(JsonUtility.ToJson(report));
                Assert.AreEqual(settings.targetLocations,restored.customSettings.targetLocations);
                Assert.AreEqual(settings.minimumLocations,restored.customSettings.minimumLocations);
                Assert.AreEqual(settings.spreadPercent,restored.customSettings.spreadPercent);
                Assert.AreEqual(settings.airports,restored.customSettings.airports);
                Assert.AreEqual(settings.stations,restored.customSettings.stations);
                Assert.AreEqual(settings.ports,restored.customSettings.ports);
                var repeated = CitySeedDiagnostics.RunCustom(seed,restored.customSettings);
                Assert.AreEqual(CitySeedDiagnostics.LayoutJson(report),CitySeedDiagnostics.LayoutJson(repeated));
                settings.targetLocations++;
                Assert.AreEqual(24,report.customSettings.targetLocations);
                settings.targetLocations--;
                generated++;
            }
            Assert.Greater(generated,0,"Default custom configuration must generate at least one valid city.");
        }

        [Test]
        public void CustomBatchGeneratesAndReproducesArchivedConfiguration()
        {
            var settings = new CityDiagnosticSettings();
            var batch = CitySeedBatchReport.BeginCustom(100,4,false,settings);
            settings.spreadPercent = 100;
            settings.targetLocations = 30;
            int generated = 0;
            foreach (int seed in CitySeedBatch.Seeds(100,4))
            {
                var report = batch.RunSeed(seed);
                batch.Add(report,null);
                Assert.AreEqual(80,report.customSettings.spreadPercent);
                Assert.AreEqual(24,report.customSettings.targetLocations);
                if (!report.generated) continue;
                Assert.IsTrue(report.Passed,string.Join("; ",report.issues));
                generated++;
            }
            Assert.IsTrue(batch.Complete);
            Assert.Greater(generated,0);
            CitySeedBatchArchive.Validate(batch);
            var restored = JsonUtility.FromJson<CitySeedBatchReport>(JsonUtility.ToJson(batch));
            CitySeedBatchArchive.Validate(restored);
            foreach (var row in batch.rows)
            {
                var replay = restored.RunSeed(row.requestedSeed);
                Assert.AreEqual(row.generated,replay.generated);
                Assert.AreEqual(row.actualSeed,replay.actualSeed);
                Assert.AreEqual(row.attemptCount,replay.attempts.Length);
                Assert.AreEqual(row.passed,replay.Passed);
            }
            Assert.Throws<ArgumentOutOfRangeException>(()=>restored.RunSeed(99));
            Assert.Throws<ArgumentOutOfRangeException>(()=>restored.RunSeed(104));
        }

        [TestCase(0, 75)]
        [TestCase(1, 100)]
        [TestCase(2, 125)]
        public void CustomRiverBatchReproducesValidatedGeometry(int tributaries, int meander)
        {
            var settings = new CityDiagnosticSettings { version = CityDiagnosticSettings.RiverVersion,
                tributaries = tributaries, meanderPercent = meander };
            var batch = CitySeedBatchReport.BeginCustom(42,1,false,settings);
            settings.meanderPercent = 1;
            var report = batch.RunSeed(42);
            Assert.IsTrue(report.Passed,string.Join("; ",report.issues));
            Assert.AreEqual("custom-v2",report.generationProfile);
            Assert.AreEqual(tributaries + 1,report.rivers.Length);
            Assert.That(report.attempts.Length,Is.InRange(1,CityGenerator.StandardAttemptLimit));
            Assert.IsTrue(report.attempts.All(a => a.profile == "custom-v2"));
            Assert.AreEqual(1,report.hubs.Count(h => h.EndsWith(":Airport",StringComparison.Ordinal)));
            Assert.AreEqual(2,report.hubs.Count(h => h.EndsWith(":Station",StringComparison.Ordinal)));
            Assert.AreEqual(1,report.hubs.Count(h => h.EndsWith(":Port",StringComparison.Ordinal)));
            foreach (var river in report.rivers.Skip(1))
            {
                var confluence = river.points.Last();
                Assert.IsTrue(report.rivers[0].points.Any(p => p.x == confluence.x && p.y == confluence.y));
                Assert.That(river.points[0].y,Is.EqualTo(0f).Or.EqualTo(1f));
            }
            batch.Add(report,null);
            var restored = JsonUtility.FromJson<CitySeedBatchReport>(JsonUtility.ToJson(batch));
            CitySeedBatchArchive.Validate(restored);
            Assert.AreEqual(4,restored.schema);
            Assert.AreEqual(tributaries,restored.customSettings.tributaries);
            Assert.AreEqual(meander,restored.customSettings.meanderPercent);
            Assert.AreEqual(CitySeedDiagnostics.LayoutJson(report),CitySeedDiagnostics.LayoutJson(restored.RunSeed(42)));
        }

        [TestCase(1,0,100)]
        [TestCase(0,1,100)]
        [TestCase(2,-1,100)]
        [TestCase(2,3,100)]
        [TestCase(2,0,74)]
        [TestCase(2,0,126)]
        public void InvalidRiverOptionsDoNotConsumeAttempts(int version, int tributaries, int meander)
        {
            var settings = new CityDiagnosticSettings { version = version, tributaries = tributaries, meanderPercent = meander };
            var result = CitySeedDiagnostics.RunCustom(42,settings);
            Assert.IsFalse(result.generated);
            Assert.IsEmpty(result.attempts);
            Assert.Throws<ArgumentException>(() => CitySeedBatchReport.BeginCustom(42,1,false,settings));
        }

        [Test]
        public void RiverMeanderChangesMainRiverForTheSameCandidate()
        {
            var settings = new CityDiagnosticSettings { version = CityDiagnosticSettings.RiverVersion,
                meanderPercent = CityDiagnosticSettings.MinMeanderPercent };
            var mild = CitySeedDiagnostics.RunCustom(42,settings);
            settings.meanderPercent = CityDiagnosticSettings.MaxMeanderPercent;
            var strong = CitySeedDiagnostics.RunCustom(42,settings);
            Assert.IsTrue(mild.Passed && strong.Passed);
            Assert.AreEqual(mild.actualSeed,strong.actualSeed);
            var mildPoints = mild.rivers.Single().points;
            var strongPoints = strong.rivers.Single().points;
            Assert.Greater(strongPoints.Max(p => p.y) - strongPoints.Min(p => p.y),
                mildPoints.Max(p => p.y) - mildPoints.Min(p => p.y));
        }

        [TestCase(0, 75, TestName = "Реки_без_притоков_на_16_seed")]
        [TestCase(1, 100, TestName = "Реки_с_одним_притоком_на_16_seed")]
        [TestCase(2, 125, TestName = "Реки_с_двумя_притоками_на_16_seed")]
        public void CustomRiverCorpusPreservesValidRoadsAndRequiredHubs(int tributaries, int meander)
        {
            var settings = new CityDiagnosticSettings { version = CityDiagnosticSettings.RiverVersion,
                tributaries = tributaries, meanderPercent = meander };
            const int first = 100, count = 16;
            var batch = CitySeedBatchReport.BeginCustom(first,count,false,settings);
            foreach (int seed in CitySeedBatch.Seeds(first,count))
            {
                var report = batch.RunSeed(seed);
                Assert.IsTrue(report.Passed,$"Seed {seed}: {string.Join(", ",report.issues)}");
                Assert.AreEqual(tributaries + 1,report.rivers.Length,$"Seed {seed}");
                Assert.AreEqual(settings.airports,report.hubs.Count(h => h.EndsWith(":Airport",StringComparison.Ordinal)));
                Assert.AreEqual(settings.stations,report.hubs.Count(h => h.EndsWith(":Station",StringComparison.Ordinal)));
                Assert.AreEqual(settings.ports,report.hubs.Count(h => h.EndsWith(":Port",StringComparison.Ordinal)));
                batch.Add(report,null);
            }
            CitySeedBatchArchive.Validate(batch);
            Assert.AreEqual(count,batch.Generated);
            TestContext.WriteLine($"Проверено карт: {batch.Generated}/{count}. " +
                $"С первой попытки: {batch.FirstAttemptAccepted}. Максимум попыток: {batch.rows.Max(r => r.attemptCount)}.");
        }

        [Test]
        public void CustomRiverRetriesCandidateWithIntersectingRoads()
        {
            const int seed = 431;
            var settings = new CityDiagnosticSettings { version = CityDiagnosticSettings.RiverVersion,
                meanderPercent = CityDiagnosticSettings.MinMeanderPercent };
            var report = CitySeedDiagnostics.RunCustom(seed,settings);
            Assert.IsTrue(report.Passed,string.Join(", ",report.issues));
            Assert.That(report.attempts.Length,Is.InRange(2,CityGenerator.StandardAttemptLimit));
            Assert.AreEqual(seed,report.attempts[0].seed);
            Assert.AreEqual("road-geometry",report.attempts[0].outcome);
            Assert.IsTrue(report.attempts[0].issues.Any(issue => issue.StartsWith("road-crossing:",StringComparison.Ordinal)));
            Assert.AreEqual(unchecked(seed + (report.attempts.Length - 1) * CityGenerator.AttemptSeedStride),report.actualSeed);
        }

        [Test]
        public void LegacyCustomArchiveWithoutRiverFieldsRemainsVersionOne()
        {
            var legacy = CitySeedBatchReport.BeginCustom(42,1,false,new CityDiagnosticSettings());
            string json = JsonUtility.ToJson(legacy).Replace(",\"version\":0,\"tributaries\":0,\"meanderPercent\":0","");
            StringAssert.DoesNotContain("\"version\"",json);
            var restored = JsonUtility.FromJson<CitySeedBatchReport>(json);
            CitySeedBatchArchive.Validate(restored);
            Assert.AreEqual("custom-v1",restored.ProfileId);
            Assert.AreEqual(CitySeedDiagnostics.LayoutJson(legacy.RunSeed(42)),
                CitySeedDiagnostics.LayoutJson(restored.RunSeed(42)));
            restored.schema = 4;
            Assert.Throws<System.IO.InvalidDataException>(() => CitySeedBatchArchive.Validate(restored));
        }

        [Test]
        public void RiverArchiveRejectsMixedParametersAndWrongProfile()
        {
            var settings = new CityDiagnosticSettings { version = 2, tributaries = 2, meanderPercent = 100 };
            var batch = CitySeedBatchReport.BeginCustom(42,1,false,settings);
            settings.tributaries = 1;
            Assert.IsFalse(batch.SameLayout(CitySeedBatchReport.BeginCustom(42,1,false,settings)));
            var report = batch.RunSeed(42);
            report.customSettings.meanderPercent++;
            Assert.Throws<InvalidOperationException>(() => batch.Add(report,null));
            batch.generationProfile = "custom-v1";
            Assert.Throws<System.IO.InvalidDataException>(() => CitySeedBatchArchive.Validate(batch));
        }

        [Test]
        public void UnknownDiagnosticPresetIsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(()=>
                CityGenerator.GenerateDiagnostic(42,(CityDiagnosticLayout)999));
        }

        [Test]
        public void TutorialTracePreservesFixedTutorialCity()
        {
            var plain = CityGenerator.GenerateTutorial();
            var trace = new List<CityGenerationAttempt>();
            var traced = CityGenerator.GenerateTutorial(trace);
            AssertSameCity(plain, traced);
            Assert.AreEqual("Учебный город", traced.Map.Name);
            Assert.That(trace.Count, Is.InRange(1, CityGenerator.TutorialAttemptLimit));
            AssertTrace(trace, CityGenerator.TutorialSeed, "tutorial", traced);
        }

        [Test]
        public void ReusedTraceIsResetAndDeterministic()
        {
            var trace = new List<CityGenerationAttempt>();
            CityGenerator.Generate(42, trace);
            var before = trace.Select(a => (a.seed, a.index, a.profile, a.outcome, a.locations, a.roads, a.components,
                string.Join("|", a.issues))).ToArray();
            CityGenerator.Generate(-17, trace);
            CityGenerator.Generate(42, trace);
            CollectionAssert.AreEqual(before, trace.Select(a => (a.seed, a.index, a.profile, a.outcome,
                a.locations, a.roads, a.components, string.Join("|", a.issues))));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DiagnosticJsonRetainsAttemptTrace(bool tutorial)
        {
            var report = tutorial ? CitySeedDiagnostics.RunTutorial() : CitySeedDiagnostics.Run(42);
            Assert.IsTrue(report.generated, string.Join("; ", report.issues));
            Assert.IsNotEmpty(report.attempts);
            Assert.AreEqual("accepted", report.attempts.Last().outcome);
            var restored = JsonUtility.FromJson<CitySeedReport>(JsonUtility.ToJson(report));
            Assert.AreEqual(tutorial ? "tutorial" : "standard", restored.generationProfile);
            Assert.AreEqual(report.requestedSeed, restored.requestedSeed);
            CollectionAssert.AreEqual(report.attempts.Select(a => (a.seed, a.outcome)),
                restored.attempts.Select(a => (a.seed, a.outcome)));
            Assert.AreEqual(report.actualSeed, restored.attempts.Last().seed);
        }

        static void AssertTrace(List<CityGenerationAttempt> trace, int seed, string profile, GeneratedCity city)
        {
            for (int i = 0; i < trace.Count; i++)
            {
                var a = trace[i];
                Assert.AreEqual(i + 1, a.index);
                Assert.AreEqual(unchecked(seed + i * CityGenerator.AttemptSeedStride), a.seed);
                Assert.AreEqual(profile, a.profile);
                Assert.IsNotEmpty(a.outcome);
                Assert.AreNotEqual("started", a.outcome);
                Assert.IsNotNull(a.issues);
                if (i != trace.Count - 1)
                {
                    Assert.AreNotEqual("accepted", a.outcome);
                    Assert.GreaterOrEqual(a.locations, 0);
                    if (a.outcome == "disconnected-graph") Assert.Greater(a.components, 1);
                    if (a.outcome == "water-validation" || a.outcome == "map-validation") Assert.IsNotEmpty(a.issues);
                }
            }
            var last = trace.Last();
            Assert.AreEqual("accepted", last.outcome);
            Assert.AreEqual(city.Seed, last.seed);
            Assert.AreEqual(city.Map.Locations.Count, last.locations);
            Assert.AreEqual(city.Map.Roads.Count, last.roads);
            Assert.AreEqual(1, last.components);
        }

        static void AssertSameCity(GeneratedCity a, GeneratedCity b)
        {
            Assert.AreEqual(a.Seed, b.Seed);
            Assert.AreEqual(a.Map.Name, b.Map.Name);
            CollectionAssert.AreEqual(a.Map.Locations.Select(p => (p.Id, p.Name, p.DistrictId, p.X, p.Y)),
                b.Map.Locations.Select(p => (p.Id, p.Name, p.DistrictId, p.X, p.Y)));
            CollectionAssert.AreEqual(a.Map.Roads.Select(r => (r.Id, r.A, r.B, r.Length, r.Resource)),
                b.Map.Roads.Select(r => (r.Id, r.A, r.B, r.Length, r.Resource)));
            CollectionAssert.AreEqual(a.Map.Rivers.SelectMany(r => r.Select(p => (p.X, p.Y))),
                b.Map.Rivers.SelectMany(r => r.Select(p => (p.X, p.Y))));
            CollectionAssert.AreEqual(a.Hubs.Select(h => (h.LocationId, h.Kind)), b.Hubs.Select(h => (h.LocationId, h.Kind)));
            CollectionAssert.AreEquivalent(a.PublicRoads, b.PublicRoads);
        }
    }
}
