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

            // Make a fresh ghost for each card. A pending download and a loaded
            // replay belong to that view, never to another open comparison.
            internal readonly Func<Ghost> CreateGhost;

            internal Row(string name, int rank, int score, Func<Ghost> createGhost)
            {
                Name = name;
                Rank = rank;
                Score = score;
                CreateGhost = createGhost;
            }
        }

        internal readonly IReadOnlyList<Row> Rows;
        internal readonly int Index;
        internal int Rank => Rows[Index].Rank;
        internal long Gap => (long)Rows[0].Score - Rows[Index].Score;
        // Competition ranking (1, 1, 3) puts the previous distinct score just
        // before the first tied player, regardless of the selected row.
        internal long? NextGap => Rank == 1 ? (long?)null : (long)Rows[Rank - 2].Score - Rows[Index].Score;

        // The first player at the next higher score. A leader can compare
        // with another joint leader or the first runner-up instead.
        internal int RivalIndex => Rank > 1 ? Rows[Rank - 2].Rank - 1 : Index == 0 ? 1 : 0;
        internal long Difference(int index) => (long)Rows[index].Score - Rows[Index].Score;

        RecordStandings(Row[] rows, int index)
        {
            Rows = rows;
            Index = index;
        }

        // LocalLeaders has already validated each scenario and co-op tier.
        internal static Dictionary<Replays.Entry, RecordStandings> Local(IEnumerable<Replays.Entry> leaders, string me = null) =>
            Build(leaders, e => (e.mode, e.mapPath, e.ScenarioId, e.mode == "coop" ? e.coopDifficulty : -1),
                e => e.author, e => e.author, e => e.authorScore, StringComparer.OrdinalIgnoreCase,
                e => Ghost.FromEntry(e, string.Equals(e.author, me, StringComparison.OrdinalIgnoreCase)));

        internal static Ghost CloudGhost(SocialCloud.RecordInfo record, bool club, string account) =>
            Ghost.FromRecord(record, !club ? "friend" : RecordFilters.IsMine(record, account) ? "self" : "club");

        internal static Dictionary<SocialCloud.RecordInfo, RecordStandings> Cloud(
            IEnumerable<SocialCloud.RecordInfo> records, bool wins, bool club = false, string account = null) =>
            Build(records.Where(r => SocialReplayMatch.TryRules(r, out _, out _) && (!wins || r.won)),
                r => (r.mode, r.mapPath, r.ruleCode, 0), r => r.playerId, r => r.name, r => r.score, StringComparer.Ordinal,
                r => CloudGhost(r, club, account));

        static Dictionary<TRecord, RecordStandings> Build<TRecord>(IEnumerable<TRecord> source,
            Func<TRecord, (string mode, string path, int rules, int tier)> key,
            Func<TRecord, string> owner, Func<TRecord, string> name, Func<TRecord, int> score,
            StringComparer identity, Func<TRecord, Ghost> create) where TRecord : class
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
                    var record = best[i];
                    rows[i] = new Row(name(record), rank, points, () => create(record));
                    result.Add(best[i], new RecordStandings(rows, i));
                }
            }
            return result;
        }

        internal void Attach(VisualElement row, string key, Func<bool> current,
            Func<Ghost, string, VisualElement> render)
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
                panel = Panel(key, current, render);
                row.Add(panel);
                toggle.text = T("Collapse", "Свернуть");
            };
        }

        VisualElement Panel(string key, Func<bool> current, Func<Ghost, string, VisualElement> render)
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
            var shortcut = MenuSkin.Button(Rank > 1 ? T("Next higher score", "Ближайший результат выше") :
                Rows[RivalIndex].Rank == 1 ? T("Joint leader", "Другой лидер") : T("Runner-up", "Второе место"),
                null, ButtonKind.Secondary, 14);
            shortcut.name = "gamepad-" + id + "-rival";
            shortcut.style.marginTop = 6;
            shortcut.style.whiteSpace = WhiteSpace.Normal;
            panel.Add(shortcut);
            var detail = Ui.Column();
            detail.name = id + "-detail";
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
                    if (!selected)
                    {
                        int target = i;
                        var pick = MenuSkin.Button(T("Select", "Выбрать"), null, ButtonKind.Secondary, 13);
                        pick.name = "gamepad-" + id + "-pick-" + target;
                        pick.style.marginLeft = 8;
                        pick.style.flexShrink = 0;
                        pick.clicked += () => Select(target, pick);
                        line.Add(pick);
                    }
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
            panel.Add(detail);
            shortcut.clicked += () => Select(RivalIndex, shortcut);
            pager.Show(Rows.Count, Index / size);
            return panel;

            void Select(int target, Button origin)
            {
                if (!current() || panel.panel == null || !panel.Contains(origin) || !origin.enabledInHierarchy) return;
                var rival = Rows[target].CreateGhost();
                long delta = Difference(target);
                string gap = delta == 0 ? T("Equal scores", "Очки поровну") :
                    delta > 0 ? T($"Ahead by {delta} pts", $"Впереди на {delta} очк.") :
                    T($"Behind by {-delta} pts", $"Позади на {-delta} очк.");
                string outcome = rival.Won ? T("Win", "Победа") : T("Loss", "Поражение");
                string caption = $"#{Rows[target].Rank} · {gap} · {outcome}";
                if (rival.Seats > 0) caption += T($" · {rival.Seats} players", $" · Игроков {rival.Seats}");
                detail.Clear();
                var reference = Rows[Index];
                var baseline = Ui.Text(T($"Compared with {reference.Name} · {reference.Score} pts",
                    $"Сравнение с {reference.Name} · {reference.Score} очк."), 14, Theme.Gold, true);
                baseline.enableRichText = false;
                baseline.style.whiteSpace = WhiteSpace.Normal;
                baseline.style.marginTop = 6;
                detail.Add(baseline);
                var card = render(rival, caption);
                detail.Add(card);
                var close = MenuSkin.Button(T("Back to standings", "К таблице"), () =>
                {
                    if (!current() || !detail.Contains(card)) return;
                    detail.Clear();
                    var back = panel.Contains(origin) ? origin : shortcut;
                    back.Focus();
                    back.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(back);
                }, ButtonKind.Ghost, 14);
                close.name = "gamepad-" + id + "-close";
                detail.Add(close);
                var watch = card.Q<Button>();
                watch?.Focus();
                detail.schedule.Execute(() =>
                {
                    if (current() && detail.Contains(card) && watch != null && panel.panel?.focusController?.focusedElement == watch)
                        detail.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(detail);
                });
            }
        }
    }
}
