#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using CityHighways.Core;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Single export contract shared by the laboratory and its actual Unity integration fixture.</summary>
    public sealed class BalanceMatrixExport
    {
        public const string Header = "map,scenario,players,variant,first_seed,blocks,completed_blocks,completed_matches,win_share,mean_score,lower95,upper95,interval,report";
        public string DirectoryPath { get; }
        readonly string _summary;

        public BalanceMatrixExport(string directory)
        {
            DirectoryPath = Path.GetFullPath(directory);
            if (Directory.Exists(DirectoryPath))
                throw new IOException("Matrix output already exists: " + DirectoryPath);
            Directory.CreateDirectory(DirectoryPath);
            _summary = Path.Combine(DirectoryPath, "summary.csv");
            File.WriteAllText(_summary, Header + "\n");
        }

        public void Append(BalancePairedReport report, BalanceSmartVariant variant)
        {
            if (report == null || report.options == null) throw new ArgumentNullException(nameof(report));
            var o = report.options;
            if (string.IsNullOrEmpty(o.mapId) || !System.Text.RegularExpressions.Regex.IsMatch(o.mapId, @"\A[A-Za-z0-9_-]+\z") ||
                !Enum.IsDefined(typeof(BalanceSmartVariant), variant) || !Enum.IsDefined(typeof(ScenarioKind), o.scenario) ||
                report.challengerPolicy != "Smart-" + variant)
                throw new ArgumentException("Invalid matrix cell.");
            string fileName = $"{o.mapId}-{o.scenario}-{o.players}-{variant}.json";
            using (var stream = new FileStream(Path.Combine(DirectoryPath, fileName), FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream))
                writer.Write(JsonUtility.ToJson(report, true));
            string interval = !report.hasScoreInterval ? "unavailable" :
                report.scoreLower95 > 0 ? "above-zero" : report.scoreUpper95 < 0 ? "below-zero" : "includes-zero";
            string lower = report.hasScoreInterval ? report.scoreLower95.ToString("R", CultureInfo.InvariantCulture) : "";
            string upper = report.hasScoreInterval ? report.scoreUpper95.ToString("R", CultureInfo.InvariantCulture) : "";
            string share = report.completedBlocks > 0 ? report.meanSmartWinShare.ToString("R", CultureInfo.InvariantCulture) : "";
            string mean = report.completedBlocks > 0 ? report.meanScoreDifference.ToString("R", CultureInfo.InvariantCulture) : "";
            File.AppendAllText(_summary, FormattableString.Invariant(
                $"{o.mapId},{o.scenario},{o.players},{variant},{o.firstSeed},{o.matches},{report.completedBlocks},{report.completedMatches},{share},{mean},{lower},{upper},{interval},{fileName}\n"));
        }
    }
}
#endif
