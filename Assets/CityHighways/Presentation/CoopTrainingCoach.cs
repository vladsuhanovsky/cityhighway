using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>A non-modal, state-driven lesson, used only in the dedicated cooperative practice match.</summary>
    public sealed class CoopTrainingCoach
    {
        public readonly VisualElement Panel;
        readonly Game _game;
        readonly TrainingPanel _lesson;
        readonly Label _title, _text, _progress;
        readonly Button _begin;
        bool _introduced;

        // Acknowledging a tip is not equivalent to winning. Do not write statistics or rewards here.
        public static bool RecordCompletion(PlayerProfile profile, bool won)
        {
            if (profile == null || !won || profile.coopTrainingCompleted) return false;
            profile.coopTrainingCompleted = true;
            return true;
        }

        public static int StageFor(bool introduced, GamePhase phase, int humanRoads, int ordersDone)
        {
            if (phase == GamePhase.GameOver) return -1;
            if (!introduced) return 0;
            if (phase == GamePhase.SetupContracts) return 1;
            if (ordersDone > 0) return 4;
            return humanRoads > 0 ? 3 : 2;
        }

        public CoopTrainingCoach(Game game)
        {
            _game = game;
            _lesson = new TrainingPanel(GameMode.Coop, "coop-training", Update);
            Panel = _lesson;
            Panel.name = "coop-training-coach";
            _title = _lesson.Title;
            _text = _lesson.Description;
            _progress = _lesson.Detail;
            Ui.Show(_progress, true);
            _begin = _lesson.AddAction("coop-training-begin", LocalizationService.Get("game.coop_training.begin"), () =>
            {
                _introduced = true;
                Update();
            }, ButtonKind.Primary);
            Update();
        }

        static (string title, string body) TextFor(int stage)
        {
            switch (stage)
            {
                case 0: return (LocalizationService.Get("game.coop_training.welcome.title"), LocalizationService.Get("game.coop_training.welcome.body"));
                case 1: return (LocalizationService.Get("game.coop_training.contract.title"), LocalizationService.Get("game.coop_training.contract.body"));
                case 2: return (LocalizationService.Get("game.coop_training.road.title"), LocalizationService.Get("game.coop_training.road.body"));
                case 3: return (LocalizationService.Get("game.coop_training.order.title"), LocalizationService.Get("game.coop_training.order.body"));
                default: return (LocalizationService.Get("game.coop_training.finish.title"), LocalizationService.Get("game.coop_training.finish.body"));
            }
        }

        public static CityOrder NextOrder(IReadOnlyList<CityOrder> orders)
        {
            CityOrder first = null;
            foreach (var order in orders)
                if (first == null || order.RoundsLeft < first.RoundsLeft) first = order;
            return first;
        }

        public static string TeamHint(bool en, bool mine, GamePhase phase, string route,
            int rounds, bool ready, bool risk)
        {
            if (!mine)
                return en ? "Watch your allies. Their roads count toward the same city orders."
                    : "Следите за союзниками. Их дороги тоже помогают выполнять общие заказы.";
            if (phase == GamePhase.DrawingSecondCard)
                return en ? "Draw a second card. Face-up machinery cannot be your second pick."
                    : "Возьмите вторую карту. Открытую технику второй брать нельзя.";
            if (phase != GamePhase.AwaitingAction || string.IsNullOrEmpty(route)) return null;
            string deadline = rounds <= 1 ? (en ? "Last round" : "Последний круг")
                : (en ? $"Rounds left: {rounds}" : $"Осталось кругов: {rounds}");
            string action = ready
                ? (en ? "Build a missing road. Your allies’ roads count too."
                    : "Постройте недостающий участок. Дороги союзников тоже учитываются.")
                : (en ? "Check your allies’ roads and collect cards for a missing link."
                    : "Учитывайте дороги союзников. Соберите карты для недостающего участка.");
            string warning = risk ? (en ? "Crisis could reach its limit this round. "
                : "В этом круге кризис может достичь предела. ") : "";
            return $"{route} · {deadline}\n{warning}{action}";
        }

        string CurrentHint()
        {
            bool en = LocalizationService.Language == "en";
            bool mine = _game.ActingPlayerIndex == 0;
            if (!mine || _game.Phase != GamePhase.AwaitingAction)
                return TeamHint(en, mine, _game.Phase, null, 0, false, false);
            var order = NextOrder(_game.CityOrders);
            if (order == null) return null;
            var contract = order.Contract;
            var roads = CoopRouteAdvice.MissingRoads(_game, contract);
            if (roads.Count == 0) return null;
            string District(string id) => MagnateLocationText.Name(_game.Map.DistrictName(id));
            string route = District(contract.DistrictA) + " — " + District(contract.DistrictB);
            if (contract.IsComplex)
                route += (contract.Kind == ContractKind.Transit ? (en ? " via " : " через ")
                    : (en ? " and " : " и ")) + District(contract.DistrictC);
            bool ready = roads.Any(r => _game.CanBuildRoadFree(r.Id) || _game.GetPaymentOptions(r.Id).Count > 0);
            return TeamHint(en, true, _game.Phase, route, order.RoundsLeft, ready, _game.NextCrisis.AtLimit);
        }

        public void Update()
        {
            if (_game == null || !_game.IsCooperative || _game.Players.Count == 0)
            {
                Ui.Show(Panel, false);
                return;
            }
            int stage = StageFor(_introduced, _game.Phase, _game.Players[0].Roads.Count, _game.OrdersDone);
            Ui.Show(Panel, stage >= 0);
            if (stage < 0) return;
            bool waiting = stage == 1 && _game.Players[0].PendingContracts.Count == 0;
            _lesson.SetStep(stage + 1, 5, stage > 0 && !waiting);
            if (_lesson.Collapsed) return;
            Ui.Show(_begin, stage == 0);
            var text = TextFor(stage);
            _title.text = text.title;
            _text.text = stage >= 2 ? (CurrentHint() ?? text.body) : text.body;
            if (waiting) _lesson.WaitingForContracts(true);
            _progress.text = string.Format(LocalizationService.Get("game.coop_training.progress"), _game.OrdersDone, _game.OrdersTarget, _game.Crisis, _game.CrisisMax);
            _begin.text = LocalizationService.Get("game.coop_training.begin");
        }
    }
}
