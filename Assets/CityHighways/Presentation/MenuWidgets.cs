using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    // Общая палитра меню, панелей партии и окон выбора.
    internal static class MenuSkin
    {
        internal static readonly Color Surface = new Color32(20, 39, 62, 252);
        internal static readonly Color Inset = new Color32(11, 28, 48, 255);
        internal static readonly Color Blue = new Color32(34, 73, 113, 255);
        internal static readonly Color Hover = new Color32(45, 99, 150, 255);
        internal static readonly Color Muted = new Color32(186, 208, 228, 255);
        internal static readonly Color Edge = new Color32(53, 82, 116, 255);

        internal static void Panel(VisualElement panel)
        {
            panel.style.backgroundColor = Surface;
            Ui.Radius(panel, 3);
            Ui.Border(panel, 1, Edge);
        }

        // Keep actions visible when the report or trade terms need to scroll.
        internal static VisualElement MatchDialog(string id, float width, out VisualElement body)
        {
            var frame = Card(16);
            frame.name = id;
            frame.pickingMode = PickingMode.Position;
            frame.style.width = width;
            frame.style.maxWidth = Length.Percent(95);
            frame.style.maxHeight = Length.Percent(92);
            frame.style.borderTopColor = Theme.Gold;
            frame.style.borderTopWidth = 3;
            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = id + "-scroll" };
            scroll.style.minHeight = 0;
            scroll.style.flexShrink = 1;
            Ui.StyleScroller(scroll);
            body = Ui.Column();
            body.style.flexShrink = 0;
            scroll.Add(body);
            frame.Add(scroll);
            return frame;
        }

        internal static VisualElement Card(float padding)
        {
            var card = Ui.Card(padding);
            Panel(card);
            return card;
        }

        const string ActiveTab = "menu-active-tab";

        internal static void SelectTab(Button button, bool selected)
        {
            button.EnableInClassList(ActiveTab, selected);
            button.style.color = selected ? Theme.Gold : Theme.Text;
            button.style.borderBottomColor = selected ? Theme.Gold : Inset;
        }

        internal static Button Button(string text, Action onClick, ButtonKind kind = ButtonKind.Primary, float fontSize = 16f)
        {
            bool primary = kind == ButtonKind.Primary, ghost = kind == ButtonKind.Ghost;
            Color normal = primary ? (Color)new Color32(209, 39, 64, 255) : ghost ? Inset : Blue;
            Color hover = primary ? (Color)new Color32(240, 56, 76, 255) : Hover;
            var button = Ui.Button(text, onClick, normal, hover, Theme.Text, Mathf.Max(14, fontSize), ghost);
            Ui.Radius(button, 3);
            Ui.Padding(button, 7, 11);
            void EdgeStyle(bool focused)
            {
                Ui.Border(button, 1, focused ? Theme.Gold : ghost ? Edge : normal);
                button.style.borderTopColor = focused ? Theme.Gold : new Color(1, 1, 1, .2f);
                button.style.borderBottomWidth = 3;
                button.style.borderBottomColor = focused || button.ClassListContains(ActiveTab) ? Theme.Gold : Inset;
            }
            EdgeStyle(false);
            button.RegisterCallback<FocusInEvent>(_ => EdgeStyle(true));
            button.RegisterCallback<FocusOutEvent>(_ => EdgeStyle(false));
            return button;
        }
    }

    internal sealed class MenuPager : VisualElement
    {
        readonly Button _previous, _next;
        readonly Label _range;
        readonly int _size;
        readonly Action<int, int> _render;
        int _count;
        internal int Page { get; private set; }

        internal static (int start, int end) Window(int count, int size, int page)
        {
            if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
            count = Math.Max(0, count);
            int start = Math.Max(0, Math.Min(page, (count - 1) / size)) * size;
            return (start, start + Math.Min(size, count - start));
        }

        internal MenuPager(string id, int size, Action<int, int> render)
        {
            name = id;
            _size = size;
            _render = render;
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;
            style.flexShrink = 0;
            style.marginTop = style.marginBottom = 6;
            _previous = Ui.Button("‹", () => Move(-1), ButtonKind.Secondary, 20);
            _next = Ui.Button("›", () => Move(1), ButtonKind.Secondary, 20);
            _previous.name = id + "-prev";
            _next.name = id + "-next";
            _previous.tooltip = LocalizationService.Get("menu.pager.previous");
            _next.tooltip = LocalizationService.Get("menu.pager.next");
            _range = Ui.Text("", 14, Theme.Text, true);
            _range.style.flexGrow = 1;
            _range.style.unityTextAlign = TextAnchor.MiddleCenter;
            Add(_previous);
            Add(_range);
            Add(_next);
        }

        void Move(int delta)
        {
            Show(_count, Page + delta);
            if (!_previous.enabledSelf) _next.Focus();
            else if (!_next.enabledSelf) _previous.Focus();
        }

        internal void Show(int count, int page = 0)
        {
            _count = count;
            var (start, end) = Window(count, _size, page);
            Page = start / _size;
            _range.text = count > 0 ? $"{start + 1}–{end} / {count}" : "";
            Ui.Show(this, count > _size);
            Ui.SetEnabled(_previous, start > 0);
            Ui.SetEnabled(_next, end < count);
            _render(start, end);
        }
    }

    internal static class SocialDirectory
    {
        internal enum Order { Name, Space, Active }

        internal static string Text(string key) => LocalizationService.Get("menu.social." + key);
        internal static string Format(string key, params object[] values) => string.Format(Text(key), values);

        internal static Order Next(Order value) => value == Order.Name ? Order.Space :
            value == Order.Space ? Order.Active : Order.Name;

        internal static string SortTitle(Order order) =>
            Text(order == Order.Space ? "space" : order == Order.Active ? "active" : "name");

        // Joinable entries stay above full and malformed ones. Equal values keep a stable order.
        internal static IOrderedEnumerable<T> Sort<T>(IEnumerable<T> source,
            Order order, Func<T, int> free, Func<T, int> players, Func<T, string> title)
        {
            var sorted = source.OrderByDescending(row => free(row) > 0);
            if (order != Order.Name)
                sorted = sorted.ThenByDescending(order == Order.Space ? free : players);
            return sorted.ThenBy(title, StringComparer.OrdinalIgnoreCase);
        }

        internal static VisualElement Notice(string id, string title, string details, string caption = null,
            Action action = null, bool error = false)
        {
            var card = MenuSkin.Card(12);
            card.name = id;
            card.style.backgroundColor = MenuSkin.Inset;
            card.style.marginTop = 6;
            card.style.marginBottom = 6;
            card.style.maxWidth = Length.Percent(100);
            card.style.borderLeftWidth = 4;
            card.style.borderLeftColor = error ? Theme.Danger : Theme.Gold;
            var heading = Ui.Text(title, 16, Theme.Text, true);
            heading.name = id + "-title";
            heading.enableRichText = false;
            heading.style.whiteSpace = WhiteSpace.Normal;
            card.Add(heading);
            if (!string.IsNullOrWhiteSpace(details))
            {
                var message = Ui.Text(details, 14, MenuSkin.Muted);
                message.name = id + "-details";
                message.enableRichText = false;
                message.style.whiteSpace = WhiteSpace.Normal;
                message.style.marginTop = 5;
                card.Add(message);
            }
            if (action != null)
            {
                var retry = MenuSkin.Button(caption, action, ButtonKind.Secondary, 14);
                retry.name = "gamepad-" + id + "-action";
                retry.style.alignSelf = Align.FlexStart;
                retry.style.maxWidth = Length.Percent(100);
                retry.style.marginTop = 8;
                retry.style.whiteSpace = WhiteSpace.Normal;
                card.Add(retry);
            }
            return card;
        }

        internal static void Occupancy(VisualElement parent, int count, int capacity)
        {
            if (count < 0 || capacity <= 0 || count > capacity) return;
            var track = Ui.Box();
            track.style.height = 5;
            track.style.maxWidth = 190;
            track.style.marginTop = 5;
            track.style.marginBottom = 4;
            track.style.backgroundColor = MenuSkin.Edge;
            var fill = Ui.Box();
            fill.style.height = 5;
            fill.style.width = Length.Percent(count * 100f / capacity);
            fill.style.backgroundColor = count < capacity ? GameColors.Success : Theme.Gold;
            track.Add(fill);
            parent.Add(track);
        }
    }

    internal static class MenuInvitation
    {
        // Never silently truncate a pasted code or interpret a chat message as an address.
        internal static bool TryValue(string raw, int limit, bool address, out string value)
        {
            value = (raw ?? "").Trim();
            if (value.Length == 0 || value.Length > limit) return false;
            foreach (char c in value)
                if (char.IsWhiteSpace(c) || char.IsControl(c)) return false;
            if (!address)
            {
                foreach (char c in value)
                    if (!char.IsLetterOrDigit(c) && c != '-' && c != '_') return false;
                return true;
            }
            int colon = value.LastIndexOf(':');
            string host = value;
            if (colon >= 0)
            {
                if (colon == 0 || colon != value.IndexOf(':') ||
                    !ushort.TryParse(value.Substring(colon + 1), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out var port) || port == 0) return false;
                host = value.Substring(0, colon);
            }
            var type = Uri.CheckHostName(host);
            return type == UriHostNameType.Dns || type == UriHostNameType.IPv4;
        }

        internal static VisualElement Display(string id, string value, string copyId, string caption, Func<bool> copyValue)
        {
            var row = Ui.Row();
            row.name = id;
            row.style.alignItems = Align.Center;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginBottom = 6;
            row.style.marginTop = 6;
            row.style.backgroundColor = MenuSkin.Inset;
            Ui.Padding(row, 6, 8);
            Ui.Radius(row, 3);
            var preview = Ui.Text("", 16, Theme.Gold, true);
            preview.name = id + "-value";
            preview.enableRichText = false;
            preview.style.flexGrow = 1;
            preview.style.flexShrink = 1;
            preview.style.flexBasis = 140;
            preview.style.whiteSpace = WhiteSpace.Normal;
            row.Add(preview);
            bool shown = false;
            var toggle = MenuSkin.Button("", null, ButtonKind.Ghost, 14);
            toggle.name = "gamepad-" + id + "-show";
            toggle.style.marginRight = 5;
            row.Add(toggle);
            var copy = MenuSkin.Button(caption, null, ButtonKind.Secondary, 14);
            copy.name = copyId;
            copy.style.maxWidth = Length.Percent(100);
            copy.style.whiteSpace = WhiteSpace.Normal;
            row.Add(copy);
            IVisualElementScheduledItem hide = null, restore = null;
            void Reveal(bool visible)
            {
                hide?.Pause();
                shown = visible;
                preview.text = visible ? value : "••••••";
                toggle.text = SocialDirectory.Text(visible ? "hide" : "show");
                if (visible) hide = row.schedule.Execute(() => Reveal(false)).StartingIn(15000);
            }
            toggle.clicked += () => Reveal(!shown);
            copy.clicked += () =>
            {
                if (row.panel == null || !row.enabledInHierarchy || !copyValue()) return;
                copy.text = LocalizationService.Get("menu.invite.copied");
                restore?.Pause();
                restore = copy.schedule.Execute(() => copy.text = caption).StartingIn(2000);
            };
            row.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                restore?.Pause();
                copy.text = caption;
                Reveal(false);
            });
            Reveal(false);
            return row;
        }

        internal const int LanLimit = 64, RoomLimit = 12, ClubLimit = 8, DraftLimit = 256;

        // Native paste and keyboard input must not turn a long invitation into a different, valid code.
        // Leave space for the raw value, then validate the trimmed value against the service limit.
        internal static Label Bind(TextField field, Button submit, int limit, bool address, Action action)
        {
            field.maxLength = DraftLimit;
            field.style.minWidth = 0;
            var feedback = Ui.Text("", 14, Theme.Danger);
            feedback.name = field.name + "-validation";
            feedback.style.whiteSpace = WhiteSpace.Normal;
            feedback.style.marginTop = 4;
            feedback.enableRichText = false;
            void Update(string raw)
            {
                bool valid = TryValue(raw, limit, address, out var value);
                Ui.SetEnabled(submit, valid);
                bool warn = !valid && !string.IsNullOrWhiteSpace(raw);
                feedback.text = !warn ? "" : value.Length > limit
                    ? SocialDirectory.Format("too_long", value.Length, limit)
                    : LocalizationService.Get(address ? "menu.invite.invalid_address" : "menu.invite.invalid_code");
                Ui.Show(feedback, warn);
            }
            field.RegisterValueChangedCallback(evt => Update(evt.newValue));
            Update(field.value);
            field.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                evt.StopPropagation();
                if (submit.enabledInHierarchy && TryValue(field.value, limit, address, out _)) action();
            }, TrickleDown.TrickleDown);
            return feedback;
        }

        internal static Button Paste(TextField field, bool address, Action<string> fail, int limit)
        {
            var button = MenuSkin.Button(LocalizationService.Get("menu.invite.paste"), () =>
            {
                if (field.panel == null || !field.enabledInHierarchy) return;
                if (!TryValue(GUIUtility.systemCopyBuffer, limit, address, out var value))
                {
                    fail(LocalizationService.Get(address ? "menu.invite.invalid_address" : "menu.invite.invalid_code"));
                    field.Focus();
                    return;
                }
                field.value = value;
                field.Focus();
            }, ButtonKind.Ghost, 14);
            button.name = "gamepad-paste-" + field.name;
            button.style.marginLeft = 6;
            return button;
        }
    }

    internal sealed class MenuSearchBar : VisualElement
    {
        readonly TextField _input;
        readonly Label _count;
        readonly Button _clear;
        readonly Action<string> _changed;

        internal MenuSearchBar(string id, string hint, string initial, Action<string> changed)
        {
            _changed = changed;
            name = id;
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;
            style.flexShrink = 0;
            style.marginBottom = 8;
            var icon = new MenuIcon(MenuIcon.Glyph.Search, 18, Theme.TextDim);
            icon.style.marginRight = 6;
            Add(icon);
            _input = new TextField { maxLength = 80, value = initial ?? "", tooltip = hint };
            _input.name = id + "-input";
            _input.textEdition.placeholder = hint;
            _input.style.flexGrow = 1;
            _input.style.minWidth = 0;
            _input.style.fontSize = 15;
            var field = _input.Q(className: TextField.inputUssClassName) ?? _input;
            field.style.minHeight = 32;
            field.style.backgroundColor = MenuSkin.Inset;
            field.style.color = Theme.Text;
            Ui.Radius(field, 3);
            Add(_input);
            _count = Ui.Text("", 13, Theme.TextDim);
            _count.style.marginLeft = _count.style.marginRight = 8;
            Add(_count);
            _clear = Ui.Button(LocalizationService.Get("menu.stats.clear"), () =>
            {
                _input.value = "";
                _input.Focus();
            }, ButtonKind.Ghost, 13);
            _clear.name = id + "-clear";
            Add(_clear);
            _input.RegisterValueChangedCallback(e =>
            {
                Ui.SetEnabled(_clear, !string.IsNullOrEmpty(e.newValue));
                _changed(e.newValue ?? "");
            });
            Ui.SetEnabled(_clear, !string.IsNullOrEmpty(initial));
        }

        internal void ResetQuery()
        {
            _input.SetValueWithoutNotify("");
            Ui.SetEnabled(_clear, false);
            _changed("");
            _input.Focus();
        }

        internal void RefreshLanguage(string hint)
        {
            _input.tooltip = hint;
            _input.textEdition.placeholder = hint;
            _clear.text = LocalizationService.Get("menu.stats.clear");
        }

        internal void Count(int visible, int total) => _count.text = $"{visible}/{total}";

        internal static string[] Terms(string query) =>
            (query ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

        internal static bool Matches(string text, string[] terms)
        {
            foreach (string term in terms)
                if ((text ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }
    }

    // Sizes are panel units after UI scaling, including when a window moves between displays.
    internal static class MenuViewport
    {
        internal const float HomeWidth = 1120f;
        internal const float MaxPageWidth = 1380f;

        internal static float PageWidth(float width, bool home)
        {
            float cap = home ? HomeWidth : MaxPageWidth;
            return width > 0f ? Math.Min(cap, width * .96f) : cap;
        }

        internal static bool Stack(float width, float fixedWidth, float minimum, float gap) =>
            width > 0f && width < fixedWidth + minimum + gap;

        internal static float PlayerHeight(float viewport, float preferred) =>
            viewport > 0f ? Math.Min(preferred, Math.Max(360f, viewport - 10f)) : preferred;

        // Change only the layout. Rebuilding would reset input, scroll and selection.
        internal static void Columns(VisualElement row, VisualElement fixedCard,
            VisualElement flexible, float fixedWidth, float minimum, float gap)
        {
            bool? previous = null;
            var first = row[0];
            row.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float width = evt.newRect.width;
                if (!(width > 0)) return;
                bool stacked = Stack(width, fixedWidth, minimum, gap);
                if (previous == stacked) return;
                previous = stacked;
                row.style.flexWrap = Wrap.NoWrap;
                row.style.flexDirection = stacked ? FlexDirection.Column : FlexDirection.Row;
                first.style.marginRight = stacked ? 0f : gap;
                first.style.marginBottom = stacked ? gap : 0f;
                fixedCard.style.width = stacked ? new StyleLength(Length.Percent(100)) : new StyleLength(fixedWidth);
                fixedCard.style.flexShrink = 0f;
                flexible.style.width = stacked ? new StyleLength(Length.Percent(100)) : new StyleLength(StyleKeyword.Auto);
                flexible.style.flexBasis = stacked ? new StyleLength(StyleKeyword.Auto) : new StyleLength(0f);
                flexible.style.flexGrow = stacked ? 0f : 1f;
                flexible.style.flexShrink = 0f;
                flexible.style.minWidth = 0f;
                RevealFocus(row);
            });
        }

        internal static void RevealFocus(VisualElement area)
        {
            var target = area.panel?.focusController?.focusedElement as VisualElement;
            if (target == null || !area.Contains(target)) return;
            area.schedule.Execute(() =>
            {
                if (area.panel?.focusController?.focusedElement != target || !area.Contains(target)) return;
                for (var p = target.parent; p != null; p = p.parent)
                    if (p is ScrollView scroll && scroll.contentContainer.Contains(target))
                        scroll.ScrollTo(target);
            });
        }
    }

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
            MenuSkin.Panel(header);
            header.style.borderLeftWidth = 4;
            header.style.borderLeftColor = Theme.Gold;
            Ui.Padding(header, 6f, 10f);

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
            bool compact = false;
            header.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float width = evt.newRect.width;
                if (!(width > 0) || compact == (width < 1024f)) return;
                compact = width < 1024f;
                title.style.fontSize = compact ? 22f : 29f;
                header.style.marginBottom = compact ? 6f : 12f;
                back.style.marginRight = compact ? 7f : 14f;
                icon.style.marginRight = compact ? 6f : 10f;
                Ui.Padding(header, compact ? 3f : 6f, compact ? 6f : 10f);
            });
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
            DrawPixelFace(context, _mesh, size, _sample, a, _hover);
        }

        // Two four-pixel steps at each corner. Only the centre needs gradient subdivisions.
        internal static void DrawPixelFace(MeshGenerationContext context, ColorMesh mesh, Vector2 size,
            Func<float, Color> gradient, Color solid, float focus)
        {
            float w = size.x, h = size.y;
            if (!(w >= 54f && h >= 24f)) return;
            const float step = 4f;
            mesh.Clear();
            void Strip(float left, float right, float inset)
            {
                Color a = gradient == null ? solid : gradient(left / w);
                Color b = gradient == null ? solid : gradient(right / w);
                mesh.Quad(new Vector2(left, inset), new Vector2(right, inset),
                    new Vector2(right, h - inset), new Vector2(left, h - inset), a, b, b, a);
            }
            Strip(0, step, 2 * step);
            Strip(step, 2 * step, step);
            int count = gradient == null ? 1 : 18;
            float x = 2 * step;
            for (int i = 1; i <= count; i++)
            {
                float next = Mathf.Lerp(2 * step, w - 2 * step, i / (float)count);
                Strip(x, next, 0);
                x = next;
            }
            Strip(w - 2 * step, w - step, step);
            Strip(w - step, w, 2 * step);
            Color light = new Color(1f, 1f, 1f, gradient == null ? .10f : .19f);
            Color shade = new Color(.02f, .04f, .10f, .32f);
            mesh.Rect(new Rect(8, 0, w - 16, 2), light);
            mesh.Rect(new Rect(4, 4, 4, 2), light);
            mesh.Rect(new Rect(w - 8, 4, 4, 2), light);
            mesh.Rect(new Rect(8, h - 4, w - 16, 4), shade);
            mesh.Rect(new Rect(4, h - 8, 4, 4), shade);
            mesh.Rect(new Rect(w - 8, h - 8, 4, 4), shade);
            if (gradient != null)
                mesh.Rect(new Rect(51f, h * .2f, 1f, h * .6f), new Color(1f, 1f, 1f, .22f));
            mesh.Flush(context);
            if (focus <= .01f) return;
            var p = context.painter2D;
            p.lineWidth = 2f;
            p.strokeColor = new Color(1f, .89f, .54f, focus);
            p.lineJoin = LineJoin.Miter;
            p.BeginPath();
            p.MoveTo(new Vector2(9, 1));
            void Corner(float edgeX, float edgeY, int dx, int dy)
            {
                p.LineTo(new Vector2(edgeX + 9 * dx, edgeY + dy));
                p.LineTo(new Vector2(edgeX + 9 * dx, edgeY + 5 * dy));
                p.LineTo(new Vector2(edgeX + 5 * dx, edgeY + 5 * dy));
                p.LineTo(new Vector2(edgeX + 5 * dx, edgeY + 9 * dy));
                p.LineTo(new Vector2(edgeX + dx, edgeY + 9 * dy));
            }
            Corner(w, 0, -1, 1);
            // Continue clockwise down the right edge, then mirror the top steps.
            p.LineTo(new Vector2(w - 1, h - 9));
            p.LineTo(new Vector2(w - 5, h - 9));
            p.LineTo(new Vector2(w - 5, h - 5));
            p.LineTo(new Vector2(w - 9, h - 5));
            p.LineTo(new Vector2(w - 9, h - 1));
            Corner(0, h, 1, -1);
            p.LineTo(new Vector2(1, 9));
            p.LineTo(new Vector2(5, 9));
            p.LineTo(new Vector2(5, 5));
            p.LineTo(new Vector2(9, 5));
            p.ClosePath();
            p.Stroke();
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

        static int Cost(int level) => 100 + 50 * (level - 1);

        internal static int StartXp(int level)
        {
            int xp = 0;
            for (int i = 1; i < level; i++) xp += Cost(i);
            return xp;
        }

        public static int Xp(PlayerProfile profile) => profile == null ? 0 :
            profile.games * XpPerGame + profile.wins * XpPerWin
            + (profile.achievements?.Count ?? 0) * XpPerAchievement + profile.dailyTotal * XpPerDaily;

        /// <summary>Уровень по опыту; into — сколько набрано на текущем уровне, need — сколько нужно до следующего.</summary>
        public static int Of(int xp, out int into, out int need)
        {
            int level = 1;
            need = Cost(level);
            while (xp >= need)
            {
                xp -= need;
                level++;
                need = Cost(level);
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
    /// Карточка профиля в главном меню: персонаж или аватар в анимированной рамке, имя,
    /// уровень и полоска опыта. Клик открывает полный профиль.
    /// </summary>
    public sealed class ProfileCard : VisualElement
    {
        readonly VisualElement _ring;
        readonly CitizenPortrait _figure;
        readonly Label _name, _level;
        readonly ProgressBar _bar;
        Color _ringColor = Theme.Accent;
        float _time, _hover, _hoverTarget, _progress;
        bool _pointerOver, _hasFocus;
        float _hatLift;

        public ProfileCard(Action onClick)
        {
            pickingMode = PickingMode.Position;
            focusable = true;
            style.flexDirection = FlexDirection.Row;
            style.width = 310f;
            style.height = 80f;
            style.flexShrink = 0;
            style.alignItems = Align.Center;
            Ui.Radius(this, 14f);
            Ui.Border(this, 2f, Color.clear);
            Ui.Padding(this, 0f, 10f);
            Ui.Transitions(this, "background-color");

            _ring = new VisualElement();
            _ring.pickingMode = PickingMode.Ignore;
            _ring.style.width = 80f;
            _ring.style.flexShrink = 0;
            _ring.style.height = 80f;
            _ring.style.alignItems = Align.Center;
            _ring.style.justifyContent = Justify.Center;
            _ring.generateVisualContent += DrawRing;
            Add(_ring);

            var portrait = new VisualElement();
            portrait.pickingMode = PickingMode.Ignore;
            portrait.style.width = 72f;
            portrait.style.height = 72f;
            portrait.style.overflow = Overflow.Hidden;
            portrait.style.backgroundColor = Theme.Panel;
            portrait.style.alignItems = Align.Center;
            portrait.style.justifyContent = Justify.FlexStart;
            Ui.Radius(portrait, 36f);
            _ring.Add(portrait);
            _figure = new CitizenPortrait(72f, true);
            _figure.pickingMode = PickingMode.Ignore;
            portrait.Add(_figure);
            var info = Ui.Column();
            info.style.marginLeft = 10f;
            info.style.width = 184f;
            Add(info);
            _name = Ui.Text("", 21f, Theme.Text, true);
            _name.style.unityTextAlign = TextAnchor.MiddleLeft;
            _name.style.whiteSpace = WhiteSpace.NoWrap;
            _name.style.overflow = Overflow.Hidden;
            _name.style.textOverflow = TextOverflow.Ellipsis;
            info.Add(_name);
            _level = Ui.Text("", 16f, Theme.Gold, true);
            _level.style.unityTextAlign = TextAnchor.MiddleLeft;
            info.Add(_level);
            _bar = new ProgressBar(176f, 12f, new Color32(101, 224, 56, 255));
            _bar.style.backgroundColor = (Color)new Color32(52, 73, 92, 255);
            Ui.Border(_bar, 1f, Theme.Line);
            _bar.style.marginTop = 4f;
            for (int i = 1; i < 5; i++)
            {
                var tick = new VisualElement { pickingMode = PickingMode.Ignore };
                tick.style.position = Position.Absolute;
                tick.style.left = Length.Percent(20 * i);
                tick.style.width = 2;
                tick.style.height = Length.Percent(100);
                tick.style.backgroundColor = new Color(0, 0, 0, .35f);
                _bar.Add(tick);
            }
            info.Add(_bar);

            RegisterCallback<PointerEnterEvent>(_ =>
            {
                _pointerOver = true;
                _hoverTarget = 1f;
                style.backgroundColor = Theme.PanelHover;
                MenuButton.Hovered?.Invoke();
            });
            RegisterCallback<PointerLeaveEvent>(_ =>
            {
                _pointerOver = false;
                _hoverTarget = MenuButton.HighlightTarget(false, _hasFocus);
                style.backgroundColor = Color.clear;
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
                Ui.Border(this, 2f, Color.clear);
            });
        }

        public void Set(PlayerProfile profile)
        {
            if (profile == null) return;
            _figure.Set(PixelCitizen.Selected(profile));
            int xp = ProfileLevel.Xp(profile);
            int level = ProfileLevel.Of(xp, out int into, out int need);
            _name.enableRichText = false;
            _name.text = profile.name;
            string title = Profiles.TitleText(profile.title);
            if (string.IsNullOrEmpty(title)) title = ProfileLevel.Rank(level);
            _level.text = string.Format(LocalizationService.Get("menu.home.level"), level);
            _progress = Mathf.Clamp01(into / (float)Mathf.Max(1, need));
            _bar.Set(_progress);
            string record = string.Format(LocalizationService.Get("menu.home.record"), profile.wins, profile.games);
            tooltip = $"{profile.name} · {title}\n{_level.text} · {into}/{need} XP\n{record}";
            var frame = Profiles.FrameColor(profile.frame);
            _ringColor = frame.a > 0f ? frame : ProfileLevel.TierColor(level);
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
