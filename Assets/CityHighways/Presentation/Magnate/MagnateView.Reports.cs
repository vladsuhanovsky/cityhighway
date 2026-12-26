using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class MagnateView
    {
        enum ReportTab { Companies, Trips, Roads }

        sealed class ReportSelection
        {
            public int Round;
            public ReportTab Tab;
            public int Company = -1;
            public bool Incidents;
            public string Highlight;
            public CargoKind? Cargo;
            public string Road;
            public bool Overview;
            public TruckHistory History;
            public readonly OverviewSelection Scope = new OverviewSelection();
        }

        ReportSelection _report;
        static string Signed(int value) => value.ToString("+0;-0;0");

        RoundReport FindReport(int round)
        {
            // The simulation finishes before the trucks finish moving on screen.
            var reports = _game.Reports;
            for (int i = reports.Count - 1; i >= 0; --i)
                if (reports[i] != _animating && (round == 0 || reports[i].Round == round))
                    return reports[i];
            return null;
        }

        void OpenRoundReport()
        {
            if (_popupKind != "log" || _resultsShown || _awaitingHandoff) return;
            var report = FindReport(_journalRound) ?? FindReport(0);
            if (report == null) return;
            _report = new ReportSelection { Round = report.Round };
            _preview = null;
            ClearMapTooltip();
            OpenPopup("report", TopSection);
        }

        void FillRoundReport()
        {
            void Back()
            {
                if (_popupKind == "report") OpenPopup("log", TopSection);
            }
            var back = MenuSkin.Button(En ? "← Log" : "← Журнал", Back, ButtonKind.Ghost, 13);
            back.name = "gamepad-report-back";
            Ui.MarkBack(back, Back);
            back.style.alignSelf = Align.FlexStart;
            _popupBody.Add(Pad(BuildReport(_report, true, back)));
        }

        void AddResultsReports(VisualElement body, VisualElement board)
        {
            if (_game.Reports.Count == 0) return;
            var state = new ReportSelection { Round = _game.Reports.Last().Round };
            var history = Ui.Column();
            bool expanded = false;
            var button = MenuSkin.Button("", null, ButtonKind.Secondary, 14);
            button.name = "gamepad-results-history";
            button.style.marginTop = 8;
            button.style.marginBottom = 5;
            void Toggle()
            {
                if (expanded && history.childCount == 0) history.Add(BuildReport(state, false));
                if (!expanded && state.History != null) history.Clear();
                Ui.Show(board, !expanded);
                Ui.Show(history, expanded);
                button.text = expanded ? (En ? "← Standings" : "← Итоги компаний")
                    : (En ? "Round reports  ›" : "Отчёты по раундам  ›");
            }
            button.clicked += () => { expanded = !expanded; Toggle(); };
            body.Insert(body.IndexOf(board), button);
            body.Add(history);
            Toggle();
        }

        static VisualElement ReportCard(Color accent)
        {
            var box = MenuSkin.Card(9);
            box.style.marginTop = 6;
            box.style.borderLeftColor = accent;
            box.style.borderLeftWidth = 3;
            box.style.backgroundColor = MenuSkin.Inset;
            return box;
        }

        static Button ReportButton(string name, string text, Action clicked)
        {
            var button = MenuSkin.Button(text, clicked, ButtonKind.Secondary, 13);
            button.name = "gamepad-report-" + name;
            button.style.flexGrow = 1;
            button.style.marginRight = 3;
            button.style.marginTop = 4;
            return button;
        }

        VisualElement BuildReport(ReportSelection state, bool onMap, Button back = null)
        {
            var host = Ui.Column();
            var root = Ui.Column();
            root.name = "magnate-round-report";
            host.Add(root);
            var rounds = _game.Reports.Where(r => r != _animating).ToList();
            int index = rounds.FindIndex(r => r.Round == state.Round);
            if (index < 0) return root;
            var switches = Ui.Row();
            if (back != null)
            {
                back.style.marginTop = 4;
                back.style.marginRight = 5;
                switches.Add(back);
            }
            var toggle = ReportButton("overview", "", null);
            switches.Add(toggle);
            root.Add(switches);
            var overview = Ui.Column();
            root.Add(overview);
            var navigation = Ui.Row();
            var tabs = Ui.Row();
            tabs.style.flexWrap = Wrap.Wrap;
            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            var rows = Ui.Column();
            var summary = ReportText("", Theme.TextDim);
            summary.style.marginTop = 6;
            root.Add(navigation);
            root.Add(tabs);
            root.Add(summary);
            root.Add(filters);
            root.Add(rows);
            var choices = new List<(ReportTab key, Button button)>();
            Button older = null, latest = null, newer = null, company = null, incidents = null;
            var detail = ReportButton("clear-detail", "", null);
            toggle.clicked += () =>
            {
                state.Overview = !state.Overview;
                RefreshReport();
                ScrollToControls();
            };
            older = ReportButton("earlier", "‹", () => ChangeRound(-1));
            latest = ReportButton("latest", "", () => ChangeRound(rounds.Count - 1 - index));
            newer = ReportButton("later", "›", () => ChangeRound(1));
            latest.tooltip = En ? "Jump to latest round" : "Перейти к последнему раунду";
            latest.style.flexGrow = 4;
            navigation.Add(older);
            navigation.Add(latest);
            navigation.Add(newer);
            foreach (ReportTab tab in Enum.GetValues(typeof(ReportTab)))
            {
                string caption = tab == ReportTab.Companies ? (En ? "Scores" : "Счёт") :
                    tab == ReportTab.Trips ? (En ? "Trucks" : "Фуры") : (En ? "Roads" : "Дороги");
                var choice = ReportButton(tab.ToString(), caption, () =>
                {
                    if (state.Tab != tab) ClearDetail();
                    state.Tab = tab;
                    RefreshReport();
                });
                tabs.Add(choice);
                choices.Add((tab, choice));
            }
            company = ReportButton("company", "", () =>
            {
                state.Company = state.Company + 1 == _game.Players.Count ? -1 : state.Company + 1;
                RefreshReport();
            });
            company.style.maxWidth = Length.Percent(100);
            company.style.whiteSpace = WhiteSpace.Normal;
            company.enableRichText = false;
            incidents = ReportButton("incidents", "", () =>
            {
                state.Incidents = !state.Incidents;
                RefreshReport();
            });
            filters.Add(company);
            filters.Add(incidents);
            detail.clicked += () =>
            {
                ClearDetail();
                RefreshReport();
                if (_gamepadFocusActive) latest.Focus();
            };
            detail.style.whiteSpace = WhiteSpace.Normal;
            detail.style.maxWidth = Length.Percent(100);
            filters.Add(detail);

            void ClearDetail()
            {
                state.Road = null;
                state.Cargo = null;
            }

            void ScrollToControls()
            {
                if (onMap) _popupScroll.scrollOffset = Vector2.zero;
                else root.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(toggle);
                if (_gamepadFocusActive) toggle.Focus();
            }

            void Inspect(int round, ReportTab tab, int owner, CargoKind? cargo, string road)
            {
                index = rounds.FindIndex(r => r.Round == round);
                state.Round = round;
                state.Tab = tab;
                state.Company = owner;
                state.Incidents = false;
                state.Cargo = cargo;
                state.Road = road;
                state.Overview = false;
                RefreshReport();
                ScrollToControls();
            }

            void ChangeRound(int delta)
            {
                ClearDetail();
                index = Mathf.Clamp(index + delta, 0, rounds.Count - 1);
                state.Round = rounds[index].Round;
                RefreshReport();
                if (onMap) _popupScroll.scrollOffset = Vector2.zero;
                if (_gamepadFocusActive && (!older.enabledSelf || !newer.enabledSelf)) latest.Focus();
            }

            void RefreshReport()
            {
                var report = rounds[index];
                state.Highlight = onMap && !state.Overview && state.Road != null ? "road-" + state.Road : null;
                toggle.text = state.Overview ? (En ? "← Round report" : "← Отчёт за раунд")
                    : (En ? "Match overview  ›" : "Обзор партии  ›");
                if (onMap) _popupTitle.text = state.Overview ? (En ? "Match overview" : "Обзор партии")
                    : (En ? "Round report" : "Отчёт за раунд");
                Ui.Show(overview, state.Overview);
                Ui.Show(navigation, !state.Overview);
                Ui.Show(tabs, !state.Overview);
                Ui.Show(summary, !state.Overview);
                Ui.Show(filters, !state.Overview);
                rows.Clear();
                overview.Clear();
                if (state.Overview)
                    overview.Add(BuildOverview(rounds, state.Scope, Inspect));
                else
                    FillDetail(report);
                if (onMap && root.panel != null)
                {
                    RefreshHighlights();
                    _map.Repaint();
                }
            }

            void ShowHistory(TruckHistory history)
            {
                var scroll = onMap ? _popupScroll : host.GetFirstAncestorOfType<ScrollView>();
                var offset = scroll?.scrollOffset ?? Vector2.zero;
                state.History = history;
                host.Clear();
                void BackToTrips()
                {
                    if (state.History != history || host.panel == null) return;
                    state.History = null;
                    host.Clear();
                    host.Add(root);
                    if (onMap)
                    {
                        _popupTitle.text = En ? "Round report" : "Отчёт за раунд";
                        RefreshHighlights();
                        _map.Repaint();
                    }
                    root.schedule.Execute(() =>
                    {
                        var container = root.GetFirstAncestorOfType<ScrollView>();
                        if (container != null) container.scrollOffset = offset;
                        if (_gamepadFocusActive)
                            root.Q<Button>("gamepad-report-history-" + history.Move.Truck)?.Focus();
                    });
                }
                if (onMap) _popupTitle.text = En ? "Truck history" : "История фуры";
                var panel = HistoryPanel(history, onMap, BackToTrips);
                host.Add(panel);
                panel.schedule.Execute(() =>
                {
                    if (onMap) _popupScroll.scrollOffset = Vector2.zero;
                    else panel.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(panel.Q("gamepad-report-return"));
                    if (_gamepadFocusActive) panel.Q<Button>("gamepad-report-return").Focus();
                });
            }

            void FillDetail(RoundReport report)
            {
                Ui.Show(detail, state.Cargo.HasValue || state.Road != null);
                detail.text = state.Cargo.HasValue ? QuickCargoTitle(state.Cargo.Value) + "  ×"
                    : (En ? "Show all roads" : "Все дороги");
                latest.text = string.Format(LocalizationService.Get("magnate.journal.round"), report.Round);
                Ui.SetEnabled(older, index > 0);
                Ui.SetEnabled(newer, index < rounds.Count - 1);
                foreach (var choice in choices) MenuSkin.SelectTab(choice.button, state.Tab == choice.key);
                int delivered = report.Moves.Count(m => m.Delivered != null);
                int issues = report.Moves.Count(Incident);
                summary.text = En ? $"Deliveries {delivered} · Truck incidents {issues} · Jammed roads {report.Jams.Count}"
                    : $"Доставки {delivered} · Фуры с проблемами {issues} · Пробки {report.Jams.Count}";
                Ui.Show(company, state.Tab == ReportTab.Trips);
                Ui.Show(incidents, state.Tab != ReportTab.Companies);
                company.text = state.Company < 0 ? (En ? "All companies" : "Все компании") :
                    _game.Players[state.Company].Name;
                incidents.text = (state.Incidents ? "✓ " : "") + (state.Tab == ReportTab.Trips ?
                    (En ? "Incidents" : "Проблемы") : (En ? "Jams only" : "Только пробки"));
                MenuSkin.SelectTab(incidents, state.Incidents);
                if (state.Tab == ReportTab.Companies) ReportScores(rows, report);
                else if (state.Tab == ReportTab.Trips) ReportTrips(rows, report, state, onMap,
                    truck => ShowHistory(new TruckHistory(rounds, truck, report.Round)));
                else ReportRoads(rows, report, state, onMap);
            }

            RefreshReport();
            if (state.History != null) ShowHistory(state.History);
            return host;
        }

        internal static bool Incident(TruckMove move) =>
            move.Reason != StopReason.None || move.MissedPickup || move.Replacement ||
            move.Confiscated || move.Stolen || move.Late;

        void ReportScores(VisualElement rows, RoundReport report)
        {
            foreach (var change in report.Companies.OrderByDescending(c => c.ScoreAfter))
            {
                var card = ReportCard(Palette.PlayerColor(change.Company));
                card.name = "report-score-" + change.Company;
                var moves = report.Moves.Where(m => m.Company == change.Company).ToList();
                var line = Ui.Row();
                var name = ReportText(_game.Players[change.Company].Name, Theme.Text, 15, true);
                name.style.flexGrow = 1;
                line.Add(name);
                var score = Ui.Text($"{change.ScoreBefore} → {change.ScoreAfter}  ({Signed(change.ScoreChange)})",
                    15, change.ScoreChange < 0 ? Theme.Gold : Theme.Text, true);
                score.style.flexShrink = 0;
                line.Add(score);
                card.Add(line);
                int payments = moves.Sum(m => m.DeliveryPoints);
                int orders = moves.Sum(m => m.OrderPoints);
                int hub = change.HubIn - moves.Sum(m => m.HubPaid);
                int toll = change.TollIn - change.TollOut;
                int penalties = moves.Sum(m => m.Points) + change.TollOut - payments;
                card.Add(ReportText(En ? $"Deliveries {Signed(payments)} · Orders {Signed(orders)} · Penalties {Signed(penalties)}"
                    : $"Доставки {Signed(payments)} · Заказы {Signed(orders)} · Штрафы {Signed(penalties)}", Theme.TextDim));
                card.Add(ReportText(En ? $"Toll balance {Signed(toll)} · Hub balance {Signed(hub)}"
                    : $"Баланс дорог {Signed(toll)} · Баланс хабов {Signed(hub)}", Theme.TextDim));
                card.Add(ReportText(En ? $"Reputation {Signed(change.ReputationChange)} · Influence {Signed(change.InfluenceChange)}"
                    : $"Репутация {Signed(change.ReputationChange)} · Влияние {Signed(change.InfluenceChange)}", Theme.Gold));
                rows.Add(card);
            }
        }

        string RoadTitle(string id)
        {
            var road = _game.Map.GetRoad(id);
            return road == null ? id : Place(_game.Map.LocationName(road.A)) + " — " + Place(_game.Map.LocationName(road.B));
        }

        string TripStatus(TruckMove move)
        {
            var notes = new List<string>();
            if (move.MissedPickup) notes.Add(En ? "Another truck took the cargo" : "Груз забрал соперник");
            if (move.Replacement) notes.Add(En ? "Substitute cargo" : "Взят запасной груз");
            if (move.Delivered != null)
                notes.Add(move.Late ? (En ? "Delivered late" : "Доставлено с опозданием") :
                    (En ? "Delivered" : "Доставлено"));
            if (move.Reason == StopReason.Jam) notes.Add(En ? "Traffic jam" : "Пробка");
            if (move.Reason == StopReason.Oversized) notes.Add(En ? "Oversized truck blocked the road" : "Перекрыл негабарит");
            if (move.Reason == StopReason.Closed) notes.Add(En ? "Road closed" : "Дорога закрыта");
            if (move.Reason == StopReason.Customs) notes.Add(En ? "Held at customs" : "Задержка на таможне");
            if (move.Confiscated) notes.Add(En ? "Cargo confiscated" : "Груз конфискован");
            if (move.Stolen) notes.Add(En ? "Cargo stolen" : "Груз украден");
            if (notes.Count == 0)
                notes.Add(move.Stops.Count <= 1 ? (En ? "Stationary" : "Без движения") :
                    move.CargoKind.HasValue ? (En ? "In transit" : "В пути") : (En ? "Empty run" : "Порожний рейс"));
            return string.Join(" · ", notes);
        }

        void AddMapLink(VisualElement card, string id, ReportSelection state)
        {
            var link = ReportButton("map-" + id, "", null);
            void Update(Button button, bool active)
            {
                button.text = active ? (En ? "Clear highlight" : "Снять выделение") : (En ? "Show on map" : "На карте");
                MenuSkin.SelectTab(button, active);
            }
            link.clicked += () =>
            {
                if (_popupKind != "report" || state != _report || !_popupBody.Contains(link)) return;
                state.Highlight = state.Highlight == id ? null : id;
                foreach (var other in _popupBody.Query<Button>(className: "report-map-link").ToList())
                    Update(other, other == link && state.Highlight != null);
                RefreshHighlights();
                _map.Repaint();
            };
            link.AddToClassList("report-map-link");
            Update(link, state.Highlight == id);
            card.Add(link);
        }

        void ReportTrips(VisualElement rows, RoundReport report, ReportSelection state, bool onMap, Action<int> history)
        {
            foreach (var move in report.Moves.Where(m => state.Company < 0 || m.Company == state.Company)
                .Where(m => !state.Cargo.HasValue || m.CargoKind == state.Cargo)
                .Where(m => !state.Incidents || Incident(m)).OrderByDescending(Incident)
                .ThenByDescending(m => m.Delivered != null).ThenBy(m => m.Company))
            {
                var card = ReportCard(Palette.PlayerColor(move.Company));
                card.name = "report-trip-" + move.Truck;
                var head = Ui.Row();
                head.style.alignItems = Align.Center;
                if (move.CargoKind.HasValue) head.Add(Chip(move.CargoKind.Value, CargoIconPanel));
                string truck = string.Format(LocalizationService.Get("magnate.fleet.truck"),
                    TruckNumber(_game.GetTruck(move.Truck)), _game.Players[move.Company].Name);
                head.Add(ReportText(truck, Theme.Text, 14, true));
                card.Add(head);
                int net = TripNet(move);
                card.Add(ReportText(TripStatus(move) + (net == 0 ? "" : $" · {Signed(net)} " + (En ? "pts" : "очк.")),
                    Incident(move) ? Theme.Gold : Theme.Text, 13, true));
                card.Add(ReportText(string.Join(" → ", move.Stops.Select(id => Place(_game.Map.LocationName(id)))), Theme.TextDim));
                if (!string.IsNullOrEmpty(move.StoppedBefore))
                    card.Add(ReportText((En ? "Stopped before " : "Остановка перед участком ") + RoadTitle(move.StoppedBefore), Theme.Gold));
                var actions = Ui.Row();
                actions.style.flexWrap = Wrap.Wrap;
                if (onMap && (move.CrossedRoads.Count > 0 || move.StoppedBefore != null))
                    AddMapLink(actions, "trip-" + move.Truck, state);
                actions.Add(ReportButton("history-" + move.Truck, En ? "Truck history  ›" : "История фуры  ›",
                    () => history(move.Truck)));
                card.Add(actions);
                rows.Add(card);
            }
            if (rows.childCount == 0) rows.Add(Hint(En ? "No matching trips." : "Нет рейсов по выбранным условиям."));
        }

        void ReportRoads(VisualElement rows, RoundReport report, ReportSelection state, bool onMap)
        {
            foreach (var entry in report.Traffic.Where(t => state.Road == null || t.Key == state.Road)
                .Where(t => !state.Incidents || report.Jams.Contains(t.Key))
                .OrderByDescending(t => report.Jams.Contains(t.Key)).ThenByDescending(t => t.Value)
                .ThenBy(t => t.Key, StringComparer.Ordinal))
            {
                string id = entry.Key;
                bool jam = report.Jams.Contains(id);
                var card = ReportCard(jam ? Theme.Gold : MenuSkin.Blue);
                card.name = "report-road-" + id;
                card.Add(ReportText(RoadTitle(id), Theme.Text, 14, true));
                report.Traversals.TryGetValue(id, out int actual);
                int limit = report.Capacities[id];
                card.Add(ReportText(En ? $"Planned {entry.Value} · Crossed {actual} · Capacity {limit}"
                    : $"План {entry.Value} · Проехали {actual} · Вместимость {limit}", Theme.TextDim));
                card.Add(ProgressBar(actual, Math.Max(limit, entry.Value), jam ? Theme.Gold : GameColors.Success));
                if (jam)
                    card.Add(ReportText(report.OverCapacity.Contains(id) ?
                        (En ? "Capacity exceeded" : "Превышена пропускная способность") :
                        (En ? "Blocked by oversized cargo" : "Проезд перекрыл негабарит"), Theme.Gold));
                if (onMap) AddMapLink(card, "road-" + id, state);
                rows.Add(card);
            }
            if (rows.childCount == 0)
                rows.Add(Hint(state.Incidents ? (En ? "No traffic jams this round." : "В этом раунде пробок не было.") :
                    (En ? "No planned crossings." : "Проездов по дорогам не планировалось.")));
        }

        void HighlightReport()
        {
            if (_report?.History != null)
            {
                HighlightHistory(_report.History);
                return;
            }
            var selected = _report?.Highlight;
            if (selected == null) return;
            var report = FindReport(_report.Round);
            if (report == null) return;
            if (selected.StartsWith("road-", StringComparison.Ordinal))
            {
                string id = selected.Substring(5);
                _map.PathRoads[id] = report.Jams.Contains(id) ? Theme.Gold : Color.white;
                return;
            }
            var move = report.Moves.FirstOrDefault(m => selected == "trip-" + m.Truck);
            if (move == null) return;
            foreach (string id in move.CrossedRoads) _map.PathRoads[id] = Color.white;
            if (move.StoppedBefore != null) _map.PathRoads[move.StoppedBefore] = Theme.Gold;
        }
    }
}
