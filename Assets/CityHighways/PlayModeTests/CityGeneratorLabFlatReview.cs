using System;
using System.Collections;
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
    public sealed class CityGeneratorLabFlatReview
    {
        const int Width = 1440, Height = 810;

        [UnityTest, Description("Проверяет плоскую карту, приближение дороги и портов на контрольных seed.")]
        public IEnumerator FlatMagnateMapShowsReviewSitesWithoutChangingTheMatch()
        {
            bool capture = Array.IndexOf(Environment.GetCommandLineArgs(), "-cityLabCapture") >= 0;
            string directory = null;
            if (capture)
            {
                Assert.AreNotEqual(GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType,
                    "Для снимков UI нужен графический режим Unity.");
                directory = Path.GetFullPath(Path.Combine(Application.dataPath,"..","artifacts",
                    "city-generator-lab-visual","flat-" + Guid.NewGuid().ToString("N")));
                Directory.CreateDirectory(directory);
            }

            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("City Generator Lab 2D review");
            owner.SetActive(false);
            var doc = owner.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            RenderTexture target = null;
            try
            {
                if (capture)
                {
                    target = new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32);
                    Assert.IsTrue(target.Create(),"Не удалось создать графическую цель для снимка карты.");
                    settings.targetTexture = target;
                    settings.clearColor = true;
                    var camera = owner.AddComponent<Camera>();
                    camera.cullingMask = 0;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                }
                owner.SetActive(true);
                var root = doc.rootVisualElement;
                Assert.IsNotNull(root);
                var font = Fonts.Regular;
                if (font != null) root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(font));
                var view = new MapView
                {
                    Interactive = false,
                    TiltEnabled = false,
                    CalmRoads = true,
                    PlainPublicRoads = true,
                    DashedFreeRoads = true,
                    HubIcons = true,
                    LocationScale = 1.3f
                };
                view.style.width = Width;
                view.style.height = Height;
                root.Add(view);
                var options = new CityDiagnosticSettings
                {
                    version = CityDiagnosticSettings.RiverVersion,
                    tributaries = 2,
                    meanderPercent = CityDiagnosticSettings.MaxMeanderPercent
                };
                foreach (int seed in new[] { 62,109,114 })
                {
                    var city = CityGenerator.GenerateCustomDiagnostic(seed,options);
                    Assert.AreEqual(seed,city.Seed);
                    var game = new LogisticsGame(city,new[] { "Review A","Review B" },null,seed);
                    string start = JsonUtility.ToJson(game.Board.CreateSave());
                    view.SetGame(game.Board);
                    yield return null;
                    yield return null;
                    view.RefreshLayout();
                    Assert.IsNotNull(view.panel);
                    Assert.IsFalse(view.Layout.Perspective);
                    Assert.Greater(view.Layout.Area.width,0f);
                    Assert.AreEqual(3,city.Map.Rivers.Count);
                    var port = city.Map.GetLocation(city.Hubs.Single(h => h.Kind == HubKind.Port).LocationId);
                    var focus = new Vector2(port.X,port.Y);
                    if (seed == 62)
                    {
                        var road = city.Map.GetRoad("r039");
                        Assert.IsNotNull(road);
                        var a = city.Map.GetLocation(road.A);
                        var b = city.Map.GetLocation(road.B);
                        focus = new Vector2((a.X + b.X) / 2f,(a.Y + b.Y) / 2f);
                    }

                    if (capture) WriteFrame(target,directory,seed,"overview");
                    view.ZoomBy(2.8f);
                    view.CenterOn(focus);
                    for (int i = 0; i < 20; i++) view.Tick(.1f);
                    yield return null;
                    yield return null;
                    Assert.Greater(view.Layout.Zoom,2f);
                    Assert.IsTrue(view.contentRect.Contains(view.Layout.ToScreen(focus.x,focus.y)));
                    Assert.AreEqual(start,JsonUtility.ToJson(game.Board.CreateSave()));
                    if (capture) WriteFrame(target,directory,seed,"detail");
                }
                if (capture) Debug.Log("Снимки плоской карты City Generator Lab: " + directory);
            }
            finally
            {
                owner.SetActive(false);
                if (target != null)
                {
                    settings.targetTexture = null;
                    target.Release();
                    Object.Destroy(target);
                }
                Object.Destroy(owner);
                Object.Destroy(settings);
                Object.Destroy(theme);
            }
            yield return null;
        }

        static void WriteFrame(RenderTexture target,string directory,int seed,string kind)
        {
            var previous = RenderTexture.active;
            var frame = new Texture2D(Width,Height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0,0,Width,Height),0,0);
                frame.Apply();
                var sample = frame.GetPixel(0,0);
                bool hasMap = false;
                for (int y = 16; y < Height && !hasMap; y += 32)
                    for (int x = 16; x < Width && !hasMap; x += 32)
                        hasMap = frame.GetPixel(x,y) != sample;
                Assert.IsTrue(hasMap,$"Seed {seed}: панель вернула одноцветный кадр.");
                File.WriteAllBytes(Path.Combine(directory,$"city-{seed}-2d-{kind}.png"),frame.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(frame);
            }
        }
    }
}
