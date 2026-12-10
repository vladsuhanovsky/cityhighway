using System;
using System.Globalization;
using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class AiBalanceLabWindow : EditorWindow
{
    BalanceMode mode;
    BalancePolicy policy = BalancePolicy.Smart;
    ScenarioKind scenario;
    CoopDifficultyKind coop;
    MagnateDifficulty magnate = MagnateDifficulty.Normal;
    MagnateTrafficPolicy trafficPolicy;
    bool productionChains, productionBacklog, fleetUpgrades, specializedProduction, dynamicCityDemand, specializedFleet;
    int mapIndex, players = 3, seed = 42, matches = 8, actionLimit = BalanceSimulation.MaxActions;
    bool paired;
    BalanceSmartVariant variant;
    BalanceRunReport report;
    BalancePairedReport pairedReport;
    string problem;
    Vector2 scroll;

    [MenuItem("City Highways/Лаборатория ИИ и баланса")]
    public static void Open() => GetWindow<AiBalanceLabWindow>("ИИ и баланс");

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        mode = (BalanceMode)EditorGUILayout.EnumPopup("Режим", mode);
        if (mode == BalanceMode.Magnate)
        {
            magnate = (MagnateDifficulty)EditorGUILayout.EnumPopup("Сложность", magnate);
            trafficPolicy = (MagnateTrafficPolicy)EditorGUILayout.EnumPopup("Эксперимент: движение", trafficPolicy);
            productionChains = EditorGUILayout.Toggle("Эксперимент: производственные цепочки", productionChains);
            using (new EditorGUI.DisabledScope(!productionChains))
                productionBacklog = EditorGUILayout.Toggle("Очередь готовой продукции", productionBacklog);
            using (new EditorGUI.DisabledScope(!productionChains))
                specializedProduction = EditorGUILayout.Toggle("Специализация переработки", specializedProduction);
            dynamicCityDemand = EditorGUILayout.Toggle("Динамический спрос районов", dynamicCityDemand);
            fleetUpgrades = EditorGUILayout.Toggle("Эксперимент: модернизация фур", fleetUpgrades);
            specializedFleet = EditorGUILayout.Toggle("Эксперимент: классы фур", specializedFleet);
            EditorGUILayout.HelpBox("Только симуляция: эти настройки не меняют обычные партии. Допуск резервирует пропускную способность по очереди хода; цепочки добавляют второй этап доставки.", MessageType.Info);
        }
        else
        {
            mapIndex = EditorGUILayout.Popup("Карта", mapIndex, GameSetup.Maps.Select(map => map.Title).ToArray());
            scenario = (ScenarioKind)EditorGUILayout.EnumPopup("Сценарий", scenario);
            policy = (BalancePolicy)EditorGUILayout.Popup("Боты", (int)policy,
                new[] { "Случайные", "Умные", "Один умный, остальные случайные" });
            if (mode == BalanceMode.Cooperative)
                coop = (CoopDifficultyKind)EditorGUILayout.EnumPopup("Сложность", coop);
        }
        players = EditorGUILayout.IntSlider("Игроки", players, 2, 5);
        seed = EditorGUILayout.IntField("Первый seed", seed);
        bool canPair = mode == BalanceMode.Classic && (policy == BalancePolicy.Mixed || policy == BalancePolicy.Smart);
        if (canPair) paired = EditorGUILayout.Toggle("Повторить seed с каждого места", paired);
        bool rotate = canPair && paired;
        bool compareSmart = rotate && policy == BalancePolicy.Smart;
        if (compareSmart)
            variant = (BalanceSmartVariant)EditorGUILayout.Popup("Вариант против штатного", (int)variant,
                new[] { "Штатный (контроль)", "Короткие сети", "Свои дороги", "Резерв участков", "Расширение сети", "Без карт удачи", "Без сделок", "Без улучшений", "Минимум контрактов", "Карты вслепую" });
        int max = rotate ? BalanceSimulation.MaxMatches / players : BalanceSimulation.MaxMatches;
        matches = EditorGUILayout.IntSlider(rotate ? "Блоков seed" : "Партий", Mathf.Min(matches, max), 1, max);
        actionLimit = EditorGUILayout.IntField("Лимит действий", actionLimit);
        if (GUILayout.Button("Запустить серию"))
        {
            problem = null;
            report = null;
            pairedReport = null;
            try
            {
                var options = new BalanceRunOptions
                {
                    mode = mode, policy = mode == BalanceMode.Magnate ? BalancePolicy.Logistics : policy,
                    scenario = mode == BalanceMode.Magnate ? ScenarioKind.Standard : scenario,
                    coopDifficulty = coop, magnateDifficulty = magnate,
                    magnateTrafficPolicy = mode == BalanceMode.Magnate ? trafficPolicy : MagnateTrafficPolicy.LegacyGridlock,
                    magnateProductionChains = mode == BalanceMode.Magnate && productionChains,
                    magnateProductionBacklog = mode == BalanceMode.Magnate && productionChains && productionBacklog,
                    magnateFleetUpgrades = mode == BalanceMode.Magnate && fleetUpgrades,
                    magnateSpecializedProduction = mode == BalanceMode.Magnate && productionChains && specializedProduction,
                    magnateDynamicCityDemand = mode == BalanceMode.Magnate && dynamicCityDemand,
                    magnateSpecializedFleet = mode == BalanceMode.Magnate && specializedFleet,
                    mapId = Path.GetFileName(GameSetup.Maps[mapIndex].Path),
                    players = players, firstSeed = seed, matches = matches, actionLimit = actionLimit
                };
                bool Cancel(int done, int total) => EditorUtility.DisplayCancelableProgressBar("Лаборатория ИИ и баланса",
                    $"Обработано: {done} из {total}", (float)done / total);
                var map = LoadMap(options);
                if (compareSmart) pairedReport = BalanceSimulation.RunSmartComparison(options, map, variant, Cancel);
                else if (rotate) pairedReport = BalanceSimulation.RunPaired(options, map, Cancel);
                else report = BalanceSimulation.Run(options, map, Cancel);
            }
            catch (Exception error) { problem = error.Message; }
            finally { EditorUtility.ClearProgressBar(); }
        }
        if (!string.IsNullOrEmpty(problem)) EditorGUILayout.HelpBox(problem, MessageType.Error);
        if (report != null) DrawReport();
        if (pairedReport != null) DrawPairedReport();
        EditorGUILayout.EndScrollView();
    }

    void DrawReport()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Итоги серии", EditorStyles.boldLabel);
        EditorGUILayout.LabelField($"Завершено: {report.completed} из {report.options.matches}" +
            (report.cancelled ? " · серия остановлена" : ""));
        EditorGUILayout.LabelField($"Лимит действий: {report.actionLimitReached} · отклонено: {report.rejectedActions} · без продвижения: {report.noProgress} · ошибки генерации: {report.generationFailed}");
        EditorGUILayout.LabelField($"Среднее число действий: {report.meanActions:0.0}");
        if (report.options.mode == BalanceMode.Magnate)
        {
            var completed = report.matches.Where(m => m.status == "completed").ToArray();
            EditorGUILayout.LabelField("Диагностика завершённых партий", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Проезды: {completed.Sum(m => m.actualTraversals)} из {completed.Sum(m => m.intendedTraversals)} запланированных");
            EditorGUILayout.LabelField($"Перегрузка дорог (дорога × раунд): {completed.Sum(m => m.overloadedRoadRounds)}");
            EditorGUILayout.LabelField($"Остановки: пробки {completed.Sum(m => m.jamStops)}, крупногабарит {completed.Sum(m => m.oversizedStops)}");
            EditorGUILayout.LabelField($"Очередь: отложено {completed.Sum(m => m.productionOutputsDeferred)}, остаток {completed.Sum(m => m.productionOutputsPending)}");
            EditorGUILayout.LabelField($"Районы: развито {completed.Sum(m => m.developedDistricts)}, уровней {completed.Sum(m => m.districtGrowthLevels)}, доставок в развитые {completed.Sum(m => m.deliveriesToDevelopedDistricts)}");
            if (report.options.magnateProductionChains)
                foreach (CargoKind kind in Enum.GetValues(typeof(CargoKind)))
                    EditorGUILayout.LabelField($"{LogisticsGame.KindTitle(kind)}: выпущено {completed.Sum(m => m.productionReleasedByKind[(int)kind])}, завершено {completed.Sum(m => m.productionCompletedByKind[(int)kind])}");
            if (report.options.magnateSpecializedFleet)
                foreach (MagnateTruckClass kind in Enum.GetValues(typeof(MagnateTruckClass)))
                    EditorGUILayout.LabelField($"{kind}: доставок {completed.Sum(m => m.fleetDeliveriesByClass[(int)kind])}, тяжёлых {completed.Sum(m => m.fleetHeavyDeliveriesByClass[(int)kind])}, скоропорта {completed.Sum(m => m.fleetPerishableDeliveriesByClass[(int)kind])}");
            EditorGUILayout.LabelField($"Парк: улучшений {completed.Sum(m => m.fleetUpgradesPurchased)}, потрачено очков стройки {completed.Sum(m => m.fleetUpgradeSpending)}");
            EditorGUILayout.LabelField($"Цепочки: начато {completed.Sum(m => m.productionStarted)}, доставлено сырья {completed.Sum(m => m.productionInputsDelivered)}, выпущено {completed.Sum(m => m.productionOutputsReleased)}, завершено {completed.Sum(m => m.productionCompleted)}, не выпущено {completed.Sum(m => m.productionOutputsDiscarded)}");
        }
        foreach (var row in report.seatWins.Select((rate, index) => (rate, index)))
            DrawRate($"Место {row.index + 1}", row.rate);
        if (report.teamWins != null) DrawRate("Команда", report.teamWins);
        DrawExport(report, "balance-run");
    }

    void DrawPairedReport()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Итоги перестановок по местам", EditorStyles.boldLabel);
        EditorGUILayout.LabelField($"Полных блоков: {pairedReport.completedBlocks} из {pairedReport.options.matches}" +
            (pairedReport.cancelled ? " · серия остановлена" : ""));
        EditorGUILayout.LabelField($"Завершено отдельных партий: {pairedReport.completedMatches}");
        if (pairedReport.completedBlocks > 0)
        {
            EditorGUILayout.LabelField($"{pairedReport.challengerPolicy} против {pairedReport.opponentPolicy}");
            EditorGUILayout.LabelField($"Доля побед сравниваемого бота: {pairedReport.meanSmartWinShare:P1}");
            EditorGUILayout.LabelField($"Разница очков с соперниками: {pairedReport.meanScoreDifference:+0.0;-0.0;0.0}");
            if (pairedReport.hasScoreInterval)
                EditorGUILayout.LabelField($"95% бутстреп-интервал: {pairedReport.scoreLower95:0.0} … {pairedReport.scoreUpper95:0.0}");
        }
        DrawExport(pairedReport, "balance-paired-run");
    }

    void DrawExport(object data, string fileName)
    {
        if (GUILayout.Button("Сохранить JSON"))
        {
            string path = EditorUtility.SaveFilePanel("Сохранить результаты", "", fileName, "json");
            if (!string.IsNullOrEmpty(path))
            {
                problem = null;
                try { File.WriteAllText(path, JsonUtility.ToJson(data, true)); }
                catch (Exception error) { problem = error.Message; }
            }
        }
    }

    static void DrawRate(string caption, BalanceWinRate rate) =>
        EditorGUILayout.LabelField(caption, rate.trials == 0 ? "Нет завершённых партий" :
            $"{rate.wins}/{rate.trials} ({rate.rate:P0}), 95% ДИ {rate.lower95:P0}–{rate.upper95:P0}");

    static CityMap LoadMap(BalanceRunOptions options)
    {
        CityMap map = null;
        if (options.mode != BalanceMode.Magnate)
        {
            var choice = GameSetup.Maps.FirstOrDefault(candidate => Path.GetFileName(candidate.Path) == options.mapId);
            if (choice == null) throw new ArgumentException("Неизвестная карта: " + options.mapId);
            map = CityHighwaysApp.LoadMap(choice.Path);
        }
        return map;
    }

    public static void RunBatch()
    {
        string[] args = Environment.GetCommandLineArgs();
        var defaults = new BalanceRunOptions();
        var mode = EnumValue(args, "-balanceMode", defaults.mode);
        var options = new BalanceRunOptions
        {
            mode = mode,
            mapId = Value(args, "-balanceMap", defaults.mapId),
            policy = EnumValue(args, "-balancePolicy", mode == BalanceMode.Magnate ? BalancePolicy.Logistics : defaults.policy),
            scenario = EnumValue(args, "-balanceScenario", defaults.scenario),
            coopDifficulty = EnumValue(args, "-balanceCoop", defaults.coopDifficulty),
            magnateDifficulty = EnumValue(args, "-balanceMagnate", defaults.magnateDifficulty),
            magnateTrafficPolicy = EnumValue(args, "-balanceMagnateTraffic", defaults.magnateTrafficPolicy),
            magnateProductionChains = Array.IndexOf(args, "-balanceMagnateProduction") >= 0,
            magnateProductionBacklog = Array.IndexOf(args, "-balanceMagnateBacklog") >= 0,
            magnateFleetUpgrades = Array.IndexOf(args, "-balanceMagnateFleet") >= 0,
            magnateSpecializedProduction = Array.IndexOf(args, "-balanceMagnateSpecialized") >= 0,
            magnateDynamicCityDemand = Array.IndexOf(args, "-balanceMagnateDynamicDemand") >= 0,
            magnateSpecializedFleet = Array.IndexOf(args, "-balanceMagnateSpecializedFleet") >= 0,
            players = IntValue(args, "-balancePlayers", defaults.players),
            firstSeed = IntValue(args, "-balanceSeed", defaults.firstSeed),
            matches = IntValue(args, "-balanceMatches", defaults.matches),
            actionLimit = IntValue(args, "-balanceActions", defaults.actionLimit)
        };
        bool rotate = Array.IndexOf(args, "-balancePaired") >= 0;
        bool hasVariant = Array.IndexOf(args, "-balanceVariant") >= 0;
        if (hasVariant && (!rotate || options.policy != BalancePolicy.Smart))
            throw new ArgumentException("-balanceVariant требует -balancePaired и политику Smart.");
        var map = LoadMap(options);
        object report;
        string prefix, summary;
        if (rotate)
        {
            var result = options.policy == BalancePolicy.Smart
                ? BalanceSimulation.RunSmartComparison(options, map, EnumValue(args, "-balanceVariant", BalanceSmartVariant.Standard))
                : BalanceSimulation.RunPaired(options, map);
            report = result;
            prefix = "Paired";
            summary = $"полных блоков {result.completedBlocks} из {options.matches}, завершено партий {result.completedMatches}";
        }
        else
        {
            var result = BalanceSimulation.Run(options, map);
            report = result;
            prefix = mode.ToString();
            summary = $"завершено {result.completed} из {options.matches}";
        }
        string directory = ArtifactDirectory();
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{prefix}-{options.firstSeed}-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, JsonUtility.ToJson(report, true));
        Debug.Log($"Лаборатория ИИ и баланса: {summary}. Отчёт: {path}");
    }

    public static void RunSmartMatrix()
    {
        const int maxCells = 32;
        var args = Environment.GetCommandLineArgs();
        var maps = MatrixValues(args, "-balanceMaps", "berlin,paris", value => value);
        var scenarios = MatrixValues(args, "-balanceScenarios", "Standard,Elections",
            value => ParseEnum<ScenarioKind>("-balanceScenarios", value));
        var seats = MatrixValues(args, "-balanceSeats", "2,4,5", value => ParseInt("-balanceSeats", value));
        var variants = MatrixValues(args, "-balanceVariants", "CompactNetworks,OwnRoads",
            value => ParseEnum<BalanceSmartVariant>("-balanceVariants", value));
        int seed = IntValue(args, "-balanceSeed", 500);
        int blocks = IntValue(args, "-balanceMatches", 8);
        int limit = IntValue(args, "-balanceActions", BalanceSimulation.MaxActions);
        if (seats.Any(count => count < 2 || count > 5) || blocks < 1 ||
            blocks > BalanceSimulation.MaxMatches / seats.Max() || seed < 0 ||
            seed > int.MaxValue - (blocks - 1) || limit < 1 || limit > BalanceSimulation.MaxActions)
            throw new ArgumentOutOfRangeException(nameof(args), "Параметры серии или диапазон seed вне допустимых пределов.");
        long cellCount = (long)maps.Length * scenarios.Length * seats.Length * variants.Length;
        if (cellCount > maxCells)
            throw new ArgumentException($"В матрице допускается до {maxCells} сочетаний.");

        var boards = maps.ToDictionary(id => id, id => LoadMap(new BalanceRunOptions { mapId = id }));
        string directory = Value(args, "-balanceOutput", Path.Combine(ArtifactDirectory(), $"Matrix-{seed}-{Guid.NewGuid():N}"));
        var export = new BalanceMatrixExport(directory);
        directory = export.DirectoryPath;
        int completed = 0;
        foreach (string map in maps)
        foreach (var scenario in scenarios)
        foreach (int players in seats)
        foreach (var variant in variants)
        {
            var options = new BalanceRunOptions
            {
                mapId = map, scenario = scenario, policy = BalancePolicy.Smart, players = players,
                firstSeed = seed, matches = blocks, actionLimit = limit
            };
            var report = BalanceSimulation.RunSmartComparison(options, boards[map], variant);
            export.Append(report, variant);
            completed += report.completedMatches;
        }
        Debug.Log($"Матрица ИИ: сочетаний {cellCount}, завершено партий {completed}. Отчёты: {directory}");
    }

    static string ArtifactDirectory() =>
        Path.GetFullPath(Path.Combine(Application.dataPath, "..", "artifacts", "balance-lab"));

    static T[] MatrixValues<T>(string[] args, string name, string fallback, Func<string, T> parse)
    {
        var values = Value(args, name, fallback).Split(',').Select(value => value.Trim()).ToArray();
        if (values.Any(string.IsNullOrEmpty))
            throw new ArgumentException($"Пустое значение в {name}.");
        return values.Select(parse).Distinct().ToArray();
    }

    static T EnumValue<T>(string[] args, string name, T fallback) where T : struct
        => ParseEnum<T>(name, Value(args, name, fallback.ToString()));

    static T ParseEnum<T>(string name, string value) where T : struct
    {
        if (Enum.TryParse(value, true, out T parsed) && Enum.IsDefined(typeof(T), parsed)) return parsed;
        throw new ArgumentException($"Некорректное значение {name}: {value}");
    }

    static int IntValue(string[] args, string name, int fallback)
        => ParseInt(name, Value(args, name, fallback.ToString(CultureInfo.InvariantCulture)));

    static int ParseInt(string name, string value)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return parsed;
        throw new ArgumentException($"Некорректное значение {name}: {value}");
    }

    static string Value(string[] args, string name, string fallback)
    {
        int index = Array.IndexOf(args, name);
        if (index < 0) return fallback;
        if (index + 1 < args.Length && args[index + 1].Length > 0) return args[index + 1];
        throw new ArgumentException($"Пропущено значение {name}.");
    }
}
