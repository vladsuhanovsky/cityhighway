using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // One snapshot per tab and outcome filter. Search, sorting and pagination
    // change the visible records, never the population used to calculate a rank.
    internal sealed class RecordStandings
    {
        internal readonly struct Row
        {
            internal readonly string Name;
            internal readonly int Rank, Score;

            internal Row(string name, int rank, int score)
            {
                Name = name;
                Rank = rank;
                Score = score;
            }
        }

        internal readonly IReadOnlyList<Row> Rows;
        internal readonly int Index;
        internal int Rank => Rows[Index].Rank;
        internal long Gap => (long)Rows[0].Score - Rows[Index].Score;
        // Competition ranking (1, 1, 3) puts the previous distinct score just
        // before the first tied player, regardless of the selected row.
        internal long? NextGap => Rank == 1 ? (long?)null : (long)Rows[Rank - 2].Score - Rows[Index].Score;

        RecordStandings(Row[] rows, int index)
        {
            Rows = rows;
            Index = index;
        }

        // LocalLeaders has already validated each scenario and co-op tier.
        internal static Dictionary<Replays.Entry, RecordStandings> Local(IEnumerable<Replays.Entry> leaders) =>
            Build(leaders, e => (e.mode, e.mapPath, e.ScenarioId, e.mode == "coop" ? e.coopDifficulty : -1),
                e => e.author, e => e.author, e => e.authorScore, StringComparer.OrdinalIgnoreCase);

        internal static Dictionary<SocialCloud.RecordInfo, RecordStandings> Cloud(
            IEnumerable<SocialCloud.RecordInfo> records, bool wins) =>
            Build(records.Where(r => SocialReplayMatch.TryRules(r, out _, out _) && (!wins || r.won)),
                r => (r.mode, r.mapPath, r.ruleCode, 0), r => r.playerId, r => r.name, r => r.score, StringComparer.Ordinal);

        static Dictionary<TRecord, RecordStandings> Build<TRecord>(IEnumerable<TRecord> source,
            Func<TRecord, (string mode, string path, int rules, int tier)> key,
            Func<TRecord, string> owner, Func<TRecord, string> name, Func<TRecord, int> score,
            StringComparer identity) where TRecord : class
        {
            var result = new Dictionary<TRecord, RecordStandings>();
            foreach (var group in source.Where(r => !string.IsNullOrWhiteSpace(owner(r))).GroupBy(key))
            {
                if (RecordFilters.MapIndex(group.Key.path) == RecordFilters.Other) continue;
                var best = group.OrderByDescending(score).ThenBy(name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(owner, identity).GroupBy(owner, identity).Select(g => g.First()).ToArray();
                if (best.Length < 2) continue;
                var rows = new Row[best.Length];
                for (int i = 0; i < best.Length; i++)
                {
                    int points = score(best[i]);
                    int rank = i > 0 && rows[i - 1].Score == points ? rows[i - 1].Rank : i + 1;
                    rows[i] = new Row(name(best[i]), rank, points);
                    result.Add(best[i], new RecordStandings(rows, i));
                }
            }
            return result;
        }

        internal void Attach(VisualElement row, string key, Func<bool> current)
        {
            var toggle = MenuSkin.Button(T("Compare", "Сравнить"), null, ButtonKind.Secondary, 14);
            toggle.name = "gamepad-record-compare-" + key;
            toggle.style.marginLeft = 8;
            row.Add(toggle);
            VisualElement panel = null;
            toggle.clicked += () =>
            {
                if (!current()) return;
                if (panel != null)
                {
                    panel.RemoveFromHierarchy();
                    panel = null;
                    toggle.text = T("Compare", "Сравнить");
                    return;
                }
                panel = Panel(key);
                row.Add(panel);
                toggle.text = T("Collapse", "Свернуть");
            };
        }

        VisualElement Panel(string key)
        {
            const int size = 5;
            string id = "record-standings-" + key;
            var panel = MenuSkin.Card(10);
            panel.name = id;
            panel.style.flexBasis = Length.Percent(100);
            panel.style.minWidth = 0;
            panel.style.marginTop = 8;
            var title = T($"Rank {Rank} of {Rows.Count}", $"Место {Rank} из {Rows.Count}");
            if (Rank == 1)
                title += Rows[1].Rank == 1 ? T(" · Joint lead", " · Делит первое место") : T(" · Leader", " · Лидер");
            else
            {
                title += T($" · {Gap} pts behind the leader", $" · До лидера {Gap} очк.");
                if (NextGap != Gap) title += T($" · {NextGap} pts to next score", $" · До следующего результата {NextGap} очк.");
            }
            var summary = Ui.Text(title, 16, Theme.Gold, true);
            summary.name = id + "-summary";
            summary.style.whiteSpace = WhiteSpace.Normal;
            panel.Add(summary);
            var hint = Ui.Text(T("Best available score per player on this tab with the same map and rules.",
                "Лучший результат каждого игрока на этой вкладке с той же картой и правилами."), 14, MenuSkin.Muted);
            hint.style.whiteSpace = WhiteSpace.Normal;
            panel.Add(hint);
            var list = Ui.Column();
            list.name = id + "-rows";
            panel.Add(list);
            Button jump = null;
            var pager = new MenuPager("gamepad-" + id, size, (start, end) =>
            {
                if (jump != null) jump.text = start == 0 ? T("Selected record", "К записи") : T("Leader", "К лидеру");
                list.Clear();
                for (int i = start; i < end; i++)
                {
                    var item = Rows[i];
                    bool selected = i == Index;
                    var line = Ui.Row();
                    line.style.marginTop = 4;
                    if (selected)
                    {
                        line.name = id + "-selected";
                        line.style.backgroundColor = MenuSkin.Inset;
                    }
                    var place = Ui.Text("#" + item.Rank, 14, selected ? Theme.Gold : MenuSkin.Muted, true);
                    place.style.minWidth = 50;
                    line.Add(place);
                    var player = Ui.Text(string.IsNullOrWhiteSpace(item.Name) ? T("Player", "Игрок") : item.Name,
                        14, selected ? Theme.Gold : Theme.Text, selected);
                    player.enableRichText = false;
                    player.style.whiteSpace = WhiteSpace.Normal;
                    player.style.minWidth = 0;
                    player.style.flexGrow = player.style.flexShrink = 1;
                    line.Add(player);
                    var points = Ui.Text(item.Score.ToString(), 14, selected ? Theme.Gold : Theme.Text, true);
                    points.style.marginLeft = 8;
                    points.style.flexShrink = 0;
                    line.Add(points);
                    list.Add(line);
                }
            });
            panel.Add(pager);
            if (Index >= size)
            {
                jump = MenuSkin.Button(T("Leader", "К лидеру"), null, ButtonKind.Secondary, 14);
                jump.name = "gamepad-" + id + "-jump";
                jump.clicked += () => pager.Show(Rows.Count, pager.Page == 0 ? Index / size : 0);
                panel.Add(jump);
            }
            pager.Show(Rows.Count, Index / size);
            return panel;
        }
    }
}
