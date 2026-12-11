using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class MagnateView
    {
        bool _economyCoachEnabled;
        MagnateEconomyCoach.Step _economyCoachStep;
        MagnateEconomyCoach.Context _economyCoachContext;
        string _economyCoachText;
        (bool pending, bool blocked, bool human, bool narrow, bool popup, int seat, int round, MagnatePhase phase, int selected, bool en)? _economyCoachFrame;
        int _economyCoachRound;

        void StartEconomyCoach()
        {
            if (!_setup.IsMagnateEconomyPreview || !_game.Players.Any(p => !p.IsBot)) return;
            _economyCoachEnabled = true;
            _economyCoachText = null;
            _economyCoachFrame = null;
            _coach.name = "magnate-economy-live-coach";
            _coach.style.maxWidth = Length.Percent(85f);
            _coachButtons.style.flexWrap = Wrap.Wrap;
            _coachButtons.Clear();
            var rules = Ui.Button(En ? "Examples" : "Примеры", () => OpenModal("rules", economyExamples: true), ButtonKind.Secondary, 13f);
            rules.name = "gamepad-magnate-coach-examples";
            rules.style.marginRight = 6f;
            _coachButtons.Add(rules);
            var hide = Ui.Button(En ? "Hide tips" : "Скрыть подсказки", StopEconomyCoach, ButtonKind.Ghost, 13f);
            hide.name = "gamepad-magnate-coach-hide";
            _coachButtons.Add(hide);
            EconomyCoachTick();
        }

        void StopEconomyCoach()
        {
            _economyCoachEnabled = false;
            _coachTarget = null;
            _economyCoachStep = MagnateEconomyCoach.Step.Hidden;
            Ui.Show(_coach, false);
            _dirty = true;
        }

        void EconomyCoachTick()
        {
            if (!_setup.IsMagnateEconomyPreview || !_economyCoachEnabled) return;
            bool pending = _animating != null || _game.LastReport != _shownReport;
            bool blocked = _modal != null || _awaitingHandoff || _resultsShown ||
                _popupKind == "menu" || _popupKind == "log" || _popupKind == "rules";
            bool narrow = !float.IsNaN(Root.layout.width) && Root.layout.width < 1050f;
            bool human = HumanTurn;
            var frame = (pending, blocked, human, narrow, _popupKind != null, _game.CurrentPlayerIndex,
                _game.Round, _game.Phase, _selectedTruck, En);
            if (!_dirty && _economyCoachFrame.HasValue && _economyCoachFrame.Value == frame) return;
            _economyCoachFrame = frame;
            var step = MagnateEconomyCoach.Observe(_game, true, true, human, blocked, pending, _selectedTruck);
            string highlight = MagnateEconomyCoach.Highlight(step);
            if (_coachTarget != highlight)
            {
                _coachTarget = highlight;
                _dirty = true;
            }
            if (step == MagnateEconomyCoach.Step.Hidden)
            {
                if (_economyCoachStep != step) Ui.Show(_coach, false);
                _economyCoachStep = step;
                return;
            }
            // Avoid covering the side panel on narrow screens. The active
            // control highlight remains even while the text card is hidden.
            bool visible = !narrow || _popupKind == null;
            Ui.Show(_coach, visible);
            var context = MagnateEconomyCoach.EconomyContext(_game, step);
            // Text changes only with state/locale, never creates controls per frame.
            string message = EconomyCoachInstruction(step) + EconomyCoachNote(context);
            int round = pending ? (_game.LastReport?.Round ?? _game.Round) : _game.Round;
            if (_economyCoachStep != step || _economyCoachContext != context || _economyCoachText != message || _economyCoachRound != round)
            {
                _economyCoachStep = step;
                _economyCoachContext = context;
                _economyCoachText = message;
                _coachTitle.text = En ? "Magnate 2.0 · mentor" : "Магнат 2.0 · наставник";
                _economyCoachRound = round;
                _coachCounter.text = En ? $"Round {round}" : $"Раунд {round}";
                _coachText.text = message;
            }
        }

        string EconomyCoachInstruction(MagnateEconomyCoach.Step step)
        {
            switch (step)
            {
                case MagnateEconomyCoach.Step.OpeningRoad:
                    return En ? "Build a dashed road toward a cargo destination. Inspect its price before buying; trucks stay parked this round."
                        : "Постройте пунктирную дорогу в сторону получателя груза. Проверьте стоимость перед покупкой; в этом раунде фуры стоят.";
                case MagnateEconomyCoach.Step.OpeningDone:
                    return En ? "Opening construction is complete. End your turn; transport starts next round."
                        : "Стартовая стройка завершена. Закончите ход; перевозки начнутся в следующем раунде.";
                case MagnateEconomyCoach.Step.Build:
                    return En ? "Expand your network, upgrade your own road or develop a hub. When ready, finish construction."
                        : "Расширьте сеть, улучшите свою дорогу или развивайте хаб. Когда будете готовы, завершите стройку.";
                case MagnateEconomyCoach.Step.SelectTruck:
                    return En ? "Select one of your trucks, or open the cargo list to assign a shipment."
                        : "Выберите свою фуру или откройте список грузов, чтобы назначить перевозку.";
                case MagnateEconomyCoach.Step.PlanCargo:
                    return En ? "Choose an available shipment at the hub, or click a station to plan a route. Check the estimated time and toll."
                        : "Выберите доступный груз на хабе или станцию для маршрута. Проверьте время в пути и плату за проезд.";
                case MagnateEconomyCoach.Step.FinishPlanning:
                    return En ? "At least one truck has a route or pickup plan. Plan other trucks if needed, then press Done."
                        : "Хотя бы у одной фуры есть маршрут или запланированная погрузка. При необходимости назначьте остальные и нажмите «Готово».";
                case MagnateEconomyCoach.Step.Watch:
                    return En ? "Watch the simultaneous movement. Admission is reserved by turn order and truck ID; excess trucks may wait."
                        : "Следите за одновременным движением. Допуск резервируется по очерёдности компаний и ID фур; лишние фуры могут ждать.";
                default: return "";
            }
        }

        string EconomyCoachNote(MagnateEconomyCoach.Context context)
        {
            switch (context)
            {
                case MagnateEconomyCoach.Context.Capacity:
                    return En ? $"\nCapacity: street {_game.Config.CapacityStreet}, wide road {_game.Config.CapacityWide}, highway {_game.Config.CapacityHighway}. Check road load before routing."
                        : $"\nПропускная способность: улица {_game.Config.CapacityStreet}, широкая дорога {_game.Config.CapacityWide}, магистраль {_game.Config.CapacityHighway}. Учитывайте загрузку.";
                case MagnateEconomyCoach.Context.Queue:
                    return En ? $"\nPending output: {_game.ProductionOutputsPending}. Free a hub slot before the release deadline."
                        : $"\nОжидает выпуска: {_game.ProductionOutputsPending}. Освободите место на хабе до истечения срока.";
                case MagnateEconomyCoach.Context.Released:
                    return En ? "\nProcessed cargo is available. Any company can deliver the public second-leg shipment."
                        : "\nЕсть выпущенная продукция. Любая компания может выполнить второй этап доставки.";
                case MagnateEconomyCoach.Context.Production:
                    return En ? "\nInput cargo (1/2) is available. Deliver it to its processor; the output is due next round."
                        : "\nДоступно сырьё (1/2). Доставьте его на переработку; продукция появится в следующем раунде при наличии места.";
                case MagnateEconomyCoach.Context.Demand:
                    return En ? $"\nDeveloped districts: {_game.DevelopedDistricts}. Chevrons mark increased relative demand."
                        : $"\nРазвитых районов: {_game.DevelopedDistricts}. Шевроны показывают повышенный относительный спрос.";
                default: return "";
            }
        }
    }
}
