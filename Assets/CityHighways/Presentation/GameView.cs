using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.UIElements;
using Unity.Profiling;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Игровой экран на UI Toolkit. Правила — в Game, здесь только отображение и ввод.
    /// Анимации строятся по разнице состояний до и после каждого хода, поэтому
    /// одинаково работают и для людей, и для ботов.
    /// </summary>
    public sealed partial class GameView
    {
        static float TopBarHeight => InterfaceLayout.HudTopBarHeight;
        static float BottomBarHeight => InterfaceLayout.HudBottomBarHeight;
        static float DrawerWidth => InterfaceLayout.HudDrawerWidth;
        const float ContractCardWidth = 200f;
        const float ContractsSheetWidth = 760f;
        static float PlayersPanelWidth => InterfaceLayout.HudPlayersPanelWidth;
        const float BotDelay = 0.55f;
        /// <summary>Сколько последних записей хранит и показывает журнал (старые уходят).</summary>
        const int LogHistory = 200;
        static bool EnglishUi => LocalizationService.Language == "en";
        static string LuckCardTitle(LuckCardKind kind)
        {
            if (!EnglishUi) return LuckInfo.Title(kind);
            switch (kind)
            {
                case LuckCardKind.Grant: return "City Hall Grant";
                case LuckCardKind.Supply: return "Unexpected Supply";
                case LuckCardKind.Premium: return "Completion Bonus";
                case LuckCardKind.Fine: return "Inspection";
                case LuckCardKind.Theft: return "Warehouse Theft";
                default: return "Contract Recall";
            }
        }

        static string LuckCardDescription(LuckCardKind kind, GameConfig config)
        {
            if (!EnglishUi) return LuckInfo.Describe(kind, config);
            switch (kind)
            {
                case LuckCardKind.Grant: return config.InfluenceEnabled ? $"+{config.LuckGrantInfluence} influence." : $"+{config.LuckGrant} pts.";
                case LuckCardKind.Supply: return $"+{config.LuckSupply} resource cards from the deck.";
                case LuckCardKind.Premium: return $"+{config.LuckPremiumPerContract} pts per completed contract (maximum {config.LuckPremiumMax}).";
                case LuckCardKind.Fine: return $"−{config.LuckFine} pts.";
                case LuckCardKind.Theft: return "Discard a random card from your hand.";
                default: return $"Return your lowest-value unfinished contract to the bottom of the deck without a penalty. If none, lose {config.LuckFine} pts.";
            }
        }

        static string DisplayPlace(string name) => CityMapText.Name(name);

        enum OverlayKind
        {
            None,
            Payment,
            Handoff,
            GameOver,
            ConfirmExit,
            Tutorial,
            LuckChoice,
            TradeCompose,
            TradeRespond,
            Upgrade,
            Influence,
            Auction
        }

        sealed class PlayerRow
        {
            public VisualElement Portrait;
            public VisualElement Root;
            public Label Name;
            public Label Stats;
            public Label Ability;
            public ProfileBadge Badge;
            public Label Title;
            public ProgressBar Pieces;
            public Label Score;
        }

        /// <summary>Игрок в нижней полосе: кружок его цвета с буквой и видимые очки.</summary>
        sealed class PlayerChip
        {
            public VisualElement Portrait;
            public VisualElement Root;
            public VisualElement Dot;
            public Label Score;
            public OnlineSeatIndicator Connection;
        }

        /// <summary>Оформление игроков из профилей (эмблема, титул, рамка): за одним компьютером — только у владельца, в сети — от хоста.</summary>
        PlayerLook[] _looks = new PlayerLook[0];
        /// <summary>Сколько влияния ушло в профили после партии — показывается в итогах.</summary>
        List<Profiles.Credit> _profileCredits;
        string _matchId = Guid.NewGuid().ToString("N");
        bool _rewardsSaved = true;
        MatchReport _matchReport;
        bool _campaignPassed, _campaignSaved;
        int? _dailyBest, _dailyPrevious;
        int _dailyScore;

        PlayerLook LookOf(int index) => index >= 0 && index < _looks.Length ? _looks[index] : PlayerLook.None;

        bool _seatLooksDirty;

        internal static PlayerLook SeatLook(NetSeat seat)
        {
            if (seat == null || (seat.isBot && string.IsNullOrEmpty(seat.peer))) return PlayerLook.None;
            return new PlayerLook(seat.emblem, seat.title, seat.frame, seat.outfit);
        }

        void BuildLooks()
        {
            _seatLooksDirty = false;
            _looks = new PlayerLook[_game.Players.Count];
            for (int i = 0; i < _looks.Length; i++)
            {
                if (Online)
                {
                    var seat = i < _net.Seats.Count ? _net.Seats[i] : null;
                    _looks[i] = SeatLook(seat);
                }
                else
                {
                    _looks[i] = i == Profiles.ProgressSeat(_setup) ? Profiles.Active.Look : PlayerLook.None;
                }
            }
        }



        /// <summary>Строка о финале под статусом: последний круг (ходов до конца, заказ мэрии) или «скоро финал».</summary>
        string FinalText() => GameHudReadout.FinalText(_game);



        readonly CityHighwaysApp _app;
        readonly GameSetup _setup;
        public VisualElement Root { get; }
        bool _gamepadFocusActive;

        void EscapeInPanel(KeyDownEvent evt, VisualElement panel)
        {
            if (evt.keyCode != KeyCode.Escape || _map.IsGamepadTargeting ||
                _map.GamepadExitedTargetingThisFrame) return;
            if (GamepadTextEntry.TryExit(panel) || Ui.GoBack(panel)) evt.StopPropagation();
        }
        readonly GamepadFocusReturn _gamepadFocusReturn = new GamepadFocusReturn();
        readonly Label _gamepadGuide;

        Game _game;
        IBot[] _bots;
        readonly MapView _map;

        // Поле и плашка статуса
        readonly VisualElement _mapArea;
        readonly MiniMapView _minimap;
        readonly VisualElement _layersPanel, _layersList;
        int _layers;

        // ================================================================== Слои карты

        [Flags]
        public enum MapLayer { StationNames = 1, DistrictNames = 2, FreeRoads = 4, Cars = 8, People = 16, Focus = 32 }

        static (MapLayer layer, string title, string hint)[] LayerItems => new[]
        {
            (MapLayer.StationNames, LocalizationService.Get("game.ui.001"), LocalizationService.Get("game.ui.002")),
            (MapLayer.DistrictNames, LocalizationService.Get("game.ui.003"), LocalizationService.Get("game.ui.004")),
            (MapLayer.FreeRoads, LocalizationService.Get("game.ui.005"), LocalizationService.Get("game.ui.006")),
            (MapLayer.Cars, LocalizationService.Get("game.ui.007"), LocalizationService.Get("game.ui.008")),
            (MapLayer.People, LocalizationService.Get("game.ui.009"), LocalizationService.Get("game.ui.010")),
            (MapLayer.Focus, LocalizationService.Get("game.ui.011"), LocalizationService.Get("game.ui.012")),
        };

        bool HasLayer(MapLayer layer) => (_layers & (int)layer) != 0;

        // Per-table overrides. Do not write a camera choice to a save or a network message.
        bool? _parisTilt, _paris3D;
        readonly Button[] _parisViews = new Button[3];

        void AddParisViews()
        {
            var row = Ui.Row();
            row.style.marginBottom = 6;
            for (int i = 0; i < _parisViews.Length; i++)
            {
                int index = i;
                var text = i == 1 ? CampaignText.T("2.5D", "2,5D") : i == 0 ? "2D" : "3D";
                var button = MenuSkin.Button(text, () =>
                {
                    if (_game == null || !_layersList.Contains(row)) return;
                    _parisTilt = _map.TiltEnabled = index != 0;
                    _paris3D = index == 2;
                    if (_map.Use3D != _paris3D.Value)
                    {
                        Setup3D();
                        ApplyLayers();
                    }
                    if (index == 2 && !_map.Use3D)
                        Toast(CampaignText.T("3D unavailable · Tilted board active",
                            "3D недоступно · Включён наклон поля"), Theme.Gold);
                    RefreshParisViews();
                }, ButtonKind.Secondary, 14f);
                button.name = "gamepad-paris-view-" + i;
                button.style.flexBasis = 0;
                button.style.flexGrow = 1;
                button.style.minWidth = 0;
                if (i > 0) button.style.marginLeft = 4;
                _parisViews[i] = button;
                row.Add(button);
            }
            _layersList.Add(row);
            RefreshParisViews();
        }

        void RefreshParisViews()
        {
            int active = _map.Use3D ? 2 : _map.TiltEnabled ? 1 : 0;
            for (int i = 0; i < _parisViews.Length; i++)
            {
                var button = _parisViews[i];
                if (button == null) continue;
                button.style.color = active == i ? Theme.Gold : Theme.Text;
                button.style.borderBottomColor = active == i ? Theme.Gold : Theme.Line;
                button.style.borderBottomWidth = 2;
            }
        }

        void BuildLayersList()
        {
            _layersList.Clear();
            var caption = Ui.Text(LocalizationService.Get("game.ui.013"), 12f, Theme.TextDim, true);
            caption.style.marginBottom = 6f;
            _layersList.Add(caption);
            if (ParisPixelBoard.Supports(_setup.mapResourcePath))
            {
                string Caption() => _map.PixelParis ? CampaignText.T("Show classic Paris", "Обычный Париж")
                    : CampaignText.T("Show pixel Paris", "Пиксельный Париж");
                var style = MenuSkin.Button(Caption(), () => { }, ButtonKind.Secondary, 14f);
                style.name = "gamepad-layer-paris-style";
                style.style.marginBottom = 6;
                style.clicked += () =>
                {
                    if (_game == null || !_layersList.Contains(style)) return;
                    _map.SetPixelParis(!_map.PixelParis);
                    Setup3D();
                    ApplyLayers();
                    style.text = Caption();
                };
                _layersList.Add(style);
                AddParisViews();
            }
            foreach (var item in LayerItems)
            {
                bool on = HasLayer(item.layer);
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 4f;
                row.pickingMode = PickingMode.Position;
                row.tooltip = item.hint;
                var box = Ui.Text(on ? "✓" : "", 12f, new Color(0.08f, 0.08f, 0.1f), true);
                box.style.width = 16f;
                box.style.height = 16f;
                box.style.unityTextAlign = TextAnchor.MiddleCenter;
                box.style.backgroundColor = on ? GameColors.Accent : new Color(1f, 1f, 1f, 0.08f);
                Ui.Radius(box, 4f);
                box.style.marginRight = 8f;
                row.Add(box);
                row.Add(Ui.Text(item.title, 13f, on ? Theme.Text : Theme.TextDim));
                var layer = item.layer;
                row.name = "gamepad-layer-classic-" + (int)layer;
                void ToggleLayer()
                {
                    bool restore = _gamepadFocusActive && row.panel != null &&
                        row.panel.focusController.focusedElement == row;
                    _layers ^= (int)layer;
                    // Слои — личная настройка игрока: в сохранённые настройки, даже в тренировке и сетевой партии.
                    _setup.classicLayers = _layers;
                    var stored = GameSetup.Load();
                    stored.classicLayers = _layers;
                    stored.Save();
                    ApplyLayers();
                    BuildLayersList();
                    if (restore) UiGamepadFocus.RestoreNamedFocus(_layersList, row.name);
                }
                row.RegisterCallback<ClickEvent>(_ => ToggleLayer());
                Ui.PixelEdges(row);
                GamepadSelectable.Attach(row, ToggleLayer);
                _layersList.Add(row);
            }

            // Optional analysis mode, separate from persistent map-layer preferences.
            bool networks = _map.OwnershipView;
            var networkButton = Ui.Button(EnglishUi
                ? (networks ? "✓ Networks: by owner" : "Networks: off")
                : (networks ? "✓ Сети: по владельцам" : "Сети: выключены"), () =>
            {
                _map.OwnershipView = !_map.OwnershipView;
                _map.Repaint();
                BuildLayersList();
            }, networks ? ButtonKind.Primary : ButtonKind.Secondary, 13f);
            networkButton.style.marginTop = 8f;
            _layersList.Add(networkButton);
            if (networks && _game != null)
            {
                for (int i = 0; i < _game.Players.Count; i++)
                {
                    var line = Ui.Row();
                    line.style.alignItems = Align.Center;
                    var marker = Ui.Box();
                    marker.style.width = 9f;
                    marker.style.height = 9f;
                    marker.style.marginRight = 6f;
                    marker.style.backgroundColor = Palette.PlayerColor(i);
                    Ui.Radius(marker, 5f);
                    line.Add(marker);
                    line.Add(Ui.Text(_game.Players[i].Name, 12f, Theme.Text));
                    _layersList.Add(line);
                }
            }
        }

        /// <summary>
        /// Способности на карте: мосты Мостовика подсвечены его цветом и подписаны «+N» (столько очков он за них
        /// получит), дороги Сборщика пошлин — мягким ореолом его цвета (проезд по ним дороже). Соперники видят,
        /// чья это выгода.
        /// </summary>
        void SetupAbilityMarks()
        {
            var game = _game;
            CharacterKind? OwnerCharacter(Road road)
            {
                var owner = game.GetRoadOwner(road.Id);
                if (!owner.HasValue || owner.Value < 0 || owner.Value >= game.Players.Count) return null;
                return game.Players[owner.Value].Character;
            }
            bool Applies(Road road)
            {
                var kind = OwnerCharacter(road);
                return kind == CharacterKind.Bridger && road.IsBridge || kind == CharacterKind.Tollman;
            }
            _map.AbilityGlow = road => Applies(road) ? Palette.PlayerColor(game.GetRoadOwner(road.Id).Value) : (Color?)null;
            _map.RoadBadge = road => OwnerCharacter(road) == CharacterKind.Bridger && road.IsBridge && game.Config.BridgerPointsPerBridge > 0
                ? $"+{game.Config.BridgerPointsPerBridge}" : null;
            _map.RoadBadgeColor = road => game.GetRoadOwner(road.Id) is int owner ? Palette.PlayerColor(owner) : (Color?)null;
        }

        void ApplyLayers()
        {
            if (_game == null) return;
            _map.SetLabelLayers(HasLayer(MapLayer.StationNames), HasLayer(MapLayer.DistrictNames));
            _map.FreeRoadAlpha = HasLayer(MapLayer.FreeRoads) ? 1f : 0f;
            _map.PixelTraffic = HasLayer(MapLayer.Cars);
            _map.FocusRadius = HasLayer(MapLayer.Focus) ? 230f : 0f;
            if (_city3D != null)
            {
                _city3D.ShowTraffic = HasLayer(MapLayer.Cars);
                _city3D.ShowPeople = HasLayer(MapLayer.People);
            }
        }
        readonly VisualElement _statusBanner;
        readonly VisualElement _statusChip;
        readonly Label _statusName;
        readonly Label _statusText;
        readonly Button _campaignGoal;
        readonly VisualElement _missionModal, _missionBody;
        Action _refreshMission;
        readonly Label _finalRound;
        readonly Label _flashLabel;
        readonly UnityEngine.UIElements.Button _passButton;

        // Верхняя панель: логотип, ход, событие, ресурсы, меню и настройки
        readonly VisualElement _topBar;
        readonly Label _logo;
        readonly VisualElement _logoDivider;
        readonly Label _turnLabel;
        readonly VisualElement _eventPill;
        readonly VisualElement _eventPillDot;
        readonly Label _eventPillText;
        readonly Label _resourcesCaption;
        readonly VisualElement _handRow;
        readonly Dictionary<Resource, ResourceChip> _hand = new Dictionary<Resource, ResourceChip>();
        readonly Label _piecesLabel;
        readonly ProgressBar _piecesBar;
        readonly Label _handTitle;
        readonly IconButton _menuButton;
        readonly VisualElement _menuDot;

        // Нижняя полоса: вкладки
        readonly UnityEngine.UIElements.Button _actionsTab, _contractsTab, _playersTab, _logTab;
        readonly VisualElement _playerChipsRow;
        PlayerChip[] _playerChips = new PlayerChip[0];
        readonly Label _viewHint;

        // Выезжающие панели: действия, контракты, журнал
        enum SheetKind { None, Actions, Contracts, Log }
        SheetKind _sheet = SheetKind.None;
        readonly VisualElement _sheetHost;
        readonly VisualElement _actionsSheet, _contractsSheet, _logSheet;
        readonly VisualElement _faceUpRow;
        readonly VisualElement _actionsLayoutRow, _actionButtons;
        CardView[] _faceUp = new CardView[0];
        readonly UnityEngine.UIElements.Button _deckButton;
        readonly UnityEngine.UIElements.Button _luckButton;
        readonly UnityEngine.UIElements.Button _tradeButton;
        readonly UnityEngine.UIElements.Button _influenceButton;
        readonly UnityEngine.UIElements.Button _contractsButton;
        readonly Label _luckOdds, _drawGuide, _drawStep;
        const float ActionsWidth = 968;
        readonly VisualElement _contractsBox, _contractDecision;
        readonly CardCarousel _contractCarousel, _choiceCarousel;
        readonly ScrollView _logPage;
        readonly VisualElement _logBox;
        readonly OnlineJournalStatus _onlineJournal;
        readonly OnlineRoadReview _roadReview;
        readonly Dictionary<int, Func<string>> _networkCaptions = new Dictionary<int, Func<string>>();
        readonly MenuSearchBar _journalSearch;
        readonly Label _journalEmpty;
        string[] _journalTerms = Array.Empty<string>();
        /// <summary>Сколько записей журнала было, когда его открывали последний раз (для «•» на вкладке).</summary>
        int _logSeenTotal;
        /// <summary>Ключ «ход:игрок:фаза», для которого панель уже открывалась сама (повторно не навязываем).</summary>
        string _autoSheetKey;

        // Боковое меню
        readonly VisualElement _drawer;
        bool _drawerOpen;
        readonly VisualElement _eventCard;
        readonly VisualElement _eventChip;
        readonly Label _eventTitle;
        readonly Label _eventText;
        readonly Label _goalsTitle;
        readonly ScrollView _goalsPage;
        readonly VisualElement _goalsBox;
        readonly Label _drawerInfo, _drawerMap, _drawerStep;
        readonly Label[] _deckCounts = new Label[3];
        int _seenGoalOwners;   // сколько целей было взято, когда меню открывали последний раз

        // Окна: настройки, правила. «Игроки» — не окно, а панель справа на игровом поле.
        enum Modal { None, Settings, Rules, Mission, Dispatch }
        VisualElement _dispatchModal, _dispatchBody;
        CoopDispatch _dispatch;
        Modal _modal = Modal.None;
        readonly VisualElement _modalLayer;
        readonly VisualElement _settingsModal, _rulesModal;
        readonly VisualElement _playersPanel;
        bool _playersOpen;
        readonly VisualElement _settingsBody, _rulesBody;
        readonly VisualElement _playersBox;
        PlayerRow[] _playerRows = new PlayerRow[0];

        // Слои поверх всего
        readonly VisualElement _fx;
        readonly GameFxLifetime _effects;
        readonly GameFxVisuals _visualEffects;
        readonly VisualElement _overlay;
        readonly VisualElement _tooltip;
        readonly Label _tooltipText;
        readonly GameFxNotifications _notifications;
        OverlayKind _overlayKind;
        int _overlayPlayer = -1;

        // Состояние экрана
        readonly List<string> _log = new List<string>();
        string _renderedLanguage;
        int _revealedFor = -1;
        float _botTimer;

        // Горячий стул: таймер хода и «пока вас не было».
        float _turnTimeLeft;
        int _timerPlayer = -1;
        int _timerTurn = -1;
        GamePhase _timerPhase;
        bool _timerExpired;
        SmartBot _timeoutBot;
        int _logTotal;
        /// <summary>_logTotal на момент последней отрисовки журнала; −1 — журнал надо собрать заново.</summary>
        int _logShownTotal = -1;
        /// <summary>Журнал прокручен до конца: новые записи держат его внизу. Прокрутил вверх — журнал стоит на месте.</summary>
        bool _logStick = true;
        UnityEngine.UIElements.Button _logNewButton;
        int[] _seenLog;
        bool _dirty = true;
        bool _timerStatusDirty;
        static readonly ProfilerMarker HudRefreshMarker = new ProfilerMarker("CityHighways.HUD.FullRefresh");
        static readonly ProfilerMarker HudClockMarker = new ProfilerMarker("CityHighways.HUD.ClockRefresh");
        static readonly ProfilerMarker HudMapMarker = new ProfilerMarker("CityHighways.HUD.MapRefresh");
        readonly HashSet<string> _selectedContracts = new HashSet<string>();
        /// <summary>Закреплённая подсветка: игрок → id контракта. Держится, пока игрок сам её не снимет.</summary>
        readonly Dictionary<int, string> _pinnedContracts = new Dictionary<int, string>();
        string _selectionKey;
        GameFxSnapshot _snapshot;
        float _playSeconds;

        public const string TutorialPrefsKey = "CityHighways.TutorialDone.v1";

        /// <summary>Сетевая сессия; null — игра за одним компьютером.</summary>
        readonly NetSession _net;
        readonly OnlineRecoveryBanner _recoveryBanner;
        bool Online => _net != null;

        public GameView(CityHighwaysApp app, GameSetup setup, NetSession net = null)
        {
            _app = app;
            _setup = setup;
            _net = net;

            Root = new VisualElement();
            Root.style.flexGrow = 1f;
            Root.style.backgroundColor = Theme.Background;
            Root.RegisterCallback<PointerDownEvent>(_ => _gamepadFocusActive = false);
            // Capture UI Submit before it can activate a focused HUD control
            // while the player is intentionally choosing a map target.
            Root.RegisterCallback<NavigationSubmitEvent>(evt =>
            {
                if (_map == null || !_map.IsGamepadTargeting || evt.target == _map) return;
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);

            // Макет: карта на весь экран; сверху — ход, событие, журнал и меню, снизу — вкладки, игроки и ресурсы.
            // Всё остальное — выезжающие панели (действия, контракты, журнал), боковое меню и окна.

            // ---------- Игровое поле
            _mapArea = Ui.Box();
            _mapArea.style.position = Position.Absolute;
            _mapArea.style.left = 0f;
            _mapArea.style.right = 0f;
            _mapArea.style.top = TopBarHeight;
            _mapArea.style.bottom = BottomBarHeight;
            Root.Add(_mapArea);

            _map = new MapView();
            _map.SetPixelParis(ParisPixelBoard.Supports(_setup.mapResourcePath));
            _map.CanGamepadTarget = () => GamepadMapTargetPolicy.AllowsInput(
                _game != null && HumanToAct,
                _overlayKind != OverlayKind.None,
                _modal != Modal.None || _drawerOpen || _playersOpen,
                NeedsHandoff, false);
            // Дороги лежат на земле 3D-города: камеру можно крутить, и они поворачиваются вместе с ней.
            _map.GroundRoads = true;
            Ui.Fill(_map);
            _map.Hovered += OnMapHover;
            _map.LocationHovered += OnLocationHover;
            _map.RoadClicked += OnRoadClicked;
            _mapArea.Add(_map);

            // Мини-карта в левом нижнем углу поля.
            _minimap = new MiniMapView(_map, 236f, 150f, app.Display?.minimapScale ?? 1f);
            _minimap.style.position = Position.Absolute;
            _minimap.style.left = 14f;
            _minimap.style.bottom = 14f;
            _mapArea.Add(_minimap);

            // Кооператив: заказы города и кризис — в правом верхнем углу поля.
            _coopPanel = new CoopPanel(contract =>
            {
                if (contract == null) _map.ClearContractHighlight();
                else _map.ShowCoopRoute(contract);
            }, OpenDispatch);
            Ui.Show(_coopPanel, false);
            _coopPanel.style.top = 58f; // под кнопкой «Слои карты»
            _mapArea.Add(_coopPanel);

            // Статус хода — плашка сверху по центру поля.
            _statusBanner = Ui.Row();
            _statusBanner.style.position = Position.Absolute;
            _statusBanner.style.top = 12f;
            _statusBanner.style.left = Length.Percent(50f);
            _statusBanner.style.translate = new Translate(Length.Percent(-50f), new Length(0f));
            _statusBanner.style.maxWidth = 760f;
            _statusBanner.style.alignItems = Align.Center;
            _statusBanner.style.backgroundColor = Theme.PanelGlass;
            Ui.Radius(_statusBanner, 12f);
            Ui.Border(_statusBanner, 1f, Theme.Line);
            Ui.Padding(_statusBanner, 10f, 16f);
            Ui.Shadow(_statusBanner, 12f);
            _mapArea.Add(_statusBanner);

            // Слои карты: кнопка в правом верхнем углу поля, по клику — список переключателей (как в магнате).
            _layers = GameSetup.Load().classicLayers;
            _layersPanel = new VisualElement();
            _layersPanel.style.position = Position.Absolute;
            _layersPanel.style.right = 14f;
            _layersPanel.style.top = 14f;
            _layersPanel.style.alignItems = Align.FlexEnd;
            var layersButton = Ui.Button(LocalizationService.Get("game.ui.014"), () =>
            {
                bool open = _layersList.style.display == DisplayStyle.None;
                _app.Sound.Play(open ? Sfx.Open : Sfx.Close, 0.4f);
                Ui.Show(_layersList, open);
            }, ButtonKind.Secondary, 13f);
            layersButton.style.minHeight = 34f;
            _layersPanel.Add(layersButton);
            _characterObservationControl = new CharacterObservationControl(_map);
            _layersPanel.Add(_characterObservationControl);
            _layersList = new VisualElement();
            _layersList.style.marginTop = 6f;
            _layersList.style.backgroundColor = Theme.PanelGlass;
            _layersList.style.width = 220f;
            Ui.Padding(_layersList, 8f, 10f);
            Ui.Radius(_layersList, 10f);
            Ui.Border(_layersList, 1f, Theme.Line);
            Ui.Show(_layersList, false);
            _layersPanel.Add(_layersList);
            _mapArea.Add(_layersPanel);
            BuildLayersList();

            _statusChip = Ui.Box();
            _statusChip.style.width = 14f;
            _statusChip.style.height = 14f;
            _statusChip.style.marginRight = 12f;
            _statusChip.style.flexShrink = 0f;
            Ui.Radius(_statusChip, 7f);
            Ui.Transitions(_statusChip, "background-color");
            _statusBanner.Add(_statusChip);
            var status = Ui.Column();
            status.style.flexShrink = 1f;
            _statusBanner.Add(status);
            _statusName = Ui.Text("", 18f, null, true);
            status.Add(_statusName);
            _statusText = Ui.Text("", 14f, Theme.Text);
            _statusText.style.marginTop = 2f;
            status.Add(_statusText);
            if (_setup.IsCampaign)
            {
                _campaignGoal = MenuSkin.Button("", () =>
                {
                    if (_game != null && _game.Phase != GamePhase.GameOver &&
                        _overlayKind == OverlayKind.None && _modal == Modal.None)
                        OpenModal(Modal.Mission);
                }, ButtonKind.Secondary, 14f);
                _campaignGoal.name = "gamepad-campaign-live-goal";
                _campaignGoal.style.color = Theme.Gold;
                _campaignGoal.style.alignSelf = Align.FlexStart;
                _campaignGoal.style.maxWidth = Length.Percent(100);
                _campaignGoal.style.whiteSpace = WhiteSpace.Normal;
                _campaignGoal.style.marginTop = 2f;
                status.Add(_campaignGoal);
            }
            _finalRound = Ui.Text("", 14f, Theme.Gold, true);
            _finalRound.style.whiteSpace = WhiteSpace.Normal;
            _finalRound.style.marginTop = 4f;
            status.Add(_finalRound);
            _flashLabel = Ui.Text("", 14f, Theme.Danger);
            _flashLabel.style.marginTop = 4f;
            status.Add(_flashLabel);
            _passButton = Ui.Button(LocalizationService.Get("game.ui.015"), () => Act(() => _game.Pass()), ButtonKind.Primary, 14f);
            _passButton.style.marginLeft = 14f;
            _passButton.style.flexShrink = 0f;
            _statusBanner.Add(_passButton);

            // ---------- Выезжающие снизу панели (над нижней полосой)
            _sheetHost = Ui.Box();
            _sheetHost.style.position = Position.Absolute;
            _sheetHost.style.left = 0f;
            _sheetHost.style.right = 0f;
            _sheetHost.style.bottom = BottomBarHeight;
            _sheetHost.style.top = TopBarHeight;
            Root.Add(_sheetHost);

            VisualElement Sheet(string title, float width, Action onClose, out VisualElement body)
            {
                var sheet = Ui.Column();
                sheet.pickingMode = PickingMode.Position;
                sheet.style.position = Position.Absolute;
                sheet.style.bottom = 0f;
                sheet.style.left = Length.Percent(50f);
                sheet.style.width = width;
                sheet.style.marginLeft = -width / 2f;
                sheet.style.backgroundColor = Theme.PanelGlass;
                sheet.style.borderTopLeftRadius = 14f;
                sheet.style.borderTopRightRadius = 14f;
                sheet.style.borderTopWidth = 1f;
                sheet.style.borderLeftWidth = 1f;
                sheet.style.borderRightWidth = 1f;
                sheet.style.borderTopColor = Theme.Line;
                sheet.style.borderLeftColor = Theme.Line;
                sheet.style.borderRightColor = Theme.Line;
                Ui.Padding(sheet, 12f, 18f);
                Ui.Shadow(sheet, 14f);
                var header = Ui.Row();
                header.style.marginBottom = 8f;
                var heading = Ui.Text(title, 20f, Theme.Text, true);
                heading.name = "sheet-heading";
                header.Add(heading);
                var spacer = Ui.Box();
                spacer.style.flexGrow = 1f;
                header.Add(spacer);
                header.Add(new IconButton(IconButton.Glyph.Close, "", onClose, 12f));
                Ui.MarkBack(sheet, onClose);
                sheet.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (_overlayKind == OverlayKind.None && _modal == Modal.None &&
                        !_drawerOpen && !_playersOpen)
                        EscapeInPanel(evt, sheet);
                });
                sheet.Add(header);
                body = Ui.Column();
                body.style.flexGrow = 1f;
                body.style.flexShrink = 1f;
                body.style.minHeight = 0f;
                sheet.Add(body);
                sheet.style.display = DisplayStyle.None;
                sheet.style.opacity = 0f;
                _sheetHost.Add(sheet);
                return sheet;
            }

            // Действия: открытый ряд карт и кнопки хода.
            _actionsSheet = Sheet(LocalizationService.Get("game.hud.actions"), ActionsWidth, CloseSheet, out var actionsBody);
            _actionsSheet.name = "match-actions-sheet";
            MenuSkin.Panel(_actionsSheet);
            _actionsSheet.style.borderTopWidth = 3;
            _actionsSheet.style.borderTopColor = Theme.Gold;
            var drawHeader = _actionsSheet[0];
            _drawStep = Ui.Text("", 15, Theme.Gold, true);
            _drawStep.name = "match-draw-step";
            _drawStep.style.marginLeft = 14;
            _drawStep.style.flexShrink = 0;
            drawHeader.Insert(1, _drawStep);
            _drawGuide = Ui.Text("", 15, MenuSkin.Muted);
            _drawGuide.name = "match-draw-guide";
            _drawGuide.style.marginLeft = 12;
            _drawGuide.style.flexShrink = 1;
            _drawGuide.style.minWidth = 0;
            drawHeader.Insert(2, _drawGuide);
            _actionsSheet.style.maxHeight = Length.Percent(100f);
            var actionsRow = Ui.Row();
            _actionsLayoutRow = actionsRow;
            actionsRow.style.alignItems = Align.FlexStart;
            var actionsScroll = new ScrollView(ScrollViewMode.Vertical);
            actionsScroll.style.flexGrow = 1f;
            actionsScroll.style.flexShrink = 1f;
            actionsScroll.style.minHeight = 0f;
            Ui.StyleScroller(actionsScroll);
            actionsBody.Add(actionsScroll);
            actionsScroll.Add(actionsRow);
            _faceUpRow = Ui.Row();
            _faceUpRow.name = "match-market";
            _faceUpRow.style.paddingTop = 6;
            _faceUpRow.style.justifyContent = Justify.Center;
            _faceUpRow.style.marginRight = 18f;
            actionsRow.Add(_faceUpRow);
            var actionButtons = Ui.Column();
            _actionButtons = actionButtons;
            actionButtons.style.minWidth = 0f;
            actionButtons.style.flexShrink = 1f;
            actionButtons.style.flexGrow = 1f;
            actionsRow.Add(actionButtons);
            var firstRow = Ui.Row();
            var secondRow = Ui.Row();
            firstRow.style.flexWrap = Wrap.Wrap;
            secondRow.style.flexWrap = Wrap.Wrap;
            secondRow.style.marginTop = 4f;
            actionButtons.Add(firstRow);
            actionButtons.Add(secondRow);
            UnityEngine.UIElements.Button ActionButton(VisualElement row, string text, Action onClick, ButtonKind kind, bool last = false)
            {
                var button = MenuSkin.Button(text, onClick, kind, 15);
                button.style.minHeight = 48;
                button.style.flexGrow = 1f;
                button.style.flexBasis = 112f;
                button.style.maxWidth = Length.Percent(100f);
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.marginBottom = 4f;
                button.style.paddingLeft = 6f;
                button.style.paddingRight = 6f;
                if (!last) button.style.marginRight = 8f;
                row.Add(button);
                return button;
            }
            _deckButton = ActionButton(firstRow, LocalizationService.Get("game.ui.016"), () => Act(DrawFromDeck), ButtonKind.Primary);
            _luckButton = ActionButton(firstRow, LocalizationService.Get("game.ui.017"), () => Act(() => _game.DrawLuckCard()), ButtonKind.Secondary, true);
            _contractsButton = ActionButton(secondRow, LocalizationService.Get("game.ui.018"), () => Act(() => _game.DrawContracts()), ButtonKind.Secondary);
            _influenceButton = ActionButton(secondRow, LocalizationService.Get("game.ui.019"), ShowInfluenceMenu, ButtonKind.Secondary);
            _tradeButton = ActionButton(secondRow, LocalizationService.Get("game.ui.020"), ShowTradeComposer, ButtonKind.Secondary, true);
            _deckButton.name = "gamepad-draw-deck";
            _luckButton.name = "gamepad-draw-luck";
            _contractsButton.name = "gamepad-draw-contracts";
            _influenceButton.name = "gamepad-spend-influence";
            _tradeButton.name = "gamepad-offer-trade";
            _luckOdds = Ui.Text("", 14, MenuSkin.Muted);
            _luckOdds.style.whiteSpace = WhiteSpace.Normal;
            _luckOdds.style.marginTop = 6f;
            actionButtons.Add(_luckOdds);

            // Контракты: карточки с swipe-навигацией (и выбор новых контрактов).
            _contractsSheet = Sheet(LocalizationService.Get("game.ui.018"), ContractsSheetWidth, CloseSheet, out var contractsBody);
            // Не выше поля: если выбор персонажа и контрактов не помещается — прокрутка.
            _contractsSheet.style.maxHeight = Length.Percent(100f);
            _contractsSheet.name = "game-contracts-sheet";
            MenuSkin.Panel(_contractsSheet);
            _contractsSheet.style.borderTopWidth = 3;
            _contractsSheet.style.borderTopColor = Theme.Gold;
            var contractsScroll = new ScrollView(ScrollViewMode.Vertical);
            contractsScroll.name = "game-contracts-scroll";
            contractsScroll.style.flexShrink = 1f;
            contractsScroll.style.minHeight = 0f;
            Ui.StyleScroller(contractsScroll);
            contractsBody.Add(contractsScroll);
            _contractsBox = Ui.Column();
            contractsScroll.Add(_contractsBox);
            _contractDecision = Ui.Row();
            _contractDecision.name = "contract-decision";
            _contractDecision.style.flexShrink = 0;
            _contractDecision.style.marginTop = 8;
            _contractDecision.style.flexWrap = Wrap.Wrap;
            contractsBody.Add(_contractDecision);
            _contractCarousel = new CardCarousel(ContractCardWidth, 12f);
            _contractCarousel.Snapped += () => _app.Sound.Play(Sfx.Tick, 0.5f);
            _choiceCarousel = new CardCarousel(ContractCardWidth, 12f);
            _choiceCarousel.Snapped += () => _app.Sound.Play(Sfx.Tick, 0.5f);

            // Журнал.
            // Кнопка журнала наверху, поэтому и панель выезжает сверху справа, под верхней полосой.
            _logSheet = Sheet(LocalizationService.Get("game.ui.021"), 640f, CloseSheet, out var logBody);
            _logSheet.name = "match-journal";
            _logSheet.style.height = 406f;
            _logSheet.style.bottom = StyleKeyword.Auto;
            _logSheet.style.top = 0f;
            _logSheet.style.left = StyleKeyword.Auto;
            _logSheet.style.right = 12f;
            _logSheet.style.marginLeft = 0f;
            _logSheet.style.borderTopLeftRadius = 0f;
            _logSheet.style.borderTopRightRadius = 0f;
            MenuSkin.Panel(_logSheet);
            _logSheet.style.borderBottomLeftRadius = 3f;
            _logSheet.style.borderBottomRightRadius = 3f;
            _logSheet.style.borderTopWidth = 0f;
            _logSheet.style.borderBottomWidth = 3f;
            _logSheet.style.borderBottomColor = Theme.Gold;
            _journalSearch = new MenuSearchBar("match-log-search", EnglishUi ? "Search events" : "Поиск по событиям", "", query =>
            {
                _journalTerms = MenuSearchBar.Terms(query);
                FilterJournal();
                _logStick = true;
                Ui.Show(_logNewButton, false);
                ScrollLogToEnd();
            });
            if (Online)
            {
                _onlineJournal = new OnlineJournalStatus();
                logBody.Add(_onlineJournal);
                if (!_net.IsHost)
                {
                    _roadReview = new OnlineRoadReview(roadId =>
                    {
                        if (_sheet != SheetKind.Log || _overlayKind != OverlayKind.None ||
                            _modal != Modal.None || _net.IsClosed || !_map.ReviewRoad(roadId)) return;
                        CloseSheet();
                    });
                    logBody.Add(_roadReview);
                }
            }
            logBody.Add(_journalSearch);
            _journalEmpty = Ui.Text(EnglishUi ? "No matching events" : "Подходящих событий нет", 14, MenuSkin.Muted);
            Ui.Show(_journalEmpty, false);
            logBody.Add(_journalEmpty);
            var logHost = Ui.Column();
            logHost.style.flexGrow = 1f;
            logHost.style.flexShrink = 1f;
            logHost.style.minHeight = 0f;
            logHost.style.overflow = Overflow.Hidden;
            logBody.Add(logHost);
            _logBox = Ui.Column();
            _logPage = new ScrollView(ScrollViewMode.Vertical);
            _logPage.style.flexGrow = 1f;
            _logPage.style.flexShrink = 1f;
            _logPage.style.minHeight = 0f;
            Ui.StyleScroller(_logPage);
            _logPage.Add(_logBox);
            logHost.Add(_logPage);
            // Журнал держится внизу, пока игрок сам не прокрутит его вверх.
            _logPage.verticalScroller.valueChanged += value =>
            {
                _logStick = value >= _logPage.verticalScroller.highValue - 4f;
                if (_logStick && _logNewButton != null) Ui.Show(_logNewButton, false);
            };
            _logPage.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => KeepLogAtEnd());
            _logPage.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => KeepLogAtEnd());
            _logNewButton = Ui.Button(LocalizationService.Get("game.ui.022"), () =>
            {
                _logStick = true;
                Ui.Show(_logNewButton, false);
                ScrollLogToEnd();
            }, ButtonKind.Secondary, 12f);
            _logNewButton.style.position = Position.Absolute;
            _logNewButton.style.bottom = 8f;
            _logNewButton.style.alignSelf = Align.Center;
            Ui.Show(_logNewButton, false);
            logHost.Add(_logNewButton);

            // ---------- Верхняя панель (поверх поля — чтобы тень ложилась на карту)
            _topBar = Ui.Row();
            _topBar.pickingMode = PickingMode.Position;
            _topBar.style.position = Position.Absolute;
            _topBar.style.left = 0f;
            _topBar.style.right = 0f;
            _topBar.style.top = 0f;
            _topBar.style.height = TopBarHeight;
            _topBar.style.backgroundColor = Theme.Panel;
            _topBar.style.borderBottomWidth = 1f;
            _topBar.style.borderBottomColor = Theme.Line;
            Ui.Padding(_topBar, 0f, 16f);
            Ui.Shadow(_topBar, 0f, 12f, 0.5f);
            Root.Add(_topBar);

            _logo = Ui.Text("City Highways", 20f, Theme.Text, true);
            Fonts.Apply(_logo, Fonts.Weight.Logo);
            _logo.style.whiteSpace = WhiteSpace.NoWrap;
            _logo.style.marginRight = 14f;
            _topBar.Add(_logo);
            _logoDivider = Ui.Box();
            _logoDivider.style.width = 1f;
            _logoDivider.style.height = 26f;
            _logoDivider.style.backgroundColor = Theme.Line;
            _logoDivider.style.marginRight = 12f;
            _topBar.Add(_logoDivider);
            _turnLabel = Ui.Text("", 16f, null, true);
            _turnLabel.style.whiteSpace = WhiteSpace.NoWrap;
            _turnLabel.style.overflow = Overflow.Hidden;
            _turnLabel.style.textOverflow = TextOverflow.Ellipsis;
            _turnLabel.tooltip = _turnLabel.text;
            _turnLabel.style.flexShrink = 1f;
            _turnLabel.style.marginRight = 12f;
            _topBar.Add(_turnLabel);

            // Событие круга — цветная «пилюля»; подробности — в подсказке и в меню.
            _eventPill = Ui.Row();
            _eventPill.pickingMode = PickingMode.Position;
            _eventPill.style.backgroundColor = Theme.PanelLight;
            Ui.Radius(_eventPill, 3f);
            Ui.PixelEdges(_eventPill);
            Ui.Padding(_eventPill, 4f, 12f);
            Ui.Border(_eventPill, 1f, Theme.Line);
            Ui.Transitions(_eventPill, "background-color", "border-top-color", "border-bottom-color", "border-left-color", "border-right-color");
            _eventPillDot = Ui.Box();
            _eventPillDot.style.width = 8f;
            _eventPillDot.style.height = 8f;
            _eventPillDot.style.marginRight = 8f;
            Ui.Radius(_eventPillDot, 4f);
            _eventPill.Add(_eventPillDot);
            _eventPillText = Ui.Text("", 13f, null, true);
            _eventPillText.style.whiteSpace = WhiteSpace.NoWrap;
            _eventPillText.style.overflow = Overflow.Hidden;
            _eventPillText.style.textOverflow = TextOverflow.Ellipsis;
            _eventPill.Add(_eventPillText);
            _eventPill.name = "gamepad-hud-event";
            _eventPill.RegisterCallback<ClickEvent>(_ => ToggleDrawer());
            GamepadSelectable.Attach(_eventPill, ToggleDrawer);
            AttachTooltip(_eventPill, () => _game == null ? "" : _eventText.text);
            _topBar.Add(_eventPill);

            var spaceLeft = Ui.Box();
            spaceLeft.style.flexGrow = 1f;
            _topBar.Add(spaceLeft);

            var spaceRight = Ui.Box();
            spaceRight.style.flexGrow = 1f;
            _topBar.Add(spaceRight);

            // Undo is visible but disabled unless the offline replay policy
            // permits reversing the latest action; keyboard/controller focus
            // uses the standard UI Toolkit button path.
            _undoButton = Ui.Button(LocalizationService.Get("game.undo.action"),
                UndoLastAction, ButtonKind.Ghost, 13f);
            _undoButton.name = "gamepad-hud-undo";
            _undoButton.style.marginRight = 6f;
            _undoButton.style.minHeight = 40f;
            _topBar.Add(_undoButton);
            _redoButton = Ui.Button(LocalizationService.Get("game.redo.action"),
                RedoLastAction, ButtonKind.Ghost, 13f);
            _redoButton.name = "gamepad-hud-redo";
            _redoButton.style.marginRight = 6f;
            _redoButton.style.minHeight = 40f;
            _topBar.Add(_redoButton);

            // Журнал — наверху, рядом с меню; панель журнала выезжает сверху справа.
            _logTab = Ui.Button(LocalizationService.Get("game.ui.021"), () => ToggleSheet(SheetKind.Log), ButtonKind.Ghost, 14f);
            _logTab.name = "gamepad-hud-log";
            _logTab.style.marginRight = 8f;
            _logTab.style.minHeight = 40f;
            Ui.Border(_logTab, 0f, Color.clear);
            _logTab.style.borderBottomWidth = 3f;
            Ui.Transitions(_logTab, "background-color", "color", "border-bottom-color");
            _topBar.Add(_logTab);

            _menuButton = new IconButton(IconButton.Glyph.Menu, LocalizationService.Get("game.hud.menu"), ToggleDrawer);
            _menuButton.name = "gamepad-hud-menu";
            _menuButton.style.marginRight = 8f;
            _menuDot = Ui.Box();
            _menuDot.style.position = Position.Absolute;
            _menuDot.style.top = 4f;
            _menuDot.style.right = 4f;
            _menuDot.style.width = 8f;
            _menuDot.style.height = 8f;
            _menuDot.style.backgroundColor = Theme.Accent;
            Ui.Radius(_menuDot, 4f);
            Ui.Show(_menuDot, false);
            _menuButton.Add(_menuDot);
            _topBar.Add(_menuButton);
            var settingsAction = new IconButton(IconButton.Glyph.Gear,
                LocalizationService.Get("game.hud.settings"),
                () => ToggleModal(Modal.Settings));
            settingsAction.name = "gamepad-hud-settings";
            _topBar.Add(settingsAction);

            // ---------- Нижняя полоса: вкладки
            var bottomBar = Ui.Row();
            bottomBar.pickingMode = PickingMode.Position;
            bottomBar.style.position = Position.Absolute;
            bottomBar.style.left = 0f;
            bottomBar.style.right = 0f;
            bottomBar.style.bottom = 0f;
            bottomBar.style.height = BottomBarHeight;
            bottomBar.name = "match-turn-bar";
            bottomBar.style.backgroundColor = MenuSkin.Surface;
            bottomBar.style.borderTopWidth = 1f;
            bottomBar.style.borderTopColor = Theme.Line;
            Ui.Padding(bottomBar, 0f, 14f);
            Ui.Shadow(bottomBar, 0f, 12f, 0.5f);
            Root.Add(bottomBar);

            // Allocate a little more room for the hand on narrow screens.
            var bottomLeft = Ui.Row();
            bottomLeft.style.flexGrow = 1f;
            bottomLeft.style.flexBasis = 0f;
            bottomLeft.style.minWidth = 226f;
            bottomLeft.style.height = Length.Percent(100f);
            bottomBar.Add(bottomLeft);
            var bottomCenter = Ui.Row();
            bottomCenter.style.flexShrink = 0f;
            bottomCenter.style.height = Length.Percent(100f);
            bottomBar.Add(bottomCenter);
            var resourcesRow = Ui.Row();
            resourcesRow.name = "match-resources";
            resourcesRow.style.flexGrow = 1.15f;
            resourcesRow.style.flexBasis = 0f;
            resourcesRow.style.minWidth = 0f;
            resourcesRow.style.height = Length.Percent(100f);
            resourcesRow.style.paddingLeft = 10f;
            bottomBar.Add(resourcesRow);

            UnityEngine.UIElements.Button Tab(VisualElement parent, string text, Action onClick)
            {
                var button = MenuSkin.Button(text, onClick, ButtonKind.Ghost, 15f);
                button.style.marginRight = 8f;
                button.style.minHeight = 52f;
                Ui.Border(button, 0f, Color.clear);
                button.style.borderBottomWidth = 3f;
                Ui.Transitions(button, "background-color", "color", "border-bottom-color", "translate");
                parent.Add(button);
                return button;
            }
            _actionsTab = Tab(bottomLeft, LocalizationService.Get("game.hud.actions"), () => ToggleSheet(SheetKind.Actions));
            _contractsTab = Tab(bottomLeft, LocalizationService.Get("game.hud.contracts"), () => ToggleSheet(SheetKind.Contracts));
            _viewHint = Ui.Text(LocalizationService.Get("game.ui.023"), 12f, Theme.TextDim);
            _viewHint.style.whiteSpace = WhiteSpace.NoWrap;
            _viewHint.style.marginLeft = 10f;
            _viewHint.style.flexShrink = 1f;
            _viewHint.style.overflow = Overflow.Hidden;
            bottomLeft.Add(_viewHint);
            // У кнопки «Игроки» внутри — подпись и портреты игроков из профилей (текст кнопки пустой, иначе наложится).
            _playersTab = Tab(bottomCenter, "", TogglePlayers);
            _actionsTab.name = "gamepad-match-actions";
            _contractsTab.name = "gamepad-match-contracts";
            _playersTab.name = "gamepad-match-players";
            _playersTab.style.marginRight = 0f;
            _playersTab.style.flexDirection = FlexDirection.Row;
            _playersTab.style.alignItems = Align.Center;
            var playersCaption = Ui.Text(LocalizationService.Get("game.hud.players"), 15f, null, true);
            _playersTab.Add(playersCaption);
            _playerChipsRow = Ui.Row();
            _playerChipsRow.style.marginLeft = 6f;
            _playersTab.Add(_playerChipsRow);

            // Ресурсы: карты в руке (деления + число) и оставшиеся участки дороги.
            _resourcesCaption = Ui.Text(LocalizationService.Get("game.hud.resources"), 11f, Theme.TextDim, true);
            _resourcesCaption.style.letterSpacing = 1;
            _resourcesCaption.style.whiteSpace = WhiteSpace.NoWrap;
            _resourcesCaption.style.flexShrink = 0;
            _resourcesCaption.style.marginRight = 10f;
            resourcesRow.Add(_resourcesCaption);
            _handRow = Ui.Row();
            _handRow.name = "match-hand";
            _handRow.style.flexGrow = 1;
            _handRow.style.flexBasis = 0;
            _handRow.style.minWidth = 0;
            _handRow.style.justifyContent = Justify.Center;
            resourcesRow.Add(_handRow);
            foreach (var color in ResourceInfo.Building.Concat(new[] { Resource.Machinery }))
            {
                var chip = new ResourceChip(color);
                var resource = color;
                AttachTooltip(chip, () => ResourceTooltip(resource));
                _hand[color] = chip;
                _handRow.Add(chip);
            }
            var pieces = Ui.Column();
            pieces.pickingMode = PickingMode.Position;
            pieces.style.marginLeft = 6f;
            pieces.style.flexShrink = 0;
            var piecesTop = Ui.Row();
            var piecesCaption = Ui.Text(LocalizationService.Get("game.ui.024"), 11f, Theme.TextDim, true);
            piecesTop.Add(piecesCaption);
            _piecesLabel = Ui.Number("", 14f, Theme.Text, true);
            _piecesLabel.style.marginLeft = 6f;
            piecesTop.Add(_piecesLabel);
            pieces.Add(piecesTop);
            _piecesBar = new ProgressBar(86f, 6f, Theme.Success);
            _piecesBar.style.marginTop = 4f;
            pieces.Add(_piecesBar);
            AttachTooltip(pieces, () => _game == null ? "" : PiecesTooltip());
            resourcesRow.Add(pieces);
            _handTitle = Ui.Text("", 12f, Theme.TextDim, true);
            _handTitle.style.marginLeft = 10f;
            _handTitle.style.maxWidth = 118;
            _handTitle.style.whiteSpace = WhiteSpace.NoWrap;
            _handTitle.style.overflow = Overflow.Hidden;
            _handTitle.style.textOverflow = TextOverflow.Ellipsis;
            resourcesRow.Add(_handTitle);
            resourcesRow.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float width = evt.newRect.width;
                Ui.Show(_resourcesCaption, width >= 725);
                Ui.Show(_handTitle, width >= 850);
                Ui.Show(piecesCaption, width >= 360);
                _piecesBar.style.width = width >= 360 ? 86f : 34f;
            });
            bottomLeft.RegisterCallback<GeometryChangedEvent>(evt => Ui.Show(_viewHint, evt.newRect.width >= 645));
            bottomBar.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                bool tight = evt.newRect.width < 1360;
                Ui.Show(playersCaption, !tight);
                resourcesRow.style.flexGrow = tight ? 1.45f : 1.15f;
                Ui.Padding(_playersTab, 2, tight ? 4 : 12);
            });
            _handRow.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                if (_hand.Count == 0 || evt.newRect.width <= 0) return;
                float slot = Mathf.Min(104, Mathf.Floor(evt.newRect.width / _hand.Count));
                foreach (var item in _hand.Values) item.Fit(slot, BottomBarHeight);
            });


            // ---------- Боковое меню (☰): событие, цели мэрии, правила, выход
            _drawer = Ui.Column();
            _drawer.pickingMode = PickingMode.Position;
            _drawer.style.position = Position.Absolute;
            _drawer.style.right = 12f;
            _drawer.style.top = TopBarHeight + 8f;
            _drawer.style.maxHeight = Length.Percent(80f);
            _drawer.style.width = DrawerWidth;
            _drawer.name = "match-menu";
            MenuSkin.Panel(_drawer);
            _drawer.style.borderTopWidth = 3;
            _drawer.style.borderTopColor = Theme.Gold;
            Ui.Padding(_drawer, 12, 14);
            Ui.Shadow(_drawer, 0f, 16f, 0.55f);
            _drawer.style.display = DisplayStyle.None;
            _drawer.style.opacity = 0f;
            Root.Add(_drawer);

            var drawerHeader = Ui.Row();
            drawerHeader.style.marginBottom = 12f;
            _drawerInfo = Ui.Text("", 19, Theme.Gold, true);
            _drawerInfo.style.whiteSpace = WhiteSpace.Normal;
            drawerHeader.style.flexShrink = 0;
            drawerHeader.Add(_drawerInfo);
            var drawerSpace = Ui.Box();
            drawerSpace.style.flexGrow = 1f;
            drawerHeader.Add(drawerSpace);
            drawerHeader.Add(new IconButton(IconButton.Glyph.Close, "", CloseDrawer, 12f));
            _drawer.Add(drawerHeader);

            _goalsPage = new ScrollView(ScrollViewMode.Vertical) { name = "match-menu-body" };
            _goalsPage.style.flexGrow = 0;
            _goalsPage.style.flexShrink = 1;
            _goalsPage.style.minHeight = 0;
            Ui.StyleScroller(_goalsPage);
            _drawer.Add(_goalsPage);

            var summary = MenuSkin.Card(10);
            summary.style.backgroundColor = MenuSkin.Inset;
            summary.style.flexShrink = 0;
            _drawerMap = Ui.Text("", 15, Theme.Text, true);
            _drawerMap.style.whiteSpace = WhiteSpace.Normal;
            summary.Add(_drawerMap);
            _drawerStep = Ui.Text("", 14, MenuSkin.Muted);
            _drawerStep.style.marginTop = 5;
            _drawerStep.style.whiteSpace = WhiteSpace.Normal;
            summary.Add(_drawerStep);
            _goalsPage.Add(summary);
            _goalsPage.Add(DeckCounters());
            _goalsPage.Add(DrawerShortcuts());

            _eventCard = Ui.Column();
            _eventCard.style.marginBottom = 14f;
            Ui.Padding(_eventCard, 10f, 12f);
            Ui.Radius(_eventCard, 3f);
            _eventCard.style.backgroundColor = MenuSkin.Inset;
            var eventHeader = Ui.Row();
            eventHeader.style.alignItems = Align.Center;
            _eventChip = Ui.Box();
            _eventChip.style.width = 10f;
            _eventChip.style.height = 10f;
            _eventChip.style.marginRight = 8f;
            Ui.Radius(_eventChip, 5f);
            eventHeader.Add(_eventChip);
            _eventTitle = Ui.Text("", 16f, null, true);
            eventHeader.Add(_eventTitle);
            _eventCard.Add(eventHeader);
            _eventText = Ui.Text("", 14f, Theme.TextDim);
            _eventText.style.marginTop = 4f;
            _eventText.style.whiteSpace = WhiteSpace.Normal;
            _eventCard.Add(_eventText);
            Ui.Show(_eventCard, false);
            _goalsPage.Add(_eventCard);
            _goalsTitle = Ui.SectionTitle(LocalizationService.Get("game.ui.026"));
            _goalsPage.Add(_goalsTitle);
            _goalsBox = Ui.Column();
            _goalsPage.Add(_goalsBox);

            var drawerButtons = Ui.Row();
            drawerButtons.style.flexShrink = 0;
            drawerButtons.style.marginTop = 10;
            var rulesButton = MenuSkin.Button(LocalizationService.Get("game.ui.027"), () => ToggleModal(Modal.Rules), ButtonKind.Secondary, 14f);
            rulesButton.style.flexGrow = 1f;
            rulesButton.style.marginRight = 8f;
            drawerButtons.Add(rulesButton);
            var exitButton = MenuSkin.Button(LocalizationService.Get("game.ui.028"), ShowConfirmExit, ButtonKind.Ghost, 14f);
            exitButton.style.flexGrow = 1f;
            drawerButtons.Add(exitButton);
            _drawer.Add(drawerButtons);

            // ---------- Окна: игроки, настройки, правила (затемнение #00000080)
            _modalLayer = Ui.Column();
            Ui.Fill(_modalLayer);
            _modalLayer.pickingMode = PickingMode.Position;
            _modalLayer.style.backgroundColor = Theme.Shade;
            _modalLayer.style.alignItems = Align.Center;
            _modalLayer.style.justifyContent = Justify.Center;
            _modalLayer.style.display = DisplayStyle.None;
            _modalLayer.style.opacity = 0f;
            Ui.MarkBack(_modalLayer, CloseModal);
            _modalLayer.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (_overlayKind == OverlayKind.None && _modal != Modal.None)
                    EscapeInPanel(evt, _modalLayer);
            });
            _modalLayer.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == _modalLayer) CloseModal();
            });
            Root.Add(_modalLayer);

            // ---------- Панель «Игроки»: справа на игровом поле, поле за ней не затемняется.
            var playersDock = Ui.Column();
            playersDock.style.position = Position.Absolute;
            playersDock.style.top = 12f;
            playersDock.style.bottom = 12f;
            playersDock.style.right = 12f;
            playersDock.style.width = PlayersPanelWidth;
            _sheetHost.Add(playersDock);
            _playersPanel = Ui.Column();
            _playersPanel.pickingMode = PickingMode.Position;
            _playersPanel.style.flexShrink = 1f;
            _playersPanel.style.minHeight = 0f;
            _playersPanel.name = "match-players-panel";
            MenuSkin.Panel(_playersPanel);
            _playersPanel.style.borderTopWidth = 3;
            _playersPanel.style.borderTopColor = Theme.Gold;
            Ui.Padding(_playersPanel, 12f, 14f);
            Ui.Shadow(_playersPanel, 14f);
            var playersHeader = Ui.Row();
            playersHeader.style.marginBottom = 8f;
            playersHeader.Add(Ui.Text(LocalizationService.Get("game.hud.players"), 20f, Theme.Text, true));
            var playersHeaderSpace = Ui.Box();
            playersHeaderSpace.style.flexGrow = 1f;
            playersHeader.Add(playersHeaderSpace);
            playersHeader.Add(new IconButton(IconButton.Glyph.Close, "", ClosePlayers, 12f));
            _playersPanel.Add(playersHeader);
            var playersScroll = new ScrollView(ScrollViewMode.Vertical);
            playersScroll.style.flexShrink = 1f;
            playersScroll.style.minHeight = 0f;
            Ui.StyleScroller(playersScroll);
            _playersBox = Ui.Column();
            playersScroll.Add(_playersBox);
            _playersPanel.Add(playersScroll);
            _playersPanel.style.display = DisplayStyle.None;
            _playersPanel.style.opacity = 0f;
            playersDock.Add(_playersPanel);
            _settingsModal = ModalCard(LocalizationService.Get("game.hud.settings"), 480f, out _settingsBody);
            _rulesModal = ModalCard(LocalizationService.Get("game.hud.rules"), 1200f, out _rulesBody);
            if (_setup.IsCampaign)
            {
                _missionModal = ModalCard(CampaignText.T("Mission", "Миссия"), 660f, out _missionBody);
                _missionModal.name = "campaign-live-panel";
                _missionModal.style.backgroundColor = MenuSkin.Surface;
                Ui.Radius(_missionModal, 3f);
            }

            // ---------- Оверлеи и эффекты
            _overlay = new VisualElement();
            Ui.Fill(_overlay);
            _overlay.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == _overlay && (_overlayKind == OverlayKind.Payment || _overlayKind == OverlayKind.Upgrade))
                    HideOverlay();
            });
            Ui.Show(_overlay, false);
            Root.Add(_overlay);

            _fx = Ui.Box();
            Ui.Fill(_fx);
            Root.Add(_fx);
            _effects = new GameFxLifetime(_app.Tweener, _fx);
            _visualEffects = new GameFxVisuals(_effects);

            _tooltip = Ui.Column();
            _tooltip.pickingMode = PickingMode.Ignore;
            _tooltip.style.position = Position.Absolute;
            _tooltip.style.width = 300f;
            _tooltip.name = "road-map-tooltip";
            MenuSkin.Panel(_tooltip);
            _tooltip.style.borderTopColor = Theme.Gold;
            _tooltip.style.borderTopWidth = 3;
            Ui.Padding(_tooltip, 10f, 12f);
            _tooltipText = Ui.Text("", 13f * DisplaySettings.NormalizeUiScale(app.Display?.mapTooltipScale ?? 1f));
            _tooltipText.style.whiteSpace = WhiteSpace.Normal;
            _tooltip.Add(_tooltipText);
            Ui.Show(_tooltip, false);
            _fx.Add(_tooltip);

            _notifications = new GameFxNotifications(_effects, _fx, _eventCard, _eventPill, () => Root.layout.width, TopBarHeight, _statusBanner);

            _gamepadGuide = GamepadControlGuide.Create();
            _gamepadGuide.style.bottom = BottomBarHeight + 8f;
            // Bottom-right help is purely informative and cannot intercept
            // UI clicks. Hide it while the map cursor or a modal is active.
            Root.Add(_gamepadGuide);
            if (_net is ClientSession)
            {
                _recoveryBanner = new OnlineRecoveryBanner(TopBarHeight + 8, _statusBanner);
                Root.Add(_recoveryBanner);
            }
            Root.RegisterCallback<GeometryChangedEvent>(_ => AdaptLayout());
        }

        // ================================================================== Партия

        public void StartNewGame()
        {
            Game game;
            try
            {
                var map = CityHighwaysApp.LoadMap(_setup.mapResourcePath);
                int seed = _setup.daily?.Seed ?? (_setup.IsCoopTraining ? GameSetup.CoopTrainingSeed : UnityEngine.Random.Range(0, int.MaxValue));
                if (_setup.IsCampaign)
                {
                    var mission = CampaignCatalog.Find(_setup.campaignMission);
                    if (mission == null) throw new InvalidOperationException("Unknown campaign mission.");
                    seed = mission.Seed;
                }
                if (_setup.tutorial)
                {
                    // Обучение: одна и та же раздача, без персонажей и лишних правил.
                    seed = 2026;
                    game = new Game(map, _setup.PlayerNames(), GameSetup.TutorialConfig(), seed,
                        new[] { CharacterKind.None, CharacterKind.None });
                }
                else
                {
                    var characters = _setup.ResolveCharacters(new System.Random(seed ^ 0x5bd1e995));
                    game = new Game(map, _setup.PlayerNames(), _setup.CreateConfig(), seed, characters);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                ShowError(e.Message);
                return;
            }
            Begin(game, 0f, _setup.tutorial ? LocalizationService.Get("game.ui.029") : EnglishUi ? $"New game on {DisplayPlace(game.Map.Name)}." : $"Новая партия на карте «{game.Map.Name}».");
        }

        /// <summary>Сетевая партия: Game уже собран сессией (у хоста — новый, у клиента — по данным хоста).</summary>
        public void StartOnline() => StartOnline(null);

        internal void StartOnline(OnlineMatchReturn returning)
        {
            _net.SeatsChanged += () =>
            {
                // Capture takeover and return even when both arrive in one Poll.
                RefreshSeatConnections();
                _seatLooksDirty = true;
                _dirty = true;
            };
            _net.Notice += text => Toast(text, Theme.Gold);
            if (_net is ClientSession client)
                client.HistoryChecked += check =>
                {
                    if (!client.IsClosed && ReferenceEquals(_game, client.Game))
                    {
                        AddLog(_recoveryBanner.Receipt(check));
                        _networkCaptions[_logTotal] = () =>
                        {
                            var text = OnlineRecoveryBanner.ReceiptText(check);
                            return text.title + " · " + text.detail;
                        };
                    }
                };
            _net.Resynced += () =>
            {
                _dirty = _seatLooksDirty = true;
                if (ReferenceEquals(_game, _net.Game)) return;
                if (_game != null)
                {
                    _game.Log -= AddLog;
                    _game.StateChanged -= OnStateChanged;
                }
                int before = _game?.History.Count ?? 0;
                Begin(_net.Game, _playSeconds, null, networkRepair: true);
                _roadReview?.Capture(_game.Map, _game.History, before);
                if (_game.History.Count > before)
                {
                    var summary = OnlineMatchReturn.SeatSummaryText(_game, _net.LocalSeat, before);
                    AddLog(summary());
                    _networkCaptions[_logTotal] = summary;
                }
            };
            _net.Closed += text =>
            {
                if (_game != null && _game.Phase == GamePhase.GameOver) return;
                ShowConnectionLost(text);
            };
            string hostName = _net.Seats[0].name;
            string mapName = _net.Game.Map.Name;
            string Opening()
            {
                string role = _net.IsHost ? LocalizationService.Get("game.ui.032") : LocalizationService.Get("game.ui.033") + hostName;
                string network = _net.Transport is TcpTransport ? "LAN" :
                    _net.Transport is LoopbackTransport ? "Loopback" : _net.Transport.Kind;
                return EnglishUi ? $"Online game ({network}, {role}) on {DisplayPlace(mapName)}."
                    : $"Сетевая партия ({_net.Transport.Kind}, {role}) на карте «{mapName}».";
            }
            int openingIndex = _logTotal + 1;
            Begin(_net.Game, returning?.Played ?? 0f, Opening());
            _networkCaptions[openingIndex] = Opening;
            if (returning != null && !_net.IsClosed)
            {
                var result = returning.Confirmation(_net as ClientSession);
                foreach (var caption in returning.JournalCaptions(_game, result))
                {
                    AddLog(caption());
                    _networkCaptions[_logTotal] = caption;
                }
                _roadReview?.Capture(_game.Map, _game.History, returning.ConfirmedCount);
                bool caution = returning.Unconfirmed && result != ClientSession.MoveConfirmation.Confirmed;
                Toast(returning.Notice(result), caution ? Theme.Gold : Theme.Success);
            }
            if (_net.IsClosed && _game.Phase != GamePhase.GameOver)
                ShowConnectionLost(LocalizationService.Get("menu.invite.disconnected"));
        }

        internal float OnlineSeconds => _playSeconds;

        void ShowConnectionLost(string text)
        {
            _recoveryBanner?.Hide();
            ResetGameEffects();
            if (_net is ClientSession client)
                text = OnlineRecoveryBanner.DisconnectMessage(client.DisconnectedBy, text);
            if (_modal != Modal.None) CloseModal();
            var box = DialogBox(600f);
            box.name = "online-disconnected";
            box.Add(Ui.Text(LocalizationService.Get("game.ui.030"), 22f, Theme.Gold, true));
            var label = Ui.Text(text, 15f, Theme.Text);
            label.enableRichText = false;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 8f;
            label.style.marginBottom = 12f;
            box.Add(label);
            var offer = _app.Interrupted;
            bool available = !_net.IsHost && offer != null && offer.CanReturn;
            if (available)
                box.Add(offer.Panel(() =>
                {
                    if (_overlay.Contains(box) && _app.Net == _net) _app.ReturnFromTable(offer);
                }));
            var leave = MenuSkin.Button(LocalizationService.Get("game.ui.031"), _app.ShowMenu,
                available ? ButtonKind.Secondary : ButtonKind.Primary, 16);
            leave.name = "gamepad-lost-menu";
            Ui.MarkBack(leave, _app.ShowMenu);
            box.Add(leave);
            ShowOverlay(OverlayKind.ConfirmExit, Centered(box), Theme.ShadeOpaque);
            if (_gamepadFocusActive) UiGamepadFocus.FocusFirst(box);
        }

        bool _checkpointFailed;

        void SaveLocalSession()
        {
            if (Online || _game == null || _game.Phase == GamePhase.GameOver || !SaveSystem.AllowsCheckpoint(_setup)) return;
            bool saved = (!_setup.IsCampaign || _setup.campaignOwner == CampaignStorage.Owner(Profiles.Active)) &&
                SaveSystem.TrySave(_setup, _game, _playSeconds, _setup.IsCoopTraining ? null : _coopPanel.Capture(_game), _matchId);
            if (!_setup.IsCampaign) return;
            _checkpointFailed = !saved;
            _dirty = true;
        }

        /// <summary>Продолжить сохранённую партию.</summary>
        public void ContinueGame(SaveFile file)
        {
            Game game;
            try
            {
                var map = CityHighwaysApp.LoadMap(_setup.mapResourcePath);
                game = Game.Load(map, file.game); // по истории команд — точь-в-точь, иначе по снимку
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                // A failed load may be temporary (newer save format, missing map).
                // Never delete a player file merely because this build cannot read it.
                ShowError((EnglishUi ? "Could not load the save. The original file was preserved.\n" : "Не удалось загрузить сохранение. Исходный файл сохранён.\n") + e.Message);
                return;
            }
            _matchId = file.MatchKey;
            Begin(game, file.playSeconds, EnglishUi ? $"Game resumed (saved {file.savedAt})." : $"Партия продолжена (сохранена {file.savedAt}).", assignments: file.coopAssignments, resumed: true);
        }

        void Begin(Game game, float playSeconds, string firstLogLine,
            bool skipTutorialPrompt = false, bool preserveRedoHistory = false, CoopAssignment[] assignments = null,
            bool resumed = false, bool networkRepair = false)
        {
            ResetGameEffects();
            ClearUndoConfirmation();
            if (!preserveRedoHistory)
            {
                ClearRedoHistory();
                _gamepadFocusReturn.Reset();
            }
            _game = game;
            _matchReport = null;
            bool planEnabled = !Online && game.IsCooperative && !_setup.IsCoopTraining && SaveSystem.AllowsCheckpoint(_setup);
            _coopPanel.Bind(game, planEnabled ? assignments : null, planEnabled ? (Action)SaveLocalSession : null);
            _playSeconds = playSeconds;
            _game.Log += AddLog;
            _lastTradeShown = _game.TradeNumber;
            _lastAuctionShown = _game.AuctionNumber;
            _lastWhisperShown = _game.WhisperNumber;
            _lastAccusationShown = _game.AccusationNumber;
            _lastFinalWarningShown = _game.FinalWarningNumber;
            _lastCoopNewsShown = _game.CoopNewsNumber;
            _lastFinalOrderShown = _game.FinalOrderNumber;
            _game.StateChanged += OnStateChanged;

            _bots = new IBot[_game.Players.Count];
            for (int i = 0; i < _bots.Length; i++)
                if (IsRealBot(i)) _bots[i] = _setup.CreateBotForSeat(i, _setup.daily?.BotSeed(i) ?? (_setup.IsCoopTraining ? GameSetup.CoopTrainingSeed + i : UnityEngine.Random.Range(0, int.MaxValue)), Online);

            _map.TiltEnabled = _parisTilt ?? (_app.Display == null || _app.Display.tiltedBoard);
            _map.SetGame(_game);
            // The player legend must use the current game, not names from the last party.
            BuildLayersList();
            // Под экраном загрузки 3D-город строится отдельным шагом (Build3D), чтобы полоса загрузки двигалась.
            bool deferred = DeferStart;
            DeferStart = false;
            if (!deferred) Setup3D();
            ApplyLayers();
            SetupAbilityMarks();
            _minimap.SetGame(_game);
            bool minimap = _app.Display == null || _app.Display.showMinimap;
            _minimap.style.display = minimap ? DisplayStyle.Flex : DisplayStyle.None;
            _minimap.style.opacity = minimap ? 1f : 0f;
            BuildFaceUpRow();
            BuildPlayerRows();
            // Новая партия — панели закрыты, откроются сами, когда понадобятся.
            if (_sheet != SheetKind.None) CloseSheet();
            CloseDrawer();
            CloseModal();
            ClosePlayers();
            _autoSheetKey = null;
            _autoChoiceOpen = false;
            _seenGoalOwners = 0;

            // Keep the journal and pinned contract during a repair.
            // Always discard transient selections.
            if (!networkRepair)
            {
                _logSeenTotal = 0;
                _log.Clear();
                _networkCaptions.Clear();
                _pinnedContracts.Clear();
                _contractFilter = 0;
                _filterViewer = -1;
            }
            _logShownTotal = -1;
            _logStick = true;
            if (!string.IsNullOrEmpty(firstLogLine)) AddLog(firstLogLine);
            _revealedFor = -1;
            _selectionKey = null;
            _selectedContracts.Clear();
            HideOverlay();
            _snapshot = TakeSnapshot();
            _dirty = true;
            // Do not rotate identical data into the backup just for opening a mission.
            _checkpointFailed = false;
            if (!Online && !_setup.tutorial && !(resumed && _setup.IsCampaign)) SaveLocalSession();

            if (_coach != null) _coach.Panel.RemoveFromHierarchy();
            _coach = _setup.tutorial ? new TutorialCoach(_game, _map) : null;
            if (_coach != null) _mapArea.Add(_coach.Panel);
            _coopCoach?.Panel.RemoveFromHierarchy();
            _coopCoach = _setup.IsCoopTraining ? new CoopTrainingCoach(_game) : null;
            if (_coopCoach != null) _mapArea.Add(_coopCoach.Panel);
            bool showTutorial = !skipTutorialPrompt && !Online && !_setup.tutorial && !_setup.practice &&
                HumanCount > 0 && PlayerPrefs.GetInt(TutorialPrefsKey, 0) == 0;
            Action start = () =>
            {
                if (showTutorial) _effects.After(0.5f, () => ShowTutorialStep(0));
                else _effects.After(0.4f, OnTurnStarted);
            };
            // Под экраном загрузки первый ход ждёт, пока экран не уберут (ReleaseStart): боты не ходят, таймер не идёт.
            if (deferred) _pendingStart = start;
            else start();
        }

        /// <summary>
        /// Партия запускается под экраном загрузки: Begin не строит 3D и не начинает первый ход —
        /// это делают Build3D и ReleaseStart отдельными шагами. Сбрасывается в первом же Begin.
        /// </summary>
        public bool DeferStart { get; set; }
        Action _pendingStart;

        /// <summary>Шаг загрузки: построить 3D-город для уже начатой партии.</summary>
        public void Build3D()
        {
            if (_game == null) return;
            Setup3D();
            ApplyLayers();
        }

        /// <summary>Экран загрузки убран — начать первый ход (или первое знакомство с правилами).</summary>
        public void ReleaseStart()
        {
            var start = _pendingStart;
            _pendingStart = null;
            start?.Invoke();
        }

        void RefreshSeatConnections()
        {
            if (_game == null) return;
            float now = Time.unscaledTime;
            bool finished = _game.Phase == GamePhase.GameOver;
            foreach (var chip in _playerChips)
            {
                var indicator = chip?.Connection;
                string message = indicator?.Refresh(_net, now, finished);
                if (message == null) continue;
                AddLog(message);
                Toast(message, indicator.Accent);
            }
        }

        public void Tick(float deltaTime)
        {
            if (_game == null) return;
            if (Online) RefreshSeatConnections();
            if (_sheet == SheetKind.Log) _onlineJournal?.Refresh(_net);

            if (_net is ClientSession client)
            {
                // The normal turn hint also owns the only Pass button.
                if (!client.AwaitingHost && (_sheet == SheetKind.Log || _passButton.style.display.value == DisplayStyle.Flex))
                    _recoveryBanner.Hide();
                else _recoveryBanner.Tick(client, deltaTime);
            }

            // Rebuild localized text on a live language change, including the journal.
            if (_renderedLanguage != LocalizationService.Language)
            {
                _renderedLanguage = LocalizationService.Language;
                _logSheet.Q<Label>("sheet-heading").text = LocalizationService.Get("game.ui.021");
                _roadReview?.RefreshLanguage();
                _journalSearch.RefreshLanguage(EnglishUi ? "Search events" : "Поиск по событиям");
                _journalEmpty.text = EnglishUi ? "No matching events" : "Подходящих событий нет";
                _logNewButton.text = LocalizationService.Get("game.ui.022");
                int first = _logTotal - _log.Count + 1;
                foreach (var caption in _networkCaptions)
                {
                    int index = caption.Key - first;
                    if (index >= 0 && index < _log.Count) _log[index] = caption.Value();
                }
                _logShownTotal = -1;
                // Re-create map layer captions and network button in the active language.
                BuildLayersList();
                _dirty = true;
            }

            _map.Tick(deltaTime);
            TickUndoShortcut();
            if ((_undoButton != null && _undoButton.enabledSelf != CanUndoAction) ||
                (_redoButton != null && _redoButton.enabledSelf != CanRedoAction))
                RefreshUndoButton();
            Sync3D(deltaTime);
            if (_game.Phase != GamePhase.GameOver && (!Online || !_net.IsClosed)) _playSeconds += deltaTime;

            if (_notifications.ExpireFlash(Time.time)) _dirty = true;

            string selectedControllerControl = null;
            var refresh = HudTurnClock.SelectRefresh(_dirty, _timerStatusDirty);
            if (refresh == HudRefreshKind.Full)
            {
                selectedControllerControl = _gamepadFocusActive && Root.panel != null
                    ? (Root.panel.focusController.focusedElement as VisualElement)?.name
                    : null;
                _dirty = false;
                _timerStatusDirty = false;
                using (HudRefreshMarker.Auto()) Refresh();
            }
            else if (refresh == HudRefreshKind.ClockOnly)
            {
                _timerStatusDirty = false;
                using (HudClockMarker.Auto()) RefreshStatusClock(_game.ActingPlayerIndex);
            }

            // A controller can navigate the existing HUD and dialog buttons
            // without invoking or bypassing any game-rule command.
            if (_map.GamepadExitedTargetingThisFrame) _gamepadFocusActive = true;
            VisualElement controllerScope = _overlayKind != OverlayKind.None ? _overlay :
                _modal != Modal.None ? _modalLayer :
                _drawerOpen ? _drawer :
                _playersOpen ? _playersPanel : Root;
            // A rebuilt card, layer row or HUD action may have a new
            // VisualElement instance. Restore only within the active modal
            // scope; never jump back to a blocked underlying HUD control.
            if (UiGamepadFocus.IsStableControllerName(selectedControllerControl))
                UiGamepadFocus.RestoreNamedFocus(
                    Root, controllerScope, selectedControllerControl);
            _gamepadFocusReturn.Update(Root, controllerScope, _gamepadFocusActive);
            UiGamepadFocus.MaintainGameplayFocus(Root, ref _gamepadFocusActive,
                _map.IsGamepadTargeting || _map.GamepadExitedTargetingThisFrame,
                controllerScope);
            GamepadControlGuide.Update(_gamepadGuide,
                GamepadControlGuide.Context.Game,
                UnityEngine.InputSystem.Gamepad.current != null, _gamepadFocusActive,
                _map.IsGamepadTargeting || controllerScope != Root,
                LocalizationService.Language == "en",
                GamepadControlGuide.TextEntryFocused(Root));
            TickTurnTimer(deltaTime);
            TickBots(deltaTime);
        }

        // ---------------------------------------------------------------- 3D-город под картой

        City3DScene _city3D;

        /// <summary>
        /// Построить 3D-город для карты партии (если включён в настройках и рендер его тянет).
        /// Не вышло — остаётся прежняя плоская карта, игра от этого не зависит.
        /// </summary>
        void Setup3D()
        {
            var display = _app.Display;
            bool requested = _paris3D ?? (display == null || display.city3D);
            // Keep camera yaw when changing the art of an existing 3D table.
            if (requested && _city3D != null && ParisPixelBoard.Supports(_setup.mapResourcePath))
                DisposeCity();
            else Release3D();
            _map.CameraTiltDegrees = display != null ? display.tiltDegrees : 38f;
            if (requested)
                _city3D = City3DScene.TryCreate(_game.Map, display != null ? Mathf.Clamp(display.city3DQuality, 0, 2) : 2,
                    pixelParis: _map.PixelParis);
            bool on = _city3D != null;
            _map.Use3D = on;
            var city = _city3D;
            if (on && (display == null || display.city3DQuality > 0) && !Online)
            {
                for (int i = 0; i < _game.Players.Count; i++)
                {
                    var appearance = ConstructionFleetPolicy.ResolveWalker(Profiles.Book, _setup, i,
                        _game.Players[i].Name, Online, IsRealBot(i));
                    if (appearance == null) continue;
                    city.SetProfilePedestrian(appearance, i);
                    break;
                }
            }
            _map.RoadHidden = null;
            if (on) _map.RoadHidden = id => city.IsUnderConstruction(id);
            Root.style.backgroundColor = on ? Color.clear : Theme.Background;
            _app.SetSceneBehind(on);
            RefreshParisViews();
        }

        /// <summary>Убрать 3D-город (выход в меню, новая партия, выключили в настройках).</summary>
        CharacterObservationControl _characterObservationControl;

        void DisposeCity()
        {
            _characterObservationControl?.Sync(null);
            _map.EndCharacterObservation(true);
            _city3D.Dispose();
            _city3D = null;
            _map.RoadHidden = null;
        }

        public void Release3D()
        {
            if (_city3D == null) return;
            DisposeCity();
            _map.Use3D = false;
            RefreshParisViews();
            Root.style.backgroundColor = Theme.Background;
            _app.SetSceneBehind(false);
        }

        void Sync3D(float deltaTime)
        {
            if (_city3D == null || _map.panel == null)
            { _characterObservationControl?.Sync(null); return; }
            var panelSize = _map.panel.visualTree.layout.size;
            if (float.IsNaN(panelSize.x) || float.IsNaN(panelSize.y) || panelSize.x < 10f || panelSize.y < 10f)
            { _characterObservationControl?.Sync(null); return; }
            var game = _game;
            _city3D.Sync(_map.Layout, panelSize, _map.worldBound.position, _map.Light, id => game.IsDistrictOpen(id), deltaTime);
            _city3D.SyncRoads(game, ResolveConstructionFleet);
            // Этап 2 полноценного 3D: бордюры цвета компании, разметка и машины — в сцене.
            _city3D.SyncRoadDetails(game, Palette.PlayerColor, game.Players.Count);
            _city3D.SyncTraffic(game, _map.PulseTime);
            _city3D.SyncPeople(game, _map.PulseTime);
            _characterObservationControl?.Sync(_city3D);
        }

        FleetLivery ResolveConstructionFleet(int owner, Resource? resource)
        {
            if (Online || _game == null || owner < 0 || owner >= _game.Players.Count ||
                (_app.Display != null && _app.Display.city3DQuality == 0)) return null;
            return ConstructionFleetPolicy.Resolve(Profiles.Book, _setup, owner, _game.Players[owner].Name, Online, resource);
        }

        bool TimerEnabled => _setup.turnSeconds > 0;
        /// <summary>Клиент сетевой партии отправил ход и ждёт, пока хост его примет.</summary>
        bool AwaitingHost => Online && _net.AwaitingHost;

        /// <summary>
        /// Таймер хода человека. Идёт, только когда человек может действовать (не во время передачи хода,
        /// анимаций и обучения). Новый отсчёт — с каждым новым ходом или сменой игрока. Время вышло —
        /// ход доигрывает умный бот.
        /// </summary>
        void TickTurnTimer(float deltaTime)
        {
            if (!TimerEnabled || _game.Phase == GamePhase.GameOver) return;
            int acting = _game.ActingPlayerIndex;
            if (acting != _timerPlayer || _game.TurnNumber != _timerTurn
                || (_timerPhase == GamePhase.SetupContracts) != (_game.Phase == GamePhase.SetupContracts))
            {
                _timerPlayer = acting;
                _timerTurn = _game.TurnNumber;
                _timerPhase = _game.Phase;
                _turnTimeLeft = _setup.turnSeconds;
                _timerExpired = false;
                _timerStatusDirty = true;
            }
            if (!HumanToAct || _timerExpired) return;
            if (_overlayKind != OverlayKind.None && _overlayKind != OverlayKind.Payment && _overlayKind != OverlayKind.LuckChoice) return;
            if (_app.Tweener.BlockingCount > 0) return;

            float before = _turnTimeLeft;
            _turnTimeLeft -= deltaTime;
            if (HudTurnClock.NeedsRefresh(before, _turnTimeLeft)) _timerStatusDirty = true;
            if (before > 10f && _turnTimeLeft <= 10f) _app.Sound.Play(Sfx.Bell, 0.4f);
            if (_turnTimeLeft > 0f) return;

            _timerExpired = true;
            string name = _game.Players[acting].Name;
            if (_overlayKind == OverlayKind.Payment || _overlayKind == OverlayKind.LuckChoice) HideOverlay();
            _timeoutBot = _timeoutBot ?? new SmartBot(UnityEngine.Random.Range(0, int.MaxValue));
            int turn = _timerTurn;
            // Бот доигрывает ход этого игрока: до смены игрока или хода (не больше нескольких действий).
            // В сетевой партии — на копии у клиента, с отправкой хосту (Perform), у хоста — сразу.
            Perform(game =>
            {
                var last = ActionResult.Ok();
                for (int i = 0; i < 6 && game.ActingPlayerIndex == acting && game.TurnNumber == turn
                                     && game.Phase != GamePhase.GameOver; i++)
                {
                    last = _timeoutBot.Act(game);
                    if (!last.Success) break;
                }
                return last;
            });
            Toast(string.Format(LocalizationService.Get("game.notice.turn_timeout"), name), Theme.Danger);
            _dirty = true;
        }

        /// <summary>Отметить, что игрок видел журнал до этого места (пока его карты открыты).</summary>
        void MarkLogSeen()
        {
            if (_seenLog == null || _seenLog.Length != _game.Players.Count) _seenLog = new int[_game.Players.Count];
            int acting = _game.ActingPlayerIndex;
            if (acting >= 0 && HumanToAct) _seenLog[acting] = _logTotal;
        }

        /// <summary>Записи журнала, которых игрок ещё не видел (ходы соперников с его прошлого хода).</summary>
        List<string> UnseenLog(int playerIndex)
        {
            if (_seenLog == null || _seenLog.Length != _game.Players.Count) _seenLog = new int[_game.Players.Count];
            int unseen = Mathf.Clamp(_logTotal - _seenLog[playerIndex], 0, _log.Count);
            return _log.Skip(_log.Count - unseen).ToList();
        }

        void TickBots(float deltaTime)
        {
            if (_game.Phase == GamePhase.GameOver
                || _overlayKind == OverlayKind.ConfirmExit
                || _overlayKind == OverlayKind.Tutorial) return;

            // В сетевой партии ботами управляет только хост; клиенты видят их ходы командами.
            if (Online && !_net.IsHost) return;
            int acting = _game.ActingPlayerIndex;
            if (!IsRealBot(acting))
            {
                _botTimer = 0f;
                return;
            }
            // Игрок отключился посреди партии — за его место играет новый бот.
            if (_bots[acting] == null) _bots[acting] = new SmartBot(UnityEngine.Random.Range(0, int.MaxValue));
            // Боты ждут, пока доиграют анимации, — иначе за их ходами не уследить.
            if (_app.Tweener.BlockingCount > 0) return;

            _botTimer += deltaTime;
            if (_botTimer < BotDelay) return;
            _botTimer = 0f;

            if (_bots[acting] is SmartBot planner && !Online && _game.IsCooperative &&
                !_setup.IsCoopTraining && SaveSystem.AllowsCheckpoint(_setup))
                planner.OrderPriority = _coopPanel.Priority;
            var result = _bots[acting].Act(_game);
            if (!result.Success) Flash(result.Error, "game.ui.034");
        }

        // ================================================================== Кто ходит и кто смотрит

        /// <summary>
        /// «Не человек за этим экраном». За одним компьютером — бот; в сетевой партии — любое чужое место
        /// (бот или игрок на другом компьютере): его карт не показываем и за него не ходим.
        /// </summary>
        bool IsBot(int index)
        {
            if (Online) return index != _net.LocalSeat;
            return index >= 0 && index < _setup.players.Count && _setup.players[index].isBot;
        }

        PixelCitizen MatchCitizen(int index)
        {
            if (IsRealBot(index)) return PixelCitizen.BotPortrait(index);
            if (Online) return PixelCitizen.FromNetwork(LookOf(index).Outfit) ?? PixelCitizen.All[0];
            var citizen = ConstructionFleetPolicy.ResolveWalker(Profiles.Book, _setup, index,
                _game.Players[index].Name, false, false)?.Citizen;
            if (citizen == null && ParisPixelBoard.Supports(_setup.mapResourcePath) &&
                index == Profiles.ProgressSeat(_setup)) return PixelCitizen.Selected(Profiles.Active);
            if (citizen == null && (_setup.TrainingMode.HasValue || _setup.IsCampaign)) return PixelCitizen.All[0];
            return citizen;
        }

        VisualElement MatchPortrait(int index, float width, bool head)
        {
            var citizen = MatchCitizen(index);
            if (citizen != null)
            {
                var portrait = new CitizenPortrait(width, head);
                portrait.Set(citizen);
                return portrait;
            }
            var fallback = new CharacterView(width, head);
            fallback.Set(Outfit.Parse(LookOf(index).Outfit));
            return fallback;
        }

        // Keep the seat control (and its focus/tooltip) when a bot takes over or the player returns.
        VisualElement RefreshPortrait(VisualElement old, int index, float size)
        {
            var citizen = MatchCitizen(index);
            if (old is CitizenPortrait pixel && citizen != null)
            {
                pixel.Set(citizen);
                return old;
            }
            if (old is CharacterView human && citizen == null)
            {
                human.Set(Outfit.Parse(LookOf(index).Outfit));
                return old;
            }
            var parent = old.parent;
            int position = parent.IndexOf(old);
            var next = MatchPortrait(index, size, true);
            next.style.backgroundColor = MenuSkin.Inset;
            if (size > 32)
            {
                next.style.marginRight = 10;
                Ui.Border(next, 2, Palette.PlayerColor(index));
            }
            Ui.Radius(next, size > 32 ? 4 : 16);
            old.RemoveFromHierarchy();
            parent.Insert(position, next);
            return next;
        }

        bool IsRealBot(int index)
        {
            if (Online) return _net.IsBotSeat(index);
            return index >= 0 && index < _setup.players.Count && _setup.players[index].isBot;
        }

        int HumanCount => Online ? 1 : _setup.players.Count(p => !p.isBot);

        bool NeedsHandoff
        {
            get
            {
                int acting = _game.ActingPlayerIndex;
                return !Online && _setup.hideCardsBetweenTurns && HumanCount > 1 && acting >= 0 && !IsBot(acting) && _revealedFor != acting;
            }
        }

        int Viewer
        {
            get
            {
                int acting = _game.ActingPlayerIndex;
                if (acting >= 0 && !IsBot(acting)) return acting;
                if (_revealedFor >= 0 && !IsBot(_revealedFor)) return _revealedFor;
                for (int i = 0; i < _game.Players.Count; i++)
                    if (!IsBot(i)) return i;
                return Math.Max(acting, 0);
            }
        }

        bool HumanToAct
        {
            get
            {
                int acting = _game.ActingPlayerIndex;
                return acting >= 0 && !IsBot(acting) && !NeedsHandoff && !AwaitingHost
                       && _overlayKind != OverlayKind.ConfirmExit && _overlayKind != OverlayKind.Tutorial;
            }
        }

        string BotTag(int index)
        {
            if (Online && index >= 0 && index < _net.Seats.Count && OnlineSeatIndicator.Covered(_net.Seats[index]))
                return CampaignText.T(" · Stand-in bot", " · Бот на замене");
            if (Online && !IsRealBot(index)) return index == _net.LocalSeat ? LocalizationService.Get("game.ui.035") : LocalizationService.Get("game.ui.036");
            if (!IsRealBot(index)) return "";
            return index < _setup.players.Count && _setup.players[index].botLevel == BotLevel.Random ? LocalizationService.Get("game.ui.037") : LocalizationService.Get("game.ui.038");
        }

        string WhoActsText(int acting)
        {
            if (AwaitingHost) return LocalizationService.Get("game.ui.039");
            if (IsRealBot(acting)) return LocalizationService.Get("game.ui.040");
            if (Online) return LocalizationService.Get("game.ui.041") + _game.Players[acting].Name + ".";
            return LocalizationService.Get("game.ui.042");
        }

        /// <summary>
        /// Выполнить действие человека за этим экраном. За одним компьютером — сразу. В сетевой партии
        /// действие уходит в сессию: хост выполняет его на настоящей партии, клиент — на копии (_game на
        /// время вызова подменяется копией, поэтому лямбды вида () => _game.BuildRoad(...) работают как есть).
        /// </summary>
        ActionResult Perform(Func<Game, ActionResult> action)
        {
            if (!Online) return action(_game);
            var real = _game;
            return _net.Perform(copy =>
            {
                _game = copy;
                try
                {
                    return action(copy);
                }
                finally
                {
                    _game = real;
                }
            });
        }

        // ================================================================== Действия игрока

        void Act(Func<ActionResult> action)
        {
            if (_game == null) return;
            if (!HumanToAct)
            {
                Flash(WhoActsText(_game.ActingPlayerIndex));
                return;
            }
            var result = Perform(_ => action());
            if (!result.Success) Flash(result.Error);
            else if (AwaitingHost) _dirty = true;
        }

        void OnRoadClicked(Road route, Vector2 position)
        {
            if (_overlayKind != OverlayKind.None) return;
            if (!HumanToAct)
            {
                Flash(WhoActsText(_game.ActingPlayerIndex));
                return;
            }

            switch (_game.Phase)
            {
                case GamePhase.SetupContracts:
                    Flash(LocalizationService.Get("game.ui.043"));
                    return;
                case GamePhase.DrawingSecondCard:
                    Flash(LocalizationService.Get("game.ui.044"));
                    return;
                case GamePhase.ChoosingContracts:
                    Flash(LocalizationService.Get("game.ui.045"));
                    return;
                case GamePhase.ChoosingLuck:
                    Flash(LocalizationService.Get("game.ui.046"));
                    return;
                case GamePhase.RespondingTrade:
                    Flash(LocalizationService.Get("game.ui.047"));
                    return;
                case GamePhase.Bidding:
                    Flash(LocalizationService.Get("game.ui.048"));
                    return;
            }

            // Своя дорога — предлагаем улучшить её до магистрали.
            if (_game.GetRoadOwner(route.Id) == _game.CurrentPlayerIndex)
            {
                var blocker = _game.GetUpgradeBlocker(route.Id);
                if (blocker != null)
                {
                    Flash(blocker);
                    return;
                }
                _map.SelectedRoadId = route.Id;
                ShowRoadPayment(route, _game.GetUpgradeOptions(route.Id), true, false);
                return;
            }

            var options = _game.GetPaymentOptions(route.Id);
            if (_game.CanBuildRoadFree(route.Id))
            {
                // Прорабу всегда предлагаем выбор: бесплатно или картами.
                _map.SelectedRoadId = route.Id;
                ShowRoadPayment(route, options, false, true);
                return;
            }
            if (options.Count == 0)
            {
                Flash(_game.CanPlanRoad(_game.CurrentPlayerIndex, route.Id)
                    ? GameTooltipText.Shortage(_game.CurrentPlayer, route, _game.BuildCost(route))
                    : _game.GetBuildBlocker(route.Id) ?? LocalizationService.Get("game.ui.049"));
                return;
            }
            if (options.Count == 1)
            {
                var only = options[0];
                Act(() => _game.BuildRoad(route.Id, only.Resource, only.Machinery));
                return;
            }
            _map.SelectedRoadId = route.Id;
            ShowRoadPayment(route, options, false, false);
        }

        void OnMapHover(Road route, Vector2 position)
        {
            if (route == null || _overlayKind != OverlayKind.None || _game == null)
            {
                _map.SetConstructionPreview(null, false, false);
                Ui.Show(_tooltip, false);
                return;
            }

            bool canPreview = HumanToAct && _game.Phase == GamePhase.AwaitingAction &&
                              !_game.GetRoadOwner(route.Id).HasValue;
            bool free = canPreview && _game.CanBuildRoadFree(route.Id);
            bool payable = canPreview && _game.GetPaymentOptions(route.Id).Count > 0;
            _map.SetConstructionPreview(canPreview ? route.Id : null, free || payable, free);
            ShowMapTooltip(RoadTooltip(route), position);
        }

        /// <summary>Подсказка рядом с курсором над картой, не вылезая за край поля.</summary>
        void ShowMapTooltip(string text, Vector2 position)
        {
            var local = _fx.WorldToLocal(_map.LocalToWorld(position));
            var mapBounds = _map.worldBound;
            var mapMax = _fx.WorldToLocal(new Vector2(mapBounds.xMax, mapBounds.yMax));
            // Leave a minimum margin on compact windows; avoid a tooltip wider
            // than the available map viewport.
            float tooltipWidth = GameFxTuning.TooltipWidth(mapMax.x);
            if (_tooltipText.text != text || _tooltip.style.width.value.value != tooltipWidth)
            {
                _tooltipText.text = text;
                _tooltip.style.width = tooltipWidth;
                _mapTooltipHeight = _tooltipText.MeasureTextSize(text, tooltipWidth - 26f,
                    VisualElement.MeasureMode.AtMost, 0f, VisualElement.MeasureMode.Undefined).y + 26f;
            }
            var tooltipPosition = GameFxTuning.TooltipPosition(local, mapMax, tooltipWidth, _mapTooltipHeight);
            _tooltip.style.left = tooltipPosition.x;
            _tooltip.style.top = tooltipPosition.y;
            Ui.Show(_tooltip, true);
        }

        float _mapTooltipHeight;



        string RoadTooltip(Road road) => GameTooltipText.Road(_game, road, Viewer, IsBot(Viewer), HumanToAct);

        // ================================================================== Анимации по изменениям

        void OnStateChanged()
        {
            // Any new real game action forks the undo timeline. A stale
            // "Redo" must never replay an older action into this branch.
            ClearRedoHistory();
            var now = TakeSnapshot();
            bool finished = now.Phase == GamePhase.GameOver && (_snapshot == null || _snapshot.Phase != GamePhase.GameOver);
            if (_snapshot != null) AnimateChanges(_snapshot, now);
            _snapshot = now;
            _dirty = true;

            // Автосохранение после каждого хода; по окончании партии — запись статистики.
            if (finished)
            {
                if (!Online && _setup.TrainingMode.HasValue) CityHighwaysApp.FinishTraining(_setup, _game.CoopWon);
                if (_setup.IsCampaign)
                {
                    var mission = CampaignCatalog.Find(_setup.campaignMission);
                    _campaignPassed = mission != null && mission.Passed(_game);
                    _campaignSaved = !_campaignPassed || CampaignStorage.TryComplete(_setup.campaignOwner, mission.Id, mission.Medal(_game));
                    if (_campaignSaved) SaveSystem.Delete(_setup);
                    return; // no ordinary wallet, achievements, stats, replay or cloud records
                }
                // Practice must not delete an existing ordinary checkpoint or award match progression.
                if (_setup.practice)
                {
                    if (_setup.daily != null && !Online && _game.Result != null)
                    {
                        var own = _game.Result.Ranking.FirstOrDefault(r => r.PlayerIndex == 0);
                        _dailyBest = null;
                        if (own != null)
                        {
                            _dailyScore = own.Total;
                            if (_setup.daily.IsArchive)
                            {
                                if (_setup.daily.Owner == CampaignStorage.Owner(Profiles.Active))
                                    _setup.daily.Read(out _dailyBest);
                            }
                            else if (!_setup.daily.Record(CampaignStorage.Owner(Profiles.Active), _dailyScore, out _dailyBest, out _dailyPrevious))
                                _dailyBest = null;
                        }
                    }
                    if (_setup.IsCoopTraining && _game.CoopWon && _setup.players.Count > 0)
                    {
                        var learner = Profiles.Active;
                        if (CoopTrainingCoach.RecordCompletion(learner, true)) Profiles.TrySaveLocal();
                    }
                    return;
                }
                // Сначала профили (они знают, какие достижения открыла партия), потом запись в статистику.
                _profileCredits = Profiles.CreditAfterGame(_game, _setup, Online ? _net.LocalSeat : (int?)null, _matchId, out _rewardsSaved);
                if (_rewardsSaved && !Online && !_setup.tutorial) SaveSystem.Delete(_setup);
                if (!_setup.tutorial)
                {
                    var achievements = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var credit in _profileCredits)
                        if (credit.Unlocked != null && credit.Unlocked.Count > 0)
                            achievements[_game.Players[credit.Seat].Name] =
                                credit.Unlocked.Select(a => a.Title).ToList();
                    // Повтор партии — для «Счётчика партий», рекордов друзей и клуба.
                    int localSeat = Online ? _net.LocalSeat : -1;
                    var replay = Replays.Capture(_game, _setup, _playSeconds, Online, localSeat);
                    string replayId = replay != null && Replays.Store(replay) ? replay.id : null;
                    StatsLog.Append(_game, _setup, _playSeconds, Online, achievements, replayId, _ghost?.Name, _ghost?.Score ?? 0, localSeat,
                        Online ? _net.Seats : null);
                    _matchReport = SocialCloud.ReportGame(_game, _setup, replay, _ghost);
                    RaidFinished(replay);
                }
                else TutorialCoach.MarkDone();
            }
            else if (now.Phase != GamePhase.GameOver && !Online && !_setup.tutorial)
            {
                SaveLocalSession();
            }
        }

        GameFxSnapshot TakeSnapshot() => GameFxSnapshot.Capture(_game);

        void AnimateChanges(GameFxSnapshot before, GameFxSnapshot now)
        {
            // Новые дороги — укладываем участки по одному.
            float claimDuration = 0f;
            foreach (var pair in now.Owners)
            {
                if (before.Owners.ContainsKey(pair.Key)) continue;
                var route = _game.Map.GetRoad(pair.Key);
                AnimateClaim(route);
                claimDuration = Mathf.Max(claimDuration, ClaimDuration(route));
            }

            foreach (var roadId in now.Highways)
                if (before.Owners.ContainsKey(roadId) && !before.Highways.Contains(roadId))
                    StartRoadSweep(roadId, true);

            // Новые карты в руках — летят из открытого ряда или из колоды.
            foreach (var flight in GameFxSnapshot.PlanCardFlights(before.Hands, now.Hands, before.FaceUp, now.FaceUp))
                FlyCard(flight.Player, flight.Resource, flight.FaceUpSlot, flight.Delay);

            if (now.ContractDeck < before.ContractDeck && now.EventNumber == before.EventNumber) _app.Sound.Play(Sfx.Swish);

            // Новое городское событие.
            if (now.EventNumber > before.EventNumber && _game.CurrentEvent != null)
            {
                var cityEvent = _game.CurrentEvent;
                _effects.After(claimDuration + 0.3f, () =>
                {
                    // Спокойная подача: тост, тихий звук, мягкое свечение краёв карты и плавная подсветка карточки события.
                    var color = EventColor(cityEvent.Kind);
                    Toast(string.Format(LocalizationService.Get("game.notice.city_event"), CityEventTitle(cityEvent.Kind)), color);
                    _app.Sound.Play(cityEvent.Kind == CityEventKind.NewDistrict ? Sfx.Fanfare : Sfx.Swish, 0.3f);
                    _map.Flash(color);
                    _map.Repaint();
                    GlowEventCard(color);
                });
            }

            // Кооператив: заказ города выполнен или просрочен.
            if (_game.CoopNewsNumber > _lastCoopNewsShown)
            {
                _lastCoopNewsShown = _game.CoopNewsNumber;
                bool good = _game.LastCoopNewsGood;
                Toast(EnglishUi ? CoopJournalText(_game.LastCoopNews) ?? _game.LastCoopNews : _game.LastCoopNews, good ? Theme.Success : Theme.Danger);
                _app.Sound.Play(good ? Sfx.Fanfare : Sfx.Swish, good ? 0.5f : 0.4f);
                _map.Flash(good ? Theme.Success : Theme.Danger);
            }

            // Финал: «скоро финал», финальный заказ мэрии (открыт / выполнен).
            if (_game.FinalWarningNumber > _lastFinalWarningShown)
            {
                _lastFinalWarningShown = _game.FinalWarningNumber;
                Toast(string.Format(LocalizationService.Get("game.notice.final_soon"), _game.FewestPieces, _game.Config.FinalRoundPieces), Theme.Gold);
            }
            if (_game.FinalOrderNumber > _lastFinalOrderShown)
            {
                _lastFinalOrderShown = _game.FinalOrderNumber;
                var order = _game.FinalOrderRoad;
                if (order != null)
                {
                    string where = $"{LocationName(order.A)} — {LocationName(order.B)}";
                    Toast(_game.FinalOrderWinner >= 0
                        ? string.Format(LocalizationService.Get("game.notice.final_order_completed"), _game.Players[_game.FinalOrderWinner].Name, _game.Config.FinalOrderBonus)
                        : string.Format(LocalizationService.Get("game.notice.final_order_open"), where, _game.Config.FinalOrderBonus), Theme.Gold);
                }
            }

            // Взятки: в начале круга — сколько шептались в прошлом (без имён), и итог обвинения — видно всем.
            if (_game.WhisperNumber > _lastWhisperShown)
            {
                _lastWhisperShown = _game.WhisperNumber;
                Toast(string.Format(LocalizationService.Get("game.notice.whispers"), _game.LastWhisperCount), Theme.TextDim);
            }
            if (_game.AccusationNumber > _lastAccusationShown && _game.LastAccusation != null)
            {
                _lastAccusationShown = _game.AccusationNumber;
                var a = _game.LastAccusation;
                string accuser = _game.Players[a.Accuser].Name, accused = _game.Players[a.Accused].Name;
                Toast(a.Correct
                        ? string.Format(LocalizationService.Get("game.notice.bribe_exposed"), accuser, accused, _game.Config.BribeFineFor(_game.Players.Count) * a.Exposed)
                        : string.Format(LocalizationService.Get("game.notice.false_accusation"), accuser, accused, _game.Config.FalseAccusationFine),
                    a.Correct ? Theme.Danger : Theme.TextDim);
                _app.Sound.Play(a.Correct ? Sfx.Horn : Sfx.Swish, 0.35f);
            }

            // Аукцион мэрии: начало и итог.
            if (_game.AuctionNumber > _lastAuctionShown)
            {
                _lastAuctionShown = _game.AuctionNumber;
                if (_game.Phase == GamePhase.Bidding && _game.AuctionContract != null)
                {
                    Toast(string.Format(LocalizationService.Get("game.notice.auction_open"), ContractTitle(_game.AuctionContract)), Theme.Gold);
                    _app.Sound.Play(Sfx.Fanfare, 0.3f);
                }
                else if (_game.LastAuction != null)
                {
                    var auction = _game.LastAuction;
                    Toast(auction.Winner >= 0
                        ? string.Format(LocalizationService.Get("game.notice.auction_won"), _game.Players[auction.Winner].Name, auction.Price)
                        : LocalizationService.Get("game.notice.auction_empty"), auction.Winner >= 0 ? Theme.Success : Theme.TextDim);
                }
            }

            // Итог сделки.
            if (_game.TradeNumber > _lastTradeShown && _game.LastTrade != null)
            {
                _lastTradeShown = _game.TradeNumber;
                var trade = _game.LastTrade;
                string answer = LocalizationService.Get(_game.LastTradeAccepted ? "game.notice.trade_accepted" : "game.notice.trade_declined");
                Toast(string.Format(LocalizationService.Get("game.notice.trade_result"), _game.Players[trade.To].Name, answer), _game.LastTradeAccepted ? Theme.Success : Theme.TextDim);
            }

            // Открытая карта удачи.
            if (now.LuckNumber > before.LuckNumber && _game.LastLuckCard.HasValue)
            {
                ShowLuckCard(_game.LastLuckCard.Value, _game.LastLuckPlayer, _game.LastLuckResult);
            }

            // Цели мэрии, выполненные первым.
            foreach (var pair in now.GoalOwners)
            {
                if (before.GoalOwners.ContainsKey(pair.Key)) continue;
                var goal = _game.Map.GetGoal(pair.Key);
                string who = _game.Players[pair.Value].Name;
                _effects.After(claimDuration + 0.15f, () =>
                {
                    Toast(string.Format(LocalizationService.Get("game.notice.goal_claimed"), MayorGoalName(goal), who, goal.Points), Theme.Gold);
                    // Салют над серединой карты — цветом компании, взявшей цель.
                    int goalBurst = GameFxTuning.FireworkCount(48, Ui.ReducedMotion);
                    if (goalBurst > 0)
                    {
                        _map.Fireworks(_map.contentRect.center + new Vector2(-80f, -40f), Palette.PlayerColor(pair.Value), goalBurst);
                        _map.Fireworks(_map.contentRect.center + new Vector2(90f, 10f), Theme.Gold, GameFxTuning.FireworkCount(40, false));
                    }
                    _app.Sound.Play(Sfx.Fanfare, 0.7f);
                });
            }

            // Проезд по дорогам того, кто сидит за экраном, и новые пробки.
            int me = Viewer;
            if (before.Earned != null && now.Earned != null && me >= 0 && me < now.Earned.Length && me < before.Earned.Length
                && !IsBot(me) && now.Earned[me] > before.Earned[me])
            {
                int gain = now.Earned[me] - before.Earned[me];
                _effects.After(claimDuration + 0.3f, () =>
                    Toast(string.Format(LocalizationService.Get("game.notice.toll_earned"), gain), Theme.Gold));
            }
            int newJamIndex = 0;
            foreach (var roadId in now.Jammed)
            {
                if (before.Jammed.Contains(roadId)) continue;
                var jammedRoad = _game.Map.GetRoad(roadId);
                if (jammedRoad == null) continue;
                bool mine = now.Owners.TryGetValue(roadId, out var jamOwner) && jamOwner == me && !IsBot(me);
                int jamIndex = newJamIndex++;
                // Avoid simultaneous error toasts: the journal retains every jam,
                // while at most two receive prominent animated alerts.
                if (jamIndex < 2)
                {
                    string text = string.Format(LocalizationService.Get("game.notice.traffic_jam"), LocationName(jammedRoad.A), LocationName(jammedRoad.B)) +
                                  (mine ? LocalizationService.Get("game.notice.jam_upgrade") : string.Format(LocalizationService.Get("game.notice.jam_fee"), _game.Config.JamFee));
                    string alertRoad = roadId;
                    _effects.After(claimDuration + 0.5f + jamIndex * 1.8f, () =>
                    {
                        Toast(text, Theme.Danger);
                        int sparks = GameFxTuning.JamSparks(jamIndex, Ui.ReducedMotion);
                        if (sparks > 0 && IsLaidOut(_map))
                            _map.Fireworks(_map.WorldToLocal(_map.RoadWorldCenter(alertRoad)), Theme.Danger, sparks);
                    });
                }
            }

            // Очки по ходу партии: «+N» / «−N» у строки игрока (дороги, цели, удача, штрафы; проезд — монетками ниже).
            if (before.Points != null && now.Points != null)
                for (int i = 0; i < now.Points.Length && i < before.Points.Length; i++)
                {
                    int diff = now.Points[i] - before.Points[i];
                    if (diff == 0 || i >= _playerRows.Length) continue;
                    var row = PlayerAnchor(i);
                    _effects.After(claimDuration * 0.8f, () => FloatText(row, diff > 0 ? $"+{diff}" : $"{diff}", diff > 0 ? Theme.Success : Theme.Danger));
                }

            // Оплаченные маршруты: свет по пути и монетки владельцам дорог. Свой маршрут виден всегда, чужой —
            // только если за проезд платили (тогда он и так открыт всем).
            int coinWave = 0;
            foreach (var key in now.Completed)
            {
                if (before.Completed.Contains(key)) continue;
                int separator = key.IndexOf(':');
                int payer = int.Parse(key.Substring(0, separator));
                var paidContract = _game.Players[payer].Contracts.FirstOrDefault(c => c.Id == key.Substring(separator + 1));
                var paid = paidContract == null ? null : _game.PaidRouteOf(payer, paidContract);
                if (paid == null) continue;
                bool mine = payer == Viewer && !IsBot(payer);
                if (!mine && paid.Passages.Count == 0) continue;
                float delay = claimDuration + 0.2f + coinWave * 0.9f;
                GlowRoute(paid.Path, Palette.PlayerColor(payer), delay);
                if (paid.Passages.Count > 0) FlyCoins(paid, payer, delay + 0.5f);
                coinWave++;
            }

            // Stagger local contract rewards so concurrent completions do not
            // immediately replace each other in the toast slot.
            int shownContracts = 0;
            // Выполненные контракты того, кто сидит за экраном.
            foreach (var key in now.Completed)
            {
                if (before.Completed.Contains(key)) continue;
                int separator = key.IndexOf(':');
                int playerIndex = int.Parse(key.Substring(0, separator));
                string contractId = key.Substring(separator + 1);
                if (playerIndex != Viewer || IsBot(playerIndex)) continue;

                var contract = _game.Players[playerIndex].Contracts.FirstOrDefault(c => c.Id == contractId);
                if (contract == null) continue;
                var paidCheck = _game.CheckContract(playerIndex, contract);
                int contractToll = paidCheck.Toll + paidCheck.JamFee;
                float noticeDelay = claimDuration + shownContracts++ * 2.0f;
                _effects.After(noticeDelay, () =>
                {
                    string toll = contractToll > 0 ? string.Format(LocalizationService.Get("game.notice.contract_toll"), contractToll, paidCheck.JamFee > 0 ? LocalizationService.Get("game.notice.contract_toll_jam") : "") : "";
                    Toast(string.Format(LocalizationService.Get("game.notice.contract_completed"), ContractTitle(contract), contract.Points, toll), Theme.Success);
                    // Салют над районами контракта.
                    int contractBurst = GameFxTuning.ContractSparksPerDistrict(contract.Districts.Count(), Ui.ReducedMotion);
                    if (contractBurst > 0)
                        foreach (var district in contract.Districts)
                            _map.Fireworks(_map.DistrictScreenCenter(district), Palette.PlayerColor(playerIndex), contractBurst);
                    _app.Sound.Play(Sfx.Ticket);
                });
            }

            if (now.Phase == GamePhase.GameOver && before.Phase != GamePhase.GameOver)
            {
                _effects.After(claimDuration + 0.4f, () => _app.Sound.Play(Sfx.Fanfare));
                return;
            }

            bool turnChanged = now.Acting != before.Acting
                               || (before.Phase == GamePhase.SetupContracts && now.Phase != GamePhase.SetupContracts);
            if (turnChanged) _effects.After(claimDuration + 0.1f, OnTurnStarted);
        }

        void OnTurnStarted()
        {
            if (_game == null || _game.Phase == GamePhase.GameOver) return;
            int acting = _game.ActingPlayerIndex;
            if (acting < 0 || IsBot(acting)) return;

            _app.Sound.Play(Sfx.Bell, 0.6f);
            if (NeedsHandoff) return; // покажется окно передачи хода

            // The mentor and the persistent status already explain this choice.
            if ((_coach != null || _coopCoach != null) && _game.Phase == GamePhase.SetupContracts &&
                _game.Players[acting].CharacterOffer.Count == 0) return;
            var name = _game.Players[acting].Name;
            if (_game.Phase == GamePhase.SetupContracts)
                Toast(_game.ActingPlayerIndex >= 0 && _game.Players[_game.ActingPlayerIndex].CharacterOffer.Count > 0
                    ? string.Format(LocalizationService.Get("game.notice.choose_company"), name)
                    : string.Format(LocalizationService.Get("game.notice.choose_contracts"), name), Theme.Gold);
            else Toast(HumanCount > 1 ? string.Format(LocalizationService.Get("game.notice.player_turn"), name) : LocalizationService.Get("game.notice.your_turn"), Theme.Gold);
        }

        static float ClaimDuration(Road road) => road == null ? 0f : Ui.ReducedMotion ? 0.04f : 0.12f * road.Length + 0.1f;

        void AnimateClaim(Road route)
        {
            if (route == null) return;
            _map.BuildProgress[route.Id] = Ui.ReducedMotion ? 1f : 0f;
            int segments = route.Length;
            int played = 0;

            _effects.Add(ClaimDuration(route), k =>
            {
                _map.BuildProgress[route.Id] = Ui.ReducedMotion ? 1f : k;
                int shown = Mathf.FloorToInt(k * segments + 0.001f);
                if (!Ui.ReducedMotion && shown > played)
                {
                    played = shown;
                    _app.Sound.Play(Sfx.Clack, 0.8f);
                }
            }, () =>
            {
                _map.BuildProgress.Remove(route.Id);
                _app.Sound.Play(Sfx.Horn, 0.6f);
                StartRoadSweep(route.Id, false);
                // Small player-colored completion sparkle. Keep major fireworks for
                // contracts and mayor goals; this should not overwhelm rapid bot turns.
                int sparks = GameFxTuning.FireworkCount(12, Ui.ReducedMotion);
                if (sparks > 0 && IsLaidOut(_map))
                    _map.Fireworks(_map.WorldToLocal(_map.RoadWorldCenter(route.Id)),
                        Palette.PlayerColor(_game.GetRoadOwner(route.Id) ?? 0), sparks);
            });
        }

        void StartRoadSweep(string roadId, bool upgrade)
        {
            if (Ui.ReducedMotion) return;
            // A delayed tween from a previous party must not paint on the next one.
            Game sourceGame = _game;
            _map.RoadSweeps[roadId] = 0f;
            if (upgrade) _map.UpgradeSweeps.Add(roadId);
            else _map.UpgradeSweeps.Remove(roadId);
            _effects.Add(0.65f, k =>
            {
                if (_game != sourceGame || Ui.ReducedMotion) return;
                _map.RoadSweeps[roadId] = k;
                _map.Repaint();
            }, () =>
            {
                if (_game != sourceGame) return;
                _map.RoadSweeps.Remove(roadId);
                _map.UpgradeSweeps.Remove(roadId);
                _map.Repaint();
            }, 0f, false);
        }

        void FlyCard(int playerIndex, Resource color, int faceUpSlot, float delay)
        {
            VisualElement from = faceUpSlot >= 0 ? FaceUpAnchor(faceUpSlot) : DeckAnchor;
            bool toHand = playerIndex == Viewer && !IsBot(playerIndex) && !NeedsHandoff;
            VisualElement to = toHand ? (VisualElement)_hand[color] : PlayerAnchor(playerIndex);
            if (!IsLaidOut(from) || !IsLaidOut(to)) return;

            // Цвет видно, если карта была открытой или летит в руку того, кто смотрит на экран.
            bool reveal = faceUpSlot >= 0 || toHand;
            const float width = 58f;
            const float height = 84f;
            var start = _fx.WorldToLocal(from.worldBound.center) - new Vector2(width / 2f, height / 2f);
            var end = _fx.WorldToLocal(to.worldBound.center) - new Vector2(width / 2f, height / 2f);

            _visualEffects.FlyCard(start, end, width, height, color, reveal, delay,
                () => _app.Sound.Play(Sfx.Card), () =>
                {
                    if (to is ResourceChip chip) chip.Pulse();
                });
        }

        /// <summary>Свет по маршруту контракта на карте (волна от начала к концу, затем гаснет).</summary>
        void GlowRoute(IReadOnlyList<string> path, Color color, float delay)
        {
            if (path == null || path.Count == 0) return;
            var ids = path.ToList();
            _effects.Add(1.8f, k =>
            {
                _map.RoutePath = ids;
                _map.RouteProgress = k;
                _map.RouteColor = color;
            }, () =>
            {
                if (_map.RoutePath == ids) _map.RoutePath = null;
            }, delay, false);
        }

        /// <summary>
        /// Плата за проезд: с каждой чужой дороги маршрута монетка «+N» летит к строке владельца,
        /// у плательщика всплывает «−N»; сбор за пробку — красное «−N» над дорогой (сгорает).
        /// </summary>
        void FlyCoins(PaidRoute route, int payer, float delay)
        {
            if (!IsLaidOut(_map) || !IsLaidOut(_fx)) return;
            int paidRoads = route.Passages.Count(p => p.Toll > 0 && p.Owner >= 0 && p.Owner < _playerRows.Length);
            if (!GameFxTuning.AnimateIndividualCoins(paidRoads, Ui.ReducedMotion))
            {
                // Clear, compact feedback when the settlement is dense or motion is reduced.
                foreach (var owner in route.Passages.Where(p => p.Toll > 0 && p.Owner >= 0 && p.Owner < _playerRows.Length)
                    .GroupBy(p => p.Owner))
                {
                    var target = PlayerAnchor(owner.Key);
                    int earned = owner.Sum(p => p.Toll);
                    _effects.After(delay, () => FloatText(target, $"+{earned}", Theme.Gold));
                }
                if (payer >= 0 && payer < _playerRows.Length)
                {
                    var payerRow = PlayerAnchor(payer);
                    int total = route.Toll + route.JamFee;
                    _effects.After(delay, () => FloatText(payerRow, $"−{total}", Theme.Danger));
                }
                return;
            }

            int index = 0;
            foreach (var passage in route.Passages)
            {
                float start = delay + index++ * 0.22f;
                var from = _fx.WorldToLocal(_map.RoadWorldCenter(passage.RoadId));
                if (passage.JamFee > 0)
                {
                    var burnt = from;
                    _effects.After(start, () => FloatAt(burnt, $"−{passage.JamFee}", Theme.Danger));
                }
                if (passage.Toll <= 0 || passage.Owner < 0 || passage.Owner >= _playerRows.Length) continue;
                var target = PlayerAnchor(passage.Owner);
                if (!IsLaidOut(target)) continue;
                var to = _fx.WorldToLocal(target.worldBound.center);

                _visualEffects.FlyCoin(from, to, passage.Toll, start,
                    () => _app.Sound.Play(Sfx.Coin, 0.7f),
                    () => FloatText(target, $"+{passage.Toll}", Theme.Gold));
            }
            if (payer >= 0 && payer < _playerRows.Length)
            {
                int total = route.Toll + route.JamFee;
                var payerRow = PlayerAnchor(payer);
                _effects.After(delay, () => FloatText(payerRow, $"−{total}", Theme.Danger));
            }
        }

        /// <summary>Всплывающая надпись у правого края элемента (строки игрока): поднимается и гаснет.</summary>
        void FloatText(VisualElement anchor, string text, Color color)
        {
            if (!IsLaidOut(anchor) || !IsLaidOut(_fx)) return;
            var bounds = anchor.worldBound;
            FloatAt(_fx.WorldToLocal(new Vector2(bounds.xMax - 34f, bounds.center.y)), text, color);
        }

        /// <summary>Всплывающая надпись в точке слоя эффектов.</summary>
        void FloatAt(Vector2 at, string text, Color color) => _visualEffects.FloatAt(at, text, color);

        static bool IsLaidOut(VisualElement e) =>
            e != null && e.panel != null && !float.IsNaN(e.worldBound.width) && e.worldBound.width > 1f;

        void ResetGameEffects()
        {
            _effects.Reset();
            _pendingStart = null;
            _notifications.Reset();
            Ui.Show(_tooltip, false);
        }

        void Toast(string text, Color color) => _notifications.Toast(text, color);

        public static Color LuckColor(bool buff) => buff ? Theme.Success : Theme.Danger;

        /// <summary>
        /// Карта удачи: вылетает рубашкой из кнопки «Удача» в центр, переворачивается, показывает эффект
        /// и итог, затем улетает обратно в колоду. Пока карта на экране, боты ждут (анимация блокирующая).
        /// </summary>
        void ShowLuckCard(LuckCardKind kind, int playerIndex, string result)
        {
            if (!IsLaidOut(_luckButton) || !IsLaidOut(_fx)) return;
            bool buff = LuckInfo.IsBuff(kind);
            var color = LuckColor(buff);
            const float width = 230f;
            const float height = 310f;

            var deck = _fx.WorldToLocal(_luckButton.worldBound.center) - new Vector2(width / 2f, height / 2f);
            var center = _fx.WorldToLocal(_map.worldBound.center) - new Vector2(width / 2f, height / 2f);

            var card = Ui.Card(18f);
            card.pickingMode = PickingMode.Ignore;
            card.style.position = Position.Absolute;
            card.style.width = width;
            card.style.height = height;
            card.style.left = deck.x;
            card.style.top = deck.y;
            card.style.opacity = 0f;
            card.style.justifyContent = Justify.Center;
            card.style.alignItems = Align.Center;
            Ui.Radius(card, 16f);

            // Рубашка.
            var back = Ui.Column();
            back.style.alignItems = Align.Center;
            back.Add(Ui.Text("?", 96f, Theme.Gold, true));
            back.Add(Ui.Text(LocalizationService.Get("game.ui.051"), 20f, Theme.Gold, true));
            card.Add(back);

            // Лицо.
            var face = Ui.Column();
            face.style.alignItems = Align.Center;
            face.Add(Ui.Text(buff ? LocalizationService.Get("game.ui.052") : LocalizationService.Get("game.ui.053"), 14f, color, true));
            var title = Ui.Text(LuckCardTitle(kind), 24f, Theme.Text, true);
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.whiteSpace = WhiteSpace.Normal;
            title.style.marginTop = 10f;
            face.Add(title);
            var effect = Ui.Text(LuckCardDescription(kind, _game.Config), 13f, Theme.TextDim);
            effect.style.unityTextAlign = TextAnchor.MiddleCenter;
            effect.style.whiteSpace = WhiteSpace.Normal;
            effect.style.marginTop = 12f;
            face.Add(effect);
            var outcome = Ui.Text(_game.Players[playerIndex].Name + ": " + result, 15f, color, true);
            outcome.style.unityTextAlign = TextAnchor.MiddleCenter;
            outcome.style.whiteSpace = WhiteSpace.Normal;
            outcome.style.marginTop = 18f;
            face.Add(outcome);
            Ui.Show(face, false);
            card.Add(face);

            void SetLook(bool showFace)
            {
                Ui.Show(back, !showFace);
                Ui.Show(face, showFace);
                card.style.backgroundColor = showFace ? Theme.Panel : Theme.PanelLight;
                Ui.Border(card, 3f, showFace ? color : Theme.Gold);
            }
            void SetFlip(float scaleX) => card.style.scale = new Scale(new Vector3(Mathf.Max(0.001f, scaleX), 1f, 1f));
            SetLook(false);
            _effects.Attach(card);

            bool bot = IsBot(playerIndex);
            float hold = bot ? 1.0f : 1.8f;

            if (Ui.ReducedMotion)
            {
                // Preserve readable result, sound and blocking hold without flight or flip.
                SetLook(true);
                SetFlip(1f);
                card.style.left = center.x;
                card.style.top = center.y;
                card.style.opacity = 1f;
                _app.Sound.Play(buff ? Sfx.Bell : Sfx.Error, 0.7f);
                _effects.After(hold, () => _effects.Remove(card), true);
                return;
            }

            // 1. Из колоды в центр.
            _app.Sound.Play(Sfx.Swish, 0.6f);
            _effects.Add(0.35f, k =>
            {
                float e = Ui.EaseOutCubic(k);
                var p = Vector2.Lerp(deck, center, e);
                card.style.left = p.x;
                card.style.top = p.y;
                card.style.opacity = Mathf.Clamp01(k * 3f);
                SetFlip(0.4f + 0.6f * e);
            });
            // 2. Переворот: рубашка сжимается, лицо раскрывается.
            _effects.Add(0.4f, k =>
            {
                if (k < 0.5f) SetFlip(1f - k * 2f);
                else
                {
                    SetLook(true);
                    SetFlip((k - 0.5f) * 2f);
                }
            }, () =>
            {
                SetFlip(1f);
                _app.Sound.Play(buff ? Sfx.Bell : Sfx.Error, 0.7f);
            }, 0.35f);
            // 3. Пауза и обратно в колоду.
            _effects.Add(0.4f, k =>
            {
                float e = Ui.EaseInOutCubic(k);
                var p = Vector2.Lerp(center, deck, e);
                card.style.left = p.x;
                card.style.top = p.y;
                card.style.opacity = 1f - e;
                SetFlip(1f - 0.6f * e);
            }, () => _effects.Remove(card), 0.75f + hold);
        }

        void Flash(string message, string prefixKey = null)
        {
            // Keep the core error and optional prefix untranslated until rendering.
            // A language change must not leave a previously shown error in the old language.
            _notifications.Flash(message, prefixKey, Time.time);
            _app.Sound.Play(Sfx.Error, 0.7f);
            _dirty = true;
        }

        void AddLog(string message)
        {
            _logTotal++;
            _log.Add(message);
            if (_log.Count > LogHistory)
            {
                _networkCaptions.Remove(_logTotal - LogHistory);
                _log.RemoveAt(0);
            }
            _dirty = true;
        }

        // ================================================================== Обновление экрана

        void Refresh()
        {
            if (_game == null) return;
            _turnLabel.text = (_game.Phase == GamePhase.SetupContracts ? LocalizationService.Get("game.ui.054") : LocalizationService.Get("game.ui.055") + _game.TurnNumber)
                              + (_game.Scenario != ScenarioKind.Standard ? " · " + ScenarioMenuLocalization.Title(_game.Scenario) : "")
                              + (_game.IsCooperative ? LocalizationService.Get("game.ui.056") : "");
            // Full localized title remains inspectable when the header truncates.
            _turnLabel.tooltip = _turnLabel.text;
            RefreshEvent();
            RefreshGoals();
            RefreshGhost();
            _coopPanel?.Set(_game, HumanToAct && _game.Phase == GamePhase.AwaitingAction ? _game.ActingPlayerIndex : -1);
            if (_modal == Modal.Dispatch && !_dispatch.Current) CloseModal();
            RefreshTabs();
            _map.RefreshVisibility();
            RefreshFaceUp();
            RefreshPlayers();
            RefreshContracts();
            RefreshLog();
            RefreshStatus();
            RefreshHand();
            _coach?.Update();
            _coopCoach?.Update();
            RefreshOverlays();
            using (HudMapMarker.Auto()) RefreshMap();
            RefreshDrawerInfo();
            AutoPanels();
            RefreshTabs();
            RefreshUndoButton();
            _minimap.Refresh();
        }

        void RefreshDrawerInfo()
        {
            _drawerInfo.text = _game.IsCooperative ? (EnglishUi ? "Cooperative" : "Кооператив")
                : (EnglishUi ? "Competition" : "Соревнование");
            _drawerMap.text = (EnglishUi ? DisplayPlace(_game.Map.Name) : _game.Map.Name) + " · " + (EnglishUi ? "Turn " : "Ход ") + _game.TurnNumber;
            if (_game.Scenario != ScenarioKind.Standard)
                _drawerMap.text += "\n" + (EnglishUi ? ScenarioMenuLocalization.Title(_game.Scenario) : Scenarios.Title(_game.Scenario));
            _drawerStep.text = Instruction(_game.ActingPlayerIndex);
            _deckCounts[0].text = _game.DeckCount.ToString();
            _deckCounts[1].text = _game.DiscardCount.ToString();
            _deckCounts[2].text = _game.ContractDeckCount.ToString();
        }

        void BuildFaceUpRow()
        {
            _faceUpRow.Clear();
            _faceUp = new CardView[_game.FaceUpCards.Count];
            for (int i = 0; i < _faceUp.Length; i++)
            {
                int slot = i;
                var card = new CardView(84, 116, false) { name = "gamepad-market-card-" + slot };
                if (slot > 0) card.style.marginLeft = 8;
                var lockLabel = Ui.Text(EnglishUi ? "First only" : "Только 1-я", 13, Theme.Gold, true);
                lockLabel.name = "market-first-only";
                lockLabel.style.position = Position.Absolute;
                lockLabel.style.left = lockLabel.style.right = 0;
                lockLabel.style.bottom = 10;
                lockLabel.style.backgroundColor = MenuSkin.Inset;
                lockLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
                lockLabel.style.whiteSpace = WhiteSpace.NoWrap;
                Ui.Show(lockLabel, false);
                card.Add(lockLabel);
                void DrawCard() => Act(() => _game.DrawFaceUpCard(slot));
                card.RegisterCallback<ClickEvent>(_ => DrawCard());
                GamepadSelectable.Attach(card, DrawCard,
                    () =>
                    {
                        bool drawing = _game.Phase == GamePhase.AwaitingAction ||
                                       _game.Phase == GamePhase.DrawingSecondCard;
                        bool forbidden = _game.Phase == GamePhase.DrawingSecondCard &&
                                         _game.FaceUpCards[slot] == Resource.Machinery;
                        bool available = GameFxTuning.CanHighlightFaceUp(HumanToAct, drawing,
                            _game.FaceUpCards[slot].HasValue, forbidden);
                        card.style.top = GameFxTuning.FaceUpHoverOffset(available, Ui.ReducedMotion);
                    },
                    () => card.style.top = 0f);
                Ui.Transitions(card, 0.14f, "top");
                card.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    bool drawing = _game.Phase == GamePhase.AwaitingAction || _game.Phase == GamePhase.DrawingSecondCard;
                    bool forbidden = _game.Phase == GamePhase.DrawingSecondCard &&
                                     _game.FaceUpCards[slot] == Resource.Machinery;
                    bool available = GameFxTuning.CanHighlightFaceUp(HumanToAct, drawing,
                        _game.FaceUpCards[slot].HasValue, forbidden);
                    card.style.top = GameFxTuning.FaceUpHoverOffset(available, Ui.ReducedMotion);
                });
                card.RegisterCallback<PointerLeaveEvent>(_ => card.style.top = 0f);
                _faceUp[i] = card;
                _faceUpRow.Add(card);
            }
        }

        void RefreshFaceUp()
        {
            bool canDraw = HumanToAct &&
                           (_game.Phase == GamePhase.AwaitingAction || _game.Phase == GamePhase.DrawingSecondCard);
            for (int i = 0; i < _faceUp.Length; i++)
            {
                var card = _game.FaceUpCards[i];
                bool forbidden = _game.Phase == GamePhase.DrawingSecondCard && card == Resource.Machinery;
                _faceUp[i].Set(card, null, card.HasValue && forbidden);
                bool available = GameFxTuning.CanHighlightFaceUp(
                    HumanToAct, canDraw, card.HasValue, forbidden);
                _faceUp[i].tooltip = !card.HasValue ? "" : forbidden
                    ? (EnglishUi ? "Machinery must be taken first." : "Технику можно взять только первой.")
                    : Palette.CardTitle(card.Value);
                // Keep mouse click validation in Act(), but exclude unavailable
                // cards from controller/tab focus navigation.
                Ui.Show(_faceUp[i].Q("market-first-only"), forbidden);
                _faceUp[i].focusable = available;
                if (!available) _faceUp[i].style.top = 0f;
            }
            _faceUpRow.style.opacity = canDraw ? 1f : 0.7f;

            bool firstCard = _game.Phase == GamePhase.AwaitingAction;
            bool second = _game.Phase == GamePhase.DrawingSecondCard;
            Ui.Show(_drawStep, canDraw);
            Ui.Show(_drawGuide, canDraw);
            _drawStep.text = second ? (EnglishUi ? "Card 2 / 2" : "Карта 2 / 2")
                : (EnglishUi ? "Card 1 / 2" : "Карта 1 / 2");
            _drawGuide.text = second
                ? (EnglishUi ? "Take a resource or draw from the deck. No face-up machinery."
                    : "Возьмите ресурс или карту из колоды. Открытая техника недоступна.")
                : (EnglishUi ? "Take two resources or one face-up machinery card."
                    : "Возьмите два ресурса или одну открытую карту техники.");
            bool two = firstCard && _game.DeckCount + _game.DiscardCount >= 2;
            _deckButton.text = two ? (EnglishUi ? "Draw two from deck" : "Взять две из колоды")
                : (EnglishUi ? "Draw one from deck" : "Взять одну из колоды");
            _deckButton.tooltip = EnglishUi ? $"Deck: {_game.DeckCount} · Discard: {_game.DiscardCount}"
                : $"В колоде {_game.DeckCount} · В сбросе {_game.DiscardCount}";
            Ui.SetEnabled(_deckButton, canDraw && _game.DeckCount + _game.DiscardCount > 0);
            Ui.Show(_luckButton, _game.Config.LuckEnabled);
            // На кнопке — сколько карт осталось до перемешивания; под кнопками — шансы.
            _luckButton.text = LocalizationService.Get("game.ui.017");
            Ui.Show(_luckOdds, _game.Config.LuckEnabled);
            int buffs = _game.LuckBuffsLeft, debuffs = _game.LuckDebuffsLeft;
            if (buffs + debuffs == 0) _luckOdds.text = LocalizationService.Get("game.ui.059");
            else
            {
                int chance = (int)Math.Round(100.0 * buffs / (buffs + debuffs));
                int luckLeft = _game.LuckWillReshuffle ? _game.LuckDiscardCount : _game.LuckDeckCount;
                _luckOdds.text = (EnglishUi ? $"Deck: {_game.DeckCount} · contracts: {_game.ContractDeckCount} · luck cards: {luckLeft} · buff chance: {chance}%" : $"В колоде {_game.DeckCount} · контрактов {_game.ContractDeckCount} · удача {luckLeft}: шанс бафа {chance}%")
                                 + (_game.LuckWillReshuffle ? LocalizationService.Get("game.ui.060") : "")
                                 + (_game.TradeUsedThisTurn ? LocalizationService.Get("game.ui.061") : "")
                                 + (_game.InfluenceUsedThisTurn ? LocalizationService.Get("game.ui.062") : "")
                                 + (HumanToAct && _game.BribeDiscountActive ? LocalizationService.Get("game.ui.063") : "")
                                 + (_game.AnnouncedBribes > 0 ? (EnglishUi ? $" · unreported bribes last round: {_game.AnnouncedBribes}" : $" · нераскрытых взяток прошлого круга: {_game.AnnouncedBribes}") : "");
            }
            Ui.SetEnabled(_luckButton, HumanToAct && _game.CanDrawLuckCard());
            _contractsButton.text = LocalizationService.Get("game.ui.064");
            Ui.SetEnabled(_contractsButton, HumanToAct && _game.Phase == GamePhase.AwaitingAction && _game.ContractDeckCount > 0);
            Ui.Show(_tradeButton, _game.Config.TradesEnabled);
            _tradeButton.text = LocalizationService.Get("game.ui.020");
            Ui.SetEnabled(_tradeButton, HumanToAct && _game.CanProposeTrade());
            Ui.Show(_influenceButton, _game.Config.InfluenceEnabled);
            _influenceButton.text = EnglishUi ? $"Influence {_game.Players[Viewer].Influence}" : $"Влияние {_game.Players[Viewer].Influence}";
            Ui.SetEnabled(_influenceButton, HumanToAct && _game.Phase == GamePhase.AwaitingAction);
        }

        /// <summary>Строка действия в окне влияния: название, описание (или причина, почему нельзя) и кнопка с ценой.</summary>
        VisualElement ActionLine(string title, string description, bool blocked, string price, Action onClick)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 8f;
            var texts = Ui.Column();
            texts.style.flexGrow = 1f;
            texts.style.flexShrink = 1f;
            texts.Add(Ui.Text(title, 15f, Theme.Text, true));
            var text = Ui.Text(description, 12f, blocked ? Theme.Danger : Theme.TextDim);
            text.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(text);
            row.Add(texts);
            var button = Ui.Button(price, onClick, ButtonKind.Primary, 15f);
            button.style.marginLeft = 12f;
            button.style.minWidth = 80f;
            Ui.SetEnabled(button, !blocked);
            row.Add(button);
            return row;
        }

        static string InfluenceTitle(InfluenceAction action)
        {
            if (!EnglishUi) return InfluenceInfo.Title(action);
            switch (action)
            {
                case InfluenceAction.RefreshMarket: return "Refresh Market";
                case InfluenceAction.ExtraContracts: return "Choose Contracts";
                case InfluenceAction.Permit: return "City Hall Permit";
                default: return "Cancel Event";
            }
        }

        string InfluenceDescription(InfluenceAction action)
        {
            if (!EnglishUi) return InfluenceInfo.Describe(action, _game.Config);
            switch (action)
            {
                case InfluenceAction.RefreshMarket:
                    return "Discard all face-up cards and deal a new market. Your turn continues.";
                case InfluenceAction.ExtraContracts:
                    return $"Draw {_game.Config.ContractsDrawn + 1} contracts instead of {_game.Config.ContractsDrawn}, then choose which to keep. This uses your turn.";
                case InfluenceAction.Permit:
                    return "Ignore parade closures and snow construction penalties this turn." +
                           (_game.Config.ScheduledRepairs > 0 ? " You may also build on roads scheduled for repairs." : "");
                default:
                    return "End the current event immediately for all players (except New District).";
            }
        }

        static string BribeTitle(BribeKind kind) => !EnglishUi ? BribeInfo.Title(kind)
            : kind == BribeKind.Discount ? "Expedite Approval" : "Extra Delivery";

        static string BribeDescription(BribeKind kind) => !EnglishUi ? BribeInfo.Describe(kind)
            : kind == BribeKind.Discount ? "Roads cost one fewer card this turn (minimum one)." : "Draw one card immediately; your turn continues normally.";

        /// <summary>Траты влияния, взятки и разоблачения: у каждого — цена, описание и причина, если сейчас нельзя.</summary>
        void ShowInfluenceMenu()
        {
            if (!HumanToAct || _game.Phase != GamePhase.AwaitingAction) return;
            var me = _game.CurrentPlayer;
            var box = DialogBox(600f);
            Ui.Border(box, 2f, Theme.Gold);
            box.Add(Ui.Text(EnglishUi ? $"Influence: {me.Influence}" : $"Влияние: {me.Influence}", 26f, Theme.Gold, true));
            var note = Ui.Text(EnglishUi ? "Spend influence once per turn before your main action. Spending it does not use your turn except when choosing contracts. Influence comes from completed contracts, new districts, City Hall goals, grants and trailing the leader. Influence is not added to your score." : "Раз в ход, до основного действия; ход не тратится (кроме «Контрактов с выбором» — это и есть ход). " +
                               "Влияние дают выполненные контракты, новые районы сети, цели мэрии, «Грант» и отставание от лидера. " +
                               "В очки оно не превращается.", 12f, Theme.TextDim);
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.marginBottom = 12f;
            box.Add(note);

            void Group(string caption, bool city)
            {
                var header = Ui.Text(caption, 15f, Theme.Text, true);
                header.style.marginTop = 6f;
                header.style.marginBottom = 6f;
                box.Add(header);
                foreach (var action in InfluenceInfo.All.Where(a => InfluenceInfo.IsCityAction(a) == city))
                {
                    var chosen = action;
                    int cost = _game.InfluenceCost(action);
                    var blocker = _game.GetInfluenceBlocker(action);
                    var row = Ui.Row();
                    row.style.alignItems = Align.Center;
                    row.style.marginBottom = 8f;
                    var texts = Ui.Column();
                    texts.style.flexGrow = 1f;
                    texts.style.flexShrink = 1f;
                    texts.Add(Ui.Text(InfluenceTitle(action), 15f, Theme.Text, true));
                    var description = Ui.Text(blocker != null ? LocalizationService.TranslateLegacy(blocker) : InfluenceDescription(action), 12f, blocker != null ? Theme.Danger : Theme.TextDim);
                    description.style.whiteSpace = WhiteSpace.Normal;
                    texts.Add(description);
                    row.Add(texts);
                    var button = Ui.Button(EnglishUi ? $"{cost} inf." : $"{cost} вл.", () =>
                    {
                        HideOverlay();
                        Act(() => _game.UseInfluence(chosen));
                    }, ButtonKind.Primary, 15f);
                    button.style.marginLeft = 12f;
                    button.style.minWidth = 80f;
                    Ui.SetEnabled(button, blocker == null);
                    row.Add(button);
                    box.Add(row);
                }
            }
            Group(LocalizationService.Get("game.ui.065"), true);
            Group(LocalizationService.Get("game.ui.066"), false);

            if (_game.BribesAllowed)
            {
                int fine = _game.Config.BribeFineFor(_game.Players.Count);
                var bribeHeader = Ui.Text(LocalizationService.Get("game.ui.067"), 15f, Theme.Text, true);
                bribeHeader.style.marginTop = 6f;
                box.Add(bribeHeader);
                var bribeNote = Ui.Text(EnglishUi ? $"Bribes stay secret until next round, when only their number is announced. You can be accused before that round ends: a correct accusation costs you −{fine} per bribe and rewards the accuser +{_game.Config.BribeWhistleReward} influence. Clues include drawing three or more extra cards or building a road below its usual cost." : $"Сейчас никто ничего не увидит. В начале следующего круга объявят только, сколько было взяток, — без имён. " +
                                        $"До конца того круга вас могут обвинить: угадал — штраф −{fine} за каждую взятку, ему +{_game.Config.BribeWhistleReward} влияния. " +
                                        "Улики против вас — рука выросла на 3+ карты или дорога дешевле своей длины.", 12f, Theme.TextDim);
                bribeNote.style.whiteSpace = WhiteSpace.Normal;
                bribeNote.style.marginBottom = 6f;
                box.Add(bribeNote);
                foreach (var kind in BribeInfo.All)
                {
                    var chosen = kind;
                    var blocker = _game.GetBribeBlocker(kind);
                    box.Add(ActionLine(BribeTitle(kind), blocker != null ? LocalizationService.TranslateLegacy(blocker) : BribeDescription(kind), blocker != null,
                        EnglishUi ? $"{BribeInfo.Cost(kind, _game.Config)} inf." : $"{BribeInfo.Cost(kind, _game.Config)} вл.", () =>
                        {
                            HideOverlay();
                            Act(() =>
                            {
                                var result = _game.Bribe(chosen);
                                if (result.Success) Flash(EnglishUi ? "Bribe paid. It will be announced next round without revealing your identity." : "Взятка дана. О ней узнают в начале следующего круга — но не кто дал.");
                                return result;
                            });
                        }));
                }

                var accuseHeader = Ui.Text(LocalizationService.Get("game.ui.068"), 15f, Theme.Text, true);
                accuseHeader.style.marginTop = 6f;
                box.Add(accuseHeader);
                var accuseNote = Ui.Text(EnglishUi
                    ? (_game.AnnouncedBribes > 0 ? $"Unresolved bribes last round: {_game.AnnouncedBribes}. You can also guess this round’s bribes. Wrong accusation: −{_game.Config.FalseAccusationFine} points." : $"No bribes were announced last round, but you can still accuse someone this round. Wrong accusation: −{_game.Config.FalseAccusationFine} points.")
                    : (_game.AnnouncedBribes > 0 ? $"Нераскрытых взяток прошлого круга: {_game.AnnouncedBribes}. Взятку этого круга тоже можно угадать. Ошибка — −{_game.Config.FalseAccusationFine} вам." : $"О взятках прошлого круга не объявляли, но взятку этого круга угадать можно. Ошибка — −{_game.Config.FalseAccusationFine} вам."), 12f, Theme.TextDim);
                accuseNote.style.whiteSpace = WhiteSpace.Normal;
                accuseNote.style.marginBottom = 6f;
                box.Add(accuseNote);
                var accuseRow = Ui.Row();
                accuseRow.style.flexWrap = Wrap.Wrap;
                foreach (var other in _game.Players.Where(p => p.Index != me.Index))
                {
                    int target = other.Index;
                    var cell = Ui.Column();
                    cell.style.marginRight = 8f;
                    cell.style.marginBottom = 6f;
                    var button = Ui.Button(LocalizationService.Get("game.ui.069") + other.Name, () =>
                    {
                        HideOverlay();
                        Act(() => _game.Accuse(target));
                    }, ButtonKind.Secondary, 13f);
                    Ui.SetEnabled(button, _game.GetAccuseBlocker(target) == null);
                    cell.Add(button);
                    string evidence = _game.SuspicionText(target);
                    var hint = Ui.Text(evidence.Length > 0 ? LocalizationService.Get("game.ui.070") + evidence : LocalizationService.Get("game.ui.071"), 11f,
                        evidence.Length > 0 ? Theme.Gold : Theme.TextDim);
                    hint.style.marginTop = 2f;
                    cell.Add(hint);
                    accuseRow.Add(cell);
                }
                box.Add(accuseRow);
            }

            var close = Ui.Button(LocalizationService.Get("game.ui.072"), HideOverlay, ButtonKind.Ghost, 15f);
            close.style.alignSelf = Align.FlexEnd;
            close.style.marginTop = 6f;
            box.Add(close);
            ShowOverlay(OverlayKind.Influence, Centered(box), Theme.Shade);
        }

        /// <summary>
        /// Игроки: подробные строки — в панели «Игроки» справа на поле (портрет из профиля, способность, очки и участки полосками),
        /// компактные портреты — во вкладке внизу по центру, всегда на виду (туда же летят карты и монетки).
        /// </summary>
        void BuildPlayerRows()
        {
            BuildLooks();
            _playersBox.Clear();
            _playerChipsRow.Clear();
            _playerRows = new PlayerRow[_game.Players.Count];
            _playerChips = new PlayerChip[_game.Players.Count];
            foreach (var player in _game.Players)
            {
                var color = Palette.PlayerColor(player.Index);
                var row = Ui.Column();
                row.style.marginBottom = 8f;
                Ui.Padding(row, 10f, 12f);
                Ui.Radius(row, 3f);
                Ui.Transitions(row, "background-color", "border-top-color", "border-bottom-color", "border-left-color", "border-right-color");

                var line = Ui.Row();
                line.style.alignItems = Align.Center;
                // Только картинка из профиля — без кружка персонажа (персонаж назван в строке имени).
                var portrait = MatchPortrait(player.Index, 56f, true);
                portrait.style.marginRight = 10f;
                portrait.style.backgroundColor = MenuSkin.Inset;
                Ui.Radius(portrait, 4f);
                Ui.Border(portrait, 2f, color);
                line.Add(portrait);
                var badge = new ProfileBadge(16f);
                badge.style.marginRight = 6f;
                line.Add(badge);
                var names = Ui.Column();
                names.style.flexGrow = 1f;
                names.style.flexShrink = 1f;
                var name = Ui.Text("", 16f, null, true);
                name.enableRichText = false;
                name.style.overflow = Overflow.Hidden;
                name.style.textOverflow = TextOverflow.Ellipsis;
                name.style.whiteSpace = WhiteSpace.NoWrap;
                names.Add(name);
                var title = Ui.Text("", 11f, Theme.Gold, true);
                names.Add(title);
                var stats = Ui.Number("", 13f, Theme.TextDim);
                stats.style.marginTop = 2f;
                names.Add(stats);
                line.Add(names);
                var score = Ui.Number("0", 24f, Theme.Text, true);
                score.style.marginLeft = 12f;
                line.Add(score);
                row.Add(line);

                var piecesLine = Ui.Row();
                piecesLine.style.marginTop = 8f;
                var piecesCaption = Ui.Text(LocalizationService.Get("game.ui.024"), 12f, Theme.TextDim);
                piecesCaption.style.width = 70f;
                piecesLine.Add(piecesCaption);
                var pieces = new ProgressBar(PlayersPanelWidth - 140f, 6f, color);
                piecesLine.Add(pieces);
                row.Add(piecesLine);

                var ability = Ui.Text("", 13f, Theme.TextDim);
                ability.style.whiteSpace = WhiteSpace.Normal;
                ability.style.marginTop = 6f;
                row.Add(ability);

                _playersBox.Add(row);
                _playerRows[player.Index] = new PlayerRow
                {
                    Portrait = portrait, Root = row, Name = name, Stats = stats, Ability = ability, Badge = badge, Title = title,
                    Pieces = pieces, Score = score
                };

                // Портрет во вкладке «Игроки»: персонаж из профиля в кольце цвета игрока.
                var chip = Ui.Row();
                chip.pickingMode = PickingMode.Position;
                chip.style.marginLeft = 8f;
                var dot = Ui.Box();
                dot.style.width = 40f;
                dot.style.height = 40f;
                dot.style.backgroundColor = color;
                dot.style.alignItems = Align.Center;
                dot.style.justifyContent = Justify.Center;
                Ui.Radius(dot, 20f);
                Ui.Border(dot, 2f, new Color(0f, 0f, 0f, 0f));
                Ui.Transitions(dot, "scale", "border-top-color", "border-bottom-color", "border-left-color", "border-right-color");
                var face = MatchPortrait(player.Index, 32f, true);
                face.style.backgroundColor = MenuSkin.Inset;
                Ui.Radius(face, 16f);
                dot.Add(face);
                chip.Add(dot);
                if (PlayerIdentity.MarkersEnabled)
                {
                    var seat = Ui.Text(PlayerIdentity.SeatLabel(player.Index), 11f, Theme.Text, true);
                    seat.style.marginLeft = 3f;
                    chip.Add(seat);
                }
                var chipScore = Ui.Number("0", 15f, Theme.Text, true);
                chipScore.style.marginLeft = 5f;
                chip.Add(chipScore);
                int index = player.Index;
                AttachTooltip(chip, () => PlayerTooltip(index));
                _playerChipsRow.Add(chip);
                var item = new PlayerChip { Portrait = face, Root = chip, Dot = dot, Score = chipScore };
                _playerChips[index] = item;
                if (Online && index > 0 && index != _net.LocalSeat)
                {
                    item.Connection = new OnlineSeatIndicator(index, dot, row);
                    item.Connection.Refresh(_net, Time.unscaledTime, _game.Phase == GamePhase.GameOver);
                }
            }
        }

        string PlayerTooltip(int index) => GameTooltipText.Player(_game, index, BotTag(index));

        void RefreshPlayers()
        {
            if (_seatLooksDirty)
            {
                // Seats can carry new cosmetics after reconnect. Keep existing HUD controls and focus.
                BuildLooks();
                foreach (var player in _game.Players)
                {
                    int i = player.Index;
                    _playerRows[i].Portrait = RefreshPortrait(_playerRows[i].Portrait, i, 56);
                    _playerChips[i].Portrait = RefreshPortrait(_playerChips[i].Portrait, i, 32);
                }
            }
            foreach (var player in _game.Players)
            {
                var row = _playerRows[player.Index];
                var data = GameHudReadout.Player(_game, player, BotTag(player.Index));
                bool active = data.Active;
                row.Name.text = PlayerIdentity.Label(player.Index, data.Name);
                row.Name.tooltip = row.Name.text;
                row.Ability.text = data.Ability;
                Ui.Show(row.Ability, data.HasAbility);
                string scoreText = data.Score.ToString();
                row.Score.text = scoreText;
                row.Stats.text = data.Stats;
                row.Pieces.Set(data.PiecesRatio);
                row.Root.style.backgroundColor = active ? MenuSkin.Blue : MenuSkin.Inset;
                var look = LookOf(player.Index);
                var frame = Profiles.FrameColor(look.Frame);
                bool framed = frame.a > 0f;
                Ui.Border(row.Root, active || framed ? 2f : 1f, active ? Palette.PlayerColor(player.Index) : framed ? frame : Theme.Line);
                row.Badge.Set(look.Emblem, framed ? frame : new Color(0.98f, 0.78f, 0.25f));
                row.Title.text = Profiles.TitleText(look.Title);
                Ui.Show(row.Title, row.Title.text.Length > 0);

                var chip = _playerChips[player.Index];
                chip.Score.text = scoreText;
                Ui.Border(chip.Dot, 2f, active ? Color.white : new Color(0f, 0f, 0f, 0f));
                chip.Dot.style.scale = new Scale(active ? new Vector3(1.15f, 1.15f, 1f) : Vector3.one);
            }
        }

        void RefreshStatus()
        {
            int acting = _game.ActingPlayerIndex;
            if (acting >= 0)
            {
                _statusChip.style.backgroundColor = Palette.PlayerColor(acting);
                _statusName.text = PlayerIdentity.Label(acting, _game.Players[acting].Name + BotTag(acting));
            }
            else
            {
                _statusChip.style.backgroundColor = Theme.Gold;
                _statusName.text = LocalizationService.Get("game.ui.091");
            }

            RefreshStatusClock(acting);
            if (_setup.IsCampaign)
            {
                var mission = CampaignCatalog.Find(_setup.campaignMission);
                if (mission != null && _campaignGoal != null)
                {
                    _campaignGoal.style.color = _checkpointFailed ? new Color(1f, .58f, .48f) : Theme.Gold;
                    _campaignGoal.text = _checkpointFailed
                        ? CampaignText.T("Autosave failed · Retry  ›", "Не сохранено · Повторить  ›")
                        : CampaignText.T("Mission · ", "Миссия · ") + CampaignText.LiveGoal(mission, _game) + "  ›";
                    if (_modal == Modal.Mission)
                    {
                        if (_game.Phase == GamePhase.GameOver) CloseModal();
                        else _refreshMission?.Invoke();
                    }
                    _campaignGoal.tooltip = CampaignText.MissionTitle(mission) + " · " + CampaignText.Goal(mission);
                }
            }
            MarkLogSeen();
            _finalRound.text = FinalText();
            _finalRound.style.color = _game.IsFinalRound ? Theme.Gold : Theme.TextDim;
            Ui.Show(_finalRound, _finalRound.text.Length > 0 && _game.Phase != GamePhase.GameOver);
            _flashLabel.text = _notifications.FlashText;
            Ui.Show(_flashLabel, _notifications.HasFlash);
            Ui.Show(_passButton, HumanToAct && _game.Phase == GamePhase.AwaitingAction && !_game.HasAnyLegalAction());
        }

        void RefreshStatusClock(int acting)
        {
            HudTurnClock.Render(_statusText, Instruction(acting),
                TimerEnabled && HumanToAct && !_timerExpired, _turnTimeLeft, EnglishUi);
        }

        string Instruction(int acting) => acting < 0
            ? GameHudReadout.Instruction(_game, acting, false, false, false, false)
            : GameHudReadout.Instruction(_game, acting, AwaitingHost, IsRealBot(acting), IsBot(acting), NeedsHandoff);

        /// <summary>Ресурсы в верхней панели: деления по картам в руке и полоска оставшихся участков.</summary>
        void RefreshHand()
        {
            var viewer = _game.Players[Viewer];
            bool hidden = NeedsHandoff;
            _handTitle.text = hidden ? LocalizationService.Get("game.ui.103") : HumanCount > 1 ? viewer.Name : "";
            _handTitle.tooltip = _handTitle.text;
            foreach (var pair in _hand) pair.Value.Set(viewer.CardCount(pair.Key), hidden);

            int start = Math.Max(1, _game.Config.RoadPiecesFor(_game.Players.Count));
            _piecesLabel.text = viewer.RoadPieces.ToString();
            bool low = viewer.RoadPieces <= _game.Config.FinalWarningPieces;
            _piecesBar.Set(viewer.RoadPieces / (float)start, low ? Theme.Danger : Theme.Success);
        }

        void RefreshMap()
        {
            // A preview must never survive the end of a construction action
            // or remain underneath a modal dialog.
            if (!HumanToAct || _game.Phase != GamePhase.AwaitingAction ||
                _overlayKind != OverlayKind.None)
                _map.SetConstructionPreview(null, false, false);
            _map.Affordable.Clear();
            if (HumanToAct && _game.Phase == GamePhase.AwaitingAction && _overlayKind == OverlayKind.None)
            {
                foreach (var route in _game.Map.Roads)
                    if (_game.GetPaymentOptions(route.Id).Count > 0 || _game.CanBuildRoadFree(route.Id)) _map.Affordable.Add(route.Id);
            }
            _map.Interactive = _overlayKind == OverlayKind.None;
            _map.RefreshCoopRoute();
        }

        // ================================================================== Оверлеи

        void RefreshOverlays()
        {
            if (_overlayKind == OverlayKind.ConfirmExit || _overlayKind == OverlayKind.Tutorial) return;

            if (_game.Phase == GamePhase.GameOver)
            {
                if (_overlayKind != OverlayKind.GameOver)
                {
                    // Даём доиграть последнюю анимацию, потом показываем итоги.
                    _overlayKind = OverlayKind.GameOver;
                    _effects.After(1.2f, ShowGameOver);
                }
                return;
            }

            if (NeedsHandoff)
            {
                int acting = _game.ActingPlayerIndex;
                if (_overlayKind != OverlayKind.Handoff || _overlayPlayer != acting) ShowHandoff(acting);
                return;
            }

            if (_overlayKind == OverlayKind.Handoff) HideOverlay();
            if (_game.Phase == GamePhase.ChoosingLuck && HumanToAct)
            {
                if (_overlayKind != OverlayKind.LuckChoice) ShowLuckChoice();
                return;
            }
            if (_overlayKind == OverlayKind.LuckChoice) HideOverlay();
            if (_game.Phase == GamePhase.RespondingTrade && HumanToAct)
            {
                if (_overlayKind != OverlayKind.TradeRespond) ShowTradeResponse();
                return;
            }
            if (_overlayKind == OverlayKind.TradeRespond) HideOverlay();
            if (_game.Phase == GamePhase.Bidding && HumanToAct)
            {
                if (_overlayKind != OverlayKind.Auction || _overlayPlayer != _game.ActingPlayerIndex) ShowAuction();
                return;
            }
            if (_overlayKind == OverlayKind.Auction) HideOverlay();
            if ((_overlayKind == OverlayKind.TradeCompose || _overlayKind == OverlayKind.Upgrade)
                && (!HumanToAct || _game.Phase != GamePhase.AwaitingAction)) HideOverlay();
            if (_overlayKind == OverlayKind.Payment && (!HumanToAct || _game.Phase != GamePhase.AwaitingAction)) HideOverlay();
        }

        void ShowOverlay(OverlayKind kind, VisualElement content, Color background)
        {
            _overlay.Clear();
            _overlay.style.backgroundColor = background;
            _overlay.Add(content);
            Ui.Show(_overlay, true);
            Ui.Show(_tooltip, false);
            _map.SetConstructionPreview(null, false, false);
            _overlayKind = kind;
            _map.Interactive = false;
            _map.Affordable.Clear();
            if (kind != OverlayKind.Payment && kind != OverlayKind.Upgrade) _map.SelectedRoadId = null;
        }

        void HideOverlay()
        {
            _overlay.Clear();
            Ui.Show(_overlay, false);
            _overlayKind = OverlayKind.None;
            _overlayPlayer = -1;
            _map.Interactive = true;
            _map.SelectedRoadId = null;
            _map.SetConstructionPreview(null, false, false);
            _dirty = true;
        }

        static VisualElement Centered(VisualElement box)
        {
            var holder = Ui.Column();
            Ui.Fill(holder);
            holder.style.alignItems = Align.Center;
            holder.style.justifyContent = Justify.Center;
            holder.Add(box);
            return holder;
        }

        VisualElement DialogBox(float width)
        {
            var box = Ui.Card(28f);
            box.pickingMode = PickingMode.Position;
            box.style.width = width;
            box.style.backgroundColor = Theme.Panel;
            Ui.Radius(box, 14f);
            return box;
        }

        void ShowRoadPayment(Road route, IReadOnlyList<PaymentOption> options, bool upgrade, bool free)
        {
            var kind = upgrade ? OverlayKind.Upgrade : OverlayKind.Payment;
            var game = _game;
            int player = game.CurrentPlayerIndex, turn = game.TurnNumber;
            VisualElement box = null;
            box = RoadPaymentPanel(game, route, options, upgrade, free, Pay, HideOverlay);
            var holder = Centered(box);
            holder.pickingMode = PickingMode.Ignore;
            ShowOverlay(kind, holder, Theme.Shade);

            void Pay(PaymentOption? choice)
            {
                if (_overlayKind != kind || box.panel == null) return;
                bool valid = _game == game && HumanToAct && game.CurrentPlayerIndex == player &&
                    game.TurnNumber == turn && game.Phase == GamePhase.AwaitingAction;
                HideOverlay();
                if (!valid) return;
                // Perform swaps _game for the network command copy. Never spend from the captured snapshot.
                if (!choice.HasValue)
                {
                    if (free && !upgrade) Act(() => _game.BuildRoadFree(route.Id));
                    return;
                }
                var payment = choice.Value;
                Act(() => upgrade
                    ? _game.UpgradeRoad(route.Id, payment.Resource, payment.Machinery)
                    : _game.BuildRoad(route.Id, payment.Resource, payment.Machinery));
            }
        }

        /// <summary>
        /// Колода: в начале хода одним нажатием берутся сразу две карты вслепую (это всё равно ход «взять карты»).
        /// Если первая карта уже взята (открытая или удача) — берётся одна, вторая.
        /// </summary>
        ActionResult DrawFromDeck()
        {
            int player = _game.CurrentPlayerIndex;
            var result = _game.DrawCardFromDeck();
            if (result.Success && _game.Phase == GamePhase.DrawingSecondCard && _game.CurrentPlayerIndex == player
                && _game.DeckCount + _game.DiscardCount > 0)
                result = _game.DrawCardFromDeck();
            return result;
        }

        void ShowLuckChoice()
        {
            var box = DialogBox(640f);
            box.style.alignItems = Align.Center;
            Ui.Border(box, 3f, Theme.Gold);
            box.Add(Ui.Text(LocalizationService.Get("game.ui.105"), 24f, Theme.Gold, true));
            var note = Ui.Text(LocalizationService.Get("game.ui.106"), 13f, Theme.TextDim);
            note.style.marginTop = 4f;
            note.style.marginBottom = 16f;
            box.Add(note);

            var row = Ui.Row();
            var choice = _game.PendingLuckChoice;
            for (int i = 0; i < choice.Count; i++)
            {
                int index = i;
                var kind = choice[i];
                bool buff = LuckInfo.IsBuff(kind);
                var color = LuckColor(buff);

                var card = Ui.Card(16f);
                card.pickingMode = PickingMode.Position;
                card.style.width = 260f;
                card.style.minHeight = 220f;
                card.style.alignItems = Align.Center;
                card.style.justifyContent = Justify.Center;
                card.style.backgroundColor = Theme.PanelLight;
                if (i == 0) card.style.marginRight = 16f;
                Ui.Radius(card, 14f);
                Ui.Border(card, 3f, color);
                card.Add(Ui.Text(buff ? LocalizationService.Get("game.ui.052") : LocalizationService.Get("game.ui.053"), 13f, color, true));
                var title = Ui.Text(LuckCardTitle(kind), 22f, Theme.Text, true);
                title.style.marginTop = 8f;
                title.style.unityTextAlign = TextAnchor.MiddleCenter;
                title.style.whiteSpace = WhiteSpace.Normal;
                card.Add(title);
                bool insured = !buff && _game.CurrentPlayer.Character == CharacterKind.Insurer;
                var text = Ui.Text(insured ? (EnglishUi ? $"Insurance: only −{_game.Config.InsurerFine} pt." : $"Страховка: только −{_game.Config.InsurerFine} очко.") : LuckCardDescription(kind, _game.Config), 13f, Theme.TextDim);
                text.style.marginTop = 10f;
                text.style.unityTextAlign = TextAnchor.MiddleCenter;
                text.style.whiteSpace = WhiteSpace.Normal;
                card.Add(text);
                var take = Ui.Button(LocalizationService.Get("game.ui.107"), () =>
                {
                    HideOverlay();
                    Act(() => _game.ChooseLuckCard(index));
                }, buff ? ButtonKind.Primary : ButtonKind.Secondary, 15f);
                take.style.marginTop = 14f;
                card.Add(take);
                card.RegisterCallback<ClickEvent>(_ =>
                {
                    if (_overlayKind != OverlayKind.LuckChoice) return;
                    HideOverlay();
                    Act(() => _game.ChooseLuckCard(index));
                });
                row.Add(card);
            }
            box.Add(row);
            ShowOverlay(OverlayKind.LuckChoice, Centered(box), Theme.Shade);
        }

        int _lastTradeShown;
        int _lastAuctionShown;
        int _lastWhisperShown;
        /// <summary>Наставник обучающей партии (null — обычная партия).</summary>
        TutorialCoach _coach;
        CoopTrainingCoach _coopCoach;
        int _lastFinalWarningShown;
        int _lastCoopNewsShown;
        CoopPanel _coopPanel;
        int _lastFinalOrderShown;
        int _lastAccusationShown;

        /// <summary>Тайная ставка на аукционе мэрии: контракт, бонус, своё влияние; кто уже поставил — без сумм.</summary>
        void ShowAuction()
        {
            var contract = _game.AuctionContract;
            if (contract == null) return;
            int bidder = _game.ActingPlayerIndex;
            var me = _game.Players[bidder];
            int bid = Math.Min(me.Influence, Math.Max(1, me.Influence / 3));

            var box = DialogBox(580f);
            box.style.alignItems = Align.Center;
            Ui.Border(box, 3f, Theme.Gold);
            box.Add(Ui.Text(LocalizationService.Get("game.ui.108"), 13f, Theme.TextDim, true));
            var title = Ui.Text(ContractTitle(contract), 26f, Theme.Gold, true);
            title.style.marginTop = 6f;
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.whiteSpace = WhiteSpace.Normal;
            box.Add(title);
            var value = Ui.Text(EnglishUi ? $"{contract.Points} points. Complete it by the end to earn another +{_game.Config.AuctionBonus}; fail and lose {contract.Points} points, just like a normal contract." : $"{contract.Points} очков, а выполнен к концу партии — ещё +{_game.Config.AuctionBonus}. Не выполнен — −{contract.Points}, как обычный контракт.", 15f, Theme.Text);
            value.style.whiteSpace = WhiteSpace.Normal;
            value.style.unityTextAlign = TextAnchor.MiddleCenter;
            value.style.marginTop = 8f;
            box.Add(value);
            var rules = Ui.Text(LocalizationService.Get("game.ui.109"), 12f, Theme.TextDim);
            rules.style.whiteSpace = WhiteSpace.Normal;
            rules.style.unityTextAlign = TextAnchor.MiddleCenter;
            rules.style.marginTop = 8f;
            box.Add(rules);

            var done = _game.Players.Where(p => p.Index != bidder && _game.HasBid(p.Index)).Select(p => p.Name).ToList();
            var status = Ui.Text(done.Count > 0 ? LocalizationService.Get("game.ui.110") + string.Join(", ", done) : LocalizationService.Get("game.ui.111"), 12f, Theme.TextDim);
            status.style.marginTop = 6f;
            box.Add(status);

            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.marginTop = 16f;
            var amount = Ui.Text("", 30f, Theme.Text, true);
            amount.style.width = 110f;
            amount.style.unityTextAlign = TextAnchor.MiddleCenter;
            UnityEngine.UIElements.Button place = null;
            void Refresh()
            {
                amount.text = bid + (EnglishUi ? " inf." : " вл.");
                place.text = bid > 0 ? (EnglishUi ? $"Bid {bid}" : $"Поставить {bid}") : LocalizationService.Get("game.ui.112");
            }
            row.Add(Ui.Button("–", () => { bid = Math.Max(0, bid - 1); Refresh(); }, ButtonKind.Secondary, 20f));
            row.Add(amount);
            row.Add(Ui.Button("+", () => { bid = Math.Min(me.Influence, bid + 1); Refresh(); }, ButtonKind.Secondary, 20f));
            box.Add(row);
            box.Add(Ui.Text(EnglishUi ? $"Your influence: {me.Influence}" : $"Ваше влияние: {me.Influence}", 13f, Theme.TextDim));

            place = Ui.Button("", () => { HideOverlay(); Act(() => _game.Bid(bid)); }, ButtonKind.Primary, 17f);
            place.style.marginTop = 16f;
            box.Add(place);
            Refresh();
            ShowOverlay(OverlayKind.Auction, Centered(box), Theme.Shade);
            _overlayPlayer = bidder;
        }

        static string TradeSide(int count, Resource resource, int influence, bool pass = false)
        {
            if (!EnglishUi) return TradeOffer.Side(count, resource, influence, pass);
            var parts = new List<string>();
            if (count > 0) parts.Add($"{count} × {Palette.CardTitle(resource)}");
            if (influence > 0) parts.Add($"{influence} influence");
            if (pass) parts.Add("road pass");
            return parts.Count > 0 ? string.Join(" and ", parts) : "nothing";
        }

        // ================================================================== Сделки и улучшение

        /// <summary>Окно сделки: кому, что отдать и что попросить. Карты у вас — видны, у соперника — нет.</summary>
        // Only use the sender's inventory. The recipient's hand is private.
        internal static string TradeWarning(Resource give, int giveCount, int owned, int influence, int available,
            bool givePass, Resource get, int getCount, int getInfluence, bool getPass, string passProblem)
        {
            if (giveCount + influence == 0 && !givePass)
                return EnglishUi ? "Choose what to offer." : "Выберите, что отдать.";
            if (getCount + getInfluence == 0 && !getPass)
                return EnglishUi ? "Choose what to request." : "Выберите, что получить.";
            if (giveCount > 0 && getCount > 0 && give == get)
                return EnglishUi ? "Choose two different resources." : "Для обмена нужны разные ресурсы.";
            if (giveCount > owned)
                return EnglishUi ? $"Missing cards · {giveCount - owned}" : $"Не хватает карт · {giveCount - owned}";
            if (influence > available)
                return EnglishUi ? $"Missing influence · {influence - available}" : $"Не хватает влияния · {influence - available}";
            return (passProblem ?? "").Trim();
        }

        void ShowTradeComposer()
        {
            if (!HumanToAct || !_game.CanProposeTrade()) return;
            var me = _game.CurrentPlayer;
            var others = _game.Players.Where(p => p.Index != me.Index).ToList();
            int to = others[0].Index;
            var resources = new[] { Resource.Asphalt, Resource.Concrete, Resource.Steel, Resource.Gravel, Resource.Machinery };
            var give = resources.FirstOrDefault(r => me.CardCount(r) > 0);
            var get = resources.First(r => r != give);
            int giveCount = 1, getCount = 1, giveInfluence = 0, getInfluence = 0;
            int max = _game.Config.TradeMaxCards;
            bool influenceOn = _game.Config.InfluenceEnabled;
            int maxInfluence = influenceOn ? _game.Config.TradeMaxInfluence : 0;
            bool passesOn = _game.Config.PassesEnabled;
            bool givePass = false, getPass = false;
            int minCards = influenceOn || passesOn ? 0 : 1; // с влиянием или пропуском одна из сторон может быть без карт

            var frame = MenuSkin.MatchDialog("trade-offer", 610, out var box);
            var giveCard = new CardView(30, 42, false);
            var getCard = new CardView(30, 42, false);
            box.Add(Ui.Text(LocalizationService.Get("game.ui.020"), 21f, Theme.Gold, true));
            var note = Ui.Text(LocalizationService.Get("game.ui.113")
                               + (influenceOn ? LocalizationService.Get("game.ui.114") : "")
                               + (passesOn ? LocalizationService.Get("game.ui.115") : ""),
                13f, Theme.TextDim);
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.marginBottom = 14f;
            box.Add(note);

            var summary = Ui.Text("", 15f, Theme.Text, true);
            summary.style.whiteSpace = WhiteSpace.Normal;
            var propose = MenuSkin.Button(LocalizationService.Get("game.ui.116"), () => { }, ButtonKind.Primary, 16f);
            propose.name = "gamepad-trade-propose";
            var warning = Ui.Text("", 14, Theme.Gold, true);
            warning.name = "trade-warning";
            warning.style.whiteSpace = WhiteSpace.Normal;

            void RefreshSummary()
            {
                giveCard.Set(give, null, giveCount == 0);
                getCard.Set(get, null, getCount == 0);
                string passProblem = givePass && _game.HasPass(to, me.Index)
                    ? (EnglishUi ? $" {_game.Players[to].Name} already has your road pass." : $" У {_game.Players[to].Name} уже есть ваш пропуск.")
                    : getPass && _game.HasPass(me.Index, to)
                        ? (EnglishUi ? $" You already have {_game.Players[to].Name}'s road pass." : $" У вас уже есть пропуск {_game.Players[to].Name}.") : "";
                summary.text = EnglishUi
                    ? $"{_game.Players[to].Name} receives {TradeSide(giveCount, give, giveInfluence, givePass)}; you receive {TradeSide(getCount, get, getInfluence, getPass)}. Your {Palette.CardTitle(give)}: {me.CardCount(give)}" + (influenceOn ? $", influence: {me.Influence}." : ".")
                    : $"{_game.Players[to].Name} получит {TradeSide(giveCount, give, giveInfluence, givePass)}, " +
                      $"а вы — {TradeSide(getCount, get, getInfluence, getPass)}. У вас {Palette.CardTitle(give)}: {me.CardCount(give)}" +
                      (influenceOn ? $", влияния: {me.Influence}." : ".");
                string reason = TradeWarning(give, giveCount, me.CardCount(give), giveInfluence, me.Influence,
                    givePass, get, getCount, getInfluence, getPass, passProblem);
                warning.text = reason;
                Ui.Show(warning, reason.Length > 0);
                Ui.SetEnabled(propose, reason.Length == 0);
            }

            VisualElement Line(string caption, VisualElement content)
            {
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 6f;
                row.style.flexWrap = Wrap.Wrap;
                var label = Ui.Text(caption, 14f, Theme.TextDim);
                label.style.width = 120f;
                label.style.whiteSpace = WhiteSpace.Normal;
                row.Add(label);
                row.Add(content);
                return row;
            }

            UnityEngine.UIElements.Button Cycle(Func<string> text, Action next)
            {
                UnityEngine.UIElements.Button button = null;
                button = MenuSkin.Button(text(), () =>
                {
                    next();
                    button.text = text();
                    RefreshSummary();
                }, ButtonKind.Secondary, 14f);
                button.style.width = 188f;
                button.style.whiteSpace = WhiteSpace.Normal;
                return button;
            }

            VisualElement Counter(Func<int> value, Action<int> set, int low, int high)
            {
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginLeft = 10f;
                var label = Ui.Text(value().ToString(), 16f, Theme.Text, true);
                label.style.width = 28f;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                var minus = MenuSkin.Button("–", () => { set(Math.Max(low, value() - 1)); label.text = value().ToString(); RefreshSummary(); }, ButtonKind.Secondary, 16f);
                var plus = MenuSkin.Button("+", () => { set(Math.Min(high, value() + 1)); label.text = value().ToString(); RefreshSummary(); }, ButtonKind.Secondary, 16f);
                row.Add(minus);
                row.Add(label);
                row.Add(plus);
                return row;
            }

            Resource NextResource(Resource current) => resources[(Array.IndexOf(resources, current) + 1) % resources.Length];

            int othersIndex = 0;
            box.Add(Line(LocalizationService.Get("game.ui.117"), Cycle(() => _game.Players[to].Name, () =>
            {
                othersIndex = (othersIndex + 1) % others.Count;
                to = others[othersIndex].Index;
            })));
            var giveRow = Ui.Row();
            giveCard.style.marginRight = getCard.style.marginRight = 6;
            giveRow.style.flexWrap = Wrap.Wrap;
            giveRow.Add(giveCard);
            giveRow.Add(Cycle(() => Palette.CardTitle(give), () => give = NextResource(give)));
            giveRow.Add(Counter(() => giveCount, v => giveCount = v, minCards, max));
            box.Add(Line(LocalizationService.Get("game.ui.118"), giveRow));
            if (influenceOn) box.Add(Line(LocalizationService.Get("game.ui.119"), Counter(() => giveInfluence, v => giveInfluence = v, 0, maxInfluence)));
            if (passesOn) box.Add(Line(LocalizationService.Get("game.ui.120"), Cycle(() => givePass ? LocalizationService.Get("game.ui.121") : LocalizationService.Get("game.ui.122"), () => givePass = !givePass)));
            var getRow = Ui.Row();
            getRow.style.flexWrap = Wrap.Wrap;
            getRow.Add(getCard);
            getRow.Add(Cycle(() => Palette.CardTitle(get), () => get = NextResource(get)));
            getRow.Add(Counter(() => getCount, v => getCount = v, minCards, max));
            box.Add(Line(LocalizationService.Get("game.ui.123"), getRow));
            if (influenceOn) box.Add(Line(LocalizationService.Get("game.ui.119"), Counter(() => getInfluence, v => getInfluence = v, 0, maxInfluence)));
            if (passesOn) box.Add(Line(LocalizationService.Get("game.ui.120"), Cycle(() => getPass ? LocalizationService.Get("game.ui.124") : LocalizationService.Get("game.ui.125"), () => getPass = !getPass)));

            summary.style.marginTop = 6f;
            summary.style.marginBottom = 6f;
            summary.style.backgroundColor = MenuSkin.Inset;
            Ui.Padding(summary, 8, 10);
            box.Add(summary);
            box.Add(warning);

            var buttons = Ui.Row();
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.style.marginTop = 10;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.style.flexShrink = 0;
            var cancel = MenuSkin.Button(LocalizationService.Get("game.ui.104"), HideOverlay, ButtonKind.Ghost, 15f);
            cancel.style.marginRight = 10f;
            cancel.name = "gamepad-trade-cancel";
            Ui.MarkBack(cancel, HideOverlay);
            buttons.Add(cancel);
            propose.clicked += () =>
            {
                HideOverlay();
                Act(() => _game.ProposeTrade(to, give, giveCount, get, getCount, giveInfluence, getInfluence, givePass, getPass));
            };
            buttons.Add(propose);
            frame.Add(buttons);
            RefreshSummary();
            ShowOverlay(OverlayKind.TradeCompose, Centered(frame), Theme.Shade);
        }

        /// <summary>Получатель сделки (человек) решает. Ему видно, сколько у него просимых карт.</summary>
        void ShowTradeResponse()
        {
            var offer = _game.PendingTrade;
            if (offer == null) return;
            var me = _game.Players[offer.To];
            var frame = MenuSkin.MatchDialog("trade-response", 560, out var box);
            box.style.alignItems = Align.Center;
            frame.style.borderTopColor = Palette.PlayerColor(offer.From);
            box.Add(Ui.Text(LocalizationService.Get("game.ui.126"), 14f, Theme.TextDim, true));
            var who = Ui.Text(_game.Players[offer.From].Name, 30f, Palette.PlayerColor(offer.From), true);
            who.style.marginTop = 4f;
            box.Add(who);
            string mine = offer.GetCount > 0 ? (EnglishUi ? $"you have {me.CardCount(offer.GetResource)} × {Palette.CardTitle(offer.GetResource)}" : $"у вас {me.CardCount(offer.GetResource)} × {Palette.CardTitle(offer.GetResource)}") : "";
            if (offer.GetInfluence > 0) mine += (mine.Length > 0 ? ", " : "") + (EnglishUi ? $"influence {me.Influence}" : $"влияния {me.Influence}");
            string passNote = offer.GivePass || offer.GetPass
                ? (EnglishUi ? "\n<size=13>A road pass allows free travel on all roads owned by the seller until the game ends.</size>" : "\n<size=13>Пропуск — бесплатный проезд по всем дорогам продавца до конца партии.</size>") : "";
            void Side(bool incoming, Resource material, int count, int influence, bool pass)
            {
                var row = Ui.Row();
                row.style.alignSelf = Align.Stretch;
                row.style.backgroundColor = MenuSkin.Inset;
                row.style.marginTop = 8;
                Ui.Padding(row, 8, 10);
                if (count > 0)
                {
                    var icon = new CardView(32, 44, false);
                    icon.Set(material);
                    icon.style.marginRight = 10;
                    row.Add(icon);
                }
                string title = incoming ? (EnglishUi ? "You receive" : "Получите") : (EnglishUi ? "You give" : "Отдадите");
                var label = Ui.Text(title + " · " + TradeSide(count, material, influence, pass), 16,
                    incoming ? Theme.Success : Theme.Gold, true);
                label.style.flexShrink = 1;
                label.style.whiteSpace = WhiteSpace.Normal;
                row.Add(label);
                box.Add(row);
            }
            Side(true, offer.GiveResource, offer.GiveCount, offer.GiveInfluence, offer.GivePass);
            Side(false, offer.GetResource, offer.GetCount, offer.GetInfluence, offer.GetPass);
            var text = Ui.Text(mine + passNote, 14, MenuSkin.Muted);
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.marginTop = 8;
            box.Add(text);
            var buttons = Ui.Row();
            buttons.style.justifyContent = Justify.Center;
            buttons.style.flexShrink = 0;
            buttons.style.marginTop = 12;
            var no = MenuSkin.Button(LocalizationService.Get("game.ui.127"), () => { HideOverlay(); Act(() => _game.RespondTrade(false)); }, ButtonKind.Secondary, 16f);
            no.style.marginRight = 12f;
            buttons.Add(no);
            buttons.Add(MenuSkin.Button(LocalizationService.Get("game.ui.128"), () => { HideOverlay(); Act(() => _game.RespondTrade(true)); }, ButtonKind.Primary, 16f));
            frame.Add(buttons);
            ShowOverlay(OverlayKind.TradeRespond, Centered(frame), Theme.Shade);
        }

        void ShowHandoff(int playerIndex)
        {
            var player = _game.Players[playerIndex];
            var box = DialogBox(560f);
            box.style.alignItems = Align.Center;
            Ui.Border(box, 3f, Palette.PlayerColor(playerIndex));

            box.Add(Ui.Text(LocalizationService.Get("game.ui.130"), 14f, Theme.TextDim, true));
            var title = Ui.Text(player.Name, 36f, Palette.PlayerColor(playerIndex), true);
            title.style.marginTop = 6f;
            box.Add(title);
            var text = Ui.Text(LocalizationService.Get("game.ui.131"), 15f, Theme.Text);
            text.style.unityTextAlign = TextAnchor.MiddleCenter;
            text.style.marginTop = 14f;
            text.style.marginBottom = 16f;
            box.Add(text);

            // Пока вас не было: что сделали соперники с прошлого хода этого игрока (открытая информация).
            var unseen = UnseenLog(playerIndex);
            if (unseen.Count > 0 && _game.Phase != GamePhase.SetupContracts)
            {
                var report = Ui.Card(12f);
                report.style.alignSelf = Align.Stretch;
                report.style.backgroundColor = Theme.PanelLight;
                report.style.marginBottom = 18f;
                Ui.Radius(report, 10f);
                report.Add(Ui.Text(LocalizationService.Get("game.ui.132"), 13f, Theme.Gold, true));
                const int maxLines = 8;
                if (unseen.Count > maxLines)
                    report.Add(Ui.Text(EnglishUi ? $"…and {unseen.Count - maxLines} earlier events" : $"…и ещё {unseen.Count - maxLines} событий раньше", 12f, Theme.TextDim));
                foreach (var line in unseen.Skip(Math.Max(0, unseen.Count - maxLines)))
                {
                    var label = Ui.Text("• " + JournalDisplayText(line), 12f, Theme.Text);
                    label.style.whiteSpace = WhiteSpace.Normal;
                    label.style.marginTop = 3f;
                    report.Add(label);
                }
                box.Add(report);
            }
            box.Add(Ui.Button(LocalizationService.Get("game.ui.133"), () =>
            {
                _revealedFor = playerIndex;
                HideOverlay();
                OnTurnStarted();
            }, ButtonKind.Primary, 18f));

            ShowOverlay(OverlayKind.Handoff, Centered(box), Theme.ShadeOpaque);
            _overlayPlayer = playerIndex;
        }

        void ShowGameOver()
        {
            if (_game == null || _game.Result == null) return;
            var result = _game.Result;
            var frame = MenuSkin.MatchDialog("match-results", 1030, out var box);

            // Победители в полный рост рядом с заголовком.
            var hero = Ui.Row();
            hero.style.justifyContent = Justify.Center;
            hero.style.alignItems = Align.FlexEnd;
            foreach (var winner in result.Winners.Take(3))
            {
                var figure = MatchPortrait(winner.PlayerIndex, result.Winners.Count > 1 ? 46f : 58f, false);
                figure.style.marginLeft = 6f;
                figure.style.marginRight = 6f;
                hero.Add(figure);
            }
            if (result.Cooperative && result.Winners.Count == 0)
            {
                // Поражение команды: вместо победителей — город.
                var city = new MenuIcon(MenuIcon.Glyph.Skyline, 62f, Theme.Danger);
                city.style.marginRight = 6f;
                hero.Add(city);
            }
            var title = Ui.Text(result.Cooperative
                    ? (result.TeamWon ? LocalizationService.Get("game.ui.134") : LocalizationService.Get("game.ui.135"))
                    : (EnglishUi ? "Victory: " : "Победа: ") + string.Join(", ", result.Winners.Select(w => w.PlayerName)),
                27f, result.Cooperative && !result.TeamWon ? Theme.Danger : Theme.Gold, true);
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.marginLeft = 16f;
            title.style.marginBottom = 12f;
            title.style.whiteSpace = WhiteSpace.Normal;
            title.style.flexShrink = 1;
            hero.Add(title);
            box.Add(hero);
            if (result.Cooperative)
            {
                var outcome = Ui.Text((EnglishUi ? (result.TeamWon ? "The team saved the city." : _game.Crisis >= _game.CrisisMax ? "The crisis reached its limit." : "The match ended before the team completed enough city orders.") : result.CoopOutcome) + (EnglishUi ? $" Team score: {result.TeamTotal}." : $" Очки команды: {result.TeamTotal}."), 16f, Theme.Text, true);
                outcome.style.whiteSpace = WhiteSpace.Normal;
                outcome.style.unityTextAlign = TextAnchor.MiddleCenter;
                outcome.style.marginBottom = 6f;
                box.Add(outcome);
            }
            var subtitle = Ui.Text(EnglishUi ? "Roads + contracts (★ City Hall bonus) ± tolls + Largest Network + City Hall goals ± luck + character abilities (Official: contracts, Bridge Builder: bridges)" : "Дороги + контракты (★ — бонус контракта мэрии) ± плата за проезд + «Крупнейшая сеть» + цели мэрии ± удача + способность персонажа (Чиновник — за контракты, Мостовик — за мосты)", 13f, Theme.TextDim);
            subtitle.style.whiteSpace = WhiteSpace.Normal;
            subtitle.style.unityTextAlign = TextAnchor.MiddleCenter;
            subtitle.style.marginTop = 6f;
            subtitle.style.marginBottom = 20f;
            box.Add(subtitle);

            var table = new ScrollView(ScrollViewMode.Horizontal) { name = "results-table" };
            table.style.flexShrink = 0;
            table.style.marginTop = 6;
            var scores = Ui.Column();
            scores.style.flexShrink = 0;
            if (result.Cooperative)
            {
                var contributions = Ui.Column();
                var summary = Ui.Text(EnglishUi
                    ? $"City orders {_game.OrdersDone}/{_game.OrdersTarget} · Expired {_game.OrdersFailed} · Crisis {_game.Crisis}/{_game.CrisisMax}"
                    : $"Заказы города {_game.OrdersDone}/{_game.OrdersTarget} · Просрочено {_game.OrdersFailed} · Кризис {_game.Crisis}/{_game.CrisisMax}", 14f, Theme.Gold, true);
                contributions.Add(summary);
                float[] sizes = { 210f, 115f, 110f, 110f, 160f, 105f };
                contributions.Add(ResultRow(EnglishUi
                    ? new[] { "Company", "Roads", "Pieces", "Bridges", "Contracts done", "Score" }
                    : new[] { "Компания", "Дороги", "Участки", "Мосты", "Контракты ✓", "Очки" },
                    sizes, Theme.TextDim, -1, false));
                foreach (var member in result.Ranking.OrderBy(r => r.PlayerIndex))
                {
                    var roads = _game.Players[member.PlayerIndex].Roads;
                    contributions.Add(ResultRow(new[] { member.PlayerName, roads.Count.ToString(),
                        roads.Sum(r => r.Length).ToString(), roads.Count(r => r.IsBridge).ToString(),
                        member.CompletedContracts.ToString(), member.Total.ToString() },
                        sizes, Theme.Text, member.PlayerIndex, false));
                }
                bool detailed = false;
                Button switchView = null;
                string teamLabel = EnglishUi ? "Team contributions" : "Вклад компаний";
                string scoreLabel = EnglishUi ? "Score breakdown" : "Подсчёт очков";
                switchView = MenuSkin.Button(scoreLabel, () =>
                {
                    detailed = !detailed;
                    Ui.Show(scores, detailed);
                    Ui.Show(subtitle, detailed);
                    Ui.Show(contributions, !detailed);
                    switchView.text = detailed ? teamLabel : scoreLabel;
                    table.scrollOffset = Vector2.zero;
                }, ButtonKind.Secondary, 14f);
                switchView.name = "gamepad-coop-results";
                box.Add(switchView);
                table.Add(contributions);
                Ui.Show(scores, false);
                Ui.Show(subtitle, false);
            }
            table.Add(scores);
            box.Add(table);
            float[] widths = { 170f, 78f, 134f, 96f, 100f, 60f, 68f, 92f, 82f, 72f };
            scores.Add(ResultRow(new[] { LocalizationService.Get("game.ui.136"), LocalizationService.Get("game.ui.137"), LocalizationService.Get("game.ui.018"), LocalizationService.Get("game.ui.138"), LocalizationService.Get("game.ui.139"), LocalizationService.Get("game.ui.140"), LocalizationService.Get("game.ui.017"), LocalizationService.Get("game.ui.141"), LocalizationService.Get("game.ui.142"), LocalizationService.Get("game.ui.143") }, widths, Theme.TextDim, -1, false));

            int place = 1;
            foreach (var s in result.Ranking)
            {
                string contracts = $"{s.ContractPoints:+#;-#;0} ({s.CompletedContracts} {(EnglishUi ? "of" : "из")} {s.CompletedContracts + s.FailedContracts})"
                                   + (s.MayorBonus > 0 ? $" ★+{s.MayorBonus}" : "");
                int tollBalance = s.TollsEarned - s.TollsPaid - s.JamFees;
                string tolls = $"{tollBalance:+#;-#;0}" + (s.JamFees > 0 ? (EnglishUi ? $" (jams −{s.JamFees})" : $" (пробки −{s.JamFees})") : "");
                string network = s.NetworkDistricts + (EnglishUi ? " dist." : " р.") + (s.NetworkBonus > 0 ? $" (+{s.NetworkBonus})" : "");
                string character = s.Character == CharacterKind.None ? "—" : s.CharacterPoints > 0 ? "+" + s.CharacterPoints : "0";
                var cells = new[] { $"{place}. {s.PlayerName}", s.RoadPoints.ToString(), contracts, tolls, network,
                    s.GoalPoints.ToString(), $"{s.LuckPoints:+#;-#;0}", character, s.Penalties == 0 ? "—" : s.Penalties.ToString(), s.Total.ToString() };
                scores.Add(ResultRow(cells, widths, Theme.Text, s.PlayerIndex, place == 1));
                place++;
            }

            var friends = _game.Result.Ranking.Where(r => r.FriendBonus > 0).ToList();
            if (friends.Count > 0)
            {
                var friend = Ui.Text((EnglishUi ? "Mayor’s Friend — most influence spent: " : "«Друг мэра» — больше всех потратил влияния: ") + string.Join(", ", friends.Select(f => $"{f.PlayerName} +{f.FriendBonus}")) + (EnglishUi ? " (final score)." : " (в итоге)."),
                    13f, Theme.Gold);
                friend.style.whiteSpace = WhiteSpace.Normal;
                friend.style.unityTextAlign = TextAnchor.MiddleCenter;
                friend.style.marginTop = 8f;
                box.Add(friend);
            }

            if (_game.FinalAudit.Count > 0)
            {
                var found = _game.FinalAudit.Where(a => a.Exposed > 0).ToList();
                var audit = Ui.Text(found.Count > 0
                        ? (EnglishUi ? "Final audit uncovered bribes: " : "Проверка перед итогами нашла взятки: ") + string.Join(" · ", found.Select(a => $"{_game.Players[a.Player].Name} −{a.Fine}")) + (EnglishUi ? " (see Penalties)." : " (в столбце «Штрафы»).")
                        : LocalizationService.Get("game.ui.144"), 13f, found.Count > 0 ? Theme.Danger : Theme.TextDim);
                audit.style.whiteSpace = WhiteSpace.Normal;
                audit.style.unityTextAlign = TextAnchor.MiddleCenter;
                audit.style.marginTop = 8f;
                box.Add(audit);
            }

            _matchReport?.AddTo(box);
            if (!_rewardsSaved)
            {
                Button retry = null;
                retry = Ui.Button(EnglishUi ? "Rewards not saved. Retry" : "Награды не сохранены. Повторить запись", () =>
                {
                    if (!Profiles.RetryMatch()) return;
                    _rewardsSaved = true;
                    if (!Online) SaveSystem.Delete(_setup);
                    retry.RemoveFromHierarchy();
                }, ButtonKind.Primary, 16f);
                box.Add(retry);
            }
            if (_profileCredits != null)
                foreach (var payment in _profileCredits)
                    MatchReceipt.AddTo(box, payment, EnglishUi);

            if (_game.Config.InfluenceEnabled)
            {
                var influence = Ui.Text((EnglishUi ? "Influence at game end (not part of the score; only the local owner receives rewards): " : "Влияние на конец партии (в очки не входит, награду получает только основной игрок): ")
                                        + string.Join(" · ", result.Ranking.Select(r => EnglishUi ? $"{r.PlayerName} — {r.Influence} (earned {r.InfluenceEarned})" : $"{r.PlayerName} — {r.Influence} (заработано {r.InfluenceEarned})")),
                    13f, Theme.TextDim);
                influence.style.whiteSpace = WhiteSpace.Normal;
                influence.style.unityTextAlign = TextAnchor.MiddleCenter;
                influence.style.marginTop = 10f;
                box.Add(influence);
            }

            if (_setup.IsCampaign)
            {
                var mission = CampaignCatalog.Find(_setup.campaignMission);
                if (mission != null)
                {
                    box.Add(CampaignMissionPanel.Results(mission, _game, _campaignSaved));
                }
            }
            if (_setup.daily != null)
            {
                bool archived = _setup.daily.IsArchive;
                string status = archived
                    ? DailyMatch.PracticeText(_dailyScore, _dailyBest, EnglishUi)
                    : _dailyBest.HasValue
                    ? DailyMatch.ResultText(_dailyScore, _dailyPrevious, EnglishUi)
                    : CampaignText.T("Score could not be saved", "Не удалось сохранить результат");
                box.Add(Ui.Text(CampaignText.T("Daily match", "Партия дня") + " · " + _setup.daily.Day + " UTC · " + status,
                    16f, archived || _dailyBest.HasValue ? Theme.Gold : Theme.Danger, true));
            }
            box.Add(GameSummary(result));

            var buttons = Ui.Row();
            buttons.style.justifyContent = Justify.Center;
            buttons.style.marginTop = 12f;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.style.flexShrink = 0;
            if (_setup.tutorial)
            {
                var done = Ui.Text(EnglishUi ? "Tutorial complete! Full games add city events, City Hall goals, luck cards, characters, trades and passes, road upgrades, City Hall auctions and bribes. See Rules and first-game tips for details." : "Обучение пройдено! В обычной партии есть ещё: городские события, цели мэрии, карты удачи, " +
                                   "персонажи, сделки и пропуска, улучшение дорог, аукцион мэрии и взятки. Всё это — в «Правилах», " +
                                   "а коротко — в подсказках первой партии.", 14f, Theme.Gold);
                done.style.whiteSpace = WhiteSpace.Normal;
                done.style.unityTextAlign = TextAnchor.MiddleCenter;
                done.style.marginTop = 14f;
                box.Add(done);
            }
            if (_setup.IsCampaign)
            {
                buttons.style.flexWrap = Wrap.Wrap;
                void AddMissionButton(bool next, string title, ButtonKind kind)
                {
                    var target = CampaignMenuPolicy.ResultMission(_setup.campaignMission, _campaignPassed, _campaignSaved, next);
                    if (target == null) return;
                    var button = Ui.Button(title, () => _app.ShowCampaignMission(target.Id, _setup.campaignOwner), kind, 17f);
                    button.name = next ? "gamepad-campaign-next" : "gamepad-campaign-retry";
                    button.style.marginRight = 12f;
                    buttons.Add(button);
                }
                AddMissionButton(true, CampaignText.T("Next mission", "Следующая миссия"), ButtonKind.Primary);
                AddMissionButton(false, CampaignText.T("Replay mission", "Повторить миссию"),
                    _campaignPassed ? ButtonKind.Secondary : ButtonKind.Primary);
                if (_campaignPassed && !_campaignSaved)
                    buttons.Add(Ui.Button(EnglishUi ? "Retry saving" : "Повторить сохранение", () =>
                    {
                        _campaignSaved = CampaignStorage.TryComplete(_setup.campaignOwner, _setup.campaignMission, CampaignCatalog.Find(_setup.campaignMission).Medal(_game));
                        if (_campaignSaved) SaveSystem.Delete(_setup);
                        ShowGameOver();
                    }, ButtonKind.Secondary, 17f));
                buttons.Add(Ui.Button(CampaignText.Title, _app.ShowCampaign, ButtonKind.Secondary, 17f));
            }
            else if (_setup.daily != null)
            {
                var retryDaily = Ui.Button(CampaignText.T("Retry deal", "Повторить раздачу"),
                    () => _app.StartGame(_setup), ButtonKind.Primary, 17f);
                retryDaily.style.marginRight = 12f;
                buttons.Add(retryDaily);
                buttons.Add(Ui.Button(CampaignText.Title, _app.ShowCampaign, ButtonKind.Secondary, 17f));
            }
            else
            {
                if (!Online && _setup.TrainingMode is GameMode mode)
                    _app.AddTrainingActions(buttons, mode);
                else
                {
                    var again = Ui.Button(LocalizationService.Get("game.ui.147"), () => _app.StartGame(_setup), ButtonKind.Primary, 17f);
                    again.style.marginRight = 12f;
                    buttons.Add(again);
                }
                buttons.Add(Ui.Button(LocalizationService.Get("game.ui.031"), _app.ShowMenu, ButtonKind.Secondary, 17f));
            }
            frame.Add(buttons);

            ShowOverlay(OverlayKind.GameOver, Centered(frame), Theme.Shade);
        }

        /// <summary>Сводка под таблицей итогов: кто взял цели мэрии и как кому везло.</summary>
        VisualElement GameSummary(GameResult result)
        {
            var row = Ui.Row();
            row.style.marginTop = 20f;
            row.style.alignItems = Align.FlexStart;

            VisualElement Column(string caption)
            {
                var column = MenuSkin.Card(12f);
                column.style.flexGrow = 1f;
                column.style.flexBasis = 0f;
                column.style.backgroundColor = MenuSkin.Inset;
                column.Add(Ui.Text(caption, 14f, Theme.Gold, true));
                return column;
            }
            Label Line(string text, Color color, bool bold = false)
            {
                var label = Ui.Text(text, 13f, color, bold);
                label.style.marginTop = 5f;
                label.style.whiteSpace = WhiteSpace.Normal;
                return label;
            }

            // Цели мэрии.
            var goals = Column(LocalizationService.Get("game.ui.026"));
            goals.style.marginRight = 12f;
            if (_game.ActiveGoals.Count == 0) goals.Add(Line(LocalizationService.Get("game.ui.148"), Theme.TextDim));
            foreach (var goal in _game.ActiveGoals)
            {
                var owner = _game.GoalOwner(goal.Id);
                goals.Add(owner.HasValue
                    ? Line($"«{MayorGoalName(goal)}» — {_game.Players[owner.Value].Name}, +{goal.Points}", Palette.PlayerColor(owner.Value))
                    : Line(EnglishUi ? $"“{MayorGoalName(goal)}” — no winner" : $"«{goal.Name}» — никто не выполнил", Theme.TextDim));
            }
            row.Add(goals);

            // Удача.
            var luck = Column(LocalizationService.Get("game.ui.017"));
            var players = _game.Players;
            int drawnTotal = players.Sum(p => p.LuckBuffs + p.LuckDebuffs);
            if (!_game.Config.LuckEnabled) luck.Add(Line(LocalizationService.Get("game.ui.149"), Theme.TextDim));
            else if (drawnTotal == 0) luck.Add(Line(LocalizationService.Get("game.ui.150"), Theme.TextDim));
            else
            {
                foreach (var p in players.OrderByDescending(x => x.LuckPoints).ThenBy(x => x.Index))
                {
                    int drawn = p.LuckBuffs + p.LuckDebuffs;
                    string text = drawn == 0
                        ? (EnglishUi ? $"{p.Name}: did not take risks" : $"{p.Name}: не рисковал")
                        : (EnglishUi ? $"{p.Name}: {drawn} cards ({p.LuckBuffs} buffs, {p.LuckDebuffs} debuffs), {p.LuckPoints:+#;-#;0} pts" : $"{p.Name}: {drawn} карт ({p.LuckBuffs} баф., {p.LuckDebuffs} дебаф.), {p.LuckPoints:+#;-#;0} очк.");
                    luck.Add(Line(text, Palette.PlayerColor(p.Index)));
                }
                var luckiest = players.Where(p => p.LuckBuffs + p.LuckDebuffs > 0).OrderByDescending(p => p.LuckPoints).First();
                var unluckiest = players.Where(p => p.LuckBuffs + p.LuckDebuffs > 0).OrderBy(p => p.LuckPoints).First();
                if (luckiest.LuckPoints > 0) luck.Add(Line(EnglishUi ? $"Luckiest: {luckiest.Name}" : $"Самый везучий: {luckiest.Name}", Theme.Success, true));
                if (unluckiest != luckiest && unluckiest.LuckPoints < 0) luck.Add(Line(EnglishUi ? $"Unluckiest: {unluckiest.Name}" : $"Не повезло: {unluckiest.Name}", Theme.Danger, true));
                luck.Add(Line(LocalizationService.Get("game.ui.151"), Theme.TextDim));
            }
            row.Add(luck);
            return row;
        }

        VisualElement ResultRow(string[] cells, float[] widths, Color color, int playerIndex, bool winner)
        {
            var row = Ui.Row();
            Ui.Padding(row, 9f, 12f);
            row.style.marginBottom = 6f;
            Ui.Radius(row, 3f);
            row.style.flexShrink = 0;
            row.style.borderLeftWidth = 4;
            row.style.borderLeftColor = Color.clear;
            row.style.backgroundColor = MenuSkin.Inset;
            if (playerIndex >= 0)
            {
                row.style.backgroundColor = winner ? new Color(0.30f, 0.25f, 0.14f) : MenuSkin.Blue;
                row.style.borderLeftWidth = 4f;
                row.style.borderLeftColor = Palette.PlayerColor(playerIndex);
            }

            for (int i = 0; i < cells.Length; i++)
            {
                bool total = i == cells.Length - 1 && playerIndex >= 0;
                var cell = Ui.Text(cells[i], total ? 20f : 15f, total ? Theme.Gold : color, total || i == 0);
                cell.style.width = widths[i];
                cell.style.flexShrink = 0;
                cell.style.paddingRight = 5;
                cell.style.whiteSpace = WhiteSpace.Normal;
                row.Add(cell);
            }
            return row;
        }

        void ShowConfirmExit()
        {
            if (_setup.IsCampaign && _checkpointFailed)
            {
                var warning = DialogBox(520f);
                warning.Add(Ui.Text(CampaignText.T("Mission not saved", "Миссия не сохранена"), 20f, Theme.Gold, true));
                var note = Ui.Text(CampaignText.T("Leaving now loses changes since the last successful save. Check the active profile and storage.",
                    "При выходе вы потеряете изменения после последнего сохранения. Проверьте профиль и доступ к файлам."), 15f, Theme.Text);
                note.style.whiteSpace = WhiteSpace.Normal;
                note.style.marginBottom = 12;
                warning.Add(note);
                var retry = MenuSkin.Button(CampaignText.T("Save and exit", "Сохранить и выйти"), () =>
                {
                    if (!_overlay.Contains(warning) || _overlayKind != OverlayKind.ConfirmExit) return;
                    SaveLocalSession();
                    if (!_checkpointFailed) _app.ShowMenu();
                    else note.text = CampaignText.T("Still unsaved. Check your profile and free space, then retry or return to the mission.",
                        "Сохранить не удалось. Проверьте профиль и свободное место, повторите попытку или вернитесь к миссии.");
                }, ButtonKind.Primary, 16);
                retry.name = "gamepad-campaign-save-exit";
                warning.Add(retry);
                var back = MenuSkin.Button(CampaignText.T("Return to mission", "Вернуться к миссии"), HideOverlay, ButtonKind.Secondary, 15);
                Ui.MarkBack(back, HideOverlay);
                warning.Add(back);
                warning.Add(MenuSkin.Button(CampaignText.T("Exit without saving", "Выйти без сохранения"),
                    _app.ShowMenu, ButtonKind.Ghost, 14));
                ShowOverlay(OverlayKind.ConfirmExit, Centered(warning), Theme.Shade);
                if (_gamepadFocusActive) back.Focus();
                return;
            }
            var box = DialogBox(480f);
            box.Add(Ui.Text(LocalizationService.Get("game.ui.152"), 22f, null, true));
            var text = Ui.Text(!Online ? LocalizationService.Get("game.ui.153")
                : _net.IsHost ? LocalizationService.Get("game.ui.154") : LocalizationService.Get("game.ui.155"), 15f, Theme.TextDim);
            text.style.marginTop = 8f;
            text.style.marginBottom = 20f;
            box.Add(text);

            var buttons = Ui.Row();
            var exit = Ui.Button(LocalizationService.Get("game.ui.156"), _app.ShowMenu, ButtonKind.Primary, 16f);
            exit.style.marginRight = 10f;
            buttons.Add(exit);
            buttons.Add(Ui.Button(LocalizationService.Get("game.ui.157"), HideOverlay, ButtonKind.Secondary, 16f));
            box.Add(buttons);

            ShowOverlay(OverlayKind.ConfirmExit, Centered(box), Theme.Shade);
        }

        void ShowError(string message)
        {
            var box = DialogBox(640f);
            box.Add(Ui.Text(LocalizationService.Get("game.ui.158"), 22f, Theme.Danger, true));
            var text = Ui.Text(message, 14f, Theme.Text);
            text.style.marginTop = 10f;
            text.style.marginBottom = 20f;
            box.Add(text);
            box.Add(Ui.Button(LocalizationService.Get("game.ui.031"), _app.ShowMenu, ButtonKind.Primary, 16f));
            ShowOverlay(OverlayKind.ConfirmExit, Centered(box), Theme.ShadeOpaque);
        }

        // ================================================================== Обучение

        sealed class TutorialStep
        {
            public Func<VisualElement> Target;
            public string Title;
            public string Text;
        }

        static readonly string[] EnglishFirstGameTutorialTitles =
        {
            "The Map", "City Hall Contracts", "Resources", "Your Cards",
            "Tolls", "City Events", "Characters", "City Hall Goals", "Luck Cards"
        };

        static readonly string[] EnglishFirstGameTutorialTexts =
        {
            "You run a road company. Build roads between city locations to earn points immediately (a length-four road earns seven points). Colored areas represent districts.",
            "Your contracts are in the Contracts tab at the bottom. Swipe through the cards. Connect any locations in the two required districts. Completed contracts award points; unfinished ones deduct points. Transit contracts pass through a third district, and hub contracts connect one district to two others. Hover to highlight the route.",
            "Face-up cards and the deck are in Actions. Draw two cards per turn, from the market or the deck. Asphalt builds streets, concrete builds avenues, steel builds bridges, and gravel builds country roads. Machinery is a wild card; taking face-up machinery uses both draws.",
            "Your hand is below the map beside Players. Each segment represents one card. A length-three road costs three matching resource cards. White roads can use any one resource type. Steel and bridges are scarce.",
            "Rival roads are not dead ends. A contract route must use at least one of your roads and may use up to two rival roads. Pay their owners two points per rival road. The largest district network earns a bonus of ten points.",
            "A colored marker at the top announces city events. Hover or open Menu for details. Events can appear at the start of a round: rush hour doubles tolls on affected roads, repairs close road segments, subsidies make bridges cheaper, and a new district adds locations and contracts.",
            "Each company has a character ability shown in Players. Lucky chooses between two luck cards, Foreman can build a free road, and Toll Collector earns more in tolls. Make use of your character's strengths.",
            "Open Menu in the top-right corner for City Hall goals. Three shared goals are available to all players; the first player to complete each goal claims the reward. Watch your rivals' progress.",
            "Luck is in Actions. While drawing cards, replace one of your two draws with a luck card, at most once per turn. Benefits include grants, resource deliveries and contract bonuses. Risks include fines, theft and contract recalls."
        };

        TutorialStep[] TutorialSteps() => new[]
        {
            new TutorialStep
            {
                Target = () => _map,
                Title = _game?.Map.Name ?? LocalizationService.Get("game.ui.159"),
                Text = "Вы — дорожная компания. Стройте участки дорог между местами города: каждая дорога сразу приносит очки (дорога длиной 4 — 7 очков). Цветные пятна — районы."
            },
            new TutorialStep
            {
                Target = () => _contractsTab,
                Title = "Контракты мэрии",
                Text = "Ваши контракты — во вкладке «Контракты» внизу, карточки листаются свайпом. Контракт — соединить два района, подойдёт любое их место. Выполненный контракт прибавляет очки, невыполненный отнимает. Сложные дороже: транзит — один путь через третий район, узел — первый район связать с двумя другими. Наведите на контракт — районы и путь подсветятся."
            },
            new TutorialStep
            {
                Target = () => _actionsTab,
                Title = "Ресурсы",
                Text = "Открытые карты и колода — в панели «Действия» внизу. За ход можно взять 2 карты: открытые или из колоды. Асфальт — улицы, бетон — проспекты, сталь — мосты, щебень — загородные дороги. Техника — джокер, но открытая техника заменяет обе карты."
            },
            new TutorialStep
            {
                Target = () => _handRow,
                Title = "Ваши карты",
                Text = "Ваши карты — внизу, справа от «Игроков»: одно деление — одна карта. Чтобы построить дорогу длиной 3, нужно 3 карты её ресурса. Белые дороги строятся любым одним ресурсом. Мостов мало и стали мало — за них будет борьба."
            },
            new TutorialStep
            {
                Target = () => _map,
                Title = "Платный проезд",
                Text = "Чужая дорога — не тупик. Контракт засчитается, если на пути есть хотя бы одна ваша дорога и не больше двух чужих: за каждую чужую вы платите владельцу 2 очка. Самая большая сеть по районам даёт +10."
            },
            new TutorialStep
            {
                Target = () => _eventPill,
                Title = "Городские события",
                Text = "Событие круга — цветная метка вверху, подробности — при наведении и в «Меню». В начале круга может открыться событие (примерно в половине кругов). Час пик — дороги этого круга станут платными вдвое. Ремонт — пара участков закрыта. Субсидия — мосты дешевле. Новый район — на окраине появляются места и контракты."
            },
            new TutorialStep
            {
                Target = () => _playersTab,
                Title = "Персонажи",
                Text = "У каждой компании свой персонаж со способностью — она видна в панели «Игроки» (кнопка внизу по центру). Везунчик выбирает из двух карт удачи, Прораб раз за партию строит бесплатно, Сборщик пошлин берёт за проезд больше. Играйте от своей способности."
            },
            new TutorialStep
            {
                Target = () => _menuButton,
                Title = LocalizationService.Get("game.ui.026"),
                Text = "Цели — в «Меню» справа вверху. Три общие цели открыты для всех. Награду получает тот, кто выполнит цель первым, — следите за прогрессом соперников."
            },
            new TutorialStep
            {
                Target = () => _actionsTab,
                Title = LocalizationService.Get("game.ui.017"),
                Text = "Кнопка «Удача» — в панели «Действия». Когда берёте карты, одну из двух можно заменить картой удачи — не больше одной за ход. Бафы: грант, поставка ресурсов, премия за контракты. Дебафы: штраф, кража карты, отзыв невыполненного контракта. Риск, а не бесплатный бонус."
            }
        };


        void ShowTutorialStep(int index)
        {
            if (_game == null) return;
            var steps = TutorialSteps();
            if (index >= steps.Length)
            {
                FinishTutorial();
                return;
            }
            var step = steps[index];

            var layer = Ui.Box();
            Ui.Fill(layer);

            // Рамка вокруг того, о чём рассказываем.
            var target = step.Target();
            if (IsLaidOut(target))
            {
                var bounds = target.worldBound;
                var topLeft = _overlay.WorldToLocal(bounds.position);
                var frame = Ui.Box();
                frame.style.position = Position.Absolute;
                frame.style.left = topLeft.x - 6f;
                frame.style.top = topLeft.y - 6f;
                frame.style.width = bounds.width + 12f;
                frame.style.height = bounds.height + 12f;
                Ui.Radius(frame, 12f);
                Ui.Border(frame, 3f, Theme.Gold);
                layer.Add(frame);
            }

            var card = Ui.Card(22f);
            card.pickingMode = PickingMode.Position;
            card.style.position = Position.Absolute;
            card.style.width = 560f;
            card.style.backgroundColor = Theme.Panel;
            Ui.Border(card, 2f, Theme.Gold);
            var mapBounds = _map.worldBound;
            var mapTopLeft = _overlay.WorldToLocal(mapBounds.position);
            card.style.left = mapTopLeft.x + mapBounds.width / 2f - 280f;
            // Когда рассказываем про карту, карточку ставим вниз, иначе — в середину карты.
            card.style.top = mapTopLeft.y + (step.Target() == _map ? mapBounds.height - 250f : mapBounds.height / 2f - 110f);

            card.Add(Ui.Text(EnglishUi ? $"Tutorial · {index + 1} of {steps.Length}" : $"Обучение · {index + 1} из {steps.Length}", 12f, Theme.TextDim, true));
            var title = Ui.Text(EnglishUi ? EnglishFirstGameTutorialTitles[index] : step.Title, 24f, Theme.Gold, true);
            title.style.marginTop = 4f;
            card.Add(title);
            var text = Ui.Text(EnglishUi ? EnglishFirstGameTutorialTexts[index] : step.Text, 15f);
            text.style.marginTop = 8f;
            text.style.marginBottom = 16f;
            card.Add(text);

            var buttons = Ui.Row();
            bool last = index == steps.Length - 1;
            var next = Ui.Button(last ? LocalizationService.Get("game.ui.160") : LocalizationService.Get("game.ui.161"), () => ShowTutorialStep(index + 1), ButtonKind.Primary, 15f);
            next.style.marginRight = 10f;
            buttons.Add(next);
            if (!last) buttons.Add(Ui.Button(LocalizationService.Get("game.ui.162"), FinishTutorial, ButtonKind.Ghost, 14f));
            card.Add(buttons);
            layer.Add(card);

            ShowOverlay(OverlayKind.Tutorial, layer, new Color(0f, 0f, 0f, 0.35f));
        }

        void FinishTutorial()
        {
            PlayerPrefs.SetInt(TutorialPrefsKey, 1);
            PlayerPrefs.Save();
            HideOverlay();
            OnTurnStarted();
        }

        // ================================================================== Мелочи

        void RefreshEvent()
        {
            var cityEvent = _game.CurrentEvent;
            bool playing = _game.Phase != GamePhase.GameOver && _game.Phase != GamePhase.SetupContracts;
            bool shown = _game.Config.EventsEnabled && playing;
            Ui.Show(_eventCard, shown);
            Ui.Show(_eventPill, shown);
            if (cityEvent == null)
            {
                // Спокойный круг: событие не выпало.
                var calm = new Color(0.55f, 0.60f, 0.70f);
                _eventChip.style.backgroundColor = calm;
                _eventTitle.text = LocalizationService.Get("game.ui.163");
                _eventTitle.style.color = calm;
                _eventText.text = LocalizationService.Get("game.ui.164");
                Ui.Border(_eventCard, 2f, new Color(calm.r, calm.g, calm.b, 0.35f));
                SetEventPill(calm, LocalizationService.Get("game.ui.163"));
                return;
            }
            var color = EventColor(cityEvent.Kind);
            _eventChip.style.backgroundColor = color;
            _eventTitle.text = CityEventTitle(cityEvent.Kind);
            _eventTitle.style.color = color;
            _eventText.text = CityEventDescription(cityEvent);
            Ui.Border(_eventCard, 2f, new Color(color.r, color.g, color.b, 0.6f));
            SetEventPill(color, CityEventTitle(cityEvent.Kind));
        }

        void SetEventPill(Color color, string title)
        {
            _eventPillDot.style.backgroundColor = color;
            _eventPillText.text = title;
            _eventPillText.style.color = color;
            Ui.Border(_eventPill, 1f, new Color(color.r, color.g, color.b, 0.55f));
        }

        /// <summary>Карточка события в панели мягко окрашивается цветом события и за пару секунд возвращается к обычной.</summary>
        void GlowEventCard(Color color) => _notifications.GlowEventCard(color);


        /// <summary>Подписи вкладок, активная вкладка, точки «есть новое» на журнале и меню.</summary>
        void RefreshTabs()
        {
            var viewer = _game.Players[Viewer];
            bool choosing = TryGetContractChooser(out _);
            _contractsTab.text = choosing ? (EnglishUi ? "Contracts •" : "Контракты •") : NeedsHandoff ? LocalizationService.Get("game.ui.018") : (EnglishUi ? $"Contracts · {viewer.Contracts.Count}" : $"Контракты · {viewer.Contracts.Count}");
            _logTab.text = _logTotal > _logSeenTotal && _sheet != SheetKind.Log ? (EnglishUi ? "Journal •" : "Журнал •") : LocalizationService.Get("game.ui.021");
            StyleTab(_actionsTab, _sheet == SheetKind.Actions);
            StyleTab(_contractsTab, _sheet == SheetKind.Contracts);
            StyleTab(_logTab, _sheet == SheetKind.Log);
            StyleTab(_playersTab, _playersOpen);
            // Красная точка на «Меню» — кто-то выполнил цель мэрии, а вы ещё не смотрели.
            int taken = _game.ActiveGoals.Count(g => _game.GoalOwner(g.Id).HasValue);
            Ui.Show(_menuDot, taken > _seenGoalOwners && !_drawerOpen);
        }

        static void StyleTab(UnityEngine.UIElements.Button tab, bool active)
        {
            if (tab.name?.StartsWith("gamepad-match-", StringComparison.Ordinal) == true)
                MenuSkin.SelectTab(tab, active);
            tab.style.color = active ? Theme.Gold : MenuSkin.Muted;
            tab.style.borderBottomColor = active ? Theme.Accent : new Color(0f, 0f, 0f, 0f);
        }

        /// <summary>Куда летят карты и монетки игрока: строка в панели «Игроки», если она открыта, иначе его портрет внизу.</summary>
        VisualElement PlayerAnchor(int index)
        {
            if (_playersOpen && index >= 0 && index < _playerRows.Length) return _playerRows[index].Root;
            return index >= 0 && index < _playerChips.Length ? _playerChips[index].Root : _playersTab;
        }

        /// <summary>Откуда летит открытая карта: из ряда, если панель действий открыта, иначе от вкладки «Действия».</summary>
        VisualElement FaceUpAnchor(int slot) =>
            _sheet == SheetKind.Actions && slot >= 0 && slot < _faceUp.Length ? (VisualElement)_faceUp[slot] : _actionsTab;

        VisualElement DeckAnchor => _sheet == SheetKind.Actions ? (VisualElement)_deckButton : _actionsTab;

        /// <summary>Подсказка при наведении на элемент интерфейса (у UI Toolkit в игре своих подсказок нет).</summary>
        void AttachTooltip(VisualElement element, Func<string> text)
        {
            element.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (_game == null || _overlayKind != OverlayKind.None) return;
                var value = text();
                if (string.IsNullOrEmpty(value)) return;
                _tooltipText.text = value;
                var bounds = element.worldBound;
                var below = _fx.WorldToLocal(new Vector2(bounds.xMin, bounds.yMax + 8f));
                var above = _fx.WorldToLocal(new Vector2(bounds.xMin, bounds.yMin - 130f));
                float availableWidth = _fx.layout.width;
                float availableHeight = _fx.layout.height;
                float tooltipWidth = GameFxTuning.TooltipWidth(availableWidth);
                _tooltip.style.width = tooltipWidth;
                bool fromBottom = bounds.center.y > _fx.worldBound.center.y;
                var ideal = fromBottom ? above : below;
                var position = GameFxTuning.TooltipPosition(
                    ideal - new Vector2(18f, 18f),
                    new Vector2(availableWidth, availableHeight), tooltipWidth, 130f);
                _tooltip.style.left = position.x;
                _tooltip.style.top = position.y;
                Ui.Show(_tooltip, true);
            });
            element.RegisterCallback<PointerLeaveEvent>(_ => Ui.Show(_tooltip, false));
        }

        string ResourceTooltip(Resource resource) => GameTooltipText.ResourceCards(_game, Viewer, NeedsHandoff, resource);

        string PiecesTooltip() => GameTooltipText.Pieces(_game, Viewer);

        /// <summary>Адаптивность: на узком окне прячем второстепенное, панели не шире окна.</summary>
        void AdaptLayout()
        {
            float width = Root.layout.width;
            if (float.IsNaN(width) || width < 100f) return;
            var tier = GameHudLayout.ForWidth(width);
            bool showLogo = GameHudLayout.ShowClassicLogo(tier);
            Ui.Show(_logo, showLogo);
            Ui.Show(_logoDivider, showLogo);
            // On Deck the chip remains focusable and its full event text
            // remains accessible through tooltip/drawer; only its long
            // caption is hidden to preserve actionable HUD buttons.
            Ui.Show(_eventPillText, GameHudLayout.ShowClassicEventText(tier));
            _eventPillText.style.maxWidth = GameHudLayout.ClassicEventMaxWidth(tier);
            Ui.Padding(_topBar, 0f, GameHudLayout.HorizontalPadding(tier));
            _gamepadGuide.style.maxWidth = GameHudLayout.GuideMaxWidth(width);
            _turnLabel.style.maxWidth = GameHudLayout.ClassicTurnMaxWidth(tier);
            float gap = GameHudLayout.ActionGap(tier);
            _undoButton.style.marginRight = gap;
            _redoButton.style.marginRight = gap;
            _logTab.style.marginRight = gap;
            _menuButton.style.marginRight = gap;
            void Fit(VisualElement sheet, float preferred)
            {
                float w = GameFxTuning.SheetWidth(width, preferred);
                sheet.style.width = w;
                sheet.style.marginLeft = -w / 2f;
            }
            Fit(_actionsSheet, ActionsWidth);
            FitContracts(width);
            _contractsSheet.style.maxHeight = Length.Percent(100f);
            bool compact = GameFxTuning.CompactActions(width);
            _actionsLayoutRow.style.flexDirection = compact ? FlexDirection.Column : FlexDirection.Row;
            if (compact)
            {
                _actionsLayoutRow.style.width = Length.Percent(100f);
                _faceUpRow.style.width = Length.Percent(100f);
            }
            else
            {
                _actionsLayoutRow.style.width = StyleKeyword.Auto;
                _faceUpRow.style.width = StyleKeyword.Auto;
            }
            _faceUpRow.style.flexWrap = compact ? Wrap.Wrap : Wrap.NoWrap;
            _faceUpRow.style.marginRight = compact ? 0f : 18f;
            _faceUpRow.style.marginBottom = compact ? 10f : 0f;
            if (compact) _actionButtons.style.width = Length.Percent(100f);
            else _actionButtons.style.width = StyleKeyword.Auto;
            _logSheet.style.width = GameFxTuning.SheetWidth(width, 640f);
            _logSheet.style.maxHeight = Mathf.Max(120f, Root.layout.height - TopBarHeight - BottomBarHeight - 12f);
            _statusBanner.style.maxWidth = GameFxTuning.SheetWidth(width, 760f);
            _statusBanner.style.top = width < 900f ? 58f : 12f;
            _notifications.AdaptWidth(width);
            _drawer.style.width = Mathf.Min(DrawerWidth, width * 0.9f);
            _drawer.style.maxHeight = Mathf.Max(120f, Root.layout.height - TopBarHeight - BottomBarHeight - 16f);
        }

        /// <summary>Подсказка над местом карты: район, дороги, ваши контракты с этим районом.</summary>
        void OnLocationHover(Location location, Vector2 position)
        {
            if (location == null || _overlayKind != OverlayKind.None || _game == null) return;
            ShowMapTooltip(LocationTooltip(location), position);
        }

        string LocationTooltip(Location location) => GameTooltipText.Location(_game, location, Viewer, NeedsHandoff);

        static string MayorGoalName(MayorGoal goal)
        {
            if (!EnglishUi) return goal.Name;
            switch (goal.Kind)
            {
                case GoalKind.Locations: return "District Connections";
                case GoalKind.Bridges: return "Bridge Builder";
                case GoalKind.Network: return "Connected Network";
                case GoalKind.ResourcePieces: return "Material Roads";
                case GoalKind.LongRoads: return "Long Roads";
                default: return goal.Name;
            }
        }

        static string MayorGoalDescription(MayorGoal goal, CityMap map)
        {
            if (!EnglishUi) return goal.Describe(map);
            switch (goal.Kind)
            {
                case GoalKind.Locations:
                    return $"Build your roads at {goal.Count} of {map.LocationsIn(goal.District).Count} locations in {DisplayPlace(map.DistrictName(goal.District))}";
                case GoalKind.Bridges:
                    return $"Build {goal.Count} bridges across the river";
                case GoalKind.Network:
                    return $"Connect {goal.Count} districts in one network";
                case GoalKind.ResourcePieces:
                    return $"Build {goal.Count} road segments using {Palette.CardTitle(goal.Resource ?? Resource.Asphalt)}";
                case GoalKind.LongRoads:
                    return $"Build {goal.Count} roads of length {goal.Length} or more";
                default: return goal.Describe(map);
            }
        }

        /// <summary>Цели мэрии: название, награда, условие и статус — свободна (с прогрессом зрителя) или чья.</summary>
        void RefreshGoals()
        {
            _goalsBox.Clear();
            var goals = _game.ActiveGoals;
            Ui.Show(_goalsBox, goals.Count > 0);
            Ui.Show(_goalsTitle, goals.Count > 0);
            if (goals.Count == 0) return;
            var goalsNote = Ui.Text(LocalizationService.Get("game.tooltip.goal_reward"), 13f, MenuSkin.Muted);
            goalsNote.style.whiteSpace = WhiteSpace.Normal;
            goalsNote.style.marginBottom = 6f;
            _goalsBox.Add(goalsNote);
            var viewer = _game.Players[Viewer];
            foreach (var goal in goals)
            {
                var owner = _game.GoalOwner(goal.Id);
                var row = Ui.Row();
                row.style.backgroundColor = Theme.PanelLight;
                row.style.marginBottom = 4f;
                row.style.alignItems = Align.Center;
                Ui.Radius(row, 6f);
                Ui.Padding(row, 5f, 8f);
                if (owner.HasValue) Ui.Border(row, 2f, Palette.PlayerColor(owner.Value));

                var texts = Ui.Column();
                texts.style.flexGrow = 1f;
                texts.style.flexShrink = 1f;
                texts.Add(Ui.Text(MayorGoalName(goal), 13f, owner.HasValue ? Theme.TextDim : Theme.Text, true));
                string status = owner.HasValue
                    ? LocalizationService.Get("game.ui.167") + _game.Players[owner.Value].Name
                    : (EnglishUi ? $"{MayorGoalDescription(goal, _game.Map)} · yours: {Math.Min(goal.Count, _game.GoalProgress(viewer.Index, goal))}/{goal.Count}" : $"{goal.Describe(_game.Map)} · у вас {Math.Min(goal.Count, _game.GoalProgress(viewer.Index, goal))}/{goal.Count}");
                var statusLabel = Ui.Text(status, 13f, owner.HasValue ? Palette.PlayerColor(owner.Value) : MenuSkin.Muted);
                statusLabel.style.whiteSpace = WhiteSpace.Normal;
                texts.Add(statusLabel);
                row.Add(texts);

                row.Add(Ui.Text("+" + goal.Points, 14f, owner.HasValue ? Theme.TextDim : Theme.Gold, true));
                _goalsBox.Add(row);
            }
        }

        static string CityEventTitle(CityEventKind kind)
        {
            if (!EnglishUi)
            {
                switch (kind)
                {
                    case CityEventKind.RushHour: return "Час пик";
                    case CityEventKind.Repair: return "Ремонт";
                    case CityEventKind.Subsidy: return "Субсидия мэрии";
                    case CityEventKind.Parade: return "Парад";
                    case CityEventKind.Snow: return "Снегопад";
                    case CityEventKind.Investor: return "Инвестор";
                    case CityEventKind.AsphaltDelivery: return "Поставка асфальта";
                    case CityEventKind.ConcreteShortage: return "Дефицит бетона";
                    default: return "Новый район";
                }
            }
            switch (kind)
            {
                case CityEventKind.RushHour: return "Rush Hour";
                case CityEventKind.Repair: return "Roadworks";
                case CityEventKind.Subsidy: return "City Hall Subsidy";
                case CityEventKind.Parade: return "Parade";
                case CityEventKind.Snow: return "Snowfall";
                case CityEventKind.Investor: return "Investor";
                case CityEventKind.AsphaltDelivery: return "Asphalt Delivery";
                case CityEventKind.ConcreteShortage: return "Concrete Shortage";
                default: return "New District";
            }
        }

        string CityEventDescription(CityEvent cityEvent)
        {
            if (!EnglishUi) return cityEvent.Describe(_game);
            var config = _game.Config;
            switch (cityEvent.Kind)
            {
                case CityEventKind.RushHour:
                    return $"Roads built this round become busy highways: tolls cost {config.TollPerRoad * config.RushHourTollMultiplier} pts instead of {config.TollPerRoad}.";
                case CityEventKind.Repair:
                {
                    var roads = new List<string>();
                    foreach (var id in cityEvent.ClosedRoads)
                    {
                        var road = _game.Map.GetRoad(id);
                        if (road != null)
                            roads.Add(DisplayPlace(_game.Map.LocationName(road.A)) + " — " + DisplayPlace(_game.Map.LocationName(road.B)));
                    }
                    return roads.Count == 0 ? "No available roads were found for repairs."
                        : "Construction blocked for this round: " + string.Join("; ", roads) + ".";
                }
                case CityEventKind.Subsidy:
                    return $"Bridges cost {config.BridgeSubsidy} fewer steel cards this round (minimum one).";
                case CityEventKind.Parade:
                    return $"District {DisplayPlace(_game.Map.DistrictName(config.ParadeDistrict))} is closed: roads touching it cannot be built this round.";
                case CityEventKind.Snow:
                    return $"Gravel roads cost {config.SnowExtraCost} extra cards this round.";
                case CityEventKind.Investor:
                    return $"Every road built this round earns an extra +{config.InvestorBonus} pts.";
                case CityEventKind.AsphaltDelivery:
                    return $"Asphalt roads cost {config.AsphaltDeliveryDiscount} fewer cards this round (minimum one).";
                case CityEventKind.ConcreteShortage:
                    return $"Concrete roads cost {config.ConcreteShortageExtraCost} extra cards this round; a City Hall permit waives the surcharge.";
                default:
                    return $"New district {DisplayPlace(_game.Map.DistrictName(cityEvent.DistrictId))} opened on the outskirts, bringing locations, roads and contracts.";
            }
        }

        public static Color EventColor(CityEventKind kind)
        {
            switch (kind)
            {
                case CityEventKind.RushHour: return new Color(1f, 0.60f, 0.20f);
                case CityEventKind.Repair: return new Color(0.95f, 0.36f, 0.36f);
                case CityEventKind.Subsidy: return new Color(0.45f, 0.75f, 1f);
                case CityEventKind.Parade: return new Color(0.80f, 0.50f, 1f);
                case CityEventKind.Snow: return new Color(0.85f, 0.92f, 1f);
                case CityEventKind.Investor: return new Color(1f, 0.85f, 0.30f);
                case CityEventKind.AsphaltDelivery: return new Color(0.38f, 0.85f, 0.70f);
                case CityEventKind.ConcreteShortage: return new Color(1f, 0.52f, 0.32f);
                default: return new Color(0.40f, 0.85f, 0.50f);
            }
        }

        string LocationName(string locationId) => _game.Map.LocationName(locationId);

        string DistrictName(string districtId) => DisplayPlace(_game.Map.DistrictName(districtId));

        /// <summary>Подпись способа оплаты; cost — сколько карт стоит действие (с учётом скидок и событий).</summary>
        static string PaymentLabel(int cost, PaymentOption option)
        {
            if (option.Resource == Resource.Machinery) return EnglishUi ? $"Machinery only × {option.Machinery}" : $"Только техника × {option.Machinery}";
            string main = $"{Palette.CardTitle(option.Resource)} × {cost - option.Machinery}";
            return option.Machinery == 0 ? main : EnglishUi ? $"{main} + machinery × {option.Machinery}" : $"{main} + техника × {option.Machinery}";
        }
    }
}
