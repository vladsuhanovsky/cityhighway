using System;
using System.Collections.Generic;
using CityHighways.Core;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // A snapshot of public work on the board, never an action queue. Only the
    // latest recovery is shown. No player names, private cards or network IDs.
    internal sealed class OnlineRoadReview : VisualElement
    {
        const int Limit = 12;
        readonly List<(int seat, string id, string a, string b, bool upgrade)> _items = new();
        readonly Label _detail;
        readonly Button _previous, _next, _show;
        int _index;

        internal OnlineRoadReview(Action<string> reveal)
        {
            name = "online-road-review";
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;
            style.flexShrink = 0;
            style.marginBottom = 6;
            style.backgroundColor = MenuSkin.Inset;
            Ui.Padding(this, 4, 5);
            _previous = Step("prev", "‹", -1);
            _detail = Ui.Text("", 13, Theme.Text, true);
            _detail.name = "online-road-detail";
            _detail.enableRichText = false;
            _detail.pickingMode = PickingMode.Ignore;
            _detail.style.whiteSpace = WhiteSpace.Normal;
            _detail.style.flexGrow = 1;
            _detail.style.flexBasis = 0;
            _detail.style.minWidth = 0;
            _detail.style.marginLeft = _detail.style.marginRight = 5;
            Add(_detail);
            _next = Step("next", "›", 1);
            _show = MenuSkin.Button("", () =>
            {
                if (panel != null && _items.Count > 0) reveal(_items[_index].id);
            }, ButtonKind.Secondary, 14);
            _show.name = "gamepad-recovery-show";
            _show.style.width = 86;
            _show.style.minWidth = 0;
            _show.style.marginLeft = 4;
            Add(_show);
            Ui.Show(this, false);
        }

        Button Step(string key, string caption, int direction)
        {
            var button = MenuSkin.Button(caption, () =>
            {
                if (panel == null || _items.Count < 2) return;
                _index = (_index + direction + _items.Count) % _items.Count;
                RefreshLanguage();
            }, ButtonKind.Ghost, 19);
            button.name = "gamepad-recovery-" + key;
            button.style.minWidth = button.style.width = 32;
            Add(button);
            return button;
        }

        internal void Capture(CityMap map, IReadOnlyList<GameCommand> history, int from)
        {
            _items.Clear();
            _index = 0;
            for (int i = history.Count - 1; i >= Math.Max(0, from) && _items.Count < Limit; i--)
            {
                var action = history[i];
                bool upgrade = action.kind == GameCommand.Upgrade;
                if (!upgrade && action.kind != GameCommand.Build && action.kind != GameCommand.BuildFree) continue;
                var road = map.GetRoad(action.road);
                if (road == null) continue;
                _items.Add((action.player + 1, road.Id, map.LocationName(road.A), map.LocationName(road.B), upgrade));
            }
            Ui.Show(this, _items.Count > 0);
            Ui.Show(_previous, _items.Count > 1);
            Ui.Show(_next, _items.Count > 1);
            RefreshLanguage();
        }

        internal void RefreshLanguage()
        {
            if (_items.Count == 0) { _detail.text = ""; return; }
            var item = _items[_index];
            string kind = item.upgrade ? T("Upgrade", "Улучшение") : T("Construction", "Стройка");
            string position = _items.Count == 1 ? "" : $" · {_index + 1}/{_items.Count}";
            _detail.text = T($"Seat {item.seat}", $"Место {item.seat}") + " · " + kind + position +
                "\n" + CityMapText.Name(item.a) + " — " + CityMapText.Name(item.b);
            _show.text = T("Show", "Показать");
            _show.tooltip = T("Find this road on the map", "Найти дорогу на карте");
            _previous.tooltip = T("Newer road change", "Более новое изменение");
            _next.tooltip = T("Older road change", "Более раннее изменение");
        }
    }
}
