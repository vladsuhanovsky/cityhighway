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
        internal static int TripNet(TruckMove move) => move.Points + move.OrderPoints - move.HubPaid;

        // A cursor over recorded movement, independent of the current truck, plans and simulation.
        internal sealed class TruckHistory
        {
            readonly List<(RoundReport round, TruckMove move)> entries = new List<(RoundReport, TruckMove)>();
            public int Index { get; private set; }
            public int Step { get; private set; }
            public RoundReport Round => entries[Index].round;
            public TruckMove Move => entries[Index].move;
            public int Count => entries.Count;
            public int Delivered { get; }
            public int Incidents { get; }
            public int Net { get; }
            public int Crossings => Move.CrossedRoads.Count;
            public int LastStep => Crossings + (Move.StoppedBefore != null ? 1 : 0);
            public bool Blocked => Step > Crossings;
            public string Location => Move.Stops[Math.Min(Step, Crossings)];
            public string Road => Blocked ? Move.StoppedBefore : Step > 0 ? Move.CrossedRoads[Step - 1] : null;

            public TruckHistory(IEnumerable<RoundReport> reports, int truck, int round)
            {
                foreach (var report in reports)
                {
                    var move = report.Moves.FirstOrDefault(m => m.Truck == truck);
                    // Bonus trucks don't exist in the early rounds.
                    if (move == null) continue;
                    entries.Add((report, move));
                    if (move.Delivered != null) Delivered++;
                    if (Incident(move)) Incidents++;
                    Net += TripNet(move);
                }
                Index = entries.FindIndex(e => e.round.Round == round);
                if (Index < 0) throw new ArgumentException("No recorded trip in this round.", nameof(round));
            }

            public void SelectRound(int index)
            {
                Index = Math.Max(0, Math.Min(index, Count - 1));
                Step = 0;
            }

            public void SelectStep(int step) => Step = Math.Max(0, Math.Min(step, LastStep));

            public void NextIncident()
            {
                for (int offset = 1; offset <= Count; offset++)
                {
                    int target = (Index + offset) % Count;
                    if (!Incident(entries[target].move)) continue;
                    SelectRound(target);
                    SelectStep(LastStep);
                    return;
                }
            }
        }

        VisualElement HistoryPanel(TruckHistory history, bool onMap, Action close)
        {
            var root = Ui.Column();
            root.name = "magnate-truck-history";
            var back = ReportButton("return", En ? "← Back to trips" : "← К рейсам", close);
            Ui.MarkBack(back, close);
            root.Add(back);
            var truck = _game.GetTruck(history.Move.Truck);
            var owner = _game.Players[history.Move.Company];
            string name = string.Format(LocalizationService.Get("magnate.fleet.truck"), TruckNumber(truck), owner.Name);
            var header = ReportCard(Palette.PlayerColor(history.Move.Company));
            header.Add(ReportText(name, Theme.Text, 15, true));
            header.Add(ReportText(En ? $"Rounds {history.Count} · Deliveries {history.Delivered} · Trip points {Signed(history.Net)}"
                : $"Раундов {history.Count} · Доставок {history.Delivered} · За рейсы {Signed(history.Net)} очк.", Theme.TextDim));
            root.Add(header);

            var rounds = Ui.Row();
            var previous = ReportButton("previous-trip", "‹", null);
            var latest = ReportButton("latest-trip", "", null);
            latest.tooltip = En ? "Latest recorded trip" : "К последнему рейсу";
            latest.style.flexGrow = 4;
            var next = ReportButton("next-trip", "›", null);
            rounds.Add(previous);
            rounds.Add(latest);
            rounds.Add(next);
            root.Add(rounds);
            var incident = ReportButton("incident", En ? $"Next incident  ·  {history.Incidents}  ›"
                : $"К проблемному рейсу  ·  {history.Incidents}  ›", null);
            Ui.Show(incident, history.Incidents > 0);
            root.Add(incident);

            var info = Ui.Column();
            root.Add(info);
            var controls = Ui.Row();
            var rewind = ReportButton("step-prev", "‹", null);
            rewind.tooltip = En ? "Previous step" : "Предыдущий шаг";
            var play = ReportButton("play", "", null);
            play.style.flexGrow = 3;
            var forward = ReportButton("step-next", "›", null);
            forward.tooltip = En ? "Next step" : "Следующий шаг";
            var speed = ReportButton("speed", "1×", null);
            controls.Add(rewind);
            controls.Add(play);
            controls.Add(forward);
            controls.Add(speed);
            root.Add(controls);
            var detail = Ui.Column();
            root.Add(detail);
            var timeline = Ui.Column();
            root.Add(timeline);

            bool fast = false;
            IVisualElementScheduledItem timer = null;
            void Pause()
            {
                timer?.Pause();
                timer = null;
            }
            void Start()
            {
                Pause();
                timer = root.schedule.Execute(() =>
                {
                    if (root.panel == null || onMap && (_popupKind != "report" || _report?.History != history))
                    {
                        Pause();
                        return;
                    }
                    history.SelectStep(history.Step + 1);
                    if (history.Step == history.LastStep) Pause();
                    RefreshStep();
                }).Every(fast ? 650 : 1300).StartingIn(fast ? 650 : 1300);
            }
            root.RegisterCallback<DetachFromPanelEvent>(_ => Pause());
            void Seek(int step)
            {
                Pause();
                history.SelectStep(step);
                RefreshStep();
                if (_gamepadFocusActive && (step == 0 || step == history.LastStep)) play.Focus();
            }
            void Select(int index)
            {
                history.SelectRound(index);
                RefreshTrip();
                if (_gamepadFocusActive && (!previous.enabledSelf || !next.enabledSelf)) latest.Focus();
            }
            previous.clicked += () => Select(history.Index - 1);
            next.clicked += () => Select(history.Index + 1);
            latest.clicked += () => Select(history.Count - 1);
            incident.clicked += () => { history.NextIncident(); RefreshTrip(); };
            rewind.clicked += () => Seek(history.Step - 1);
            forward.clicked += () => Seek(history.Step + 1);
            speed.clicked += () =>
            {
                fast = !fast;
                speed.text = fast ? "2×" : "1×";
                if (timer != null) Start();
            };
            play.clicked += () =>
            {
                if (timer != null) Pause();
                else
                {
                    if (history.Step == history.LastStep) history.SelectStep(0);
                    Start();
                }
                RefreshStep();
            };

            void RefreshTrip()
            {
                Pause();
                var move = history.Move;
                latest.text = string.Format(LocalizationService.Get("magnate.journal.round"), history.Round.Round);
                Ui.SetEnabled(previous, history.Index > 0);
                Ui.SetEnabled(next, history.Index + 1 < history.Count);
                info.Clear();
                var card = ReportCard(Incident(move) ? Theme.Gold : MenuSkin.Blue);
                var title = Ui.Row();
                if (move.CargoKind.HasValue) title.Add(Chip(move.CargoKind.Value, CargoIconPanel));
                string cargo = move.CargoKind.HasValue ? QuickCargoTitle(move.CargoKind.Value) :
                    (En ? "No cargo" : "Без груза");
                title.Add(ReportText(cargo + "  ·  " + Signed(TripNet(move)) + (En ? " pts" : " очк."), Theme.Text, 14, true));
                card.Add(title);
                card.Add(ReportText(TripStatus(move), Incident(move) ? Theme.Gold : Theme.TextDim));
                if (move.OrderPoints != 0 || move.HubPaid != 0)
                    card.Add(ReportText(En ? $"Trip {Signed(move.Points)} · Orders {Signed(move.OrderPoints)} · Hub {Signed(-move.HubPaid)}" :
                        $"Рейс {Signed(move.Points)} · Заказы {Signed(move.OrderPoints)} · Хаб {Signed(-move.HubPaid)}", Theme.TextDim));
                info.Add(card);
                Ui.Show(controls, history.LastStep > 0);
                timeline.Clear();
                for (int i = 0; i <= history.LastStep; i++)
                {
                    int step = i;
                    string caption = step > history.Crossings
                        ? (En ? "Stop before " : "Остановка перед участком ") + RoadTitle(move.StoppedBefore)
                        : (step == 0 ? (En ? "Start · " : "Старт · ") : step + "  ›  ") +
                            Place(_game.Map.LocationName(move.Stops[step]));
                    var button = ReportButton("stop-" + step, caption, () => Seek(step));
                    button.style.whiteSpace = WhiteSpace.Normal;
                    button.style.unityTextAlign = TextAnchor.MiddleLeft;
                    button.enableRichText = false;
                    timeline.Add(button);
                }
                RefreshStep();
            }

            void RefreshStep()
            {
                Ui.SetEnabled(rewind, history.Step > 0);
                Ui.SetEnabled(forward, history.Step < history.LastStep);
                play.text = timer != null ? (En ? "Pause" : "Пауза") :
                    history.Step == history.LastStep ? (En ? "Replay" : "Сначала") :
                    history.Step == 0 ? (En ? "Play" : "Повтор") : (En ? "Continue" : "Продолжить");
                for (int i = 0; i < timeline.childCount; i++)
                    MenuSkin.SelectTab((Button)timeline[i], i == history.Step);

                detail.Clear();
                var card = ReportCard(history.Blocked ? Theme.Gold : GameColors.Success);
                string at = Place(_game.Map.LocationName(history.Location));
                string step = history.Blocked ? (En ? "Stopped" : "Остановка") :
                    (En ? "Crossed " : "Пройдено ") + history.Step + "/" + history.Crossings;
                card.Add(ReportText(step + "  ·  " + at, Theme.Text, 14, true));
                string road = history.Road;
                var report = history.Round;
                if (road != null)
                {
                    card.Add(ReportText(RoadTitle(road), history.Blocked ? Theme.Gold : Theme.TextDim));
                    if (report.Capacities.TryGetValue(road, out int limit))
                    {
                        report.Traffic.TryGetValue(road, out int planned);
                        report.Traversals.TryGetValue(road, out int crossed);
                        card.Add(ReportText(En ? $"Planned {planned} · Crossed {crossed} · Capacity {limit}" :
                            $"План {planned} · Проехали {crossed} · Вместимость {limit}", Theme.TextDim));
                    }
                }
                detail.Add(card);
                if (onMap)
                {
                    RefreshHighlights();
                    _map.Repaint();
                }
            }

            RefreshTrip();
            return root;
        }

        void HighlightHistory(TruckHistory history)
        {
            var roads = history.Move.CrossedRoads;
            for (int i = 0; i < roads.Count; ++i)
                _map.PathRoads[roads[i]] = i < history.Step ? Color.white : MenuSkin.Blue;
            if (history.Road != null)
                _map.PathRoads[history.Road] = history.Blocked ? Theme.Gold : GameColors.Success;
        }

        // Draw only the historical marker. UI updates and cursor changes happen outside painting.
        void DrawHistoryMarker(Painter2D p, TruckHistory history)
        {
            var position = _map.ScreenPositionOf(history.Location);
            if (!float.IsFinite(position.x) || !float.IsFinite(position.y)) return;
            var accent = history.Blocked ? Theme.Gold : GameColors.Success;
            Disc(p, position, 11f, MenuSkin.Inset);
            Disc(p, position, 8f, accent);
            Disc(p, position, 5f, MenuSkin.Inset);
            var marker = position + new Vector2(0, -20f);
            Disc(p, marker, 16f, accent);
            Disc(p, marker, 14f, MenuSkin.Inset);
            DrawTruck(p, marker, Vector2.right, Palette.PlayerColor(history.Move.Company), history.Move.CargoKind, true);
            if (history.Blocked) Clock(p, marker + new Vector2(15f, -9f));
        }
    }
}
