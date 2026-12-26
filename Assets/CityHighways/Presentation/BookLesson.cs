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
        internal bool Paused { get; set; }
        internal bool ShowHint { get; set; }
        public float Travel { get; private set; }
        public int Road(int index) => _roads[index];
        public int RoadLength(int index) => index < 3 ? 1 : 5;
        public int Edits { get; private set; }
        // Keep only user decisions. Animation frames never consume an undo slot.
        const int HistoryLimit = 32;
        readonly System.Collections.Generic.List<Decision> _history = new System.Collections.Generic.List<Decision>();
        readonly struct Decision
        {
            readonly int[] roads;
            readonly int crisis, remaining, edits, route;
            readonly bool done, failed;

            internal Decision(BookLesson lesson)
            {
                roads = (int[])lesson._roads.Clone();
                crisis = lesson.Crisis;
                remaining = lesson.Remaining;
                edits = lesson.Edits;
                route = lesson.SelectedRoute;
                done = lesson.OrderDone;
                failed = lesson.Failed;
            }

            internal void Restore(BookLesson lesson)
            {
                Array.Copy(roads, lesson._roads, RoadCount);
                lesson.Crisis = crisis;
                lesson.Remaining = remaining;
                lesson.Edits = edits;
                lesson.SelectedRoute = route;
                lesson.OrderDone = done;
                lesson.Failed = failed;
                // The only decision after dispatch is undoing the dispatch itself.
                lesson.Delivered = lesson.Driving = false;
                lesson.Travel = 0;
            }
        }

        void Remember()
        {
            if (_history.Count >= HistoryLimit) _history.RemoveAt(0);
            _history.Add(new Decision(this));
        }

        internal bool CanUndo => _history.Count != 0;
        internal bool Undo()
        {
            if (!CanUndo) return false;
            int last = _history.Count - 1;
            Paused = false;
            _history[last].Restore(this);
            _history.RemoveAt(last);
            return true;
        }

        internal int TravelRound
        {
            get
            {
                if (Mode != GameMode.Magnate || (!Driving && !Delivered)) return 0;
                int rounds = RouteRounds(SelectedRoute);
                return Math.Min(rounds, (int)(Travel * rounds) + 1);
            }
        }

        internal int OpenRoads(int route)
        {
            int missing = 0;
            for (int i = FirstRoad(route); i < RoadEnd(route); i++)
                if (Road(i) == 0) missing++;
            return missing;
        }

        internal enum Advice
        {
            Connect, TakeOwnership, ReduceForeign, AvoidToll, BuildTogether, AskAlly,
            Recover, BuildFreight, Compare, Send, EnRoute, Finished
        }

        internal Advice Suggestion
        {
            get
            {
                if (Complete) return Advice.Finished;
                if (Mode == GameMode.Coop)
                    return Failed ? Advice.Recover : CanAlly ? Advice.AskAlly : Advice.BuildTogether;
                if (Mode == GameMode.Magnate)
                    return Driving ? Advice.EnRoute : !ReadyToDispatch ? Advice.BuildFreight :
                        Scenario == 1 ? Advice.Compare : Advice.Send;
                if (BestRoute >= 0) return Advice.AvoidToll;
                for (int route = Upper; route <= Lower; route++)
                {
                    if (!RouteConnected(route)) continue;
                    for (int i = FirstRoad(route); i < RoadEnd(route); i++)
                        if (Road(i) == 1) return Advice.ReduceForeign;
                    return Advice.TakeOwnership;
                }
                return Advice.Connect;
            }
        }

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
            Paused = ShowHint = false;
            _history.Clear();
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
            Remember();
            if (Mode == GameMode.Classic) _roads[index] = (_roads[index] + 1) % 4;
            else _roads[index] = 1;
            Edits++;
            return true;
        }

        public bool CanAlly => Mode == GameMode.Coop && !OrderDone && !Failed && Road(3) == 1 && Road(4) == 0;
        public bool AllyTurn()
        {
            if (!CanAlly) return false;
            Remember();
            _roads[4] = 2;
            OrderDone = true;
            Crisis = Math.Max(0, Crisis - _coop.CoopCrisisReliefPerOrder);
            return true;
        }

        public bool CanWait => Mode == GameMode.Coop && Scenario == 1 && !OrderDone && !Failed;
        public bool WaitRound()
        {
            if (!CanWait) return false;
            Remember();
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
            if (route == SelectedRoute) return true;
            Remember();
            SelectedRoute = route;
            return true;
        }
        public bool ReadyToDispatch => Mode == GameMode.Magnate && !Driving && !Delivered && ValidRoute(SelectedRoute);
        public bool Dispatch()
        {
            if (!ReadyToDispatch) return false;
            Remember();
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
                Paused = Driving = false;
                Delivered = true;
            }
        }
    }

    // Stable storage order independent of the order of tabs, enum values and language.
    internal static class ModeAccess
    {
        static int Slot(GameMode mode) => mode switch
        {
            GameMode.Classic => 0,
            GameMode.Coop => 1,
            GameMode.Magnate => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

        static int Lessons(PlayerProfile player, GameMode mode) =>
            ((player?.modeLessons ?? 0) >> (2 * Slot(mode))) & 3;

        internal static bool Solved(PlayerProfile player, GameMode mode, int exercise) =>
            exercise >= 0 && exercise < BookPractice.Exercises && (Lessons(player, mode) & (1 << exercise)) != 0;

        internal static bool Ready(PlayerProfile player, GameMode mode) => Lessons(player, mode) == 3;

        internal static bool Open(PlayerProfile player, GameMode mode) =>
            Ready(player, mode) && (player.modeTraining & (1 << Slot(mode))) != 0;

        internal static bool Solve(PlayerProfile player, GameMode mode, int exercise)
        {
            if (player == null || exercise < 0 || exercise >= BookPractice.Exercises || Solved(player, mode, exercise))
                return false;
            player.modeLessons |= 1 << (2 * Slot(mode) + exercise);
            return true;
        }

        internal static bool Finish(PlayerProfile player, GameMode mode, bool won)
        {
            if (!Ready(player, mode) || Open(player, mode) || (mode == GameMode.Coop && !won)) return false;
            player.modeTraining |= 1 << Slot(mode);
            return true;
        }

        internal static int Progress(PlayerProfile player, GameMode mode) =>
            Open(player, mode) ? 3 : Ready(player, mode) ? 2 : Lessons(player, mode) == 0 ? 0 : 1;

        // Prefer a training match, then an unfinished pair of exercises. Never recommend an open mode.
        internal static GameMode? Recommended(PlayerProfile player)
        {
            GameMode? best = null;
            int progress = -1;
            foreach (var mode in new[] { GameMode.Magnate, GameMode.Classic, GameMode.Coop })
            {
                int value = Progress(player, mode);
                if (value >= 3 || value <= progress) continue;
                best = mode;
                progress = value;
            }
            return best;
        }

        internal static string Step(PlayerProfile player, GameMode mode) =>
            Ready(player, mode) ? LocalizationService.Get(mode == GameMode.Coop ? "menu.access.win" : "menu.access.train") :
            string.Format(LocalizationService.Get("menu.access.solve"), Lessons(player, mode) == 0 ? 0 : 1);
    }

    /// <summary>Only solved exercises persist. Undo history and in-progress moves belong to one book.</summary>
    internal sealed class BookPractice
    {
        internal const int Exercises = 2;
        internal const int Count = 3 * Exercises;
        readonly BookLesson[] _lessons = new BookLesson[Count];
        readonly bool[] _solved = new bool[Count];
        readonly int[] _current = new int[Count / Exercises];

        readonly Action<GameMode, int> _onSolved;
        readonly PlayerProfile _owner;
        internal bool Trained(GameMode mode) => ModeAccess.Open(_owner, mode);

        internal int Resume(GameMode mode)
        {
            for (int i = 0; i < Exercises; i++)
                if (!Solved(mode, i)) { Select(mode, i); break; }
            return PlayerBookView.LessonPage(mode);
        }

        internal BookPractice(PlayerProfile player = null, Action<GameMode, int> onSolved = null)
        {
            _owner = player;
            _onSolved = onSolved;
            if (player == null) return;
            foreach (var mode in new[] { GameMode.Classic, GameMode.Coop, GameMode.Magnate })
            {
                int slot = Slot(mode);
                for (int i = 0; i < Exercises; i++)
                {
                    if (!ModeAccess.Solved(player, mode, i)) continue;
                    _solved[slot * Exercises + i] = true;
                    Total++;
                }
                if (Solved(mode, 0) && !Solved(mode, 1)) _current[slot] = 1;
            }
        }

        static int Slot(GameMode mode) => PlayerBookView.LessonPage(mode) - 1;

        internal BookLesson Current(GameMode mode) => Select(mode, _current[Slot(mode)]);

        internal BookLesson Select(GameMode mode, int scenario)
        {
            scenario = scenario == 1 ? 1 : 0;
            int slot = Slot(mode);
            _current[slot] = scenario;
            int key = slot * Exercises + scenario;
            if (_lessons[key] == null)
            {
                var lesson = new BookLesson(mode);
                if (scenario != 0) lesson.Reset(scenario);
                _lessons[key] = lesson;
            }
            return _lessons[key];
        }

        internal bool Record(BookLesson lesson)
        {
            int key = Slot(lesson.Mode) * Exercises + lesson.Scenario;
            if (_lessons[key] != lesson || _solved[key] || !lesson.Complete) return false;
            _solved[key] = true;
            Total++;
            _onSolved?.Invoke(lesson.Mode, lesson.Scenario);
            return true;
        }

        internal bool Solved(GameMode mode, int scenario) => _solved[Slot(mode) * Exercises + scenario];
        internal int Score(GameMode mode) => (Solved(mode, 0) ? 1 : 0) + (Solved(mode, 1) ? 1 : 0);
        internal int Total { get; private set; }
        internal int NextPage()
        {
            for (int i = 0; i < _solved.Length; i++)
            {
                if (_solved[i]) continue;
                int slot = i / Exercises;
                _current[slot] = i % Exercises;
                return slot + 1;
            }
            return PlayerBookView.PageCount - 1;
        }
    }
}
