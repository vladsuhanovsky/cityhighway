using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace CityHighways.PlayModeTests
{
    public sealed class CityGeneratorLabHudReview
    {
        const int Width = 1280;

        [UnityTest, Description("Проверяет штатный интерфейс «Магната», подписи карты и экран результатов.")]
        public IEnumerator MagnateHudPlaysOpeningAndTransportRound() => PlayMatch(62, "ru");

        [UnityTest, Description("Проходит полный матч на карте 109, проверяет английскую мини-карту и экран итогов при 1280 × 800.")]
        public IEnumerator MagnateHudPlaysPortMapInEnglish() => PlayMatch(109, "en");

        [UnityTest, Description("Проходит полный матч на карте 114, проверяет русскую мини-карту и экран итогов при 1280 × 800.")]
        public IEnumerator MagnateHudPlaysPortMapInRussian() => PlayMatch(114, "ru");

        [UnityTest, Description("Проверяет стоимость стройки, причины отказа и границы подсказки «Магната» в компактном HUD.")]
        public IEnumerator MagnateConstructionPreviewUsesCurrentRules()
        {
            const int seed = 62;
            var city = CityGenerator.Generate(seed);
            var setup = new GameSetup
            {
                practice = true, sound = false, magnateTutorialDone = true,
                players = new List<PlayerSlot> { new PlayerSlot("Player", false), new PlayerSlot("Bot", true) }
            };
            var game = new LogisticsGame(city, new[] { "Player", "Bot" },
                new[] { false, true }, seed, new MagnateConfig { RandomFirstPlayer = false });
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Magnate construction preview");
            owner.SetActive(false);
            var app = owner.AddComponent<CityHighwaysApp>();
            app.enabled = false;
            var display = new DisplaySettings { minimapScale = 1.3f, mapTooltipScale = 1.3f };
            typeof(CityHighwaysApp).GetProperty(nameof(CityHighwaysApp.Display)).SetValue(app, display);
            var doc = owner.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            string language = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage("en", savePreference: false);
                owner.SetActive(true);
                var view = new MagnateView(app, setup, game, recordResults: false);
                view.Root.style.width = 720;
                view.Root.style.height = 510;
                doc.rootVisualElement.Add(view.Root);
                view.Begin();
                yield return null;
                var map = view.Root.Q<MapView>();
                var tooltip = view.Root.Q<Label>("magnate-map-tooltip");
                var minimap = view.Root.Q<MiniMapView>();
                Assert.AreEqual(260f, minimap.layout.width, .01f);
                Assert.AreEqual(195f, minimap.Q("minimap-canvas").layout.height, .01f);
                Assert.AreEqual(16.9f, tooltip.style.fontSize.value.value, .01f);
                var edge = map.contentRect.size - Vector2.one;
                var road = city.Map.Roads.First(candidate => !game.IsBuilt(candidate.Id) &&
                    game.GetRoadConstructionBlocker(candidate) == null);
                int points = game.CurrentPlayer.BuildPoints;
                view.OnRoadHover(road, edge);
                StringAssert.Contains($"Buy: {game.BuildCost(road)} build points", tooltip.text);
                Assert.AreEqual(road.Id, map.PreviewRoadId);
                Assert.IsTrue(map.PreviewAllowed);
                Assert.AreEqual(points, game.CurrentPlayer.BuildPoints);
                Assert.IsFalse(game.IsBuilt(road.Id));
                yield return null;
                Assert.That(tooltip.worldBound.width, Is.GreaterThan(0f));
                Assert.IsTrue(tooltip.parent.worldBound.Contains(tooltip.worldBound.min));
                Assert.IsTrue(tooltip.parent.worldBound.Contains(tooltip.worldBound.max));

                game.CurrentPlayer.BuildPoints = 0;
                var blocker = game.GetRoadConstructionBlocker(road);
                view.OnRoadHover(road, edge);
                StringAssert.Contains($"You need {game.BuildCost(road)} build points.", tooltip.text);
                Assert.IsFalse(map.PreviewAllowed);
                Assert.AreEqual(blocker, game.BuildOrUpgrade(road.Id));
                Assert.IsFalse(game.IsBuilt(road.Id));

                game.CurrentPlayer.BuildPoints = points;
                Assert.IsNull(game.BuildOrUpgrade(road.Id));
                view.OnRoadHover(road, edge);
                StringAssert.Contains("Highways are unavailable in the opening round.", tooltip.text);
                Assert.IsNull(map.PreviewRoadId);
                var other = city.Map.Roads.First(candidate => !game.IsBuilt(candidate.Id));
                view.OnRoadHover(other, edge);
                StringAssert.Contains("You reached the road limit", tooltip.text);
                Assert.IsFalse(map.PreviewAllowed);
                var hub = game.Hubs.First();
                view.OnLocationHover(city.Map.GetLocation(hub.LocationId), edge);
                StringAssert.Contains("Hubs unlock in round two.", tooltip.text);
                Assert.IsNull(map.PreviewRoadId);
                Assert.AreEqual(game.GetHubUpgradeBlocker(hub), game.UpgradeHub(hub.LocationId));
                LocalizationService.SetLanguage("ru", savePreference: false);
                view.OnLocationHover(city.Map.GetLocation(hub.LocationId), edge);
                StringAssert.Contains("Хабы — со второго раунда.", tooltip.text);
                view.OnLocationHover(null, edge);
                Assert.AreEqual(DisplayStyle.None, tooltip.style.display.value);
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator MagnateForecastOpensEveryFreeTruckAndReturnsToFilteredList()
        {
            const int seed = 62;
            var setup = new GameSetup
            {
                practice = true, sound = false, magnateTutorialDone = true,
                players = new List<PlayerSlot> { new PlayerSlot("Player", false), new PlayerSlot("Bot", true) }
            };
            var game = new LogisticsGame(CityGenerator.Generate(seed), new[] { "Player", "Bot" },
                new[] { false, true }, seed, new MagnateConfig { RandomFirstPlayer = false, OpeningBuildRound = false });
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Magnate fleet navigation");
            owner.SetActive(false);
            var app = owner.AddComponent<CityHighwaysApp>();
            app.enabled = false;
            var audio = owner.AddComponent<AudioSource>();
            typeof(CityHighwaysApp).GetProperty(nameof(CityHighwaysApp.Display)).SetValue(app, new DisplaySettings { city3D = false });
            typeof(CityHighwaysApp).GetProperty(nameof(CityHighwaysApp.Sound)).SetValue(app, new SoundBank(audio) { Enabled = false });
            var doc = owner.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var view = new MagnateView(app, setup, game, recordResults: false);
                doc.rootVisualElement.Add(view.Root);
                view.Begin();
                yield return null;
                view.Tick(0);
                void Submit(string name)
                {
                    var control = view.Root.Q<Button>(name);
                    Assert.IsNotNull(control, name);
                    Assert.IsTrue(control.enabledInHierarchy, name);
                    using var evt = NavigationSubmitEvent.GetPooled();
                    evt.target = control;
                    control.SendEvent(evt);
                    view.Tick(0);
                }
                Submit("gamepad-magnate-routes");
                Assert.AreEqual(MagnatePhase.Plan, game.Phase);
                Submit("gamepad-fleet-forecast");
                var fleet = game.Trucks.Where(t => t.Owner == game.CurrentPlayerIndex).ToList();
                Assert.IsNotEmpty(fleet);
                foreach (var truck in fleet)
                    Assert.IsNotNull(view.Root.Q("magnate-forecast-card-" + truck.Id));
                Submit("gamepad-forecast-filter-Attention");
                Assert.IsNull(view.Root.Q("magnate-forecast-card-" + fleet[0].Id));
                Submit("gamepad-forecast-filter-Free");
                foreach (var truck in fleet)
                {
                    Submit("gamepad-forecast-truck-" + truck.Id);
                    yield return null;
                    Submit("gamepad-truck-back");
                    Assert.IsTrue(view.Root.Q("gamepad-forecast-filter-Free").ClassListContains("menu-active-tab"));
                    Assert.IsTrue(MagnateView.IdleTruck(truck, game.CurrentPlayerIndex));
                }
                Assert.AreEqual(MagnatePhase.Plan, game.Phase);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
        }

        static IEnumerator PlayMatch(int seed, string language)
        {
            var args = Environment.GetCommandLineArgs();
            bool captureMatrix = Array.IndexOf(args, "-cityLabHudMatrix") >= 0;
            bool captureFull = captureMatrix || (seed == 62 && Array.IndexOf(args, "-cityLabFullHudFrames") >= 0);
            bool capture = captureFull || (seed == 62 && Array.IndexOf(args, "-cityLabHudFrames") >= 0);
            bool full = captureFull || !capture;
            int height = captureMatrix || seed != 62 ? 800 : 720;
            if (capture) Assert.AreNotEqual(GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType);
            Assert.IsNull(City3DScene.ActiveScene);
            var profile = new CityDiagnosticSettings
            {
                version = CityDiagnosticSettings.RiverVersion,
                tributaries = 2,
                meanderPercent = CityDiagnosticSettings.MaxMeanderPercent
            };
            var city = CityGenerator.GenerateCustomDiagnostic(seed,profile);
            Assert.AreEqual(seed,city.Seed);
            var setup = new GameSetup
            {
                practice = true,
                sound = false,
                magnateTutorialDone = true,
                players = new List<PlayerSlot> { new PlayerSlot("Bot 1",true),
                    new PlayerSlot("Bot 2",true),new PlayerSlot("Bot 3",true) }
            };
            var game = new LogisticsGame(city,setup.players.Select(p => p.name).ToArray(),
                setup.players.Select(p => p.isBot).ToArray(),seed,new MagnateConfig { RandomFirstPlayer = true });
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("City Generator Lab HUD review");
            owner.SetActive(false);
            var app = owner.AddComponent<CityHighwaysApp>();
            // Подключаем только экран и беззвучный источник. Запуск приложения и сетевых служб остаётся выключенным.
            app.enabled = false;
            var audio = owner.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            var display = new DisplaySettings { city3D = capture, city3DQuality = 1 };
            typeof(CityHighwaysApp).GetProperty(nameof(CityHighwaysApp.Display)).SetValue(app,display);
            typeof(CityHighwaysApp).GetProperty(nameof(CityHighwaysApp.Sound)).SetValue(app,new SoundBank(audio) { Enabled = false });
            var doc = owner.AddComponent<UIDocument>();
            doc.panelSettings = settings;

            var previousDisplay = DisplaySettings.Active;
            int previousVsync = QualitySettings.vSyncCount, previousCap = Application.targetFrameRate;
            bool previousMotion = Ui.ReducedMotion;
            string previousLanguage = LocalizationService.Language;
            MagnateView view = null;
            Camera camera = null;
            RenderTexture world = null, hud = null;
            string directory = null;
            long memoryStart = 0, memoryEnd = 0;
            try
            {
                DisplaySettings.Active = display;
                Ui.ReducedMotion = false;
                LocalizationService.SetLanguage(language, savePreference: false);
                if (capture)
                {
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = 60;
                    hud = new RenderTexture(Width,height,24,RenderTextureFormat.ARGB32);
                    world = new RenderTexture(Width,height,24,RenderTextureFormat.ARGB32);
                    Assert.IsTrue(hud.Create());
                    Assert.IsTrue(world.Create());
                    settings.targetTexture = hud;
                    settings.clearColor = true;
                    settings.colorClearValue = Color.clear;
                }
                owner.SetActive(true);
                var root = doc.rootVisualElement;
                var font = Fonts.Regular;
                if (font != null) root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(font));
                view = new MagnateView(app,setup,game,recordResults: false);
                view.Root.style.width = Width;
                view.Root.style.height = height;
                root.Add(view.Root);
                view.Begin();
                yield return null;
                yield return null;
                var map = view.Root.Q<MapView>();
                Assert.IsNotNull(map?.panel);
                Assert.Greater(map.contentRect.width,50f);
                Assert.Greater(map.contentRect.height,50f);
                Assert.IsNotNull(view.Root.Q<Button>());

                City3DFrameMonitor monitor = null;
                var matchFrames = new List<float>();
                if (capture)
                {
                    view.Setup3D();
                    var scene = City3DScene.ActiveScene;
                    Assert.IsNotNull(scene);
                    camera = scene.GeneratedRoot.GetComponentInChildren<Camera>();
                    camera.targetTexture = world;
                    map.RefreshLayout();
                    view.Tick(0f);
                    monitor = scene.FrameMonitor;
                    monitor.BeginFreshWindow();
                    while (monitor.IsWarmingUp) yield return null;
                    monitor.ResetSamples();
                    memoryStart = Profiler.GetTotalAllocatedMemoryLong();
#if UNITY_EDITOR
                    if (captureFull) monitor.FrameRecorded += matchFrames.Add;
#endif
                }

                // Keep the opening checks bounded independently of the season length.
                float started = Time.realtimeSinceStartup;
                float deadline = started + (captureFull ? 150f : 30f);
                while (game.LastReport == null && Time.realtimeSinceStartup < deadline)
                {
                    Tick(view,app,capture ? Time.unscaledDeltaTime : .1f);
                    yield return null;
                }
                Assert.IsNotNull(game.LastReport,"Интерфейс не завершил первый раунд перевозок.");
                Assert.AreEqual(2,game.LastReport.Round);
                Assert.Greater(game.LastReport.Moves.Count,0);
                float animationTime = 0f;
                while (animationTime < 2.4f && Time.realtimeSinceStartup < deadline)
                {
                    float dt = capture ? Time.unscaledDeltaTime : .1f;
                    Tick(view,app,dt);
                    animationTime += dt;
                    yield return null;
                }
                Assert.GreaterOrEqual(animationTime,2.4f);
                Assert.AreEqual(3,game.Round);
                Assert.AreNotEqual(MagnatePhase.GameOver,game.Phase);
                Assert.AreEqual(capture,map.Layout.Perspective);
                var visible = map.Query<Label>(className: "map-location-label").ToList()
                    .Where(label => label.resolvedStyle.visibility == Visibility.Visible &&
                        label.parent.resolvedStyle.display != DisplayStyle.None && label.worldBound.width > 0f).ToArray();
                Assert.IsNotEmpty(visible, "На карте нет видимых подписей станций.");
                if (seed == 62)
                {
                    Assert.IsTrue(visible.Any(label => label.text == CityMapText.Name("Мостовая")));
                    Assert.IsTrue(visible.Any(label => label.text == CityMapText.Name("Заводская")));
                }
                for (int i = 0; i < visible.Length; i++)
                    for (int j = i + 1; j < visible.Length; j++)
                        Assert.IsFalse(visible[i].worldBound.Overlaps(visible[j].worldBound),
                            $"Перекрываются подписи {visible[i].text} и {visible[j].text}.");

                var caption = view.Root.Q<Label>("minimap-camera-caption");
                Assert.IsNotNull(caption);
                Assert.AreEqual(language == "en" ? "Camera" : "Камера", caption.text);
                Assert.AreEqual(WhiteSpace.NoWrap,caption.style.whiteSpace.value);
                if (capture)
                {
                    var captionSize = caption.MeasureTextSize(caption.text,0,VisualElement.MeasureMode.Undefined,
                        0,VisualElement.MeasureMode.Undefined);
                    Assert.GreaterOrEqual(caption.contentRect.width + 1f,captionSize.x);
                    Assert.IsTrue(caption.parent.Children().All(child =>
                        child.worldBound.xMax <= caption.parent.worldBound.xMax + 1f));
                }

                if (full)
                {
                    var results = view.Root.Q("magnate-match-results");
                    Assert.IsNotNull(results);
                    // Full matches render every turn. Allow for longer seasons and slow CI runners,
                    // but fail promptly when a round stalls instead of waiting for the whole budget.
                    Assert.AreEqual(20, game.TotalRounds);
                    float matchDeadline = started + game.TotalRounds * (captureFull ? 12f : 4f);
                    int observedRound = game.Round;
                    float progressTime = Time.realtimeSinceStartup;
                    while (results.style.display.value != DisplayStyle.Flex && Time.realtimeSinceStartup < matchDeadline)
                    {
                        Tick(view,app,capture ? Time.unscaledDeltaTime : .1f);
                        yield return null;
                        if (game.Round != observedRound)
                        {
                            observedRound = game.Round;
                            progressTime = Time.realtimeSinceStartup;
                        }
                        if (Time.realtimeSinceStartup - progressTime > (captureFull ? 30f : 15f)) break;
                    }
                    Assert.AreEqual(DisplayStyle.Flex, results.style.display.value,
                        $"Экран итогов не открылся. Раунд {game.Round}/{game.TotalRounds}, фаза {game.Phase}, " +
                        $"игрок {game.CurrentPlayerIndex}, прошло {Time.realtimeSinceStartup - started:F1} с, " +
                        $"без смены раунда {Time.realtimeSinceStartup - progressTime:F1} с.");
                    Assert.AreEqual(MagnatePhase.GameOver,game.Phase);
                    Assert.AreEqual(game.TotalRounds,game.LastReport.Round);
                    Assert.Greater(game.Players.Sum(player => player.Delivered),0);
                    yield return null;
                    var headlines = results.Query<Label>("magnate-results-winner").ToList();
                    Assert.AreEqual(1, headlines.Count, "Expected a single winner headline in the results.");
                    var winner = headlines[0];
                    var leader = game.Players.OrderByDescending(player => player.Score).First();
                    Assert.AreEqual((language == "en" ? "Winner · " : "Победитель · ") + leader.Name, winner.text);
                    Assert.Greater(winner.worldBound.height, 0);
                    Assert.IsTrue(results.worldBound.Contains(winner.worldBound.min));
                    Assert.IsTrue(results.worldBound.Contains(winner.worldBound.max));
                    if (!capture)
                    {
                        Assert.AreEqual(game.TotalRounds - 1, game.Reports.Count);
                        void Choose(string name)
                        {
                            var control = results.Q<Button>("gamepad-" + name);
                            Assert.IsNotNull(control, name);
                            Assert.IsTrue(control.enabledInHierarchy, name);
                            using var submit = NavigationSubmitEvent.GetPooled();
                            submit.target = control;
                            control.SendEvent(submit);
                        }
                        var scores = game.Players.Select(p => p.Score).ToArray();
                        Choose("results-history");
                        yield return null;
                        foreach (var company in game.Players)
                            Assert.IsNotNull(results.Q("report-score-" + company.Index));
                        Choose("report-earlier");
                        Choose("report-Trips");
                        var trip = game.Reports[game.Reports.Count - 2].Moves.First();
                        var source = results.Q("report-trip-" + trip.Truck);
                        Assert.IsNotNull(source);
                        Choose("report-history-" + trip.Truck);
                        Assert.IsNotNull(results.Q("magnate-truck-history"));
                        Assert.IsNull(results.Q("magnate-round-report"));
                        Choose("report-latest-trip");
                        Assert.IsFalse(results.Q<Button>("gamepad-report-next-trip").enabledSelf);
                        Choose("report-previous-trip");
                        if (trip.CrossedRoads.Count > 0)
                        {
                            Choose("report-step-next");
                            Choose("report-step-prev");
                            Choose("report-speed");
                            Choose("report-play");
                            Choose("report-play");
                        }
                        Choose("report-return");
                        Assert.IsNull(results.Q("magnate-truck-history"));
                        Assert.AreSame(source, results.Q("report-trip-" + trip.Truck));
                        Choose("report-Roads");
                        Choose("report-latest");
                        Assert.IsFalse(results.Q<Button>("gamepad-report-later").enabledSelf);
                        Choose("report-overview");
                        foreach (var company in game.Players)
                            Assert.IsNotNull(results.Q("overview-company-" + company.Index));
                        var latest = game.Reports.Last();
                        Choose("report-period");
                        Assert.AreEqual(3, results.Query<Button>().ToList().Count(b =>
                            b.name != null && b.name.StartsWith("gamepad-report-jump-", StringComparison.Ordinal)));
                        Choose("report-jump-" + latest.Round);
                        Assert.IsFalse(results.Q<Button>("gamepad-report-later").enabledSelf);
                        Choose("report-overview");
                        Choose("report-summary-Cargo");
                        Choose("report-owner");
                        var sample = game.Reports.Skip(game.Reports.Count - 3).SelectMany(r => r.Moves)
                            .LastOrDefault(m => m.Company == 0 && m.CargoKind.HasValue);
                        if (sample != null)
                        {
                            Choose("report-cargo-" + sample.CargoKind);
                            Assert.IsNotNull(results.Q("report-trip-" + sample.Truck));
                            Choose("report-clear-detail");
                            Choose("report-overview");
                        }
                        Choose("report-summary-Jams");
                        var problem = results.Query<Button>().ToList().FirstOrDefault(b =>
                            b.name != null && b.name.StartsWith("gamepad-report-jam-", StringComparison.Ordinal));
                        if (game.Reports.Skip(game.Reports.Count - 3).Any(r => r.Jams.Count > 0))
                        {
                            Assert.IsNotNull(problem);
                            var jam = problem.name.Substring("gamepad-report-jam-".Length);
                            Choose("report-jam-" + jam);
                            Assert.IsNotNull(results.Q("report-road-" + jam));
                        }
                        Assert.IsNotNull(results.Q("magnate-results-menu"));
                        Choose("results-history");
                        yield return null;
                        Assert.AreEqual(DisplayStyle.Flex, results.Q("gamepad-magnate-results-deliveries").resolvedStyle.display);
                        CollectionAssert.AreEqual(scores, game.Players.Select(p => p.Score));
                    }
                    Debug.Log($"Результат партии через HUD, seed {seed} ({language}): {string.Join(", ",game.Players.Select(player => player.Score))}. " +
                        $"Доставки: {game.Players.Sum(player => player.Delivered)}.");
                }
                if (capture)
                {
#if UNITY_EDITOR
                    if (captureFull) monitor.FrameRecorded -= matchFrames.Add;
#endif
                    var info = City3DPerformanceEnvironment.Capture();
                    info.width = world.width;
                    info.height = world.height;
                    var snapshot = captureFull ? City3DFrameMonitor.Summarize(matchFrames.ToArray()) : monitor.Capture();
                    Assert.Greater(snapshot.Frames, 0, "Монитор не записал интервалы кадров.");
                    string scenario = $"magnate;seed={seed};camera=central;viewport={Width}x{height};profile=custom-v2;workload=" +
                        (captureFull ? "editor-playmode-hud-match" : "editor-playmode-hud-round");
                    if (captureMatrix) scenario += $";language={language}";
                    var baseline = City3DPerformanceBaseline.Create(city.Map.Name,1,
                        scenario,snapshot,captureEnvironment: info);
                    memoryEnd = Profiler.GetTotalAllocatedMemoryLong();
                    directory = Path.GetFullPath(Path.Combine(Application.dataPath,"..","artifacts",
                        "city-generator-lab-visual",captureMatrix ? $"hud-matrix-{seed}-{language}-{Guid.NewGuid():N}" :
                            (captureFull ? "hud-match-frames-" : "hud-frames-") + Guid.NewGuid().ToString("N")));
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(Path.Combine(directory,"frames.json"),baseline.ToJson());
                    if (captureFull)
                    {
                        File.WriteAllLines(Path.Combine(directory,"frame-intervals.csv"),
                            new[] { "milliseconds" }.Concat(matchFrames.Select(frame => frame.ToString("R",CultureInfo.InvariantCulture))));
                        var scores = game.Players.Select(player => player.Score);
                        File.WriteAllText(Path.Combine(directory,"match.csv"),
                            "rounds,deliveries,score_1,score_2,score_3\n" +
                            FormattableString.Invariant($"{game.LastReport.Round},{game.Players.Sum(player => player.Delivered)},{string.Join(",",scores)}\n"));
                    }
                    WriteFrame(world,Path.Combine(directory,"world.png"));
                    WriteFrame(hud,Path.Combine(directory,"hud.png"));
                    Debug.Log("Артефакты партии с интерфейсом «Магната»: " + directory);
                }
            }
            finally
            {
                if (camera != null) camera.targetTexture = null;
                view?.Release3D();
                owner.SetActive(false);
                settings.targetTexture = null;
                if (hud != null) { hud.Release(); Object.Destroy(hud); }
                if (world != null) { world.Release(); Object.Destroy(world); }
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
                Ui.ReducedMotion = previousMotion;
                LocalizationService.SetLanguage(previousLanguage, savePreference: false);
                DisplaySettings.Active = previousDisplay;
                QualitySettings.vSyncCount = previousVsync;
                Application.targetFrameRate = previousCap;
            }
            yield return null;
            Assert.IsNull(City3DScene.ActiveScene);
            if (captureFull)
            {
                yield return null;
                File.WriteAllText(Path.Combine(directory,"memory.csv"),"phase,unity_allocated_bytes\n" +
                    FormattableString.Invariant($"before_turns,{memoryStart}\nresults,{memoryEnd}\nafter_dispose,{Profiler.GetTotalAllocatedMemoryLong()}\n"));
            }
        }

        static void Tick(MagnateView view,CityHighwaysApp app,float dt)
        {
            app.Tweener.Tick(dt);
            view.Tick(dt);
        }

        static void WriteFrame(RenderTexture surface,string path)
        {
            var previous = RenderTexture.active;
            var texture = new Texture2D(surface.width,surface.height,TextureFormat.RGBA32,false);
            try
            {
                RenderTexture.active = surface;
                texture.ReadPixels(new Rect(0,0,surface.width,surface.height),0,0);
                texture.Apply();
                Color sample = texture.GetPixel(0,0);
                bool hasContent = false;
                for (int y = 16; y < surface.height && !hasContent; y += 32)
                    for (int x = 16; x < surface.width && !hasContent; x += 32)
                        hasContent = texture.GetPixel(x,y) != sample;
                Assert.IsTrue(hasContent,"Графическая цель вернула одноцветный кадр.");
                File.WriteAllBytes(path,texture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(texture);
            }
        }
    }
}
