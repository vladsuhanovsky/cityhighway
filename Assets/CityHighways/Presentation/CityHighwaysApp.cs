using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections;
using System.IO;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Точка входа ViaTopia на UI Toolkit: главное меню → партия → итоги.
    /// Весь интерфейс собирается кодом, поэтому достаточно повесить компонент
    /// на пустой объект в сцене и нажать Play.
    /// </summary>
    public sealed partial class CityHighwaysApp : MonoBehaviour
    {
        [Tooltip("Необязательно. Panel Settings с темой (Assets → Create → UI Toolkit → Panel Settings Asset). " +
                 "Если пусто, настройки создаются кодом.")]
        [SerializeField] PanelSettings panelSettings;

        [Tooltip("Необязательно. Шрифт с кириллицей; если пусто, берётся встроенный.")]
        [SerializeField] Font font;

        public Tweener Tweener { get; } = new Tweener();
        public SoundBank Sound { get; private set; }
        public MusicBank Music { get; private set; }
        public DisplaySettings Display { get; private set; }

        VisualElement _root;
        GameView _game;
        /// <summary>Партия «Логистического магната» (вместо _game).</summary>
        MagnateView _magnate;
        internal readonly PlayerBookSession BookSession = new PlayerBookSession();
        MainMenuView _menu;

        /// <summary>Текущая сетевая сессия (лобби или партия); null — сети нет.</summary>
        public NetSession Net { get; private set; }
        internal OnlineMatchReturn Interrupted { get; private set; }

        OnlineReturnShelf _returnShelf;
        internal OnlineReturnShelf ReturnShelf => _returnShelf ??= new OnlineReturnShelf(
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            new WindowsReconnectStore(),
#else
            null,
#endif
            ReconnectCredentials);

        internal OnlineMatchReturn FindReturn()
        {
            if (Interrupted != null && !Interrupted.Restored && Interrupted.Target.Current) return Interrupted;
            Interrupted = ReturnShelf.Load(Profiles.Active, OnlineMatchReturn.Route.CurrentAccount());
            return Interrupted;
        }

        internal void ForgetMatch(OnlineMatchReturn offer)
        {
            if (offer == null || !ReferenceEquals(offer, Interrupted)) return;
            ReturnShelf.Remove(offer.Target.Owner, offer.Target.Account);
            Interrupted = null;
        }

        internal bool CanStepAway(ClientSession client) =>
            _root != null && _game != null && Net == client && client != null &&
            _returnShelf != null && _returnShelf.CanStepAway(client, Profiles.Active, OnlineMatchReturn.Route.CurrentAccount()) &&
            ModeAccess.Open(Profiles.Active, client.Game.IsCooperative ? GameMode.Coop : GameMode.Classic);

        internal bool StepAway(ClientSession client)
        {
            if (!CanStepAway(client)) return false;
            var offer = ReturnShelf.StepAway(client, Profiles.Active, OnlineMatchReturn.Route.CurrentAccount(),
                _game.OnlineSeconds, Time.realtimeSinceStartupAsDouble);
            if (offer == null) return false;
            Interrupted = offer;
            // StepAway has already detached the card. ShowMenu now closes the
            // transport normally, so the host can hand this seat to the bot.
            ShowMenu();
            _menu?.OpenPage("online");
            return true;
        }

        internal void ReturnFromTable(OnlineMatchReturn offer)
        {
            if (offer == null || Interrupted != offer || !offer.CanReturn || Net == null || !Net.IsClosed) return;
            ShowMenu();
            _menu?.ReturnToMatch(offer);
        }
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        public ReconnectCredentialCache ReconnectCredentials { get; } = new ReconnectCredentialCache(new WindowsReconnectStore());
#else
        public ReconnectCredentialCache ReconnectCredentials { get; } = new ReconnectCredentialCache();
#endif

        void Awake()
        {
            if (!GameIdentity.Ready)
            {
                enabled = false;
                Debug.LogError("ViaTopia: несогласованная сборка стенда. Установите оба файла из одного комплекта и настройте проект перед запуском.");
                return;
            }
            LegacyPreferences.ImportOnce();
        }

        IEnumerator Start()
        {
            // Настройки из инспектора копируем, чтобы не менять ассет в редакторе (тема ниже — объект времени выполнения).
            var settings = panelSettings != null ? Instantiate(panelSettings) : CreatePanelSettings();
            if (settings.themeStyleSheet == null) settings.themeStyleSheet = LoadTheme();

            // UIDocument создаём на выключенном объекте: при включении он сразу построит корень с нашими настройками.
            var uiObject = new GameObject("ViaTopia UI");
            uiObject.SetActive(false);
            uiObject.transform.SetParent(transform, false);
            var document = uiObject.AddComponent<UIDocument>();
            document.panelSettings = settings;
            uiObject.SetActive(true);

            // Обычно корень готов сразу; на всякий случай ждём кадр-другой.
            for (int frame = 0; frame < 3 && document.rootVisualElement == null; frame++) yield return null;
            _root = document.rootVisualElement;
            if (_root == null)
            {
                Debug.LogError("UIDocument не создал интерфейс. Назначьте Panel Settings в инспекторе CityHighwaysApp.");
                yield break;
            }
            _root.style.flexGrow = 1f;
            _root.style.backgroundColor = Theme.Background;
            // Свой шрифт из инспектора, иначе Golos Text из Resources, иначе встроенный.
            var usedFont = font != null ? font : Fonts.Regular != null ? Fonts.Regular : LoadBuiltinFont();
            if (usedFont != null) _root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(usedFont));

#if CITY_HIGHWAYS_STANDALONE_SMOKE
            Display = new DisplaySettings { fullscreen = false, width = 1280, height = 800, city3DQuality = 1, volume = 0f };
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
#else
            Display = DisplaySettings.Load();
#endif
            DisplaySettings.Active = Display;
            DisplaySettings.Panel = settings;
            Display.Apply();

            var audio = gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            Sound = new SoundBank(audio);
            // Independent source: looping music never interrupts one-shot SFX.
            Music = new MusicBank(gameObject.AddComponent<AudioSource>());
            Ui.ButtonClicked = () => { if (Display.uiSounds) Sound.Play(Sfx.Click, 0.6f); };
            Ui.Hovered = () => { if (Display.uiSounds) Sound.Play(Sfx.Tick, 0.3f); };
            Ui.Changed = () => { if (Display.uiSounds) Sound.Play(Sfx.Tick, 0.55f); };

            Replays.Play = replay => ShowReplay(replay);
            SteamAchievementSync.Reset();
            ShowMenu();

#if CITY_HIGHWAYS_STANDALONE_SMOKE
            yield return RunStandaloneSmoke();
#else
            // Steam: приглашение друга (оверлей) или запуск игры с +connect_lobby.
            var steam = NetPlatforms.Steam;
            if (steam != null && steam.Available)
            {
                steam.JoinRequested += OnSteamJoinRequested;
                ulong pending = steam.TakePendingJoin();
                if (pending != 0) OnSteamJoinRequested(pending);
            }
#endif
        }

        void OnSteamJoinRequested(ulong lobby)
        {
            if (_game != null || _magnate != null || _loading != null) return; // посреди партии и загрузки приглашения не принимаем
            if (_menu == null || _tickRaid != null) ShowMenu();
            _menu?.JoinSteamLobby(lobby);
        }

        readonly SocialCloud.LiveTable _liveTable = new SocialCloud.LiveTable();

        void Update()
        {
            if (Music != null && Display != null)
                Music.Sync(MusicSoundscape.ShouldPlay(Display.musicEnabled,
                    Sound != null && Sound.Enabled, Display.musicVolume), Display.musicVolume);
            NetPlatforms.Steam?.Poll();
            CloudProfiles.Tick();
            // Publish only profile achievements belonging to this Steam ID,
            // including past local/cloud unlocks after login or reconnect.
            SteamAchievementSync.Tick();
            Net?.Poll();
            if (Net is ClientSession client && !client.IsClosed && client.InGame)
                _returnShelf?.Update(client, _game?.OnlineSeconds ?? 0, Time.realtimeSinceStartupAsDouble);
            Tweener.Tick(Time.deltaTime);
            if (_loading != null &&
                (UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                 UnityEngine.InputSystem.Gamepad.current?.buttonEast.wasPressedThisFrame == true) &&
                _loading.TryBack()) return;
            _game?.Tick(Time.deltaTime);
            _magnate?.Tick(Time.deltaTime);
            // A replay Back action can synchronously construct the menu. Do not
            // deliver the same B/Escape press to that newly opened page.
            if (_tickRaid != null) _tickRaid();
            else if (_replay != null) _replay.Tick(Time.deltaTime);
            else _menu?.Tick(Time.unscaledDeltaTime);
            SocialCloud.Tick();
            _liveTable.Tick(_game != null && _loading == null ? Net : null);
        }

        void OnApplicationQuit()
        {
            _magnate?.SavePreviewOnSuspend();
            if (Net is ClientSession client && client.InGame && !client.IsClosed)
            {
                _returnShelf?.Update(client, _game?.OnlineSeconds ?? 0, Time.realtimeSinceStartupAsDouble, true);
                _returnShelf?.End(true);
            }
        }
        void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            _magnate?.SavePreviewOnSuspend();
            if (Net is ClientSession client && client.InGame && !client.IsClosed)
                _returnShelf?.Update(client, _game?.OnlineSeconds ?? 0, Time.realtimeSinceStartupAsDouble, true);
        }

        void OnDestroy()
        {
            // Domain reload may be disabled in the Unity Editor. Never retain
            // the previous session's Steam profile or publisher references.
            SteamAchievementSync.Reset();
            Music?.Dispose();
            Sound?.Dispose();
            _game?.Release3D();
            _magnate?.Release3D();
            _magnate = null;
            CloseNet();
            NetPlatforms.Steam?.Shutdown();
        }

        /// <summary>Под интерфейсом рисуется 3D-сцена: корень прозрачный, иначе — сплошной фон.</summary>
        public void SetSceneBehind(bool on)
        {
            if (_root != null) _root.style.backgroundColor = on ? Color.clear : Theme.Background;
        }

        public void ShowMenu() => OpenMenu(null);

        bool RequireMode(GameMode mode)
        {
            if (ModeAccess.Open(Profiles.Active, mode)) return true;
            _menu?.ShowRequirements(mode);
            return false;
        }

        internal static void FinishTraining(GameSetup setup, bool won)
        {
            var owner = setup.trainingOwner;
            if (owner != null && ReferenceEquals(owner, Profiles.Active) && setup.TrainingMode is GameMode mode &&
                ModeAccess.Finish(owner, mode, won)) Profiles.TrySaveLocal();
        }

        internal void AddTrainingActions(VisualElement buttons, GameMode mode)
        {
            bool english = LocalizationService.Language == "en";
            buttons.style.flexWrap = Wrap.Wrap;
            bool unlocked = ModeAccess.Open(Profiles.Active, mode);
            var configure = Ui.Button(LocalizationService.Get(unlocked ? "menu.access.play" : "menu.access.retry"),
                () =>
                {
                    if (unlocked) OpenMenu(mode);
                    else { ShowMenu(); _menu?.ShowRequirements(mode); }
                }, ButtonKind.Primary, 16f);
            configure.name = "gamepad-training-new-game";
            configure.style.marginRight = 10f;
            buttons.Add(configure);
            var replay = Ui.Button(english ? "Repeat training" : "Повторить обучение",
                () => StartTraining(mode), ButtonKind.Secondary, 16f);
            replay.name = "gamepad-training-replay";
            replay.style.marginRight = 10f;
            buttons.Add(replay);
        }

        void OpenMenu(GameMode? afterTraining)
        {
            if (_root == null) return;
            CloseNet();
            Tweener.Clear();
            _game?.Release3D();
            _magnate?.Release3D();
            _magnate = null;
            _game = null;
            _loading = null;
            _replay = null;
            _tickRaid = null;
            _root.Clear();
            var setup = GameSetup.Load();
            Sound.Enabled = setup.sound;
            if (afterTraining.HasValue) setup.SelectMode(afterTraining.Value);
            _menu = new MainMenuView(this, setup);
            _root.Add(_menu.Root);
            if (afterTraining.HasValue) _menu.OpenPage("NewGame");
        }

        ReplayView _replay;
        Action _tickRaid;

        /// <summary>
        /// Открыть повтор партии (из «Счётчика партий», рекордов друзей или клуба). «Назад» возвращает на страницу
        /// меню, откуда повтор открыли.
        /// </summary>
        public void ShowReplay(ReplayFile replay)
        {
            if (_root == null || replay == null || _tickRaid != null || _replay != null || _game != null || _magnate != null || _loading != null) return;
            string page = _menu?.CurrentPageName ?? "home";
            Tweener.Clear();
            _root.Clear();
            _menu = null;
            _replay = new ReplayView(this, replay, () =>
            {
                ShowMenu();
                _menu?.OpenPage(page);
            });
            _root.Add(_replay.Root);
        }

        // Keep this menu alive and subscribed while the recording is on top. Recreating it
        // loses record filters, unsaved game options, the selected opponent and scroll state.
        internal void ShowRecordReplay(Ghost ghost, Button origin)
        {
            var menu = _menu;
            if (menu == null || _tickRaid != null || _replay != null || _game != null || _magnate != null || _loading != null ||
                ghost?.Replay == null || !ghost.SessionCurrent || !menu.Root.Contains(origin)) return;
            var profile = Profiles.Active;
            int generation = SocialCloud.CurrentAccountGeneration;
            string initialPage = menu.CurrentPageName;
            string id = origin.name;
            var scroll = origin.GetFirstAncestorOfType<ScrollView>();
            Vector2 offset = scroll?.scrollOffset ?? Vector2.zero;
            ReplayView view = null;
            bool SameOwner() => ReferenceEquals(profile, Profiles.Active) &&
                generation == SocialCloud.CurrentAccountGeneration && ghost.SessionCurrent;
            bool Active() => _replay == view && view != null && view.Root.panel != null;
            void Return(bool learn)
            {
                if (!Active()) return;
                if (!SameOwner() || menu.Root.parent != _root)
                {
                    ShowMenu();
                    return;
                }
                _replay = null;
                view.Root.RemoveFromHierarchy();
                _menu = menu;
                Ui.Show(menu.Root, true);
                menu.Root.SetEnabled(true);
                if (learn)
                {
                    menu.LearnRecordMode(ghost.IsCoop ? GameMode.Coop : GameMode.Classic);
                    return;
                }
                menu.Root.schedule.Execute(() =>
                {
                    if (_menu != menu || menu.CurrentPageName != initialPage || !SameOwner()) return;
                    if (scroll != null && menu.Root.Contains(scroll)) scroll.scrollOffset = offset;
                    // Club polling may have replaced the old button while the replay was open.
                    var target = menu.Root.Contains(origin) ? origin : menu.Root.Q<Button>(id);
                    if (UiGamepadFocus.IsEligible(target, menu.Root))
                    {
                        target.Focus();
                        target.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(target);
                    }
                    else UiGamepadFocus.EnsureFocus(menu.Root);
                });
            }
            void Launch()
            {
                if (!Active()) return;
                if (!SameOwner()) { ShowMenu(); return; }
                if (!ModeAccess.Open(profile, ghost.IsCoop ? GameMode.Coop : GameMode.Classic))
                {
                    Return(true);
                    return;
                }
                LaunchVerifiedRaid(ghost, view.Review);
            }
            view = new ReplayView(this, ghost.Replay, () => Return(false), ghost, Launch, () => Return(true), SameOwner);
            menu.Root.SetEnabled(false);
            Ui.Show(menu.Root, false);
            _menu = null;
            _replay = view;
            _root.Add(view.Root);
        }

        /// <summary>Начать сетевую сессию (лобби); прежняя закрывается.</summary>
        public void OpenNet(NetSession session)
        {
            CloseNet();
            Net = session;
        }

        public void CloseNet()
        {
            if (Net == null) return;
            var session = Net;
            _returnShelf?.End(false); // explicit exit from a live table
            Net = null;
            try
            {
                session.Dispose();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Сеть закрылась с ошибкой: " + e.Message);
            }
        }

        /// <summary>Сетевая партия началась: настройки берутся из мест лобби, сессия остаётся открытой.</summary>
        public void StartOnlineGame() => StartOnlineGame(null, null);

        internal void StartOnlineGame(OnlineMatchReturn.Route route, OnlineMatchReturn returning,
            Func<bool> commitSeat = null)
        {
            if (Net == null || Net.Game == null) return;
            var mode = Net.Game.Config.Cooperative ? GameMode.Coop : GameMode.Classic;
            if (!ModeAccess.Open(Profiles.Active, mode))
            {
                // Started is raised inside the transport poll. Only close this specific session.
                var session = Net;
                Tweener.After(0.01f, () =>
                {
                    if (Net != session) return;
                    ShowMenu();
                    _menu?.ShowRequirements(mode);
                });
                return;
            }
            float played = returning?.Played ?? 0f;
            Interrupted = null;
            if (Net is ClientSession client && route != null)
            {
                // Declined starts (including a locked mode) must not replace the old seat.
                bool saved = commitSeat?.Invoke() == true;
                ReturnShelf.Begin(route, client, played, Time.realtimeSinceStartupAsDouble, saved);
                client.Closed += _ =>
                {
                    if (Net != client) return;
                    float seconds = _game?.OnlineSeconds ?? played;
                    ReturnShelf.Update(client, seconds, Time.realtimeSinceStartupAsDouble, true);
                    var deadline = ReturnShelf.VerifiedDeadline(Profiles.Active);
                    if (route.Current) Interrupted = OnlineMatchReturn.Capture(route, client, seconds,
                        sessionOnly: !deadline.HasValue, restartUntil: deadline);
                    ReturnShelf.End(Interrupted != null && deadline.HasValue);
                };
            }
            else ReturnShelf.Remove(CampaignStorage.Owner(Profiles.Active), OnlineMatchReturn.Route.CurrentAccount());
            var local = GameSetup.Load();
            var setup = new GameSetup
            {
                sound = local.sound,
                hideCardsBetweenTurns = false,
                turnSeconds = Net.TurnSeconds,
                mapResourcePath = Net.MapPath,
                magnate = false,
                cooperative = Net.Game.Config.Cooperative,
                coopDifficulty = Net.Game.Config.CoopDifficulty,
                scenario = Net.Game.Config.Scenario
            };
            foreach (var seat in Net.Seats)
                setup.players.Add(new PlayerSlot(seat.name, seat.isBot, seat.botLevel == 1 ? BotLevel.Random : BotLevel.Smart));
            Sound.Enabled = setup.sound;
            Tweener.Clear();
            _root.Clear();
            _menu = null;
            _game?.Release3D();
            _game = null;
            _magnate?.Release3D();
            _magnate = null;
            var net = Net;
            LaunchGameView(setup, net, LoadingFor(net.Game.Config.Cooperative), net.Game.Map.Name, view => view.StartOnline(returning));
        }

        /// <summary>Открытый экран загрузки (пока он есть, партия ещё не началась).</summary>
        LoadingScreen _loading;

        /// <summary>
        /// Рейд на рекорд призрака: те же карта, правила, зерно колоды и компании, что в его партии; вы садитесь на его
        /// место, остальные места — умные боты. Настройки «Новой игры» не меняются.
        /// </summary>
        public void StartRaid(Ghost ghost)
        {
            var menu = _menu;
            if (menu == null || _tickRaid != null || _replay != null || _game != null || _magnate != null ||
                _loading != null || RecordRaid.Check(ghost) != RecordRaid.Issue.None) return;
            if (!RequireMode(ghost.IsCoop ? GameMode.Coop : GameMode.Classic)) return;
            var owner = Profiles.Active;
            int generation = SocialCloud.CurrentAccountGeneration;
            var origin = menu.Root.panel?.focusController?.focusedElement as Button;
            CityMap map;
            try { map = LoadMap(ghost.Replay.mapPath); }
            catch (Exception) { map = null; }
            var review = new ReplayReview(ghost.Replay, map);
            var shade = Ui.Column();
            shade.name = "raid-preparation";
            Ui.Fill(shade);
            shade.style.alignItems = Align.Center;
            shade.style.justifyContent = Justify.Center;
            shade.style.backgroundColor = Theme.Shade;
            var card = MenuSkin.Card(20);
            card.style.width = 380;
            card.style.maxWidth = Length.Percent(95);
            bool english = LocalizationService.Language == "en";
            card.Add(Ui.Text(english ? "Record raid" : "Рейд на рекорд", 20, Theme.Gold, true));
            var status = Ui.Text(review.Status, 16, Theme.Text, false);
            status.style.whiteSpace = WhiteSpace.Normal;
            status.style.marginTop = status.style.marginBottom = 12;
            card.Add(status);
            var back = MenuSkin.Button(english ? "Cancel" : "Отмена", Cancel, ButtonKind.Ghost, 16);
            back.name = "gamepad-raid-cancel";
            back.style.minHeight = 38;
            card.Add(back);
            shade.Add(card);
            menu.Root.SetEnabled(false);
            _root.Add(shade);
            back.Focus();
            bool rejected = false;
            _tickRaid = CheckMoves;

            void Cancel()
            {
                if (shade.parent != _root || _menu != menu) return;
                _tickRaid = null;
                shade.RemoveFromHierarchy();
                menu.Root.SetEnabled(true);
                if (origin != null && UiGamepadFocus.IsEligible(origin, menu.Root)) origin.Focus();
                else UiGamepadFocus.EnsureFocus(menu.Root);
            }

            void CheckMoves()
            {
                if (shade.parent != _root || _menu != menu) { _tickRaid = null; return; }
                if (!ReferenceEquals(owner, Profiles.Active) || generation != SocialCloud.CurrentAccountGeneration ||
                    !ghost.SessionCurrent) { ShowMenu(); return; }
                if (UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                    UnityEngine.InputSystem.Gamepad.current?.buttonEast.wasPressedThisFrame == true)
                {
                    Cancel();
                    return;
                }
                if (rejected) return;
                review.Advance();
                status.text = review.Status;
                if (!review.Done) return;
                if (review.CanLaunch(ghost.Replay) && RecordRaid.Check(ghost) == RecordRaid.Issue.None)
                {
                    Cancel();
                    LaunchVerifiedRaid(ghost, review);
                    return;
                }
                rejected = true;
                if (review.State == ReplayReview.Result.Complete) status.text = RecordRaid.Message(RecordRaid.Issue.Record);
                back.text = english ? "Back" : "Назад";
            }
        }

        void LaunchVerifiedRaid(Ghost ghost, ReplayReview review)
        {
            var replay = ghost.Replay;
            if (_game != null || _magnate != null || _loading != null || !review.CanLaunch(replay) ||
                RecordRaid.Check(ghost) != RecordRaid.Issue.None) return;
            if (!RequireMode(replay.IsCoop ? GameMode.Coop : GameMode.Classic)) return;
            ghost.ScoreByRound = review.Timeline();
            var setup = RecordRaid.Setup(replay, Profiles.Active?.name ?? "Игрок", GameSetup.Load());
            Tweener.Clear();
            _game?.Release3D();
            _game = null;
            _magnate?.Release3D();
            _magnate = null;
            _replay = null;
            LaunchGameView(setup, null, LoadingFor(replay.IsCoop, "Рейд на рекорд"), replay.map, view =>
            {
                view.SetGhost(ghost);
                view.StartRaid(replay.start);
            });
        }

        /// <summary>Экран загрузки по режиму: кооператив — свой фон и советы, иначе соревнование.</summary>
        static LoadingScreen LoadingFor(bool cooperative, string title = null) =>
            cooperative ? LoadingScreen.Cooperative() : LoadingScreen.Competition(title ?? "Соревнование");

        /// <summary>Название карты для подписи экрана загрузки (не загрузилась — без подписи, ошибку покажет партия).</summary>
        static string MapNameOf(string resourcePath)
        {
            try
            {
                return LoadMap(resourcePath)?.Name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Соревнование и кооператив (новая, продолженная, сетевая партия, обучение) — через экран загрузки:
        /// интерфейс, раздача, 3D-город — по шагу за кадр; первый ход начинается, когда экран убран.
        /// </summary>
        void LaunchGameView(GameSetup setup, NetSession net, LoadingScreen loading, string mapName, Action<GameView> start)
        {
            _root.Clear();
            _menu = null;
            _loading = loading;
            _root.Add(loading.Root);
            int people = setup.players.Count;
            if (!string.IsNullOrEmpty(mapName))
                loading.SetSubtitle(LocalizationService.Language == "en" ? $"Map: {CityMapText.Name(mapName)} · {people} companies" : $"Карта «{mapName}» · {people} {Plural(people, "компания", "компании", "компаний")}");
            GameView view = null;
            var steps = new List<(string, Action)>
            {
                (LocalizationService.Language == "en" ? "Laying out the map and rules…" : "Раскладываем карту и правила…", () =>
                {
                    view = net != null ? new GameView(this, setup, net) : new GameView(this, setup);
                    view.DeferStart = true;
                    _root.Insert(0, view.Root);
                }),
                (LocalizationService.Language == "en" ? "Shuffling decks and dealing contracts…" : "Тасуем колоды, раздаём контракты и ресурсы…", () => start(view)),
                (LocalizationService.Language == "en" ? "Building houses, roads and traffic…" : "Поднимаем дома, прокладываем улицы, запускаем машины…", () => view.Build3D()),
            };
            loading.Run(this, steps, () =>
            {
                if (_loading != loading) return;
                _loading = null;
                _game = view;
                loading.Root.RemoveFromHierarchy();
                view.ReleaseStart();
            }, () =>
            {
                _loading = null;
                view?.Release3D();
                ShowMenu();
            });
        }

        static string Plural(int n, string one, string few, string many)
        {
            int mod10 = n % 10, mod100 = n % 100;
            if (mod10 == 1 && mod100 != 11) return one;
            if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return few;
            return many;
        }

        public void ShowCampaignMission(string id, string owner)
        {
            ShowCampaign();
            _menu?.OpenResultBriefing(id, owner);
        }

        public void ShowCampaign()
        {
            ShowMenu();
            _menu?.OpenPage("campaign");
        }

        public void StartGame(GameSetup setup)
        {
            if (setup == null || _loading != null) return;
            if (setup.TrainingMode is GameMode lesson)
            {
                if (!ModeAccess.Ready(Profiles.Active, lesson))
                {
                    _menu?.ShowRequirements(lesson);
                    return;
                }
                setup.trainingOwner = Profiles.Active;
            }
            else if (!RequireMode(setup.Mode)) return;
            if (setup.daily != null && !setup.daily.CanStart(setup, CampaignStorage.Owner(Profiles.Active))) return;
            if (setup.IsCampaign && !CampaignStorage.CanEnter(setup)) return;
            if (setup.tutorial)
            {
                LaunchClassicTraining(setup);
                return;
            }
            if (setup.magnate)
            {
                StartMagnate(setup, requestedSeed: null, recordResults: !setup.practice);
                return;
            }
            if (!setup.IsCampaign && setup.daily == null)
                setup.mapResourcePath = GameSetup.NewGameMap(setup.mapResourcePath);
            if (!setup.practice && !setup.IsCampaign) setup.Save();
            Sound.Enabled = setup.sound;
            CloseNet();
            Tweener.Clear();
            _root.Clear();
            _menu = null;
            _game?.Release3D();
            _game = null;
            _magnate?.Release3D();
            _magnate = null;
            LaunchGameView(setup, null, LoadingFor(setup.cooperative), MapNameOf(setup.mapResourcePath), view => view.StartNewGame());
        }

        /// <summary>
        /// «Логистический магнат»: экран загрузки, город генерируется заново (каждый раз новое зерно),
        /// создаётся партия и экран, строится 3D-город — по шагу за кадр, чтобы полоса загрузки двигалась.
        /// </summary>
        /// <summary>
        /// Город для магната с проверкой при запуске: места не в реке, дороги без моста не идут по воде, мосты
        /// пересекают реку (CityGenerator.CheckWater — по тем же сглаженным руслам, что рисует 3D). Если что-то не так —
        /// берём другой город, о каждом отбракованном пишем в консоль.
        /// </summary>
        static GeneratedCity GenerateCheckedCity(int seed)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                var city = CityGenerator.Generate(seed + attempt * 104729);
                var issues = CityGenerator.CheckWater(city.Map);
                if (issues.Count == 0) return city;
                Debug.LogWarning($"Город {city.Map.Name} (seed {city.Seed}) отбракован проверкой воды:\n" + string.Join("\n", issues));
            }
            throw new InvalidOperationException("Не удалось сгенерировать город без ошибок на воде.");
        }

        public void StartMagnate(GameSetup setup) => StartGame(setup);

        internal void ContinueMagnatePreview(string owner)
        {
            if (_root == null || _game != null || _magnate != null || _loading != null ||
                owner != MagnatePreviewPersistence.CurrentOwner())
                throw new InvalidOperationException("The active profile or session changed.");
            if (!RequireMode(GameMode.Magnate)) return;
            var loaded = MagnatePreviewPersistence.Read(GameIdentity.DataPath, owner);
            if (loaded == null) throw new InvalidDataException("No saved preview.");
            var setup = MagnatePreviewPersistence.RestoreSetup(loaded, GameSetup.Load());
            StartMagnate(setup, null, false, loaded, owner);
        }

        void StartMagnate(GameSetup setup, int? requestedSeed, bool recordResults,
            MagnateLoadedSession resumed = null, string previewOwner = null)
        {
            if (setup.IsMagnateEconomyPreview)
            {
                recordResults = false;
                previewOwner = previewOwner ?? MagnatePreviewPersistence.CurrentOwner(true);
                if (!CampaignStorage.ValidOwner(previewOwner) ||
                    previewOwner != MagnatePreviewPersistence.CurrentOwner())
                    throw new InvalidOperationException("A local or Steam profile is required for the preview.");
                if (resumed == null && MagnatePreviewPersistence.HasSlot(GameIdentity.DataPath, previewOwner))
                    throw new InvalidOperationException("Continue or discard the saved preview first.");
            }
            if (!setup.practice) setup.Save();
            Sound.Enabled = setup.sound;
            CloseNet();
            Tweener.Clear();
            _root.Clear();
            _menu = null;
            _game?.Release3D();
            _game = null;
            _magnate?.Release3D();
            _magnate = null;

            var loading = LoadingScreen.Magnate();
            _loading = loading;
            _root.Add(loading.Root);
            int seed = requestedSeed ?? (Environment.TickCount & 0x7FFFFFFF);
            var names = setup.players.Select(p => p.name).ToList();
            var bots = setup.players.Select(p => p.isBot).ToList();
            GeneratedCity city = null;
            LogisticsGame game = null;
            MagnateView view = null;
            var steps = new List<(string, Action)>
            {
                (LocalizationService.Language == "en" ? "Laying out rivers and districts…" : "Прокладываем реки и намечаем кварталы…", () =>
                {
                    city = resumed != null ? resumed.Game.City :
                        setup.magnateTutorialMap ? CityGenerator.GenerateTutorial() : GenerateCheckedCity(seed);
                    loading.SetCity(city.Map.Name);
                }),
                (LocalizationService.Language == "en" ? "Placing airports, stations and ports…" : "Расставляем аэропорты, вокзалы и порты…", () =>
                {
                    var config = setup.CreateMagnateConfig();
                    game = resumed != null ? resumed.Game :
                        new LogisticsGame(city, names, bots, seed, config, recordCommands: setup.IsMagnateEconomyPreview);
                }),
                (LocalizationService.Language == "en" ? "Drawing the map and roads…" : "Рисуем карту и дороги…", () =>
                {
                    view = new MagnateView(this, setup, game, recordResults, previewOwner, resumed);
                    _root.Insert(0, view.Root);
                    view.Begin();
                }),
                (LocalizationService.Language == "en" ? "Building houses, planting trees and filling rivers…" : "Поднимаем дома, сажаем деревья, наполняем реки…", () => view.Setup3D()),
            };
            loading.Run(this, steps, () =>
            {
                if (_loading != loading) { view?.Release3D(); return; }
                _loading = null;
                if (setup.IsMagnateEconomyPreview && previewOwner != MagnatePreviewPersistence.CurrentOwner())
                {
                    view?.Release3D();
                    ShowMenu();
                    return;
                }
                _magnate = view;
                loading.Root.RemoveFromHierarchy();
                view.EnablePreviewCheckpointing();
            }, () =>
            {
                if (_loading != loading) { view?.Release3D(); return; }
                _loading = null;
                view?.Release3D();
                ShowMenu();
            });
        }

        /// <summary>Обучающая партия: настройки и сохранение игрока не трогает.</summary>
        public void StartTutorial() => StartTraining(GameMode.Classic);

        public void StartTraining(GameMode mode) =>
            StartGame(GameSetup.CreateTraining(mode, GameSetup.Load(), Profiles.Active?.name));

        void LaunchClassicTraining(GameSetup setup)
        {
            Sound.Enabled = setup.sound;
            CloseNet();
            Tweener.Clear();
            _root.Clear();
            _menu = null;
            _game?.Release3D();
            _game = null;
            _magnate?.Release3D();
            _magnate = null;
            LaunchGameView(setup, null, LoadingFor(false, "Обучение"), MapNameOf(setup.mapResourcePath), view => view.StartNewGame());
        }

        public void ContinueGame(SaveFile file)
        {
            if (file?.setup == null || (file.setup.IsCampaign && (!CampaignMenuPolicy.MatchesMission(file) || !CampaignStorage.CanEnter(file.setup)))) return;
            if (!RequireMode(file.setup.Mode)) return;
            Sound.Enabled = file.setup.sound;
            CloseNet();
            Tweener.Clear();
            _root.Clear();
            _menu = null;
            _game?.Release3D();
            _game = null;
            _magnate?.Release3D();
            _magnate = null;
            LaunchGameView(file.setup, null, LoadingFor(file.setup.cooperative), MapNameOf(file.setup.mapResourcePath), view => view.ContinueGame(file));
        }

        /// <summary>Загружает карту города из Resources (путь без расширения, например "CityHighways/Maps/moscow").</summary>
        public static CityMap LoadMap(string resourcePath)
        {
            var asset = Resources.Load<TextAsset>(resourcePath);
            if (asset == null) throw new FileNotFoundException($"Не найден файл карты Resources/{resourcePath}.json");
            return JsonUtility.FromJson<CityMapDto>(asset.text).ToMap();
        }

        static PanelSettings CreatePanelSettings()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = "ViaTopia Panel Settings";
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 1f; // подстраиваемся по высоте: интерфейс одинаков на 16:9 и 16:10
            settings.themeStyleSheet = LoadTheme();
            return settings;
        }

        /// <summary>
        /// Тема панели. Весь интерфейс оформлен прямо в коде и рассчитан на «чистую» тему без стандартных стилей
        /// Unity, поэтому по умолчанию берётся пустая тема: так пропадает предупреждение «No Theme Style Sheet set
        /// to PanelSettings», а вид остаётся прежним. Если положить свою тему в
        /// Resources/CityHighways/UI/CityHighwaysTheme.tss, возьмётся она.
        /// </summary>
        static ThemeStyleSheet LoadTheme()
        {
            var theme = Resources.Load<ThemeStyleSheet>("CityHighways/UI/CityHighwaysTheme");
            if (theme != null) return theme;
            theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            theme.name = "ViaTopia Theme";
            theme.hideFlags = HideFlags.DontSave;
            return theme;
        }

        static Font LoadBuiltinFont()
        {
            // В Unity 2022.2+ встроенный шрифт называется LegacyRuntime.ttf, раньше — Arial.ttf.
            foreach (var name in new[] { "LegacyRuntime.ttf", "Arial.ttf" })
            {
                try
                {
                    var builtin = Resources.GetBuiltinResource<Font>(name);
                    if (builtin != null) return builtin;
                }
                catch
                {
                    // пробуем следующее имя
                }
            }
            return null;
        }
    }
}
