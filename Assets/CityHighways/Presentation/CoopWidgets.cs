using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    [Serializable]
    public sealed class CoopAssignment
    {
        public string id;
        // Zero means unassigned, including missing JSON fields.
        public int lead, support;
    }
    public sealed class CoopRouteAdvice
    {
        readonly Dictionary<string, int[]> _eligible = new Dictionary<string, int[]>();
        readonly HashSet<string> _ready = new HashSet<string>();

        public bool Eligible(string id, int seat) =>
            _eligible.TryGetValue(id, out var seats) && Array.IndexOf(seats, seat) >= 0;
        public bool Ready(string id) => _ready.Contains(id);

        public static IReadOnlyList<Road> MissingRoads(Game game, Contract contract)
        {
            if (game == null || !game.IsCooperative || contract == null ||
                !game.CityOrders.Any(o => ReferenceEquals(o.Contract, contract))) return Array.Empty<Road>();
            var planner = new BotPlanner(game, 0, 1f, road => game.Players.Any(p => game.CanPlanRoad(p.Index, road.Id)));
            var route = planner.BuildPlan(new[] { contract });
            if (route.PiecesNeeded > game.Players.Sum(p => p.RoadPieces)) return Array.Empty<Road>();
            return route.RoadsToBuild;
        }

        public CoopRouteAdvice(Game game, int viewer)
        {
            var seats = Enumerable.Range(0, game.Players.Count).ToArray();
            foreach (var order in game.CityOrders)
            {
                var contract = order.Contract;
                var missing = MissingRoads(game, contract);
                if (missing.Count == 0) continue;
                _eligible[contract.Id] = seats.Where(i => missing.Any(r => game.CanPlanRoad(i, r.Id))).ToArray();
                if (viewer == game.CurrentPlayerIndex && viewer >= 0 && game.Phase == GamePhase.AwaitingAction &&
                    missing.Any(r => game.CanBuildRoadFree(r.Id) || game.GetPaymentOptions(r.Id).Count > 0))
                    _ready.Add(contract.Id);
            }
        }
    }

    public sealed class CoopOrderPlan
    {
        readonly Dictionary<string, (int lead, int support)> _roles = new Dictionary<string, (int, int)>();

        public int Seat(string id, bool support)
        {
            if (!_roles.TryGetValue(id, out var pair)) return -1;
            return support ? pair.support : pair.lead;
        }

        public void Cycle(string id, bool support, int count)
        {
            int other = Seat(id, !support);
            int next = Seat(id, support) + 1;
            if (next == other) next++;
            if (next >= count) next = -1;
            if (next < 0 && other < 0) _roles.Remove(id);
            else _roles[id] = support ? (other, next) : (next, other);
        }

        public void Retain(IReadOnlyList<CityOrder> active)
        {
            if (_roles.Count == 0) return;
            foreach (string id in new List<string>(_roles.Keys))
            {
                bool found = false;
                foreach (var order in active)
                    if (order.Contract.Id == id) { found = true; break; }
                if (!found) _roles.Remove(id);
            }
        }

        public int Priority(int seat, string id) =>
            Seat(id, false) == seat ? 0 : Seat(id, true) == seat ? 1 : 2;

        public CoopAssignment[] Capture()
        {
            if (_roles.Count == 0) return null;
            var result = new List<CoopAssignment>();
            foreach (var item in _roles)
                result.Add(new CoopAssignment { id = item.Key, lead = item.Value.lead + 1, support = item.Value.support + 1 });
            return result.ToArray();
        }

        public void Restore(CoopAssignment[] saved, int count, IEnumerable<string> active)
        {
            Clear();
            if (saved == null) return;
            var allowed = new HashSet<string>(active);
            foreach (var item in saved)
            {
                if (item == null || string.IsNullOrEmpty(item.id) || !allowed.Contains(item.id) ||
                    item.lead < 0 || item.support < 0 || item.lead > count || item.support > count ||
                    item.lead == item.support || _roles.ContainsKey(item.id)) continue;
                _roles[item.id] = (item.lead - 1, item.support - 1);
            }
        }

        // Simulate each placement on a copy so merely opening the panel never assigns a role.
        public CoopOrderPlan SuggestLeads(IReadOnlyList<CityOrder> active, int[] pieces, Func<string, int, bool> eligible = null)
        {
            var next = new CoopOrderPlan();
            next.Restore(Capture(), pieces.Length, active.Select(o => o.Contract.Id));
            var load = new int[pieces.Length];
            foreach (var pair in next._roles.Values)
            {
                if (pair.lead >= 0) load[pair.lead] += 2;
                if (pair.support >= 0) load[pair.support]++;
            }
            foreach (var order in active.OrderBy(o => o.RoundsLeft))
            {
                string id = order.Contract.Id;
                if (next.Seat(id, false) >= 0) continue;
                int support = next.Seat(id, true);
                int best = -1;
                for (int i = 0; i < pieces.Length; i++)
                {
                    if (i == support || pieces[i] <= 0 || (eligible != null && !eligible(id, i))) continue;
                    if (best < 0 || load[i] < load[best] || (load[i] == load[best] && pieces[i] > pieces[best]))
                        best = i;
                }
                if (best < 0) continue;
                next._roles[id] = (best, support);
                load[best] += 2;
            }
            return next;
        }

        public void Clear() => _roles.Clear();
    }

    /// <summary>
    /// Панель кооператива «Город против всех» в правом верхнем углу поля: сколько заказов выполнено из нужного,
    /// шкала кризиса (делениями, зелёный → оранжевый → красный) и открытые заказы города с таймером в кругах.
    /// Наведение на заказ подсвечивает его районы на карте (hover(contract), уход — hover(null)).
    /// Заголовок сворачивает панель, чтобы не мешала смотреть на карту.
    /// </summary>
    public sealed class CoopPanel : VisualElement
    {
        readonly Action<Contract> _hover;
        Contract _pointerOrder, _focusedOrder;

        void EndPreview()
        {
            if (_pointerOrder == null && _focusedOrder == null) return;
            _pointerOrder = _focusedOrder = null;
            _hover?.Invoke(null);
        }
        readonly Label _score;
        readonly Label _titleLabel;
        readonly Label _crisisCaption;
        readonly VisualElement _meter;
        readonly Label _crisisLabel;
        readonly Label _forecast;
        readonly VisualElement _orders;
        readonly VisualElement _body;
        readonly MenuIcon _chevron;
        readonly List<VisualElement> _cells = new List<VisualElement>();
        readonly CoopOrderPlan _plan = new CoopOrderPlan();
        readonly Button _planning;
        Game _session;
        int _viewer = -1;
        Action _changed;
        public int Priority(int seat, string id) => _plan.Priority(seat, id);

        public CoopAssignment[] Capture(Game game)
        {
            if (game == null || !game.IsCooperative || game != _session) return null;
            _plan.Retain(game.CityOrders);
            return _plan.Capture();
        }

        public void Bind(Game game, CoopAssignment[] saved, Action changed)
        {
            EndPreview();
            _session = game;
            _changed = changed;
            _editing = false;
            _signature = null;
            _plan.Clear();
            if (game == null || !game.IsCooperative || saved == null) return;
            var active = new List<string>();
            foreach (var order in game.CityOrders) active.Add(order.Contract.Id);
            _plan.Restore(saved, game.Players.Count, active);
        }
        bool _editing;
        bool _collapsed;
        string _signature;

        public CoopPanel(Action<Contract> hover)
        {
            _hover = hover;
            style.position = Position.Absolute;
            style.right = 14f;
            style.top = 14f;
            style.width = 300f;
            style.backgroundColor = Theme.PanelGlass;
            Ui.Radius(this, 12f);
            Ui.Border(this, 1f, Theme.Line);
            Ui.Padding(this, 10f, 12f);
            Ui.Shadow(this, 10f);

            var head = Ui.Row();
            head.pickingMode = PickingMode.Position;
            head.style.alignItems = Align.Center;
            var icon = new MenuIcon(MenuIcon.Glyph.Skyline, 20f, Theme.Gold);
            icon.style.marginRight = 8f;
            head.Add(icon);
            var title = Ui.Text(LocalizationService.Language == "en" ? "CITY VS EVERYONE" : "ГОРОД ПРОТИВ ВСЕХ", 12f, Theme.Gold, true);
            _titleLabel = title;
            title.style.letterSpacing = 1.2f;
            title.style.flexGrow = 1f;
            head.Add(title);
            _score = Ui.Number("", 15f, Theme.Text, true);
            _score.style.marginRight = 6f;
            head.Add(_score);
            _chevron = new MenuIcon(MenuIcon.Glyph.Chevron, 14f, Theme.TextDim) { Level = 1 };
            head.Add(_chevron);
            head.RegisterCallback<ClickEvent>(_ =>
            {
                _collapsed = !_collapsed;
                if (_collapsed) EndPreview();
                _chevron.Level = _collapsed ? 0 : 1;
                Ui.Show(_body, !_collapsed);
                Ui.ButtonClicked?.Invoke();
            });
            Add(head);

            _body = Ui.Column();
            Add(_body);
            var crisisRow = Ui.Row();
            crisisRow.style.alignItems = Align.Center;
            crisisRow.style.marginTop = 8f;
            var crisisCaption = Ui.Text(LocalizationService.Language == "en" ? "Crisis" : "Кризис", 12f, Theme.TextDim, true);
            _crisisCaption = crisisCaption;
            crisisCaption.style.width = 52f;
            crisisRow.Add(crisisCaption);
            _meter = Ui.Row();
            _meter.style.flexGrow = 1f;
            _meter.style.height = 10f;
            crisisRow.Add(_meter);
            _crisisLabel = Ui.Number("", 12f, Theme.Text, true);
            _crisisLabel.style.marginLeft = 8f;
            _crisisLabel.style.width = 38f;
            _crisisLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            crisisRow.Add(_crisisLabel);
            _body.Add(crisisRow);
            _forecast = Ui.Text("", 12f, Theme.TextDim);
            _forecast.name = "coop-crisis-forecast";
            _forecast.style.marginTop = 4f;
            _forecast.style.whiteSpace = WhiteSpace.Normal;
            _body.Add(_forecast);

            _orders = Ui.Column();
            _orders.style.marginTop = 6f;
            var viewport = new ScrollView(ScrollViewMode.Vertical);
            viewport.style.maxHeight = 250f;
            Ui.StyleScroller(viewport);
            viewport.Add(_orders);
            _body.Add(viewport);
            _planning = Ui.Button("", () =>
            {
                _editing = !_editing;
                _signature = null;
                Set(_session, _viewer);
            }, ButtonKind.Secondary, 12f);
            _planning.name = "gamepad-coop-plan";
            _planning.style.marginTop = 6f;
            _body.Add(_planning);
        }

        public static Color CrisisColor(float t) =>
            t < 0.5f ? Color.Lerp(GameColors.Success, GameColors.Warning, t * 2f) : Color.Lerp(GameColors.Warning, GameColors.Danger, (t - 0.5f) * 2f);

        public void Set(Game game, int viewer = -1)
        {
            _viewer = viewer;
            if (!ReferenceEquals(game, _session))
            {
                Bind(game, null, null);
            }
            if (game == null || !game.IsCooperative)
            {
                Ui.Show(this, false);
                return;
            }
            Ui.Show(this, true);
            bool english = LocalizationService.Language == "en";
            _titleLabel.text = english ? "CITY VS EVERYONE" : "ГОРОД ПРОТИВ ВСЕХ";
            _crisisCaption.text = english ? "Crisis" : "Кризис";
            _score.text = $"{game.OrdersDone}/{game.OrdersTarget}";

            // Шкала: столько делений, сколько максимум кризиса.
            if (_cells.Count != game.CrisisMax)
            {
                _meter.Clear();
                _cells.Clear();
                for (int i = 0; i < game.CrisisMax; i++)
                {
                    var cell = Ui.Box();
                    cell.style.flexGrow = 1f;
                    cell.style.marginRight = i < game.CrisisMax - 1 ? 2f : 0f;
                    Ui.Radius(cell, 2f);
                    Ui.Transitions(cell, 0.3f, "background-color");
                    _cells.Add(cell);
                    _meter.Add(cell);
                }
            }
            for (int i = 0; i < _cells.Count; i++)
                _cells[i].style.backgroundColor = i < game.Crisis
                    ? CrisisColor(i / (float)Mathf.Max(1, game.CrisisMax - 1))
                    : new Color(1f, 1f, 1f, 0.10f);
            _crisisLabel.text = $"{game.Crisis}/{game.CrisisMax}";
            _crisisLabel.style.color = CrisisColor(game.Crisis / (float)Mathf.Max(1, game.CrisisMax));

            var forecast = game.NextCrisis;
            bool showForecast = game.Phase != GamePhase.GameOver &&
                (forecast.Growth > 0 || forecast.ExpiryCost > 0 || forecast.EventRisk);
            Ui.Show(_forecast, showForecast);
            if (showForecast)
            {
                var lines = new List<string>();
                if (forecast.Growth > 0 || forecast.ExpiryCost > 0)
                {
                    string total = $"{forecast.Projected}/{game.CrisisMax}";
                    string label = english ? "Next round if no orders completed" : "Следующий круг без сдачи заказов";
                    lines.Add(label + " · " + total + (forecast.AtLimit ? (english ? " · Defeat" : " · Поражение") : ""));
                    var causes = new List<string>();
                    if (forecast.Growth > 0) causes.Add(english ? "Growth +1" : "Рост +1");
                    if (forecast.ExpiryCost > 0) causes.Add(english
                        ? $"Expiring orders ({forecast.Due}) +{forecast.ExpiryCost}"
                        : $"Просрочки ({forecast.Due}) +{forecast.ExpiryCost}");
                    lines.Add(string.Join(" · ", causes));
                }
                if (forecast.EventRisk) lines.Add(english
                    ? "One adverse event could end the game."
                    : "Одно неблагоприятное событие может привести к поражению.");
                _forecast.text = string.Join("\n", lines);
                _forecast.style.color = forecast.AtLimit || forecast.EventRisk ? GameColors.Danger : Theme.Text;
                _forecast.tooltip = english
                    ? $"Events excluded. Each completed order reduces crisis by up to {game.Config.CoopCrisisReliefPerOrder}."
                    : $"Без учёта событий. Каждый выполненный заказ снижает кризис максимум на {game.Config.CoopCrisisReliefPerOrder}.";
            }

            // Карточки заказов пересобираем, только когда что-то изменилось.
            var signature = LocalizationService.Language + ";" + string.Join(";", Signature(game));
            if (_editing) signature += $"|{viewer}|{game.History.Count}|{game.Phase}|" + string.Join(",", game.Players.Select(p => p.RoadPieces));
            if (signature == _signature) return;
            _signature = signature;
            EndPreview();
            _orders.Clear();
            _plan.Retain(game.CityOrders);
            Ui.Show(_planning, game.CityOrders.Count > 0);
            _planning.text = _editing ? (english ? "Done" : "Готово") :
                (english ? "Assign orders" : "Распределить заказы");
            Action refreshSuggestions = null;
            var warnings = new Dictionary<string, Label>();
            if (_editing && game.CityOrders.Count > 0)
            {
                var hint = Ui.Text(_changed != null
                    ? (english ? "Tap to assign. Smart bots use roles to break deadline ties." : "Нажмите для назначения. При равных сроках умные боты учитывают роли.")
                    : english ? "Tap to cycle companies. Local notes only, cleared on reload. Bots play independently." :
                    "Нажимайте для смены компании. Пометки видны только здесь до перезагрузки. Боты играют самостоятельно.", 12f, Theme.TextDim);
                hint.style.whiteSpace = WhiteSpace.Normal;
                _orders.Add(hint);
                var advice = new CoopRouteAdvice(game, viewer);
                var preview = Ui.Text("", 12f, Theme.Gold);
                preview.style.whiteSpace = WhiteSpace.Normal;
                _orders.Add(preview);
                CoopOrderPlan suggested = null;
                var accept = Ui.Button(english ? "Fill vacant leads" : "Назначить свободных ведущих", () =>
                {
                    if (_session != game || suggested == null) return;
                    _plan.Restore(suggested.Capture(), game.Players.Count, game.CityOrders.Select(o => o.Contract.Id));
                    _changed?.Invoke();
                    _signature = null;
                    Set(game, _viewer);
                }, ButtonKind.Secondary, 12f);
                accept.name = "gamepad-coop-fill-leads";
                _orders.Add(accept);
                refreshSuggestions = () =>
                {
                    suggested = _plan.SuggestLeads(game.CityOrders, game.Players.Select(p => p.RoadPieces).ToArray(), advice.Eligible);
                    bool canAssign = false;
                    var lines = new List<string>();
                    for (int i = 0; i < game.CityOrders.Count; i++)
                    {
                        string key = game.CityOrders[i].Contract.Id;
                        bool vacant = _plan.Seat(key, false) < 0;
                        if (warnings.TryGetValue(key, out var warning)) Ui.Show(warning, vacant);
                        int seat = suggested.Seat(key, false);
                        string note = "";
                        if (vacant && seat >= 0)
                        {
                            canAssign = true;
                            note = game.Players[seat].Name;
                        }
                        else if (vacant) note = english ? "No suitable lead found" : "Нет подходящего ведущего";
                        if (advice.Ready(key))
                            note += (note.Length > 0 ? " · " : "") + (english ? "You can build now" : "Вы можете строить сейчас");
                        if (note.Length > 0) lines.Add($"#{i + 1} · {note}");
                    }
                    preview.text = (english ? "Route suggestions" : "Подсказки по маршрутам") + "\n" + string.Join("\n", lines);
                    Ui.Show(preview, lines.Count > 0);
                    Ui.Show(accept, canAssign);
                };
            }
            if (game.CityOrders.Count == 0)
            {
                var none = Ui.Text(english ? "No city orders: the contract deck is empty." : "Заказов нет — колода контрактов пуста.", 12f, Theme.TextDim);
                none.style.whiteSpace = WhiteSpace.Normal;
                _orders.Add(none);
            }
            int number = 0;
            foreach (var order in game.CityOrders)
            {
                if (order.RoundsLeft <= 1)
                {
                    var warning = Ui.Text(english ? "Last round · assign a lead" : "Последний круг · назначьте ведущего", 11f, GameColors.Warning, true);
                    warnings[order.Contract.Id] = warning;
                    Ui.Show(warning, _plan.Seat(order.Contract.Id, false) < 0);
                    _orders.Add(warning);
                }
                _orders.Add(OrderRow(game, order, ++number));
                var id = order.Contract.Id;
                string Role(bool support)
                {
                    int seat = _plan.Seat(id, support);
                    string role = support ? (english ? "Support" : "Помощник") : (english ? "Lead" : "Ведущий");
                    return role + " · " + (seat < 0 ? "—" : game.Players[seat].Name);
                }
                if (_editing)
                {
                    var controls = Ui.Row();
                    foreach (bool support in new[] { false, true })
                    {
                        Button button = null;
                        button = Ui.Button(Role(support), () =>
                        {
                            _plan.Cycle(id, support, game.Players.Count);
                            button.text = Role(support);
                            refreshSuggestions?.Invoke();
                            _changed?.Invoke();
                        }, ButtonKind.Secondary, 11f);
                        button.name = "gamepad-coop-" + (support ? "support-" : "lead-") + id;
                        button.style.flexBasis = 0f;
                        button.style.flexGrow = 1f;
                        button.style.minWidth = 0f;
                        button.style.overflow = Overflow.Hidden;
                        button.style.textOverflow = TextOverflow.Ellipsis;
                        controls.Add(button);
                    }
                    _orders.Add(controls);
                }
                else
                {
                    var notes = new List<string>();
                    if (_plan.Seat(id, false) >= 0) notes.Add(Role(false));
                    if (_plan.Seat(id, true) >= 0) notes.Add(Role(true));
                    if (notes.Count == 0) continue;
                    var summary = Ui.Text(string.Join(" / ", notes), 11f, Theme.Gold);
                    summary.style.whiteSpace = WhiteSpace.Normal;
                    _orders.Add(summary);
                }
            }
            refreshSuggestions?.Invoke();
        }

        static IEnumerable<string> Signature(Game game)
        {
            foreach (var order in game.CityOrders) yield return order.Contract.Id + ":" + order.RoundsLeft;
        }

        VisualElement OrderRow(Game game, CityOrder order, int number)
        {
            var contract = order.Contract;
            var map = game.Map;
            bool urgent = order.RoundsLeft <= 1;
            var row = Ui.Row();
            row.pickingMode = PickingMode.Position;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 5f;
            row.style.backgroundColor = new Color(0f, 0f, 0f, 0.22f);
            Ui.Radius(row, 8f);
            Ui.Padding(row, 6f, 8f);
            row.style.borderLeftWidth = 4f;
            row.style.borderLeftColor = urgent ? GameColors.Danger : order.RoundsLeft <= 2 ? GameColors.Warning : GameColors.Success;
            Ui.Transitions(row, "background-color");

            var texts = Ui.Column();
            texts.style.flexGrow = 1f;
            texts.style.flexShrink = 1f;
            string route = $"{MagnateLocationText.Name(map.DistrictName(contract.DistrictA))} — {MagnateLocationText.Name(map.DistrictName(contract.DistrictB))}";
            var name = Ui.Text(_editing ? $"#{number} · {route}" : route, 13f, Theme.Text, true);
            name.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(name);
            if (contract.IsComplex)
                texts.Add(Ui.Text((LocalizationService.Language == "en" ? (contract.Kind == ContractKind.Transit ? "via " : "and ") : (contract.Kind == ContractKind.Transit ? "через " : "и ")) + MagnateLocationText.Name(map.DistrictName(contract.DistrictC)), 11f, Theme.TextDim));
            row.Add(texts);

            var right = Ui.Column();
            right.style.alignItems = Align.FlexEnd;
            right.style.marginLeft = 6f;
            right.Add(Ui.Number($"+{contract.Points}", 13f, Theme.Gold, true));
            var timer = Ui.Row();
            timer.style.alignItems = Align.Center;
            var clock = new MenuIcon(MenuIcon.Glyph.Clock, 12f, urgent ? GameColors.Danger : Theme.TextDim);
            clock.style.marginRight = 3f;
            timer.Add(clock);
            timer.Add(Ui.Text(RoundLabel(order.RoundsLeft), 11f,
                urgent ? GameColors.Danger : Theme.TextDim, urgent));
            right.Add(timer);
            row.Add(right);

            row.focusable = true;
            row.name = "gamepad-coop-order-" + contract.Id;
            row.tooltip = LocalizationService.Language == "en"
                ? "Outlined roads show a suggested route. A double outline means you can build now."
                : "Контуром отмечены дороги предлагаемого маршрута. Двойной контур — можно строить сейчас.";
            row.RegisterCallback<FocusEvent>(_ =>
            {
                _focusedOrder = contract;
                _hover?.Invoke(_pointerOrder ?? contract);
            });
            row.RegisterCallback<BlurEvent>(_ =>
            {
                if (_focusedOrder != contract) return;
                _focusedOrder = null;
                _hover?.Invoke(_pointerOrder);
            });
            row.RegisterCallback<PointerEnterEvent>(_ =>
            {
                _pointerOrder = contract;
                row.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f);
                _hover?.Invoke(contract);
            });
            row.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                row.style.backgroundColor = new Color(0f, 0f, 0f, 0.22f);
                if (_pointerOrder != contract) return;
                _pointerOrder = null;
                _hover?.Invoke(_focusedOrder);
            });
            return row;
        }

        static string RoundLabel(int rounds)
        {
            if (LocalizationService.Language == "en")
                return rounds == 1 ? "final round" : $"{rounds} rounds";
            return rounds == 1 ? "последний круг" : $"{rounds} {Plural(rounds)}";
        }

        static string Plural(int n)
        {
            int last = n % 10, lastTwo = n % 100;
            if (last == 1 && lastTwo != 11) return "круг";
            if (last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14)) return "круга";
            return "кругов";
        }
    }
}
