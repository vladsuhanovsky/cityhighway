using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Reusable training HUD. Only the lesson owns progression and completion.</summary>
    internal sealed class TrainingPanel : VisualElement
    {
        internal readonly Label Counter, Title, Description, Detail;
        internal readonly VisualElement Actions;
        readonly VisualElement _meter, _body;
        readonly ScrollView _scroll;
        readonly Button _toggle;
        readonly Color _accent;
        readonly Action _onToggle;
        int _current, _total;

        internal bool Collapsed { get; private set; }
        static bool English => LocalizationService.Language == "en";

        internal TrainingPanel(GameMode mode, string id, Action onToggle = null)
        {
            name = id;
            _onToggle = onToggle;
            _accent = mode == GameMode.Magnate ? Theme.Gold : mode == GameMode.Classic
                ? (Color)new Color32(255, 130, 135, 255) : (Color)new Color32(78, 233, 216, 255);
            MenuSkin.Panel(this);
            style.position = Position.Absolute;
            style.maxHeight = Length.Percent(mode == GameMode.Magnate ? 78 : 56);
            style.maxWidth = Length.Percent(mode == GameMode.Magnate ? 85 : 46);
            style.borderTopWidth = 3;
            style.borderTopColor = _accent;
            pickingMode = PickingMode.Position;
            if (mode == GameMode.Magnate)
                style.right = style.bottom = 14;
            else
            {
                style.left = 14;
                style.top = 92;
            }
            Ui.Padding(this, 10, 14);

            var header = Ui.Row();
            header.style.flexShrink = 0;
            header.Add(new MenuIcon(ModeTabs.Glyph(mode), 20, _accent));
            Counter = Ui.Text("", 15, _accent, true);
            Counter.style.marginLeft = 8;
            Counter.style.flexGrow = 1;
            Counter.style.minWidth = 0;
            header.Add(Counter);
            _toggle = MenuSkin.Button("", () =>
            {
                SetCollapsed(!Collapsed);
                _onToggle?.Invoke();
            }, ButtonKind.Secondary, 14);
            _toggle.name = "gamepad-" + id + "-toggle";
            _toggle.style.marginLeft = 6;
            _toggle.style.minHeight = 32;
            _toggle.style.flexShrink = 0;
            header.Add(_toggle);
            Add(header);

            _body = Ui.Column();
            _body.style.flexShrink = 1;
            _body.style.minHeight = 0;
            Add(_body);
            _meter = Ui.Row();
            _meter.name = "training-steps";
            _meter.style.marginTop = 8;
            _meter.style.flexShrink = 0;
            _body.Add(_meter);
            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.style.minHeight = 0;
            _scroll.style.flexShrink = 1;
            _scroll.style.marginTop = 8;
            Ui.StyleScroller(_scroll);
            _body.Add(_scroll);
            Title = Ui.Text("", 20, Theme.Text, true);
            Title.name = "training-title";
            _scroll.Add(Title);
            Description = Ui.Text("", 16, MenuSkin.Muted);
            Description.name = "training-description";
            Description.style.marginTop = 4;
            _scroll.Add(Description);
            Detail = Ui.Text("", 15, _accent, true);
            Detail.style.marginTop = 6;
            Ui.Show(Detail, false);
            _scroll.Add(Detail);
            Actions = Ui.Row();
            Actions.style.flexWrap = Wrap.Wrap;
            Actions.style.flexShrink = 0;
            _body.Add(Actions);
            SetCollapsed(false);
        }

        internal void SetCollapsed(bool collapsed)
        {
            Collapsed = collapsed;
            Ui.Show(_body, !collapsed);
            style.width = collapsed ? 312 : 430;
            _toggle.text = collapsed ? (English ? "Show" : "Развернуть") : (English ? "Hide" : "Свернуть");
            _toggle.tooltip = English ? "Toggle mentor tips" : "Свернуть или развернуть подсказки наставника";
        }

        internal void WaitingForContracts(bool cooperative)
        {
            Title.text = English ? "Contracts confirmed" : "Контракты приняты";
            Description.text = cooperative
                ? (English ? "Your teammates are choosing their contracts. Check the shared orders on the right."
                    : "Союзники выбирают контракты. Пока можно изучить общие заказы справа.")
                : (English ? "The Mentor is choosing contracts. Look for a connection between your districts."
                    : "Наставник выбирает контракты. Пока наметьте путь между своими районами.");
        }

        internal void SetStep(int step, int total, bool needsAction)
        {
            if (_current != step || _total != total) _scroll.scrollOffset = Vector2.zero;
            _current = step;
            _total = total;
            string kind = needsAction ? (English ? "Task" : "Задание") : (English ? "Tip" : "Совет");
            Counter.text = $"{kind}   {step} / {total}";
            if (_meter.childCount != total)
            {
                _meter.Clear();
                for (int i = 0; i < total; i++)
                {
                    var mark = new VisualElement { pickingMode = PickingMode.Ignore };
                    if (i > 0) mark.style.marginLeft = 4;
                    mark.style.flexGrow = 1;
                    mark.style.height = 5;
                    _meter.Add(mark);
                }
            }
            for (int i = 0; i < total; i++)
                _meter[i].style.backgroundColor = i < step ? _accent : MenuSkin.Edge;
        }

        internal Button AddAction(string id, string caption, Action action, ButtonKind kind)
        {
            var button = MenuSkin.Button(caption, action, kind, 15);
            button.name = "gamepad-" + id;
            button.style.flexGrow = 1;
            button.style.marginTop = 9;
            button.style.minHeight = 38;
            if (Actions.childCount > 0) button.style.marginLeft = 6;
            Actions.Add(button);
            return button;
        }
    }
}
