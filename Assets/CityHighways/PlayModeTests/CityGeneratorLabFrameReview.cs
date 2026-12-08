using System;
using System.Collections;
using System.Collections.Generic;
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
        const int FramesPerTurn = 4;
        const string Scenario = "magnate;seed=62;camera=central-fixed;viewport=1280x720;profile=custom-v2;workload=";

        [UnityTest, Description("Проверяет создание и выгрузку 3D-карты; по запросу сохраняет P95/P99 и память Unity.")]
        public IEnumerator ReviewFrameIntervalsAndSceneLifetime()
        {
            var args = Environment.GetCommandLineArgs();
            bool match = Array.IndexOf(args,"-cityLabMatchFrames") >= 0;
            bool capture = match || Array.IndexOf(args,"-cityLabFrames") >= 0;
            string directory = null;
            if (capture)
            {
                Assert.AreNotEqual(GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType,
                    "Для замеров кадров нужен графический режим Unity.");
                directory = Path.GetFullPath(Path.Combine(Application.dataPath,"..","artifacts",
                    "city-generator-lab-visual",(match ? "match-frames-" : "frames-") + Guid.NewGuid().ToString("N")));
                Directory.CreateDirectory(directory);
            }
            Assert.IsNull(City3DScene.ActiveScene);
            var settings = new CityDiagnosticSettings
            {
                version = CityDiagnosticSettings.RiverVersion,
                tributaries = 2,
                meanderPercent = CityDiagnosticSettings.MaxMeanderPercent
            };
            var panel = new Vector2(Width,Height);
            var light = new CityLight { Hour = 13f, Daylight = 1f };
            var memory = new StringBuilder("run,phase,unity_allocated_bytes,unity_reserved_bytes,mono_used_bytes\n");
            var matches = new StringBuilder("run,steps,transport_rounds,deliveries,score_1,score_2,score_3\n");
            string firstMatch = null;
            for (int run = 1; run <= (match ? 2 : capture ? 3 : 1); run++)
            {
                var city = CityGenerator.GenerateCustomDiagnostic(Seed,settings);
                Assert.AreEqual(Seed,city.Seed);
                var game = match
                    ? new LogisticsGame(city,new[] { "Bot 1","Bot 2","Bot 3" },new[] { true,true,true },
                        Seed,new MagnateConfig { RandomFirstPlayer = true })
                    : new LogisticsGame(city,new[] { "Review A","Review B" },null,Seed);
                var board = new BoardLayout(city.Map);
                board.SetPerspective(true,38f);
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
                            if (match)
                            {
                                string result = null;
                                yield return CaptureMatch(scene,game,board,panel,light,memory,run,summary => result = summary);
                                if (firstMatch == null) firstMatch = result;
                                else Assert.AreEqual(firstMatch,result,"Повторная партия дала другой результат.");
                                matches.Append(run).Append(',').AppendLine(result);
                            }
                            else
                            {
                                float deadline = Time.realtimeSinceStartup + 30f;
                                while (scene.FrameMonitor.SampleCount < Frames && Time.realtimeSinceStartup < deadline)
                                {
                                    scene.Sync(board,panel,Vector2.zero,light,null,Time.unscaledDeltaTime);
                                    yield return null;
                                }
                                Assert.AreEqual(Frames,scene.FrameMonitor.SampleCount,"Не удалось собрать требуемое число кадров.");
                                RecordMemory(memory,run,"active_scene");
                            }
                            var snapshot = scene.FrameMonitor.Capture();
                            var environment = City3DPerformanceEnvironment.Capture();
                            environment.width = surface.width;
                            environment.height = surface.height;
                            var baseline = City3DPerformanceBaseline.Create(city.Map.Name,Quality,
                                Scenario + (match ? "editor-playmode-bot-match" : "editor-playmode-scene"),
                                snapshot,captureEnvironment: environment);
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
                if (match) File.WriteAllText(Path.Combine(directory,"matches.csv"),matches.ToString());
                File.WriteAllText(Path.Combine(directory,"layout-settings.json"),JsonUtility.ToJson(settings,true));
                Debug.Log("Кадры и память контрольной 3D-сцены: " + directory);
            }
        }

        static IEnumerator CaptureMatch(City3DScene scene,LogisticsGame game,BoardLayout board,Vector2 panel,
            CityLight light,StringBuilder memory,int run,Action<string> summarize)
        {
            var trucks = new List<City3DScene.TruckView>();
            var rng = new System.Random(71);
            while (scene.FrameMonitor.IsWarmingUp)
            {
                SyncMatchFrame(scene,game,board,panel,light,trucks);
                yield return null;
            }
            scene.FrameMonitor.ResetSamples();
            RecordMemory(memory,run,"before_turns");
            int limit = game.Players.Count * game.TotalRounds * 2 + 1;
            Assert.Less(limit * FramesPerTurn,scene.FrameMonitor.SampleCapacity);
            int steps = 0, deliveries = 0, transportRounds = 0, lastReportRound = 0;
            while (game.Phase != MagnatePhase.GameOver && steps < limit)
            {
                bool opening = game.IsOpeningRound;
                if (game.Phase == MagnatePhase.Build) LogisticsBot.Build(game,rng);
                else LogisticsBot.Plan(game,rng);
                foreach (var hub in game.Hubs) scene.SetHub(hub.LocationId,(int)hub.Kind,hub.Level);
                for (int frame = 0; frame < FramesPerTurn; frame++)
                {
                    SyncMatchFrame(scene,game,board,panel,light,trucks);
                    yield return null;
                }
                if (opening && !game.IsOpeningRound) RecordMemory(memory,run,"after_opening");
                var report = game.LastReport;
                if (report != null && report.Round != lastReportRound)
                {
                    lastReportRound = report.Round;
                    transportRounds++;
                    deliveries += report.Moves.Count(move => move.Delivered != null);
                    if (transportRounds == 8) RecordMemory(memory,run,"after_transport_round_8");
                }
                steps++;
            }
            Assert.AreEqual(MagnatePhase.GameOver,game.Phase);
            Assert.AreEqual(game.Config.Rounds,transportRounds);
            Assert.Greater(deliveries,0);
            Assert.That(scene.FrameMonitor.SampleCount,Is.InRange(steps * FramesPerTurn - 1,steps * FramesPerTurn + 2));
            RecordMemory(memory,run,"game_over");
            summarize(FormattableString.Invariant(
                $"{steps},{transportRounds},{deliveries},{game.Players[0].Score},{game.Players[1].Score},{game.Players[2].Score}"));
        }

        static void SyncMatchFrame(City3DScene scene,LogisticsGame game,BoardLayout board,Vector2 panel,
            CityLight light,List<City3DScene.TruckView> trucks)
        {
            var gameBoard = game.Board;
            scene.Sync(board,panel,Vector2.zero,light,gameBoard.IsDistrictOpen,Time.unscaledDeltaTime);
            scene.SyncRoads(gameBoard);
            scene.SyncRoadDetails(gameBoard,Palette.PlayerColor,game.PublicOwner);
            float time = Time.unscaledTime;
            scene.SyncTraffic(gameBoard,time);
            scene.SyncPeople(gameBoard,time);
            trucks.Clear();
            foreach (var truck in game.Trucks)
            {
                var location = game.Map.GetLocation(truck.Location);
                var cargo = game.GetCargo(truck.Cargo);
                trucks.Add(new City3DScene.TruckView
                {
                    Id = truck.Id,
                    Position = BoardLayout.World(location.X,location.Y),
                    Heading = Vector3.forward,
                    Company = Palette.PlayerColor(truck.Owner),
                    Cargo = cargo != null ? MagnateView.KindColor(cargo.Kind) : (Color?)null
                });
            }
            scene.SyncTrucks(trucks);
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
