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
    int mapIndex, players = 3, seed = 42, matches = 8, actionLimit = BalanceSimulation.MaxActions;
    BalanceRunReport report;
    string problem;
    Vector2 scroll;

    [MenuItem("City Highways/Лаборатория ИИ и баланса")]
    public static void Open() => GetWindow<AiBalanceLabWindow>("ИИ и баланс");

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        mode = (BalanceMode)EditorGUILayout.EnumPopup("Режим", mode);
        if (mode == BalanceMode.Magnate)
            magnate = (MagnateDifficulty)EditorGUILayout.EnumPopup("Сложность", magnate);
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
        matches = EditorGUILayout.IntSlider("Партий", matches, 1, BalanceSimulation.MaxMatches);
        actionLimit = EditorGUILayout.IntField("Лимит действий", actionLimit);
        if (GUILayout.Button("Запустить серию"))
        {
            problem = null;
            report = null;
            try
            {
                report = Run(new BalanceRunOptions
                {
                    mode = mode, policy = mode == BalanceMode.Magnate ? BalancePolicy.Logistics : policy,
                    scenario = mode == BalanceMode.Magnate ? ScenarioKind.Standard : scenario,
                    coopDifficulty = coop, magnateDifficulty = magnate,
                    mapId = Path.GetFileName(GameSetup.Maps[mapIndex].Path),
                    players = players, firstSeed = seed, matches = matches, actionLimit = actionLimit
                }, (done, total) => EditorUtility.DisplayCancelableProgressBar("Лаборатория ИИ и баланса",
                    $"Завершено прогонов: {done} из {total}", (float)done / total));
            }
            catch (Exception error) { problem = error.Message; }
            finally { EditorUtility.ClearProgressBar(); }
        }
        if (!string.IsNullOrEmpty(problem)) EditorGUILayout.HelpBox(problem, MessageType.Error);
        if (report != null) DrawReport();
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
        foreach (var row in report.seatWins.Select((rate, index) => (rate, index)))
            DrawRate($"Место {row.index + 1}", row.rate);
        if (report.teamWins != null) DrawRate("Команда", report.teamWins);
        if (GUILayout.Button("Сохранить JSON"))
        {
            string path = EditorUtility.SaveFilePanel("Сохранить результаты", "", "balance-run", "json");
            if (!string.IsNullOrEmpty(path))
            {
                problem = null;
                try { File.WriteAllText(path, JsonUtility.ToJson(report, true)); }
                catch (Exception error) { problem = error.Message; }
            }
        }
    }

    static void DrawRate(string caption, BalanceWinRate rate) =>
        EditorGUILayout.LabelField(caption, rate.trials == 0 ? "Нет завершённых партий" :
            $"{rate.wins}/{rate.trials} ({rate.rate:P0}), 95% ДИ {rate.lower95:P0}–{rate.upper95:P0}");

    static BalanceRunReport Run(BalanceRunOptions options, Func<int, int, bool> cancel = null)
    {
        CityMap map = null;
        if (options.mode != BalanceMode.Magnate)
        {
            var choice = GameSetup.Maps.FirstOrDefault(candidate => Path.GetFileName(candidate.Path) == options.mapId);
            if (choice == null) throw new ArgumentException("Неизвестная карта: " + options.mapId);
            map = CityHighwaysApp.LoadMap(choice.Path);
        }
        return BalanceSimulation.Run(options, map, cancel);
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
            players = IntValue(args, "-balancePlayers", defaults.players),
            firstSeed = IntValue(args, "-balanceSeed", defaults.firstSeed),
            matches = IntValue(args, "-balanceMatches", defaults.matches),
            actionLimit = IntValue(args, "-balanceActions", defaults.actionLimit)
        };
        var report = Run(options);
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "artifacts", "balance-lab"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{mode}-{options.firstSeed}-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, JsonUtility.ToJson(report, true));
        Debug.Log($"Лаборатория ИИ и баланса: завершено {report.completed} из {options.matches}. Отчёт: {path}");
    }

    static T EnumValue<T>(string[] args, string name, T fallback) where T : struct
    {
        string value = Value(args, name, fallback.ToString());
        if (Enum.TryParse(value, true, out T parsed) && Enum.IsDefined(typeof(T), parsed)) return parsed;
        throw new ArgumentException($"Некорректное значение {name}: {value}");
    }

    static int IntValue(string[] args, string name, int fallback)
    {
        string value = Value(args, name, fallback.ToString(CultureInfo.InvariantCulture));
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
