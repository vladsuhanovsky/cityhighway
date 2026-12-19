using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;

namespace CityHighways.Presentation
{
    public enum CampaignGoal { Win, Contracts, Bridges, RoadPieces, TeamCrisis }

    public sealed class CampaignMission
    {
        public readonly string Id, Map, Ru, En;
        public readonly int Seed, Seats, Pieces, Target;
        public readonly ScenarioKind Scenario;
        public readonly bool Coop;
        public readonly CoopDifficultyKind Difficulty;
        public readonly CampaignGoal Goal;

        public CampaignMission(string id, string map, string ru, string en, int seed, int seats, int pieces,
            ScenarioKind scenario, bool coop, CoopDifficultyKind difficulty, CampaignGoal goal, int target)
        {
            Id = id; Map = "CityHighways/Maps/" + map; Ru = ru; En = en; Seed = seed; Seats = seats; Pieces = pieces;
            Scenario = scenario; Coop = coop; Difficulty = difficulty; Goal = goal; Target = target;
        }

        public GameSetup CreateSetup(string name, string owner, bool sound)
        {
            var setup = new GameSetup
            {
                magnate = false, cooperative = Coop, coopDifficulty = (int)Difficulty, scenario = (int)Scenario,
                roadPieces = Pieces, mapResourcePath = Map, hideCardsBetweenTurns = false, sound = sound,
                campaignMission = Id, campaignOwner = owner, turnSeconds = 0
            };
            setup.players.Add(new PlayerSlot(string.IsNullOrWhiteSpace(name) ? "Player" : name, false) { character = 0 });
            for (int i = 1; i < Seats; i++)
                setup.players.Add(new PlayerSlot("Bot " + i, true, BotLevel.Smart) { character = 0 });
            return setup;
        }

        public bool Matches(GameSetup setup) => setup != null && setup.IsCampaign && setup.campaignMission == Id &&
            !setup.magnate && !setup.tutorial && setup.cooperative == Coop && setup.coopDifficulty == (int)Difficulty &&
            setup.scenario == (int)Scenario && setup.roadPieces == Pieces && setup.mapResourcePath == Map &&
            setup.players != null && setup.players.Count == Seats && setup.players.All(p => p != null && p.character == 0) &&
            !setup.players[0].isBot && setup.players.Skip(1).All(p => p.isBot && p.botLevel == BotLevel.Smart);

        public int CurrentAmount(Game game)
        {
            if (game == null || game.IsCooperative != Coop) return 0;
            switch (Goal)
            {
                case CampaignGoal.Contracts:
                    return game.Players[0].Contracts.Count(c => game.CheckContract(0, c).Completed);
                case CampaignGoal.Bridges: return game.Players[0].Roads.Count(r => r.IsBridge);
                case CampaignGoal.RoadPieces: return game.Players[0].Roads.Sum(r => r.Length);
                case CampaignGoal.TeamCrisis: return game.Crisis;
                default: return 0;
            }
        }

        // One authoritative evaluation for both progression and the debrief.
        // Active or wrong-mode games cannot satisfy a mission.
        public CampaignOutcome Evaluate(Game game)
        {
            if (game?.Result == null || game.Phase != GamePhase.GameOver || game.IsCooperative != Coop)
                return new CampaignOutcome(false, false, Goal != CampaignGoal.Win, false, 0, Target);
            var result = game.Result;
            bool victory = Coop ? result.TeamWon : result.Winners.Any(w => w.PlayerIndex == 0);
            int actual = 0;
            bool objective = true;
            switch (Goal)
            {
                case CampaignGoal.Contracts:
                    var seat = result.Ranking.FirstOrDefault(r => r.PlayerIndex == 0);
                    actual = seat?.CompletedContracts ?? 0;
                    objective = seat != null && actual >= Target;
                    break;
                case CampaignGoal.Bridges:
                case CampaignGoal.RoadPieces:
                    actual = CurrentAmount(game);
                    objective = actual >= Target;
                    break;
                case CampaignGoal.TeamCrisis:
                    actual = CurrentAmount(game);
                    objective = actual <= Target;
                    break;
            }
            return new CampaignOutcome(true, victory, Goal != CampaignGoal.Win, objective, actual, Target);
        }

