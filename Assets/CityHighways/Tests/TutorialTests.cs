using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    /// <summary>Обучающая партия: карта центра, упрощённые правила, партия доигрывается.</summary>
    public class TutorialTests
    {
        [TestCase(GameMode.Classic)]
        [TestCase(GameMode.Coop)]
        [TestCase(GameMode.Magnate)]
        public void TrainingUsesBoundLearnerAppearanceWithoutUnlockingFleetOrCheckpoint(GameMode mode)
        {
            var learner = new PlayerProfile { name = "City Planner Long Name 123456", pixelCitizen = "student" };
            var book = new ProfileBook { active = learner.name };
            book.profiles.Add(learner);
            var setup = GameSetup.CreateTraining(mode, GameSetup.CreateDefault(), learner.name);
            ProfileAppearance Look(int seat = 0, bool online = false, bool bot = false) =>
                ConstructionFleetPolicy.ResolveWalker(book, setup, seat, setup.players[seat].name, online, bot);

            Assert.IsNull(Look());
            setup.trainingOwner = learner;
            Assert.AreEqual("student", Look().Citizen.Id);
            var displayName = setup.PlayerNames()[0];
            Assert.AreNotEqual(learner.name, displayName);
            Assert.AreEqual("student", ConstructionFleetPolicy.ResolveWalker(
                book, setup, 0, displayName, false, false).Citizen.Id);
            learner.pixelCitizen = "courier";
            Assert.AreEqual("courier", Look().Citizen.Id);
            Assert.IsNull(Look(1));
            Assert.IsNull(Look(online: true));
            Assert.IsNull(Look(bot: true));
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 0, "Other", false, false));
            Assert.IsNull(ConstructionFleetPolicy.Resolve(book, setup, 0, learner.name, false, Resource.Steel));
            Assert.IsFalse(SaveSystem.AllowsCheckpoint(setup));
            setup.trainingOwner = new PlayerProfile { name = learner.name };
            Assert.IsNull(Look());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FirstRoadAdviceFollowsTurnAndPayment(bool en)
        {
            string Hint(bool mine, GamePhase phase, string resource, int have, bool ready) =>
                TutorialCoach.RoadAdvice(en, mine, phase, resource, 3, have, ready);
            var action = GamePhase.AwaitingAction;
            StringAssert.Contains(en ? "Mentor" : "наставника", Hint(false, action, null, 0, false));
            StringAssert.Contains(en ? "second card" : "вторую карту",
                Hint(true, GamePhase.DrawingSecondCard, null, 0, false));
            StringAssert.Contains(en ? "choosing contracts" : "выбор контрактов",
                Hint(true, GamePhase.ChoosingContracts, null, 0, false));
            StringAssert.DoesNotContain(en ? "blue" : "голуб", Hint(true, action, null, 0, false).ToLowerInvariant());
            string draw = Hint(true, action, "X", 1, false);
            StringAssert.Contains(en ? "1/3" : "1 из 3", draw);
            StringAssert.Contains(en ? "Draw two" : "Возьмите две", draw);
            string build = Hint(true, action, "X", 5, true);
            StringAssert.Contains(en ? "3/3" : "3 из 3", build);
            StringAssert.Contains(en ? "Click" : "Нажмите", build);
        }

        [TestCase(true, 1, 2, 2)]
        [TestCase(false, 2, 3, 5)]
        public void MagnateApproachOnlyCountsWhenTravelling(bool here, int approach, int loaded, int total)
        {
            Assert.AreEqual(total, MagnateLesson.DeliveryRounds(here, approach, loaded));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MagnateLessonSeparatesEstimateAndCompanyResult(bool en)
        {
            string profit = MagnateLesson.Estimate(en, 12, 2, 3, 1);
            StringAssert.Contains("≈ 6 ", profit);
            StringAssert.Contains(en ? "Jams" : "Пробки", profit);
            string loss = MagnateLesson.Estimate(en, 4, 2, 3, 1);
            StringAssert.Contains("≈ -2 ", loss);
            StringAssert.Contains(en ? "Compare" : "Сравните", loss);
            StringAssert.Contains(en ? "Compare" : "Сравните", MagnateLesson.Estimate(en, 6, 2, 3, 1));
            string travel = MagnateLesson.RoundSummary(en, -3, 0, 2, 1);
            StringAssert.Contains("-3 ", travel);
            StringAssert.Contains(en ? "destination" : "при доставке", travel);
            string done = MagnateLesson.RoundSummary(en, 7, 1, 2, 0);
            StringAssert.Contains("+7 ", done);
            StringAssert.DoesNotContain(en ? "destination" : "при доставке", done);
        }

        [TestCase(GameMode.Classic)]
        [TestCase(GameMode.Coop)]
        [TestCase(GameMode.Magnate)]
        public void TrainingExitSelectsOnlyModeOnOrdinarySetup(GameMode mode)
        {
            var ordinary = GameSetup.CreateDefault();
            ordinary.sound = false;
            ordinary.turnSeconds = 45;
            ordinary.mapResourcePath = "ordinary-map";
            ordinary.SelectMode(mode == GameMode.Magnate ? GameMode.Coop : GameMode.Magnate);
            var players = ordinary.players;
            var lesson = GameSetup.CreateTraining(mode, ordinary, "Learner");
            lesson.forceMagnateTutorial = false;
            Assert.AreEqual(mode, lesson.TrainingMode);
            ordinary.SelectMode(lesson.TrainingMode.Value);
            Assert.AreEqual(mode == GameMode.Coop, ordinary.cooperative);
            Assert.AreEqual(mode == GameMode.Magnate, ordinary.magnate);
            Assert.AreSame(players, ordinary.players);
            Assert.AreEqual("ordinary-map", ordinary.mapResourcePath);
            Assert.AreEqual(45, ordinary.turnSeconds);
            Assert.IsFalse(ordinary.sound);
            Assert.IsNull(ordinary.TrainingMode);
            Assert.IsFalse(ordinary.practice || ordinary.tutorial || ordinary.magnateTutorialMap);
            Assert.IsFalse(SaveSystem.AllowsCheckpoint(lesson));
        }

        [TestCase(0)]
        [TestCase(3)]
        public void FirstRunLaterDefersOnlyUntilRestart(int page)
        {
            var session = new PlayerBookSession();
            var owner = new PlayerProfile();
            Assert.IsTrue(session.ShouldOffer(owner, false));
            session.Dismiss(owner, owner, page, () => throw new System.Exception("Unexpected profile write"));
            Assert.AreEqual(0, owner.playerBookVersion);
            Assert.IsFalse(session.ShouldOffer(owner, false));
            Assert.IsTrue(new PlayerBookSession().ShouldOffer(owner, false));
            Assert.IsTrue(session.ShouldOffer(new PlayerProfile(), false));
            session.Dismiss(owner, owner, PlayerBookView.PageCount - 1, () => true);
            Assert.IsFalse(new PlayerBookSession().ShouldOffer(owner, false));
        }

        [Test]
        public void MenuViewportKeepsNavigationOutsideScrollableOptions()
        {
            var page = new UnityEngine.UIElements.VisualElement();
            var back = new UnityEngine.UIElements.Button();
            var start = new UnityEngine.UIElements.Button();
            page.Add(back);
            var scroll = MainMenuView.AddMenuViewport(page, "new-game-scroll");
            var option = new UnityEngine.UIElements.Button();
            scroll.Add(option);
            page.Add(start);
            Assert.AreEqual(0f, scroll.style.minHeight.value.value);
            Assert.AreEqual(1f, scroll.style.flexGrow.value);
            Assert.AreEqual(UnityEngine.UIElements.ScrollerVisibility.Auto, scroll.verticalScrollerVisibility);
            Assert.IsTrue(GamepadScrollFocus.ContainsContentTarget(scroll, option));
            Assert.IsFalse(GamepadScrollFocus.ContainsContentTarget(scroll, back));
            Assert.IsFalse(GamepadScrollFocus.ContainsContentTarget(scroll, start));
        }

        [Test]
        public void FirstRunFailedSaveRetriesNextLaunchAndProtectsOtherOwner()
        {
            var owner = new PlayerProfile();
            var session = new PlayerBookSession();
            int writes = 0;
            int last = PlayerBookView.PageCount - 1;
            session.Dismiss(owner, new PlayerProfile(), last, () => ++writes > 0);
            Assert.IsTrue(session.ShouldOffer(owner, false));
            Assert.AreEqual(0, writes);
            session.Dismiss(owner, owner, last, () => ++writes > 1);
            Assert.IsFalse(session.ShouldOffer(owner, false));
            Assert.AreEqual(0, owner.playerBookVersion);
            var next = new PlayerBookSession();
            Assert.IsTrue(next.ShouldOffer(owner, false));
            next.Dismiss(owner, owner, last, () => ++writes > 1);
            Assert.AreEqual(PlayerBookView.Version, owner.playerBookVersion);
            Assert.AreEqual(2, writes);
        }

        [TestCase(GameMode.Classic)]
        [TestCase(GameMode.Coop)]
        [TestCase(GameMode.Magnate)]
        public void FirstRunLessonToOrdinaryGame(GameMode mode)
        {
            var owner = new PlayerProfile();
            var session = new PlayerBookSession();
            var ordinary = GameSetup.CreateDefault();
            Assert.IsTrue(session.ShouldOffer(owner, false));
            session.Dismiss(owner, owner, PlayerBookView.PageCount - 1, () => true);
            Assert.IsFalse(owner.coopTrainingCompleted);
            var lesson = GameSetup.CreateTraining(mode, ordinary, "Learner");
            Assert.IsFalse(SaveSystem.AllowsCheckpoint(lesson));
            ordinary.SelectMode(lesson.TrainingMode.Value);
            Assert.AreEqual(mode == GameMode.Coop, ordinary.cooperative);
            Assert.AreEqual(mode == GameMode.Magnate, ordinary.magnate);
            Assert.IsNull(ordinary.TrainingMode);
            Assert.IsFalse(new PlayerBookSession().ShouldOffer(owner, false));
        }

        [Test]
        public void FirstRunBookRestoresMenuAndDoesNotDuplicateOverlay()
        {
            var root = new UnityEngine.UIElements.VisualElement();
            var menu = new UnityEngine.UIElements.VisualElement();
            var hidden = new UnityEngine.UIElements.VisualElement();
            menu.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            hidden.style.display = UnityEngine.UIElements.DisplayStyle.None;
            hidden.SetEnabled(false);
            root.Add(menu);
            root.Add(hidden);
            var owner = new PlayerProfile();
            var book = new PlayerBookPage(root, () => { }, _ => { });
            Assert.IsTrue(book.TryOpenFirstRun(owner));
            Assert.AreEqual(0, book.CurrentPage);
            Assert.IsFalse(book.TryOpenFirstRun(owner));
            Assert.AreEqual(3, root.childCount);
            Assert.IsFalse(menu.enabledSelf);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, menu.style.display.value);
            book.Close();
            Assert.AreEqual(2, root.childCount);
            Assert.IsTrue(menu.enabledSelf);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, menu.style.display.value);
            Assert.IsFalse(hidden.enabledSelf);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, hidden.style.display.value);
            Assert.IsTrue(PlayerBookView.NeedsIntroduction(owner));
        }

        [Test]
        public void OrdinaryPracticeAndPreviewDoNotShowTrainingExit()
        {
            var setup = GameSetup.CreateDefault();
            Assert.IsNull(GameSetup.CreateCoopPractice(setup, "Player").TrainingMode);
            var preview = GameSetup.CreateMagnatePractice(setup, "Player");
            preview.magnateTutorialMap = false;
            preview.forceMagnateTutorial = false;
            preview.magnateEconomyPreview = true;
            Assert.IsTrue(preview.IsMagnateEconomyPreview);
            Assert.IsNull(preview.TrainingMode);
        }

        [Test]
        public void CoachPrioritizesDeadlineAndKeepsPanelOrderForTies()
        {
            var later = new CityOrder(new Contract("a", "x", "y", 1), 3);
            var urgent = new CityOrder(new Contract("b", "y", "z", 1), 1);
            var tied = new CityOrder(new Contract("c", "x", "z", 1), 1);
            Assert.IsNull(CoopTrainingCoach.NextOrder(new CityOrder[0]));
            Assert.AreSame(urgent, CoopTrainingCoach.NextOrder(new[] { later, urgent, tied }));
            Assert.AreSame(later, CoopTrainingCoach.NextOrder(new[] { later }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TeamAdviceTracksActivePlayerDeadlineAndPayment(bool en)
        {
            string Hint(bool mine, GamePhase phase, bool ready, int rounds) =>
                CoopTrainingCoach.TeamHint(en, mine, phase, "X — Y", rounds, ready, rounds == 1);
            var action = GamePhase.AwaitingAction;
            string now = Hint(true, action, true, 1);
            StringAssert.Contains("X — Y", now);
            StringAssert.Contains(en ? "Last round" : "Последний круг", now);
            StringAssert.Contains(en ? "Crisis" : "кризис", now);
            StringAssert.Contains(en ? "Build" : "Постройте", now);
            string later = Hint(true, action, false, 3);
            StringAssert.Contains(en ? "collect cards" : "Соберите карты", later);
            StringAssert.Contains("3", later);
            StringAssert.DoesNotContain(en ? "Crisis" : "кризис", later);
            StringAssert.Contains(en ? "allies" : "союзниками", Hint(false, action, true, 1));
            StringAssert.Contains(en ? "second card" : "вторую карту",
                Hint(true, GamePhase.DrawingSecondCard, true, 1));
            Assert.IsNull(Hint(true, GamePhase.ChoosingContracts, true, 1));
            Assert.IsNull(CoopTrainingCoach.TeamHint(en, true, action, null, 0, false, false));
        }

        [Test]
        public void BookLesson_ClassicFindsValidAndThenFreeRoute()
        {
            var lesson = new BookLesson(GameMode.Classic);
            Assert.AreEqual(-1, lesson.BestRoute);
            Assert.IsTrue(lesson.EditRoad(1));
            Assert.AreEqual(BookLesson.Upper, lesson.BestRoute);
            Assert.AreEqual(new GameConfig().TollPerRoad, lesson.RouteToll(lesson.BestRoute));
            Assert.IsTrue(lesson.Complete);
            lesson.Reset(1);
            Assert.IsFalse(lesson.Complete);
            lesson.EditRoad(3);
            lesson.EditRoad(4);
            Assert.AreEqual(BookLesson.Lower, lesson.BestRoute);
            Assert.AreEqual(0, lesson.RouteToll(lesson.BestRoute));
            Assert.IsTrue(lesson.Complete);
            lesson.EditRoad(4); // lower becomes a rival road
            Assert.IsFalse(lesson.Complete);
        }

        [Test]
        public void BookLesson_CoopNeedsAllyAndExpiryRaisesCrisis()
        {
            var lesson = new BookLesson(GameMode.Coop);
            Assert.IsFalse(lesson.AllyTurn());
            Assert.IsTrue(lesson.EditRoad(3));
            Assert.IsFalse(lesson.EditRoad(4));
            int initial = lesson.Crisis;
            Assert.IsTrue(lesson.AllyTurn());
            Assert.IsTrue(lesson.OrderDone);
            Assert.Less(lesson.Crisis, initial);
            Assert.IsFalse(lesson.AllyTurn());
            lesson.Reset(1);
            Assert.IsTrue(lesson.WaitRound());
            Assert.IsFalse(lesson.Failed);
            Assert.IsTrue(lesson.WaitRound());
            Assert.IsTrue(lesson.Failed);
            Assert.AreEqual(lesson.CrisisMax, lesson.Crisis);
            Assert.IsFalse(lesson.EditRoad(3));
            lesson.Reset(1);
            Assert.IsTrue(lesson.EditRoad(3));
            Assert.IsTrue(lesson.WaitRound());
            Assert.IsTrue(lesson.AllyTurn());
            Assert.IsTrue(lesson.Complete);
        }

        [Test]
        public void BookLesson_MagnateDispatchAndRouteComparison()
        {
            var lesson = new BookLesson(GameMode.Magnate);
            Assert.IsFalse(lesson.Dispatch());
            lesson.EditRoad(3);
            lesson.EditRoad(4);
            Assert.IsTrue(lesson.Dispatch());
            Assert.IsFalse(lesson.Dispatch());
            lesson.AdvanceTravel(.5f);
            Assert.IsTrue(lesson.Driving);
            Assert.IsFalse(lesson.Delivered);
            lesson.AdvanceTravel(.5f);
            Assert.IsTrue(lesson.Delivered);
            Assert.IsFalse(lesson.Dispatch());
            lesson.Reset(1);
            Assert.Less(lesson.RouteSegments(BookLesson.Upper), lesson.RouteSegments(BookLesson.Lower));
            Assert.Less(lesson.RouteRounds(BookLesson.Upper), lesson.RouteRounds(BookLesson.Lower));
            Assert.Greater(lesson.RouteToll(BookLesson.Upper), lesson.RouteToll(BookLesson.Lower));
            Assert.IsTrue(lesson.SelectRoute(BookLesson.Lower));
            Assert.AreEqual(0, lesson.RouteToll(lesson.SelectedRoute));
            Assert.IsTrue(lesson.Dispatch());
            Assert.IsFalse(lesson.SelectRoute(BookLesson.Upper));
            lesson.Reset(0);
            Assert.IsFalse(lesson.Driving || lesson.Delivered);
            Assert.AreEqual(0f, lesson.Travel);
        }

        [TestCase(GameMode.Classic)]
        [TestCase(GameMode.Coop)]
        [TestCase(GameMode.Magnate)]
        public void TrainingRoute_CreatesOnlyIntendedPractice(GameMode mode)
        {
            var stored = GameSetup.CreateDefault();
            stored.sound = false;
            string original = UnityEngine.JsonUtility.ToJson(stored);
            var setup = GameSetup.CreateTraining(mode, stored, "Learner");
            Assert.AreEqual("Learner", setup.players[0].name);
            Assert.IsFalse(setup.sound);
            Assert.IsFalse(SaveSystem.AllowsCheckpoint(setup));
            Assert.AreEqual(mode == GameMode.Magnate, setup.magnate);
            Assert.AreEqual(mode == GameMode.Classic, setup.tutorial);
            Assert.AreEqual(mode == GameMode.Coop, setup.IsCoopTraining);
            Assert.AreEqual(mode == GameMode.Coop, setup.cooperative);
            Assert.AreEqual(original, UnityEngine.JsonUtility.ToJson(stored));
            if (mode == GameMode.Magnate)
                Assert.IsTrue(setup.magnateTutorialMap && setup.forceMagnateTutorial);
            else
                Assert.IsNotEmpty(CityHighwaysApp.LoadMap(setup.mapResourcePath).Locations);
        }

        [Test]
        public void PlayerBook_FirstRunSuppressedAfterTrainingOrAcknowledgement()
        {
            var profile = new PlayerProfile();
            Assert.IsTrue(PlayerBookView.NeedsFirstRun(profile, false));
            Assert.IsFalse(PlayerBookView.NeedsFirstRun(profile, true));
            profile.coopTrainingCompleted = true;
            Assert.IsFalse(PlayerBookView.NeedsFirstRun(profile, false));
            profile.coopTrainingCompleted = false;
            PlayerBookView.Acknowledge(profile);
            Assert.IsFalse(PlayerBookView.NeedsFirstRun(profile, false));
        }

        [TestCase(GameMode.Classic, "classic")]
        [TestCase(GameMode.Coop, "coop")]
        [TestCase(GameMode.Magnate, "magnate")]
        public void InGameRules_LockToOneMode(GameMode mode, string key)
        {
            var config = mode == GameMode.Coop ? new GameConfig().MakeCooperative() : new GameConfig();
            var page = MenuRulesPage.BuildForGame(config, () => { }, mode);
            Assert.AreEqual("rules-page-" + key, page.name);
            Assert.IsNull(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.VisualElement>(page, "rules-mode-tabs"));
            var menu = MenuRulesPage.Build(new GameConfig(), () => { });
            Assert.IsNotNull(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.VisualElement>(menu, "rules-mode-tabs"));
        }

        [Test]
        public void PlayerBook_FailedPersistenceDoesNotAcknowledgeProfile()
        {
            var profile = new PlayerProfile();
            Assert.IsFalse(PlayerBookView.TryAcknowledge(profile, () => false));
            Assert.IsTrue(PlayerBookView.NeedsIntroduction(profile));
            Assert.IsTrue(PlayerBookView.TryAcknowledge(profile, () => true));
            Assert.IsFalse(PlayerBookView.NeedsIntroduction(profile));
            Assert.IsTrue(PlayerBookView.TryAcknowledge(profile, () => throw new System.Exception("Already saved")));
        }

        [Test]
        public void PlayerBook_AcknowledgementIsVersionedAndProfileLocal()
        {
            var first = new PlayerProfile { name = "First" };
            var second = new PlayerProfile { name = "Second" };
            Assert.IsTrue(PlayerBookView.NeedsIntroduction(first));
            PlayerBookView.Acknowledge(first);
            Assert.IsFalse(PlayerBookView.NeedsIntroduction(first));
            Assert.IsTrue(PlayerBookView.NeedsIntroduction(second));
            first.name = "Renamed";
            var restored = UnityEngine.JsonUtility.FromJson<PlayerProfile>(UnityEngine.JsonUtility.ToJson(first));
            Assert.IsFalse(PlayerBookView.NeedsIntroduction(restored));
            Assert.IsEmpty(restored.achievements);
            Assert.IsEmpty(restored.marks);
            restored.playerBookVersion = PlayerBookView.Version + 1;
            PlayerBookView.Acknowledge(restored);
            Assert.AreEqual(PlayerBookView.Version + 1, restored.playerBookVersion);
        }

        [TestCase(-1, 0)]
        [TestCase(0, 0)]
        [TestCase(4, 4)]
        [TestCase(5, 4)]
        public void PlayerBook_BoundsPages(int page, int expected)
        {
            Assert.AreEqual(expected, PlayerBookView.ClampPage(page));
        }

        [Test]
        public void PlayerBook_TrainingChoicesOnlyOnLastPage()
        {
            for (int page = 0; page < PlayerBookView.PageCount; page++)
            {
                var view = PlayerBookView.Build(page, _ => { }, () => { }, _ => { });
                foreach (string mode in new[] { "classic", "coop", "magnate" })
                    Assert.AreEqual(page == PlayerBookView.PageCount - 1,
                        UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(view, "gamepad-player-book-start-" + mode) != null);
            }
        }

        [Test]
        public void TrainingSetups_DoNotWriteOrDeleteOrdinaryCheckpoint()
        {
            Assert.IsFalse(SaveSystem.AllowsCheckpoint(GameSetup.CreateTutorial("A", true)));
            Assert.IsFalse(SaveSystem.AllowsCheckpoint(GameSetup.CreateCoopPractice(GameSetup.CreateDefault(), "A")));
            Assert.IsFalse(SaveSystem.AllowsCheckpoint(GameSetup.CreateMagnatePractice(GameSetup.CreateDefault(), "A")));
            Assert.IsTrue(SaveSystem.AllowsCheckpoint(GameSetup.CreateDefault()));
        }

        [TestCase(false, GamePhase.SetupContracts, 0, 0, 0)]
        [TestCase(true, GamePhase.SetupContracts, 0, 0, 1)]
        [TestCase(true, GamePhase.AwaitingAction, 0, 0, 2)]
        [TestCase(true, GamePhase.AwaitingAction, 1, 0, 3)]
        [TestCase(true, GamePhase.AwaitingAction, 0, 1, 4)]
        [TestCase(true, GamePhase.GameOver, 3, 3, -1)]
        public void CoopTrainingCoach_FollowsActualGameState(bool introduced, GamePhase phase, int roads, int orders, int expected)
        {
            Assert.AreEqual(expected, CoopTrainingCoach.StageFor(introduced, phase, roads, orders));
        }

        [Test]
        public void CoopTrainingCompletion_RequiresVictoryAndIsLocalToProfile()
        {
            var a = new PlayerProfile { name = "A" };
            var b = new PlayerProfile { name = "B" };
            Assert.IsFalse(CoopTrainingCoach.RecordCompletion(a, false));
            Assert.IsFalse(a.coopTrainingCompleted);
            Assert.IsTrue(CoopTrainingCoach.RecordCompletion(a, true));
            Assert.IsFalse(CoopTrainingCoach.RecordCompletion(a, true));
            Assert.IsFalse(b.coopTrainingCompleted);
            Assert.IsEmpty(a.achievements);
            Assert.AreEqual(0, a.wallet);
            Assert.IsTrue(UnityEngine.JsonUtility.FromJson<PlayerProfile>(UnityEngine.JsonUtility.ToJson(a)).coopTrainingCompleted);
        }

        [Test]
        public void CoopTraining_UsesDedicatedMapAndIsolatedRules()
        {
            var setup = GameSetup.CreateCoopTraining(GameSetup.CreateDefault(), "A");
            Assert.IsTrue(setup.IsCoopTraining);
            Assert.IsTrue(setup.practice);
            Assert.IsFalse(SaveSystem.AllowsCheckpoint(setup));
            Assert.AreEqual(3, setup.players.Count);
            Assert.IsTrue(setup.players.Skip(1).All(p => p.isBot && p.botLevel == BotLevel.Smart && p.character == 0));
            Assert.AreEqual(GameSetup.CoopTrainingMap, setup.mapResourcePath);
            var map = CityHighwaysApp.LoadMap(setup.mapResourcePath);
            var config = setup.CreateConfig();
            Assert.IsEmpty(map.Validate(config.MaxRoadLength));
            Assert.AreEqual(6, map.Districts.Count);
            Assert.AreEqual(12, map.Locations.Count);
            Assert.AreEqual(17, map.Roads.Count);
            Assert.AreEqual(15, map.Contracts.Count);
            Assert.GreaterOrEqual(map.Contracts.Count, config.InitialContractsDealt * 3 + config.CoopOrdersToWin(3) + config.CoopOpenOrdersFor(3));
            var reached = new System.Collections.Generic.HashSet<string> { map.Locations[0].Id };
            var queue = new System.Collections.Generic.Queue<string>(reached);
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                foreach (var road in map.RoadsAt(at))
                {
                    var next = road.A == at ? road.B : road.A;
                    if (reached.Add(next)) queue.Enqueue(next);
                }
            }
            Assert.AreEqual(map.Locations.Count, reached.Count);
            Assert.AreEqual(3, config.CoopOrdersToWin(3));
            Assert.IsFalse(config.EventsEnabled || config.LuckEnabled || config.TradesEnabled || config.UpgradeEnabled);
            var ordinary = GameSetup.CreateCoopPractice(null, "A");
            Assert.IsFalse(ordinary.IsCoopTraining);
            Assert.AreEqual(5, ordinary.CreateConfig().CoopOrdersToWin(3));
            Assert.AreNotEqual(ordinary.mapResourcePath, setup.mapResourcePath);
        }

        [Test]
        public void CoopTraining_FixedSeedSmartTeamCanFinishAndWin()
        {
            var setup = GameSetup.CreateCoopTraining(null, "A");
            var map = CityHighwaysApp.LoadMap(setup.mapResourcePath);
            var game = new Game(map, setup.PlayerNames(), setup.CreateConfig(), GameSetup.CoopTrainingSeed);
            Assert.AreEqual(2, game.CityOrders.Count);
            Assert.AreEqual(3, game.OrdersTarget);
            var bots = Enumerable.Range(0, 3).Select(i => new SmartBot(GameSetup.CoopTrainingSeed + i)).ToArray();
            int steps = 0;
            while (game.Phase != GamePhase.GameOver)
            {
                var result = bots[game.ActingPlayerIndex].Act(game);
                Assert.IsTrue(result.Success, result.Error);
                Assert.Less(++steps, 1000, "Training must terminate");
            }
            Assert.IsTrue(game.Result.Cooperative);
            Assert.IsTrue(game.Result.TeamWon, game.CoopOutcome);
            Assert.GreaterOrEqual(game.OrdersDone, game.OrdersTarget);
            Assert.AreEqual(0, game.Result.Ranking.Sum(s => s.TollsPaid));
        }

        [Test]
        public void TutorialMap_IsValid_AndConnected()
        {
            var map = TestCities.Tutorial();
            Assert.IsEmpty(map.Validate(new GameConfig().MaxRoadLength));
            Assert.AreEqual(5, map.Districts.Count);
            Assert.AreEqual(10, map.Contracts.Count);
            Assert.IsTrue(map.Roads.Any(r => r.IsBridge), "Есть мосты через реку");

            var seen = new System.Collections.Generic.HashSet<string> { map.Locations[0].Id };
            var queue = new System.Collections.Generic.Queue<string>(seen);
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                foreach (var road in map.RoadsAt(at))
                {
                    var other = road.A == at ? road.B : road.A;
                    if (seen.Add(other)) queue.Enqueue(other);
                }
            }
            Assert.AreEqual(map.Locations.Count, seen.Count, "Из любого места можно доехать в любое");
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void MagnateEconomyPreviewEnablesOnlyAgreedRulesAndDoesNotMutateSource(int difficulty)
        {
            var source = GameSetup.CreateDefault();
            source.magnate = true;
            source.cooperative = false;
            source.magnateDifficulty = difficulty;
            source.magnateTutorialDone = false;
            var before = UnityEngine.JsonUtility.ToJson(source);
            var preview = GameSetup.CreateMagnateEconomyPreview(source);
            Assert.IsNotNull(preview);
            Assert.IsTrue(preview.IsMagnateEconomyPreview);
            Assert.IsTrue(preview.practice);
            Assert.AreEqual(before, UnityEngine.JsonUtility.ToJson(source));
            Assert.AreNotSame(source.players, preview.players);
            Assert.AreNotSame(source.players[0], preview.players[0]);
            var cfg = preview.CreateMagnateConfig();
            Assert.AreEqual((MagnateDifficulty)difficulty, cfg.Difficulty);
            Assert.AreEqual(MagnateTrafficPolicy.PriorityAdmission, cfg.TrafficPolicy);
            Assert.IsTrue(cfg.ProductionChains && cfg.ProductionBacklog && cfg.SpecializedProduction && cfg.DynamicCityDemand);
            Assert.IsTrue(cfg.OpeningBuildRound);
            Assert.AreEqual(MagnateConfig.For((MagnateDifficulty)difficulty).TrucksPerPlayer, cfg.TrucksPerPlayer);
            Assert.AreEqual(MagnateConfig.For((MagnateDifficulty)difficulty).TruckSpeed, cfg.TruckSpeed);
            var normal = source.CreateMagnateConfig();
            Assert.AreEqual(MagnateTrafficPolicy.LegacyGridlock, normal.TrafficPolicy);
            Assert.IsFalse(normal.ProductionChains || normal.ProductionBacklog || normal.SpecializedProduction || normal.DynamicCityDemand);
            string json = UnityEngine.JsonUtility.ToJson(preview);
            StringAssert.DoesNotContain("\"magnateEconomyPreview\":", json);
            StringAssert.DoesNotContain("\"practice\":", json);
            var loaded = UnityEngine.JsonUtility.FromJson<GameSetup>(json);
            Assert.IsFalse(loaded.IsMagnateEconomyPreview);
            Assert.AreEqual(MagnateTrafficPolicy.LegacyGridlock, loaded.CreateMagnateConfig().TrafficPolicy);
        }

        [TestCase("classic")]
        [TestCase("cooperative")]
        [TestCase("practice")]
        [TestCase("tutorial")]
        [TestCase("forced-coach")]
        [TestCase("tutorial-map")]
        [TestCase("campaign")]
        public void MagnateEconomyPreviewRejectsOtherSessionScopes(string scope)
        {
            var setup = GameSetup.CreateDefault();
            setup.magnate = true;
            setup.cooperative = false;
            switch (scope)
            {
                case "classic": setup.magnate = false; break;
                case "cooperative": setup.cooperative = true; break;
                case "practice": setup.practice = true; break;
                case "tutorial": setup.tutorial = true; break;
                case "forced-coach": setup.forceMagnateTutorial = true; break;
                case "tutorial-map": setup.magnateTutorialMap = true; break;
                case "campaign": setup.campaignMission = "test"; break;
            }
            Assert.IsNull(GameSetup.CreateMagnateEconomyPreview(setup));
            // A plain practice session is not a preview; the opt-in flag is private to the factory/launch path.
            if (scope != "practice") setup.magnateEconomyPreview = true;
            Assert.IsFalse(setup.IsMagnateEconomyPreview);
            Assert.AreEqual(MagnateTrafficPolicy.LegacyGridlock, setup.CreateMagnateConfig().TrafficPolicy);
        }

        [Test]
        public void TutorialSetup_SimpleRules_NoSaving()
        {
            var setup = GameSetup.CreateTutorial("Аня", true);
            Assert.IsTrue(setup.tutorial);
            Assert.AreEqual(2, setup.players.Count);
            Assert.IsFalse(setup.players[0].isBot);
            Assert.IsTrue(setup.players[1].isBot);
            Assert.AreEqual(GameSetup.TutorialMap, setup.mapResourcePath);
            var json = UnityEngine.JsonUtility.ToJson(setup);
            StringAssert.DoesNotContain("\"tutorial\":", json, "Флаг обучения не попадает в сохранение");

            var config = GameSetup.TutorialConfig();
            Assert.IsFalse(config.EventsEnabled || config.LuckEnabled || config.AuctionEnabled || config.BribesEnabled || config.TradesEnabled);
            Assert.IsTrue(config.InfluenceEnabled, "Влияние объясняется в обучении");
        }

        [Test]
        public void TutorialGame_BotsFinish()
        {
            var game = new Game(TestCities.Tutorial(), new[] { "Вы", "Наставник" }, GameSetup.TutorialConfig(), 2026,
                new[] { CharacterKind.None, CharacterKind.None });
            Assert.AreEqual(GameSetup.TutorialPieces, game.Players[0].RoadPieces);
            var bots = new IBot[] { new SmartBot(1), new SmartBot(2) };
            int steps = 0;
            for (; steps < 3000 && game.Phase != GamePhase.GameOver; steps++)
                Assert.IsTrue(bots[game.ActingPlayerIndex].Act(game).Success);
            Assert.AreEqual(GamePhase.GameOver, game.Phase);
            Assert.Less(game.TurnNumber, 80, "Короткая партия");
            Assert.IsTrue(game.Players.Any(p => p.PaidRouteList.Count > 0), "Контракты выполняются");
        }
    }
}
