using System;
using System.IO;
using UnityEngine;

namespace CityHighways.Presentation
{
    // Product branding is independent of historical save names, Steam tickets and the network protocol.
    public static class GameIdentity
    {
        public const string Title = "ViaTopia";
        internal const string Legacy = "City Highways";
        const string Company = "CityHighways";
        const string StageCompany = "CityHighways Stage";
        const string StageTitle = Title + " Stage";
        public static bool Staging => CloudProfiles.StageId.Length != 0 || SocialCloud.StageId.Length != 0;
        public static string BuildCompany => Staging ? StageCompany : Company;
        public static string BuildProduct => Staging ? StageTitle : Title;

        // A partially applied overlay must never upload a production profile to a rehearsal host.
        internal static bool MatchesKit(string sync, string social, string company, string product)
        {
            if (sync != social) return false;
            if (sync == "") return company != StageCompany && product != StageTitle;
            return LowerHex(sync, 32) && company == StageCompany && product == StageTitle;
        }

        internal static bool LowerHex(string value, int length)
        {
            if (value == null || value.Length != length) return false;
            bool nonzero = false;
            foreach (char c in value)
            {
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
                nonzero |= c != '0';
            }
            return nonzero;
        }

        // A stage ID survives updates. Build stamps bind both source files to one update.
        internal static bool SameBuild(bool staging, string sync, string social)
        {
            if (sync == null || sync != social) return false;
            if (!staging) return sync.Length == 0;
            var parts = sync.Split('.');
            return parts.Length == 3 && LowerHex(parts[0], 24) &&
                LowerHex(parts[1], 24) && LowerHex(parts[2], 24);
        }

        public static bool Ready => MatchesKit(CloudProfiles.StageId, SocialCloud.StageId,
            Application.companyName, Application.productName) &&
            SameBuild(Staging, CloudProfiles.StageBuild, SocialCloud.StageBuild);

        internal static bool Retail(string company, string product) =>
            company == Company && product == Title;

        internal static string ReturnScope => Retail(Application.companyName, Application.productName)
            ? Legacy : Application.productName;

        static string _data;
        public static string DataPath => _data ??= Resolve(Application.persistentDataPath,
            Application.companyName, Application.productName);

        // Choose one whole data set. Never merge histories, copy files or follow an arbitrary path.
        internal static string Resolve(string current, string company, string product)
        {
            if (!Retail(company, product) || string.IsNullOrEmpty(current)) return current;
            string parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent)) return current;
            string old;
            if (Path.GetFileName(current) == Title && Path.GetFileName(parent) == Company)
                old = Path.Combine(parent, Legacy);
            else if (Path.GetFileName(current) == "unity." + Company + "." + Title)
                old = Path.Combine(parent, "unity." + Company + "." + Legacy);
            else return current;
            return HasGameData(old) && !HasGameData(current) ? old : current;
        }

        static bool HasGameData(string root)
        {
            if (!Directory.Exists(root)) return false;
            foreach (string name in new[] { "cityhighways_profiles.json", "cityhighways_save.json", "cityhighways_stats.jsonl" })
                if (File.Exists(Path.Combine(root, name)) || File.Exists(Path.Combine(root, name + ".bak"))) return true;
            foreach (string dir in new[] { "campaign", "magnate", "replays", "profile-backups", "social", "Photos" })
                if (Directory.Exists(Path.Combine(root, dir))) return true;
            return false;
        }
    }
}