        public static int MedalTier(bool passed, int completed, int failed, int companies)
        {
            if (!passed || companies < 1) return 0;
            if (completed >= 2 * companies && failed == 0) return 3;
            return completed >= companies ? 2 : 1;
        }

        public int Medal(Game game)
        {
            if (!Passed(game)) return 0;
            var scores = game.Result.Ranking.Where(s => Coop || s.PlayerIndex == 0).ToArray();
            return MedalTier(true, scores.Sum(s => s.CompletedContracts), scores.Sum(s => s.FailedContracts), Coop ? Seats : 1);
        }

        public bool Passed(Game game) => Evaluate(game).Passed;
    }

    public readonly struct CampaignOutcome
    {
        public readonly bool Finished, Victory, HasObjective, ObjectiveMet;
        public readonly int Actual, Target;
        public bool Passed => Finished && Victory && (!HasObjective || ObjectiveMet);

        internal CampaignOutcome(bool finished, bool victory, bool hasObjective, bool objectiveMet, int actual, int target)
        {
            Finished = finished;
            Victory = victory;
            HasObjective = hasObjective;
            ObjectiveMet = objectiveMet;
            Actual = actual;
            Target = target;
        }
    }

    public static class CampaignCatalog
    {
        static CampaignMission M(int n, string map, string ru, string en, int seats, int pieces, ScenarioKind scenario,
            CampaignGoal goal, int target = 0, bool coop = false, CoopDifficultyKind difficulty = CoopDifficultyKind.Normal)
            => new CampaignMission("mission-" + n.ToString("00"), map, ru, en, 26000 + n * 137, seats, pieces, scenario, coop, difficulty, goal, target);

        public static readonly IReadOnlyList<CampaignMission> All = Array.AsReadOnly(new[]
        {
            M(1, "moscow", "Первый подряд", "First contract", 2, 18, ScenarioKind.Standard, CampaignGoal.Win),
            M(2, "amsterdam", "Через каналы", "Across the canals", 2, 20, ScenarioKind.Standard, CampaignGoal.Bridges, 1),
            M(3, "chongqing", "Горные маршруты", "Mountain routes", 2, 22, ScenarioKind.Standard, CampaignGoal.Contracts, 2),
            M(4, "moscow", "Зимний город", "Winter city", 2, 24, ScenarioKind.Winter, CampaignGoal.Win),
            M(5, "amsterdam", "Дороги на ремонте", "Roadworks", 3, 24, ScenarioKind.RepairYear, CampaignGoal.RoadPieces, 12),
            M(6, "chongqing", "Сезон поставок", "Supply season", 3, 26, ScenarioKind.SupplySeason, CampaignGoal.Contracts, 2),
            M(7, "moscow", "Большой город", "Growing city", 3, 30, ScenarioKind.GreaterMoscow, CampaignGoal.RoadPieces, 18),
            M(8, "amsterdam", "Городской совет", "City council", 3, 27, ScenarioKind.Elections, CampaignGoal.Win),
            M(9, "moscow", "Спасти город", "Save the city", 3, 30, ScenarioKind.Standard, CampaignGoal.Win, coop: true, difficulty: CoopDifficultyKind.Easy),
            M(10, "amsterdam", "Общая сеть", "Shared network", 3, 30, ScenarioKind.Standard, CampaignGoal.Win, coop: true),
            M(11, "chongqing", "Кризис поставок", "Supply crisis", 3, 32, ScenarioKind.SupplySeason, CampaignGoal.TeamCrisis, 8, true),
            M(12, "moscow", "Финальный вызов", "Final challenge", 4, 35, ScenarioKind.Standard, CampaignGoal.Win, coop: true, difficulty: CoopDifficultyKind.Hard)
        });

        public static CampaignMission Find(string id) => All.FirstOrDefault(m => m.Id == id);
        public static int Index(string id)
        {
            for (int i = 0; i < All.Count; i++) if (All[i].Id == id) return i;
            return -1;
        }

        public static bool Unlocked(string id, int completed)
        {
            int index = Index(id);
            return index >= 0 && index <= Math.Max(0, Math.Min(All.Count, completed));
        }

        public static int Advance(string id, int completed)
        {
            completed = Math.Max(0, Math.Min(All.Count, completed));
            return Index(id) == completed ? completed + 1 : completed;
        }
    }
}
