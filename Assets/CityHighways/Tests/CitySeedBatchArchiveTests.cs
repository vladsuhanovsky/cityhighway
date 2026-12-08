using System;
using System.IO;
using System.Linq;
using CityHighways.Presentation;
using CityHighways.Core;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class CitySeedBatchArchiveTests
    {
        string directory;
        [SetUp] public void Setup()
        {
            directory = Path.Combine(Path.GetTempPath(), "city-archive-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }
        [TearDown] public void Cleanup() => Directory.Delete(directory, true);

        static CitySeedReport Row(int seed, bool passed = true, int actual = 0, int warnings = 0)
        {
            return new CitySeedReport { requestedSeed = seed, actualSeed = actual == 0 ? seed : actual,
                generated = passed, issues = passed ? Array.Empty<string>() : new[] { "generation failed" },
                layout3D = new City3DLayoutReport { warnings = Enumerable.Range(0, warnings)
                    .Select(i => new City3DLayoutIssue { code = "river" }).ToArray() } };
        }

        [Test]
        public void ExistingFormatRoundTripsIncludingCancelledBatch()
        {
            var batch = CitySeedBatchReport.Begin(-2, 3, true);
            batch.Add(Row(-2, warnings: 2), "../outside.json");
            var restored = CitySeedBatchArchive.Read(batch.Write(directory));
            Assert.AreEqual(1, restored.Completed);
            Assert.AreEqual(1, restored.Warned);
            Assert.IsFalse(restored.Complete);
            Assert.AreEqual("../outside.json", restored.rows[0].reportPath);
        }

        [Test]
        public void EmptyCancelledBatchCanBeImported()
        {
            var batch = CitySeedBatchReport.Begin(42, 16, false);
            Assert.AreEqual(0, CitySeedBatchArchive.Read(batch.Write(directory)).Completed);
        }

        [Test(Description = "Считает карты по кодам 3D-предупреждений и фильтрует импортированный архив.")]
        public void ArchivedWarningsCountSeedsAndFilterByExactCode()
        {
            var batch = CitySeedBatchReport.Begin(10,4,true);
            batch.Add(Row(10,warnings: 2),null);
            var mixed = Row(11,warnings: 1);
            mixed.layout3D.warnings = mixed.layout3D.warnings.Append(
                new City3DLayoutIssue { code = "bridge-without-water" }).ToArray();
            batch.Add(mixed,null);
            batch.Add(Row(12),null);
            var restored = CitySeedBatchArchive.Read(batch.Write(directory));
            Assert.IsFalse(restored.Complete);
            CollectionAssert.AreEqual(new[] { ("bridge-without-water",1), ("river",2) },restored.WarningSeedCounts());
            CollectionAssert.AreEqual(new[] { 10,11 },restored.FilterRowsByWarning("river").Select(r => r.requestedSeed));
            CollectionAssert.AreEqual(new[] { 11 },restored.FilterRowsByWarning("bridge-without-water").Select(r => r.requestedSeed));
            CollectionAssert.AreEqual(new[] { 10,11,12 },restored.FilterRowsByWarning(null).Select(r => r.requestedSeed));
            Assert.IsEmpty(restored.FilterRowsByWarning("River"));
            Assert.AreEqual(2,restored.rows[0].warnings);
        }

        [TestCase("{}")]
        [TestCase("{")]
        [TestCase("{\"schema\":99,\"requestedCount\":1}")]
        [TestCase("{\"requestedCount\":1,\"utc\":\"2026-11-26T00:00:00.0000000Z\",\"unityVersion\":\"6000\",\"rows\":[]}")]
        public void RejectsInvalidOrUnsupportedJson(string json)
        {
            var path = Path.Combine(directory, "bad.json");
            File.WriteAllText(path, json);
            Assert.Throws<InvalidDataException>(() => CitySeedBatchArchive.Read(path));
        }

        [Test]
        public void RejectsOversizedFileBeforeParsing()
        {
            var path = Path.Combine(directory, "large.json");
            using (var file = File.Create(path)) file.SetLength(CitySeedBatchArchive.MaxBytes + 1L);
            Assert.Throws<InvalidDataException>(() => CitySeedBatchArchive.Read(path));
        }

        [Test]
        public void RejectsInconsistentRowAndMode()
        {
            var batch = CitySeedBatchReport.Begin(42, 1, false);
            batch.Add(Row(42), null);
            var row = batch.rows[0];
            row.requestedSeed = 43;
            Assert.Throws<InvalidDataException>(() => CitySeedBatchArchive.Validate(batch));
            row.requestedSeed = 42;
            row.warnings = 1; row.warningCodes = new[] { "river" };
            Assert.Throws<InvalidDataException>(() => CitySeedBatchArchive.Validate(batch));
            row.warnings = 0; row.warningCodes = Array.Empty<string>(); row.passed = false;
            Assert.Throws<InvalidDataException>(() => CitySeedBatchArchive.Validate(batch));
        }

        [Test]
        public void ListsOnlyTopLevelSummaryFilesWithinLimit()
        {
            var batch = CitySeedBatchReport.Begin(0, 1, false);
            for (int i = 0; i < CitySeedBatchArchive.MaxVisible + 2; i++) batch.Write(directory);
            File.WriteAllText(Path.Combine(directory, "city-seed-42.json"), "{}");
            Directory.CreateDirectory(Path.Combine(directory, "nested"));
            batch.Write(Path.Combine(directory, "nested"));
            var listed = CitySeedBatchArchive.List(directory);
            Assert.AreEqual(CitySeedBatchArchive.MaxVisible, listed.Length);
            Assert.IsTrue(listed.All(p => Path.GetDirectoryName(p) == directory && Path.GetFileName(p).StartsWith("city-batch-")));
        }

        [Test]
        public void ComparesOnlySharedCompletedSeedsAndDoesNotResolveWarningsOnFailure()
        {
            var before = CitySeedBatchReport.Begin(1, 5, true);
            before.Add(Row(1), null);
            before.Add(Row(2, warnings: 3), null);
            before.Add(Row(3, false), null);
            before.Add(Row(4, warnings: 1), null);
            var after = CitySeedBatchReport.Begin(2, 5, true);
            after.Add(Row(2, false), null);
            after.Add(Row(3), null);
            after.Add(Row(4, actual: 90, warnings: 0), null);
            after.Add(Row(5, warnings: 2), null);
            var diff = CitySeedBatchComparison.Compare(before, after);
            Assert.AreEqual(3, diff.Shared);
            Assert.AreEqual(1, diff.OnlyBaseline);
            Assert.AreEqual(1, diff.OnlyCurrent);
            Assert.AreEqual(1, diff.NewFailures);
            Assert.AreEqual(1, diff.ResolvedFailures);
            Assert.AreEqual(1, diff.GeneratedInBoth);
            Assert.AreEqual(1, diff.ResolvedWarnings);
            Assert.AreEqual(-1, diff.WarningDelta);
            Assert.AreEqual(1, diff.ActualSeedChanged);
        }

        [Test(Description = "Обнаруживает смену кода предупреждения при прежнем общем количестве.")]
        public void WarningCodesDetectChangesAtTheSameTotalCount()
        {
            var before = CitySeedBatchReport.Begin(10,3,true);
            before.Add(Row(10,warnings: 1),null);
            before.Add(Row(11),null);
            before.Add(Row(12,warnings: 2),null);
            var after = CitySeedBatchReport.Begin(10,3,true);
            var shiftedCode = Row(10,actual: 99,warnings: 1);
            shiftedCode.layout3D.warnings[0].code = "hub-bank-overlap";
            after.Add(shiftedCode,null);
            after.Add(Row(11,warnings: 1),null);
            after.Add(Row(12,warnings: 1),null);

            var diff = CitySeedBatchComparison.Compare(before,after);
            Assert.AreEqual(0,diff.WarningDelta);
            Assert.AreEqual(1,diff.ActualSeedChanged);
            CollectionAssert.AreEqual(new[] { "hub-bank-overlap", "river" },diff.WarningCodeChanges.Select(c => c.Code));
            CollectionAssert.AreEqual(new[] { 10 },diff.WarningCodeChanges[0].AddedSeeds);
            Assert.IsEmpty(diff.WarningCodeChanges[0].ResolvedSeeds);
            CollectionAssert.AreEqual(new[] { 11 },diff.WarningCodeChanges[1].AddedSeeds);
            CollectionAssert.AreEqual(new[] { 10 },diff.WarningCodeChanges[1].ResolvedSeeds);
        }

        [Test(Description = "Учитывает только общие seed, успешно проверенные в обоих архивах.")]
        public void WarningCodeChangesSkipFailuresAndUnmatchedSeedsInPartialArchives()
        {
            var before = CitySeedBatchReport.Begin(0,6,true);
            before.Add(Row(0,warnings: 1),null);
            before.Add(Row(1,warnings: 1),null);
            before.Add(Row(2,passed: false),null);
            before.Add(Row(3,warnings: 1),null);
            before.Add(Row(4),null);
            var after = CitySeedBatchReport.Begin(1,6,true);
            after.Add(Row(1,passed: false),null);
            after.Add(Row(2,warnings: 1),null);
            after.Add(Row(3),null);
            after.Add(Row(4,warnings: 1),null);
            after.Add(Row(5,warnings: 1),null);

            var diff = CitySeedBatchComparison.Compare(CitySeedBatchArchive.Read(before.Write(directory)),
                CitySeedBatchArchive.Read(after.Write(directory)));
            Assert.AreEqual(4,diff.Shared);
            Assert.AreEqual(2,diff.GeneratedInBoth);
            var change = diff.WarningCodeChanges.Single();
            Assert.AreEqual("river",change.Code);
            CollectionAssert.AreEqual(new[] { 4 },change.AddedSeeds);
            CollectionAssert.AreEqual(new[] { 3 },change.ResolvedSeeds);
        }

        static CitySeedReport PresetRow(int seed, CityDiagnosticLayout preset, int attempts, bool generated = true)
        {
            var report = Row(seed,generated);
            report.generationProfile = CityGenerator.DiagnosticProfileId(preset);
            report.attempts = new CityGenerationAttempt[attempts];
            report.actualSeed = generated ? unchecked(seed + (attempts-1)*CityGenerator.AttemptSeedStride) : 0;
            return report;
        }

        [TestCase(CityDiagnosticLayout.Standard)]
        [TestCase(CityDiagnosticLayout.Compact)]
        [TestCase(CityDiagnosticLayout.Regional)]
        public void VersionedBatchRetainsProfileAndAttemptCounts(CityDiagnosticLayout preset)
        {
            var batch = CitySeedBatchReport.Begin(int.MaxValue-2,3,false,preset);
            batch.Add(PresetRow(int.MaxValue-2,preset,1),null);
            batch.Add(PresetRow(int.MaxValue-1,preset,2),null);
            batch.Add(PresetRow(int.MaxValue,preset,60,false),null);
            var restored = CitySeedBatchArchive.Read(batch.Write(directory));
            Assert.AreEqual(2,restored.schema);
            Assert.AreEqual(CityGenerator.DiagnosticProfileId(preset),restored.ProfileId);
            Assert.IsTrue(restored.HasAttemptCounts);
            Assert.AreEqual(63,restored.TotalAttempts);
            Assert.AreEqual(2,restored.Generated);
            Assert.AreEqual(1,restored.FirstAttemptAccepted);
            Assert.AreEqual(1,restored.Fallback);
            Assert.AreEqual(1,restored.Failed);
        }

        [Test]
        public void LegacySummaryWithoutNewFieldsRemainsStandard()
        {
            var path = Path.Combine(directory,"legacy.json");
            File.WriteAllText(path,"{\"schema\":1,\"firstSeed\":42,\"requestedCount\":1,\"include3D\":false," +
                "\"utc\":\"2026-11-26T00:00:00.0000000Z\",\"unityVersion\":\"6000\",\"rows\":[]}");
            var legacy = CitySeedBatchArchive.Read(path);
            Assert.AreEqual("standard",legacy.ProfileId);
            Assert.IsFalse(legacy.HasAttemptCounts);
            Assert.AreEqual(0,CitySeedBatchComparison.Compare(legacy,
                CitySeedBatchReport.Begin(42,1,false,CityDiagnosticLayout.Standard)).Shared);
        }

        [Test]
        public void DifferentProfilesRequireExplicitComparisonAndRejectMixedRows()
        {
            var before = CitySeedBatchReport.Begin(42,1,false,CityDiagnosticLayout.Compact);
            var after = CitySeedBatchReport.Begin(42,1,false,CityDiagnosticLayout.Regional);
            Assert.Throws<InvalidOperationException>(()=>before.Add(PresetRow(42,CityDiagnosticLayout.Regional,1),null));
            before.Add(PresetRow(42,CityDiagnosticLayout.Compact,1),null);
            after.Add(PresetRow(42,CityDiagnosticLayout.Regional,2),null);
            Assert.Throws<ArgumentException>(()=>CitySeedBatchComparison.Compare(before,after));
            var comparison = CitySeedBatchComparison.Compare(before,after,true);
            Assert.IsTrue(comparison.DifferentProfiles);
            Assert.AreEqual(1,comparison.Shared);
            Assert.AreEqual(1,comparison.ActualSeedChanged);
        }

        [Test]
        public void VersionedArchiveRejectsUnknownProfileAndInvalidAttemptMetadata()
        {
            var batch = CitySeedBatchReport.Begin(42,1,false,CityDiagnosticLayout.Compact);
            batch.Add(PresetRow(42,CityDiagnosticLayout.Compact,2),null);
            batch.generationProfile = "compact-v999";
            Assert.Throws<InvalidDataException>(()=>CitySeedBatchArchive.Validate(batch));
            batch.generationProfile = "compact-v1";
            batch.rows[0].attemptCount = 61;
            Assert.Throws<InvalidDataException>(()=>CitySeedBatchArchive.Validate(batch));
            batch.rows[0].attemptCount = 1;
            Assert.Throws<InvalidDataException>(()=>CitySeedBatchArchive.Validate(batch));
            batch.rows[0].attemptCount = 0;
            Assert.Throws<InvalidDataException>(()=>CitySeedBatchArchive.Validate(batch));
        }

        static CitySeedReport CustomRow(int seed, CityDiagnosticSettings settings)
        {
            var report = PresetRow(seed,CityDiagnosticLayout.Standard,1);
            report.generationProfile = CityDiagnosticSettings.ProfileId;
            report.customSettings = settings.Copy();
            return report;
        }

        [Test]
        public void CustomBatchRoundTripPreservesPartialRangeAndDetachedSettings()
        {
            var settings = new CityDiagnosticSettings();
            var batch = CitySeedBatchReport.BeginCustom(42,3,false,settings);
            batch.Add(CustomRow(42,settings),null);
            settings.targetLocations++;
            Assert.AreEqual(24,batch.customSettings.targetLocations);
            Assert.Throws<InvalidOperationException>(()=>batch.Add(CustomRow(43,settings),null));
            var restored = CitySeedBatchArchive.Read(batch.Write(directory));
            Assert.AreEqual(3,restored.schema);
            Assert.AreEqual(CityDiagnosticSettings.ProfileId,restored.ProfileId);
            Assert.IsTrue(restored.SameLayout(batch));
            Assert.IsTrue(restored.HasAttemptCounts);
            Assert.AreEqual(1,restored.TotalAttempts);
            Assert.AreEqual(1,restored.Completed);
            Assert.IsFalse(restored.Complete);
        }

        [Test]
        public void CustomBatchRejectsMissingSettingsWrongSchemaAndInvalidRanges()
        {
            var settings = new CityDiagnosticSettings();
            Assert.Throws<ArgumentNullException>(()=>CitySeedBatchReport.BeginCustom(42,1,false,null));
            Assert.Throws<ArgumentOutOfRangeException>(()=>CitySeedBatchReport.BeginCustom(int.MaxValue,2,false,settings));
            var batch = CitySeedBatchReport.BeginCustom(42,1,false,settings);
            var original = batch.customSettings;
            batch.customSettings = null;
            Assert.Throws<InvalidDataException>(()=>CitySeedBatchArchive.Validate(batch));
            batch.customSettings = original;
            batch.schema = 2;
            Assert.Throws<InvalidDataException>(()=>CitySeedBatchArchive.Validate(batch));
            batch.schema = 3;
            batch.customSettings.spreadPercent = 59;
            Assert.Throws<InvalidDataException>(()=>CitySeedBatchArchive.Validate(batch));
            Assert.Throws<ArgumentException>(()=>CitySeedBatchReport.BeginCustom(42,1,false,batch.customSettings));
        }

        [TestCase("airports")]
        [TestCase("stations")]
        [TestCase("ports")]
        [TestCase("targetLocations")]
        [TestCase("minimumLocations")]
        [TestCase("spreadPercent")]
        public void EveryCustomParameterAffectsComparisonIdentity(string field)
        {
            var settings = new CityDiagnosticSettings();
            var different = settings.Copy();
            var member = typeof(CityDiagnosticSettings).GetField(field);
            member.SetValue(different,(int)member.GetValue(different)+1);
            var before = CitySeedBatchReport.BeginCustom(42,1,false,settings);
            var after = CitySeedBatchReport.BeginCustom(42,1,false,different);
            before.Add(CustomRow(42,settings),null);
            after.Add(CustomRow(42,different),null);
            Assert.IsFalse(before.SameLayout(after));
            Assert.Throws<ArgumentException>(()=>CitySeedBatchComparison.Compare(before,after));
            Assert.IsTrue(CitySeedBatchComparison.Compare(before,after,true).DifferentProfiles);
            Assert.IsFalse(CitySeedBatchComparison.Compare(before,before).DifferentProfiles);
            Assert.Throws<InvalidOperationException>(()=>CitySeedBatchReport.BeginCustom(42,1,false,settings)
                .Add(CustomRow(42,different),null));
        }

        [Test]
        public void DifferentDiagnosticModesCannotBeCompared()
        {
            Assert.Throws<ArgumentException>(() => CitySeedBatchComparison.Compare(
                CitySeedBatchReport.Begin(1, 1, false), CitySeedBatchReport.Begin(1, 1, true)));
        }

        [Test]
        public void DisjointRangesHaveNoSharedRows()
        {
            var before = CitySeedBatchReport.Begin(1, 1, true);
            before.Add(Row(1), null);
            var after = CitySeedBatchReport.Begin(2, 1, true);
            after.Add(Row(2), null);
            var diff = CitySeedBatchComparison.Compare(before, after);
            Assert.AreEqual(0, diff.Shared);
            Assert.AreEqual(1, diff.OnlyBaseline);
            Assert.AreEqual(1, diff.OnlyCurrent);
        }
    }
}
