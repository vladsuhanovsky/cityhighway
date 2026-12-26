using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Нижняя панель магната и всплывающие окна. Карта занимает весь экран между верхней строкой и панелью.
    /// В панели четыре раздела:
    /// - контекстный — меняется по ходу: «Стройка» (очки, «Дальше»), «Маршруты» (фуры и «Готово»), ход бота,
    ///   фуры в пути, итог;
    /// - «Грузы [N]» — сколько грузов ждёт на хабах, срочные, по видам;
    /// - «Заказы [N]» — действующие заказы мэрии и ваш прогресс.
    /// Справа в верхней строке — «Журнал», «Меню» (обучение, правила, выход) и «Настройки» (MagnateView.Menu.cs);
    /// окна журнала и меню открываются под ней.
    /// Клик по разделу открывает окно над панелью (одно за раз): список грузов с кнопкой «Выбрать», карточку
    /// груза (правило, маршрут, время, плата, сколько очков принесёт, путь подсвечен на карте), заказы с
    /// прогрессом компаний, правила, журнал, карточку выбранной фуры.
    /// </summary>
    public sealed partial class MagnateView
    {
        const float BottomHeight = 132f, PopupWidth = 460f;
        /// <summary>Иконки грузов: на нижней панели и в панелях «Грузы» и «Заказы мэрии» (там — одного размера).</summary>
        const float CargoIconBottom = 32f, CargoIconPanel = 28f;
        /// <summary>«Раздел» окон правил и журнала: они открываются под верхней строкой, у её кнопок.</summary>
        const int TopSection = 9;
        /// <summary>Разделы нижней панели слева направо.</summary>
        const int PlayersSection = 0, ContextSection = 1, CargoSection = 2, OrdersSection = 3, LastSection = OrdersSection;

        VisualElement _bottom, _popup, _popupHead, _popupBody;
        Label _popupTitle;
        ScrollView _popupScroll;
        string _displayedPopup;
        MenuSearchBar _search;
        Action<string> _applySearch;
        string _cargoQuery = "", _journalQuery = "";
        int _filterPlayer = -1;
        bool _returnToCargoRow;
        Vector2 _cargoListOffset;
        readonly List<VisualElement> _sections = new List<VisualElement>();
        /// <summary>Открытое окно: cargo, cargoDetail, contracts, rules, log, truck; null — закрыто.</summary>
        string _popupKind;
        string _popupCargo;
        int _popupSection;
        /// <summary>Путь груза из открытой карточки груза — подсвечен на карте золотом.</summary>
        List<string> _popupPreview;
        /// <summary>Путь груза, который сейчас не проехать (красным): дороги, которые мешают, — ярче.</summary>
        List<string> _popupBlocked;
        string _inspectedLink, _planCargo;
        CargoKind? _popupBlockedKind;

        // ================================================================== Каркас

        void BuildBottomBar()
        {
            _bottom = Ui.Row();
            _bottom.style.position = Position.Absolute;
            _bottom.style.left = 0f;
            _bottom.style.right = 0f;
            _bottom.style.bottom = 0f;
            _bottom.style.height = BottomHeight;
            // Все разделы одной высоты — по высоте панели, а не по содержимому.
            _bottom.style.alignItems = Align.Stretch;
            _bottom.name = "magnate-turn-bar";
            _bottom.style.backgroundColor = MenuSkin.Inset;
            Ui.Padding(_bottom, 6, 10);
            Root.Add(_bottom);

            _popup = new VisualElement();
            _popup.style.position = Position.Absolute;
            _popup.style.bottom = BottomHeight + 8f;
            _popup.style.width = PopupWidth;
            _popup.style.maxHeight = 560f;
            MenuSkin.Panel(_popup);
            _popup.style.borderTopColor = Theme.Gold;
            _popup.style.borderTopWidth = 3;
            Ui.Shadow(_popup, 14f);
            _popupHead = Ui.Row();
            _popupHead.style.alignItems = Align.Center;
            _popupHead.style.flexShrink = 0f;
            _popupHead.style.justifyContent = Justify.SpaceBetween;
            Ui.Padding(_popupHead, 10f, 14f);
            _popupHead.style.borderBottomWidth = 1f;
            _popupHead.style.borderBottomColor = Theme.Line;
            _popupTitle = Ui.Text("", 15f, Theme.Text, true);
            _popupTitle.style.flexShrink = 1f;
            _popupTitle.style.whiteSpace = WhiteSpace.Normal;
            _popupHead.Add(_popupTitle);
            var close = Ui.Button(LocalizationService.Get("magnate.panel.001"), ClosePopup, ButtonKind.Ghost, 12f);
            close.style.flexShrink = 0f;
            Ui.MarkBack(close, ClosePopup);
            _popupHead.Add(close);
            _popup.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape || _modal != null || _awaitingHandoff ||
                    _resultsShown || _map.IsGamepadTargeting || _map.GamepadExitedTargetingThisFrame) return;
                if (GamepadTextEntry.TryExit(_popup) || Ui.GoBack(_popup))
                    evt.StopPropagation();
            });
            _popup.Add(_popupHead);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            _popupScroll = scroll;
            scroll.style.minHeight = 0f;
            scroll.style.flexShrink = 1f;
            Ui.StyleScroller(scroll);
            _popupBody = scroll.contentContainer;
            _popupBody.style.paddingTop = 8f;
            _popupBody.style.paddingBottom = 12f;
            _popup.Add(scroll);
            Ui.Show(_popup, false);
            Root.Add(_popup);
            Root.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (_popupKind != null) Root.schedule.Execute(PositionOpenPopup);
            });
        }

        VisualElement Section(int index, float grow, Action onClick)
        {
            var card = new VisualElement();
            card.style.flexGrow = grow;
            card.style.flexBasis = 0f;
            card.style.minWidth = 0;
            card.style.marginRight = index < LastSection ? 7 : 0;
            card.style.backgroundColor = MenuSkin.Surface;
            card.style.justifyContent = Justify.SpaceBetween;
            Ui.Padding(card, 4, 10);
            Ui.Radius(card, 3);
            bool open = _popupKind != null && _popupSection == index;
            Ui.Border(card, 1, open ? Theme.Gold : MenuSkin.Edge);
            card.style.borderTopWidth = 3;
            card.style.borderTopColor = open ? Theme.Gold : index == ContextSection ? Theme.Accent : MenuSkin.Blue;
            if (onClick != null)
            {
                card.pickingMode = PickingMode.Position;
                card.name = "gamepad-magnate-section-" + index;
                card.RegisterCallback<ClickEvent>(_ => onClick());
                Ui.PixelEdges(card);
                GamepadSelectable.Attach(card, onClick);
                card.RegisterCallback<PointerEnterEvent>(_ => card.style.backgroundColor = MenuSkin.Blue);
                card.RegisterCallback<PointerLeaveEvent>(_ => card.style.backgroundColor = MenuSkin.Surface);
            }
            return card;
        }

        static VisualElement Header(string title, Color color, string counter = null)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            var label = Ui.Text(title, 15, color, true);
            label.enableRichText = false;
            label.style.flexShrink = 1f;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.overflow = Overflow.Hidden;
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.tooltip = title;
            row.Add(label);
            if (counter != null)
            {
                var badge = Ui.Text(counter, 12f, new Color(0.08f, 0.08f, 0.1f), true);
                badge.style.backgroundColor = Theme.Gold;
                Ui.Padding(badge, 1f, 7f);
                Ui.Radius(badge, 8f);
                badge.style.marginLeft = 8f;
                row.Add(badge);
            }
            return row;
        }

        // ================================================================== Обновление

        void Refresh()
        {
            _roundLabel.text = En ? $"{Place(_game.Map.Name)} · round {_game.Round}/{_game.TotalRounds}{(_game.IsOpeningRound ? " · construction" : "")} · {DifficultyName(_game.Config.Difficulty)}" : $"{_game.Map.Name} · раунд {_game.Round}/{_game.TotalRounds}{(_game.IsOpeningRound ? " · стройка" : "")} · {MagnateConfig.Title(_game.Config.Difficulty)}";
            // Deck may ellipsize the long city/round/difficulty string.
            _roundLabel.tooltip = _roundLabel.text;
            RefreshEventChip();
            RefreshPlayers();
            if (_popupKind == "forecast" && (!HumanTurn || _game.Phase != MagnatePhase.Plan)) ClosePopup(false);
            if (_popupKind == "truck" && (!HumanTurn || _game.Phase != MagnatePhase.Plan || _selectedTruck < 0)) ClosePopup(false);
            RefreshPopup();
            RefreshHighlights();
            SyncHubs();
            SyncDistrictGrowth();
            RefreshBottom();
        }

        void RefreshEventChip()
        {
            var events = _game.Events;
            Ui.Show(_eventChip, events.Count > 0);
            _eventIcon.Clear();
            if (events.Count == 0) return;
            var icon = HubEventIcons.Event(events[0].Kind, 26f);
            if (icon != null) _eventIcon.Add(icon);
            _eventChip.text = events.Count == 1 ? (En ? $"Event: {EventTitle(events[0])}" : $"Событие: {events[0].Title}") : (En ? $"Events: {events.Count}" : $"События: {events.Count}");
            _eventChip.tooltip = string.Join("\n", events.Select(e => En ? $"{EventTitle(e)}: {EventDescription(e)}" + (e.EndRound > _game.Round ? $" (until round {e.EndRound})" : "") : $"{e.Title}: {e.Description}" + (e.EndRound > _game.Round ? $" (до раунда {e.EndRound})" : "")));
        }

        readonly Dictionary<int, PixelCitizen> _companyFaces = new Dictionary<int, PixelCitizen>();

        CitizenPortrait CompanyPortrait(MagnatePlayer player, float size)
        {
            if (!_companyFaces.TryGetValue(player.Index, out var citizen))
            {
                if (player.IsBot) citizen = PixelCitizen.BotPortrait(player.Index);
                else if (_setup.TrainingMode.HasValue || (_recordResults && !_setup.practice))
                    citizen = ConstructionFleetPolicy.ResolveWalker(Profiles.Book, _setup, player.Index,
                        player.Name, false, false)?.Citizen;
                if (citizen == null && _setup.TrainingMode.HasValue) citizen = PixelCitizen.All[0];
                _companyFaces[player.Index] = citizen;
            }
            if (citizen == null) return null;
            var portrait = new CitizenPortrait(size, true) { name = "magnate-portrait-" + player.Index };
            portrait.Set(citizen);
            portrait.style.marginRight = 5;
            portrait.style.backgroundColor = MenuSkin.Inset;
            Ui.Border(portrait, 2, Palette.PlayerColor(player.Index));
            Ui.Radius(portrait, 3);
            return portrait;
        }

        void RefreshBottom()
        {
            _bottom.Clear();
            _sections.Clear();
            var player = _game.CurrentPlayer;

            // 0. Игроки: все компании — цвет, имя и очки; клик — панель «Игроки» справа на поле.
            var players = Section(PlayersSection, 1f, () => TogglePopup("players", PlayersSection));
            players.Add(Header(LocalizationService.Get("magnate.panel.002"), Theme.Text, _game.Players.Count.ToString()));
            bool showNames = _game.Players.Count <= 2;
            var list = showNames ? Ui.Column() : Ui.Row();
            list.style.flexWrap = Wrap.Wrap;
            // В порядке хода раунда: первыми ходят отстающие — номер перед именем.
            int position = 0;
            foreach (var p in _game.TurnOrder.Select(i => _game.Players[i]))
            {
                position++;
                bool current = p.Index == _game.CurrentPlayerIndex && _game.Phase != MagnatePhase.GameOver;
                var chip = Ui.Row();
                chip.style.alignItems = Align.Center;
                chip.style.marginRight = 5;
                chip.style.marginBottom = 2;
                chip.style.minWidth = 0;
                chip.tooltip = $"{position}. {p.Name} · {p.Score}";
                var face = CompanyPortrait(p, showNames ? 30 : 24);
                if (face != null) chip.Add(face);
                else
                {
                    var dot = Ui.Box();
                    dot.style.width = dot.style.height = 10;
                    dot.style.backgroundColor = Palette.PlayerColor(p.Index);
                    dot.style.marginRight = 4;
                    chip.Add(dot);
                }
                if (showNames)
                {
                    var label = Ui.Text($"{position}. {PlayerIdentity.Label(p.Index, p.Name)}", 14,
                        current ? Theme.Text : MenuSkin.Muted, current);
                    label.enableRichText = false;
                    label.style.flexGrow = label.style.flexShrink = 1;
                    label.style.minWidth = 0;
                    label.style.whiteSpace = WhiteSpace.NoWrap;
                    label.style.overflow = Overflow.Hidden;
                    label.style.textOverflow = TextOverflow.Ellipsis;
                    chip.Add(label);
                }
                chip.Add(Ui.Number(p.Score.ToString(), 15, current ? Theme.Gold : Theme.Text, true));
                list.Add(chip);
            }
            players.Add(list);
            players.Add(Ui.Text(LocalizationService.Get("magnate.panel.003"), 12f, Theme.TextDim));
            _sections.Add(players);
            _bottom.Add(players);

            // 1. Контекстный раздел.
            var context = Section(ContextSection, 2.3f, null);
            context.name = "magnate-turn-context";
            BuildContext(context, player);
            _sections.Add(context);
            _bottom.Add(context);

            // 2. Грузы.
            var waiting = _game.AllCargo.Where(c => c.Truck < 0 && !_hiddenKinds.Contains(c.Kind) && _game.HubAt(c.From) != null).ToList();
            var cargo = Section(CargoSection, 1f, () => TogglePopup("cargo", CargoSection));
            cargo.Add(Header(LocalizationService.Get("magnate.panel.004"), Theme.Text, waiting.Count.ToString()));
            var kinds = Ui.Row();
            kinds.style.flexWrap = UnityEngine.UIElements.Wrap.Wrap;
            kinds.style.marginTop = 4f;
            var groups = waiting.GroupBy(c => c.Kind).OrderBy(g => g.Key).ToList();
            foreach (var group in groups)
            {
                int count = group.Count();
                var chip = Chip(group.Key, groups.Count > 4 ? 25 : CargoIconBottom);
                chip.tooltip = $"{QuickCargoTitle(group.Key)} × {count}";
                chip.style.marginRight = 5;
                chip.style.marginBottom = 2;
                if (count > 1)
                {
                    var badge = Ui.Number(count.ToString(), 12, Color.white, true);
                    badge.style.position = Position.Absolute;
                    badge.style.right = badge.style.bottom = -2;
                    badge.style.backgroundColor = MenuSkin.Inset;
                    Ui.Padding(badge, 0, 2);
                    chip.Add(badge);
                }
                kinds.Add(chip);
            }
            cargo.Add(kinds);
            int urgent = waiting.Count(Urgent);
            cargo.Add(Ui.Text(urgent > 0 ? (En ? $"urgent: {urgent}" : $"срочных: {urgent}") : waiting.Count == 0 ? LocalizationService.Get("magnate.panel.005") : LocalizationService.Get("magnate.panel.006"),
                12f, urgent > 0 ? new Color(1f, 0.45f, 0.4f) : Theme.TextDim, urgent > 0));
            _sections.Add(cargo);
            _bottom.Add(cargo);

            // 3. Заказы мэрии.
            var active = RankedOrders(_game.Contracts, player.Index, _game.Round, OrderScope.Available);
            var orders = Section(OrdersSection, 1f, () => TogglePopup("contracts", OrdersSection));
            orders.Add(Header(LocalizationService.Get("magnate.panel.007"), Theme.Text, active.Count.ToString()));
            if (active.Count > 0)
            {
                var first = active[0];
                var summary = Ui.Row();
                if (first.Kind.HasValue) summary.Add(Chip(first.Kind.Value, 30));
                var line = Ui.Text(ContractName(first.Title), 14f, Theme.Text, true);
                line.enableRichText = false;
                line.style.flexShrink = 1;
                line.style.minWidth = 0;
                line.style.whiteSpace = WhiteSpace.Normal;
                summary.Add(line);
                orders.Add(summary);
                orders.Add(ProgressBar(first.Progress[player.Index], first.Needed, Palette.PlayerColor(player.Index)));
                bool urgentOrder = ShowOrder(first, player.Index, _game.Round, OrderScope.Urgent);
                string deadline = En ? $"Due round {first.EndRound}" : $"До конца раунда {first.EndRound}";
                orders.Add(Ui.Text($"{first.Progress[player.Index]}/{first.Needed} · {deadline} →", 12,
                    urgentOrder ? Theme.Gold : Theme.TextDim, urgentOrder));
            }
            else orders.Add(Ui.Text(LocalizationService.Get("magnate.panel.008"), 12f, Theme.TextDim));
            _sections.Add(orders);
            _bottom.Add(orders);
        }

        /// <summary>Контекстный раздел: что делать прямо сейчас.</summary>
        void BuildContext(VisualElement card, MagnatePlayer player)
        {
            var color = Theme.Gold;
            if (_game.Phase == MagnatePhase.GameOver)
            {
                card.Add(Header(LocalizationService.Get("magnate.panel.009"), Theme.Text));
                return;
            }
            if (_animating != null)
            {
                card.Add(Header(En ? $"Round {_animating.Round}: trucks en route…" : $"Раунд {_animating.Round}: фуры в пути…", Theme.Text));
                card.Add(Hint(LocalizationService.Get("magnate.panel.010")));
                return;
            }
            if (player.IsBot)
            {
                card.Add(Header(PlayerIdentity.Label(player.Index, player.Name), color));
                card.Add(Hint(_game.IsOpeningRound ? LocalizationService.Get("magnate.panel.011")
                    : _game.Phase == MagnatePhase.Build ? LocalizationService.Get("magnate.panel.012") : LocalizationService.Get("magnate.panel.013")));
                return;
            }
            if (_awaitingHandoff)
            {
                card.Add(Header(En ? $"Turn: {player.Name}" : $"Ход: {player.Name}", color));
                card.Add(Hint(LocalizationService.Get("magnate.panel.014")));
                return;
            }

            if (_popupKind == "report")
            {
                card.Add(Header(En ? "Viewing a past round" : "Просмотр завершённого раунда", Theme.Gold));
                card.Add(Hint(En ? "Select a trip or road in the report to highlight it. Map actions are paused."
                    : "Выберите рейс или дорогу в отчёте для подсветки. Действия на карте отключены."));
                var resume = MenuSkin.Button(En ? "Resume turn" : "Вернуться к ходу", ClosePopup, ButtonKind.Primary, 14);
                resume.name = "gamepad-report-resume";
                resume.style.alignSelf = Align.FlexStart;
                card.Add(resume);
                return;
            }
            if (_game.IsOpeningRound)
            {
                // Раунд стройки: по одной дороге на компанию, фуры стоят; маршруты — со второго раунда.
                bool built = _game.OpeningRoadsLeft <= 0;
                card.Add(Header(En ? $"{player.Name} · Opening construction · {player.BuildPoints} build points" : $"{player.Name} · Раунд стройки · {player.BuildPoints} очков стройки", color));
                card.Add(Hint(built
                    ? LocalizationService.Get("magnate.panel.015")
                    : En ? $"Opening round: each company builds {(_game.Config.OpeningRoads == 1 ? "one road" : _game.Config.OpeningRoads + " roads")} (no highways or hubs). " + LocalizationService.Get("magnate.panel.016")
                    : $"Первый раунд — только стройка: каждая компания строит {(_game.Config.OpeningRoads == 1 ? "одну дорогу" : _game.Config.OpeningRoads + " дороги")} (без магистралей и хабов). " + LocalizationService.Get("magnate.panel.016")));
                var pass = MenuSkin.Button(_game.IsLastTurnInRound ? LocalizationService.Get("magnate.panel.017") : LocalizationService.Get("magnate.panel.018"), () =>
                {
                    _game.FinishBuild();
                    _app.Sound.Play(Sfx.Ticket, 0.6f);
                    AfterTurn();
                }, built ? ButtonKind.Primary : ButtonKind.Secondary, 14f);
                pass.name = "gamepad-magnate-opening-finish";
                pass.style.alignSelf = Align.FlexStart;
                pass.style.marginTop = 4f;
                if (_setup.IsMagnateEconomyPreview && _coachTarget == "next") Highlight(pass);
                card.Add(pass);
                return;
            }
            if (_game.Phase == MagnatePhase.Build)
            {
                card.Add(Header(En ? $"Construction · {player.BuildPoints} build points · {player.Name}"
                    : $"Стройка · {player.BuildPoints} очков стройки · {player.Name}", color));
                var guide = Hint(En
                    ? $"Select a dashed road to build, a road to upgrade or a hub to develop. Bridges cost +{_game.Config.BridgeExtraCost}."
                    : $"Пунктир — построить дорогу. Нажмите на дорогу или хаб для улучшения. Мост стоит на {_game.Config.BridgeExtraCost} дороже.");
                guide.style.fontSize = 14;
                card.Add(guide);
                var next = MenuSkin.Button(En ? "Plan truck routes →" : "К маршрутам фур →",
                    () => { _game.FinishBuild(); _app.Sound.Play(Sfx.Click, 0.6f); }, ButtonKind.Primary, 15);
                next.name = "gamepad-magnate-routes";
                next.tooltip = En ? $"Gain {_game.Config.BuildPointsPerRound} build points each round."
                    : $"Каждый раунд вы получаете {_game.Config.BuildPointsPerRound} очков стройки.";
                next.style.alignSelf = Align.FlexStart;
                next.style.marginTop = 4f;
                if (_coachTarget == "next") Highlight(next);
                card.Add(next);
                return;
            }

            // Маршруты: фуры кнопками, клик — выбрать (откроется карточка фуры), «Готово».
            card.Add(Header(En ? $"Choose a truck to plan its route · {player.Name}" :
                $"Выберите фуру для маршрута · {player.Name}", color));
            var trucks = Ui.Row();
            trucks.style.marginTop = 2;
            int number = 0;
            foreach (var truck in _game.Trucks.Where(t => t.Owner == player.Index))
            {
                number++;
                var chip = TruckChip(truck, number);
                trucks.Add(chip);
            }
            card.Add(trucks);
            var bottom = Ui.Row();
            bottom.style.alignItems = Align.Center;
            bottom.style.marginTop = 4f;
            var done = MenuSkin.Button(_game.IsLastTurnInRound ? (En ? "Dispatch trucks" : "Отправить фуры")
                : (En ? "End turn" : "Передать ход"), () =>
            {
                ClosePopup(false);
                _game.FinishPlanning();
                _app.Sound.Play(Sfx.Ticket, 0.6f);
                AfterTurn();
            }, ButtonKind.Primary, 14f);
            done.name = "gamepad-magnate-plan-finish";
            done.style.flexGrow = 1;
            if (_coachTarget == "done") Highlight(done);
            bottom.Add(done);
            var reviews = FleetReview(player.Index);
            int risks = reviews.Count(t => t.Attention);
            int idle = reviews.Count(t => t.Free);
            var forecast = MenuSkin.Button(string.Format(LocalizationService.Get("magnate.forecast.short"), risks, idle),
                () =>
                {
                    if (!HumanTurn || _game.Phase != MagnatePhase.Plan || player.Index != _game.CurrentPlayerIndex) return;
                    _selectedTruck = -1;
                    _preview = null;
                    ClosePopup(false);
                    OpenPopup("forecast", ContextSection);
                }, ButtonKind.Secondary, 13);
            forecast.name = "gamepad-fleet-forecast";
            forecast.style.marginLeft = 6;
            if (risks > 0) forecast.style.color = Theme.Gold;
            forecast.tooltip = En ? "Review trucks, route conflicts and deadlines" : "Проверить фуры, перегрузку дорог и сроки доставки";
            bottom.Add(forecast);
            forecast.style.flexGrow = 1;
            trucks.tooltip = LocalizationService.Get("magnate.panel.021");
            card.Add(bottom);
        }

        VisualElement TruckChip(Truck truck, int number)
        {
            bool selected = truck.Id == _selectedTruck;
            var chip = new VisualElement();
            chip.style.flexGrow = 1f;
            chip.style.flexBasis = 0f;
            chip.style.marginRight = 6f;
            chip.style.minWidth = 0;
            Ui.Padding(chip, 2, 8);
            Ui.Radius(chip, 3);
            chip.style.backgroundColor = selected ? MenuSkin.Blue : MenuSkin.Inset;
            Ui.Border(chip, selected ? 2f : 1f, selected ? GameColors.Accent : Theme.Line);
            if (!selected && _coachTarget == "truck") Highlight(chip);
            chip.pickingMode = PickingMode.Position;
            var cargo = _game.GetCargo(truck.Cargo) ?? _game.GetCargo(truck.PlannedCargo);
            var title = Ui.Row();
            title.style.alignItems = Align.Center;
            if (cargo != null)
            {
                var kind = Chip(cargo.Kind, 18f);
                kind.style.marginRight = 5f;
                title.Add(kind);
            }
            title.Add(Ui.Text(En ? $"Truck {number}" : $"Фура {number}", 12f, Theme.Text, true));
            chip.Add(title);
            string status = truck.Cargo != null ? $"→ {Place(_game.Map.LocationName(cargo?.To))}"
                 : truck.PlannedCargo != null ? (En ? $"picking up → {Place(_game.Map.LocationName(cargo?.To))}" : $"берёт → {_game.Map.LocationName(cargo?.To)}")
                 : truck.Target != null ? (En ? $"empty → {Place(_game.Map.LocationName(truck.Target))}" : $"пустая → {_game.Map.LocationName(truck.Target)}")
                 : (En ? $"waiting · {Place(_game.Map.LocationName(truck.Location))}" : $"ждёт · {_game.Map.LocationName(truck.Location)}");
            var line = Ui.Text(status, 13f, truck.Route.Count > 0 || truck.Cargo != null ? Theme.TextDim : new Color(1f, 0.8f, 0.4f));
            line.style.overflow = Overflow.Hidden;
            line.style.textOverflow = TextOverflow.Ellipsis;
            line.style.whiteSpace = WhiteSpace.NoWrap;
            chip.tooltip = status;
            chip.Add(line);
            chip.name = "gamepad-magnate-truck-" + truck.Id;
            void ActivateTruck()
            {
                if (selected)
                {
                    _selectedTruck = -1;
                    ClosePopup(false);
                }
                else
                {
                    _truckParent = null;
                    _truckOffset = Vector2.zero;
                    _selectedTruck = truck.Id;
                    OpenPopup("truck", ContextSection);
                }
                _preview = null;
                _app.Sound.Play(Sfx.Click, 0.4f);
                _dirty = true;
            }
            chip.RegisterCallback<ClickEvent>(e =>
            {
                e.StopPropagation();
                ActivateTruck();
            });
            Ui.PixelEdges(chip);
            GamepadSelectable.Attach(chip, ActivateTruck);
            return chip;
        }

        static Label Hint(string text)
        {
            var label = Ui.Text(text, 12f, Theme.TextDim);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 2f;
            return label;
        }

        static VisualElement ProgressBar(int value, int needed, Color color)
        {
            var track = new VisualElement();
            track.style.height = 6f;
            track.style.marginTop = 4f;
            track.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f);
            Ui.Radius(track, 3f);
            var fill = new VisualElement();
            fill.style.height = Length.Percent(100f);
            fill.style.width = Length.Percent(100f * Mathf.Clamp01(value / (float)Math.Max(1, needed)));
            fill.style.backgroundColor = color;
            Ui.Radius(fill, 3f);
            track.Add(fill);
            return track;
        }

        // ================================================================== Всплывающие окна

        string _expandedOrder;
        Vector2 _orderOffset;
        string DetailParent => _popupSection == OrdersSection ? "contracts" :
            _popupSection == ContextSection && _selectedTruck >= 0 ? "truck" : "cargo";
        string _truckParent;
        Vector2 _fleetOffset, _truckOffset;
        string _fleetFocus;

        void TogglePopup(string kind, int section)
        {
            if (_popupKind == kind || (_popupKind == "cargoDetail" && kind == DetailParent)) ClosePopup();
            else OpenPopup(kind, section);
        }

        void OpenPopup(string kind, int section)
        {
            _popupKind = kind;
            _popupSection = section;
            _app.Sound.Play(Sfx.Open, 0.35f);
            _dirty = true;
        }

        void ClosePopup() => ClosePopup(true);

        void ClosePopup(bool sound)
        {
            if (_popupKind == null) return;
            if (_popupKind == "truck" || (_popupKind == "cargoDetail" && DetailParent == "truck")) _selectedTruck = -1;
            _truckParent = _fleetFocus = null;
            _fleetOffset = _truckOffset = Vector2.zero;
            _fleetScope = FleetScope.All;
            _popupKind = null;
            _displayedPopup = null;
            ClearSearch();
            _cargoQuery = _journalQuery = "";
            _orderScope = OrderScope.All;
            _returnToCargoRow = false;
            _cargoListOffset = Vector2.zero;
            _orderOffset = Vector2.zero;
            _expandedOrder = null;
            _confirmPreviewExit = false;
            _popupCargo = null;
            _popupPreview = null;
            _popupBlocked = null;
            _inspectedLink = _planCargo = null;
            Ui.Show(_popup, false);
            RefreshHighlights();
            _map.Repaint();
            PlaceCoach(false);
            if (sound) _app.Sound.Play(Sfx.Close, 0.35f);
            _dirty = true;
        }

        /// <summary>Окна, которые открываются панелью справа на игровом поле, а не над своим разделом.</summary>
        static bool RightPanel(string kind) => kind == "cargo" || kind == "cargoDetail" ||
            kind == "contracts" || kind == "players" || kind == "menu" || kind == "log" || kind == "report";

        /// <summary>Подсказка обучения в правом нижнем углу поля; открыта панель справа — подсказка левее неё.</summary>
        void PlaceCoach(bool besidePanel)
        {
            if (_coach == null) return;
            float offset = besidePanel ? PopupWidth + 28f : 14f;
            _coach.style.right = offset;
            if (besidePanel && Root.layout.width > 0)
                _coach.style.maxWidth = Mathf.Max(0, Root.layout.width - offset - 14);
            else
                _coach.style.maxWidth = Length.Percent(85);
            if (_coachStep >= 0) UpdateCoachVisibility();
        }

        void ClearSearch()
        {
            _applySearch = null;
            _search?.RemoveFromHierarchy();
            _search = null;
        }

        // Keep the text field (including caret and gamepad focus) outside refreshed rows.
        MenuSearchBar PopupSearch(string id, string hint, string initial, Action<string> apply)
        {
            _applySearch = apply;
            if (_search != null) return _search;
            MenuSearchBar field = null;
            field = new MenuSearchBar(id, hint, initial, query =>
            {
                if (field != _search || _popupKind != _displayedPopup || _awaitingHandoff || _resultsShown) return;
                _applySearch?.Invoke(query);
                _popupScroll.scrollOffset = Vector2.zero;
            });
            field.style.marginTop = 6;
            field.style.marginBottom = 0;
            _popup.Insert(_popup.IndexOf(_popupScroll), Pad(field));
            return _search = field;
        }

        void RefreshPopup()
        {
            _popupPreview = null;
            _popupBlocked = null;
            if (_popupKind != "cargoDetail" || _planCargo != _popupCargo)
                _inspectedLink = _planCargo = null;
            RefreshJournalButton();
            if (_popupKind == null) { Ui.Show(_popup, false); PlaceCoach(false); return; }
            if (_popupKind == "cargoDetail")
            {
                var shown = _game.GetCargo(_popupCargo);
                if (shown == null || shown.Truck >= 0) _popupKind = DetailParent;   // груз забрали или он истёк
            }
            string returningCargo = _displayedPopup == "cargoDetail" && _popupKind == DetailParent
                ? _popupCargo : null;
            bool restoreRow = _returnToCargoRow || _gamepadFocusActive;
            _returnToCargoRow = false;
            bool changed = _displayedPopup != _popupKind;
            if (changed && _displayedPopup == "truck" && _popupKind == "cargoDetail")
                _truckOffset = _popupScroll.scrollOffset;
            if (changed && _displayedPopup == "cargo")
                _cargoListOffset = _popupScroll.scrollOffset;
            if (changed && _displayedPopup == "contracts")
                _orderOffset = _popupScroll.scrollOffset;
            if (_filterPlayer != _game.CurrentPlayerIndex)
            {
                _filterPlayer = _game.CurrentPlayerIndex;
                _fleetScope = FleetScope.All;
                _truckParent = _fleetFocus = null;
                _fleetOffset = _truckOffset = Vector2.zero;
                _cargoQuery = _journalQuery = "";
                _orderScope = OrderScope.All;
                _expandedOrder = null;
                _orderOffset = _cargoListOffset = Vector2.zero;
                _journalPage = _journalRound = 0;
                ClearSearch();
            }
            if (changed) ClearSearch();
            _applySearch = null;
            _displayedPopup = _popupKind;
            _popupBody.Clear();
            switch (_popupKind)
            {
                case "cargo": FillCargoList(); break;
                case "cargoDetail": FillCargoDetail(_game.GetCargo(_popupCargo)); break;
                case "contracts": FillContracts(); break;
                case "players": FillPlayers(); break;
                case "rules": FillRules(); break;
                case "menu": FillMenu(); break;
                case "log": FillLog(); break;
                case "report": FillRoundReport(); break;
                case "forecast": FillForecast(); break;
                case "truck": FillTruck(_game.GetTruck(_selectedTruck)); break;
            }
            if (_cargoFilterFocus != null)
            {
                string focusName = _cargoFilterFocus;
                _cargoFilterFocus = null;
                _popupScroll.schedule.Execute(() =>
                {
                    if (_popupKind == "cargo" && _modal == null && !_awaitingHandoff && !_resultsShown &&
                        _gamepadFocusActive && !_map.IsGamepadTargeting)
                        UiGamepadFocus.RestoreNamedFocus(_popup, focusName);
                });
            }
            if (changed && _popupKind != null)
            {
                string opened = _popupKind;
                Vector2 offset = opened == "cargo" ? _cargoListOffset :
                    opened == "contracts" ? _orderOffset :
                    opened == "truck" ? _truckOffset : _fleetFocus != null ? _fleetOffset : Vector2.zero;
                string fleetFocus = _fleetFocus;
                _fleetFocus = null;
                _popupScroll.schedule.Execute(() =>
                {
                    if (_popupKind != opened) return;
                    _popupScroll.scrollOffset = offset;
                    if (fleetFocus != null && _gamepadFocusActive && _modal == null &&
                        !_awaitingHandoff && !_resultsShown && !_map.IsGamepadTargeting)
                        UiGamepadFocus.RestoreNamedFocus(_popup, fleetFocus);
                    if (returningCargo != null && restoreRow && _modal == null &&
                        !_awaitingHandoff && !_resultsShown && !_map.IsGamepadTargeting)
                        UiGamepadFocus.RestoreNamedFocus(_popup, "gamepad-magnate-cargo-" + returningCargo);
                });
            }
            PositionOpenPopup();
        }

        public static float PopupHeightLimit(float height, float clearance, float cap)
        {
            if (float.IsNaN(height) || float.IsInfinity(height) || height <= 0f) height = 800f;
            return Mathf.Clamp(height - TopBarHeight - BottomHeight - clearance, 0f, cap);
        }

        void PositionOpenPopup()
        {
            if (_popupKind == null) return;
            float width = Root.layout.width;
            float height = Root.layout.height;
            if (float.IsNaN(width) || width <= 0f) width = PopupWidth + 28f;
            float popupWidth = Mathf.Clamp(width - 28f, 0f, PopupWidth);
            _popup.style.width = popupWidth;
            if (RightPanel(_popupKind))
            {
                // Панели справа открываются под кнопкой «Слои карты»
                // (её список прячем, чтобы не наслаивался).
                Ui.Show(_layersList, false);
                PlaceCoach(true);
                const float underLayers = 54f;
                _popup.style.top = TopBarHeight + underLayers;
                _popup.style.bottom = StyleKeyword.Auto;
                _popup.style.maxHeight = PopupHeightLimit(height, underLayers + 14f, float.MaxValue);
                _popup.style.left = Mathf.Max(12f, width - popupWidth - 14f);
                Ui.Show(_popup, true);
                return;
            }
            PlaceCoach(false);
            // Окно — над своим разделом, не вылезая за край экрана.
            _popup.style.top = StyleKeyword.Auto;
            _popup.style.bottom = BottomHeight + 8f;
            _popup.style.maxHeight = PopupHeightLimit(height, 16f, 560f);
            float x = 12f;
            if (_popupSection < _sections.Count && !float.IsNaN(_sections[_popupSection].layout.x))
                x = _sections[_popupSection].layout.x + 12f;
            x = Mathf.Clamp(x, 12f, Mathf.Max(12f, width - popupWidth - 12f));
            _popup.style.left = x;
            Ui.Show(_popup, true);
        }

        VisualElement Pad(VisualElement e)
        {
            e.style.marginLeft = 14f;
            e.style.marginRight = 14f;
            return e;
        }

        // ---------------------------------------------------------------- Грузы

        internal enum RouteFilter { All, Open, Blocked, Buildable, OnTime, Now, Fleet }
        string _cargoFilterFocus;
        RouteFilter _routeFilter;
        bool _urgentFirst;

        internal static bool MatchesRoute(RouteFilter filter, bool open, bool buildable = false, bool onTime = false, int? slack = null) =>
            (filter == RouteFilter.Now && open && onTime && slack == 0) ||
            (filter == RouteFilter.OnTime && open && onTime) ||
            filter == RouteFilter.All || (filter == RouteFilter.Open && open) ||
            (filter == RouteFilter.Blocked && !open) || (filter == RouteFilter.Buildable && !open && buildable);

        // A quote refers to the same minimum-cost plan as the cargo detail panel.
        // Each candidate is considered on its own, without reserving any points.
        internal readonly struct RouteBudget
        {
            internal readonly int Cost, Missing, Actions;
            internal readonly bool Feasible, OpeningLimit, CanFinish;
            internal RouteBudget(LogisticsGame game, List<string> route, CargoKind kind)
            {
                Cost = Missing = Actions = 0;
                Feasible = OpeningLimit = CanFinish = false;
                if (route == null || route.Count == 0) return;
                int builds = 0, upgrades = 0, total = 0;
                foreach (string id in route)
                {
                    var road = game.Map.GetRoad(id);
                    int? cost = game.RoutePreparationCost(game.CurrentPlayerIndex, road, kind);
                    if (!cost.HasValue) return;
                    if (cost.Value == 0) continue;
                    bool built = game.IsBuilt(id);
                    if (!built) builds++;
                    if (built || cost.Value > game.BuildCost(road)) upgrades++;
                    total += cost.Value;
                }
                Feasible = true;
                Cost = total;
                Actions = builds + upgrades;
                Missing = Math.Max(0, Cost - game.CurrentPlayer.BuildPoints);
                OpeningLimit = game.IsOpeningRound && (upgrades > 0 || builds > game.OpeningRoadsLeft);
                CanFinish = Actions > 0 && game.Phase == MagnatePhase.Build && !OpeningLimit && Missing == 0;
            }

            internal string Summary()
            {
                if (!Feasible) return LocalizationService.Get("magnate.budget.unavailable");
                if (OpeningLimit) return string.Format(LocalizationService.Get("magnate.budget.opening"), Cost);
                if (Missing > 0) return string.Format(LocalizationService.Get("magnate.budget.short"), Cost, Missing);
                return string.Format(LocalizationService.Get("magnate.budget.ready"), Cost, Actions);
            }
        }

        internal static int CargoPriority(Cargo cargo, int round) =>
            cargo.Kind == CargoKind.Perishable ? cargo.SpawnRound + cargo.Norm - round : int.MaxValue;

        // Each candidate lists its trucks in pickup order. Try free trucks first, then
        // reroute a previous match only if it can still meet its own deadline.
        internal enum FleetPriority { Urgent, Value, Local }
        FleetPriority _priority;
        bool _comparePlans;

        internal static Dictionary<Cargo, List<int>> FleetChoices(Dictionary<Cargo, List<int>> options,
            FleetPriority priority, Func<Cargo, int, bool> atHub)
        {
            if (priority != FleetPriority.Local) return options;
            var result = new Dictionary<Cargo, List<int>>();
            foreach (var pair in options)
            {
                var ready = pair.Value.Where(id => atHub(pair.Key, id)).ToList();
                if (ready.Count > 0) result.Add(pair.Key, ready);
            }
            return result;
        }

        static IEnumerable<Cargo> PriorityOrder(IEnumerable<Cargo> cargo, Func<Cargo, int> slack,
            FleetPriority priority) =>
            (priority == FleetPriority.Value
                ? cargo.OrderByDescending(c => c.Value).ThenBy(slack)
                : cargo.OrderBy(slack).ThenByDescending(c => c.Value))
            .ThenBy(c => c.Id, StringComparer.Ordinal);

        internal static Dictionary<Cargo, int> FleetPlan(Dictionary<Cargo, List<int>> options,
            Func<Cargo, int> slack, FleetPriority priority = FleetPriority.Urgent)
        {
            var owner = new Dictionary<int, Cargo>();
            var plan = new Dictionary<Cargo, int>();
            bool PlaceLoad(Cargo cargo, HashSet<int> visited)
            {
                foreach (int id in options[cargo])
                {
                    if (owner.ContainsKey(id)) continue;
                    owner[id] = cargo;
                    plan[cargo] = id;
                    return true;
                }
                foreach (int id in options[cargo])
                {
                    if (!visited.Add(id) || !PlaceLoad(owner[id], visited)) continue;
                    owner[id] = cargo;
                    plan[cargo] = id;
                    return true;
                }
                return false;
            }
            foreach (var cargo in PriorityOrder(options.Keys, slack, priority))
                PlaceLoad(cargo, new HashSet<int>());
            return plan;
        }

        // Use detached trucks so a preview cannot change a route or record a command.
        internal static Truck PreviewTrip(Truck truck, Cargo cargo, List<string> approach, List<string> delivery)
        {
            bool atHub = truck.Location == cargo.From;
            return new Truck
            {
                Id = truck.Id, Owner = truck.Owner, Location = truck.Location,
                PlannedCargo = atHub ? cargo.Id : null,
                Target = atHub ? cargo.To : cargo.From,
                Route = new List<string>(atHub ? delivery : approach)
            };
        }

        internal static List<(Road road, int load, bool exclusive, List<Truck> trucks)> PlanConflicts(
            LogisticsGame game, IEnumerable<Truck> fleet, Dictionary<int, Truck> proposed, int owner)
        {
            if (proposed.Count == 0) return new List<(Road, int, bool, List<Truck>)>();
            var preview = fleet.Select(t => t.Owner == owner && proposed.TryGetValue(t.Id, out var next) ? next : t);
            return FleetConflicts(game, preview, owner)
                .Where(c => c.trucks.Any(t => proposed.ContainsKey(t.Id))).ToList();
        }

        // Keep the normal matching when possible. For each load, try its preferred truck,
        // then the other on-time candidates. Earlier accepted trips keep their road space.
        internal static Dictionary<Cargo, int> CapacityPlan(Dictionary<Cargo, List<int>> feasible,
            Dictionary<Cargo, int> preferred, Func<Cargo, int> slack,
            Func<Cargo, int, Truck> preview, Func<Dictionary<int, Truck>, bool> conflicts,
            FleetPriority priority = FleetPriority.Urgent)
        {
            var accepted = new Dictionary<int, Truck>();
            var plan = new Dictionary<Cargo, int>();
            foreach (var cargo in PriorityOrder(feasible.Keys, slack, priority))
            {
                bool hasPreferred = preferred.TryGetValue(cargo, out int first);
                foreach (int id in feasible[cargo].OrderByDescending(id => hasPreferred && id == first))
                {
                    if (accepted.ContainsKey(id)) continue;
                    accepted.Add(id, preview(cargo, id));
                    if (conflicts(accepted))
                    {
                        accepted.Remove(id);
                        continue;
                    }
                    plan[cargo] = id;
                    break;
                }
            }
            return plan;
        }

        bool _riskOnly, _respectCapacity;

        RouteBudget ConstructionBudget(Cargo cargo,
            Dictionary<(string from, string to, CargoKind kind), RouteBudget> estimates)
        {
            var key = (cargo.From, cargo.To, cargo.Kind);
            if (!estimates.TryGetValue(key, out var quote))
            {
                var plan = ConstructionRoute(_game, cargo.From, cargo.To, cargo.Kind, out _);
                estimates[key] = quote = new RouteBudget(_game, plan, cargo.Kind);
            }
            return quote;
        }

        void FillCargoList()
        {
            _popupTitle.text = LocalizationService.Get("magnate.panel.022");
            if (_setup.IsMagnateEconomyPreview)
            {
                _popupBody.Add(Pad(Hint(En ? $"City economy: {_game.ProductionCompleted} chains completed · {_game.ProductionOutputsPending} awaiting release · {_game.DevelopedDistricts} developed districts" : $"Экономика города: завершено цепочек {_game.ProductionCompleted} · ожидают выпуска {_game.ProductionOutputsPending} · развито районов {_game.DevelopedDistricts}")));
                _popupBody.Add(Pad(Hint(En ? "Busy roads admit trucks up to capacity. Processing freight creates a new public cargo; no special truck is needed. District demand grows after every 3 final deliveries, max 2 levels." : "Загруженные дороги пропускают фуры в пределах ёмкости. Переработка создаёт новый общедоступный груз; специальная фура не нужна. Спрос растёт за каждые 3 конечные доставки, максимум 2 уровня.")));
            }
            // Фильтры видов: на карте, мини-карте, в панели и здесь.
            var filters = Ui.Row();
            filters.style.flexWrap = UnityEngine.UIElements.Wrap.Wrap;
            filters.style.marginBottom = 6f;
            foreach (CargoKind kind in Enum.GetValues(typeof(CargoKind)))
            {
                bool hidden = _hiddenKinds.Contains(kind);
                var chip = Chip(kind, 40);
                chip.style.opacity = hidden ? 0.25f : 1f;
                chip.style.marginBottom = 4f;
                chip.tooltip = QuickCargoTitle(kind) + (hidden ? LocalizationService.Get("magnate.panel.023") : LocalizationService.Get("magnate.panel.024"));
                chip.pickingMode = PickingMode.Position;
                chip.name = "gamepad-magnate-cargo-filter-" + kind;
                void ToggleCargoFilter()
                {
                    if (_gamepadFocusActive) _cargoFilterFocus = chip.name;
                    if (!_hiddenKinds.Remove(kind)) _hiddenKinds.Add(kind);
                    _dirty = true;
                }
                chip.RegisterCallback<ClickEvent>(_ => ToggleCargoFilter());
                Ui.PixelEdges(chip);
                GamepadSelectable.Attach(chip, ToggleCargoFilter);
                filters.Add(chip);
            }
            _popupBody.Add(Pad(filters));
            var routes = new Dictionary<(string from, string to, CargoKind kind), List<string>>();
            bool OpenRoute(Cargo item)
            {
                var key = (item.From, item.To, item.Kind);
                if (!routes.TryGetValue(key, out var path))
                    routes[key] = path = _game.FindRoute(_game.CurrentPlayerIndex, item.From, item.To, item.Kind);
                return path != null;
            }
            var candidates = _game.AllCargo.Where(c => c.Truck < 0 && !_hiddenKinds.Contains(c.Kind) &&
                _game.HubAt(c.From) != null).ToList();
            int ready = candidates.Count(OpenRoute);
            bool building = HumanTurn && _game.Phase == MagnatePhase.Build;
            if (!building && _routeFilter == RouteFilter.Buildable) _routeFilter = RouteFilter.Blocked;
            bool planning = HumanTurn && _game.Phase == MagnatePhase.Plan;
            if (!planning && (_routeFilter == RouteFilter.OnTime || _routeFilter == RouteFilter.Now || _routeFilter == RouteFilter.Fleet)) _routeFilter = RouteFilter.All;
            // Each hub shares its empty approach. Never reuse estimates after a planning change.
            var pickups = new Dictionary<string, List<(Truck truck, List<string> path)>>();
            var feasible = new Dictionary<Cargo, List<int>>();
            var estimatesByTruck = new Dictionary<(Cargo cargo, int truck), PickupTiming>();
            var dispatch = new Dictionary<Cargo, (int? slack, string summary)>();
            if (planning)
            {
                foreach (var cargo in candidates)
                {
                    var assigned = AssignedPickup(_game.Trucks, _game.CurrentPlayerIndex, cargo.Id);
                    if (assigned != null)
                    {
                        dispatch[cargo] = (null, string.Format(LocalizationService.Get("magnate.dispatch.assigned"),
                            TruckNumber(assigned)));
                        continue;
                    }
                    if (!pickups.TryGetValue(cargo.From, out var options))
                        pickups[cargo.From] = options = PickupOptions(_game, cargo, _selectedTruck);
                    var pickup = options.FirstOrDefault();
                    if (pickup.truck == null)
                    {
                        dispatch[cargo] = (null, LocalizationService.Get("magnate.dispatch.busy"));
                        continue;
                    }
                    var delivery = routes[(cargo.From, cargo.To, cargo.Kind)];
                    var timing = ForecastPickup(_game, cargo, pickup.truck.Owner, pickup.path, delivery);
                    if (timing.OnTime)
                    {
                        var ids = new List<int>();
                        foreach (var candidate in options)
                        {
                            var estimate = candidate.truck == pickup.truck ? timing :
                                ForecastPickup(_game, cargo, candidate.truck.Owner, candidate.path, delivery);
                            if (!estimate.OnTime) continue;
                            ids.Add(candidate.truck.Id);
                            estimatesByTruck[(cargo, candidate.truck.Id)] = estimate;
                        }
                        feasible[cargo] = ids;
                    }
                    dispatch[cargo] = (timing.Slack, string.Format(LocalizationService.Get("magnate.dispatch.truck"),
                        TruckNumber(pickup.truck), TimingText(timing)));
                }
            }
            int leaveNow = dispatch.Values.Count(x => x.slack == 0);
            bool fleetView = _routeFilter == RouteFilter.Fleet;
            if (!fleetView)
            {
                _priority = FleetPriority.Urgent;
                _comparePlans = false;
            }
            bool AtHub(Cargo c, int id) => estimatesByTruck[(c, id)].Pickup == _game.Round;
            int Slack(Cargo c) => estimatesByTruck[(c, feasible[c][0])].Slack.Value;
            var eligible = FleetChoices(feasible, _priority, AtHub);
            var fleet = FleetPlan(eligible, Slack, _priority);
            var summaries = new List<(FleetPriority mode, string text)>();
            string PriorityName(FleetPriority mode) => LocalizationService.Get(mode == FleetPriority.Value
                ? "magnate.priority.value" : mode == FleetPriority.Local ? "magnate.priority.local" : "magnate.priority.urgent");
            var risks = new Dictionary<int, List<string>>();
            var standard = fleet;
            if (!fleetView) _riskOnly = _respectCapacity = false;
            if (fleetView)
            {
                var byId = _game.Trucks.Where(t => t.Owner == _game.CurrentPlayerIndex).ToDictionary(t => t.Id);
                Truck Preview(Cargo cargo, int id)
                {
                    var approach = pickups[cargo.From].First(p => p.truck.Id == id).path;
                    return PreviewTrip(byId[id], cargo, approach, routes[(cargo.From, cargo.To, cargo.Kind)]);
                }
                Dictionary<Cargo, int> Resolve(Dictionary<Cargo, List<int>> inputs,
                    Dictionary<Cargo, int> preferred, FleetPriority mode) =>
                    !_respectCapacity ? preferred : CapacityPlan(inputs, preferred, Slack, Preview,
                        trips => PlanConflicts(_game, _game.Trucks, trips, _game.CurrentPlayerIndex).Count != 0, mode);
                fleet = Resolve(eligible, standard, _priority);
                if (_comparePlans)
                {
                    foreach (FleetPriority mode in Enum.GetValues(typeof(FleetPriority)))
                    {
                        var plan = fleet;
                        if (mode != _priority)
                        {
                            var alternatives = FleetChoices(feasible, mode, AtHub);
                            plan = Resolve(alternatives, FleetPlan(alternatives, Slack, mode), mode);
                        }
                        int empty = plan.Count(x => !AtHub(x.Key, x.Value));
                        int urgent = plan.Count(x => estimatesByTruck[(x.Key, x.Value)].Slack == 0);
                        string summary = string.Format(LocalizationService.Get("magnate.priority.metrics"),
                            PriorityName(mode), plan.Count, plan.Keys.Sum(c => c.Value), empty, urgent);
                        summaries.Add((mode, summary));
                    }
                }
                var proposed = new Dictionary<int, Truck>();
                foreach (var pair in fleet)
                {
                    var estimate = estimatesByTruck[(pair.Key, pair.Value)];
                    var truck = byId[pair.Value];
                    proposed[truck.Id] = Preview(pair.Key, truck.Id);
                    dispatch[pair.Key] = (estimate.Slack, string.Format(LocalizationService.Get("magnate.dispatch.truck"),
                        TruckNumber(truck), TimingText(estimate)));
                }
                foreach (var conflict in PlanConflicts(_game, _game.Trucks, proposed, _game.CurrentPlayerIndex))
                {
                    var road = conflict.road;
                    string segment = Place(_game.Map.LocationName(road.A)) + " — " + Place(_game.Map.LocationName(road.B));
                    string trucks = string.Join(", ", conflict.trucks.Select(t =>
                        TruckNumber(_game.Trucks.First(original => original.Id == t.Id)).ToString()));
                    string warning = string.Format(LocalizationService.Get(conflict.exclusive
                        ? "magnate.risk.exclusive" : "magnate.risk.load"), segment, trucks,
                        conflict.load, _game.Capacity(road));
                    foreach (var truck in conflict.trucks)
                    {
                        if (!proposed.ContainsKey(truck.Id)) continue;
                        if (!risks.TryGetValue(truck.Id, out var list)) risks[truck.Id] = list = new List<string>();
                        list.Add(warning);
                    }
                }
                if (risks.Count == 0) _riskOnly = false;
            }
            var estimates = new Dictionary<(string from, string to, CargoKind kind), RouteBudget>();
            RouteBudget Budget(Cargo cargo)
            {
                if (!building || OpenRoute(cargo)) return default;
                return ConstructionBudget(cargo, estimates);
            }
            var choices = Ui.Row();
            choices.style.flexWrap = UnityEngine.UIElements.Wrap.Wrap;
            void Choice(string key, string label, bool active, Action apply)
            {
                var button = Ui.Button(label, () =>
                {
                    if (_gamepadFocusActive) _cargoFilterFocus = "gamepad-cargo-" + (key == "reset" ? "All" : key);
                    apply();
                    _dirty = true;
                },
                    active ? ButtonKind.Primary : ButtonKind.Secondary, 12f);
                button.name = "gamepad-cargo-" + key;
                button.style.marginRight = button.style.marginBottom = 4;
                choices.Add(button);
            }
            void Filter(RouteFilter filter, string label, int count) =>
                Choice(filter.ToString(), (_routeFilter == filter ? "✓ " : "") + label + $" ({count})",
                    _routeFilter == filter, () => _routeFilter = filter);
            Filter(RouteFilter.All, En ? "All" : "Все", candidates.Count);
            Filter(RouteFilter.Open, En ? "Route open" : "Есть путь", ready);
            Filter(RouteFilter.Blocked, En ? "Blocked" : "Нет пути", candidates.Count - ready);
            if (building)
                Filter(RouteFilter.Buildable, LocalizationService.Get("magnate.budget.filter"),
                    candidates.Count(c => Budget(c).CanFinish));
            if (planning)
            {
                Filter(RouteFilter.OnTime, LocalizationService.Get("magnate.dispatch.filter"),
                    dispatch.Values.Count(x => x.slack.HasValue));
                Filter(RouteFilter.Now, LocalizationService.Get("magnate.dispatch.now"),
                    leaveNow);
                Filter(RouteFilter.Fleet, LocalizationService.Get("magnate.dispatch.fleet"), fleet.Count);
            }
            if (fleetView)
                Choice("capacity", (_respectCapacity ? "✓ " : "") + LocalizationService.Get("magnate.capacity.mode"),
                    _respectCapacity, () =>
                    {
                        _respectCapacity = !_respectCapacity;
                        _riskOnly = false;
                    });
            if (fleetView)
                Choice("compare", (_comparePlans ? "✓ " : "") + LocalizationService.Get("magnate.priority.compare") +
                    " · " + PriorityName(_priority), _comparePlans, () => _comparePlans = !_comparePlans);
            if (fleetView && risks.Count > 0)
                Choice("risks", (_riskOnly ? "✓ " : "") + LocalizationService.Get("magnate.risk.only") +
                    $" ({risks.Count})", _riskOnly, () => _riskOnly = !_riskOnly);
            bool orderBySlack = planning && (_routeFilter == RouteFilter.OnTime || fleetView);
            Choice("order", _urgentFirst ? (orderBySlack ? LocalizationService.Get("magnate.dispatch.order") :
                (En ? "By deadline" : "По сроку")) :
                _routeFilter == RouteFilter.Buildable ? LocalizationService.Get("magnate.budget.sort") : (En ? "By points" : "По очкам"),
                _urgentFirst, () => _urgentFirst = !_urgentFirst);
            if (_hiddenKinds.Count > 0 || _routeFilter != RouteFilter.All || _urgentFirst)
                Choice("reset", En ? "Reset" : "Сбросить", false, () =>
                {
                    _hiddenKinds.Clear();
                    _routeFilter = RouteFilter.All;
                    _urgentFirst = false;
                });
            _popupBody.Add(Pad(choices));
            if (fleetView)
            {
                if (_comparePlans)
                {
                    _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.priority.hint"))));
                    foreach (var row in summaries)
                    {
                        string id = "gamepad-fleet-policy-" + row.mode;
                        bool active = row.mode == _priority;
                        var policy = Ui.Button((active ? "✓ " : "") + row.text, () =>
                        {
                            if (_gamepadFocusActive) _cargoFilterFocus = id;
                            _priority = row.mode;
                            _riskOnly = false;
                            _dirty = true;
                        }, active ? ButtonKind.Primary : ButtonKind.Secondary, 13);
                        policy.name = id;
                        policy.style.whiteSpace = WhiteSpace.Normal;
                        policy.style.height = StyleKeyword.Auto;
                        policy.style.minHeight = 42;
                        policy.style.marginBottom = 4;
                        _popupBody.Add(Pad(policy));
                    }
                }
                if (_respectCapacity)
                {
                    int changed = fleet.Count(pair => !standard.TryGetValue(pair.Key, out int id) || id != pair.Value);
                    _popupBody.Add(Pad(Hint(string.Format(LocalizationService.Get("magnate.capacity.summary"),
                        fleet.Count, fleet.Keys.Sum(c => c.Value), standard.Count,
                        standard.Keys.Sum(c => c.Value), changed))));
                }
                else _popupBody.Add(Pad(Hint(string.Format(LocalizationService.Get("magnate.dispatch.fleet_hint"),
                    fleet.Count, fleet.Keys.Sum(c => c.Value), eligible.Count - fleet.Count))));
                if (fleet.Count > 0)
                    _popupBody.Add(Pad(Hint(string.Format(LocalizationService.Get("magnate.risk.summary"), risks.Count))));
            }
            else if (planning && candidates.Count > 0)
                _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.dispatch.hint"))));
            if (building && _routeFilter == RouteFilter.Buildable)
                _popupBody.Add(Pad(Hint(string.Format(LocalizationService.Get("magnate.budget.hint"),
                    _game.CurrentPlayer.BuildPoints))));
            // The route, budget and fleet calculations above must not run again on every keystroke.
            var entries = new List<(VisualElement row, VisualElement group, string text)>();
            var groups = new List<VisualElement>();
            bool any = false;
            foreach (var hub in _game.Hubs)
            {
                var waiting = candidates.Where(c => c.From == hub.LocationId && (fleetView ? fleet.ContainsKey(c) && (!_riskOnly || risks.ContainsKey(fleet[c])) :
                        MatchesRoute(_routeFilter, OpenRoute(c), Budget(c).CanFinish,
                            planning && dispatch[c].slack.HasValue, planning ? dispatch[c].slack : null)))
                    .OrderBy(c => !_urgentFirst ? 0 : orderBySlack ? dispatch[c].slack.GetValueOrDefault()
                        : CargoPriority(c, _game.Round))
                    .ThenBy(c => !_urgentFirst && _routeFilter == RouteFilter.Buildable ? Budget(c).Cost : 0)
                    .ThenByDescending(c => c.Value).ToList();
                int pending = _game.Config.ProductionBacklog ? _game.PendingProductionAt(hub.LocationId) : 0;
                if (waiting.Count == 0 && (pending == 0 || _routeFilter != RouteFilter.All)) continue;
                any = true;
                string kindName = hub.Kind == HubKind.Airport ? LocalizationService.Get("magnate.panel.025") : hub.Kind == HubKind.Port ? LocalizationService.Get("magnate.panel.026") : LocalizationService.Get("magnate.panel.027");
                var title = Ui.Row();
                title.style.alignItems = Align.Center;
                title.style.marginTop = 6f;
                var hubIcon = HubEventIcons.Hub(hub.Kind, 22f);
                if (hubIcon != null)
                {
                    hubIcon.style.marginRight = 6f;
                    title.Add(hubIcon);
                }
                title.Add(ReportText(En ? $"{Place(_game.Map.LocationName(hub.LocationId))} · {kindName}, level {hub.Level}"
                    : $"{_game.Map.LocationName(hub.LocationId)} · {kindName}, ур. {hub.Level}", Theme.TextDim, 13, true));
                var group = Ui.Column();
                group.style.flexShrink = 0;
                groups.Add(group);
                _popupBody.Add(Pad(group));
                group.Add(title);
                if (_game.Config.SpecializedProduction)
                    group.Add(Hint(En ? $"Processing: {QuickCargoTitle(LogisticsGame.ProcessorOutput(hub.Kind))} · awaiting release: {pending}" : $"Переработка: {QuickCargoTitle(LogisticsGame.ProcessorOutput(hub.Kind))} · ожидают выпуска: {pending}"));
                foreach (var cargo in waiting)
                {
                    bool open = OpenRoute(cargo);
                    RouteBudget? quote = building && !open ? Budget(cargo) : (RouteBudget?)null;
                    var row = CargoRow(cargo, true, open, quote, planning ? dispatch[cargo].summary : null,
                        fleetView ? fleet[cargo] : -1, fleetView && risks.TryGetValue(fleet[cargo], out var warnings) ? warnings : null);
                    group.Add(row);
                    string label = QuickCargoTitle(cargo.Kind) + " " + kindName + " " +
                        Place(_game.Map.LocationName(cargo.From)) + " " + Place(_game.Map.LocationName(cargo.To));
                    entries.Add((row, group, label));
                }
            }
            var noCargo = Hint(En ? "No cargo matches this search. Clear the search or change the filters."
                : "Грузы не найдены. Очистите поиск или измените фильтры.");
            noCargo.name = "magnate-cargo-empty";
            _popupBody.Add(Pad(noCargo));
            void Search(string query)
            {
                _cargoQuery = query;
                var terms = MenuSearchBar.Terms(query);
                var visible = new HashSet<VisualElement>();
                int count = 0;
                foreach (var entry in entries)
                {
                    bool show = MenuSearchBar.Matches(entry.text, terms);
                    Ui.Show(entry.row, show);
                    if (!show) continue;
                    visible.Add(entry.group);
                    count++;
                }
                foreach (var group in groups) Ui.Show(group, terms.Length == 0 || visible.Contains(group));
                Ui.Show(noCargo, any && count == 0 && terms.Length > 0);
                _search.Count(count, entries.Count);
            }
            PopupSearch("magnate-cargo-search", En ? "Cargo, hub or destination" : "Груз, хаб или пункт назначения",
                _cargoQuery, Search);
            Search(_cargoQuery);
            if (!any && fleetView && _priority == FleetPriority.Local && eligible.Count == 0)
                _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.priority.none"))));
            else if (!any && _respectCapacity && standard.Count > 0)
                _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.capacity.empty"))));
            else if (!any) _popupBody.Add(Pad(Hint(_routeFilter != RouteFilter.All
                ? (En ? "No matching routes. Reset filters to see all cargo." : "Нет подходящих маршрутов. Сбросьте фильтры, чтобы увидеть все грузы.")
                : LocalizationService.Get(_hiddenKinds.Count > 0 ? "magnate.panel.028" : "magnate.panel.029"))));
        }

        /// <summary>Строка груза: клик — карточка груза; «Выбрать» — назначить ближайшую свободную фуру.</summary>
        VisualElement CargoRow(Cargo cargo, bool withPick, bool? openRoute = null, RouteBudget? budget = null, string forecast = null, int suggested = -1, List<string> warnings = null)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.marginTop = 4f;
            Ui.Padding(row, 5f, 6f);
            Ui.Radius(row, 3);
            row.style.backgroundColor = MenuSkin.Inset;
            if (Urgent(cargo)) Ui.Border(row, 1.5f, new Color(0.95f, 0.25f, 0.2f));
            row.pickingMode = PickingMode.Position;
            row.tooltip = QuickCargoTitle(cargo.Kind) + (En ? " · Cargo details" : " · Подробнее о грузе");
            row.Add(Chip(cargo.Kind, 36));
            int roundsLeft = cargo.Kind == CargoKind.Perishable ? Mathf.Max(0, cargo.SpawnRound + cargo.Norm - _game.Round) : -1;
            // Маршрут груза — откуда (станция, где он ждёт) и куда; вид груза показывает значок слева.
            var text = Ui.Text(En
                ? $"{Place(_game.Map.LocationName(cargo.From))} → {Place(_game.Map.LocationName(cargo.To))} · {cargo.Value} pts" + (roundsLeft >= 0 ? $" · due in {roundsLeft} rounds" : "") + (ForContract(cargo) ? " · city order" : "")
                : $"{_game.Map.LocationName(cargo.From)} → {_game.Map.LocationName(cargo.To)} · {cargo.Value} очк." + (roundsLeft >= 0 ? $" · норма {roundsLeft} р." : "") + (ForContract(cargo) ? " · заказ мэрии" : ""), 12f, Theme.Text);
            if (openRoute.HasValue)
                text.text += openRoute.Value ? (En ? " · route open" : " · есть путь") : (En ? " · blocked" : " · нет пути");
            if (budget.HasValue)
            {
                text.text += "\n" + budget.Value.Summary();
                if (budget.Value.CanFinish && !Urgent(cargo))
                    Ui.Border(row, 1, GameColors.Success);
            }
            if (forecast != null) text.text += "\n" + forecast;
            if (warnings != null)
            {
                text.text += "\n" + string.Join("\n", warnings);
                if (!Urgent(cargo)) Ui.Border(row, 1, Theme.Gold);
            }
            if (cargo.ProductionLeg == 1) text.text += En ? " · input 1/2" : " · сырьё 1/2";
            else if (cargo.ProductionLeg == 2) text.text += En ? " · output 2/2" : " · продукция 2/2";
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.flexShrink = 1f;
            text.style.flexGrow = 1f;
            row.Add(text);
            row.name = "gamepad-magnate-cargo-" + cargo.Id;
            void OpenDetails()
            {
                _popupKind = "cargoDetail";
                _popupCargo = cargo.Id;
                if (budget.HasValue && budget.Value.CanFinish)
                {
                    _planCargo = cargo.Id;
                    _inspectedLink = null;
                }
                _dirty = true;
            }
            row.RegisterCallback<ClickEvent>(_ => OpenDetails());
            Ui.PixelEdges(row);
            GamepadSelectable.Attach(row, OpenDetails);
            if (withPick)
            {
                string action = suggested < 0 ? LocalizationService.Get("magnate.panel.030") :
                    LocalizationService.Get("magnate.dispatch.send");
                var pick = MenuSkin.Button(action, () => AssignCargo(cargo, suggested, suggested >= 0), ButtonKind.Secondary, 14f);
                pick.style.marginLeft = 6f;
                pick.style.flexShrink = 0f;
                pick.RegisterCallback<ClickEvent>(e => e.StopPropagation());
                if (_coachTarget == "cargo") Highlight(pick);
                row.Add(pick);
            }
            return row;
        }

        internal static bool IdleTruck(Truck truck, int owner) =>
            truck != null && truck.Owner == owner && truck.Cargo == null && truck.PlannedCargo == null &&
            truck.Target == null && truck.Route.Count == 0;

        internal static Truck AssignedPickup(IEnumerable<Truck> fleet, int owner, string cargoId) =>
            string.IsNullOrEmpty(cargoId) ? null : fleet.FirstOrDefault(t => t.Owner == owner && t.PlannedCargo == cargoId);

        internal static List<(Truck truck, List<string> path)> PickupOptions(LogisticsGame game, Cargo cargo, int selected)
        {
            var options = new List<(Truck truck, List<string> path)>();
            int owner = game.CurrentPlayerIndex;
            if (game.Phase != MagnatePhase.Plan || game.CurrentPlayer.IsBot || cargo == null || cargo.Truck >= 0 ||
                AssignedPickup(game.Trucks, owner, cargo.Id) != null) return options;
            foreach (var truck in game.Trucks)
            {
                if (!IdleTruck(truck, owner)) continue;
                var path = game.FindRoute(owner, truck.Location, cargo.From, null);
                if (path != null) options.Add((truck, path));
            }
            return options.OrderBy(x => TravelRounds(game, x.path, owner, null) ?? int.MaxValue)
                .ThenBy(x => game.RouteTolls(owner, x.path))
                .ThenBy(x => game.RouteLength(x.path))
                .ThenByDescending(x => x.truck.Id == selected)
                .ThenBy(x => x.truck.Id).ToList();
        }

        internal static List<(Road road, int load, bool exclusive, List<Truck> trucks)> FleetConflicts(
            LogisticsGame game, IEnumerable<Truck> fleet, int owner)
        {
            var loads = new Dictionary<string, List<Truck>>();
            foreach (var truck in fleet.Where(t => t.Owner == owner))
            {
                foreach (string id in game.PlannedRoads(truck))
                {
                    if (!loads.TryGetValue(id, out var users)) loads[id] = users = new List<Truck>();
                    users.Add(truck);
                }
            }
            var result = new List<(Road, int, bool, List<Truck>)>();
            foreach (var pair in loads.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var road = game.Map.GetRoad(pair.Key);
                var users = pair.Value.Distinct().ToList();
                bool exclusive = users.Count > 1 && users.Any(t =>
                    game.GetCargo(t.Cargo ?? t.PlannedCargo)?.Kind == CargoKind.Oversized);
                if (exclusive || pair.Value.Count > game.Capacity(road))
                    result.Add((road, pair.Value.Count, exclusive, users));
            }
            return result;
        }

        internal sealed class FleetDetour
        {
            public int truckId, owner, round, before, after;
            public string target, cargo, pickup, origin;
            public List<string> original, alternative;
            public Dictionary<string, int> traffic;
        }

        // Match the existing planner's traffic weights. A truck cannot reserve against itself.
        internal static Dictionary<string, int> OtherFleetTraffic(LogisticsGame game, Truck selected)
        {
            var traffic = new Dictionary<string, int>(StringComparer.Ordinal);
            bool exclusive = game.GetCargo(selected.Cargo ?? selected.PlannedCargo)?.Kind == CargoKind.Oversized;
            foreach (var other in game.Trucks)
            {
                if (other.Owner != selected.Owner || other.Id == selected.Id) continue;
                bool wide = exclusive || game.GetCargo(other.Cargo ?? other.PlannedCargo)?.Kind == CargoKind.Oversized;
                foreach (string id in game.PlannedRoads(other))
                {
                    traffic.TryGetValue(id, out int load);
                    // Exclusive cargo needs the entire road even on a highway.
                    int estimate = wide ? Math.Max(load + 1, game.Capacity(game.Map.GetRoad(id))) : load + 1;
                    traffic[id] = Math.Min(25, estimate);
                }
            }
            return traffic;
        }

        internal static FleetDetour SuggestDetour(LogisticsGame game, Truck truck)
        {
            if (truck == null || game.Phase != MagnatePhase.Plan || truck.Owner != game.CurrentPlayerIndex ||
                game.GetTruck(truck.Id) != truck || truck.Route.Count == 0 || truck.Target == null) return null;
            var traffic = OtherFleetTraffic(game, truck);
            if (traffic.Count == 0 || traffic.Count > 256) return null;
            int Risks(Truck candidate) => game.PlannedRoads(candidate).Count(id =>
                traffic.TryGetValue(id, out int load) && load >= game.Capacity(game.Map.GetRoad(id)));
            int before = Risks(truck);
            if (before == 0) return null;
            var cargo = game.GetCargo(truck.Cargo ?? truck.PlannedCargo);
            var route = game.FindRoute(truck.Owner, truck.Location, truck.Target, cargo?.Kind, true, traffic);
            if (route == null || route.Count == 0 || route.SequenceEqual(truck.Route)) return null;
            var probe = new Truck { Id = truck.Id, Location = truck.Location, Owner = truck.Owner,
                Cargo = truck.Cargo, PlannedCargo = truck.PlannedCargo, Target = truck.Target, Route = route };
            if (!TravelRounds(game, route, truck.Owner, cargo?.Kind).HasValue) return null;
            int after = Risks(probe);
            if (after >= before) return null;
            return new FleetDetour
            {
                truckId = truck.Id, owner = truck.Owner, round = game.Round, target = truck.Target,
                origin = truck.Location, cargo = truck.Cargo, pickup = truck.PlannedCargo, traffic = traffic,
                before = before, after = after, original = truck.Route.ToList(), alternative = route
            };
        }

        internal static bool ApplyDetour(LogisticsGame game, FleetDetour offer)
        {
            if (offer == null || offer.round != game.Round || offer.owner != game.CurrentPlayerIndex) return false;
            var truck = game.GetTruck(offer.truckId);
            var current = SuggestDetour(game, truck);
            if (current == null || current.origin != offer.origin || current.target != offer.target ||
                current.cargo != offer.cargo || current.pickup != offer.pickup || current.before != offer.before ||
                current.after != offer.after || !current.original.SequenceEqual(offer.original) ||
                !current.alternative.SequenceEqual(offer.alternative)) return false;
            return game.PlanTruck(truck.Id, current.pickup, current.target, current.traffic) == null;
        }

        // A truck can only enter a road if it can finish it in the same round.
        // This estimate uses today's speed and excludes future events and traffic.
        internal static int? TravelRounds(IEnumerable<int> costs, int speed, List<int> legs = null)
        {
            legs?.Clear();
            int rounds = 0, left = 0;
            foreach (int cost in costs)
            {
                if (cost <= 0 || cost > speed)
                {
                    legs?.Clear();
                    return null;
                }
                if (cost > left)
                {
                    left = speed;
                    rounds++;
                }
                left -= cost;
                legs?.Add(rounds);
            }
            return rounds;
        }

        static int? TravelRounds(LogisticsGame game, IEnumerable<string> route, int owner, CargoKind? kind, List<int> legs = null)
        {
            int RoadCost(string id)
            {
                var road = game.Map.GetRoad(id);
                return road != null && game.Allowed(road, kind) ? game.StepCost(road, owner) : 0;
            }
            return TravelRounds(route.Select(RoadCost), game.SpeedOf(kind), legs);
        }

        internal static string DetourWaypoint(CityMap map, string origin, IList<string> original, IList<string> alternative)
        {
            string at = origin;
            for (int i = 0; i < alternative.Count; i++)
            {
                var road = map.GetRoad(alternative[i]);
                if (road == null || !road.Connects(at)) return null;
                at = road.OtherEnd(at);
                if (i >= original.Count || original[i] != alternative[i]) return at;
            }
            return null;
        }

        string ArrivalNote(int? rounds)
        {
            if (!rounds.HasValue || rounds.Value == 0) return LocalizationService.Get("magnate.arrival.blocked");
            int arrival = _game.Round + rounds.Value - 1;
            return string.Format(LocalizationService.Get(arrival > _game.TotalRounds
                ? "magnate.arrival.late" : "magnate.arrival.round"), arrival, _game.TotalRounds);
        }

        void AddDetour(Truck truck)
        {
            var offer = SuggestDetour(_game, truck);
            if (offer == null) return;
            var cargo = _game.GetCargo(offer.cargo ?? offer.pickup);
            var kind = cargo?.Kind;
            string Metrics(List<string> path, int risks)
            {
                int? rounds = TravelRounds(_game, path, offer.owner, kind);
                if (!rounds.HasValue) return ArrivalNote(null);
                string info = string.Format(LocalizationService.Get("magnate.detour.metrics"), risks,
                    rounds.Value, _game.RouteTolls(offer.owner, path));
                if (cargo != null && _game.Round + rounds.Value - 1 <= _game.TotalRounds)
                    info += string.Format(LocalizationService.Get("magnate.arrival.reward"),
                        _game.ValueIfDelivered(cargo, rounds.Value, offer.owner));
                return info;
            }
            string waypoint = DetourWaypoint(_game.Map, offer.origin, offer.original, offer.alternative);
            if (waypoint == null) return;
            string via = Place(_game.Map.LocationName(waypoint));
            var block = Ui.Card(10);
            block.Add(Hint(string.Format(LocalizationService.Get("magnate.detour.compare"),
                Metrics(offer.original, offer.before), Metrics(offer.alternative, offer.after))));
            int? alternativeRounds = TravelRounds(_game, offer.alternative, offer.owner, kind);
            var arrival = Ui.Text(ArrivalNote(alternativeRounds), 13,
                _game.Round + alternativeRounds.GetValueOrDefault() - 1 > _game.TotalRounds ? Theme.Gold : Theme.Text, true);
            arrival.style.whiteSpace = WhiteSpace.Normal;
            block.Add(arrival);
            if (kind == CargoKind.Hazard && _game.RouteEntersBribeZone(offer.origin, offer.alternative))
                block.Add(Hint(string.Format(LocalizationService.Get("magnate.detour.center"), _game.Config.HazardBribe)));
            var apply = Ui.Button(string.Format(LocalizationService.Get("magnate.detour.apply"), via), () =>
            {
                if (!HumanTurn || _popupKind != "truck" || _selectedTruck != offer.truckId) return;
                if (ApplyDetour(_game, offer))
                {
                    _preview = null;
                    _app.Sound.Play(Sfx.Click, 0.6f);
                    Toast(LocalizationService.Get("magnate.detour.saved"));
                }
                else Toast(LocalizationService.Get("magnate.detour.stale"));
                _dirty = true;
            }, ButtonKind.Secondary, 13);
            apply.name = "gamepad-fleet-detour-" + truck.Id;
            apply.style.whiteSpace = WhiteSpace.Normal;
            apply.style.height = StyleKeyword.Auto;
            apply.style.minHeight = 36;
            block.Add(apply);
            _popupBody.Add(Pad(block));
        }

        internal enum FleetScope { All, Attention, Free }
        FleetScope _fleetScope;

        internal readonly struct TripReview
        {
            internal readonly Truck Truck;
            internal readonly Cargo Cargo;
            internal readonly bool Free, Blocked, PastFinish, PerishableLate;
            internal readonly int? Duration;
            internal readonly List<string> Conflicts;
            internal bool Attention => Blocked || PastFinish || PerishableLate || Conflicts.Count != 0;
            internal bool Visible(FleetScope scope) =>
                scope == FleetScope.All || (scope == FleetScope.Free ? Free : Attention);

            internal TripReview(Truck truck, Cargo cargo, int? duration, int round, int lastRound, List<string> conflicts)
            {
                Truck = truck;
                Cargo = cargo;
                Conflicts = conflicts;
                Duration = duration;
                Free = IdleTruck(truck, truck.Owner);
                Blocked = !Free && (!duration.HasValue || duration.Value <= 0);
                int arrival = round + duration.GetValueOrDefault() - 1;
                PastFinish = !Blocked && !Free && arrival > lastRound;
                PerishableLate = !Blocked && !Free && cargo?.Kind == CargoKind.Perishable &&
                    arrival > cargo.SpawnRound + cargo.Norm;
            }
        }

        // One row per truck, even if several stretches of its route are overloaded.
        List<TripReview> FleetReview(int owner)
        {
            var fleet = _game.Trucks.Where(t => t.Owner == owner).ToList();
            var warnings = fleet.ToDictionary(t => t.Id, t => new List<string>());
            foreach (var conflict in FleetConflicts(_game, fleet, owner))
            {
                var road = conflict.road;
                string segment = Place(_game.Map.LocationName(road.A)) + " — " + Place(_game.Map.LocationName(road.B));
                string load = string.Format(LocalizationService.Get("magnate.forecast.load"), conflict.load, _game.Capacity(road));
                if (conflict.exclusive) load += " " + LocalizationService.Get("magnate.forecast.exclusive");
                foreach (var truck in conflict.trucks) warnings[truck.Id].Add(segment + " · " + load);
            }
            return fleet.Select(truck =>
            {
                var cargo = _game.GetCargo(truck.Cargo ?? truck.PlannedCargo);
                var duration = TravelRounds(_game, truck.Route, owner, cargo?.Kind);
                return new TripReview(truck, cargo, duration, _game.Round, _game.TotalRounds, warnings[truck.Id]);
            }).OrderByDescending(item => item.Attention).ThenByDescending(item => item.Free).ToList();
        }

        void FillForecast()
        {
            _popupTitle.text = LocalizationService.Get("magnate.forecast.title");
            if (!HumanTurn || _game.Phase != MagnatePhase.Plan) return;
            var fleet = FleetReview(_game.CurrentPlayerIndex);
            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            var list = Ui.Column();
            var tabs = new List<(FleetScope scope, Button button)>();
            void Show(FleetScope scope)
            {
                _fleetScope = scope;
                foreach (var tab in tabs) MenuSkin.SelectTab(tab.button, tab.scope == scope);
                list.Clear();
                foreach (var review in fleet.Where(item => item.Visible(scope)))
                {
                    var truck = review.Truck;
                    var card = MenuSkin.Card(9);
                    card.name = "magnate-forecast-card-" + truck.Id;
                    card.style.marginTop = 6;
                    card.style.backgroundColor = MenuSkin.Inset;
                    card.style.borderLeftWidth = 3;
                    card.style.borderLeftColor = review.Attention ? Theme.Gold : review.Free ? MenuSkin.Blue : GameColors.Success;
                    var heading = Ui.Row();
                    heading.style.alignItems = Align.Center;
                    if (review.Cargo != null) heading.Add(Chip(review.Cargo.Kind, CargoIconPanel));
                    string state = review.Free ? "idle" : truck.Cargo != null ? "loaded" : truck.PlannedCargo != null ? "planned" : "moving";
                    string caption = string.Format(LocalizationService.Get("magnate.fleet.truck"), TruckNumber(truck),
                        LocalizationService.Get("magnate.fleet." + state));
                    var inspect = MenuSkin.Button(caption + "  ›", () =>
                    {
                        if (_popupKind == "forecast" && list.Contains(card) && _popupBody.Contains(list))
                            OpenFleetTruck(truck);
                    }, ButtonKind.Secondary, 14);
                    inspect.name = "gamepad-forecast-truck-" + truck.Id;
                    inspect.style.flexGrow = 1;
                    inspect.style.whiteSpace = WhiteSpace.Normal;
                    heading.Add(inspect);
                    card.Add(heading);
                    string route = Place(_game.Map.LocationName(truck.Location));
                    if (truck.Target != null) route += " → " + Place(_game.Map.LocationName(truck.Target));
                    card.Add(ReportText(route, Theme.Text, 14, true));
                    if (!review.Free)
                    {
                        card.Add(ReportText(ArrivalNote(review.Duration),
                            review.PastFinish || review.Blocked ? Theme.Gold : Theme.TextDim));
                        if (!review.Blocked)
                        {
                            int toll = _game.RouteTolls(truck.Owner, truck.Route);
                            string metrics = En ? $"Tolls · {toll}" : $"За проезд · {toll}";
                            if (review.Cargo != null && !review.PastFinish)
                                metrics += string.Format(LocalizationService.Get("magnate.arrival.reward"),
                                    _game.ValueIfDelivered(review.Cargo, review.Duration.Value, truck.Owner));
                            card.Add(ReportText(metrics, Theme.TextDim));
                        }
                        if (review.PerishableLate && !review.PastFinish)
                            card.Add(ReportText(En ? "Perishables will arrive late" : "Скоропорт прибудет с опозданием", Theme.Gold));
                        foreach (var warning in review.Conflicts) card.Add(ReportText(warning, Theme.Gold));
                    }
                    list.Add(card);
                }
                if (list.childCount == 0)
                    list.Add(ReportText(scope == FleetScope.Free ? (En ? "No trucks are free." : "Свободных фур нет.")
                        : (En ? "No route warnings." : "Предупреждений по маршрутам нет."), Theme.TextDim, 14));
            }
            foreach (FleetScope scope in Enum.GetValues(typeof(FleetScope)))
            {
                string title = scope == FleetScope.All ? (En ? "All" : "Все") :
                    scope == FleetScope.Attention ? (En ? "Risks" : "Риски") : (En ? "Free" : "Свободны");
                var tab = MenuSkin.Button($"{title} · {fleet.Count(t => t.Visible(scope))}", () =>
                {
                    if (_popupKind != "forecast" || !_popupBody.Contains(filters)) return;
                    Show(scope);
                    _popupScroll.scrollOffset = Vector2.zero;
                }, ButtonKind.Secondary, 13);
                tab.name = "gamepad-forecast-filter-" + scope;
                tab.style.flexGrow = 1;
                tab.style.marginRight = 4;
                tabs.Add((scope, tab));
                filters.Add(tab);
            }
            _popupBody.Add(Pad(filters));
            _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.forecast.scope"))));
            _popupBody.Add(Pad(list));
            Show(_fleetScope);
        }

        void RememberTruckParent()
        {
            if (_popupKind == "cargoDetail" && DetailParent == "truck") return;
            _truckOffset = Vector2.zero;
            _truckParent = _popupKind == "cargoDetail" ? DetailParent : _popupKind;
            _fleetOffset = _popupScroll.scrollOffset;
        }

        void AddFleetBack(Truck truck)
        {
            if (_truckParent == null) return;
            string parent = _truckParent;
            string key = parent == "players" ? "magnate.panel.002" : parent == "forecast" ? "magnate.forecast.title"
                : parent == "contracts" ? "magnate.panel.007" : "magnate.panel.022";
            Button back = null;
            void Return()
            {
                if (_popupKind != "truck" || _selectedTruck != truck.Id || !_popupBody.Contains(back)) return;
                _fleetFocus = parent == "players" ? "gamepad-company-truck-" + truck.Id :
                    parent == "forecast" ? "gamepad-forecast-truck-" + truck.Id :
                    _popupCargo != null ? "gamepad-magnate-cargo-" + _popupCargo : null;
                _selectedTruck = -1;
                _preview = null;
                _truckParent = null;
                OpenPopup(parent, parent == "players" ? PlayersSection : parent == "forecast" ? ContextSection :
                    parent == "contracts" ? OrdersSection : CargoSection);
            }
            back = MenuSkin.Button("← " + LocalizationService.Get(key), Return, ButtonKind.Ghost, 13);
            back.name = "gamepad-truck-back";
            Ui.MarkBack(back, Return);
            back.style.alignSelf = Align.FlexStart;
            back.style.marginBottom = 6;
            _popupBody.Add(Pad(back));
        }

        void OpenFleetTruck(Truck truck)
        {
            if (!HumanTurn || _game.Phase != MagnatePhase.Plan || truck.Owner != _game.CurrentPlayerIndex) return;
            RememberTruckParent();
            _selectedTruck = truck.Id;
            _preview = null;
            OpenPopup("truck", ContextSection);
        }

        // Loading is resolved before movement. A truck arriving empty can first
        // request the cargo at the start of the following planning round.
        internal readonly struct PickupTiming
        {
            internal readonly int? Pickup, Delivery;
            internal readonly int LastPickup, LastRound, Late;
            internal bool Expires => Pickup.HasValue && Pickup.Value > LastPickup;
            internal bool TooLate => Delivery.HasValue && Delivery.Value > LastRound;
            internal bool InTime => Delivery.HasValue && !Expires && !TooLate;
            internal bool OnTime => InTime && Late == 0;
            internal readonly int? Slack;
            internal readonly string Limit;

            internal PickupTiming(Cargo cargo, int round, int lastRound, int lifetime, int? approach, int? trip)
            {
                LastRound = lastRound;
                LastPickup = Math.Min(lastRound, cargo.SpawnRound + lifetime);
                Pickup = approach.HasValue && approach.Value >= 0 ? round + approach : null;
                Delivery = Pickup.HasValue && trip.HasValue && trip.Value > 0 ? Pickup + trip - 1 : null;
                Late = cargo.Kind == CargoKind.Perishable && Delivery.HasValue
                    ? Math.Max(0, Delivery.Value - cargo.SpawnRound - cargo.Norm) : 0;
                // Waiting one round shifts both pickup and delivery. Keep the strictest deadline.
                int storage = cargo.SpawnRound + lifetime - Pickup.GetValueOrDefault();
                int finish = lastRound - Delivery.GetValueOrDefault();
                int fresh = cargo.Kind == CargoKind.Perishable
                    ? cargo.SpawnRound + cargo.Norm - Delivery.GetValueOrDefault() : int.MaxValue;
                int margin = Math.Min(storage, Math.Min(finish, fresh));
                Slack = Delivery.HasValue && margin >= 0 ? margin : (int?)null;
                Limit = !Slack.HasValue ? null : margin == fresh ? "fresh" : margin == finish ? "finish" : "storage";
            }
        }

        static PickupTiming ForecastPickup(LogisticsGame game, Cargo cargo, int owner,
            List<string> approach, List<string> delivery)
        {
            return new PickupTiming(cargo, game.Round, game.TotalRounds, game.Config.CargoLifetime,
                approach == null ? (int?)null : TravelRounds(game, approach, owner, null),
                delivery == null ? (int?)null : TravelRounds(game, delivery, owner, cargo.Kind));
        }

        static string TimingText(PickupTiming timing)
        {
            if (!timing.Pickup.HasValue) return LocalizationService.Get("magnate.timing.unreachable");
            if (timing.Expires)
                return string.Format(LocalizationService.Get("magnate.timing.expires"), timing.Pickup, timing.LastPickup);
            if (!timing.Delivery.HasValue)
                return string.Format(LocalizationService.Get("magnate.timing.blocked"), timing.Pickup);
            if (timing.TooLate)
                return string.Format(LocalizationService.Get("magnate.timing.end"), timing.Delivery, timing.LastRound);
            string result = string.Format(LocalizationService.Get("magnate.timing.rounds"), timing.Pickup, timing.Delivery);
            if (timing.Slack.HasValue)
            {
                string reason = LocalizationService.Get("magnate.dispatch." + timing.Limit);
                string key = timing.Slack == 0 ? "magnate.dispatch.last" : "magnate.dispatch.slack";
                result += " · " + string.Format(LocalizationService.Get(key), reason, timing.Slack.Value);
            }
            if (timing.Late > 0) result += " · " + string.Format(LocalizationService.Get("magnate.timing.late"), timing.Late);
            return result;
        }

        void AddPickupOptions(Cargo cargo, List<(Truck truck, List<string> path)> options, List<string> delivery)
        {
            var fleet = _game.Trucks.Where(t => t.Owner == _game.CurrentPlayerIndex).ToList();
            var assigned = AssignedPickup(fleet, _game.CurrentPlayerIndex, cargo.Id);
            if (assigned != null)
            {
                var open = Ui.Button(string.Format(LocalizationService.Get("magnate.fleet.assigned"), TruckNumber(assigned)),
                    () => OpenFleetTruck(assigned), ButtonKind.Secondary, 13);
                open.name = "gamepad-assigned-truck";
                _popupBody.Add(Pad(open));
                return;
            }
            var block = Ui.Column();
            block.style.marginTop = 8;
            var rows = Ui.Column();
            var toggle = Ui.Button("", null, ButtonKind.Secondary, 13);
            toggle.name = "gamepad-pickup-options";
            bool expanded = options.Count == 0;
            void Sync()
            {
                toggle.text = (expanded ? "− " : "+ ") + string.Format(LocalizationService.Get("magnate.fleet.available"), options.Count, fleet.Count);
                Ui.Show(rows, expanded);
            }
            toggle.clicked += () => { expanded = !expanded; Sync(); };
            block.Add(toggle);
            block.Add(rows);
            rows.Add(Hint(LocalizationService.Get("magnate.fleet.notice")));
            if (options.Count > 0) rows.Add(Hint(LocalizationService.Get("magnate.timing.notice")));
            foreach (var option in options)
            {
                var candidate = option.truck;
                bool here = option.path.Count == 0;
                var timing = ForecastPickup(_game, cargo, candidate.Owner, option.path, delivery);
                int approach = timing.Pickup.GetValueOrDefault(_game.Round) - _game.Round;
                int toll = _game.RouteTolls(candidate.Owner, option.path);
                string caption = string.Format(LocalizationService.Get("magnate.fleet.truck"), TruckNumber(candidate),
                    Place(_game.Map.LocationName(candidate.Location)));
                if (timing.Pickup.HasValue)
                    caption += "\n" + (here ? LocalizationService.Get(delivery == null ? "magnate.fleet.blocked" : "magnate.fleet.pickup")
                    : string.Format(LocalizationService.Get("magnate.fleet.send"), approach, toll));
                caption += "\n" + TimingText(timing);
                if (timing.InTime)
                {
                    int rounds = timing.Delivery.Value - _game.Round + 1;
                    int value = _game.ValueIfDelivered(cargo, rounds, candidate.Owner);
                    var hub = _game.HubAt(cargo.From);
                    int fee = hub != null && hub.Owner >= 0 && hub.Owner != candidate.Owner ? _game.Config.HubFee : 0;
                    caption += "\n" + MagnateLesson.Estimate(En, value, toll,
                        _game.RouteTolls(candidate.Owner, delivery), fee);
                }
                var pick = Ui.Button(caption, () => AssignCargo(cargo, candidate.Id), ButtonKind.Secondary, 13);
                pick.name = "gamepad-pickup-truck-" + candidate.Id;
                pick.style.height = StyleKeyword.Auto;
                pick.style.minHeight = 50;
                pick.style.unityTextAlign = TextAnchor.MiddleLeft;
                if (!timing.InTime || timing.Late > 0) Ui.Border(pick, 1, Theme.Gold);
                pick.RegisterCallback<FocusInEvent>(_ => _popupScroll.ScrollTo(pick));
                pick.style.marginTop = 5;
                pick.style.whiteSpace = WhiteSpace.Normal;
                Ui.SetEnabled(pick, !here || delivery != null);
                rows.Add(pick);
            }
            foreach (var other in fleet.Where(t => !options.Any(x => x.truck.Id == t.Id)))
            {
                string key = other.Cargo != null ? "loaded" : other.PlannedCargo != null ? "planned" :
                    !IdleTruck(other, other.Owner) ? "moving" : "unreachable";
                var inspect = Ui.Button(string.Format(LocalizationService.Get("magnate.fleet.truck"), TruckNumber(other),
                    LocalizationService.Get("magnate.fleet." + key)) + "  ›", () => OpenFleetTruck(other), ButtonKind.Ghost, 13);
                inspect.name = "gamepad-inspect-truck-" + other.Id;
                inspect.style.whiteSpace = WhiteSpace.Normal;
                rows.Add(inspect);
            }
            Sync();
            _popupBody.Add(Pad(block));
        }

        int TruckNumber(Truck truck) => _game.Trucks.Where(t => t.Owner == truck.Owner).ToList().IndexOf(truck) + 1;

        void AssignCargo(Cargo cargo, int truckId = -1, bool requireOnTime = false)
        {
            if (!HumanTurn || _game.Phase != MagnatePhase.Plan)
            {
                Toast(_game.IsOpeningRound ? LocalizationService.Get("magnate.panel.031")
                    : _game.Phase == MagnatePhase.Build ? LocalizationService.Get("magnate.panel.032") : LocalizationService.Get("magnate.panel.033"));
                _app.Sound.Play(Sfx.Error, 0.5f);
                return;
            }
            if (_game.GetCargo(cargo.Id) != cargo || cargo.Truck >= 0) { _dirty = true; return; }
            var assigned = AssignedPickup(_game.Trucks, _game.CurrentPlayerIndex, cargo.Id);
            if (assigned != null) { OpenFleetTruck(assigned); return; }
            var options = PickupOptions(_game, cargo, _selectedTruck);
            var (truck, toHub) = truckId < 0 ? options.FirstOrDefault() : options.FirstOrDefault(x => x.truck.Id == truckId);
            if (truck == null)
            {
                _popupCargo = cargo.Id;
                _popupKind = "cargoDetail";
                _dirty = true;
                Toast(LocalizationService.Get("magnate.panel.034"));
                _app.Sound.Play(Sfx.Error, 0.5f);
                return;
            }
            if (requireOnTime)
            {
                var delivery = _game.FindRoute(truck.Owner, cargo.From, cargo.To, cargo.Kind);
                bool timely = ForecastPickup(_game, cargo, truck.Owner, toHub, delivery).OnTime;
                bool blocked = timely && _respectCapacity && PlanConflicts(_game, _game.Trucks,
                    new Dictionary<int, Truck> { [truck.Id] = PreviewTrip(truck, cargo, toHub, delivery) },
                    truck.Owner).Count > 0;
                if (!timely || blocked)
                {
                    Toast(LocalizationService.Get(blocked ? "magnate.capacity.changed" : "magnate.dispatch.changed"));
                    _dirty = true;
                    return;
                }
            }
            string error;
            if (truck.Location == cargo.From && _game.FindRoute(truck.Owner, cargo.From, cargo.To, cargo.Kind) == null)
            {
                bool wide = cargo.Kind == CargoKind.Heavy || cargo.Kind == CargoKind.Oversized;
                string destination = Place(_game.Map.LocationName(cargo.To));
                string advice = wide
                    ? (En ? "Check road width and closures." : "Проверьте ширину дорог и перекрытия.")
                    : (En ? "Check missing roads and closures." : "Проверьте недостроенные и перекрытые дороги.");
                Toast(En ? $"No route to {destination}. {advice}" : $"Нет пути до «{destination}». {advice}", 4f);
                _popupCargo = cargo.Id;
                _popupKind = "cargoDetail";
                _dirty = true;
                _app.Sound.Play(Sfx.Error, 0.5f);
                return;
            }
            if (truck.Location == cargo.From)
            {
                error = _game.PlanTruck(truck.Id, cargo.Id, null);
                if (error == null) Toast(En ? $"Truck {TruckNumber(truck)} picks up {QuickCargoTitle(cargo.Kind).ToLowerInvariant()}: {Place(_game.Map.LocationName(cargo.From))} → {Place(_game.Map.LocationName(cargo.To))}." : $"Фура {TruckNumber(truck)} берёт груз ({LogisticsGame.KindTitle(cargo.Kind).ToLowerInvariant()}): {_game.Map.LocationName(cargo.From)} → {_game.Map.LocationName(cargo.To)}.");
            }
            else
            {
                error = _game.PlanTruck(truck.Id, null, cargo.From);
                if (error == null)
                {
                    var estimate = ForecastPickup(_game, cargo, truck.Owner, toHub,
                        _game.FindRoute(truck.Owner, cargo.From, cargo.To, cargo.Kind));
                    Toast(string.Format(LocalizationService.Get("magnate.timing.sent"), TruckNumber(truck),
                        Place(_game.Map.LocationName(cargo.From))) + " " + TimingText(estimate), 4f);
                }
            }
            if (error != null) { Toast(error); _app.Sound.Play(Sfx.Error, 0.5f); return; }
            _app.Sound.Play(Sfx.Card, 0.6f);
            RememberTruckParent();
            _popupCargo = cargo.Id;
            _selectedTruck = truck.Id;
            _popupKind = "truck";
            _popupSection = ContextSection;
            _dirty = true;
        }

        /// <summary>Карточка груза: правило вида, откуда и куда, норма, путь на карте, время, плата, очки, кто повезёт.</summary>
        void FillCargoDetail(Cargo cargo)
        {
            if (cargo == null) { FillCargoList(); return; }
            _popupTitle.text = $"{Place(_game.Map.LocationName(cargo.From))} → {Place(_game.Map.LocationName(cargo.To))}";
            void BackToList()
            {
                _returnToCargoRow = true;
                _popupKind = DetailParent;
                _dirty = true;
            }
            string backText = DetailParent == "truck" ? (En ? "← Truck" : "← К фуре") :
                LocalizationService.Get(DetailParent == "contracts" ? "magnate.panel.007" : "magnate.panel.035");
            var back = MenuSkin.Button(backText, BackToList, ButtonKind.Ghost, 12f);
            back.name = "gamepad-cargo-detail-back";
            Ui.MarkBack(back, BackToList);
            back.style.alignSelf = Align.FlexStart;
            _popupBody.Add(Pad(back));

            var head = Ui.Row();
            head.style.alignItems = Align.Center;
            head.style.marginTop = 4f;
            head.Add(Chip(cargo.Kind, 26f));
            var rule = Ui.Text($"{QuickCargoTitle(cargo.Kind)}. {QuickCargoRule(cargo.Kind)}", 12f, Theme.Text);
            rule.style.whiteSpace = WhiteSpace.Normal;
            rule.style.flexShrink = 1f;
            head.Add(rule);
            _popupBody.Add(Pad(head));

            var lines = new List<string>
            {
                En ? $"From: {Place(_game.Map.LocationName(cargo.From))} · to: {Place(_game.Map.LocationName(cargo.To))}" : $"Откуда: {_game.Map.LocationName(cargo.From)} · куда: {_game.Map.LocationName(cargo.To)}",
                En ? $"Delivery value: {cargo.Value} pts (before reputation multiplier)" : $"Цена при доставке: {cargo.Value} очк. (до множителя репутации)"
            };
            if (cargo.ProductionLeg == 1)
            {
                string output = QuickCargoTitle(cargo.ProductionOutputKind);
                string target = Place(_game.Map.LocationName(cargo.FinalDestination));
                lines.Add(En ? $"Production 1/2: delivery here releases {output} for {target}, starting next round if space is available. Any company may collect it."
                    : $"Цепочка 1/2: доставка сюда создаёт груз «{output}» для «{target}» со следующего раунда при наличии места. Забрать сможет любая компания.");
                if (_game.Config.ProductionBacklog)
                    lines.Add(En ? "If the hub is full, output waits up to two extra rounds, then expires." : "Если хаб заполнен, продукция ждёт до двух дополнительных раундов, затем списывается.");
            }
            else if (cargo.ProductionLeg == 2)
                lines.Add(En ? "Production 2/2: deliver this output to complete the chain." : "Цепочка 2/2: доставьте продукцию, чтобы завершить цепочку.");
            if (_game.Config.DynamicCityDemand && _game.HubAt(cargo.To) == null)
            {
                int level = _game.DistrictDemandLevel(_game.Map.DistrictOf(cargo.To));
                lines.Add(En ? $"Destination district demand: {level}/2." : $"Спрос района получателя: {level}/2.");
            }
            if (cargo.Kind == CargoKind.Perishable)
                lines.Add(En ? $"Deadline: {Mathf.Max(0, cargo.SpawnRound + cargo.Norm - _game.Round)} rounds left, then −{_game.Config.PerishableLatePenalty} per late round" : $"Норма: ещё {Mathf.Max(0, cargo.SpawnRound + cargo.Norm - _game.Round)} р., дальше −{_game.Config.PerishableLatePenalty} за каждый раунд опоздания");
            if (ForContract(cargo)) lines.Add(LocalizationService.Get("magnate.panel.036"));
            List<(Road road, int build, int upgrade)> work = null;
            var delivery = _game.FindRoute(_game.CurrentPlayerIndex, cargo.From, cargo.To, cargo.Kind);
            if (delivery != null)
            {
                _popupPreview = delivery;
                int? journey = TravelRounds(_game, delivery, _game.CurrentPlayerIndex, cargo.Kind);
                lines.Add(string.Format(LocalizationService.Get("magnate.timing.route"), _game.RouteLength(delivery),
                    journey?.ToString() ?? "—", _game.RouteTolls(_game.CurrentPlayerIndex, delivery), _game.RouteRisk(delivery)));
                if (!journey.HasValue) lines.Add(LocalizationService.Get("magnate.timing.unreachable"));
                if (cargo.Kind == CargoKind.Hazard && _game.RouteEntersBribeZone(cargo.From, delivery))
                    lines.Add(En ? $"Route crosses the Centre: pay {_game.Config.HazardBribe} influence or cargo will be confiscated" : $"Путь идёт через Центр: взятка {_game.Config.HazardBribe} влияния, иначе конфискация");
            }
            else
            {
                lines.Add(cargo.Kind == CargoKind.Heavy || cargo.Kind == CargoKind.Oversized
                    ? LocalizationService.Get("magnate.panel.037")
                    : LocalizationService.Get("magnate.panel.038"));
                // Путь всё равно показываем — красным: где он пройдёт и какие дороги мешают (ярче).
                var ideal = ConstructionRoute(_game, cargo.From, cargo.To, cargo.Kind, out int budget);
                bool feasible = ideal != null;
                if (!feasible) ideal = ConstructionRoute(_game, cargo.From, cargo.To, null, out _);
                if (ideal != null && ideal.Count > 0)
                {
                    _popupBlocked = ideal;
                    _popupBlockedKind = cargo.Kind;
                    if (feasible)
                    {
                        work = ConstructionSteps(_game, ideal, cargo.Kind);
                        if (work.Count > 0)
                        {
                            var first = work[0].road;
                            int cost = work[0].build > 0 ? work[0].build : work[0].upgrade;
                            string link = $"{Place(_game.Map.LocationName(first.A))} — {Place(_game.Map.LocationName(first.B))}";
                            string action = work[0].build > 0 ? (En ? "Build" : "Построить") : (En ? "Upgrade" : "Расширить");
                            string free = _game.IsPublic(first.Id) ? (En ? " Travel stays free." : " Проезд останется бесплатным.") : "";
                            lines.Add(En ? $"First step: {action} {link} for {cost} build points.{free}"
                                : $"Первый шаг: {action} {link} за {cost} очк. стройки.{free}");
                            int balance = _game.CurrentPlayer.BuildPoints;
                            int missing = Math.Max(0, budget - balance);
                            lines.Add(En ? $"Red route: {_game.RouteLength(ideal)} segments. Minimum cost: {budget} build points. Available: {balance}. Shortfall: {missing}."
                                : $"Красный маршрут, участков: {_game.RouteLength(ideal)}. Минимум на стройку: {budget} очк. В запасе: {balance}. Не хватает: {missing}.");
                            if (_game.IsOpeningRound && work.Any(w => w.upgrade > 0))
                                lines.Add(En ? "Highway upgrades unlock after the opening round." : "Расширение до магистрали доступно после стартового раунда.");
                        }
                    }
                    else
                    {
                        lines.Add(En ? "Construction alone cannot open the red route right now. Check closures and rival roads."
                            : "Сейчас одной стройки недостаточно. Проверьте закрытые участки и дороги соперников на красном пути.");
                    }
                }
            }
            foreach (var line in lines)
            {
                var label = Hint("• " + line);
                label.style.color = Theme.Text;
                label.style.marginTop = 4f;
                _popupBody.Add(Pad(label));
            }

            if (work != null && work.Count > 0) AddConstructionSteps(cargo.Id, work);
            else _inspectedLink = _planCargo = null;
            var options = PickupOptions(_game, cargo, _selectedTruck);
            var (truck, toHub) = options.FirstOrDefault();
            if (truck != null && delivery == null)
            {
                // Довезти пока нельзя (крупногабарит и тяжеловес — только по широким дорогам), но доехать до хаба
                // пустой фурой можно: пока она едет, достройте широкий путь.
                bool here = truck.Location == cargo.From;
                var timing = ForecastPickup(_game, cargo, truck.Owner, toHub, null);
                var info = Hint(string.Format(LocalizationService.Get("magnate.timing.truck"), TruckNumber(truck)) +
                    "\n" + TimingText(timing));
                info.style.color = Theme.Gold;
                info.style.marginTop = 8f;
                _popupBody.Add(Pad(info));
                if (!here)
                {
                    var go = Ui.Button(En ? $"Send Truck {TruckNumber(truck)} to Hub" : $"Отправить фуру {TruckNumber(truck)} к хабу", () => AssignCargo(cargo), ButtonKind.Primary, 13f);
                    go.style.marginTop = 8f;
                    go.style.alignSelf = Align.FlexStart;
                    _popupBody.Add(Pad(go));
                }
            }
            else if (truck != null && delivery != null)
            {
                var timing = ForecastPickup(_game, cargo, truck.Owner, toHub, delivery);
                string who = string.Format(LocalizationService.Get("magnate.timing.truck"), TruckNumber(truck)) +
                    "\n" + TimingText(timing);
                if (timing.InTime)
                {
                    int rounds = timing.Delivery.Value - _game.Round + 1;
                    int value = _game.ValueIfDelivered(cargo, rounds, truck.Owner);
                    var hub = _game.HubAt(cargo.From);
                    int fee = hub != null && hub.Owner >= 0 && hub.Owner != truck.Owner ? _game.Config.HubFee : 0;
                    who += "\n" + MagnateLesson.Estimate(En, value, _game.RouteTolls(truck.Owner, toHub),
                        _game.RouteTolls(truck.Owner, delivery), fee);
                }
                var info = Hint(who);
                info.style.color = Theme.Gold;
                info.style.marginTop = 8f;
                _popupBody.Add(Pad(info));
                var take = Ui.Button(truck.Location == cargo.From ? (En ? $"Pick Up with Truck {TruckNumber(truck)}" : $"Взять фурой {TruckNumber(truck)}") : (En ? $"Send Truck {TruckNumber(truck)} to Hub" : $"Отправить фуру {TruckNumber(truck)} к хабу"),
                    () => AssignCargo(cargo), ButtonKind.Primary, 13f);
                take.style.marginTop = 8f;
                take.style.alignSelf = Align.FlexStart;
                if (_coachTarget == "cargo") Highlight(take);
                _popupBody.Add(Pad(take));
            }
            else if (_game.Phase == MagnatePhase.Build && HumanTurn)
                _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.panel.039"))));
            if (HumanTurn && _game.Phase == MagnatePhase.Plan)
                AddPickupOptions(cargo, options, delivery);
        }

        // ---------------------------------------------------------------- Фура

        void AddItinerary(Truck truck, List<int> legs)
        {
            if (legs.Count == 0) return;
            var section = Ui.Column();
            var stops = Ui.Column();
            bool expanded = false;
            var toggle = MenuSkin.Button("", null, ButtonKind.Secondary, 13);
            toggle.name = "gamepad-truck-itinerary";
            toggle.style.marginTop = 6;
            void Reveal()
            {
                toggle.text = (expanded ? "− " : "+ ") +
                    (En ? $"Itinerary · rounds {legs[legs.Count - 1]}" : $"Путь по раундам · всего {legs[legs.Count - 1]}");
                Ui.Show(stops, expanded);
            }
            toggle.clicked += () => { expanded = !expanded; Reveal(); };
            section.Add(toggle);
            section.Add(stops);
            string from = truck.Location;
            int last = -1;
            for (int i = 0; i < legs.Count; i++)
            {
                var road = _game.Map.GetRoad(truck.Route[i]);
                if (road == null || !road.Connects(from)) return;
                int round = _game.Round + legs[i] - 1;
                if (round != last)
                {
                    last = round;
                    string label = string.Format(LocalizationService.Get("magnate.journal.round"), round);
                    if (round > _game.TotalRounds) label += En ? " · after the match" : " · после конца партии";
                    var heading = ReportText(label, Theme.Gold, 13, true);
                    heading.style.marginTop = 5;
                    stops.Add(heading);
                }
                string to = road.OtherEnd(from);
                int cost = _game.StepCost(road, truck.Owner);
                int toll = _game.RouteTolls(truck.Owner, new[] { road.Id });
                string route = Place(_game.Map.LocationName(from)) + " → " + Place(_game.Map.LocationName(to));
                string info = En ? $"Movement points {cost} · toll {toll}" : $"Очки хода {cost} · плата {toll}";
                var line = MenuSkin.Card(6);
                line.style.backgroundColor = MenuSkin.Inset;
                line.style.marginTop = 3;
                line.Add(ReportText(route, Theme.Text, 13, true));
                line.Add(ReportText(info, MenuSkin.Muted, 12));
                stops.Add(line);
                from = to;
            }
            Reveal();
            _popupBody.Add(Pad(section));
        }

        void FillTruck(Truck truck)
        {
            if (truck == null) { ClosePopup(false); return; }
            AddFleetBack(truck);
            int number = TruckNumber(truck);
            var cargo = _game.GetCargo(truck.Cargo);
            var planned = _game.GetCargo(truck.PlannedCargo);
            var kind = cargo?.Kind ?? planned?.Kind;
            _popupTitle.text = En ? $"Truck {number} · {Place(_game.Map.LocationName(truck.Location))} · speed {_game.SpeedOf(kind)}" : $"Фура {number} · {_game.Map.LocationName(truck.Location)} · скорость {_game.SpeedOf(kind)}";
            var legs = new List<int>();
            int? duration = TravelRounds(_game, truck.Route, truck.Owner, kind, legs);
            bool inTime = duration.HasValue && duration.Value > 0 && _game.Round + duration.Value - 1 <= _game.TotalRounds;
            string status = cargo != null
                ? (En ? $"Delivering {QuickCargoTitle(cargo.Kind).ToLowerInvariant()}: {Place(_game.Map.LocationName(cargo.From))} → {Place(_game.Map.LocationName(cargo.To))} " : $"Везёт ({LogisticsGame.KindTitle(cargo.Kind).ToLowerInvariant()}): {_game.Map.LocationName(cargo.From)} → {_game.Map.LocationName(cargo.To)} ") +
                  (inTime ? string.Format(LocalizationService.Get("magnate.arrival.reward"),
                      _game.ValueIfDelivered(cargo, duration.Value, truck.Owner)) : "") +
                  (cargo.Kind == CargoKind.Valuable ? (cargo.Escorted ? (En ? " · escorted" : " · с охраной") : (En ? " · unescorted!" : " · без охраны!")) : "")
                : planned != null ? (En ? $"Picking up {QuickCargoTitle(planned.Kind).ToLowerInvariant()}: {Place(_game.Map.LocationName(planned.From))} → {Place(_game.Map.LocationName(planned.To))}" : $"Берёт ({LogisticsGame.KindTitle(planned.Kind).ToLowerInvariant()}): {_game.Map.LocationName(planned.From)} → {_game.Map.LocationName(planned.To)}")
                : truck.Target != null ? (En ? $"Empty → {Place(_game.Map.LocationName(truck.Target))}" : $"Пустая → {_game.Map.LocationName(truck.Target)}")
                : LocalizationService.Get("magnate.panel.040");
            var summary = MenuSkin.Card(9);
            summary.style.backgroundColor = MenuSkin.Inset;
            var identity = Ui.Row();
            identity.style.alignItems = Align.Center;
            if (kind.HasValue) identity.Add(Chip(kind.Value, 34));
            identity.Add(ReportText(status, Theme.Text, 14, true));
            summary.Add(identity);
            _popupBody.Add(Pad(summary));
            if (truck.Route.Count > 0)
            {
                bool center = kind == CargoKind.Hazard && _game.RouteEntersBribeZone(truck.Location, truck.Route);
                string routeInfo = string.Format(LocalizationService.Get("magnate.arrival.summary"),
                    _game.RouteLength(truck.Route), _game.RouteTolls(truck.Owner, truck.Route), _game.RouteRisk(truck.Route));
                if (center) routeInfo += " " + string.Format(LocalizationService.Get("magnate.detour.center"), _game.Config.HazardBribe);
                summary.Add(Hint(routeInfo));
                var arrival = Ui.Text(ArrivalNote(duration), 13, inTime ? Theme.Text : Theme.Gold, true);
                arrival.style.whiteSpace = WhiteSpace.Normal;
                summary.Add(arrival);
                AddItinerary(truck, legs);
            }
            else if (truck.Target != null && truck.Target != truck.Location)
                _popupBody.Add(Pad(Hint(ArrivalNote(null))));
            if (HumanTurn && truck.Route.Count > 0) AddDetour(truck);
            if (IdleTruck(truck, _game.CurrentPlayerIndex))
            {
                var waiting = _game.WaitingAt(truck.Location).ToList();
                var caption = Ui.Text(waiting.Count > 0 ? LocalizationService.Get("magnate.panel.041") : LocalizationService.Get("magnate.panel.042"), 13f, Theme.TextDim, true);
                caption.style.marginTop = 8f;
                _popupBody.Add(Pad(caption));
                foreach (var item in waiting)
                {
                    var path = _game.FindRoute(truck.Owner, truck.Location, item.To, item.Kind);
                    var journey = path == null ? null : TravelRounds(_game, path, truck.Owner, item.Kind);
                    var row = CargoRow(item, false, journey.HasValue, forecast: journey.HasValue ? ArrivalNote(journey) : null);
                    bool wide = item.Kind == CargoKind.Heavy || item.Kind == CargoKind.Oversized;
                    var reserved = AssignedPickup(_game.Trucks, truck.Owner, item.Id);
                    string action = reserved != null ? string.Format(LocalizationService.Get("magnate.fleet.assigned"), TruckNumber(reserved))
                        : journey.HasValue ? (En ? $"Pick up · {journey} rd." : $"Взять · {journey} р.")
                        : LocalizationService.Get(wide ? "magnate.panel.043" : "magnate.panel.044");
                    var takeButton = MenuSkin.Button(action, () =>
                    {
                        if (_popupKind != "truck" || _selectedTruck != truck.Id || !_popupBody.Contains(row) ||
                            !HumanTurn || !IdleTruck(truck, _game.CurrentPlayerIndex)) return;
                        var error = _game.PlanTruck(truck.Id, item.Id, null);
                        if (error != null) { Toast(error); _app.Sound.Play(Sfx.Error, 0.5f); }
                        else _app.Sound.Play(Sfx.Card, 0.6f);
                    }, ButtonKind.Secondary, 12f);
                    takeButton.name = "gamepad-truck-pick-" + item.Id;
                    Ui.SetEnabled(takeButton, journey.HasValue && reserved == null);
                    takeButton.style.marginLeft = 6f;
                    takeButton.style.flexShrink = 0f;
                    takeButton.RegisterCallback<ClickEvent>(e => e.StopPropagation());
                    if (_coachTarget == "cargo") Highlight(takeButton);
                    row.Add(takeButton);
                    _popupBody.Add(Pad(row));
                }
                _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.panel.045") +
                                        LocalizationService.Get("magnate.panel.046"))));
            }
            if (truck.Cargo == null && !IdleTruck(truck, _game.CurrentPlayerIndex))
            {
                _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.fleet.clear_first"))));
                Button clear = null;
                clear = MenuSkin.Button(LocalizationService.Get("magnate.panel.047"), () =>
                {
                    if (_popupKind == "truck" && _selectedTruck == truck.Id && _popupBody.Contains(clear) &&
                        HumanTurn && truck.Cargo == null && !IdleTruck(truck, truck.Owner)) _game.ClearTruck(truck.Id);
                }, ButtonKind.Ghost, 12f);
                clear.name = "gamepad-truck-clear";
                clear.style.marginTop = 8f;
                clear.style.alignSelf = Align.FlexStart;
                _popupBody.Add(Pad(clear));
            }
        }

        // ---------------------------------------------------------------- Заказы, правила, журнал

        /// <summary>Панель «Игроки»: все компании — очки, репутация, влияние, стройка, фуры, дороги и хабы; чей ход — в рамке.</summary>
        static string ReputationName(ReputationLevel rank)
        {
            if (!En) return LogisticsGame.LevelTitle(rank);
            switch (rank)
            {
                case ReputationLevel.Novice: return "Novice";
                case ReputationLevel.Amateur: return "Amateur";
                case ReputationLevel.Professional: return "Professional";
                case ReputationLevel.Master: return "Master";
                default: return "Legendary";
            }
        }

        void FillPlayers()
        {
            _popupTitle.text = LocalizationService.Get("magnate.panel.002");
            foreach (var p in _game.Players.OrderByDescending(x => x.Score).ThenBy(x => x.Index))
            {
                var color = Palette.PlayerColor(p.Index);
                bool current = p.Index == _game.CurrentPlayerIndex && _game.Phase != MagnatePhase.GameOver;
                var card = MenuSkin.Card(10);
                card.style.marginLeft = 14;
                card.style.marginRight = 14;
                card.style.marginBottom = 8;
                card.style.backgroundColor = current ? MenuSkin.Blue : MenuSkin.Inset;
                Ui.Border(card, current ? 2f : 1f, current ? color : Theme.Line);
                card.style.borderLeftWidth = 5f;
                card.style.borderLeftColor = color;

                var head = Ui.Row();
                head.style.alignItems = Align.Center;
                var portrait = CompanyPortrait(p, 40);
                if (portrait != null) head.Add(portrait);
                int turn = _game.TurnOrder.ToList().IndexOf(p.Index) + 1;
                var name = Ui.Text(p.Name + (p.IsBot ? LocalizationService.Get("magnate.panel.048") : "") + (current ? LocalizationService.Get("magnate.panel.049") : En ? $" · turn {turn}" : $" · ход {turn}-й"), 15f, Theme.Text, true);
                name.style.flexGrow = 1f;
                name.style.flexShrink = 1f;
                name.style.whiteSpace = WhiteSpace.Normal;
                name.enableRichText = false;
                head.Add(name);
                head.Add(Ui.Number(p.Score.ToString(), 22f, Theme.Text, true));
                card.Add(head);

                var stars = Ui.Text(En ? $"{new string('★', (int)p.Level + 1)} {ReputationName(p.Level)} · reputation {p.Reputation} · delivery score ×{LogisticsGame.LevelMultiplier(p.Level):0.##}" : $"{new string('★', (int)p.Level + 1)} {LogisticsGame.LevelTitle(p.Level)} · репутация {p.Reputation} · очки за доставку ×{LogisticsGame.LevelMultiplier(p.Level):0.##}",
                    12f, Theme.Gold);
                stars.style.whiteSpace = WhiteSpace.Normal;
                stars.style.marginTop = 2f;
                card.Add(stars);

                int trucks = _game.Trucks.Count(t => t.Owner == p.Index);
                int roads = _game.Map.Roads.Count(r => _game.Board.GetRoadOwner(r.Id) == p.Index);
                int hubs = _game.Hubs.Count(h => h.Owner == p.Index);
                var stats = Ui.Text(En ? $"Influence {p.Influence} · construction {p.BuildPoints} · trucks {trucks} · roads {roads} · hubs {hubs}" : $"Влияние {p.Influence} · стройка {p.BuildPoints} · фур {trucks} · дорог {roads} · хабов {hubs}", 12f, Theme.TextDim);
                stats.style.whiteSpace = WhiteSpace.Normal;
                stats.style.marginTop = 4f;
                card.Add(stats);
                card.Add(Hint(string.Format(LocalizationService.Get("magnate.fleet.performance"),
                    p.Delivered, p.ContractsWon, p.Jams, p.TollIn, p.TollOut)));
                if (current && HumanTurn && _game.Phase == MagnatePhase.Plan)
                {
                    foreach (var vehicle in _game.Trucks.Where(t => t.Owner == p.Index))
                    {
                        string state = vehicle.Cargo != null ? "loaded" : vehicle.PlannedCargo != null ? "planned" :
                            IdleTruck(vehicle, p.Index) ? "idle" : "moving";
                        var inspect = Ui.Button(string.Format(LocalizationService.Get("magnate.fleet.truck"), TruckNumber(vehicle),
                            LocalizationService.Get("magnate.fleet." + state)) + "  ›", () => OpenFleetTruck(vehicle), ButtonKind.Ghost, 13);
                        inspect.name = "gamepad-company-truck-" + vehicle.Id;
                        card.Add(inspect);
                    }
                }
                _popupBody.Add(card);
            }
        }

        internal static List<(Road road, int build, int upgrade)> ConstructionSteps(
            LogisticsGame game, IEnumerable<string> route, CargoKind kind)
        {
            var steps = new List<(Road, int, int)>();
            foreach (string id in route)
            {
                var road = game.Map.GetRoad(id);
                int? price = game.RoutePreparationCost(game.CurrentPlayerIndex, road, kind);
                if (!price.HasValue || price.Value == 0) continue;
                int build = game.IsBuilt(id) ? 0 : game.BuildCost(road);
                steps.Add((road, build, price.Value - build));
            }
            return steps;
        }

        // One quote covers just the next action on a link. A new road that needs widening
        // must be quoted again after it has been built.
        internal readonly struct LinkQuote
        {
            internal readonly int Player, Round, Cost, Balance;
            internal readonly string Id;
            internal readonly bool Upgrade;
            internal LinkQuote(LogisticsGame game, Road road)
            {
                Player = game.CurrentPlayerIndex;
                Round = game.Round;
                Id = road.Id;
                Upgrade = game.IsBuilt(Id);
                Cost = Upgrade ? game.UpgradeCost(road) : game.BuildCost(road);
                Balance = game.CurrentPlayer.BuildPoints;
            }

            internal bool Valid(LogisticsGame game)
            {
                if (game.Phase != MagnatePhase.Build || Player != game.CurrentPlayerIndex ||
                    Round != game.Round || Balance != game.CurrentPlayer.BuildPoints ||
                    string.IsNullOrEmpty(Id) || Upgrade != game.IsBuilt(Id)) return false;
                var road = game.Map.GetRoad(Id);
                return road != null && game.Board.IsRoadOpen(Id) && !game.IsClosed(Id) && game.GetRoadConstructionBlocker(road) == null &&
                    Cost == (Upgrade ? game.UpgradeCost(road) : game.BuildCost(road));
            }
        }

        internal static bool StillNeeded(LogisticsGame game, Cargo cargo, LinkQuote quote)
        {
            if (cargo == null || cargo.Truck >= 0 || !quote.Valid(game)) return false;
            if (game.FindRoute(quote.Player, cargo.From, cargo.To, cargo.Kind) != null) return false;
            var route = ConstructionRoute(game, cargo.From, cargo.To, cargo.Kind, out _);
            return route != null && ConstructionSteps(game, route, cargo.Kind)
                .Any(s => s.road.Id == quote.Id && (s.build > 0 ? s.build : s.upgrade) == quote.Cost);
        }

        // A single action opens a route exactly when it joins two previously separate
        // road networks. Narrow and wide freight may have different networks.
        internal static List<Cargo> NewlyConnectedCargo(LogisticsGame game, LinkQuote quote,
            IEnumerable<Cargo> waiting)
        {
            var result = new List<Cargo>();
            if (!quote.Valid(game)) return result;
            var road = game.Map.GetRoad(quote.Id);
            HashSet<string> Reach(string origin, CargoKind kind)
            {
                var visited = new HashSet<string> { origin };
                var queue = new Queue<string>();
                queue.Enqueue(origin);
                while (queue.Count > 0)
                {
                    string at = queue.Dequeue();
                    foreach (var link in game.Map.RoadsAt(at))
                    {
                        if (!game.Allowed(link, kind)) continue;
                        string next = link.OtherEnd(at);
                        if (visited.Add(next)) queue.Enqueue(next);
                    }
                }
                return visited;
            }
            var candidates = waiting.Where(c => c != null && c.Truck < 0 &&
                c.From != null && c.To != null && c.From != c.To);
            foreach (var group in candidates.GroupBy(c =>
                c.Kind == CargoKind.Heavy || c.Kind == CargoKind.Oversized))
            {
                var kind = group.Key ? CargoKind.Heavy : CargoKind.Regular;
                // Skip an already passable road, a storm closure or a build that still
                // needs a separate widening action before the cargo can pass.
                if (game.Allowed(road, kind) ||
                    game.RoutePreparationCost(quote.Player, road, kind) != quote.Cost) continue;
                var a = Reach(road.A, kind);
                if (a.Contains(road.B)) continue;
                var b = Reach(road.B, kind);
                foreach (var cargo in group)
                    if ((a.Contains(cargo.From) && b.Contains(cargo.To)) ||
                        (b.Contains(cargo.From) && a.Contains(cargo.To))) result.Add(cargo);
            }
            return result.OrderBy(c => CargoPriority(c, game.Round)).ThenByDescending(c => c.Value)
                .ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        }

        void AddLinkImpact(VisualElement parent, string cargoId, LinkQuote quote)
        {
            var affected = NewlyConnectedCargo(_game, quote,
                _game.AllCargo.Where(c => _game.HubAt(c.From) != null));
            bool opensSelected = affected.Any(c => c.Id == cargoId);
            var outcome = Ui.Text(LocalizationService.Get(opensSelected
                ? "magnate.impact.ready" : "magnate.impact.partial"), 13,
                opensSelected ? GameColors.Success : Theme.Gold, true);
            outcome.style.whiteSpace = WhiteSpace.Normal;
            outcome.style.marginTop = 6;
            parent.Add(outcome);
            var other = affected.Where(c => c.Id != cargoId).ToList();
            if (other.Count == 0) return;
            parent.Add(Hint(string.Format(LocalizationService.Get("magnate.impact.others"), other.Count)));
            var list = Ui.Column();
            int visible = Math.Min(3, other.Count);
            void Show(int count)
            {
                list.Clear();
                for (int i = 0; i < count; i++)
                {
                    var item = other[i];
                    string route = Place(_game.Map.LocationName(item.From)) + " → " +
                        Place(_game.Map.LocationName(item.To));
                    var label = Ui.Text(string.Format(LocalizationService.Get("magnate.impact.row"),
                        QuickCargoTitle(item.Kind), route, item.Value), 12,
                        Urgent(item) ? Theme.Gold : Theme.TextDim);
                    label.style.whiteSpace = WhiteSpace.Normal;
                    list.Add(label);
                }
            }
            Show(visible);
            parent.Add(list);
            if (other.Count > visible)
            {
                bool expanded = false;
                Button more = null;
                more = Ui.Button(LocalizationService.Get("magnate.impact.more"), () =>
                {
                    expanded = !expanded;
                    Show(expanded ? other.Count : visible);
                    more.text = LocalizationService.Get(expanded ? "magnate.impact.less" : "magnate.impact.more");
                }, ButtonKind.Ghost, 12);
                more.name = "gamepad-route-impact-" + quote.Id;
                parent.Add(more);
            }
        }

        internal enum LinkOrder { Reach, Cost, Urgent }

        internal readonly struct LinkImpact
        {
            internal readonly LinkQuote Quote;
            internal readonly int Position, Count, UrgentCount, Value;
            internal readonly bool Available, OpensSelected;

            internal LinkImpact(LinkQuote quote, int position, bool available, string selected,
                IEnumerable<Cargo> affected, int round)
            {
                Quote = quote;
                Position = position;
                Available = available;
                Count = UrgentCount = Value = 0;
                OpensSelected = false;
                if (!available) return;
                foreach (var cargo in affected)
                {
                    Count++;
                    Value += cargo.Value;
                    if (cargo.Id == selected) OpensSelected = true;
                    if (CargoPriority(cargo, round) <= 1) UrgentCount++;
                }
            }
        }

        // Compare one action at a time against the same board. Never sum two rows:
        // two different links may unlock the very same delivery.
        internal static List<LinkImpact> CompareLinks(LogisticsGame game, IEnumerable<Road> links,
            string selected, IEnumerable<Cargo> waiting)
        {
            var candidates = waiting.Where(c => c != null && c.Truck < 0).ToList();
            var result = new List<LinkImpact>();
            var seen = new HashSet<string>();
            foreach (var road in links)
            {
                if (road == null || !seen.Add(road.Id)) continue;
                var quote = new LinkQuote(game, road);
                bool allowed = quote.Valid(game);
                var affected = allowed ? NewlyConnectedCargo(game, quote, candidates) : null;
                result.Add(new LinkImpact(quote, result.Count + 1, allowed, selected, affected, game.Round));
            }
            return result;
        }

        internal static IEnumerable<LinkImpact> RankLinks(IEnumerable<LinkImpact> links, LinkOrder order)
        {
            var ranked = links.OrderByDescending(item => item.Available);
            if (order == LinkOrder.Cost) ranked = ranked.ThenBy(item => item.Quote.Cost);
            if (order == LinkOrder.Urgent) ranked = ranked.ThenByDescending(item => item.UrgentCount);
            return ranked.ThenByDescending(item => item.Count)
                .ThenByDescending(item => item.OpensSelected)
                .ThenBy(item => item.Quote.Cost)
                .ThenBy(item => item.Position);
        }

        void AddConstructionSteps(string cargoId, List<(Road road, int build, int upgrade)> work)
        {
            if (_inspectedLink != null && !work.Any(w => w.road.Id == _inspectedLink)) _inspectedLink = null;
            var group = Ui.Column();
            var toggle = Ui.Button("", null, ButtonKind.Secondary, 13);
            toggle.name = "gamepad-route-plan";
            var details = Ui.Column();
            details.Add(Hint(En ? "Select a road to highlight it on the map. Select it again to clear."
                : "Выберите участок, чтобы подсветить его на карте. Повторное нажатие снимет выделение."));
            var buttons = new List<(Button button, string id, string label)>();
            var action = Ui.Column();
            void Inspect()
            {
                action.Clear();
                if (_inspectedLink == null || !HumanTurn || _game.Phase != MagnatePhase.Build) return;
                var road = _game.Map.GetRoad(_inspectedLink);
                if (road == null) return;
                var quote = new LinkQuote(_game, road);
                string link = Place(_game.Map.LocationName(road.A)) + " — " + Place(_game.Map.LocationName(road.B));
                var blocker = _game.GetRoadConstructionBlocker(road);
                if (!quote.Valid(_game))
                {
                    action.Add(Hint(blocker == null ? LocalizationService.Get("magnate.link.closed")
                        : LocalizationService.TranslateGameError(blocker)));
                    return;
                }
                string format = LocalizationService.Get(quote.Upgrade ? "magnate.link.upgrade" : "magnate.link.build");
                action.Add(Hint(string.Format(format, link, quote.Cost, quote.Balance, quote.Balance - quote.Cost)));
                if (_game.IsPublic(quote.Id)) action.Add(Hint(LocalizationService.Get("magnate.link.free")));
                AddLinkImpact(action, cargoId, quote);
                bool submitted = false;
                Button confirm = null;
                confirm = Ui.Button(LocalizationService.Get("magnate.link.confirm"), () =>
                {
                    if (submitted || !action.Contains(confirm) || !HumanTurn || _popupKind != "cargoDetail" || _popupCargo != cargoId ||
                        _planCargo != cargoId || _inspectedLink != quote.Id || !_popupBody.Contains(action)) return;
                    submitted = true;
                    if (!StillNeeded(_game, _game.GetCargo(cargoId), quote))
                        Toast(LocalizationService.Get("magnate.link.changed"));
                    else
                    {
                        var error = _game.BuildOrUpgrade(quote.Id);
                        if (error == null)
                        {
                            _app.Sound.Play(Sfx.Clack, .8f);
                            Toast(string.Format(LocalizationService.Get("magnate.link.done"), link, _game.CurrentPlayer.BuildPoints));
                        }
                        else Toast(LocalizationService.TranslateGameError(error));
                    }
                    _inspectedLink = null;
                    _dirty = true;
                }, ButtonKind.Primary, 13);
                confirm.name = "gamepad-route-confirm-" + quote.Id;
                confirm.style.whiteSpace = WhiteSpace.Normal;
                confirm.style.marginTop = 4;
                action.Add(confirm);
            }
            var comparison = Ui.Column();
            var choices = Ui.Row();
            choices.style.flexWrap = Wrap.Wrap;
            var rows = Ui.Column();
            var rankedButtons = new List<(Button button, string id, string label)>();
            var orderButtons = new List<(Button button, LinkOrder order)>();
            List<LinkImpact> impacts = null;
            bool comparing = false;
            LinkOrder order = LinkOrder.Reach;
            Button compare = null;
            void Update()
            {
                bool expanded = _planCargo == cargoId;
                toggle.text = (expanded ? "− " : "+ ") + (En ? $"Construction plan ({work.Count})" : $"План стройки ({work.Count})");
                Ui.Show(details, expanded);
                Inspect();
                foreach (var item in buttons)
                {
                    Ui.Show(item.button, !comparing);
                    item.button.text = (item.id == _inspectedLink ? "✓ " : "") + item.label;
                }
                if (compare == null) return;
                compare.text = LocalizationService.Get(comparing ? "magnate.compare.route" : "magnate.compare.show");
                Ui.Show(comparison, comparing);
                foreach (var item in rankedButtons)
                    item.button.text = (item.id == _inspectedLink ? "✓ " : "") + item.label;
            }
            void Repaint()
            {
                Update();
                RefreshHighlights();
                _map.Repaint();
            }
            toggle.clicked += () =>
            {
                _planCargo = _planCargo == cargoId ? null : cargoId;
                _inspectedLink = null;
                Repaint();
            };
            void SelectLink(string id)
            {
                if (!_popupBody.Contains(group) || _popupCargo != cargoId || _planCargo != cargoId) return;
                _inspectedLink = _inspectedLink == id ? null : id;
                Repaint();
                if (_inspectedLink == id && action.childCount > 0)
                    action.schedule.Execute(() =>
                    {
                        if (action.panel != null && _popupBody.Contains(action) && _inspectedLink == id)
                            _popupScroll.ScrollTo(action[0]);
                    });
            }
            void SortLinks(LinkOrder next)
            {
                order = next;
                if (impacts == null)
                    impacts = CompareLinks(_game, work.Select(w => w.road), cargoId,
                        _game.AllCargo.Where(c => _game.HubAt(c.From) != null));
                rows.Clear();
                rankedButtons.Clear();
                foreach (var pair in orderButtons)
                    Ui.Border(pair.button, 2, order == pair.order ? Theme.Gold : Theme.Line);
                foreach (var item in RankLinks(impacts, order))
                {
                    var quote = item.Quote;
                    var road = _game.Map.GetRoad(quote.Id);
                    string name = Place(_game.Map.LocationName(road.A)) + " — " + Place(_game.Map.LocationName(road.B));
                    string title = string.Format(LocalizationService.Get(quote.Upgrade
                        ? "magnate.compare.upgrade" : "magnate.compare.build"), item.Position, name, quote.Cost);
                    if (item.Available)
                    {
                        title += "\n" + string.Format(LocalizationService.Get("magnate.compare.result"),
                            item.Count, item.UrgentCount, item.Value);
                        if (item.OpensSelected) title += "\n" + LocalizationService.Get("magnate.compare.selected");
                    }
                    else title += "\n" + LocalizationService.Get("magnate.compare.locked");
                    var option = Ui.Button(title, () => SelectLink(quote.Id), ButtonKind.Secondary, 13);
                    option.name = "gamepad-route-compare-" + quote.Id;
                    option.style.whiteSpace = WhiteSpace.Normal;
                    option.style.height = StyleKeyword.Auto;
                    option.style.minHeight = 48;
                    option.style.marginTop = 4;
                    option.style.unityTextAlign = TextAnchor.MiddleLeft;
                    option.RegisterCallback<FocusInEvent>(_ => _popupScroll.ScrollTo(option));
                    rows.Add(option);
                    rankedButtons.Add((option, quote.Id, title));
                }
                Repaint();
            }
            if (work.Count > 1 && HumanTurn && _game.Phase == MagnatePhase.Build)
            {
                compare = Ui.Button("", () =>
                {
                    comparing = !comparing;
                    if (comparing) SortLinks(order);
                    else Repaint();
                }, ButtonKind.Secondary, 13);
                compare.name = "gamepad-compare-links";
                details.Add(compare);
                comparison.Add(Hint(LocalizationService.Get("magnate.compare.help")));
                foreach (LinkOrder sort in Enum.GetValues(typeof(LinkOrder)))
                {
                    string key = sort.ToString().ToLowerInvariant();
                    var chip = Ui.Button(LocalizationService.Get("magnate.compare." + key),
                        () => SortLinks(sort), ButtonKind.Secondary, 12);
                    chip.name = "gamepad-compare-sort-" + key;
                    chip.style.marginRight = chip.style.marginTop = 4;
                    choices.Add(chip);
                    orderButtons.Add((chip, sort));
                }
                comparison.Add(choices);
                comparison.Add(rows);
                details.Add(comparison);
            }
            foreach (var step in work)
            {
                var road = step.road;
                string label = $"{buttons.Count + 1}. {Place(_game.Map.LocationName(road.A))} — {Place(_game.Map.LocationName(road.B))}";
                var costs = new List<string>();
                if (step.build > 0) costs.Add((En ? "Build " : "Постройка ") + step.build);
                if (step.upgrade > 0) costs.Add((En ? "Upgrade " : "Расширение ") + step.upgrade);
                label += "\n" + string.Join(" + ", costs);
                if (_game.IsPublic(road.Id)) label += En ? " · toll-free" : " · без платы за проезд";
                var button = Ui.Button("", () => SelectLink(road.Id), ButtonKind.Secondary, 13);
                button.style.height = StyleKeyword.Auto;
                button.style.minHeight = 44;
                button.name = "gamepad-route-link-" + road.Id;
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
                button.style.marginTop = 4;
                buttons.Add((button, road.Id, label));
                details.Add(button);
            }
            details.Add(action);
            group.Add(toggle);
            group.Add(details);
            Update();
            _popupBody.Add(Pad(group));
        }

        internal static bool MatchesOrder(LogisticsContract order, int player, Cargo item) =>
            order.OpenFor(player) && item.Truck < 0 && (!order.Kind.HasValue || item.Kind == order.Kind);

        void AddOrderCargo(VisualElement card, LogisticsContract order)
        {
            int player = _game.CurrentPlayerIndex;
            if (!ShowOrder(order, player, _game.Round, OrderScope.Available)) return;
            var waiting = _game.AllCargo.Where(c => MatchesOrder(order, player, c) && _game.HubAt(c.From) != null).ToList();
            int left = Math.Max(0, order.Needed - order.Progress[player]);
            int rounds = Math.Max(0, order.EndRound - _game.Round + 1);
            card.Add(Hint(En ? $"Deliveries left: {left} · rounds including this one: {rounds}"
                : $"Осталось доставок: {left} · раундов с учётом текущего: {rounds}"));
            if (waiting.Count == 0)
            {
                card.Add(Hint(En ? "No matching cargo waiting at hubs." : "На хабах пока нет подходящих грузов."));
                return;
            }
            bool expanded = _expandedOrder == order.Id;
            var toggle = Ui.Button((expanded ? "− " : "+ ") +
                (En ? $"Matching cargo ({waiting.Count})" : $"Подходящие грузы ({waiting.Count})"), () =>
            {
                if (_popupKind != "contracts" || !_popupBody.Contains(card)) return;
                _expandedOrder = expanded ? null : order.Id;
                if (_gamepadFocusActive) _orderFocus = "gamepad-order-" + order.Id;
                _dirty = true;
            }, ButtonKind.Secondary, 13);
            toggle.name = "gamepad-order-" + order.Id;
            toggle.style.marginTop = 6;
            card.Add(toggle);
            if (!expanded) return;
            bool building = HumanTurn && _game.Phase == MagnatePhase.Build;
            var estimates = new Dictionary<(string, string, CargoKind), RouteBudget>();
            var options = waiting.Select(cargo =>
            {
                bool open = _game.FindRoute(player, cargo.From, cargo.To, cargo.Kind) != null;
                RouteBudget? budget = building && !open ? ConstructionBudget(cargo, estimates) : (RouteBudget?)null;
                return (cargo, open, budget);
            });
            foreach (var item in options.OrderByDescending(x => x.open)
                .ThenByDescending(x => x.budget?.CanFinish == true)
                .ThenBy(x => CargoPriority(x.cargo, _game.Round)).ThenByDescending(x => x.cargo.Value))
                card.Add(CargoRow(item.cargo, false, item.open, item.budget));
        }

        string _orderFocus;
        internal enum OrderScope { All, Available, Urgent }
        OrderScope _orderScope;

        internal static bool ShowOrder(LogisticsContract order, int player, int round, OrderScope scope)
        {
            if (scope == OrderScope.All) return true;
            if (!order.OpenFor(player) || order.EndRound < round) return false;
            return scope == OrderScope.Available || order.EndRound - round <= 1;
        }

        internal static List<LogisticsContract> RankedOrders(IEnumerable<LogisticsContract> orders, int player,
            int round, OrderScope scope) =>
            orders.Where(c => ShowOrder(c, player, round, scope))
                .OrderByDescending(c => ShowOrder(c, player, round, OrderScope.Available))
                .ThenBy(c => c.EndRound).ThenBy(c => c.Needed - c.Progress[player]).ToList();

        static Label ReportText(string text, Color color, float size = 13, bool bold = false)
        {
            var label = Ui.Text(text, size, color, bold);
            label.enableRichText = false;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexShrink = 1;
            return label;
        }

        void OrderFilters()
        {
            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            int player = _game.CurrentPlayerIndex;
            foreach (OrderScope scope in Enum.GetValues(typeof(OrderScope)))
            {
                string key = "gamepad-order-filter-" + scope;
                string label = scope == OrderScope.All ? (En ? "All" : "Все") :
                    scope == OrderScope.Available ? (En ? "Available" : "Доступны") :
                    (En ? "Due soon" : "Срочные");
                int count = _game.Contracts.Count(c => ShowOrder(c, player, _game.Round, scope));
                var button = MenuSkin.Button($"{label} · {count}", () =>
                {
                    if (_popupKind != "contracts" || !_popupBody.Contains(filters)) return;
                    _orderScope = scope;
                    _expandedOrder = null;
                    _orderOffset = _popupScroll.scrollOffset = Vector2.zero;
                    if (_gamepadFocusActive) _orderFocus = key;
                    _dirty = true;
                }, scope == _orderScope ? ButtonKind.Primary : ButtonKind.Secondary, 13);
                button.name = key;
                button.style.flexGrow = 1;
                button.style.marginRight = button.style.marginBottom = 4;
                if (scope == OrderScope.Urgent) button.tooltip = En ? "Available through this or next round" :
                    "Доступные заказы со сроком до конца этого или следующего раунда";
                filters.Add(button);
            }
            _popupBody.Add(Pad(filters));
        }
        void FillContracts()
        {
            _popupTitle.text = LocalizationService.Get("magnate.panel.007");
            if (_game.Contracts.Count == 0) { _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.panel.050")))); return; }
            OrderFilters();
            int player = _game.CurrentPlayerIndex;
            var orders = RankedOrders(_game.Contracts, player, _game.Round, _orderScope);
            if (orders.Count == 0)
                _popupBody.Add(Pad(Hint(_orderScope == OrderScope.Urgent
                    ? (En ? "No available orders due this round or next." : "Нет доступных заказов со сроком в этом или следующем раунде.")
                    : (En ? "No orders available to your company." : "Для вашей компании пока нет доступных заказов."))));
            foreach (var contract in orders)
            {
                bool open = contract.OpenFor(player);
                bool urgent = ShowOrder(contract, player, _game.Round, OrderScope.Urgent);
                var card = MenuSkin.Card(10);
                card.name = "magnate-order-card-" + contract.Id;
                card.style.marginBottom = 8;
                card.style.borderTopWidth = 3;
                card.style.borderTopColor = urgent ? Theme.Gold : open ? MenuSkin.Blue : MenuSkin.Edge;
                var titleRow = Ui.Row();
                titleRow.style.alignItems = Align.Center;
                if (contract.Kind.HasValue) titleRow.Add(Chip(contract.Kind.Value, CargoIconPanel));
                var title = ReportText(ContractName(contract.Title), Theme.Text, 15, true);
                title.style.flexGrow = 1;
                titleRow.Add(title);
                card.Add(titleRow);
                string deadline = En ? $"Through round {contract.EndRound}" : $"До конца раунда {contract.EndRound}";
                string status = contract.Second >= 0 ? (En ? "Closed" : "Закрыт") :
                    contract.Winner == player ? (En ? "You won" : "Вы победили") :
                    contract.Winner >= 0 ? (En ? "2nd place open" : "Доступно 2-е место") :
                    (En ? "1st place open" : "Доступно 1-е место");
                card.Add(ReportText($"{status} · {deadline}", urgent ? Theme.Gold : Theme.TextDim, 13, true));
                string Reward(int points, int influence, int reputation) => (En ? $"+{points} pts" : $"+{points} очк.") +
                    (influence > 0 ? (En ? $" · +{influence} influence" : $" · +{influence} влияния") : "") +
                    (En ? $" · +{reputation} reputation" : $" · +{reputation} репутации");
                var rewards = ReportText("1. " + Reward(contract.RewardPoints, contract.RewardInfluence, LogisticsContract.FirstReputation) +
                    "\n2. " + Reward(contract.SecondPoints, contract.SecondInfluence, LogisticsContract.SecondReputation),
                    Theme.TextDim, 13);
                rewards.style.marginTop = rewards.style.marginBottom = 3;
                card.Add(rewards);
                foreach (var company in _game.Players)
                {
                    var row = Ui.Row();
                    row.style.alignItems = Align.Center;
                    row.style.marginTop = 3f;
                    string place = contract.Winner == company.Index ? "1. " : contract.Second == company.Index ? "2. " : "";
                    var name = Ui.Text(place + company.Name, 12, company.Index == player ? Theme.Text : Theme.TextDim, company.Index == player);
                    name.enableRichText = false;
                    name.style.width = Length.Percent(40);
                    name.style.whiteSpace = WhiteSpace.NoWrap;
                    name.style.overflow = Overflow.Hidden;
                    name.style.textOverflow = TextOverflow.Ellipsis;
                    name.tooltip = company.Name;
                    row.Add(name);
                    var bar = ProgressBar(contract.Progress[company.Index], contract.Needed, Palette.PlayerColor(company.Index));
                    bar.style.flexGrow = 1f;
                    bar.style.marginTop = 0f;
                    row.Add(bar);
                    var count = Ui.Text($" {contract.Progress[company.Index]}/{contract.Needed}", 11f, Theme.TextDim);
                    count.style.width = 42f;
                    count.style.unityTextAlign = TextAnchor.MiddleRight;
                    row.Add(count);
                    card.Add(row);
                }
                AddOrderCargo(card, contract);
                _popupBody.Add(Pad(card));
            }
            if (_orderFocus != null)
            {
                string focus = _orderFocus;
                _orderFocus = null;
                _popupScroll.schedule.Execute(() =>
                {
                    if (_popupKind == "contracts" && _gamepadFocusActive && _modal == null &&
                        !_awaitingHandoff && !_resultsShown && !_map.IsGamepadTargeting)
                        UiGamepadFocus.RestoreNamedFocus(_popup, focus);
                });
            }
        }

        static string QuickCargoTitle(CargoKind kind) =>
            LocalizationService.Language == "en"
                ? LocalizationService.Get("rules.magnate.cargo." + kind + ".name")
                : LogisticsGame.KindTitle(kind);

        string QuickCargoRule(CargoKind kind)
        {
            if (!En) return LogisticsGame.KindRule(kind, _game.Config);
            string rule = LocalizationService.Get("rules.magnate.cargo." + kind + ".rule");
            switch (kind)
            {
                case CargoKind.Perishable: return string.Format(rule, _game.Config.PerishableLatePenalty);
                case CargoKind.Hazard: return string.Format(rule, _game.Config.HazardBribe, _game.Config.ConfiscationPenalty, _game.Config.MaxTrucksPerPlayer);
                case CargoKind.Fragile: return string.Format(rule, _game.Config.FragileJamPenalty);
                case CargoKind.Valuable: return string.Format(rule, _game.Config.EscortCost);
                default: return rule;
            }
        }

        void FillRules()
        {
            _popupTitle.text = LocalizationService.Get("magnate.panel.051");
            foreach (CargoKind kind in Enum.GetValues(typeof(CargoKind)))
            {
                var row = Ui.Row();
                row.style.marginBottom = 4f;
                row.Add(Chip(kind, 18f));
                var text = Ui.Text($"{QuickCargoTitle(kind)}: {QuickCargoRule(kind)}", 12f, Theme.Text);
                text.style.whiteSpace = WhiteSpace.Normal;
                text.style.flexShrink = 1f;
                row.Add(text);
                _popupBody.Add(Pad(row));
            }
            bool priority = _game.Config.TrafficPolicy == MagnateTrafficPolicy.PriorityAdmission;
            string jamRule = En
                ? (priority ? $"Excess trucks wait in turn order and lose {_game.Config.JamPenalty} points; admitted trucks can travel." : $"Excess trucks cause a traffic jam: all must wait and each loses {_game.Config.JamPenalty} points.")
                : (priority ? $"Лишние фуры ждут согласно очереди хода и теряют {_game.Config.JamPenalty} очк.; допущенные фуры едут." : $"Больше фур — пробка: все они стоят, каждая −{_game.Config.JamPenalty}.");
            var more = Hint(En
                ? $"Road capacity per round: street {_game.Config.CapacityStreet}, wide road or bridge {_game.Config.CapacityWide}, highway {_game.Config.CapacityHighway}. {jamRule} " +
                  "Grey roads belong to the city and are free for everyone. Trucks travel faster on their own roads of length two or more. " +
                  "Upgrade a hub during construction; whoever invests the most construction points owns it. " +
                  "Trailing companies move and load first, with a construction bonus for the company in last place. If a rival takes a shipment, your truck tries another at the same hub. " +
                  "Reputation increases for timely deliveries and city orders, and decreases due to traffic jams and lost cargo; higher reputation increases delivery scores (up to ×1.5)."
                : $"Пропускная способность за раунд: улица {_game.Config.CapacityStreet}, широкая дорога и мост {_game.Config.CapacityWide}, " +
                  $"магистраль {_game.Config.CapacityHighway}. {jamRule} " +
                  "Серые дороги — городские: общие и бесплатные. Свои дороги от 2 участков фура проходит на участок быстрее. " +
                  "Хаб можно развить кликом в фазе стройки; владелец — кто вложил в него больше очков. " +
                  "Первыми ходят и грузятся отстающие, компании с наименьшим счётом — +1 очко стройки. Если груз забрал соперник, фура возьмёт другой с того же хаба. " +
                  "Репутация растёт за доставки вовремя и заказы мэрии, падает за пробки и потери; с уровнем растут очки за доставку (до ×1,5).");
            more.style.marginTop = 8f;
            _popupBody.Add(Pad(more));
            if (_setup.IsMagnateEconomyPreview)
                _popupBody.Add(Pad(Hint(En
                    ? "Magnate 2.0 practice: deliver input cargo to a processor to generate a second public shipment. If its hub is full, the output waits up to two extra rounds. Every three final deliveries in a district increase its destination weight by one (maximum weight three). No new truck classes, no rewards or statistics."
                    : "Тест Магната 2.0: доставьте сырьё на переработку, чтобы появился второй общедоступный груз. Если хаб заполнен, продукция ждёт до двух дополнительных раундов. Каждые три конечные доставки в район увеличивают вес выбора получателя на один (максимум три). Новых классов фур, наград и записи статистики нет.")));
        }

        void FillLog()
        {
            _popupTitle.text = LocalizationService.Get("magnate.panel.052");
            var recent = FindReport(0);
            Button history = null;
            if (recent != null)
            {
                history = ReportButton("open", "", OpenRoundReport);
                history.text = En ? $"View round {recent.Round} report  ›" : $"Отчёт за раунд {recent.Round}  ›";
                _popupBody.Add(Pad(history));
            }
            if (_log.Count == 0)
            {
                _popupBody.Add(Pad(Hint(LocalizationService.Get("magnate.panel.053"))));
                return;
            }
            var rounds = _log.Select(e => e.round).Distinct().OrderBy(r => r).ToList();
            if (!rounds.Contains(_journalRound)) _journalRound = 0;
            var controls = Ui.Row();
            controls.style.alignItems = Align.Center;
            var older = Ui.Button("‹", null, ButtonKind.Secondary, 18);
            older.name = "gamepad-journal-earlier";
            var newer = Ui.Button("›", null, ButtonKind.Secondary, 18);
            newer.name = "gamepad-journal-later";
            older.tooltip = LocalizationService.Get("magnate.journal.earlier");
            newer.tooltip = LocalizationService.Get("magnate.journal.later");
            var scope = Ui.Button("", null, ButtonKind.Secondary, 13);
            scope.style.flexGrow = 1;
            scope.style.marginLeft = scope.style.marginRight = 6;
            scope.name = "gamepad-journal-scope";
            controls.Add(older);
            controls.Add(scope);
            controls.Add(newer);
            _popupBody.Add(Pad(controls));
            var rows = Ui.Column();
            var empty = Hint(En ? "No events match this search in the selected rounds." :
                "В выбранных раундах нет событий по этому запросу.");
            empty.name = "magnate-journal-empty";
            _popupBody.Add(Pad(empty));
            var translated = _log.Select(item => (item.round, text: JournalText(item.text))).Reverse().ToList();
            var records = new List<(int round, string text)>();
            const int pageSize = 14;
            var pager = new MenuPager("journal-pages", pageSize, (start, end) =>
            {
                _journalPage = start / pageSize;
                rows.Clear();
                int previous = -1;
                for (int i = start; i < end; i++)
                {
                    var item = records[i];
                    if (item.round != previous)
                    {
                        previous = item.round;
                        var heading = Ui.Text(string.Format(LocalizationService.Get("magnate.journal.round"), previous), 14, Theme.Gold, true);
                        heading.style.marginTop = 8;
                        rows.Add(heading);
                    }
                    var line = Hint(item.text);
                    line.name = "magnate-journal-entry";
                    line.style.backgroundColor = i % 2 == 0 ? MenuSkin.Inset : MenuSkin.Surface;
                    Ui.Padding(line, 5, 8);
                    line.style.marginTop = 5;
                    line.enableRichText = false;
                    rows.Add(line);
                }
            });
            _popupBody.Add(Pad(pager));
            _popupBody.Add(Pad(rows));
            void Render(int round, int page)
            {
                _journalRound = round;
                if (history != null)
                {
                    var selected = FindReport(round) ?? recent;
                    history.text = En ? $"View round {selected.Round} report  ›" : $"Отчёт за раунд {selected.Round}  ›";
                }
                records.Clear();
                int total = 0;
                var terms = MenuSearchBar.Terms(_journalQuery);
                foreach (var item in translated)
                {
                    if (round != 0 && item.round != round) continue;
                    total++;
                    if (MenuSearchBar.Matches(item.text, terms)) records.Add(item);
                }
                _search.Count(records.Count, total);
                Ui.Show(empty, records.Count == 0);
                scope.text = round == 0 ? LocalizationService.Get("magnate.journal.all")
                    : string.Format(LocalizationService.Get("magnate.journal.round"), round);
                scope.tooltip = LocalizationService.Get(round == 0 ? "magnate.journal.latest" : "magnate.journal.all");
                Ui.SetEnabled(older, round == 0 || round > rounds[0]);
                Ui.SetEnabled(newer, round > 0 && round < rounds[rounds.Count - 1]);
                pager.Show(records.Count, page);
            }
            void MoveRound(int step)
            {
                int index = _journalRound == 0 ? rounds.Count : rounds.IndexOf(_journalRound);
                Render(rounds[Mathf.Clamp(index + step, 0, rounds.Count - 1)], 0);
                if (!(step < 0 ? older : newer).enabledSelf) scope.Focus();
            }
            older.clicked += () => MoveRound(-1);
            newer.clicked += () => MoveRound(1);
            scope.clicked += () => Render(_journalRound == 0 ? rounds[rounds.Count - 1] : 0, 0);
            PopupSearch("magnate-journal-search", En ? "Search events" : "Поиск по событиям", _journalQuery, query =>
            {
                _journalQuery = query;
                Render(_journalRound, 0);
            });
            Render(_journalRound, _journalPage);
        }

        // ================================================================== Верхняя строка, подсветка, 3D

        static Label Chip(CargoKind kind, float size)
        {
            var chip = CargoIcons.Chip(kind, size);
            chip.style.marginRight = 8f;
            return chip;
        }

        static void Highlight(VisualElement e) => Ui.Border(e, 2f, Theme.Gold);

        /// <summary>Игроки теперь в нижней панели (раздел «Игроки») и в панели справа; верхняя строка — только пустое место.</summary>
        void RefreshPlayers()
        {
            _players.Clear();
        }

        /// <summary>
        /// Минимум очков стройки, затем длина. Без типа груза показываем кратчайший
        /// путь для диагностики, когда ни один вариант нельзя подготовить своими силами.
        /// </summary>
        internal static List<string> ConstructionRoute(LogisticsGame game, string from, string to,
            CargoKind? kind, out int budget)
        {
            budget = 0;
            if (from == to) return new List<string>();
            var distance = new Dictionary<string, (int cost, int length)> { [from] = (0, 0) };
            var via = new Dictionary<string, Road>();
            var open = new SortedSet<(int, int, string)> { (0, 0, from) };
            while (open.Count > 0)
            {
                var (cost, length, u) = open.Min;
                open.Remove(open.Min);
                if (u == to) break;
                foreach (var road in game.Map.RoadsAt(u))
                {
                    if (!game.Board.IsRoadOpen(road.Id)) continue;
                    int? extra = kind.HasValue ? game.RoutePreparationCost(game.CurrentPlayerIndex, road, kind.Value) : 0;
                    if (!extra.HasValue) continue;
                    string v = road.OtherEnd(u);
                    var next = (cost: cost + extra.Value, length: length + road.Length);
                    if (distance.TryGetValue(v, out var old))
                    {
                        if (next.CompareTo(old) >= 0) continue;
                        open.Remove((old.cost, old.length, v));
                    }
                    distance[v] = next;
                    via[v] = road;
                    open.Add((next.cost, next.length, v));
                }
            }
            if (!via.ContainsKey(to)) return null;
            budget = distance[to].cost;
            var route = new List<string>();
            for (string at = to; at != from;)
            {
                var road = via[at];
                route.Add(road.Id);
                at = road.A == at ? road.B : road.A;
            }
            route.Reverse();
            return route;
        }

        /// <summary>
        /// Подсветка: в стройку — доступные дороги, в план — маршруты своих фур (выбранная белым), голубой — путь
        /// при наведении на станцию, золотой — путь груза из открытой карточки груза, красный — путь груза, который
        /// пока не проехать (ярко-красные — мешающие дороги: не построены, узкие, закрыты).
        /// </summary>
        void RefreshHighlights()
        {
            _map.Affordable.Clear();
            _map.PathRoads.Clear();
            if (_popupKind == "report") { HighlightReport(); return; }
            if (_popupPreview != null)
                foreach (var id in _popupPreview) _map.PathRoads[id] = new Color(1f, 0.82f, 0.3f, 0.9f);
            if (_popupBlocked != null)
                foreach (var id in _popupBlocked)
                {
                    var road = _game.Map.GetRoad(id);
                    bool blocks = road != null && !_game.Allowed(road, _popupBlockedKind);
                    _map.PathRoads[id] = blocks ? new Color(1f, 0.18f, 0.16f, 0.95f) : new Color(0.95f, 0.42f, 0.38f, 0.7f);
                }
            if (_popupBlocked != null && _inspectedLink != null && _popupBlocked.Contains(_inspectedLink))
                _map.PathRoads[_inspectedLink] = Color.white;
            if (!HumanTurn) return;
            var player = _game.CurrentPlayer;
            if (_game.Phase == MagnatePhase.Build)
            {
                if (_game.OpeningRoadsLeft <= 0) return; // в раунде стройки дорога уже куплена
                foreach (var road in _game.Map.Roads)
                    if (_game.Board.IsRoadOpen(road.Id) && !_game.IsClosed(road.Id) &&
                        _game.GetRoadConstructionBlocker(road) == null)
                        _map.Affordable.Add(road.Id);
                return;
            }
            bool Reserved(string id) => _popupBlocked?.Contains(id) == true || _popupPreview?.Contains(id) == true;
            var color = Palette.PlayerColor(player.Index);
            foreach (var truck in _game.Trucks.Where(t => t.Owner == player.Index))
            {
                var c = truck.Id == _selectedTruck ? Color.white : new Color(color.r, color.g, color.b, 0.75f);
                foreach (var id in truck.Route) if (!Reserved(id)) _map.PathRoads[id] = c;
            }
            if (_preview != null)
                foreach (var id in _preview) if (!Reserved(id)) _map.PathRoads[id] = new Color(0.45f, 0.9f, 1f, 0.9f);
        }

        void SyncHubs()
        {
            if (_city3D == null) return;
            foreach (var hub in _game.Hubs)
                _city3D.SetHub(hub.LocationId, hub.Kind == HubKind.Airport ? 0 : hub.Kind == HubKind.Station ? 1 : 2, hub.Level);
        }
    }
}
