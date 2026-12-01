using System;
using System.Collections.Generic;
using System.Linq;

namespace CityHighways.Presentation
{
    // Review metadata only. No path resolution, ownership, or automatic prefab mutation.
    [Serializable]
    public sealed class ProfileScenarioBindingPlan
    {
        public const string LocalPreferenceKey = "CityHighways.ScenarioV2.BindingPlan.v1";
        [Serializable]
        public sealed class Row
        {
            public string gender = CharacterCatalog.Male;
            public string sourceId = "";
            public string catalogId = "";
        }

        public Row[] rows = Array.Empty<Row>();

        public sealed class Audit
        {
            public string[] Issues;
            public string[] MissingMale, MissingFemale;
            public int ValidRows;
            public bool StructurallyValid => Issues.Length == 0;
            public bool Complete => StructurallyValid && MissingMale.Length == 0 && MissingFemale.Length == 0;
        }

        static string Key(string gender, string id) => gender + ":" + id;

        public Audit Inspect()
        {
            var issues = new List<string>();
            var targets = new HashSet<string>(StringComparer.Ordinal);
            var sources = new HashSet<string>(StringComparer.Ordinal);
            int valid = 0;
            var input = rows ?? Array.Empty<Row>();
            for (int i = 0; i < input.Length; i++)
            {
                var row = input[i];
                if (row == null) { issues.Add("Row " + (i + 1) + ": empty row."); continue; }
                if (!ProfileScenarioIntake.TryCheckCatalogMapping(row.sourceId, row.catalogId, row.gender, out var error))
                { issues.Add("Row " + (i + 1) + ": " + error); continue; }
                string target = Key(row.gender, row.catalogId), source = Key(row.gender, row.sourceId);
                if (targets.Contains(target))
                { issues.Add("Row " + (i + 1) + ": duplicate catalog target " + target); continue; }
                // A fitted source is not proof of distinct color/shape variants.
                // Require a separate authored variant contract before reusing one.
                if (sources.Contains(source))
                { issues.Add("Row " + (i + 1) + ": duplicate source for this body " + source); continue; }
                targets.Add(target); sources.Add(source); valid++;
            }
            string[] Missing(string gender) => CharacterCatalog.Slots
                .SelectMany(slot => CharacterCatalog.ItemsIn(slot, gender))
                .Select(item => item.id).Distinct(StringComparer.Ordinal)
                .Where(id => !targets.Contains(Key(gender, id)))
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            return new Audit { Issues = issues.ToArray(), ValidRows = valid,
                MissingMale = Missing(CharacterCatalog.Male), MissingFemale = Missing(CharacterCatalog.Female) };
        }

        public bool TryResolve(string gender, string catalogId, out string sourceId)
        {
            sourceId = null;
            if (!Inspect().StructurallyValid) return false;
            var match = (rows ?? Array.Empty<Row>()).FirstOrDefault(r =>
                r.gender == gender && r.catalogId == catalogId);
            if (match == null) return false;
            sourceId = match.sourceId;
            return true;
        }
    }
}
