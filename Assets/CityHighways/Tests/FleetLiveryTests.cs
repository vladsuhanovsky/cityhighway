using NUnit.Framework;
using UnityEngine;
using CityHighways.Presentation;

namespace CityHighways.Tests
{
    public sealed class FleetLiveryTests
    {
        [Test]
        public void AllFourVehiclesHaveSafeDefaultsAndUnknownIdsAreRejected()
        {
            var book = new ProfileBook();
            var profile = new PlayerProfile { name = "Test" };
            CollectionAssert.AreEqual(new[] { "paver", "mixer", "grader", "crane" }, FleetLivery.VehicleIds);
            foreach (var id in FleetLivery.VehicleIds)
            {
                var value = FleetLivery.Read(book, profile, id);
                Assert.AreEqual(id, value.Vehicle);
                Assert.AreEqual("company", value.Scheme);
                Assert.AreEqual(CompanyIdentity.Paint("navy"), value.Primary);
                Assert.AreEqual(CompanyIdentity.Paint("orange"), value.Secondary);
                Assert.AreEqual("", value.Emblem);
            }
            Assert.IsNull(FleetLivery.Read(book, profile, "../../unknown"));
            Assert.IsFalse(FleetLivery.Store(book, profile, null, "company", false));
            Assert.IsEmpty(book.companies);
        }

        [TestCase("company", "green", "white")]
        [TestCase("reverse", "white", "green")]
        [TestCase("solid", "green", "green")]
        [TestCase("unknown", "green", "white")]
        public void PaintSchemesUseOnlyCompanyPalette(string scheme, string primary, string secondary)
        {
            var book = new ProfileBook();
            var profile = new PlayerProfile { name = "Test" };
            CompanyIdentity.Store(book, profile, CompanyIdentity.Create(profile, "Roadworks", "", "green", "white"));
            var livery = FleetLivery.Preview(book, profile, "paver", scheme, false);
            Assert.AreEqual(CompanyIdentity.Paint(primary), livery.Primary);
            Assert.AreEqual(CompanyIdentity.Paint(secondary), livery.Secondary);
            Assert.AreEqual("Roadworks", livery.CompanyName);
            Assert.AreEqual(scheme == "unknown" ? "company" : scheme, livery.Scheme);
        }

        [TestCase("company", "red", "steel")]
        [TestCase("reverse", "steel", "red")]
        [TestCase("solid", "red", "red")]
        public void IndividualPaintComposesWithExistingSchemes(string scheme, string main, string accent)
        {
            var value = FleetLivery.Preview(null, null, "grader", scheme, false, "red", "steel");
            Assert.AreEqual("red", value.PrimaryOverride);
            Assert.AreEqual("steel", value.SecondaryOverride);
            Assert.AreEqual(CompanyIdentity.Paint(main), value.Primary);
            Assert.AreEqual(CompanyIdentity.Paint(accent), value.Secondary);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("#ff0000")]
        [TestCase("../red")]
        public void InvalidOverrideInheritsRatherThanIntroducingUnknownPaint(string invalid)
        {
            var value = FleetLivery.Preview(null, null, "paver", "company", false, invalid, "green");
            Assert.AreEqual("", value.PrimaryOverride);
            Assert.AreEqual(CompanyIdentity.Paint("navy"), value.Primary);
            Assert.AreEqual(CompanyIdentity.Paint("green"), value.Secondary);
        }

        [Test]
        public void OverridesRoundTripAndInheritedChannelsFollowCompanyChanges()
        {
            var book = new ProfileBook();
            var a = new PlayerProfile { name = "Alpha", wallet = 25 };
            var b = new PlayerProfile { name = "Beta" };
            book.profiles.Add(a); book.profiles.Add(b);
            string before = JsonUtility.ToJson(a);
            Assert.IsTrue(FleetLivery.Store(book, a, "mixer", "company", false, "red", ""));
            Assert.IsTrue(FleetLivery.Store(book, a, "grader", "reverse", true, "green", "white"));
            Assert.IsTrue(FleetLivery.Store(book, b, "mixer", "company", false, "blue", ""));
            CompanyIdentity.Store(book, a, CompanyIdentity.Create(a, "Roads", "", "steel", "graphite"));
            var loaded = JsonUtility.FromJson<ProfileBook>(JsonUtility.ToJson(book));
            var mixer = FleetLivery.ForActionOwner(loaded, loaded.profiles[0], "mixer");
            Assert.AreEqual(CompanyIdentity.Paint("red"), mixer.Primary);
            Assert.AreEqual(CompanyIdentity.Paint("graphite"), mixer.Secondary);
            Assert.AreEqual("green", FleetLivery.Read(loaded, loaded.profiles[0], "grader").PrimaryOverride);
            Assert.AreEqual("blue", FleetLivery.Read(loaded, loaded.profiles[1], "mixer").PrimaryOverride);
            Assert.AreEqual("", FleetLivery.Read(loaded, loaded.profiles[0], "crane").PrimaryOverride);
            Assert.AreEqual("", FleetLivery.ForActionOwner(loaded, null, "mixer").PrimaryOverride);
            Assert.AreEqual(before, JsonUtility.ToJson(a));
            Assert.AreEqual(before, JsonUtility.ToJson(loaded.profiles[0]));
        }

