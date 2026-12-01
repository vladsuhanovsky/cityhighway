using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class ProfileScenarioBindingPlanTests
    {
        static ProfileScenarioBindingPlan.Row Row(string gender, string source, string catalog) =>
            new ProfileScenarioBindingPlan.Row { gender = gender, sourceId = source, catalogId = catalog };

        [Test]
        public void EmptyDraftDoesNotImplyCatalogCoverage()
        {
            var report = new ProfileScenarioBindingPlan().Inspect();
            Assert.IsTrue(report.StructurallyValid);
            Assert.IsFalse(report.Complete);
            Assert.AreEqual(0, report.ValidRows);
            CollectionAssert.Contains(report.MissingMale, "hat_hardhat");
            CollectionAssert.Contains(report.MissingFemale, "hat_f_hardhat");
        }

        [Test]
        public void SharedSourceMayHaveOneExplicitMappingPerBody()
        {
            var plan = new ProfileScenarioBindingPlan { rows = new[] {
                Row("m", "RW04", "hat_hardhat"), Row("f", "RW04", "hat_f_hardhat") } };
            var report = plan.Inspect();
            Assert.IsTrue(report.StructurallyValid, string.Join("\n", report.Issues));
            Assert.AreEqual(2, report.ValidRows);
            CollectionAssert.DoesNotContain(report.MissingMale, "hat_hardhat");
            CollectionAssert.DoesNotContain(report.MissingFemale, "hat_f_hardhat");
            Assert.IsTrue(plan.TryResolve("m", "hat_hardhat", out var source));
            Assert.AreEqual("RW04", source);
            Assert.IsFalse(plan.TryResolve("f", "hat_hardhat", out _));
            var copy = JsonUtility.FromJson<ProfileScenarioBindingPlan>(JsonUtility.ToJson(plan));
            Assert.AreEqual(2, copy.Inspect().ValidRows);
        }

        [TestCase("m", "RW04", "hat_hardhat")]
        [TestCase("m", "RW04", "hat_cap")]
        public void DuplicateTargetOrUnreviewedSourceReuseIsRejected(string gender, string source, string catalog)
        {
            var plan = new ProfileScenarioBindingPlan { rows = new[] {
                Row("m", "RW04", "hat_hardhat"), Row(gender, source, catalog) } };
            var report = plan.Inspect();
            Assert.IsFalse(report.StructurallyValid);
            Assert.AreEqual(1, report.ValidRows);
            Assert.AreEqual(1, report.Issues.Length);
            Assert.IsFalse(plan.TryResolve("m", "hat_hardhat", out _));
        }

        [TestCase("f", "RW04", "hat_hardhat")]
        [TestCase("m", "RW05", "hat_hardhat")]
        [TestCase("m", "missing", "hat_hardhat")]
        [TestCase("m", "RW04", "missing")]
        [TestCase("unknown", "RW04", "hat_hardhat")]
        public void InvalidRowsDoNotCountAsCoverage(string gender, string source, string catalog)
        {
            var plan = new ProfileScenarioBindingPlan { rows = new[] { Row(gender, source, catalog) } };
            var report = plan.Inspect();
            Assert.IsFalse(report.StructurallyValid);
            Assert.AreEqual(0, report.ValidRows);
            CollectionAssert.Contains(report.MissingMale, "hat_hardhat");
            CollectionAssert.Contains(report.MissingFemale, "hat_f_hardhat");
        }

        [Test]
        public void NullRowIsReportedAndNullArrayIsEmptyDraft()
        {
            Assert.IsFalse(new ProfileScenarioBindingPlan { rows = new ProfileScenarioBindingPlan.Row[] { null } }.Inspect().StructurallyValid);
            Assert.IsTrue(new ProfileScenarioBindingPlan { rows = null }.Inspect().StructurallyValid);
        }
    }
}
