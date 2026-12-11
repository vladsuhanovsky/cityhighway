using System.Linq;
using CityHighways.Core;

namespace CityHighways.Presentation
{
    // Pure, phase-aware guidance. No tutorial commands, rewards, profile
    // flags, or forced routes. Only public information and the active seat.
    public static class MagnateEconomyCoach
    {
        public enum Step { Hidden, OpeningRoad, OpeningDone, Build, SelectTruck, PlanCargo, FinishPlanning, Watch }
        public enum Context { None, Capacity, Production, Queue, Demand, Released }

        public static Step Choose(bool preview, bool enabled, bool human, bool blocked,
            bool movement, MagnatePhase phase, bool opening, int roadsLeft, bool hasPlan, bool selected)
        {
            if (!preview || !enabled || blocked || phase == MagnatePhase.GameOver) return Step.Hidden;
            if (movement) return Step.Watch;
            if (!human) return Step.Hidden;
            if (phase == MagnatePhase.Build)
                return opening ? (roadsLeft > 0 ? Step.OpeningRoad : Step.OpeningDone) : Step.Build;
            if (phase == MagnatePhase.Plan)
                return hasPlan ? Step.FinishPlanning : selected ? Step.PlanCargo : Step.SelectTruck;
            return Step.Hidden;
        }

        public static Step Observe(LogisticsGame game, bool preview, bool enabled, bool human,
            bool blocked, bool movement, int selectedTruck)
        {
            if (game == null) return Step.Hidden;
            bool plan = false, selected = false;
            if (preview && enabled && human && !blocked && !movement && game.Phase == MagnatePhase.Plan)
            {
                int seat = game.CurrentPlayerIndex;
                plan = game.Trucks.Any(t => t.Owner == seat &&
                    (t.PlannedCargo != null || t.Route.Count > 0));
                selected = game.Trucks.Any(t => t.Owner == seat && t.Id == selectedTruck);
            }
            return Choose(preview, enabled, human, blocked, movement, game.Phase, game.IsOpeningRound,
                game.OpeningRoadsLeft, plan, selected);
        }

        public static string Highlight(Step step)
        {
            switch (step)
            {
                case Step.OpeningDone: case Step.Build: return "next";
                case Step.SelectTruck: return "truck";
                case Step.PlanCargo: return "cargo";
                case Step.FinishPlanning: return "done";
                default: return null;
            }
        }

        // These are optional observations, not mandatory tutorial objectives.
        // A random map might not have a chain or a developed district yet.
        public static Context EconomyContext(LogisticsGame game, Step step)
        {
            if (game == null || step == Step.Hidden || step == Step.Watch ||
                step == Step.OpeningRoad || step == Step.OpeningDone) return Context.None;
            if (step == Step.Build && game.LastReport != null && game.LastReport.OverCapacity.Count > 0)
                return Context.Capacity;
            if (game.Config.ProductionBacklog && game.ProductionOutputsPending > 0) return Context.Queue;
            if (game.Config.ProductionChains && game.AllCargo.Any(c => c.Truck < 0 && c.ProductionLeg == 2))
                return Context.Released;
            if (game.Config.ProductionChains && game.AllCargo.Any(c => c.Truck < 0 && c.ProductionLeg == 1))
                return Context.Production;
            if (game.Config.DynamicCityDemand && game.DevelopedDistricts > 0) return Context.Demand;
            return step == Step.Build ? Context.Capacity : Context.None;
        }
    }
}
