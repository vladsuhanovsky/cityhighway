using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// «Песочница правил»: маленькие интерактивные окна поверх страницы правил. Каждое показывает одну механику
    /// на числах из GameConfig, без запуска партии: кликаете — сразу видно, что изменилось и почему.
    /// </summary>
    public static class RuleSandbox
    {
        static string Text(string key) => LocalizationService.Get("menu.road_demo." + key);
        static string Format(string key, params object[] args) => string.Format(Text(key), args);

        static bool En => LocalizationService.Language == "en";
        public enum Kind { Toll, Highway, Influence, Deal }

        public static string Title(Kind kind)
        {
            switch (kind)
            {
                case Kind.Toll: return (En ? "Sandbox: contracts and tolls" : "Песочница: контракт и проезд");
                case Kind.Highway: return (En ? "Sandbox: highways and traffic jams" : "Песочница: магистраль и пробки");
                case Kind.Influence: return (En ? "Sandbox: influence" : "Песочница: влияние");
                default: return (En ? "Sandbox: trade" : "Песочница: сделка");
            }
        }

        public static VisualElement Build(Kind kind, GameConfig config)
        {
            switch (kind)
            {
                case Kind.Toll: return Toll(config);
                case Kind.Highway: return Highway(config);
                case Kind.Influence: return Influence(config);
                default: return Deal(config);
            }
        }

        /// <summary>Short, resettable examples. Local UI state only; no live Game or profile is touched.</summary>
        public static VisualElement BuildBookExample(GameMode mode, GameConfig config = null)
        {
            config = config ?? new GameConfig();
            if (mode == GameMode.Classic)
            {
                var classic = Ui.Column();
                classic.name = "book-demo-classic";
                classic.Add(Ui.Text(LocalizationService.Get("game.book_demo.try"), 18f, Theme.Gold, true));
                classic.Add(Build(Kind.Toll, config));
                return classic;
            }

            var root = Ui.Card(16f);
            root.name = mode == GameMode.Coop ? "book-demo-coop" : "book-demo-magnate";
            root.style.backgroundColor = Theme.PanelLight;
            root.Add(Ui.Text(LocalizationService.Get("game.book_demo.try"), 18f, Theme.Gold, true));
            bool coop = mode == GameMode.Coop;
            root.Add(Hint(coop ? LocalizationService.Get("game.book_demo.coop_hint") : LocalizationService.Get("game.book_demo.magnate_hint")));
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            row.style.justifyContent = Justify.Center;
            var a = Ui.Text(LocalizationService.Get("game.book_demo.a"), 18f, Theme.Gold, true);
            var b = Ui.Text(LocalizationService.Get("game.book_demo.b"), 18f, Theme.Gold, true);
            var middle = Ui.Text("●", 22f, Theme.TextDim);
            bool first = false, second = false, delivered = false;
            int initialCrisis = Math.Min(config.CoopCrisisMax, Math.Max(config.CoopCrisisStart, config.CoopCrisisReliefPerOrder + 1));
            var status = Ui.Text("", 17f, Theme.Text, true);
            status.name = "book-demo-status";
            status.style.whiteSpace = WhiteSpace.Normal;
            Button left = null, right = null, deliver = null;
            void Update()
            {
                left.text = first ? LocalizationService.Get("game.book_demo.road_built") : LocalizationService.Get("game.book_demo.build");
                right.text = second ? LocalizationService.Get("game.book_demo.road_built") : LocalizationService.Get("game.book_demo.build");
                left.style.backgroundColor = first ? Palette.PlayerColor(0) : Theme.Panel;
                right.style.backgroundColor = second ? Palette.PlayerColor(coop ? 1 : 0) : Theme.Panel;
                bool connected = first && second;
                if (deliver != null) deliver.SetEnabled(connected && !delivered);
                status.text = coop
                    ? connected ? string.Format(LocalizationService.Get("game.book_demo.coop_done"), initialCrisis, Math.Max(0, initialCrisis - config.CoopCrisisReliefPerOrder))
                        : string.Format(LocalizationService.Get("game.book_demo.coop_wait"), initialCrisis)
                    : delivered ? LocalizationService.Get("game.book_demo.magnate_done")
                        : connected ? LocalizationService.Get("game.book_demo.magnate_ready") : LocalizationService.Get("game.book_demo.magnate_wait");
                status.style.color = (coop ? connected : delivered) ? GameColors.Success : Theme.Text;
            }
            left = Ui.Button("", () => { first = !first; delivered = false; Update(); }, ButtonKind.Secondary, 15f);
            left.name = "gamepad-book-demo-left";
            right = Ui.Button("", () => { second = !second; delivered = false; Update(); }, ButtonKind.Secondary, 15f);
            right.name = "gamepad-book-demo-right";
            foreach (var element in new VisualElement[] { a, left, middle, right, b })
            {
                element.style.marginLeft = 5f;
                element.style.marginRight = 5f;
                row.Add(element);
            }
            root.Add(row);
            status.style.marginTop = 12f;
            root.Add(status);
            var actions = Ui.Row();
            actions.style.justifyContent = Justify.FlexEnd;
            actions.style.flexWrap = Wrap.Wrap;
            if (!coop)
            {
                deliver = Ui.Button(LocalizationService.Get("game.book_demo.deliver"), () => { if (first && second) delivered = true; Update(); }, ButtonKind.Primary, 15f);
                deliver.name = "gamepad-book-demo-deliver";
                actions.Add(deliver);
            }
            var reset = Ui.Button(LocalizationService.Get("game.book_demo.reset"), () => { first = second = delivered = false; Update(); }, ButtonKind.Ghost, 14f);
            reset.name = "gamepad-book-demo-reset";
            actions.Add(reset);
            root.Add(actions);
            Update();
            return root;
        }

        static readonly Color Own = Palette.PlayerColor(0);
        static readonly Color Rival = Palette.PlayerColor(1);
        static readonly Color Free = new Color(1f, 1f, 1f, 0.28f);
        static readonly Color Spot = new Color(0.85f, 0.86f, 0.90f);

        static Label Hint(string text)
        {
            var label = Ui.Text(text, 13f, Theme.TextDim);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginBottom = 8f;
            return label;
        }

        static VisualElement ResultBox(out Label title, out Label body)
        {
            var box = Ui.Column();
            box.style.marginTop = 10f;
            box.style.backgroundColor = new Color(0f, 0f, 0f, 0.25f);
            Ui.Radius(box, 3f);
            Ui.Padding(box, 10f, 14f);
            box.style.borderLeftWidth = 5f;
            title = Ui.Text("", 16f, Theme.Text, true);
            title.style.whiteSpace = WhiteSpace.Normal;
            title.name = "example-verdict";
            body = Ui.Text("", 13f, Theme.Text);
            body.style.whiteSpace = WhiteSpace.Normal;
            body.style.marginTop = 2f;
            box.Add(title);
            box.Add(body);
            return box;
        }

        // ================================================================== Контракт и проезд

        internal enum RouteStatus { Valid, Incomplete, NoOwnedRoad, TooManyRivals }

        internal readonly struct RouteQuote
        {
            internal readonly RouteStatus Status;
            internal readonly int Fee, Rivals;
            internal bool Valid => Status == RouteStatus.Valid;

            internal RouteQuote(RouteStatus status, int fee, int rivals)
            {
                Status = status;
                Fee = fee;
                Rivals = rivals;
            }
        }

        // Standard contract with no discounts. The two paths are independent what-if scenarios.
        internal static RouteQuote Quote(GameConfig config, int[] roads, int start, int count)
        {
            int own = 0, rivals = 0, cost = 0;
            for (int i = start; i < start + count; i++)
            {
                switch (roads[i])
                {
                    case 1: own++; break;
                    case 2: rivals++; cost += config.TollPerRoad; break;
                    case 3: rivals++; cost += config.TollPerRoad * config.RushHourTollMultiplier; break;
                    default: return new RouteQuote(RouteStatus.Incomplete, 0, 0);
                }
            }
            var status = own == 0 ? RouteStatus.NoOwnedRoad :
                rivals > config.MaxForeignRoadsPerContract ? RouteStatus.TooManyRivals : RouteStatus.Valid;
            return new RouteQuote(status, cost, rivals);
        }

        internal static int BestRoute(RouteQuote upper, RouteQuote lower) =>
            upper.Valid && (!lower.Valid || upper.Fee <= lower.Fee) ? 0 : lower.Valid ? 1 : -1;

        static string Explain(RouteQuote route, int limit)
        {
            switch (route.Status)
            {
                case RouteStatus.Incomplete: return Text("gap");
                case RouteStatus.NoOwnedRoad: return Text("no_own");
                case RouteStatus.TooManyRivals: return Format("limit", route.Rivals, limit);
                default: return Format("price", route.Fee);
            }
        }

                static VisualElement Toll(GameConfig config)
        {
            var root = Ui.Column();
            root.Add(Hint(Format("contract", config.MaxForeignRoadsPerContract) + " " +
                Text(config.UpgradeEnabled ? "cycle" : "cycle_basic")));
            var board = new SandboxBoard(640f, 220f)
                .Place("a", 0.07f, 0.52f, MapView.FromColor, (En ? "District A" : "Район А"))
                .Place("x", 0.33f, 0.18f, Spot, null)
                .Place("y", 0.66f, 0.18f, Spot, null)
                .Place("z", 0.50f, 0.84f, Spot, null)
                .Place("b", 0.93f, 0.52f, MapView.ToColor, (En ? "District B" : "Район Б"));
            var roads = new[] { board.Road("ax", "a", "x"), board.Road("xy", "x", "y"), board.Road("yb", "y", "b"), board.Road("az", "a", "z"), board.Road("zb", "z", "b") };
            int[] state = { 1, 2, 2, 0, 0 };
            int[] previous = null;
            var result = ResultBox(out var title, out var body);
            Button undo = null;
            board.name = "toll-board";
            root.Add(board);
            var switches = new Button[roads.Length];
            var summaries = new Label[2];
            string[] names = { Text("upper"), Text("lower") };
            for (int path = 0; path < 2; path++)
            {
                var summary = Ui.Text("", 14, Theme.Text, true);
                summary.name = "toll-route-" + path;
                summary.style.marginTop = 6;
                summary.style.whiteSpace = WhiteSpace.Normal;
                root.Add(summary);
                summaries[path] = summary;
                var row = Ui.Row();
                row.style.flexWrap = Wrap.Wrap;
                row.style.marginTop = 4;
                root.Add(row);
                for (int i = path == 0 ? 0 : 3; i < (path == 0 ? 3 : 5); i++)
                {
                    int slot = i;
                    var button = MenuSkin.Button("", () => Cycle(slot), ButtonKind.Secondary, 14f);
                    button.name = "gamepad-toll-road-" + roads[i].Id;
                    button.style.flexGrow = 1;
                    button.style.flexBasis = 144;
                    button.style.whiteSpace = WhiteSpace.Normal;
                    button.style.marginRight = button.style.marginBottom = 4;
                    button.RegisterCallback<FocusInEvent>(_ => board.FocusLink(roads[slot]));
                    button.RegisterCallback<FocusOutEvent>(_ => board.FocusLink(null));
                    row.Add(button);
                    switches[i] = button;
                }
            }
            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            root.Add(actions);
            void Scenario(string key, int[] layout)
            {
                var button = MenuSkin.Button(Text(key), () =>
                {
                    previous = state;
                    state = (int[])layout.Clone();
                    Update();
                }, ButtonKind.Ghost, 14);
                button.name = "gamepad-toll-" + key;
                button.style.marginRight = button.style.marginBottom = 4;
                actions.Add(button);
            }
            undo = MenuSkin.Button(Text("undo"), () =>
            {
                if (previous == null) return;
                state = previous;
                previous = null;
                Update();
            }, ButtonKind.Ghost, 14);
            undo.name = "gamepad-toll-undo";
            Scenario("detour", new[] { 1, config.UpgradeEnabled ? 3 : 2, 2, 1, 2 });
            Scenario("tie", new[] { 1, 1, 2, 1, 2 });
            Scenario("blocked", new[] { 0, 1, 2, 2, 2 });
            actions.Add(undo);
            root.Add(result);

            void Cycle(int index)
            {
                if (index < 0 || index >= state.Length) return;
                previous = (int[])state.Clone();
                state[index] = (state[index] + 1) % (config.UpgradeEnabled ? 4 : 3);
                Ui.Changed?.Invoke();
                Update();
            }

            void Update()
            {
                Ui.SetEnabled(undo, previous != null);
                var upper = Quote(config, state, 0, 3);
                var lower = Quote(config, state, 3, 2);
                int best = BestRoute(upper, lower);
                bool tied = upper.Valid && lower.Valid && upper.Fee == lower.Fee;
                for (int path = 0; path < 2; path++)
                {
                    var quote = path == 0 ? upper : lower;
                    bool cheapest = tied || best == path;
                    summaries[path].text = (cheapest ? "✓ " : "") + names[path] + " · " +
                        Explain(quote, config.MaxForeignRoadsPerContract);
                    summaries[path].style.color = cheapest ? Theme.Gold : Theme.Text;
                }
                for (int i = 0; i < roads.Length; i++)
                {
                    var link = roads[i];
                    int s = state[i];
                    link.Color = s == 0 ? Free : s == 1 ? Own : Rival;
                    link.Dashed = s == 0;
                    link.Frame = s == 3;
                    link.Highlight = tied || (i < 3 ? best == 0 : best == 1);
                    string prefix = $"{i + 1} · ";
                    string type = Text(s == 0 ? "free" : s == 1 ? "own" : s == 2 ? "rival" : "express");
                    int toll = config.TollPerRoad * (s == 3 ? config.RushHourTollMultiplier : 1);
                    link.Label = prefix + type;
                    switches[i].text = link.Label + (s >= 2 ? $" (−{toll})" : "");
                }
                title.text = best < 0 ? Text("incomplete") : tied ? Text("same") :
                    Format("cheapest", names[best], best == 0 ? upper.Fee : lower.Fee);
                title.style.color = best < 0 ? Theme.Gold : GameColors.Success;
                result.style.borderLeftColor = title.style.color.value;
                body.text = best < 0 ? Text("repair") : Text("fixed");
                board.Refresh();
            }

            board.Clicked += link => Cycle(Array.IndexOf(roads, link));
            Update();
            return root;
        }

        // ================================================================== Магистраль и пробки

        internal readonly struct HighwayReport
        {
            internal readonly int Cards, Points, Income, Lost, Next, NormalTrips;
            internal readonly bool Jammed, Upgraded;

            internal HighwayReport(GameConfig config, int length, int traffic, int upgradedAt)
            {
                length = Math.Max(1, Math.Min(config.MaxRoadLength, length));
                traffic = Math.Max(0, traffic);
                Upgraded = config.UpgradeEnabled && upgradedAt >= 0;
                NormalTrips = Upgraded ? Math.Min(traffic, upgradedAt) : traffic;
                Cards = (length + 1) / 2;
                Points = config.PointsForLength(length) + (Upgraded ? config.UpgradePoints : 0);
                int normal = config.TollPerRoad;
                int express = normal * config.RushHourTollMultiplier;
                // Each completed contract keeps the rate that applied at the time.
                Income = NormalTrips * normal + (traffic - NormalTrips) * express;
                Lost = config.JamThreshold > 0
                    ? Math.Max(0, NormalTrips - config.JamThreshold) * config.JamFee : 0;
                Jammed = !Upgraded && config.JamThreshold > 0 && traffic >= config.JamThreshold;
                Next = Upgraded ? express : normal + (Jammed ? config.JamFee : 0);
            }
        }

        static VisualElement Highway(GameConfig config)
        {
            var root = Ui.Column();
            root.Add(Hint(Text("experiment")));
            int length = Math.Min(3, config.MaxRoadLength);
            int traffic = 1, upgradedAt = -1;
            int maxTraffic = Math.Max(6, config.JamThreshold + 1);
            var board = new SandboxBoard(640, 92) { name = "highway-board" };
            board.Place("a", .08f, .5f, Spot, null).Place("b", .92f, .5f, Spot, null);
            var road = board.Road("r", "a", "b");
            road.Color = Own;
            root.Add(board);
            var result = ResultBox(out var title, out var body);
            var line = Ui.Text("", 15, Theme.Gold, true);
            line.name = "highway-next";
            line.style.whiteSpace = WhiteSpace.Normal;
            result.Add(line);
            var history = Hint("");
            history.name = "highway-history";
            result.Add(history);

            VisualElement Row()
            {
                var row = Ui.Row();
                row.style.flexWrap = Wrap.Wrap;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 6;
                root.Add(row);
                return row;
            }
            Button ActionButton(VisualElement row, string key, Action action, bool primary = false)
            {
                var b = MenuSkin.Button(Text(key), action, primary ? ButtonKind.Primary : ButtonKind.Secondary, 14f);
                b.name = "gamepad-highway-" + key;
                b.style.marginRight = b.style.marginBottom = 4;
                b.style.maxWidth = Length.Percent(100);
                b.style.whiteSpace = WhiteSpace.Normal;
                row.Add(b);
                return b;
            }
            Label Value(VisualElement row, string key)
            {
                var label = Ui.Text("", 14, Theme.Text, true);
                label.name = "highway-" + key;
                label.style.minWidth = 144;
                row.Add(label);
                return label;
            }
            var lengths = Row();
            var size = Value(lengths, "length");
            var trips = Row();
            var count = Value(trips, "traffic");
            var actions = Row();
            Button shorter = null, longer = null, remove = null, add = null, upgrade = null, early = null;
            shorter = ActionButton(lengths, "shorter", () => { length--; Update(); });
            longer = ActionButton(lengths, "longer", () => { length++; Update(); });
            remove = ActionButton(trips, "remove", () =>
            {
                traffic--;
                // Rewind the upgrade when removing a trip that preceded it.
                if (upgradedAt > traffic) upgradedAt = -1;
                Update();
            });
            add = ActionButton(trips, "add", () => { traffic++; Update(); });
            if (config.JamThreshold > 0)
                ActionButton(trips, "threshold", () =>
                {
                    traffic = config.JamThreshold;
                    upgradedAt = -1;
                    Update();
                });
            if (config.UpgradeEnabled)
            {
                upgrade = ActionButton(actions, "upgrade", () =>
                {
                    upgradedAt = upgradedAt < 0 ? traffic : -1;
                    Update();
                }, true);
                early = ActionButton(actions, "early", () => { upgradedAt = 0; Update(); });
            }
            else actions.Add(Hint(Text("disabled")));
            root.Add(result);

            void Update()
            {
                var report = new HighwayReport(config, length, traffic, upgradedAt);
                size.text = Format("length", length);
                count.text = Format("traffic", traffic);
                Ui.SetEnabled(shorter, length > 1);
                Ui.SetEnabled(longer, length < config.MaxRoadLength);
                Ui.SetEnabled(remove, traffic > 0);
                Ui.SetEnabled(add, traffic < maxTraffic);
                if (upgrade != null)
                {
                    upgrade.text = report.Upgraded ? Text("revert") : Format("upgrade", report.Cards);
                    Ui.SetEnabled(early, upgradedAt != 0 && traffic > 0);
                }
                road.Frame = report.Upgraded;
                road.Highlight = report.Jammed;
                road.Label = Text(report.Upgraded ? "express" : report.Jammed ? "jam" : "regular");
                board.Refresh();
                title.text = Format("income", report.Points, report.Income);
                body.text = Format("lost", report.Lost);
                line.text = Format("next_trip", report.Next);
                history.text = report.Upgraded ? Format("history", report.NormalTrips, traffic - report.NormalTrips)
                    : report.Jammed ? Format("surcharge", config.JamFee)
                    : config.JamThreshold > 0 ? Format("remaining", config.JamThreshold - traffic) : Text("no_jams");
                result.style.borderLeftColor = report.Jammed ? GameColors.Danger : GameColors.Success;
            }

            Update();
            return root;
        }

        // ================================================================== Влияние

        static VisualElement Influence(GameConfig config)
        {
            var root = Ui.Column();
            root.Add(Hint((En ? "Earn and spend influence, at most once per turn before the main action. " : "Копите влияние и тратьте его: не больше одного раза за ход, до основного действия. ") +
                          (En ? "This example has a snowstorm and five face-up cards." : "Здесь идёт снегопад, а в открытом ряду — пять карт.")));
            int influence = 6, turn = 1, refreshes = 0;
            bool usedThisTurn = false, permit = false, snow = true;
            var random = new System.Random(7);
            var market = new Resource[config.FaceUpSlots > 0 ? config.FaceUpSlots : 5];
            void DealMarket() { for (int i = 0; i < market.Length; i++) market[i] = (Resource)random.Next(0, ResourceInfo.Count); }
            DealMarket();

            var top = Ui.Row();
            top.style.alignItems = Align.Center;
            var wallet = Ui.Number("", 30f, new Color(0.75f, 0.60f, 0.98f), true);
            top.Add(wallet);
            var turnLabel = Ui.Text("", 14f, Theme.TextDim, true);
            turnLabel.style.marginLeft = 14f;
            turnLabel.style.flexGrow = 1f;
            top.Add(turnLabel);
            var eventChip = Ui.Text("", 13f, Color.white, true);
            Ui.Radius(eventChip, 8f);
            Ui.Padding(eventChip, 4f, 10f);
            top.Add(eventChip);
            root.Add(top);

            var marketRow = Ui.Row();
            marketRow.style.marginTop = 8f;
            var cards = new List<CardView>();
            for (int i = 0; i < market.Length; i++)
            {
                var card = new CardView(56f, 78f, false);
                card.style.marginRight = 8f;
                Ui.Transitions(card, 0.2f, "opacity", "translate");
                cards.Add(card);
                marketRow.Add(card);
            }
            root.Add(marketRow);

            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginTop = 10f;
            root.Add(actions);
            var income = Ui.Row();
            income.style.marginTop = 4f;
            income.style.flexWrap = Wrap.Wrap;
            root.Add(income);
            var log = Ui.Column();
            log.style.marginTop = 8f;
            log.style.minHeight = 96f;
            root.Add(log);
            var buttons = new Dictionary<InfluenceAction, UnityEngine.UIElements.Button>();

            int CostOf(InfluenceAction action) =>
                InfluenceInfo.Cost(action, config) + (action == InfluenceAction.RefreshMarket ? refreshes * config.InfluenceRefreshStep : 0);

            void Write(string text, Color color)
            {
                var line = Ui.Text(text, 13f, color);
                line.style.whiteSpace = WhiteSpace.Normal;
                log.Insert(0, line);
                Ui.Appear(line);
                while (log.childCount > 4) log.RemoveAt(log.childCount - 1);
            }

            void Update()
            {
                wallet.text = (En ? $"{influence} influence" : $"{influence} вл.");
                turnLabel.text = (En ? $"Turn {turn}" : $"Ход {turn}") + (usedThisTurn ? (En ? " · influence already spent this turn" : " · влияние в этот ход уже потрачено") : (En ? " · you may spend influence" : " · можно потратить"));
                eventChip.text = snow ? (permit ? (En ? "Snowfall (you have a permit)" : "Снегопад (у вас разрешение)") : (En ? "Snowfall: gravel costs more" : "Снегопад: щебень дороже")) : (En ? "No events" : "Событий нет");
                eventChip.style.backgroundColor = snow ? GameView.EventColor(CityEventKind.Snow) : GameColors.Button;
                for (int i = 0; i < cards.Count; i++) cards[i].Set(market[i]);
                foreach (var pair in buttons)
                {
                    int cost = CostOf(pair.Key);
                    pair.Value.text = $"{RulesView.RuleInfluenceTitle(pair.Key)} · {cost}";
                    bool possible = !usedThisTurn && influence >= cost && (pair.Key != InfluenceAction.CancelEvent || snow);
                    Ui.SetEnabled(pair.Value, possible);
                }
            }

            foreach (var action in InfluenceInfo.All)
            {
                var chosen = action;
                var button = Ui.Button("", () =>
                {
                    int cost = CostOf(chosen);
                    influence -= cost;
                    usedThisTurn = true;
                    switch (chosen)
                    {
                        case InfluenceAction.RefreshMarket:
                            refreshes++;
                            DealMarket();
                            foreach (var card in cards) Ui.Appear(card);
                            Write((En ? $"−{cost}: the row was discarded and replaced. Your next refresh costs {config.InfluenceRefreshStep} more." : $"−{cost}: ряд ушёл в сброс, выложены новые карты. Следующее ваше обновление дороже на {config.InfluenceRefreshStep}."), Theme.Text);
                            break;
                        case InfluenceAction.ExtraContracts:
                            Write((En ? $"−{cost}: draw {config.ContractsDrawn + 1} contracts instead of {config.ContractsDrawn}; this consumes your turn." : $"−{cost}: вы берёте {config.ContractsDrawn + 1} контракта вместо {config.ContractsDrawn} — это и есть действие хода."), Theme.Text);
                            break;
                        case InfluenceAction.Permit:
                            permit = true;
                            Write((En ? $"−{cost}: City Hall permit protects you from snow and parade effects this turn." : $"−{cost}: разрешение мэрии — в этот ход снег и парад на вас не действуют."), Theme.Text);
                            break;
                        default:
                            snow = false;
                            Write((En ? $"−{cost}: the event was cancelled for everyone." : $"−{cost}: событие отменено для всех."), Theme.Text);
                            break;
                    }
                    Update();
                }, ButtonKind.Secondary, 13f);
                button.style.marginRight = 8f;
                button.style.marginBottom = 6f;
                buttons[action] = button;
                actions.Add(button);
            }
            void Income(string caption, int amount, string text)
            {
                var button = Ui.Button($"{caption} +{amount}", () =>
                {
                    influence += amount;
                    Write($"+{amount}: {text}", GameColors.Success);
                    Update();
                }, ButtonKind.Ghost, 13f);
                button.style.marginRight = 8f;
                button.style.marginBottom = 6f;
                income.Add(button);
            }
            Income((En ? "Contract completed" : "Контракт выполнен"), config.InfluencePerContract, (En ? "City Hall rewards your completed contract." : "мэрия довольна выполненным контрактом."));
            Income((En ? "New district reached" : "Новый район в сети"), config.InfluencePerNewDistrict, (En ? "your network expanded to a new district." : "ваша сеть дотянулась до нового района."));
            var next = Ui.Button((En ? "Next turn" : "Следующий ход"), () =>
            {
                turn++;
                usedThisTurn = false;
                permit = false;
                Write((En ? $"Turn {turn}: you can spend influence once again." : $"Ход {turn}: влияние снова можно потратить один раз."), Theme.TextDim);
                Update();
            }, ButtonKind.Primary, 13f);
            next.style.marginBottom = 6f;
            income.Add(next);
            Update();
            return root;
        }

        // ================================================================== Сделка

        static VisualElement Deal(GameConfig config)
        {
            var root = Ui.Column();
            root.Add(Hint((En ? $"Offer a rival 1–{config.TradeMaxCards} resource cards for another resource, optionally adding influence " : $"Предложите сопернику обмен: от 1 до {config.TradeMaxCards} карт одного ресурса на карты другого, можно доплатить влиянием ") +
                          (En ? $"(up to {config.TradeMaxInfluence}). In this sandbox, the rival accepts if they receive at least as much as they give. A deal does not consume your turn." : $"(до {config.TradeMaxInfluence}). Соперник в песочнице соглашается, если получает не меньше, чем отдаёт. Сделка хода не тратит.")));
            var kinds = ResourceInfo.Building;
            var mine = new Dictionary<Resource, int> { [Resource.Asphalt] = 4, [Resource.Concrete] = 1, [Resource.Steel] = 0, [Resource.Gravel] = 3 };
            var theirs = new Dictionary<Resource, int> { [Resource.Asphalt] = 0, [Resource.Concrete] = 3, [Resource.Steel] = 2, [Resource.Gravel] = 1 };
            int myInfluence = 4;
            int give = 0, giveCount = 2, get = 2, getCount = 1, pay = 0;
            bool done = false;

            VisualElement Hand(string caption, Dictionary<Resource, int> hand, out Action refresh)
            {
                var column = Ui.Column();
                column.style.flexGrow = 1f;
                column.style.flexBasis = 0f;
                column.Add(Ui.Text(caption, 14f, Theme.TextDim, true));
                var row = Ui.Row();
                row.style.marginTop = 4f;
                var views = new List<CardView>();
                foreach (var resource in kinds)
                {
                    var card = new CardView(54f, 76f, true);
                    card.style.marginRight = 6f;
                    views.Add(card);
                    row.Add(card);
                }
                column.Add(row);
                refresh = () =>
                {
                    for (int i = 0; i < kinds.Length; i++) views[i].Set(kinds[i], hand[kinds[i]], hand[kinds[i]] == 0);
                };
                return column;
            }

            var hands = Ui.Row();
            hands.Add(Hand((En ? "Your hand" : "Ваша рука"), mine, out var refreshMine));
            hands.Add(Hand((En ? "Rival hand" : "Рука соперника"), theirs, out var refreshTheirs));
            root.Add(hands);

            var offer = Ui.Row();
            offer.style.alignItems = Align.Center;
            offer.style.flexWrap = Wrap.Wrap;
            offer.style.marginTop = 12f;
            var giveButton = Ui.Button("", () => { }, ButtonKind.Secondary, 13f);
            var getButton = Ui.Button("", () => { }, ButtonKind.Secondary, 13f);
            var payButton = Ui.Button("", () => { }, ButtonKind.Secondary, 13f);
            var propose = Ui.Button((En ? "Propose" : "Предложить"), () => { }, ButtonKind.Primary, 14f);
            var result = ResultBox(out var title, out var body);
            var walletLabel = Ui.Text("", 13f, new Color(0.75f, 0.60f, 0.98f), true);

            void Update()
            {
                giveButton.text = (En ? $"Offering: {giveCount} × {Palette.CardTitle(kinds[give])}" : $"Отдаю: {giveCount} × {Palette.CardTitle(kinds[give])}");
                getButton.text = (En ? $"Requesting: {getCount} × {Palette.CardTitle(kinds[get])}" : $"Прошу: {getCount} × {Palette.CardTitle(kinds[get])}");
                payButton.text = pay > 0 ? (En ? $"Payment: {pay} influence" : $"Доплата: {pay} вл.") : (En ? "No payment" : "Без доплаты");
                walletLabel.text = (En ? $"Your influence: {myInfluence}" : $"Ваше влияние: {myInfluence}");
                refreshMine();
                refreshTheirs();
                Ui.SetEnabled(propose, !done);
            }

            giveButton.clicked += () =>
            {
                // Клик листает «сколько», после максимума — следующий ресурс.
                giveCount++;
                if (giveCount > config.TradeMaxCards) { giveCount = 1; give = (give + 1) % kinds.Length; if (give == get) give = (give + 1) % kinds.Length; }
                Update();
            };
            getButton.clicked += () =>
            {
                getCount++;
                if (getCount > config.TradeMaxCards) { getCount = 1; get = (get + 1) % kinds.Length; if (get == give) get = (get + 1) % kinds.Length; }
                Update();
            };
            payButton.clicked += () =>
            {
                pay = (pay + 1) % (Mathf.Min(config.TradeMaxInfluence, 3) + 1);
                Update();
            };
            propose.clicked += () =>
            {
                var g = kinds[give];
                var r = kinds[get];
                if (mine[g] < giveCount) Verdict(false, (En ? $"You have only {mine[g]} × {Palette.CardTitle(g)}, so you cannot give {giveCount}." : $"У вас только {mine[g]} × {Palette.CardTitle(g)} — нельзя отдать {giveCount}."));
                else if (theirs[r] < getCount) Verdict(false, (En ? $"Your rival has only {theirs[r]} × {Palette.CardTitle(r)}." : $"У соперника только {theirs[r]} × {Palette.CardTitle(r)}."));
                else if (myInfluence < pay) Verdict(false, (En ? "Not enough influence for the payment." : "Не хватает влияния на доплату."));
                else if (giveCount + pay * 0.5f < getCount) Verdict(false, (En ? $"Rival declined: receives {giveCount} cards" : $"Соперник отказался: получает {giveCount} карт") + (pay > 0 ? (En ? $" and {pay} influence" : $" и {pay} вл.") : "") + (En ? $", but gives up {getCount}. Add cards or influence." : $", а отдаёт {getCount}. Добавьте карту или влияние."));
                else
                {
                    mine[g] -= giveCount; theirs[g] += giveCount;
                    theirs[r] -= getCount; mine[r] += getCount;
                    myInfluence -= pay;
                    done = true;
                    Verdict(true, (En ? $"Deal accepted: you gave {giveCount} × {Palette.CardTitle(g)}" : $"Сделка заключена: вы отдали {giveCount} × {Palette.CardTitle(g)}") + (pay > 0 ? (En ? $" and {pay} influence" : $" и {pay} вл.") : "") +
                                  (En ? $", received {getCount} × {Palette.CardTitle(r)}. Only one deal per turn; you may still build." : $", получили {getCount} × {Palette.CardTitle(r)}. Сделка — одна за ход, и ход ещё ваш: можно строить."));
                }
                Update();
            };

            void Verdict(bool ok, string text)
            {
                title.text = ok ? (En ? "Rival accepted" : "Соперник согласился") : (En ? "Deal failed" : "Сделка не состоялась");
                title.style.color = ok ? GameColors.Success : GameColors.Danger;
                result.style.borderLeftColor = ok ? GameColors.Success : GameColors.Danger;
                body.text = text;
            }

            foreach (var button in new[] { giveButton, getButton, payButton })
            {
                button.style.marginRight = 8f;
                button.style.marginBottom = 6f;
                offer.Add(button);
            }
            propose.style.marginBottom = 6f;
            offer.Add(propose);
            root.Add(offer);
            var bottom = Ui.Row();
            bottom.style.alignItems = Align.Center;
            bottom.Add(walletLabel);
            var space = Ui.Box();
            space.style.flexGrow = 1f;
            bottom.Add(space);
            bottom.Add(Ui.Button((En ? "New turn" : "Новый ход"), () =>
            {
                done = false;
                title.text = "";
                body.text = (En ? "New turn: you may propose another deal." : "Новый ход — можно снова предложить одну сделку.");
                result.style.borderLeftColor = GameColors.Button;
                Update();
            }, ButtonKind.Ghost, 13f));
            root.Add(bottom);
            title.text = "";
            body.text = (En ? "Click 'Offering' and 'Requesting' to choose card counts and resource types." : "Кликайте по кнопкам «Отдаю» и «Прошу», чтобы выбрать количество и ресурс.");
            result.style.borderLeftColor = GameColors.Button;
            root.Add(result);
            Update();
            return root;
        }
    }
}
