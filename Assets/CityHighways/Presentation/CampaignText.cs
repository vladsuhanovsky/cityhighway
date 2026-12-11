using CityHighways.Core;

namespace CityHighways.Presentation
{
    public static class CampaignText
    {
        public static bool English => LocalizationService.Language == "en";
        public static string T(string en, string ru) => English ? en : ru;
        public static string Title => T("Campaign", "Кампания");
        public static string MissionTitle(CampaignMission mission) => English ? mission.En : mission.Ru;
        public static string Goal(CampaignMission mission)
        {
            string win = mission.Coop ? T("Team victory", "Победа команды") : T("Win the match", "Победить в партии");
            switch (mission.Goal)
            {
                case CampaignGoal.Contracts: return win + T($"; complete at least {mission.Target} contracts", $"; выполнить не менее {mission.Target} контрактов");
                case CampaignGoal.Bridges: return win + T($"; build at least {mission.Target} bridges", $"; построить не менее {mission.Target} мостов");
                case CampaignGoal.RoadPieces: return win + T($"; build at least {mission.Target} road pieces", $"; построить не менее {mission.Target} участков");
                case CampaignGoal.TeamCrisis: return win + T($"; finish with crisis at most {mission.Target}", $"; завершить с кризисом не выше {mission.Target}");
                default: return win;
            }
        }

        // Read-only debrief: distinguish the match victory requirement
        // from the additional mission target. Both are mandatory.
        public static string Debrief(CampaignMission mission, CampaignOutcome outcome)
        {
            if (!outcome.Finished) return T("Match not finished.", "Партия не завершена.");
            string victory = mission.Coop ? T("Team victory", "Победа команды") : T("Match victory", "Победа в партии");
            string status(bool met) => met ? T("achieved", "выполнено") : T("not achieved", "не выполнено");
            string text = victory + ": " + status(outcome.Victory);
            if (!outcome.HasObjective) return text;
            string objective;
            switch (mission.Goal)
            {
                case CampaignGoal.Contracts: objective = T("Completed contracts", "Выполненные контракты"); break;
                case CampaignGoal.Bridges: objective = T("Built bridges", "Построенные мосты"); break;
                case CampaignGoal.RoadPieces: objective = T("Built road pieces", "Построенные участки дорог"); break;
                case CampaignGoal.TeamCrisis: objective = T("Final crisis", "Кризис в конце"); break;
                default: return text;
            }
            string comparison = mission.Goal == CampaignGoal.TeamCrisis ? "≤" : "≥";
            return text + "\n" + objective + ": " + outcome.Actual + " (" + comparison + " " + outcome.Target + ") — " + status(outcome.ObjectiveMet);
        }

        public static string Result(bool passed, bool saved) => !passed ? T("Objective not achieved", "Цель не выполнена")
            : saved ? T("Mission completed", "Миссия пройдена") : T("Mission passed; progress not saved", "Миссия пройдена; прогресс не сохранён");
    }
}
