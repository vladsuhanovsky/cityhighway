using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class ProfileScenarioCatalogCoverageTests
    {
        static ProfileScenarioBindingPlan.Row Row(string gender, string source, string catalog) =>
            new ProfileScenarioBindingPlan.Row { gender = gender, sourceId = source, catalogId = catalog };

        [TestCase("m")]
        [TestCase("f")]
        public void CurrentCatalogCapacityIsNotEquivalentToNumberOfSourceCandidates(string gender)
        {
            var report = ProfileScenarioCatalogCoverage.Inspect(new ProfileScenarioBindingPlan());
            Assert.IsTrue(report.DraftValid);
            var body = report.Bodies.Single(b => b.Gender == gender);
            Assert.AreEqual(29, body.CatalogCount);
            Assert.AreEqual(9, body.MaximumMappings);
            Assert.AreEqual(20, body.MinimumGap);
            Assert.AreEqual(0, body.DraftMappings);
            Assert.IsFalse(body.DefaultOutfitResolves);
            Assert.IsNotEmpty(body.DefaultOutfitIssues);
            var hair = body.Slots.Single(s => s.Name == "hair");
            Assert.AreEqual(5, hair.Sources.Length);
            Assert.AreEqual(4, hair.MaximumMappings);
            var hats = body.Slots.Single(s => s.Name == "hat");
            Assert.AreEqual(4, hats.Items.Length);
            Assert.AreEqual(1, hats.MaximumMappings);
            Assert.AreEqual(4, hats.Items.Sum(i => i.CompatibleSources.Length));
        }

        [TestCase("m")]
        [TestCase("f")]
        public void NewSlotsWithNoCatalogCandidatesAreReportedWithoutSilentlyRelabeling(string gender)
        {
            var body = ProfileScenarioCatalogCoverage.Inspect(new ProfileScenarioBindingPlan())
                .Bodies.Single(b => b.Gender == gender);
            foreach (var slot in new[] { "outer", "gloves", "glasses" })
            {
                var row = body.Slots.Single(s => s.Name == slot);
                Assert.IsEmpty(row.Items);
                Assert.AreEqual(1, row.SourcesWithoutCatalogCandidate.Length);
            }
            var accessory = body.Slots.Single(s => s.Name == "accessory");
            Assert.AreEqual(5, accessory.Items.Length);
            Assert.AreEqual(0, accessory.MaximumMappings);
            Assert.IsTrue(accessory.Items.All(i => i.CompatibleSources.Length == 0));
        }

        [Test]
        public void ExplicitDraftConsumesCapacityOnlyForTheMatchingBodyAndSlot()
        {
            var plan = new ProfileScenarioBindingPlan { rows = new[] {
                Row("m", "RW04", "hat_hardhat"),
                Row("f", "RW04", "hat_f_hardhat"),
                Row("m", "MH04", "hair_short")
            } };
            var report = ProfileScenarioCatalogCoverage.Inspect(plan);
            Assert.IsTrue(report.DraftValid);
            var male = report.Bodies.Single(b => b.Gender == "m");
            var female = report.Bodies.Single(b => b.Gender == "f");
            Assert.AreEqual(2, male.DraftMappings);
            Assert.AreEqual(1, female.DraftMappings);
            Assert.AreEqual(9, male.MaximumMappings);
            var hat = male.Slots.Single(s => s.Name == "hat");
            Assert.AreEqual(0, hat.RemainingCapacity);
            Assert.AreEqual("RW04", hat.Items.Single(i => i.CatalogId == "hat_hardhat").MappedSource);
            Assert.AreEqual(3, male.Slots.Single(s => s.Name == "hair").RemainingCapacity);
            Assert.AreEqual(4, female.Slots.Single(s => s.Name == "hair").RemainingCapacity);
            Assert.IsFalse(male.DefaultOutfitResolves);
        }

        [Test]
        public void InvalidDraftDoesNotCountAnyRowsOrClaimRemainingDraftCapacity()
        {
            var plan = new ProfileScenarioBindingPlan { rows = new[] {
                Row("m", "RW04", "hat_hardhat"),
                Row("m", "RW04", "hat_cap")
            } };
            var report = ProfileScenarioCatalogCoverage.Inspect(plan);
            Assert.IsFalse(report.DraftValid);
            Assert.IsNotEmpty(report.DraftIssues);
            Assert.IsTrue(report.Bodies.All(b => b.DraftMappings == 0 &&
                b.MaximumMappings == 9 && !b.DefaultOutfitResolves));
            Assert.IsTrue(report.Bodies.SelectMany(b => b.Slots).All(s => s.RemainingCapacity == 0));
        }

        [Test]
        public void DefaultOutfitProjectionIsStructuralAndDoesNotMutateDraft()
        {
            // Deliberate structural fixtures; not approved visual replacements.
            var plan = new ProfileScenarioBindingPlan { rows = new[] {
                Row("m", "M03-3", "body_light"), Row("m", "MH04", "hair_short"),
                Row("m", "RW02", "top_tshirt"), Row("m", "RW03", "bottom_trousers"),
                Row("m", "RW05", "shoes_boots")
            } };
            var before = UnityEngine.JsonUtility.ToJson(plan);
            var report = ProfileScenarioCatalogCoverage.Inspect(plan);
            Assert.IsTrue(report.Bodies.Single(b => b.Gender == "m").DefaultOutfitResolves);
            Assert.IsFalse(report.Bodies.Single(b => b.Gender == "f").DefaultOutfitResolves);
            Assert.AreEqual(before, UnityEngine.JsonUtility.ToJson(plan));
        }
    }
}
