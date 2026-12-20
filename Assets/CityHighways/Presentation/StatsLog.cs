using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;

namespace CityHighways.Presentation
{
    [Serializable]
    public class PlayerStat
    {
        public string name;
        public string playerId;
        public bool guest;
        public int seat;
        /// <summary>human, smart или random.</summary>
        public string kind;
        public int total;
        public int roadPoints;
        public int contractPoints;
        public int completedContracts;
        public int failedContracts;
        public int tollsPaid;
        public int tollsEarned;
        public int jamFees;
        public int networkDistricts;
        public int roadPiecesLeft;
        public bool winner;
        /// <summary>Название персонажа («» — без персонажа).</summary>
        public string character;
        public int goalPoints;
        public int luckPoints;
        public int characterPoints;
        /// <summary>Дороги игрока к концу партии (id) — для тепловой карты. В старых записях пусто.</summary>
        public string[] roads;
        /// <summary>Достижения профиля, открытые этой партией (названия). В старых записях пусто.</summary>
        public string[] achievements;

        // Магнат: доставки, заказы мэрии, пробки, плата с хабов, потери (конфискации и кражи), репутация к концу.
        public int delivered;
        public int mayorOrders;
        public int jams;
        public int hubFees;
        public int losses;
        public int perishableOnTime;
        public string reputation;
    }

    [Serializable]
    public class GameStat
    {
        public string date;
        public string map;
        public int turns;
        public int seconds;
        public PlayerStat[] results;
        /// <summary>Сетевая партия (Relay или Steam).</summary>
        public bool online;
        /// <summary>Кооператив «Город против всех»: победители — вся команда или никто.</summary>
        public bool coop;
        /// <summary>Сценарий партии (название) и путь карты в Resources — для обзора партии и тепловой карты.</summary>
        public string scenario;
        public string mapPath;
        /// <summary>Режим: magnate, classic или coop (в старых записях пусто — тогда по отметке coop).</summary>
        public string mode;
        /// <summary>Сложность магната (название).</summary>
        public string difficulty;
        /// <summary>Id повтора партии (Replays); пусто — повтора нет (магнат, старые записи).</summary>
        public string replay;
        /// <summary>Рейд: чей рекорд побивали и сколько у него было (пусто — обычная партия).</summary>
        public string ghost;
        public int ghostScore;
    }

    /// <summary>Итоги каждой партии — по строке JSON в cityhighways_stats.jsonl (удобно смотреть баланс).</summary>
    public static class StatsLog
    {
        public static string FilePath => Path.Combine(Application.persistentDataPath, "cityhighways_stats.jsonl");

        /// <param name="achievementsByName">Открытые этой партией достижения по имени профиля (из Profiles.CreditAfterGame).</param>
        public static void Append(Game game, GameSetup setup, float seconds, bool online = false,
            Dictionary<string, List<string>> achievementsByName = null, string replayId = null, string ghost = null, int ghostScore = 0, int localSeat = -1,
            IReadOnlyList<NetSeat> seats = null)
        {
            if (game?.Result == null) return;
            try
            {
                int ownerSeat = online ? localSeat : Profiles.ProgressSeat(setup);
                var winners = new HashSet<int>(game.Result.Winners.Select(w => w.PlayerIndex));
                var stat = new GameStat
                {
                    date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    map = game.Map.Name,
                    turns = game.TurnNumber,
                    seconds = Mathf.RoundToInt(seconds),
                    online = online,
                    coop = game.IsCooperative,
                    mode = game.IsCooperative ? "coop" : "classic",
                    scenario = setup != null ? Scenarios.Title((ScenarioKind)Mathf.Clamp(setup.scenario, 0, Scenarios.All.Count - 1)) : "",
                    mapPath = setup?.mapResourcePath ?? "",
                    replay = replayId ?? "",
                    ghost = ghost ?? "",
                    ghostScore = ghostScore,
                    results = game.Result.Ranking.Select(s => new PlayerStat
                    {
                        name = s.PlayerName,
                        kind = ResultKind(setup, s.PlayerIndex, online ? seats : null, ownerSeat),
                        seat = s.PlayerIndex,
                        playerId = OwnerId(Profiles.Book, ownerSeat, s.PlayerIndex),
                        guest = s.PlayerIndex != ownerSeat && ResultKind(setup, s.PlayerIndex, online ? seats : null, ownerSeat) == "human",
                        total = s.Total,
                        roadPoints = s.RoadPoints,
                        contractPoints = s.ContractPoints,
                        completedContracts = s.CompletedContracts,
                        failedContracts = s.FailedContracts,
                        tollsPaid = s.TollsPaid,
                        tollsEarned = s.TollsEarned,
                        jamFees = s.JamFees,
                        networkDistricts = s.NetworkDistricts,
                        roadPiecesLeft = game.Players[s.PlayerIndex].RoadPieces,
                        winner = winners.Contains(s.PlayerIndex),
                        character = s.Character == CharacterKind.None ? "" : Characters.Title(s.Character),
                        goalPoints = s.GoalPoints,
                        luckPoints = s.LuckPoints,
                        characterPoints = s.CharacterPoints,
                        roads = game.Map.Roads.Where(r => game.GetRoadOwner(r.Id) == s.PlayerIndex).Select(r => r.Id).ToArray(),
                        achievements = s.PlayerIndex == ownerSeat && achievementsByName != null && achievementsByName.TryGetValue(s.PlayerName, out var list)
                            ? list.ToArray() : new string[0]
                    }).ToArray()
                };
                File.AppendAllText(FilePath, JsonUtility.ToJson(stat) + "\n");
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось записать статистику: " + e.Message);
            }
        }

