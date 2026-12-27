using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // One instance per board. Map identity is the replay path, never the translated
    // display name or a replacement chosen for a new game.
    internal sealed class RecordFilters
    {
        internal const int Any = -1, Archive = -2;
        internal string Mode { get; private set; } = "";
        internal bool Wins;
        internal int Visible = 6;
        internal int Map = Any, Scenario = Any, Difficulty = Any;

        internal void SelectMode(string mode)
        {
            Mode = mode;
            if (mode != "coop") Difficulty = Any;
        }

        internal void Reset()
        {
            SelectMode("");
            Wins = false;
            Visible = 6;
            Map = Scenario = Any;
        }

        internal static bool IsMine(SocialCloud.RecordInfo record, string steamId) =>
            !string.IsNullOrEmpty(steamId) && record?.playerId == steamId;

        static int MapIndex(string path)
        {
            for (int i = 0; i < GameSetup.Maps.Length; i++)
                if (GameSetup.Maps[i].Path == path) return i;
            return Archive;
        }

        internal static string City(string path, string fallback)
        {
            int index = MapIndex(path);
            if (index >= 0) return GameSetup.Maps[index].DisplayTitle;
            if (path == GameSetup.RetiredBerlin) return T("Berlin", "Берлин");
            return fallback ?? "";
        }

        internal bool Matches(SocialCloud.RecordInfo record)
        {
            if (record == null || (Map != Any && MapIndex(record.mapPath) != Map)) return false;
            if (!SocialReplayMatch.TryRules(record, out int scenario, out int difficulty))
                return record.ruleCode == 0 && (Scenario == Any || Scenario == Archive) && Difficulty == Any;
            return (Scenario == Any || Scenario == scenario) && (Difficulty == Any || Difficulty == difficulty);
        }

        internal bool Matches(Replays.Entry entry) =>
            entry != null && (Map == Any || MapIndex(entry.mapPath) == Map) &&
            (Scenario == Any || Scenario == entry.ScenarioId) &&
            (Difficulty == Any || (entry.mode == "coop" && entry.coopDifficulty == Difficulty));

        internal static List<Replays.Entry> LocalLeaders(IEnumerable<Replays.Entry> entries, bool wins)
        {
            // A higher-scoring loss must not hide this player's best victory.
            return ReplayRetention.Leaders(entries.Where(e => e != null && !string.IsNullOrEmpty(e.author) &&
                (e.mode == "classic" || (e.mode == "coop" && e.coopDifficulty >= 0 && e.coopDifficulty <= 2)) &&
                e.ScenarioId >= 0 && e.ScenarioId < Scenarios.All.Count && (!wins || e.won))).ToList();
        }

        internal VisualElement Controls(IEnumerable<string> paths, bool legacy, Action<string, Action> change)
        {
            var row = Ui.Row();
            row.name = "record-rules";
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginBottom = 4;
            int[] available = paths.Select(MapIndex).Distinct().ToArray();
            var maps = new List<(int id, string label)> { (Any, T("All maps", "Все карты")) };
            for (int i = 0; i < GameSetup.Maps.Length; i++)
                if (available.Contains(i) || Map == i) maps.Add((i, GameSetup.Maps[i].DisplayTitle));
            if (available.Contains(Archive) || Map == Archive)
                maps.Add((Archive, T("Other maps", "Другие карты")));
            Add("map", T("Map", "Карта"), maps, Map, value => Map = value, 190);

            var scenarios = new List<(int id, string label)> { (Any, T("All scenarios", "Все сценарии")) };
            for (int i = 0; i < Scenarios.All.Count; i++)
                scenarios.Add((i, ScenarioMenuLocalization.Title((ScenarioKind)i)));
            if (legacy || Scenario == Archive) scenarios.Add((Archive, T("Legacy records", "Архивные рекорды")));
            Add("scenario", T("Scenario", "Сценарий"), scenarios, Scenario, value =>
            {
                Scenario = value;
                if (value == Archive) Difficulty = Any;
            }, 245);

            if (Mode == "coop" && Scenario != Archive)
            {
                var tiers = new List<(int id, string label)> { (Any, T("All difficulties", "Все сложности")) };
                foreach (int i in new[] { 1, 0, 2 }) tiers.Add((i, CoopDifficultyText.Title(i)));
                Add("difficulty", T("Difficulty", "Сложность"), tiers, Difficulty, value => Difficulty = value, 190);
            }
            return row;

            void Add(string key, string title, List<(int id, string label)> options, int selected, Action<int> set, int width)
            {
                int index = options.FindIndex(o => o.id == selected);
                var cell = Ui.Row();
                cell.style.flexBasis = width;
                cell.style.flexGrow = 1;
                cell.style.flexShrink = 1;
                cell.style.marginRight = cell.style.marginBottom = 5;
                void Step(string suffix, string caption, int direction, bool center)
                {
                    string id = "gamepad-record-" + key + suffix;
                    int target = (index + direction + options.Count) % options.Count;
                    var button = MenuSkin.Button(caption, () => change(id, () => set(options[target].id)),
                        center && selected != Any ? ButtonKind.Primary : ButtonKind.Secondary, center ? 14 : 19);
                    button.name = id;
                    button.tooltip = title + " · " + options[target].label;
                    button.style.minHeight = 34;
                    if (center)
                    {
                        button.style.flexGrow = 1;
                        button.style.flexShrink = 1;
                        button.style.minWidth = 0;
                        button.style.whiteSpace = WhiteSpace.Normal;
                        button.style.height = StyleKeyword.Auto;
                        button.style.marginLeft = button.style.marginRight = 2;
                    }
                    else button.style.width = 34;
                    cell.Add(button);
                }
                Step("-prev", "‹", -1, false);
                Step("", options[index].label, 1, true);
                Step("-next", "›", 1, false);
                row.Add(cell);
            }
        }
    }
}
