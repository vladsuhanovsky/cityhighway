using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    internal static class MenuSectionHeader
    {
        internal static VisualElement Build(VisualElement back, Label title, MenuIcon.Glyph glyph)
        {
            var header = Ui.Row();
            header.name = "menu-section-header";
            header.style.flexWrap = Wrap.Wrap;
            header.style.alignItems = Align.Center;
            header.style.flexShrink = 0f;
            header.style.marginBottom = 12f;
            header.style.backgroundColor = Theme.Panel;
            Ui.Padding(header, 6f, 10f);
            Ui.Radius(header, 14f);
            Ui.Border(header, 1f, Theme.Line);
            back.style.marginRight = 14f;
            back.style.marginBottom = 0f;
            header.Add(back);

            var heading = Ui.Row();
            heading.style.alignItems = Align.Center;
            heading.style.flexGrow = 1f;
            heading.style.flexShrink = 1f;
            heading.style.minWidth = 160f;
            heading.style.maxWidth = Length.Percent(100f);
            heading.style.marginRight = 10f;
            var icon = new MenuIcon(glyph, 26f, Theme.Gold);
            icon.style.marginRight = 10f;
            heading.Add(icon);
            title.style.color = Theme.Gold;
            title.style.fontSize = 29f;
            title.style.flexShrink = 1f;
            title.style.minWidth = 0f;
            title.style.whiteSpace = WhiteSpace.NoWrap;
            title.style.overflow = Overflow.Hidden;
            title.style.textOverflow = TextOverflow.Ellipsis;
            title.tooltip = title.text;
            heading.Add(title);
            header.Add(heading);
            return header;
        }
    }

    /// <summary>
    /// Значки меню, нарисованные кодом (в шрифтах игры нет эмодзи): геймпад, шапочка выпускника, глобус,
    /// открытая книга, диаграмма, шестерёнка, луна, солнце, палитра, колокольчик, крестик, силуэт города,
    /// газета, «плей» и звезда.
    /// </summary>
    public sealed class MenuIcon : VisualElement
    {
        public enum Glyph
        {
            Gamepad, Cap, Globe, Book, Chart, Gear, Moon, Sun, Palette, Bell, Close, Skyline, News, Play, Star, Person, Trophy, Coins,
            Search, Flame, Snow, Speaker, Monitor, Access, Road, Swap, Document, Envelope, Flag, Clock, Pin, Chevron, Keyboard, Box
        }

        Glyph _glyph;
        Color _color;
        int _level = 3;

        /// <summary>Для динамика: 0 — перечёркнут, 1–3 — сколько «волн» звука; для шеврона: 0 — вправо, 1 — вниз, 2 — влево.</summary>
        public int Level
        {
            get => _level;
            set
            {
                if (_level == value) return;
                _level = value;
                MarkDirtyRepaint();
            }
        }

        public void SetGlyph(Glyph glyph)
        {
            _glyph = glyph;
            MarkDirtyRepaint();
        }

        public MenuIcon(Glyph glyph, float size, Color color)
        {
            _glyph = glyph;
            _color = color;
            pickingMode = PickingMode.Ignore;
            style.width = size;
            style.height = size;
            style.flexShrink = 0f;
            generateVisualContent += Draw;
        }

        public void SetColor(Color color)
        {
            _color = color;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            var r = contentRect;
            float s = Mathf.Min(r.width, r.height);
            if (float.IsNaN(s) || s < 4f) return;
            var p = context.painter2D;
            var c = r.center;
            float u = s / 24f; // значки размечены на сетке 24×24
            Vector2 P(float x, float y) => new Vector2(c.x + (x - 12f) * u, c.y + (y - 12f) * u);
            p.strokeColor = _color;
            p.fillColor = _color;
            p.lineWidth = 2f * u;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            void Line(float x0, float y0, float x1, float y1)
            {
                p.BeginPath();
                p.MoveTo(P(x0, y0));
                p.LineTo(P(x1, y1));
                p.Stroke();
            }
            void Circle(float x, float y, float radius, bool fill)
            {
                p.BeginPath();
                p.Arc(P(x, y), radius * u, Angle.Degrees(0f), Angle.Degrees(360f));
                if (fill) p.Fill();
                else p.Stroke();
            }
            void Poly(bool fill, params float[] xy)
            {
                p.BeginPath();
                p.MoveTo(P(xy[0], xy[1]));
                for (int i = 2; i < xy.Length; i += 2) p.LineTo(P(xy[i], xy[i + 1]));
                p.ClosePath();
                if (fill) p.Fill();
                else p.Stroke();
            }

            switch (_glyph)
            {
                case Glyph.Gamepad:
                    Poly(false, 5, 8, 19, 8, 22, 17, 18, 18, 15, 14, 9, 14, 6, 18, 2, 17);
                    Line(6.5f, 11f, 9.5f, 11f);
                    Line(8f, 9.5f, 8f, 12.5f);
                    Circle(15.5f, 10.5f, 1.1f, true);
                    Circle(17.8f, 12.5f, 1.1f, true);
                    break;
                case Glyph.Cap:
                    Poly(false, 12, 5, 23, 10, 12, 15, 1, 10);
                    Poly(false, 6, 12.5f, 6, 17, 12, 19.5f, 18, 17, 18, 12.5f);
                    Line(21f, 11f, 21f, 17f);
                    break;
                case Glyph.Globe:
                    Circle(12f, 12f, 9f, false);
                    Line(3f, 12f, 21f, 12f);
                    p.BeginPath();
                    for (int i = 0; i <= 16; i++)
                    {
                        float a = -Mathf.PI / 2f + i * Mathf.PI / 16f;
                        var point = P(12f + Mathf.Cos(a) * 4f, 12f + Mathf.Sin(a) * 9f);
                        if (i == 0) p.MoveTo(point);
                        else p.LineTo(point);
                    }
                    for (int i = 0; i <= 16; i++)
                    {
                        float a = Mathf.PI / 2f + i * Mathf.PI / 16f;
                        p.LineTo(P(12f + Mathf.Cos(a) * 4f, 12f + Mathf.Sin(a) * 9f));
                    }
                    p.Stroke();
                    Line(5f, 7.5f, 19f, 7.5f);
                    Line(5f, 16.5f, 19f, 16.5f);
                    break;
                case Glyph.Book:
                    Poly(false, 12, 6, 3, 4, 3, 18, 12, 20);
                    Poly(false, 12, 6, 21, 4, 21, 18, 12, 20);
                    Line(6f, 8f, 9.5f, 8.8f);
                    Line(6f, 11.5f, 9.5f, 12.3f);
                    Line(14.5f, 8.8f, 18f, 8f);
                    break;
                case Glyph.Chart:
                    Line(3f, 21f, 21f, 21f);
                    Poly(true, 5, 13, 8, 13, 8, 20, 5, 20);
                    Poly(true, 10.5f, 8, 13.5f, 8, 13.5f, 20, 10.5f, 20);
                    Poly(true, 16, 4, 19, 4, 19, 20, 16, 20);
                    break;
                case Glyph.Gear:
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        Line(12f + Mathf.Cos(a) * 6.5f, 12f + Mathf.Sin(a) * 6.5f, 12f + Mathf.Cos(a) * 10f, 12f + Mathf.Sin(a) * 10f);
                    }
                    Circle(12f, 12f, 6.5f, false);
                    Circle(12f, 12f, 2.4f, true);
                    break;
                case Glyph.Moon:
                {
                    // Полумесяц: внешняя дуга слева и внутренняя справа.
                    p.BeginPath();
                    for (int i = 0; i <= 20; i++)
                    {
                        float a = Mathf.Deg2Rad * Mathf.Lerp(55f, 305f, i / 20f);
                        var point = P(12f + Mathf.Cos(a) * 9f, 12f + Mathf.Sin(a) * 9f);
                        if (i == 0) p.MoveTo(point);
                        else p.LineTo(point);
                    }
                    for (int i = 0; i <= 20; i++)
                    {
                        float a = Mathf.Deg2Rad * Mathf.Lerp(270f, 90f, i / 20f);
                        p.LineTo(P(16.5f + Mathf.Cos(a) * 7.4f, 12f + Mathf.Sin(a) * 7.4f));
                    }
                    p.ClosePath();
                    p.Fill();
                    break;
                }
                case Glyph.Sun:
                    Circle(12f, 12f, 4.5f, true);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        Line(12f + Mathf.Cos(a) * 7.5f, 12f + Mathf.Sin(a) * 7.5f, 12f + Mathf.Cos(a) * 10.5f, 12f + Mathf.Sin(a) * 10.5f);
                    }
                    break;
                case Glyph.Palette:
                    p.BeginPath();
                    for (int i = 0; i <= 28; i++)
                    {
                        float a = Mathf.Deg2Rad * (40f + i * 290f / 28f);
                        var point = P(12f + Mathf.Cos(a) * 9.5f, 12f + Mathf.Sin(a) * 8.5f);
                        if (i == 0) p.MoveTo(point);
                        else p.LineTo(point);
                    }
                    p.LineTo(P(14f, 13f));
                    p.ClosePath();
                    p.Stroke();
                    p.fillColor = new Color(0.91f, 0.30f, 0.24f);
                    Circle(8f, 9f, 1.6f, true);
                    p.fillColor = new Color(0.95f, 0.77f, 0.06f);
                    Circle(12.5f, 6.5f, 1.6f, true);
                    p.fillColor = new Color(0.15f, 0.68f, 0.38f);
                    Circle(7f, 14f, 1.6f, true);
                    p.fillColor = new Color(0.20f, 0.60f, 0.86f);
                    Circle(10.5f, 18f, 1.6f, true);
                    break;
                case Glyph.Bell:
                    p.BeginPath();
                    p.MoveTo(P(5f, 17f));
                    p.BezierCurveTo(P(7f, 15f), P(6f, 6f), P(12f, 5f));
                    p.BezierCurveTo(P(18f, 6f), P(17f, 15f), P(19f, 17f));
                    p.ClosePath();
                    p.Stroke();
                    Line(12f, 3f, 12f, 5f);
                    Circle(12f, 19.5f, 1.8f, true);
                    break;
                case Glyph.Close:
                    Line(6f, 6f, 18f, 18f);
                    Line(18f, 6f, 6f, 18f);
                    break;
                case Glyph.Skyline:
                    Poly(true, 2, 21, 2, 12, 6, 12, 6, 21);
                    Poly(true, 7, 21, 7, 6, 10, 4, 10, 21);
                    Poly(true, 11, 21, 11, 10, 13, 10, 13, 7, 14, 3, 15, 7, 15, 10, 17, 10, 17, 21);
                    Poly(true, 18, 21, 18, 14, 22, 14, 22, 21);
                    break;
                case Glyph.News:
                    Poly(false, 4, 5, 20, 5, 20, 19, 4, 19);
                    Poly(true, 6.5f, 7.5f, 11.5f, 7.5f, 11.5f, 11.5f, 6.5f, 11.5f);
                    Line(13.5f, 8f, 17.5f, 8f);
                    Line(13.5f, 11f, 17.5f, 11f);
                    Line(6.5f, 14f, 17.5f, 14f);
                    Line(6.5f, 16.5f, 17.5f, 16.5f);
                    break;
                case Glyph.Play:
                    Poly(true, 8, 5, 19, 12, 8, 19);
                    break;
                case Glyph.Person:
                    Circle(12f, 7.5f, 4f, false);
                    p.BeginPath();
                    p.MoveTo(P(4f, 21f));
                    p.BezierCurveTo(P(4f, 14f), P(20f, 14f), P(20f, 21f));
                    p.Stroke();
                    break;
                case Glyph.Trophy:
                    Poly(false, 7, 4, 17, 4, 16, 11, 12, 14, 8, 11);
                    Line(12f, 14f, 12f, 18f);
                    Line(8f, 20f, 16f, 20f);
                    Line(7f, 6f, 4f, 6.5f);
                    Line(4f, 6.5f, 6f, 10f);
                    Line(17f, 6f, 20f, 6.5f);
                    Line(20f, 6.5f, 18f, 10f);
                    break;
                case Glyph.Coins:
                    for (int i = 0; i < 3; i++)
                    {
                        float y = 17f - i * 4f;
                        p.BeginPath();
                        p.MoveTo(P(5f, y));
                        p.BezierCurveTo(P(5f, y + 3f), P(19f, y + 3f), P(19f, y));
                        p.BezierCurveTo(P(19f, y - 3f), P(5f, y - 3f), P(5f, y));
                        p.ClosePath();
                        p.Stroke();
                    }
                    break;
                case Glyph.Search:
                    Circle(10f, 10f, 6f, false);
                    p.lineWidth = 2.6f * u;
                    Line(14.5f, 14.5f, 20f, 20f);
                    break;
                case Glyph.Flame:
                    p.BeginPath();
                    p.MoveTo(P(12f, 2.5f));
                    p.BezierCurveTo(P(14f, 7f), P(19.5f, 9.5f), P(18.5f, 15f));
                    p.BezierCurveTo(P(18f, 19f), P(15f, 21.5f), P(12f, 21.5f));
                    p.BezierCurveTo(P(8f, 21.5f), P(5.5f, 18.5f), P(5.5f, 15f));
                    p.BezierCurveTo(P(5.5f, 11f), P(8.5f, 9.5f), P(9f, 6.5f));
                    p.BezierCurveTo(P(10.5f, 8f), P(11f, 9.5f), P(11f, 11f));
                    p.BezierCurveTo(P(12.5f, 9f), P(12.5f, 5.5f), P(12f, 2.5f));
                    p.ClosePath();
                    p.Fill();
                    break;
                case Glyph.Snow:
                    // Шесть лучей, на каждом — «ёлочка» из двух веточек.
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * Mathf.PI / 3f - Mathf.PI / 2f;
                        Line(12f, 12f, 12f + Mathf.Cos(a) * 9.5f, 12f + Mathf.Sin(a) * 9.5f);
                        float bx = 12f + Mathf.Cos(a) * 5.5f, by = 12f + Mathf.Sin(a) * 5.5f;
                        Line(bx, by, bx + Mathf.Cos(a + 0.8f) * 3.2f, by + Mathf.Sin(a + 0.8f) * 3.2f);
                        Line(bx, by, bx + Mathf.Cos(a - 0.8f) * 3.2f, by + Mathf.Sin(a - 0.8f) * 3.2f);
                    }
                    break;
                case Glyph.Speaker:
                    Poly(true, 3, 9, 7, 9, 12, 4.5f, 12, 19.5f, 7, 15, 3, 15);
                    if (_level <= 0)
                    {
                        Line(15f, 9f, 21f, 15f);
                        Line(21f, 9f, 15f, 15f);
                        break;
                    }
                    for (int w = 1; w <= Mathf.Min(3, _level); w++)
                    {
                        float radius = 2.5f + w * 2.8f;
                        p.BeginPath();
                        p.Arc(P(11f, 12f), radius * u, Angle.Degrees(-45f), Angle.Degrees(45f));
                        p.Stroke();
                    }
                    break;
                case Glyph.Monitor:
                    Poly(false, 3, 4, 21, 4, 21, 16, 3, 16);
                    Line(12f, 16f, 12f, 20f);
                    Line(8f, 20.5f, 16f, 20.5f);
                    break;
                case Glyph.Box:
                    Poly(false, 2, 5, 22, 5, 22, 9.5f, 2, 9.5f);
                    Poly(false, 3.5f, 9.5f, 20.5f, 9.5f, 20.5f, 20.5f, 3.5f, 20.5f);
                    Line(10f, 12.5f, 14f, 12.5f);
                    break;
                case Glyph.Keyboard:
                    Poly(false, 2, 6, 22, 6, 22, 18, 2, 18);
                    foreach (float x in new[] { 5.5f, 9f, 12.5f, 16f, 19.5f }) Circle(x, 9.5f, 0.9f, true);
                    foreach (float x in new[] { 7.2f, 10.7f, 14.2f, 17.7f }) Circle(x, 12.5f, 0.9f, true);
                    Line(7.5f, 15.5f, 16.5f, 15.5f);
                    break;
                case Glyph.Access:
                    Circle(12f, 4.5f, 2f, true);
                    Line(4.5f, 8.5f, 19.5f, 8.5f);
                    Line(12f, 8.5f, 12f, 14f);
                    Line(12f, 14f, 8f, 21f);
                    Line(12f, 14f, 16f, 21f);
                    break;
                case Glyph.Road:
                    Poly(false, 8, 3, 16, 3, 21, 21, 3, 21);
                    p.lineWidth = 1.6f * u;
                    Line(12f, 5f, 12f, 8f);
                    Line(12f, 10.5f, 12f, 13.5f);
                    Line(12f, 16f, 12f, 19.5f);
                    break;
                case Glyph.Swap:
                    Line(4f, 8f, 19f, 8f);
                    Line(15f, 4f, 19f, 8f);
                    Line(15f, 12f, 19f, 8f);
                    Line(20f, 16f, 5f, 16f);
                    Line(9f, 12f, 5f, 16f);
                    Line(9f, 20f, 5f, 16f);
                    break;
                case Glyph.Document:
                    Poly(false, 5, 3, 15, 3, 19, 7, 19, 21, 5, 21);
                    Line(8f, 10f, 16f, 10f);
                    Line(8f, 13.5f, 16f, 13.5f);
                    Line(8f, 17f, 13f, 17f);
                    break;
                case Glyph.Envelope:
                    Poly(false, 3, 6, 21, 6, 21, 18, 3, 18);
                    p.BeginPath();
                    p.MoveTo(P(3f, 6f));
                    p.LineTo(P(12f, 13f));
                    p.LineTo(P(21f, 6f));
                    p.Stroke();
                    break;
                case Glyph.Flag:
                    Line(5f, 3f, 5f, 21f);
                    Poly(true, 5, 4, 19, 4, 16, 8.5f, 19, 13, 5, 13);
                    break;
                case Glyph.Clock:
                    Circle(12f, 12f, 9f, false);
                    Line(12f, 12f, 12f, 6.5f);
                    Line(12f, 12f, 16f, 14f);
                    break;
                case Glyph.Pin:
                    p.BeginPath();
                    p.MoveTo(P(12f, 22f));
                    p.BezierCurveTo(P(6f, 15f), P(4.5f, 12f), P(4.5f, 9.5f));
                    p.BezierCurveTo(P(4.5f, 5f), P(8f, 2f), P(12f, 2f));
                    p.BezierCurveTo(P(16f, 2f), P(19.5f, 5f), P(19.5f, 9.5f));
                    p.BezierCurveTo(P(19.5f, 12f), P(18f, 15f), P(12f, 22f));
                    p.ClosePath();
                    p.Stroke();
                    Circle(12f, 9.5f, 2.6f, true);
                    break;
                case Glyph.Chevron:
                    if (_level == 1)
                    {
                        Line(6f, 9f, 12f, 15f);
                        Line(12f, 15f, 18f, 9f);
                    }
                    else if (_level == 2)
                    {
                        Line(15f, 6f, 9f, 12f);
                        Line(9f, 12f, 15f, 18f);
                    }
                    else
                    {
                        Line(9f, 6f, 15f, 12f);
                        Line(15f, 12f, 9f, 18f);
                    }
                    break;
                default: // Star
                {
                    p.BeginPath();
                    for (int i = 0; i < 10; i++)
                    {
                        float a = -Mathf.PI / 2f + i * Mathf.PI / 5f;
                        float radius = i % 2 == 0 ? 10f : 4.2f;
                        var point = P(12f + Mathf.Cos(a) * radius, 12.5f + Mathf.Sin(a) * radius);
                        if (i == 0) p.MoveTo(point);
                        else p.LineTo(point);
                    }
                    p.ClosePath();
                    p.Fill();
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Кнопка главного меню: градиентный фон с бегущим бликом, значок слева, подпись, место под значок справа
    /// (например, «Быстрый старт» или «3 открытых игры»). Наведение — подсветка, рамка-свечение и сдвиг вверх.
    /// </summary>
    public sealed class MenuButton : VisualElement
    {
        /// <summary>Курсор наведён на любую кнопку меню (приложение играет тихий щелчок).</summary>
        public static Action Hovered;

        readonly bool _primary;
        readonly Action _onClick;
        readonly MainMenuStyle _style;
        readonly ColorMesh _mesh = new ColorMesh();
        readonly MenuIcon _icon;
        readonly Label _title;
        float _phase, _hover, _hoverTarget;
        bool _inside, _focused, _reduced;
        Color _start, _end;
        float _band, _shine;
        readonly Func<float, Color> _sample;

        /// <summary>Место у правого края: туда кладут маленькую кнопку или значок-счётчик.</summary>
        public VisualElement Badge { get; }

        public MenuButton(MenuIcon.Glyph glyph, string title, Action onClick, bool primary,
            MainMenuStyle menuStyle = null)
        {
            _primary = primary;
            _onClick = onClick;
            _style = menuStyle;
            // Появление меню не должно менять глобальный генератор игры.
            _phase = (int)glyph * .17f;
            _sample = SampleGradient;
            _reduced = Ui.ReducedMotion;
            pickingMode = PickingMode.Position;
            // Custom tiles are not Buttons: explicitly participate in
            // UI Toolkit gamepad/keyboard focus navigation.
            focusable = true;
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;
            style.height = 58f;
            style.marginBottom = 10f;
            Ui.Padding(this, 0f, 18f);
            Ui.Transitions(this, "translate");
            generateVisualContent += Draw;

            _icon = new MenuIcon(glyph, 26f, Color.white);
            _icon.style.marginRight = 14f;
            Add(_icon);
            _title = Ui.Text(title, _style != null
                ? Mathf.Clamp(_style.primaryFontSize, 12f, 26f) : 20f,
                Color.white, true);
            _title.style.flexGrow = 1f;
            _title.style.flexShrink = 1f;
            _title.style.minWidth = 0f;
            _title.style.whiteSpace = WhiteSpace.NoWrap;
            _title.style.overflow = Overflow.Hidden;
            _title.style.textOverflow = TextOverflow.Ellipsis;
            _title.tooltip = title;
            Add(_title);
            Badge = Ui.Row();
            Badge.pickingMode = PickingMode.Ignore;
            Add(Badge);

            RegisterCallback<PointerEnterEvent>(_ => { _inside = true; Highlight(); });
            RegisterCallback<PointerLeaveEvent>(_ => { _inside = false; Highlight(); });
            RegisterCallback<FocusInEvent>(_ => { _focused = true; Highlight(); });
            RegisterCallback<FocusOutEvent>(_ => { _focused = false; Highlight(); });
            RegisterCallback<ClickEvent>(e =>
            {
                // Клик по маленькой кнопке справа — её дело, а не всей строки.
                if (e.target is VisualElement target && target != this && Badge.Contains(target)) return;
                Activate();
            });
            RegisterCallback<NavigationSubmitEvent>(evt =>
            {
                // A badge can contain its own focused Button. Its submit
                // belongs to that child, not the surrounding menu tile.
                if (evt.target != this) return;
                Activate();
                evt.StopPropagation();
            });
        }

        void Activate()
        {
            Ui.ButtonClicked?.Invoke();
            _onClick?.Invoke();
        }

        internal static float HighlightTarget(bool inside, bool focused) => inside || focused ? 1f : 0f;

        void Highlight()
        {
            float target = HighlightTarget(_inside, _focused);
            if (_hoverTarget == target) return;
            _hoverTarget = target;
            if (target > 0f) Hovered?.Invoke();
        }

        public string Title
        {
            get => _title.text;
            set { _title.text = value; _title.tooltip = value; }
        }

        public void Tick(float dt)
        {
            bool reduced = Ui.ReducedMotion;
            if (reduced && _reduced && _hover == _hoverTarget) return;
            if (!reduced) _phase = Mathf.Repeat(_phase + dt * (.25f + .55f * _hover), 1.6f);
            float next = reduced ? _hoverTarget : Mathf.MoveTowards(_hover, _hoverTarget, dt / .16f);
            if (_hover != next || _reduced != reduced)
                style.translate = new Translate(0f, reduced ? 0f : -2f * next);
            _reduced = reduced;
            _hover = next;
            MarkDirtyRepaint();
        }

        Color SampleGradient(float t)
        {
            var c = Color.Lerp(_start, _end, t);
            float glow = _shine > 0f ? Mathf.Exp(-(t - _band) * (t - _band) / .012f) * _shine : 0f;
            return new Color(Mathf.Min(1f, c.r + glow), Mathf.Min(1f, c.g + glow), Mathf.Min(1f, c.b + glow), c.a);
        }

        void Draw(MeshGenerationContext context)
        {
            var size = layout.size;
            if (!(size.x >= 54f && size.y >= 10f)) return;
            var rect = new Rect(0f, 0f, size.x, size.y);
            // Основная — красный градиент действия, остальные — тёмно-синий.
            Color a = _primary ? (_style != null ? _style.newGameGradientStart :
                new Color(0.75f, 0.22f, 0.17f)) : new Color(.14f, .32f, .48f);
            Color b = _primary ? (_style != null ? _style.newGameGradientEnd :
                new Color(0.91f, 0.30f, 0.24f)) : new Color(.19f, .41f, .60f);
            float lift = 0.10f * _hover;
            a = new Color(a.r + lift, a.g + lift, a.b + lift, 0.94f);
            b = new Color(b.r + lift, b.g + lift, b.b + lift, 0.94f);
            _start = a;
            _end = b;
            _band = _phase - .3f;
            _shine = _reduced ? 0f : .06f + .10f * _hover;
            _mesh.Clear();
            _mesh.RoundRectGradient(rect, 12f, _sample);
            _mesh.Rect(new Rect(13f, 1f, size.x - 26f, 2f), new Color(1f, 1f, 1f, .14f));
            _mesh.Rect(new Rect(13f, size.y - 4f, size.x - 26f, 3f), new Color(.02f, .04f, .10f, .30f));
            _mesh.Rect(new Rect(51f, size.y * .2f, 1f, size.y * .6f), new Color(1f, 1f, 1f, .22f));
            _mesh.Flush(context);

            // Подсветка при наведении: свечение за краем кнопки.
            if (_hover > 0.01f)
            {
                var p = context.painter2D;
                var glowColor = _primary ? new Color(1f, 0.45f, 0.35f) : new Color(0.45f, 0.70f, 0.95f);
                p.strokeColor = new Color(1f, .89f, .54f, _hover);
                p.lineWidth = 2f;
                RoundRect(p, new Rect(1f, 1f, size.x - 2f, size.y - 2f), 11f);
                p.Stroke();
                for (int i = 0; i < 4; i++)
                {
                    float grow = 1.5f + i * 2.5f;
                    p.strokeColor = new Color(glowColor.r, glowColor.g, glowColor.b, 0.22f * _hover * (1f - i / 4f));
                    p.lineWidth = 2.5f;
                    RoundRect(p, new Rect(-grow, -grow, size.x + 2f * grow, size.y + 2f * grow), 12f + grow);
                    p.Stroke();
                }
            }
        }

        // Пиксельный мост под надписью масштабируется вместе со шрифтом логотипа.
        internal static void DrawLogoBridge(MeshGenerationContext context, float width)
        {
            if (!(width >= 60f)) return;
            var p = context.painter2D;
            void Strip(float x, float y, float w, float h, Color color)
            {
                p.fillColor = color;
                p.BeginPath();
                p.MoveTo(new Vector2(x, y));
                p.LineTo(new Vector2(x + w, y));
                p.LineTo(new Vector2(x + w, y + h));
                p.LineTo(new Vector2(x, y + h));
                p.ClosePath();
                p.Fill();
            }
            Color ink = new Color(.06f, .10f, .19f);
            Strip(0f, 9f, width, 7f, ink);
            Strip(0f, 9f, width, 1f, Theme.Gold);
            for (int side = 0; side < 2; side++)
            {
                float x = Mathf.Round(width * (side == 0 ? .18f : .82f));
                Strip(x - 3f, 0f, 6f, 18f, ink);
                Strip(x - 1f, 0f, 2f, 10f, Theme.Gold);
                for (int step = 1; step <= 4; step++)
                {
                    float d = step * width * .034f;
                    Strip(x + d, 2f * step, 2f, 9f - 2f * step, Theme.Gold);
                    Strip(x - d, 2f * step, 2f, 9f - 2f * step, Theme.Gold);
                }
            }
            for (int i = 0; i < 9; i++)
                Strip((i + .2f) * width / 9f, 12f, width / 15f, 2f, Theme.Gold);
        }

        internal static void RoundRect(Painter2D p, Rect r, float radius)
        {
            radius = Mathf.Min(radius, r.width / 2f, r.height / 2f);
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + radius, r.yMin));
            p.LineTo(new Vector2(r.xMax - radius, r.yMin));
            p.ArcTo(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMin + radius), radius);
            p.LineTo(new Vector2(r.xMax, r.yMax - radius));
            p.ArcTo(new Vector2(r.xMax, r.yMax), new Vector2(r.xMax - radius, r.yMax), radius);
            p.LineTo(new Vector2(r.xMin + radius, r.yMax));
            p.ArcTo(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMax - radius), radius);
            p.LineTo(new Vector2(r.xMin, r.yMin + radius));
            p.ArcTo(new Vector2(r.xMin, r.yMin), new Vector2(r.xMin + radius, r.yMin), radius);
            p.ClosePath();
        }
    }

    /// <summary>
    /// Уровень профиля из того, что уже копится: партии, победы, достижения, задания дня.
    /// Опыт: 20 за партию, +30 за победу, +25 за достижение, +15 за задание дня.
    /// До второго уровня — 100 опыта, каждый следующий на 50 дороже.
    /// </summary>
    public static class ProfileLevel
    {
        public const int XpPerGame = 20, XpPerWin = 30, XpPerAchievement = 25, XpPerDaily = 15;

        public static int Xp(PlayerProfile profile) => profile == null ? 0 :
            profile.games * XpPerGame + profile.wins * XpPerWin
            + (profile.achievements?.Count ?? 0) * XpPerAchievement + profile.dailyTotal * XpPerDaily;

        /// <summary>Уровень по опыту; into — сколько набрано на текущем уровне, need — сколько нужно до следующего.</summary>
        public static int Of(int xp, out int into, out int need)
        {
            int level = 1;
            need = 100;
            while (xp >= need)
            {
                xp -= need;
                level++;
                need = 100 + 50 * (level - 1);
            }
            into = xp;
            return level;
        }

        /// <summary>Звание по уровню — показывается, если титул в профиле не выбран.</summary>
        public static string Rank(int level) => LocalizationService.Language == "en"
            ? level < 3 ? "Trainee" : level < 5 ? "Foreman" : level < 8 ? "Engineer" : level < 12 ? "Chief engineer" : "City planner"
            :
            level < 3 ? "Стажёр" : level < 5 ? "Прораб" : level < 8 ? "Инженер" : level < 12 ? "Главный инженер" : "Градостроитель";

        /// <summary>Цвет звёзд: каждые 5 уровней — следующая ступень (бронза, серебро, золото, платина).</summary>
        public static Color TierColor(int level)
        {
            switch (Mathf.Clamp((level - 1) / 5, 0, 3))
            {
                case 0: return new Color(0.80f, 0.52f, 0.30f);
                case 1: return new Color(0.78f, 0.82f, 0.88f);
                case 2: return new Color(0.98f, 0.78f, 0.25f);
                default: return new Color(0.55f, 0.92f, 0.95f);
            }
        }

        /// <summary>Сколько звёзд из пяти горит: 1–5 внутри ступени.</summary>
        public static int Stars(int level) => (level - 1) % 5 + 1;
    }

    /// <summary>
    /// Карточка профиля 150×200 в главном меню: персонаж или аватар в анимированной рамке, имя, титул,
    /// пять звёзд с уровнем и полоска опыта. Клик открывает полный профиль.
    /// </summary>
    public sealed class ProfileCard : VisualElement
    {
        readonly VisualElement _ring;
        readonly CharacterView _figure;
        readonly AvatarView _avatar;
        readonly Label _name, _title, _level, _xp, _score;
        readonly MenuIcon[] _stars = new MenuIcon[5];
        readonly ProgressBar _bar;
        Color _ringColor = Theme.Accent;
        float _time, _hover, _hoverTarget, _progress;
        bool _picture, _pointerOver, _hasFocus;
        float _hatLift;

        public ProfileCard(Action onClick)
        {
            pickingMode = PickingMode.Position;
            focusable = true;
            style.flexDirection = FlexDirection.Row;
            style.width = 350f;
            style.height = 124f;
            style.alignItems = Align.Center;
            style.backgroundColor = Theme.PanelGlass;
            Ui.Radius(this, 16f);
            Ui.Border(this, 1f, Theme.Line);
            Ui.Padding(this, 10f, 8f);
            Ui.Shadow(this, 16f);
            Ui.Transitions(this, "translate", "background-color");

            // Дуга показывает ту же долю уровня, что и шкала опыта.
            _ring = new VisualElement();
            _ring.pickingMode = PickingMode.Ignore;
            _ring.style.width = 102f;
            _ring.style.height = 102f;
            _ring.style.alignItems = Align.Center;
            _ring.style.justifyContent = Justify.Center;
            _ring.generateVisualContent += DrawRing;
            Add(_ring);

            var portrait = new VisualElement();
            portrait.pickingMode = PickingMode.Ignore;
            portrait.style.width = 88f;
            portrait.style.height = 88f;
            portrait.style.overflow = Overflow.Hidden;
            portrait.style.backgroundColor = Theme.Panel;
            portrait.style.alignItems = Align.Center;
            portrait.style.justifyContent = Justify.FlexStart;
            Ui.Radius(portrait, 44f);
            _ring.Add(portrait);
            _figure = new CharacterView(92f, portrait: true);
            _figure.pickingMode = PickingMode.Ignore;
            portrait.Add(_figure);
            _avatar = new AvatarView(88f);
            Ui.Border(_avatar, 0f, Color.clear);
            Ui.Radius(_avatar, 44f);
            portrait.Add(_avatar);

            var info = Ui.Column();
            info.style.marginLeft = 10f;
            info.style.width = 216f;
            Add(info);
            _name = Ui.Text("", 18f, Theme.Text, true);
            _name.style.marginTop = 0f;
            _name.style.unityTextAlign = TextAnchor.MiddleCenter;
            _name.style.whiteSpace = WhiteSpace.NoWrap;
            _name.style.overflow = Overflow.Hidden;
            _name.style.textOverflow = TextOverflow.Ellipsis;
            _name.style.maxWidth = 216f;
            info.Add(_name);
            _title = Ui.Text("", 14f, Theme.Gold, true);
            _title.style.unityTextAlign = TextAnchor.MiddleCenter;
            _title.style.whiteSpace = WhiteSpace.NoWrap;
            _title.style.overflow = Overflow.Hidden;
            _title.style.textOverflow = TextOverflow.Ellipsis;
            info.Add(_title);

            var stars = Ui.Row();
            stars.style.marginTop = 2f;
            stars.style.justifyContent = Justify.Center;
            for (int i = 0; i < 5; i++)
            {
                _stars[i] = new MenuIcon(MenuIcon.Glyph.Star, 13f, Theme.Gold);
                _stars[i].style.marginRight = 1f;
                stars.Add(_stars[i]);
            }
            _level = Ui.Number("", 12f, Theme.Text, true);
            _level.style.marginLeft = 5f;
            stars.Add(_level);
            info.Add(stars);

            _bar = new ProgressBar(210f, 6f, Theme.Success);
            _bar.style.marginTop = 3f;
            info.Add(_bar);
            _xp = Ui.Number("", 12f, Theme.TextDim);
            _xp.style.unityTextAlign = TextAnchor.MiddleCenter;
            info.Add(_xp);
            _score = Ui.Text("", 14f, Theme.Text, true);
            _score.style.unityTextAlign = TextAnchor.MiddleCenter;
            info.Add(_score);

            RegisterCallback<PointerEnterEvent>(_ =>
            {
                _pointerOver = true;
                _hoverTarget = 1f;
                style.translate = new Translate(0f, Ui.ReducedMotion ? 0f : -3f);
                style.backgroundColor = Theme.PanelHover;
                MenuButton.Hovered?.Invoke();
            });
            RegisterCallback<PointerLeaveEvent>(_ =>
            {
                _pointerOver = false;
                _hoverTarget = MenuButton.HighlightTarget(false, _hasFocus);
                style.translate = new Translate(0f, 0f);
                style.backgroundColor = Theme.PanelGlass;
            });
            void OpenProfile()
            {
                Ui.ButtonClicked?.Invoke();
                onClick?.Invoke();
            }
            RegisterCallback<ClickEvent>(_ => OpenProfile());
            RegisterCallback<NavigationSubmitEvent>(evt =>
            {
                OpenProfile();
                evt.StopPropagation();
            });
            RegisterCallback<FocusInEvent>(_ =>
            {
                _hasFocus = true;
                _hoverTarget = 1f;
                Ui.Border(this, 2f, Theme.Accent);
            });
            RegisterCallback<FocusOutEvent>(_ =>
            {
                _hasFocus = false;
                _hoverTarget = MenuButton.HighlightTarget(_pointerOver, false);
                Ui.Border(this, 1f, Theme.Line);
            });
        }

        public void Set(PlayerProfile profile)
        {
            if (profile == null) return;
            bool picture = Profiles.AvatarOf(profile) != null;
            _picture = picture;
            Ui.Show(_avatar, picture);
            Ui.Show(_figure, !picture);
            if (picture) _avatar.Set(profile);
            else _figure.Set(profile.Outfit);

            int xp = ProfileLevel.Xp(profile);
            int level = ProfileLevel.Of(xp, out int into, out int need);
            _name.text = profile.name;
            string title = Profiles.TitleText(profile.title);
            _title.text = string.IsNullOrEmpty(title) ? ProfileLevel.Rank(level) : title;
            var tier = ProfileLevel.TierColor(level);
            int lit = ProfileLevel.Stars(level);
            for (int i = 0; i < 5; i++) _stars[i].SetColor(i < lit ? tier : new Color(1f, 1f, 1f, 0.15f));
            _level.text = string.Format(LocalizationService.Get("menu.home.level"), level);
            _progress = Mathf.Clamp01(into / (float)Mathf.Max(1, need));
            _bar.Set(_progress);
            _xp.text = $"{into}/{need} XP";
            _score.text = string.Format(LocalizationService.Get("menu.home.record"), profile.wins, profile.games);
            var frame = Profiles.FrameColor(profile.frame);
            _ringColor = frame.a > 0f ? frame : tier;
            _name.tooltip = _name.text;
            _title.tooltip = _title.text;
            _ring.MarkDirtyRepaint();
        }

        internal static float HatLift(float time, bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            float t = Mathf.Repeat(time, 12f);
            float pulse = Mathf.Clamp01(1f - Mathf.Abs(t - 3f) / .32f);
            return 1.6f * Mathf.SmoothStep(0f, 1f, pulse);
        }

        internal static Vector2 PortraitOffset(float time, bool reducedMotion)
        {
            if (reducedMotion) return Vector2.zero;
            // Короткое смещение в сторону дороги, с плавным возвратом в центр.
            float phase = Mathf.Repeat(time, 8f);
            float glance = Mathf.Clamp01(1f - Mathf.Abs(phase - 5f) / 1.15f);
            return new Vector2(2f * Mathf.SmoothStep(0f, 1f, glance), Mathf.Sin(time * 2f));
        }

        public void Tick(float dt)
        {
            if (!Ui.ReducedMotion) _time += dt;
            if (!_picture)
            {
                var offset = PortraitOffset(_time, Ui.ReducedMotion);
                _figure.style.translate = new Translate(offset.x, offset.y);
                float lift = HatLift(_time, Ui.ReducedMotion);
                if (lift != _hatLift)
                {
                    _hatLift = lift;
                    _figure.SetHatLift(lift);
                }
            }
            float next = Ui.ReducedMotion ? _hoverTarget : Mathf.MoveTowards(_hover, _hoverTarget, dt / .3f);
            if (next == _hover) return;
            _hover = next;
            _ring.MarkDirtyRepaint();
        }

        void DrawRing(MeshGenerationContext context)
        {
            var r = _ring.contentRect;
            if (float.IsNaN(r.width) || r.width < 10f) return;
            var p = context.painter2D;
            var c = r.center;
            float radius = r.width / 2f - 3f;
            p.lineWidth = 3f;
            p.lineCap = LineCap.Round;
            p.strokeColor = new Color(_ringColor.r, _ringColor.g, _ringColor.b, 0.25f);
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(0f), Angle.Degrees(360f));
            p.Stroke();
            if (_progress <= 0f) return;
            p.lineWidth = 3f + _hover;
            p.strokeColor = Color.Lerp(_ringColor, Color.white, .24f * _hover);
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(-90f), Angle.Degrees(-90f + 360f * _progress));
            p.Stroke();
        }
    }
}
