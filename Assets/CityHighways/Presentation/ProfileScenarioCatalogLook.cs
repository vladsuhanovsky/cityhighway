using System;
using System.Collections.Generic;
using System.Linq;
using Wear = CityHighways.Presentation.ProfileScenarioIntake.TrialWear;

namespace CityHighways.Presentation
{
    // A diagnostic projection of an existing catalog outfit onto the fitted
    // bank. Does not grant ownership, infer equivalent art or approve a source.
    public static class ProfileScenarioCatalogLook
    {
        public sealed class Selection
        {
            public Wear Wear;
            public Dictionary<string,string> Choices = new Dictionary<string,string>(StringComparer.Ordinal);
        }

        public static string VariantForSource(string sourceId) =>
            sourceId == "B01-v2" ? "B01" : sourceId;

        public static bool TrySourceModule(string sourceId, string gender, out Wear flag, out string group, out string variant)
        {
            flag = Wear.None; group = null; variant = null;
            var entry = ProfileScenarioIntake.Find(sourceId);
            if (entry == null || !entry.Fits(gender)) return false;
            switch (entry.Kind)
            {
                case ProfileScenarioIntake.Slot.Body: return true;
                case ProfileScenarioIntake.Slot.Hair: group = "Hair"; break;
                case ProfileScenarioIntake.Slot.Beard: group = "Beard"; break;
                case ProfileScenarioIntake.Slot.Moustache: group = "Moustache"; break;
                case ProfileScenarioIntake.Slot.Headwear: group = "Hardhat / RW04"; break;
                case ProfileScenarioIntake.Slot.Glasses: group = "Glasses / RW07"; break;
                case ProfileScenarioIntake.Slot.Top: group = "Jacket / RW02"; break;
                case ProfileScenarioIntake.Slot.Bottom: group = "Trousers / RW03"; break;
                case ProfileScenarioIntake.Slot.Footwear: group = "Boots / RW05"; break;
                case ProfileScenarioIntake.Slot.Gloves: group = "Gloves / RW06"; break;
                case ProfileScenarioIntake.Slot.Outer: group = "Vest / RW01"; break;
                default: return false;
            }
            flag = ProfileScenarioIntake.TrialWearForGroup(group);
            if (entry.Kind == ProfileScenarioIntake.Slot.Hair || entry.Kind == ProfileScenarioIntake.Slot.Beard ||
                entry.Kind == ProfileScenarioIntake.Slot.Moustache)
            {
                variant = VariantForSource(sourceId);
                if (Array.IndexOf(ProfileScenarioIntake.HeadVariantIds(group, gender == CharacterCatalog.Female), variant) < 0)
                    return false;
            }
            return flag != Wear.None;
        }

        public static bool TryResolve(ProfileAppearance look, ProfileScenarioBindingPlan plan,
            out Selection selection, out string[] issues)
        {
            selection = null;
            if (look == null || plan == null)
            { issues = new[] { "Select an outfit and save a local binding plan first." }; return false; }
            var audit = plan.Inspect();
            if (!audit.StructurallyValid)
            { issues = audit.Issues; return false; }
            var candidate = new Selection();
            var errors = new List<string>();
            var expectedVisible = Wear.None;
            foreach (var slot in CharacterCatalog.Slots)
            {
                string id = look.EquippedId(slot);
                if (string.IsNullOrEmpty(id))
                {
                    if (CharacterCatalog.IsRequired(slot)) errors.Add("Missing required catalog slot: " + slot);
                    continue;
                }
                var row = (plan.rows ?? Array.Empty<ProfileScenarioBindingPlan.Row>())
                    .FirstOrDefault(r => r.gender == look.Gender && r.catalogId == id);
                if (row == null)
                { errors.Add("Unmapped catalog item: " + id); continue; }
                if (!TrySourceModule(row.sourceId, look.Gender, out var flag, out var group, out var variant))
                { errors.Add("No fitted module: " + row.sourceId); continue; }
                if (flag == Wear.None)
                {
                    if (slot != "body" || look.VisibleId(slot) != id)
                        errors.Add("Body must be a visible mapped base.");
                    continue;
                }
                if ((candidate.Wear & flag) != 0)
                { errors.Add("Multiple items resolve to module: " + group); continue; }
                candidate.Wear |= flag;
                if (variant != null) candidate.Choices[group] = variant;
                if (look.VisibleId(slot) == id) expectedVisible |= flag;
            }
            if (errors.Count == 0 &&
                ProfileScenarioIntake.VisibleTrialWear(candidate.Wear, look.Gender == CharacterCatalog.Female) != expectedVisible)
                errors.Add("Catalog visibility rules do not match fitted module coverage (helmet/hair or vest/jacket).");
            issues = errors.ToArray();
            if (issues.Length != 0) return false;
            selection = candidate;
            return true;
        }
    }
}
