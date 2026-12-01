using System;
using System.Collections.Generic;
using System.Linq;

namespace CityHighways.Presentation
{
    // Structural capacity only. Never chooses a visual equivalence, adds a
    // catalog entry, or interprets a saved draft as an art approval.
    public static class ProfileScenarioCatalogCoverage
    {
        [Serializable]
        public sealed class Item
        {
            public string CatalogId;
            public string MappedSource;
            public string[] CompatibleSources;
        }

        [Serializable]
        public sealed class Slot
        {
            public string Name;
            public Item[] Items;
            public string[] Sources;
            public string[] SourcesWithoutCatalogCandidate;
            public int MaximumMappings;
            public int DraftMappings;
            public int RemainingCapacity;
            public int MinimumGap => Items.Length - MaximumMappings;
        }

        [Serializable]
        public sealed class Body
        {
            public string Gender;
            public Slot[] Slots;
            public bool DefaultOutfitResolves;
            public string[] DefaultOutfitIssues;
            public int CatalogCount => Slots.Sum(s => s.Items.Length);
            public int MaximumMappings => Slots.Sum(s => s.MaximumMappings);
            public int MinimumGap => CatalogCount - MaximumMappings;
            public int DraftMappings => Slots.Sum(s => s.DraftMappings);
        }

        [Serializable]
        public sealed class Report
        {
            public bool DraftValid;
            public string[] DraftIssues;
            public Body[] Bodies;
        }

        // Maximum bipartite matching, rather than counting compatible pairs:
        // each source can represent at most one catalog item per body.
        static int MatchCount(IEnumerable<Item> items, HashSet<string> excluded)
        {
            var owners = new Dictionary<string,Item>(StringComparer.Ordinal);
            bool Augment(Item item, HashSet<string> visited)
            {
                foreach (string source in item.CompatibleSources)
                {
                    if (excluded.Contains(source) || !visited.Add(source)) continue;
                    if (!owners.TryGetValue(source, out var owner) || Augment(owner, visited))
                    { owners[source] = item; return true; }
                }
                return false;
            }
            foreach (var item in items) Augment(item, new HashSet<string>(StringComparer.Ordinal));
            return owners.Count;
        }

        public static Report Inspect(ProfileScenarioBindingPlan plan)
        {
            var audit = plan?.Inspect();
            bool valid = audit != null && audit.StructurallyValid;
            var rows = valid ? plan.rows ?? Array.Empty<ProfileScenarioBindingPlan.Row>() :
                Array.Empty<ProfileScenarioBindingPlan.Row>();
            var result = new Report { DraftValid = valid,
                DraftIssues = audit?.Issues ?? new[] { "No binding draft." } };
            Body InspectBody(string gender)
            {
                var body = new Body { Gender = gender };
                body.Slots = CharacterCatalog.Slots.Select(slot =>
                {
                    var sources = ProfileScenarioIntake.Entries
                        .Where(e => e.Fits(gender) && ProfileScenarioIntake.CatalogSlot(e.Kind) == slot &&
                            ProfileScenarioCatalogLook.TrySourceModule(e.Id, gender, out _, out _, out _))
                        .Select(e => e.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
                    var items = CharacterCatalog.ItemsIn(slot, gender).OrderBy(i => i.id, StringComparer.Ordinal)
                        .Select(i => new Item
                        {
                            CatalogId = i.id,
                            CompatibleSources = sources.Where(id =>
                                ProfileScenarioIntake.TryCheckCatalogCandidate(id, i, gender, out _)).ToArray()
                        }).ToArray();
                    foreach (var item in items)
                    {
                        var row = rows.FirstOrDefault(r => r.gender == gender && r.catalogId == item.CatalogId);
                        if (row != null && item.CompatibleSources.Contains(row.sourceId))
                            item.MappedSource = row.sourceId;
                    }
                    var used = new HashSet<string>(items.Where(i => i.MappedSource != null)
                        .Select(i => i.MappedSource), StringComparer.Ordinal);
                    return new Slot { Name = slot, Items = items, Sources = sources,
                        SourcesWithoutCatalogCandidate = sources.Where(id =>
                            !items.Any(i => i.CompatibleSources.Contains(id))).ToArray(),
                        MaximumMappings = MatchCount(items, new HashSet<string>(StringComparer.Ordinal)),
                        DraftMappings = used.Count,
                        RemainingCapacity = valid ? MatchCount(items.Where(i => i.MappedSource == null), used) : 0 };
                }).ToArray();
                body.DefaultOutfitResolves = ProfileScenarioCatalogLook.TryResolve(
                    ProfileAppearance.FromOutfit(Outfit.DefaultFor(gender)), plan, out _, out var issues);
                body.DefaultOutfitIssues = issues;
                return body;
            }
            result.Bodies = new[] { InspectBody(CharacterCatalog.Male), InspectBody(CharacterCatalog.Female) };
            return result;
        }
    }
}