        /// <summary>Итог партии «Логистического магната».</summary>
        public static void AppendMagnate(LogisticsGame game, GameSetup setup, float seconds, Dictionary<string, List<string>> achievementsByName = null)
        {
            if (game == null || game.Phase != MagnatePhase.GameOver) return;
            try
            {
                int best = game.Players.Max(p => p.Score);
                var stat = new GameStat
                {
                    date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    map = game.Map.Name,
                    turns = game.TotalRounds,
                    seconds = Mathf.RoundToInt(seconds),
                    mode = "magnate",
                    difficulty = MagnateConfig.Title(game.Config.Difficulty),
                    scenario = "",
                    mapPath = "",
                    results = game.Players.OrderByDescending(p => p.Score).Select(p => new PlayerStat
                    {
                        name = p.Name,
                        kind = Kind(setup, p.Index),
                        seat = p.Index,
                        playerId = OwnerId(Profiles.Book, Profiles.ProgressSeat(setup), p.Index),
                        guest = p.Index != Profiles.ProgressSeat(setup) && !p.IsBot,
                        total = p.Score,
                        tollsPaid = p.TollOut,
                        tollsEarned = p.TollIn,
                        winner = p.Score == best,
                        character = "",
                        roads = new string[0],
                        delivered = p.Delivered,
                        mayorOrders = p.ContractsWon,
                        jams = p.Jams,
                        hubFees = p.HubFees,
                        losses = p.Confiscated + p.Thefts,
                        perishableOnTime = p.PerishableOnTime,
                        reputation = LogisticsGame.LevelTitle(p.Level),
                        achievements = p.Index == Profiles.ProgressSeat(setup) && achievementsByName != null && achievementsByName.TryGetValue(p.Name, out var list) ? list.ToArray() : new string[0]
                    }).ToArray()
                };
                File.AppendAllText(FilePath, JsonUtility.ToJson(stat) + "\n");
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось записать статистику магната: " + e.Message);
            }
        }

        internal static string OwnerId(ProfileBook book, int ownerSeat, int seat) =>
            ownerSeat >= 0 && seat == ownerSeat ? Profiles.EnsurePlayerId(book) : "";

        internal static string Identity(PlayerStat row)
        {
            if (row.kind != "human") return "bot:" + row.kind;
            if (row.guest) return "guest:" + (row.seat + 1) + ":" + row.name;
            return string.IsNullOrWhiteSpace(row.playerId) ? "legacy:" + row.name : "id:" + row.playerId;
        }

        // Normalize only the in-memory copy. Older owner records may lack an ID.
        internal static bool PrepareLoadedGame(GameStat stat)
        {
            if (stat?.results == null || stat.results.Length == 0 ||
                stat.results.Any(row => row == null)) return false;
            foreach (var row in stat.results)
            {
                if (!row.guest && row.kind != "smart" && row.kind != "random") continue;
                row.playerId = "";
                row.achievements = Array.Empty<string>();
            }
            return true;
        }

        // A dropped human can be controlled by AI until reconnect. Keep the
        // participant identity separate from the controller at the final turn.
        internal static string ResultKind(GameSetup setup, int index, IReadOnlyList<NetSeat> seats, int ownerSeat)
        {
            if (index >= 0 && index == ownerSeat) return "human";
            if (seats != null && index >= 0 && index < seats.Count && seats[index] != null)
            {
                var seat = seats[index];
                if (!seat.isBot || !string.IsNullOrEmpty(seat.peer)) return "human";
                return seat.botLevel == 1 ? "random" : "smart";
            }
            return Kind(setup, index);
        }

        static string Kind(GameSetup setup, int index)
        {
            if (setup?.players == null || index < 0 || index >= setup.players.Count || setup.players[index] == null || !setup.players[index].isBot) return "human";
            return setup.players[index].botLevel == BotLevel.Random ? "random" : "smart";
        }

        /// <summary>Все записанные партии, от старых к новым. Битые строки пропускаются.</summary>
        public static List<GameStat> LoadAll()
        {
            var list = new List<GameStat>();
            try
            {
                if (!File.Exists(FilePath)) return list;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try
                    {
                        var stat = JsonUtility.FromJson<GameStat>(line);
                        if (PrepareLoadedGame(stat)) list.Add(stat);
                    }
                    catch
                    {
                        // Строка повреждена — пропускаем.
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось прочитать статистику: " + e.Message);
            }
            return list;
        }

        public static void Clear()
        {
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось удалить статистику: " + e.Message);
            }
        }

        public static string Summary()
        {
            try
            {
                if (!File.Exists(FilePath)) return "";
                int games = 0, humanGames = 0, humanWins = 0;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var stat = JsonUtility.FromJson<GameStat>(line);
                    if (stat?.results == null) continue;
                    games++;
                    if (!stat.results.Any(r => r.kind == "human")) continue;
                    humanGames++;
                    if (stat.results.Any(r => r.kind == "human" && r.winner)) humanWins++;
                }
                if (games == 0) return "";
                if (LocalizationService.Language == "en")
                    return humanGames > 0
                        ? $"Games played: {games} · human wins: {humanWins} of {humanGames}"
                        : $"Games played: {games}";
                return humanGames > 0
                    ? $"Сыграно партий: {games} · побед людей: {humanWins} из {humanGames}"
                    : $"Сыграно партий: {games}";
            }
            catch
            {
                return "";
            }
        }
    }
}
