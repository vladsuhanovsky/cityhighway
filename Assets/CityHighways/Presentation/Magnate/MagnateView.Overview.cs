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
        enum OverviewTab { Companies, Cargo, Jams }

        sealed class OverviewSelection
        {
            public OverviewTab Tab;
            public int Last, Page;
            public int Company = -1;
        }

        // Only completed transport rounds enter the window. Never read a live truck's
        // cargo, the present road capacity or a company's current score here.
        internal static List<RoundReport> OverviewWindow(IReadOnlyList<RoundReport> rounds, int last) =>
            rounds.Skip(last > 0 ? Math.Max(0, rounds.Count - last) : 0).ToList();

        internal sealed class TrafficProblem
        {
            public string Road;
            public int Rounds, OverCapacity, Stops, LastRound;
        }

        internal static List<TrafficProblem> TrafficProblems(IEnumerable<RoundReport> rounds)
        {
            var problems = new Dictionary<string, TrafficProblem>();
            foreach (var round in rounds)
            {
                foreach (string road in round.Jams)
                {
                    if (!problems.TryGetValue(road, out var item))
                        problems.Add(road, item = new TrafficProblem { Road = road });
                    item.Rounds++;
                    if (round.OverCapacity.Contains(road)) item.OverCapacity++;
                    item.LastRound = round.Round;
                }
                foreach (var move in round.Moves)
                    if ((move.Reason == StopReason.Jam || move.Reason == StopReason.Oversized) &&
                        move.StoppedBefore != null && round.Jams.Contains(move.StoppedBefore))
                        problems[move.StoppedBefore].Stops++;
            }
            return problems.Values.OrderByDescending(p => p.Rounds).ThenByDescending(p => p.Stops)
                .ThenBy(p => p.Road, StringComparer.Ordinal).ToList();
        }

        internal sealed class CargoSummary
        {
            public CargoKind Kind;
            public int Delivered, Late, Lost, Points, LastRound;
        }

        internal static List<CargoSummary> CargoTotals(IEnumerable<RoundReport> rounds, int company)
        {
            var totals = new Dictionary<CargoKind, CargoSummary>();
            foreach (var round in rounds)
                foreach (var move in round.Moves)
                {
                    if (!move.CargoKind.HasValue || (company >= 0 && move.Company != company)) continue;
                    var kind = move.CargoKind.Value;
                    if (!totals.TryGetValue(kind, out var item))
                        totals.Add(kind, item = new CargoSummary { Kind = kind });
                    item.LastRound = round.Round;
                    if (move.Delivered != null)
                    {
                        item.Delivered++;
                        if (move.Late) item.Late++;
                        item.Points += move.DeliveryPoints;
                    }
                    if (move.Stolen || move.Confiscated) item.Lost++;
                }
            return totals.Values.OrderByDescending(c => c.Delivered).ThenBy(c => c.Kind).ToList();
        }

        delegate void InspectRound(int round, ReportTab tab, int company = -1,
            CargoKind? cargo = null, string road = null);

        VisualElement BuildOverview(List<RoundReport> rounds, OverviewSelection scope, InspectRound inspect)
        {
            var root = Ui.Column();
            root.name = "magnate-match-overview";
            var tabs = Ui.Row();
            tabs.style.flexWrap = Wrap.Wrap;
            root.Add(tabs);
            var options = Ui.Row();
            options.style.flexWrap = Wrap.Wrap;
            root.Add(options);
            var period = ReportButton("period", "", null);
            options.Add(period);
            var company = ReportButton("owner", "", null);
            company.style.maxWidth = Length.Percent(100);
            company.style.whiteSpace = WhiteSpace.Normal;
            company.enableRichText = false;
            options.Add(company);
            var summary = ReportText("", Theme.TextDim);
            summary.style.marginTop = 6;
            root.Add(summary);
            var pager = Ui.Row();
            var previous = ReportButton("prev-jams", "‹", null);
            var next = ReportButton("next-jams", "›", null);
            var page = ReportText("", Theme.Text);
            page.style.alignSelf = Align.Center;
            page.style.marginLeft = page.style.marginRight = 10;
            pager.Add(previous);
            pager.Add(page);
            pager.Add(next);
            root.Add(pager);
            var body = Ui.Column();
            root.Add(body);
            var choices = new Dictionary<OverviewTab, Button>();
            period.clicked += () =>
            {
                scope.Last = scope.Last == 0 ? 3 : scope.Last == 3 && rounds.Count > 5 ? 5 : 0;
                scope.Page = 0;
                Refresh();
            };
            company.clicked += () =>
            {
                scope.Company = scope.Company + 1 == _game.Players.Count ? -1 : scope.Company + 1;
                Refresh();
            };
            previous.clicked += () => Page(-1);
            next.clicked += () => Page(1);
            foreach (OverviewTab tab in Enum.GetValues(typeof(OverviewTab)))
            {
                string caption = tab == OverviewTab.Companies ? (En ? "Companies" : "Компании") :
                    tab == OverviewTab.Cargo ? (En ? "Cargo" : "Грузы") : (En ? "Jams" : "Пробки");
                var choice = ReportButton("summary-" + tab, caption, () =>
                {
                    scope.Tab = tab;
                    Refresh();
                });
                tabs.Add(choice);
                choices.Add(tab, choice);
            }

            void Page(int delta)
            {
                scope.Page += delta;
                Refresh();
                var target = delta > 0 ? next : previous;
                if (_gamepadFocusActive && !target.enabledSelf) (delta > 0 ? previous : next).Focus();
            }

            void Refresh()
            {
                foreach (var pair in choices) MenuSkin.SelectTab(pair.Value, pair.Key == scope.Tab);
                var window = OverviewWindow(rounds, scope.Last);
                period.text = scope.Last == 0 ? (En ? "All rounds" : "Все раунды") :
                    (En ? $"Last {scope.Last}" : $"Последние {scope.Last}");
                Ui.Show(period, rounds.Count > 3);
                company.text = scope.Company < 0 ? (En ? "All companies" : "Все компании")
                    : _game.Players[scope.Company].Name;
                Ui.Show(company, scope.Tab == OverviewTab.Cargo);
                Ui.Show(pager, false);
                body.Clear();
                string range = window.Count == 1 ? (En ? "Round " : "Раунд ") + window[0].Round :
                    (En ? "Rounds " : "Раунды ") + window[0].Round + "–" + window.Last().Round;
                if (scope.Tab == OverviewTab.Companies)
                {
                    int count = window.Sum(r => r.Moves.Count(m => m.Delivered != null));
                    summary.text = range + (En ? $" · Deliveries {count}" : $" · Доставки {count}");
                    OverviewCompanies(body, window, inspect);
                }
                else if (scope.Tab == OverviewTab.Cargo)
                {
                    var items = CargoTotals(window, scope.Company);
                    int count = items.Sum(c => c.Delivered);
                    int lost = items.Sum(c => c.Lost);
                    summary.text = range + (En ? $" · Delivered {count} · Lost {lost}" :
                        $" · Доставлено {count} · Потеряно {lost}");
                    OverviewCargo(body, items, scope.Company, inspect);
                }
                else
                {
                    const int perPage = 4;
                    var jams = TrafficProblems(window);
                    int repeat = jams.Count(j => j.Rounds > 1);
                    summary.text = range + (En ? $" · Roads {jams.Count} · Recurring {repeat}" :
                        $" · Дорог с пробками {jams.Count} · Повторно {repeat}");
                    int pages = Math.Max(1, (jams.Count + perPage - 1) / perPage);
                    scope.Page = Mathf.Clamp(scope.Page, 0, pages - 1);
                    Ui.Show(pager, pages > 1);
                    Ui.SetEnabled(previous, scope.Page > 0);
                    Ui.SetEnabled(next, scope.Page + 1 < pages);
                    page.text = $"{scope.Page + 1} / {pages}";
                    OverviewJams(body, jams.Skip(perPage * scope.Page).Take(perPage), inspect);
                }
            }

            Refresh();
            return root;
        }

        void OverviewCompanies(VisualElement body, List<RoundReport> rounds, InspectRound inspect)
        {
            var chart = ReportCard(MenuSkin.Blue);
            chart.Add(ReportText(En ? "Deliveries · pick a round" : "Доставки · выберите раунд", Theme.Text, 14, true));
            int peak = Math.Max(1, rounds.Max(r => r.Moves.Count(m => m.Delivered != null)));
            // Balance the rows so a short match doesn't leave a lone bar on the last line.
            int lines = Mathf.CeilToInt(rounds.Count / 8f);
            int perLine = Mathf.CeilToInt((float)rounds.Count / lines);
            var columns = Ui.Row();
            columns.style.flexWrap = Wrap.Wrap;
            chart.Add(columns);
            foreach (var round in rounds)
            {
                int count = round.Moves.Count(m => m.Delivered != null);
                var column = Ui.Column();
                column.style.width = Length.Percent(100f / perLine - 0.1f);
                column.style.minWidth = 37;
                column.style.marginTop = 5;
                var value = ReportText(count.ToString(), Theme.Text, 12, true);
                value.style.alignSelf = Align.Center;
                column.Add(value);
                var bar = new VisualElement();
                float height = 2 + 23f * count / peak;
                bar.style.height = height;
                bar.style.marginTop = 25f - height;
                bar.style.marginLeft = bar.style.marginRight = Length.Percent(22);
                bar.style.backgroundColor = count == 0 ? Theme.TextDim : GameColors.Success;
                column.Add(bar);
                var button = ReportButton("jump-" + round.Round, round.Round.ToString(),
                    () => inspect(round.Round, ReportTab.Companies));
                button.tooltip = En ? $"Round {round.Round} · Deliveries {count}" : $"Раунд {round.Round} · Доставки {count}";
                column.Add(button);
                columns.Add(column);
            }
            body.Add(chart);

            var groups = rounds.SelectMany(r => r.Companies.Select(c =>
                new { r.Round, c.Company, c.ScoreChange, c.TollIn, c.TollOut, c.HubIn })).GroupBy(c => c.Company)
                .OrderByDescending(g => g.Sum(c => c.ScoreChange)).ThenBy(g => g.Key);
            foreach (var group in groups)
            {
                int owner = group.Key;
                var moves = rounds.SelectMany(r => r.Moves).Where(m => m.Company == owner).ToList();
                var card = ReportCard(Palette.PlayerColor(owner));
                card.name = "overview-company-" + owner;
                int deliveries = moves.Count(m => m.Delivered != null);
                int incidents = moves.Count(Incident);
                int toll = group.Sum(c => c.TollIn - c.TollOut);
                int hub = group.Sum(c => c.HubIn) - moves.Sum(m => m.HubPaid);
                var best = group.OrderByDescending(c => c.ScoreChange).First();
                string delta = Signed(group.Sum(c => c.ScoreChange));
                card.Add(ReportText(_game.Players[owner].Name + "   " + delta + (En ? " pts" : " очк."), Theme.Text, 15, true));
                card.Add(ReportText(En ? $"Deliveries {deliveries} · Trips with incidents {incidents}" :
                    $"Доставки {deliveries} · Рейсы с проблемами {incidents}", Theme.TextDim));
                card.Add(ReportText(En ? $"Toll balance {Signed(toll)} · Hub balance {Signed(hub)}" :
                    $"Баланс дорог {Signed(toll)} · Баланс хабов {Signed(hub)}", Theme.TextDim));
                card.Add(ReportButton("best-" + owner, (En ? "Best round " : "Лучший раунд ") +
                    $"{best.Round}  ({Signed(best.ScoreChange)})  ›", () => inspect(best.Round, ReportTab.Companies)));
                body.Add(card);
            }
        }

        void OverviewCargo(VisualElement body, List<CargoSummary> items, int company, InspectRound inspect)
        {
            if (items.Count == 0)
                body.Add(Hint(En ? "No cargo carried in this period." : "За этот период фуры не перевозили грузы."));
            foreach (var item in items)
            {
                var card = ReportCard(item.Lost > 0 ? Theme.Gold : MenuSkin.Blue);
                card.name = "overview-cargo-" + item.Kind;
                var title = Ui.Row();
                title.style.alignItems = Align.Center;
                title.Add(Chip(item.Kind, CargoIconPanel));
                title.Add(ReportText(QuickCargoTitle(item.Kind), Theme.Text, 14, true));
                card.Add(title);
                card.Add(ReportText(En ? $"Delivered {item.Delivered} · Late {item.Late} · Lost {item.Lost}" :
                    $"Доставлено {item.Delivered} · С опозданием {item.Late} · Потеряно {item.Lost}", Theme.TextDim));
                card.Add(ReportText((En ? "Delivery points " : "Очки за доставку ") + Signed(item.Points), Theme.Gold));
                card.Add(ReportButton("cargo-" + item.Kind, (En ? "Trips · Round " : "Рейсы · Раунд ") +
                    item.LastRound + "  ›", () => inspect(item.LastRound, ReportTab.Trips, company, item.Kind)));
                body.Add(card);
            }
        }

        void OverviewJams(VisualElement body, IEnumerable<TrafficProblem> jams, InspectRound inspect)
        {
            foreach (var jam in jams)
            {
                var card = ReportCard(jam.Rounds > 1 ? Theme.Gold : MenuSkin.Blue);
                card.name = "overview-jam-" + jam.Road;
                card.Add(ReportText(RoadTitle(jam.Road), Theme.Text, 14, true));
                card.Add(ReportText(En ? $"Rounds with jams {jam.Rounds} · Truck stops {jam.Stops}" :
                    $"Раундов с пробкой {jam.Rounds} · Остановок фур {jam.Stops}", Theme.TextDim));
                int blocked = jam.Rounds - jam.OverCapacity;
                card.Add(ReportText(En ? $"Over capacity {jam.OverCapacity} · Oversized only {blocked}" :
                    $"Перегрузка {jam.OverCapacity} · Только негабарит {blocked}", Theme.TextDim));
                card.Add(ReportButton("jam-" + jam.Road, (En ? "Last jam · Round " : "Последняя пробка · Раунд ") +
                    jam.LastRound + "  ›", () => inspect(jam.LastRound, ReportTab.Roads, road: jam.Road)));
                body.Add(card);
            }
            if (body.childCount == 0)
                body.Add(Hint(En ? "No traffic jams in this period." : "За этот период пробок не было."));
        }
    }
}
