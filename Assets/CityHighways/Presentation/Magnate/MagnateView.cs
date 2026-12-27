using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Экран «Логистического магната». Карта на всю ширину между верхней строкой (город, раунд, событие, компании
    /// с репутацией) и нижней панелью (MagnateView.Panel.cs: контекстный раздел, «Грузы», «Заказы мэрии», «Действия»
    /// и всплывающие окна над ними). Карта спокойная: одно покрытие дорог, крупные фишки, значки хабов, фокус под
    /// курсором, слои; мини-карта слева внизу. Поверх карты — фуры (кабина и кузов цвета компании, груз — цветом
    /// вида), очереди в пробках с часами, перекрытые дороги, уровни хабов. Все фуры едут разом: скоропорт быстрее,
    /// тяжёлые — медленнее. Обучение — MagnateView.Coach.cs.
    /// </summary>
    public sealed partial class MagnateView
    {
        const float TopBarHeight = 56f, AnimationSeconds = 2.2f;
        static bool En => LocalizationService.Language == "en";
        static string Place(string name) => MagnateLocationText.Name(name);
        static string DifficultyName(MagnateDifficulty value) => En
            ? (value == MagnateDifficulty.Easy ? "Easy" : value == MagnateDifficulty.Normal ? "Normal" : value == MagnateDifficulty.Hard ? "Hard" : "Expert")
            : MagnateConfig.Title(value);

        readonly CityHighwaysApp _app;
        readonly GameSetup _setup;
        readonly LogisticsGame _game;
        readonly bool _recordResults;
        readonly System.Random _botRandom;
        readonly string _previewOwner;
        readonly bool _resumedPreview;
        bool _previewStorageReady;
        int _previewAutosaveRound;

        public VisualElement Root { get; }
#if CITY_HIGHWAYS_STANDALONE_SMOKE
        internal LogisticsGame StandaloneSmokeGame => _game;
#endif
        bool _gamepadFocusActive;
        readonly GamepadFocusReturn _gamepadFocusReturn = new GamepadFocusReturn();
        readonly Label _gamepadGuide;
        readonly VisualElement _mapArea, _players, _handoff, _results;
        readonly VisualElement _magnateTopBar;
        readonly Label _magnateModeTitle;
        readonly Label _roundLabel, _eventChip, _tooltip, _banner;
        readonly VisualElement _eventIcon;
        readonly MapView _map;
        readonly MiniMapView _minimap;
        internal const int JournalLimit = 400;
        readonly List<(int round, string text)> _log = new List<(int, string)>();
        int _journalRound, _journalPage;

        internal static int AppendJournal(List<(int round, string text)> entries, int seen, int round, string message)
        {
            entries.Add((round, message));
            int excess = Math.Max(0, entries.Count - JournalLimit);
            if (excess > 0) entries.RemoveRange(0, excess);
            return Math.Max(0, seen - excess);
        }

        void RecordJournal(string text) => _logSeen = AppendJournal(_log, _logSeen, _game.Round, text);
        /// <summary>Кнопки «Журнал», «Меню», «Настройки» в правом углу верхней строки (к их правому краю прижимаются их окна).</summary>
        VisualElement _topActions;
        Button _journalButton;
        int _logSeen;
        readonly HashSet<CargoKind> _hiddenKinds = new HashSet<CargoKind>();
        VisualElement _layersPanel;
        readonly VisualElement _layersList;

        City3DScene _city3D;
        bool _dirty = true;
        int _selectedTruck = -1;
        float _botTimer = -1f;
        bool _awaitingHandoff, _resultsShown;
        RoundReport _animating;
        float _animationTime;
        float _tooltipHeight;
        RoundReport _shownReport;
        int _roundShown;
        List<string> _preview;
        float _time;

        public MagnateView(CityHighwaysApp app, GameSetup setup, LogisticsGame game)
            : this(app,setup,game,true) { }

        internal MagnateView(CityHighwaysApp app, GameSetup setup, LogisticsGame game, bool recordResults,
            string previewOwner = null, MagnateLoadedSession resumed = null)
        {
            _app = app;
            _setup = setup;
            _game = game;
            _game.TrackRoundReports();
            _recordResults = recordResults && !setup.IsMagnateEconomyPreview;
            _previewOwner = setup.IsMagnateEconomyPreview ? previewOwner : null;
            _resumedPreview = setup.IsMagnateEconomyPreview && resumed != null;
            _botRandom = setup.IsMagnateEconomyPreview
                ? (System.Random)(resumed?.BotRandom ?? new MagnateBotRandom())
                : new System.Random(17);
            if (_resumedPreview)
            {
                _time = resumed.Data.playSeconds;
                // The logical state is already AFTER this report. Never animate it again.
                _shownReport = game.LastReport;
                _previewAutosaveRound = game.Round;
            }
            _game.StateChanged += () => _dirty = true;
            _game.Log += message =>
            {
                RecordJournal(message);
                _dirty = true;
                RefreshJournalButton();
            };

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

            _mapArea = Ui.Box();
            _mapArea.style.position = Position.Absolute;
            _mapArea.style.left = 0f;
            _mapArea.style.right = 0f;
            _mapArea.style.top = TopBarHeight;
            _mapArea.style.bottom = BottomHeight;
            Root.Add(_mapArea);

            _map = new MapView();
            _map.CanGamepadTarget = () => GamepadMapTargetPolicy.AllowsInput(
                HumanTurn,
                _resultsShown,
                _modal != null || _popupKind != null,
                _awaitingHandoff,
                _animating != null);
            Ui.Fill(_map);
            _map.Hovered += OnRoadHover;
            _map.LocationHovered += OnLocationHover;
            _map.RoadClicked += OnRoadClicked;
            _map.LocationClicked += OnLocationClicked;
            _map.Overlay = DrawOverlay;
            _mapArea.Add(_map);

            // Мини-карта: грузы на хабах (цвет вида) и фуры (цвет компании).
            _minimap = new MiniMapView(_map, 200f, 150f, app.Display?.minimapScale ?? 1f);
            _minimap.style.position = Position.Absolute;
            _minimap.style.left = 14f;
            _minimap.style.bottom = 14f;
            _minimap.Extra = DrawMinimap;
            _mapArea.Add(_minimap);

            // Слои карты: кнопка в правом верхнем углу карты, по клику — список переключателей.
            _layersPanel = new VisualElement();
            _layersPanel.style.position = Position.Absolute;
            _layersPanel.style.right = 14f;
            _layersPanel.style.top = 14f;
            _layersPanel.style.alignItems = Align.FlexEnd;
            var layersButton = Ui.Button(LocalizationService.Get("magnate.ui.001"), () =>
            {
                bool open = _layersList.style.display == DisplayStyle.None;
                // Справа под кнопкой — и панель грузов: открываем слои — грузы закрываются.
                if (open && (_popupKind == "cargo" || _popupKind == "cargoDetail")) ClosePopup(false);
                Ui.Show(_layersList, open);
                _app.Sound.Play(Sfx.Click, 0.4f);
            }, ButtonKind.Secondary, 13f);
            layersButton.style.width = 130f;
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

            _banner = Ui.Text("", 16f, Theme.Text, true);
            _banner.style.position = Position.Absolute;
            _banner.style.top = 12f;
            _banner.style.left = Length.Percent(50f);
            _banner.style.translate = new Translate(Length.Percent(-50f), new Length(0f));
            _banner.style.backgroundColor = Theme.PanelGlass;
            _banner.style.maxWidth = 640f;
            _banner.style.whiteSpace = WhiteSpace.Normal;
            _banner.style.unityTextAlign = TextAnchor.MiddleCenter;
            Ui.Padding(_banner, 8f, 16f);
            Ui.Radius(_banner, 10f);
            _banner.pickingMode = PickingMode.Ignore;
            Ui.Show(_banner, false);
            _mapArea.Add(_banner);

            _tooltip = Ui.Text("", 13f * DisplaySettings.NormalizeUiScale(app.Display?.mapTooltipScale ?? 1f), Theme.Text);
            _tooltip.name = "magnate-map-tooltip";
            _tooltip.style.position = Position.Absolute;
            MenuSkin.Panel(_tooltip);
            _tooltip.style.borderTopWidth = 3;
            _tooltip.style.borderTopColor = Theme.Gold;
            _tooltip.style.whiteSpace = WhiteSpace.Normal;
            _tooltip.style.maxWidth = 320f;
            Ui.Padding(_tooltip, 6f, 10f);
            _tooltip.pickingMode = PickingMode.Ignore;
            Ui.Show(_tooltip, false);
            _mapArea.Add(_tooltip);

            // Верхняя панель: город, раунд, сложность, компании, меню.
            _magnateTopBar = Ui.Row();
            _magnateTopBar.style.position = Position.Absolute;
            _magnateTopBar.style.left = 0f;
            _magnateTopBar.style.right = 0f;
            _magnateTopBar.style.top = 0f;
            _magnateTopBar.style.height = TopBarHeight;
            _magnateTopBar.style.backgroundColor = Theme.Panel;
            _magnateTopBar.style.alignItems = Align.Center;
            Ui.Padding(_magnateTopBar, 0f, 16f);
            Root.Add(_magnateTopBar);
            _magnateModeTitle = Ui.Text(_setup.IsMagnateEconomyPreview ? (En ? "Magnate 2.0 · test" : "Магнат 2.0 · тест") : LocalizationService.Get("magnate.ui.002"), 17f, Theme.Text, true);
            _magnateModeTitle.style.marginRight = 14f;
            _magnateTopBar.Add(_magnateModeTitle);
            _roundLabel = Ui.Text("", 14f, Theme.TextDim);
            _roundLabel.style.whiteSpace = WhiteSpace.NoWrap;
            _roundLabel.style.overflow = Overflow.Hidden;
            _roundLabel.style.textOverflow = TextOverflow.Ellipsis;
            _roundLabel.style.flexShrink = 1f;
            _roundLabel.style.marginRight = 12f;
            _magnateTopBar.Add(_roundLabel);
            // Событие раунда — плашка в верхней строке (подробности во всплывающей подсказке).
            _eventChip = Ui.Text("", 12f, Theme.Gold, true);
            _eventChip.style.whiteSpace = WhiteSpace.NoWrap;
            _eventChip.style.overflow = Overflow.Hidden;
            _eventChip.style.textOverflow = TextOverflow.Ellipsis;
            _eventChip.style.flexShrink = 1f;
            _eventChip.style.backgroundColor = new Color(0.30f, 0.20f, 0.12f);
            Ui.Padding(_eventChip, 3f, 8f);
            Ui.Radius(_eventChip, 6f);
            Ui.Border(_eventChip, 1f, Theme.Gold);
            _eventChip.style.marginRight = 14f;
            _eventChip.pickingMode = PickingMode.Position;
            Ui.Show(_eventChip, false);
            _eventIcon = new VisualElement();
            _eventIcon.style.marginRight = 6f;
            _magnateTopBar.Add(_eventIcon);
            _magnateTopBar.Add(_eventChip);
            _players = Ui.Row();
            _players.style.flexGrow = 1f;
            _players.style.overflow = Overflow.Hidden;
            _magnateTopBar.Add(_players);
            // Справа, как в соревновании: «Журнал» (с точкой, когда есть новые записи), «Меню» (обучение, правила,
            // выход), «Настройки» — в самом углу. Окна журнала и меню открываются под строкой у правого края.
            _topActions = Ui.Row();
            _topActions.style.alignItems = Align.Center;
            _journalButton = Ui.Button(LocalizationService.Get("magnate.ui.003"), () =>
            {
                _journalRound = _journalPage = 0;
                TogglePopup("log", TopSection);
                _logSeen = _log.Count;
                RefreshJournalButton();
            }, ButtonKind.Ghost, 14f);
            _journalButton.name = "gamepad-magnate-journal";
            _journalButton.style.marginRight = 8f;
            _journalButton.style.minHeight = 40f;
            _topActions.Add(_journalButton);
            var menu = new IconButton(IconButton.Glyph.Menu, LocalizationService.Get("magnate.ui.004"), () => TogglePopup("menu", TopSection));
            menu.style.marginRight = 8f;
            _topActions.Add(menu);
            _topActions.Add(new IconButton(IconButton.Glyph.Gear, LocalizationService.Get("magnate.ui.005"), () => ToggleModal("settings")));
            _magnateTopBar.Add(_topActions);

            BuildBottomBar();
            BuildCoach();

            _handoff = Overlay();
            _results = Overlay();
            _results.name = "magnate-match-results";
            Root.Add(_handoff);
            Root.Add(_results);
            // Настройки и полные правила — поверх всего, даже поверх итогов партии.
            BuildModals();
            _gamepadGuide = GamepadControlGuide.Create();
            _gamepadGuide.style.bottom = BottomHeight + 8f;
            Root.Add(_gamepadGuide);
            Root.RegisterCallback<GeometryChangedEvent>(evt =>
                AdaptMagnateHeader(evt.newRect.width));
        }

        static VisualElement Overlay()
        {
            var overlay = new VisualElement();
            Ui.Fill(overlay);
            overlay.style.backgroundColor = Theme.ShadeOpaque;
            overlay.style.alignItems = Align.Center;
            overlay.style.justifyContent = Justify.Center;
            overlay.pickingMode = PickingMode.Position;
            Ui.Show(overlay, false);
            return overlay;
        }

        // ================================================================== Запуск и кадр

        public void Begin()
        {
            // A fresh Magnate run cannot inherit controller focus from the
            // previous game's modals, popups or game HUD.
            _gamepadFocusReturn.Reset();
            _map.TiltEnabled = _app.Display == null || _app.Display.tiltedBoard;
            // Спокойная карта магната: одно покрытие дорог, крупные фишки, значки хабов, фокус под курсором.
            _map.CalmRoads = true;
            // Дороги лежат на наклонённой земле, городские — без подсветки, ещё не построенные — пунктиром.
            _map.GroundRoads = true;
            _map.PlainPublicRoads = true;
            _map.DashedFreeRoads = true;
            _map.LocationScale = 1.3f;
            _map.HubIcons = true;
            _map.FocusExempt = id => _game.HubAt(id) != null;
            // Цена свободной улицы в очках стройки — плашкой на дороге, только в свою стройку.
            // В раунде стройки, когда своя дорога уже куплена, цены не нужны.
            _map.RoadBadge = road => Has(Layer.RoadCost) && _game.Phase == MagnatePhase.Build && HumanTurn && !_game.IsBuilt(road.Id) && _game.OpeningRoadsLeft > 0
                ? _game.BuildCost(road).ToString() : null;
            _map.RoadBadgeMuted = road => _game.BuildCost(road) > _game.CurrentPlayer.BuildPoints;
            _map.SetGame(_game.Board);
            _minimap.SetGame(_game.Board);
            Ui.Show(_minimap, _app.Display == null || _app.Display.showMinimap);
            RecordJournal((En ? $"City {Place(_game.Map.Name)}, difficulty: {DifficultyName(_game.Config.Difficulty)}. " : $"Город {_game.Map.Name}, сложность «{MagnateConfig.Title(_game.Config.Difficulty)}». ") +
                     (En ? $"Hubs: {string.Join(", ", _game.Hubs.Select(h => Place(_game.Map.LocationName(h.LocationId))))}." : $"Хабы: {string.Join(", ", _game.Hubs.Select(h => _game.Map.LocationName(h.LocationId)))}."));
            ApplyLayers();
            if (_resumedPreview)
                RecordJournal(En ? "Saved preview restored." : "Тестовая партия восстановлена.");
            else if (_game.Config.RandomFirstPlayer)
            {
                var first = _game.CurrentPlayer;
                RecordJournal((En ? $"First turn: {first.Name}." : $"Жребий: первым ходит {first.Name}."));
                Toast(first.IsBot ? (En ? $"First turn: {first.Name}." : $"Жребий: первым ходит {first.Name}.") : (En ? $"You go first, {first.Name}!" : $"Жребий: вы ходите первым, {first.Name}!"), 3.5f);
            }
            StartTurn();
            if (!_setup.IsMagnateEconomyPreview && (_setup.forceMagnateTutorial || (!_setup.magnateTutorialDone && _game.Players.Any(p => !p.IsBot)))) StartCoach();
            if (_setup.IsMagnateEconomyPreview && !_resumedPreview && _game.Players.Count(p => !p.IsBot) == 1)
                StartEconomyCoach();
            _setup.forceMagnateTutorial = false;
            _dirty = true;
        }

        public void Tick(float deltaTime)
        {
            _time += deltaTime;
            _map.Tick(deltaTime);
            Sync3D(deltaTime);
            _minimap.Refresh();

            if (_animating != null)
            {
                _animationTime += deltaTime;
                if (_animationTime >= AnimationSeconds) FinishAnimation();
            }
            else if (_game.LastReport != null && _game.LastReport != _shownReport)
                StartAnimation(_game.LastReport);

            if (_botTimer >= 0f && _animating == null)
            {
                _botTimer -= deltaTime;
                if (_botTimer < 0f) BotStep();
            }

            EconomyCoachTick();
            string selectedControllerControl = null;
            if (_dirty)
            {
                selectedControllerControl = _gamepadFocusActive && Root.panel != null
                    ? (Root.panel.focusController.focusedElement as VisualElement)?.name
                    : null;
                _dirty = false;
                Refresh();
            }
            if (_map.GamepadExitedTargetingThisFrame) _gamepadFocusActive = true;
            VisualElement controllerScope = _modal != null ? _modalLayer :
                _awaitingHandoff ? _handoff :
                _resultsShown ? _results :
                _popupKind != null ? _popup : Root;
            // Match the Classic view: restore rebuilt controller targets
            // within the active modal/handoff/results screen, never the
            // underlying HUD while a blocking decision is visible.
            if (UiGamepadFocus.IsStableControllerName(selectedControllerControl))
                UiGamepadFocus.RestoreNamedFocus(
                    Root, controllerScope, selectedControllerControl);
            _gamepadFocusReturn.Update(Root, controllerScope, _gamepadFocusActive);
            UiGamepadFocus.MaintainGameplayFocus(Root, ref _gamepadFocusActive,
                _map.IsGamepadTargeting || _map.GamepadExitedTargetingThisFrame,
                controllerScope);
            GamepadControlGuide.Update(_gamepadGuide,
                GamepadControlGuide.Context.Magnate,
                UnityEngine.InputSystem.Gamepad.current != null, _gamepadFocusActive,
                _map.IsGamepadTargeting || controllerScope != Root,
                LocalizationService.Language == "en",
                GamepadControlGuide.TextEntryFocused(Root));
            UpdateMapEmphasis();
            CoachTick();
        }

        // ================================================================== Слои карты

        [Flags]
        public enum Layer
        {
            StationNames = 1, DistrictNames = 2, Cargo = 4, Trucks = 8, Traffic = 16, FreeRoads = 32, Focus = 64,
            /// <summary>Цены свободных дорог. Бит хранится наоборот (1 — выключено), чтобы у старых настроек слой был включён.</summary>
            RoadCost = 128,
            // Preview markers default on without migrating existing preferences.
            DistrictGrowth = 256
        }

        static readonly (Layer layer, string title, string hint)[] LayerItems =
        {
            (Layer.StationNames, LocalizationService.Get("magnate.ui.006"), LocalizationService.Get("magnate.ui.007")),
            (Layer.DistrictNames, LocalizationService.Get("magnate.ui.008"), LocalizationService.Get("magnate.ui.009")),
            (Layer.Cargo, LocalizationService.Get("magnate.ui.010"), LocalizationService.Get("magnate.ui.011")),
            (Layer.Trucks, LocalizationService.Get("magnate.ui.012"), LocalizationService.Get("magnate.ui.013")),
            (Layer.Traffic, LocalizationService.Get("magnate.ui.014"), LocalizationService.Get("magnate.ui.015")),
            (Layer.FreeRoads, LocalizationService.Get("magnate.ui.016"), LocalizationService.Get("magnate.ui.017")),
            (Layer.Focus, LocalizationService.Get("magnate.ui.018"), LocalizationService.Get("magnate.ui.019")),
            (Layer.RoadCost, LocalizationService.Get("magnate.ui.020"), LocalizationService.Get("magnate.ui.021")),
        };

        bool Has(Layer layer)
        {
            bool bit = ((Layer)_setup.magnateLayers & layer) != 0;
            return layer == Layer.RoadCost || layer == Layer.DistrictGrowth ? !bit : bit;
        }

        void BuildLayersList()
        {
            _layersList.Clear();
            var caption = Ui.Text(LocalizationService.Get("magnate.ui.022"), 12f, Theme.TextDim, true);
            caption.style.marginBottom = 6f;
            _layersList.Add(caption);
            var items = _setup.IsMagnateEconomyPreview
                ? LayerItems.Concat(new[] { (layer: Layer.DistrictGrowth, title: En ? "District growth" : "Развитие районов", hint: En ? "One or two chevrons show the district demand level." : "Один или два шеврона показывают уровень спроса района.") })
                : LayerItems.AsEnumerable();
            foreach (var item in items)
            {
                bool on = Has(item.layer);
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
                row.name = "gamepad-layer-magnate-" + (int)layer;
                void ToggleLayer()
                {
                    bool restore = _gamepadFocusActive && row.panel != null &&
                        row.panel.focusController.focusedElement == row;
                    _setup.magnateLayers ^= (int)layer;
                    SaveSetup();
                    ApplyLayers();
                    BuildLayersList();
                    if (restore) UiGamepadFocus.RestoreNamedFocus(_layersList, row.name);
                }
                row.RegisterCallback<ClickEvent>(_ => ToggleLayer());
                Ui.PixelEdges(row);
                GamepadSelectable.Attach(row, ToggleLayer);
                _layersList.Add(row);
            }
        }

        void ApplyLayers()
        {
            _map.SetLabelLayers(Has(Layer.StationNames), Has(Layer.DistrictNames));
            _map.FocusRadius = Has(Layer.Focus) ? 230f : 0f;
            UpdateMapEmphasis();
        }

        /// <summary>
        /// Иерархия карты по фазе: в стройку свободные дороги видны (их покупают), в маршруты — бледные
        /// (фуры ездят только по построенным), выключенный слой — не видны вовсе.
        /// </summary>
        void UpdateMapEmphasis()
        {
            float free = !Has(Layer.FreeRoads) ? 0f : _game.Phase == MagnatePhase.Build && HumanTurn ? 1f : 0.3f;
            _map.FreeRoadAlpha = free;
        }

        void StartTurn()
        {
            ClearMapTooltip();
            if (_game.Phase == MagnatePhase.GameOver)
            {
                ShowResults();
                return;
            }
            _selectedTruck = -1;
            _preview = null;
            AutoSavePreviewRound();
            if (_game.Round != _roundShown)
            {
                _roundShown = _game.Round;
                var fresh = _game.Events.FirstOrDefault(ev => ev.StartRound == _game.Round);
                if (fresh != null) Toast(En ? $"Event: {EventTitle(fresh)}. {EventDescription(fresh)}" : $"Событие: {fresh.Title}. {fresh.Description}", 4.5f);
            }
            var player = _game.CurrentPlayer;
            if (player.IsBot)
            {
                _botTimer = 0.6f;
                _dirty = true;
                return;
            }
            // Несколько людей за одним экраном — заставка, чтобы не подсмотреть чужой план.
            if (_game.Players.Count(p => !p.IsBot) > 1)
            {
                _awaitingHandoff = true;
                _handoff.Clear();
                var card = Ui.Card(26f);
                card.style.backgroundColor = Theme.Panel;
                card.style.alignItems = Align.Center;
                card.Add(Ui.Text((En ? $"Turn: {player.Name}" : $"Ход: {player.Name}"), 26f, Palette.PlayerColor(player.Index), true));
                var hint = Ui.Text((En ? "Other players, please look away: it is time to plan routes." : "Соперники, отвернитесь: сейчас будут планироваться маршруты."), 15f, Theme.TextDim);
                hint.style.marginTop = 10f;
                hint.style.marginBottom = 18f;
                card.Add(hint);
                card.Add(Ui.Button(En ? "Start Turn" : "Начать ход", () =>
                {
                    _awaitingHandoff = false;
                    Ui.Show(_handoff, false);
                    _dirty = true;
                }, ButtonKind.Primary, 16f));
                _handoff.Add(card);
                Ui.Show(_handoff, true);
            }
            _dirty = true;
        }

        void BotStep()
        {
            if (_game.Phase == MagnatePhase.GameOver || !_game.CurrentPlayer.IsBot) return;
            if (_game.Phase == MagnatePhase.Build)
            {
                // В раунде стройки ход бота на стройке и заканчивается (маршрутов нет).
                bool opening = _game.IsOpeningRound;
                LogisticsBot.Build(_game, _botRandom);
                if (opening)
                {
                    AfterTurn();
                    return;
                }
                _botTimer = 0.35f;
                return;
            }
            LogisticsBot.Plan(_game, _botRandom);
            AfterTurn();
        }

        /// <summary>После «Готово»: следующий игрок или (если раунд закрылся) анимация движения.</summary>
        void AfterTurn()
        {
            _botTimer = -1f;
            _selectedTruck = -1;
            _preview = null;
            if (_game.LastReport != null && _game.LastReport != _shownReport) return; // Tick запустит анимацию
            StartTurn();
        }

        // ================================================================== Анимация раунда

        void StartAnimation(RoundReport report)
        {
            _animating = report;
            _shownReport = report;
            _animationTime = 0f;
            Toast((En ? $"Round {report.Round}: trucks on the move…" : $"Раунд {report.Round}: фуры в пути…"), AnimationSeconds);
            if (report.Jams.Count > 0) _app.Sound.Play(Sfx.Horn, 0.6f);
            _dirty = true;
        }

        void FinishAnimation()
        {
            var report = _animating;
            _animating = null;
            int delivered = report.Moves.Count(m => m.Delivered != null);
            Toast(delivered > 0 || report.Jams.Count > 0
                ? (En ? $"Delivered: {delivered}" + (report.Jams.Count > 0 ? $" · traffic jams: {report.Jams.Count}" : "") : $"Доставлено: {delivered}" + (report.Jams.Count > 0 ? $" · пробок: {report.Jams.Count}" : ""))
                : (En ? "The round passed without incidents" : "Раунд прошёл спокойно"), 2.2f);
            if (delivered > 0) _app.Sound.Play(Sfx.Coin, 0.7f);
            StartTurn();
        }

        /// <summary>Доля анимации, за которую фура проходит путь: скоропорт быстрее, тяжёлые и крупногабарит — дольше.</summary>
        static float TravelShare(CargoKind? kind) =>
            kind == CargoKind.Perishable ? 0.62f : kind == CargoKind.Heavy || kind == CargoKind.Oversized ? 0.95f : 0.8f;

        static bool Queued(TruckMove move) =>
            move.StoppedBefore != null && (move.Reason == StopReason.Jam || move.Reason == StopReason.Oversized);

        TruckMove MoveOf(Truck truck) => (_animating ?? _game.LastReport)?.Moves.FirstOrDefault(m => m.Truck == truck.Id);

        /// <summary>Положение и направление фуры на экране.</summary>
        void TruckPose(Truck truck, int fanIndex, out Vector2 position, out Vector2 heading)
        {
            heading = Vector2.right;
            var move = MoveOf(truck);
            if (_animating != null && move != null && move.Stops.Count > 1)
            {
                float share = TravelShare(move.CargoKind);
                float k = Ui.EaseInOutCubic(Mathf.Clamp01(_animationTime / (AnimationSeconds * share)));
                float u = k * (move.Stops.Count - 1);
                int i = Mathf.Min(move.Stops.Count - 2, Mathf.FloorToInt(u));
                var a = _map.ScreenPositionOf(move.Stops[i]);
                var b = _map.ScreenPositionOf(move.Stops[i + 1]);
                if ((b - a).sqrMagnitude > 0.01f) heading = (b - a).normalized;
                position = Vector2.Lerp(a, b, u - i) + new Vector2(-heading.y, heading.x) * 3f; // правая полоса
                // Доехала до пробки — встаёт в очередь.
                if (k >= 1f && Queued(move)) QueuePose(truck, move, out position, out heading);
                return;
            }
            // Стоит в очереди перед пробкой (всю фазу планирования следующего раунда — тоже, пока фура там).
            if (move != null && Queued(move) && truck.Location == move.Stops[move.Stops.Count - 1])
            {
                QueuePose(truck, move, out position, out heading);
                return;
            }
            var at = _map.ScreenPositionOf(truck.Location);
            float angle = fanIndex * 2.1f + 0.7f;
            position = at + new Vector2(-15f, -13f) + (fanIndex == 0 ? Vector2.zero : new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 12f);
            var first = truck.Route.Count > 0 ? _game.Map.GetRoad(truck.Route[0]) : null;
            if (first != null)
            {
                var other = _map.ScreenPositionOf(first.A == truck.Location ? first.B : first.A);
                if ((other - at).sqrMagnitude > 1f) heading = (other - at).normalized;
            }
        }

        /// <summary>Очередь у въезда на дорогу в пробке: каждая следующая застрявшая фура — на корпус дальше.</summary>
        void QueuePose(Truck truck, TruckMove move, out Vector2 position, out Vector2 heading)
        {
            var road = _game.Map.GetRoad(move.StoppedBefore);
            string from = move.Stops[move.Stops.Count - 1];
            string to = road.A == from ? road.B : road.A;
            var a = _map.ScreenPositionOf(from);
            var b = _map.ScreenPositionOf(to);
            heading = (b - a).sqrMagnitude > 0.01f ? (b - a).normalized : Vector2.right;
            var report = _animating ?? _game.LastReport;
            int index = report.Moves
                .Where(m => Queued(m) && m.StoppedBefore == move.StoppedBefore && m.Stops[m.Stops.Count - 1] == from)
                .TakeWhile(m => m.Truck != truck.Id).Count();
            float shake = _animating != null ? Mathf.Sin(_time * 28f + truck.Id) * 0.6f : 0f;
            position = a + heading * (34f - index * 17f + shake) + new Vector2(-heading.y, heading.x) * 3f;
        }

        // ================================================================== Рисунок поверх карты

        static readonly Color RegularColor = new Color(0.72f, 0.52f, 0.32f);
        static readonly Color PerishableColor = new Color(0.36f, 0.80f, 0.36f);
        static readonly Color HeavyColor = new Color(1.00f, 0.60f, 0.18f);
        static readonly Color HazardColor = new Color(1.00f, 0.86f, 0.10f);
        static readonly Color FragileColor = new Color(0.55f, 0.82f, 1.00f);
        static readonly Color ValuableColor = new Color(0.86f, 0.62f, 1.00f);
        static readonly Color OversizedColor = new Color(0.95f, 0.36f, 0.30f);

        public static Color KindColor(CargoKind kind)
        {
            switch (kind)
            {
                case CargoKind.Perishable: return PerishableColor;
                case CargoKind.Heavy: return HeavyColor;
                case CargoKind.Hazard: return HazardColor;
                case CargoKind.Fragile: return FragileColor;
                case CargoKind.Valuable: return ValuableColor;
                case CargoKind.Oversized: return OversizedColor;
                default: return RegularColor;
            }
        }

        public static string KindLetter(CargoKind kind)
        {
            switch (kind)
            {
                case CargoKind.Perishable: return LocalizationService.Get("magnate.ui.023");
                case CargoKind.Heavy: return LocalizationService.Get("magnate.ui.024");
                case CargoKind.Hazard: return "!";
                case CargoKind.Fragile: return LocalizationService.Get("magnate.ui.025");
                case CargoKind.Valuable: return LocalizationService.Get("magnate.ui.026");
                case CargoKind.Oversized: return LocalizationService.Get("magnate.ui.027");
                default: return LocalizationService.Get("magnate.ui.028");
            }
        }

        void DrawOverlay(Painter2D p)
        {
            if (_popupKind == "report" && _report?.History != null)
            {
                DrawHistoryMarker(p, _report.History);
                return;
            }
            DrawDistrictGrowth(p, location => _map.ScreenPositionOf(location.Id), false);
            // Перекрытые событиями дороги: красно-белый шлагбаум поперёк и гаечный ключ рядом.
            foreach (var road in _game.Map.Roads)
            {
                if (!_game.IsClosed(road.Id)) continue;
                var a = _map.ScreenPositionOf(road.A);
                var b = _map.ScreenPositionOf(road.B);
                var mid = (a + b) * 0.5f;
                var dir = (b - a).sqrMagnitude > 0.01f ? (b - a).normalized : Vector2.right;
                var n = new Vector2(-dir.y, dir.x);
                for (int s = -2; s <= 2; s++)
                    Rotated(p, mid + n * s * 3.4f, n, 1.8f, 7f, s % 2 == 0 ? new Color(0.92f, 0.18f, 0.16f) : Color.white);
                Wrench(p, mid + n * 18f);
            }

            // Хабы: кольцо цвета владельца, точки уровня, грузы — пиксельные значки (с учётом фильтра).
            foreach (var hub in _game.Hubs)
            {
                var at = _map.ScreenPositionOf(hub.LocationId);
                if (hub.Owner >= 0)
                {
                    p.strokeColor = Palette.PlayerColor(hub.Owner);
                    p.lineWidth = 2.4f;
                    p.BeginPath();
                    p.Arc(at, 18f, Angle.Degrees(0f), Angle.Degrees(360f));
                    p.Stroke();
                }
                for (int l = 0; l < hub.Level; l++)
                    Square(p, at + new Vector2(-10f + l * 5f, 20f), 1.8f, l == 0 ? new Color(1f, 1f, 1f, 0.5f) : Theme.Gold);
                // Обучение: хабы пульсируют, пока о них рассказывает подсказка.
                if (_coachStep == CoachHubs)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 4f);
                    p.strokeColor = new Color(1f, 0.85f, 0.3f, 0.45f + 0.5f * pulse);
                    p.lineWidth = 3f;
                    p.BeginPath();
                    p.Arc(at, 20f + 6f * pulse, Angle.Degrees(0f), Angle.Degrees(360f));
                    p.Stroke();
                }
                if (!Has(Layer.Cargo)) continue;
                int k = 0;
                foreach (var waiting in _game.WaitingAt(hub.LocationId))
                {
                    if (_hiddenKinds.Contains(waiting.Kind)) continue;
                    var c = at + new Vector2(18f + k * 19f, -21f);
                    // Срочный скоропорт — пульсирующая красная рамка; груз для заказа мэрии — золотая точка.
                    if (Urgent(waiting))
                        Square(p, c, 9.4f + 0.6f * Mathf.Sin(_time * 6f), new Color(0.95f, 0.2f, 0.18f, 0.9f));
                    Square(p, c, 8f, KindColor(waiting.Kind));
                    Square(p, c, 7f, MenuSkin.Inset);
                    CargoIcons.Marker(p, c, waiting.Kind);
                    if (ForContract(waiting)) Disc(p, c + new Vector2(7f, -7f), 2.6f, Theme.Gold);
                    k++;
                }
            }

            if (Has(Layer.Traffic)) DrawTraffic(p);

            // Фуры, а над очередями в пробках — часы.
            var fan = new Dictionary<string, int>();
            var clocks = new HashSet<string>();
            foreach (var truck in _game.Trucks)
            {
                if (!Has(Layer.Trucks)) break;
                fan.TryGetValue(truck.Location, out int index);
                fan[truck.Location] = index + 1;
                TruckPose(truck, index, out var position, out var heading);
                var move = MoveOf(truck);
                var kind = _game.GetCargo(truck.Cargo)?.Kind ?? (_animating != null ? move?.CargoKind : null);
                // В 3D фура — модель сцены; поверх — только кольцо выбранной фуры.
                if (_city3D != null && _city3D.HasTrucks)
                {
                    if (truck.Id == _selectedTruck)
                    {
                        p.strokeColor = Color.white;
                        p.lineWidth = 2.2f;
                        p.BeginPath();
                        p.Arc(position, 15f, Angle.Degrees(0f), Angle.Degrees(360f));
                        p.Stroke();
                    }
                }
                else DrawTruck(p, position, heading, Palette.PlayerColor(truck.Owner), kind, truck.Id == _selectedTruck);
                if (move != null && Queued(move) && truck.Location == move.Stops[move.Stops.Count - 1])
                    clocks.Add(move.StoppedBefore + "|" + truck.Location);
            }
            foreach (var key in clocks)
            {
                var parts = key.Split('|');
                var jammed = _game.Map.GetRoad(parts[0]);
                var from = _map.ScreenPositionOf(parts[1]);
                var to = _map.ScreenPositionOf(jammed.A == parts[1] ? jammed.B : jammed.A);
                var dir = (to - from).sqrMagnitude > 0.01f ? (to - from).normalized : Vector2.right;
                Clock(p, from + dir * 34f + new Vector2(0f, -17f));
            }
        }

        /// <summary>Скоропорт, которому до конца нормы остался раунд или меньше.</summary>
        bool Urgent(Cargo cargo) => cargo.Kind == CargoKind.Perishable && cargo.SpawnRound + cargo.Norm - _game.Round <= 1;

        /// <summary>Груз засчитывается в действующий заказ мэрии.</summary>
        bool ForContract(Cargo cargo) => _game.Contracts.Any(c => c.OpenFor(_game.CurrentPlayerIndex) && (!c.Kind.HasValue || c.Kind == cargo.Kind));

        /// <summary>Загрузка дорог по прошлому раунду: линия по оси построенной дороги — зелёная, жёлтая, красная.</summary>
        void DrawTraffic(Painter2D p)
        {
            foreach (var road in _game.Map.Roads)
            {
                if (!_game.IsBuilt(road.Id)) continue;
                int traffic = _game.LastTraffic(road.Id);
                if (traffic == 0) continue;
                float load = traffic / (float)Math.Max(1, _game.Capacity(road));
                var color = load > 1f ? new Color(0.95f, 0.22f, 0.18f, 0.95f) : load >= 0.75f ? new Color(1f, 0.78f, 0.2f, 0.9f) : new Color(0.35f, 0.85f, 0.4f, 0.85f);
                p.strokeColor = color;
                p.lineWidth = 2.6f;
                p.BeginPath();
                p.MoveTo(_map.ScreenPositionOf(road.A));
                p.LineTo(_map.ScreenPositionOf(road.B));
                p.Stroke();
            }
        }

        /// <summary>Фура сверху: кузов цвета компании с пятном цвета груза, кабина посветлее, стекло.</summary>
        static void DrawTruck(Painter2D p, Vector2 c, Vector2 dir, Color company, CargoKind? kind, bool selected)
        {
            var trailer = c - dir * 2.5f;
            var cab = c + dir * 6.5f;
            var outline = new Color(0.05f, 0.06f, 0.08f, 0.95f);
            if (selected) Rotated(p, c + dir * 1.5f, dir, 11.5f, 6.6f, Color.white);
            Rotated(p, trailer, dir, 7.6f, 4.6f, outline);
            Rotated(p, cab, dir, 3.4f, 4.2f, outline);
            Rotated(p, trailer, dir, 6.8f, 3.8f, company);
            Rotated(p, cab, dir, 2.7f, 3.5f, Color.Lerp(company, Color.white, 0.25f));
            Rotated(p, cab + dir * 1.2f, dir, 0.9f, 2.6f, new Color(0.55f, 0.75f, 0.95f));
            if (kind.HasValue)
            {
                Rotated(p, trailer, dir, 4.6f, 2.3f, new Color(0f, 0f, 0f, 0.6f));
                Rotated(p, trailer, dir, 4f, 1.8f, KindColor(kind.Value));
            }
        }

        /// <summary>Прямоугольник, повёрнутый по направлению dir: halfLength вдоль, halfWidth поперёк.</summary>
        static void Rotated(Painter2D p, Vector2 c, Vector2 dir, float halfLength, float halfWidth, Color color)
        {
            var n = new Vector2(-dir.y, dir.x);
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(c - dir * halfLength - n * halfWidth);
            p.LineTo(c + dir * halfLength - n * halfWidth);
            p.LineTo(c + dir * halfLength + n * halfWidth);
            p.LineTo(c - dir * halfLength + n * halfWidth);
            p.ClosePath();
            p.Fill();
        }

        static void Square(Painter2D p, Vector2 c, float half, Color color) => Rotated(p, c, Vector2.right, half, half, color);

        static void Disc(Painter2D p, Vector2 c, float radius, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(0f), Angle.Degrees(360f));
            p.Fill();
        }

        /// <summary>Часы задержки: жёлтый циферблат с бегущей стрелкой.</summary>
        void Clock(Painter2D p, Vector2 c)
        {
            Disc(p, c, 8.5f, new Color(0.05f, 0.06f, 0.08f, 0.9f));
            Disc(p, c, 7f, new Color(1f, 0.85f, 0.3f));
            p.strokeColor = new Color(0.1f, 0.1f, 0.12f);
            p.lineWidth = 1.5f;
            float spin = _time * 2.5f;
            p.BeginPath();
            p.MoveTo(c);
            p.LineTo(c + new Vector2(Mathf.Sin(spin), -Mathf.Cos(spin)) * 5f);
            p.MoveTo(c);
            p.LineTo(c + new Vector2(3.5f, 0f));
            p.Stroke();
        }

        /// <summary>Гаечный ключ на тёмном кружке — ДТП, ремонт или праздник перекрыли дорогу.</summary>
        static void Wrench(Painter2D p, Vector2 c)
        {
            var steel = new Color(0.85f, 0.88f, 0.92f);
            Disc(p, c, 9f, new Color(0.05f, 0.06f, 0.08f, 0.9f));
            var d = new Vector2(0.707f, -0.707f);
            Rotated(p, c, d, 5.5f, 1.4f, steel);
            Disc(p, c + d * 5f, 3f, steel);
            Disc(p, c + d * 6.2f, 1.4f, new Color(0.05f, 0.06f, 0.08f, 1f));
        }

        void DrawMinimap(Painter2D p, Func<float, float, Vector2> toMini)
        {
            DrawDistrictGrowth(p, location => toMini(location.X, location.Y), true);
            foreach (var hub in _game.Hubs)
            {
                if (!Has(Layer.Cargo)) break;
                var location = _game.Map.GetLocation(hub.LocationId);
                if (location == null) continue;
                int k = 0;
                foreach (var cargo in _game.WaitingAt(hub.LocationId))
                {
                    if (_hiddenKinds.Contains(cargo.Kind)) continue;
                    Square(p, toMini(location.X, location.Y) + new Vector2(4f + k * 4f, -4f), 1.6f, KindColor(cargo.Kind));
                    k++;
                }
            }
            foreach (var truck in _game.Trucks)
            {
                if (!Has(Layer.Trucks)) break;
                var location = _game.Map.GetLocation(truck.Location);
                if (location == null) continue;
                Disc(p, toMini(location.X, location.Y) + new Vector2((truck.Id % 3 - 1) * 2.5f, 3f), 1.8f, Palette.PlayerColor(truck.Owner));
            }
        }

        // ================================================================== Карта: наведение и клики

        bool HumanTurn => _animating == null && !_awaitingHandoff && _game.Phase != MagnatePhase.GameOver && !_game.CurrentPlayer.IsBot;

        static string QuickCargoEnglishFromRussian(string russian)
        {
            switch (russian)
            {
                case "обычный груз": return "ordinary cargo";
                case "скоропорт": return "perishables";
                case "тяжеловес": return "heavy cargo";
                case "опасный груз": return "hazardous cargo";
                case "хрупкий груз": return "fragile cargo";
                case "ценный груз": return "valuable cargo";
                case "крупногабарит": return "oversized cargo";
                default: return russian;
            }
        }

        string ContractName(string title)
        {
            if (!En || string.IsNullOrEmpty(title)) return title;
            string[] russian =
            {
                "Свежие продукты: ", "Стройка века: ", "Музейные экспонаты: ",
                "Казначейство: ", "Химзавод: ", "Новый мост: ", "Снабжение города: "
            };
            string[] english =
            {
                "Fresh Produce: ", "Construction Project: ", "Museum Exhibits: ",
                "Treasury: ", "Chemical Plant: ", "New Bridge: ", "City Supplies: "
            };
            for (int i = 0; i < russian.Length; i++)
            {
                if (!title.StartsWith(russian[i], StringComparison.Ordinal)) continue;
                var count = System.Text.RegularExpressions.Regex.Match(
                    title.Substring(russian[i].Length), @"^\d+");
                if (!count.Success) return title;
                string item = i == 0 ? "perishable shipments"
                    : i == 1 ? "heavy shipments" : i == 2 ? "fragile shipments"
                    : i == 3 ? "valuable shipments" : i == 4 ? "hazardous shipments"
                    : i == 5 ? "oversized shipments" : "shipments of any kind";
                return english[i] + count.Value + " " + item;
            }
            return title;
        }

        static string ArchivedEventMessage(string message)
        {
            // Historical entries outlive active events. Translate from the saved
            // message itself, never from _game.Events (which only contains active events).
            var eventLine = System.Text.RegularExpressions.Regex.Match(message, @"^Событие: ([^.]+)\. (.*)$");
            if (!eventLine.Success) return null;
            string description = eventLine.Groups[2].Value;
            switch (eventLine.Groups[1].Value)
            {
                case "ДТП":
                    var accident = System.Text.RegularExpressions.Regex.Match(description,
                        @"^Фура сломалась на дороге (.*): дорога закрыта на этот раунд — фуры объезжают\.$");
                    if (accident.Success)
                        return $"Event: Road Accident. A truck broke down on {Place(accident.Groups[1].Value)}; the road is closed this round and trucks take detours.";
                    break;
                case "Ремонт дороги":
                    var repairs = System.Text.RegularExpressions.Regex.Match(description,
                        @"^Дорога (.*) закрыта на ремонт на 2 раунда\.$");
                    if (repairs.Success)
                        return $"Event: Roadworks. Road {Place(repairs.Groups[1].Value)} is closed for two rounds.";
                    break;
                case "Нехватка топлива":
                    return "Event: Fuel Shortage. All trucks move two fewer segments this round.";
                case "Таможенная проверка":
                    var customs = System.Text.RegularExpressions.Regex.Match(description,
                        @"^Опасные и ценные грузы в пути платят (\d+) влияния — иначе стоят раунд\.$");
                    if (customs.Success)
                        return $"Event: Customs Inspection. Hazardous and valuable cargo must pay {customs.Groups[1].Value} influence or wait one round.";
                    break;
                case "Штормовое предупреждение":
                    return "Event: Storm Warning. Bridges have reduced capacity; heavy and oversized cargo cannot cross them.";
                case "Фестиваль":
                    return "Event: Festival. Streets in the Centre are closed this round.";
            }
            return null; // Preserve unknown or future event formats.
        }

        string JournalText(string message)
        {
            if (!En || string.IsNullOrEmpty(message)) return message;
            var city = System.Text.RegularExpressions.Regex.Match(message,
                @"^Город (.*): (\d+) мест, (\d+) хабов\. Сложность: (.*)\. Раунд 1\.$");
            if (city.Success)
                return $"City {Place(city.Groups[1].Value)}: {city.Groups[2].Value} locations, {city.Groups[3].Value} hubs. Difficulty: {DifficultyName(_game.Config.Difficulty)}. Round 1.";
            var newOrder = System.Text.RegularExpressions.Regex.Match(message,
                @"^Новый заказ мэрии: «(.*)» до конца раунда (\d+)\.$");
            if (newOrder.Success)
                return $"New City Hall order: “{ContractName(newOrder.Groups[1].Value)}” due at the end of round {newOrder.Groups[2].Value}.";
            var expired = System.Text.RegularExpressions.Regex.Match(message,
                @"^Заказ мэрии «(.*)» (никто не выполнил|закрыт: второго не нашлось)\.$");
            if (expired.Success)
                return expired.Groups[2].Value == "никто не выполнил"
                    ? $"City Hall order “{ContractName(expired.Groups[1].Value)}” expired without completion."
                    : $"City Hall order “{ContractName(expired.Groups[1].Value)}” closed without a second-place winner.";
            var round = System.Text.RegularExpressions.Regex.Match(message, @"^Раунд (\d+)\.$");
            if (round.Success) return "Round " + round.Groups[1].Value + ".";
            if (message.StartsWith("Очерёдность: "))
                return "Turn order: " + message.Substring("Очерёдность: ".Length)
                    .Replace(" (первыми ходят и грузятся отстающие).", " (trailing companies move and load first).");
            if (message == "Стройка закончена: со следующего раунда фуры берут грузы.")
                return "Construction is over: trucks start picking up cargo next round.";
            if (message.StartsWith("Раунд стройки: "))
                return $"Opening construction round: each company builds {_game.Config.OpeningRoads} road(s). Trucks remain parked; routes start in round two.";
            if (message.StartsWith("Событие: "))
            {
                string archived = ArchivedEventMessage(message);
                if (archived != null) return archived;
            }
            var finished = System.Text.RegularExpressions.Regex.Match(message, @"^Партия окончена\. Победил (.*): (\d+) очков\.$");
            if (finished.Success) return $"Game over. Winner: {finished.Groups[1].Value} ({finished.Groups[2].Value} pts).";
            foreach (var p in _game.Players)
            {
                string player = System.Text.RegularExpressions.Regex.Escape(p.Name);
                var bonusTruck = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + player + @" получает новую фуру за опасный груз \((\d+) из (\d+)\)\.$");
                if (bonusTruck.Success)
                    return $"{p.Name} receives a new truck for hazardous cargo ({bonusTruck.Groups[1].Value} of {bonusTruck.Groups[2].Value}).";
                var delivery = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + player + @" доставил (.*?) в «(.*?)»: \+(\d+)\.$");
                if (delivery.Success)
                {
                    string kindName = QuickCargoEnglishFromRussian(delivery.Groups[1].Value);
                    return $"{p.Name} delivered {kindName} to {Place(delivery.Groups[2].Value)}: +{delivery.Groups[3].Value} pts.";
                }
                var firstOrder = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + player + @" выполнил заказ мэрии «(.*?)»: \+(\d+) очков и \+(\d+) влияния\. Второму — половина награды\.$");
                if (firstOrder.Success)
                    return $"{p.Name} completed City Hall order “{ContractName(firstOrder.Groups[1].Value)}”: +{firstOrder.Groups[2].Value} pts and +{firstOrder.Groups[3].Value} influence. Second place receives half the reward.";
                var secondOrder = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + player + @" вторым выполнил заказ мэрии «(.*?)»: \+(\d+) очков(?: и \+(\d+) влияния)?\.$");
                if (secondOrder.Success)
                    return $"{p.Name} finished City Hall order “{ContractName(secondOrder.Groups[1].Value)}” in second place: +{secondOrder.Groups[2].Value} pts" +
                        (secondOrder.Groups[3].Success ? $" and +{secondOrder.Groups[3].Value} influence." : ".");
                var stolen = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + player + @": ценный груз украли в пути \(−(\d+)\)\.$");
                if (stolen.Success) return $"{p.Name}: valuable cargo was stolen in transit (−{stolen.Groups[1].Value}).";
                if (message == p.Name + ": опасный груз конфискован — не хватило влияния на взятку.")
                    return $"{p.Name}: hazardous cargo confiscated due to insufficient influence for a bribe.";
                var competing = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + player + @": груз на «(.*?)» забрал соперник — (.*)$");
                if (competing.Success)
                {
                    string station = Place(competing.Groups[1].Value);
                    string detail = competing.Groups[2].Value;
                    if (detail == "другого нет, фура ждёт.")
                        return $"{p.Name}: a rival took the cargo at {station}; no alternatives, truck waiting.";
                    var alternative = System.Text.RegularExpressions.Regex.Match(detail,
                        @"^фура взяла другой: (.*?) в «(.*?)»\.$");
                    if (alternative.Success)
                        return $"{p.Name}: a rival took the cargo at {station}; the truck selected another: {QuickCargoEnglishFromRussian(alternative.Groups[1].Value)} to {Place(alternative.Groups[2].Value)}.";
                }
                var hubUpgrade = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + player + @" развивает «(.*?)» до уровня (\d+)\.$");
                if (hubUpgrade.Success)
                    return $"{p.Name} upgrades hub {Place(hubUpgrade.Groups[1].Value)} to level {hubUpgrade.Groups[2].Value}.";
                var hubTakeover = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + player + @" перехватывает «(.*?)» у (.*): вложено (\d+) против (\d+)\.$");
                if (hubTakeover.Success)
                    return $"{p.Name} takes over hub {Place(hubTakeover.Groups[1].Value)} from {hubTakeover.Groups[2].Value}: invested {hubTakeover.Groups[3].Value} vs {hubTakeover.Groups[4].Value}.";
                var initial = $"Жребий: первым ходит {p.Name}.";
                if (message == initial) return $"First turn: {p.Name}.";
                var subsidy = System.Text.RegularExpressions.Regex.Match(message,
                    @"^Субсидия мэрии: " + System.Text.RegularExpressions.Regex.Escape(p.Name) + @" отстаёт и получает \+(\d+) очко стройки\.$");
                if (subsidy.Success) return $"City Hall subsidy: {p.Name} is trailing and gets +{subsidy.Groups[1].Value} build point(s).";
                var build = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + System.Text.RegularExpressions.Regex.Escape(p.Name) + @" строит (мост|дорогу) (.*) — (.*)\.$");
                if (build.Success)
                    return $"{p.Name} builds a {(build.Groups[1].Value == "мост" ? "bridge" : "road")} between {Place(build.Groups[2].Value)} and {Place(build.Groups[3].Value)}.";
                var highway = System.Text.RegularExpressions.Regex.Match(message,
                    @"^" + System.Text.RegularExpressions.Regex.Escape(p.Name) + @": магистраль (.*) — (.*)\.$");
                if (highway.Success)
                    return $"{p.Name} upgrades a highway between {Place(highway.Groups[1].Value)} and {Place(highway.Groups[2].Value)}.";
            }
            return message; // Unrecognized Core messages are left intact rather than guessed.
        }

        string EventTitle(LogisticsEvent e)
        {
            if (!En || e == null) return e?.Title ?? "";
            switch (e.Kind)
            {
                case LogisticsEventKind.Accident: return "Road Accident";
                case LogisticsEventKind.RoadRepair: return "Roadworks";
                case LogisticsEventKind.FuelShortage: return "Fuel Shortage";
                case LogisticsEventKind.CustomsCheck: return "Customs Inspection";
                case LogisticsEventKind.Storm: return "Storm Warning";
                default: return "Festival";
            }
        }

        string EventDescription(LogisticsEvent e)
        {
            if (!En || e == null) return e?.Description ?? "";
            string roadName = "";
            if (!string.IsNullOrEmpty(e.Road))
            {
                var road = _game.Map.GetRoad(e.Road);
                if (road != null)
                    roadName = Place(_game.Map.LocationName(road.A)) + " — " + Place(_game.Map.LocationName(road.B));
            }
            switch (e.Kind)
            {
                case LogisticsEventKind.Accident:
                    return $"A truck broke down on {roadName}. The road is closed for this round; trucks take detours.";
                case LogisticsEventKind.RoadRepair:
                    return $"Road {roadName} is closed for repairs for two rounds.";
                case LogisticsEventKind.FuelShortage:
                    return "All trucks move two fewer road segments this round.";
                case LogisticsEventKind.CustomsCheck:
                    return $"Hazardous and valuable cargo in transit must pay {_game.Config.CustomsBribe} influence or wait one round.";
                case LogisticsEventKind.Storm:
                    return "Bridges have one less capacity; heavy and oversized cargo cannot use bridges.";
                default:
                    return "Streets in the Centre are closed for this round.";
            }
        }

        internal void OnRoadHover(Road road, Vector2 position)
        {
            if (road == null || _modal != null || _popupKind == "report") { ClearMapTooltip(); return; }
            var owner = _game.Board.GetRoadOwner(road.Id);
            string who = !owner.HasValue ? (En ? "unowned" : "свободна") : owner == _game.PublicOwner ? LocalizationService.Get("magnate.ui.030")
                : (En ? $"company {_game.Players[owner.Value].Name}" : $"компания {_game.Players[owner.Value].Name}") + (owner == _game.CurrentPlayerIndex ? LocalizationService.Get("magnate.ui.031") : En ? $" · toll −{_game.Config.TollPerRoad}" : $" · проезд −{_game.Config.TollPerRoad}");
            string kind = _game.IsHighway(road.Id) ? LocalizationService.Get("magnate.ui.032") : road.IsBridge ? LocalizationService.Get("magnate.ui.033") : _game.IsWide(road) ? LocalizationService.Get("magnate.ui.034") : LocalizationService.Get("magnate.ui.035");
            string text = En ? $"{Place(_game.Map.LocationName(road.A))} — {Place(_game.Map.LocationName(road.B))}\n{kind}, length {road.Length} · {who}\n" +
                          $"Capacity: {_game.Capacity(road)} trucks/round · last round: {_game.LastTraffic(road.Id)}" +
                          (_game.IsWide(road) ? LocalizationService.Get("magnate.ui.040") : LocalizationService.Get("magnate.ui.041")) : $"{_game.Map.LocationName(road.A)} — {_game.Map.LocationName(road.B)}\n{kind}, длина {road.Length} · {who}\n" + $"Пропускает {_game.Capacity(road)} фур за раунд · в прошлом раунде: {_game.LastTraffic(road.Id)}" + (_game.IsWide(road) ? LocalizationService.Get("magnate.ui.040") : LocalizationService.Get("magnate.ui.041"));
            var closing = _game.Events.FirstOrDefault(e => e.Road == road.Id);
            if (_game.IsClosed(road.Id)) text += En ? $"\nClosed: {(closing != null ? EventTitle(closing) : "event")}" : $"\nЗакрыта: {closing?.Title ?? "событие"}";
            bool construction = HumanTurn && _game.Phase == MagnatePhase.Build;
            bool buy = construction && !owner.HasValue;
            bool upgrade = construction && _game.IsOwnedOrPublic(_game.CurrentPlayerIndex, road) && !_game.IsHighway(road.Id);
            string blocker = buy || upgrade ? _game.GetRoadConstructionBlocker(road) : null;
            _map.SetConstructionPreview(buy ? road.Id : null, buy && blocker == null, false);
            if (blocker != null)
                text += BlockedConstruction(blocker);
            else if (buy)
                text += En ? $"\nBuy: {_game.BuildCost(road)} build points" : $"\nКупить: {_game.BuildCost(road)} очков стройки";
            else if (upgrade)
                text += En ? $"\nUpgrade to highway: {_game.UpgradeCost(road)} build points" : $"\nДо магистрали за {_game.UpgradeCost(road)} очк. стройки";
            else if (_game.IsPublic(road.Id) && !_game.IsWide(road) && !_game.IsOpeningRound)
                text += En ? $"\nConstruction phase: upgrade for {_game.UpgradeCost(road)} build points"
                    : $"\nНа этапе стройки можно улучшить за {_game.UpgradeCost(road)} очк.";
            if ((buy || upgrade) && blocker == null)
                text += BalanceAfterConstruction(buy ? _game.BuildCost(road) : _game.UpgradeCost(road));
            ShowTooltip(text, position);
        }

        string BalanceAfterConstruction(int cost)
        {
            int points = _game.CurrentPlayer.BuildPoints;
            string label = En ? "Build points" : "Очки стройки";
            return $"\n<color=#7FD88A><b>{label}   {points} → {points - cost}</b></color>";
        }

        string BlockedConstruction(string blocker)
        {
            string label = En ? "Available build points" : "Доступно очков стройки";
            return $"\n<color=#FFBC73>{LocalizationService.TranslateGameError(blocker)}</color>\n{label} · {_game.CurrentPlayer.BuildPoints}";
        }

        internal void OnLocationHover(Location location, Vector2 position)
        {
            _preview = null;
            if (_popupKind == "report") { ClearMapTooltip(); return; }
            if (location == null)
            {
                if (_map.HoverRoad == null) ClearMapTooltip();
                RefreshHighlights();
                return;
            }
            if (_modal != null) { ClearMapTooltip(); return; }
            _map.SetConstructionPreview(null, false, false);
            var hub = _game.HubAt(location.Id);
            string text = Place(location.Name) + " · " + Place(_game.Map.DistrictName(location.DistrictId));
            if (_game.Config.DynamicCityDemand)
            {
                int level = _game.DistrictDemandLevel(location.DistrictId);
                text += En ? $"\nDistrict demand: {level}/2 · destination weight ×{level + 1}" : $"\nСпрос района: {level}/2 · вес получателя ×{level + 1}";
            }
            if (hub != null)
            {
                text += "\n" + (hub.Kind == HubKind.Airport ? LocalizationService.Get("magnate.ui.036") : hub.Kind == HubKind.Port ? LocalizationService.Get("magnate.ui.037") : LocalizationService.Get("magnate.ui.038")) +
                        (En ? $" · level {hub.Level}" : $" · уровень {hub.Level}") + (hub.Owner >= 0 ? (En ? $" · owner {_game.Players[hub.Owner].Name} (invested {_game.HubInvestment(location.Id, hub.Owner)})" : $" · владелец {_game.Players[hub.Owner].Name} (вложено {_game.HubInvestment(location.Id, hub.Owner)})") : LocalizationService.Get("magnate.ui.039"));
                if (_game.Config.SpecializedProduction)
                    text += En ? $"\nProcessing output: {QuickCargoTitle(LogisticsGame.ProcessorOutput(hub.Kind))}" : $"\nПереработка: {QuickCargoTitle(LogisticsGame.ProcessorOutput(hub.Kind))}";
                if (_game.Config.ProductionBacklog)
                    text += En ? $"\nAwaiting release: {_game.PendingProductionAt(hub.LocationId)}" : $"\nОжидают выпуска: {_game.PendingProductionAt(hub.LocationId)}";
                foreach (var cargo in _game.WaitingAt(location.Id))
                    text += En ? $"\n• {LocalizationService.Get("rules.magnate.cargo." + cargo.Kind + ".name")} → {Place(_game.Map.LocationName(cargo.To))}: {cargo.Value} pts" : $"\n• {LogisticsGame.KindTitle(cargo.Kind)} → {_game.Map.LocationName(cargo.To)}: {cargo.Value} очк.";
                bool construction = HumanTurn && _game.Phase == MagnatePhase.Build;
                string blocker = construction ? _game.GetHubUpgradeBlocker(hub) : null;
                if (blocker != null)
                    text += BlockedConstruction(blocker);
                else if (construction)
                {
                    int me = _game.CurrentPlayerIndex, cost = _game.HubUpgradeCost(hub);
                    int mine = _game.HubInvestment(location.Id, me) + cost;
                    int theirs = hub.Owner >= 0 && hub.Owner != me ? _game.HubInvestment(location.Id, hub.Owner) : 0;
                    text += En ? $"\nClick to upgrade to level {hub.Level + 1} for {cost}: more cargo" : $"\nКлик — развить до уровня {hub.Level + 1} за {cost}: больше грузов";
                    if (hub.Owner == me) text += En ? $" (your investment: {mine})" : $" (ваших вложений станет {mine})";
                    else if (hub.Owner < 0 || mine > theirs) text += En ? $" — you will own the hub: rivals pay {_game.Config.HubFee} per pickup, and you load first" : $" — хаб станет вашим: с чужих фур {_game.Config.HubFee} за погрузку, вы грузите первым";
                    else text += En ? $" — {_game.Players[hub.Owner].Name} keeps ownership: your {mine} versus {theirs + 1} needed" : $" — владельцем останется {_game.Players[hub.Owner].Name}: у вас будет {mine} из {theirs + 1} нужных";
                    text += BalanceAfterConstruction(cost);
                }
            }
            if (location.DistrictId == _game.Config.BribeDistrict) text += En ? $"\nHazardous cargo here requires {_game.Config.HazardBribe} influence" : $"\nОпасный груз здесь — взятка {_game.Config.HazardBribe} влияния";

            // Предпросмотр маршрута выбранной пустой фуры: путь на карте, время, плата, риск.
            if (HumanTurn && _game.Phase == MagnatePhase.Plan && _selectedTruck >= 0)
            {
                var truck = _game.GetTruck(_selectedTruck);
                if (truck != null && truck.Cargo == null && truck.Location != location.Id)
                {
                    var route = _game.FindRoute(truck.Owner, truck.Location, location.Id, null);
                    if (route != null)
                    {
                        _preview = route;
                        text += En ? $"\nRoute: {_game.RouteLength(route)} segments, ~{_game.RouteRounds(route)} rounds · tolls −{_game.RouteTolls(truck.Owner, route)} · congested roads: {_game.RouteRisk(route)}\nClick to travel here" : $"\nМаршрут: {_game.RouteLength(route)} участков, ~{_game.RouteRounds(route)} р." +
                                $" · проезд −{_game.RouteTolls(truck.Owner, route)} · забитых дорог: {_game.RouteRisk(route)}\nКлик — ехать сюда";
                    }
                    else text += LocalizationService.Get("magnate.ui.043");
                }
            }
            RefreshHighlights();
            ShowTooltip(text, position);
        }

        void ShowTooltip(string text, Vector2 position)
        {
            var bounds = _mapArea.contentRect.size;
            if (bounds.x <= 0f || bounds.y <= 0f) return;
            float width = GameFxTuning.TooltipWidth(bounds.x);
            if (_tooltip.text != text || _tooltip.style.width.value.value != width)
            {
                _tooltip.text = text;
                _tooltip.style.width = width;
                var size = _tooltip.MeasureTextSize(text, width - 22f, VisualElement.MeasureMode.AtMost,
                    0f, VisualElement.MeasureMode.Undefined);
                _tooltipHeight = size.y + 18f;
            }
            var local = _mapArea.WorldToLocal(_map.LocalToWorld(position));
            var placement = GameFxTuning.TooltipPosition(local, bounds, width, _tooltipHeight);
            if (_coach != null && _coach.resolvedStyle.display != DisplayStyle.None)
                placement = GameFxTuning.AvoidCoach(placement, new Vector2(width, _tooltipHeight), bounds, _coach.layout);
            _tooltip.style.left = placement.x;
            _tooltip.style.top = placement.y;
            Ui.Show(_tooltip, true);
        }

        void ClearMapTooltip()
        {
            _map.SetConstructionPreview(null, false, false);
            Ui.Show(_tooltip, false);
        }

        void OnRoadClicked(Road road, Vector2 position)
        {
            if (_popupKind == "report" || !HumanTurn || _game.Phase != MagnatePhase.Build) return;
            var error = _game.BuildOrUpgrade(road.Id);
            if (error != null) { Toast(LocalizationService.TranslateGameError(error)); _app.Sound.Play(Sfx.Error, 0.5f); }
            else _app.Sound.Play(Sfx.Clack, 0.8f);
            OnRoadHover(road, position);
        }

        void OnLocationClicked(Location location, Vector2 position)
        {
            if (_popupKind == "report" || !HumanTurn) return;
            if (_game.Phase == MagnatePhase.Build)
            {
                if (_game.HubAt(location.Id) == null) return;
                var error = _game.UpgradeHub(location.Id);
                if (error != null) { Toast(LocalizationService.TranslateGameError(error)); _app.Sound.Play(Sfx.Error, 0.5f); }
                else _app.Sound.Play(Sfx.Bell, 0.6f);
                OnLocationHover(location, position);
                return;
            }
            if (_selectedTruck < 0) { Toast(LocalizationService.Get("magnate.ui.044")); return; }
            var plan = _game.PlanTruck(_selectedTruck, null, location.Id);
            if (plan != null) { Toast(plan); _app.Sound.Play(Sfx.Error, 0.5f); }
            else _app.Sound.Play(Sfx.Click, 0.6f);
            _preview = null;
        }

        void Toast(string text, float seconds = 2.4f)
        {
            _banner.text = text;
            Ui.Show(_banner, true);
            _app.Tweener.After(seconds, () => { if (_banner.text == text) Ui.Show(_banner, false); });
        }

        // ================================================================== Итоги

        internal static VisualElement ResultsBoard(IReadOnlyList<MagnatePlayer> ranking)
        {
            var board = Ui.Column();
            var tabs = Ui.Row();
            var rows = Ui.Column();
            board.Add(tabs);
            board.Add(rows);
            Button deliveries = null, economy = null;
            void Render(bool money)
            {
                MenuSkin.SelectTab(deliveries, !money);
                MenuSkin.SelectTab(economy, money);
                rows.Clear();
                int place = 0;
                foreach (var company in ranking)
                {
                    var color = Palette.PlayerColor(company.Index);
                    var row = MenuSkin.Card(9);
                    row.name = "magnate-result-" + company.Index;
                    row.style.backgroundColor = MenuSkin.Inset;
                    row.style.marginTop = 6;
                    row.style.borderLeftWidth = 4;
                    row.style.borderLeftColor = color;
                    var head = Ui.Row();
                    var title = ReportText($"{++place}. {company.Name}", Theme.Text, 16, true);
                    title.style.flexGrow = 1;
                    title.style.marginRight = 8;
                    head.Add(title);
                    var score = Ui.Text(En ? $"{company.Score} pts" : $"{company.Score} очк.", 17, Theme.Gold, true);
                    score.style.flexShrink = 0;
                    head.Add(score);
                    row.Add(head);
                    var metrics = Ui.Row();
                    metrics.style.flexWrap = Wrap.Wrap;
                    void Metric(string key, string caption, string value)
                    {
                        var cell = Ui.Column();
                        cell.style.flexBasis = 112;
                        cell.style.flexGrow = 1;
                        cell.style.marginTop = 5;
                        cell.Add(ReportText(caption, MenuSkin.Muted, 12));
                        var number = ReportText(value, Theme.Text, 14, true);
                        number.name = $"magnate-stat-{key}-{company.Index}";
                        cell.Add(number);
                        metrics.Add(cell);
                    }
                    if (money)
                    {
                        Metric("income", En ? "Tolls earned" : "Сборы дорог", $"+{company.TollIn}");
                        Metric("expense", En ? "Tolls paid" : "За проезд", $"−{company.TollOut}");
                        int net = company.TollIn - company.TollOut;
                        Metric("net", En ? "Road balance" : "Баланс дорог", net.ToString("+0;-0;0"));
                        Metric("hubs", En ? "Hub fees" : "Сборы хабов", $"+{company.HubFees}");
                        Metric("influence", En ? "Influence" : "Влияние", company.Influence.ToString());
                        Metric("reputation", En ? "Reputation" : "Репутация", $"{company.Reputation} / 120");
                    }
                    else
                    {
                        Metric("delivered", En ? "Deliveries" : "Доставки", company.Delivered.ToString());
                        Metric("fresh", En ? "Fresh on time" : "Скоропорт в срок", company.PerishableOnTime.ToString());
                        Metric("orders", En ? "Orders won" : "Заказы мэрии", company.ContractsWon.ToString());
                        Metric("jams", En ? "Jams" : "Пробки", company.Jams.ToString());
                        Metric("loss", En ? "Losses" : "Потери", (company.Confiscated + company.Thefts).ToString());
                        Metric("level", En ? "Rank" : "Ранг", ReputationName(company.Level));
                    }
                    row.Add(metrics);
                    rows.Add(row);
                }
            }
            deliveries = MenuSkin.Button(En ? "Deliveries" : "Перевозки", () => Render(false), ButtonKind.Secondary, 15);
            economy = MenuSkin.Button(En ? "Economy" : "Экономика", () => Render(true), ButtonKind.Secondary, 15);
            deliveries.name = "gamepad-magnate-results-deliveries";
            economy.name = "gamepad-magnate-results-economy";
            deliveries.style.flexGrow = economy.style.flexGrow = 1;
            deliveries.style.marginRight = 6;
            tabs.Add(deliveries);
            tabs.Add(economy);
            Render(false);
            return board;
        }

        void ShowResults()
        {
            if (_resultsShown) return;
            _resultsShown = true;
            if (_setup.TrainingMode == GameMode.Magnate) CityHighwaysApp.FinishTraining(_setup, true);
            FinishPreviewCheckpoint();
            bool rewardsSaved = true;
            var credits = _recordResults ? Profiles.CreditAfterMagnate(_game, _setup, Guid.NewGuid().ToString("N"), out rewardsSaved) : new List<Profiles.Credit>();
            // Журнал партий (Счётчик партий → вкладка «Логистический магнат»).
            var unlocked = credits.Where(c => c.Unlocked != null && c.Unlocked.Count > 0)
                .GroupBy(c => _game.Players[c.Seat].Name).ToDictionary(g => g.Key, g => g.SelectMany(c => c.Unlocked).Select(a => a.Title).ToList());
            if (_recordResults) StatsLog.AppendMagnate(_game, _setup, _time, unlocked);
            // Доставки и победа идут в цель недели клуба (если облако доступно). Игрок — первый человек за столом.
            MatchReport report = null;
            if (_recordResults && !_setup.practice && _setup.TrainingMode == null)
            {
                int human = _setup.players.FindIndex(p => !p.isBot);
                report = SocialCloud.ReportMagnate(_game, human);
            }
            _results.Clear();
            var frame = MenuSkin.MatchDialog("magnate-results", 886, out var card);
            if (!rewardsSaved)
            {
                Button retry = null;
                retry = Ui.Button(En ? "Rewards not saved. Retry" : "Награды не сохранены. Повторить запись", () =>
                {
                    if (Profiles.RetryMatch()) retry.RemoveFromHierarchy();
                }, ButtonKind.Primary, 16f);
                card.Add(retry);
            }
            var ranking = _game.Players.OrderByDescending(p => p.Score).ToList();
            var winner = ranking[0];
            var headline = ReportText(En ? $"Winner · {winner.Name}" : $"Победитель · {winner.Name}", Theme.Gold, 25, true);
            headline.name = "magnate-results-winner";
            card.Add(headline);
            string rounds = En ? (_game.Config.OpeningBuildRound ? $"opening construction round + {_game.Config.Rounds} transport rounds" : $"{_game.Config.Rounds} rounds") : (_game.Config.OpeningBuildRound ? $"раунд стройки и {_game.Config.Rounds} раундов перевозок" : $"{_game.Config.Rounds} раундов");
            var sub = Ui.Text(En ? $"{Place(_game.Map.Name)}, {rounds}, difficulty: {DifficultyName(_game.Config.Difficulty)}" : $"{_game.Map.Name}, {rounds}, сложность «{MagnateConfig.Title(_game.Config.Difficulty)}»", 14f, Theme.TextDim);
            sub.style.whiteSpace = WhiteSpace.Normal;
            sub.enableRichText = false;
            sub.style.marginBottom = 10f;
            card.Add(sub);
            if (_setup.IsMagnateEconomyPreview)
            {
                var preview = Ui.Text(En ? "Practice only · no profile rewards or statistics recorded" : "Тестовая партия · без наград профиля и записи статистики", 13f, Theme.Gold, true);
                preview.style.whiteSpace = WhiteSpace.Normal;
                card.Add(preview);
            }
            var board = ResultsBoard(ranking);
            card.Add(board);
            AddResultsReports(card, board);
            report?.AddTo(card);
            foreach (var credit in credits)
                MatchReceipt.AddTo(card, credit, En);
            var buttons = Ui.Row();
            buttons.style.marginTop = 10f;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.style.flexShrink = 0;
            if (_setup.TrainingMode is GameMode mode)
                _app.AddTrainingActions(buttons, mode);
            else
            {
                var again = Ui.Button(LocalizationService.Get("magnate.ui.045"), () =>
                {
                    if (_setup.IsMagnateEconomyPreview)
                    {
                        // Return to the preview slot controls rather than overwriting
                        // a failed cleanup or a snapshot belonging to another run.
                        _app.ShowMenu();
                    }
                    else _app.StartGame(_setup);
                }, ButtonKind.Primary, 16f);
                again.style.marginRight = 10f;
                buttons.Add(again);
            }
            var menu = Ui.Button(LocalizationService.Get("magnate.ui.046"), _app.ShowMenu, ButtonKind.Secondary, 16f);
            menu.name = "magnate-results-menu";
            buttons.Add(menu);
            foreach (var action in buttons.Children())
            {
                action.style.marginTop = 4;
                action.style.flexGrow = 1;
            }
            frame.Add(buttons);
            _results.Add(frame);
            Ui.Show(_results, true);
            _app.Sound.Play(Sfx.Fanfare, 0.7f);
        }

        // ================================================================== 3D-город

        public void Setup3D()
        {
            Release3D();
            var display = _app.Display;
            _map.CameraTiltDegrees = display != null ? display.tiltDegrees : 38f;
            if (display == null || display.city3D)
                _city3D = City3DScene.TryCreate(_game.Map, display != null ? Mathf.Clamp(display.city3DQuality, 0, 2) : 2,
                    _game.Hubs.Select(h => h.LocationId), districtGrowth: _setup.IsMagnateEconomyPreview && _game.Config.DynamicCityDemand);
            bool on = _city3D != null;
            _map.Use3D = on;
            var city = _city3D;
            if (on && (display == null || display.city3DQuality > 0))
            {
                for (int i = 0; i < _game.Players.Count; i++)
                {
                    var appearance = ConstructionFleetPolicy.ResolveWalker(Profiles.Book, _setup, i,
                        _game.Players[i].Name, false, _game.Players[i].IsBot);
                    if (appearance == null) continue;
                    city.SetProfilePedestrian(appearance, i);
                    break;
                }
            }
            _map.RoadHidden = null;
            if (on) _map.RoadHidden = id => city.IsUnderConstruction(id);
            Root.style.backgroundColor = on ? Color.clear : Theme.Background;
            _app.SetSceneBehind(on);
            SyncHubs();
            SyncDistrictGrowth(sceneRebuilt: true);
        }

        CharacterObservationControl _characterObservationControl;

        public void Release3D()
        {
            _characterObservationControl?.Sync(null);
            if (_city3D == null) return;
            _city3D.Dispose();
            _city3D = null;
            _map.RoadHidden = null;
            _map.Use3D = false;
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
            var board = _game.Board;
            _city3D.Sync(_map.Layout, panelSize, _map.worldBound.position, _map.Light, id => board.IsDistrictOpen(id), deltaTime);
            _city3D.SyncRoads(board, ResolveConstructionFleet);
            // Этап 2 полноценного 3D: бордюры, разметка, машины и фуры — в сцене.
            _city3D.SyncRoadDetails(board, Palette.PlayerColor, _game.PublicOwner);
            _city3D.SyncTraffic(board, _map.PulseTime);
            _city3D.SyncPeople(board, _map.PulseTime);
            _characterObservationControl?.Sync(_city3D);
            SyncTrucks3D();
        }

        FleetLivery ResolveConstructionFleet(int owner, Resource? resource)
        {
            if (_game == null || owner < 0 || owner >= _game.Players.Count ||
                owner == _game.PublicOwner || _game.Players[owner].IsBot ||
                (_app.Display != null && _app.Display.city3DQuality == 0)) return null;
            return ConstructionFleetPolicy.ResolveMagnate(Profiles.Book, _setup, owner,
                _game.Players[owner].Name, _game.PublicOwner, _game.Players[owner].IsBot, resource);
        }

        readonly List<City3DScene.TruckView> _truckViews3D = new List<City3DScene.TruckView>();
        readonly Dictionary<string, int> _truckFan3D = new Dictionary<string, int>();

        /// <summary>
        /// Фуры в 3D: та же поза, что у плоской фуры (TruckPose, в пикселях карты), переводится на землю сцены.
        /// Слой «Фуры» выключен — фур нет и в 3D.
        /// </summary>
        void SyncTrucks3D()
        {
            _truckViews3D.Clear();
            _truckFan3D.Clear();
            var layout = _map.Layout;
            if (Has(Layer.Trucks) && layout != null)
                foreach (var truck in _game.Trucks)
                {
                    _truckFan3D.TryGetValue(truck.Location, out int index);
                    _truckFan3D[truck.Location] = index + 1;
                    TruckPose(truck, index, out var position, out var heading);
                    var here = layout.ScreenToMap(position);
                    var ahead = layout.ScreenToMap(position + heading * 6f);
                    var world = BoardLayout.World(here.x, here.y);
                    var move = MoveOf(truck);
                    var kind = _game.GetCargo(truck.Cargo)?.Kind ?? (_animating != null ? move?.CargoKind : null);
                    _truckViews3D.Add(new City3DScene.TruckView
                    {
                        Id = truck.Id,
                        Position = world,
                        Heading = BoardLayout.World(ahead.x, ahead.y) - world,
                        Company = Palette.PlayerColor(truck.Owner),
                        Cargo = kind.HasValue ? KindColor(kind.Value) : (Color?)null
                    });
                }
            _city3D.SyncTrucks(_truckViews3D);
        }
    }
}
