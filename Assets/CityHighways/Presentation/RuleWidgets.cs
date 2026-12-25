using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Карточка с двумя сторонами: клик переворачивает её (сжатие по ширине → смена стороны → раскрытие).
    /// Лицо — иконка и название, оборот — числа и применение.
    /// </summary>
    public sealed class FlipCard : VisualElement
    {
        readonly VisualElement _front;
        readonly VisualElement _back;
        bool _flipped, _busy;

        public FlipCard(float width, float height, VisualElement front, VisualElement back)
        {
            style.width = width;
            style.height = height;
            style.flexShrink = 0f;
            pickingMode = PickingMode.Position;
            _front = front;
            _back = back;
            foreach (var side in new[] { front, back })
            {
                side.style.position = Position.Absolute;
                side.style.left = 0f;
                side.style.top = 0f;
                side.style.right = 0f;
                side.style.bottom = 0f;
                side.pickingMode = PickingMode.Ignore;
                Add(side);
            }
            Ui.Show(back, false);
            Ui.Transitions(this, 0.16f, "scale", "translate");
            RegisterCallback<PointerEnterEvent>(_ =>
            {
                style.translate = new Translate(new Length(0f), new Length(-4f));
                Ui.Hovered?.Invoke();
            });
            RegisterCallback<PointerLeaveEvent>(_ => style.translate = new Translate(new Length(0f), new Length(0f)));
            RegisterCallback<ClickEvent>(_ => Flip());
        }

        public void Flip()
        {
            if (_busy) return;
            _busy = true;
            Ui.ButtonClicked?.Invoke();
            style.scale = new Scale(new Vector3(0.02f, 1f, 1f));
            schedule.Execute(() =>
            {
                _flipped = !_flipped;
                Ui.Show(_front, !_flipped);
                Ui.Show(_back, _flipped);
                style.scale = new Scale(Vector3.one);
                _busy = false;
            }).ExecuteLater(Ui.ReducedMotion ? 10 : 170);
        }
    }

    /// <summary>Стрелка между шагами схемы: линия с наконечником (в шрифте нет надёжных стрелок).</summary>
    public sealed class FlowArrow : VisualElement
    {
        readonly Color _color;
        readonly bool _down;

        public FlowArrow(float width, float height, Color color, bool down = false)
        {
            _color = color;
            _down = down;
            style.width = width;
            style.height = height;
            style.flexShrink = 0f;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext context)
        {
            var r = contentRect;
            if (r.width < 4f || r.height < 4f) return;
            var p = context.painter2D;
            p.strokeColor = _color;
            p.lineWidth = 3f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            Vector2 a, b, side;
            if (_down)
            {
                a = new Vector2(r.center.x, r.yMin + 4f);
                b = new Vector2(r.center.x, r.yMax - 4f);
                side = new Vector2(7f, -9f);
            }
            else
            {
                a = new Vector2(r.xMin + 4f, r.center.y);
                b = new Vector2(r.xMax - 4f, r.center.y);
                side = new Vector2(-9f, 7f);
            }
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
            p.BeginPath();
            if (_down)
            {
                p.MoveTo(b + new Vector2(-side.x, side.y));
                p.LineTo(b);
                p.LineTo(b + side);
            }
            else
            {
                p.MoveTo(b + new Vector2(side.x, -side.y));
                p.LineTo(b);
                p.LineTo(b + side);
            }
            p.Stroke();
        }
    }

    /// <summary>
    /// Короткая зацикленная анимация вместо видео: дорога строится участок за участком, затем её улучшают
    /// до магистрали (вспыхивает оранжевая рамка), и всё начинается снова. Живёт, пока видна на экране.
    /// </summary>
    public sealed class RoadBuildAnimation : VisualElement
    {
        // Phase 0..N-1 builds individual segments, N is the completed road, N+1 is the highway.
        internal readonly struct Frame
        {
            internal readonly int Stage, Built;
            internal readonly float Fraction, Glow;
            internal readonly bool Highway;
            internal Frame(int stage, int pieces, float fraction, float glow)
            {
                Stage = stage;
                Built = Math.Min(stage, pieces);
                Fraction = fraction;
                Glow = glow;
                Highway = stage > pieces;
            }
        }

        internal const float PieceTime = .45f, Hold = 1.2f, Upgrade = 1.8f, Rest = .8f;
        readonly int _pieces;
        readonly Color _color;
        readonly Label _caption;
        readonly bool _canUpgrade;
        readonly VisualElement _canvas;
        readonly Label _counter;
        readonly Button _play, _previous, _next, _restart;
        Frame _frame;
        float _time;
        bool _paused, _reduced;
        int _captionStage = -1;
        string _language;

        internal int Stage => _frame.Stage;
        internal bool Playing => !_paused && !_reduced;
        int Last => _pieces + (_canUpgrade ? 1 : 0);

        static string Text(string key) => LocalizationService.Get("menu.road_demo." + key);

        internal static float Duration(int pieces, bool canUpgrade) =>
            Math.Max(1, pieces) * PieceTime + Hold + (canUpgrade ? Upgrade : 0) + Rest;

        internal static Frame Sample(int pieces, bool canUpgrade, float elapsed)
        {
            pieces = Math.Max(1, pieces);
            float duration = Duration(pieces, canUpgrade);
            float time = elapsed >= 0 && !float.IsInfinity(elapsed) ? elapsed % duration : 0;
            float buildEnd = pieces * PieceTime;
            if (time < buildEnd)
            {
                int index = Math.Min(pieces - 1, (int)(time / PieceTime));
                return new Frame(index, pieces, Math.Max(0, Math.Min(1, time / PieceTime - index)), 0);
            }
            if (!canUpgrade || time < buildEnd + Hold) return new Frame(pieces, pieces, 1, 0);
            float upgradeTime = time - (buildEnd + Hold);
            float light = upgradeTime < Upgrade ? .5f + .5f * (float)Math.Sin(upgradeTime * 9f) : 1f;
            return new Frame(pieces + 1, pieces, 1, light);
        }

        public RoadBuildAnimation(float width, float height, int pieces, Color color, bool canUpgrade = true)
        {
            _pieces = Math.Max(1, pieces);
            _color = color;
            _canUpgrade = canUpgrade;
            name = "rules-road-animation";
            style.width = width;
            style.maxWidth = Length.Percent(100);
            style.flexShrink = 0f;
            MenuSkin.Panel(this);
            Ui.Padding(this, 8, 10);

            _canvas = new VisualElement { name = "rules-road-canvas", pickingMode = PickingMode.Ignore };
            _canvas.style.height = Mathf.Max(56, height - 58);
            _canvas.style.flexShrink = 0;
            _canvas.style.backgroundColor = MenuSkin.Inset;
            Ui.Radius(_canvas, 3f);
            _canvas.generateVisualContent += Draw;
            Add(_canvas);
            _caption = Ui.Text("", 14f, Theme.Text, true);
            _caption.name = "rules-road-caption";
            _caption.style.whiteSpace = WhiteSpace.Normal;
            _caption.style.unityTextAlign = TextAnchor.MiddleCenter;
            _caption.style.minHeight = 38;
            Add(_caption);

            var controls = Ui.Row();
            controls.style.flexWrap = Wrap.Wrap;
            controls.style.alignItems = Align.Center;
            controls.style.justifyContent = Justify.Center;
            Add(controls);
            Button Control(string key, Action action)
            {
                var button = MenuSkin.Button(Text(key), action, ButtonKind.Secondary, 14f);
                button.name = "gamepad-road-" + key;
                button.style.marginRight = button.style.marginBottom = 4;
                button.style.minHeight = 36;
                controls.Add(button);
                return button;
            }
            _previous = Control("previous", () => Seek(Stage - 1));
            _counter = Ui.Text("", 14, Theme.Gold, true);
            _counter.name = "rules-road-step";
            Ui.Padding(_counter, 0, 8);
            controls.Add(_counter);
            _next = Control("next", () => Seek(Stage + 1));
            _play = Control("pause", Toggle);
            _restart = Control("restart", Restart);

            _reduced = Ui.ReducedMotion;
            if (_reduced) Seek(_pieces);
            else Present(Sample(_pieces, _canUpgrade, 0), true);
            schedule.Execute((TimerState tick) =>
            {
                // Scheduled items are suspended on detach. Discard elapsed time while hidden.
                if (!OnScreen()) return;
                Advance(Math.Min(100L, tick.deltaTime) * .001f, Ui.ReducedMotion);
            }).Every(33);
        }

        bool OnScreen()
        {
            if (panel == null || !enabledInHierarchy || layout.width <= 0 || layout.height <= 0) return false;
            for (VisualElement element = this; element != null; element = element.parent)
            {
                if (element.resolvedStyle.display == DisplayStyle.None ||
                    element.resolvedStyle.visibility == Visibility.Hidden) return false;
                if (element is ScrollView scroll && !scroll.contentViewport.worldBound.Overlaps(worldBound)) return false;
            }
            return true;
        }

        internal void Seek(int stage)
        {
            stage = Math.Max(0, Math.Min(Last, stage));
            _paused = true;
            _time = stage < _pieces ? (stage + 1) * PieceTime :
                _pieces * PieceTime + (stage > _pieces ? Hold + Upgrade : 0);
            Present(new Frame(stage, _pieces, 1, stage > _pieces ? 1 : 0), true);
        }

        void Toggle()
        {
            if (_reduced) return;
            _paused = !_paused;
            Present(_frame, true);
        }

        void Restart()
        {
            if (_reduced) { Seek(0); return; }
            _paused = false;
            _time = 0;
            Present(Sample(_pieces, _canUpgrade, 0), true);
        }

        internal void Advance(float delta, bool reduced)
        {
            if (_reduced != reduced)
            {
                _reduced = reduced;
                if (reduced) { Seek(_pieces); return; }
                Restart();
                return;
            }
            if (!Playing || !(delta > 0) || float.IsInfinity(delta))
            {
                if (_language != LocalizationService.Language) Present(_frame, true);
                return;
            }
            _time = (_time + delta) % Duration(_pieces, _canUpgrade);
            var next = Sample(_pieces, _canUpgrade, _time);
            if (next.Stage != Stage || next.Fraction != _frame.Fraction || next.Glow != _frame.Glow ||
                _language != LocalizationService.Language) Present(next, false);
        }

        // All UI changes happen in scheduler or input callbacks. Draw reads only the snapshot.
        void Present(Frame frame, bool controlsChanged)
        {
            _frame = frame;
            if (controlsChanged || _captionStage != frame.Stage || _language != LocalizationService.Language)
            {
                if (_language != LocalizationService.Language)
                {
                    _previous.text = Text("previous");
                    _next.text = Text("next");
                    _restart.text = Text("restart");
                    _language = LocalizationService.Language;
                }
                _captionStage = frame.Stage;
                _caption.text = frame.Highway ? Text("highway") : frame.Built == _pieces ? Text("built")
                    : string.Format(Text("segment"), frame.Stage + 1, _pieces);
                _counter.text = $"{frame.Stage + 1} / {Last + 1}";
                _play.text = Text(Playing ? "pause" : "play");
                Ui.Show(_play, !_reduced);
                Ui.SetEnabled(_previous, frame.Stage > 0);
                Ui.SetEnabled(_next, frame.Stage < Last);
            }
            _canvas.MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            var r = _canvas.contentRect;
            if (!(r.width >= 56 && r.height > 0)) return;
            var frame = _frame;
            var p = context.painter2D;
            float y = r.center.y;
            float pad = Mathf.Min(r.width * .15f, 42f);
            var a = new Vector2(r.xMin + pad, y);
            var b = new Vector2(r.xMax - pad, y);
            float segment = (b.x - a.x) / _pieces;
            float gap = Mathf.Min(5f, segment * .18f);
            p.lineCap = LineCap.Round;
            if (frame.Highway)
            {
                p.strokeColor = new Color(1f, .60f, .20f, .42f + .56f * frame.Glow);
                p.lineWidth = 22f + 4f * frame.Glow;
                Line(p, a, b);
            }
            for (int i = 0; i < _pieces; i++)
            {
                var from = new Vector2(a.x + segment * i + gap, y);
                var to = new Vector2(a.x + segment * (i + 1) - gap, y);
                if (i >= frame.Built)
                {
                    p.strokeColor = new Color(1f, 1f, 1f, .22f);
                    p.lineWidth = 3f;
                    Line(p, from, to);
                }
                float fraction = i < frame.Built ? 1f : i == frame.Built ? frame.Fraction : 0f;
                if (fraction <= 0) continue;
                p.strokeColor = _color;
                p.lineWidth = 12f;
                Line(p, from, Vector2.Lerp(from, to, Ui.EaseOutCubic(fraction)));
                if (frame.Highway)
                {
                    p.strokeColor = Color.white;
                    p.lineWidth = 2;
                    Line(p, Vector2.Lerp(from, to, .28f), Vector2.Lerp(from, to, .72f));
                }
            }
            EndPoint(p, a);
            EndPoint(p, b);
        }

        static void EndPoint(Painter2D p, Vector2 spot)
        {
            p.fillColor = new Color(.08f, .09f, .11f);
            Circle(p, spot, 13f);
            p.fillColor = new Color(.85f, .86f, .90f);
            Circle(p, spot, 9f);
        }

        static void Line(Painter2D p, Vector2 a, Vector2 b)
        {
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }

        static void Circle(Painter2D p, Vector2 c, float radius)
        {
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(0f), Angle.Degrees(360f));
            p.Fill();
        }
    }

    /// <summary>
    /// Схема для песочницы: места и дороги, по дороге можно кликнуть. Состояние дороги задаёт песочница
    /// (цвет, пунктир, рамка магистрали, подпись), а схема сообщает, по какой дороге кликнули.
    /// </summary>
    public sealed class SandboxBoard : VisualElement
    {
        public sealed class Spot
        {
            public string Id, Label;
            public Vector2 At;
            public Color Fill;
        }

        public sealed class Link
        {
            public string Id, From, To, Label;
            public Color Color;
            public bool Dashed, Frame, Highlight;
        }

        readonly Dictionary<string, Spot> _spots = new Dictionary<string, Spot>();
        readonly List<Link> _links = new List<Link>();
        public event Action<Link> Clicked;
        Link _hover, _focused;
        readonly Dictionary<string, Label> _labels = new Dictionary<string, Label>();

        internal void FocusLink(Link link)
        {
            if (_focused == link) return;
            _focused = link;
            MarkDirtyRepaint();
        }

        public IReadOnlyList<Link> Links => _links;

        public SandboxBoard(float width, float height)
        {
            style.width = width;
            style.maxWidth = Length.Percent(100);
            style.height = height;
            style.flexShrink = 0f;
            style.backgroundColor = MenuSkin.Inset;
            Ui.Radius(this, 3f);
            generateVisualContent += Draw;
            RegisterCallback<GeometryChangedEvent>(_ => PlaceLabels());
            RegisterCallback<PointerMoveEvent>(e =>
            {
                var link = Hit(e.localPosition);
                if (link == _hover) return;
                _hover = link;
                MarkDirtyRepaint();
            });
            RegisterCallback<PointerLeaveEvent>(_ =>
            {
                _hover = null;
                MarkDirtyRepaint();
            });
            RegisterCallback<ClickEvent>(e =>
            {
                if (e.button != 0) return;
                var link = Hit(e.localPosition);
                if (link == null) return;
                Ui.ButtonClicked?.Invoke();
                Clicked?.Invoke(link);
            });
        }

        public SandboxBoard Place(string id, float x, float y, Color fill, string label)
        {
            _spots[id] = new Spot { Id = id, At = new Vector2(x, y), Fill = fill, Label = label };
            return this;
        }

        public Link Road(string id, string from, string to)
        {
            var link = new Link { Id = id, From = from, To = to, Color = Color.gray, Dashed = true };
            _links.Add(link);
            return link;
        }

        /// <summary>Перерисовать после смены состояний дорог.</summary>
        public void Refresh()
        {
            MarkDirtyRepaint();
            PlaceLabels();
        }

        Vector2 P(Vector2 normalized) => new Vector2(normalized.x * contentRect.width, normalized.y * contentRect.height);

        Link Hit(Vector2 local)
        {
            Link best = null;
            float bestDistance = 16f;
            foreach (var link in _links)
            {
                var a = P(_spots[link.From].At);
                var b = P(_spots[link.To].At);
                var ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(local - a, ab) / Mathf.Max(1f, ab.sqrMagnitude));
                float distance = Vector2.Distance(local, a + ab * t);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = link;
                }
            }
            return best;
        }

        void Draw(MeshGenerationContext context)
        {
            var p = context.painter2D;
            p.lineCap = LineCap.Round;
            foreach (var link in _links)
            {
                var a = P(_spots[link.From].At);
                var b = P(_spots[link.To].At);
                if (link.Highlight)
                {
                    p.strokeColor = new Color(0.40f, 0.85f, 0.55f, 0.55f);
                    p.lineWidth = 24f;
                    Line(p, a, b);
                }
                if (link == _hover || link == _focused)
                {
                    p.strokeColor = new Color(1f, 1f, 1f, 0.18f);
                    p.lineWidth = 22f;
                    Line(p, a, b);
                }
                if (link.Frame)
                {
                    p.strokeColor = new Color(1f, 0.60f, 0.20f, 0.95f);
                    p.lineWidth = 16f;
                    Line(p, a, b);
                }
                p.strokeColor = link.Color;
                p.lineWidth = link.Dashed ? 5f : 10f;
                if (!link.Dashed) Line(p, a, b);
                else
                {
                    const int parts = 9;
                    for (int i = 0; i < parts; i += 2)
                        Line(p, Vector2.Lerp(a, b, i / (float)parts), Vector2.Lerp(a, b, (i + 1) / (float)parts));
                }
            }
            foreach (var spot in _spots.Values)
            {
                var c = P(spot.At);
                p.fillColor = new Color(0.08f, 0.09f, 0.11f);
                p.BeginPath();
                p.Arc(c, 12f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
                p.fillColor = spot.Fill;
                p.BeginPath();
                p.Arc(c, 9f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
            }
        }

        // Keep label instances across pointer changes, resets and viewport resizes.
        void PlaceLabels()
        {
            if (!(contentRect.width > 0 && contentRect.height > 0)) return;
            foreach (var spot in _spots.Values)
                Caption("spot-" + spot.Id, spot.Label, P(spot.At), false);
            foreach (var link in _links)
            {
                var center = (P(_spots[link.From].At) + P(_spots[link.To].At)) * .5f;
                Caption("link-" + link.Id, link.Label, center, true);
            }
        }

        void Caption(string id, string text, Vector2 center, bool road)
        {
            if (!_labels.TryGetValue(id, out var label))
            {
                if (string.IsNullOrEmpty(text)) return;
                label = Ui.Text("", road ? 12f : 13f, Theme.Text, true);
                label.name = "example-" + id;
                label.pickingMode = PickingMode.Ignore;
                label.style.position = Position.Absolute;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                label.style.overflow = Overflow.Hidden;
                label.style.textOverflow = TextOverflow.Ellipsis;
                label.style.whiteSpace = WhiteSpace.NoWrap;
                label.style.height = 20;
                _labels.Add(id, label);
                Add(label);
            }
            Ui.Show(label, !string.IsNullOrEmpty(text));
            label.text = text ?? "";
            float width = Mathf.Min(170, contentRect.width * (road ? .33f : .26f));
            label.style.width = width;
            label.style.left = Mathf.Clamp(center.x - width * .5f, 0, contentRect.width - width);
            label.style.top = Mathf.Clamp(center.y + (road ? -32 : 14), 0, Mathf.Max(0, contentRect.height - 20));
        }

        static void Line(Painter2D p, Vector2 a, Vector2 b)
        {
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }
    }
}
