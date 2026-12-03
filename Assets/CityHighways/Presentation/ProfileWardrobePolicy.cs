using System;
using System.Collections.Generic;
using System.Linq;

namespace CityHighways.Presentation
{
    public enum WardrobeFilter { All, Owned, Affordable, Unowned }

    public static class ProfileWardrobePolicy
    {
        public static string Group(string slot)
        {
            switch (slot)
            {
                case "body": case "hair": case "beard": case "moustache": return "appearance";
                case "hat": case "glasses": return "head";
                case "top": case "outer": case "bottom": case "shoes": return "clothing";
                default: return "accessories";
            }
        }

        public static bool Matches(CharacterItem item, PlayerProfile profile, WardrobeFilter filter)
        {
            if (item == null || profile == null) return false;
            bool owned = profile.HasClothing(item);
            switch (filter)
            {
                case WardrobeFilter.All: return true;
                case WardrobeFilter.Owned: return owned;
                case WardrobeFilter.Affordable: return !owned && item.price <= profile.wallet;
                case WardrobeFilter.Unowned: return !owned;
                default: return false;
            }
        }

        public static string[] ChangedSlots(Outfit worn, Outfit desired) =>
            worn == null || desired == null ? Array.Empty<string>() :
            CharacterCatalog.Slots.Where(s => worn.Get(s) != desired.Get(s)).ToArray();

        // Undo exactly one pending slot using the currently committed look.
        // Never mutate either outfit or the profile, and never cross genders.
        public static bool TryRestoreSlot(Outfit worn, Outfit desired, string slot, out Outfit restored)
        {
            restored = null;
            if (worn == null || desired == null || string.IsNullOrEmpty(slot) ||
                !CharacterCatalog.IsKnownSlot(slot) || worn.Gender != desired.Gender ||
                worn.Get(slot) == desired.Get(slot)) return false;
            var candidate = desired.With(slot, worn.Get(slot));
            if (candidate.Gender != worn.Gender || candidate.Get(slot) != worn.Get(slot) ||
                CharacterCatalog.Slots.Any(s => s != slot && candidate.Get(s) != desired.Get(s))) return false;
            restored = candidate;
            return true;
        }

        // Preflight against the current profile (not the wallet at UI build time).
        // Gender changes remain in the existing explicit gender-switch workflow.
        public static bool TryPlan(PlayerProfile profile, Outfit desired, out CharacterItem[] purchases,
            out long total, out string error)
        {
            purchases = Array.Empty<CharacterItem>(); total = 0; error = null;
            if (profile == null || desired == null || profile.owned == null ||
                desired.Gender != profile.Outfit.Gender)
            { error = "profile.wardrobe.plan.invalid"; return false; }
            var missing = new List<CharacterItem>();
            foreach (var slot in CharacterCatalog.Slots)
            {
                string id = desired.Get(slot);
                if (string.IsNullOrEmpty(id) && !CharacterCatalog.IsRequired(slot)) continue;
                var item = CharacterCatalog.Item(id);
                if (item == null || item.slot != slot || !item.Fits(desired.Gender) || item.price < 0)
                { error = "profile.wardrobe.plan.invalid"; return false; }
                if (!profile.HasClothing(item)) missing.Add(item);
            }
            purchases = missing.ToArray();
            total = purchases.Sum(i => (long)i.price);
            if (total > profile.wallet)
            { error = "profile.wardrobe.plan.funds"; return false; }
            return true;
        }

        // Local in-memory operation only. Caller persists with existing profile
        // storage/cloud mechanism. No partial purchase on preflight rejection.
        public static bool TryApply(PlayerProfile profile, Outfit desired, bool buyMissing, out string error)
        {
            if (!TryPlan(profile, desired, out var purchases, out var total, out error)) return false;
            if (!buyMissing && purchases.Length != 0)
            { error = "profile.wardrobe.plan.ownership"; return false; }
            foreach (var item in purchases)
            {
                profile.owned.Add(item.id);
                Profiles.Record(profile, -item.price, "clothing", item.name);
            }
            profile.wallet -= (int)total;
            profile.outfit = desired.Serialize();
            return true;
        }
    }
}
