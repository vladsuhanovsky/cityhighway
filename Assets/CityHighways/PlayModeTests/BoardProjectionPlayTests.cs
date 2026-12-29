using System.Collections;
using System.Collections.Generic;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CityHighways.PlayModeTests
{
    public sealed class BoardProjectionPlayTests
    {
        [UnityTest]
        public IEnumerator SwitchingBoardViewsKeepsRoadTargetsAndGameState()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Map preview");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                var map = CityHighwaysApp.LoadMap("CityHighways/Maps/amsterdam");
                var game = new Game(map, new[] { "Alice", "Bob" }, new GameConfig(), 42);
                var view = new MapView { TiltEnabled = false, GroundRoads = true };
                view.style.width = 1200;
                view.style.height = 660;
                view.style.flexShrink = 0;
                root.Add(view);
                view.SetGame(game);
                yield return null;
                yield return null;
                view.RefreshLayout();
                Assert.IsFalse(view.Use3D);
                var layout = view.Layout;
                var road = map.Roads[0];
                var target = layout.GetSegments(road)[0].Center;
                Assert.AreEqual(road.Id, layout.RoadAt(target).Id);
                view.ZoomAt(target, 1.6f);
                for (int i = 0; i < 16; i++) view.Tick(.1f);
                Assert.AreEqual(1.6f, view.Zoom, .001f);
                Assert.AreEqual(road.Id, layout.RoadAt(layout.GetSegments(road)[0].Center)?.Id);
                view.ResetView();
                view.TiltEnabled = true;
                for (int i = 0; i < 20; i++) view.Tick(.1f);
                yield return null;
                Assert.AreEqual(1f, layout.Tilt, .001f);
                Assert.IsFalse(view.CanRotate);
                Assert.AreEqual(road.Id, layout.RoadAt(layout.GetSegments(road)[0].Center)?.Id);
                view.Use3D = true;
                view.RotateBy(45f);
                view.TiltBy(6f);
                for (int i = 0; i < 22; i++) view.Tick(.1f);
                yield return null;
                Assert.IsTrue(view.CanRotate);
                Assert.IsTrue(layout.Perspective);
                Assert.AreEqual(45f, layout.CameraYaw, .1f);
                Assert.AreEqual(44f, layout.MaxCameraTilt, .1f);
                Assert.AreEqual(road.Id, layout.RoadAt(layout.GetSegments(road)[0].Center)?.Id);
                view.Use3D = false;
                yield return null;
                Assert.IsFalse(layout.Perspective);
                Assert.AreEqual(1f, layout.Tilt, .001f);
                Assert.IsEmpty(game.History);
                root.Clear();
                var diagram = new MainMenuView.CityDiagram();
                root.Add(diagram);
                var maps = new Dictionary<string, CityMap>();
                var captions = new HashSet<string>();
                foreach (var city in GameSetup.Maps)
                {
                    diagram.ShowCity(city.Path, maps);
                    yield return null;
                    Assert.IsTrue(captions.Add(diagram.Q<Label>().text), city.Path);
                }
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }
    }
}
