using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Горизонтальная полоска-прогресс: заливка цветом на тёмной дорожке, ширина меняется плавно.</summary>
    public sealed class ProgressBar : VisualElement
    {
        readonly VisualElement _fill;

        public ProgressBar(float width, float height, Color color)
        {
            pickingMode = PickingMode.Ignore;
            style.width = width;
            style.height = height;
            style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
            Ui.Radius(this, height / 2f);
            style.overflow = Overflow.Hidden;
            _fill = Ui.Box();
            _fill.style.height = Length.Percent(100f);
            _fill.style.backgroundColor = color;
            Ui.Radius(_fill, height / 2f);
            Ui.Transitions(_fill, "width", "background-color");
            Add(_fill);
            Set(0f);
        }

        public void Set(float fraction, Color? color = null)
        {
            _fill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f);
            if (color.HasValue) _fill.style.backgroundColor = color.Value;
        }
    }

    /// <summary>
    /// Ресурс в верхней панели: маленькая карта-иллюстрация, полоска из делений (одно деление — одна карта)
    /// и число моноширинным шрифтом. Деления видны с одного взгляда, число — для точности.
    /// </summary>
    public sealed class ResourceChip : VisualElement
    {
        public const int Pips = 8;
        readonly VisualElement[] _pips = new VisualElement[Pips];
        readonly CardView _art;
        readonly VisualElement _meter;
        readonly VisualElement _details;

        // Budget includes the gap to the next chip; never rely on the width of the monitor.
        internal static (float art, bool pips, bool badge) Layout(float slot, float height)
        {
            bool badge = slot < 66;
            float art = Math.Min(42f, (height - 8f) * 32f / 44f);
            float available = badge ? slot - 6f : slot - 36f;
            return (Math.Max(16f, (float)Math.Floor(Math.Min(art, available))), slot >= 86f, badge);
        }

        internal void Fit(float slot, float height)
        {
            var fit = Layout(slot, height);
            style.width = Math.Max(0, slot - 4f);
            style.height = height - 4f;
            _art.style.width = fit.art;
            _art.style.height = (float)Math.Round(fit.art * 44f / 32f);
            _details.style.position = fit.badge ? Position.Absolute : Position.Relative;
            _details.style.right = fit.badge ? 1f : StyleKeyword.Auto;
            _details.style.bottom = fit.badge ? 1f : StyleKeyword.Auto;
            _details.style.marginLeft = fit.badge ? 0f : 4f;
            _details.style.backgroundColor = fit.badge ? MenuSkin.Inset : Color.clear;
            _count.style.fontSize = fit.badge ? 15 : 18;
            Ui.Show(_meter, fit.pips);
        }
        readonly Label _count;
        readonly Color _color;

        public ResourceChip(Resource resource)
        {
            pickingMode = PickingMode.Position;
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;
            name = "hand-" + resource;
            style.flexShrink = 0;
            style.justifyContent = Justify.Center;
            style.marginRight = 4;
            Ui.Radius(this, 3f);
            style.backgroundColor = new Color(0f, 0f, 0f, 0.18f);
            _color = Palette.Card(resource);
            tooltip = Palette.CardTitle(resource);

            var art = _art = new CardView(42f, 58f, false) { pickingMode = PickingMode.Ignore };
            art.Set(resource);
            Add(art);

            var column = _details = Ui.Column();
            column.style.alignItems = Align.Center;
            column.style.flexShrink = 0;
            Ui.Radius(column, 2);
            var pips = _meter = Ui.Row();
            for (int i = 0; i < Pips; i++)
            {
                var pip = Ui.Box();
                pip.style.width = 3f;
                pip.style.height = 7f;
                pip.style.marginRight = 1f;
                Ui.Radius(pip, 1.5f);
                Ui.Transitions(pip, "background-color");
                _pips[i] = pip;
                pips.Add(pip);
            }
            _count = Ui.Number("0", 18f, Theme.Text, true);
            _count.name = "hand-count";
            _count.style.unityTextAlign = TextAnchor.MiddleCenter;
            _count.style.whiteSpace = WhiteSpace.NoWrap;
            _count.style.minWidth = 22;
            column.Add(_count);
            column.Add(pips);
            Add(column);
            Fit(90, 72);
            Ui.Transitions(this, "scale");
        }

        /// <summary>Сколько карт; hidden — рука скрыта до передачи хода.</summary>
        public void Set(int count, bool hidden)
        {
            for (int i = 0; i < Pips; i++)
                _pips[i].style.backgroundColor = !hidden && i < count ? _color : new Color(1f, 1f, 1f, 0.10f);
            _count.text = hidden ? "?" : count.ToString();
            _count.style.color = hidden || count == 0 ? Theme.TextDim : Theme.Text;
            style.opacity = !hidden && count == 0 ? 0.65f : 1f;
        }

        /// <summary>Короткий «пульс», когда в руку прилетела карта.</summary>
        public void Pulse()
        {
            if (Ui.ReducedMotion) return;
            style.scale = new Scale(new Vector3(1.06f, 1.06f, 1f));
            schedule.Execute(() => style.scale = new Scale(Vector3.one)).ExecuteLater(160);
        }
    }

    /// <summary>Кнопка-значок, нарисованная кодом: «бургер» (три полоски) или шестерёнка, с подписью.</summary>
    public sealed class IconButton : Button
    {
        public new enum Glyph { Menu, Gear, Close, Plus, Minus, Fit, Left, Right, RotateLeft, RotateRight, TiltUp, TiltDown }

        readonly Glyph _glyph;
        readonly VisualElement _icon;
        Color _ink = Theme.Text;

        public IconButton(Glyph glyph, string caption, Action onClick, float iconSize = 16f) : base(() =>
        {
            Ui.ButtonClicked?.Invoke();
            onClick?.Invoke();
        })
        {
            _glyph = glyph;
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;
            style.justifyContent = Justify.Center;
            style.backgroundColor = new Color(1f, 1f, 1f, 0.06f);
            style.minHeight = 34f;
            Ui.Radius(this, 8f);
            Ui.Border(this, 0f, Color.clear);
            Ui.Margin(this, 0f);
            Ui.Padding(this, 6f, string.IsNullOrEmpty(caption) ? 8f : 12f);
            text = "";

            _icon = Ui.Box();
            _icon.style.width = iconSize;
            _icon.style.height = iconSize;
            _icon.generateVisualContent += Draw;
            Add(_icon);
            if (!string.IsNullOrEmpty(caption))
            {
                var label = Ui.Text(caption, 14f, Theme.Text, true);
                label.style.marginLeft = 8f;
                Add(label);
            }

            Ui.Transitions(this, "background-color", "translate");
            RegisterCallback<PointerEnterEvent>(_ =>
            {
                style.backgroundColor = new Color(1f, 1f, 1f, 0.14f);
                style.translate = new Translate(new Length(0f), new Length(-1.5f));
            });
            RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (panel?.focusController.focusedElement != this)
                    style.backgroundColor = new Color(1f, 1f, 1f, 0.06f);
                style.translate = new Translate(new Length(0f), new Length(0f));
            });
            // Icons in the HUD, minimap and carousel are native Buttons but
            // were missing the keyboard/controller focus treatment of Ui.Button.
            RegisterCallback<FocusInEvent>(_ =>
            {
                Ui.Border(this, 2f, Theme.Gold);
                style.backgroundColor = Theme.PanelHover;
            });
            RegisterCallback<FocusOutEvent>(_ =>
            {
                Ui.Border(this, 0f, Color.clear);
                style.backgroundColor = new Color(1f, 1f, 1f, 0.06f);
            });
        }

        public void SetInk(Color ink)
        {
            _ink = ink;
            _icon.MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            var r = _icon.contentRect;
            if (float.IsNaN(r.width) || r.width < 2f) return;
            var p = context.painter2D;
            p.strokeColor = _ink;
            p.fillColor = _ink;
            p.lineWidth = Mathf.Max(1.6f, r.width * 0.12f);
            p.lineCap = LineCap.Round;
            float w = r.width, h = r.height;
            switch (_glyph)
            {
                case Glyph.Menu:
                    for (int i = 0; i < 3; i++) Line(p, new Vector2(w * 0.12f, h * (0.22f + 0.28f * i)), new Vector2(w * 0.88f, h * (0.22f + 0.28f * i)));
                    break;
                case Glyph.Gear:
                {
                    var c = new Vector2(w / 2f, h / 2f);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        Line(p, c + d * w * 0.30f, c + d * w * 0.46f);
                    }
                    p.BeginPath();
                    p.Arc(c, w * 0.30f, Angle.Degrees(0f), Angle.Degrees(360f));
                    p.Stroke();
                    p.BeginPath();
                    p.Arc(c, w * 0.11f, Angle.Degrees(0f), Angle.Degrees(360f));
                    p.Fill();
                    break;
                }
                case Glyph.Close:
                    Line(p, new Vector2(w * 0.2f, h * 0.2f), new Vector2(w * 0.8f, h * 0.8f));
                    Line(p, new Vector2(w * 0.8f, h * 0.2f), new Vector2(w * 0.2f, h * 0.8f));
                    break;
                case Glyph.Plus:
                    Line(p, new Vector2(w * 0.5f, h * 0.18f), new Vector2(w * 0.5f, h * 0.82f));
                    Line(p, new Vector2(w * 0.18f, h * 0.5f), new Vector2(w * 0.82f, h * 0.5f));
                    break;
                case Glyph.Minus:
                    Line(p, new Vector2(w * 0.18f, h * 0.5f), new Vector2(w * 0.82f, h * 0.5f));
                    break;
                case Glyph.Left:
                    Line(p, new Vector2(w * 0.65f, h * 0.15f), new Vector2(w * 0.3f, h * 0.5f));
                    Line(p, new Vector2(w * 0.3f, h * 0.5f), new Vector2(w * 0.65f, h * 0.85f));
                    break;
                case Glyph.Right:
                    Line(p, new Vector2(w * 0.35f, h * 0.15f), new Vector2(w * 0.7f, h * 0.5f));
                    Line(p, new Vector2(w * 0.7f, h * 0.5f), new Vector2(w * 0.35f, h * 0.85f));
                    break;
                case Glyph.RotateLeft:
                case Glyph.RotateRight:
                {
                    // Дуга почти по кругу и стрелка на её конце — «повернуть карту».
                    bool left = _glyph == Glyph.RotateLeft;
                    var c = new Vector2(w / 2f, h / 2f);
                    float radius = w * 0.34f;
                    float start = left ? -60f : 240f, end = left ? 200f : -20f;
                    p.BeginPath();
                    p.Arc(c, radius, Angle.Degrees(Mathf.Min(start, end)), Angle.Degrees(Mathf.Max(start, end)));
                    p.Stroke();
                    float tip = (left ? start : end) * Mathf.Deg2Rad;
                    var at = c + new Vector2(Mathf.Cos(tip), Mathf.Sin(tip)) * radius;
                    var tangent = new Vector2(-Mathf.Sin(tip), Mathf.Cos(tip)) * (left ? -1f : 1f);
                    var side = new Vector2(-tangent.y, tangent.x);
                    Line(p, at, at - tangent * w * 0.22f + side * w * 0.16f);
                    Line(p, at, at - tangent * w * 0.22f - side * w * 0.16f);
                    break;
                }
                case Glyph.TiltUp:
                    Line(p, new Vector2(w * 0.15f, h * 0.65f), new Vector2(w * 0.5f, h * 0.3f));
                    Line(p, new Vector2(w * 0.5f, h * 0.3f), new Vector2(w * 0.85f, h * 0.65f));
                    break;
                case Glyph.TiltDown:
                    Line(p, new Vector2(w * 0.15f, h * 0.35f), new Vector2(w * 0.5f, h * 0.7f));
                    Line(p, new Vector2(w * 0.5f, h * 0.7f), new Vector2(w * 0.85f, h * 0.35f));
                    break;
                default: // Fit — рамка «показать всё»
                    Line(p, new Vector2(w * 0.15f, h * 0.38f), new Vector2(w * 0.15f, h * 0.15f));
                    Line(p, new Vector2(w * 0.15f, h * 0.15f), new Vector2(w * 0.38f, h * 0.15f));
                    Line(p, new Vector2(w * 0.62f, h * 0.15f), new Vector2(w * 0.85f, h * 0.15f));
                    Line(p, new Vector2(w * 0.85f, h * 0.15f), new Vector2(w * 0.85f, h * 0.38f));
                    Line(p, new Vector2(w * 0.85f, h * 0.62f), new Vector2(w * 0.85f, h * 0.85f));
                    Line(p, new Vector2(w * 0.85f, h * 0.85f), new Vector2(w * 0.62f, h * 0.85f));
                    Line(p, new Vector2(w * 0.38f, h * 0.85f), new Vector2(w * 0.15f, h * 0.85f));
                    Line(p, new Vector2(w * 0.15f, h * 0.85f), new Vector2(w * 0.15f, h * 0.62f));
                    break;
            }
        }

        static void Line(Painter2D p, Vector2 a, Vector2 b)
        {
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }
    }

    /// <summary>
    /// Карусель карточек со swipe-навигацией: тянуть мышью (или пальцем) влево-вправо, колесо, стрелки.
    /// Отпущенная лента доезжает до ближайшей карточки (с учётом скорости броска). Клик по карточке
    /// после перетаскивания не считается — см. WasDragged.
    /// </summary>
    public sealed class CardCarousel : VisualElement
    {
        readonly VisualElement _viewport;
        readonly VisualElement _strip;
        readonly IconButton _prev, _next;
        readonly VisualElement _dots;
        readonly float _step;      // ширина карточки с промежутком
        float _offset;             // текущий сдвиг ленты
        float _maxOffset;
        int _count;

        bool _tracking, _dragging;
        int _pointer = -1;
        float _downX, _downOffset, _lastX, _lastTime, _velocity;

        /// <summary>Последнее нажатие превратилось в перетаскивание — клик по карточке игнорировать.</summary>
        public bool WasDragged { get; private set; }
        /// <summary>Лента встала на новую карточку (для звука).</summary>
        public event Action Snapped;

        public CardCarousel(float cardWidth, float gap)
        {
            _step = cardWidth + gap;
            style.flexDirection = FlexDirection.Column;
            pickingMode = PickingMode.Ignore;

            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            Add(row);

            _prev = new IconButton(IconButton.Glyph.Left, "", () => Step(-1), 12f);
            _prev.style.marginRight = 8f;
            row.Add(_prev);

            _viewport = new VisualElement();
            _viewport.style.minWidth = 0f;
            _viewport.style.flexGrow = 1f;
            _viewport.style.flexShrink = 1f;
            _viewport.style.overflow = Overflow.Hidden;
            _viewport.pickingMode = PickingMode.Position;
            row.Add(_viewport);

            _strip = Ui.Row();
            _strip.style.alignItems = Align.Stretch;
            _strip.style.paddingTop = 6f;
            _strip.style.paddingBottom = 10f;
            _strip.style.paddingLeft = 4f;
            _strip.style.flexShrink = 0f;
            _viewport.Add(_strip);

            _next = new IconButton(IconButton.Glyph.Right, "", () => Step(1), 12f);
            _next.style.marginLeft = 8f;
            row.Add(_next);

            _dots = Ui.Row();
            _dots.style.justifyContent = Justify.Center;
            _dots.style.marginTop = 2f;
            Add(_dots);

            _viewport.RegisterCallback<GeometryChangedEvent>(_ => Recalculate());
            _strip.RegisterCallback<GeometryChangedEvent>(_ => Recalculate());
            // Keyboard/gamepad focus must move the horizontal strip to the
            // selected card; pointer dragging and wheel scrolling stay intact.
            _strip.RegisterCallback<FocusInEvent>(evt =>
            {
                int index = FocusedCardIndex(_strip, evt.target as VisualElement);
                if (index >= 0) SnapTo(index);
            });
            // Нажатие ловим на «спуске» события, чтобы заметить перетаскивание раньше карточек.
            _viewport.RegisterCallback<PointerDownEvent>(OnDown, TrickleDown.TrickleDown);
            _viewport.RegisterCallback<PointerMoveEvent>(OnMove, TrickleDown.TrickleDown);
            _viewport.RegisterCallback<PointerUpEvent>(OnUp, TrickleDown.TrickleDown);
            _viewport.RegisterCallback<WheelEvent>(e =>
            {
                // A vertical wheel scrolls the surrounding contracts page.
                // Only an intentional horizontal wheel/touchpad gesture moves cards.
                if (!ShouldCaptureWheel(e.delta.x, e.delta.y, _maxOffset > 1f)) return;
                Step(e.delta.x > 0f ? 1 : -1);
                e.StopPropagation();
            });
        }

        public static bool ShouldCaptureWheel(float x, float y, bool scrollable) =>
            scrollable && Mathf.Abs(x) >= 0.1f && Mathf.Abs(x) > Mathf.Abs(y);

        /// <summary>Resolve a focused nested element to a direct card slot.</summary>
        public static int FocusedCardIndex(VisualElement strip, VisualElement element)
        {
            if (strip == null || element == null) return -1;
            var card = element;
            while (card != null && card.parent != strip) card = card.parent;
            return card == null ? -1 : strip.IndexOf(card);
        }

        /// <summary>Заменить карточки; положение ленты сохраняется (в пределах новой длины).</summary>
        public void SetCards(IEnumerable<VisualElement> cards)
        {
            _strip.Clear();
            _count = 0;
            foreach (var card in cards)
            {
                card.style.flexShrink = 0f;
                _strip.Add(card);
                _count++;
            }
            for (int i = 0; i < _strip.childCount; i++)
                _strip[i].style.marginRight = i < _strip.childCount - 1 ? Mathf.Max(0f, _step - CardWidthOf(_strip[i])) : 0f;
            Recalculate();
        }

        float CardWidthOf(VisualElement card)
        {
            var w = card.style.width.value.value;
            return w > 0f ? w : _step;
        }

        void Recalculate()
        {
            float viewport = _viewport.resolvedStyle.width;
            float content = _count * _step;
            _maxOffset = float.IsNaN(viewport) ? 0f : Mathf.Max(0f, content - viewport + 8f);
            Apply(Mathf.Clamp(_offset, 0f, _maxOffset), false);
            bool scrollable = _maxOffset > 1f;
            Ui.SetEnabled(_prev, scrollable && _offset > 1f);
            Ui.SetEnabled(_next, scrollable && _offset < _maxOffset - 1f);
            Ui.Show(_prev, scrollable);
            Ui.Show(_next, scrollable);
            UpdateDots();
        }

        int Positions => _maxOffset <= 1f ? 1 : Mathf.CeilToInt(_maxOffset / _step) + 1;
        int Current => Mathf.Clamp(Mathf.RoundToInt(_offset / _step), 0, Positions - 1);

        void UpdateDots()
        {
            int positions = Positions;
            if (_dots.childCount != positions)
            {
                _dots.Clear();
                for (int i = 0; i < positions; i++)
                {
                    var dot = Ui.Box();
                    dot.style.width = 6f;
                    dot.style.height = 6f;
                    dot.style.marginLeft = 3f;
                    dot.style.marginRight = 3f;
                    Ui.Radius(dot, 3f);
                    Ui.Transitions(dot, "background-color", "width");
                    _dots.Add(dot);
                }
            }
            Ui.Show(_dots, positions > 1);
            int current = Current;
            for (int i = 0; i < _dots.childCount; i++)
            {
                bool on = i == current;
                _dots[i].style.backgroundColor = on ? Theme.Accent : new Color(1f, 1f, 1f, 0.25f);
                _dots[i].style.width = on ? 16f : 6f;
            }
        }

        /// <summary>Сдвинуть ленту на n карточек.</summary>
        public void Step(int n) => SnapTo(Current + n);

        void SnapTo(int index)
        {
            int before = Current;
            float target = Mathf.Clamp(index * _step, 0f, _maxOffset);
            Apply(target, true);
            Recalculate();
            if (Current != before) Snapped?.Invoke();
        }

        void Apply(float offset, bool animate)
        {
            _offset = offset;
            Ui.Transitions(_strip, animate ? Theme.TransitionSeconds : 0f, "translate");
            _strip.style.translate = new Translate(new Length(-offset), new Length(0f));
        }

        void OnDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            _tracking = true;
            _dragging = false;
            WasDragged = false;
            _pointer = e.pointerId;
            _downX = e.position.x;
            _downOffset = _offset;
            _lastX = e.position.x;
            _lastTime = Time.realtimeSinceStartup;
            _velocity = 0f;
        }

        void OnMove(PointerMoveEvent e)
        {
            if (!_tracking || e.pointerId != _pointer) return;
            float dx = e.position.x - _downX;
            if (!_dragging && Mathf.Abs(dx) > 6f && _maxOffset > 1f)
            {
                _dragging = true;
                WasDragged = true;
                _viewport.CapturePointer(_pointer);
            }
            if (!_dragging) return;
            float now = Time.realtimeSinceStartup;
            float dt = Mathf.Max(0.001f, now - _lastTime);
            _velocity = Mathf.Lerp(_velocity, (e.position.x - _lastX) / dt, 0.5f);
            _lastX = e.position.x;
            _lastTime = now;
            // За краями лента тянется с сопротивлением.
            float raw = _downOffset - dx;
            if (raw < 0f) raw *= 0.35f;
            else if (raw > _maxOffset) raw = _maxOffset + (raw - _maxOffset) * 0.35f;
            Apply(raw, false);
            e.StopPropagation();
        }

        void OnUp(PointerUpEvent e)
        {
            if (!_tracking || e.pointerId != _pointer) return;
            _tracking = false;
            if (!_dragging) return;
            _dragging = false;
            if (_viewport.HasPointerCapture(_pointer)) _viewport.ReleasePointer(_pointer);
            // Бросок: учитываем скорость — быстрый swipe перелистывает дальше.
            float projected = _offset - _velocity * 0.18f;
            SnapTo(Mathf.RoundToInt(projected / _step));
            e.StopPropagation();
        }
    }

    /// <summary>
    /// Мини-карта в углу поля: районы, река, МКАД, дороги цветами владельцев и рамка того, что видно на поле.
    /// Клик или перетаскивание — перейти к месту; кнопки — приблизить, отдалить, показать всё.
    /// </summary>
    public sealed class MiniMapView : VisualElement
    {
        readonly MapView _map;
        readonly VisualElement _canvas;
        readonly Button _searchToggle;
        readonly VisualElement _searchPanel;
        readonly TextField _searchField;
        readonly ScrollView _searchResults;
        readonly Vector2[] _corners = new Vector2[4];
        Game _game;
        bool _dragging;

        public MiniMapView(MapView map, float width, float height, float scale = 1f)
        {
            _map = map;
            scale = DisplaySettings.NormalizeUiScale(scale);
            style.width = Mathf.Max(Mathf.Min(200f, width), width * scale);
            style.flexDirection = FlexDirection.Column;
            style.backgroundColor = Theme.PanelGlass;
            Ui.Radius(this, 10f);
            Ui.Border(this, 1f, Theme.Line);
            Ui.Padding(this, 6f, 6f);
            Ui.Shadow(this, 10f);

            _canvas = new VisualElement { name = "minimap-canvas" };
            _canvas.style.height = height * scale;
            _canvas.style.backgroundColor = new Color(0.12f, 0.20f, 0.14f);
            Ui.Radius(_canvas, 6f);
            _canvas.generateVisualContent += Draw;
            Add(_canvas);

            var buttons = Ui.Row();
            buttons.style.marginTop = 6f;
            buttons.style.justifyContent = Justify.SpaceBetween;
            var caption = Ui.Text(LocalizationService.Language == "en" ? "Minimap" : "Мини-карта", 12f, Theme.TextDim, true);
            caption.style.flexGrow = 1f;
            buttons.Add(caption);
            var zoomOut = new IconButton(IconButton.Glyph.Minus, "", () => _map.ZoomBy(1f / 1.4f), 12f);
            zoomOut.tooltip = LocalizationService.Language == "en" ? "Zoom out" : "Отдалить";
            var zoomIn = new IconButton(IconButton.Glyph.Plus, "", () => _map.ZoomBy(1.4f), 12f);
            zoomIn.tooltip = LocalizationService.Language == "en" ? "Zoom in" : "Приблизить";
            zoomIn.style.marginLeft = 4f;
            var fit = new IconButton(IconButton.Glyph.Fit, "", _map.ResetView, 12f);
            fit.tooltip = LocalizationService.Language == "en" ? "Fit the entire map" : "Показать всю карту";
            fit.style.marginLeft = 4f;
            buttons.Add(zoomOut);
            buttons.Add(zoomIn);
            buttons.Add(fit);
            Add(buttons);

            // Камера 3D-города: поворот, компас (клик — север сверху), наклон. Без 3D ряд скрыт.
            _cameraRow = Ui.Row();
            _cameraRow.style.marginTop = 6f;
            _cameraRow.style.justifyContent = Justify.SpaceBetween;
            var cameraCaption = Ui.Text(LocalizationService.Language == "en" ? "Camera" : "Камера", 12f, Theme.TextDim, true);
            cameraCaption.name = "minimap-camera-caption";
            cameraCaption.style.flexGrow = 1f;
            cameraCaption.style.flexShrink = 0f;
            cameraCaption.style.whiteSpace = WhiteSpace.NoWrap;
            string left = DisplaySettings.CameraKey(DisplaySettings.Active, CameraAction.RotateLeft).ToString();
            string right = DisplaySettings.CameraKey(DisplaySettings.Active, CameraAction.RotateRight).ToString();
            string up = DisplaySettings.CameraKey(DisplaySettings.Active, CameraAction.TiltUp).ToString();
            string down = DisplaySettings.CameraKey(DisplaySettings.Active, CameraAction.TiltDown).ToString();
            string north = DisplaySettings.CameraKey(DisplaySettings.Active, CameraAction.NorthUp).ToString();
            bool english = LocalizationService.Language == "en";
            string dragButton = DisplaySettings.Active?.leftDragRotates == false ? "right mouse button" : "left mouse button";
            cameraCaption.tooltip = english
                ? $"Drag with the {dragButton} to rotate and tilt, scroll to zoom. {left}/{right}: rotate, {up}/{down}: tilt, {north}: north up."
                : $"Тяните {DisplaySettings.RotateButtonText} — крутить и наклонять, колесо — приближать. {left}/{right} — поворот, {up}/{down} — наклон, {north} — север.";
            cameraCaption.pickingMode = PickingMode.Position;
            _cameraRow.Add(cameraCaption);
            IconButton CameraButton(IconButton.Glyph glyph, string hint, Action click)
            {
                var button = new IconButton(glyph, "", click, 12f);
                button.tooltip = hint;
                button.style.marginLeft = 2f;
                button.style.paddingLeft = button.style.paddingRight = 6f;
                _cameraRow.Add(button);
                return button;
            }
            CameraButton(IconButton.Glyph.RotateLeft, english ? $"Rotate left ({left})" : $"Повернуть влево ({left})", () => _map.RotateBy(-45f));
            _compass = new VisualElement();
            _compass.style.width = 30f;
            _compass.style.height = 30f;
            _compass.style.marginLeft = 2f;
            _compass.pickingMode = PickingMode.Position;
            _compass.tooltip = english ? $"North up ({north})" : $"Север сверху ({north})";
            _compass.generateVisualContent += DrawCompass;
            _compass.RegisterCallback<ClickEvent>(_ => _map.ResetCamera());
            GamepadSelectable.Attach(_compass, _map.ResetCamera);
            _cameraRow.Add(_compass);
            CameraButton(IconButton.Glyph.RotateRight, english ? $"Rotate right ({right})" : $"Повернуть вправо ({right})", () => _map.RotateBy(45f));
            CameraButton(IconButton.Glyph.TiltDown, english ? $"Tilt toward top-down ({down})" : $"Ближе к виду сверху ({down})", () => _map.TiltBy(-10f));
            CameraButton(IconButton.Glyph.TiltUp, english ? $"Tilt toward horizon ({up})" : $"Ближе к горизонту ({up})", () => _map.TiltBy(10f));
            Add(_cameraRow);
            Ui.Show(_cameraRow, false);

            _searchToggle = Ui.Button(LocalizationService.Get("game.map.search"), () =>
                ShowSearch(_searchPanel.style.display.value != DisplayStyle.Flex), ButtonKind.Ghost, 12f);
            _searchToggle.name = "minimap-search-toggle";
            _searchToggle.style.marginTop = 4f;
            _searchToggle.SetEnabled(false);
            Add(_searchToggle);
            _searchPanel = Ui.Column();
            _searchField = new TextField { name = "minimap-search-field", maxLength = 72 };
            _searchField.tooltip = LocalizationService.Get("game.map.search.hint");
            _searchField.RegisterValueChangedCallback(_ => RefreshSearch());
            _searchPanel.Add(_searchField);
            _searchResults = new ScrollView { name = "minimap-search-results" };
            _searchResults.style.maxHeight = 144f;
            _searchPanel.Add(_searchResults);
            Ui.Show(_searchPanel, false);
            Add(_searchPanel);

            _canvas.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                _dragging = true;
                _canvas.CapturePointer(e.pointerId);
                Jump(e.localPosition);
            });
            _canvas.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_dragging) Jump(e.localPosition);
            });
            _canvas.RegisterCallback<PointerUpEvent>(e =>
            {
                _dragging = false;
                if (_canvas.HasPointerCapture(e.pointerId)) _canvas.ReleasePointer(e.pointerId);
            });
            map.ViewChanged += () =>
            {
                _canvas.MarkDirtyRepaint();
                _compass.MarkDirtyRepaint();
                if ((_cameraRow.style.display == DisplayStyle.Flex) != _map.CanRotate) Ui.Show(_cameraRow, _map.CanRotate);
            };
        }

        readonly VisualElement _cameraRow, _compass;

        /// <summary>Компас: кольцо и стрелка — красный конец смотрит туда, где на экране север карты.</summary>
        void DrawCompass(MeshGenerationContext context)
        {
            var r = _compass.contentRect;
            if (float.IsNaN(r.width) || r.width < 4f) return;
            var p = context.painter2D;
            var c = r.center;
            float radius = Mathf.Min(r.width, r.height) / 2f - 1f;
            p.fillColor = new Color(1f, 1f, 1f, 0.08f);
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(0f), Angle.Degrees(360f));
            p.Fill();
            p.strokeColor = new Color(1f, 1f, 1f, 0.35f);
            p.lineWidth = 1.2f;
            p.Stroke();
            var north = _map.NorthDirection();
            var side = new Vector2(-north.y, north.x);
            float len = radius * 0.78f, half = radius * 0.26f;
            p.fillColor = new Color(0.92f, 0.26f, 0.22f);
            p.BeginPath();
            p.MoveTo(c + north * len);
            p.LineTo(c + side * half);
            p.LineTo(c - side * half);
            p.ClosePath();
            p.Fill();
            p.fillColor = new Color(0.85f, 0.87f, 0.9f);
            p.BeginPath();
            p.MoveTo(c - north * len);
            p.LineTo(c + side * half);
            p.LineTo(c - side * half);
            p.ClosePath();
            p.Fill();
        }

        public void SetGame(Game game)
        {
            _game = game;
            _searchToggle.SetEnabled(game != null);
            ShowSearch(false);
            Refresh();
        }

        void ShowSearch(bool visible)
        {
            Ui.Show(_searchPanel, visible);
            if (visible)
            {
                RefreshSearch();
                _searchField.Focus();
            }
            else
            {
                _searchField.SetValueWithoutNotify("");
                _searchResults.Clear();
            }
        }

        void RefreshSearch()
        {
            _searchResults.Clear();
            string query = _searchField.value;
            if (string.IsNullOrWhiteSpace(query))
            {
                _searchResults.Add(Ui.Text(LocalizationService.Get("game.map.search.hint"), 12f, Theme.TextDim));
                return;
            }
            var matches = FindOpenLocations(_game, query);
            if (matches.Length == 0)
                _searchResults.Add(Ui.Text(LocalizationService.Get("game.map.search.empty"), 12f, Theme.TextDim));
            foreach (var location in matches)
            {
                string district = CityMapText.Name(_game.Map.DistrictName(location.DistrictId));
                var button = Ui.Button(CityMapText.Name(location.Name) + "\n" + district, () =>
                {
                    if (_game?.IsLocationOpen(location.Id) != true) return;
                    _map.CenterOn(new Vector2(location.X, location.Y));
                    ShowSearch(false);
                    _searchToggle.Focus();
                }, ButtonKind.Ghost, 12f);
                button.name = "minimap-search-location-" + location.Id;
                button.style.whiteSpace = WhiteSpace.Normal;
                _searchResults.Add(button);
            }
        }

        internal static Location[] FindOpenLocations(Game game, string query)
        {
            if (game == null || string.IsNullOrWhiteSpace(query)) return Array.Empty<Location>();
            string term = NormalizeSearch(query.Trim());
            return game.Map.Locations
                .Where(location => game.IsLocationOpen(location.Id))
                .Select(location => (location, rank: Math.Min(
                    MatchRank(NormalizeSearch(location.Name), term),
                    MatchRank(NormalizeSearch(CityMapText.Name(location.Name)), term))))
                .Where(match => match.rank < 3)
                .OrderBy(match => match.rank)
                .ThenBy(match => match.location.Id, StringComparer.Ordinal)
                .Take(5)
                .Select(match => match.location)
                .ToArray();
        }

        static string NormalizeSearch(string name) => (name ?? "").Replace('ё', 'е').Replace('Ё', 'Е');

        static int MatchRank(string name, string term)
        {
            if (name.Equals(term, StringComparison.OrdinalIgnoreCase)) return 0;
            if (name.StartsWith(term, StringComparison.OrdinalIgnoreCase)) return 1;
            return name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ? 2 : 3;
        }

        /// <summary>Свой рисунок поверх мини-карты: (painter, перевод координат карты 0..1 в мини-карту).</summary>
        public Action<Painter2D, Func<float, float, Vector2>> Extra;

        public void Refresh() => _canvas.MarkDirtyRepaint();

        Rect Area
        {
            get
            {
                var r = _canvas.contentRect;
                const float pad = 6f;
                return new Rect(r.x + pad, r.y + pad, r.width - 2f * pad, r.height - 2f * pad);
            }
        }

        Vector2 ToMini(float x, float y)
        {
            var a = Area;
            return new Vector2(a.x + x * a.width, a.y + y * a.height);
        }

        void Jump(Vector2 local)
        {
            var a = Area;
            if (a.width < 2f) return;
            _map.CenterOn(new Vector2((local.x - a.x) / a.width, (local.y - a.y) / a.height));
        }

        void Draw(MeshGenerationContext context)
        {
            if (_game == null || float.IsNaN(_canvas.contentRect.width) || _canvas.contentRect.width < 20f) return;
            var p = context.painter2D;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            var map = _game.Map;

            // Кольцо карты (МКАД, A10) и реки.
            if (map.Ring != null)
            {
                p.strokeColor = new Color(1f, 1f, 1f, 0.18f);
                p.lineWidth = 1.5f;
                p.BeginPath();
                for (int i = 0; i <= 64; i++)
                {
                    float a = i * Mathf.PI * 2f / 64f;
                    var point = ToMini(map.Ring.CX + Mathf.Cos(a) * map.Ring.RX, map.Ring.CY + Mathf.Sin(a) * map.Ring.RY);
                    if (i == 0) p.MoveTo(point);
                    else p.LineTo(point);
                }
                p.Stroke();
            }
            foreach (var river in map.Rivers)
            {
                if (river.Count < 2) continue;
                p.strokeColor = new Color(0.30f, 0.55f, 0.85f, 0.9f);
                p.lineWidth = 3f;
                p.BeginPath();
                p.MoveTo(ToMini(river[0].X, river[0].Y));
                for (int i = 1; i < river.Count; i++) p.LineTo(ToMini(river[i].X, river[i].Y));
                p.Stroke();
            }

            // Дороги: свободные — тонкие серые, построенные — цветом компании.
            foreach (var road in map.Roads)
            {
                if (!_game.IsRoadOpen(road.Id)) continue;
                var a = map.GetLocation(road.A);
                var b = map.GetLocation(road.B);
                if (a == null || b == null) continue;
                var owner = _game.GetRoadOwner(road.Id);
                p.strokeColor = !owner.HasValue ? new Color(1f, 1f, 1f, 0.22f)
                    : owner.Value >= _game.Players.Count ? MapView.PublicRoadColor : Palette.PlayerColor(owner.Value);
                p.lineWidth = owner.HasValue ? 2.4f : 1f;
                p.BeginPath();
                p.MoveTo(ToMini(a.X, a.Y));
                p.LineTo(ToMini(b.X, b.Y));
                p.Stroke();
            }

            // Места — точки цвета района.
            var districts = new Dictionary<string, int>();
            for (int i = 0; i < map.Districts.Count; i++) districts[map.Districts[i].Id] = i;
            foreach (var location in map.Locations)
            {
                if (!_game.IsLocationOpen(location.Id)) continue;
                int index = districts.TryGetValue(location.DistrictId, out var d) ? d : 0;
                p.fillColor = Palette.DistrictColor(index);
                p.BeginPath();
                p.Arc(ToMini(location.X, location.Y), 2f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
            }

            // Дополнительные отметки (грузы и фуры магната) — в координатах мини-карты.
            Extra?.Invoke(p, ToMini);

            // Рамка обзора: что сейчас видно на поле (с наклоном — трапеция).
            if (_map.Zoom > 1.01f)
            {
                _map.ViewportCorners(_corners);
                p.fillColor = new Color(1f, 1f, 1f, 0.08f);
                p.strokeColor = Theme.Accent;
                p.lineWidth = 1.6f;
                p.BeginPath();
                for (int i = 0; i < 4; i++)
                {
                    var c = new Vector2(Mathf.Clamp(_corners[i].x, -0.05f, 1.05f), Mathf.Clamp(_corners[i].y, -0.05f, 1.05f));
                    var point = ToMini(c.x, c.y);
                    if (i == 0) p.MoveTo(point);
                    else p.LineTo(point);
                }
                p.ClosePath();
                p.Fill();
                p.Stroke();
            }
        }
    }
}
