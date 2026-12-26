using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // One planning window for the current set of city orders. Never retain payment
    // advice across the end of a turn, a rebind or a network resynchronization.
    internal sealed class CoopDispatch : VisualElement
    {
        enum Page { Roles, Route, Suggestions }

        readonly Game _game;
        readonly int _viewer, _history;
        readonly CoopOrderPlan _plan;
        readonly CoopAssignment[] _opening;
        readonly CoopRouteAdvice _advice;
        readonly Func<bool> _active;
        readonly Action _changed;
        readonly bool _persistent;
        readonly List<CityOrder> _orders;
        readonly Dictionary<Page, Button> _tabs = new Dictionary<Page, Button>();
        readonly List<Button> _selectors = new List<Button>();
        readonly ScrollView _scroll;
        readonly Label _title;
        readonly Button _reset;
        CityOrder _selected;
        Page _page;
        bool _closed, _modified;

        internal bool Current => !_closed && _active() && _history == _game.History.Count &&
            _game.Phase != GamePhase.GameOver && _orders.Count == _game.CityOrders.Count &&
            _orders.All(o => _game.CityOrders.Contains(o));

        internal void Invalidate() => _closed = true;

        internal CoopDispatch(Game game, int viewer, string orderId, CoopOrderPlan plan, bool persistent,
            Func<bool> active, Action changed, Action close)
        {
            name = "coop-dispatch";
            style.flexShrink = 1;
            style.minHeight = 0;
            _game = game;
            _viewer = viewer;
            _history = game.History.Count;
            _plan = plan;
            _persistent = persistent;
            _active = active;
            _changed = changed;
            _opening = plan.Capture();
            _advice = new CoopRouteAdvice(game, viewer);
            _orders = game.CityOrders.ToList();
            _selected = _orders.FirstOrDefault(o => o.Contract.Id == orderId) ??
                _orders.OrderBy(o => o.RoundsLeft).First();
            var selectors = Row();
            Add(selectors);
            foreach (var order in _orders)
            {
                var pick = Control("order-" + order.Contract.Id, "", () =>
                {
                    _selected = order;
                    if (_page == Page.Suggestions) _page = Page.Roles;
                    Render();
                });
                pick.style.flexBasis = 135;
                pick.tooltip = GameTooltipText.ContractTitle(game.Map, order.Contract);
                selectors.Add(pick);
                _selectors.Add(pick);
            }
            _title = TextLine("", Theme.Gold, 17, true);
            _title.style.marginTop = 8;
            _title.style.flexShrink = 0;
            Add(_title);
            var tabs = Row();
            void Tab(Page page, string caption)
            {
                var tab = Control("tab-" + page, caption, () => { _page = page; Render(); });
                tab.style.flexBasis = 130;
                _tabs.Add(page, tab);
                tabs.Add(tab);
            }
            Tab(Page.Roles, T("Roles", "Роли"));
            Tab(Page.Route, T("Route", "Маршрут"));
            Tab(Page.Suggestions, T("Team plan", "План команды"));
            Add(tabs);
            _scroll = new ScrollView(ScrollViewMode.Vertical) { name = "coop-dispatch-scroll" };
            _scroll.style.minHeight = 0;
            _scroll.style.flexShrink = 1;
            _scroll.style.marginTop = 6;
            Ui.StyleScroller(_scroll);
            Add(_scroll);
            var footer = Row();
            _reset = Control("reset", T("Undo changes", "Отменить изменения"), () =>
            {
                _plan.Restore(_opening, game.Players.Count, _orders.Select(o => o.Contract.Id));
                Commit(false);
            });
            _reset.tooltip = T("Restore roles from when this window opened.", "Вернуть назначения на момент открытия окна.");
            footer.Add(_reset);
            var done = MenuSkin.Button(T("Done", "Готово"), close, ButtonKind.Primary, 15);
            done.name = "gamepad-dispatch-done";
            done.style.flexGrow = 1;
            done.style.marginTop = 4;
            Ui.MarkBack(done, close);
            footer.Add(done);
            Add(footer);
            Render();
        }

        static VisualElement Row()
        {
            var row = Ui.Row();
            row.style.flexShrink = 0;
            row.style.flexWrap = Wrap.Wrap;
            return row;
        }

        static Label TextLine(string text, Color color, int size = 14, bool bold = false)
        {
            var line = Ui.Text(text, size, color, bold);
            line.enableRichText = false;
            line.style.whiteSpace = WhiteSpace.Normal;
            line.style.flexShrink = 1;
            line.style.minWidth = 0;
            line.style.marginBottom = 3;
            return line;
        }

        static VisualElement Card(Color color)
        {
            var card = MenuSkin.Card(9);
            card.style.flexShrink = 0;
            card.style.marginBottom = 5;
            card.style.backgroundColor = MenuSkin.Inset;
            card.style.borderLeftWidth = 4;
            card.style.borderLeftColor = color;
            return card;
        }

        Button Control(string key, string caption, Action action)
        {
            var button = MenuSkin.Button(caption, null, ButtonKind.Secondary, 14);
            button.name = "gamepad-dispatch-" + key;
            button.clicked += () =>
            {
                if (button.panel != null && Contains(button) && Current) action();
            };
            button.style.flexGrow = 1;
            button.style.whiteSpace = WhiteSpace.Normal;
            button.style.marginRight = 4;
            button.style.marginTop = 4;
            return button;
        }

        void Commit(bool modified = true)
        {
            _modified = modified;
            _changed();
            Render(true);
        }

        void Render(bool preserve = false)
        {
            var offset = _scroll.scrollOffset;
            var focus = panel?.focusController.focusedElement as VisualElement;
            bool restore = preserve && focus != null && Contains(focus);
            string key = focus?.name;
            for (int i = 0; i < _orders.Count; i++)
            {
                var order = _orders[i];
                var pick = _selectors[i];
                pick.text = $"#{i + 1} · " + CoopPanel.RoundLabel(order.RoundsLeft);
                MenuSkin.SelectTab(pick, order == _selected);
                if (order.RoundsLeft <= 1) pick.style.borderTopColor = GameColors.Danger;
            }
            foreach (var pair in _tabs) MenuSkin.SelectTab(pair.Value, _page == pair.Key);
            _title.text = _page == Page.Suggestions
                ? T("All orders · earliest deadlines first", "Все заказы · сначала срочные")
                : GameTooltipText.ContractTitle(_game.Map, _selected.Contract) + "  ·  +" + _selected.Contract.Points;
            _scroll.Clear();
            if (_page == Page.Roles) Roles();
            else if (_page == Page.Route) Route();
            else Suggestions();
            Ui.SetEnabled(_reset, _modified);
            if (!preserve) _scroll.scrollOffset = Vector2.zero;
            else schedule.Execute(() =>
            {
                if (!Current) return;
                _scroll.scrollOffset = offset;
                if (!restore) return;
                var target = this.Q<Button>(key);
                (target != null && target.enabledSelf ? target : _tabs[_page]).Focus();
            });
        }

        void Roles()
        {
            var id = _selected.Contract.Id;
            if (_selected.RoundsLeft <= 1 && _plan.Seat(id, false) < 0)
                _scroll.Add(TextLine(T("Last round · assign a lead", "Последний круг · назначьте ведущего"), Theme.Gold, 14, true));
            _scroll.Add(TextLine(T("Select a role to assign it. Select it again to remove it.",
                "Нажмите на роль, чтобы назначить компанию. Повторное нажатие снимет назначение."), Theme.TextDim));
            foreach (var player in _game.Players)
            {
                int seat = player.Index;
                int leads = _orders.Count(o => _plan.Seat(o.Contract.Id, false) == seat);
                int helps = _orders.Count(o => _plan.Seat(o.Contract.Id, true) == seat);
                var card = Card(Palette.PlayerColor(seat));
                var row = Row();
                var info = Ui.Column();
                info.style.flexBasis = 240;
                info.style.flexGrow = 2;
                info.style.minWidth = 0;
                info.Add(TextLine(player.Name, Theme.Text, 15, true));
                info.Add(TextLine(T($"Pieces {player.RoadPieces} · Leads {leads} · Assists {helps}",
                    $"Участков {player.RoadPieces} · Ведёт {leads} · Помогает {helps}"), Theme.TextDim, 13));
                if (!_advice.Eligible(id, seat))
                    info.Add(TextLine(T("No buildable section on this route", "Нет подходящего участка на маршруте"), Theme.Gold, 12));
                else if (seat == _viewer && _advice.Ready(id))
                    info.Add(TextLine(T("You can build now", "Вы можете строить сейчас"), GameColors.Success, 13, true));
                row.Add(info);
                var roles = Row();
                roles.style.flexBasis = 246;
                roles.style.flexGrow = 1;
                foreach (bool support in new[] { false, true })
                {
                    bool mine = _plan.Seat(id, support) == seat;
                    string caption = support ? T("Support", "Помощник") : T("Lead", "Ведущий");
                    var button = Control((support ? "support-" : "lead-") + seat, (mine ? "✓ " : "") + caption, () =>
                    {
                        if (_plan.Assign(id, support, mine ? -1 : seat, _game.Players.Count)) Commit();
                    });
                    button.style.flexBasis = 110;
                    MenuSkin.SelectTab(button, mine);
                    Ui.SetEnabled(button, _plan.Seat(id, !support) != seat);
                    roles.Add(button);
                }
                row.Add(roles);
                card.Add(row);
                _scroll.Add(card);
            }
            PersistenceNote();
        }

        void PersistenceNote()
        {
            _scroll.Add(TextLine(_persistent
                ? T("Roles are saved with the match. Smart bots use them when deadlines tie.",
                    "Роли сохраняются с партией. При равных сроках умные боты учитывают назначения.")
                : T("Local notes only. They reset on reload and do not affect bots.",
                    "Это локальные пометки до перезагрузки. Они не влияют на ботов."), Theme.TextDim, 13));
        }

        void Route()
        {
            var roads = _advice.Route(_selected.Contract.Id);
            if (roads.Count == 0)
            {
                _scroll.Add(TextLine(T("No route suggestion available. Check connections and remaining pieces on the map.",
                    "Нет подсказки для этого заказа. Проверьте соединения на карте и запас участков."), Theme.TextDim));
                return;
            }
            int pieces = roads.Sum(r => r.Length);
            _scroll.Add(TextLine(T($"Suggested route · Roads to build: {roads.Count} · Pieces: {pieces}",
                $"Вариант маршрута · Осталось дорог: {roads.Count} · Участков: {pieces}"), Theme.Text, 15, true));
            _scroll.Add(TextLine(T("Only missing roads are listed. No pieces or cards are reserved.",
                "Показаны только недостающие дороги. Участки и карты не резервируются."), Theme.TextDim));
            string Place(string id) => CityMapText.Name(_game.Map.LocationName(id));
            foreach (var road in roads)
            {
                var card = Card(road.IsBridge ? Theme.Gold : Theme.TextDim);
                var row = Row();
                if (road.Resource.HasValue)
                {
                    var icon = new CardView(32, 44, false);
                    icon.Set(road.Resource.Value);
                    icon.style.marginRight = 9;
                    row.Add(icon);
                }
                var info = Ui.Column();
                info.style.flexGrow = 1;
                info.style.flexBasis = 220;
                info.Add(TextLine(Place(road.A) + " — " + Place(road.B), Theme.Text, 15, true));
                string cost = road.Resource.HasValue ? Palette.CardTitle(road.Resource.Value) : T("Any one resource", "Один ресурс на выбор");
                bool ownTurn = _viewer >= 0 && _viewer == _game.CurrentPlayerIndex && _game.Phase == GamePhase.AwaitingAction;
                string detail = T($"Pieces {road.Length}", $"Участков {road.Length}") + " · " + cost;
                if (ownTurn) detail += " × " + _game.BuildCost(road);
                info.Add(TextLine((road.IsBridge ? T("Bridge · ", "Мост · ") : "") + detail, Theme.TextDim));
                string shared = string.Join(", ", _orders.Where(o => o != _selected &&
                    _advice.Route(o.Contract.Id).Any(r => r.Id == road.Id)).Select(o => "#" + (_orders.IndexOf(o) + 1)));
                if (shared.Length > 0) info.Add(TextLine(T("Also on routes ", "Также в маршрутах ") + shared, Theme.Gold, 13, true));
                if (ownTurn && _game.CanBuildRoadFree(road.Id))
                    info.Add(TextLine(T("Free build available", "Можно построить бесплатно"), GameColors.Success, 13, true));
                else if (ownTurn && _game.GetPaymentOptions(road.Id).Count > 0)
                    info.Add(TextLine(T("You can build now", "Вы можете строить сейчас"), GameColors.Success, 13, true));
                row.Add(info);
                card.Add(row);
                _scroll.Add(card);
            }
        }

        void Suggestions()
        {
            var pieces = _game.Players.Select(p => p.RoadPieces).ToArray();
            var leads = _plan.SuggestLeads(_orders, pieces, _advice.Eligible);
            var team = _plan.SuggestTeam(_orders, pieces, _advice.Eligible, id => _advice.Route(id).Count > 1);
            _scroll.Add(TextLine(T("Existing roles stay. Assign leads first, then helpers for routes missing two or more roads.",
                "Текущие роли сохранятся. Сначала подбираем ведущих, затем помощников для маршрутов, где не хватает хотя бы двух дорог."), Theme.TextDim));
            int newLeads = 0, newHelpers = 0;
            foreach (var order in _orders.OrderBy(o => o.RoundsLeft))
            {
                var id = order.Contract.Id;
                var card = Card(order.RoundsLeft <= 1 ? GameColors.Danger : Theme.TextDim);
                card.Add(TextLine("#" + (_orders.IndexOf(order) + 1) + " · " +
                    GameTooltipText.ContractTitle(_game.Map, order.Contract) + " · " + CoopPanel.RoundLabel(order.RoundsLeft),
                    Theme.Text, 14, true));
                foreach (bool support in new[] { false, true })
                {
                    int seat = team.Seat(id, support);
                    bool proposed = seat >= 0 && _plan.Seat(id, support) < 0;
                    if (proposed)
                    {
                        if (support) newHelpers++;
                        else newLeads++;
                    }
                    var role = support ? T("Support", "Помощник") : T("Lead", "Ведущий");
                    var company = seat < 0 ? "—" : _game.Players[seat].Name;
                    card.Add(TextLine(role + " · " + company + (proposed ? T(" (suggested)", " (предложение)") : ""),
                        proposed ? Theme.Gold : Theme.TextDim));
                }
                _scroll.Add(card);
            }
            void Apply(CoopOrderPlan next)
            {
                _plan.Restore(next.Capture(), pieces.Length, _orders.Select(o => o.Contract.Id));
                Commit();
            }
            var row = Row();
            var leadButton = Control("fill-leads", T("Leads only", "Только ведущие") + " · +" + newLeads, () => Apply(leads));
            var teamButton = Control("fill-team", T("Apply team plan", "Применить план") + " · +" + (newLeads + newHelpers), () => Apply(team));
            Ui.SetEnabled(leadButton, newLeads > 0);
            Ui.SetEnabled(teamButton, newLeads + newHelpers > 0);
            row.Add(leadButton);
            row.Add(teamButton);
            row.style.marginBottom = 6;
            _scroll.Add(row);
            PersistenceNote();
        }
    }
}
