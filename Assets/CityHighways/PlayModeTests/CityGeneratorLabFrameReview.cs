using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CityHighways.PlayModeTests
{
    public sealed class CityGeneratorLabFrameReview
    {
        const int Seed = 62, Quality = 1, Width = 1280, Height = 720, Frames = 180;
        const string Scenario = "magnate;seed=62;camera=central-fixed;viewport=1280x720;profile=custom-v2;workload=editor-playmode-scene";

        [UnityTest, Description("Проверяет создание и выгрузку 3D-карты; по запросу сохраняет P95/P99 и память Unity.")]
        public IEnumerator ReviewFrameIntervalsAndSceneLifetime()
        {
            bool capture = Array.IndexOf(Environment.GetCommandLineArgs(), "-cityLabFrames") >= 0;
            string directory = null;
            if (capture)
            {
                Assert.AreNotEqual(GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType,
                    "Для замеров кадров нужен графический режим Unity.");
                directory = Path.GetFullPath(Path.Combine(Application.dataPath,"..","artifacts",
                    "city-generator-lab-visual","frames-" + Guid.NewGuid().ToString("N")));
                Directory.CreateDirectory(directory);
            }
            Assert.IsNull(City3DScene.ActiveScene);
            var settings = new CityDiagnosticSettings
            {
                version = CityDiagnosticSettings.RiverVersion,
                tributaries = 2,
                meanderPercent = CityDiagnosticSettings.MaxMeanderPercent
            };
            GeneratedCity city = CityGenerator.GenerateCustomDiagnostic(Seed,settings);
            Assert.AreEqual(Seed,city.Seed);
            var game = new LogisticsGame(city,new[] { "Review A","Review B" },null,Seed);
            var panel = new Vector2(Width,Height);
            var board = new BoardLayout(city.Map);
            board.SetPerspective(true,38f);
            var light = new CityLight { Hour = 13f, Daylight = 1f };
            var memory = new StringBuilder("run,phase,unity_allocated_bytes,unity_reserved_bytes,mono_used_bytes\n");
            for (int run = 1; run <= (capture ? 3 : 1); run++)
            {
                if (capture) RecordMemory(memory,run,"before_scene");
                using (var scene = City3DScene.TryCreate(city.Map,Quality,city.Hubs.Select(h => h.LocationId)))
                {
                    Assert.IsNotNull(scene);
                    var root = scene.GeneratedRoot;
                    scene.SyncRoads(game.Board);
                    foreach (var hub in city.Hubs) scene.SetHub(hub.LocationId,(int)hub.Kind,hub.Level);
                    Assert.Greater(scene.BuildingCount,0);
                    Assert.IsNotNull(scene.FrameMonitor);
                    if (capture)
                    {
                        board.Fit(new Rect(Vector2.zero,panel),1f);
                        scene.Sync(board,panel,Vector2.zero,light,null,0f);
                        var camera = root.GetComponentInChildren<Camera>();
                        var surface = new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32);
                        try
                        {
                            Assert.IsTrue(surface.Create(),"Не удалось создать графическую цель для замера.");
                            camera.targetTexture = surface;
                            scene.FrameMonitor.BeginFreshWindow();
                            float deadline = Time.realtimeSinceStartup + 30f;
                            while (scene.FrameMonitor.SampleCount < Frames && Time.realtimeSinceStartup < deadline)
                            {
                                scene.Sync(board,panel,Vector2.zero,light,null,Time.unscaledDeltaTime);
                                yield return null;
                            }
                            var snapshot = scene.FrameMonitor.Capture();
                            Assert.AreEqual(Frames,snapshot.Frames,"Не удалось собрать требуемое число кадров.");
                            var environment = City3DPerformanceEnvironment.Capture();
                            environment.width = surface.width;
                            environment.height = surface.height;
                            var baseline = City3DPerformanceBaseline.Create(city.Map.Name,Quality,Scenario,snapshot,
                                captureEnvironment: environment);
                            RecordMemory(memory,run,"active_scene");
                            string json = baseline.ToJson();
                            Assert.IsTrue(City3DPerformanceBaseline.TryFromJson(json,out _,out var reason),reason);
                            File.WriteAllText(Path.Combine(directory,$"run-{run}-frames.json"),json);
                            if (run == 1) WriteProofFrame(surface,Path.Combine(directory,"viewport.png"));
                        }
                        finally
                        {
                            camera.targetTexture = null;
                            surface.Release();
                            Object.Destroy(surface);
                        }
                    }
                    else
                    {
                        foreach (var camera in root.GetComponentsInChildren<Camera>()) camera.enabled = false;
                        yield return null;
                    }
                }
                yield return null;
                yield return null;
                Assert.IsNull(City3DScene.ActiveScene);
                if (capture) RecordMemory(memory,run,"after_dispose");
            }
            if (capture)
            {
                File.WriteAllText(Path.Combine(directory,"memory.csv"),memory.ToString());
                File.WriteAllText(Path.Combine(directory,"layout-settings.json"),JsonUtility.ToJson(settings,true));
                Debug.Log("Кадры и память контрольной 3D-сцены: " + directory);
            }
        }

        static void RecordMemory(StringBuilder output,int run,string phase)
        {
            output.AppendLine(FormattableString.Invariant(
                $"{run},{phase},{Profiler.GetTotalAllocatedMemoryLong()},{Profiler.GetTotalReservedMemoryLong()},{Profiler.GetMonoUsedSizeLong()}"));
        }

        static void WriteProofFrame(RenderTexture surface,string path)
        {
            var previous = RenderTexture.active;
            var texture = new Texture2D(Width,Height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active = surface;
                texture.ReadPixels(new Rect(0,0,Width,Height),0,0);
                texture.Apply();
                var sample = texture.GetPixel(0,0);
                bool hasMap = false;
                for (int y = 16; y < Height && !hasMap; y += 32)
                    for (int x = 16; x < Width && !hasMap; x += 32) hasMap = texture.GetPixel(x,y) != sample;
                Assert.IsTrue(hasMap,"Графическая цель вернула одноцветный кадр.");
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
