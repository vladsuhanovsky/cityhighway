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
        enum Group { All, Local, Builds, Upgrades }

        sealed class Changes
        {
            internal readonly List<(int seat, string id, string a, string b, bool upgrade)> Items = new();
            internal int Total, Index;
            internal Button Tab;

            internal void Clear()
            {
                Items.Clear();
                Total = Index = 0;
            }

            internal void Record(int seat, Road road, CityMap map, bool upgrade)
            {
                Total++;
                if (Items.Count < Limit)
                    Items.Add((seat + 1, road.Id, map.LocationName(road.A), map.LocationName(road.B), upgrade));
            }
        }

        readonly Changes[] _groups = { new(), new(), new(), new() };
        Changes _current;
        readonly VisualElement _tabs, _row;
        readonly Label _detail;
        readonly Button _previous, _next, _show;

        internal OnlineRoadReview(Action<string> reveal)
        {
            name = "online-road-review";
            _current = _groups[(int)Group.All];
            style.flexShrink = 0;
            style.marginBottom = 6;
            style.backgroundColor = MenuSkin.Inset;
            Ui.Padding(this, 4, 5);
            _tabs = Ui.Row();
            _tabs.style.marginBottom = 4;
            Add(_tabs);
            Tab(Group.All, "all", 0.8f);
            Tab(Group.Local, "local", 1.2f);
            Tab(Group.Builds, "builds", 1.05f);
            Tab(Group.Upgrades, "upgrades", 1.45f);
            _row = Ui.Row();
            _row.style.alignItems = Align.Center;
            Add(_row);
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
            _row.Add(_detail);
            _next = Step("next", "›", 1);
            _show = MenuSkin.Button("", () =>
            {
                if (panel != null && _current.Items.Count > 0) reveal(_current.Items[_current.Index].id);
            }, ButtonKind.Secondary, 14);
            _show.name = "gamepad-recovery-show";
            _show.style.width = 86;
            _show.style.minWidth = 0;
            _show.style.marginLeft = 4;
            _row.Add(_show);
            Ui.Show(this, false);
        }

        void Tab(Group group, string id, float weight)
        {
            var changes = _groups[(int)group];
            var tab = MenuSkin.Button("", () =>
            {
                if (panel == null || changes.Total == 0) return;
                _current = changes;
                RefreshLanguage();
            }, ButtonKind.Secondary, 14);
            tab.name = "gamepad-recovery-" + id;
            Ui.Padding(tab, 3, 1);
            tab.style.flexBasis = tab.style.minWidth = 0;
            tab.style.flexGrow = weight;
            tab.style.whiteSpace = WhiteSpace.Normal;
            if (group != Group.All) tab.style.marginLeft = 3;
            changes.Tab = tab;
            _tabs.Add(tab);
        }

        Button Step(string key, string caption, int direction)
        {
            var button = MenuSkin.Button(caption, () =>
            {
                int count = _current.Items.Count;
                if (panel == null || count < 2) return;
                _current.Index = (_current.Index + direction + count) % count;
                RefreshLanguage();
            }, ButtonKind.Ghost, 19);
            button.name = "gamepad-recovery-" + key;
            button.style.minWidth = button.style.width = 32;
            _row.Add(button);
            return button;
        }

        internal void Capture(CityMap map, IReadOnlyList<GameCommand> history, int from, int localSeat = -1)
        {
            foreach (var group in _groups) group.Clear();
            _current = _groups[(int)Group.All];
            // Apply the bound per group. Even a single earlier action by the
            // local seat must remain reachable after a busy stretch of play.
            for (int i = history.Count - 1; i >= Math.Max(0, from); i--)
            {
                var action = history[i];
                bool upgrade = action.kind == GameCommand.Upgrade;
                if (!upgrade && action.kind != GameCommand.Build && action.kind != GameCommand.BuildFree) continue;
                var road = map.GetRoad(action.road);
                if (road == null) continue;
                _current.Record(action.player, road, map, upgrade);
                _groups[(int)(upgrade ? Group.Upgrades : Group.Builds)].Record(action.player, road, map, upgrade);
                if (localSeat >= 0 && action.player == localSeat)
                    _groups[(int)Group.Local].Record(action.player, road, map, upgrade);
            }
            Ui.Show(this, _current.Total > 0);
            RefreshLanguage();
        }

        internal void RefreshLanguage()
        {
            var all = _groups[(int)Group.All];
            all.Tab.text = T("All", "Все");
            _groups[(int)Group.Local].Tab.text = T("My seat", "Моё место");
            _groups[(int)Group.Local].Tab.tooltip = T("Includes actions of a stand-in bot",
                "Включая действия временного бота");
            _groups[(int)Group.Builds].Tab.text = T("Builds", "Стройки");
            _groups[(int)Group.Upgrades].Tab.text = T("Upgrades", "Улучшения");
            bool filtered = false;
            foreach (var group in _groups)
            {
                bool distinct = group.Total != 0 && group.Total < all.Total;
                Ui.Show(group.Tab, group == all || distinct);
                filtered |= distinct;
                MenuSkin.SelectTab(group.Tab, group == _current);
            }
            Ui.Show(_tabs, filtered);
            int count = _current.Items.Count;
            Ui.Show(_previous, count > 1);
            Ui.Show(_next, count > 1);
            if (count == 0) { _detail.text = ""; return; }
            var item = _current.Items[_current.Index];
            string kind = item.upgrade ? T("Upgrade", "Улучшение") : T("Construction", "Стройка");
            string position = count == 1 ? "" : $" · {_current.Index + 1}/{count}";
            if (_current.Total > Limit)
                position += T($" (latest {Limit} of {_current.Total})", $" (последние {Limit} из {_current.Total})");
            _detail.text = T($"Seat {item.seat}", $"Место {item.seat}") + " · " + kind + position +
                "\n" + CityMapText.Name(item.a) + " — " + CityMapText.Name(item.b);
            _show.text = T("Show", "Показать");
            _show.tooltip = T("Find this road on the map", "Найти дорогу на карте");
            _previous.tooltip = T("Newer road change", "Более новое изменение");
            _next.tooltip = T("Older road change", "Более раннее изменение");
        }
    }
}
