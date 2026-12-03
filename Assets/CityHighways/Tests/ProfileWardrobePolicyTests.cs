using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class ProfileWardrobePolicyTests
    {
        [TestCase("body", "appearance")]
        [TestCase("beard", "appearance")]
        [TestCase("hat", "head")]
        [TestCase("glasses", "head")]
        [TestCase("outer", "clothing")]
        [TestCase("bottom", "clothing")]
        [TestCase("gloves", "accessories")]
        public void CategoriesGroupExistingAndFutureSlots(string slot, string expected)
        {
            Assert.AreEqual(expected, ProfileWardrobePolicy.Group(slot));
        }

        [Test]
        public void FiltersDistinguishOwnedFreeAndAffordableItems()
        {
            var profile = new PlayerProfile { wallet = 10 };
            var paid = new CharacterItem { id = "test-paid", price = 10 };
            var free = new CharacterItem { id = "test-free", price = 0 };
            Assert.IsTrue(ProfileWardrobePolicy.Matches(free, profile, WardrobeFilter.Owned));
            Assert.IsFalse(ProfileWardrobePolicy.Matches(free, profile, WardrobeFilter.Affordable));
            Assert.IsTrue(ProfileWardrobePolicy.Matches(paid, profile, WardrobeFilter.All));
            Assert.IsTrue(ProfileWardrobePolicy.Matches(paid, profile, WardrobeFilter.Unowned));
            Assert.IsTrue(ProfileWardrobePolicy.Matches(paid, profile, WardrobeFilter.Affordable));
            profile.wallet--;
            Assert.IsFalse(ProfileWardrobePolicy.Matches(paid, profile, WardrobeFilter.Affordable));
            profile.owned.Add(paid.id);
            Assert.IsTrue(ProfileWardrobePolicy.Matches(paid, profile, WardrobeFilter.Owned));
            Assert.IsFalse(ProfileWardrobePolicy.Matches(paid, profile, WardrobeFilter.Unowned));
        }

        static Outfit PaidOutfit(Outfit original, out CharacterItem[] items)
        {
            items = new[] { "hat", "accessory" }.Select(slot =>
                CharacterCatalog.ItemsIn(slot, original.Gender).First(i => i.price > 0)).ToArray();
            var result = original;
            foreach (var item in items) result = result.With(item.slot, item.id);
            return result;
        }

        [Test]
        public void InsufficientFundsAndOwnershipRejectEntireOutfitWithoutMutation()
        {
            var original = Outfit.DefaultFor("m");
            var desired = PaidOutfit(original, out var items);
            int total = items.Sum(i => i.price);
            var profile = new PlayerProfile { outfit = original.Serialize(), wallet = total - 1 };
            Assert.AreEqual(2, ProfileWardrobePolicy.ChangedSlots(original, desired).Length);
            Assert.IsFalse(ProfileWardrobePolicy.TryApply(profile, desired, true, out var error));
            Assert.AreEqual("profile.wardrobe.plan.funds", error);
            Assert.AreEqual(original.Serialize(), profile.outfit);
            Assert.AreEqual(total - 1, profile.wallet);
            Assert.IsEmpty(profile.owned);
            Assert.IsEmpty(profile.history);
            profile.wallet = total;
            Assert.IsFalse(ProfileWardrobePolicy.TryApply(profile, desired, false, out error));
            Assert.AreEqual("profile.wardrobe.plan.ownership", error);
            Assert.AreEqual(total, profile.wallet);
            Assert.IsEmpty(profile.owned);
        }

        [Test]
        public void OutfitPurchaseChargesOnlyMissingItemsAndReapplyingIsFree()
        {
            var original = Outfit.DefaultFor("m");
            var desired = PaidOutfit(original, out var items);
            var profile = new PlayerProfile { outfit = original.Serialize(), wallet = items[1].price };
            profile.owned.Add(items[0].id);
            Assert.IsTrue(ProfileWardrobePolicy.TryPlan(profile, desired, out var missing, out long total, out var error), error);
            CollectionAssert.AreEqual(new[] { items[1] }, missing);
            Assert.AreEqual(items[1].price, total);
            Assert.IsTrue(ProfileWardrobePolicy.TryApply(profile, desired, true, out error), error);
            Assert.AreEqual(desired.Serialize(), profile.outfit);
            Assert.AreEqual(0, profile.wallet);
            Assert.Contains(items[1].id, profile.owned);
            Assert.AreEqual(1, profile.history.Count);
            Assert.AreEqual(-items[1].price, profile.history[0].amount);
            Assert.IsTrue(ProfileWardrobePolicy.TryApply(profile, desired, false, out error), error);
            Assert.AreEqual(1, profile.history.Count);
            Assert.AreEqual(0, profile.wallet);
            Assert.IsEmpty(ProfileWardrobePolicy.ChangedSlots(profile.Outfit, desired));
        }

        [TestCase("m")]
        [TestCase("f")]
        public void RestoreOnlyOnePendingSlotWithoutMutatingProfileOrOtherChanges(string gender)
        {
            var original = Outfit.DefaultFor(gender);
            var desired = PaidOutfit(original, out var items);
            var profile = new PlayerProfile { outfit = original.Serialize(), wallet = items.Sum(i => i.price) };
            string before = desired.Serialize();
            Assert.IsTrue(ProfileWardrobePolicy.TryRestoreSlot(profile.Outfit, desired, items[0].slot, out var restored));
            Assert.AreEqual(original.Get(items[0].slot), restored.Get(items[0].slot));
            Assert.AreEqual(items[1].id, restored.Get(items[1].slot));
            CollectionAssert.AreEqual(new[] { items[1].slot }, ProfileWardrobePolicy.ChangedSlots(original, restored));
            Assert.AreEqual(before, desired.Serialize());
            Assert.AreEqual(original.Serialize(), profile.outfit);
            Assert.AreEqual(items.Sum(i => i.price), profile.wallet);
            Assert.IsEmpty(profile.owned);
            Assert.IsEmpty(profile.history);
            Assert.IsTrue(ProfileWardrobePolicy.TryPlan(profile, restored, out var missing, out long total, out var error), error);
            CollectionAssert.AreEqual(new[] { items[1] }, missing);
            Assert.AreEqual(items[1].price, total);
            Assert.IsTrue(ProfileWardrobePolicy.TryRestoreSlot(profile.Outfit, restored, items[1].slot, out var final));
            Assert.AreEqual(original.Serialize(), final.Serialize());
        }

        [Test]
        public void RestoreOptionalSlotCanReturnToUnequipped()
        {
            var original = Outfit.DefaultFor("m").With("accessory", "");
            var item = CharacterCatalog.ItemsIn("accessory", "m").First();
            var desired = original.With("accessory", item.id);
            Assert.IsTrue(ProfileWardrobePolicy.TryRestoreSlot(original, desired, "accessory", out var restored));
            Assert.AreEqual("", restored.Get("accessory"));
            Assert.AreEqual(original.Serialize(), restored.Serialize());
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("unknown")]
        [TestCase("body")]
        public void RestoreRejectsUnknownOrUnchangedSlot(string slot)
        {
            var original = Outfit.DefaultFor("m");
            var desired = PaidOutfit(original, out _);
            Assert.IsFalse(ProfileWardrobePolicy.TryRestoreSlot(original, desired, slot, out var restored));
            Assert.IsNull(restored);
        }

        [Test]
        public void RestoreRejectsNullAndCrossGenderOutfits()
        {
            var male = Outfit.DefaultFor("m");
            var female = Outfit.DefaultFor("f");
            Assert.IsFalse(ProfileWardrobePolicy.TryRestoreSlot(male, female, "body", out _));
            Assert.IsFalse(ProfileWardrobePolicy.TryRestoreSlot(null, female, "body", out _));
            Assert.IsFalse(ProfileWardrobePolicy.TryRestoreSlot(male, null, "body", out _));
        }

        [Test]
        public void PresetKeysAreBoundedAndIsolateOwnersGendersAndSlots()
        {
            string owner = "local:" + System.Guid.NewGuid().ToString("N");
            string other = "local:" + System.Guid.NewGuid().ToString("N");
            Assert.IsTrue(ProfileWardrobePolicy.TryPresetKey(owner, "m", 0, out var first));
            Assert.IsTrue(ProfileWardrobePolicy.TryPresetKey(owner, "m", 1, out var second));
            Assert.IsTrue(ProfileWardrobePolicy.TryPresetKey(owner, "f", 0, out var female));
            Assert.IsTrue(ProfileWardrobePolicy.TryPresetKey(other, "m", 0, out var another));
            Assert.AreEqual(4, new[] { first, second, female, another }.Distinct().Count());
            Assert.IsFalse(ProfileWardrobePolicy.TryPresetKey(owner, "m", -1, out _));
            Assert.IsFalse(ProfileWardrobePolicy.TryPresetKey(owner, "m", ProfileWardrobePolicy.PresetCount, out _));
            Assert.IsFalse(ProfileWardrobePolicy.TryPresetKey("display name", "m", 0, out _));
            Assert.IsFalse(ProfileWardrobePolicy.TryPresetKey(owner, "unknown", 0, out _));
        }

        [TestCase("m")]
        [TestCase("f")]
        public void PresetRoundTripPreservesUnownedChoicesWithoutPurchasing(string gender)
        {
            var original = Outfit.DefaultFor(gender);
            var desired = PaidOutfit(original, out var items);
            var profile = new PlayerProfile { outfit = original.Serialize(), wallet = 0 };
            Assert.IsTrue(ProfileWardrobePolicy.TryDecodePreset(desired.Serialize(), gender, out var result));
            Assert.AreEqual(desired.Serialize(), result.Serialize());
            Assert.IsFalse(ProfileWardrobePolicy.TryPlan(profile, result, out var missing, out long total, out var error));
            Assert.AreEqual("profile.wardrobe.plan.funds", error);
            CollectionAssert.AreEquivalent(items, missing);
            Assert.AreEqual(items.Sum(i => i.price), total);
            Assert.AreEqual(original.Serialize(), profile.outfit);
            Assert.IsEmpty(profile.owned);
            Assert.IsEmpty(profile.history);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("body=missing")]
        [TestCase("unknown=missing")]
        public void InvalidPresetIsRejectedRatherThanDefaulted(string serialized)
        {
            Assert.IsFalse(ProfileWardrobePolicy.TryDecodePreset(serialized, "m", out var result));
            Assert.IsNull(result);
        }

        [Test]
        public void PresetRejectsOtherGenderAndExtraInvalidSlot()
        {
            var male = Outfit.DefaultFor("m");
            Assert.IsFalse(ProfileWardrobePolicy.TryDecodePreset(male.Serialize(), "f", out _));
            Assert.IsFalse(ProfileWardrobePolicy.TryDecodePreset(male.Serialize() + ";unknown=bad", "m", out _));
        }

        [Test]
        public void LocalPresetStorageRoundTripAndClearAreIsolated()
        {
            string owner = "local:" + System.Guid.NewGuid().ToString("N");
            var male = PaidOutfit(Outfit.DefaultFor("m"), out _);
            var female = Outfit.DefaultFor("f");
            try
            {
                Assert.IsTrue(ProfileWardrobePolicy.TryStorePreset(owner, "m", 0, male));
                Assert.IsTrue(ProfileWardrobePolicy.TryStorePreset(owner, "f", 0, female));
                Assert.IsTrue(ProfileWardrobePolicy.TryReadPreset(owner, "m", 0, out var saved));
                Assert.AreEqual(male.Serialize(), saved.Serialize());
                Assert.IsFalse(ProfileWardrobePolicy.TryReadPreset(owner, "m", 1, out _));
                Assert.IsTrue(ProfileWardrobePolicy.TryClearPreset(owner, "m", 0));
                Assert.IsFalse(ProfileWardrobePolicy.TryReadPreset(owner, "m", 0, out _));
                Assert.IsTrue(ProfileWardrobePolicy.TryReadPreset(owner, "f", 0, out saved));
                Assert.AreEqual(female.Serialize(), saved.Serialize());
            }
            finally
            {
                ProfileWardrobePolicy.TryClearPreset(owner, "m", 0);
                ProfileWardrobePolicy.TryClearPreset(owner, "f", 0);
            }
        }

        [Test]
        public void CrossGenderOutfitRequiresExplicitGenderSwitch()
        {
            var original = Outfit.DefaultFor("m");
            var profile = new PlayerProfile { outfit = original.Serialize(), wallet = 100000 };
            Assert.IsFalse(ProfileWardrobePolicy.TryApply(profile, Outfit.DefaultFor("f"), true, out var error));
            Assert.AreEqual("profile.wardrobe.plan.invalid", error);
            Assert.AreEqual(original.Serialize(), profile.outfit);
            Assert.IsEmpty(profile.owned);
        }
    }
}
