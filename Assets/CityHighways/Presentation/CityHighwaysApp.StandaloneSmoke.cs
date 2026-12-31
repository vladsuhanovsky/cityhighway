#if CITY_HIGHWAYS_STANDALONE_SMOKE
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
            var args = Environment.GetCommandLineArgs();
            bool fullMatches = Array.IndexOf(args, "-cityHighwaysFullMatch") >= 0;
            var smoke = StandaloneSmokeSteps(fullMatches);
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

        IEnumerator StandaloneSmokeSteps(bool fullMatches)
        {
            RequireSmoke(Application.companyName == "CityHighways Test" &&
                Application.productName == "ViaTopia Standalone Smoke", "Данные сборки не изолированы.");
            RequireSmoke(NetPlatforms.Steam == null && NetPlatforms.Ugs == null, "Сетевые службы активны.");
            yield return null;
            RequireSmoke(_menu?.Root.panel != null && _menu.CurrentPageName == "home", "Главное меню не открылось.");
            RequireSmoke(_menu.Root.Q<Image>("home-viatopia")?.image != null, "Не загрузился логотип ViaTopia.");
            RequireSmoke(Screen.width == Display.width && Screen.height == Display.height, "Не применилось разрешение окна.");

            // The isolated benchmark times ordinary game startup with all lessons complete.
            foreach (var mode in new[] { GameMode.Classic, GameMode.Coop, GameMode.Magnate })
            {
                for (int i = 0; i < BookPractice.Exercises; i++) ModeAccess.Solve(Profiles.Active, mode, i);
                ModeAccess.Finish(Profiles.Active, mode, true);
            }
            var directory = Path.Combine(Application.persistentDataPath, "standalone-smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Debug.Log("Отчёт самостоятельной сборки: " + directory);
            // Drive the selected sequence inside the same exception/exit-code boundary.
            var steps = fullMatches ? StandaloneFullMatches(directory) : StandaloneOpenings(directory);
            try { while (steps.MoveNext()) yield return steps.Current; }
            finally { (steps as IDisposable)?.Dispose(); }
        }

        IEnumerator StandaloneOpenings(string directory)
        {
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
                CheckStandaloneMapSearch(map, _game.Root);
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
        }

        static void CheckStandaloneMapSearch(MapView map, VisualElement root)
        {
            var toggle = root.Q<Button>("minimap-search-toggle");
            RequireSmoke(toggle?.enabledInHierarchy == true, "Кнопка поиска на мини-карте недоступна.");
            SubmitStandaloneButton(toggle);
            var field = root.Q<TextField>("minimap-search-field");
            RequireSmoke(field != null && field.parent.style.display.value == DisplayStyle.Flex,
                "Окно поиска по карте не открылось.");
            field.value = "Кремль";
            var result = root.Q<Button>("minimap-search-location-kremlin");
            RequireSmoke(result != null, "Открытый Кремль не найден поиском.");
            float zoom = map.Zoom;
            SubmitStandaloneButton(result);
            RequireSmoke(map.Zoom > zoom && field.parent.style.display.value == DisplayStyle.None,
                "Результат поиска не переместил камеру.");
        }

        IEnumerator StandaloneFullMatches(string directory)
        {
            const int requestedSeed = 62;
            var rows = new List<string>
            {
                "run,requested_seed,accepted_seed,rounds,deliveries,score_1,score_2,score_3,load_ms,match_ms,frames,p95_ms,p99_ms,menu_bytes,before_turns_bytes,results_bytes,after_menu_bytes"
            };
            (int AcceptedSeed, int Deliveries, string Scores) firstMatch = default;
            for (int pass = 1; pass <= 2; pass++)
            {
                long before = Profiler.GetTotalAllocatedMemoryLong();
                double started = Time.realtimeSinceStartupAsDouble;
                StartMagnate(new GameSetup
                {
                    practice = true, sound = false, magnate = true, magnateTutorialDone = true,
                    players = new List<PlayerSlot>
                    {
                        new PlayerSlot("Bot 1", true), new PlayerSlot("Bot 2", true), new PlayerSlot("Bot 3", true)
                    }
                }, requestedSeed, recordResults: false);
                while (_magnate == null && _menu == null && Time.realtimeSinceStartupAsDouble - started < 60)
                    yield return null;
                var scene = City3DScene.ActiveScene;
                RequireSmoke(_magnate?.Root.panel != null && scene != null, "Партия «Магната» или 3D-город не открылись.");
                var game = _magnate.StandaloneSmokeGame;
                var overlay = _magnate.Root.Q("magnate-match-results");
                RequireSmoke(overlay != null, "В интерфейсе отсутствует экран итогов.");
                var monitor = scene.FrameMonitor;
                var frames = new List<float>();
                double matchStarted = Time.realtimeSinceStartupAsDouble;
                long beforeTurns = Profiler.GetTotalAllocatedMemoryLong();
                monitor.BeginFreshWindow();
                monitor.FrameRecorded += frames.Add;
                try
                {
                    while (overlay.style.display.value != DisplayStyle.Flex &&
                        Time.realtimeSinceStartupAsDouble - matchStarted < 150)
                        yield return null;
                }
                finally { monitor.FrameRecorded -= frames.Add; }
                double matchMs = (Time.realtimeSinceStartupAsDouble - matchStarted) * 1000;
                long resultsMemory = Profiler.GetTotalAllocatedMemoryLong();
                RequireSmoke(game.Phase == MagnatePhase.GameOver && game.LastReport?.Round == game.TotalRounds &&
                    overlay.style.display.value == DisplayStyle.Flex, "Партия не дошла до экрана итогов.");
                int deliveries = game.Players.Sum(player => player.Delivered);
                RequireSmoke(deliveries > 0, "В партии не было доставок.");
                var result = (game.City.Seed, deliveries, string.Join(",", game.Players.Select(player => player.Score)));
                if (pass == 1) firstMatch = result;
                else RequireSmoke(result == firstMatch, "Повтор партии дал другой итог.");

                var snapshot = City3DFrameMonitor.Summarize(frames.ToArray());
                string scenario = $"magnate;seed={requestedSeed};camera=initial;viewport=1280x800;workload=standalone-bot-match";
                var baseline = City3DPerformanceBaseline.Create(scene.CityName, Display.city3DQuality,
                    scenario, snapshot, captureEnvironment: City3DPerformanceEnvironment.Capture());
                RequireSmoke(baseline.IsValid(out var reason), reason);
                File.WriteAllText(Path.Combine(directory, $"match-frames-{pass}.json"), baseline.ToJson());
                File.WriteAllLines(Path.Combine(directory, $"match-intervals-{pass}.csv"),
                    new[] { "milliseconds" }.Concat(frames.Select(frame => frame.ToString("R", CultureInfo.InvariantCulture))));
                yield return null;
                var returnButton = overlay.Q<Button>("magnate-results-menu");
                RequireSmoke(returnButton?.enabledInHierarchy == true, "Кнопка возврата на экране итогов недоступна.");
                SubmitStandaloneButton(returnButton);
                yield return null;
                yield return null;
                RequireSmoke(_menu?.Root.panel != null && _magnate == null && City3DScene.ActiveScene == null,
                    "Кнопка итогов не вернула игру в меню или не выгрузила 3D-сцену.");
                double loadMs = (matchStarted - started) * 1000;
                rows.Add(FormattableString.Invariant(
                    $"{pass},{requestedSeed},{game.City.Seed},{game.TotalRounds},{deliveries},{result.Item3},{loadMs:F2},{matchMs:F2},{snapshot.Frames},{snapshot.P95Ms:F2},{snapshot.P99Ms:F2},{before},{beforeTurns},{resultsMemory},{Profiler.GetTotalAllocatedMemoryLong()}"));
                Debug.Log($"Полный матч «Магната» №{pass} пройден. Доставки: {deliveries}.");
            }
            File.WriteAllLines(Path.Combine(directory, "standalone-matches.csv"), rows);
        }

        static void SubmitStandaloneButton(Button button)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        static void RequireSmoke(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException(message);
        }
    }
}
#endif
