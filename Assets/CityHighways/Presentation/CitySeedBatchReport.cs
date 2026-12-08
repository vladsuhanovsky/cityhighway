using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using CityHighways.Core;

namespace CityHighways.Presentation
{
    [Serializable]
    public sealed class CitySeedBatchRow
    {
        public int requestedSeed, actualSeed, warnings, locations, roads, hubs, attemptCount;
        public bool generated, passed;
        public long milliseconds;
        public string cityName, reportPath;
        public string[] issues, warningCodes;
    }

    [Serializable]
    public sealed class CitySeedBatchReport
    {
        internal const int LegacyCustomSchema = 3, RiverCustomSchema = 4;
        public int schema = 1;
        public int firstSeed, requestedCount;
        public bool include3D;
        public string utc, unityVersion, generationProfile;
        // Unity inline class serialization does not reliably preserve null.
        // An empty array represents fixed layouts; custom schema has one entry.
        public CityDiagnosticSettings[] customParameters = Array.Empty<CityDiagnosticSettings>();
        public CityDiagnosticSettings customSettings
        {
            get => customParameters != null && customParameters.Length == 1 ? customParameters[0] : null;
            set => customParameters = value == null ? Array.Empty<CityDiagnosticSettings>() : new[]{value};
        }
        public string ProfileId => schema == 1 ? "standard" : generationProfile;
        public string LayoutDescription => ProfileId + (customSettings == null ? "" : " · " + customSettings.Describe());
        public bool SameLayout(CitySeedBatchReport other) => other != null &&
            ProfileId == other.ProfileId && (customSettings == null ? other.customSettings == null :
                customSettings.SameParameters(other.customSettings));
        public int Generated => rows.Count(r => r.generated);
        public int FirstAttemptAccepted => rows.Count(r => r.generated && r.attemptCount == 1);
        public int TotalAttempts => rows.Sum(r => r.attemptCount);
        public bool HasAttemptCounts => schema == 2 || IsCustomSchema;
        internal bool IsCustomSchema => schema == LegacyCustomSchema || schema == RiverCustomSchema;
        internal bool HasValidCustomLayout => IsCustomSchema && customSettings != null &&
            customSettings.TryValidate(out _) && generationProfile == customSettings.GenerationProfile &&
            (schema == RiverCustomSchema) == customSettings.UsesRiverSettings;
        public List<CitySeedBatchRow> rows = new List<CitySeedBatchRow>();
        public int Completed => rows.Count;
        public int Failed => rows.Count(r => !r.passed);
        public int Warned => rows.Count(r => r.warnings > 0);
        public int Fallback => rows.Count(r => r.generated && r.requestedSeed != r.actualSeed);
        public bool Complete => Completed == requestedCount;

        public (string Code, int SeedCount)[] WarningSeedCounts() =>
            rows.SelectMany(row => row.warningCodes ?? Array.Empty<string>())
                .GroupBy(code => code,StringComparer.Ordinal)
                .OrderBy(group => group.Key,StringComparer.Ordinal)
                .Select(group => (group.Key,group.Count())).ToArray();

        public IEnumerable<CitySeedBatchRow> FilterRowsByWarning(string code) =>
            string.IsNullOrEmpty(code) ? rows :
                rows.Where(row => Array.IndexOf(row.warningCodes ?? Array.Empty<string>(),code) >= 0);

        public static CitySeedBatchReport Begin(int first, int count, bool include3D)
        {
            if (!CitySeedBatch.IsValid(first, count)) throw new ArgumentOutOfRangeException(nameof(count));
            return new CitySeedBatchReport { firstSeed = first, requestedCount = count, include3D = include3D,
                utc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion };
        }

        public static CitySeedBatchReport Begin(int first, int count, bool include3D, CityDiagnosticLayout preset)
        {
            var batch = Begin(first,count,include3D);
            batch.schema = 2;
            batch.generationProfile = CityGenerator.DiagnosticProfileId(preset);
            return batch;
        }

        public static CitySeedBatchReport BeginCustom(int first, int count, bool include3D, CityDiagnosticSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            var snapshot = settings.Copy();
            if (!snapshot.TryValidate(out var error)) throw new ArgumentException(error,nameof(settings));
            var batch = Begin(first,count,include3D);
            batch.schema = snapshot.UsesRiverSettings ? RiverCustomSchema : LegacyCustomSchema;
            batch.generationProfile = snapshot.GenerationProfile;
            batch.customSettings = snapshot;
            return batch;
        }

        // Reproduce requested seed and exact archived configuration, not the current GUI.
        public CitySeedReport RunSeed(int requested)
        {
            if ((long)requested < firstSeed || (long)requested >= (long)firstSeed + requestedCount)
                throw new ArgumentOutOfRangeException(nameof(requested));
            if (HasValidCustomLayout)
                return CitySeedDiagnostics.RunCustom(requested,customSettings,include3D);
            if ((schema == 1 || schema == 2) && customSettings == null &&
                CityGenerator.TryDiagnosticProfile(ProfileId,out var preset))
                return CitySeedDiagnostics.RunPreset(requested,preset,include3D);
            throw new InvalidOperationException("Unsupported batch layout.");
        }

        public void Add(CitySeedReport report, string reportPath)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            if (Complete || report.requestedSeed != (long)firstSeed + Completed)
                throw new InvalidOperationException("Unexpected seed or completed batch.");
            if ((HasAttemptCounts ? report.generationProfile != generationProfile :
                !string.IsNullOrEmpty(report.generationProfile) && report.generationProfile != "standard") ||
                (IsCustomSchema ? !HasValidCustomLayout || !customSettings.SameParameters(report.customSettings) :
                    report.customSettings != null))
                throw new InvalidOperationException("Unexpected generation profile or custom settings.");
            int attempts = HasAttemptCounts ? report.attempts?.Length ?? 0 : 0;
            if (HasAttemptCounts && (attempts > CityGenerator.StandardAttemptLimit ||
                (report.generated && (attempts == 0 ||
                    report.actualSeed != unchecked(report.requestedSeed + (attempts-1)*CityGenerator.AttemptSeedStride)))))
                throw new InvalidOperationException("Invalid generation attempt count or accepted seed.");
            var warnings = report.layout3D?.warnings ?? Array.Empty<City3DLayoutIssue>();
            rows.Add(new CitySeedBatchRow
            {
                requestedSeed = report.requestedSeed, actualSeed = report.actualSeed, generated = report.generated,
                attemptCount = attempts,
                passed = report.Passed, cityName = report.cityName, milliseconds = report.milliseconds,
                locations = report.locations?.Length ?? 0, roads = report.roads?.Length ?? 0,
                hubs = report.hubs?.Length ?? 0, warnings = warnings.Length, reportPath = reportPath,
                issues = (report.issues ?? Array.Empty<string>()).ToArray(),
                warningCodes = warnings.Select(w => w.code).Distinct().OrderBy(w => w, StringComparer.Ordinal).ToArray()
            });
        }

        public string Write(string directory)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "city-batch-" + firstSeed + "-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, JsonUtility.ToJson(this, true), new UTF8Encoding(false));
            return path;
        }
    }
}