        [Test]
        public void ResetAndLegacySchemeEditPreserveOtherRecords()
        {
            var book = new ProfileBook();
            var owner = new PlayerProfile { name = "Alpha" };
            FleetLivery.Store(book, owner, "mixer", "company", false, "red", "steel");
            FleetLivery.Store(book, owner, "grader", "company", false, "blue", "");
            var snapshot = book.companies[0];
            FleetLivery.Store(book, owner, "mixer", "solid", false);
            Assert.AreEqual("red", FleetLivery.Read(book, owner, "mixer").PrimaryOverride);
            Assert.AreEqual("steel", FleetLivery.Read(book, owner, "mixer").SecondaryOverride);
            FleetLivery.Store(book, owner, "mixer", "company", false, "", "");
            Assert.AreEqual("", FleetLivery.Read(book, owner, "mixer").PrimaryOverride);
            Assert.AreEqual("", FleetLivery.Read(book, owner, "mixer").SecondaryOverride);
            Assert.AreEqual("blue", FleetLivery.Read(book, owner, "grader").PrimaryOverride);
            Assert.AreEqual(1, book.companies[0].fleet.Length);
            Assert.AreEqual(2, snapshot.fleet.Length);
        }

        [Test]
        public void FleetRoundTripIsolatedByVehicleAndProfileAndDoesNotMutatePlayer()
        {
            var book = new ProfileBook();
            var a = new PlayerProfile { name = "Alpha", wallet = 25 };
            var b = new PlayerProfile { name = "Beta" };
            book.profiles.Add(a); book.profiles.Add(b);
            string before = JsonUtility.ToJson(a);
            Assert.IsTrue(FleetLivery.Store(book, a, "paver", "reverse", true));
            Assert.IsTrue(FleetLivery.Store(book, a, "crane", "solid", false));
            Assert.IsTrue(FleetLivery.Store(book, b, "mixer", "solid", true));
            var loaded = JsonUtility.FromJson<ProfileBook>(JsonUtility.ToJson(book));
            Assert.AreEqual("reverse", FleetLivery.Read(loaded, loaded.profiles[0], "paver").Scheme);
            Assert.IsTrue(FleetLivery.Read(loaded, loaded.profiles[0], "paver").HideEmblem);
            Assert.AreEqual("solid", FleetLivery.Read(loaded, loaded.profiles[0], "crane").Scheme);
            Assert.AreEqual("company", FleetLivery.Read(loaded, loaded.profiles[0], "mixer").Scheme);
            Assert.AreEqual("solid", FleetLivery.Read(loaded, loaded.profiles[1], "mixer").Scheme);
            Assert.AreEqual(before, JsonUtility.ToJson(a));
            Assert.AreEqual(before, JsonUtility.ToJson(loaded.profiles[0]));
        }

        [Test]
        public void CompanyChangesPreserveFleetSchemesAndRevokedEmblemsStayHidden()
        {
            var book = new ProfileBook();
            var profile = new PlayerProfile { name = "Test" };
            profile.owned.Add("emblem_gear");
            CompanyIdentity.Store(book, profile, CompanyIdentity.Create(profile, "Roads", "emblem_gear", "navy", "orange"));
            FleetLivery.Store(book, profile, "crane", "reverse", false);
            FleetLivery.Store(book, profile, "mixer", "company", true);
            CompanyIdentity.Store(book, profile, CompanyIdentity.Create(profile, "New Roads", "emblem_gear", "green", "white"));
            var value = FleetLivery.Read(book, profile, "crane");
            Assert.AreEqual("reverse", value.Scheme);
            Assert.AreEqual("New Roads", value.CompanyName);
            Assert.AreEqual(CompanyIdentity.Paint("white"), value.Primary);
            Assert.AreEqual("emblem_gear", value.Emblem);
            Assert.AreEqual("", FleetLivery.Read(book, profile, "mixer").Emblem);
            profile.owned.Clear();
            Assert.AreEqual("", FleetLivery.Read(book, profile, "crane").Emblem);
        }

        [Test]
        public void FleetStoreIsBoundedAndDoesNotMutatePreviousRecord()
        {
            var book = new ProfileBook();
            var profile = new PlayerProfile { name = "Test" };
            FleetLivery.Store(book, profile, "paver", "reverse", false);
            var prior = book.companies[0];
            FleetLivery.Store(book, profile, "paver", "solid", true);
            Assert.AreEqual("reverse", prior.fleet[0].scheme);
            foreach (var id in FleetLivery.VehicleIds)
                FleetLivery.Store(book, profile, id, "reverse", true);
            Assert.AreEqual(4, book.companies[0].fleet.Length);
            foreach (var id in FleetLivery.VehicleIds)
                FleetLivery.Store(book, profile, id, "company", false);
            Assert.IsEmpty(book.companies[0].fleet);
        }

        [Test]
        public void FleetFollowsExistingCompanyMigrationAndRemoval()
        {
            var book = new ProfileBook();
            var profile = new PlayerProfile { name = "Old" };
            FleetLivery.Store(book, profile, "grader", "solid", true);
            string key = CompanyIdentity.OwnerKey(profile);
            profile.name = "New";
            CompanyIdentity.Move(book, key, CompanyIdentity.OwnerKey(profile));
            Assert.AreEqual("solid", FleetLivery.Read(book, profile, "grader").Scheme);
            CompanyIdentity.Remove(book, CompanyIdentity.OwnerKey(profile));
            Assert.AreEqual("company", FleetLivery.Read(book, profile, "grader").Scheme);
        }
    }
}
