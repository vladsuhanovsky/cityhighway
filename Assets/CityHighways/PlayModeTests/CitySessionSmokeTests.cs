using System.Collections;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CityHighways.PlayModeTests
{
    public class CitySessionSmokeTests
    {
        [UnityTest]
        public IEnumerator CoopMentorStopsAskingForContractsWhenOnlyTeammatesAreChoosing()
        {
            var setup = GameSetup.CreateCoopTraining(null, "Player");
            var game = new Game(CityHighwaysApp.LoadMap(setup.mapResourcePath), setup.PlayerNames(),
                setup.CreateConfig(), GameSetup.CoopTrainingSeed);
            var coach = new CoopTrainingCoach(game);
            var panel = (TrainingPanel)coach.Panel;
            var ids = new System.Collections.Generic.List<string>();
            foreach (var contract in game.Players[0].PendingContracts) ids.Add(contract.Id);
            Assert.IsTrue(game.KeepInitialContracts(0, ids).Success);
            Assert.AreEqual(GamePhase.SetupContracts, game.Phase);
            // UI Toolkit dispatches submit events only for controls on a live panel.
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Cooperative mentor contract choice");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                document.rootVisualElement.Add(panel);
                yield return null;
                // The welcome screen may still be open when the player confirms.
                SubmitRuleControl(panel, "gamepad-coop-training-begin");
                yield return null;
                Assert.AreEqual(LocalizationService.Language == "en" ? "Contracts confirmed" : "Контракты приняты",
                    panel.Title.text);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator TrainingMentorsCollapseWithoutAdvancingOrCompletingLessons()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Training mentor bounds");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var host = new VisualElement();
                host.style.position = Position.Absolute;
                host.style.width = 800;
                host.style.height = 520;
                document.rootVisualElement.Add(host);
                foreach (var mode in new[] { GameMode.Classic, GameMode.Coop, GameMode.Magnate })
                {
                    var setup = GameSetup.CreateTraining(mode, GameSetup.CreateDefault(), "Player");
                    TrainingPanel panel;
                    string prefix;
                    if (mode == GameMode.Magnate)
                    {
                        prefix = "magnate-training";
                        panel = new TrainingPanel(mode, prefix);
                        panel.SetStep(3, 9, true);
                        panel.Description.text = new string('A', 1800);
                        panel.AddAction("magnate-training-next", "Next", () => { }, ButtonKind.Secondary);
                    }
                    else
                    {
                        var map = CityHighwaysApp.LoadMap(setup.mapResourcePath);
                        if (mode == GameMode.Classic)
                        {
                            prefix = "classic-training";
                            var game = new Game(map, setup.PlayerNames(), GameSetup.TutorialConfig(), 2026,
                                new[] { CharacterKind.None, CharacterKind.None });
                            var coach = new TutorialCoach(game, new MapView());
                            coach.Update();
                            panel = (TrainingPanel)coach.Panel;
                        }
                        else
                        {
                            prefix = "coop-training";
                            var game = new Game(map, setup.PlayerNames(), setup.CreateConfig(), GameSetup.CoopTrainingSeed);
                            panel = (TrainingPanel)new CoopTrainingCoach(game).Panel;
                        }
                    }
                    host.Add(panel);
                    yield return null;
                    yield return null;
                    var step = panel.Counter.text;
                    var description = panel.Description.text;
                    Assert.IsNotEmpty(description);
                    float height = panel.layout.height;
                    Assert.LessOrEqual(panel.worldBound.yMax, host.worldBound.yMax + 1);
                    Assert.LessOrEqual(panel.Actions.worldBound.yMax, panel.worldBound.yMax + 1);
                    string toggle = "gamepad-" + prefix + "-toggle";
                    SubmitRuleControl(host, toggle);
                    yield return null;
                    yield return null;
                    Assert.IsTrue(panel.Collapsed);
                    Assert.Less(panel.layout.height, height);
                    SubmitRuleControl(host, toggle);
                    yield return null;
                    Assert.IsFalse(panel.Collapsed);
                    Assert.AreEqual(step, panel.Counter.text);
                    Assert.AreEqual(description, panel.Description.text);
                    if (mode != GameMode.Magnate)
                    {
                        SubmitRuleControl(host, "gamepad-" + prefix + (mode == GameMode.Coop ? "-begin" : "-next"));
                        Assert.AreNotEqual(step, panel.Counter.text);
                    }
                    host.Clear();
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator LoadingScenesKeepProgressTipsAndErrorReturnVisible()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Mode loading bounds");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var host = new VisualElement();
                host.style.position = Position.Absolute;
                host.style.left = host.style.top = 0;
                document.rootVisualElement.Add(host);
                foreach (var mode in new[] { GameMode.Magnate, GameMode.Classic, GameMode.Coop })
                {
                    var screen = mode == GameMode.Magnate ? LoadingScreen.Magnate() :
                        mode == GameMode.Classic ? LoadingScreen.Competition() : LoadingScreen.Cooperative();
                    Assert.AreEqual(mode, screen.Mode);
                    var root = screen.Root;
                    host.Add(root);
                    Assert.IsNotNull(root.Q<LoadingCityScene>("loading-city"));
                    Assert.IsFalse(screen.TryBack());
                    Label percent = root.Q<Label>("loading-percent");
                    var badge = root.Q<Label>("loading-badge");
                    var tip = root.Q<Label>("loading-tip");
                    Assert.AreEqual(LocalizationService.Language == "en" ? "TIP" : "СОВЕТ", badge.text);
                    string original = tip.text;
                    screen.NextTip();
                    Assert.AreNotEqual(original, tip.text);
                    StringAssert.DoesNotStartWith("Совет:", tip.text);
                    Assert.AreEqual("0%", percent.text);
                    screen.SetProgress(2, 3, "Поднимаем дома, прокладываем улицы, запускаем машины…");
                    Assert.AreEqual("66%", percent.text);
                    foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(800, 520) })
                    {
                        host.style.width = size.x;
                        host.style.height = size.y;
                        yield return null;
                        yield return null;
                        var card = root.Q("loading-card").worldBound;
                        Assert.Greater(card.height, 0);
                        Assert.Greater(card.yMin, root.worldBound.yMin + size.y * .67f);
                        Assert.LessOrEqual(card.yMax, root.worldBound.yMax + 1);
                        Assert.LessOrEqual(root.Q("loading-stage").worldBound.xMax, percent.worldBound.xMin);
                        Assert.LessOrEqual(tip.worldBound.yMax, card.yMax + 1);
                        Assert.LessOrEqual(tip.worldBound.xMax, card.xMax + 1);
                    }
                    screen.SetProgress(3, 3, "Ready!");
                    Assert.AreEqual("100%", percent.text);
                    int returns = 0;
                    screen.ShowFailure(new string('x', 3000), () => returns++);
                    yield return null;
                    yield return null;
                    var back = root.Q<Button>("loading-back");
                    Assert.Greater(back.worldBound.height, 0);
                    Assert.LessOrEqual(back.worldBound.yMax, root.worldBound.yMax);
                    Assert.AreSame(back, root.panel.focusController.focusedElement);
                    SubmitRuleControl(root, back.name);
                    Assert.AreEqual(1, returns);
                    Assert.IsFalse(screen.TryBack());
                    root.RemoveFromHierarchy();
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator HomeFooterTransformsKeepTheHeroBetweenOppositeCorners()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Home promenade bounds");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var host = new VisualElement();
                host.style.position = Position.Absolute;
                host.style.left = host.style.top = 0;
                document.rootVisualElement.Add(host);
                var footer = MainMenuView.CreateFooter();
                var profile = new VisualElement();
                profile.style.width = MainMenuView.ProfileWidth;
                profile.style.height = 84;
                var news = new VisualElement();
                news.style.width = 385;
                news.style.height = 84;
                var target = MainMenuView.CreateWalkerTarget();
                footer.Add(profile);
                footer.Add(target);
                footer.Add(news);
                host.Add(footer);
                foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1280, 800),
                    new Vector2Int(1920, 1080), new Vector2Int(3440, 1440), new Vector2Int(800, 600) })
                {
                    host.style.width = size.x;
                    host.style.height = size.y;
                    MainMenuView.LayoutFooter(footer, size.x, size.y, 385);
                    var path = new HomePromenade(size.x, size.y, 385);
                    yield return null;
                    yield return null;
                    float x = host.worldBound.xMin;
                    Assert.AreEqual(x + path.Left, profile.worldBound.xMax, 2f, size.ToString());
                    Assert.AreEqual(x + path.Right, news.worldBound.xMin, 2f, size.ToString());
                    Assert.Less(profile.worldBound.xMin - x, 20f);
                    Assert.Less(host.worldBound.xMax - news.worldBound.xMax, 20f);
                    Assert.LessOrEqual(target.worldBound.yMax, host.worldBound.yMax + 1f);
                    float half = path.Unit * 8;
                    foreach (float center in new[] { path.Left + half + 8, path.Center, path.Right - half - 8 })
                    {
                        target.style.translate = new Translate(path.ButtonLeft(center), 0);
                        yield return null;
                        Assert.GreaterOrEqual(target.worldBound.xMin, profile.worldBound.xMax - 2f);
                        Assert.LessOrEqual(target.worldBound.xMax, news.worldBound.xMin + 2f);
                        Assert.LessOrEqual(target.worldBound.xMin, x + center - half + 2f);
                        Assert.GreaterOrEqual(target.worldBound.xMax, x + center + half - 2f);
                    }
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator StreetControlsChangeOnlySelectedPreferencesAndIgnoreStaleButtons()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Street controls");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var value = default(WalkOptions);
                bool current = true;
                int saves = 0, repaints = 0;
                var team = new[] { PixelCitizen.Find("mechanic"), PixelCitizen.Find("painter") };
                var controls = MenuProfilePage.WalkControls(team, () => value,
                    next => { value = next; saves++; }, () => current, () => repaints++);
                document.rootVisualElement.Add(controls);
                yield return null;
                void Submit(string name)
                {
                    var target = controls.Q<Button>("gamepad-street-" + name);
                    Assert.IsNotNull(target, name);
                    Assert.IsTrue(target.enabledInHierarchy, name);
                    using var submit = NavigationSubmitEvent.GetPooled();
                    submit.target = target;
                    target.SendEvent(submit);
                }
                Submit("pace");
                Submit("decor");
                Assert.AreEqual(new WalkOptions(1, 1, false), value);
                Submit("guest-list");
                yield return null;
                Assert.IsNull(controls.Q("gamepad-street-guest-astronomer"));
                Submit("guest-mechanic");
                Assert.AreEqual("painter", value.Guests(team)[0].Id);
                Submit("company");
                yield return null;
                Assert.IsEmpty(value.Guests(team));
                Assert.AreEqual(DisplayStyle.None, controls.Q("street-invitations").resolvedStyle.display);
                Submit("company");
                Assert.AreEqual(1, value.Guests(team).Length);
                current = false;
                Submit("reset");
                Assert.AreEqual(5, saves);
                current = true;
                Submit("reset");
                Assert.AreEqual(6, saves);
                Assert.AreEqual(saves, repaints);
                Assert.AreEqual(default(WalkOptions), value);
                Assert.IsFalse(controls.Q<Button>("gamepad-street-reset").enabledSelf);
                bool reduced = Ui.ReducedMotion;
                try
                {
                    Ui.ReducedMotion = true;
                    Submit("pace");
                    yield return null;
                    Assert.IsTrue(value.Frozen(true));
                    Assert.AreEqual(DisplayStyle.Flex, controls.Q("gamepad-street-walk-motion").resolvedStyle.display);
                    Submit("walk-motion");
                    Submit("pace");
                    Assert.IsFalse(value.Frozen(true));
                    Assert.IsTrue(Ui.ReducedMotion);
                    Submit("reset");
                    Assert.IsTrue(value.Frozen(true));
                }
                finally { Ui.ReducedMotion = reduced; }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        sealed class RoomService : CityHighways.Net.IUgsPlatform
        {
            public readonly System.Collections.Generic.List<System.Action<
                System.Collections.Generic.List<CityHighways.Net.OpenLobby>, string>> Requests = new();
            public int Connections;
            public CityHighways.Net.INetTransport CreateHost(string name, int capacity) { Connections++; return null; }
            public CityHighways.Net.INetTransport JoinByCode(string code) { Connections++; return null; }
            public CityHighways.Net.INetTransport JoinById(string id) { Connections++; return null; }
            public void QueryLobbies(System.Action<System.Collections.Generic.List<CityHighways.Net.OpenLobby>,
                string> done, bool background = false) => Requests.Add(done);

            public void Respond(int request, string error, params CityHighways.Net.OpenLobby[] rooms) =>
                Requests[request](new System.Collections.Generic.List<CityHighways.Net.OpenLobby>(rooms), error);
        }

        [UnityTest]
        public IEnumerator UploadsFilterRepagesAndDiscardsOldControls()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Match uploads");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var snapshot = new ReportQueueView.Snapshot { SignedIn = true, Available = true };
                var nav = new ReportQueueView.Navigation();
                long now = System.DateTime.UtcNow.Ticks;
                for (int i = 0; i < 7; i++)
                    snapshot.Items.Add(new ReportQueueView.Item
                    {
                        Mode = "classic", Score = i, Created = now, Due = now + System.TimeSpan.TicksPerMinute,
                        Attempts = i % 2, Accepted = i == 5
                    });
                var transient = snapshot.Items[1];
                transient.Attempts = 4;
                transient.Issue = ReportIssue.Server;
                snapshot.Items[3].Issue = ReportIssue.Rejected;
                int sent = 0;
                var view = new ReportQueueView(snapshot, nav, () => Assert.Fail(), () => now,
                    retryNow: row => { Assert.AreSame(transient, row); sent++; return true; });
                view.style.width = 480;
                root.Add(view);
                yield return null;
                yield return null;
                int Count() => view.Query<VisualElement>("report-entry").ToList().Count;
                Assert.AreEqual(4, Count());
                var first = view.Q("report-entry");
                Assert.Greater(first.worldBound.height, 0);
                Assert.LessOrEqual(first.worldBound.xMax, view.worldBound.xMax + 1);
                var next = view.Q<Button>("gamepad-reports-next");
                SubmitRuleControl(view, next.name);
                Assert.AreEqual(3, Count());
                Assert.AreEqual(1, nav.Page);
                SubmitRuleControl(view, "gamepad-reports-retry");
                Assert.AreEqual(2, Count());
                Assert.AreEqual(0, nav.Page);
                Assert.IsNull(view.Q("gamepad-reports-next"));
                Assert.IsTrue(nav.Retries);
                SubmitRuleControl(view, "gamepad-reports-review");
                Assert.IsTrue(nav.Review);
                Assert.AreEqual(1, Count());
                var rejected = snapshot.Items[3];
                SubmitRuleControl(view, "gamepad-reports-details-" + rejected.Token);
                Assert.IsNotNull(view.Q("report-details"));
                Assert.AreEqual(DisplayStyle.None, view.Q("gamepad-reports-send-" + rejected.Token).style.display.value);
                SubmitRuleControl(view, "gamepad-reports-retry");
                Assert.IsNull(view.Q("report-details"));
                SubmitRuleControl(view, "gamepad-reports-details-" + transient.Token);
                yield return null;
                var send = view.Q<Button>("gamepad-reports-send-" + transient.Token);
                Assert.IsNotNull(send);
                Assert.Greater(send.layout.height, 0);
                Assert.LessOrEqual(send.worldBound.xMax, view.worldBound.xMax + 1);
                SubmitRuleControl(view, send.name);
                Assert.AreEqual(1, sent);
                Assert.IsFalse(send.enabledSelf);
                SubmitRuleControl(view, "gamepad-reports-all");
                using (var stale = NavigationSubmitEvent.GetPooled())
                {
                    stale.target = send;
                    send.SendEvent(stale);
                }
                Assert.AreEqual(1, sent);
                Assert.AreEqual(4, Count());
                view.RemoveFromHierarchy();
                using (var submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = next;
                    next.SendEvent(submit);
                }
                Assert.AreEqual(0, nav.Page);
                var page = new MenuClubPage(null, () => { }, null, () => new Replays.Entry[0]);
                root.Add(page.Root);
                yield return null;
                SubmitRuleControl(page.Root, "gamepad-clubs-tab-Reports");
                Assert.IsNotNull(page.Root.Q("report-queue"));
                SubmitRuleControl(page.Root, "gamepad-clubs-tab-Local");
                Assert.IsNull(page.Root.Q("report-queue"));
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator CloudReviewComparesRolesAndTrainingBeforeConfirmingEitherVersion()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Cloud profile choice");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string language = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                var local = new PlayerProfile { steamId = "123456", cityTeamMigrated = true };
                var cloud = new PlayerProfile { steamId = local.steamId, cityTeamMigrated = true,
                    cloudRevision = System.Guid.NewGuid().ToString("N") };
                ModeAccess.Solve(local, GameMode.Classic, 0);
                ModeAccess.Solve(cloud, GameMode.Coop, 0);
                ModeAccess.Solve(cloud, GameMode.Coop, 1);
                Assert.IsTrue(ModeAccess.Finish(cloud, GameMode.Coop, true));
                local.masteryDone.AddRange(new[] { "Foreman.1", "Bridger.1", "Official.1" });
                cloud.masteryDone.AddRange(new[] { "Lucky.1", "Insurer.1", "<b>private</b>" });
                var review = new CloudProfiles.Review(local, cloud);
                foreach (string code in new[] { "ru", "en" })
                {
                    bool ru = code == "ru";
                    LocalizationService.SetLanguage(code, savePreference: false);
                    int calls = 0;
                    var panel = new CloudProfileReview(review, _ => calls++);
                    panel.style.width = ru ? 320 : 800;
                    document.rootVisualElement.Add(panel);
                    SubmitRuleControl(panel, "gamepad-cloud-tab-4");
                    yield return null;
                    yield return null;
                    Assert.IsNotNull(panel.Q("device-copy").Q("cloud-role-Foreman"));
                    Assert.IsNotNull(panel.Q("cloud-copy").Q("cloud-role-Foreman"));
                    Assert.IsNull(panel.Q("device-copy").Q("cloud-role-Lucky"));
                    var next = panel.Q<Button>("gamepad-cloud-next");
                    Assert.LessOrEqual(next.worldBound.xMax, panel.worldBound.xMax + 1);
                    Assert.IsFalse(next.worldBound.Overlaps(panel.Q<Button>("gamepad-cloud-prev").worldBound));
                    SubmitRuleControl(panel, next.name);
                    Assert.IsNotNull(panel.Q("cloud-copy").Q("cloud-role-Lucky"));
                    panel.Query<Label>().ForEach(label => StringAssert.DoesNotContain("private", label.text));
                    SubmitRuleControl(panel, "gamepad-cloud-tab-5");
                    yield return null;
                    yield return null;
                    var device = panel.Q("device-copy");
                    var remote = panel.Q("cloud-copy");
                    Assert.IsFalse(device.worldBound.Overlaps(remote.worldBound));
                    Assert.IsNull(panel.Q("gamepad-cloud-next"));
                    StringAssert.Contains(ru ? "Закрыт" : "Locked", device.Q<Label>("cloud-mode-coop").text);
                    StringAssert.Contains(ru ? "Открыт" : "Open", remote.Q<Label>("cloud-mode-coop").text);
                    foreach (var side in new[] { device, remote })
                    {
                        Assert.IsNotNull(side.Q("learning-steps-magnate"));
                        Assert.IsNotNull(side.Q("learning-steps-classic"));
                        Assert.IsNotNull(side.Q("learning-steps-coop"));
                        Assert.LessOrEqual(side.worldBound.xMax, panel.worldBound.xMax + 1);
                    }
                    SubmitRuleControl(panel, "gamepad-cloud-device");
                    Assert.IsNotNull(panel.Q("cloud-training-warning"));
                    SubmitRuleControl(panel, "gamepad-cloud-cancel");
                    Assert.IsNotNull(panel.Q("cloud-mode-coop"));
                    SubmitRuleControl(panel, "gamepad-cloud-remote");
                    Assert.IsNull(panel.Q("cloud-training-warning"));
                    SubmitRuleControl(panel, "gamepad-cloud-cancel");
                    Assert.AreEqual(0, calls);
                    Assert.IsTrue(review.Matches());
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

        [UnityTest]
        public IEnumerator CloudReviewRefreshCancelsOldConfirmationAndKeepsTheComparisonUsable()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Cloud review check");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string original = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                foreach (string language in new[] { "ru", "en" })
                {
                    bool ru = language == "ru";
                    LocalizationService.SetLanguage(language, savePreference: false);
                    var local = new PlayerProfile { steamId = "123456", wallet = 25 };
                    var cloud = new PlayerProfile { steamId = local.steamId, wallet = 90,
                        cloudRevision = System.Guid.NewGuid().ToString("N") };
                    var review = new CloudProfiles.Review(local, cloud);
                    int checks = 0, writes = 0;
                    CloudProfiles.CheckState Check()
                    {
                        checks++;
                        return CloudProfiles.CheckState.Checking;
                    }
                    var panel = new CloudProfileReview(review, _ => writes++, Check);
                    panel.style.width = ru ? 320 : 800;
                    document.rootVisualElement.Add(panel);
                    yield return null;
                    yield return null;
                    var button = panel.Q<Button>("gamepad-cloud-check");
                    var hint = panel.Q<Label>("cloud-check-hint");
                    Assert.IsFalse(hint.worldBound.Overlaps(button.worldBound));
                    StringAssert.Contains(ru ? "Проверить" : "Check", button.text);
                    SubmitRuleControl(panel, "gamepad-cloud-tab-6");
                    SubmitRuleControl(panel, "gamepad-cloud-remote");
                    var old = panel.Q<Button>("gamepad-cloud-apply");
                    Assert.IsNotNull(old);
                    SubmitRuleControl(panel, "gamepad-cloud-check");
                    Assert.AreEqual(1, checks);
                    Assert.IsNull(old.panel);
                    Assert.IsNull(panel.Q("cloud-confirmation"));
                    Assert.IsFalse(button.enabledInHierarchy);
                    Assert.IsFalse(panel.Q<Button>("gamepad-cloud-remote").enabledInHierarchy);
                    Assert.IsFalse(panel.Q<Button>("gamepad-cloud-device").enabledInHierarchy);
                    StringAssert.Contains(ru ? "Проверяем" : "Checking", hint.text);
                    Assert.AreEqual(6, panel.SelectedTab);
                    foreach (var state in new[] { CloudProfiles.CheckState.TimedOut, CloudProfiles.CheckState.Unsupported,
                        CloudProfiles.CheckState.Failed, CloudProfiles.CheckState.Current })
                    {
                        panel.ShowCheck(state);
                        Assert.IsTrue(button.enabledInHierarchy);
                        Assert.IsTrue(panel.Q<Button>("gamepad-cloud-remote").enabledInHierarchy);
                        Assert.IsNotEmpty(hint.text);
                        Assert.AreEqual(0, writes);
                        StringAssert.Contains("90", panel.Q("cloud-copy").Q<Label>("cloud-wallet-balance").text);
                    }
                    SubmitRuleControl(panel, "gamepad-cloud-check");
                    Assert.AreEqual(2, checks);
                    panel.RemoveFromHierarchy();
                    var fresh = new PlayerProfile { steamId = local.steamId, wallet = 107,
                        cloudRevision = System.Guid.NewGuid().ToString("N") };
                    var updated = new CloudProfileReview(new CloudProfiles.Review(local, fresh),
                        _ => writes++, Check, panel.SelectedTab);
                    document.rootVisualElement.Add(updated);
                    updated.ShowCheck(CloudProfiles.CheckState.Updated);
                    Assert.AreEqual(6, updated.SelectedTab);
                    StringAssert.Contains("107", updated.Q("cloud-copy").Q<Label>("cloud-wallet-balance").text);
                    Assert.IsNull(updated.Q("gamepad-cloud-apply"));
                    Assert.AreEqual(0, writes);
                    Assert.IsTrue(review.Matches());
                    updated.RemoveFromHierarchy();
                }
            }
            finally
            {
                LocalizationService.SetLanguage(original, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator CloudReviewWalletShowsDifferentHistoriesWithEqualBalancesAndPreservesPage()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Wallet comparison");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string original = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                var local = new PlayerProfile { steamId = "123456", wallet = 25, earnedTotal = 80, cityTeamMigrated = true };
                var cloud = new PlayerProfile { steamId = local.steamId, wallet = 25, earnedTotal = 60,
                    cityTeamMigrated = true, cloudRevision = System.Guid.NewGuid().ToString("N") };
                for (int i = 1; i <= 6; i++)
                    local.history.Add(new WalletEntry
                    {
                        time = "2026-03-05 13:15", amount = -i, source = "shop", note = "private-" + i
                    });
                local.appliedActions.AddRange(new long[] { 914701, 914702, 914703 });
                cloud.appliedActions.AddRange(new long[] { 914702, 914704 });
                cloud.history.Add(local.history[0]);
                cloud.history.Add(new WalletEntry
                {
                    time = "private-time", amount = 25, source = "private-source", note = "<b>private-note</b>"
                });
                string before = JsonUtility.ToJson(local) + JsonUtility.ToJson(cloud);
                foreach (string language in new[] { "ru", "en" })
                {
                    bool ru = language == "ru";
                    LocalizationService.SetLanguage(language, savePreference: false);
                    int calls = 0;
                    var view = new CloudProfileReview(new CloudProfiles.Review(local, cloud), _ => calls++);
                    view.style.width = ru ? 320 : 800;
                    document.rootVisualElement.Add(view);
                    void Submit(string name) => SubmitRuleControl(view, "gamepad-cloud-" + name);
                    Submit("tab-6");
                    yield return null;
                    yield return null;
                    var device = view.Q("device-copy");
                    var remote = view.Q("cloud-copy");
                    StringAssert.Contains(ru ? "Баланс" : "Balance", device.Q<Label>("cloud-wallet-balance").text);
                    StringAssert.Contains("2", device.Q<Label>("cloud-receipts").text);
                    StringAssert.Contains("1", remote.Q<Label>("cloud-receipts").text);
                    StringAssert.Contains("5", device.Q<Label>("cloud-wallet-count").text);
                    StringAssert.Contains("1", remote.Q<Label>("cloud-wallet-count").text);
                    Assert.AreEqual(4, device.Query<Label>("cloud-wallet-entry").ToList().Count);
                    StringAssert.Contains("-6", device.Q<Label>("cloud-wallet-entry").text);
                    StringAssert.Contains("+25", remote.Q<Label>("cloud-wallet-entry").text);
                    foreach (var label in view.Query<Label>().ToList()) StringAssert.DoesNotContain("private", label.text);
                    if (ru) Assert.GreaterOrEqual(remote.worldBound.yMin, device.worldBound.yMax - 1);
                    else Assert.GreaterOrEqual(remote.worldBound.xMin, device.worldBound.xMax - 1);
                    Submit("next");
                    StringAssert.Contains("-2", view.Q("device-copy").Q<Label>("cloud-wallet-entry").text);
                    Assert.IsNull(view.Q("cloud-copy").Q("cloud-wallet-entry"));
                    Submit("remote");
                    StringAssert.Contains("5", view.Q<Label>("cloud-wallet-warning").text);
                    string warning = view.Q<Label>("cloud-receipt-warning").text;
                    StringAssert.Contains(ru ? "квитанций · 2" : "choice · 2", warning);
                    StringAssert.DoesNotContain("91470", warning);
                    Submit("cancel");
                    Assert.IsTrue(view.Q<Button>("gamepad-cloud-prev").enabledSelf);
                    Submit("device");
                    StringAssert.Contains("1", view.Q<Label>("cloud-wallet-warning").text);
                    StringAssert.Contains(ru ? "квитанций · 1" : "choice · 1",
                        view.Q<Label>("cloud-receipt-warning").text);
                    Submit("cancel");
                    Assert.AreEqual(0, calls);
                    Assert.AreEqual(before, JsonUtility.ToJson(local) + JsonUtility.ToJson(cloud));
                    view.RemoveFromHierarchy();
                }
            }
            finally
            {
                LocalizationService.SetLanguage(original, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator CloudReviewCancelsWithoutWritingAndRejectsDetachedConfirmation()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Cloud comparison");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var local = new PlayerProfile { steamId = "123456", wallet = 8 };
                var cloud = new PlayerProfile { steamId = local.steamId, wallet = 12,
                    cloudRevision = System.Guid.NewGuid().ToString("N") };
                for (int i = 0; i < 9; i++) cloud.owned.Add("unknown-" + i);
                int calls = 0;
                bool selected = true;
                var panel = new CloudProfileReview(new CloudProfiles.Review(local, cloud),
                    remote => { calls++; selected = remote; });
                panel.style.width = 800;
                document.rootVisualElement.Add(panel);
                yield return null;
                yield return null;
                var first = panel.Q("device-copy");
                var second = panel.Q("cloud-copy");
                Assert.AreEqual(first.worldBound.yMin, second.worldBound.yMin, 1);
                Assert.GreaterOrEqual(second.worldBound.xMin, first.worldBound.xMax - 1);
                panel.style.width = 420;
                yield return null;
                yield return null;
                Assert.GreaterOrEqual(second.worldBound.yMin, first.worldBound.yMax - 1);
                SubmitRuleControl(panel, "gamepad-cloud-tab-2");
                SubmitRuleControl(panel, "gamepad-cloud-next");
                Assert.IsTrue(panel.Q<Button>("gamepad-cloud-prev").enabledSelf);
                SubmitRuleControl(panel, "gamepad-cloud-remote");
                yield return null;
                Assert.IsNotNull(panel.Q("cloud-confirmation"));
                var old = panel.Q<Button>("gamepad-cloud-apply");
                SubmitRuleControl(panel, "gamepad-cloud-cancel");
                Assert.AreEqual(0, calls);
                Assert.IsTrue(panel.Q<Button>("gamepad-cloud-prev").enabledSelf);
                SubmitRuleControl(panel, "gamepad-cloud-device");
                Assert.IsFalse(panel.Contains(old));
                SubmitRuleControl(panel, "gamepad-cloud-apply");
                SubmitRuleControl(panel, "gamepad-cloud-apply");
                Assert.AreEqual(1, calls);
                Assert.IsFalse(selected);
                Assert.AreEqual(8, local.wallet);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator ConnectionCardShowsTwoIndependentDeadlinesAndDropsDetachedCancel()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Lobby wait");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            double now = 0;
            var hub = new CityHighways.Net.LoopbackHub();
            using var server = hub.CreateHost();
            using var guest = new CityHighways.Net.ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Guest", () => now);
            try
            {
                owner.SetActive(true);
                int cancels = 0;
                var root = document.rootVisualElement;
                root.style.width = 380;
                var view = new OnlineConnectionCard(guest, "Opening", false, () => cancels++);
                root.Add(view);
                yield return null;
                yield return null;
                var title = view.Q<Label>("online-connection-title");
                var clock = view.Q<Label>("online-connection-clock");
                var hint = view.Q<Label>("online-connection-hint");
                string initial = hint.text;
                Assert.AreEqual("Opening", title.text);
                StringAssert.Contains("30", clock.text);
                now = 11;
                view.Refresh();
                Assert.AreNotEqual(initial, hint.text);
                StringAssert.Contains("19", clock.text);
                guest.Poll();
                view.Refresh();
                Assert.AreNotEqual("Opening", title.text);
                StringAssert.Contains("15", clock.text);
                yield return null;
                Assert.Greater(view.Cancel.worldBound.height, 0);
                Assert.LessOrEqual(view.Cancel.worldBound.xMax, root.worldBound.xMax + 1);
                Assert.LessOrEqual(title.worldBound.xMax, clock.worldBound.xMin + 1);
                SubmitRuleControl(view, view.Cancel.name);
                Assert.AreEqual(1, cancels);
                view.RemoveFromHierarchy();
                using (var submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = view.Cancel;
                    view.Cancel.SendEvent(submit);
                }
                Assert.AreEqual(1, cancels);
                var returning = new OnlineConnectionCard(guest, "Rejoining", true, () => cancels++);
                root.Add(returning);
                Assert.AreNotEqual(title.text, returning.Q<Label>("online-connection-title").text);
                now += CityHighways.Net.ClientSession.HelloTimeoutSeconds;
                guest.Poll();
                returning.Refresh();
                Assert.AreEqual(DisplayStyle.None, returning.style.display.value);
                string failure = OnlineConnectionCard.Failure(guest, "private transport details");
                Assert.IsNotEmpty(failure);
                StringAssert.DoesNotContain("private", failure);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator RecoveryBannerReflectsOnlyDelayedRepliesAndNeverTakesInput()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Move recovery");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            double now = 0;
            var hub = new CityHighways.Net.LoopbackHub();
            using var host = new CityHighways.Net.HostSession(hub.CreateHost(), CityHighwaysApp.LoadMap, "Host");
            using var client = new CityHighways.Net.ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Guest", () => now);
            try
            {
                owner.SetActive(true);
                void Pump()
                {
                    for (int i = 0; i < 5; i++) { client.Poll(); host.Poll(); }
                }
                Pump();
                host.StartGame(new GameStartInfo
                {
                    players = new[] { "Host", "Guest" }, characters = new int[2],
                    seed = 9, config = new GameConfig()
                }, GameSetup.Maps[0].Path, 0);
                Pump();
                var root = document.rootVisualElement;
                root.style.width = 380;
                var hint = new VisualElement();
                root.Add(hint);
                var banner = new OnlineRecoveryBanner(8, hint);
                root.Add(banner);
                var bot = new SmartBot(41);
                Assert.IsTrue(host.Perform(g => bot.Act(g)).Success);
                Pump();
                Assert.IsTrue(client.Perform(g => bot.Act(g)).Success);
                banner.Tick(client, 0);
                Assert.AreEqual(DisplayStyle.None, banner.style.display.value);
                now = 2;
                banner.Tick(client, 0);
                yield return null;
                yield return null;
                Assert.AreEqual(Visibility.Hidden, hint.style.visibility.value);
                Assert.Greater(banner.worldBound.height, 0);
                var title = banner.Q<Label>("online-recovery-title");
                string waiting = title.text;
                banner.Query<VisualElement>().ForEach(child =>
                {
                    Assert.AreEqual(PickingMode.Ignore, child.pickingMode);
                    Assert.LessOrEqual(child.worldBound.xMax, root.worldBound.xMax + 1);
                });
                now = 6;
                client.Poll();
                banner.Tick(client, 0);
                Assert.AreNotEqual(waiting, title.text);
                Assert.AreEqual(1, client.SyncAttempt);
                int receipts = 0;
                client.HistoryChecked += check =>
                {
                    Assert.IsFalse(check.Unconfirmed);
                    string summary = banner.Receipt(check);
                    StringAssert.Contains(title.text, summary);
                    receipts++;
                };
                Pump();
                Assert.AreEqual(1, receipts);
                banner.Tick(client, 9);
                Assert.AreEqual(StyleKeyword.Null, hint.style.visibility.keyword);
                Assert.AreEqual(DisplayStyle.None, banner.style.display.value);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator CloudSyncPanelGatesManualSendAndHidesPreviousAccountDetails()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Cloud sync panel");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                int sends = 0;
                var panel = new CloudProfileReview.SyncBar(() => sends++);
                panel.style.width = 335;
                document.rootVisualElement.Add(panel);
                panel.ShowStatus(CloudProfiles.SyncState.Pending, 0, CloudProfiles.Issue.None, "", 3);
                yield return null;
                var sync = panel.Q<Button>("gamepad-cloud-sync");
                var detail = panel.Q<Label>("cloud-sync-detail");
                Assert.IsFalse(sync.worldBound.Overlaps(detail.worldBound));
                Assert.LessOrEqual(sync.worldBound.xMax, panel.worldBound.xMax + 1);
                SubmitRuleControl(panel, sync.name);
                Assert.AreEqual(1, sends);

                panel.ShowStatus(CloudProfiles.SyncState.Sending, 17, CloudProfiles.Issue.None, "", 3);
                yield return null;
                StringAssert.Contains("17", panel.Q<Label>("cloud-sync-caption").text);
                Assert.AreEqual(DisplayStyle.None, sync.resolvedStyle.display);
                panel.ShowStatus(CloudProfiles.SyncState.Retry, 49, CloudProfiles.Issue.Storage, "", 0);
                Assert.AreEqual(CloudProfileReview.RetryHint(CloudProfiles.Issue.Storage), detail.text);
                panel.ShowStatus(CloudProfiles.SyncState.Retry, 49, CloudProfiles.Issue.Network, "", 0);
                Assert.AreEqual(CloudProfileReview.RetryHint(CloudProfiles.Issue.Network), detail.text);
                panel.ShowStatus(CloudProfiles.SyncState.Retry, 49, CloudProfiles.Issue.Network, "12:34", 7);
                yield return null;
                StringAssert.Contains("12:34", detail.text);
                StringAssert.Contains("7", detail.text);
                StringAssert.Contains("49", panel.Q<Label>("cloud-sync-caption").text);
                Assert.AreEqual(DisplayStyle.None, sync.resolvedStyle.display);
                panel.ShowStatus(CloudProfiles.SyncState.Retry, 25, CloudProfiles.Issue.Account, "12:34", 0);
                StringAssert.DoesNotContain("12:34", detail.text);
                panel.ShowStatus(CloudProfiles.SyncState.Current, 0, CloudProfiles.Issue.None, "12:34", 0);
                StringAssert.Contains("12:34", detail.text);
                panel.ShowStatus(CloudProfiles.SyncState.Offline, 0, CloudProfiles.Issue.None, "12:34", 7);
                yield return null;
                Assert.IsEmpty(detail.text);
                Assert.AreEqual(DisplayStyle.None, detail.resolvedStyle.display);
                Assert.AreEqual(DisplayStyle.None, sync.resolvedStyle.display);
                Assert.AreEqual(1, sends);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator OnlineReturnShowsOnlyMatchDetailsAndKeepsActionsSeparate()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Return to match");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            var hub = new CityHighways.Net.LoopbackHub();
            var host = new CityHighways.Net.HostSession(hub.CreateHost(), CityHighwaysApp.LoadMap, "Host");
            var client = new CityHighways.Net.ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Guest");
            try
            {
                owner.SetActive(true);
                void Pump()
                {
                    for (int i = 0; i < 4; i++) { client.Poll(); host.Poll(); }
                }
                Pump();
                host.StartGame(new GameStartInfo
                {
                    players = new[] { "Host", "Guest" }, characters = new int[2],
                    seed = 42, config = new GameConfig()
                }, CampaignCatalog.All[0].Map, 0);
                Pump();
                Assert.IsTrue(client.InGame);
                var local = new PlayerProfile { campaignId = System.Guid.NewGuid().ToString("N") };
                var savedRoute = new OnlineMatchReturn.Route(local, "local:" + local.campaignId,
                    "account-id", "ugs-code:PRIVATE");
                var checkpoint = OnlineReturnCheckpoint.Create(savedRoute, client, 17, System.DateTime.UtcNow.Ticks);
                Assert.IsNotNull(checkpoint);
                client.Dispose();
                var route = new OnlineMatchReturn.Route(new PlayerProfile(), null, "account-id", "ugs-code:PRIVATE");
                var offer = OnlineMatchReturn.Capture(route, client, 17);
                int tries = 0, hidden = 0;
                var panel = offer.Panel(() => tries++, () => hidden++);
                panel.style.width = 345;
                document.rootVisualElement.Add(panel);
                yield return null;
                yield return null;
                panel.Query<Label>().ForEach(label =>
                {
                    StringAssert.DoesNotContain("PRIVATE", label.text);
                    StringAssert.DoesNotContain("account-id", label.text);
                });
                var retry = panel.Q<Button>("gamepad-return-match");
                var dismiss = panel.Q<Button>("gamepad-dismiss-return");
                Assert.Greater(retry.worldBound.height, 0);
                Assert.LessOrEqual(dismiss.worldBound.xMax, panel.worldBound.xMax + 1);
                Assert.LessOrEqual(dismiss.worldBound.yMax, panel.worldBound.yMax + 1);
                SubmitRuleControl(panel, retry.name);
                Assert.AreEqual(1, tries);
                Assert.AreEqual(0, hidden);
                SubmitRuleControl(panel, dismiss.name);
                yield return null;
                Assert.AreEqual(0, hidden);
                Assert.AreEqual(DisplayStyle.None, dismiss.parent.resolvedStyle.display);
                Assert.AreEqual(1, panel.Query<VisualElement>("online-forget-confirm").ToList().Count);
                var forget = panel.Q<Button>("gamepad-forget-return");
                var keep = panel.Q<Button>("gamepad-keep-return");
                Assert.IsFalse(keep.worldBound.Overlaps(forget.worldBound));
                Assert.LessOrEqual(forget.worldBound.yMax, panel.worldBound.yMax + 1);
                SubmitRuleControl(panel, keep.name);
                yield return null;
                Assert.IsNull(panel.Q("online-forget-confirm"));
                Assert.AreEqual(0, hidden);
                Assert.AreEqual(DisplayStyle.Flex, dismiss.parent.resolvedStyle.display);
                SubmitRuleControl(panel, dismiss.name);
                yield return null;
                SubmitRuleControl(panel, "gamepad-forget-return");
                Assert.AreEqual(1, hidden);
                Assert.AreEqual(1, tries);

                panel.RemoveFromHierarchy();
                checkpoint.unconfirmed = true;
                var restored = new OnlineMatchReturn(savedRoute, checkpoint);
                panel = restored.Panel(() => tries++, () => hidden++);
                panel.style.width = 345;
                document.rootVisualElement.Add(panel);
                yield return null;
                panel.Query<Label>().ForEach(label =>
                {
                    StringAssert.DoesNotContain("PRIVATE", label.text);
                    StringAssert.DoesNotContain("account-id", label.text);
                    StringAssert.DoesNotContain(checkpoint.fingerprint, label.text);
                });
                retry = panel.Q<Button>("gamepad-return-match");
                dismiss = panel.Q<Button>("gamepad-dismiss-return");
                Assert.IsFalse(retry.worldBound.Overlaps(dismiss.worldBound));
                Assert.LessOrEqual(dismiss.worldBound.yMax, panel.worldBound.yMax + 1);
                SubmitRuleControl(panel, dismiss.name);
                yield return null;
                Assert.AreEqual(1, hidden);
                Assert.IsFalse(panel.Q<Button>("gamepad-keep-return").worldBound
                    .Overlaps(panel.Q<Button>("gamepad-forget-return").worldBound));
                SubmitRuleControl(panel, "gamepad-forget-return");
                Assert.AreEqual(2, hidden);
                Assert.AreEqual(1, tries);
            }
            finally
            {
                host.Dispose();
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator OnlineRoomsIgnoreLateRepliesAndKeepAnInactiveSnapshotAfterFailure()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Room browser");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var service = new RoomService();
                var provider = service;
                var screen = new MenuOnlinePage(null, new GameSetup(), () => { }, () => provider);
                var root = screen.Root;
                root.style.width = 1380;
                root.style.height = 650;
                document.rootVisualElement.Add(root);
                yield return null;
                yield return null;
                void Submit(string name) => SubmitRuleControl(root, name);
                CityHighways.Net.OpenLobby Room(string id, int players) => new CityHighways.Net.OpenLobby
                {
                    Id = id, Name = id, Players = players, MaxPlayers = 5
                };
                Submit("gamepad-lobby-intro-action");
                Submit("gamepad-lobby-refresh");
                Assert.AreEqual(2, service.Requests.Count);
                service.Respond(1, null, Room("Alpha", 4), Room("Beta", 1), Room("Full", 5));
                service.Respond(0, "Late error");
                yield return null;
                Assert.IsNull(root.Q("lobby-failed"));
                Assert.IsTrue(root.Q<Button>("gamepad-room-enter-0").enabledSelf);
                Assert.IsFalse(root.Q<Button>("gamepad-room-enter-2").enabledSelf);
                var results = root.Q("gamepad-lobby-page-results");
                Assert.AreEqual(results[0].worldBound.yMin, results[1].worldBound.yMin, 1f);
                Assert.Greater(results[2].worldBound.yMin, results[0].worldBound.yMin);
                root.style.width = 920;
                yield return null;
                yield return null;
                Assert.Greater(results[1].worldBound.yMin, results[0].worldBound.yMin);
                Submit("gamepad-lobby-order");
                Assert.AreEqual("Beta", root.Q("lobby-room-0").Q<Label>().text);
                Submit("gamepad-lobby-free");
                Submit("gamepad-lobby-more");
                Assert.IsNull(root.Q("lobby-room-1"));
                var search = root.Q<TextField>("lobby-search-input");
                search.value = "missing";
                Assert.IsNull(root.Q("lobby-room-0"));
                Submit("gamepad-lobby-reset");
                Assert.AreEqual("", search.value);
                Assert.IsNotNull(root.Q("lobby-room-2"));
                search.value = "Beta";
                Submit("gamepad-lobby-refresh");
                service.Respond(2, "<b>Offline</b>");
                yield return null;
                var error = root.Q<Label>("lobby-failed-details");
                Assert.IsFalse(error.enableRichText);
                StringAssert.Contains("<b>Offline</b>", error.text);
                Assert.AreEqual("Beta", search.value);
                Assert.IsFalse(root.Q<Button>("gamepad-room-enter-0").enabledSelf);
                Assert.IsNull(root.Q("lobby-room-1"));
                Submit("gamepad-lobby-failed-action");
                service.Respond(3, null, Room("Beta", 2));
                Assert.IsNull(root.Q("lobby-failed"));
                Assert.IsTrue(root.Q<Button>("gamepad-room-enter-0").enabledSelf);
                Submit("gamepad-lobby-refresh");
                provider = new RoomService();
                service.Respond(4, null, Room("Beta", 2));
                Assert.IsNotNull(root.Q("lobby-changed"));
                Assert.IsNull(root.Q("gamepad-room-enter-0"));
                Submit("gamepad-lobby-changed-action");
                provider.Respond(0, null);
                Assert.IsNotNull(root.Q("lobby-empty"));
                Assert.AreEqual(0, service.Connections);
                Assert.AreEqual(0, provider.Connections);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator InvitationInputsRejectTruncationAndKeepDraftsAcrossMethods()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Invitation inputs");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var service = new RoomService();
                var root = new MenuOnlinePage(null, new GameSetup(), () => { }, () => service).Root;
                document.rootVisualElement.Add(root);
                yield return null;
                Assert.AreEqual(Profiles.Active.name, root.Q<Label>("online-profile-name").text);
                Assert.IsFalse(root.Q<Label>("online-profile-name").enableRichText);
                Assert.IsNotNull(root.Q("online-profile-portrait"));
                var code = root.Q<TextField>("online-code");
                var join = root.Q<Button>("gamepad-online-code-join");
                code.value = "1234567890123";
                yield return null;
                Assert.AreEqual(13, code.value.Length);
                Assert.IsFalse(join.enabledSelf);
                Assert.AreEqual(DisplayStyle.Flex, root.Q("online-code-validation").resolvedStyle.display);
                code.value = "new room";
                Assert.IsFalse(join.enabledSelf);
                code.value = "ABCDE";
                Assert.IsTrue(join.enabledSelf);
                SubmitRuleControl(root, "gamepad-connect-method-2");
                var address = root.Q<TextField>("online-address");
                var lan = root.Q<Button>("gamepad-online-address-join");
                address.value = "host.local:0";
                Assert.IsFalse(lan.enabledSelf);
                address.value = "host.local:27777";
                Assert.IsTrue(lan.enabledSelf);
                SubmitRuleControl(root, "gamepad-connect-method-0");
                yield return null;
                Assert.AreEqual("ABCDE", code.value);
                Assert.AreEqual("host.local:27777", address.value);
                Assert.AreEqual(DisplayStyle.None, root.Q("online-code-validation").resolvedStyle.display);
                document.rootVisualElement.Clear();
                var offline = new MenuOnlinePage(null, new GameSetup(), () => { }, () => null).Root;
                document.rootVisualElement.Add(offline);
                yield return null;
                SubmitRuleControl(offline, "gamepad-connect-method-0");
                SubmitRuleControl(offline, "gamepad-internet-to-lan");
                yield return null;
                Assert.AreEqual(DisplayStyle.Flex, offline.Q("online-lan").resolvedStyle.display);
                Assert.AreEqual(DisplayStyle.None, offline.Q("online-internet").resolvedStyle.display);
                Assert.IsEmpty(service.Requests);
                Assert.AreEqual(0, service.Connections);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator RecordChallengeRequiresConfirmationAndKeepsLockedModesInTheTour()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Record confirmation");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var profile = new PlayerProfile();
                var setup = new GameSetup { magnate = false, mapResourcePath = GameSetup.Maps[0].Path };
                var game = new Game(CityHighwaysApp.LoadMap(setup.mapResourcePath), new[] { "Sam", "Alex" }, new GameConfig(), 42);
                var bot = new SmartBot(42);
                for (int i = 0; game.Phase != GamePhase.GameOver && i < 3000; i++)
                    Assert.IsTrue(bot.Act(game).Success);
                Assert.AreEqual(GamePhase.GameOver, game.Phase);
                var file = Replays.Capture(game, setup, 12, false, 1);
                file.humans[1] = true;
                var ghost = Ghost.FromEntry(new Replays.Entry { id = file.id, author = file.author, authorScore = file.authorScore,
                    scenarioCode = 1, mode = file.mode, mapPath = file.mapPath, won = file.won }, false);
                ghost.Replay = file;
                // The map has only absolute drawing layers. A centred row collapses it to zero.
                var viewer = new ReplayView(null, file, () => { });
                root.Add(viewer.Root);
                foreach (float width in new[] { 800f, 1440f })
                {
                    viewer.Root.style.width = width;
                    viewer.Root.style.height = 520;
                    yield return null;
                    yield return null;
                    var board = viewer.Root.Q("replay-map");
                    Assert.Greater(board.layout.height, 200f);
                    Assert.Greater(board.layout.width, 360f);
                    Assert.AreEqual(board.layout.height, viewer.Root.Q("replay-sidebar").layout.height, 1f);
                }
                // The panel schedules verification every 16 ms, independently of the batch renderer's frame rate.
                float reviewDeadline = Time.realtimeSinceStartup + 15f;
                while (!viewer.Review.Done && Time.realtimeSinceStartup < reviewDeadline) yield return null;
                Assert.IsTrue(viewer.Review.Done, "Replay review timed out after 15 s: " + viewer.Review.Status);
                Assert.IsTrue(viewer.Review.CanLaunch(file), viewer.Review.Status);
                var slider = root.Q<Slider>("gamepad-replay-seek");
                var track = slider.Q("replay-track");
                Assert.Greater(track.layout.width, 80f);
                Assert.AreEqual(PickingMode.Ignore, track.pickingMode);
                Assert.AreEqual(PickingMode.Ignore, track.Q("replay-cursor").pickingMode);
                var scrub = slider.Q("replay-scrub");
                var midpoint = track.worldBound.center;
                using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = midpoint, button = 0 }))
                {
                    down.target = scrub;
                    scrub.SendEvent(down);
                }
                using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = midpoint, button = 0 }))
                {
                    up.target = scrub;
                    scrub.SendEvent(up);
                }
                Assert.AreEqual(file.Actions / 2f, slider.value, 1f);
                slider.value = 0;
                SubmitRuleControl(root, "gamepad-replay-round-next");
                Assert.AreEqual(viewer.Review.StartOf(1), slider.value);
                SubmitRuleControl(root, "gamepad-replay-round-next");
                Assert.AreEqual(viewer.Review.StartOf(2), slider.value);
                SubmitRuleControl(root, "gamepad-replay-round-prev");
                Assert.AreEqual(viewer.Review.StartOf(1), slider.value);

                slider.value = viewer.Review.StartOf(2) + 1;
                SubmitRuleControl(root, "gamepad-replay-round-start");
                Assert.AreEqual(viewer.Review.StartOf(2), slider.value);

                var review = new ReplayReview(file, CityHighwaysApp.LoadMap(file.mapPath));
                int starts = 0, tours = 0, pauses = 0;
                ReplayChallenge Add()
                {
                    root.Clear();
                    var card = new ReplayChallenge(ghost, profile, review, () => pauses++, () => starts++, () => tours++);
                    root.Add(card.Root);
                    return card;
                }
                var challenge = Add();
                yield return null;
                void Click() => SubmitRuleControl(root, "gamepad-replay-raid");
                Assert.AreEqual(ModeTour.UnlockCaption, root.Q<Button>("gamepad-replay-raid").text);
                Click();
                Click();
                Assert.AreEqual(1, tours);
                Assert.AreEqual(0, starts);
                Assert.AreEqual(0, ModeAccess.Progress(profile, GameMode.Classic));
                ModeAccess.Solve(profile, GameMode.Classic, 0);
                ModeAccess.Solve(profile, GameMode.Classic, 1);
                ModeAccess.Finish(profile, GameMode.Classic, true);
                challenge = Add();
                yield return null;
                Assert.AreEqual(DisplayStyle.None, root.Q<Button>("gamepad-replay-raid").style.display.value);
                while (!review.Done) review.Advance();
                challenge.Refresh();
                yield return null;
                Click();
                Assert.AreEqual(0, starts);
                Assert.IsTrue(challenge.Cancel());
                Assert.IsFalse(challenge.Cancel());
                Click();
                SubmitRuleControl(root, "gamepad-replay-cancel-raid");
                Assert.AreEqual(0, starts);
                Click();
                Click();
                Click();
                Assert.AreEqual(1, starts);
                Assert.AreEqual(1, tours);
                Assert.GreaterOrEqual(pauses, 2);
                challenge = Add();
                Click();
                file.authorSeat = -1;
                Click();
                Assert.AreEqual(1, starts);
                Assert.AreEqual(DisplayStyle.None, challenge.Root.style.display.value);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ArchiveRecordFiltersSeparateBoardsAndOfferOnlyPlayback()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Archived records");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string original = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                foreach (string language in new[] { "ru", "en" })
                {
                    bool ru = language == "ru";
                    LocalizationService.SetLanguage(language, savePreference: false);
                    var entries = new System.Collections.Generic.List<Replays.Entry>();
                    var paths = new[] { GameSetup.Maps[0].Path, GameSetup.RetiredParis, GameSetup.RetiredBerlin };
                    for (int i = 0; i < paths.Length; i++)
                        entries.Add(new Replays.Entry { author = "Guest", id = "board" + i, mode = "classic",
                            mapPath = paths[i], map = "Outdated", scenarioCode = 1, authorScore = 30 + i });
                    var view = new MenuClubPage(null, () => { }, null, () => entries);
                    var root = view.Root;
                    root.style.width = ru ? 420 : 1160;
                    root.style.height = 950;
                    document.rootVisualElement.Add(root);
                    yield return null;
                    void Submit(string id) => SubmitRuleControl(root, id);
                    VisualElement Rows() => root.Q("local-results");
                    Submit("gamepad-clubs-tab-Local");
                    Assert.AreEqual(3, Rows().childCount);
                    Assert.IsNotNull(Rows().Q<Button>("gamepad-record-raid-local-board0"));
                    Assert.IsNull(Rows().Q<Button>("gamepad-record-raid-local-board1"));
                    Assert.IsNull(Rows().Q<Button>("gamepad-record-raid-local-board2"));
                    Submit("gamepad-record-map-prev");
                    yield return null;
                    yield return null;
                    Assert.AreEqual(1, Rows().childCount);
                    Assert.IsNotNull(Rows().Q<Button>("gamepad-record-watch-local-board1"));
                    Assert.IsNotNull(root.Q("record-replay-only"));
                    var map = root.Q<Button>("gamepad-record-map");
                    StringAssert.Contains(ru ? "Париж" : "Paris", map.text);
                    Assert.IsFalse(map.worldBound.Overlaps(root.Q<Button>("gamepad-record-map-next").worldBound));
                    Submit("gamepad-record-map-prev");
                    Assert.AreEqual(1, Rows().childCount);
                    Assert.IsNotNull(Rows().Q<Button>("gamepad-record-watch-local-board2"));
                    StringAssert.Contains(ru ? "Берлин" : "Berlin", root.Q<Button>("gamepad-record-map").text);
                    Submit("gamepad-record-map-prev");
                    Assert.AreEqual(2, Rows().childCount);
                    var input = root.Q<TextField>("local-record-search-input");
                    input.value = ru ? "Париж" : "Paris";
                    Assert.AreEqual(1, Rows().childCount);
                    input.value = "";
                    Submit("gamepad-record-reset");
                    Assert.AreEqual(3, Rows().childCount);
                    Assert.IsNull(root.Q("record-replay-only"));
                    Submit("gamepad-record-map-next");
                    Assert.AreEqual(1, Rows().childCount);
                    Assert.IsNotNull(Rows().Q<Button>("gamepad-record-raid-local-board0"));

                    Submit("gamepad-clubs-tab-Club");
                    var body = root.Q<ScrollView>("clubs-scroll").contentContainer[0];
                    body.Clear();
                    var card = new VisualElement();
                    body.Add(card);
                    view.BuildCloudRecords(card, new[] {
                        new SocialCloud.RecordInfo { id = 48, name = "Guest", mode = "classic",
                            ruleCode = 0, mapPath = GameSetup.RetiredParis, mapName = "Old name" },
                        new SocialCloud.RecordInfo { id = 49, name = "Guest", mode = "coop",
                            ruleCode = 6, mapPath = GameSetup.RetiredBerlin, mapName = "Old name" }
                    }, true);
                    yield return null;
                    Assert.IsNull(card.Q<Button>("gamepad-record-raid-cloud-48"));
                    Assert.IsNull(card.Q<Button>("gamepad-record-raid-cloud-49"));
                    Assert.IsNotNull(card.Q<Button>("gamepad-record-watch-cloud-48"));
                    Assert.IsNotNull(card.Q<Button>("gamepad-record-watch-cloud-49"));
                    card.Q<TextField>("club-record-search-input").value = ru ? "Берлин" : "Berlin";
                    Assert.IsNull(card.Q<Button>("gamepad-record-watch-cloud-48"));
                    Assert.IsNotNull(card.Q<Button>("gamepad-record-watch-cloud-49"));
                    root.RemoveFromHierarchy();
                }
            }
            finally
            {
                LocalizationService.SetLanguage(original, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator RecordComparisonSurvivesRefreshAndNeverReopensAReplacedReplay()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Live standings");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string original = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                foreach (string language in new[] { "ru", "en" })
                {
                    bool ru = language == "ru";
                    LocalizationService.SetLanguage(language, savePreference: false);
                    var entries = new System.Collections.Generic.List<Replays.Entry>();
                    Replays.Entry Record(string name, string replay, int score) => new Replays.Entry
                    {
                        author = name, id = replay, authorScore = score, mode = "classic",
                        scenarioCode = 1, mapPath = GameSetup.Maps[0].Path
                    };
                    for (int i = 0; i < 8; i++) entries.Add(Record("Guest" + i, "old" + i, 100 - 10 * i));
                    var requests = new System.Collections.Generic.List<string>();
                    System.Action<ReplayFile> finish = null;
                    var view = new MenuClubPage(null, () => { }, null, () => entries, (ghost, done, failed) =>
                    {
                        requests.Add(ghost.ReplayId);
                        finish = done;
                    });
                    var root = view.Root;
                    root.style.width = ru ? 420 : 1160;
                    root.style.height = 980;
                    document.rootVisualElement.Add(root);
                    yield return null;
                    void Submit(string name) => SubmitRuleControl(root, name);
                    const string old = "record-standings-local-old6";
                    const string fresh = "record-standings-local-new6";
                    const string watch = "gamepad-record-watch-local-new6-vs-local-new0";
                    Submit("gamepad-clubs-tab-Local");
                    Submit("gamepad-local-page-next");
                    Submit("gamepad-record-compare-local-old6");
                    Submit("gamepad-" + old + "-jump");
                    Submit("gamepad-" + old + "-pick-0");
                    Submit("gamepad-record-watch-local-old6-vs-local-old0");
                    Assert.AreEqual(1, requests.Count);
                    var late = finish;
                    view.Rebuild();
                    Assert.AreEqual(5, root.Q(old + "-rows").childCount);
                    Assert.AreSame(root.Q(old), root.Q(old).parent[root.Q(old).parent.childCount - 1]);
                    Assert.IsNull(root.Q(old + "-change"));
                    Assert.IsNotNull(root.Q("gamepad-record-watch-local-old6-vs-local-old0"));

                    // Both new high scores replace their old replays and swap positions.
                    entries.Add(Record("guest6", "new6", 130));
                    entries.Add(Record("Guest0", "new0", 120));
                    view.Rebuild();
                    late(new ReplayFile());
                    yield return null;
                    yield return null;
                    Assert.IsNull(root.Q(old));
                    Assert.AreEqual(1, requests.Count);
                    Assert.AreEqual(6, root.Q("local-results").childCount);
                    Assert.IsNotNull(root.Q(watch));
                    StringAssert.Contains("+90", root.Q<Label>(fresh + "-change").text);
                    StringAssert.Contains("+20", root.Q<Label>(fresh + "-rival-change").text);
                    StringAssert.Contains(ru ? "Позади на 10" : "Behind by 10",
                        root.Q(fresh + "-detail").Q<Label>("record-details").text);
                    Assert.LessOrEqual(root.Q(fresh).worldBound.xMax, root.Q(fresh).parent.worldBound.xMax + 1);
                    Submit("gamepad-clubs-tab-Friends");
                    Submit("gamepad-clubs-tab-Local");
                    Assert.AreEqual(1, requests.Count);
                    Submit(watch);
                    Assert.AreEqual("new0", requests[1]);
                    entries.RemoveAll(e => e.author == "Guest0");
                    view.Rebuild();
                    Assert.IsNull(root.Q(watch));
                    Assert.IsNotNull(root.Q(fresh + "-missing"));
                    Submit("gamepad-" + fresh + "-rival");
                    Assert.IsNull(root.Q(fresh + "-missing"));
                    Assert.IsNotNull(root.Q("gamepad-record-watch-local-new6-vs-local-old1"));
                    Submit("gamepad-" + fresh + "-close");
                    view.Rebuild();
                    Assert.AreEqual(0, root.Q(fresh + "-detail").childCount);
                    Submit("gamepad-record-compare-local-new6");
                    view.Rebuild();
                    Assert.IsNull(root.Q(fresh));
                    root.RemoveFromHierarchy();
                }
            }
            finally
            {
                LocalizationService.SetLanguage(original, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator RecordComparisonSelectsHiddenOpponentsAndKeepsTheOriginalSearch()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Record rivals");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string original = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                foreach (string language in new[] { "ru", "en" })
                {
                    bool ru = language == "ru";
                    LocalizationService.SetLanguage(language, savePreference: false);
                    var entries = new System.Collections.Generic.List<Replays.Entry>();
                    for (int i = 0; i < 8; i++)
                        entries.Add(new Replays.Entry
                        {
                            id = "target" + i, mode = "coop", mapPath = GameSetup.Maps[0].Path,
                            scenarioCode = 2, coopDifficulty = 2, date = "2026-02-01",
                            author = i == 6 ? "Baseline" : i == 5 ? "<b>Near</b>" : "Guest " + i,
                            authorScore = 100 - 10 * i, won = i != 5
                        });
                    int requests = 0;
                    System.Action<ReplayFile> finish = null;
                    System.Action<string> fail = null;
                    var view = new MenuClubPage(null, () => { }, null, () => entries, (ghost, done, error) =>
                    {
                        requests++;
                        finish = done;
                        fail = error;
                    });
                    var root = view.Root;
                    root.style.width = ru ? 420 : 1160;
                    root.style.height = 980;
                    document.rootVisualElement.Add(root);
                    yield return null;
                    void Submit(string name) => SubmitRuleControl(root, name);
                    Submit("gamepad-clubs-tab-Local");
                    var search = root.Q<TextField>("local-record-search-input");
                    search.value = "Baseline";
                    const string id = "record-standings-local-target6";
                    const string controls = "gamepad-" + id;
                    const string watch = "gamepad-record-watch-local-target6-vs-local-target";
                    const string toggle = "gamepad-record-compare-local-target6";
                    VisualElement Detail() => root.Q(id + "-detail");
                    Assert.AreEqual(1, root.Q("local-results").childCount);
                    Submit(toggle);
                    Assert.IsNull(root.Q(controls + "-pick-6"));
                    Assert.AreEqual(0, Detail().childCount);
                    Submit(controls + "-rival");
                    yield return null;
                    yield return null;
                    var first = Detail().Q<Button>(watch + "5");
                    Assert.IsNotNull(first);
                    Assert.IsNotNull(Detail().Q<Button>("gamepad-record-raid-local-target6-vs-local-target5"));
                    Assert.IsNull(Detail().Q<Button>("gamepad-record-compare-local-target5"));
                    var nameLabel = Detail().Q<Label>("record-player");
                    Assert.IsFalse(nameLabel.enableRichText);
                    StringAssert.Contains("<b>Near</b>", nameLabel.text);
                    var info = Detail().Q<Label>("record-details").text;
                    StringAssert.Contains(ru ? "Впереди на 10" : "Ahead by 10", info);
                    StringAssert.Contains(ru ? "Поражение" : "Loss", info);
                    Assert.LessOrEqual(first.worldBound.xMax, Detail().worldBound.xMax + 1);
                    Assert.LessOrEqual(root.Q(controls + "-pick-7").worldBound.xMax, root.Q(id).worldBound.xMax + 1);
                    Assert.AreEqual(0, requests);
                    Submit(watch + "5");
                    Assert.AreEqual(1, requests);
                    Assert.IsFalse(first.enabledSelf);
                    Submit(controls + "-pick-7");
                    // A late response must not call the missing application or open the first rival.
                    finish(new ReplayFile());
                    Assert.IsTrue(Detail().Q<Button>(watch + "7").enabledSelf);
                    Assert.IsNull(first.panel);
                    Assert.IsNotNull(Detail().Q(watch + "7"));
                    StringAssert.Contains(ru ? "Позади на 10" : "Behind by 10", Detail().Q<Label>("record-details").text);
                    Submit(controls + "-jump");
                    Assert.IsNotNull(Detail().Q(watch + "7"));
                    Submit(controls + "-pick-0");
                    Assert.IsNotNull(Detail().Q(watch + "0"));
                    Assert.IsNull(Detail().Q(watch + "7"));
                    Submit(watch + "0");
                    Assert.AreEqual(2, requests);
                    Submit(controls + "-close");
                    fail("Stale response");
                    Assert.IsFalse(root.Query<Label>().ToList().Exists(label => label.text == "Stale response"));
                    Assert.AreEqual(0, Detail().childCount);
                    Assert.AreEqual("Baseline", search.value);
                    Submit(controls + "-rival");
                    Submit(toggle);
                    Assert.IsNull(root.Q(id));
                    foreach (var entry in entries) entry.mapPath = GameSetup.RetiredBerlin;
                    view.Rebuild();
                    Submit(toggle);
                    Submit(controls + "-rival");
                    Assert.IsNotNull(Detail().Q(watch + "5"));
                    Assert.IsNull(Detail().Q("gamepad-record-raid-local-target6-vs-local-target5"));
                    root.Q<TextField>("local-record-search-input").value = "Guest";
                    Assert.IsNull(root.Q(id));
                    root.RemoveFromHierarchy();
                }
            }
            finally
            {
                LocalizationService.SetLanguage(original, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator RecordComparisonKeepsRanksAcrossSearchAndJumpsBetweenPages()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Compare records");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string original = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                foreach (string language in new[] { "ru", "en" })
                {
                    bool ru = language == "ru";
                    LocalizationService.SetLanguage(language, savePreference: false);
                    var entries = new System.Collections.Generic.List<Replays.Entry>();
                    for (int i = 0; i < 7; i++)
                        entries.Add(new Replays.Entry { author = i == 6 ? Profiles.Active.name : "Rival " + i,
                            id = "rank" + i, mode = "classic", mapPath = GameSetup.RetiredParis,
                            scenarioCode = 1, authorScore = 100 - 10 * i, won = i >= 5 });
                    var view = new MenuClubPage(null, () => { }, null, () => entries);
                    var root = view.Root;
                    root.style.width = ru ? 420 : 1160;
                    root.style.height = 950;
                    document.rootVisualElement.Add(root);
                    yield return null;
                    void Submit(string id) => SubmitRuleControl(root, id);
                    const string id = "record-standings-local-rank6";
                    const string toggle = "gamepad-record-compare-local-rank6";
                    string Summary() => root.Q<Label>(id + "-summary").text;
                    Submit("gamepad-clubs-tab-Local");
                    Submit("gamepad-local-page-next");
                    Submit(toggle);
                    StringAssert.Contains(ru ? "Место 7 из 7" : "Rank 7 of 7", Summary());
                    Assert.IsNull(root.Q("gamepad-record-raid-local-rank6"));
                    Assert.AreEqual(2, root.Q(id + "-rows").childCount);
                    Assert.IsNotNull(root.Q(id + "-selected"));
                    Submit("gamepad-" + id + "-jump");
                    Assert.AreEqual(5, root.Q(id + "-rows").childCount);
                    Assert.IsNull(root.Q(id + "-selected"));
                    Submit("gamepad-" + id + "-jump");
                    yield return null;
                    yield return null;
                    var panel = root.Q(id);
                    Assert.IsNotNull(panel.Q(id + "-selected"));
                    Assert.LessOrEqual(panel.worldBound.xMax, panel.parent.worldBound.xMax + 1);
                    Assert.Greater(panel.worldBound.yMin, root.Q(toggle).worldBound.yMax - 1);
                    Submit(toggle);
                    Assert.IsNull(root.Q(id));
                    root.Q<TextField>("local-record-search-input").value = "40";
                    Assert.AreEqual(1, root.Q("local-results").childCount);
                    Submit(toggle);
                    StringAssert.Contains("60", Summary());
                    Submit("gamepad-local-mine");
                    Assert.IsNull(root.Q(id));
                    Submit(toggle);
                    StringAssert.Contains(ru ? "Место 7 из 7" : "Rank 7 of 7", Summary());
                    Submit("gamepad-record-wins");
                    Submit(toggle);
                    StringAssert.Contains(ru ? "Место 2 из 2" : "Rank 2 of 2", Summary());
                    Assert.IsNull(root.Q("gamepad-" + id + "-jump"));

                    // Exercise both cloud list builders with a snapshot and no Steam login.
                    foreach (bool club in new[] { false, true })
                    {
                        Submit(club ? "gamepad-clubs-tab-Club" : "gamepad-clubs-tab-Friends");
                        var body = root.Q<ScrollView>("clubs-scroll").contentContainer[0];
                        body.Clear();
                        var card = new VisualElement();
                        body.Add(card);
                        SocialCloud.RecordInfo Record(long number, int rules) => new SocialCloud.RecordInfo
                        {
                            id = number, name = "User" + number, playerId = "account" + number,
                            mapPath = GameSetup.Maps[0].Path, mode = "coop", ruleCode = rules, score = (int)number
                        };
                        view.BuildCloudRecords(card, new[] { Record(1, 2), Record(2, 2), Record(3, 1) }, club);
                        Assert.IsNull(card.Q("gamepad-record-compare-cloud-3"));
                        string prefix = club ? "club-record" : "friend-record";
                        card.Q<TextField>(prefix + "-search-input").value = "User1";
                        Assert.AreEqual(1, card.Q(prefix + "-results").childCount);
                        Assert.IsNotNull(card.Q("gamepad-record-compare-cloud-1"));
                        Assert.IsNotNull(card.Q("gamepad-record-watch-cloud-1"));
                        Assert.IsNotNull(card.Q("gamepad-record-raid-cloud-1"));
                    }
                    root.RemoveFromHierarchy();
                }
            }
            finally
            {
                LocalizationService.SetLanguage(original, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator LocalRecordsRememberPageAndFilterTheBestReplayPerPlayer()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Local records");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                int opened = 0;
                var entries = new System.Collections.Generic.List<Replays.Entry>();
                var view = new MenuClubPage(null, () => { }, () => opened++, () => entries);
                var root = view.Root;
                root.style.width = 1380;
                root.style.height = 980;
                document.rootVisualElement.Add(root);
                yield return null;
                void Submit(string id) => SubmitRuleControl(root, id);
                VisualElement Results() => root.Q("local-results");
                string First() => Results()[0].Q<Label>().text;

                Submit("gamepad-clubs-tab-Local");
                Assert.IsNotNull(root.Q("local-overview"));
                Assert.IsNull(Results());
                Submit("gamepad-local-stats");
                Assert.AreEqual(1, opened);

                for (int i = 0; i < 9; i++)
                    entries.Add(new Replays.Entry
                    {
                        author = i == 0 ? Profiles.Active.name : "Guest " + i,
                        mapPath = "A", map = "East", id = "test" + i,
                        mode = i % 2 == 0 ? "classic" : "coop", scenarioCode = 1,
                        won = i % 3 == 0, authorScore = 100 - i, date = $"2026-12-{10 + i}"
                    });
                // A lower replay of the same rules must not replace the record.
                entries.Add(new Replays.Entry { author = Profiles.Active.name, mapPath = "A", map = "East",
                    id = "older", mode = "classic", scenarioCode = 1, authorScore = 42 });
                view.Rebuild();
                yield return null;
                Assert.AreEqual(6, Results().childCount);
                StringAssert.Contains("100", First());
                Submit("gamepad-local-page-next");
                Assert.AreEqual(3, Results().childCount);
                Submit("gamepad-clubs-tab-Friends");
                Submit("gamepad-clubs-tab-Local");
                Assert.AreEqual(3, Results().childCount);
                Submit("gamepad-local-sort-Points");
                StringAssert.Contains("100", First());
                Submit("gamepad-local-sort-Recent");
                StringAssert.Contains("Guest 8", First());
                Submit("gamepad-record-mode-classic");
                Submit("gamepad-record-wins");
                Assert.AreEqual(2, Results().childCount);
                Submit("gamepad-local-mine");
                Assert.AreEqual(1, Results().childCount);
                StringAssert.Contains("100", First());
                root.Q<TextField>("local-record-search-input").value = "absent";
                Assert.AreEqual(0, Results().childCount);
                Submit("gamepad-record-reset");
                Assert.AreEqual(6, Results().childCount);
                Assert.AreEqual("", root.Q<TextField>("local-record-search-input").value);
                Assert.AreEqual(10, entries.Count);

                entries.Clear();
                // Three rule sets on one board, a different active board and an archived replay.
                var maps = new[] { GameSetup.Maps[0].Path, GameSetup.Maps[0].Path, GameSetup.Maps[0].Path,
                    GameSetup.Maps[1].Path, GameSetup.RetiredParis };
                for (int i = 0; i < maps.Length; i++)
                    entries.Add(new Replays.Entry
                    {
                        author = "Guest", id = "board" + i, mode = "coop", mapPath = maps[i],
                        scenarioCode = i == 2 ? 2 : 1, coopDifficulty = i == 1 ? 2 : 1, authorScore = 41 + i
                    });
                view.Rebuild();
                Submit("gamepad-record-mode-coop");
                Assert.AreEqual(maps.Length, Results().childCount);
                Submit("gamepad-record-map-prev"); // Other maps
                Assert.AreEqual(1, Results().childCount);
                StringAssert.Contains("45", First());
                Submit("gamepad-record-map-prev");
                Assert.AreEqual(1, Results().childCount);
                StringAssert.Contains("44", First());
                Submit("gamepad-record-map-prev");
                Assert.AreEqual(3, Results().childCount);
                Submit("gamepad-record-scenario-next");
                Assert.AreEqual(2, Results().childCount);
                Submit("gamepad-record-difficulty-next");
                Assert.AreEqual(1, Results().childCount);
                StringAssert.Contains("41", First());
                Submit("gamepad-record-wins");
                Assert.AreEqual(0, Results().childCount);
                Submit("gamepad-record-wins");
                Submit("gamepad-record-difficulty-prev");
                Submit("gamepad-record-difficulty-prev");
                StringAssert.Contains("42", First());
                Submit("gamepad-clubs-tab-Club");

                // Render the club board in isolation without Steam, including records beyond the old cutoff.
                var body = root.Q<ScrollView>("clubs-scroll").contentContainer[0];
                body.Clear();
                var records = new SocialCloud.RecordInfo[19];
                for (int i = 0; i < records.Length; i++)
                    records[i] = new SocialCloud.RecordInfo
                    {
                        id = i + 1, mode = "classic", ruleCode = 1, name = "Member-" + i,
                        mapPath = GameSetup.Maps[0].Path, score = 80 + i
                    };
                var card = new VisualElement();
                body.Add(card);
                view.BuildCloudRecords(card, records, true);
                yield return null;
                VisualElement Club() => card.Q("club-record-results");
                Assert.AreEqual(6, Club().childCount);
                StringAssert.Contains("Member-18", Club()[0].Q<Label>().text);
                Submit("gamepad-club-record-more");
                Submit("gamepad-club-record-more");
                Submit("gamepad-club-record-more");
                Assert.AreEqual(19, Club().childCount);
                var input = card.Q<TextField>("club-record-search-input");
                input.value = "Member-0";
                Assert.AreEqual(1, Club().childCount);
                input.value = "";
                Assert.AreEqual(6, Club().childCount);
                Submit("gamepad-clubs-tab-Local");
                Assert.AreEqual(1, Results().childCount);
                StringAssert.Contains("42", First());
                Submit("gamepad-record-mode-classic");
                Assert.IsNull(root.Q("gamepad-record-difficulty"));
                Submit("gamepad-record-reset");
                Assert.AreEqual(maps.Length, Results().childCount);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator MaskedInvitesAllowCopyWithoutRevealingAndForgetVisibilityOnDetach()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Invitation visibility");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                bool allowed = false;
                int copies = 0;
                var row = MenuInvitation.Display("test-invite", "ABCD123", "test-copy", "Copy", () =>
                {
                    if (!allowed) return false;
                    copies++;
                    return true;
                });
                root.Add(row);
                yield return null;
                var preview = row.Q<Label>("test-invite-value");
                var copy = row.Q<Button>("test-copy");
                string mask = preview.text;
                Assert.AreNotEqual("ABCD123", mask);
                Assert.IsFalse(preview.enableRichText);
                SubmitRuleControl(row, "test-copy");
                Assert.AreEqual("Copy", copy.text);
                Assert.AreEqual(0, copies);
                allowed = true;
                SubmitRuleControl(row, "test-copy");
                Assert.AreEqual(1, copies);
                Assert.AreEqual(mask, preview.text);
                SubmitRuleControl(row, "gamepad-test-invite-show");
                Assert.AreEqual("ABCD123", preview.text);
                row.RemoveFromHierarchy();
                root.Add(row);
                yield return null;
                Assert.AreEqual(mask, preview.text);
                Assert.AreEqual("Copy", copy.text);
                Assert.AreEqual(1, copies);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator ProfileExperienceAndPersonalLogStayUsableAtNarrowWidths()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Profile details");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var host = new VisualElement();
                host.style.width = 920;
                host.style.flexShrink = 0;
                root.Add(host);
                var profile = new PlayerProfile { games = 5, wins = 3, dailyTotal = 1 };
                bool expanded = false;
                var xp = MenuProfilePage.ExperiencePanel(profile, false, value => expanded = value);
                host.Add(xp);
                GameMode? opened = null;
                var journal = new ProfileJournal(new[]
                {
                    new GameStat { mode = "classic", results = new[]
                        { new PlayerStat { kind = "human", guest = true, name = "Player" } } },
                    new GameStat { mode = "coop", results = new[]
                        { new PlayerStat { kind = "human", playerId = "p", name = "Player", total = 16 } } },
                    new GameStat { mode = "magnate", results = new[]
                        { new PlayerStat { kind = "human", playerId = "p", name = "Player", total = 21 } } }
                }, "p");
                var panel = MenuProfilePage.JournalPanel(journal, mode => opened = mode);
                host.Add(panel);
                yield return null;
                yield return null;
                var details = xp.Q("profile-xp-sources");
                Assert.AreEqual(DisplayStyle.None, details.resolvedStyle.display);
                SubmitRuleControl(xp, "gamepad-profile-xp");
                yield return null;
                Assert.IsTrue(expanded);
                Assert.AreEqual(DisplayStyle.Flex, details.resolvedStyle.display);
                Assert.AreEqual("+100", details.Q<Label>("profile-xp-games").text);
                Assert.AreEqual("+90", details.Q<Label>("profile-xp-wins").text);
                Assert.IsNull(panel.Q<Button>("gamepad-profile-log-classic"));
                SubmitRuleControl(panel, "gamepad-profile-log-coop");
                Assert.AreEqual(GameMode.Coop, opened);
                host.style.width = 330;
                yield return null;
                yield return null;
                var first = panel.Q("profile-log-magnate");
                var second = panel.Q("profile-log-classic");
                Assert.GreaterOrEqual(second.worldBound.yMin, first.worldBound.yMax - 1);
                Assert.LessOrEqual(first.worldBound.xMax, panel.worldBound.xMax + 1);
                SubmitRuleControl(panel, "gamepad-profile-log-magnate");
                Assert.AreEqual(GameMode.Magnate, opened);
                SubmitRuleControl(xp, "gamepad-profile-xp");
                Assert.IsFalse(expanded);
                Assert.AreEqual(5, profile.games);
                Assert.AreEqual(3, profile.wins);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator ProfileCardsContainTheirActionsAfterSearchScrollAndResize()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Profile card bounds");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            bool reduced = Ui.ReducedMotion;
            try
            {
                Ui.ReducedMotion = true;
                owner.SetActive(true);
                var page = new MenuProfilePage(GameSetup.CreateDefault(), () => { }, () => { });
                var root = page.Root;
                root.style.position = Position.Absolute;
                root.style.left = root.style.top = 0;
                root.style.width = 1240;
                root.style.height = 700;
                document.rootVisualElement.Add(root);

                IEnumerator Settle()
                {
                    for (int i = 0; i < 5; i++) yield return null;
                }
                void CheckCards(string className, bool cases)
                {
                    var cards = root.Query<VisualElement>(className: className).ToList();
                    Assert.IsNotEmpty(cards);
                    if (cases) Assert.AreEqual(3, cards.Count);
                    var first = cards[0].worldBound;
                    float baseline = 0;
                    for (int i = 0; i < cards.Count; i++)
                    {
                        var card = cards[i];
                        Rect bounds = card.worldBound;
                        Assert.Greater(bounds.width, 0, card.name);
                        Assert.Greater(bounds.height, 0, card.name);
                        for (int j = 0; j < i; j++)
                            Assert.IsFalse(bounds.Overlaps(cards[j].worldBound), card.name + " / " + cards[j].name);
                        var button = card.Q<Button>();
                        if (cases)
                        {
                            Assert.IsNotNull(button, card.name);
                            Assert.AreEqual(first.yMin, bounds.yMin, 1.5f, card.name);
                            Assert.AreEqual(first.yMax, bounds.yMax, 1.5f, card.name);
                            if (i == 0) baseline = button.worldBound.yMax;
                            Assert.AreEqual(baseline, button.worldBound.yMax, 1.5f, card.name);
                        }
                        if (button == null) continue;
                        Assert.GreaterOrEqual(button.worldBound.yMin, bounds.yMin - 1, card.name);
                        Assert.LessOrEqual(button.worldBound.yMax, bounds.yMax + 1, card.name);
                        Assert.LessOrEqual(button.worldBound.xMax, bounds.xMax + 1, card.name);
                    }
                }

                yield return Settle();
                SubmitRuleControl(root, "profile-tab-collection");
                yield return Settle();
                CheckCards("collection-case", true);
                SubmitRuleControl(root, "profile-tab-achievements");
                yield return Settle();
                var search = root.Q<TextField>("achievement-search");
                Assert.IsNotNull(search);
                var scroll = root.Q<ScrollView>();
                foreach (float width in new[] { 1240f, 880f, 620f, 1240f })
                {
                    root.style.width = width;
                    yield return Settle();
                    scroll.scrollOffset = new Vector2(0, scroll.verticalScroller.highValue * .5f);
                    yield return null;
                    CheckCards("achievement-card", false);
                }
                search.value = "not-a-goal-435";
                yield return Settle();
                Assert.AreEqual(DisplayStyle.None, root.Q("achievement-grid").resolvedStyle.display);
                search.value = "";
                yield return Settle();
                CheckCards("achievement-card", false);
                SubmitRuleControl(root, "profile-tab-collection");
                yield return Settle();
                CheckCards("collection-case", true);
            }
            finally
            {
                Ui.ReducedMotion = reduced;
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator CampaignWeekKeepsEveryActionInsideItsDayAfterWrapping()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Weekly archive");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var scroll = new ScrollView(ScrollViewMode.Vertical);
                scroll.style.height = 600;
                var days = MainMenuView.WeekRow();
                scroll.Add(days);
                document.rootVisualElement.Add(scroll);
                for (int i = 0; i < 7; i++)
                    days.Add(MainMenuView.WeekTile(i, $"2026-12-{26 - i}", "Амстердам",
                        i == 1 ? "120" : "Нет результата", i == 1, i == 0 ? null : new Button { text = "Тренировка" }));

                foreach (int width in new[] { 1350, 620, 1350 })
                {
                    days.style.width = width;
                    yield return null;
                    yield return null;
                    Assert.AreEqual(width == 620, days[6].worldBound.yMin > days[0].worldBound.yMin + 1);
                    foreach (var tile in days.Children())
                    {
                        float bottom = tile.worldBound.yMin;
                        foreach (var child in tile.Children())
                        {
                            Assert.Greater(child.worldBound.height, 0, tile.name);
                            Assert.GreaterOrEqual(child.worldBound.yMin, bottom - 1, tile.name);
                            bottom = child.worldBound.yMax;
                        }
                        Assert.LessOrEqual(bottom, tile.worldBound.yMax + 1, tile.name);
                    }
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator HistoryRestoresModePageAndNavigatesOnlyFilteredMatches()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("History navigation");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var id = Profiles.EnsurePlayerId(Profiles.Book);
                var games = new System.Collections.Generic.List<GameStat>();
                for (int i = 1; i <= 19; i++)
                    games.Add(new GameStat
                    {
                        mode = i == 19 ? "coop" : "classic", coop = i == 19,
                        map = "East", date = $"2026-12-{i:00} 10:00",
                        results = new[] { new PlayerStat { kind = "human", name = "Test",
                            playerId = id, winner = i % 2 == 0, total = i } }
                    });
                var root = new StatsView(() => { }, () => Assert.Fail("Unexpected reset"), GameMode.Classic, games).Root;
                root.style.width = 1380;
                root.style.height = 980;
                root.style.flexShrink = 0;
                document.rootVisualElement.Add(root);
                yield return null;
                yield return null;

                void Submit(string name) => SubmitRuleControl(root, name);
                string Range() => root.Q<Label>("stats-history-range").text;
                string Position() => root.Q<Label>("stats-match-position").text;
                var rows = root.Q("stats-history-results");
                Assert.AreEqual(15, rows.childCount);
                Assert.AreEqual(rows[0].worldBound.yMin, rows[2].worldBound.yMin, 1f);
                Assert.Greater(rows[3].worldBound.yMin, rows[0].worldBound.yMin);
                Submit("gamepad-history-older");
                Assert.AreEqual("16–18 / 18", Range());
                Submit("gamepad-stats-compare");
                Submit("gamepad-stats-history");
                Assert.AreEqual("16–18 / 18", Range());
                Submit("gamepad-mode-tab-coop");
                Assert.AreEqual("1–1 / 1", Range());
                Submit("gamepad-mode-tab-classic");
                Assert.AreEqual("16–18 / 18", Range());
                Submit("gamepad-history-filter-Wins");
                Assert.AreEqual("1–9 / 9", Range());
                Submit("gamepad-history-top");
                Assert.AreEqual("1 / 9", Position());
                Assert.IsFalse(root.Q("gamepad-stats-match-newer").enabledSelf);
                Submit("gamepad-stats-match-older");
                Assert.AreEqual("2 / 9", Position());
                Assert.IsTrue(root.Q("stats-match-summary").Query<Label>().ToList()
                    .Exists(label => label.text.Contains("16.12 10:00")));
                Submit("gamepad-stats-match-newer");
                Assert.AreEqual("1 / 9", Position());
                Submit("gamepad-stats-close-summary");
                Assert.AreEqual("1–9 / 9", Range());
                Assert.IsTrue(root.Q("gamepad-history-top").enabledInHierarchy);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator PersonalHistoryCombinesResultsRecordsAndSearchWithoutChangingProfile()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Personal history");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                string id = Profiles.EnsurePlayerId(Profiles.Book);
                var profile = Profiles.Active;
                int gamesBefore = profile.games;
                GameStat Game(string place, int points, bool won, bool guest = false) => new GameStat
                {
                    mode = "classic", map = place, date = "2026-12-24 10:00", replay = "",
                    results = new[] { new PlayerStat
                    {
                        guest = guest, name = "Test", kind = "human", playerId = guest ? "" : id,
                        total = points, winner = won, roadPoints = points
                    } }
                };
                var games = new System.Collections.Generic.List<GameStat>
                {
                    Game("East", 12, true), Game("West", 7, false),
                    Game("North", 25, false), Game("Guest", 90, true, true)
                };
                var view = new StatsView(() => { }, () => Assert.Fail("Unexpected reset"), GameMode.Classic, games);
                var root = view.Root;
                root.style.width = 1080;
                root.style.height = 700;
                document.rootVisualElement.Add(root);
                yield return null;
                yield return null;
                int Rows() => root.Q("stats-history-results").childCount;
                void Submit(string name) => SubmitRuleControl(root, name);
                Assert.AreEqual(3, Rows());
                Assert.AreEqual(3, view.Journal.Count);
                Assert.AreEqual(StatsView.Progress("inspect", 25, "24.12 10:00"), root.Q<Button>("gamepad-history-top").text);
                Submit("gamepad-history-filter-Records");
                Assert.AreEqual(2, Rows());
                Submit("gamepad-history-filter-Losses");
                Assert.AreEqual(1, Rows());
                Submit("gamepad-history-filter-Wins");
                Assert.AreEqual(1, Rows());
                Assert.AreEqual(StatsView.Progress("inspect", 12, "24.12 10:00"), root.Q<Button>("gamepad-history-top").text);
                var search = root.Q<TextField>("stats-history-search");
                search.value = "West";
                float deadline = Time.realtimeSinceStartup + 3;
                while (Rows() > 0 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.AreEqual(0, Rows());
                Submit("gamepad-history-reset");
                Assert.AreEqual(4, Rows());
                Assert.AreEqual("", search.value);
                yield return null;
                Submit("gamepad-history-top");
                yield return null;
                Assert.IsNotNull(root.Q("stats-match-summary"));
                Assert.IsFalse(search.enabledInHierarchy);
                Submit("gamepad-stats-close-summary");
                yield return null;
                Assert.IsNull(root.Q("stats-match-summary"));
                Assert.IsTrue(search.enabledInHierarchy);
                Assert.AreEqual(4, Rows());
                Assert.AreEqual(gamesBefore, profile.games);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        static void SubmitRuleControl(VisualElement root, string name)
        {
            var control = root.Q<VisualElement>(name);
            Assert.IsNotNull(control, name);
            Assert.IsTrue(control.enabledInHierarchy, name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = control;
            control.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator CampaignCheckpointCardsShareTopAndWrapAtSmallWidths()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var target = new RenderTexture(800, 520, 24);
            target.Create();
            settings.targetTexture = target;
            var owner = new GameObject("Campaign comparison");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N") + ".json");
            try
            {
                owner.SetActive(true);
                var mission = CampaignCatalog.All[10];
                var setup = mission.CreateSetup("Player", "local:0123456789abcdef0123456789abcdef", false);
                var game = new Game(CityHighwaysApp.LoadMap(mission.Map), setup.PlayerNames(),
                    setup.CreateConfig(), mission.Seed, setup.ResolveCharacters(new System.Random(mission.Seed)));
                SaveFileStorage.Write(path, new SaveFile { setup = setup, game = game.CreateSave() });
                var state = CampaignCheckpointReview.Read(path, setup.campaignOwner, 10);
                Assert.IsTrue(state.Available);
                var pair = Ui.Row();
                pair.style.flexWrap = Wrap.Wrap;
                pair.style.width = 700;
                var first = state.Card(false);
                var second = state.Card(true);
                pair.Add(first);
                pair.Add(second);
                document.rootVisualElement.Add(pair);
                yield return null;
                yield return null;
                Assert.Greater(first.worldBound.height, 0);
                Assert.AreEqual(first.worldBound.yMin, second.worldBound.yMin, 1);
                Assert.GreaterOrEqual(second.worldBound.xMin, first.worldBound.xMax - 1);
                pair.style.width = 380;
                yield return null;
                yield return null;
                Assert.GreaterOrEqual(second.worldBound.yMin, first.worldBound.yMax - 1);
                Assert.LessOrEqual(second.worldBound.xMax, pair.worldBound.xMax + 1);
            }
            finally
            {
                SaveFileStorage.Delete(path);
                settings.targetTexture = null;
                target.Release();
                Object.Destroy(owner);
                Object.Destroy(target);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator CoopDispatchPreservesOpeningRolesAndRejectsStaleCommands()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var target = new RenderTexture(800, 520, 24);
            target.Create();
            settings.targetTexture = target;
            var owner = new GameObject("Coop dispatch");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var mission = CampaignCatalog.All[10];
                var setup = mission.CreateSetup("Player", "local:0123456789abcdef0123456789abcdef", false);
                var game = new Game(CityHighwaysApp.LoadMap(mission.Map), setup.PlayerNames(),
                    setup.CreateConfig(), mission.Seed, setup.ResolveCharacters(new System.Random(mission.Seed)));
                var bot = ClassicBotFactory.Create(15, ClassicBotDifficulty.Standard);
                for (int i = 0; i < 20 && game.Phase == GamePhase.SetupContracts; i++)
                    Assert.IsTrue(bot.Act(game).Success);
                var id = game.CityOrders[0].Contract.Id;
                var plan = new CoopOrderPlan();
                plan.Assign(id, true, 1, game.Players.Count);
                int changes = 0;
                bool active = true;
                var frame = new CoopDispatch(game, -1, id, plan, true, () => active, () => changes++, () => { });
                frame.style.width = 620;
                frame.style.maxHeight = 390;
                document.rootVisualElement.Add(frame);
                yield return null;
                yield return null;
                Assert.IsFalse(frame.Q<Button>("gamepad-dispatch-lead-1").enabledSelf);
                SubmitRuleControl(frame, "gamepad-dispatch-lead-0");
                yield return null;
                Assert.AreEqual(0, plan.Seat(id, false));
                Assert.IsFalse(frame.Q<Button>("gamepad-dispatch-support-0").enabledSelf);
                SubmitRuleControl(frame, "gamepad-dispatch-tab-Route");
                yield return null;
                SubmitRuleControl(frame, "gamepad-dispatch-tab-Suggestions");
                yield return null;
                Assert.AreEqual(1, changes);
                var done = frame.Q<Button>("gamepad-dispatch-done");
                Assert.Greater(done.worldBound.height, 0);
                Assert.LessOrEqual(done.worldBound.yMax, frame.worldBound.yMax + 1);
                SubmitRuleControl(frame, "gamepad-dispatch-reset");
                yield return null;
                Assert.AreEqual(-1, plan.Seat(id, false));
                Assert.AreEqual(1, plan.Seat(id, true));
                SubmitRuleControl(frame, "gamepad-dispatch-tab-Roles");
                yield return null;
                active = false;
                SubmitRuleControl(frame, "gamepad-dispatch-lead-0");
                Assert.AreEqual(2, changes);
                Assert.AreEqual(-1, plan.Seat(id, false));
            }
            finally
            {
                settings.targetTexture = null;
                target.Release();
                Object.Destroy(owner);
                Object.Destroy(target);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator CampaignPanelKeepsGoalsAndMedalsSeparateFromTeamContracts()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var target = new RenderTexture(800, 520, 24);
            target.Create();
            settings.targetTexture = target;
            var owner = new GameObject("Campaign live objectives");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                foreach (int index in new[] { 2, 10 })
                {
                    var mission = CampaignCatalog.All[index];
                    var setup = mission.CreateSetup("Player", "local:0123456789abcdef0123456789abcdef", false);
                    var game = new Game(CityHighwaysApp.LoadMap(mission.Map), setup.PlayerNames(),
                        setup.CreateConfig(), mission.Seed, setup.ResolveCharacters(new System.Random(mission.Seed)));
                    var phase = game.Phase;
                    bool closed = false;
                    var frame = CampaignMissionPanel.Live(mission, game, () => closed = true, out var refresh);
                    frame.style.width = 480;
                    frame.style.maxHeight = 340;
                    document.rootVisualElement.Add(frame);
                    yield return null;
                    yield return null;
                    Assert.IsNotNull(frame.Q("campaign-required"));
                    Assert.AreEqual(mission.Coop, frame.Q("campaign-crisis-forecast") != null);
                    SubmitRuleControl(frame, "gamepad-mission-medals");
                    yield return null;
                    for (int tier = 1; tier <= 3; tier++)
                        Assert.IsNotNull(frame.Q("campaign-medal-tier-" + tier));
                    SubmitRuleControl(frame, "gamepad-mission-company");
                    refresh();
                    yield return null;
                    for (int seat = 0; seat < mission.Seats; seat++)
                        Assert.AreEqual(mission.Coop || seat == 0, frame.Q("campaign-contribution-" + seat) != null);
                    var back = frame.Q<Button>("gamepad-mission-back");
                    Assert.Greater(back.worldBound.height, 0);
                    Assert.LessOrEqual(back.worldBound.yMax, frame.worldBound.yMax + 1);
                    SubmitRuleControl(frame, "gamepad-mission-back");
                    Assert.IsTrue(closed);
                    Assert.AreEqual(phase, game.Phase);
                    frame.RemoveFromHierarchy();
                }
            }
            finally
            {
                settings.targetTexture = null;
                target.Release();
                Object.Destroy(owner);
                Object.Destroy(target);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator MagnateResultsKeepActionsVisibleAndSwitchStatsWithoutChangingScores()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var target = new RenderTexture(800, 520, 24);
            target.Create();
            settings.targetTexture = target;
            var owner = new GameObject("Magnate result tabs");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var players = new MagnatePlayer[5];
                for (int i = 0; i < players.Length; i++)
                    players[i] = new MagnatePlayer { Index = i, Name = "Company " + i, Score = 50 - i,
                        TollIn = i, TollOut = 3, HubFees = 12, Confiscated = 1, Thefts = 2 };
                var frame = MenuSkin.MatchDialog("magnate-results", 886, out var body);
                body.Add(MagnateView.ResultsBoard(players));
                var close = new Button { text = "Menu" };
                close.style.flexShrink = 0;
                frame.Add(close);
                document.rootVisualElement.Add(frame);
                yield return null;
                yield return null;
                Assert.AreEqual("3", frame.Q<Label>("magnate-stat-loss-0").text);
                var scroll = frame.Q<ScrollView>("magnate-results-scroll");
                Assert.Greater(scroll.verticalScroller.highValue, 0);
                Assert.LessOrEqual(close.worldBound.yMax, document.rootVisualElement.worldBound.yMax + 1);
                Assert.GreaterOrEqual(close.worldBound.yMin, scroll.worldBound.yMax - 1);
                SubmitRuleControl(frame, "gamepad-magnate-results-economy");
                yield return null;
                Assert.AreEqual("-3", frame.Q<Label>("magnate-stat-net-0").text);
                Assert.AreEqual("0", frame.Q<Label>("magnate-stat-net-3").text);
                Assert.AreEqual("+1", frame.Q<Label>("magnate-stat-net-4").text);
                Assert.IsNull(frame.Q("magnate-stat-loss-0"));
                SubmitRuleControl(frame, "gamepad-magnate-results-deliveries");
                yield return null;
                Assert.IsNotNull(frame.Q("magnate-stat-loss-0"));
                Assert.AreEqual(50, players[0].Score);
                Assert.AreEqual(12, players[0].HubFees);
            }
            finally
            {
                settings.targetTexture = null;
                target.Release();
                Object.Destroy(owner);
                Object.Destroy(target);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator RoadAnimationRepaintsOnAnActivePanelWithoutChangingTheTreeDuringDraw()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Road demonstration repaint");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            bool oldMotion = Ui.ReducedMotion;
            try
            {
                Ui.ReducedMotion = false;
                owner.SetActive(true);
                var demo = new RoadBuildAnimation(640, 130, 3, Color.cyan);
                var canvas = demo.Q("rules-road-canvas");
                var caption = demo.Q<Label>("rules-road-caption");
                int paints = 0;
                canvas.generateVisualContent += _ => paints++;
                document.rootVisualElement.Add(demo);
                yield return null;
                yield return null;
                Assert.Greater(canvas.contentRect.width, 56);
                SubmitRuleControl(demo, "gamepad-road-restart");
                demo.Advance(3 * RoadBuildAnimation.PieceTime, false);
                Assert.AreEqual(3, demo.Stage);
                SubmitRuleControl(demo, "gamepad-road-pause");
                Assert.IsFalse(demo.Playing);
                string built = caption.text;
                yield return null;
                yield return null;
                int atRoad = paints;
                SubmitRuleControl(demo, "gamepad-road-next");
                Assert.AreEqual(4, demo.Stage);
                Assert.AreNotEqual(built, caption.text);
                Assert.IsFalse(demo.Q<Button>("gamepad-road-next").enabledSelf);
                demo.style.width = 318;
                yield return null;
                yield return null;
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    Assert.Greater(paints, atRoad, "The highway should be painted by UI Toolkit");
                Assert.AreEqual(4, demo.Stage);
                SubmitRuleControl(demo, "gamepad-road-previous");
                Assert.AreEqual(built, caption.text);
                SubmitRuleControl(demo, "gamepad-road-pause");
                Assert.IsTrue(demo.Playing);
                Ui.ReducedMotion = true;
                demo.Advance(.1f, true);
                Assert.IsFalse(demo.Playing);
                SubmitRuleControl(demo, "gamepad-road-restart");
                Assert.AreEqual(0, demo.Stage);
                demo.Advance(3, true);
                Assert.AreEqual(0, demo.Stage);
                yield return null;
                yield return null;
                Assert.AreEqual(DisplayStyle.None, demo.Q<Button>("gamepad-road-pause").resolvedStyle.display);
                Assert.AreSame(caption, demo.Q<Label>("rules-road-caption"));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Ui.ReducedMotion = oldMotion;
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator RoadPaymentKeepsCancelVisibleAndSubmitsOnlyTheChosenOffer()
        {
            var setup = GameSetup.CreateCoopTraining(null, "Player");
            var game = new Game(CityHighwaysApp.LoadMap(setup.mapResourcePath), setup.PlayerNames(),
                setup.CreateConfig(), GameSetup.CoopTrainingSeed);
            var road = game.Map.Roads[0];
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Road choice");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var offers = new[] { new PaymentOption(Resource.Asphalt, 0), new PaymentOption(Resource.Concrete, 0),
                    new PaymentOption(Resource.Gravel, 0), new PaymentOption(Resource.Steel, 0),
                    new PaymentOption(Resource.Machinery, game.BuildCost(road)) };
                int submitted = 0, cancelled = 0;
                PaymentOption? selected = null;
                var panel = GameView.RoadPaymentPanel(game, road, offers, false, true,
                    choice => { submitted++; selected = choice; }, () => cancelled++);
                var frame = new VisualElement();
                frame.style.width = 380;
                frame.style.height = 340;
                frame.style.flexShrink = 0;
                document.rootVisualElement.Add(frame);
                frame.Add(panel);
                yield return null;
                yield return null;
                var cancel = panel.Q<Button>("gamepad-road-cancel");
                var scroll = panel.Q<ScrollView>("payment-options");
                Assert.Greater(scroll.layout.height, 0);
                Assert.Greater(scroll.verticalScroller.highValue, 0);
                Assert.LessOrEqual(scroll.worldBound.yMax, cancel.worldBound.yMin + 1);
                Assert.LessOrEqual(cancel.worldBound.yMax, frame.worldBound.yMax);
                Assert.AreEqual(0, submitted);
                SubmitRuleControl(panel, cancel.name);
                Assert.AreEqual(1, cancelled);
                Assert.AreEqual(0, submitted);
                SubmitRuleControl(panel, "gamepad-road-free");
                Assert.AreEqual(1, submitted);
                Assert.IsFalse(selected.HasValue);
                SubmitRuleControl(panel, "gamepad-road-pay-Steel");
                Assert.AreEqual(2, submitted);
                Assert.AreEqual(Resource.Steel, selected.Value.Resource);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator CargoRulesAndGameShareDistinctPixelIconsForEveryKind()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Cargo legend");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = MenuRulesPage.BuildForGame(new GameConfig(), () => { }, GameMode.Magnate);
                root.style.width = 1240;
                root.style.height = 800;
                root.style.flexShrink = 0;
                document.rootVisualElement.Add(root);
                yield return null;
                yield return null;
                SubmitRuleControl(root, "gamepad-rules-section-1");
                yield return null;
                yield return null;
                var icons = new System.Collections.Generic.HashSet<Sprite>();
                foreach (CargoKind kind in System.Enum.GetValues(typeof(CargoKind)))
                {
                    var icon = CargoIcons.Get(kind);
                    Assert.IsNotNull(icon, kind.ToString());
                    Assert.IsTrue(icons.Add(icon), kind.ToString());
                    Assert.AreEqual(FilterMode.Point, icon.texture.filterMode);
                    var rules = root.Q<Label>("cargo-icon-" + kind);
                    Assert.IsNotNull(rules, kind.ToString());
                    Assert.Greater(rules.layout.width, 0);
                    Assert.AreEqual("", rules.text);
                    Assert.AreSame(icon, rules.style.backgroundImage.value.sprite);
                    Assert.AreSame(icon, CargoIcons.Chip(kind, 18).style.backgroundImage.value.sprite);
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator RulesExamplesSupportUndoResetAndReturnToArticle()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Interactive rules examples");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var config = new GameConfig();
                var root = MenuRulesPage.BuildForGame(config, () => { }, GameMode.Classic);
                root.style.width = 1220;
                root.style.height = 720;
                root.style.flexShrink = 0;
                document.rootVisualElement.Add(root);
                yield return null;
                yield return null;
                SubmitRuleControl(root, "gamepad-rules-section-4");
                yield return null;
                SubmitRuleControl(root, "gamepad-rules-example-Toll");
                yield return null;
                yield return null;
                var first = root.Q<Label>("example-link-ax");
                Assert.IsNotNull(first);
                string start = first.text;
                SubmitRuleControl(root, "gamepad-toll-road-ax");
                Assert.AreNotEqual(start, first.text);
                SubmitRuleControl(root, "gamepad-toll-undo");
                Assert.AreEqual(start, first.text);
                SubmitRuleControl(root, "gamepad-toll-tie");
                foreach (string route in new[] { "toll-route-0", "toll-route-1" })
                    StringAssert.StartsWith("✓", root.Q<Label>(route).text);
                SubmitRuleControl(root, "gamepad-toll-blocked");
                Assert.AreSame(first, root.Q<Label>("example-link-ax"));
                SubmitRuleControl(root, "gamepad-rules-example-reset");
                yield return null;
                yield return null;
                Assert.AreEqual(start, root.Q<Label>("example-link-ax").text);
                Assert.IsFalse(root.Q<Button>("gamepad-toll-undo").enabledSelf);
                SubmitRuleControl(root, "gamepad-rules-example-close");
                Assert.IsNull(root.Q("rules-example-overlay"));
                SubmitRuleControl(root, "gamepad-rules-section-5");
                yield return null;
                var demo = root.Q<RoadBuildAnimation>();
                Assert.IsNotNull(demo);
                SubmitRuleControl(root, "gamepad-rules-example-Highway");
                yield return null;
                yield return null;
                Assert.IsFalse(demo.enabledInHierarchy);
                SubmitRuleControl(root, "gamepad-highway-threshold");
                SubmitRuleControl(root, "gamepad-highway-add");
                SubmitRuleControl(root, "gamepad-highway-upgrade");
                var verdict = root.Q<Label>("example-verdict");
                string late = verdict.text;
                SubmitRuleControl(root, "gamepad-highway-early");
                Assert.AreNotEqual(late, verdict.text);
                SubmitRuleControl(root, "gamepad-rules-example-close");
                yield return null;
                Assert.IsTrue(demo.enabledInHierarchy);
                Assert.AreSame(demo, root.Q<RoadBuildAnimation>());
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator RulesLinksPreserveModeAndLeaveMatchSettingsUntouched()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Rules links");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var config = new GameConfig().MakeCooperative();
                int original = config.CoopCrisisMax;
                var root = MenuRulesPage.Build(config, () => { });
                root.style.flexShrink = 0;
                root.style.width = 1380;
                root.style.height = 980;
                document.rootVisualElement.Add(root);
                yield return null;
                yield return null;
                SubmitRuleControl(root, "gamepad-mode-tab-classic");
                SubmitRuleControl(root, "gamepad-rules-section-3");
                yield return null;
                foreach (var term in RulesGlossary.All(config))
                    Assert.IsNotNull(root.Q("gamepad-rules-term-" + term.Id), term.Id);
                SubmitRuleControl(root, "gamepad-rules-term-crisis");
                Assert.AreEqual("rules-page-coop", root.name);
                SubmitRuleControl(root, "gamepad-mode-tab-classic");
                yield return null;
                SubmitRuleControl(root, "gamepad-rules-term-contract");
                yield return null;
                var article = root.Q<ScrollView>("rules-article-scroll");
                var links = root.Q("rules-section-links");
                Assert.IsFalse(article.Contains(links));
                Assert.AreEqual("5 / 11", links.Q<Label>("rules-position").text);
                Assert.GreaterOrEqual(links.worldBound.yMin + 1, article.worldBound.yMax);
                SubmitRuleControl(root, "gamepad-rules-next");
                Assert.AreEqual("6 / 11", links.Q<Label>("rules-position").text);
                SubmitRuleControl(root, "gamepad-rules-previous");
                SubmitRuleControl(root, "gamepad-mode-tab-coop");
                SubmitRuleControl(root, "gamepad-rules-section-1");
                yield return null;
                SubmitRuleControl(root, "gamepad-rules-team-2");
                var hard = CooperativeDifficulty.Apply(new GameConfig(), CoopDifficultyKind.Hard);
                for (int n = 2; n <= 5; n++)
                    Assert.AreEqual(string.Format(LocalizationService.Get("rules.team.target"), hard.CoopOrdersToWin(n)),
                        article.Q<Label>("rules-target-" + n).text);
                Assert.AreEqual(original, config.CoopCrisisMax);
                Assert.AreEqual(0, config.CoopDifficulty);
                SubmitRuleControl(root, "gamepad-mode-tab-classic");
                Assert.AreEqual("5 / 11", links.Q<Label>("rules-position").text);
                var search = root.Q<TextField>();
                string query = LocalizationService.Get("menu.rules.010");
                search.value = query;
                yield return null;
                Assert.AreEqual(DisplayStyle.None, links.resolvedStyle.display);
                SubmitRuleControl(root, "gamepad-rules-hit-0");
                yield return null;
                SubmitRuleControl(root, "gamepad-rules-results");
                Assert.AreEqual(query, search.value);
                search.value = "";
                root.style.width = 620;
                root.style.height = 520;
                yield return null;
                yield return null;
                Assert.AreEqual(DisplayStyle.Flex, links.resolvedStyle.display);
                Assert.Greater(article.verticalScroller.highValue, 0);
                Assert.LessOrEqual(links.worldBound.yMax, root.worldBound.yMax + 1);
                Assert.GreaterOrEqual(links.worldBound.yMin + 1, article.worldBound.yMax);

                root.RemoveFromHierarchy();
                config.CoopCrisisMax = 19;
                var live = MenuRulesPage.BuildForGame(config, () => { }, GameMode.Coop);
                document.rootVisualElement.Add(live);
                yield return null;
                SubmitRuleControl(live, "gamepad-rules-section-1");
                Assert.IsNull(live.Q("gamepad-rules-team-2"));
                StringAssert.Contains("19", live.Q<Label>("rules-crisis-threshold").text);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator RulesReaderKeepsItsArticleAndSearchAcrossResize()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Responsive rules reader");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = MenuRulesPage.Build(new GameConfig(), () => { });
                root.style.flexShrink = 0f;
                root.style.height = 600f;
                root.style.width = 720f;
                document.rootVisualElement.Add(root);
                yield return null;
                yield return null;
                var contents = root.Q<Button>("gamepad-rules-contents");
                var article = root.Q<ScrollView>("rules-article-scroll");
                var tree = root.Q<ScrollView>("rules-navigation-scroll");
                var search = root.Q<TextField>();
                Assert.IsNotNull(contents);
                Assert.IsNotNull(search);
                Assert.AreEqual(DisplayStyle.Flex, contents.resolvedStyle.display);
                Assert.AreEqual(DisplayStyle.None, tree.resolvedStyle.display);
                var original = article.contentContainer[0];
                Submit(contents);
                yield return null;
                yield return null;
                Assert.AreEqual(DisplayStyle.Flex, tree.resolvedStyle.display);
                Assert.AreEqual(DisplayStyle.None, article.resolvedStyle.display);
                Submit(contents);
                yield return null;
                Assert.AreSame(original, article.contentContainer[0]);
                Assert.AreEqual(DisplayStyle.Flex, article.resolvedStyle.display);

                Submit(contents);
                yield return null;
                search.value = "demo";
                yield return null;
                Assert.AreEqual(DisplayStyle.None, tree.resolvedStyle.display);
                Assert.AreEqual(DisplayStyle.Flex, article.resolvedStyle.display);
                var results = article.contentContainer[0];
                Assert.AreNotSame(original, results);
                foreach (float width in new[] { 1228f, 1380f, 720f })
                {
                    root.style.width = width;
                    yield return null;
                    yield return null;
                    Assert.AreEqual(width > 1000 ? DisplayStyle.Flex : DisplayStyle.None, tree.resolvedStyle.display);
                    Assert.AreEqual(DisplayStyle.Flex, article.resolvedStyle.display);
                    Assert.AreSame(results, article.contentContainer[0]);
                    Assert.AreEqual("demo", search.value);
                    Assert.Greater(article.contentViewport.layout.width, 350f);
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }

            static void Submit(Button button)
            {
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = button;
                button.SendEvent(submit);
            }
        }

        [UnityTest]
        public IEnumerator NewGameModesSupportDirectSubmitAndPreserveSetup()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("New game mode smoke");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var setup = new GameSetup { magnate = false, cooperative = true, scenario = 1 };
                var slot = new PlayerSlot { name = "Player" };
                setup.players.Add(slot);
                var map = setup.mapResourcePath;
                int changes = 0;
                var picker = new MainMenuView.ModePicker(setup, () => changes++);
                document.rootVisualElement.Add(picker);
                yield return null;
                Assert.AreEqual(GameMode.Coop, picker.Selected);

                void Submit(string key)
                {
                    var button = picker.Q<UnityEngine.UIElements.Button>("new-game-mode-" + key);
                    Assert.IsNotNull(button);
                    Assert.IsTrue(button.focusable);
                    using var submit = NavigationSubmitEvent.GetPooled();
                    submit.target = button;
                    button.SendEvent(submit);
                    Assert.AreEqual(button.text, picker.SelectedTitle);
                }

                Submit("classic");
                Assert.IsFalse(setup.magnate);
                Assert.IsFalse(setup.cooperative);
                Submit("classic");
                Assert.AreEqual(1, changes);
                Submit("magnate");
                Assert.IsTrue(setup.magnate);
                Assert.IsFalse(setup.cooperative);
                Submit("coop");
                Assert.IsFalse(setup.magnate);
                Assert.IsTrue(setup.cooperative);
                Assert.AreEqual(3, changes);
                Assert.AreSame(slot, setup.players[0]);
                Assert.AreEqual(map, setup.mapResourcePath);
                Assert.AreEqual(1, setup.scenario);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator GuidedBookFollowsBothExercisesWithoutStartingTrainingOrSolvingOnSkip()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Mode tour");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var profile = new PlayerProfile();
                var practice = new BookPractice(profile, (mode, task) => ModeAccess.Solve(profile, mode, task));
                int launches = 0, exits = 0;
                VisualElement Page() => PlayerBookView.Build(PlayerBookView.LessonPage(GameMode.Coop),
                    _ => { }, () => { }, mode => { Assert.AreEqual(GameMode.Coop, mode); launches++; },
                    null, practice, null, () => exits++);
                void Submit(string name) => SubmitRuleControl(root, "gamepad-" + name);
                string Target() => root.Q<Button>(className: "mode-tour-frame").name;
                root.Add(Page());
                yield return null;
                Assert.AreEqual("gamepad-book-lesson-road-3", Target());
                var mentor = root.Q("mode-tour-citizen");
                Assert.IsNotNull(mentor);
                Assert.AreEqual(PixelCitizen.Selected(Profiles.Active), mentor.userData);
                string before = root.Q<Label>("mode-tour-prompt").text;
                Submit("tour-reveal");
                Assert.AreEqual(0, practice.Total);
                Submit("tour-stop");
                Assert.AreEqual(1, exits);
                Assert.IsNull(root.Q<Button>(className: "mode-tour-frame"));
                Assert.AreEqual(0, ModeAccess.Progress(profile, GameMode.Coop));
                root.Clear();
                root.Add(Page());
                yield return null;
                Submit("book-lesson-road-3");
                yield return null;
                Assert.AreEqual("gamepad-book-lesson-ally", Target());
                Assert.Greater(root.Q<Button>(Target()).layout.width, 60f);
                Assert.AreNotEqual(before, root.Q<Label>("mode-tour-prompt").text);
                Submit("book-lesson-ally");
                Assert.AreEqual("gamepad-book-lesson-next", Target());
                Submit("book-lesson-next");
                Assert.AreEqual("gamepad-book-lesson-road-3", Target());
                Submit("book-lesson-road-3");
                Submit("book-lesson-ally");
                yield return null;
                Assert.AreEqual("gamepad-book-training-coop", Target());
                Assert.Greater(root.Q<Button>(Target()).layout.width, 60f);
                Assert.AreEqual(0, launches);
                Submit("tour-reveal");
                Assert.AreEqual(0, launches);
                Submit("book-training-coop");
                Assert.AreEqual(1, launches);
                Assert.IsTrue(ModeAccess.Ready(profile, GameMode.Coop));
                Assert.IsFalse(ModeAccess.Open(profile, GameMode.Coop));
                Assert.AreEqual(0, ModeAccess.Progress(profile, GameMode.Classic));
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator BookExercisesKeepDecisionsUntilClosedAndStartCleanForNextReader()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Exercise navigation");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var first = new PlayerProfile { name = "First" };
                var second = new PlayerProfile { name = "Second" };
                var book = new PlayerBookPage(root, () => Assert.Fail("Unexpected close"),
                    _ => Assert.Fail("Unexpected training"));
                void Submit(string name) => SubmitRuleControl(root, name);
                string Value(string name) => root.Q<Label>(name).text;
                book.Open(first);
                yield return null;
                yield return null;
                string empty = Value("practice-total");
                Submit("gamepad-practice-continue");
                yield return null;
                yield return null;
                Assert.AreEqual(1, book.CurrentPage);
                string original = Value("book-lesson-goal");
                Submit("gamepad-book-lesson-road-1");
                string solved = Value("book-lesson-status");
                Submit("gamepad-book-lesson-next");
                Assert.AreNotEqual(original, Value("book-lesson-goal"));
                Submit("gamepad-book-lesson-road-3");
                Submit("gamepad-book-lesson-hint");
                string advice = Value("book-lesson-advice");
                Assert.IsNotEmpty(advice);
                Submit("player-book-chapter-2");
                yield return null;
                Submit("gamepad-book-lesson-road-3");
                Assert.IsTrue(root.Q<Button>("gamepad-book-lesson-ally").enabledSelf);
                Submit("player-book-chapter-1");
                yield return null;
                yield return null;
                Assert.AreEqual(advice, Value("book-lesson-advice"));
                Assert.AreEqual(DisplayStyle.Flex, root.Q("book-lesson-advice").resolvedStyle.display);
                Assert.IsTrue(root.Q<Button>("gamepad-book-lesson-undo").enabledSelf);
                Submit("gamepad-book-lesson-road-4");
                StringAssert.StartsWith("✓", root.Q<Button>("player-book-chapter-1").text);
                Submit("gamepad-book-lesson-next");
                Assert.AreEqual(original, Value("book-lesson-goal"));
                Assert.AreEqual(solved, Value("book-lesson-status"));
                Submit("player-book-chapter-0");
                yield return null;
                Assert.AreNotEqual(empty, Value("practice-total"));
                Submit("gamepad-practice-continue");
                yield return null;
                yield return null;
                Assert.AreEqual(2, book.CurrentPage);
                Assert.IsTrue(root.Q<Button>("gamepad-book-lesson-ally").enabledSelf);
                book.Close();
                book.Open(second);
                yield return null;
                yield return null;
                Assert.AreEqual(empty, Value("practice-total"));
                Submit("gamepad-practice-coop_0");
                yield return null;
                Assert.IsFalse(root.Q<Button>("gamepad-book-lesson-ally").enabledSelf);
                Assert.IsFalse(root.Q<Button>("gamepad-book-lesson-undo").enabledSelf);
                Assert.IsTrue(PlayerBookView.NeedsIntroduction(first));
                Assert.IsTrue(PlayerBookView.NeedsIntroduction(second));
                book.Close();
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator BookTruckPauseAndRouteSurviveChapterAndReferenceNavigation()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Exercise trip");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            bool reduced = Ui.ReducedMotion;
            try
            {
                Ui.ReducedMotion = false;
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var book = new PlayerBookPage(root, () => { }, _ => Assert.Fail("Unexpected training"));
                book.Open(new PlayerProfile { name = "Dispatcher" });
                yield return null;
                void Submit(string name) => SubmitRuleControl(root, "gamepad-book-lesson-" + name);
                SubmitRuleControl(root, "gamepad-practice-magnate_1");
                yield return null;
                yield return null;
                Submit("lower");
                Submit("dispatch");
                Submit("pause");
                string paused = root.Q<Label>("book-lesson-round").text;
                Assert.IsNotEmpty(paused);
                SubmitRuleControl(root, "player-book-chapter-2");
                yield return null;
                SubmitRuleControl(root, "player-book-chapter-3");
                yield return null;
                yield return null;
                Assert.AreEqual(paused, root.Q<Label>("book-lesson-round").text);
                SubmitRuleControl(root, "gamepad-player-book-rules");
                yield return null;
                Assert.IsTrue(book.BackFromReference());
                yield return null;
                yield return null;
                Assert.AreEqual(paused, root.Q<Label>("book-lesson-round").text);
                Submit("finish");
                Assert.AreEqual(GameColors.Success, root.Q<Label>("book-lesson-status").style.color.value);
                string lower = root.Q<Label>("book-lesson-metrics").text;
                Submit("undo");
                StringAssert.StartsWith("✓", root.Q<Button>("gamepad-book-lesson-lower").text);
                Submit("upper");
                Ui.ReducedMotion = true;
                Submit("dispatch");
                Assert.AreNotEqual(lower, root.Q<Label>("book-lesson-metrics").text);
                Assert.AreEqual(GameColors.Success, root.Q<Label>("book-lesson-status").style.color.value);
                yield return null;
                Assert.AreEqual(DisplayStyle.None, root.Q("book-lesson-round").resolvedStyle.display);
                book.Close();
            }
            finally
            {
                Ui.ReducedMotion = reduced;
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator BookRoadControlsWrapWithoutOverlappingTheMap()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Exercise widths");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var lesson = BookLessonView.Build(GameMode.Classic);
                root.Add(lesson);
                foreach (float width in new[] { 1050, 620, 340, 820 })
                {
                    lesson.style.width = width;
                    yield return null;
                    yield return null;
                    var board = lesson.Q("book-lesson-board").worldBound;
                    Assert.Greater(board.width, 200);
                    for (int i = 0; i < BookLesson.RoadCount; i++)
                    {
                        var button = lesson.Q<Button>("gamepad-book-lesson-road-" + i);
                        var marker = lesson.Q("book-lesson-marker-" + i);
                        Assert.IsTrue(board.Contains(marker.worldBound.center));
                        Assert.GreaterOrEqual(button.worldBound.yMin, board.yMax - 1);
                        Assert.LessOrEqual(button.worldBound.xMax, lesson.worldBound.xMax + 1);
                        for (int j = 0; j < i; j++)
                        {
                            var other = lesson.Q<Button>("gamepad-book-lesson-road-" + j);
                            Assert.IsFalse(other.worldBound.Overlaps(button.worldBound));
                        }
                    }
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator ModeReferenceReturnsToLiveLessonWithoutFinishingTheBook()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Book and rule navigation");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            bool oldMotion = Ui.ReducedMotion;
            try
            {
                Ui.ReducedMotion = true;
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var profile = new PlayerProfile { name = "Reader" };
                var book = new PlayerBookPage(root, () => Assert.Fail("Unexpected dismissal"),
                    _ => Assert.Fail("Unexpected launch"));
                book.Open(profile, 1);
                yield return null;
                yield return null;
                var chapter = root.Q("player-book");
                var status = chapter.Q<Label>("book-lesson-status");
                string initial = status.text;
                Submit(chapter.Q<Button>("gamepad-book-jump-example"));
                Submit(chapter.Q<Button>("gamepad-book-lesson-road-1"));
                Assert.AreNotEqual(initial, status.text);
                string solved = status.text;
                Submit(chapter.Q<Button>("gamepad-player-book-rules"));
                yield return null;
                yield return null;
                var reader = root.Q("rules-page-classic");
                Assert.IsNotNull(reader);
                Assert.IsNull(reader.Q("rules-mode-tabs"));
                Assert.IsFalse(chapter.enabledInHierarchy);
                Assert.AreEqual(DisplayStyle.None, chapter.style.display.value);
                Assert.IsTrue(book.BackFromReference());
                yield return null;
                yield return null;
                Assert.IsTrue(book.IsOpen);
                Assert.AreEqual(1, book.CurrentPage);
                Assert.IsFalse(book.BackFromReference());
                Assert.IsTrue(chapter.enabledInHierarchy);
                Assert.AreSame(status, root.Q<Label>("book-lesson-status"));
                Assert.AreEqual(solved, status.text);
                Assert.IsTrue(PlayerBookView.NeedsIntroduction(profile));
                Submit(chapter.Q<Button>("player-book-chapter-2"));
                yield return null;
                Submit(root.Q<Button>("gamepad-player-book-rules"));
                yield return null;
                Assert.IsNotNull(root.Q("rules-page-coop"));
                book.Close();
                Assert.IsFalse(book.BackFromReference());
                Assert.IsNull(root.Q("rules-page-coop"));
                Assert.IsTrue(PlayerBookView.NeedsIntroduction(profile));
            }
            finally
            {
                Ui.ReducedMotion = oldMotion;
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }

            static void Submit(Button target)
            {
                Assert.IsNotNull(target);
                Assert.IsTrue(target.enabledInHierarchy);
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = target;
                target.SendEvent(submit);
            }
        }

        [UnityTest]
        public IEnumerator BookOverviewRoutesEachModeToItsOwnExerciseOrMatch()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Mode progress in book overview");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var city = new VisualElement();
                var home = new Button();
                root.Add(city);
                root.Add(home);
                GameMode? launched = null;
                var book = new PlayerBookPage(root, () => { }, mode => launched = mode, child => child == city);
                // Classic task 1, both co-op tasks, both magnate tasks plus a completed training match.
                var player = new PlayerProfile { modeLessons = 61, modeTraining = 4 };
                book.Open(player);
                yield return null;
                Assert.AreEqual(DisplayStyle.Flex, city.resolvedStyle.display);
                Assert.IsFalse(home.enabledInHierarchy);
                var counter = root.Q<Label>("practice-unlocked");
                StringAssert.Contains("1", counter.text);
                SubmitRuleControl(root, "gamepad-player-book-start-classic");
                yield return null;
                Assert.IsNull(launched);
                Assert.AreEqual(1, book.CurrentPage);
                Assert.AreEqual(LocalizationService.Get("game.book_lesson.classic_goal2"),
                    root.Q<Label>("book-lesson-goal").text);
                SubmitRuleControl(root, "player-book-chapter-4");
                yield return null;
                SubmitRuleControl(root, "gamepad-player-book-start-coop");
                Assert.AreEqual(GameMode.Coop, launched);
                Assert.AreEqual(4, player.modeTraining);
                Assert.AreEqual(61, player.modeLessons);
                book.Close();
                Assert.IsTrue(home.enabledInHierarchy);
                book.Open(new PlayerProfile());
                yield return null;
                StringAssert.Contains("0", root.Q<Label>("practice-unlocked").text);
                Assert.IsTrue(root.Q("gamepad-practice-continue").enabledInHierarchy);
                book.Close();
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator PlayerBookPageFirstRunBlocksBackgroundAndReopensForAnotherProfile()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("First run page smoke");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var home = new Button { name = "home-action" };
                var disabled = new Button();
                disabled.SetEnabled(false);
                root.Add(home);
                root.Add(disabled);
                var first = new PlayerProfile { name = "First" };
                var second = new PlayerProfile { name = "Second" };
                PlayerBookPage modal = null;
                modal = new PlayerBookPage(root, () =>
                {
                    PlayerBookView.TryAcknowledge(modal.Profile, () => true);
                    modal.Close();
                }, _ => Assert.Fail("Unexpected launch"));
                Assert.IsTrue(modal.TryOpenFirstRun(first));
                Assert.IsFalse(home.enabledInHierarchy);
                Assert.AreEqual(DisplayStyle.None, home.style.display.value);
                Assert.IsFalse(modal.TryOpenFirstRun(second));
                yield return null;
                Assert.IsNotNull(root.Q("player-book-page"));
                var close = root.Q<Button>("gamepad-player-book-close");
                using (var submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = close;
                    close.SendEvent(submit);
                }
                Assert.IsFalse(modal.IsOpen);
                Assert.IsTrue(home.enabledInHierarchy);
                Assert.AreNotEqual(DisplayStyle.None, home.style.display.value);
                Assert.IsFalse(disabled.enabledSelf);
                Assert.IsFalse(modal.TryOpenFirstRun(first));
                Assert.IsTrue(modal.TryOpenFirstRun(second));
                modal.Close(); // external navigation does not acknowledge
                Assert.IsTrue(PlayerBookView.NeedsIntroduction(second));
                modal.Open(first); // manual reopen
                Assert.IsTrue(modal.IsOpen);
                modal.Close();
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator BookLessonTruckAnimationCanBeResetAndDetached()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Truck animation smoke");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            bool oldMotion = Ui.ReducedMotion;
            try
            {
                Ui.ReducedMotion = false;
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var lesson = BookLessonView.Build(GameMode.Magnate);
                root.Add(lesson);
                yield return null;
                var status = root.Q<Label>("book-lesson-status");
                string initial = status.text;
                Submit("road-3"); Submit("road-4"); Submit("dispatch");
                Assert.AreEqual(LocalizationService.Get("game.book_lesson.magnate_driving"), status.text);
                Submit("reset");
                Assert.AreEqual(initial, status.text);
                Submit("road-3"); Submit("road-4"); Submit("dispatch");
                lesson.RemoveFromHierarchy();
                yield return null;
                root.Add(lesson);
                yield return null;
                Assert.AreEqual(initial, status.text);
                Submit("road-3"); Submit("road-4"); Submit("dispatch");
                float deadline = Time.realtimeSinceStartup + 6f;
                while (status.text == LocalizationService.Get("game.book_lesson.magnate_driving") &&
                    Time.realtimeSinceStartup < deadline) yield return null;
                Assert.AreEqual(GameColors.Success, status.style.color.value);

                void Submit(string name)
                {
                    var button = root.Q<Button>("gamepad-book-lesson-" + name);
                    Assert.IsNotNull(button, name);
                    Assert.IsTrue(button.enabledSelf, name);
                    using (var submit = NavigationSubmitEvent.GetPooled())
                    {
                        submit.target = button;
                        button.SendEvent(submit);
                    }
                }
            }
            finally
            {
                Ui.ReducedMotion = oldMotion;
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator BookLessonsPlayBothExercisesAndResetWithReducedMotion()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Interactive book lessons");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            bool oldMotion = Ui.ReducedMotion;
            try
            {
                Ui.ReducedMotion = true;
                owner.SetActive(true);
                var root = document.rootVisualElement;
                foreach (var mode in new[] { GameMode.Classic, GameMode.Coop, GameMode.Magnate })
                {
                    root.Clear();
                    root.Add(BookLessonView.Build(mode));
                    yield return null;
                    var status = root.Q<Label>("book-lesson-status");
                    string initial = status.text;
                    if (mode == GameMode.Classic) Submit("road-1");
                    else
                    {
                        Submit("road-3");
                        if (mode == GameMode.Coop) Submit("ally");
                        else { Submit("road-4"); Submit("dispatch"); }
                    }
                    Assert.AreNotEqual(initial, status.text);
                    Assert.AreEqual(GameColors.Success, status.style.color.value);
                    Submit("reset");
                    Assert.AreEqual(initial, status.text);
                    Submit("next");
                    if (mode == GameMode.Classic) { Submit("road-3"); Submit("road-4"); }
                    else if (mode == GameMode.Coop) { Submit("wait"); Submit("wait"); Assert.AreEqual(GameColors.Danger, status.style.color.value); Submit("reset"); Submit("road-3"); Submit("ally"); }
                    else { Submit("lower"); Submit("dispatch"); }
                    Assert.AreEqual(GameColors.Success, status.style.color.value);
                    Submit("next");
                    Assert.AreEqual(initial, status.text);
                }

                void Submit(string name)
                {
                    var button = root.Q<Button>("gamepad-book-lesson-" + name);
                    Assert.IsNotNull(button, name);
                    Assert.IsTrue(button.enabledSelf, name);
                    using (var submit = NavigationSubmitEvent.GetPooled())
                    {
                        submit.target = button;
                        button.SendEvent(submit);
                    }
                }
            }
            finally
            {
                Ui.ReducedMotion = oldMotion;
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator BookExamplesConnectRoadsAndResetWithoutGame()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Book sandbox smoke");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                foreach (var mode in new[] { GameMode.Coop, GameMode.Magnate })
                {
                    root.Clear();
                    root.Add(RuleSandbox.BuildBookExample(mode));
                    yield return null;
                    var status = root.Q<Label>("book-demo-status");
                    string initial = status.text;
                    var deliver = root.Q<Button>("gamepad-book-demo-deliver");
                    if (mode == GameMode.Magnate) Assert.IsFalse(deliver.enabledSelf);
                    Submit(root.Q<Button>("gamepad-book-demo-left"));
                    Submit(root.Q<Button>("gamepad-book-demo-right"));
                    Assert.AreNotEqual(initial, status.text);
                    if (mode == GameMode.Magnate)
                    {
                        Assert.IsTrue(deliver.enabledSelf);
                        string ready = status.text;
                        Submit(deliver);
                        Assert.AreNotEqual(ready, status.text);
                        Assert.IsFalse(deliver.enabledSelf);
                    }
                    Submit(root.Q<Button>("gamepad-book-demo-reset"));
                    Assert.AreEqual(initial, status.text);
                }

                static void Submit(Button button)
                {
                    Assert.IsNotNull(button);
                    using (var submit = NavigationSubmitEvent.GetPooled())
                    {
                        submit.target = button;
                        button.SendEvent(submit);
                    }
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator PlayerBookNavigationAndTrainingButtonsDispatchSelectedMode()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Player book smoke");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                GameMode? selected = null;
                int page = 0;
                bool closed = false;
                void Show(int index)
                {
                    page = PlayerBookView.ClampPage(index);
                    root.Clear();
                    root.Add(PlayerBookView.Build(page, Show, () => closed = true, mode => selected = mode));
                }
                Show(0);
                yield return null;
                Assert.IsFalse(root.Q<Button>("gamepad-player-book-back").enabledSelf);
                for (int i = 1; i < PlayerBookView.PageCount; i++)
                {
                    Submit(root.Q<Button>("gamepad-player-book-next"));
                    yield return null;
                    Assert.AreEqual(i, page);
                }
                Assert.AreEqual(DisplayStyle.None, root.Q<Button>("gamepad-player-book-next").style.display.value);
                foreach (var choice in new[] { (GameMode.Classic, "classic"), (GameMode.Coop, "coop"), (GameMode.Magnate, "magnate") })
                {
                    Submit(root.Q<Button>("gamepad-player-book-start-" + choice.Item2));
                    Assert.AreEqual(choice.Item1, selected);
                }
                Submit(root.Q<Button>("gamepad-player-book-back"));
                yield return null;
                Assert.AreEqual(3, page);
                Submit(root.Q<Button>("gamepad-player-book-close"));
                Assert.IsTrue(closed);

                static void Submit(Button button)
                {
                    Assert.IsNotNull(button);
                    using (var submit = NavigationSubmitEvent.GetPooled())
                    {
                        submit.target = button;
                        button.SendEvent(submit);
                    }
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator PixelCitizenSurvivesReloadWalksAndReleasesAtlas()
        {
            var profile = new PlayerProfile { pixelCitizen = "robot" };
            profile.owned.Add("citizen/robot");
            var snapshot = ProfileAppearance.FromProfile(JsonUtility.FromJson<PlayerProfile>(JsonUtility.ToJson(profile)));
            var host = new GameObject("Local citizen smoke");
            CityProfileWalker walker = null;
            Texture2D texture = null;
            try
            {
                walker = CityProfileWalker.TryCreate(snapshot, host.transform);
                Assert.IsNotNull(walker);
                Assert.IsTrue(walker.SetPose(Vector3.zero, Quaternion.identity, 0));
                var sprite = walker.Root.GetComponentInChildren<SpriteRenderer>();
                Assert.IsNotNull(sprite);
                texture = sprite.sprite.texture;
                Assert.AreEqual("Citizen robot", texture.name);
                Assert.AreEqual(FilterMode.Point, texture.filterMode);
                Assert.AreEqual(CityProfileWalker.Height, sprite.sprite.bounds.size.y, .0001f);
                var first = sprite.sprite;
                Assert.IsTrue(walker.SetPose(Vector3.right, Quaternion.identity, .21f));
                if (!Ui.ReducedMotion) Assert.AreNotSame(first, sprite.sprite);
                Assert.AreEqual(Vector3.right, walker.Root.transform.position);
                walker.Hide();
                Assert.IsFalse(walker.Root.activeSelf);
                Assert.IsTrue(walker.SetPose(Vector3.zero, Quaternion.identity, .21f, null, false, ProfileAvatarMotionMode.Idle));
                Assert.AreEqual(0, sprite.sprite.rect.x);
            }
            finally
            {
                walker?.Release();
                Object.Destroy(host);
            }
            yield return null;
            Assert.IsTrue(texture == null);
        }

        [UnityTest]
        public IEnumerator MenuCarsMoveInOppositeDirectionsAndResumeWithoutJumping()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Menu traffic smoke");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var host = new VisualElement();
                host.style.width = 1200f;
                host.style.height = 700f;
                document.rootVisualElement.Add(host);
                var city = new MenuBackground(MenuBackground.LightMode.Day);
                var highway = new MenuHighwayOverlay();
                host.Add(city);
                host.Add(highway);
                var veil = new MenuLegibilityVeil();
                host.Add(veil);
                yield return null;
                yield return null;
                Assert.IsNotNull(highway.panel);
                var display = new DisplaySettings { reducedMotion = true, menuTrafficMode = 1 };
                // Both vehicles stay on screen. Compare against an uninterrupted run
                // because speed varies over time even when there is no pause.
                var reference = new MenuHighwayOverlay();
                const float width = 1200f;
                float Upper() => highway.CarX(2, 0, width);
                float Lower() => highway.CarX(1, 1, width);
                float firstUpper = Upper(), firstLower = Lower();
                MainMenuView.TickScenery(city, highway, 0.5f, display.PauseMenuTraffic);
                Assert.AreEqual(highway.TrafficTime, city.OverpassTime);
                yield return null;
                float upper = Upper(), lower = Lower();
                Assert.Less(upper, firstUpper);
                Assert.Greater(lower, firstLower);

                display.menuTrafficMode = 0;
                city.InteractiveBuildings = false;
                city.Mode = MenuBackground.LightMode.Night;
                MainMenuView.TickScenery(city, highway, 7f, display.PauseMenuTraffic);
                Assert.AreEqual(highway.TrafficTime, city.OverpassTime);
                Assert.AreEqual(1f, highway.Darkness, .001f);
                Assert.AreEqual(DisplayStyle.Flex, highway.resolvedStyle.display);
                Assert.AreEqual(DisplayStyle.Flex, veil.resolvedStyle.display);
                yield return null;
                Assert.AreEqual(upper, Upper());
                Assert.AreEqual(lower, Lower());

                display.reducedMotion = false;
                MainMenuView.TickScenery(city, highway, 0.5f, display.PauseMenuTraffic);
                Assert.AreEqual(highway.TrafficTime, city.OverpassTime);
                yield return null;
                reference.Tick(1f, false);
                Assert.Less(Upper(), upper);
                Assert.Greater(Lower(), lower);
                Assert.AreEqual(reference.CarX(2, 0, width), Upper(), 0.01f);
                Assert.AreEqual(reference.CarX(1, 1, width), Lower(), 0.01f);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [Test]
        public void CameraSwapRejectsStaleKeysAndRestoresAnIndependentSnapshot()
        {
            var display = new DisplaySettings();
            var review = new SettingsReview(display, true, 1);
            Assert.IsFalse(display.TrySwapCameraKeys(CameraAction.RotateLeft, Key.Q, CameraAction.RotateLeft, Key.Q));
            Assert.IsFalse(display.TrySwapCameraKeys(CameraAction.RotateLeft, Key.Q, CameraAction.RotateRight, Key.R));
            Assert.IsTrue(display.TrySwapCameraKeys(CameraAction.RotateLeft, Key.Q, CameraAction.RotateRight, Key.E));
            Assert.IsFalse(display.TrySwapCameraKeys(CameraAction.RotateLeft, Key.Q, CameraAction.RotateRight, Key.E));
            Assert.AreEqual(Key.E, DisplaySettings.CameraKey(display, CameraAction.RotateLeft));
            Assert.AreEqual(Key.Q, DisplaySettings.CameraKey(display, CameraAction.RotateRight));
            var changes = review.Compare(display, true, 1);
            Assert.AreEqual(1, changes.Count);
            Assert.AreEqual("keys", changes[0].Id);
            review.Revert(changes, display, true, 1);
            Assert.AreEqual(Key.Q, DisplaySettings.CameraKey(display, CameraAction.RotateLeft));
            Assert.AreEqual(Key.E, DisplaySettings.CameraKey(display, CameraAction.RotateRight));
            Assert.IsTrue(display.TryAssignCameraKey(CameraAction.RotateLeft, Key.A));
            Assert.AreEqual(1, review.Compare(display, true, 1).Count);
        }

        [UnityTest]
        public IEnumerator SettingsFiltersAndReviewLinksPreserveSearchAndCategory()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Settings filters");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var menu = new MenuSettingsPage(null, new GameSetup(), new DisplaySettings(), () => { }, null);
                var root = menu.Root;
                root.style.position = Position.Absolute;
                root.style.width = 1380;
                root.style.height = 980;
                document.rootVisualElement.Add(root);
                yield return null;
                yield return null;
                void Submit(string id) => SubmitRuleControl(root, "gamepad-settings-" + id);
                TextField Search() => root.Q<TextField>("settings-search-input");
                bool Shown(string name) => root.Q(name).style.display.value != DisplayStyle.None;
                Assert.IsTrue(Shown("settings-option-resolution"));
                Assert.IsFalse(Shown("settings-camera-speed"));
                Submit("jump-3");
                Assert.IsFalse(Shown("settings-option-resolution"));
                Assert.IsTrue(Shown("settings-camera-speed"));
                string resolution = LocalizationService.Get("menu.settings.detail.008");
                Search().value = resolution;
                Assert.IsTrue(Shown("settings-option-resolution"));
                Submit("category-access");
                Submit("jump-3");
                root.Q<TextField>("settings-theme-json").value = "{draft}";
                Submit("category-screen");
                Assert.AreEqual(resolution, Search().value);
                Search().value = "";
                Assert.IsTrue(Shown("settings-camera-speed"));
                Assert.IsFalse(Shown("settings-option-resolution"));
                Search().value = "zzzz-no-such-setting";
                Assert.IsTrue(Shown("gamepad-settings-search-reset"));
                Submit("search-reset");
                Assert.IsTrue(Shown("settings-camera-speed"));
                Assert.IsTrue(Shown("settings-option-resolution"));
                Submit("category-access");
                Assert.AreEqual("{draft}", root.Q<TextField>("settings-theme-json").value);
                Assert.IsFalse(Shown("settings-option-motion"));
                Submit("category-review");
                Assert.IsNotNull(root.Q("settings-review-empty"));
                Submit("review-return");
                Assert.IsFalse(Shown("settings-option-motion"));
                Assert.IsFalse(root.Q<Button>("gamepad-settings-undo").enabledSelf);
                Submit("category-review");
                Assert.IsTrue(menu.BackWithinSettings());
                Assert.IsFalse(Shown("settings-option-motion"));
                Search().value = "zzzz-no-such-setting";
                Assert.IsTrue(menu.BackWithinSettings());
                Assert.AreEqual("", Search().value);
                Assert.IsFalse(menu.BackWithinSettings());
                yield return null;
                var presets = root.Query<VisualElement>().ToList().FindAll(e =>
                    e.name != null && e.name.StartsWith("settings-preset-"));
                Assert.AreEqual(3, presets.Count);
                foreach (var preset in presets)
                {
                    Assert.AreEqual(presets[0].worldBound.yMin, preset.worldBound.yMin, 1f);
                    Assert.AreEqual(presets[0].worldBound.yMax, preset.worldBound.yMax, 1f);
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator SettingsReviewKeepsChangesAcrossTabsAndRevertsABatchInOneStep()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Settings comparison smoke");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            const string key = "CityHighways.Display.v1";
            bool hadSettings = PlayerPrefs.HasKey(key);
            string saved = PlayerPrefs.GetString(key, "");
            float volume = AudioListener.volume;
            bool reduced = Ui.ReducedMotion;
            var originalPanel = DisplaySettings.Panel;
            try
            {
                DisplaySettings.Panel = null;
                owner.SetActive(true);
                var host = new VisualElement();
                // The runner's Game View may be shorter than the simulated viewport.
                // Keep the host out of the parent flex layout so it cannot shrink to fit.
                host.style.position = Position.Absolute;
                host.style.left = host.style.top = 0;
                document.rootVisualElement.Add(host);
                var display = new DisplaySettings();
                var menu = new MenuSettingsPage(null, new GameSetup(), display, () => { }, null);
                var root = menu.Root;
                host.Add(root);
                void Submit(string id) => SubmitRuleControl(root, "gamepad-settings-" + id);
                var feedback = root.Q("settings-compact-feedback");
                var scroll = root.Q<ScrollView>("settings-category-scroll");
                var preview = root.Q("settings-preview-card");
                Assert.IsNotNull(feedback);
                Assert.IsNotNull(scroll);
                Assert.IsNotNull(preview);

                IEnumerator CheckLayout(int width, int height, bool inline)
                {
                    host.style.width = width;
                    host.style.height = height;
                    var expected = inline ? DisplayStyle.Flex : DisplayStyle.None;
                    // PlacePreview runs on the panel scheduler after GeometryChangedEvent.
                    // Require both the new geometry and a settled placement across two frames.
                    int stable = 0;
                    for (int frame = 0; frame < 12 && stable < 2; frame++)
                    {
                        yield return null;
                        bool sized = Mathf.Abs(root.layout.width - width) <= 1f &&
                                     Mathf.Abs(root.layout.height - height) <= 1f;
                        bool placed = feedback.resolvedStyle.display == expected &&
                                      scroll.Contains(preview) == inline && root.Contains(preview);
                        stable = sized && placed ? stable + 1 : 0;
                    }
                    string context = $"Requested {width}×{height}, host {host.layout}, page {root.layout}, " +
                                     $"body {scroll.parent.parent.contentRect}, inline {scroll.Contains(preview)}";
                    Assert.AreEqual(width, root.layout.width, 1f, context);
                    Assert.AreEqual(height, root.layout.height, 1f, context);
                    Assert.AreEqual(expected, feedback.resolvedStyle.display, context);
                    Assert.IsTrue(root.Contains(preview), context);
                    Assert.AreEqual(inline, scroll.Contains(preview), context);
                    Assert.AreEqual(2, stable, context);
                }

                yield return CheckLayout(800, 520, true);
                Submit("category-review");
                Assert.IsNotNull(root.Q("settings-review-empty"));
                Submit("review-return");
                var smooth = root.Q("settings-camera-smooth").Q<SwitchToggle>();
                smooth.Set(false, true);
                root.Q("settings-camera-invert-tilt").Q<SwitchToggle>().Set(true, true);
                Assert.IsTrue(display.invertTilt);
                Assert.IsFalse(display.smoothCamera);
                Assert.AreEqual(DisplayStyle.Flex, root.Q<Button>("gamepad-settings-review-shortcut").style.display.value);
                Submit("category-controls");
                yield return null;
                Submit("jump-2");
                var left = root.Q<DropdownField>("camera-key-rotate_left");
                var right = root.Q<DropdownField>("camera-key-rotate_right");
                left.value = "E";
                Assert.AreEqual("Q", left.value);
                Assert.AreEqual("E", right.value);
                Submit("key-cancel");
                Assert.IsNull(root.Q("settings-key-conflict"));
                left.value = "E";
                Submit("key-swap");
                Assert.AreEqual("E", left.value);
                Assert.AreEqual("Q", right.value);
                Submit("review-shortcut");
                yield return null;
                Assert.IsNotNull(root.Q("settings-change-smooth"));
                Assert.IsNotNull(root.Q("settings-change-invert-tilt"));
                StringAssert.Contains("Q", root.Q<Label>("settings-change-keys-before").text);
                StringAssert.Contains("E", root.Q<Label>("settings-change-keys-after").text);
                Submit("show-keys");
                yield return null;
                Assert.AreEqual("E", root.Q<DropdownField>("camera-key-rotate_left").value);
                Assert.IsNotNull(root.Q("gamepad-settings-inspected-back"));
                Assert.IsTrue(menu.BackWithinSettings());
                Submit("show-smooth");
                yield return null;
                Assert.IsFalse(display.smoothCamera);
                Assert.AreEqual(DisplayStyle.Flex, root.Q("settings-camera-smooth").resolvedStyle.display);
                Assert.AreEqual(DisplayStyle.None, root.Q("settings-camera-zoom").resolvedStyle.display);
                Submit("inspected-back");
                Submit("revert-Screen");
                Assert.IsFalse(display.smoothCamera);
                Submit("revert-Screen");
                yield return null;
                Assert.IsTrue(display.smoothCamera);
                Assert.IsFalse(display.invertTilt);
                Assert.AreEqual(Key.E, DisplaySettings.CameraKey(display, CameraAction.RotateLeft));
                Assert.IsNull(root.Q("settings-change-smooth"));
                Submit("undo");
                Assert.IsFalse(display.smoothCamera);
                Assert.IsTrue(display.invertTilt);
                Assert.IsNotNull(root.Q("settings-change-smooth"));
                Submit("redo");
                Assert.IsTrue(display.smoothCamera);
                Submit("revert-keys");
                yield return null;
                Assert.IsNotNull(root.Q("settings-review-empty"));
                Assert.AreEqual(Key.Q, DisplaySettings.CameraKey(display, CameraAction.RotateLeft));
                Submit("review-return");
                Assert.AreEqual("Q", root.Q<DropdownField>("camera-key-rotate_left").value);
                Submit("category-screen");
                root.Q("settings-camera-smooth").Q<SwitchToggle>().Set(false, true);
                Submit("category-review");
                Assert.IsNotNull(root.Q("settings-change-smooth"));
                menu.Open();
                Assert.IsFalse(display.smoothCamera);
                Submit("category-review");
                Assert.IsNotNull(root.Q("settings-review-empty"));
                yield return CheckLayout(1440, 900, false);
                yield return CheckLayout(800, 900, true);
                yield return CheckLayout(1440, 900, false);
                Assert.IsNotNull(root.Q("settings-review-empty"));
            }
            finally
            {
                DisplaySettings.Panel = originalPanel;
                Ui.ReducedMotion = reduced;
                AudioListener.volume = volume;
                if (hadSettings) PlayerPrefs.SetString(key, saved);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator SettingsScrollAndCameraControlsAreInCorrectCategories()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Settings scroll smoke");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var host = new VisualElement();
                host.style.width = 1120f;
                host.style.height = 520f;
                document.rootVisualElement.Add(host);
                bool bookOpened = false;
                var display = new DisplaySettings { cameraSpeed = 2, smoothCamera = false, leftDragRotates = false, invertTilt = true, zoomSpeed = 0 };
                VisualElement openedFrom = null;
                var menu = new MenuSettingsPage(null, new GameSetup(), display, () => { }, null,
                    () => bookOpened = true, origin => openedFrom = origin);
                host.Add(menu.Root);
                yield return null;
                yield return null;
                var scroll = menu.Root.Q<ScrollView>("settings-category-scroll");
                Assert.IsNotNull(scroll);
                Submit(scroll.Q<Button>("gamepad-settings-jump-0"));
                yield return null;
                yield return null;
                var scenery = scroll.Q<Button>(MenuSettingsPage.SceneryButton);
                Assert.IsNotNull(scenery);
                Submit(scenery);
                Assert.AreSame(scenery, openedFrom);
                Assert.AreEqual(ScrollerVisibility.Auto, scroll.verticalScrollerVisibility);
                Assert.Greater(scroll.contentContainer.layout.height, scroll.contentViewport.layout.height);
                host.style.width = 800f;
                yield return null;
                yield return null;
                yield return null;
                var jump = menu.Root.Q<Button>("gamepad-settings-preview-jump");
                var preview = scroll.Q("settings-preview-card");
                Assert.IsNotNull(preview);
                Assert.AreEqual(DisplayStyle.Flex, jump.resolvedStyle.display);
                var from = scroll.scrollOffset;
                Submit(jump);
                yield return null;
                Assert.Greater(scroll.scrollOffset.y, from.y);
                Submit(preview.Q<Button>("gamepad-settings-preview-return"));
                yield return null;
                yield return null;
                Assert.AreEqual(from.y, scroll.scrollOffset.y, 1f);
                host.style.width = 1120f;
                yield return null;
                foreach (string key in new[] { "speed", "smooth", "left-drag", "invert-tilt", "zoom" })
                    Assert.IsNotNull(scroll.Q("settings-camera-" + key));
                Assert.IsNull(scroll.Q<DropdownField>("camera-key-rotate_left"));
                scroll.scrollOffset = new Vector2(0f, scroll.verticalScroller.highValue);
                yield return null;
                Assert.Greater(scroll.scrollOffset.y, 0f);
                Submit(menu.Root.Q("gamepad-settings-category-controls"));
                yield return null;
                Assert.IsNull(scroll.Q("settings-camera-speed"));
                Assert.IsNotNull(scroll.Q<DropdownField>("camera-key-rotate_left"));
                Assert.AreEqual(0f, scroll.scrollOffset.y, .01f);
                Submit(menu.Root.Q("gamepad-settings-category-gameplay"));
                yield return null;
                Submit(scroll.Q<Button>("gamepad-settings-open-book"));
                Assert.IsTrue(bookOpened);
                Submit(menu.Root.Q("gamepad-settings-category-screen"));
                yield return null;
                Assert.IsNotNull(scroll.Q("settings-camera-zoom"));
                Assert.AreEqual(2, display.cameraSpeed);
                Assert.IsFalse(display.smoothCamera);
                Assert.IsFalse(display.leftDragRotates);
                Assert.IsTrue(display.invertTilt);
                Assert.AreEqual(0, display.zoomSpeed);

                Assert.IsFalse(menu.Root.Q<Button>("gamepad-settings-undo").enabledSelf);
                Assert.IsFalse(menu.Root.Q<Button>("gamepad-settings-redo").enabledSelf);
                var search = scroll.Q<TextField>("settings-search-input");
                Assert.IsNotNull(search);
                search.value = "zzzz-no-such-setting";
                Assert.AreEqual(DisplayStyle.None, scroll.Q("settings-camera-speed").style.display.value);
                Submit(menu.Root.Q("gamepad-settings-category-access"));
                yield return null;
                var draft = scroll.Q<TextField>("settings-theme-json");
                Assert.IsNotNull(draft);
                draft.value = "{pending}";
                Submit(menu.Root.Q("gamepad-settings-category-screen"));
                yield return null;
                search = scroll.Q<TextField>("settings-search-input");
                Assert.AreEqual("zzzz-no-such-setting", search.value);
                search.value = "";
                yield return null;
                Assert.AreNotEqual(DisplayStyle.None, scroll.Q("settings-camera-speed").style.display.value);
                Assert.IsNotNull(scroll.Q<Button>("gamepad-settings-jump-0"));
                Submit(menu.Root.Q("gamepad-settings-category-access"));
                yield return null;
                Assert.AreEqual("{pending}", scroll.Q<TextField>("settings-theme-json").value);
                Assert.IsFalse(menu.Root.Q<Button>("gamepad-settings-undo").enabledSelf);

                static void Submit(VisualElement element)
                {
                    Assert.IsNotNull(element);
                    using (var submit = NavigationSubmitEvent.GetPooled())
                    {
                        submit.target = element;
                        element.SendEvent(submit);
                    }
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest, Description("Проверяет переназначенные клавиши камеры, защиту поля ввода и форматы предпросмотра.")]
        public IEnumerator CameraBindingsAndPreviewUseSelectedSettings()
        {
            var old = DisplaySettings.FromJson("{\"volume\":0.8}");
            Assert.AreEqual(Key.Q, DisplaySettings.CameraKey(old, CameraAction.RotateLeft));
            Assert.AreEqual(Key.Home, DisplaySettings.CameraKey(old, CameraAction.NorthUp));
            Assert.IsFalse(old.TryAssignCameraKey(CameraAction.RotateLeft, Key.E));
            Assert.IsFalse(old.TryAssignCameraKey(CameraAction.RotateLeft, Key.Escape));
            Assert.IsTrue(old.TryAssignCameraKey(CameraAction.RotateLeft, Key.A));
            Assert.IsTrue(old.TryAssignCameraKey(CameraAction.NorthUp, Key.N));
            var display = DisplaySettings.FromJson(JsonUtility.ToJson(old));
            Assert.AreEqual(Key.A, DisplaySettings.CameraKey(display, CameraAction.RotateLeft));
            Assert.AreEqual(Key.N, DisplaySettings.CameraKey(display, CameraAction.NorthUp));
            var invalid = DisplaySettings.FromJson("{\"cameraKeys\":[1,1,1,1,1]}");
            Assert.AreEqual(Key.Q, DisplaySettings.CameraKey(invalid, CameraAction.RotateLeft));
            old.ResetCameraKeys();
            Assert.AreEqual(Key.Q, DisplaySettings.CameraKey(old, CameraAction.RotateLeft));

            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Camera keyboard bindings");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            var previousDisplay = DisplaySettings.Active;
            var previousUpdateMode = InputSystem.settings.updateMode;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
                DisplaySettings.Active = display;
                owner.SetActive(true);
                var map = new MapView { Use3D = true };
                map.style.width = 800f;
                map.style.height = 600f;
                var root = document.rootVisualElement;
                root.Add(map);
                var city = CityHighwaysApp.LoadMap("CityHighways/Maps/moscow");
                map.SetGame(new Game(city, new[] { "A", "B" }, new GameConfig(), 42));
                var minimap = new MiniMapView(map, 200f, 150f);
                root.Add(minimap);
                var field = new TextField();
                root.Add(field);
                yield return null;
                map.RefreshLayout();

                StringAssert.Contains("A/E", minimap.Q<Label>("minimap-camera-caption").tooltip);
                float initialYaw = map.Yaw;
                yield return Press(Key.Q);
                Assert.AreEqual(initialYaw, map.Yaw, .001f);
                yield return Press(Key.A);
                Assert.Less(map.Yaw, initialYaw);
                yield return Press(Key.N);
                for (int step = 0; step < 15; step++) map.Tick(.1f);
                Assert.AreEqual(initialYaw, map.Yaw, .05f);
                float northYaw = map.Yaw;
                field.Focus();
                yield return null;
                yield return Press(Key.A);
                Assert.AreEqual(northYaw, map.Yaw, .001f);

                display.width = 1280;
                display.height = 960;
                var menu = new MenuSettingsPage(null, new GameSetup(), display, () => { }, null);
                root.Add(menu.Root);
                var controls = menu.Root.Q("gamepad-settings-category-controls");
                using (var submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = controls;
                    controls.SendEvent(submit);
                }
                Assert.AreEqual("A", menu.Root.Q<DropdownField>("camera-key-rotate_left").value);
                var preview = menu.Root.Q<SettingsPreview>();
                var formats = menu.Root.Q<Segmented>("settings-preview-formats");
                Assert.IsNotNull(preview);
                Assert.IsNotNull(formats);
                // Select by visible label so inserting a preset cannot silently change the tested format.
                void SelectFormat(string label)
                {
                    int index = formats.Query<Button>().ToList().FindIndex(button => button.text == label);
                    Assert.GreaterOrEqual(index, 0, "Missing preview format: " + label);
                    formats.Select(index, true);
                }

                Assert.AreEqual(234f, preview.style.height.value.value, .01f, "Auto should use 1280 × 960");
                SelectFormat("16:9");
                Assert.AreEqual(175.5f, preview.style.height.value.value, .01f);
                SelectFormat("16:10");
                Assert.AreEqual(195f, preview.style.height.value.value, .01f);
                SelectFormat("64:27");
                Assert.AreEqual(131.625f, preview.style.height.value.value, .01f);
                SelectFormat(LocalizationService.Language == "en" ? "Auto" : "Авто");
                Assert.AreEqual(234f, preview.style.height.value.value, .01f);

                IEnumerator Press(Key key)
                {
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                    InputSystem.Update();
                    Assert.AreSame(keyboard, Keyboard.current);
                    Assert.IsTrue(keyboard[key].isPressed);
                    map.Tick(.1f);
                }
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.updateMode = previousUpdateMode;
                DisplaySettings.Active = previousDisplay;
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest, Description("Ищет открытое место, показывает его район и перемещает камеру без изменения партии.")]
        public IEnumerator MinimapSearchFindsAnOpenPlaceAndMovesTheCamera()
        {
            var city = CityHighwaysApp.LoadMap("CityHighways/Maps/paris");
            var game = new Game(city, new[] { "A", "B" }, new GameConfig(), 42);
            string before = JsonUtility.ToJson(game.CreateSave());
            string previousLanguage = LocalizationService.Language;
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Minimap search HUD");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            owner.SetActive(true);
            try
            {
                LocalizationService.SetLanguage("en", savePreference: false);
                var map = new MapView();
                map.style.width = 800;
                map.style.height = 600;
                var minimap = new MiniMapView(map, 200f, 150f);
                document.rootVisualElement.Add(map);
                document.rootVisualElement.Add(minimap);
                map.SetGame(game);
                minimap.SetGame(game);
                yield return null;
                map.RefreshLayout();

                var matches = MiniMapView.FindOpenLocations(game, "  eIfFeL ");
                Assert.That(matches, Has.Length.EqualTo(1));
                Assert.AreEqual("p23", matches[0].Id);
                Assert.That(MiniMapView.FindOpenLocations(game, "Эйфелева"), Is.EqualTo(matches));
                var closed = System.Linq.Enumerable.First(city.Locations, location => !game.IsLocationOpen(location.Id));
                CollectionAssert.DoesNotContain(MiniMapView.FindOpenLocations(game, closed.Name), closed);

                var toggle = minimap.Q<Button>("minimap-search-toggle");
                Assert.AreEqual("Find on map", toggle.text);
                Submit(toggle);
                var field = minimap.Q<TextField>("minimap-search-field");
                var results = minimap.Q<ScrollView>("minimap-search-results");
                field.value = "xxxx";
                Assert.AreEqual("No places found", results.Q<Label>().text);
                field.value = "  eiFFel ";
                var station = results.Q<Button>("minimap-search-location-p23");
                Assert.IsNotNull(station);
                StringAssert.StartsWith("Eiffel Tower\n", station.text);
                Assert.AreEqual(1f, map.Zoom);
                Submit(station);
                Assert.Greater(map.Zoom, 1f);
                Assert.AreEqual("", field.value);
                Assert.AreEqual(before, JsonUtility.ToJson(game.CreateSave()));
            }
            finally
            {
                LocalizationService.SetLanguage(previousLanguage, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }

            static void Submit(Button target)
            {
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = target;
                target.SendEvent(submit);
            }
        }

        [UnityTest]
        public IEnumerator MagnateEconomyLessonsRespondToSubmitAndResetIndependently()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Economy lesson smoke");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var config = MagnateEconomyLesson.PreviewConfig();
                root.Add(MagnateEconomyLesson.BuildAll(config));
                yield return null;
                void Submit(string id)
                {
                    var button = root.Q<Button>("gamepad-magnate-lesson-" + id);
                    Assert.IsNotNull(button, id);
                    Assert.IsTrue(button.enabledSelf, id);
                    using var submit = NavigationSubmitEvent.GetPooled();
                    submit.target = button;
                    button.SendEvent(submit);
                }
                Label Result(string topic) => root.Q("magnate-economy-lesson-" + topic).Q<Label>("magnate-lesson-result");
                Label Diagram(string topic) => root.Q("magnate-economy-lesson-" + topic).Q<Label>("magnate-lesson-diagram");
                string traffic = Result("traffic").text, production = Result("production").text,
                    queue = Result("queue").text, demand = Diagram("demand").text;
                Submit("traffic-resolve");
                Assert.AreNotEqual(traffic, Result("traffic").text);
                Submit("traffic-reset");
                Assert.AreEqual(traffic, Result("traffic").text);
                Submit("production-next");
                Assert.AreNotEqual(production, Result("production").text);
                Submit("production-next");
                Submit("production-next");
                Assert.IsFalse(root.Q<Button>("gamepad-magnate-lesson-production-next").enabledSelf);
                Submit("production-reset");
                Assert.AreEqual(production, Result("production").text);
                Submit("queue-next");
                Submit("queue-free");
                Submit("queue-next");
                Assert.AreNotEqual(queue, Result("queue").text);
                Submit("queue-reset");
                Assert.AreEqual(queue, Result("queue").text);
                for (int i = 0; i < MagnateConfig.DistrictDeliveriesPerLevel; i++) Submit("demand-deliver");
                Assert.IsFalse(Diagram("demand").text.Contains("↑"));
                Submit("demand-next");
                Assert.IsTrue(Diagram("demand").text.Contains("↑"));
                Submit("demand-reset");
                Assert.AreEqual(demand, Diagram("demand").text);
                Assert.AreEqual(traffic, Result("traffic").text);
                Assert.AreEqual(production, Result("production").text);
                Assert.AreEqual(queue, Result("queue").text);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator GeneratedMagnateDistrictGrowthReusesMeshAndLeavesGameUnchanged()
        {
            var generated = CityGenerator.Generate(42);
            var game = new LogisticsGame(generated, new[] { "A", "B" }, new[] { false, true },
                197, MagnateConfig.For(MagnateDifficulty.Normal), true);
            string before = game.CheckpointFingerprint();
            var hubIds = new System.Collections.Generic.List<string>();
            foreach (var hub in game.Hubs) hubIds.Add(hub.LocationId);
            var city = City3DScene.TryCreate(game.Map, 0, hubIds, districtGrowth: true);
            Assert.IsNotNull(city);
            try
            {
                bool tested = false;
                foreach (var district in game.Map.Districts)
                {
                    var building = city.GeneratedRoot.Find("District " + district.Id);
                    if (building == null) continue;
                    var mesh = building.GetComponent<MeshFilter>().sharedMesh;
                    var vertices = mesh.vertices;
                    var bounds = mesh.bounds;
                    if (!city.SetDistrictGrowth(district.Id, 1)) continue;
                    Assert.AreSame(mesh, building.GetComponent<MeshFilter>().sharedMesh);
                    Assert.IsFalse(city.SetDistrictGrowth(district.Id, 1));
                    Assert.IsTrue(city.SetDistrictGrowth(district.Id, 2));
                    var grown = mesh.vertices;
                    Assert.AreEqual(vertices.Length, grown.Length);
                    bool taller = false;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Assert.AreEqual(vertices[i].x, grown[i].x);
                        Assert.AreEqual(vertices[i].z, grown[i].z);
                        if (grown[i].y > vertices[i].y + 0.00001f) taller = true;
                    }
                    Assert.IsTrue(taller);
                    Assert.AreEqual(bounds.size.x, mesh.bounds.size.x, 0.00001f);
                    Assert.AreEqual(bounds.size.z, mesh.bounds.size.z, 0.00001f);
                    Assert.IsTrue(city.SetDistrictGrowth(district.Id, 0));
                    CollectionAssert.AreEqual(vertices, mesh.vertices);
                    tested = true;
                    break;
                }
                Assert.IsTrue(tested, "Generated city must contain eligible district buildings.");
                Assert.AreEqual(before, game.CheckpointFingerprint());
                yield return null;
            }
            finally { city.Dispose(); }
        }

        [UnityTest]
        public IEnumerator LocalCityWalkCanPauseReverseAndReleaseWithoutChangingTheMatch()
        {
            var map = CityHighwaysApp.LoadMap("CityHighways/Maps/paris");
            var game = new Game(map, new[] { "A", "B" }, new GameConfig(), 42);
            string before = JsonUtility.ToJson(game.CreateSave());
            bool reducedMotion = Ui.ReducedMotion;
            var city = City3DScene.TryCreate(map, 1);
            Assert.IsNotNull(city);
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Walk observation HUD");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            owner.SetActive(true);
            try
            {
                Ui.ReducedMotion = false;
                var view = new MapView { Use3D = true };
                view.style.width = 800;
                view.style.height = 600;
                document.rootVisualElement.Add(view);
                view.SetGame(game);
                var control = new CharacterObservationControl(view);
                document.rootVisualElement.Add(control);
                yield return null;
                view.RefreshLayout();
                void Submit(string name)
                {
                    var button = control.Q<Button>(name);
                    using var submit = NavigationSubmitEvent.GetPooled();
                    submit.target = button;
                    button.SendEvent(submit);
                }

                city.SyncPeople(game, 1f);
                Assert.IsNull(city.WalkObservationTarget);
                Assert.IsTrue(city.TryBuildPedestrianGraph(game, out var graph));
                Assert.Greater(graph.NodeCount, 1);
                Assert.Greater(graph.EdgeCount, 0);
                Assert.IsTrue(graph.TryGetNode(0, out _, out var laneLocation));
                Assert.IsTrue(game.IsLocationOpen(laneLocation));
                Assert.IsTrue(graph.TryFindPath(0, 1, game.IsLocationOpen, null, out var lanePath));
                CollectionAssert.AreEqual(new[] { 0, 1 }, lanePath);
                Assert.IsFalse(graph.TryFindPath(0, 1, _ => false, null, out _));
                int originalEdges = graph.EdgeCount;
                Assert.IsTrue(city.TryAuditPedestrianConnections(game, out var connectorAudit));
                Assert.IsNotNull(connectorAudit);
                Assert.That(connectorAudit.PrefabRendererCount, Is.InRange(0, CityPedestrianConnectorAudit.MaxPrefabRenderers));
                Assert.LessOrEqual(connectorAudit.Candidates.Count, CityPedestrianConnectorAudit.MaxCandidates);
                int clear = 0;
                foreach (var candidate in connectorAudit.Candidates)
                {
                    Assert.IsTrue(graph.TryGetNode(candidate.From, out _, out var fromLocation));
                    Assert.IsTrue(graph.TryGetNode(candidate.To, out _, out var toLocation));
                    Assert.AreNotEqual(fromLocation, toLocation);
                    Assert.IsTrue(game.IsLocationOpen(fromLocation));
                    Assert.IsTrue(game.IsLocationOpen(toLocation));
                    if (candidate.Issues == PedestrianConnectorIssue.None) clear++;
                }
                Assert.AreEqual(clear, connectorAudit.ClearCount);
                Assert.IsFalse(city.TryPlanPedestrianConnector(game,-1,1,out var invalidConnector));
                Assert.IsEmpty(invalidConnector);
                Assert.IsFalse(city.TryPlanPedestrianConnector(game,0,1,out _));
                foreach (var candidate in connectorAudit.Candidates)
                {
                    if (candidate.Issues != PedestrianConnectorIssue.None) continue;
                    Assert.IsTrue(city.TryPlanPedestrianConnector(game,candidate.From,candidate.To,out var connector));
                    CollectionAssert.AreEqual(new[]{candidate.A,candidate.B},connector);
                    break;
                }
                Assert.IsTrue(city.TryBuildPedestrianNetwork(game,out var network));
                Assert.AreEqual(graph.NodeCount,network.OriginalNodeCount);
                Assert.That(network.DirectCount+network.DetourCount,Is.InRange(0,CityPedestrianNetwork.MaxConnectors));
                Assert.LessOrEqual(network.DetourAttempts,CityPedestrianNetwork.MaxDetourAttempts);
                Assert.GreaterOrEqual(network.EdgeCount,originalEdges);
                Assert.IsTrue(network.TryFindRoute(0,1,game.IsLocationOpen,out var networkRoute));
                Assert.IsTrue(graph.TryGetNode(0,out var startPoint,out _));
                Assert.IsTrue(graph.TryGetNode(1,out var endPoint,out _));
                Assert.AreEqual(startPoint,networkRoute[0]);
                Assert.AreEqual(endPoint,networkRoute[networkRoute.Length-1]);
                Assert.IsFalse(network.TryFindRoute(0,1,_=>false,out _));
                Assert.IsTrue(network.TryCreatePlayback(0,1,game.IsLocationOpen,
                    CityPedestrianRoutePlayback.DefaultSpeed,1f,out var previewWalk));
                previewWalk.Sample(out var initialPreviewPoint,out _);
                Assert.AreEqual(startPoint,initialPreviewPoint);
                previewWalk.Advance(1.25f,true);
                Assert.Greater(previewWalk.Distance,0f);
                previewWalk.Sample(out var lastPreviewPoint,out _);
                previewWalk.Advance(1.5f,false);
                previewWalk.Sample(out var stoppedPreviewPoint,out _);
                Assert.IsTrue(previewWalk.Cancelled);
                Assert.AreEqual(lastPreviewPoint,stoppedPreviewPoint);
                Assert.IsNull(city.WalkObservationTarget);
                Assert.AreEqual(originalEdges, graph.EdgeCount);
                city.SetProfilePedestrian(ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")));
                city.SyncPeople(game, 1f);
                var target = city.WalkObservationTarget;
                Assert.IsNotNull(target);
#if UNITY_EDITOR
                var painted = city.GetPaintedCrosswalks();
                Assert.That(painted.Length,Is.InRange(1,CityPedestrianCrosswalk.MaxCrosswalks));
                foreach (var crossing in painted)
                {
                    Assert.That(Vector2.Distance(crossing.A,crossing.B),
                        Is.EqualTo(City3DScene.RoadWidth).Within(.00001f));
                    Assert.IsNotNull(game.Map.GetLocation(crossing.Location));
                }
                Assert.IsFalse(city.TryStartCrosswalkPreview(null));
                Assert.IsNull(city.NavigationPreview);
                if (city.ShowTraffic)
                    Assert.IsFalse(city.TryStartCrosswalkPreview(painted[0]));
                Assert.IsTrue(city.TryGetNavigationPreviewGraph(out var previewGraph));
                Assert.IsFalse(city.TryStartNavigationPreview(previewGraph,-1,1));
                Assert.IsNull(city.NavigationPreview);
                Assert.IsFalse(city.SetNavigationPreviewExclusiveProfile(true));
                Assert.IsFalse(city.NavigationPreviewExclusiveProfile);
                // The initial profile has no verified seat; adoption must not
                // mutate the ordinary walker or create a preview.
                Assert.IsFalse(city.TryAdoptProfileNavigation(out _));
                Assert.IsNull(city.NavigationPreview);
                Assert.AreSame(target,city.WalkObservationTarget);
                if (city.TryStartNavigationPreview(previewGraph,0,1))
                {
                    var separate = city.NavigationPreview.Root;
                    Assert.AreNotSame(target,separate);
                    Assert.AreSame(target,city.WalkObservationTarget);
                    Assert.IsFalse(city.SetNavigationPreviewExclusiveProfile(true));
                    Assert.IsFalse(city.NavigationPreviewExclusiveProfile);
                    Assert.IsNull(city.NavigationObservationTarget);
                    Assert.IsTrue(city.SetNavigationPreviewObservation(true));
                    Assert.AreSame(separate,city.NavigationObservationTarget);
                    control.Sync(city);
                    Assert.AreEqual(DisplayStyle.None,
                        control.Q<Button>("character-closeup-toggle").style.display.value);
                    Submit("character-observation-toggle");
                    Assert.IsTrue(view.IsObservingCharacter);
                    bool pausedBefore = city.WalkPaused;
                    Submit("character-walk-pause");
                    Assert.AreEqual(pausedBefore,city.WalkPaused);
                    Assert.IsFalse(city.NavigationPreview.Paused);
                    // Replacing a leg on the same root must not return the
                    // camera to its bookmark just because the route version changes.
                    var preview = city.NavigationPreview;
                    Assert.IsTrue(CityPedestrianRoutePlayback.TryCreate(preview.CopyRoutePoints(),
                        CityPedestrianRoutePlayback.DefaultSpeed,1f,out var replacement));
                    Assert.IsTrue(preview.TryReplaceRoute(replacement,1f));
                    Assert.AreEqual(1,preview.RouteVersion);
                    Assert.AreSame(separate,preview.Root);
                    control.Sync(city);
                    Assert.IsTrue(view.IsObservingCharacter);
                    Submit("character-observation-toggle");
                    Assert.IsFalse(view.IsObservingCharacter);
                    Assert.AreEqual(pausedBefore,city.WalkPaused);
                    Submit("character-observation-toggle");
                    Assert.IsTrue(view.IsObservingCharacter);
                    city.StopNavigationPreview();
                    control.Sync(city);
                    Assert.IsFalse(view.IsObservingCharacter);
                    Assert.IsFalse(city.NavigationPreviewObservationEnabled);
                    Assert.IsNull(city.NavigationObservationTarget);
                    Assert.IsNull(city.NavigationPreview);
                    Assert.IsFalse(city.SetNavigationPreviewObservation(true));
                    Assert.AreSame(target,city.WalkObservationTarget);
                }
                // A verified local seat may explicitly use a successfully
                // planned automatic preview as the sole dressed representation.
                city.SetProfilePedestrian(ProfileAppearance.FromOutfit(Outfit.DefaultFor("m")),0);
                city.SyncPeople(game,1f);
                target = city.WalkObservationTarget;
                Assert.IsNotNull(target);
                Assert.IsTrue(city.TryGetNavigationPreviewGraph(out previewGraph));
                if (city.TryStartAutomaticNavigationPreview(previewGraph,0,true,out _,out _))
                {
                    var automatic = city.NavigationPreview.Root;
                    Assert.IsTrue(city.SetNavigationPreviewExclusiveProfile(true));
                    Assert.IsTrue(city.NavigationPreviewExclusiveProfile);
                    Assert.IsFalse(city.TryReturnAdoptedProfile(out _));
                    Assert.IsFalse(city.RequestNavigationReturn());
                    Assert.AreEqual(0,city.NavigationPreview.QueuedReturnAttemptsRemaining);
                    Assert.AreSame(automatic,city.NavigationObservationTarget);
                    Assert.IsNull(city.WalkObservationTarget);
                    Assert.IsFalse(city.TryGetProfilePedestrianPosition(out _));
                    Assert.IsFalse(city.CanChooseNextWalkLocation);
                    Assert.IsFalse(city.CanInspectConstruction);
                    city.SyncPeople(game,1f);
                    Assert.IsNull(city.WalkObservationTarget);
                    Assert.AreSame(automatic,city.NavigationObservationTarget);
                    Assert.IsNull(city.BuildNavigationReplanReport("smoke"));
                    Assert.IsFalse(city.TryReplanNavigationPreview());
                    Assert.AreEqual(0,city.NavigationReplanAttempts);
                    city.NavigationPreview.Block();
                    bool replanned = city.TryReplanNavigationPreview();
                    Assert.AreEqual(1,city.NavigationReplanAttempts);
                    Assert.AreEqual(replanned ? 1 : 0,city.NavigationReplanSuccesses);
                    var sample = city.LastNavigationReplanSample;
                    Assert.IsNotNull(sample);
                    Assert.AreEqual(replanned,sample.success);
                    Assert.GreaterOrEqual(sample.graphMs,0d);
                    Assert.GreaterOrEqual(sample.totalMs,sample.graphMs);
                    StringAssert.Contains("smoke",city.BuildNavigationReplanReport("smoke"));
                    StringAssert.Contains("schemaVersion",city.BuildNavigationReplanReport("smoke"));
                    Assert.IsTrue(city.SetNavigationPreviewExclusiveProfile(false));
                    Assert.IsNull(city.NavigationPreview);
                    Assert.IsFalse(city.NavigationPreviewExclusiveProfile);
                    Assert.IsFalse(city.NavigationPreviewObservationEnabled);
                    Assert.AreEqual(0,city.NavigationReplanAttempts);
                    Assert.IsNull(city.LastNavigationReplanSample);
                    Assert.IsNull(city.BuildNavigationReplanReport("smoke"));
                    city.SyncPeople(game,1f);
                    target = city.WalkObservationTarget;
                    Assert.IsNotNull(target);
                    Assert.AreNotSame(automatic,target);
                }
#endif
                Assert.AreEqual(city.HasProfileWalker, city.TryGetProfilePedestrianPosition(out _));
                control.Sync(city);
                Assert.AreEqual(DisplayStyle.Flex, control.style.display.value);
                Assert.AreEqual(city.HasProfileWalker ? DisplayStyle.Flex : DisplayStyle.None,
                    control.Q<Button>("character-closeup-toggle").style.display.value);
                Submit("character-observation-toggle");
                Assert.IsTrue(view.IsObservingCharacter);
                var first = target.transform.position;
                city.SyncPeople(game, 1.5f);
                var second = target.transform.position;
                Assert.That(Vector3.Distance(first, second), Is.GreaterThan(.00001f));
                Submit("character-walk-pause");
                city.SyncPeople(game, 5f);
                Assert.AreEqual(second, target.transform.position);
                Submit("character-walk-reverse");
                Submit("character-walk-pause");
                city.SyncPeople(game, 5.5f);
                Assert.That(Vector3.Distance(first, target.transform.position), Is.LessThan(.00001f));
                yield return null;
                Submit("character-observation-toggle");
                Assert.IsFalse(view.IsObservingCharacter);
                city.SyncPeople(game, 6f);
                Assert.That(Vector3.Distance(second, target.transform.position), Is.LessThan(.00001f));
                Submit("character-observation-toggle");
                Submit("character-walk-pause");
                Assert.IsTrue(city.WalkPaused);
                city.ShowPeople = false;
                city.SyncPeople(game, 7f);
                control.Sync(city);
                Assert.IsFalse(view.IsObservingCharacter);
                Assert.AreEqual(DisplayStyle.None, control.style.display.value);
                Assert.IsNull(city.WalkObservationTarget);
                Assert.IsFalse(city.WalkPaused);
                city.ShowPeople = true;
                city.SyncPeople(game, 8f);
                Assert.IsNotNull(city.WalkObservationTarget);
                Ui.ReducedMotion = true;
                city.SyncPeople(game, 9f);
                Assert.IsNull(city.WalkObservationTarget);
                Assert.IsTrue(game.SameGameState(Game.Load(map, JsonUtility.FromJson<GameSaveData>(before))));
            }
            finally
            {
                city.Dispose();
                Ui.ReducedMotion = reducedMotion;
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClassicTurnSequenceSurvivesFramesAndSerialization()
        {
            var map = CityHighwaysApp.LoadMap("CityHighways/Maps/paris");
            var game = new Game(map, new[] { "A", "B" }, new GameConfig(), 42);
            var bot = new RandomBot(17);
            for (int i = 0; i < 12 && game.Phase != GamePhase.GameOver; i++)
            {
                var result = bot.Act(game);
                Assert.IsTrue(result.Success, result.Error);
                yield return null;
            }
            Assert.AreNotEqual(GamePhase.GameOver, game.Phase);
            var data = JsonUtility.FromJson<GameSaveData>(JsonUtility.ToJson(game.CreateSave()));
            Assert.IsTrue(game.SameGameState(Game.Load(map, data)));
            Assert.IsTrue(game.SameGameState(Game.Replay(map, data.start, data.history)));
        }

        [UnityTest]
        public IEnumerator CoopCheckpointCanReplaceAnAttachedMapAcrossFrames()
        {
            var setup = GameSetup.CreateCoopPractice(null, "Tester");
            var map = CityHighwaysApp.LoadMap(setup.mapResourcePath);
            var game = new Game(map, setup.PlayerNames(), setup.CreateConfig(), 2026);
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("CityHighways co-op smoke UI");
            owner.SetActive(false);
            var doc = owner.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            owner.SetActive(true);
            try
            {
                for (int i = 0; i < 5 && doc.rootVisualElement == null; i++) yield return null;
                Assert.IsNotNull(doc.rootVisualElement);
                var view = new MapView();
                doc.rootVisualElement.Add(view);
                view.SetGame(game);
                yield return null;
                Assert.IsNotNull(view.panel);
                var bot = new RandomBot(17);
                for (int i = 0; i < 12 && game.Phase != GamePhase.GameOver; i++)
                {
                    var result = bot.Act(game);
                    Assert.IsTrue(result.Success, result.Error);
                    yield return null;
                }
                Assert.AreNotEqual(GamePhase.GameOver, game.Phase);
                var snapshot = JsonUtility.FromJson<GameSaveData>(JsonUtility.ToJson(game.CreateSave()));
                var resumed = Game.Load(map, snapshot);
                Assert.IsTrue(resumed.IsCooperative);
                Assert.IsTrue(game.SameGameState(resumed));
                Assert.AreEqual(game.Crisis, resumed.Crisis);
                view.SetGame(resumed);
                yield return null;
                Assert.IsNotNull(view.panel);
                Assert.IsEmpty(view.PathRoads);
                Assert.IsNull(view.SelectedRoadId);
                view.RemoveFromHierarchy();
                Assert.IsNull(view.panel);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClockOnlyRenderRetainsHudControlsAcrossFrames()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("CityHighways clock smoke UI");
            owner.SetActive(false);
            var doc = owner.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            owner.SetActive(true);
            try
            {
                for (int i = 0; i < 5 && doc.rootVisualElement == null; i++) yield return null;
                Assert.IsNotNull(doc.rootVisualElement);
                var hud = new VisualElement();
                var label = new Label();
                var action = new Button { text = "Build", name = "build" };
                hud.Add(label);
                hud.Add(action);
                doc.rootVisualElement.Add(hud);
                HudTurnClock.Render(label, "Build", true, 11f, true);
                yield return null;
                Assert.IsNotNull(label.panel);
                Assert.AreEqual("Build  ·  remaining 0:11", label.text);
                HudTurnClock.Render(label, "Build", true, 10f, true);
                yield return null;
                Assert.AreEqual("Build  ·  remaining 0:10", label.text);
                Assert.AreEqual(Theme.Danger, label.style.color.value);
                Assert.AreSame(action, hud.Q<Button>("build"));
                Assert.AreEqual(2, hud.childCount);
                HudTurnClock.Render(label, "Ход", false, 0f, false);
                yield return null;
                Assert.AreEqual("Ход", label.text);
                Assert.AreEqual(Theme.Text, label.style.color.value);
                Assert.AreSame(action, hud.Q<Button>("build"));
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator MapViewReplacesCityAndClearsTransientState()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("CityHighways smoke UI");
            owner.SetActive(false);
            var doc = owner.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            owner.SetActive(true);
            try
            {
                for (int i = 0; i < 5 && doc.rootVisualElement == null; i++) yield return null;
                Assert.IsNotNull(doc.rootVisualElement);
                var view = new MapView();
                doc.rootVisualElement.Add(view);
                var first = CityHighwaysApp.LoadMap("CityHighways/Maps/paris");
                var second = CityHighwaysApp.LoadMap("CityHighways/Maps/berlin");
                view.SetGame(new Game(first, new[] { "A", "B" }, new GameConfig(), 42));
                yield return null;
                Assert.IsNotNull(view.panel);
                string road = first.Roads[0].Id;
                view.SelectedRoadId = road;
                view.Affordable.Add(road);
                view.BuildProgress[road] = 0.5f;
                view.PathRoads[road] = Color.red;
                view.SetGame(new Game(second, new[] { "A", "B" }, new GameConfig(), 42));
                yield return null;
                Assert.IsNull(view.SelectedRoadId);
                Assert.IsEmpty(view.Affordable);
                Assert.IsEmpty(view.BuildProgress);
                Assert.IsEmpty(view.PathRoads);
                view.RemoveFromHierarchy();
                Assert.IsNull(view.panel);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
            yield return null;
        }
    }
}
