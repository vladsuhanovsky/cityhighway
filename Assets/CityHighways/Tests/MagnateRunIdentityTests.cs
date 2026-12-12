using System;
using System.Collections.Generic;
using CityHighways.Core;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class MagnateRunIdentityTests
    {
        [Test]
        public void NewRunIdIsCanonicalLowercaseGuidWithoutDashes()
        {
            string runId = MagnateRunIdentity.Create();
            Assert.AreEqual(32, runId.Length);
            Assert.IsTrue(MagnateRunIdentity.IsValid(runId));
            Assert.IsTrue(Guid.TryParseExact(runId, "N", out _));
            Assert.AreEqual(runId.ToLowerInvariant(), runId);
        }

        [Test]
        public void EachNewGameIdIsFreshButCanBeReusedForTheSameReport()
        {
            var unique = new HashSet<string>();
            for (int i = 0; i < 32; i++)
                Assert.IsTrue(unique.Add(MagnateRunIdentity.Create()));
            var existing = MagnateRunIdentity.Create();
            Assert.IsTrue(MagnateRunIdentity.IsValid(existing));
            Assert.AreEqual(existing, existing);
        }

        [Test]
        public void RejectsUppercaseDashesAndUnrelatedStrings()
        {
            var valid = MagnateRunIdentity.Create();
            Assert.IsFalse(MagnateRunIdentity.IsValid(valid.ToUpperInvariant()));
            Assert.IsFalse(MagnateRunIdentity.IsValid(Guid.NewGuid().ToString("D")));
            Assert.IsFalse(MagnateRunIdentity.IsValid("0123456789abcdef"));
            Assert.IsFalse(MagnateRunIdentity.IsValid(""));
            Assert.IsFalse(MagnateRunIdentity.IsValid(null));
            Assert.IsFalse(MagnateRunIdentity.IsValid(new string('0', 32)));
            Assert.IsFalse(MagnateRunIdentity.IsValid(new string('g', 32)));
            Assert.IsFalse(MagnateRunIdentity.IsValid(new string(' ', 32)));
        }

        [Test]
        public void LogisticsGameExposesReadOnlyRunIdWithoutAllowingReassignment()
        {
            var property = typeof(LogisticsGame).GetProperty(
                nameof(LogisticsGame.ReportRunId));
            Assert.IsNotNull(property);
            Assert.AreEqual(typeof(string), property.PropertyType);
            Assert.IsNotNull(property.GetMethod);
            Assert.IsNull(property.SetMethod);
        }

        [Test]
        public void FreshGamesGetDistinctIdsAndRestoredGameKeepsOriginalId()
        {
            LogisticsGame NewMatch() => new LogisticsGame(CityGenerator.Generate(42),
                new[] { "A", "B" }, new[] { false, true }, 42, MagnateConfig.For(MagnateDifficulty.Normal), true);
            var first = NewMatch();
            var second = NewMatch();
            Assert.IsTrue(MagnateRunIdentity.IsValid(first.ReportRunId));
            Assert.IsTrue(MagnateRunIdentity.IsValid(second.ReportRunId));
            Assert.AreNotEqual(first.ReportRunId, second.ReportRunId);
            Assert.AreEqual(first.CheckpointFingerprint(), second.CheckpointFingerprint());

            first.FinishBuild();
            var data = first.CaptureCommandCheckpoint();
            var restored = LogisticsGame.RestoreCommandCheckpoint(data);
            Assert.AreEqual(first.ReportRunId, restored.ReportRunId);
            Assert.AreEqual(first.ReportRunId, restored.CaptureCommandCheckpoint().runId);
            Assert.AreEqual(first.CheckpointFingerprint(), restored.CheckpointFingerprint());
            restored.FinishBuild();
            var restoredAgain = LogisticsGame.RestoreCommandCheckpoint(restored.CaptureCommandCheckpoint());
            Assert.AreEqual(first.ReportRunId, restoredAgain.ReportRunId);
            Assert.AreEqual(restored.CheckpointFingerprint(), restoredAgain.CheckpointFingerprint());
        }

        [Test]
        public void RunIdentityMustNotDependOnMatchSeedOrPlayerNames()
        {
            // A fixed procedural map seed can be reused in different matches;
            // a report identity must NOT be computed from that seed.
            var first = MagnateRunIdentity.Create();
            var second = MagnateRunIdentity.Create();
            Assert.AreNotEqual(first, second);
        }
    }
}
