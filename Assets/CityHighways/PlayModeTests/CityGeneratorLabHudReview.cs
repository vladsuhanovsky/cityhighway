using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace CityHighways.PlayModeTests
{
    public sealed class CityGeneratorLabHudReview
    {
        const int Seed = 62, Width = 1280, Height = 720;

        [UnityTest, Description("Проверяет штатный интерфейс «Магната» от начала стройки до первой перевозки.")]
        public IEnumerator MagnateHudPlaysOpeningAndTransportRound()
        {
            bool capture = Array.IndexOf(Environment.GetCommandLineArgs(),"-cityLabHudFrames") >= 0;
            if (capture) Assert.AreNotEqual(GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType);
            Assert.IsNull(City3DScene.ActiveScene);
            var profile = new CityDiagnosticSettings
            {
                version = CityDiagnosticSettings.RiverVersion,
                tributaries = 2,
                meanderPercent = CityDiagnosticSettings.MaxMeanderPercent
            };
            var city = CityGenerator.GenerateCustomDiagnostic(Seed,profile);
            Assert.AreEqual(Seed,city.Seed);
            var setup = new GameSetup
            {
                practice = true,
                sound = false,
                magnateTutorialDone = true,
                players = new List<PlayerSlot> { new PlayerSlot("Bot 1",true),
                    new PlayerSlot("Bot 2",true),new PlayerSlot("Bot 3",true) }
            };
            var game = new LogisticsGame(city,setup.players.Select(p => p.name).ToArray(),
                setup.players.Select(p => p.isBot).ToArray(),Seed,new MagnateConfig { RandomFirstPlayer = true });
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
            MagnateView view = null;
            Camera camera = null;
            RenderTexture world = null, hud = null;
            try
            {
                DisplaySettings.Active = display;
                Ui.ReducedMotion = false;
                if (capture)
                {
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = 60;
                    hud = new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32);
                    world = new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32);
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
                view = new MagnateView(app,setup,game);
                view.Root.style.width = Width;
                view.Root.style.height = Height;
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
                }

                float deadline = Time.realtimeSinceStartup + 30f;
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
                var caption = view.Root.Q<Label>("minimap-camera-caption");
                Assert.IsNotNull(caption);
                Assert.AreEqual(WhiteSpace.NoWrap,caption.style.whiteSpace.value);
                if (capture)
                {
                    var captionSize = caption.MeasureTextSize(caption.text,0,VisualElement.MeasureMode.Undefined,
                        0,VisualElement.MeasureMode.Undefined);
                    Assert.GreaterOrEqual(caption.contentRect.width + 1f,captionSize.x);
                    Assert.IsTrue(caption.parent.Children().All(child =>
                        child.worldBound.xMax <= caption.parent.worldBound.xMax + 1f));
                    var info = City3DPerformanceEnvironment.Capture();
                    info.width = world.width;
                    info.height = world.height;
                    var snapshot = monitor.Capture();
                    var baseline = City3DPerformanceBaseline.Create(city.Map.Name,1,
                        "magnate;seed=62;camera=central;viewport=1280x720;profile=custom-v2;workload=editor-playmode-hud-round",
                        snapshot,captureEnvironment: info);
                    string directory = Path.GetFullPath(Path.Combine(Application.dataPath,"..","artifacts",
                        "city-generator-lab-visual","hud-frames-" + Guid.NewGuid().ToString("N")));
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(Path.Combine(directory,"frames.json"),baseline.ToJson());
                    WriteFrame(world,Path.Combine(directory,"world.png"));
                    WriteFrame(hud,Path.Combine(directory,"hud.png"));
                    Debug.Log("Начало партии с интерфейсом «Магната»: " + directory);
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
                DisplaySettings.Active = previousDisplay;
                QualitySettings.vSyncCount = previousVsync;
                Application.targetFrameRate = previousCap;
            }
            yield return null;
            Assert.IsNull(City3DScene.ActiveScene);
        }

        static void Tick(MagnateView view,CityHighwaysApp app,float dt)
        {
            app.Tweener.Tick(dt);
            view.Tick(dt);
        }

        static void WriteFrame(RenderTexture surface,string path)
        {
            var previous = RenderTexture.active;
            var texture = new Texture2D(Width,Height,TextureFormat.RGBA32,false);
            try
            {
                RenderTexture.active = surface;
                texture.ReadPixels(new Rect(0,0,Width,Height),0,0);
                texture.Apply();
                Color sample = texture.GetPixel(0,0);
                bool hasContent = false;
                for (int y = 16; y < Height && !hasContent; y += 32)
                    for (int x = 16; x < Width && !hasContent; x += 32)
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
