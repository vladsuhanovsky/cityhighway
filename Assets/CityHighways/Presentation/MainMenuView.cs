using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Главное меню из страниц: главная (кнопки), «Новая игра» (игроки и параметры партии),
    /// «Обучение», «Правила» и «Счётчик партий» (каждая — по трём режимам: магнат, соревнование, кооператив)
    /// и «Настройки» (экран и звук).
    /// </summary>
    public sealed partial class MainMenuView
    {
        const int MinPlayers = 2;
        const int MaxPlayers = 5;
        /// <summary>Варианты числа участков: 0 — «по правилам» (зависит от числа игроков).</summary>
        static readonly int[] PieceOptions = { 0, 15, 20, 25, 30, 35, 40 };

        readonly CityHighwaysApp _app;
        readonly GameSetup _setup;
        readonly DisplaySettings _display;

        readonly VisualElement _playersList;
        readonly UnityEngine.UIElements.Button _addPlayerButton;
        readonly Label _characterHint;
        Label _classicStyleNote;
        int _lastCharacterSlot = -1;
        // Строки параметров, которых нет в «Логистическом магнате» (прячутся при выборе режима).
        VisualElement _scenarioRow, _piecesRow, _hideRow, _timerRow, _difficultyRow, _mapRow;
        const float NewGameCardsHeight = 530f;
        UnityEngine.UIElements.Button _difficultyButton;
        Label _difficultyHint;
        UnityEngine.UIElements.Button _magnateEconomyPreviewButton;
        readonly Label _trainsValue;
        readonly UnityEngine.UIElements.Button _hideCardsButton;
        readonly UnityEngine.UIElements.Button _timerButton;
        readonly MenuSettingsPage _settings;
        readonly Label _hint;
        readonly MenuHighwayOverlay _highway;
        readonly MenuLegibilityVeil _legibility;
        float _newGameTransition = -1f;
        readonly VisualElement _overlay;
        readonly Label _gamepadGuide;
        bool _gamepadActive;
        bool _keyboardNavigation;
        int _navigationRevision;

        enum Page { Home, NewGame, Online, Profile, Rules, Stats, Settings, Tutorial, Club, Campaign, Book }
        readonly Dictionary<Page, VisualElement> _pages = new Dictionary<Page, VisualElement>();
        readonly VisualElement _pageHost;
        readonly MenuOnlinePage _online;
        readonly MenuClubPage _club;
        readonly MenuProfilePage _profile;
        readonly RulesView _rules;
        /// <summary>Куда ведёт «Назад» со страницы правил: на главную или в «Обучение» (если открыли оттуда).</summary>
        Page _rulesReturn = Page.Home;
        Page _statsReturn = Page.Home;
        string _statsOrigin;

        public VisualElement Root { get; }

        public MainMenuView(CityHighwaysApp app, GameSetup setup)
        {
            _app = app;
            _setup = setup;
            _setup.mapResourcePath = GameSetup.NewGameMap(_setup.mapResourcePath);
            _display = app.Display ?? DisplaySettings.Load();

            Root = new VisualElement();
            Root.style.flexGrow = 1f;
            Root.style.alignItems = Align.Center;
            Root.style.justifyContent = Justify.Center;
            Root.style.backgroundColor = Theme.Background;
            // Pointer interaction returns control to the regular mouse focus.
            Root.RegisterCallback<PointerDownEvent>(_ => { _gamepadActive = false; _keyboardNavigation = false; });

            // Живой город на заднем плане: параллакс за мышью, день и ночь.
            _background = new MenuBackground((MenuBackground.LightMode)Mathf.Clamp(_display.menuLight, 0, 2))
            {
                PaletteIndex = Mathf.Clamp(_display.menuPalette, 0, MenuBackground.PaletteNames.Length - 1)
            };
            Root.Add(_background);
            BuildKeyArt();
            // These overlays are drawn above both live background and optional
            // key art, but below all real controls.
            _highway = new MenuHighwayOverlay { Weather = _display.menuWeather, WeatherMotion = _display.menuWeatherMotion };
            Root.Add(_highway);
            _legibility = new MenuLegibilityVeil();
            Root.Add(_legibility);
            Root.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_display.reducedMotion) return;
                var size = Root.layout.size;
                if (size.x < 1f || size.y < 1f) return;
                var local = Root.WorldToLocal(e.position);
                var pointer = new Vector2(local.x / size.x, local.y / size.y);
                _background.SetPointer(pointer);
                // Картина города слегка сдвигается за мышью — тот же параллакс, что у живого фона.
                if (_keyArtImage != null)
                    _keyArtImage.style.translate = new Translate(new Length((0.5f - pointer.x) * 18f), new Length((0.5f - pointer.y) * 10f));
            });
            Root.RegisterCallback<PointerLeaveEvent>(_ => _background.ResetHover());
            MenuButton.Hovered = () => { if (_display.uiSounds) _app.Sound.Play(Sfx.Tick, 0.35f); };
            Profiles.SyncSteam();
            if (Profiles.Active.customNickname)
            {
                var human = setup.players.FirstOrDefault(p => !p.isBot);
                if (human != null) human.name = Profiles.Active.name;
            }
            // С сервера пришли изменения (начисление, вещь, бан) — обновить уголок профиля и уведомления.
            void RefreshCloud()
            {
                if (Root.panel == null) return;
                RefreshProfileCorner();
                RefreshNotifications();
            }
            Root.RegisterCallback<AttachToPanelEvent>(_ => CloudProfiles.Changed += RefreshCloud);
            Root.RegisterCallback<DetachFromPanelEvent>(_ => CloudProfiles.Changed -= RefreshCloud);

            _pageHost = Ui.Column();
            _pageHost.name = "menu-page-host";
            _pageHost.style.width = MenuViewport.HomeWidth;
            _pageHost.style.maxWidth = Length.Percent(96f);
            _pageHost.style.alignItems = Align.Stretch;
            Root.Add(_pageHost);

            var saved = SaveSystem.Load();
            _pages[Page.Home] = BuildHome(saved);
            _pages[Page.NewGame] = BuildNewGame(saved, out _playersList, out _addPlayerButton, out _characterHint,
                out _trainsValue, out _hideCardsButton, out _timerButton, out _hint);
            _online = new MenuOnlinePage(app, setup, () => ShowPage(Page.Home));
            _pages[Page.Online] = _online.Root;
            _profile = new MenuProfilePage(setup, () => ShowPage(Page.Home), Refresh, () => OpenStats(Page.Profile));
            _profile.OpenPersonalHistory = mode =>
            {
                _statsOrigin = MenuProfilePage.JournalButtonName(mode);
                _statsReturn = Page.Profile;
                ReplaceStats(mode);
            };
            _profile.CitizenChanged = citizen => _highway.Citizen = citizen;
            _profile.GreetingChanged = greeting => _highway.Greeting = greeting;
            _highway.Walk = _display.Walk;
            _profile.ReadWalk = () => _display.Walk;
            _profile.SetWalk = options =>
            {
                options.CopyTo(_display);
                _display.Save();
                _highway.Walk = options;
                SyncWalker();
            };
            _profile.ReadMenuWeather = () => _highway.Weather;
            _profile.ReadWeatherMotion = () => _highway.WeatherMotion;
            _profile.NextWeatherMotion = () =>
            {
                _display.menuWeatherMotion = (_highway.WeatherMotion + 1) % 3;
                _highway.WeatherMotion = _display.menuWeatherMotion;
                _display.Save();
            };
            _profile.TrafficPaused = () => _display.PauseMenuTraffic;
            _profile.SetMenuWeather = mode =>
            {
                _display.menuWeather = MenuHighwayOverlay.NormalizeWeather(mode);
                _display.Save();
                _highway.Weather = _display.menuWeather;
            };
            _pages[Page.Profile] = _profile.Root;
            _rules = MenuRulesPage.Create(new GameConfig(), () => ShowPage(_rulesReturn));
            _pages[Page.Rules] = _rules.Root;
            _pages[Page.Tutorial] = BuildTutorial();
            _pages[Page.Campaign] = BuildCampaign();
            _pages[Page.Stats] = BuildStatsPage(null);
            _settings = new MenuSettingsPage(app, _setup, _display, () => ShowPage(Page.Home), ApplyBackgroundSettings, () => ShowPlayerBook(0), ShowSceneryPreview);
            _pages[Page.Settings] = _settings.Root;
            _club = new MenuClubPage(app, () => ShowPage(Page.Home), () => OpenStats(Page.Club));
            _club.ShowModeTour = OpenModeTour;
            _pages[Page.Club] = _club.Root;
            foreach (var page in _pages.Values) _pageHost.Add(page);

            _overlay = new VisualElement();
            Ui.Fill(_overlay);
            _overlay.style.backgroundColor = Theme.Shade;
            _overlay.style.alignItems = Align.Center;
            _overlay.style.justifyContent = Justify.Center;
            Ui.Show(_overlay, false);

            _profileCorner = BuildProfileCorner();
            _footer = CreateFooter();
            _footer.Add(_profileCorner);
            // Translate a small wrapper, leaving the space between the cards free of hover tint.
            _walkerTarget = CreateWalkerTarget();
            _profileCorner.name = "home-profile-panel";
            Button walker = null;
            walker = Ui.Button("", () => OpenCitizenPicker(walker, Page.Home), Color.clear,
                new Color(1f, 1f, 1f, .09f), Theme.Text, 14f);
            walker.name = "home-citizen";
            walker.tooltip = LocalizationService.Get("citizen.quick");
            walker.style.flexGrow = 1;
            walker.style.alignSelf = Align.Stretch;
            walker.style.width = StyleKeyword.Auto;
            walker.style.height = StyleKeyword.Auto;
            walker.style.minWidth = 0;
            Ui.Padding(walker, 0, 0);
            Ui.Margin(walker, 0);
            Ui.Border(walker, 2, Color.clear);
            walker.RegisterCallback<FocusInEvent>(_ => Ui.Border(walker, 2, Theme.Gold));
            walker.RegisterCallback<FocusOutEvent>(_ => Ui.Border(walker, 2, Color.clear));
            walker.RegisterCallback<PointerDownEvent>(_ => _highway.HoldWalker = true, TrickleDown.TrickleDown);
            walker.RegisterCallback<PointerUpEvent>(_ => _highway.HoldWalker = false, TrickleDown.TrickleDown);
            walker.RegisterCallback<PointerCancelEvent>(_ => _highway.HoldWalker = false);
            walker.RegisterCallback<DetachFromPanelEvent>(_ => _highway.HoldWalker = false);
            walker.RegisterCallback<PointerLeaveEvent>(evt =>
            {
                if (!walker.HasPointerCapture(evt.pointerId)) _highway.HoldWalker = false;
            });
            walker.RegisterCallback<PointerCaptureOutEvent>(_ => _highway.HoldWalker = false);
            _walkerTarget.Add(walker);
            _footer.Add(_walkerTarget);
            _footer.Add(_newsBox);
            Root.Add(_footer);
            Root.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                FitHome();
                MenuViewport.RevealFocus(_pageHost);
            });
            _pages[Page.Home].RegisterCallback<GeometryChangedEvent>(_ => FitHome());
            _topBar = BuildTopBar();
            Root.Add(_topBar);
            _bellPanel = BuildBellPanel();
            Root.Add(_bellPanel);
            Root.Add(_overlay);
            _gamepadGuide = GamepadControlGuide.Create();
            Root.Add(_gamepadGuide);

            ShowPage(Page.Home);
            Refresh();
            if (Profiles.Active.needsNickname && !Profiles.ReadFailed) ChooseNickname();
            else MaybeShowPlayerBook();
        }

        ulong? _pendingNicknameInvite;
        void ChooseNickname()
        {
            if (!BeginHomeDialog(null)) return;
            var profile = Profiles.Active;
            bool en = LocalizationService.Language == "en";
            var panel = MenuSkin.Card(24);
            panel.name = "nickname-dialog";
            panel.style.width = 520;
            panel.style.maxWidth = Length.Percent(94);
            panel.Add(Ui.Text(en ? "Welcome to City Highways!" : "Добро пожаловать в City Highways!", 24, Theme.Gold, true));
            var hint = Ui.Text(en ? "Choose a nickname for local and online games. Change it in Profile → Account."
                : "Выберите никнейм для обычных и сетевых партий. Позже его можно изменить в профиле на вкладке «Аккаунт».", 16, Theme.Text);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginTop = hint.style.marginBottom = 12;
            panel.Add(hint);
            var field = MenuProfilePage.Field(profile.IsSteam ? profile.name : "", 16);
            field.name = "first-nickname";
            field.textEdition.placeholder = en ? "Nickname" : "Никнейм";
            panel.Add(field);
            var error = Ui.Text("", 15, Theme.Gold);
            error.style.whiteSpace = WhiteSpace.Normal;
            panel.Add(error);
            void Accept()
            {
                if (!_overlay.Contains(panel) || profile != Profiles.Active) return;
                var reason = Profiles.SetNickname(profile, field.value, _setup);
                if (reason != null) { error.text = reason; field.Focus(); return; }
                CloseHomeDialog(false);
                Refresh();
                RefreshProfileCorner();
                _profile.Rebuild();
                if (_pendingNicknameInvite is ulong lobby)
                {
                    _pendingNicknameInvite = null;
                    JoinSteamLobby(lobby);
                }
                else MaybeShowPlayerBook();
            }
            var save = MenuSkin.Button(en ? "Continue" : "Продолжить", Accept, ButtonKind.Primary, 18);
            save.name = "gamepad-confirm-nickname";
            save.style.marginTop = 10;
            panel.Add(save);
            _overlay.Add(panel);
            Ui.Show(_overlay, true);
            field.schedule.Execute(() => field.Focus());
        }

        /// <summary>Друг пригласил нас в лобби Steam — открываем «Сетевую игру» и входим.</summary>
        public void JoinSteamLobby(ulong lobby)
        {
            if (Profiles.Active.cloudBanned) return;
            if (_overlay.Q("nickname-dialog") != null)
            {
                _pendingNicknameInvite = lobby;
                return;
            }
            ShowPage(Page.Online);
            _online.JoinSteam(lobby);
        }

        internal void ReturnToMatch(OnlineMatchReturn offer)
        {
            if (!offer.CanReturn || _overlay.Q("nickname-dialog") != null) return;
            ShowPage(Page.Online);
            _online.ReturnToMatch(offer);
        }

        /// <summary>Имя открытой страницы (чтобы вернуться на неё из повтора).</summary>
        public string CurrentPageName => _page.ToString().ToLowerInvariant();

        /// <summary>Открыть страницу по имени (home, stats, club…); неизвестное имя — главная.</summary>
        public void OpenPage(string name)
        {
            // The book is an overlay with its own return page, not a child of the page host.
            if (string.Equals(name, nameof(Page.Book), StringComparison.OrdinalIgnoreCase))
            {
                if (!_homeDialogOpen && !_settingsPopupOpen && !_bellOpen) ShowPlayerBook(0);
                return;
            }
            foreach (Page page in Enum.GetValues(typeof(Page)))
            {
                if (!string.Equals(page.ToString(), name, StringComparison.OrdinalIgnoreCase) || !_pages.ContainsKey(page)) continue;
                ShowPage(page);
                return;
            }
            ShowPage(Page.Home);
        }

        void ShowPage(Page page)
        {
            // External navigation (including Steam invites) must not be blocked or acknowledge the book.
            if (_playerBookScreen != null) ClosePlayerBook(false);
            if (page != Page.NewGame) CancelGhostRequest();
            if (page != Page.Tutorial) _tourMode = null;
            if (_homeDialogOpen) CloseHomeDialog(false);
            var previous = _page;
            if (previous == Page.Settings && page != previous) _settings.RememberPosition();
            if (previous == Page.Club && page != previous) _club.CancelPendingRecord();
            _page = page;
            if (_gamepadGuide != null)
                _gamepadGuide.style.bottom = page == Page.Home ? Length.Percent(14f) : new Length(8f);
            bool bounded = page == Page.Settings || page == Page.NewGame || page == Page.Tutorial ||
                page == Page.Profile || page == Page.Stats || page == Page.Campaign ||
                page == Page.Rules || page == Page.Online || page == Page.Club;
            _pageHost.style.width = MenuViewport.PageWidth(Root.layout.width, !bounded);
            _pageHost.style.height = bounded ? new StyleLength(Length.Percent(94f)) : new StyleLength(StyleKeyword.Auto);
            _pageHost.style.minHeight = 0f;
            foreach (var pair in _pages) Ui.Show(pair.Value, pair.Key == page);
            // Единый переход: страница проявляется и чуть поднимается.
            if (page != Page.Home && _pages.TryGetValue(page, out var shown)) Ui.Appear(shown);
            if (page == Page.Settings && previous != page) _settings.Open();
            if (page == Page.Online) _online.RefreshNickname();
            if (page == Page.Club) _club.Rebuild();
            if (page == Page.NewGame) Refresh();
            if (page == Page.Tutorial) RefreshTutorial();
            if (page == Page.Campaign) RefreshCampaign();
            // Navigation changes the controls, never the scene or traffic phase.
            _background.InteractiveBuildings = page == Page.Home;
            _background.ResetHover();
            if (page != Page.Home) CancelDeparture();
            if (_topBar != null) Ui.Show(_topBar, page == Page.Home);
            if (_settingsPopup != null)
            {
                _settingsPopupOpen = false;
                Ui.Show(_settingsPopup, false);
            }
            if (_bellOpen) ToggleBell();
            if (page == Page.Home)
            {
                RefreshNotifications();
                RefreshOnlineBadge();
            }
            if (_profileCorner != null)
            {
                // Аватар в углу — на главной; на остальных страницах он только мешал бы.
                Ui.Show(_footer, page == Page.Home);
                if (page == Page.Home) RefreshProfileCorner();
            }
            RestoreMenuFocus(previous, page);
            if (page == Page.Home) _streetFromHome = false;
        }

        // Rebuilt tutorial cards and animated pages may not be focusable until the next layout.
        void RestoreMenuFocus(Page previous, Page page)
        {
            int revision = ++_navigationRevision;
            if (!_gamepadActive && !_keyboardNavigation) return;
            VisualElement target = null;
            if (page == Page.Home)
            {
                switch (previous)
                {
                    case Page.NewGame: target = Root.Q("home-new-game"); break;
                    case Page.Tutorial: target = Root.Q("home-tutorial"); break;
                    case Page.Rules: target = Root.Q("menu.home.rules"); break;
                    case Page.Online: target = _onlineButton; break;
                    case Page.Club: target = Root.Q("menu.home.clubs"); break;
                    case Page.Settings: target = _settingsGear; break;
                    case Page.Profile: target = _streetFromHome ? _walkerTarget.Q<Button>("home-citizen") : _profileCard; break;
                    case Page.Stats: target = _statsButton; break;
                }
            }
            else if (page == Page.Online)
                target = _online.Root.Q<Button>("gamepad-return-match");
            else if (page == Page.Settings)
                target = _settings.ActiveCategory;
            else if (page == Page.Club && previous == Page.Stats)
                target = _club.Root.Q<Button>("gamepad-local-stats");
            else if (page == Page.Profile && previous == Page.Stats && _statsOrigin != null)
                target = _profile.Root.Q<Button>(_statsOrigin);
            else if (page == Page.Stats && previous == Page.Profile && _statsOrigin != "gamepad-profile-full-stats")
                target = Root.Q<Button>("gamepad-stats-history");
            else if (page == Page.Profile && _streetFromHome && previous == Page.Home)
                target = _profile.Root.Q<Button>("gamepad-street-pace");
            else if (page == Page.NewGame && previous == Page.Campaign)
                target = Root.Q("new-game-campaign");
            else if (page == Page.NewGame && previous == Page.Rules)
                target = Root.Q("new-game-rules");
            else if (page == Page.Tutorial && previous == Page.Rules && _tutorialRulesMode.HasValue)
                target = Root.Q("tutorial-rules-" + _tutorialRulesMode.Value);

            if (!_pages.TryGetValue(page, out var scope)) return;
            void Restore(int attempts)
            {
                if (revision != _navigationRevision || (!_gamepadActive && !_keyboardNavigation) ||
                    _homeDialogOpen || _bellOpen || _settingsPopupOpen || _playerBookScreen != null) return;
                if (UiGamepadFocus.IsEligible(target, Root))
                {
                    target.Focus();
                    target.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(target);
                }
                else if (attempts > 0 && (target != null || UiGamepadFocus.FirstEligible(scope) == null))
                    Root.schedule.Execute(() => Restore(attempts - 1)).ExecuteLater(32);
                else UiGamepadFocus.FocusFirst(scope);
            }
            Restore(5);
        }

        Button _statsButton;
        readonly VisualElement _footer, _walkerTarget;
        float _walkerX = float.NaN;
        bool _streetFromHome;

        internal static VisualElement CreateFooter()
        {
            var footer = Ui.Row();
            footer.name = "home-promenade";
            footer.style.position = Position.Absolute;
            footer.style.bottom = 0f;
            footer.style.height = FooterHeight;
            footer.style.alignItems = Align.Center;
            footer.style.justifyContent = Justify.SpaceBetween;
            footer.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50), 0);
            footer.pickingMode = PickingMode.Ignore;
            return footer;
        }

        internal static void LayoutFooter(VisualElement footer, float width, float height, float news)
        {
            var path = new HomePromenade(width, height, news);
            footer.style.width = path.Row;
            footer.style.left = (width - path.Row) * .5f;
            footer.style.scale = new Scale(new Vector3(path.Scale, path.Scale, 1));
            footer.style.translate = new Translate(0f, (FooterHeight - MenuRoadDeparture.FooterSpace(height)) * .5f);
        }

        internal static VisualElement CreateWalkerTarget()
        {
            var target = new VisualElement { name = "home-walker-target", pickingMode = PickingMode.Ignore };
            target.usageHints = UsageHints.DynamicTransform;
            target.style.position = Position.Absolute;
            target.style.left = ProfileWidth;
            target.style.width = HomePromenade.TargetWidth;
            target.style.top = target.style.bottom = 4;
            return target;
        }

        void SyncWalker()
        {
            if (_page != Page.Home || _walkerTarget == null) return;
            float w = Root.layout.width, h = Root.layout.height;
            if (!(w > 0 && h > 0)) return;
            var path = new HomePromenade(w, h, _highway.NewsWidth);
            float x = path.ButtonLeft(_highway.HeroPosition(path).center);
            if (x == _walkerX) return;
            _walkerX = x;
            _walkerTarget.style.translate = new Translate(x, 0);
        }

        const float FooterHeight = MenuRoadDeparture.FooterHeight;
        internal const float ProfileWidth = 480f;
        internal static float BulletinWidth => Mathf.Clamp(MenuHomeActionLayout.NewsWidth * .77f, 360f, 410f);
        internal static float FooterScale(float w, float h) => FooterScale(w, h, BulletinWidth);
        internal static float FooterScale(float w, float h, float news) =>
            Mathf.Min(MenuRoadDeparture.FooterSpace(h) / FooterHeight, w / (ProfileWidth + news + 2f * HomePromenade.Inset + HomePromenade.MinimumGap));

        internal static float FooterWidth(float available) => FooterWidth(available, BulletinWidth);
        internal static float FooterWidth(float available, float news) =>
            Mathf.Max(0, available - 2f * HomePromenade.Inset);

        void FitHome()
        {
            float w = Root.layout.width, h = Root.layout.height;
            if (!(w > 0 && h > 0)) return;
            var hostedPage = _page == Page.Book ? _bookReturn : _page;
            _pageHost.style.width = MenuViewport.PageWidth(w, hostedPage == Page.Home);
            var home = _pages[Page.Home];
            // Keep the entire saved-game card above the highway on short screens.
            if (home.layout.height > 0)
            {
                float zoom = Mathf.Clamp(Mathf.Min((h * .69f - 32f) / home.layout.height, w / 930f), .1f, 1f);
                home.style.scale = new Scale(new Vector3(zoom, zoom, 1));
                float shift = Mathf.Min(.03f * h, MenuRoadDeparture.RoadTopY(h) - .755f * h);
                home.style.translate = new Translate(0f, -.112f * h + shift);
            }
            _highway.NewsWidth = BulletinWidth;
            LayoutFooter(_footer, w, h, _highway.NewsWidth);
            SyncWalker();
        }

        VisualElement _profileCorner;
        ProfileCard _profileCard;

        /// <summary>Карточка профиля в левом нижнем углу главного меню: клик — полный профиль.</summary>
        VisualElement BuildProfileCorner()
        {
            var corner = Ui.Column();
            corner.style.flexDirection = FlexDirection.Row;
            corner.style.width = ProfileWidth;
            corner.style.height = 84f;
            corner.style.backgroundColor = new Color(.075f, .13f, .21f, .94f);
            Ui.Radius(corner, 15f);
            Ui.Border(corner, 2f, Theme.Line);
            corner.style.alignItems = Align.Center;
            _profileCard = new ProfileCard(() =>
            {
                _profile.OpenProfile();
                ShowPage(Page.Profile);
            });
            corner.Add(_profileCard);

            corner.Add(FooterDivider());
            var stats = Ui.Button("", () => OpenStats(Page.Home), Color.clear, Theme.PanelHover, Theme.Text, 16f);
            _statsButton = stats;
            stats.name = "home-stats";
            stats.style.flexGrow = 1;
            stats.style.height = 70;
            stats.style.flexDirection = FlexDirection.Row;
            stats.style.alignItems = Align.Center;
            stats.style.justifyContent = Justify.Center;
            Ui.Padding(stats, 0, 0);
            var chart = new MenuIcon(MenuIcon.Glyph.Chart, 22f, Theme.Text);
            chart.style.marginRight = 9;
            stats.Add(chart);
            stats.Add(Ui.Text(LocalizationService.Get("menu.home.stats"), 16f, Theme.Text, true));
            corner.Add(stats);
            _profileCard.schedule.Execute(RefreshProfileCorner).Every(1000);
            return corner;
        }

        void RefreshProfileCorner()
        {
            if (_page != Page.Home) return;
            var player = Profiles.Active;
            if (player == null) return;
            _profileCard.Set(player);
            int level = ProfileLevel.Of(ProfileLevel.Xp(player), out _, out _);
            _background.SkylineLevel = level;
            _highway.SkylineLevel = level;
            if (!_homeDialogOpen && _newsBox != null && (_newsOwner != player || _newsCount != Milestones(level)))
            {
                _newsBox.Clear();
                BuildBulletins();
                RefreshNotifications();
            }
            _background.Awards = player.achievements?.Count ?? 0;
            _highway.Citizen = PixelCitizen.Selected(player);
            _highway.SetVisitors(MenuProfilePage.DistrictTeam(player, _highway.Citizen));
            _highway.Greeting = PixelCitizen.Greeting(player);
            _highway.FleetColor = CompanyIdentity.Paint(CompanyIdentity.Read(Profiles.Book, player).Primary);
            _highway.Paver = FleetLivery.Read(Profiles.Book, player, "paver");
            _highway.Festive = _display.menuFestive;
            _highway.MarkDirtyRepaint();
        }

        /// <summary>Счётчик партий пересобирается после сброса статистики.</summary>
        void OpenStats(Page returnTo)
        {
            _statsOrigin = returnTo == Page.Profile ? "gamepad-profile-full-stats" : null;
            _statsReturn = returnTo;
            RebuildStats();
        }

        void CloseStats()
        {
            if (_statsReturn == Page.Profile) _profile.Rebuild();
            ShowPage(_statsReturn);
        }

        VisualElement BuildStatsPage(GameMode? personalMode)
        {
            var view = new StatsView(CloseStats, RebuildStats, personalMode);
            // Reuse the in-memory journal. Repainting or editing a profile never reads the log again.
            _profile.ReadJournal = () => view.Journal;
            return view.Root;
        }

        void RebuildStats() => ReplaceStats(null);

        void ReplaceStats(GameMode? personalMode)
        {
            var old = _pages[Page.Stats];
            int index = _pageHost.IndexOf(old);
            old.RemoveFromHierarchy();
            var fresh = BuildStatsPage(personalMode);
            _pages[Page.Stats] = fresh;
            _pageHost.Insert(index, fresh);
            ShowPage(Page.Stats);
        }

        // Keep navigation and the launch action outside the scrolling content.
        public static ScrollView AddMenuViewport(VisualElement page, string name)
        {
            page.style.flexGrow = 1f;
            page.style.flexShrink = 1f;
            page.style.minHeight = 0f;
            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = name };
            scroll.style.flexGrow = 1f;
            scroll.style.flexShrink = 1f;
            scroll.style.minHeight = 0f;
            Ui.StyleScroller(scroll);
            page.Add(scroll);
            return scroll;
        }

        static VisualElement PageTitle(string text, Action back, MenuIcon.Glyph glyph = MenuIcon.Glyph.Gamepad)
        {
            var backButton = Ui.Button(LocalizationService.Get("menu.main.legacy.001"), back, ButtonKind.Ghost, 15f);
            return MenuSectionHeader.Build(backButton, Ui.Text(text, 29f, Theme.Gold, true), glyph);
        }

        // ================================================================== Главная

        VisualElement BuildHome(SaveFile saved)
        {
            var page = Ui.Column();
            page.style.alignItems = Align.Center;

            // Заголовок между двумя силуэтами города.
            var titleRow = Ui.Row();
            titleRow.style.alignItems = Align.Center;
            var leftCity = new MenuIcon(MenuIcon.Glyph.Skyline, 52f, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.85f));
            leftCity.style.marginRight = 18f;
            titleRow.Add(leftCity);
            var title = Ui.Text("City Highways", MenuHomeActionLayout.LogoFontSize, Theme.Gold, true);
            Fonts.Apply(title, Fonts.Weight.Logo);
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.whiteSpace = WhiteSpace.NoWrap;
            var mark = new VisualElement { pickingMode = PickingMode.Ignore };
            titleRow.Add(mark);
            mark.Add(title);
            // Pixel extrusion and clipped gold bands use the actual logo font metrics.
            Label Layer(Color color, float offset)
            {
                var copy = Ui.Text(title.text, MenuHomeActionLayout.LogoFontSize, color, true);
                Fonts.Apply(copy, Fonts.Weight.Logo);
                copy.style.unityTextAlign = TextAnchor.MiddleCenter;
                copy.style.position = Position.Absolute;
                copy.style.whiteSpace = WhiteSpace.NoWrap;
                copy.style.left = offset;
                copy.style.top = offset;
                copy.pickingMode = PickingMode.Ignore;
                return copy;
            }
            for (int i = 1; i <= 4; i++)
                mark.Insert(0, Layer(Color.Lerp(new Color(.38f, .20f, .06f),
                    new Color(.06f, .10f, .19f), i / 4f), i * 2));
            mark.Insert(0, Layer(new Color(.04f, .07f, .14f, .65f), 10f));
            for (int i = 0; i < 4; i++)
            {
                var band = new VisualElement { pickingMode = PickingMode.Ignore };
                Ui.Fill(band);
                band.style.bottom = StyleKeyword.Auto;
                band.style.height = Length.Percent(66 - i * 10);
                band.style.overflow = Overflow.Hidden;
                band.Add(Layer(Color.Lerp(Theme.Gold, new Color(1f,.93f,.42f), (i+1)/4f), 0));
                mark.Add(band);
            }
            var road = new VisualElement { pickingMode = PickingMode.Ignore };
            road.style.position = Position.Absolute;
            road.style.bottom = -13f;
            road.style.left = Length.Percent(30);
            road.style.width = Length.Percent(40);
            road.style.height = 18f;
            road.generateVisualContent += ctx => MenuButton.DrawLogoBridge(ctx, road.contentRect.width);
            mark.Add(road);
            var rightCity = new MenuIcon(MenuIcon.Glyph.Skyline, 52f, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.85f));
            rightCity.style.marginLeft = 18f;
            titleRow.Add(rightCity);
            // The bridge extends 13 px below the logo.
            titleRow.style.marginBottom = 30f;
            page.Add(titleRow);

            _newsBox = Ui.Column();
            _newsBox.style.width = BulletinWidth;
            _newsBox.style.marginBottom = Mathf.Min(8, MenuHomeActionLayout.NewsBottomGap);
            _newsBox.style.flexShrink = 0;
            BuildBulletins();

            if (saved != null)
            {
                var card = ContinueCard(saved);
                card.style.width = SaveSystem.HasBackup ? 700f : 560f;
                card.style.maxWidth = Length.Percent(100f);
                page.Add(card);
            }

            if (saved == null && SaveSystem.HasBackup)
                page.Add(RecoveryButton());

            // Keep six edges perfectly aligned. Each pair has two sizes,
            // one shared width, a 4px inner gap and a 12px group gap.
            var buttons = Ui.Column();
            buttons.style.width = MenuHomeActionLayout.Width;
            buttons.style.alignItems = Align.Stretch;
            page.Add(buttons);

            VisualElement AddGroup(bool last)
            {
                var group = Ui.Column();
                group.style.width = MenuHomeActionLayout.Width;
                group.style.alignItems = Align.Stretch;
                group.style.marginBottom = last ? 0f : MenuHomeActionLayout.BetweenGroupsGap;
                buttons.Add(group);
                return group;
            }

            MenuButton Add(VisualElement group, MenuIcon.Glyph glyph,
                string text, Action onClick, bool primary)
            {
                var button = new MenuButton(glyph, text, onClick, primary, MainMenuStyle.Current);
                button.style.width = MenuHomeActionLayout.Width;
                button.style.height = MenuHomeActionLayout.PrimaryHeight;
                button.style.minHeight = MenuHomeActionLayout.PrimaryHeight;
                button.style.marginBottom = MenuHomeActionLayout.InsidePairGap;
                _menuButtons.Add(button);
                group.Add(button);
                return button;
            }

            UnityEngine.UIElements.Button AddSubAction(VisualElement group, string key, Action action)
            {
                var normal = MainMenuStyle.Current != null ? MainMenuStyle.Current.secondaryNormal :
                    new Color(0.16f, 0.23f, 0.31f, 0.98f);
                var hover = MainMenuStyle.Current != null ? MainMenuStyle.Current.secondaryHover :
                    new Color(0.25f, 0.35f, 0.45f, 1f);
                var sub = Ui.Button("", action, Color.clear, Color.clear,
                    Theme.Text, MenuHomeActionLayout.SecondaryFontSize);
                sub.name = key;
                sub.style.width = MenuHomeActionLayout.Width;
                sub.style.height = MenuHomeActionLayout.SecondaryHeight;
                sub.style.minHeight = MenuHomeActionLayout.SecondaryHeight;
                sub.style.marginBottom = 0f;
                sub.style.alignSelf = Align.Stretch;
                Ui.Radius(sub, 0);
                Ui.Padding(sub, 0, 0);
                var face = new VisualElement { pickingMode = PickingMode.Ignore };
                Ui.Fill(face);
                sub.Add(face);
                var mesh = new ColorMesh();
                bool inside = false, focused = false;
                face.generateVisualContent += ctx =>
                    MenuButton.DrawPixelFace(ctx, mesh, face.contentRect.size, null,
                        inside || focused ? hover : normal, focused ? 1f : 0f);
                sub.RegisterCallback<PointerEnterEvent>(_ => { inside = true; face.MarkDirtyRepaint(); });
                sub.RegisterCallback<PointerLeaveEvent>(_ => { inside = false; face.MarkDirtyRepaint(); });
                sub.RegisterCallback<FocusInEvent>(_ =>
                {
                    Ui.Border(sub, 0f, Color.clear);
                    focused = true;
                    face.MarkDirtyRepaint();
                });
                sub.RegisterCallback<FocusOutEvent>(_ => { focused = false; face.MarkDirtyRepaint(); });
                var caption = Ui.Text(LocalizationService.Get(key), MenuHomeActionLayout.SecondaryFontSize, Theme.Text, true);
                caption.style.marginLeft = 58f;
                caption.style.marginRight = 16f;
                caption.style.whiteSpace = WhiteSpace.NoWrap;
                caption.style.textOverflow = TextOverflow.Ellipsis;
                caption.style.overflow = Overflow.Hidden;
                sub.style.alignItems = Align.Stretch;
                sub.style.justifyContent = Justify.Center;
                sub.style.flexDirection = FlexDirection.Column;
                sub.Add(caption);
                sub.tooltip = caption.text;
                var icon = new MenuIcon(key == "menu.home.quick_start" ? MenuIcon.Glyph.Play :
                    key == "menu.home.rules" ? MenuIcon.Glyph.Book : MenuIcon.Glyph.Person, 26f, Theme.Text);
                icon.style.position = Position.Absolute;
                icon.style.left = 18f;
                icon.style.top = (MenuHomeActionLayout.SecondaryHeight - 26f) * .5f;
                icon.pickingMode = PickingMode.Ignore;
                sub.Add(icon);
                var divider = new VisualElement { pickingMode = PickingMode.Ignore };
                divider.style.position = Position.Absolute;
                divider.style.left = 51f;
                divider.style.top = Length.Percent(20);
                divider.style.height = Length.Percent(60);
                divider.style.width = 1f;
                divider.style.backgroundColor = new Color(1f, 1f, 1f, .22f);
                sub.Add(divider);
                group.Add(sub);
                return sub;
            }

            // Group 1: start a configured game, or jump straight in.
            var startGroup = AddGroup(false);
            var newGame = Add(startGroup, MenuIcon.Glyph.Gamepad,
                LocalizationService.Get("menu.home.new_game"),
                OpenNewGameWithDeparture, true);
            newGame.name = "home-new-game";
            // This invokes StartGame directly and never opens New Game setup.
            AddSubAction(startGroup, "menu.home.quick_start", StartGame);

            // Group 2: tutorial plus a closely related rules shortcut.
            var learnGroup = AddGroup(false);
            var tutorial = Add(learnGroup, MenuIcon.Glyph.Cap, LocalizationService.Get(
                AnyTutorialDone ? "menu.home.tutorial" : "menu.home.tutorial_hint"),
                () => ShowPage(Page.Tutorial), false);
            tutorial.name = "home-tutorial";
            AddSubAction(learnGroup, "menu.home.rules", () => OpenRules(null, Page.Home));

            // Group 3: online mode plus community actions.
            var onlineGroup = AddGroup(true);
            _onlineButton = Add(onlineGroup, MenuIcon.Glyph.Globe,
                LocalizationService.Get("menu.home.online"), () =>
            {
                // A banned account keeps the existing notification behavior.
                if (Profiles.Active.cloudBanned)
                {
                    if (!_bellOpen) ToggleBell();
                    return;
                }
                ShowPage(Page.Online);
            }, false);
            _onlineBadge = Pill("");
            _onlineBadge.name = "home-online-badge";
            _onlineBadge.pickingMode = PickingMode.Ignore;
            _onlineBadge.enableRichText = false;
            Ui.Show(_onlineBadge, false);
            _onlineButton.Badge.Add(_onlineBadge);
            AddSubAction(onlineGroup, "menu.home.clubs", () => ShowPage(Page.Club));

            // Profile-linked Statistics now lives next to the profile card.
            // Settings and language live together at the top-right gear.

            page.style.flexShrink = 0f;
            return page;
        }

        /// <summary>Маленькая плашка-значок (счётчик «онлайн», «новое»).</summary>
        static Label Pill(string text)
        {
            var pill = Ui.Text(text, 12f, Color.white, true);
            pill.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            pill.style.whiteSpace = WhiteSpace.NoWrap;
            Ui.Radius(pill, 10f);
            Ui.Padding(pill, 3f, 9f);
            return pill;
        }

        // ------------------------------------------------------------------ Новости

        const int NewsVersion = 71;
        const string SeasonNews = "menu.news.seasons";
        static readonly string[] FeaturedGear = { "phones", "camera", "satchel" };
        const string GearNews = "menu.news.street_gear";
        const string WalkNews = "menu.news.street_preview";
        const string TeamNews = "menu.news.city_team";
        const string GreetingNews = "menu.news.greetings";
        static bool HasCitizenGallery(string key) => key == "menu.news.citizens" || key == "menu.news.accessories" || key == GreetingNews || key == TeamNews || key == WalkNews || key == GearNews || key == SeasonNews;
        const string NewsSeenKey = "CityHighways.NewsSeen";
        static readonly (string Key, string Date, MenuIcon.Glyph Art)[] News =
        {
            (GreetingNews, "24.12.2026", MenuIcon.Glyph.Person),
            (SeasonNews, "24.12.2026", MenuIcon.Glyph.Skyline),
            (GearNews, "24.12.2026", MenuIcon.Glyph.Palette),
            (WalkNews, "24.12.2026", MenuIcon.Glyph.Skyline),
            (TeamNews, "24.12.2026", MenuIcon.Glyph.Person),
            ("menu.news.accessories", "23.12.2026", MenuIcon.Glyph.Palette),
            ("menu.news.citizens", "23.12.2026", MenuIcon.Glyph.Person),
            ("menu.news.highways", "23.12.2026", MenuIcon.Glyph.Road),
            ("menu.news.paths", "22.12.2026", MenuIcon.Glyph.Person),
            ("menu.news.traffic", "22.12.2026", MenuIcon.Glyph.Road),
            ("menu.news.districts", "22.12.2026", MenuIcon.Glyph.Skyline)
        };

        Action _openLatestBulletin;
        PlayerProfile _newsOwner;
        int _newsCount;
        (string Key, string Date, MenuIcon.Glyph Art)[] _stories = News;

        internal static int Milestones(int level) => Math.Max(0, Math.Min(10, level / 5));
        internal static int NextUnread(int count, int seen)
        {
            for (int i = count - 1; i >= 0; i--)
                if ((seen & (1 << i)) == 0) return count - i - 1;
            return count;
        }

        int FirstUnread => NextUnread(_newsCount, _newsOwner?.menuNewsSeen ?? 0);
        bool Unread => FirstUnread < _newsCount || PlayerPrefs.GetInt(NewsSeenKey, 0) < NewsVersion;
        void LoadStories()
        {
            _newsOwner = Profiles.Active;
            _newsCount = Milestones(ProfileLevel.Of(ProfileLevel.Xp(_newsOwner), out _, out _));
            var stories = new List<(string, string, MenuIcon.Glyph)>();
            for (int n = _newsCount; n > 0; n--)
            {
                int level = n * 5;
                stories.Add(("menu.reward." + level, string.Format(LocalizationService.Get("profile.v2.level"), level),
                    level == 50 ? MenuIcon.Glyph.Road : MenuIcon.Glyph.Skyline));
            }
            stories.AddRange(News);
            _stories = stories.ToArray();
        }

        internal static int BulletinIndex(int current, int delta) =>
            (current + delta + News.Length) % News.Length;

        static void DrawBulletin(MeshGenerationContext context, MenuIcon.Glyph scene, bool bridge)
        {
            // Пиксельная миниатюра на сетке 28 × 20. Перерисовка при смене новости.
            var p = context.painter2D;
            void Box(int x, int y, int w, int h, Color color)
            {
                p.fillColor = color;
                p.BeginPath();
                p.MoveTo(new Vector2(3*x, 3*y));
                p.LineTo(new Vector2(3*(x+w), 3*y));
                p.LineTo(new Vector2(3*(x+w), 3*(y+h)));
                p.LineTo(new Vector2(3*x, 3*(y+h)));
                p.ClosePath();
                p.Fill();
            }
            Color ink = new Color32(23, 40, 65, 255);
            Color blue = new Color32(55, 87, 118, 255);
            Color light = new Color32(255, 230, 160, 255);
            if (scene == MenuIcon.Glyph.Palette)
            {
                Box(0, 0, 28, 20, ink);
                Box(0, 15, 28, 5, blue);
                for (int i = 0; i < 6; i++)
                {
                    Box(2 + i * 4, 17, 3, 1, i % 2 == 0 ? Theme.Gold : light);
                    Box(1 + i * 5, 1 + i * 7 % 11, 1, 1, light);
                }
                // Signal lantern with a red scarf draped over the handle.
                Box(10, 2, 8, 1, light);
                Box(10, 3, 1, 4, light);
                Box(17, 3, 1, 4, light);
                Box(8, 6, 12, 10, new Color32(210, 89, 46, 255));
                Box(9, 7, 10, 8, ink);
                Box(10, 8, 8, 6, Theme.Gold);
                Box(12, 9, 4, 4, light);
                Box(13, 10, 2, 3, Color.white);
                Box(7, 5, 14, 2, Theme.Gold);
                Box(7, 15, 14, 1, light);
                Color red = new Color32(244, 72, 85, 255);
                Box(15, 2, 5, 2, red);
                Box(19, 3, 3, 6, red);
                Box(21, 7, 3, 5, red);
                Box(21, 10, 3, 1, Color.white);
                return;
            }
            if (bridge)
            {
                // A river, two towers and lit suspension cables at dusk.
                Box(0, 0, 28, 20, ink);
                Box(0, 14, 28, 6, blue);
                for (int x = 1; x < 26; x += 5)
                    Box(x, 15 + x % 4, 3, 1, new Color32(116, 182, 203, 255));
                Box(0, 12, 28, 1, light);
                Box(0, 13, 28, 1, ink);
                for (int i = 0; i < 2; i++)
                {
                    int tower = 6 + 15 * i;
                    Box(tower, 3, 1, 13, light);
                    Box(tower - 1, 15, 3, 1, light);
                    Box(tower, 1, 1, 1, Theme.Gold);
                    for (int dx = 1; dx <= 7; dx++)
                    {
                        int y = 4 + dx * (14 - dx) / 8;
                        int x = tower + (i == 0 ? dx : -dx);
                        if (dx % 2 == 0) Box(x, y, 1, 12 - y, blue);
                        Box(x, y, 1, 1, light);
                        if (dx <= 6) Box(tower + (i == 0 ? -dx : dx), 4 + dx, 1, 1, light);
                    }
                }
                return;
            }
            Box(0, 0, 28, 20, new Color32(240, 145, 105, 255));
            Box(19, 3, 5, 5, light);
            Box(18, 4, 7, 3, light);
            for (int i = 0; i < 7; i++)
            {
                int top = 4 + (i * 5 + 2) % 7;
                Box(i * 4, top, 4, 14 - top, i % 2 == 0 ? blue : ink);
                for (int y = top + 1; y < 13; y += 3)
                    Box(i * 4 + 1, y, 1, 1, light);
            }
            Box(0, 14, 28, 6, ink);
            for (int x = 1; x < 27; x += 5) Box(x, 18, 3, 1, Theme.Gold);
            if (scene == MenuIcon.Glyph.Road)
            {
                Box(8, 12, 9, 3, Theme.Gold);
                Box(9, 13, 3, 2, ink);
                Box(13, 13, 3, 2, ink);
                Box(5, 15, 16, 2, Theme.Gold);
                Box(19, 15, 2, 1, Color.white);
                Box(7, 16, 3, 2, blue);
                Box(16, 16, 3, 2, blue);
            }
            else if (scene == MenuIcon.Glyph.Person)
            {
                for (int x = 5; x < 24; x += 4) Box(x, 16, 2, 4, Color.white);
                Box(12, 5, 4, 4, light);
                Box(11, 6, 6, 1, Theme.Gold);
                Box(12, 9, 4, 5, Theme.Gold);
                Box(12, 11, 4, 1, Color.white);
                Box(11, 14, 2, 2, blue);
                Box(15, 14, 2, 2, blue);
            }
            else
            {
                for (int x = 4; x <= 24; x += 10)
                {
                    Box(x, 11, 1, 5, light);
                    Box(x - 3, 9, 7, 4, new Color32(36, 149, 117, 255));
                    Box(x - 2, 7, 5, 4, new Color32(114, 207, 123, 255));
                }
            }
        }

        static VisualElement FooterDivider()
        {
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.style.width = 2;
            line.style.height = 54;
            line.style.backgroundColor = Theme.Line;
            line.style.marginRight = 12;
            return line;
        }

        internal static bool MatchesBulletin(string headline, string summary, string body, string date,
            string[] terms, bool pinned, bool pinnedOnly)
        {
            if (pinnedOnly && !pinned) return false;
            return MenuSearchBar.Matches(headline + " " + summary + " " + body + " " + date, terms);
        }

        static string BookmarkKey(string key) => "CityHighways.Bookmark." + key;

        internal sealed class ArchiveFilter
        {
            internal string Query = "";
            internal bool Pinned, Characters;
            internal bool Accepts(string key, bool saved) =>
                (!Pinned || saved) && (!Characters || HasCitizenGallery(key));
        }

        VisualElement BulletinArchive(int current, ArchiveFilter state, Action<int> select)
        {
            var archive = Ui.Column();
            archive.name = "news-archive";
            archive.style.minHeight = 0;
            archive.style.flexShrink = 1;
            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            archive.Add(filters);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            var entries = new List<(Button button, bool pinned, string key, string date)>();
            var empty = Ui.Text("", 14, Theme.TextDim);
            empty.style.whiteSpace = WhiteSpace.Normal;
            MenuSearchBar search = null;
            Button all = null, saved = null, characters = null;
            void Filter(string value)
            {
                state.Query = value;
                scroll.scrollOffset = Vector2.zero;
                var terms = MenuSearchBar.Terms(state.Query);
                int hits = 0;
                foreach (var item in entries)
                {
                    bool match = state.Accepts(item.key, item.pinned) && MatchesBulletin(LocalizationService.Get(item.key), LocalizationService.Get(item.key + ".short"),
                        LocalizationService.Get(item.key + ".body"), item.date, terms, item.pinned, false);
                    Ui.Show(item.button, match);
                    if (match) hits++;
                }
                Ui.Border(all, 2, state.Pinned || state.Characters ? Theme.Line : Theme.Gold);
                Ui.Border(characters, 2, state.Characters ? Theme.Gold : Theme.Line);
                Ui.Border(saved, 2, state.Pinned ? Theme.Gold : Theme.Line);
                search?.Count(hits, entries.Count);
                empty.text = LocalizationService.Get(state.Pinned && !state.Characters && terms.Length == 0 ? "menu.news.no_marks" : "menu.news.no_hits");
                Ui.Show(empty, hits == 0);
            }
            all = Ui.Button(LocalizationService.Get("menu.news.all"), () => { state.Pinned = state.Characters = false; Filter(state.Query); },
                ButtonKind.Secondary, 14);
            saved = Ui.Button(LocalizationService.Get("menu.news.saved"), () => { state.Pinned = !state.Pinned; Filter(state.Query); },
                ButtonKind.Secondary, 14);
            characters = Ui.Button(LocalizationService.Get("menu.news.characters"), () =>
            {
                state.Characters = !state.Characters;
                Filter(state.Query);
            }, ButtonKind.Secondary, 14);
            characters.name = "gamepad-news-characters";
            saved.style.marginRight = 6;
            all.name = "gamepad-news-all";
            saved.name = "gamepad-news-saved";
            all.style.marginRight = 6;
            filters.Add(all);
            filters.Add(saved);
            filters.Add(characters);
            search = new MenuSearchBar("news-search", LocalizationService.Get("menu.news.search"), state.Query, Filter);
            search.style.marginTop = 8;
            archive.Add(search);
            archive.Add(empty);
            scroll.style.minHeight = 0;
            scroll.style.flexShrink = 1;
            Ui.StyleScroller(scroll);
            archive.Add(scroll);
            for (int i = 0; i < _stories.Length; i++)
            {
                int index = i;
                var item = _stories[i];
                bool pinned = PlayerPrefs.GetInt(BookmarkKey(item.Key), 0) != 0;
                string label = (pinned ? "★ " : "") + LocalizationService.Get(item.Key) + "\n" + item.Date;
                var button = Ui.Button(label, () => select(index),
                    current == i ? ButtonKind.Primary : ButtonKind.Secondary, 14);
                button.name = "gamepad-news-story-" + i;
                button.tooltip = LocalizationService.Get(item.Key + ".short");
                button.style.height = StyleKeyword.Auto;
                button.style.minHeight = 72;
                button.style.flexShrink = 0;
                button.style.marginBottom = 5;
                button.style.paddingLeft = 104;
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
                var art = new VisualElement { pickingMode = PickingMode.Ignore };
                art.style.position = Position.Absolute;
                art.style.left = 7;
                art.style.top = 4;
                art.style.width = 84;
                art.style.height = 60;
                art.generateVisualContent += ctx => DrawBulletin(ctx, item.Art, item.Key == "menu.news.citizens");
                button.Add(art);
                button.RegisterCallback<FocusInEvent>(_ => scroll.ScrollTo(button));
                scroll.Add(button);
                entries.Add((button, pinned, item.Key, item.Date));
            }
            Filter(state.Query);
            return archive;
        }

        void BuildBulletins()
        {
            LoadStories();
            int index = Unread ? FirstUnread : 0;
            var tile = Ui.Button("", null, new Color(.075f, .13f, .21f, .94f),
                Theme.PanelHover, Theme.Text, 16f, true);
            tile.name = "home-news";
            tile.style.height = Mathf.Max(80f, MenuHomeActionLayout.NewsMinHeight);
            tile.style.flexDirection = FlexDirection.Row;
            tile.style.alignItems = Align.Center;
            Ui.Padding(tile, 0, 12);
            Ui.Radius(tile, 15);
            _newsBox.Add(tile);
            var art = new VisualElement { pickingMode = PickingMode.Ignore };
            art.style.width = 84;
            art.style.height = 60;
            art.style.flexShrink = 0;
            art.style.marginRight = 12;
            art.generateVisualContent += ctx => DrawBulletin(ctx, _stories[index].Art, _stories[index].Key == "menu.news.citizens");
            tile.Add(art);
            tile.Add(FooterDivider());
            var copy = Ui.Column();
            copy.style.flexGrow = 1;
            copy.style.flexShrink = 1;
            copy.style.minWidth = 0;
            var heading = Ui.Text(LocalizationService.Get("menu.home.news").TrimEnd(':', '：'), 20, Theme.Gold, true);
            heading.style.unityTextAlign = TextAnchor.MiddleLeft;
            string newsLabel = heading.text;
            if (Unread)
                heading.text = newsLabel + " •";
            copy.Add(heading);
            var headline = Ui.Text(LocalizationService.Get(_stories[index].Key), 16, Theme.Text, true);
            headline.style.unityTextAlign = TextAnchor.MiddleLeft;
            headline.style.whiteSpace = WhiteSpace.NoWrap;
            headline.style.overflow = Overflow.Hidden;
            headline.style.textOverflow = TextOverflow.Ellipsis;
            copy.Add(headline);
            tile.Add(copy);
            tile.Add(Ui.Text("›", 30, Theme.Text, true));
            tile.tooltip = LocalizationService.Get(_stories[index].Key + ".short");
            tile.clicked += () => Open(index);
            _openLatestBulletin = () => Open(FirstUnread);

            void Open(int selected)
            {
                if (_page != Page.Home) ShowPage(Page.Home);
                if (!BeginHomeDialog(tile)) return;
                index = selected;
                var box = Ui.Card(22);
                box.style.width = MenuHomeActionLayout.NewsWidth;
                box.style.maxWidth = Length.Percent(94);
                box.style.backgroundColor = Theme.Panel;
                var date = Ui.Text("", 14, Theme.TextDim);
                var title = Ui.Text("", 22, Theme.Gold, true);
                title.style.whiteSpace = WhiteSpace.Normal;
                var body = Ui.Text("", 16, Theme.Text);
                body.style.whiteSpace = WhiteSpace.Normal;
                body.style.marginTop = 10;
                body.style.marginBottom = 18;
                box.style.maxHeight = Length.Percent(88);
                var header = Ui.Row();
                header.style.alignItems = Align.Center;
                var illustration = new VisualElement { pickingMode = PickingMode.Ignore };
                illustration.style.width = 84;
                illustration.style.height = 60;
                illustration.style.marginRight = 12;
                illustration.style.flexShrink = 0;
                illustration.generateVisualContent += ctx => DrawBulletin(ctx, _stories[index].Art, _stories[index].Key == "menu.news.citizens");
                header.Add(illustration);
                var summary = Ui.Column();
                summary.style.flexShrink = 1;
                summary.style.minWidth = 0;
                summary.Add(date);
                summary.Add(title);
                header.Add(summary);
                box.Add(header);
                var reader = new ScrollView(ScrollViewMode.Vertical);
                reader.style.minHeight = 0;
                reader.style.flexShrink = 1;
                Ui.StyleScroller(reader);
                reader.Add(body);
                var collection = Ui.Column();
                var samples = new List<(Button button, CitizenPortrait portrait, PixelCitizen citizen, Label label)>();
                var offered = new List<PixelCitizen>();
                var trial = Ui.Text("", 13, Theme.TextDim);
                trial.style.whiteSpace = WhiteSpace.Normal;
                collection.Add(trial);
                void TryLook(int slot)
                {
                    if (!_homeDialogOpen || !_overlay.Contains(box) || slot >= offered.Count ||
                        !HasCitizenGallery(_stories[index].Key)) return;
                    var look = offered[slot];
                    bool greeting = _stories[index].Key == GreetingNews;
                    CloseHomeDialog(false);
                    _profile.TryNewsLook(look, greeting ? PixelCitizen.Greetings[slot] : null, _stories[index].Key == WalkNews ||
                        _stories[index].Key == GearNews || _stories[index].Key == SeasonNews,
                        _stories[index].Key == SeasonNews ? MenuProfilePage.StreetWeather[slot + 1] : "clear");
                    ShowPage(Page.Profile);
                }
                var lineup = Ui.Row();
                lineup.style.justifyContent = Justify.Center;
                lineup.style.flexWrap = Wrap.Wrap;
                var featured = new[] { "cyclist", "photographer", "captain", "musician", "astronaut" };
                int capacity = Math.Max(featured.Length, Math.Max(PixelCitizen.CityTeam.Length,
                    Math.Max(PixelCitizen.Looks.Length, PixelCitizen.Accessories.Length)));
                capacity = Math.Max(capacity, PixelCitizen.Greetings.Length - 1);
                for (int i = 0; i < capacity; i++)
                {
                    var look = PixelCitizen.Find(featured[i % featured.Length]).Saved(Profiles.Active);
                    int slot = samples.Count;
                    var entry = Ui.Button("", () => TryLook(slot), ButtonKind.Ghost, 12);
                    entry.name = "gamepad-news-look-" + slot;
                    Ui.Padding(entry, 0, 0);
                    entry.style.width = 62;
                    entry.style.height = 76;
                    entry.style.alignItems = Align.Center;
                    entry.style.justifyContent = Justify.Center;
                    entry.RegisterCallback<FocusInEvent>(_ => reader.ScrollTo(entry));
                    var figure = new CitizenPortrait(42);
                    figure.Set(look);
                    figure.style.marginLeft = figure.style.marginRight = 5;
                    var gestureName = Ui.Text("", 12, Theme.Text, true);
                    gestureName.pickingMode = PickingMode.Ignore;
                    entry.style.flexDirection = FlexDirection.Column;
                    samples.Add((entry, figure, look, gestureName));
                    entry.Add(figure);
                    entry.Add(gestureName);
                    lineup.Add(entry);
                }
                collection.Add(lineup);
                var gallery = Ui.Button(LocalizationService.Get("menu.news.collection"), () =>
                {
                    if (!_homeDialogOpen || !_overlay.Contains(box) || !HasCitizenGallery(_stories[index].Key)) return;
                    CloseHomeDialog(false);
                    if (_stories[index].Key == SeasonNews)
                        _profile.TryNewsLook(PixelCitizen.Selected(Profiles.Active), null, true, "snow");
                    else if (_stories[index].Key == WalkNews || _stories[index].Key == GearNews)
                        _profile.TryNewsLook(PixelCitizen.Selected(Profiles.Active), null, true);
                    else if (_stories[index].Key == TeamNews)
                        _profile.OpenCitizenGallery(PixelCitizen.Find(PixelCitizen.CityTeam[0]));
                    else if (_stories[index].Key == GreetingNews)
                        _profile.TryNewsLook(PixelCitizen.Selected(Profiles.Active), PixelCitizen.Greeting(Profiles.Active));
                    else _profile.OpenCitizenGallery();
                    ShowPage(Page.Profile);
                }, ButtonKind.Primary, 16);
                gallery.name = "gamepad-news-collection";
                gallery.style.marginTop = gallery.style.marginBottom = 12;
                gallery.RegisterCallback<FocusInEvent>(_ => reader.ScrollTo(gallery));
                collection.Add(gallery);
                reader.Add(collection);
                var tools = Ui.Row();
                tools.style.flexWrap = Wrap.Wrap;
                tools.style.marginTop = tools.style.marginBottom = 8;
                tools.style.flexShrink = 0;
                box.Add(tools);
                box.Add(reader);
                VisualElement archive = null;
                var archiveFilter = new ArchiveFilter();
                Button contents = null, mark = null;
                void Close() => CloseHomeDialog(true);
                var close = Ui.Button(LocalizationService.Get("menu.rules.022"), Close, ButtonKind.Secondary, 16);
                box.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (archive != null) return;
                    if (e.keyCode == KeyCode.PageDown) Render(1);
                    else if (e.keyCode == KeyCode.PageUp) Render(-1);
                    else return;
                    e.StopPropagation();
                }, TrickleDown.TrickleDown);
                var nav = Ui.Row();
                Ui.MarkBack(close, Close);
                close.style.flexGrow = 1;
                close.style.marginLeft = close.style.marginRight = 10;
                var prev = Ui.Button("‹", () => Render(-1), ButtonKind.Secondary, 22);
                var next = Ui.Button("›", () => Render(1), ButtonKind.Secondary, 22);
                prev.tooltip = LocalizationService.Get("menu.news.prev");
                next.tooltip = LocalizationService.Get("menu.news.next");
                nav.style.flexShrink = 0;
                prev.name = "gamepad-news-prev";
                next.name = "gamepad-news-next";
                nav.Add(prev);
                nav.Add(close);
                nav.Add(next);
                void MarkLabel()
                {
                    bool pinned = PlayerPrefs.GetInt(BookmarkKey(_stories[index].Key), 0) != 0;
                    mark.text = LocalizationService.Get(pinned ? "menu.news.unmark" : "menu.news.mark");
                    mark.tooltip = LocalizationService.Get("menu.news.bookmark_hint");
                }
                void ToggleArchive()
                {
                    if (!_homeDialogOpen || !_overlay.Contains(box)) return;
                    if (archive == null)
                    {
                        archive = BulletinArchive(index, archiveFilter, chosen =>
                        {
                            if (archive == null || !_overlay.Contains(box)) return;
                            ToggleArchive();
                            index = chosen;
                            Render(0);
                        });
                        box.Insert(box.IndexOf(nav), archive);
                        contents.text = LocalizationService.Get("menu.news.resume");
                        var story = archive.Q<Button>("gamepad-news-story-" + index);
                        var target = story != null && story.style.display.value != DisplayStyle.None
                            ? story : archive.Q<Button>("gamepad-news-all");
                        target?.schedule.Execute(() =>
                        {
                            if (archive != null && archive.Contains(target) && target.panel != null)
                                target.Focus();
                        });
                    }
                    else
                    {
                        archive.RemoveFromHierarchy();
                        archive = null;
                        contents.text = LocalizationService.Get("menu.news.archive");
                        contents.Focus();
                    }
                    Ui.Show(reader, archive == null);
                    Ui.Show(header, archive == null);
                    Ui.Show(mark, archive == null);
                    Ui.Show(prev, archive == null);
                    Ui.Show(next, archive == null);
                }
                contents = Ui.Button(LocalizationService.Get("menu.news.archive"), ToggleArchive, ButtonKind.Secondary, 14);
                contents.name = "gamepad-news-archive";
                contents.style.marginRight = 5;
                tools.Add(contents);
                mark = Ui.Button("", () =>
                {
                    if (!_homeDialogOpen || !_overlay.Contains(box) || archive != null) return;
                    string key = BookmarkKey(_stories[index].Key);
                    if (PlayerPrefs.GetInt(key, 0) != 0) PlayerPrefs.DeleteKey(key);
                    else PlayerPrefs.SetInt(key, 1);
                    PlayerPrefs.Save();
                    MarkLabel();
                }, ButtonKind.Secondary, 14);
                mark.name = "gamepad-news-mark";
                tools.Add(mark);
                box.Add(nav);
                _overlay.Add(box);
                Ui.Show(_overlay, true);
                Render(0);
                close.Focus();

                void Render(int delta)
                {
                    if (archive != null) return;
                    index = (index + delta + _stories.Length) % _stories.Length;
                    MarkLabel();
                    offered.Clear();
                    var item = _stories[index];
                    date.text = $"{newsLabel} · {item.Date} · {index + 1}/{_stories.Length}";
                    title.text = headline.text = LocalizationService.Get(item.Key);
                    tile.tooltip = LocalizationService.Get(item.Key + ".short");
                    if (!HasCitizenGallery(item.Key) && gallery.focusController?.focusedElement == gallery)
                        close.Focus();
                    Ui.Show(collection, HasCitizenGallery(item.Key));
                    if (HasCitizenGallery(item.Key))
                    {
                        var active = PixelCitizen.Selected(Profiles.Active);
                        bool greeting = item.Key == GreetingNews;
                        trial.text = LocalizationService.Get(greeting ? "menu.news.try_gesture" : "menu.news.try_look");
                        for (int i = 0; i < samples.Count; i++)
                        {
                            bool visible = item.Key == SeasonNews ? i + 1 < MenuProfilePage.StreetWeather.Length :
                                item.Key == GearNews ? i < FeaturedGear.Length :
                                item.Key == "menu.news.citizens" ? i < featured.Length :
                                item.Key == "menu.news.accessories" ? i < PixelCitizen.Accessories.Length :
                                item.Key == WalkNews ? i < PixelCitizen.Looks.Length :
                                item.Key == TeamNews ? i < PixelCitizen.CityTeam.Length :
                                !greeting || i < PixelCitizen.Greetings.Length - 1;
                            Ui.Show(samples[i].button, visible);
                            if (!visible) continue;
                            var look = item.Key == WalkNews ? active.TryLook(i) :
                                item.Key == SeasonNews ? active.SeasonalLook(MenuProfilePage.StreetWeather[i + 1]) :
                                item.Key == GearNews ? active.WithAccessory(FeaturedGear[i]) :
                                item.Key == TeamNews ? PixelCitizen.Find(PixelCitizen.CityTeam[i]) :
                                greeting ? active : item.Key == "menu.news.accessories" && i < PixelCitizen.Accessories.Length
                                ? active.WithAccessory(PixelCitizen.Accessories[i]) : samples[i].citizen;
                            offered.Add(look);
                            samples[i].button.tooltip = greeting
                                ? LocalizationService.Get("citizen.greeting." + PixelCitizen.Greetings[i]) : look.OutfitLabel;
                            bool named = greeting || item.Key == SeasonNews;
                            samples[i].button.style.width = named ? 95 : 62;
                            samples[i].button.style.height = named ? 93 : 76;
                            Ui.Show(samples[i].label, named);
                            if (item.Key == SeasonNews)
                                samples[i].label.text = LocalizationService.Get("citizen.weather." + MenuProfilePage.StreetWeather[i + 1]);
                            if (greeting) samples[i].label.text = samples[i].button.tooltip;
                            samples[i].portrait.Set(look);
                            if (greeting && !Ui.ReducedMotion)
                                samples[i].portrait.Greet(PixelCitizen.Greetings[i], .35f);
                            else samples[i].portrait.Greet("off", 0);
                        }
                    }
                    body.text = LocalizationService.Get(item.Key + ".body");
                    art.MarkDirtyRepaint();
                    illustration.MarkDirtyRepaint();
                    reader.scrollOffset = Vector2.zero;
                    if (index < _newsCount)
                    {
                        if (_newsOwner != Profiles.Active) return;
                        int mask = 1 << (_newsCount - index - 1);
                        if ((_newsOwner.menuNewsSeen & mask) != 0) return;
                        _newsOwner.menuNewsSeen |= mask;
                        if (!Profiles.TrySaveLocal()) _newsOwner.menuNewsSeen &= ~mask;
                    }
                    else if (index == _newsCount && PlayerPrefs.GetInt(NewsSeenKey, 0) < NewsVersion)
                    {
                        PlayerPrefs.SetInt(NewsSeenKey, NewsVersion);
                        PlayerPrefs.Save();
                    }
                    else return;
                    heading.text = Unread ? newsLabel + " •" : newsLabel;
                    RefreshNotifications();
                }
            }
        }

        // ------------------------------------------------------------------ Верхняя панель

        VisualElement _topBar;
        VisualElement _settingsPopup, _settingsGear;
        bool _settingsPopupOpen;
        VisualElement _bellPanel, _bellButton;
        ScrollView _bellScroll;
        VisualElement _bellList;
        Label _bellCount;
        bool _bellOpen;
        Label _lightCaption;
        VisualElement _moonButton, _sunButton;

        void ToggleSettingsPopup()
        {
            if (!_settingsPopupOpen) CancelDeparture();
            if (!_settingsPopupOpen && _bellOpen) ToggleBell();
            _settingsPopupOpen = !_settingsPopupOpen;
            if (_settingsPopup == null) return;
            Ui.Show(_settingsPopup, _settingsPopupOpen);
            if (_settingsPopupOpen)
            {
                _settingsPopup.schedule.Execute(() =>
                {
                    if (_settingsPopupOpen && _page == Page.Home)
                        UiGamepadFocus.FocusFirst(_settingsPopup);
                });
            }
            else _settingsGear?.Focus();
        }

        void SwitchMenuLanguage()
        {
            LocalizationService.SetLanguage(LocalizationService.Language == "en" ? "ru" : "en");
            _app.ShowMenu(); // Rebuild every currently visible translated control.
        }

        /// <summary>Круглая кнопка-значок в верхней панели меню.</summary>
        VisualElement TopIcon(MenuIcon.Glyph glyph, Action onClick)
        {
            var button = Ui.Box();
            button.pickingMode = PickingMode.Position;
            button.focusable = true;
            button.style.width = 42f;
            button.style.height = 42f;
            button.style.marginRight = 8f;
            button.style.alignItems = Align.Center;
            button.style.justifyContent = Justify.Center;
            button.style.backgroundColor = Theme.PanelGlass;
            Ui.Radius(button, 21f);
            Ui.Border(button, 1f, Theme.Line);
            Ui.Transitions(button, "background-color", "translate", "border-top-color", "border-bottom-color", "border-left-color", "border-right-color");
            button.Add(new MenuIcon(glyph, 20f, Theme.Text));
            button.RegisterCallback<PointerEnterEvent>(_ =>
            {
                button.style.backgroundColor = Theme.PanelHover;
                button.style.translate = new Translate(new Length(0f), new Length(-2f));
                MenuButton.Hovered?.Invoke();
            });
            button.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                button.style.backgroundColor = Theme.PanelGlass;
                button.style.translate = new Translate(new Length(0f), new Length(0f));
            });
            button.RegisterCallback<FocusInEvent>(_ =>
                button.style.backgroundColor = Theme.PanelHover);
            button.RegisterCallback<FocusOutEvent>(_ =>
                button.style.backgroundColor = Theme.PanelGlass);
            button.RegisterCallback<ClickEvent>(_ =>
            {
                Ui.ButtonClicked?.Invoke();
                onClick?.Invoke();
            });
            button.RegisterCallback<NavigationSubmitEvent>(evt =>
            {
                if (evt.target != button) return;
                Ui.ButtonClicked?.Invoke();
                onClick?.Invoke();
                evt.StopPropagation();
            });
            return button;
        }

        VisualElement BuildTopBar()
        {
            var bar = Ui.Row();
            bar.style.position = Position.Absolute;
            bar.style.left = 24f;
            bar.style.right = 24f;
            bar.style.top = 18f;
            bar.style.justifyContent = Justify.SpaceBetween;

            // Слева — свет фона: ночь, день, палитра.
            var left = Ui.Row();
            _moonButton = TopIcon(MenuIcon.Glyph.Moon, () => SetLight(_background.Mode == MenuBackground.LightMode.Night
                ? MenuBackground.LightMode.Auto : MenuBackground.LightMode.Night));
            _sunButton = TopIcon(MenuIcon.Glyph.Sun, () => SetLight(_background.Mode == MenuBackground.LightMode.Day
                ? MenuBackground.LightMode.Auto : MenuBackground.LightMode.Day));
            _moonButton.tooltip = LocalizationService.Get("menu.home.moon");
            _sunButton.tooltip = LocalizationService.Get("menu.home.sun");
            left.Add(_moonButton);
            left.Add(_sunButton);
            var palette = TopIcon(MenuIcon.Glyph.Palette, NextPalette);
            palette.tooltip = LocalizationService.Get("menu.settings.detail.020");
            left.Add(palette);
            _lightCaption = Ui.Text("", 13f, Theme.Text);
            _lightCaption.style.marginLeft = 4f;
            _lightCaption.style.backgroundColor = new Color(0f, 0f, 0f, 0.3f);
            Ui.Radius(_lightCaption, 8f);
            Ui.Padding(_lightCaption, 4f, 10f);
            left.Add(_lightCaption);
            bar.Add(left);

            // Справа — уведомления, настройки, выход.
            var right = Ui.Row();
            var bell = TopIcon(MenuIcon.Glyph.Bell, ToggleBell);
            _bellButton = bell;
            _bellCount = Ui.Number("", 11f, Color.white, true);
            _bellCount.style.position = Position.Absolute;
            _bellCount.style.top = -4f;
            _bellCount.style.right = -4f;
            _bellCount.style.minWidth = 18f;
            _bellCount.style.height = 18f;
            _bellCount.style.unityTextAlign = TextAnchor.MiddleCenter;
            _bellCount.style.backgroundColor = Theme.Accent;
            Ui.Radius(_bellCount, 9f);
            Ui.Padding(_bellCount, 0f, 4f);
            bell.Add(_bellCount);
            bell.tooltip = LocalizationService.Get("menu.main.legacy.050");
            right.Add(bell);
            var gear = TopIcon(MenuIcon.Glyph.Gear, ToggleSettingsPopup);
            _settingsGear = gear;
            gear.tooltip = LocalizationService.Get("menu.home.settings");
            right.Add(gear);
            if (Application.platform != RuntimePlatform.WebGLPlayer)
            {
                var quit = TopIcon(MenuIcon.Glyph.Close, ConfirmQuit);
                _quitButton = quit;
                quit.style.marginRight = 0f;
                quit.tooltip = LocalizationService.Get("menu.main.legacy.048");
                right.Add(quit);
            }
            foreach (var panel in new[] { left, right })
            {
                panel.style.backgroundColor = Theme.PanelGlass;
                panel.style.alignItems = Align.Center;
                Ui.Padding(panel, 5, 6);
                Ui.Radius(panel, 26);
            }
            bar.Add(right);

            // Settings and the language switch share one top-right popover.
            // Do not duplicate service actions in the primary menu column.
            _settingsPopup = Ui.Column();
            _settingsPopup.pickingMode = PickingMode.Position;
            _settingsPopup.style.position = Position.Absolute;
            _settingsPopup.style.top = 52f;
            _settingsPopup.style.right = Application.platform == RuntimePlatform.WebGLPlayer ? 4f : 54f;
            _settingsPopup.style.width = 218f;
            _settingsPopup.style.backgroundColor = Theme.Panel;
            Ui.Radius(_settingsPopup, 12f);
            Ui.Border(_settingsPopup, 1f, Theme.Line);
            Ui.Padding(_settingsPopup, 8f, 8f);
            Ui.Shadow(_settingsPopup, 14f);
            var settingsAction = Ui.Button(LocalizationService.Get("menu.home.settings"), () =>
            {
                ToggleSettingsPopup();
                ShowPage(Page.Settings);
                _settings.Root.schedule.Execute(() =>
                {
                    if (_page == Page.Settings) UiGamepadFocus.EnsureFocus(_settings.Root);
                });
            }, ButtonKind.Secondary, 14f);
            settingsAction.style.minHeight = 38f;
            _settingsPopup.Add(settingsAction);
            var languageAction = Ui.Button(LocalizationService.Get("menu.home.language_switch"),
                SwitchMenuLanguage, ButtonKind.Secondary, 14f);
            languageAction.style.minHeight = 38f;
            languageAction.style.marginTop = 5f;
            _settingsPopup.Add(languageAction);
            Ui.Show(_settingsPopup, false);
            bar.Add(_settingsPopup);

            RefreshLightButtons();
            return bar;
        }

        // One clock keeps the overpass and highway in sync, even behind a dialog.
        internal static void TickScenery(MenuBackground background, MenuHighwayOverlay highway,
            float dt, bool pauseTraffic)
        {
            highway.Tick(dt, pauseTraffic);
            background.Tick(dt, highway.TrafficTime);
            highway.Darkness = background.Darkness;
        }

        internal sealed class SceneryOptions
        {
            internal int Light, Palette, Traffic, WeatherMotion;
            internal bool Festive, Artwork;
            internal string Weather;
            internal void NextWeather()
            {
                var modes = MenuHighwayOverlay.WeatherModes;
                Weather = modes[(Array.IndexOf(modes, Weather) + 1) % modes.Length];
            }
            readonly bool _lessMotion;

            internal SceneryOptions(DisplaySettings source)
            {
                Light = Mathf.Clamp(source.menuLight, 0, 2);
                Palette = Mathf.Clamp(source.menuPalette, 0, MenuBackground.PaletteNames.Length - 1);
                Traffic = Mathf.Clamp(source.menuTrafficMode, 0, 2);
                Festive = source.menuFestive;
                Weather = MenuHighwayOverlay.NormalizeWeather(source.menuWeather);
                WeatherMotion = DisplaySettings.WeatherMode(source.menuWeatherMotion);
                Artwork = source.menuKeyArt;
                _lessMotion = source.reducedMotion;
            }

            internal bool Paused => Traffic == 2 || (Traffic == 0 && _lessMotion);

            internal void CopyTo(DisplaySettings target)
            {
                target.menuLight = Light;
                target.menuPalette = Palette;
                target.menuTrafficMode = Traffic;
                target.menuFestive = Festive;
                target.menuWeather = MenuHighwayOverlay.NormalizeWeather(Weather);
                target.menuWeatherMotion = DisplaySettings.WeatherMode(WeatherMotion);
                target.menuKeyArt = Artwork;
            }
        }

        bool? _previewTrafficPaused;

        void ShowSceneryPreview(VisualElement origin)
        {
            if (!BeginMenuDialog(origin, Page.Settings)) return;
            var options = new SceneryOptions(_display);
            _pageHost.style.opacity = 0;
            _overlay.style.backgroundColor = Color.clear;
            _background.InteractiveBuildings = true;
            var panel = MenuSkin.Card(10);
            panel.name = "settings-city-preview";
            panel.style.position = Position.Absolute;
            panel.style.top = Length.Percent(3);
            panel.style.width = 750;
            panel.style.maxWidth = Length.Percent(94);
            panel.style.backgroundColor = MenuSkin.Surface;
            var controls = Ui.Row();
            controls.style.flexWrap = Wrap.Wrap;
            controls.style.justifyContent = Justify.Center;
            panel.Add(controls);
            Button light = null, palette = null, traffic = null, festive = null, artwork = null, weather = null, particles = null;
            string[] lights = { "menu.settings.detail.014", "menu.settings.detail.015", "menu.settings.detail.016" };
            string[] motion = { "menu.traffic.auto", "menu.traffic.on", "menu.traffic.off" };

            void RefreshScene()
            {
                _background.Mode = (MenuBackground.LightMode)options.Light;
                _background.PaletteIndex = options.Palette;
                _highway.Festive = options.Festive;
                _highway.Weather = options.Weather;
                _highway.WeatherMotion = options.WeatherMotion;
                particles.text = DisplaySettings.WeatherMotionLabel(options.WeatherMotion, _display.reducedMotion);
                particles.tooltip = LocalizationService.Get("menu.weather_motion.hint");
                weather.text = string.Format(LocalizationService.Get("menu.scenery.weather"),
                    LocalizationService.Get("citizen.weather." + options.Weather));
                weather.tooltip = LocalizationService.Get("citizen.weather.hint");
                _previewTrafficPaused = options.Paused;
                bool art = _keyArt != null && options.Artwork;
                if (_keyArt != null) SetArtwork(art);
                light.text = LocalizationService.Get(lights[options.Light]);
                palette.text = LocalizationService.Get("menu.palette." + options.Palette);
                traffic.text = string.Format(LocalizationService.Get("menu.scenery.traffic"),
                    LocalizationService.Get(motion[options.Traffic]));
                festive.text = LocalizationService.Get(options.Festive ? "menu.scenery.lit" : "menu.scenery.unlit");
                if (artwork != null) artwork.text = LocalizationService.Get(art ? "menu.scenery.art" : "menu.scenery.city");
                Ui.SetEnabled(light, !art);
                Ui.SetEnabled(palette, !art);
            }

            Button Choice(string id, Action change)
            {
                var button = MenuSkin.Button("", () =>
                {
                    if (!_overlay.Contains(panel)) return;
                    change();
                    RefreshScene();
                }, ButtonKind.Secondary, 14);
                button.name = "gamepad-scenery-" + id;
                button.style.marginRight = button.style.marginBottom = 4;
                button.style.flexGrow = 1;
                controls.Add(button);
                return button;
            }
            if (_keyArt != null) artwork = Choice("source", () => options.Artwork = !options.Artwork);
            light = Choice("light", () => options.Light = (options.Light + 1) % lights.Length);
            palette = Choice("palette", () => options.Palette = (options.Palette + 1) % MenuBackground.PaletteNames.Length);
            traffic = Choice("traffic", () => options.Traffic = (options.Traffic + 1) % motion.Length);
            festive = Choice("festive", () => options.Festive = !options.Festive);
            weather = Choice("weather", options.NextWeather);
            particles = Choice("motion", () => options.WeatherMotion = (options.WeatherMotion + 1) % 3);
            RefreshScene();

            var actions = Ui.Row();
            actions.style.alignItems = Align.Center;
            actions.style.flexWrap = Wrap.Wrap;
            var caption = Ui.Text(LocalizationService.Get("menu.scenery.hint"), 13, Theme.TextDim);
            caption.style.flexGrow = 1;
            caption.style.whiteSpace = WhiteSpace.Normal;
            actions.Add(caption);
            void Cancel() { if (_overlay.Contains(panel)) CloseHomeDialog(true); }
            var cancel = Ui.Button(LocalizationService.Get("menu.scenery.cancel"), Cancel, ButtonKind.Ghost, 14);
            cancel.name = "gamepad-scenery-cancel";
            Ui.MarkBack(cancel, Cancel);
            actions.Add(cancel);
            var apply = Ui.Button(LocalizationService.Get("menu.scenery.apply"), () =>
            {
                if (!_overlay.Contains(panel) || _page != Page.Settings) return;
                options.CopyTo(_display);
                _display.Save();
                CloseHomeDialog(false);
                _settings.RefreshSceneryControls();
            }, ButtonKind.Primary, 14);
            apply.name = "gamepad-scenery-apply";
            actions.Add(apply);
            panel.Add(actions);
            _overlay.Add(panel);
            Ui.Show(_overlay, true);
            panel.schedule.Execute(() => { if (_overlay.Contains(panel)) (artwork ?? light).Focus(); });
        }

        void ApplyBackgroundSettings()
        {
            if (_display.reducedMotion && _keyArtImage != null)
                _keyArtImage.style.translate = new Translate(0, 0);
            _highway.Festive = _display.menuFestive;
            _highway.Walk = _display.Walk;
            _highway.Weather = _display.menuWeather;
            _highway.WeatherMotion = _display.menuWeatherMotion;
            _background.Mode = (MenuBackground.LightMode)Mathf.Clamp(_display.menuLight, 0, 2);
            _background.PaletteIndex = Mathf.Clamp(_display.menuPalette, 0, MenuBackground.PaletteNames.Length - 1);
            ApplyKeyArt();
            RefreshLightButtons();
        }

        VisualElement _keyArt, _keyArtImage;

        /// <summary>
        /// Картина города из Scenario (Resources/CityHighways/UI/key_art) поверх живого фона: на весь экран,
        /// с лёгким затемнением, чтобы читались кнопки. Нет картинки или выключена в настройках — живой фон.
        /// </summary>
        void BuildKeyArt()
        {
            var texture = GeneratedArt.Load(GeneratedArt.KeyArt);
            if (texture == null) return;
            _keyArt = new VisualElement();
            Ui.Fill(_keyArt);
            _keyArt.style.overflow = Overflow.Hidden;
            _keyArt.pickingMode = PickingMode.Ignore;
            _keyArtImage = new VisualElement();
            _keyArtImage.style.position = Position.Absolute;
            _keyArtImage.style.left = -24f;
            _keyArtImage.style.right = -24f;
            _keyArtImage.style.top = -16f;
            _keyArtImage.style.bottom = -16f;
            _keyArtImage.style.backgroundImage = texture;
            _keyArtImage.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            _keyArtImage.pickingMode = PickingMode.Ignore;
            Ui.Transitions(_keyArtImage, "translate");
            _keyArt.Add(_keyArtImage);
            var shade = new VisualElement();
            Ui.Fill(shade);
            shade.style.backgroundColor = new Color(0.03f, 0.04f, 0.08f, 0.38f);
            shade.pickingMode = PickingMode.Ignore;
            _keyArt.Add(shade);
            Root.Insert(Root.IndexOf(_background) + 1, _keyArt);
            ApplyKeyArt();
        }

        void ApplyKeyArt()
        {
            if (_keyArt == null) return;
            SetArtwork(_display.menuKeyArt);
        }

        void SetArtwork(bool on)
        {
            Ui.Show(_keyArt, on);
            Ui.Show(_background, !on);
        }

        void SetLight(MenuBackground.LightMode mode)
        {
            _background.Mode = mode;
            _display.menuLight = (int)mode;
            _display.Save();
            RefreshLightButtons();
        }

        void NextPalette()
        {
            _background.PaletteIndex = (_background.PaletteIndex + 1) % MenuBackground.PaletteNames.Length;
            _display.menuPalette = _background.PaletteIndex;
            _display.Save();
            RefreshLightButtons();
        }

        void RefreshLightButtons()
        {
            var mode = _background.Mode;
            Ui.Border(_moonButton, mode == MenuBackground.LightMode.Night ? 2f : 1f, mode == MenuBackground.LightMode.Night ? Theme.Accent : Theme.Line);
            Ui.Border(_sunButton, mode == MenuBackground.LightMode.Day ? 2f : 1f, mode == MenuBackground.LightMode.Day ? Theme.Accent : Theme.Line);
            string light = mode == MenuBackground.LightMode.Night ? LocalizationService.Get("menu.main.legacy.043") : mode == MenuBackground.LightMode.Day ? LocalizationService.Get("menu.main.legacy.044") : LocalizationService.Get("menu.main.legacy.045");
            _lightCaption.text = string.Format(LocalizationService.Get("menu.home.light_status"), light, LocalizationService.Get("menu.palette." + _background.PaletteIndex));
        }

        bool _homeDialogOpen;
        VisualElement _dialogOrigin, _quitButton;

        void CloseHomeDialog(bool restoreFocus)
        {
            if (!_homeDialogOpen) return;
            _homeDialogOpen = false;
            if (_previewTrafficPaused.HasValue)
            {
                _previewTrafficPaused = null;
                _pageHost.style.opacity = 1;
                _overlay.style.backgroundColor = Theme.Shade;
                _background.InteractiveBuildings = false;
                _background.ResetHover();
                ApplyBackgroundSettings();
            }
            Ui.Show(_overlay, false);
            _overlay.Clear();
            _pageHost.SetEnabled(true);
            _topBar.SetEnabled(true);
            _footer.SetEnabled(true);
            if (restoreFocus && (_page == Page.Home || _page == Page.Tutorial || _page == Page.NewGame || _page == Page.Settings)) _dialogOrigin?.Focus();
            if (restoreFocus && _page == Page.Campaign)
            {
                if (_dialogOrigin != null && _campaignBody.Contains(_dialogOrigin))
                {
                    _dialogOrigin.Focus();
                    _campaignScroll?.ScrollTo(_dialogOrigin);
                }
                else UiGamepadFocus.FocusFirst(_campaignBody);
            }
            _dialogOrigin = null;
        }

        void ConfirmQuit() => ShowHomeDialog(_quitButton, null);

        bool BeginHomeDialog(VisualElement origin) => BeginMenuDialog(origin, Page.Home);

        bool BeginMenuDialog(VisualElement origin, Page expected)
        {
            if (_homeDialogOpen || _page != expected) return false;
            CancelDeparture();
            if (_bellOpen) ToggleBell();
            if (_settingsPopupOpen) ToggleSettingsPopup();
            _dialogOrigin = origin;
            _homeDialogOpen = true;
            _pageHost.SetEnabled(false);
            _topBar.SetEnabled(false);
            _footer.SetEnabled(false);
            _overlay.Clear();
            return true;
        }

        internal static string SaveMapTitle(GameSetup setup) =>
            GameSetup.HistoricalMapTitle(setup?.mapResourcePath) ?? LocalizationService.Get("menu.save.other_map");

        internal static string SaveDuration(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0) return "—";
            long total = (long)Math.Min(seconds, int.MaxValue);
            return $"{total / 3600:00}:{total / 60 % 60:00}:{total % 60:00}";
        }

        static VisualElement SavePreview(SaveFile file, bool backup)
        {
            var block = Ui.Card(10);
            block.style.backgroundColor = Theme.PanelLight;
            block.style.marginBottom = 8;
            block.style.flexShrink = 0;
            var caption = LocalizationService.Get(backup ? "menu.save.backup" : "menu.save.current");
            block.Add(Ui.Text(caption, 15, Theme.Gold, true));
            void Detail(string value)
            {
                var text = Ui.Text(value, 14, Theme.Text);
                text.enableRichText = false;
                text.style.whiteSpace = WhiteSpace.Normal;
                text.style.marginTop = 3;
                block.Add(text);
            }
            if (file?.setup == null || file.game == null)
            {
                Detail(LocalizationService.Get("menu.save.unavailable"));
                return block;
            }
            var setup = file.setup;
            var game = file.game;
            string mode = ModeTabs.Title(setup.cooperative ? GameMode.Coop : GameMode.Classic);
            string scenario = setup.scenario >= 0 && setup.scenario < Scenarios.All.Count
                ? ScenarioMenuLocalization.Title((ScenarioKind)setup.scenario) : "—";
            Detail($"{SaveMapTitle(setup)} · {mode} · {scenario}");
            Detail(string.Format(LocalizationService.Get("menu.save.turn_time"), game.turnNumber, SaveDuration(file.playSeconds), file.savedAt));
            if (game.players != null)
                Detail(string.Join(", ", game.players.Select((player, index) =>
                    (index == game.currentPlayer ? "▶ " : "") + (player?.name ?? "—"))));
            return block;
        }

        void ShowHomeDialog(VisualElement origin, SaveFile saved, bool recover = false)
        {
            if (!BeginHomeDialog(origin)) return;
            bool discard = saved != null;
            var recovery = recover || (discard && SaveSystem.HasBackup) ? SaveSystem.PreviewRecovery() : null;
            var box = Ui.Card(22f);
            box.pickingMode = PickingMode.Position;
            box.style.width = 480f;
            box.style.maxWidth = Length.Percent(94f);
            box.style.backgroundColor = Theme.Panel;
            Ui.Border(box, 1f, Theme.Line);
            Ui.Shadow(box, 10f, 20f, .6f);
            var title = Ui.Text(LocalizationService.Get(recover ? "menu.home.restore_title" : discard ? "menu.home.discard_title" : "menu.main.legacy.046"),
                21f, Theme.Gold, true);
            title.style.whiteSpace = WhiteSpace.Normal;
            box.Add(title);
            var note = Ui.Text(LocalizationService.Get(recover ? "menu.home.restore_note" : discard ? "menu.home.discard_note" : "menu.main.legacy.047"),
                15f, Theme.Text);
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.marginTop = 8f;
            note.style.marginBottom = 16f;
            box.Add(note);
            if (discard || recover)
            {
                box.style.width = 560;
                box.style.maxHeight = Length.Percent(90);
                var previews = new ScrollView(ScrollViewMode.Vertical);
                previews.name = "home-save-comparison";
                previews.style.flexShrink = 1;
                previews.style.minHeight = 0;
                Ui.StyleScroller(previews);
                if (discard || SaveSystem.HasSave) previews.Add(SavePreview(saved ?? SaveSystem.Load(), false));
                if (recover || SaveSystem.HasBackup) previews.Add(SavePreview(recovery?.Preview, true));
                box.Add(previews);
            }
            var row = Ui.Row();
            row.style.flexShrink = 0;
            row.style.flexWrap = Wrap.Wrap;
            void Cancel() => CloseHomeDialog(true);
            var cancel = Ui.Button(LocalizationService.Get(discard || recover ? "menu.home.cancel" : "menu.main.legacy.049"),
                Cancel, ButtonKind.Secondary, 16f);
            cancel.name = "home-confirm-cancel";
            Ui.MarkBack(cancel, Cancel);
            cancel.style.marginRight = 10f;
            row.Add(cancel);
            var confirm = Ui.Button(LocalizationService.Get(recover ? "menu.home.restore" : discard ? "menu.main.legacy.063" : "menu.main.legacy.048"),
                null, ButtonKind.Primary, 16f);
            if (recover)
            {
                confirm.SetEnabled(recovery != null);
                note.text = recovery == null ? LocalizationService.Get("menu.home.restore_failed")
                    : string.Format(note.text, recovery.Preview.game.turnNumber, recovery.Preview.savedAt);
                note.enableRichText = false;
            }
            confirm.name = recover ? "home-confirm-restore" : discard ? "home-confirm-discard" : "home-confirm-quit";
            confirm.clicked += () =>
            {
                if (!_homeDialogOpen || !_overlay.Contains(box)) return;
                if (!discard && !recover) { Quit(); return; }
                confirm.SetEnabled(false);
                if (recover ? SaveSystem.TryRecover(recovery) : SaveSystem.TryDiscardDisplayed(saved))
                {
                    CloseHomeDialog(false);
                    _app.ShowMenu();
                    return;
                }
                note.text = LocalizationService.Get(recover ? "menu.home.restore_failed" : "menu.home.discard_failed");
                cancel.Focus();
            };
            row.Add(confirm);
            box.Add(row);
            _overlay.Add(box);
            Ui.Show(_overlay, true);
            cancel.Focus();
            cancel.schedule.Execute(() => { if (_homeDialogOpen && _overlay.Contains(box)) cancel.Focus(); });
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ Уведомления

        VisualElement BuildBellPanel()
        {
            var panel = Ui.Column();
            panel.pickingMode = PickingMode.Position;
            panel.style.position = Position.Absolute;
            panel.style.top = 70f;
            panel.style.right = 24f;
            panel.style.width = 380f;
            panel.style.backgroundColor = Theme.Panel;
            Ui.Radius(panel, 14f);
            Ui.Border(panel, 1f, Theme.Line);
            Ui.Padding(panel, 12f, 14f);
            Ui.Shadow(panel, 14f, 18f, 0.55f);
            var header = Ui.Row();
            header.style.alignItems = Align.Center;
            var caption = Ui.Text(LocalizationService.Get("menu.main.legacy.050"), 18f, Theme.Text, true);
            caption.style.flexGrow = 1f;
            header.Add(caption);
            var close = TopIcon(MenuIcon.Glyph.Close, ToggleBell);
            close.tooltip = LocalizationService.Get("menu.stats.074");
            header.Add(close);
            panel.Add(header);
            _bellList = Ui.Column();
            _bellList.style.marginTop = 8f;
            _bellScroll = new ScrollView(ScrollViewMode.Vertical);
            _bellScroll.style.maxHeight = 340f;
            _bellScroll.style.minHeight = 0f;
            _bellScroll.style.flexShrink = 1f;
            Ui.StyleScroller(_bellScroll);
            _bellScroll.Add(_bellList);
            panel.style.maxHeight = Length.Percent(75);
            panel.style.maxWidth = Length.Percent(90);
            panel.Add(_bellScroll);
            panel.style.display = DisplayStyle.None;
            panel.style.opacity = 0f;
            return panel;
        }

        void ToggleBell()
        {
            if (!_bellOpen) CancelDeparture();
            _bellOpen = !_bellOpen;
            if (_bellOpen && _settingsPopupOpen)
            {
                _settingsPopupOpen = false;
                Ui.Show(_settingsPopup, false);
            }
            if (_bellOpen) RefreshNotifications();
            Ui.Slide(_bellPanel, _bellOpen, 0f, -6f);
            if (_bellOpen)
            {
                _bellScroll.scrollOffset = Vector2.zero;
                _bellPanel.schedule.Execute(() =>
                {
                    if (_bellOpen && _page == Page.Home && !UiGamepadFocus.FocusFirst(_bellList))
                        UiGamepadFocus.FocusFirst(_bellPanel);
                });
            }
            else if (_page == Page.Home) _bellButton?.Focus();
            _app.Sound.Play(_bellOpen ? Sfx.Open : Sfx.Close, 0.45f);
        }

        /// <summary>Что стоит сделать: задание дня, покупка на накопленное влияние, незаконченная партия, новости, обучение.</summary>
        List<(MenuIcon.Glyph glyph, string text, Action action)> Notifications()
        {
            var list = new List<(MenuIcon.Glyph, string, Action)>();
            var profile = Profiles.Active;
            if (profile != null && profile.cloudBanned)
                list.Add((MenuIcon.Glyph.Flag, LocalizationService.Get("menu.main.legacy.051") + (string.IsNullOrWhiteSpace(profile.cloudBanReason) ? "" : ": " + profile.cloudBanReason) +
                          LocalizationService.Get("menu.main.legacy.052"), null));
            foreach (var message in CloudProfiles.Messages.ToList())
            {
                string shown = message;
                list.Add((MenuIcon.Glyph.Envelope, shown, () => { CloudProfiles.Messages.Remove(shown); RefreshNotifications(); }));
            }
            void OpenProfile()
            {
                _profile.OpenProfile();
                ShowPage(Page.Profile);
            }
            var target = PixelCitizen.Goal(profile);
            if (target != null && target.GoalReady(profile))
                list.Add((MenuIcon.Glyph.Star, target.GoalLabel(profile), () =>
                {
                    if (Profiles.Active != profile || PixelCitizen.Goal(profile) != target) return;
                    _profile.OpenCitizenGallery(target);
                    ShowPage(Page.Profile);
                }));
            if (profile != null && profile.dailyDone != Achievements.DateKey(DateTime.Now))
                list.Add((MenuIcon.Glyph.Star, string.Format(LocalizationService.Get("menu.home.daily_notice"), Achievements.Today.Title, Achievements.DailyReward), OpenProfile));
            if (profile != null)
            {
                var item = Profiles.Catalog.Where(i => !i.Exclusive && !profile.Owns(i.Id) && i.Price > 0 && i.Price <= profile.wallet)
                    .OrderByDescending(i => i.Price).FirstOrDefault();
                if (item != null) list.Add((MenuIcon.Glyph.Palette, string.Format(LocalizationService.Get("menu.home.afford_notice"), item.DisplayName, item.Price), OpenProfile));
            }
            var saved = SaveSystem.Load();
            if (saved != null) list.Add((MenuIcon.Glyph.Gamepad, LocalizationService.Get("menu.main.legacy.053"), () => _app.ContinueGame(saved)));
            if (Unread)
                list.Add((MenuIcon.Glyph.News, LocalizationService.Get("menu.main.legacy.054") + LocalizationService.Get(_stories[FirstUnread].Key), _openLatestBulletin));
            if (!AnyTutorialDone) list.Add((MenuIcon.Glyph.Cap, LocalizationService.Get("menu.main.legacy.055"), () => ShowPage(Page.Tutorial)));
            // Итоги рейдов, рекорды и вклад в клуб после последних партий; клик — открыть «Клубы и друзья».
            foreach (var news in SocialCloud.News.ToList())
            {
                string text = news;
                list.Add((MenuIcon.Glyph.Flag, text, () =>
                {
                    SocialCloud.News.Remove(text);
                    RefreshNotifications();
                    ShowPage(Page.Club);
                }));
            }
            return list;
        }

        void RefreshNotifications()
        {
            if (_bellList == null) return;
            var list = Notifications();
            _bellCount.text = list.Count.ToString();
            Ui.Show(_bellCount, list.Count > 0);
            _bellList.Clear();
            if (list.Count == 0)
            {
                _bellList.Add(Ui.Text(LocalizationService.Get("menu.main.legacy.056"), 14f, Theme.TextDim));
                return;
            }
            foreach (var (glyph, text, action) in list)
            {
                var row = Ui.Row();
                row.pickingMode = PickingMode.Position;
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 6f;
                row.style.backgroundColor = Theme.PanelLight;
                Ui.Radius(row, 10f);
                Ui.Padding(row, 8f, 10f);
                Ui.Transitions(row, "background-color");
                var icon = new MenuIcon(glyph, 20f, Theme.Gold);
                icon.style.marginRight = 10f;
                row.Add(icon);
                var label = Ui.Text(text, 14f, Theme.Text);
                label.style.flexShrink = 1f;
                label.style.whiteSpace = WhiteSpace.Normal;
                row.Add(label);
                var act = action;
                if (act == null)
                {
                    _bellList.Add(row);
                    continue;
                }
                row.RegisterCallback<FocusInEvent>(_ => _bellScroll.ScrollTo(row));
                row.RegisterCallback<PointerEnterEvent>(_ => row.style.backgroundColor = Theme.PanelHover);
                row.RegisterCallback<PointerLeaveEvent>(_ => row.style.backgroundColor = Theme.PanelLight);
                void Activate()
                {
                    Ui.ButtonClicked?.Invoke();
                    if (_bellOpen) ToggleBell();
                    act?.Invoke();
                }
                row.RegisterCallback<ClickEvent>(_ => Activate());
                GamepadSelectable.Attach(row, Activate,
                    () => row.style.backgroundColor = Theme.PanelHover,
                    () => row.style.backgroundColor = Theme.PanelLight);
                _bellList.Add(row);
            }
        }

        // ------------------------------------------------------------------ «Онлайн»

        MenuButton _onlineButton;
        Label _onlineBadge;
        float _onlineTimer, _returnTimer;
        int _badgeQuery;
        string _lobbyBadge = "";

        // A return card takes priority over room counts, including after a
        // delayed lobby reply. Opening Online still requires an explicit rejoin.
        void RefreshOnlineBadge()
        {
            if (_onlineBadge == null) return;
            int request = ++_badgeQuery;
            if (_page == Page.Home && _app != null && _app.Net == null) _app.FindReturn();
            RefreshReturnBadge();
            int friends = 0;
            try
            {
                var steam = NetPlatforms.Steam;
                if (steam != null && steam.Available) friends = steam.FriendsInLobbies()?.Count ?? 0;
            }
            catch (Exception e)
            {
                Debug.LogWarning(LocalizationService.Get("menu.main.legacy.057") + e.Message);
            }
            var ugs = NetPlatforms.Ugs;
            if (ugs == null)
            {
                SetOnlineBadge(-1, friends);
                return;
            }
            ugs.QueryLobbies((lobbies, error) =>
            {
                if (request != _badgeQuery) return;
                SetOnlineBadge(error == null && lobbies != null ? lobbies.Count : -1, friends);
            }, true);
        }

        void SetOnlineBadge(int open, int friends)
        {
            var parts = new List<string>();
            if (open > 0) parts.Add($"{open} {Plural(open, LocalizationService.Get("menu.main.legacy.058"), LocalizationService.Get("menu.main.legacy.059"), LocalizationService.Get("menu.main.legacy.060"))}");
            if (friends > 0) parts.Add(CampaignText.T($"Friends in lobbies · {friends}", $"Друзей в лобби · {friends}"));
            _lobbyBadge = string.Join(" · ", parts);
            RefreshReturnBadge();
        }

        void RefreshReturnBadge()
        {
            if (_page != Page.Home || _onlineBadge == null) return;
            var offer = _app?.Interrupted;
            ApplyOnlineBadge(_onlineBadge, _lobbyBadge, offer != null && offer.CanReturn);
        }

        internal static void ApplyOnlineBadge(Label badge, string lobbies, bool canReturn)
        {
            string caption = canReturn ? CampaignText.T("Rejoin", "Вернуться") : lobbies;
            if (badge.text == caption && badge.ClassListContains("home-return-ready") == canReturn &&
                (badge.style.display.value == DisplayStyle.None) == string.IsNullOrEmpty(caption)) return;
            badge.EnableInClassList("home-return-ready", canReturn);
            badge.text = caption;
            badge.style.color = canReturn ? Theme.Gold : Color.white;
            badge.tooltip = canReturn ? CampaignText.T("Open the return card in Online play",
                "Открыть карточку возврата в сетевую партию") : "";
            Ui.Show(badge, !string.IsNullOrEmpty(caption));
        }

        static string Plural(int n, string one, string few, string many)
        {
            int last = n % 10, lastTwo = n % 100;
            if (last == 1 && lastTwo != 11) return one;
            if (last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14)) return few;
            return many;
        }

        // ------------------------------------------------------------------ Кадр

        MenuBackground _background;
        readonly List<MenuButton> _menuButtons = new List<MenuButton>();
        VisualElement _newsBox;
        Page _page = Page.Home;

        /// <summary>Анимация меню: фон, блики на кнопках, рамка профиля, лента новостей, плашка «онлайн».</summary>
        public void Tick(float dt)
        {
            // Esc — в предыдущий раздел (самая вложенная видимая кнопка «← Назад»).
            var keyboard = Keyboard.current;
            bool navigatingWithKeys = keyboard != null && (keyboard.tabKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame ||
                keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame ||
                keyboard.downArrowKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame ||
                keyboard.rightArrowKey.wasPressedThisFrame ||
                keyboard.spaceKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame);
            if (navigatingWithKeys)
                _keyboardNavigation = true;
            bool back = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;

            // A physical mouse/Steam Deck trackpad takes back pointer input
            // on movement, not only on click. Unplugging the pad also releases
            // focus so the inactive controller does not reselect old pages.
            var pad = Gamepad.current;
            var mouse = Mouse.current;
            if (mouse != null && UiGamepadFocus.HasMouseIntent(mouse.delta.ReadValue()))
                _gamepadActive = _keyboardNavigation = false;
            if (pad == null) _gamepadActive = false;

            // Input System already maps UI Navigate / Submit for controllers.
            // Wake initial focus only after a meaningful gamepad action.
            if (pad != null)
            {
                bool navigating = UiGamepadFocus.HasNavigationIntent(
                    pad.dpad.ReadValue(), pad.leftStick.ReadValue(),
                    pad.buttonSouth.wasPressedThisFrame);
                if (navigating) _gamepadActive = true;
                if (pad.buttonEast.wasPressedThisFrame)
                {
                    _gamepadActive = true;
                    back = true;
                }
            }

            // One press closes one layer, even when Steam Input also delivers Escape.
            if (back && !GamepadTextEntry.TryExit(Root))
            {
                if (_playerBookScreen != null)
                {
                    if (!_playerBook.BackFromReference()) ClosePlayerBook(true);
                }
                else if (_homeDialogOpen)
                {
                    if (_overlay.Q("nickname-dialog") == null) CloseHomeDialog(true);
                }
                else if (_newGameTransition >= 0f) CancelDeparture();
                else if (_page == Page.Rules)
                {
                    if (!_rules.BackWithinReader()) Ui.GoBack(_rules.Root);
                }
                else if (_bellOpen) ToggleBell();
                else if (_settingsPopupOpen) ToggleSettingsPopup();
                else if (_page == Page.Settings)
                {
                    if (!_settings.BackWithinSettings()) Ui.GoBack(_settings.Root);
                }
                else Ui.GoBack(Root);
            }
            if (_playerBookScreen != null && !ReferenceEquals(_playerBook.Profile, Profiles.Active))
            {
                ClosePlayerBook(false);
            }
            if (_gamepadActive || (navigatingWithKeys && !back)) UiGamepadFocus.EnsureFocus(_playerBookScreen ?? (_homeDialogOpen ? _overlay : _bellOpen ? _bellPanel : _settingsPopupOpen ? _settingsPopup : Root));
            GamepadControlGuide.Update(_gamepadGuide,
                GamepadControlGuide.Context.Menu, pad != null, _gamepadActive,
                false, LocalizationService.Language == "en",
                GamepadControlGuide.TextEntryFocused(Root));
            _highway.BetweenCards = _page == Page.Home;
            if (_page != Page.Home || _homeDialogOpen || !Application.isFocused) _highway.HoldWalker = false;
            TickScenery(_background, _highway, dt, _previewTrafficPaused ?? _display.PauseMenuTraffic);
            SyncWalker();
            if (_page == Page.Settings) _settings.PreviewNight(_background.IsNight);
            if (_page == Page.Home)
            {
                if (_newGameTransition >= 0f)
                {
                    _newGameTransition -= Mathf.Max(0f, dt);
                    if (_newGameTransition <= 0f)
                    {
                        _newGameTransition = -1f;
                        ShowPage(Page.NewGame);
                    }
                }
            }
            if (_page == Page.Profile) _profile.Tick(dt);
            if (_page != Page.Home) return;
            foreach (var button in _menuButtons) button.Tick(dt);
            _profileCard?.Tick(dt);

            _returnTimer += dt;
            if (_returnTimer >= 1f)
            {
                _returnTimer = 0f;
                RefreshReturnBadge();
            }
            _onlineTimer += dt;
            if (_onlineTimer > 30f)
            {
                _onlineTimer = 0f;
                RefreshOnlineBadge();
            }
        }

        /// <summary>
        /// A short road-to-city transition is deliberately attached to the
        /// home "New Game" action, not to the already-started Game instance.
        /// Reduced-motion users navigate immediately with no delay.
        /// </summary>
        void OpenNewGameWithDeparture()
        {
            if (_bellOpen) ToggleBell();
            if (_settingsPopupOpen) ToggleSettingsPopup();
            if (_page != Page.Home || _newGameTransition >= 0f) return;
            if (_display.reducedMotion)
            {
                ShowPage(Page.NewGame);
                return;
            }
            _newGameTransition = MenuRoadDeparture.DurationSeconds;
            _highway.BeginDeparture();
        }

        void CancelDeparture()
        {
            _newGameTransition = -1f;
            _highway.CancelDeparture();
        }

        // ================================================================== Новая игра

        internal sealed class ModePicker : VisualElement
        {
            readonly GameSetup _setup;
            readonly Action _changed;
            readonly Dictionary<GameMode, (UnityEngine.UIElements.Button Button, VisualElement Marker)> _choices =
                new Dictionary<GameMode, (UnityEngine.UIElements.Button, VisualElement)>();

            internal ModePicker(GameSetup setup, Action changed)
            {
                _setup = setup;
                _changed = changed;
                name = "new-game-modes";
                style.flexDirection = FlexDirection.Row;
                style.flexWrap = Wrap.Wrap;
                style.flexGrow = 1;
                style.flexShrink = 1;
                style.flexBasis = 660f;
                Choice(GameMode.Magnate, "menu.new_game.mode_magnate");
                Choice(GameMode.Classic, "menu.new_game.mode_competitive");
                Choice(GameMode.Coop, "menu.new_game.mode_coop");
                Sync();
            }

            internal GameMode Selected => _setup.magnate ? GameMode.Magnate :
                _setup.cooperative ? GameMode.Coop : GameMode.Classic;
            internal string SelectedTitle => _choices[Selected].Button.text;

            void Choice(GameMode mode, string key)
            {
                var title = LocalizationService.Get(key);
                var button = MenuSkin.Button(title, () => Select(mode), ButtonKind.Secondary, 17f);
                button.name = "new-game-mode-" + ModeTabs.Key(mode);
                button.tooltip = ModeTabs.Tagline(mode);
                button.style.flexBasis = 200f;
                button.style.flexGrow = 1;
                button.style.minHeight = 52f;
                button.style.marginRight = 8f;
                button.style.marginBottom = 6f;
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.paddingLeft = 38f;
                var icon = new MenuIcon(ModeTabs.Glyph(mode), 22f, Theme.Text);
                icon.style.position = Position.Absolute;
                icon.style.left = 12f;
                icon.style.top = 14f;
                button.Add(icon);
                // The persistent underline remains visible after pointer and gamepad focus changes.
                var marker = new VisualElement { pickingMode = PickingMode.Ignore };
                marker.style.position = Position.Absolute;
                marker.style.left = marker.style.right = 12f;
                marker.style.bottom = 3f;
                marker.style.height = 4f;
                marker.style.backgroundColor = Theme.Gold;
                Ui.Radius(marker, 2f);
                button.Add(marker);
                button.Add(LockIcon());
                _choices.Add(mode, (button, marker));
                Add(button);
            }

            internal void Select(GameMode mode)
            {
                if (Selected == mode || !_choices.ContainsKey(mode)) return;
                _setup.SelectMode(mode);
                Sync();
                _changed();
            }

            static VisualElement LockIcon()
            {
                var icon = new VisualElement { name = "mode-lock", pickingMode = PickingMode.Ignore };
                icon.style.position = Position.Absolute;
                icon.style.right = 10;
                icon.style.top = 16;
                icon.style.width = 14;
                icon.style.height = 16;
                void Pixels(int x, int y, int width, int height, Color color)
                {
                    var block = new VisualElement { pickingMode = PickingMode.Ignore };
                    block.style.position = Position.Absolute;
                    block.style.left = x;
                    block.style.top = y;
                    block.style.width = width;
                    block.style.height = height;
                    block.style.backgroundColor = color;
                    icon.Add(block);
                }
                Pixels(4, 0, 6, 2, Theme.Text);
                Pixels(2, 2, 2, 5, Theme.Text);
                Pixels(10, 2, 2, 5, Theme.Text);
                Pixels(0, 6, 14, 10, Theme.Gold);
                Pixels(6, 9, 2, 4, MenuSkin.Surface);
                return icon;
            }

            internal void Sync()
            {
                foreach (var pair in _choices)
                {
                    bool selected = pair.Key == Selected;
                    Ui.Show(pair.Value.Marker, selected);
                    bool locked = !ModeAccess.Open(Profiles.Active, pair.Key);
                    var button = pair.Value.Button;
                    Ui.Show(button.Q("mode-lock"), locked);
                    button.style.paddingRight = locked ? 30f : 10f;
                    button.tooltip = locked ? ModeAccess.Step(Profiles.Active, pair.Key) : ModeTabs.Tagline(pair.Key);
                    pair.Value.Button.style.color = selected ? Theme.Gold : Theme.Text;
                }
            }
        }

        ModePicker _modePicker;
        Label _launchSummary;
        VisualElement _launchSteps;
        Button _launchButton;
        string _launchCaption;

        VisualElement BuildNewGame(SaveFile saved, out VisualElement playersList, out UnityEngine.UIElements.Button addPlayer,
            out Label characterHint, out Label piecesValue, out UnityEngine.UIElements.Button hideCards,
            out UnityEngine.UIElements.Button timer, out Label hint)
        {
            var page = Ui.Column();
            var header = PageTitle(LocalizationService.Get("menu.new_game.title"), () => ShowPage(Page.Home));
            var modeRules = MenuSkin.Button(LocalizationService.Get("menu.tutorial.025"),
                () => OpenRules(_modePicker.Selected, Page.NewGame), ButtonKind.Secondary, 15f);
            modeRules.name = "new-game-rules";
            var tour = MenuSkin.Button(ModeTour.Caption, () =>
            {
                if (_page == Page.NewGame && !_homeDialogOpen) OpenModeTour(_modePicker.Selected);
            }, ButtonKind.Secondary, 15);
            tour.name = "gamepad-new-game-tour";
            tour.style.marginRight = 6;
            header.Add(tour);
            header.Add(modeRules);
            page.Add(header);
            var content = AddMenuViewport(page, "new-game-scroll");
            // Keep the summary with the settings on tall screens, above the animated highway.
            content.style.maxHeight = NewGameCardsHeight + 204f;
            var modes = MenuSkin.Card(14f);
            modes.style.backgroundColor = MenuSkin.Surface;
            modes.style.marginBottom = 12f;
            modes.style.flexShrink = 0f;
            modes.Add(Ui.SectionTitle(LocalizationService.Get("menu.new_game.mode")));
            var modeRow = Ui.Row();
            modeRow.style.flexWrap = Wrap.Wrap;
            _modePicker = new ModePicker(_setup, Refresh);
            modeRow.Add(_modePicker);
            var campaign = MenuSkin.Button(CampaignText.Title, () => ShowPage(Page.Campaign), ButtonKind.Ghost, 16f);
            campaign.name = "new-game-campaign";
            campaign.style.minHeight = 48f;
            campaign.style.marginBottom = 6f;
            modeRow.Add(campaign);
            modes.Add(modeRow);
            _modeHint = Ui.Text("", 15f, Theme.Text);
            _modeHint.style.marginTop = 4f;
            _modeHint.style.whiteSpace = WhiteSpace.Normal;
            modes.Add(_modeHint);
            _modeHint.name = "new-game-magnate-summary";
            content.Add(modes);

            var cards = Ui.Row();
            cards.style.alignItems = Align.Stretch;
            cards.style.flexWrap = Wrap.Wrap;
            cards.style.flexShrink = 0f;
            content.Add(cards);

            var playersCard = MenuSkin.Card(20f);
            playersCard.style.backgroundColor = MenuSkin.Surface;
            playersCard.style.flexGrow = 1f;
            playersCard.style.flexBasis = 540f;
            playersCard.style.maxWidth = Length.Percent(100f);
            playersCard.style.height = NewGameCardsHeight;
            playersCard.style.marginRight = 14f;
            playersCard.style.marginBottom = 10f;
            playersCard.Add(Ui.SectionTitle(LocalizationService.Get("menu.new_game.players")));
            _classicStyleNote = Ui.Text(LocalizationService.Get("menu.new_game.bot_style.help"), 12f, MenuSkin.Muted);
            _classicStyleNote.style.whiteSpace = WhiteSpace.Normal;
            _classicStyleNote.style.marginBottom = 6f;
            playersCard.Add(_classicStyleNote);
            var playerScroll = new ScrollView(ScrollViewMode.Vertical);
            playerScroll.name = "new-game-player-scroll";
            playerScroll.style.flexGrow = 1f;
            playerScroll.style.flexShrink = 1f;
            playerScroll.style.minHeight = 0f;
            Ui.StyleScroller(playerScroll);
            _playerScroll = playerScroll;
            playersList = Ui.Column();
            playerScroll.Add(playersList);
            playersCard.Add(playerScroll);
            addPlayer = MenuSkin.Button(LocalizationService.Get("menu.new_game.add_player"), AddPlayer, ButtonKind.Ghost, 14f);
            addPlayer.style.marginTop = 6f;
            addPlayer.style.alignSelf = Align.FlexStart;
            playersCard.Add(addPlayer);
            // Способность персонажа, которого выбрали последним.
            characterHint = Ui.Text("", 12f, MenuSkin.Muted);
            characterHint.style.marginTop = 8f;
            characterHint.style.whiteSpace = WhiteSpace.Normal;
            characterHint.style.maxWidth = InterfaceLayout.NewGameHelpMaxWidth;
            playersCard.Add(characterHint);
            cards.Add(playersCard);

            var gameCard = MenuSkin.Card(20f);
            gameCard.style.backgroundColor = MenuSkin.Surface;
            gameCard.style.width = InterfaceLayout.NewGameOptionsCardWidth;
            gameCard.style.maxWidth = Length.Percent(100f);
            gameCard.style.minHeight = NewGameCardsHeight;
            gameCard.Add(Ui.SectionTitle(LocalizationService.Get("menu.new_game.options")));

            var mapRow = SettingRow(LocalizationService.Get("menu.new_game.map"));
            _mapRow = mapRow;
            _mapButton = AddChoice(mapRow, "map", ChangeMap);
            gameCard.Add(mapRow);
            _mapHint = Hint();
            gameCard.Add(_mapHint);
            _cityDiagram = new CityDiagram { name = "new-game-city-diagram" };
            gameCard.Add(_cityDiagram);

            var scenarioRow = SettingRow(LocalizationService.Get("menu.new_game.scenario"));
            _scenarioButton = AddChoice(scenarioRow, "scenario", ChangeScenario);
            gameCard.Add(scenarioRow);
            _scenarioRow = scenarioRow;
            var piecesRow = SettingRow(LocalizationService.Get("menu.new_game.road_pieces"));
            var minus = MenuSkin.Button("–", () => ChangePieces(-1), ButtonKind.Secondary, 18f);
            _lessPieces = minus;
            minus.style.width = 40f;
            var stepper = Ui.Row();
            stepper.style.alignItems = Align.Center;
            stepper.style.flexShrink = 0;
            piecesRow.Add(stepper);
            stepper.Add(minus);
            piecesValue = Ui.Text("", 18f, null, true);
            piecesValue.style.width = 98f;
            piecesValue.style.unityTextAlign = TextAnchor.MiddleCenter;
            stepper.Add(piecesValue);
            var plus = MenuSkin.Button("+", () => ChangePieces(1), ButtonKind.Secondary, 18f);
            _morePieces = plus;
            plus.style.width = 40f;
            stepper.Add(plus);
            gameCard.Add(piecesRow);
            _piecesRow = piecesRow;

            var hideRow = SettingRow(LocalizationService.Get("menu.new_game.hide_cards"));
            hideCards = MenuSkin.Button("", ToggleHideCards, ButtonKind.Secondary, 14f);
            hideCards.style.width = 120f;
            hideRow.Add(hideCards);
            gameCard.Add(hideRow);
            _hideRow = hideRow;

            var timerRow = SettingRow(LocalizationService.Get("menu.new_game.turn_timer"));
            timer = MenuSkin.Button("", OpenTimerChoices, ButtonKind.Secondary, 14f);
            timer.style.width = 120f;
            timerRow.Add(timer);
            gameCard.Add(timerRow);
            _timerRow = timerRow;

            // Сложность магната: частота грузов, награды, события, штрафы за пробки и стартовые очки стройки.
            var difficultyRow = SettingRow(LocalizationService.Get("menu.new_game.difficulty"));
            _difficultyButton = MenuSkin.Button("", OpenDifficultyChoices, ButtonKind.Secondary, 14f);
            _difficultyButton.style.width = 150f;
            difficultyRow.Add(_difficultyButton);
            gameCard.Add(difficultyRow);
            _difficultyRow = difficultyRow;
            _difficultyHint = Ui.Text("", 12f, MenuSkin.Muted);
            _difficultyHint.style.whiteSpace = WhiteSpace.Normal;
            _difficultyHint.style.marginTop = -4f;
            _difficultyHint.style.marginBottom = 12f;
            gameCard.Add(_difficultyHint);

            hint = Ui.Text("", 13f, MenuSkin.Muted);
            hint.style.marginTop = 10f;
            hint.style.whiteSpace = WhiteSpace.Normal;
            gameCard.Add(hint);
            _magnateEconomyPreviewButton = MenuSkin.Button(LocalizationService.Language == "en" ? "Try Magnate 2.0 (practice)" : "Попробовать Магнат 2.0 (тестовая партия)", () =>
            {
                OpenMagnatePreviewSlot();
            }, ButtonKind.Secondary, 15f);
            _magnateEconomyPreviewButton.name = "new-game-magnate-economy-preview";
            _magnateEconomyPreviewButton.style.marginTop = 8f;
            _magnateEconomyPreviewButton.tooltip = LocalizationService.Language == "en"
                ? "New economy rules, no statistics or profile rewards." : "Новые экономические правила, без статистики и наград профиля.";
            gameCard.Add(_magnateEconomyPreviewButton);
            cards.Add(gameCard);
            playersCard.name = "new-game-players";
            gameCard.name = "new-game-options";
            MenuViewport.Columns(cards, gameCard, playersCard, InterfaceLayout.NewGameOptionsCardWidth, 540f, 14f);
            content.contentViewport.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                if (!(evt.newRect.height > 0f)) return;
                float height = MenuViewport.PlayerHeight(evt.newRect.height, NewGameCardsHeight);
                playersCard.style.height = height;
                gameCard.style.minHeight = height;
            });

            content.Add(BuildGhostBanner());
            var start = MenuSkin.Button(LocalizationService.Get(saved != null ? "menu.new_game.start_replace" : "menu.new_game.start"), StartGame, ButtonKind.Primary, 22f);
            _launchSummary = Ui.Text("", 15f, Theme.Gold, true);
            _launchSummary.name = "new-game-summary";
            _launchSummary.style.whiteSpace = WhiteSpace.Normal;
            _launchSummary.style.unityTextAlign = TextAnchor.MiddleLeft;
            _launchSummary.style.flexShrink = 0f;
            Ui.Padding(_launchSummary, 5f, 10f);
            Ui.Radius(_launchSummary, 3f);
            var launch = Ui.Row();
            launch.name = "new-game-launch";
            launch.style.backgroundColor = MenuSkin.Surface;
            launch.style.marginTop = 8;
            launch.style.flexShrink = 0;
            launch.style.flexWrap = Wrap.Wrap;
            launch.style.alignItems = Align.Center;
            Ui.Padding(launch, 10, 12);
            var info = Ui.Column();
            info.style.flexGrow = 1;
            info.style.flexBasis = 400;
            info.style.minWidth = 0;
            info.style.marginRight = 10;
            info.Add(_launchSummary);
            _launchSteps = Ui.Column();
            _launchSteps.name = "new-game-learning";
            info.Add(_launchSteps);
            launch.Add(info);
            _launchButton = start;
            _launchCaption = start.text;
            start.name = "new-game-start";
            start.style.flexGrow = 1;
            start.style.flexBasis = 310;
            start.style.maxWidth = Length.Percent(100);
            start.style.marginTop = 3f;
            start.style.minHeight = 54f;
            start.style.flexShrink = 0f;
            start.style.whiteSpace = WhiteSpace.Normal;
            launch.Add(start);
            page.Add(launch);
            return page;
        }

        // Use the existing modal container, so the fixed-height new-game
        // layout is unchanged. Check the active owner again for every action.
        void OpenMagnatePreviewSlot()
        {
            bool en = LocalizationService.Language == "en";
            try
            {
                string owner = MagnatePreviewPersistence.CurrentOwner(true);
                if (!CampaignStorage.ValidOwner(owner))
                    throw new InvalidOperationException("No valid local or Steam profile.");
                string root = Application.persistentDataPath;
                if (!MagnatePreviewPersistence.HasSlot(root, owner))
                {
                    var preview = GameSetup.CreateMagnateEconomyPreview(_setup);
                    if (preview != null) _app.StartGame(preview);
                    return;
                }
                ShowMagnatePreviewSlot(owner);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Magnate preview: " + ex.Message);
                ShowMagnatePreviewMessage(en ? "Cannot open the preview. Check your profile and saved game."
                    : "Не удалось открыть тестовую партию. Проверьте профиль и сохранение.");
            }
        }

        void ShowMagnatePreviewMessage(string message)
        {
            _overlay.Clear();
            var card = MenuSkin.Card(24f);
            card.pickingMode = PickingMode.Position;
            card.style.width = 480f;
            card.style.maxWidth = Length.Percent(95f);
            card.style.backgroundColor = MenuSkin.Surface;
            var text = Ui.Text(message, 16f, Theme.Text);
            text.style.whiteSpace = WhiteSpace.Normal;
            card.Add(text);
            card.Add(MenuSkin.Button(LocalizationService.Language == "en" ? "Close" : "Закрыть",
                () => Ui.Show(_overlay, false), ButtonKind.Secondary, 15f));
            _overlay.Add(card);
            Ui.Show(_overlay, true);
        }

        void ShowMagnatePreviewSlot(string owner, string error = null, bool confirmDiscard = false, bool confirmRecovery = false)
        {
            bool en = LocalizationService.Language == "en";
            _overlay.Clear();
            var card = MenuSkin.Card(24f);
            card.pickingMode = PickingMode.Position;
            card.style.width = 500f;
            card.style.maxWidth = Length.Percent(95f);
            card.style.backgroundColor = MenuSkin.Surface;
            card.Add(Ui.Text(en ? "Magnate 2.0 · saved preview" : "Магнат 2.0 · сохранённая партия", 20f, Theme.Gold, true));
            var note = Ui.Text(error ?? (confirmDiscard
                ? (en ? "Delete the saved preview and its backup? This cannot be undone." : "Удалить тестовую партию и её резервную копию? Это действие необратимо.")
                : confirmRecovery
                ? (en ? "Restore the previous checkpoint? Current progress may be lost; the current file is archived." : "Восстановить предыдущую копию? Текущий прогресс может быть потерян, файл будет архивирован.")
                : (en ? "Continue your saved practice match, recover its backup, or explicitly discard it to start anew."
                    : "Продолжите тестовую партию, восстановите резервную копию или удалите сохранение для новой игры.")),
                14f, MenuSkin.Muted);
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.marginBottom = 12f;
            card.Add(note);
            void AddSlotAction(string caption, string name, ButtonKind kind, Action operation)
            {
                var button = MenuSkin.Button(caption, () =>
                {
                    if (owner != MagnatePreviewPersistence.CurrentOwner())
                    {
                        ShowMagnatePreviewMessage(en ? "Active profile changed." : "Активный профиль изменился.");
                        return;
                    }
                    try { operation(); }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("Magnate preview slot: " + ex.Message);
                        ShowMagnatePreviewSlot(owner, en ? "Operation failed. The saved files were retained."
                            : "Операция не выполнена. Файлы сохранения не удалены.");
                    }
                }, kind, 15f);
                button.name = name;
                button.style.marginBottom = 6f;
                card.Add(button);
            }
            if (confirmDiscard)
                AddSlotAction(en ? "Delete preview" : "Удалить партию", "magnate-preview-confirm-discard", ButtonKind.Secondary, () =>
                {
                    MagnateCheckpointStorage.Discard(Application.persistentDataPath, owner);
                    Ui.Show(_overlay, false);
                    RefreshMagnatePreviewButton();
                });
            else if (confirmRecovery)
                AddSlotAction(en ? "Restore backup" : "Восстановить копию", "magnate-preview-confirm-recovery", ButtonKind.Secondary, () =>
                {
                    MagnatePreviewPersistence.Recover(Application.persistentDataPath, owner);
                    ShowMagnatePreviewSlot(owner, en ? "Backup restored. You may continue." : "Резервная копия восстановлена. Можно продолжить.");
                });
            else
            {
                AddSlotAction(en ? "Continue preview" : "Продолжить Магнат 2.0", "magnate-preview-continue", ButtonKind.Primary,
                    () => _app.ContinueMagnatePreview(owner));
                if (MagnatePreviewPersistence.HasBackup(Application.persistentDataPath, owner))
                    AddSlotAction(en ? "Recover backup" : "Восстановить резервную копию", "magnate-preview-recover", ButtonKind.Secondary,
                        () => ShowMagnatePreviewSlot(owner, confirmRecovery: true));
                AddSlotAction(en ? "Discard saved preview" : "Удалить сохранение", "magnate-preview-discard", ButtonKind.Ghost,
                    () => ShowMagnatePreviewSlot(owner, confirmDiscard: true));
            }
            card.Add(MenuSkin.Button(en ? "Cancel" : "Отмена", () =>
            {
                if (confirmDiscard || confirmRecovery) ShowMagnatePreviewSlot(owner);
                else Ui.Show(_overlay, false);
            }, ButtonKind.Ghost, 14f));
            _overlay.Add(card);
            Ui.Show(_overlay, true);
        }

        void RefreshMagnatePreviewButton()
        {
            if (_magnateEconomyPreviewButton == null) return;
            bool en = LocalizationService.Language == "en";
            bool exists = MagnatePreviewPersistence.HasSlot(Application.persistentDataPath, MagnatePreviewPersistence.CurrentOwner());
            _magnateEconomyPreviewButton.text = exists
                ? (en ? "Continue Magnate 2.0" : "Продолжить Магнат 2.0")
                : (en ? "Try Magnate 2.0 (practice)" : "Попробовать Магнат 2.0 (тестовая партия)");
        }

        VisualElement RecoveryButton()
        {
            var button = MenuSkin.Button(LocalizationService.Get("menu.home.restore"), null, ButtonKind.Secondary, 14f);
            button.name = "home-restore-save";
            button.tooltip = LocalizationService.Get("menu.home.restore_title");
            button.clicked += () => ShowHomeDialog(button, null, true);
            return button;
        }

        VisualElement ContinueCard(SaveFile saved)
        {
            var card = Ui.Row();
            card.style.backgroundColor = new Color(0.25f, 0.21f, 0.13f);
            Ui.Radius(card, 3f);
            Ui.Border(card, 2f, Theme.Gold);
            Ui.Padding(card, 14f, 20f);
            card.style.marginBottom = 14f;

            var texts = Ui.Column();
            texts.style.flexGrow = 1f;
            var heading = Ui.Text(SaveMapTitle(saved.setup) + " · " +
                ModeTabs.Title(saved.setup.cooperative ? GameMode.Coop : GameMode.Classic), 16f, Theme.Gold, true);
            heading.tooltip = LocalizationService.Get("menu.main.legacy.061") + " · " + heading.text;
            heading.style.whiteSpace = WhiteSpace.NoWrap;
            heading.style.overflow = Overflow.Hidden;
            heading.style.textOverflow = TextOverflow.Ellipsis;
            texts.Add(heading);
            texts.style.minWidth = 0f;
            texts.style.flexShrink = 1f;
            texts.style.marginRight = 12f;
            var names = Ui.Text(string.Join(", ", saved.setup.PlayerNames()), 14f, Theme.Text);
            names.style.whiteSpace = WhiteSpace.NoWrap;
            names.style.overflow = Overflow.Hidden;
            names.style.textOverflow = TextOverflow.Ellipsis;
            names.enableRichText = false;
            names.tooltip = names.text;
            texts.Add(names);
            int turn = saved.game != null ? saved.game.turnNumber : 0;
            var when = Ui.Text(LocalizationService.Language == "en"
                ? $"Turn {turn} · {saved.savedAt}" : $"Ход {turn} · {saved.savedAt}", 13f, MenuSkin.Muted);
            when.enableRichText = false;
            when.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(when);
            card.Add(texts);

            var resume = MenuSkin.Button(LocalizationService.Get("menu.main.legacy.062"), () => _app.ContinueGame(saved), ButtonKind.Primary, 18f);
            resume.style.marginRight = 10f;
            card.style.flexWrap = Wrap.Wrap;
            texts.style.flexBasis = 154f;
            card.Add(resume);
            if (SaveSystem.HasBackup) card.Add(RecoveryButton());
            var discard = MenuSkin.Button(LocalizationService.Get("menu.main.legacy.063"), null, ButtonKind.Ghost, 14f);
            discard.name = "home-discard-save";
            discard.clicked += () => ShowHomeDialog(discard, saved);
            card.Add(discard);
            return card;
        }

        static VisualElement SettingRow(string caption)
        {
            var row = Ui.Row();
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginBottom = 10f;
            var label = Ui.Text(caption, 16f);
            label.style.marginRight = 6f;
            label.style.flexGrow = 1f;
            row.Add(label);
            return row;
        }

        void Refresh()
        {
            int humans = _setup.players.Count(p => !p.isBot);
            RefreshGhostBanner();
            _playersList.Clear();
            for (int i = 0; i < _setup.players.Count; i++) _playersList.Add(PlayerRow(i));

            Ui.Show(_addPlayerButton, _setup.players.Count < MaxPlayers);
            Ui.Show(_classicStyleNote, _setup.players.Any(slot => _setup.ShowsClassicBotPersonality(slot)));
            var config = new GameConfig();
            if (_lastCharacterSlot >= 0 && _lastCharacterSlot < _setup.players.Count && _setup.players[_lastCharacterSlot].character > 0)
            {
                var kind = (CharacterKind)_setup.players[_lastCharacterSlot].character;
                _characterHint.text = $"{CharacterLocalization.Title(kind)}: {CharacterLocalization.Ability(kind, config)}";
            }
            else _characterHint.text = LocalizationService.Get("menu.new_game.character_help");
            if (_mapButton != null)
            {
                var map = GameSetup.MapOf(_setup.mapResourcePath);
                _mapButton.text = map.DisplayTitle;
                _mapHint.text = map.DisplayHint;
                _modePicker.Sync();
                var magnateRules = _setup.magnate ? _setup.CreateMagnateConfig() : null;
                if (_setup.magnate)
                {
                    _mapButton.text = LocalizationService.Get("menu.new_game.generated_city");
                    _mapHint.text = LocalizationService.Get("menu.new_game.generated_city_hint");
                }
                _launchSummary.text = string.Join("   ·   ", _modePicker.SelectedTitle, _mapButton.text,
                    string.Format(LocalizationService.Get("menu.new_game.seats_summary"), humans, _setup.players.Count - humans));
                if (magnateRules != null)
                {
                    int rounds = magnateRules.Rounds + (magnateRules.OpeningBuildRound ? 1 : 0);
                    _launchSummary.text += "   ·   " + string.Format(LocalizationService.Get("menu.new_game.total_rounds"), rounds);
                }
                Ui.Show(_modeHint, _setup.magnate);
                _modeHint.text = _setup.magnate
                    ? string.Format(LocalizationService.Get(magnateRules.OpeningBuildRound
                        ? "menu.new_game.magnate_mode_help" : "menu.new_game.magnate_direct_help"), magnateRules.Rounds)
                    : "";
            }
            if (_scenarioButton != null)
            {
                var scenario = (ScenarioKind)Mathf.Clamp(_setup.scenario, 0, Scenarios.All.Count - 1);
                _scenarioButton.text = ScenarioMenuLocalization.Title(scenario);
                if (!_setup.magnate) _launchSummary.text += "   ·   " + _scenarioButton.text;
            }
            int pieces = _setup.CreateConfig().RoadPiecesFor(_setup.players.Count);
            _trainsValue.text = _setup.roadPieces > 0 ? pieces.ToString()
                : string.Format(LocalizationService.Get("menu.diagram.auto"), pieces);
            Ui.SetEnabled(_lessPieces, StepPieces(_setup.roadPieces, -1) != _setup.roadPieces);
            Ui.SetEnabled(_morePieces, StepPieces(_setup.roadPieces, 1) != _setup.roadPieces);
            _hideCardsButton.text = LocalizationService.Get(_setup.hideCardsBetweenTurns ? "common.yes" : "common.no");
            _timerButton.text = TimerTitle(_setup.turnSeconds);

            // В магнате нет сценариев, участков, карт на руке, персонажей и таймера хода — эти строки прячем.
            bool classic = !_setup.magnate;
            // У магната город генерируется заново — выбирать карту не нужно.
            Ui.Show(_mapRow, classic);
            Ui.Show(_mapHint, classic);
            Ui.Show(_cityDiagram, classic);
            if (classic) _cityDiagram.ShowCity(GameSetup.MapOf(_setup.mapResourcePath).Path, _previewMaps);
            Ui.Show(_scenarioRow, classic);
            Ui.Show(_piecesRow, classic);
            Ui.Show(_hideRow, classic);
            Ui.Show(_timerRow, classic);
            Ui.Show(_difficultyRow, !classic || _setup.cooperative);
            Ui.Show(_difficultyHint, !classic);
            Ui.Show(_magnateEconomyPreviewButton, !classic && !_setup.IsCampaign);
            RefreshMagnatePreviewButton();
            var difficulty = (MagnateDifficulty)Mathf.Clamp(_setup.magnateDifficulty, 0, 3);
            if (_difficultyButton != null) _difficultyButton.text = classic && _setup.cooperative
                ? CoopDifficultyText.Title(_setup.coopDifficulty)
                : MagnateTitle(difficulty);
            if (_difficultyHint != null) _difficultyHint.text = MagnateDetails(difficulty);
            if (!classic || _setup.cooperative) _launchSummary.text += "   ·   " + _difficultyButton.text;
            if (classic) _launchSummary.text += "   ·   " + _timerButton.text;
            Ui.Show(_characterHint, classic);

            _hint.text = _setup.magnate
                ? LocalizationService.Get(humans > 1 ? "menu.new_game.magnate_hotseat_help" : "menu.new_game.magnate_solo_help")
                : humans == 0
                ? LocalizationService.Get("menu.new_game.all_bots_hint")
                : humans == 1
                    ? LocalizationService.Get("menu.new_game.solo_hint")
                    : LocalizationService.Get("menu.new_game.hotseat_hint");

            var mode = _modePicker.Selected;
            bool available = ModeAccess.Open(Profiles.Active, mode);
            _launchButton.text = available ? _launchCaption : ModeAccess.Step(Profiles.Active, mode);
            _launchSteps.Clear();
            Ui.Show(_launchSteps, !available);
            if (!available)
            {
                _launchSummary.text = ModeTabs.Title(mode) + "   ·   " +
                    (ModeAccess.Ready(Profiles.Active, mode) ? LearningSteps.Text("ready") : LocalizationService.Get("menu.access.closed"));
                _launchSteps.Add(LearningSteps.Build(Profiles.Active, mode));
                _hint.text = LearningSteps.Text("trainhint");
            }
        }

        ScrollView _playerScroll;

        void FocusSeat(int index, string control)
        {
            var target = _playersList.Q<VisualElement>("seat-" + control + "-" + index);
            if (target == null) return;
            target.schedule.Execute(() =>
            {
                if (_page != Page.NewGame || target.panel == null) return;
                _playerScroll.ScrollTo(target);
                target.Focus();
            });
        }

        VisualElement PlayerRow(int index) => PlayerCard(_setup, index, OpenCharacterPicker, remove =>
        {
            if (remove)
            {
                if (_setup.players.Count <= MinPlayers) return;
                _setup.players.RemoveAt(index);
                if (_lastCharacterSlot == index) _lastCharacterSlot = -1;
                else if (_lastCharacterSlot > index) _lastCharacterSlot--;
            }
            else CycleKind(_setup.players[index]);
            Refresh();
            FocusSeat(Mathf.Min(index, _setup.players.Count - 1), "kind");
        }, PixelCitizen.Selected(Profiles.Active), OpenSeatCitizen);

        void OpenSeatCitizen(Button origin) => OpenCitizenPicker(origin, Page.NewGame);

        void OpenCitizenPicker(Button origin, Page expected)
        {
            var profile = Profiles.Active;
            if (profile == null || !BeginMenuDialog(origin, expected)) return;
            var panel = MenuSkin.Card(18);
            panel.name = expected == Page.Home ? "home-citizens" : "seat-citizens";
            panel.style.width = 530;
            panel.style.maxWidth = Length.Percent(94);
            panel.style.maxHeight = Length.Percent(88);
            panel.style.backgroundColor = MenuSkin.Surface;
            panel.Add(Ui.SectionTitle(LocalizationService.Get("citizen.quick")));
            var note = Ui.Text(LocalizationService.Get("citizen.quick_note"), 14, MenuSkin.Muted);
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.marginBottom = 8;
            var sample = Ui.Row();
            sample.style.alignItems = Align.Center;
            sample.style.flexShrink = 0;
            var figure = new CitizenPortrait(44);
            figure.style.marginRight = 10;
            sample.Add(figure);
            var description = Ui.Column();
            description.style.minWidth = 0;
            description.style.flexShrink = 1;
            var caption = Ui.Text("", 15, Theme.Gold, true);
            caption.style.whiteSpace = WhiteSpace.Normal;
            description.Add(caption);
            description.Add(note);
            sample.Add(description);
            panel.Add(sample);
            var equipped = PixelCitizen.Selected(profile);
            var menuWeather = MenuHighwayOverlay.WeatherFor(_highway.Weather, equipped);
            float replayAt = float.NegativeInfinity;
            void Preview(PixelCitizen item)
            {
                replayAt = float.NegativeInfinity;
                figure.Set(item);
                caption.text = (item == equipped ? "✓ " : "") + item.OutfitLabel;
            }
            Preview(equipped);
            if (!Ui.ReducedMotion)
            {
                float started = Time.unscaledTime;
                string greeting = PixelCitizen.Greeting(profile);
                if (greeting != "off")
                {
                    var replay = MenuSkin.Button(LocalizationService.Get("citizen.greeting." + greeting), () =>
                    {
                        if (!_overlay.Contains(panel) || Profiles.Active != profile || Ui.ReducedMotion) return;
                        replayAt = Time.unscaledTime;
                    }, ButtonKind.Ghost, 13);
                    replay.name = "gamepad-quick-greeting";
                    replay.tooltip = LocalizationService.Get("citizen.gesture_replay");
                    sample.Add(replay);
                }
                figure.schedule.Execute(() =>
                {
                    float elapsed = Time.unscaledTime - replayAt;
                    if (elapsed < PixelCitizen.GreetingDuration) figure.Greet(greeting, elapsed);
                    else figure.Walk(Time.unscaledTime - started);
                }).Every(60);
            }
            var entries = new List<(Button button, PixelCitizen look, int slot, int style)>();
            var filterBar = Ui.Row();
            filterBar.style.flexWrap = Wrap.Wrap;
            filterBar.style.marginBottom = 5;
            panel.Add(filterBar);
            var filters = new List<Button>();
            var empty = Ui.Text("", 14, MenuSkin.Muted);
            empty.style.whiteSpace = WhiteSpace.Normal;
            MenuSearchBar search = null;
            int group = 0;
            string query = "";
            void FilterLooks(string value)
            {
                query = value;
                Preview(equipped);
                var words = MenuSearchBar.Terms(value);
                int hits = 0, total = 0;
                foreach (var entry in entries)
                {
                    if ((group == 3) == (entry.style >= 0)) total++;
                    bool match = QuickMatch(profile, entry.look, entry.slot, group, words, entry.style);
                    Ui.Show(entry.button, match);
                    if (match) hits++;
                }
                for (int i = 0; i < filters.Count; i++)
                    Ui.Border(filters[i], 2, i == group ? Theme.Gold : Color.clear);
                search?.Count(hits, total);
                empty.text = LocalizationService.Get(words.Length > 0 ? "citizen.empty" :
                    group == 2 ? "citizen.preset_none" : "citizen.quick_no_stars");
                Ui.Show(empty, hits == 0);
            }
            ScrollView scroll = null;
            foreach (string key in new[] { "all", "favorites", "presets", "looks" })
            {
                int index = filters.Count;
                var tab = MenuSkin.Button(LocalizationService.Get("citizen." + key), () =>
                {
                    group = index;
                    note.text = LocalizationService.Get(group == 3 ? "citizen.quick_styles" : "citizen.quick_note");
                    note.style.color = MenuSkin.Muted;
                    FilterLooks(query);
                    scroll.scrollOffset = Vector2.zero;
                }, ButtonKind.Secondary, 13);
                tab.name = "gamepad-quick-filter-" + key;
                tab.style.marginRight = 5;
                filters.Add(tab);
                filterBar.Add(tab);
            }
            search = new MenuSearchBar("quick-search", LocalizationService.Get("citizen.quick_search"), "", FilterLooks);
            panel.Add(search);
            panel.Add(empty);
            scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.minHeight = 0;
            scroll.style.flexShrink = 1;
            Ui.StyleScroller(scroll);
            panel.Add(scroll);
            Button selected = null;
            var savedLooks = new HashSet<PixelCitizen>();
            var readyLooks = new HashSet<PixelCitizen>();
            void AddChoice(PixelCitizen item, int slot, int style = -1)
            {
                // A saved outfit may also appear in the independent style collection.
                var shown = style < 0 ? savedLooks : readyLooks;
                if (!shown.Add(item)) return;
                bool active = item == equipped;
                string prefix = style >= 0 ? (PixelCitizen.Looks[style].key == menuWeather
                    ? LocalizationService.Get("citizen.weather.match") + " · " : "") +
                    LocalizationService.Get("citizen.look." + PixelCitizen.Looks[style].key) + " · " :
                    slot >= 0 ? $"#{slot + 1}  " : item.Favorite(profile) ? "★ " : "";
                var option = MenuSkin.Button((active ? "✓ " : "") + prefix + item.OutfitLabel, () =>
                {
                    if (!_homeDialogOpen || !_overlay.Contains(panel) || _page != expected) return;
                    if (profile != Profiles.Active) return;
                    string error = style >= 0 ? ApplyQuickStyle(profile, equipped, style, item)
                        : slot >= 0 ? Profiles.WearCitizenPreset(profile, slot, item)
                        : item.Saved(profile) != item ? LocalizationService.Get("citizen.preset_changed")
                        : Profiles.ChooseCitizen(profile, item.Id, false);
                    if (error != null)
                    {
                        note.text = error;
                        note.style.color = Theme.Gold;
                        return;
                    }
                    var chosen = PixelCitizen.Selected(profile);
                    _highway.Citizen = chosen;
                    if (expected == Page.Home)
                    {
                        RefreshProfileCorner();
                        RefreshNotifications();
                    }
                    else
                    {
                        origin.tooltip = LocalizationService.Get("citizen.quick") + " · " + chosen.Title;
                        origin.Q<CitizenPortrait>().Set(chosen);
                    }
                    CloseHomeDialog(true);
                }, active ? ButtonKind.Primary : ButtonKind.Secondary, 16);
                option.name = style >= 0 ? "seat-style-" + PixelCitizen.Looks[style].key :
                    slot >= 0 ? "seat-preset-" + slot : "seat-look-" + item.Id;
                option.style.flexShrink = 0;
                option.style.height = StyleKeyword.Auto;
                option.style.minHeight = 58;
                option.style.marginBottom = 5;
                option.style.paddingLeft = 54;
                option.style.whiteSpace = WhiteSpace.Normal;
                option.style.unityTextAlign = TextAnchor.MiddleLeft;
                AddSeatPortrait(option, item, 32);
                entries.Add((option, item, slot, style));
                option.RegisterCallback<PointerEnterEvent>(_ => Preview(item));
                option.RegisterCallback<FocusInEvent>(_ =>
                {
                    Preview(item);
                    scroll.ScrollTo(option);
                });
                scroll.Add(option);
                if (active && style < 0) selected = option;
            }
            for (int i = 0; i < PixelCitizen.PresetCount; i++)
            {
                var preset = PixelCitizen.Preset(profile, i);
                if (preset != null) AddChoice(preset, i);
            }
            foreach (var item in PixelCitizen.QuickChoices(profile)) AddChoice(item, -1);
            // The matching seasonal outfit comes first, without changing its catalog index.
            int seasonalIndex = Array.FindIndex(PixelCitizen.Looks, x => x.key == menuWeather);
            if (seasonalIndex >= 0) AddChoice(equipped.TryLook(seasonalIndex), -1, seasonalIndex);
            for (int i = 0; i < PixelCitizen.Looks.Length; i++)
                if (i != seasonalIndex) AddChoice(equipped.TryLook(i), -1, i);
            FilterLooks("");
            if (expected == Page.Home)
            {
                var gallery = MenuSkin.Button(LocalizationService.Get("menu.news.collection"), () =>
                {
                    if (!_homeDialogOpen || !_overlay.Contains(panel) || _page != Page.Home) return;
                    CloseHomeDialog(false);
                    _profile.OpenCitizenGallery();
                    ShowPage(Page.Profile);
                }, ButtonKind.Secondary, 15);
                gallery.name = "gamepad-home-citizen-gallery";
                var links = Ui.Row();
                links.style.flexWrap = Wrap.Wrap;
                links.style.flexShrink = 0;
                gallery.style.flexGrow = 1;
                gallery.style.marginRight = 5;
                gallery.style.whiteSpace = WhiteSpace.Normal;
                links.Add(gallery);
                var street = MenuSkin.Button(LocalizationService.Get("citizen.walk.open"), () =>
                {
                    if (!_homeDialogOpen || !_overlay.Contains(panel) || _page != Page.Home || profile != Profiles.Active) return;
                    CloseHomeDialog(false);
                    _streetFromHome = true;
                    _profile.OpenStreet();
                    ShowPage(Page.Profile);
                }, ButtonKind.Secondary, 15);
                street.name = "gamepad-home-citizen-street";
                street.style.flexGrow = 1;
                street.style.whiteSpace = WhiteSpace.Normal;
                links.Add(street);
                panel.Add(links);
            }
            void Cancel() => CloseHomeDialog(true);
            var back = MenuSkin.Button(LocalizationService.Get("citizen.cancel"), Cancel, ButtonKind.Ghost, 15);
            back.style.flexShrink = 0;
            Ui.MarkBack(back, Cancel);
            panel.Add(back);
            _overlay.Add(panel);
            Ui.Show(_overlay, true);
            panel.schedule.Execute(() =>
            {
                if (_homeDialogOpen && _overlay.Contains(panel)) (selected ?? back).Focus();
            });
        }

        internal static string ApplyQuickStyle(PlayerProfile profile, PixelCitizen equipped, int style,
            PixelCitizen choice, Func<bool> persist = null)
        {
            if (equipped == null || choice == null || style < 0 || style >= PixelCitizen.Looks.Length ||
                !equipped.Available(profile) || PixelCitizen.Selected(profile) != equipped || equipped.TryLook(style) != choice)
                return LocalizationService.Get("citizen.preset_changed");
            return Profiles.ChooseCitizen(profile, choice.Id, false, persist, choice.ColorKey, choice.AccessoryKey);
        }

        internal static bool QuickMatch(PlayerProfile profile, PixelCitizen item, int slot,
            int group, string[] words, int style = -1)
        {
            if (item == null || !item.Available(profile) || !item.GearAvailable(profile)) return false;
            if (group == 3)
                return style >= 0 && style < PixelCitizen.Looks.Length && PixelCitizen.Selected(profile).TryLook(style) == item &&
                    MenuSearchBar.Matches(LocalizationService.Get("citizen.look." + PixelCitizen.Looks[style].key) +
                        " " + item.OutfitLabel + (item.AccessoryKey == "none" ? " " + item.AccessoryTitle : ""), words);
            if (style >= 0) return false;
            if (group == 1 && !item.Favorite(profile)) return false;
            if (group == 2 && slot < 0) return false;
            return MenuSearchBar.Matches(item.OutfitLabel, words);
        }

        static void AddSeatPortrait(Button button, PixelCitizen look, float width)
        {
            var figure = new CitizenPortrait(width);
            figure.Set(look);
            figure.style.position = Position.Absolute;
            figure.style.left = 8;
            figure.style.top = 3;
            button.Add(figure);
        }

        internal static VisualElement PlayerCard(GameSetup setup, int index, Action<int> pick, Action<bool> change,
            PixelCitizen citizen = null, Action<Button> changeCitizen = null)
        {
            var slot = setup.players[index];
            var card = MenuSkin.Card(10f);
            card.name = "seat-card-" + index;
            card.style.flexShrink = 0f;
            card.style.marginBottom = 8f;
            var color = Palette.PlayerColor(index);
            card.style.borderLeftColor = color;
            card.style.borderLeftWidth = 4f;
            var row = Ui.Row();
            row.style.marginBottom = 6f;
            card.Add(row);

            var chip = Ui.Number((index + 1).ToString(), 16f, Theme.Text, true);
            chip.style.width = 30f;
            chip.style.height = 30f;
            chip.style.marginRight = 8f;
            chip.style.unityTextAlign = TextAnchor.MiddleCenter;
            chip.style.backgroundColor = MenuSkin.Surface;
            Ui.Radius(chip, 15f);
            Ui.Border(chip, 2f, color);
            row.Add(chip);
            bool owner = !slot.isBot && Profiles.ProgressSeat(setup) == index;
            if (owner && citizen != null && changeCitizen != null)
            {
                Button choose = null;
                choose = MenuSkin.Button("", () => changeCitizen(choose), ButtonKind.Ghost, 14);
                choose.name = "seat-citizen-" + index;
                choose.tooltip = LocalizationService.Get("citizen.quick") + " · " + citizen.Title;
                choose.style.width = choose.style.height = 36;
                choose.style.minHeight = 36;
                choose.style.flexShrink = 0;
                choose.style.marginRight = 8;
                Ui.Padding(choose, 0, 0);
                var portrait = new CitizenPortrait(32, true);
                portrait.Set(citizen);
                choose.Add(portrait);
                row.Add(choose);
            }
            else if (slot.isBot && !setup.magnate)
            {
                var bot = new CitizenPortrait(36, true) { name = "seat-bot-portrait-" + index };
                bot.Set(PixelCitizen.BotPortrait(index));
                bot.style.marginRight = 8;
                row.Add(bot);
            }

            var field = new TextField { name = "seat-name-" + index };
            field.style.minWidth = 0f;
            field.style.flexBasis = 0f;
            field.style.flexShrink = 1f;
            field.value = slot.name;
            field.maxLength = 16;
            field.style.flexGrow = 1f;
            field.style.fontSize = 16f;
            field.style.color = Theme.Text;
            Ui.Margin(field, 0f);
            field.style.marginRight = 10f;
            // Без темы у поля нет фона — задаём сами.
            var input = field.Q(className: TextField.inputUssClassName) ?? field;
            input.style.backgroundColor = MenuSkin.Inset;
            input.style.color = Theme.Text;
            input.style.minHeight = 38f;
            Ui.Radius(input, 3f);
            Ui.Border(input, 1f, Theme.Line);
            Ui.Padding(input, 6f, 10f);
            GamepadTextEntry.InstallFocusBorder(field, input, Theme.Line);
            field.RegisterValueChangedCallback(e => slot.name = e.newValue);
            row.Add(field);

            var remove = MenuSkin.Button("×", () => change(true), ButtonKind.Ghost, 19f);
            remove.name = "seat-remove-" + index;
            remove.tooltip = LocalizationService.Language == "en" ? "Remove player" : "Убрать игрока";
            remove.style.width = 40f;
            Ui.Padding(remove, 2f, 4f);
            Ui.SetEnabled(remove, setup.players.Count > MinPlayers);
            row.Add(remove);

            if (!slot.isBot)
            {
                bool english = LocalizationService.Language == "en";
                var role = Ui.Text(owner ? (english ? "Main profile" : "Основной профиль")
                    : (english ? "Guest · no progress saved" : "Гость · прогресс не сохраняется"),
                    13f, owner ? Theme.Gold : Theme.Text, true);
                role.name = owner ? "seat-owner" : "seat-guest";
                role.style.marginBottom = 6f;
                card.Add(role);
            }
            var controls = Ui.Row();
            controls.style.flexWrap = Wrap.Wrap;
            controls.style.alignItems = Align.FlexStart;
            card.Add(controls);
            var kind = MenuSkin.Button(KindLabel(slot), () => change(false), ButtonKind.Secondary, 14f);
            kind.name = "seat-kind-" + index;
            kind.style.width = 170f;
            kind.style.whiteSpace = WhiteSpace.Normal;
            kind.style.marginRight = 8f;
            controls.Add(kind);

            if (!setup.magnate)
            {
                var character = MenuSkin.Button(CharacterLabel(slot), () => pick(index), ButtonKind.Secondary, 14f);
                character.name = "seat-character-" + index;
                character.style.flexBasis = 205f;
                character.style.flexGrow = 1f;
                character.style.whiteSpace = WhiteSpace.Normal;
                Ui.Padding(character, 6f, 6f);
                character.style.paddingLeft = 36f;
                var icon = new CharacterIcon(24f, slot.character > 0 ? (CharacterKind)slot.character : CharacterKind.None, color);
                icon.style.position = Position.Absolute;
                icon.style.left = 6f;
                icon.style.top = 6f;
                icon.style.opacity = slot.character > 0 ? 1f : .45f;
                icon.pickingMode = PickingMode.Ignore;
                character.Add(icon);
                controls.Add(character);
            }
            if (setup.ShowsClassicBotPersonality(slot))
                card.Add(CreateClassicBotStyleControl(slot, index));
            return card;
        }

        // A native Button uses the existing keyboard/gamepad submit and focus handling.
        public static VisualElement CreateClassicBotStyleControl(PlayerSlot slot, int index)
        {
            var control = Ui.Column();
            Button styleButton = null;
            Label styleHint = null;
            styleButton = MenuSkin.Button(ClassicBotPersonalityText.Label(slot.EffectiveClassicPersonality), () =>
            {
                slot.classicPersonality = ClassicBotPersonalityText.Next(slot.EffectiveClassicPersonality);
                styleButton.text = ClassicBotPersonalityText.Label(slot.EffectiveClassicPersonality);
                styleButton.tooltip = ClassicBotPersonalityText.Hint(slot.EffectiveClassicPersonality);
                styleHint.text = styleButton.tooltip;
            }, ButtonKind.Secondary, 12f);
            styleButton.name = "gamepad-classic-bot-style-" + index;
            styleButton.style.width = 170f;
            styleButton.style.whiteSpace = WhiteSpace.Normal;
            Ui.Padding(styleButton, 6f, 6f);
            styleButton.style.marginTop = 4f;
            styleButton.tooltip = ClassicBotPersonalityText.Hint(slot.EffectiveClassicPersonality);
            control.Add(styleButton);
            styleHint = Ui.Text(styleButton.tooltip, 11f, MenuSkin.Muted);
            styleHint.style.whiteSpace = WhiteSpace.Normal;
            styleHint.style.maxWidth = Length.Percent(100f);
            styleHint.style.marginTop = 2f;
            control.Add(styleHint);
            return control;
        }

        static string CharacterLabel(PlayerSlot slot) =>
            slot.character == PlayerSlot.DraftCharacter ? LocalizationService.Get("menu.new_game.character_draft")
            : slot.character == PlayerSlot.RandomCharacter ? LocalizationService.Get("menu.new_game.character_random")
            : CharacterLocalization.Title((CharacterKind)slot.character);

        static string KindLabel(PlayerSlot slot) => LocalizationService.Get(!slot.isBot ? "menu.new_game.human" : slot.botLevel == BotLevel.Random ? "menu.new_game.bot_random" : "menu.new_game.bot_smart");

        static void CycleKind(PlayerSlot slot)
        {
            // Человек → умный бот → случайный бот → человек.
            if (!slot.isBot)
            {
                slot.isBot = true;
                slot.botLevel = BotLevel.Smart;
            }
            else if (slot.botLevel == BotLevel.Smart) slot.botLevel = BotLevel.Random;
            else slot.isBot = false;
        }

        void AddPlayer()
        {
            if (_setup.players.Count >= MaxPlayers) return;
            var name = GameSetup.DefaultNames.FirstOrDefault(n => _setup.players.All(p => p.name != n))
                       ?? "Игрок " + (_setup.players.Count + 1);
            _setup.players.Add(new PlayerSlot(name, true, BotLevel.Smart));
            Refresh();
            FocusSeat(_setup.players.Count - 1, "kind");
        }

        UnityEngine.UIElements.Button _scenarioButton;
        UnityEngine.UIElements.Button _mapButton;
        Label _mapHint, _modeHint;
        CityDiagram _cityDiagram;
        Button _lessPieces, _morePieces;

        // Only the five built-in maps are cached. Generated cities never share this data.
        internal sealed class CityDiagram : VisualElement
        {
            readonly VisualElement _canvas;
            readonly Label _caption;
            CityMap _map;
            string _path;

            public CityDiagram()
            {
                pickingMode = PickingMode.Ignore;
                style.flexDirection = FlexDirection.Row;
                style.alignItems = Align.Center;
                style.flexShrink = 0;
                style.marginTop = 6;
                style.marginBottom = 6;
                style.backgroundColor = Theme.PanelGlass;
                Ui.Radius(this, 8);
                _canvas = new VisualElement { pickingMode = PickingMode.Ignore };
                _canvas.style.width = Length.Percent(48);
                _canvas.style.maxWidth = 205;
                _canvas.style.height = 106;
                _canvas.style.overflow = Overflow.Hidden;
                _canvas.generateVisualContent += Draw;
                Add(_canvas);
                _caption = Ui.Text("", 13, Theme.Text);
                _caption.pickingMode = PickingMode.Ignore;
                _caption.style.flexGrow = 1;
                _caption.style.flexShrink = 1;
                _caption.style.flexBasis = 0;
                _caption.style.whiteSpace = WhiteSpace.Normal;
                Ui.Padding(_caption, 6, 8);
                Add(_caption);
            }

            public void ShowCity(string path, IDictionary<string, CityMap> cache)
            {
                if (_path == path) return;
                _path = path;
                if (!cache.TryGetValue(path, out _map))
                {
                    try { _map = CityHighwaysApp.LoadMap(path); }
                    catch (Exception error)
                    {
                        Debug.LogWarning($"Map preview unavailable ({path}): {error.Message}");
                        _map = null;
                    }
                    cache[path] = _map;
                }
                Ui.Show(_canvas, _map != null);
                _caption.text = _map == null ? LocalizationService.Get("menu.diagram.unavailable")
                    : string.Format(LocalizationService.Get("menu.diagram.stats"), _map.Locations.Count,
                        _map.Roads.Count, _map.Roads.Count(r => r.IsBridge), _map.Districts.Count(d => d.IsExpansion));
                _canvas.MarkDirtyRepaint();
            }

            internal static Vector2 Project(float x, float y, float width, float height)
            {
                float scale = Math.Max(0, Math.Min((width - 14) / BoardLayout.WorldWidth,
                    (height - 14) / BoardLayout.WorldDepth));
                return new Vector2(width / 2 + (x - 0.5f) * BoardLayout.WorldWidth * scale,
                    height / 2 + (y - 0.5f) * BoardLayout.WorldDepth * scale);
            }

            void Draw(MeshGenerationContext context)
            {
                var rect = _canvas.contentRect;
                if (_map == null || rect.width <= 14 || rect.height <= 14) return;
                var pen = context.painter2D;
                Vector2 Point(float x, float y) => Project(x, y, rect.width, rect.height);
                pen.lineWidth = 4;
                pen.strokeColor = new Color(0.18f, 0.5f, 0.8f, 0.85f);
                foreach (var river in _map.Rivers)
                {
                    if (river.Count < 2) continue;
                    pen.BeginPath();
                    pen.MoveTo(Point(river[0].X, river[0].Y));
                    for (int i = 1; i < river.Count; i++) pen.LineTo(Point(river[i].X, river[i].Y));
                    pen.Stroke();
                }
                foreach (var road in _map.Roads)
                {
                    var a = _map.GetLocation(road.A);
                    var b = _map.GetLocation(road.B);
                    if (a == null || b == null) continue;
                    pen.strokeColor = road.IsBridge ? Theme.Gold : MenuSkin.Muted;
                    pen.lineWidth = road.IsBridge ? 2 : 1;
                    pen.BeginPath();
                    pen.MoveTo(Point(a.X, a.Y));
                    pen.LineTo(Point(b.X, b.Y));
                    pen.Stroke();
                }
                foreach (var site in _map.Locations)
                {
                    var p = Point(site.X, site.Y);
                    bool expansion = _map.GetDistrict(site.DistrictId)?.IsExpansion == true;
                    pen.fillColor = expansion ? Theme.Gold : Theme.Text;
                    pen.BeginPath();
                    if (expansion)
                    {
                        pen.MoveTo(p + new Vector2(0, -3));
                        pen.LineTo(p + new Vector2(3, 0));
                        pen.LineTo(p + new Vector2(0, 3));
                        pen.LineTo(p + new Vector2(-3, 0));
                    }
                    else
                    {
                        pen.MoveTo(p + new Vector2(-2, -2));
                        pen.LineTo(p + new Vector2(2, -2));
                        pen.LineTo(p + new Vector2(2, 2));
                        pen.LineTo(p + new Vector2(-2, 2));
                    }
                    pen.ClosePath();
                    pen.Fill();
                }
            }
        }

        readonly Dictionary<string, CityMap> _previewMaps = new Dictionary<string, CityMap>();

        static Label Hint()
        {
            var hint = Ui.Text("", 12f, MenuSkin.Muted);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginTop = -4f;
            hint.style.marginBottom = 12f;
            return hint;
        }

        internal static int StepChoice(int current, int count, int step)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            return (Mathf.Clamp(current, 0, count - 1) + count + step % count) % count;
        }

        Button AddChoice(VisualElement row, string key, Action<int> move)
        {
            var group = Ui.Row();
            group.style.flexGrow = 1f;
            group.style.flexBasis = 220f;
            group.style.maxWidth = Length.Percent(100f);
            row.Add(group);
            Button Arrow(int step)
            {
                var arrow = MenuSkin.Button(step < 0 ? "‹" : "›", () => move(step), ButtonKind.Secondary, 20f);
                arrow.name = key + (step < 0 ? "-previous" : "-next");
                bool english = LocalizationService.Language == "en";
                arrow.tooltip = key == "map"
                    ? (step < 0 ? (english ? "Previous map" : "Предыдущая карта") : (english ? "Next map" : "Следующая карта"))
                    : (step < 0 ? (english ? "Previous scenario" : "Предыдущий сценарий") : (english ? "Next scenario" : "Следующий сценарий"));
                arrow.style.width = 36f;
                arrow.style.flexShrink = 0f;
                Ui.Padding(arrow, 4f, 2f);
                return arrow;
            }
            group.Add(Arrow(-1));
            var value = MenuSkin.Button("", () => OpenSetupChoices(key == "map"), ButtonKind.Secondary, 14f);
            value.tooltip = LocalizationService.Get(key == "map" ? "menu.new_game.choose_map" : "menu.new_game.choose_scenario");
            value.name = key + "-value";
            value.style.flexBasis = 0f;
            value.style.flexGrow = 1f;
            value.style.whiteSpace = WhiteSpace.Normal;
            Ui.Margin(value, 3f);
            Ui.Padding(value, 6f, 4f);
            group.Add(value);
            group.Add(Arrow(1));
            return value;
        }

        internal static bool SelectSetupChoice(GameSetup setup, bool map, int index)
        {
            if (setup == null || setup.magnate || index < 0 ||
                index >= (map ? GameSetup.Maps.Length : Scenarios.All.Count)) return false;
            if (map) setup.mapResourcePath = GameSetup.Maps[index].Path;
            else setup.scenario = index;
            return true;
        }

        void OpenSetupChoices(bool map)
        {
            var origin = map ? _mapButton : _scenarioButton;
            if (_setup.magnate) return;
            int count = map ? GameSetup.Maps.Length : Scenarios.All.Count;
            int current = map ? Array.FindIndex(GameSetup.Maps, m => m.Path == GameSetup.MapOf(_setup.mapResourcePath).Path)
                : Mathf.Clamp(_setup.scenario, 0, count - 1);
            var items = new (string title, string description)[count];
            for (int i = 0; i < count; i++)
            {
                var kind = (ScenarioKind)i;
                string title = map ? GameSetup.Maps[i].DisplayTitle : ScenarioMenuLocalization.Title(kind);
                string description = map ? GameSetup.Maps[i].DisplayHint : kind == ScenarioKind.Standard
                    ? ScenarioMenuLocalization.Summary(kind)
                    : string.Join("\n", ScenarioMenuLocalization.Changes(kind).Select(line => "• " + line));
                items[i] = (title, description);
            }
            OpenSetupList(origin, map ? "new-game-maps" : "new-game-scenarios", origin.tooltip, current, items,
                index => SelectSetupChoice(_setup, map, index), map);
        }

        void OpenSetupList(Button origin, string panelName, string caption, int current,
            IReadOnlyList<(string title, string description)> items, Action<int> apply, bool showMaps = false)
        {
            if (!BeginMenuDialog(origin, Page.NewGame)) return;
            int count = items.Count;
            var panel = MenuSkin.Card(18);
            panel.name = panelName;
            panel.style.width = 660;
            panel.style.maxWidth = Length.Percent(94);
            panel.style.maxHeight = Length.Percent(88);
            panel.style.backgroundColor = MenuSkin.Surface;
            panel.Add(Ui.SectionTitle(caption));
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.minHeight = 0;
            scroll.style.flexShrink = 1;
            Ui.StyleScroller(scroll);
            panel.Add(scroll);
            Button selected = null;
            for (int i = 0; i < count; i++)
            {
                int index = i;
                bool active = current == i;
                var (title, description) = items[i];
                var option = MenuSkin.Button("", () =>
                {
                    if (!_homeDialogOpen || !_overlay.Contains(panel) || _page != Page.NewGame) return;
                    if (index != current)
                    {
                        apply(index);
                        Refresh();
                    }
                    CloseHomeDialog(true);
                }, active ? ButtonKind.Primary : ButtonKind.Secondary, 15);
                option.name = panel.name + "-" + i;
                option.style.flexDirection = FlexDirection.Column;
                option.style.alignItems = Align.Stretch;
                option.style.flexShrink = 0;
                option.style.height = StyleKeyword.Auto;
                option.style.marginBottom = 6;
                Ui.Padding(option, 10, 12);
                var heading = Ui.Text((active ? "✓ " : "") + title, 17, Theme.Text, true);
                var detail = Ui.Text(description, 14, active ? Theme.Text : MenuSkin.Muted);
                heading.style.whiteSpace = detail.style.whiteSpace = WhiteSpace.Normal;
                heading.style.unityTextAlign = detail.style.unityTextAlign = TextAnchor.MiddleLeft;
                heading.pickingMode = detail.pickingMode = PickingMode.Ignore;
                detail.style.marginTop = 4;
                option.Add(heading);
                option.Add(detail);
                if (showMaps)
                {
                    var diagram = new CityDiagram();
                    diagram.ShowCity(GameSetup.Maps[i].Path, _previewMaps);
                    option.Add(diagram);
                }
                option.RegisterCallback<FocusInEvent>(_ => scroll.ScrollTo(option));
                scroll.Add(option);
                if (active) selected = option;
            }
            void Cancel() => CloseHomeDialog(true);
            var back = MenuSkin.Button(LocalizationService.Get("menu.main.legacy.001"), Cancel, ButtonKind.Ghost, 15);
            back.style.flexShrink = 0;
            Ui.MarkBack(back, Cancel);
            panel.Add(back);
            _overlay.Add(panel);
            Ui.Show(_overlay, true);
            panel.schedule.Execute(() =>
            {
                if (_homeDialogOpen && _overlay.Contains(panel)) (selected ?? back).Focus();
            });
        }

        void ChangeMap(int step)
        {
            if (_setup.magnate) return; // в магнате город генерируется сам
            int index = System.Array.FindIndex(GameSetup.Maps, m => m.Path == GameSetup.MapOf(_setup.mapResourcePath).Path);
            SelectSetupChoice(_setup, true, StepChoice(index, GameSetup.Maps.Length, step));
            Refresh();
        }

        void ChangeScenario(int step)
        {
            if (_setup.magnate) return;
            SelectSetupChoice(_setup, false, StepChoice(_setup.scenario, Scenarios.All.Count, step));
            Refresh();
        }

        internal static int StepPieces(int value, int step)
        {
            int index = Array.IndexOf(PieceOptions, value);
            if (index < 0) return 0;
            return PieceOptions[Math.Max(0, Math.Min(index + step, PieceOptions.Length - 1))];
        }

        void ChangePieces(int step)
        {
            _setup.roadPieces = StepPieces(_setup.roadPieces, step);
            Refresh();
        }

        internal static string TimerTitle(int seconds) => seconds > 0
            ? $"{seconds / 60}:{seconds % 60:00}" : LocalizationService.Get("menu.new_game.no_timer");

        void OpenTimerChoices()
        {
            if (_setup.magnate) return;
            var options = GameSetup.TurnTimerOptions;
            var items = options.Select(seconds => (TimerTitle(seconds), seconds == 0
                ? LocalizationService.Get("menu.new_game.unlimited")
                : string.Format(LocalizationService.Get("menu.new_game.seconds"), seconds))).ToArray();
            OpenSetupList(_timerButton, "new-game-timers", LocalizationService.Get("menu.new_game.turn_timer"),
                Array.IndexOf(options, _setup.turnSeconds), items, i => _setup.turnSeconds = options[i]);
        }

        static string MagnateTitle(MagnateDifficulty difficulty) => LocalizationService.Language == "en"
            ? difficulty.ToString() : MagnateConfig.Title(difficulty);

        internal static string MagnateDetails(MagnateDifficulty difficulty)
        {
            var rules = MagnateConfig.For(difficulty);
            return string.Format(LocalizationService.Get("menu.new_game.magnate_rules"),
                rules.StartBuildPoints, rules.BuildPointsPerRound, rules.MaxBuildPoints,
                (int)Math.Round(rules.RewardMultiplier * 100), (int)Math.Round(rules.EventChance * 100), rules.JamPenalty);
        }

        internal static string CoopDetails(int difficulty, int players)
        {
            var rules = CooperativeDifficulty.Apply(new GameConfig(), CooperativeDifficulty.Normalize(difficulty));
            return string.Format(LocalizationService.Get("menu.new_game.coop_rules"),
                rules.CoopOrdersToWin(players), rules.CoopCrisisStart, rules.CoopCrisisMax,
                rules.CoopOrderRoundsFor(5, players));
        }

        void OpenDifficultyChoices()
        {
            bool coop = _setup.cooperative && !_setup.magnate;
            if (!coop && !_setup.magnate) return;
            var levels = coop
                ? new[] { (int)CoopDifficultyKind.Easy, (int)CoopDifficultyKind.Normal, (int)CoopDifficultyKind.Hard }
                : new[] { 0, 1, 2, 3 };
            int current = coop ? (int)CooperativeDifficulty.Normalize(_setup.coopDifficulty)
                : Mathf.Clamp(_setup.magnateDifficulty, 0, 3);
            var items = levels.Select(level => coop
                ? (CoopDifficultyText.Title(level), CoopDetails(level, _setup.players.Count))
                : (MagnateTitle((MagnateDifficulty)level), MagnateDetails((MagnateDifficulty)level))).ToArray();
            OpenSetupList(_difficultyButton, "new-game-difficulties", LocalizationService.Get("menu.new_game.difficulty"),
                Array.IndexOf(levels, current), items, i =>
                {
                    if (coop) _setup.coopDifficulty = levels[i];
                    else _setup.magnateDifficulty = levels[i];
                    _setup.Save();
                });
        }

        void ToggleHideCards()
        {
            _setup.hideCardsBetweenTurns = !_setup.hideCardsBetweenTurns;
            Refresh();
        }

        internal void ShowRequirements(GameMode mode)
        {
            ShowPage(Page.Tutorial);
            _lessons.Select(mode);
            if (!ModeAccess.Ready(Profiles.Active, mode))
                ShowPlayerBook(PlayerBookView.LessonPage(mode));
        }

        void StartGame()
        {
            if (_page == Page.NewGame && !ModeAccess.Open(Profiles.Active, _setup.Mode))
            {
                TrainOrStudy(_setup.Mode);
                return;
            }
            _app.StartGame(_setup);
        }
    }
}
