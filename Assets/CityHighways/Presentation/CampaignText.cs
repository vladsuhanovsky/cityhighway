using CityHighways.Core;
using System.Linq;

namespace CityHighways.Presentation
{
    public static class CampaignText
    {
        public static bool English => LocalizationService.Language == "en";
        public static string T(string en, string ru) => English ? en : ru;
        public static string Title => T("Campaign", "Кампания");
        public static string MissionTitle(CampaignMission mission) => English ? mission.En : mission.Ru;
        public static string MedalName(int tier) => tier == 3 ? T("Gold", "Золото") :
            tier == 2 ? T("Silver", "Серебро") : tier == 1 ? T("Bronze", "Бронза") : "";

        public static string MedalRules(CampaignMission mission)
        {
            int n = mission.Coop ? mission.Seats : 1;
            return (mission.Coop ? T("Team contracts. ", "Контракты всей команды. ") : T("Your contracts. ", "Ваши контракты. ")) +
                T($"Bronze for clearing the mission. Silver for {n}+ completed contracts. Gold for {2*n}+ completed and none failed.",
                  $"Бронза за прохождение. Серебро за {n} и более выполненных контрактов. Золото за {2*n} и более без провалов.");
        }

        public static string MedalFeedback(CampaignMission mission, Game game)
        {
            if (!mission.Passed(game)) return "";
            int tier = mission.Medal(game);
            if (tier == 3) return T("Highest medal earned.", "Получена высшая медаль.");
            var scores = game.Result.Ranking.Where(s => mission.Coop || s.PlayerIndex == 0).ToArray();
            int target = (mission.Coop ? mission.Seats : 1) * tier;
            int done = scores.Sum(s => s.CompletedContracts);
            int failed = scores.Sum(s => s.FailedContracts);
            string label = T("Next medal · ", "Следующая медаль · ") + MedalName(tier + 1);
            string progress = mission.Coop ? T("team contracts", "контракты команды") : T("your contracts", "ваши контракты");
            return $"{label} · {progress} {done}/{target}" + (tier == 2 ?
                T($" · failed {failed} (need 0)", $" · провалено {failed} (нужно 0)") : "");
        }

        public static string LiveGoal(CampaignMission mission, Game game)
        {
            string win = mission.Coop ? T("Team victory", "Победа команды") : T("Win the match", "Победить в партии");
            int value = mission.CurrentAmount(game);
            string count = value + "/" + mission.Target;
            switch (mission.Goal)
            {
                case CampaignGoal.Contracts: return win + T(" · Contracts ", " · Контракты ") + count;
                case CampaignGoal.Bridges: return win + T(" · Bridges ", " · Мосты ") + count;
                case CampaignGoal.RoadPieces: return win + T(" · Road pieces ", " · Участки дорог ") + count;
                case CampaignGoal.TeamCrisis: return win + T($" · Crisis {value} (finish ≤ {mission.Target})", $" · Кризис {value} (в конце ≤ {mission.Target})");
                default: return win;
            }
        }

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

        // Narrative briefings are presentation only. The mandatory objective
        // and numeric limits always come from the authoritative mission.
        public static string Briefing(CampaignMission mission)
        {
            switch (mission.Id)
            {
                case "mission-01": return T("Your first city contract. Build a connected network and compete for the best final result.", "Ваш первый городской подряд. Создайте связанную сеть дорог и добейтесь лучшего итогового результата.");
                case "mission-02": return T("Amsterdam's canals divide the city. Plan a bridge into your network without wasting the limited road supply.", "Каналы Амстердама разделяют город. Включите мост в свою сеть, не расходуя запас дорог впустую.");
                case "mission-03": return T("Chongqing's mountain routes make detours costly. Connect contract endpoints early and keep resources for the remaining links.", "Горные маршруты Чунцина делают объезды дорогими. Заранее соединяйте точки контрактов и оставляйте ресурсы для недостающих связей.");
                case "mission-04": return T("Winter conditions change the value of routes. Inspect the scenario rules and maintain alternatives.", "Зимние условия меняют ценность маршрутов. Изучите правила сценария и предусмотрите альтернативные пути.");
                case "mission-05": return T("Roadworks disrupt familiar routes. Develop your own network while keeping the victory requirement in view.", "Ремонт дорог нарушает привычные маршруты. Развивайте собственную сеть, не забывая об обязательной победе.");
                case "mission-06": return T("Supply season rewards a network that connects contract destinations. Check both endpoints before committing resources.", "В сезон поставок особенно важны связи между получателями контрактов. Проверяйте обе точки до расходования ресурсов.");
                case "mission-07": return T("The city is expanding. Balance the length of your network with the points needed to win the match.", "Город расширяется. Сочетайте развитие протяжённой сети с набором очков для победы.");
                case "mission-08": return T("The council is in the spotlight. Review the election rules and build a competitive network.", "В центре внимания городской совет. Изучите правила выборов и создайте конкурентоспособную сеть.");
                case "mission-09": return T("Competition gives way to cooperation. Work with your bot teammates to complete city orders before the crisis limit.", "Соревнование уступает место сотрудничеству. Вместе с союзниками-ботами выполняйте заказы города до достижения предела кризиса.");
                case "mission-10": return T("Plan a shared network across the canals. Check city orders and connect their destinations before deadlines.", "Спланируйте общую сеть через каналы. Следите за заказами города и соединяйте их точки до истечения сроков.");
                case "mission-11": return T("Keep deliveries moving and control the crisis. Team victory alone is not enough: the final crisis must also meet the mission target.", "Обеспечьте выполнение заказов и контролируйте кризис. Одной победы команды недостаточно: итоговый кризис должен соответствовать цели миссии.");
                case "mission-12": return T("The final mission tests coordinated construction under the hard co-op rules. Prioritize urgent orders and preserve shared connectivity.", "Финальная миссия проверяет согласованное строительство на сложном уровне кооператива. Отдавайте приоритет срочным заказам и сохраняйте связность сети.");
                default: return Goal(mission);
            }
        }

        public static string MissionDetails(CampaignMission mission)
        {
            string city = CityMapText.Name(GameSetup.MapOf(mission.Map).Title);
            string mode = mission.Coop ? T("Co-op", "Кооператив") + " / " + CoopDifficultyText.Title((int)mission.Difficulty)
                : T("Competitive", "Соревнование");
            return city + " · " + ScenarioMenuLocalization.Title(mission.Scenario) + " · " + mode;
        }

        public static string StartingRules(CampaignMission mission) =>
            T($"1 human + {mission.Seats - 1} smart bots · Road pieces per company: {mission.Pieces}",
                $"1 человек + {mission.Seats - 1} умных ботов · Участков дорог на компанию: {mission.Pieces}");

        public static string StateTitle(CampaignMenuPolicy.MissionState state)
        {
            switch (state)
            {
                case CampaignMenuPolicy.MissionState.Completed: return T("Completed", "Пройдена");
                case CampaignMenuPolicy.MissionState.Available: return T("Available", "Доступна");
                default: return T("Locked", "Закрыта");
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
