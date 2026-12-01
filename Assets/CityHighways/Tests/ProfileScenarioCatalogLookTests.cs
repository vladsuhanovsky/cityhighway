using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;
using Wear = CityHighways.Presentation.ProfileScenarioIntake.TrialWear;

namespace CityHighways.Tests
{
    public sealed class ProfileScenarioCatalogLookTests
    {
        static ProfileScenarioBindingPlan.Row Row(string gender, string source, string catalog) =>
            new ProfileScenarioBindingPlan.Row { gender = gender, sourceId = source, catalogId = catalog };

        // Structural examples, NOT approved visual equivalences.
        static ProfileScenarioBindingPlan Example(bool female)
        {
            string g = female ? "f" : "m";
            string prefix = female ? "_f" : "";
            return new ProfileScenarioBindingPlan { rows = new[] {
                Row(g, female ? "F01-B3-v2" : "M03-3", "body" + prefix + "_light"),
                Row(g, female ? "FH01" : "MH04", female ? "hair_f_bob" : "hair_short"),
                Row(g, "RW02", "top" + prefix + "_tshirt"),
                Row(g, "RW03", "bottom" + prefix + "_trousers"),
                Row(g, "RW05", "shoes" + prefix + "_boots")
            } };
        }

        [TestCase("B01-v2", "m", "Beard", "B01")]
        [TestCase("MH04", "m", "Hair", "MH04")]
        [TestCase("FH04", "f", "Hair", "FH04")]
        [TestCase("RW06", "f", "Gloves / RW06", null)]
        [TestCase("RW07", "m", "Glasses / RW07", null)]
        public void SourceUsesExactFittedModule(string source, string gender, string group, string variant)
        {
            Assert.IsTrue(ProfileScenarioCatalogLook.TrySourceModule(source, gender, out var flag, out var actual, out var id));
            Assert.AreNotEqual(Wear.None, flag);
            Assert.AreEqual(group, actual);
            Assert.AreEqual(variant, id);
        }

        [TestCase("B01", "m")]
        [TestCase("MH04", "f")]
        [TestCase("F01-B3-v2", "m")]
        [TestCase("RW99", "m")]
        public void UnknownOrIncompatibleSourcesAreRejected(string source, string gender)
        {
            Assert.IsFalse(ProfileScenarioCatalogLook.TrySourceModule(source, gender, out _, out _, out _));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExplicitlyMappedOutfitResolvesWithoutChangingItsSnapshot(bool female)
        {
            var look = ProfileAppearance.FromOutfit(Outfit.DefaultFor(female ? "f" : "m"));
            string before = look.Serialized;
            Assert.IsTrue(ProfileScenarioCatalogLook.TryResolve(look, Example(female), out var selection, out var issues),
                string.Join("; ", issues));
            Assert.AreEqual(Wear.Hair | Wear.Jacket | Wear.Trousers | Wear.Boots, selection.Wear);
            Assert.AreEqual(female ? "FH01" : "MH04", selection.Choices["Hair"]);
            Assert.AreEqual(before, look.Serialized);
        }

        [Test]
        public void MissingMappingsAreReportedTogetherWithoutPartialSelection()
        {
            var look = ProfileAppearance.FromOutfit(Outfit.DefaultFor("m"));
            Assert.IsFalse(ProfileScenarioCatalogLook.TryResolve(look, new ProfileScenarioBindingPlan(),
                out var selection, out var issues));
            Assert.IsNull(selection);
            Assert.AreEqual(5, issues.Length);
            Assert.IsTrue(issues.Any(i => i.Contains("body_light")));
            Assert.IsTrue(issues.Any(i => i.Contains("hair_short")));
        }

        [Test]
        public void UnmappedAccessoryDoesNotDisappearSilently()
        {
            var look = ProfileAppearance.FromOutfit(Outfit.DefaultFor("m").With("accessory", "acc_glasses"));
            Assert.IsFalse(ProfileScenarioCatalogLook.TryResolve(look, Example(false), out var selection, out var issues));
            Assert.IsNull(selection);
            Assert.IsTrue(issues.Any(i => i.Contains("acc_glasses")));
        }

        [Test]
        public void InvalidPlanCannotProjectEvenIfSelectedRowsWereValid()
        {
            var plan = Example(false);
            plan.rows = plan.rows.Concat(new[] { Row("m", "RW07", "acc_glasses") }).ToArray();
            Assert.IsFalse(ProfileScenarioCatalogLook.TryResolve(ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),
                plan, out var selection, out var issues));
            Assert.IsNull(selection);
            Assert.IsNotEmpty(issues);
        }

        [Test]
        public void HelmetVisibilityMustMatchCatalogRatherThanSilentlyHideHair()
        {
            var plan = Example(false);
            plan.rows = plan.rows.Concat(new[] { Row("m", "RW04", "hat_hardhat") }).ToArray();
            var look = ProfileAppearance.FromOutfit(Outfit.DefaultFor("m").With("hat", "hat_hardhat"));
            bool compatible = string.IsNullOrEmpty(look.VisibleId("hair"));
            Assert.AreEqual(compatible, ProfileScenarioCatalogLook.TryResolve(look, plan,
                out var selection, out var issues));
            if (!compatible)
            {
                Assert.IsNull(selection);
                Assert.IsTrue(issues.Any(i => i.Contains("visibility rules")));
            }
        }
    }
}
