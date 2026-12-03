using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CityHighways.Presentation
{
    public enum WardrobeFilter { All, Owned, Affordable, Unowned }
    public enum WardrobeSort { Recommended, PriceAscending, PriceDescending, Name }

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

        static readonly string[] GroupOrder = { "appearance", "head", "clothing", "accessories" };

        public static string[] AvailableGroups(IEnumerable<string> slots)
        {
            var known = (slots ?? Enumerable.Empty<string>()).Where(CharacterCatalog.IsKnownSlot)
                .Select(Group).ToArray();
            return GroupOrder.Where(known.Contains).ToArray();
        }

        public static string ResolveGroupSlot(IEnumerable<string> slots, string group, string current)
        {
            var choices = (slots ?? Enumerable.Empty<string>()).Where(CharacterCatalog.IsKnownSlot)
                .Where(slot => group == null || Group(slot) == group).ToArray();
            return choices.Contains(current) ? current : choices.FirstOrDefault();
        }

        // Threshold uses the configurable sidebar size, plus a two-tile
        // catalog and breathing room. Unknown geometry retains wide layout.
        public static bool UseStackedLayout(float width, float sidebar)
        {
            if (float.IsNaN(width) || float.IsInfinity(width) || width <= 0f ||
                float.IsNaN(sidebar) || float.IsInfinity(sidebar)) return false;
            return width < Mathf.Max(258f, sidebar) + 360f;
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

        public const int SearchLimit = 64;

        public static string NormalizeSearch(string value)
        {
            value = value ?? "";
            return value.Substring(0, Math.Min(value.Length, SearchLimit)).Trim();
        }

        public static bool MatchesSearch(CharacterItem item, string query)
        {
            if (item == null) return false;
            query = NormalizeSearch(query);
            if (query.Length == 0) return true;
            var tokens = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string id = item.id ?? "", source = item.name ?? "", localized = item.DisplayName ?? "";
            return tokens.All(token => id.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 ||
                source.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 ||
                localized.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // Sorting is independent of ownership filtering and has a stable ID tie-break.
        public static CharacterItem[] SortItems(IEnumerable<CharacterItem> items, WardrobeSort sort,
            string selectedId, string equippedId)
        {
            var valid = (items ?? Enumerable.Empty<CharacterItem>()).Where(i => i != null);
            IOrderedEnumerable<CharacterItem> ordered;
            switch (sort)
            {
                case WardrobeSort.PriceAscending: ordered = valid.OrderBy(i => i.price); break;
                case WardrobeSort.PriceDescending: ordered = valid.OrderByDescending(i => i.price); break;
                case WardrobeSort.Name: ordered = valid.OrderBy(i => i.DisplayName ?? "", StringComparer.OrdinalIgnoreCase); break;
                default:
                    ordered = valid.OrderBy(i => i.id == selectedId ? 0 : i.id == equippedId ? 1 : 2)
                        .ThenBy(i => i.Level).ThenBy(i => i.price);
                    break;
            }
            return ordered.ThenBy(i => i.id ?? "", StringComparer.Ordinal).ToArray();
        }

        // Count compatible catalog items, not the optional unequipped tile.
        public static (int owned, int total) SlotProgress(PlayerProfile profile, string slot, string gender)
        {
            if (profile?.owned == null || !CharacterCatalog.IsKnownSlot(slot) ||
                (gender != CharacterCatalog.Male && gender != CharacterCatalog.Female)) return (0, 0);
            var items = CharacterCatalog.ItemsIn(slot, gender).ToArray();
            return (items.Count(profile.HasClothing), items.Length);
        }

        // Preview a single compatible catalog choice without modifying ownership
        // or silently resetting the rest of the outfit.
        public static bool TryPreviewSlot(Outfit current, string slot, string id, out Outfit candidate)
        {
            candidate = null;
            if (current == null || !CharacterCatalog.IsKnownSlot(slot)) return false;
            id = id ?? "";
            if (id.Length == 0)
            {
                if (CharacterCatalog.IsRequired(slot)) return false;
            }
            else
            {
                var item = CharacterCatalog.Item(id);
                if (item == null || item.slot != slot || !item.Fits(current.Gender)) return false;
            }
            var next = current.With(slot, id);
            if (next.Gender != current.Gender || next.Get(slot) != id ||
                CharacterCatalog.Slots.Any(s => s != slot && next.Get(s) != current.Get(s))) return false;
            candidate = next;
            return true;
        }

        // Coverage changes only for the same still-selected item, not for items
        // replaced by the user. Uses the existing catalog visibility policy.
        public static string[] CoverageChangedSlots(Outfit before, Outfit after, bool nowHidden)
        {
            if (before == null || after == null || before.Gender != after.Gender) return Array.Empty<string>();
            return CharacterCatalog.Slots.Where(slot => !string.IsNullOrEmpty(before.Get(slot)) &&
                before.Get(slot) == after.Get(slot) &&
                (before.HiddenBy(slot) != null) != (after.HiddenBy(slot) != null) &&
                (after.HiddenBy(slot) != null) == nowHidden).ToArray();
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

        public const int PresetCount = 3;

        // Local preference keys use the existing stable owner identity, not
        // display names. An explicit save may initialize that identity.
        public static bool TryPresetKey(string owner, string gender, int index, out string key)
        {
            key = null;
            if (!CampaignStorage.ValidOwner(owner) ||
                (gender != CharacterCatalog.Male && gender != CharacterCatalog.Female) ||
                index < 0 || index >= PresetCount) return false;
            key = "CityHighways.WardrobePreset.v1." + owner + "." + gender + "." + index;
            return true;
        }

        // Outfit.Parse repairs missing and unknown items; a saved preset must
        // instead be rejected if its exact catalog snapshot is no longer valid.
        public static bool TryDecodePreset(string serialized, string gender, out Outfit outfit)
        {
            outfit = null;
            if (string.IsNullOrEmpty(serialized) || serialized.Length > 8192 ||
                (gender != CharacterCatalog.Male && gender != CharacterCatalog.Female)) return false;
            var parsed = Outfit.Parse(serialized);
            if (parsed.Gender != gender || parsed.Serialize() != serialized) return false;
            foreach (string slot in CharacterCatalog.Slots)
            {
                string id = parsed.Get(slot);
                if (string.IsNullOrEmpty(id) && !CharacterCatalog.IsRequired(slot)) continue;
                var item = CharacterCatalog.Item(id);
                if (item == null || item.slot != slot || !item.Fits(gender) || item.price < 0) return false;
            }
            outfit = parsed;
            return true;
        }

        public static bool TryReadPreset(string owner, string gender, int index, out Outfit outfit)
        {
            outfit = null;
            return TryPresetKey(owner, gender, index, out var key) &&
                TryDecodePreset(PlayerPrefs.GetString(key, ""), gender, out outfit);
        }

        // Stores cosmetic intent only. Ownership, wallet and equipped outfit
        // are never touched here. Loading also never applies the saved outfit.
        public static bool TryStorePreset(string owner, string gender, int index, Outfit outfit)
        {
            if (outfit == null || !TryPresetKey(owner, gender, index, out var key) ||
                !TryDecodePreset(outfit.Serialize(), gender, out _)) return false;
            try
            {
                PlayerPrefs.SetString(key, outfit.Serialize());
                PlayerPrefs.Save();
                return true;
            }
            catch (Exception ex) { Debug.LogWarning("Wardrobe preset save: " + ex.Message); return false; }
        }

        public static bool TryClearPreset(string owner, string gender, int index)
        {
            if (!TryPresetKey(owner, gender, index, out var key)) return false;
            try
            {
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
                return true;
            }
            catch (Exception ex) { Debug.LogWarning("Wardrobe preset clear: " + ex.Message); return false; }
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
