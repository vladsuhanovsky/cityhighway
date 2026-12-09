#if CITY_HIGHWAYS_STANDALONE_SMOKE
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class CityHighwaysApp
    {
        IEnumerator RunStandaloneSmoke()
        {
            var smoke = StandaloneSmokeSteps();
            try
            {
                while (true)
                {
                    bool more;
                    try { more = smoke.MoveNext(); }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                        Application.Quit(1);
                        break;
                    }
                    if (!more)
                    {
                        Debug.Log("Проверка самостоятельной сборки завершена.");
                        Application.Quit(0);
                        break;
                    }
                    yield return smoke.Current;
                }
            }
            finally { (smoke as IDisposable)?.Dispose(); }
        }

        IEnumerator StandaloneSmokeSteps()
        {
            RequireSmoke(Application.companyName == "CityHighways Test" &&
                Application.productName == "City Highways Standalone Smoke", "Данные сборки не изолированы.");
            RequireSmoke(NetPlatforms.Steam == null && NetPlatforms.Ugs == null, "Сетевые службы активны.");
            yield return null;
            RequireSmoke(_menu?.Root.panel != null && _menu.CurrentPageName == "home", "Главное меню не открылось.");
            RequireSmoke(Screen.width == Display.width && Screen.height == Display.height, "Не применилось разрешение окна.");

            var directory = Path.Combine(Application.persistentDataPath, "standalone-smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var rows = new List<string> { "run,load_ms,city_build_ms,frames,p95_ms,p99_ms,menu_bytes,game_bytes,after_menu_bytes" };
            for (int pass = 1; pass <= 3; pass++)
            {
                long before = Profiler.GetTotalAllocatedMemoryLong();
                UnityEngine.Random.InitState(2026);
                double started = Time.realtimeSinceStartupAsDouble;
                StartGame(new GameSetup
                {
                    practice = true, sound = false, magnate = false, hideCardsBetweenTurns = false,
                    players = new List<PlayerSlot>
                    {
                        new PlayerSlot("Smoke 1", false) { character = (int)CharacterKind.None },
                        new PlayerSlot("Smoke 2", false) { character = (int)CharacterKind.None }
                    }
                });
                while (_loading != null && Time.realtimeSinceStartupAsDouble - started < 60) yield return null;
                var scene = City3DScene.ActiveScene;
                var map = _game?.Root.Q<MapView>();
                RequireSmoke(_loading == null && map?.panel != null && scene != null, "Партия или 3D-город не открылись.");
                double loadMs = (Time.realtimeSinceStartupAsDouble - started) * 1000;
                var monitor = scene.FrameMonitor;
                monitor.BeginFreshWindow();
                double deadline = Time.realtimeSinceStartupAsDouble + 20;
                while (monitor.SampleCount < 180 && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                var frames = monitor.Capture();
                RequireSmoke(frames.Frames >= 180, "Не получена контрольная выборка кадров.");
                var baseline = City3DPerformanceBaseline.Create(scene.CityName,
                    Display.city3DQuality, "classic;map=moscow;camera=initial;viewport=1280x800;workload=standalone-opening",
                    frames, captureEnvironment: City3DPerformanceEnvironment.Capture());
                RequireSmoke(baseline.IsValid(out var reason), reason);
                long active = Profiler.GetTotalAllocatedMemoryLong();
                File.WriteAllText(Path.Combine(directory, $"frames-{pass}.json"), baseline.ToJson());
                var generation = scene.GenerationTiming;
                File.WriteAllText(Path.Combine(directory, $"generation-{pass}.csv"), generation.ExportCsv(Application.unityVersion));
                ShowMenu();
                yield return null;
                yield return null;
                RequireSmoke(_menu?.Root.panel != null && _game == null && City3DScene.ActiveScene == null,
                    "Главное меню не восстановилось или 3D-сцена не выгрузилась.");
                rows.Add(FormattableString.Invariant(
                    $"{pass},{loadMs:F2},{generation.TotalMilliseconds:F2},{frames.Frames},{frames.P95Ms:F2},{frames.P99Ms:F2},{before},{active},{Profiler.GetTotalAllocatedMemoryLong()}"));
                Debug.Log($"Проверка меню и карты после входа №{pass} пройдена.");
            }
            File.WriteAllLines(Path.Combine(directory, "standalone.csv"), rows);
            Debug.Log("Отчёт самостоятельной сборки: " + directory);
        }

        static void RequireSmoke(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException(message);
        }
    }
}
#endif
