using System;
using CityHighways.Core;

namespace CityHighways.Presentation
{
    /// <summary>Isolated teaching state: no live match, saves, RNG, profile or economy writes.</summary>
    public sealed class BookLesson
    {
        public const int RoadCount = 5, Reward = 6;
        public const int Upper = 0, Lower = 1;
        public static int FirstRoad(int route) => route == Upper ? 0 : 3;
        public static int RoadEnd(int route) => route == Upper ? 3 : 5;
        readonly int[] _roads = new int[RoadCount];
        readonly GameConfig _classic;
        readonly GameConfig _coop;
        readonly MagnateConfig _magnate;
        public GameMode Mode { get; }
        public int Scenario { get; private set; }
        public int Crisis { get; private set; }
        public int CrisisMax => _coop.CoopCrisisMax;
        public int Remaining { get; private set; }
        public bool OrderDone { get; private set; }
        public bool Failed { get; private set; }
        public int SelectedRoute { get; private set; }
        public bool Driving { get; private set; }
        public bool Delivered { get; private set; }
        public float Travel { get; private set; }
        public int Road(int index) => _roads[index];
        public int RoadLength(int index) => index < 3 ? 1 : 5;
        public int Edits { get; private set; }
        public int Step => Mode == GameMode.Classic
            ? Complete ? 3 : Edits > 0 || BestRoute >= 0 ? 2 : 1
            : Mode == GameMode.Coop ? OrderDone || Failed ? 3 : Road(3) == 0 ? 1 : 2
            : Delivered ? 3 : ReadyToDispatch || Driving ? 2 : 1;
        public bool Complete => Mode == GameMode.Classic
            ? BestRoute >= 0 && (Scenario == 0 || RouteToll(BestRoute) == 0)
            : Mode == GameMode.Coop ? OrderDone : Delivered;
        public BookLesson(GameMode mode, GameConfig classic = null, GameConfig coop = null, MagnateConfig magnate = null)
        {
            Mode = mode;
            _classic = classic ?? new GameConfig();
            _coop = coop ?? new GameConfig().MakeCooperative();
            _magnate = magnate ?? MagnateConfig.For(MagnateDifficulty.Normal);
            Reset(0);
        }

        public void Reset(int scenario)
        {
            Scenario = scenario == 1 ? 1 : 0;
            Array.Clear(_roads, 0, _roads.Length);
            Crisis = Scenario == 1 ? Math.Max(0, CrisisMax - _coop.CoopCrisisPerFailedOrder) :
                Math.Min(CrisisMax - 1, Math.Max(_coop.CoopCrisisStart, _coop.CoopCrisisReliefPerOrder + 1));
            Remaining = Scenario == 1 ? 2 : 3;
            OrderDone = Failed = Driving = Delivered = false;
            Travel = 0f;
            Edits = 0;
            SelectedRoute = Lower;
            if (Mode == GameMode.Classic)
            {
                _roads[0] = 1;
                _roads[1] = Scenario == 1 ? 2 : 0;
                _roads[2] = 2;
            }
            else if (Mode == GameMode.Magnate && Scenario == 1)
            {
                _roads[0] = _roads[1] = _roads[2] = 2;
                _roads[3] = _roads[4] = 1;
                SelectedRoute = Upper;
            }
        }

        public bool VisibleRoad(int index) => index >= 0 && index < RoadCount &&
            (Mode == GameMode.Classic || (Mode == GameMode.Magnate && Scenario == 1) || index >= 3);

        public bool CanEdit(int index)
        {
            if (!VisibleRoad(index)) return false;
            if (Mode == GameMode.Classic) return true;
            if (Mode == GameMode.Coop) return index == 3 && !OrderDone && !Failed && Road(3) == 0;
            return Scenario == 0 && !Driving && !Delivered && Road(index) == 0;
        }

        public bool EditRoad(int index)
        {
            if (!CanEdit(index)) return false;
            if (Mode == GameMode.Classic) _roads[index] = (_roads[index] + 1) % 4;
            else _roads[index] = 1;
            Edits++;
            return true;
        }

        public bool CanAlly => Mode == GameMode.Coop && !OrderDone && !Failed && Road(3) == 1 && Road(4) == 0;
        public bool AllyTurn()
        {
            if (!CanAlly) return false;
            _roads[4] = 2;
            OrderDone = true;
            Crisis = Math.Max(0, Crisis - _coop.CoopCrisisReliefPerOrder);
            return true;
        }

        public bool CanWait => Mode == GameMode.Coop && Scenario == 1 && !OrderDone && !Failed;
        public bool WaitRound()
        {
            if (!CanWait) return false;
            Remaining = Math.Max(0, Remaining - 1);
            if (Remaining == 0)
            {
                Crisis = Math.Min(CrisisMax, Crisis + _coop.CoopCrisisPerFailedOrder);
                Failed = true; // this order expired; at the demonstrated limit the city loses
            }
            return true;
        }

        public bool RouteConnected(int route)
        {
            if (route != Upper && route != Lower) return false;
            for (int i = FirstRoad(route); i < RoadEnd(route); i++)
                if (Road(i) == 0) return false;
            return true;
        }

        public bool ValidRoute(int route)
        {
            if (!RouteConnected(route)) return false;
            if (Mode != GameMode.Classic) return true;
            int own = 0, foreign = 0;
            for (int i = FirstRoad(route); i < RoadEnd(route); i++)
                if (Road(i) == 1) own++; else foreign++;
            return own > 0 && foreign <= _classic.MaxForeignRoadsPerContract;
        }

        public int RouteToll(int route)
        {
            if (!ValidRoute(route)) return -1;
            int toll = 0;
            for (int i = FirstRoad(route); i < RoadEnd(route); i++)
                if (Road(i) >= 2 && Mode != GameMode.Coop)
                    toll += Mode == GameMode.Magnate ? _magnate.TollPerRoad :
                        _classic.TollPerRoad * (Road(i) == 3 ? _classic.RushHourTollMultiplier : 1);
            return toll;
        }

        public int BestRoute
        {
            get
            {
                int upper = RouteToll(Upper), lower = RouteToll(Lower);
                if (upper < 0) return lower < 0 ? -1 : Lower;
                return lower >= 0 && lower <= upper ? Lower : Upper;
            }
        }

        public int RouteSegments(int route)
        {
            int length = 0;
            for (int i = FirstRoad(route); i < RoadEnd(route); i++)
                length += Math.Max(1, RoadLength(i) - (Road(i) == 1 && RoadLength(i) >= 2 ? _magnate.OwnRoadDiscount : 0));
            return length;
        }
        public int RouteRounds(int route) => (int)Math.Ceiling(RouteSegments(route) / (double)Math.Max(1, _magnate.TruckSpeed));
        public bool CanSelectRoute(int route) => Mode == GameMode.Magnate && Scenario == 1 && !Driving && !Delivered && ValidRoute(route);
        public bool SelectRoute(int route)
        {
            if (!CanSelectRoute(route)) return false;
            SelectedRoute = route;
            return true;
        }
        public bool ReadyToDispatch => Mode == GameMode.Magnate && !Driving && !Delivered && ValidRoute(SelectedRoute);
        public bool Dispatch()
        {
            if (!ReadyToDispatch) return false;
            Driving = true;
            Travel = 0f;
            return true;
        }
        public void AdvanceTravel(float fraction)
        {
            if (!Driving || float.IsNaN(fraction) || fraction <= 0f) return;
            Travel = Math.Min(1f, Travel + fraction);
            if (Travel >= 1f)
            {
                Driving = false;
                Delivered = true;
            }
        }
    }
}
