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
            internal readonly string Name, Owner;
            internal readonly int Rank, Score;

            // Make a fresh ghost for each card. A pending download and a loaded
            // replay belong to that view, never to another open comparison.
            internal readonly Func<Ghost> CreateGhost;

            internal Row(string owner, string name, int rank, int score, Func<Ghost> createGhost)
            {
                Owner = owner;
                Name = name;
                Rank = rank;
                Score = score;
                CreateGhost = createGhost;
            }
        }

        // Keep only identifiers and numbers between refreshes. The old row's
        // factory would retain the old record and could open a superseded replay.
        internal readonly struct Snapshot
        {
            internal readonly string Owner;
            internal readonly int Rank, Score;

            internal Snapshot(Row row)
            {
                Owner = row.Owner;
                Rank = row.Rank;
                Score = row.Score;
            }

            internal string Changes(Row now)
            {
                if (now.Rank == Rank && now.Score == Score) return "";
                long delta = (long)now.Score - Score;
                string points = delta == 0 ? "" : T($" · {delta:+0;-0} pts", $" · {delta:+0;-0} очк.");
                return T($"At opening · #{Rank} · {Score} pts", $"При открытии · #{Rank} · {Score} очк.") + points;
            }
        }

        internal sealed class Selection
        {
            internal readonly Snapshot Original;
            internal Snapshot? Opponent;
            internal int Page;
            internal bool Missing;

            internal Selection(Row row, int page)
            {
                Original = new Snapshot(row);
                Page = page;
            }

            internal int FindOpponent(RecordStandings table)
            {
                if (!Opponent.HasValue) return -1;
                for (int i = 0; i < table.Rows.Count; i++)
                    if (i != table.Index && table.Rows[i].Owner == Opponent.Value.Owner) return i;
                Opponent = null;
                Missing = true;
                return -1;
            }
        }

        // Separate instances for device, friends and club. Neither a rank, a
        // display name in the cloud nor a replay id is stable across updates.
        internal sealed class Memory
        {
            readonly Dictionary<((string, string, int, int), string), Selection> _open =
                new Dictionary<((string, string, int, int), string), Selection>();

            internal void Clear() => _open.Clear();
            internal void Close(RecordStandings table) => _open.Remove(table.Key);
            internal Selection Get(RecordStandings table) =>
                _open.TryGetValue(table.Key, out var saved) ? saved : null;

            internal Selection Open(RecordStandings table) => _open[table.Key] =
                new Selection(table.Rows[table.Index], table.Index / PageSize);

            internal void Refresh(IEnumerable<RecordStandings> tables)
            {
                if (_open.Count == 0) return;
                var removed = _open.Keys.ToList();
                foreach (var table in tables)
                {
                    if (!_open.TryGetValue(table.Key, out var saved)) continue;
                    removed.Remove(table.Key);
                    saved.FindOpponent(table);
                }
                foreach (var key in removed) _open.Remove(key);
            }
        }

        const int PageSize = 5;
        readonly ((string, string, int, int), string) Key;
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

        RecordStandings(Row[] rows, int index, (string, string, int, int) board)
        {
            Key = (board, rows[index].Owner);
            Rows = rows;
            Index = index;
        }

        // LocalLeaders has already validated each scenario and co-op tier.
        internal static Dictionary<Replays.Entry, RecordStandings> Local(IEnumerable<Replays.Entry> leaders, string me = null) =>
            Build(leaders, e => (e.mode, e.mapPath, e.ScenarioId, e.mode == "coop" ? e.coopDifficulty : -1),
                e => e.author?.ToUpperInvariant(), e => e.author, e => e.authorScore,
                e => Ghost.FromEntry(e, string.Equals(e.author, me, StringComparison.OrdinalIgnoreCase)));

        internal static Ghost CloudGhost(SocialCloud.RecordInfo record, bool club, string account) =>
            Ghost.FromRecord(record, !club ? "friend" : RecordFilters.IsMine(record, account) ? "self" : "club");

        internal static Dictionary<SocialCloud.RecordInfo, RecordStandings> Cloud(
            IEnumerable<SocialCloud.RecordInfo> records, bool wins, bool club = false, string account = null) =>
            Build(records.Where(r => SocialReplayMatch.TryRules(r, out _, out _) && (!wins || r.won)),
                r => (r.mode, r.mapPath, r.ruleCode, 0), r => r.playerId, r => r.name, r => r.score,
                r => CloudGhost(r, club, account));

        static Dictionary<TRecord, RecordStandings> Build<TRecord>(IEnumerable<TRecord> source,
            Func<TRecord, (string mode, string path, int rules, int tier)> key,
            Func<TRecord, string> owner, Func<TRecord, string> name, Func<TRecord, int> score,
            Func<TRecord, Ghost> create) where TRecord : class
        {
            var result = new Dictionary<TRecord, RecordStandings>();
            foreach (var group in source.Where(r => !string.IsNullOrWhiteSpace(owner(r))).GroupBy(key))
            {
                if (RecordFilters.MapIndex(group.Key.path) == RecordFilters.Other) continue;
                var best = group.OrderByDescending(score).ThenBy(name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(owner, StringComparer.Ordinal).GroupBy(owner, StringComparer.Ordinal).Select(g => g.First()).ToArray();
                if (best.Length < 2) continue;
                var rows = new Row[best.Length];
                for (int i = 0; i < best.Length; i++)
                {
                    int points = score(best[i]);
                    int rank = i > 0 && rows[i - 1].Score == points ? rows[i - 1].Rank : i + 1;
                    var record = best[i];
                    rows[i] = new Row(owner(record), name(record), rank, points, () => create(record));
                    result.Add(record, new RecordStandings(rows, i, group.Key));
                }
            }
            return result;
        }

        internal void Attach(VisualElement row, string key, Memory memory, Func<bool> current,
            Func<Ghost, string, VisualElement> render)
        {
            var toggle = MenuSkin.Button(T("Compare", "Сравнить"), null, ButtonKind.Secondary, 14);
            toggle.name = "gamepad-record-compare-" + key;
            toggle.style.marginLeft = 8;
            row.Add(toggle);
            VisualElement panel = null;
            void Open(Selection selection)
            {
                panel = Panel(key, selection, current, render);
                row.Add(panel);
                toggle.text = T("Collapse", "Свернуть");
            }
            var saved = memory.Get(this);
            if (saved != null) Open(saved);
            toggle.clicked += () =>
            {
                if (!current()) return;
                if (panel != null)
                {
                    memory.Close(this);
                    panel.RemoveFromHierarchy();
                    panel = null;
                    toggle.text = T("Compare", "Сравнить");
                    return;
                }
                Open(memory.Open(this));
            };
        }

        VisualElement Panel(string key, Selection saved, Func<bool> current, Func<Ghost, string, VisualElement> render)
        {
            const int size = PageSize;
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
            void ShowChanges(VisualElement parent, Snapshot previous, Row now, string suffix)
            {
                string text = previous.Changes(now);
                if (text.Length == 0) return;
                var label = Ui.Text(text, 14, Theme.Gold);
                label.name = id + suffix;
                label.style.whiteSpace = WhiteSpace.Normal;
                parent.Add(label);
            }
            ShowChanges(panel, saved.Original, Rows[Index], "-change");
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
                saved.Page = start / size;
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
            pager.Show(Rows.Count, saved.Page);
            int restored = saved.FindOpponent(this);
            if (restored >= 0)
                ShowRival(restored, list.Q<Button>("gamepad-" + id + "-pick-" + restored) ?? shortcut, false);
            else if (saved.Missing)
            {
                var message = Ui.Text(T("This player is no longer listed. Choose another record.",
                    "Игрока больше нет в таблице. Выберите другой рекорд."), 14, MenuSkin.Muted);
                message.name = id + "-missing";
                message.style.whiteSpace = WhiteSpace.Normal;
                detail.Add(message);
            }
            return panel;

            void Select(int target, Button origin)
            {
                if (!current() || panel.panel == null || !panel.Contains(origin) || !origin.enabledInHierarchy) return;
                saved.Opponent = new Snapshot(Rows[target]);
                saved.Missing = false;
                ShowRival(target, origin, true);
            }

            void ShowRival(int target, Button origin, bool focus)
            {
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
                ShowChanges(detail, saved.Opponent.Value, Rows[target], "-rival-change");
                var close = MenuSkin.Button(T("Back to standings", "К таблице"), () =>
                {
                    if (!current() || !detail.Contains(card)) return;
                    saved.Opponent = null;
                    detail.Clear();
                    var back = panel.Contains(origin) ? origin : shortcut;
                    back.Focus();
                    back.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(back);
                }, ButtonKind.Ghost, 14);
                close.name = "gamepad-" + id + "-close";
                detail.Add(close);
                if (!focus) return;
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
