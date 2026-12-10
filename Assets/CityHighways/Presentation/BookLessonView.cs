using System;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Interactive lessons for the book only; the rule reference keeps its original sandboxes.</summary>
    public sealed class BookLessonView
    {
        readonly BookLesson _lesson;
        readonly VisualElement _root, _board, _bar;
        readonly Label _exercise, _step, _goal, _status, _metrics, _comparison, _takeaway;
        readonly Label[] _mapLabels = new Label[5];
        readonly Button[] _roads = new Button[BookLesson.RoadCount];
        readonly Button _ally, _wait, _upper, _lower, _dispatch, _next;
        readonly IVisualElementScheduledItem _animation;
        static readonly Vector2[] Points =
        {
            new Vector2(.09f,.48f), new Vector2(.35f,.20f), new Vector2(.65f,.20f),
            new Vector2(.50f,.78f), new Vector2(.91f,.48f)
        };
        static readonly int[] From = {0,1,2,0,3}, To = {1,2,4,3,4};
        static string NodeName(int index) => (LocalizationService.Language == "en"
            ? new[] { "A", "C", "D", "E", "B" } : new[] { "А", "В", "Г", "Д", "Б" })[index];
        static string RoadName(int index) => NodeName(From[index]) + "–" + NodeName(To[index]);

        public static VisualElement Build(GameMode mode) => new BookLessonView(mode)._root;

        BookLessonView(GameMode mode)
        {
            _lesson = new BookLesson(mode);
            _root = Ui.Card(18f);
            _root.name = "book-lesson-" + ModeTabs.Key(mode);
            _root.style.backgroundColor = Theme.PanelLight;
            var header = Ui.Row();
            header.style.justifyContent = Justify.SpaceBetween;
            _exercise = Ui.Text("", 17f, Theme.Gold, true);
            _step = Ui.Text("", 15f, Theme.TextDim, true);
            header.Add(_exercise);
            header.Add(_step);
            _root.Add(header);
            var track = Ui.Box();
            track.style.height = 5f;
            track.style.marginTop = 8f;
            track.style.backgroundColor = Theme.Line;
            Ui.Radius(track, 3f);
            _bar = Ui.Box();
            _bar.style.height = 5f;
            _bar.style.backgroundColor = Theme.Gold;
            Ui.Radius(_bar, 3f);
            track.Add(_bar);
            _root.Add(track);
            _goal = Wrapped("", 18f, Theme.Text, true);
            _goal.style.marginTop = 10f;
            _root.Add(_goal);

            _board = new VisualElement { name = "book-lesson-board", pickingMode = PickingMode.Position };
            _board.style.height = 300f;
            _board.style.flexShrink = 0f;
            _board.style.marginTop = 10f;
            _board.style.backgroundColor = new Color(.075f,.10f,.13f);
            _board.style.overflow = Overflow.Hidden;
            Ui.Radius(_board, 10f);
            _board.generateVisualContent += Draw;
            _root.Add(_board);
            for (int i = 0; i < _roads.Length; i++)
            {
                int index = i;
                var button = Ui.Button("", () => { if (_lesson.EditRoad(index)) Refresh(); }, ButtonKind.Secondary, 14f);
                button.name = "gamepad-book-lesson-road-" + i;
                button.style.position = Position.Absolute;
                var middle = (Points[From[i]] + Points[To[i]]) / 2f;
                button.style.left = Length.Percent(middle.x * 100f);
                button.style.top = Length.Percent(middle.y * 100f);
                button.style.width = 124f;
                button.style.height = 36f;
                button.style.translate = new Translate(new Length(-62f), new Length(-18f));
                _board.Add(button);
                _roads[i] = button;
            }
            for (int i = 0; i < _mapLabels.Length; i++)
                _mapLabels[i] = AddMapLabel(i, NodeName(i));

            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginTop = 10f;
            _ally = ActionButton(actions, LocalizationService.Get("game.book_lesson.ally"), "ally", () => { _lesson.AllyTurn(); Refresh(); });
            _wait = ActionButton(actions, LocalizationService.Get("game.book_lesson.wait"), "wait", () => { _lesson.WaitRound(); Refresh(); });
            _upper = ActionButton(actions, LocalizationService.Get("game.book_lesson.upper"), "upper", () => { _lesson.SelectRoute(BookLesson.Upper); Refresh(); });
            _lower = ActionButton(actions, LocalizationService.Get("game.book_lesson.lower"), "lower", () => { _lesson.SelectRoute(BookLesson.Lower); Refresh(); });
            _dispatch = ActionButton(actions, LocalizationService.Get("game.book_lesson.dispatch"), "dispatch", Dispatch, ButtonKind.Primary);
            _root.Add(actions);

            _metrics = Wrapped("", 17f, Theme.Gold, true);
            _metrics.name = "book-lesson-metrics";
            _metrics.style.marginTop = 8f;
            _root.Add(_metrics);
            _comparison = Wrapped("", 15f, Theme.TextDim, false);
            _comparison.name = "book-lesson-comparison";
            _comparison.style.marginTop = 6f;
            _root.Add(_comparison);
            _status = Wrapped("", 16f, Theme.Text, true);
            _status.name = "book-lesson-status";
            _status.style.marginTop = 10f;
            _root.Add(_status);
            _takeaway = Wrapped("", 15f, Theme.TextDim, false);
            _takeaway.style.marginTop = 6f;
            _root.Add(_takeaway);
            var footer = Ui.Row();
            footer.style.justifyContent = Justify.SpaceBetween;
            footer.style.flexWrap = Wrap.Wrap;
            footer.style.marginTop = 12f;
            ActionButton(footer, LocalizationService.Get("game.book_demo.reset"), "reset", () => Reset(_lesson.Scenario), ButtonKind.Ghost);
            _next = ActionButton(footer, "", "next", () => Reset(1 - _lesson.Scenario));
            _root.Add(footer);
            _animation = _root.schedule.Execute(Animate).Every(40);
            _animation.Pause();
            _root.RegisterCallback<DetachFromPanelEvent>(_ => { _animation.Pause(); if (_lesson.Driving) { _lesson.Reset(_lesson.Scenario); Refresh(); } });
            Refresh();
        }

        static Label Wrapped(string text, float size, Color color, bool bold)
        {
            var label = Ui.Text(text, size, color, bold);
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }

        static Button ActionButton(VisualElement parent, string text, string name, Action action, ButtonKind kind = ButtonKind.Secondary)
        {
            var button = Ui.Button(text, action, kind, 15f);
            button.name = "gamepad-book-lesson-" + name;
            button.style.marginRight = 6f;
            button.style.marginBottom = 4f;
            parent.Add(button);
            return button;
        }

        Label AddMapLabel(int i, string text)
        {
            var label = Ui.Text(text, 16f, Theme.Text, true);
            label.pickingMode = PickingMode.Ignore;
            label.style.position = Position.Absolute;
            label.style.left = Length.Percent(Points[i].x * 100f);
            label.style.top = Length.Percent(Points[i].y * 100f);
            label.style.translate = new Translate(new Length(-12f), new Length(14f));
            _board.Add(label);
            return label;
        }

        void Reset(int scenario)
        {
            _animation.Pause();
            _lesson.Reset(scenario);
            Refresh();
        }

        void Dispatch()
        {
            if (!_lesson.Dispatch()) return;
            if (Ui.ReducedMotion) _lesson.AdvanceTravel(1f);
            else _animation.Resume();
            Refresh();
        }

        void Animate()
        {
            if (!_lesson.Driving) { _animation.Pause(); return; }
            // Cosmetic motion only: travel time in rounds is calculated separately.
            _lesson.AdvanceTravel(1f / (30f * _lesson.RouteRounds(_lesson.SelectedRoute)));
            if (!_lesson.Driving) { _animation.Pause(); Refresh(); }
            else _board.MarkDirtyRepaint();
        }

        void Refresh()
        {
            bool classic = _lesson.Mode == GameMode.Classic, coop = _lesson.Mode == GameMode.Coop;
            bool second = _lesson.Scenario == 1;
            _exercise.text = string.Format(LocalizationService.Get("game.book_lesson.exercise"), _lesson.Scenario + 1, 2);
            _step.text = string.Format(LocalizationService.Get("game.book_lesson.step"), _lesson.Step, 3);
            _bar.style.width = Length.Percent(_lesson.Step * 100f / 3f);
            _goal.text = classic
                ? second ? LocalizationService.Get("game.book_lesson.classic_goal2") : LocalizationService.Get("game.book_lesson.classic_goal1")
                : coop ? second ? LocalizationService.Get("game.book_lesson.coop_goal2") : LocalizationService.Get("game.book_lesson.coop_goal1")
                : second ? LocalizationService.Get("game.book_lesson.magnate_goal2") : LocalizationService.Get("game.book_lesson.magnate_goal1");
            Ui.Show(_mapLabels[1], _lesson.VisibleRoad(0));
            Ui.Show(_mapLabels[2], _lesson.VisibleRoad(0));
            Ui.Show(_comparison, !classic && !coop && second);
            for (int i = 0; i < _roads.Length; i++)
            {
                var button = _roads[i];
                Ui.Show(button, _lesson.VisibleRoad(i));
                int state = _lesson.Road(i);
                string owner = state == 0 ? LocalizationService.Get("game.book_lesson.free") :
                    state == 1 ? LocalizationService.Get("game.book_lesson.own") :
                    coop ? LocalizationService.Get("game.book_lesson.allied") :
                    state == 3 ? LocalizationService.Get("game.book_lesson.highway") : LocalizationService.Get("game.book_lesson.rival");
                button.text = RoadName(i) + " · " + owner;
                if (!classic && !coop) button.tooltip = string.Format(LocalizationService.Get("game.book_lesson.road_length"), _lesson.RoadLength(i));
                button.style.backgroundColor = state == 0 ? Theme.Panel : Palette.PlayerColor(state == 1 ? 0 : 1);
                Ui.SetEnabled(button, _lesson.CanEdit(i));
                // Keep built road labels readable while disabled.
                button.style.opacity = 1f;
            }
            Ui.Show(_ally, coop); Ui.SetEnabled(_ally, _lesson.CanAlly);
            Ui.Show(_wait, coop && second); Ui.SetEnabled(_wait, _lesson.CanWait);
            Ui.Show(_upper, !classic && !coop && second); Ui.SetEnabled(_upper, _lesson.CanSelectRoute(BookLesson.Upper));
            Ui.Show(_lower, !classic && !coop && second); Ui.SetEnabled(_lower, _lesson.CanSelectRoute(BookLesson.Lower));
            _upper.style.backgroundColor = _lesson.SelectedRoute == BookLesson.Upper ? Theme.Accent : Theme.PanelHover;
            _lower.style.backgroundColor = _lesson.SelectedRoute == BookLesson.Lower ? Theme.Accent : Theme.PanelHover;
            Ui.Show(_dispatch, !classic && !coop); Ui.SetEnabled(_dispatch, _lesson.ReadyToDispatch);
            _next.text = second ? LocalizationService.Get("game.book_lesson.previous") : LocalizationService.Get("game.book_lesson.next");
            if (classic)
            {
                int best = _lesson.BestRoute;
                int toll = best < 0 ? -1 : _lesson.RouteToll(best);
                _metrics.text = toll < 0 ? LocalizationService.Get("game.book_lesson.no_route") :
                    string.Format(LocalizationService.Get("game.book_lesson.classic_metrics"), BookLesson.Reward, toll, BookLesson.Reward - toll);
                _status.text = _lesson.Complete ? LocalizationService.Get("game.book_lesson.success") :
                    best < 0 ? LocalizationService.Get("game.book_lesson.classic_build") : LocalizationService.Get("game.book_lesson.classic_optimize");
                _takeaway.text = LocalizationService.Get("game.book_lesson.classic_takeaway");
            }
            else if (coop)
            {
                _metrics.text = string.Format(LocalizationService.Get("game.book_lesson.coop_metrics"), _lesson.OrderDone ? 1 : 0, _lesson.Crisis, _lesson.CrisisMax, _lesson.Remaining);
                _status.text = _lesson.Failed ? LocalizationService.Get("game.book_lesson.coop_failed") :
                    _lesson.OrderDone ? LocalizationService.Get("game.book_lesson.coop_done") :
                    _lesson.CanAlly ? LocalizationService.Get("game.book_lesson.coop_ask") : LocalizationService.Get("game.book_lesson.coop_build");
                _takeaway.text = LocalizationService.Get("game.book_lesson.coop_takeaway");
            }
            else
            {
                int route = _lesson.SelectedRoute;
                int toll = _lesson.RouteToll(route);
                _comparison.text = string.Format(LocalizationService.Get("game.book_lesson.compare"),
                    _lesson.RouteRounds(BookLesson.Upper), _lesson.RouteToll(BookLesson.Upper),
                    _lesson.RouteRounds(BookLesson.Lower), _lesson.RouteToll(BookLesson.Lower));
                _metrics.text = toll < 0 ? LocalizationService.Get("game.book_lesson.no_route") :
                    string.Format(LocalizationService.Get("game.book_lesson.magnate_metrics"),
                        route == BookLesson.Upper ? LocalizationService.Get("game.book_lesson.upper") : LocalizationService.Get("game.book_lesson.lower"),
                        _lesson.RouteSegments(route), _lesson.RouteRounds(route), BookLesson.Reward, toll, BookLesson.Reward - toll);
                if (toll >= 0 && _lesson.Delivered)
                    _metrics.text += " · " + string.Format(LocalizationService.Get("game.book_lesson.earned"), BookLesson.Reward - toll);
                _status.text = _lesson.Delivered ? LocalizationService.Get("game.book_lesson.magnate_done") :
                    _lesson.Driving ? LocalizationService.Get("game.book_lesson.magnate_driving") :
                    _lesson.ReadyToDispatch ? LocalizationService.Get("game.book_lesson.magnate_ready") : LocalizationService.Get("game.book_lesson.magnate_build");
                _takeaway.text = LocalizationService.Get("game.book_lesson.magnate_takeaway");
            }
            _status.style.color = _lesson.Failed ? GameColors.Danger : _lesson.Complete ? GameColors.Success : Theme.Text;
            _board.MarkDirtyRepaint();
        }

        Vector2 At(int index) => new Vector2(Points[index].x * _board.contentRect.width, Points[index].y * _board.contentRect.height);
        static void Line(Painter2D p, Vector2 a, Vector2 b)
        {
            p.BeginPath(); p.MoveTo(a); p.LineTo(b); p.Stroke();
        }
        static void Dot(Painter2D p, Vector2 at, float radius, Color color)
        {
            p.fillColor = color;
            p.BeginPath(); p.Arc(at, radius, Angle.Degrees(0), Angle.Degrees(360)); p.ClosePath(); p.Fill();
        }

        void Draw(MeshGenerationContext context)
        {
            var p = context.painter2D;
            float w = _board.contentRect.width, h = _board.contentRect.height;
            if (w <= 1f || h <= 1f) return;
            p.strokeColor = new Color(.18f,.24f,.29f,.8f);
            p.lineWidth = 1f;
            for (int x = 30; x < w; x += 38) Line(p, new Vector2(x,0), new Vector2(x,h));
            for (int y = 30; y < h; y += 38) Line(p, new Vector2(0,y), new Vector2(w,y));
            p.lineCap = LineCap.Round;
            int active = _lesson.Mode == GameMode.Classic ? _lesson.BestRoute :
                _lesson.Mode == GameMode.Coop ? _lesson.OrderDone ? BookLesson.Lower : -1 :
                _lesson.RouteConnected(_lesson.SelectedRoute) ? _lesson.SelectedRoute : -1;
            for (int i = 0; i < _roads.Length; i++)
            {
                if (!_lesson.VisibleRoad(i)) continue;
                var a = At(From[i]); var b = At(To[i]);
                int state = _lesson.Road(i);
                bool highlight = active >= 0 && i >= BookLesson.FirstRoad(active) && i < BookLesson.RoadEnd(active);
                if (highlight)
                {
                    p.strokeColor = GameColors.Success; p.lineWidth = 18f; Line(p,a,b);
                }
                p.strokeColor = state == 0 ? new Color(.48f,.55f,.60f) : Palette.PlayerColor(state == 1 ? 0 : 1);
                p.lineWidth = state == 3 ? 13f : 8f;
                if (state != 0) Line(p,a,b);
                else for (int k = 0; k < 10; k += 2) Line(p,Vector2.Lerp(a,b,k/10f),Vector2.Lerp(a,b,(k+1)/10f));
            }
            for (int i = 0; i < Points.Length; i++)
            {
                if ((i == 1 || i == 2) && !_lesson.VisibleRoad(0)) continue;
                Dot(p, At(i), 13f, Theme.Background);
                Dot(p, At(i), 9f, i == 0 || i == 4 ? Theme.Gold : Theme.TextDim);
            }
            if (_lesson.Mode == GameMode.Magnate)
            {
                int route = _lesson.SelectedRoute;
                int first = BookLesson.FirstRoad(route), count = BookLesson.RoadEnd(route) - first;
                float t = Mathf.Clamp01(_lesson.Travel) * count;
                int edge = Math.Min(count - 1, Mathf.FloorToInt(t));
                var pos = Vector2.Lerp(At(From[first+edge]), At(To[first+edge]), t-edge);
                // Gold truck marker, wheels and cargo box drawn in UI Toolkit.
                pos.y -= 24f;
                p.strokeColor = Theme.Gold; p.lineWidth = 14f;
                Line(p, pos + new Vector2(-13,0), pos + new Vector2(12,0));
                p.strokeColor = Theme.Text; p.lineWidth = 10f;
                Line(p, pos + new Vector2(7,0), pos + new Vector2(14,0));
                Dot(p, pos + new Vector2(-9,8), 4f, Theme.Background);
                Dot(p, pos + new Vector2(10,8), 4f, Theme.Background);
            }
        }
    }
}
