using System.Collections;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CityHighways.PlayModeTests
{
    public sealed class OnlineLinkTests
    {
        [UnityTest]
        public IEnumerator GuestExitIsExplicitResponsiveAndRejectsLateSubmits()
        {
            string language = LocalizationService.Language;
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Guest exit");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                foreach (string code in new[] { "ru", "en" })
                foreach (int width in new[] { 320, 620 })
                {
                    root.style.width = width;
                    LocalizationService.SetLanguage(code, savePreference: false);
                    bool current = true, canSave = true;
                    int kept = 0, left = 0, stayed = 0;
                    OnlineGuestExit Open()
                    {
                        root.Clear();
                        var choice = new OnlineGuestExit(1, width == 320, () => current,
                            () => { kept++; return canSave; }, () => left++, () => stayed++);
                        root.Add(choice);
                        return choice;
                    }
                    void Submit(Button target)
                    {
                        using var submit = NavigationSubmitEvent.GetPooled();
                        submit.target = target;
                        target.SendEvent(submit);
                    }
                    var box = Open();
                    yield return null;
                    yield return null;
                    var keep = box.Q<Button>("gamepad-guest-step-away");
                    var leave = box.Q<Button>("gamepad-guest-leave");
                    StringAssert.Contains(code == "ru" ? "с возвратом" : "and rejoin", keep.text);
                    Assert.AreEqual(width == 320 ? DisplayStyle.Flex : DisplayStyle.None,
                        box.Q<Label>("online-guest-exit-warning").style.display.value);
                    Assert.LessOrEqual(box.worldBound.xMax, root.worldBound.xMax + 1);
                    Assert.IsFalse(box.Stay.worldBound.Overlaps(keep.worldBound));
                    Assert.IsFalse(leave.worldBound.Overlaps(keep.worldBound));
                    Assert.IsTrue(Ui.GoBack(box));
                    Submit(keep);
                    Assert.AreEqual(1, stayed);
                    Assert.AreEqual(0, kept);

                    box = Open();
                    Submit(box.Q<Button>("gamepad-guest-step-away"));
                    Submit(box.Q<Button>("gamepad-guest-leave"));
                    Assert.AreEqual(1, kept);
                    Assert.AreEqual(0, left);

                    canSave = false;
                    box = Open();
                    keep = box.Q<Button>("gamepad-guest-step-away");
                    Submit(keep);
                    Assert.IsFalse(keep.enabledSelf);
                    Assert.AreEqual(DisplayStyle.Flex, box.Q<Label>("online-guest-exit-warning").style.display.value);
                    Submit(box.Stay);
                    Assert.AreEqual(2, stayed);
                    Assert.AreEqual(0, left);

                    box = Open();
                    Submit(box.Q<Button>("gamepad-guest-leave"));
                    Assert.AreEqual(1, left);
                    box = Open();
                    current = false;
                    Submit(box.Q<Button>("gamepad-guest-step-away"));
                    Submit(box.Q<Button>("gamepad-guest-leave"));
                    Assert.AreEqual(2, kept);
                    Assert.AreEqual(1, left);
                }
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator RecoveryRoadsReviewOnlyTheMissingActionsWithoutPlayingAMove()
        {
            string language = LocalizationService.Language;
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Recovered public road actions");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                root.style.width = 320;
                var city = CityHighwaysApp.LoadMap(GameSetup.Maps[0].Path);
                var game = new Game(city, new[] { "Alice", "Bob" }, new GameConfig(), 42);
                var roads = city.Roads.Where(r => game.IsRoadOpen(r.Id)).Take(3).ToArray();
                var board = new MapView();
                board.style.width = 960;
                board.style.height = 540;
                var review = new OnlineRoadReview(id => Assert.IsTrue(board.ReviewRoad(id)));
                root.Add(review);
                root.Add(board);
                board.SetGame(game);
                var history = new[]
                {
                    GameCommand.BuildRoadFree(0, roads[0].Id),
                    GameCommand.BuildRoad(0, roads[1].Id, Resource.Steel, 0),
                    GameCommand.KeepInitialContracts(0, new[] { "private-contract" }),
                    GameCommand.UpgradeRoad(1, roads[2].Id, Resource.Steel, 0),
                    GameCommand.DrawCardFromDeck(1)
                };
                LocalizationService.SetLanguage("ru", savePreference: false);
                review.Capture(city, history, 1);
                yield return null;
                yield return null;
                board.RefreshLayout();
                var detail = review.Q<Label>("online-road-detail");
                StringAssert.Contains("Улучшение", detail.text);
                StringAssert.Contains("1/2", detail.text);
                StringAssert.DoesNotContain("private-contract", detail.text);
                void Submit(string id)
                {
                    var button = review.Q<Button>("gamepad-recovery-" + id);
                    Assert.LessOrEqual(button.worldBound.xMax, root.worldBound.xMax + 1);
                    using var submit = NavigationSubmitEvent.GetPooled();
                    submit.target = button;
                    button.SendEvent(submit);
                }
                Submit("next");
                StringAssert.Contains("2/2", detail.text);
                LocalizationService.SetLanguage("en", savePreference: false);
                review.RefreshLanguage();
                StringAssert.Contains("Seat 1", detail.text);
                StringAssert.Contains("Construction", detail.text);
                Submit("show");
                Assert.AreEqual(roads[1].Id, board.ReviewedRoad);
                Assert.Greater(board.Zoom, 1);
                Assert.IsNull(board.SelectedRoadId);
                Submit("prev");
                board.Use3D = true;
                board.RotateBy(45);
                Submit("show");
                Assert.AreEqual(roads[2].Id, board.ReviewedRoad);
                yield return null;
                for (int i = 0; i < 42; i++) board.Tick(.1f);
                Assert.IsNull(board.ReviewedRoad);
                Assert.IsEmpty(game.History);
                Assert.IsFalse(board.ReviewRoad("unknown"));
                var busy = new[] {
                    GameCommand.BuildRoadFree(0, roads[2].Id), // before disconnect
                    GameCommand.BuildRoadFree(0, roads[0].Id),
                    GameCommand.KeepInitialContracts(0, new[] { "private-contract" }),
                    GameCommand.BuildRoad(1, roads[1].Id, Resource.Steel, 0)
                }.Concat(Enumerable.Range(0, 15).Select(_ =>
                    GameCommand.UpgradeRoad(1, roads[2].Id, Resource.Steel, 0))).ToArray();
                review.Capture(city, busy, 1, 0);
                yield return null;
                yield return null;
                StringAssert.Contains("latest 12 of 17", detail.text);
                var local = review.Q<Button>("gamepad-recovery-local");
                var builds = review.Q<Button>("gamepad-recovery-builds");
                var upgrades = review.Q<Button>("gamepad-recovery-upgrades");
                Assert.IsFalse(builds.worldBound.Overlaps(local.worldBound));
                Assert.IsFalse(upgrades.worldBound.Overlaps(builds.worldBound));
                Assert.LessOrEqual(upgrades.worldBound.xMax, root.worldBound.xMax + 1);
                Submit("next");
                Submit("local");
                yield return null;
                StringAssert.Contains("Seat 1", detail.text);
                StringAssert.DoesNotContain("private-contract", detail.text);
                Assert.AreEqual(DisplayStyle.None, review.Q<Button>("gamepad-recovery-next").resolvedStyle.display);
                Submit("show");
                Assert.AreEqual(roads[0].Id, board.ReviewedRoad);
                Submit("builds");
                yield return null;
                StringAssert.Contains("1/2", detail.text);
                Submit("show");
                Assert.AreEqual(roads[1].Id, board.ReviewedRoad);
                Submit("next");
                Submit("upgrades");
                StringAssert.Contains("latest 12 of 15", detail.text);
                Submit("prev");
                StringAssert.Contains("12/12", detail.text);
                LocalizationService.SetLanguage("ru", savePreference: false);
                review.RefreshLanguage();
                yield return null;
                StringAssert.Contains("последние 12 из 15", detail.text);
                StringAssert.Contains("12/12", detail.text);
                Assert.LessOrEqual(upgrades.worldBound.xMax, root.worldBound.xMax + 1);
                Assert.LessOrEqual(detail.worldBound.yMax, review.worldBound.yMax + 1);
                Submit("builds");
                StringAssert.Contains("2/2", detail.text);
                Submit("all");
                StringAssert.Contains("2/12", detail.text);
                review.Capture(city, history, 4);
                Assert.AreEqual(DisplayStyle.None, review.style.display.value);
                Assert.IsEmpty(detail.text);
                review.Capture(city, history, 3, 0);
                Assert.AreEqual(DisplayStyle.None, local.style.display.value);
                StringAssert.Contains("Место 2", detail.text);
                StringAssert.DoesNotContain("12/", detail.text);
                Assert.IsEmpty(game.History);
                Assert.AreEqual(DisplayStyle.None, review.Q<Button>("gamepad-recovery-next").style.display.value);
                Assert.AreEqual(DisplayStyle.Flex, review.style.display.value);
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator LiveMoveBannerDistinguishesHostAcceptanceFromCoincidentHistory()
        {
            string language = LocalizationService.Language;
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Live move receipts");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                root.style.width = 320;
                var hint = new VisualElement();
                var banner = new OnlineRecoveryBanner(8, hint);
                root.Add(hint);
                root.Add(banner);
                var title = banner.Q<Label>("online-recovery-title");
                var detail = banner.Q<Label>("online-recovery-detail");

                var journal = new OnlineJournalStatus();
                root.Add(journal);
                var summary = journal.Q<Label>("online-journal-summary");
                Assert.AreEqual(PickingMode.Ignore, summary.pickingMode);
                foreach (bool accepted in new[] { true, false })
                {
                    double now = 0;
                    var hub = new LoopbackHub();
                    using var host = new HostSession(hub.CreateHost(), CityHighwaysApp.LoadMap, "Host", () => now);
                    using var guest = new ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Guest", () => now);
                    void Pump()
                    {
                        for (int i = 0; i < 3; i++) { host.Poll(); guest.Poll(); }
                    }
                    Pump();
                    host.StartGame(new GameStartInfo
                    {
                        players = new[] { "Host", "Guest" }, characters = new int[2],
                        seed = 9, config = new GameConfig()
                    }, GameSetup.Maps[0].Path, 0);
                    Pump();
                    ActionResult Keep(Game g, int seat) => g.KeepInitialContracts(seat,
                        g.Players[seat].PendingContracts.Take(2).Select(c => c.Id).ToList());
                    Assert.IsTrue(host.Perform(g => Keep(g, 0)).Success);
                    Pump();
                    ClientSession.HistoryCheck result = default;
                    int events = 0;
                    guest.HistoryChecked += check => { result = check; events++; };
                    Assert.IsTrue(guest.Perform(g => Keep(g, 1)).Success);
                    var id = guest.PendingMoveId;
                    LocalizationService.SetLanguage("ru", savePreference: false);
                    journal.Refresh(guest);
                    StringAssert.Contains("Ждём ведущего", summary.text);
                    now = ClientRecovery.TimeoutSeconds;
                    guest.Poll();
                    banner.Tick(guest, 0);
                    journal.Refresh(guest);
                    StringAssert.Contains("Сверка истории 1/2", summary.text);
                    if (!accepted) Assert.IsTrue(host.Perform(g => Keep(g, 1)).Success);
                    Pump();
                    Assert.AreEqual(1, events);
                    Assert.AreEqual(1, result.Matched);
                    Assert.AreEqual(!accepted, result.Unconfirmed);
                    foreach (string code in new[] { "ru", "en" })
                    {
                        LocalizationService.SetLanguage(code, savePreference: false);
                        journal.Refresh(guest);
                        string log = banner.Receipt(result);
                        StringAssert.Contains(code == "ru" ? (accepted ? "ход принят" : "не подтверждён")
                            : (accepted ? "was accepted" : "unconfirmed"), summary.text);
                        StringAssert.Contains(" · 2", summary.text);
                        StringAssert.DoesNotContain(id, summary.text);
                        StringAssert.DoesNotContain(host.MatchId, summary.text);
                        yield return null;
                        yield return null;
                        StringAssert.Contains(code == "ru" ? (accepted ? "принял" : "не подтверждён")
                            : (accepted ? "accepted" : "unconfirmed"), title.text);
                        if (!accepted)
                            StringAssert.Contains(code == "ru" ? "уже есть" : "same action", detail.text);
                        StringAssert.DoesNotContain(id, log);
                        StringAssert.DoesNotContain(host.MatchId, log);
                        Assert.AreEqual(Visibility.Hidden, hint.style.visibility.value);
                        Assert.LessOrEqual(summary.worldBound.xMax, root.worldBound.xMax + 1);
                        Assert.Greater(summary.worldBound.height, 0);
                        Assert.LessOrEqual(detail.worldBound.xMax, root.worldBound.xMax + 1);
                        Assert.GreaterOrEqual(detail.worldBound.yMin, title.worldBound.yMax - 1);
                        banner.Tick(guest, 5);
                        Assert.AreEqual(accepted ? DisplayStyle.None : DisplayStyle.Flex, banner.style.display.value);
                        banner.Tick(guest, 4);
                        Assert.AreEqual(DisplayStyle.None, banner.style.display.value);
                        Assert.AreEqual(StyleKeyword.Null, hint.style.visibility.keyword);
                    }
                }
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator ReturnCardExplainsReceiptWithoutExposingMoveOrRoomIds()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Move status");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string language = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                root.style.width = 320;
                var route = new OnlineMatchReturn.Route(new PlayerProfile(), "owner", "", "ugs-code:PRIVATE");
                var card = new OnlineReturnCheckpoint
                {
                    saved = System.DateTime.UtcNow.Ticks, seat = 1, turn = 32, city = "Moscow",
                    matchId = System.Guid.NewGuid().ToString("N"), unconfirmed = true,
                    pendingMoveId = System.Guid.NewGuid().ToString("N"), pendingMoveCount = 2
                };
                var offer = new OnlineMatchReturn(route, card);
                foreach (string code in new[] { "ru", "en" })
                {
                    LocalizationService.SetLanguage(code, savePreference: false);
                    bool ru = code == "ru";
                    int dismissed = 0;
                    var panel = offer.Panel(() => { }, () => dismissed++);
                    root.Add(panel);
                    yield return null;
                    yield return null;
                    string copy = "";
                    panel.Query<TextElement>().ForEach(label =>
                    {
                        copy += label.text;
                        Assert.Greater(label.worldBound.height, 0);
                        Assert.LessOrEqual(label.worldBound.xMax, panel.worldBound.xMax + 1);
                        Assert.LessOrEqual(label.worldBound.yMax, panel.worldBound.yMax + 1);
                    });
                    StringAssert.Contains(ru ? "принял ли ведущий" : "whether the host accepted", copy);
                    StringAssert.Contains(ru ? "Повторно" : "sent again", copy);
                    string accepted = offer.Notice(ClientSession.MoveConfirmation.Confirmed);
                    string missing = offer.Notice(ClientSession.MoveConfirmation.NotConfirmed);
                    string unknown = offer.Notice(ClientSession.MoveConfirmation.Unavailable);
                    StringAssert.Contains(ru ? "Ход принят" : "Last move accepted", accepted);
                    StringAssert.Contains(ru ? "Проверьте поле" : "Check the board", missing);
                    StringAssert.Contains(ru ? "неизвестен" : "unknown", unknown);
                    foreach (string value in new[] { card.matchId, card.pendingMoveId, "PRIVATE" })
                        StringAssert.DoesNotContain(value, copy + accepted + missing + unknown);
                    Assert.IsFalse(panel.Q<Button>("gamepad-return-match").worldBound
                        .Overlaps(panel.Q<Button>("gamepad-dismiss-return").worldBound));
                    void Press(string id)
                    {
                        var target = panel.Q<Button>(id);
                        using var submit = NavigationSubmitEvent.GetPooled();
                        submit.target = target;
                        target.SendEvent(submit);
                    }
                    Press("gamepad-dismiss-return");
                    yield return null;
                    Assert.AreEqual(0, dismissed);
                    Press("gamepad-keep-return");
                    yield return null;
                    Assert.IsNull(panel.Q("online-forget-confirm"));
                    Press("gamepad-dismiss-return");
                    yield return null;
                    Press("gamepad-forget-return");
                    Assert.AreEqual(1, dismissed);
                    panel.RemoveFromHierarchy();
                }
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [TestCase("ru")]
        [TestCase("en")]
        public void HomeRejoinBadgeHasPriorityAndFallsBackToCurrentLobbyCounts(string language)
        {
            string original = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                var badge = new Label();
                MainMenuView.ApplyOnlineBadge(badge, "", false);
                Assert.AreEqual(DisplayStyle.None, badge.style.display.value);
                MainMenuView.ApplyOnlineBadge(badge, "", true);
                Assert.AreEqual(DisplayStyle.Flex, badge.style.display.value);
                string expected = language == "ru" ? "Вернуться" : "Rejoin";
                Assert.AreEqual(expected, badge.text);
                MainMenuView.ApplyOnlineBadge(badge, "42", true);
                Assert.AreEqual(expected, badge.text, "A late lobby reply cannot hide a valid return");
                MainMenuView.ApplyOnlineBadge(badge, "42", false);
                Assert.AreEqual("42", badge.text);
                Assert.IsFalse(badge.ClassListContains("home-return-ready"));
                MainMenuView.ApplyOnlineBadge(badge, "", false);
                Assert.AreEqual(DisplayStyle.None, badge.style.display.value);
            }
            finally { LocalizationService.SetLanguage(original, savePreference: false); }
        }

        [UnityTest]
        public IEnumerator RepeatedInvitationSeparatesReturnFreshJoinAndCancellation()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Room choice");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string language = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var profile = new PlayerProfile();
                var route = new OnlineMatchReturn.Route(profile, "local-owner", "private-account", "ugs-code:PRIVATE");
                var card = new OnlineReturnCheckpoint
                {
                    saved = System.DateTime.UtcNow.Ticks, seat = 1, turn = 32, city = "Moscow", coop = true,
                    matchId = System.Guid.NewGuid().ToString("N"), unconfirmed = true
                };
                var offer = new OnlineMatchReturn(route, card);
                void Submit(Button button)
                {
                    using var submit = NavigationSubmitEvent.GetPooled();
                    submit.target = button;
                    button.SendEvent(submit);
                }
                int resumed = 0, joined = 0, cancelled = 0;
                bool current = true;
                VisualElement Show()
                {
                    var choice = offer.JoinChoice(() => current, () => resumed++, () => joined++, () => cancelled++);
                    root.Add(choice);
                    return choice;
                }
                foreach (string code in new[] { "ru", "en" })
                {
                    LocalizationService.SetLanguage(code, savePreference: false);
                    foreach (int width in new[] { 320, 720 })
                    {
                        root.style.width = width;
                        var choice = Show();
                        yield return null;
                        yield return null;
                        var resume = choice.Q<Button>("gamepad-return-match");
                        var fresh = choice.Q<Button>("gamepad-join-fresh");
                        var cancel = choice.Q<Button>("gamepad-cancel-join-choice");
                        Assert.IsNull(choice.Q<Button>("gamepad-dismiss-return"));
                        StringAssert.Contains(code == "ru" ? "новое" : "new", fresh.text);
                        Assert.IsFalse(resume.worldBound.Overlaps(fresh.worldBound));
                        Assert.IsFalse(resume.worldBound.Overlaps(cancel.worldBound));
                        Assert.IsFalse(fresh.worldBound.Overlaps(cancel.worldBound));
                        choice.Query<TextElement>().ForEach(label =>
                        {
                            StringAssert.DoesNotContain("PRIVATE", label.text);
                            StringAssert.DoesNotContain("private-account", label.text);
                            StringAssert.DoesNotContain(card.matchId, label.text);
                            Assert.Greater(label.worldBound.height, 0);
                            Assert.LessOrEqual(label.worldBound.xMax, choice.worldBound.xMax + 1);
                            Assert.LessOrEqual(label.worldBound.yMax, choice.worldBound.yMax + 1);
                        });
                        int before = resumed + joined + cancelled;
                        Submit(width == 320 ? resume : fresh);
                        Submit(cancel);
                        Submit(fresh);
                        Assert.AreEqual(before + 1, resumed + joined + cancelled);
                        choice.RemoveFromHierarchy();
                    }
                }
                Assert.AreEqual(2, resumed);
                Assert.AreEqual(2, joined);
                Assert.AreEqual(0, cancelled);
                var cancelledCard = Show();
                Submit(cancelledCard.Q<Button>("gamepad-cancel-join-choice"));
                Assert.AreEqual(1, cancelled);
                cancelledCard.RemoveFromHierarchy();
                var stale = Show();
                current = false;
                Submit(stale.Q<Button>("gamepad-join-fresh"));
                Assert.AreEqual(2, cancelled);
                stale.RemoveFromHierarchy();
                current = true;
                var detached = Show();
                detached.RemoveFromHierarchy();
                Submit(detached.Q<Button>("gamepad-return-match"));
                Assert.AreEqual(2, resumed);
                Assert.AreEqual(2, joined);

                root.Clear();
                root.style.width = 320;
                foreach (string code in new[] { "ru", "en" })
                {
                    bool ru = code == "ru";
                    LocalizationService.SetLanguage(code, savePreference: false);
                    foreach (var intent in new[] { OnlineMatchReturn.Intent.OtherRoom, OnlineMatchReturn.Intent.Host })
                    {
                        bool hosting = intent == OnlineMatchReturn.Intent.Host;
                        int opens = 0, cancels = 0;
                        VisualElement NewChoice() => offer.JoinChoice(() => true, () => Assert.Fail("Unexpected resume"),
                            () => opens++, () => cancels++, intent);
                        var choice = NewChoice();
                        root.Add(choice);
                        yield return null;
                        yield return null;
                        var fresh = choice.Q<Button>("gamepad-join-fresh");
                        var cancel = choice.Q<Button>("gamepad-cancel-join-choice");
                        var resume = choice.Q<Button>("gamepad-return-match");
                        Assert.AreEqual(0, opens);
                        Assert.IsTrue(resume.enabledInHierarchy);
                        Assert.IsFalse(fresh.worldBound.Overlaps(cancel.worldBound));
                        Assert.LessOrEqual(cancel.worldBound.yMax, choice.worldBound.yMax + 1);
                        string copy = "";
                        choice.Query<Label>().ForEach(label => copy += label.text);
                        StringAssert.Contains(ru ? "карточка исчезнет" : "replace this return card", copy);
                        StringAssert.Contains(hosting ? (ru ? "создать" : "host a new") :
                            (ru ? "другую комнату" : "another room"), copy);
                        StringAssert.DoesNotContain("PRIVATE", copy);
                        StringAssert.DoesNotContain("private-account", copy);
                        StringAssert.Contains(hosting ? (ru ? "Создать" : "Create") : (ru ? "новое" : "new"), fresh.text);
                        Submit(cancel);
                        Submit(fresh);
                        Assert.AreEqual(1, cancels);
                        Assert.AreEqual(0, opens);
                        choice.RemoveFromHierarchy();
                        choice = NewChoice();
                        root.Add(choice);
                        yield return null;
                        Submit(choice.Q<Button>("gamepad-join-fresh"));
                        Submit(choice.Q<Button>("gamepad-join-fresh"));
                        Assert.AreEqual(1, opens);
                        choice.RemoveFromHierarchy();
                    }

                    card.saved = System.DateTime.UtcNow.AddHours(-9).Ticks;
                    var expired = offer.Panel(() => Assert.Fail("Expired card cannot rejoin"), () => { });
                    root.Add(expired);
                    yield return null;
                    Assert.IsFalse(expired.Q<Button>("gamepad-return-match").enabledInHierarchy);
                    Assert.IsTrue(expired.Q<Button>("gamepad-dismiss-return").enabledInHierarchy);
                    StringAssert.Contains(ru ? "истёк" : "expired", expired.Q<Label>("online-return-window").text);
                    expired.RemoveFromHierarchy();
                    card.saved = System.DateTime.UtcNow.Ticks;
                }
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator RejoinShowsMatchThenSeatWithoutResettingClockOrShowingPrivateValues()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Return check");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string language = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                root.style.width = 360;
                foreach (string code in new[] { "ru", "en" })
                {
                    LocalizationService.SetLanguage(code, savePreference: false);
                    double now = 0;
                    var hub = new LoopbackHub();
                    using var raw = hub.CreateHost();
                    string expected = System.Guid.NewGuid().ToString("N");
                    string key = ReconnectCredentialCache.NewKey();
                    using var guest = new ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Private guest",
                        () => now, key, expected, 1);
                    var card = new OnlineConnectionCard(guest, "LAN", true, () => { });
                    root.Add(card);
                    guest.Poll();
                    now = 5;
                    card.Refresh();
                    yield return null;
                    yield return null;
                    var title = card.Q<Label>("online-connection-title");
                    var clock = card.Q<Label>("online-connection-clock");
                    var hint = card.Q<Label>("online-connection-hint");
                    StringAssert.Contains(code == "ru" ? "Проверяем партию" : "Checking the match", title.text);
                    StringAssert.Contains(code == "ru" ? "ключ" : "key", hint.text);
                    StringAssert.Contains("10", clock.text);
                    string original = clock.text;
                    void CheckPanel()
                    {
                        Assert.Greater(title.worldBound.height, 0);
                        Assert.LessOrEqual(title.worldBound.xMax, clock.worldBound.xMin + 1);
                        card.Query<Label>().ForEach(label =>
                        {
                            StringAssert.DoesNotContain(expected, label.text);
                            StringAssert.DoesNotContain(key, label.text);
                            StringAssert.DoesNotContain("Private guest", label.text);
                            Assert.LessOrEqual(label.worldBound.xMax, root.worldBound.xMax + 1);
                        });
                    }
                    CheckPanel();
                    raw.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
                    {
                        type = NetMessage.ReturnInfo, version = NetCodec.ProtocolVersion, matchId = expected
                    }));
                    guest.Poll();
                    card.Refresh();
                    yield return null;
                    Assert.AreEqual(original, clock.text);
                    StringAssert.Contains(code == "ru" ? "место" : "seat", title.text);
                    CheckPanel();
                    raw.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
                    {
                        type = NetMessage.ReturnDenied, matchId = expected
                    }));
                    guest.Poll();
                    card.Refresh();
                    Assert.AreEqual(DisplayStyle.None, card.style.display.value);
                    string reason = OnlineConnectionCard.Failure(guest, "fallback");
                    StringAssert.Contains(code == "ru" ? "Место" : "seat", reason);
                    StringAssert.DoesNotContain(expected, reason);
                    card.RemoveFromHierarchy();
                }
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator SeatBadgeCountsDownThenShowsTemporaryBotAndReturnWithoutMovingPortrait()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Seat status");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string language = LocalizationService.Language;
            double now = 0;
            string key = ReconnectCredentialCache.NewKey();
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), CityHighwaysApp.LoadMap, "Host", () => now);
            using var guest = new ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Guest", () => now, key);
            try
            {
                owner.SetActive(true);
                void Pump(ClientSession client)
                {
                    for (int i = 0; i < 5; i++) { client.Poll(); host.Poll(); }
                }
                Pump(guest);
                host.AddBot(1);
                host.StartGame(new GameStartInfo
                {
                    players = new[] { "Host", "Guest", "Bot" }, characters = new int[3],
                    seed = 9, config = new GameConfig()
                }, GameSetup.Maps[0].Path, 0);
                Pump(guest);
                var root = document.rootVisualElement;
                root.style.width = 240;
                var ring = new VisualElement();
                ring.style.width = 40;
                ring.style.height = 40;
                var row = new VisualElement();
                root.Add(ring);
                root.Add(row);
                var status = new OnlineSeatIndicator(1, ring, row);
                var journal = new OnlineJournalStatus();
                root.Add(journal);
                var summary = journal.Q<Label>("online-journal-summary");
                var badge = ring.Q<Label>("online-seat-badge-1");
                var detail = row.Q<Label>("online-seat-detail-1");
                Assert.IsFalse(OnlineSeatIndicator.Covered(host.Seats[2]));
                Assert.IsNull(status.Refresh(host, 0, false));
                yield return null;
                yield return null;
                var bounds = ring.worldBound;
                Assert.AreEqual(DisplayStyle.None, badge.style.display.value);
                Assert.AreEqual(PickingMode.Ignore, badge.pickingMode);
                Assert.AreEqual(PickingMode.Ignore, detail.pickingMode);
                now = NetSession.LinkWarningAfter;
                host.Poll();
                Assert.IsNotNull(status.Refresh(host, (float)now, false));
                foreach (string code in new[] { "ru", "en" })
                {
                    LocalizationService.SetLanguage(code, savePreference: false);
                    Assert.IsNull(status.Refresh(host, (float)now, false));
                    yield return null;
                    yield return null;
                    journal.Refresh(host);
                    StringAssert.Contains(code == "ru" ? "гостя 15" : "in 15", summary.text);
                    StringAssert.Contains(code == "ru" ? "Нет связи" : "No signal", detail.text);
                    Assert.AreEqual("15", badge.text);
                    Assert.AreEqual(bounds, ring.worldBound);
                    Assert.LessOrEqual(detail.worldBound.xMax, row.worldBound.xMax + 1);
                    Assert.Greater(detail.worldBound.height, 0);
                }
                now = NetSession.LinkTimeout - 1;
                host.Poll();
                Assert.IsNull(status.Refresh(host, (float)now, false));
                Assert.AreEqual("1", badge.text);
                now++;
                host.Poll();
                StringAssert.Contains("Bot took over", status.Refresh(host, (float)now, false));
                Assert.IsNull(status.Refresh(host, (float)now, false));
                Assert.AreEqual("AI", badge.text);
                LocalizationService.SetLanguage("ru", savePreference: false);
                Assert.IsNull(status.Refresh(host, (float)now, false));
                Assert.AreEqual("ИИ", badge.text);
                journal.Refresh(host);
                StringAssert.Contains("Временных ботов · 1", summary.text);
                using var back = new ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Guest", () => now,
                    key, host.MatchId, 1);
                Pump(back);
                StringAssert.Contains("Игрок вернулся", status.Refresh(host, (float)now, false));
                journal.Refresh(host);
                StringAssert.DoesNotContain("Временных ботов", summary.text);
                Assert.AreEqual("OK", badge.text);
                Assert.IsNull(status.Refresh(host, (float)now + 4, false));
                Assert.AreEqual(DisplayStyle.None, detail.style.display.value);
                Assert.AreEqual(DisplayStyle.None, badge.style.display.value);
                Assert.IsEmpty(host.Game.History);
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator IdleWarningFitsNarrowPanelAndClearsWhenHostReturns()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Connection countdown");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string language = LocalizationService.Language;
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), CityHighwaysApp.LoadMap, "Host", () => now);
            using var guest = new ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Guest", () => now);
            try
            {
                owner.SetActive(true);
                void Pump()
                {
                    for (int i = 0; i < 3; i++) { guest.Poll(); host.Poll(); }
                }
                Pump();
                host.StartGame(new GameStartInfo
                {
                    players = new[] { "Host", "Guest" }, characters = new int[2],
                    seed = 9, config = new GameConfig()
                }, GameSetup.Maps[0].Path, 0);
                Pump();

                var root = document.rootVisualElement;
                root.style.width = 360;
                var hint = new VisualElement();
                var banner = new OnlineRecoveryBanner(8, hint);
                root.Add(hint);
                root.Add(banner);
                var title = banner.Q<Label>("online-recovery-title");
                var detail = banner.Q<Label>("online-recovery-detail");

                now = NetSession.LinkWarningAfter - 1;
                guest.Poll();
                banner.Tick(guest, 0);
                Assert.AreEqual(DisplayStyle.None, banner.style.display.value);
                now++;
                guest.Poll();
                foreach (string code in new[] { "ru", "en" })
                {
                    LocalizationService.SetLanguage(code, savePreference: false);
                    banner.Tick(guest, 0);
                    yield return null;
                    yield return null;
                    Assert.AreEqual(DisplayStyle.Flex, banner.style.display.value);
                    Assert.AreEqual(Visibility.Hidden, hint.style.visibility.value);
                    StringAssert.Contains(code == "ru" ? "ведущим" : "host", title.text);
                    StringAssert.Contains("15", detail.text);
                    Assert.Greater(detail.worldBound.height, 0);
                    banner.Query<VisualElement>().ForEach(child =>
                    {
                        Assert.AreEqual(PickingMode.Ignore, child.pickingMode);
                        Assert.GreaterOrEqual(child.worldBound.xMin, root.worldBound.xMin - 1);
                        Assert.LessOrEqual(child.worldBound.xMax, root.worldBound.xMax + 1);
                    });
                }

                now = NetSession.LinkTimeout - 1;
                guest.Poll();
                banner.Tick(guest, 0);
                StringAssert.Contains("1 s", detail.text);
                Assert.IsFalse(guest.AwaitingHost);
                Pump();
                banner.Tick(guest, 0);
                Assert.AreEqual(DisplayStyle.None, banner.style.display.value);
                Assert.AreEqual(StyleKeyword.Null, hint.style.visibility.keyword);
                Assert.IsFalse(guest.IsClosed);
                Assert.AreEqual(0, guest.Game.History.Count);
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }
    }
}
