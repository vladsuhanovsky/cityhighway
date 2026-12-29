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
        // Non-negative values index the live setup catalog. Never use a
        // new-game fallback for a record, even if the old board was retired.
        internal const int Any = -1, Archive = -2, Active = -3, Paris = -4, Berlin = -5, Other = -6;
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

        internal static int MapIndex(string path)
        {
            for (int i = 0; i < GameSetup.Maps.Length; i++)
                if (GameSetup.Maps[i].Path == path) return i;
            if (string.Equals(path, GameSetup.RetiredParis, StringComparison.OrdinalIgnoreCase)) return Paris;
            if (string.Equals(path, GameSetup.RetiredBerlin, StringComparison.OrdinalIgnoreCase)) return Berlin;
            return Other;
        }

        bool MatchesMap(string path)
        {
            if (Map == Any) return true;
            int id = MapIndex(path);
            if (Map == Active) return id >= 0;
            if (Map == Archive) return id == Berlin || id == Paris;
            return id == Map;
        }

        internal static string BoardTitle(string path, string fallback)
        {
            string city = City(path, fallback);
            if (GameSetup.Retired(path)) return city + T(" · Archived map", " · Архивная карта");
            if (MapIndex(path) >= 0) return city;
            return string.IsNullOrWhiteSpace(city) ? T("Unknown map", "Неизвестная карта") : city;
        }

        internal static string City(string path, string fallback) =>
            GameSetup.HistoricalMapTitle(path) ?? fallback ?? "";

        internal bool Matches(SocialCloud.RecordInfo record)
        {
            if (record == null || !MatchesMap(record.mapPath)) return false;
            if (!SocialReplayMatch.TryRules(record, out int scenario, out int difficulty))
                return record.ruleCode == 0 && (Scenario == Any || Scenario == Archive) && Difficulty == Any;
            return (Scenario == Any || Scenario == scenario) && (Difficulty == Any || Difficulty == difficulty);
        }

        internal bool Matches(Replays.Entry entry) =>
            entry != null && MatchesMap(entry.mapPath) &&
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
            // Keep the selected option if a refresh removed its last result.
            // Otherwise a partial response can silently broaden the filter.
            bool mixed = available.Any(id => id >= 0) && available.Any(id => id < 0);
            if (mixed || Map == Active) maps.Add((Active, T("Current maps", "Действующие карты")));
            for (int i = 0; i < GameSetup.Maps.Length; i++)
                if (available.Contains(i) || Map == i) maps.Add((i, GameSetup.Maps[i].DisplayTitle));
            if ((available.Contains(Paris) && available.Contains(Berlin)) || Map == Archive)
                maps.Add((Archive, T("Archived maps", "Архивные карты")));
            if (available.Contains(Berlin) || Map == Berlin)
                maps.Add((Berlin, City(GameSetup.RetiredBerlin, "") + T(" · Archive", " · Архив")));
            if (available.Contains(Paris) || Map == Paris)
                maps.Add((Paris, City(GameSetup.RetiredParis, "") + T(" · Archive", " · Архив")));
            if (available.Contains(Other) || Map == Other)
                maps.Add((Other, T("Other maps", "Другие карты")));
            Add("map", T("Map", "Карта"), maps, Map, value => Map = value, 218);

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
            if (Map == Archive || Map == Berlin || Map == Paris || Map == Other)
            {
                var hint = Ui.Text(T("Replay only. Start a raid from a record on a current map.",
                    "Здесь доступны только повторы. Для рейда выберите рекорд на действующей карте."), 14, Theme.Gold);
                hint.name = "record-replay-only";
                hint.style.flexBasis = Length.Percent(100);
                hint.style.flexShrink = 1;
                hint.style.whiteSpace = WhiteSpace.Normal;
                hint.style.marginBottom = 5;
                row.Add(hint);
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
