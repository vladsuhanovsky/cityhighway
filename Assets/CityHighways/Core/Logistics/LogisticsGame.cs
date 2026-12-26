using System;
using System.Collections.Generic;
using System.Linq;

namespace CityHighways.Core
{
    public enum CargoKind
    {
        /// <summary>Обычный груз.</summary>
        Regular,
        /// <summary>Скоропорт: много очков, за каждый раунд сверх нормы — минус; едет быстрее.</summary>
        Perishable,
        /// <summary>Тяжеловес: только широкие дороги — бетон, мосты, магистрали; едет медленнее.</summary>
        Heavy,
        /// <summary>Опасный груз: въезд в Центр — взятка влиянием, иначе конфискация.</summary>
        Hazard,
        /// <summary>Хрупкий: каждая пробка на пути отнимает очки у груза.</summary>
        Fragile,
        /// <summary>Ценный: без охраны (1 влияние при погрузке) могут украсть в пути.</summary>
        Valuable,
        /// <summary>Крупногабаритный: только широкие дороги, медленно, и на его дороге другие фуры в этот раунд стоят.</summary>
        Oversized
    }

    public sealed class Cargo
    {
        public string Id;
        public CargoKind Kind;
        public string From, To;
        /// <summary>Очки за доставку (у скоропорта — до вычета за опоздание, у хрупкого — уже за вычетом пробок).</summary>
        public int Value;
        /// <summary>Скоропорт: за сколько раундов от появления доставка без штрафа.</summary>
        public int Norm;
        public int SpawnRound;
        /// <summary>Фура, которая везёт (-1 — ждёт на хабе).</summary>
        public int Truck = -1;
        public bool BribePaid, Escorted;
        // Lab-only two-leg processing chain: 0 ordinary, 1 input, 2 output.
        public int ProductionLeg;
        public string ProductionId, FinalDestination;
        public int FinalDistance;
        public int ProductionReadyRound;
        public CargoKind ProductionOutputKind = CargoKind.Fragile;
    }

    public sealed class Truck
    {
        public int Id;
        public int Owner;
        public string Location;
        /// <summary>Груз в кузове (null — пустая).</summary>
        public string Cargo;
        /// <summary>Груз, который фура заберёт на своём хабе в начале движения.</summary>
        public string PlannedCargo;
        /// <summary>Куда едет и маршрут (дороги по порядку); остаток переходит на следующий раунд.</summary>
        public string Target;
        public List<string> Route = new List<string>();
    }

    public enum ReputationLevel { Novice, Amateur, Professional, Master, Legendary }

    public sealed class MagnatePlayer
    {
        public int Index;
        public string Name;
        public bool IsBot;
        public int Score, Influence, BuildPoints;
        /// <summary>Репутация 0–120: растёт за доставки вовремя и заказы мэрии, падает за пробки и потери.</summary>
        public int Reputation;
        public int Delivered, Jams, TollIn, TollOut, Confiscated, Thefts, ContractsWon, PerishableOnTime, HubFees;

        public ReputationLevel Level =>
            Reputation >= 100 ? ReputationLevel.Legendary : Reputation >= 75 ? ReputationLevel.Master
            : Reputation >= 50 ? ReputationLevel.Professional : Reputation >= 25 ? ReputationLevel.Amateur : ReputationLevel.Novice;
    }

    public enum MagnatePhase { Build, Plan, GameOver }

    public enum MagnateDifficulty { Easy, Normal, Hard, Expert }

    /// <summary>Заказ мэрии: кто первым доставит Needed грузов нужного вида (или любых) до EndRound — получает награду.</summary>
    public sealed class LogisticsContract
    {
        public string Id, Title;
        /// <summary>Вид груза; null — любой.</summary>
        public CargoKind? Kind;
        public int Needed, StartRound, EndRound, RewardPoints, RewardInfluence;
        public int[] Progress;
        public int Winner = -1;
        /// <summary>Второй выполнивший — получает половину награды; после него заказ закрыт.</summary>
        public int Second = -1;

        /// <summary>Заказ ещё принимает доставки (нет второго места).</summary>
        public bool IsOpen => Second < 0;
        /// <summary>Можно ли этой компании ещё что-то получить за заказ: он открыт и она его не выиграла.</summary>
        public bool OpenFor(int player) => Second < 0 && Winner != player;
        public const int FirstReputation = 5, SecondReputation = 2;
        public int SecondPoints => (RewardPoints + 1) / 2;
        public int SecondInfluence => RewardInfluence / 2;
    }

    public enum LogisticsEventKind { Accident, RoadRepair, FuelShortage, CustomsCheck, Storm, Festival }

    public sealed class LogisticsEvent
    {
        public LogisticsEventKind Kind;
        public string Title, Description;
        /// <summary>Закрытая дорога (ДТП, ремонт).</summary>
        public string Road;
        public int StartRound, EndRound;
    }

    // Experimental policy, enabled only by the Balance Lab; legacy is zero.
    public enum MagnateTrafficPolicy { LegacyGridlock = 0, PriorityAdmission = 1 }

    public enum StopReason { None, Jam, Oversized, Closed, Customs }

    /// <summary>Что случилось с фурой за раунд — для анимации и журнала.</summary>
    public sealed class TruckMove
    {
        public int Truck;
        public int Company;
        public string From;
        public List<string> CrossedRoads;
        public bool MissedPickup, Replacement, Confiscated, Stolen, Late;
        public int DeliveryPoints, OrderPoints, HubPaid;
        /// <summary>Пройденные места по порядку (From — первое).</summary>
        public List<string> Stops = new List<string>();
        /// <summary>Перед какой дорогой встала и почему.</summary>
        public string StoppedBefore;
        public StopReason Reason;
        public string Delivered;
        public CargoKind? CargoKind;
        public int Points;
        public string Note;
    }

    // Values at the end of transport, before the next round starts.
    public sealed class CompanyRound
    {
        public readonly int Company, ScoreBefore;
        public int ScoreAfter { get; private set; }
        public int ScoreChange => ScoreAfter - ScoreBefore;
        public int InfluenceChange { get; private set; }
        public int ReputationChange { get; private set; }
        public int TollIn { get; private set; }
        public int TollOut { get; private set; }
        public int HubIn { get; private set; }

        internal CompanyRound(MagnatePlayer player)
        {
            Company = player.Index;
            ScoreBefore = player.Score;
            InfluenceChange = -player.Influence;
            ReputationChange = -player.Reputation;
            TollIn = -player.TollIn;
            TollOut = -player.TollOut;
            HubIn = -player.HubFees;
        }

        internal void Complete(MagnatePlayer player)
        {
            ScoreAfter = player.Score;
            InfluenceChange += player.Influence;
            ReputationChange += player.Reputation;
            TollIn += player.TollIn;
            TollOut += player.TollOut;
            HubIn += player.HubFees;
        }
    }

    public sealed class RoundReport
    {
        public readonly List<CompanyRound> Companies = new List<CompanyRound>();
        public int Round;
        public readonly List<TruckMove> Moves = new List<TruckMove>();
        public readonly HashSet<string> Jams = new HashSet<string>();
        // Traffic is intended demand, not actual traversals. Capacity is captured before next-round events.
        public readonly Dictionary<string, int> Traffic = new Dictionary<string, int>();
        public readonly Dictionary<string, int> Traversals = new Dictionary<string, int>();
        public readonly Dictionary<string, int> Capacities = new Dictionary<string, int>();
        public readonly HashSet<string> OverCapacity = new HashSet<string>();
        public readonly List<string> Messages = new List<string>();
    }

    /// <summary>Числа режима «Логистический магнат» — в одном месте для баланса.</summary>
    [Serializable]
    public sealed class MagnateConfig
    {
        public MagnateDifficulty Difficulty = MagnateDifficulty.Normal;
        public const int StandardRounds = 20;
        public const int PublicHighwayCost = 4;
        public int Rounds = StandardRounds - 1; // Opening construction counts towards the total.
        public int TrucksPerPlayer = 3;
        /// <summary>За каждый доставленный опасный груз — ещё одна фура, но не больше стольких у компании.</summary>
        public int MaxTrucksPerPlayer = 5;
        /// <summary>Сколько участков дороги фура проезжает за раунд (скоропорт +1, тяжёлые −1, нехватка топлива −2).</summary>
        public int TruckSpeed = 6;
        public int StartBuildPoints = 6, BuildPointsPerRound = 4, MaxBuildPoints = 12;
        public int BridgeExtraCost = 2;
        public int StartInfluence = 2, InfluencePerRound = 1;
        /// <summary>Пропускная способность за раунд: улица, широкая дорога (бетон, мост), магистраль.</summary>
        public int CapacityStreet = 2, CapacityWide = 3, CapacityHighway = 4;
        public MagnateTrafficPolicy TrafficPolicy = MagnateTrafficPolicy.LegacyGridlock;
        public bool ProductionChains;
        // Independent laboratory-only variants. Both default off.
        public bool ProductionBacklog;
        public bool SpecializedProduction, DynamicCityDemand;
        public const int DistrictDeliveriesPerLevel = 3, MaxDistrictDemandLevel = 2;
        public const int ProductionWaitRounds = 2;
        public int TollPerRoad = 1;
        public int JamPenalty = 1;
        public int HazardBribe = 2, ConfiscationPenalty = 3;
        public int PerishableLatePenalty = 2;
        public int FragileJamPenalty = 2;
        public int EscortCost = 1, TheftPenalty = 2;
        public double TheftChance = 0.2;
        public int CustomsBribe = 1;
        public int HubFee = 1;
        /// <summary>Цена следующего уровня хаба (индекс — уровень, до которого растёт).</summary>
        public int[] HubUpgradeCost = { 0, 0, 3, 5, 7, 9 };
        public double SpawnChance = 0.65;
        public int CargoLifetime = 6;
        public double RewardMultiplier = 1.0;
        public double EventChance = 0.25;
        public int ActiveContracts = 2;
        public string BribeDistrict = "center";
        /// <summary>Кто ходит первым в первом раунде — жребий (в партии против ботов). Иначе — первый в списке.</summary>
        public bool RandomFirstPlayer;
        /// <summary>
        /// Раунд стройки перед перевозками: в первом раунде каждая компания строит OpeningRoads дорог (без магистралей
        /// и хабов), фуры стоят, маршруты — со второго раунда. Раундов доставки по-прежнему Rounds, всего — Rounds + 1.
        /// </summary>
        public bool OpeningBuildRound = true;
        public int OpeningRoads = 1;
        /// <summary>Догоняющие: каждый раунд первыми ходят (и грузятся) компании с меньшим счётом.</summary>
        public bool CatchUpOrder = true;
        /// <summary>Субсидия мэрии: компании с наименьшим счётом (если она не делит его с лидером) — очки стройки за раунд.</summary>
        public int TrailingBuildBonus = 1;
        /// <summary>Своя дорога проходится быстрее: участок своей дороги длиной от 2 стоит на столько меньше хода.</summary>
        public int OwnRoadDiscount = 1;

        internal MagnateConfig CheckpointCopy()
        {
            var copy = (MagnateConfig)MemberwiseClone();
            copy.HubUpgradeCost = HubUpgradeCost == null ? null : (int[])HubUpgradeCost.Clone();
            return copy;
        }

        public static MagnateConfig For(MagnateDifficulty difficulty)
        {
            var c = new MagnateConfig { Difficulty = difficulty };
            switch (difficulty)
            {
                case MagnateDifficulty.Easy:
                    c.SpawnChance = 0.8; c.RewardMultiplier = 1.2; c.EventChance = 0.15; c.TheftChance = 0.12; c.StartBuildPoints = 8;
                    break;
                case MagnateDifficulty.Hard:
                    c.SpawnChance = 0.55; c.RewardMultiplier = 0.9; c.EventChance = 0.35; c.TheftChance = 0.25; c.JamPenalty = 2;
                    break;
                case MagnateDifficulty.Expert:
                    c.SpawnChance = 0.5; c.RewardMultiplier = 0.8; c.EventChance = 0.45; c.TheftChance = 0.3; c.JamPenalty = 2;
                    c.StartBuildPoints = 4; c.BuildPointsPerRound = 3;
                    break;
            }
            return c;
        }

        public static string Title(MagnateDifficulty difficulty) =>
            difficulty == MagnateDifficulty.Easy ? "Лёгкая" : difficulty == MagnateDifficulty.Hard ? "Сложная"
            : difficulty == MagnateDifficulty.Expert ? "Эксперт" : "Обычная";
    }

    /// <summary>
    /// «Логистический магнат»: игроки — владельцы транспортных компаний. Город сгенерирован (CityGenerator),
    /// городская сеть дорог есть с начала, свои дороги и хабы развиваются за очки стройки. Раунд: каждый по
    /// очереди строит и тайно планирует маршруты фур, затем все фуры едут одновременно. Дорога, на которую за
    /// раунд заехало больше фур, чем её пропускная способность, — пробка: все эти фуры стоят.
    /// Семь видов грузов, заказы мэрии, репутация, случайные события раунда, четыре уровня сложности.
    /// Баланс: раунд стройки перед перевозками, равный старт фур по видам хабов, очередь от отстающих и субсидия
    /// отстающему, хаб — у вложившего больше, свои дороги быстрее, запасной груз при перехвате, второе место в заказах.
    /// Доска (Board) — обычная партия Game: по ней рисуются карта, 3D-город и дороги.
    /// </summary>
    public sealed partial class LogisticsGame
    {
        readonly Random _rng;
        readonly List<MagnatePlayer> _players = new List<MagnatePlayer>();
        readonly List<Truck> _trucks = new List<Truck>();
        /// <summary>Фуры-награды за опасный груз: встают в парк после движения раунда (во время него список не меняется).</summary>
        readonly List<Truck> _bonusTrucks = new List<Truck>();
        readonly Dictionary<string, Cargo> _cargo = new Dictionary<string, Cargo>();
        readonly List<Cargo> _pendingProduction = new List<Cargo>();
        readonly int[] _productionReleasedByKind = new int[Enum.GetValues(typeof(CargoKind)).Length];
        readonly int[] _productionCompletedByKind = new int[Enum.GetValues(typeof(CargoKind)).Length];
        readonly Dictionary<string, int> _districtDeliveries = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _districtDemand = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _lastTraffic = new Dictionary<string, int>();
        readonly List<LogisticsContract> _contracts = new List<LogisticsContract>();
        readonly List<LogisticsEvent> _events = new List<LogisticsEvent>();
        readonly HashSet<string> _closed = new HashSet<string>();
        int _cargoCounter, _contractCounter;
        int _startPlayer;
        int _turnInRound;
        /// <summary>Сколько дорог текущий игрок построил в раунде стройки (там — не больше OpeningRoads).</summary>
        int _openingBuilt;
        /// <summary>Очерёдность хода в текущем раунде (индексы компаний).</summary>
        readonly List<int> _order = new List<int>();
        /// <summary>Вложения компаний в хабы (очки стройки): хабом владеет вложивший больше всех.</summary>
        readonly Dictionary<string, int[]> _hubInvested = new Dictionary<string, int[]>();

        /// <summary>
        /// Stable for this game object, regenerated for each new match.
        /// Sent only when the final results are reported to the club.
        /// Never used as a procedural RNG seed.
        /// </summary>
        public string ReportRunId { get; }

        public Game Board { get; }
        public CityMap Map => Board.Map;
        public GeneratedCity City { get; }
        public MagnateConfig Config { get; }
        public IReadOnlyList<MagnatePlayer> Players => _players;
        public IReadOnlyList<Truck> Trucks => _trucks;
        public IReadOnlyList<Hub> Hubs => City.Hubs;
        public IEnumerable<Cargo> AllCargo => _cargo.Values;
        public IReadOnlyList<LogisticsContract> Contracts => _contracts;
        /// <summary>События, действующие в этом раунде.</summary>
        public IReadOnlyList<LogisticsEvent> Events => _events;
        public int Round { get; private set; } = 1;
        public MagnatePhase Phase { get; private set; } = MagnatePhase.Build;
        public int CurrentPlayerIndex { get; private set; }
        public MagnatePlayer CurrentPlayer => _players[CurrentPlayerIndex];
        public RoundReport LastReport { get; private set; }

        // Headless balance simulations only need LastReport. Checkpoint replay rebuilds
        // the same history from commands, without adding UI data to saved games.
        readonly List<RoundReport> _reports = new List<RoundReport>();
        bool _trackReports;
        public IReadOnlyList<RoundReport> Reports => _reports;
        public void TrackRoundReports() => _trackReports = true;
        public int ProductionStarted { get; private set; }
        public int ProductionInputsDelivered { get; private set; }
        public int ProductionOutputsReleased { get; private set; }
        public int ProductionCompleted { get; private set; }
        public int ProductionOutputsDiscarded { get; private set; }
        public int ProductionOutputsDeferred { get; private set; }
        public int ProductionOutputsPending => _pendingProduction.Count;
        public int PendingProductionAt(string hubId) => _pendingProduction.Count(c => c.From == hubId);
        public int[] ProductionReleasedByKind => (int[])_productionReleasedByKind.Clone();
        public int[] ProductionCompletedByKind => (int[])_productionCompletedByKind.Clone();
        public int DevelopedDistricts => _districtDemand.Count;
        public int DistrictGrowthLevels => _districtDemand.Values.Sum();
        public int DeliveriesToDevelopedDistricts { get; private set; }
        public int DistrictDemandLevel(string district) => district != null && _districtDemand.TryGetValue(district, out int level) ? level : 0;
        /// <summary>Текущий игрок — последний в раунде: после его «Готово» фуры поедут.</summary>
        public bool IsLastTurnInRound => _turnInRound == _players.Count - 1;
        /// <summary>Индекс владельца городских дорог (за пределами списка игроков).</summary>
        public int PublicOwner => _players.Count;
        /// <summary>Сейчас раунд стройки: только по дороге каждому, фуры стоят.</summary>
        public bool IsOpeningRound => Config.OpeningBuildRound && Round == 1;
        /// <summary>Сколько всего раундов: раунды доставки плюс раунд стройки (если он есть).</summary>
        public int TotalRounds => Config.Rounds + (Config.OpeningBuildRound ? 1 : 0);
        /// <summary>Очерёдность хода в этом раунде: первыми — отстающие (CatchUpOrder).</summary>
        public IReadOnlyList<int> TurnOrder => _order;

        /// <summary>Сколько очков стройки компания вложила в хаб.</summary>
        public int HubInvestment(string locationId, int player) =>
            _hubInvested.TryGetValue(locationId, out var a) && player >= 0 && player < a.Length ? a[player] : 0;

        /// <summary>Сколько дорог текущий игрок ещё может построить в раунде стройки (вне его — без ограничения).</summary>
        public int OpeningRoadsLeft => IsOpeningRound ? Math.Max(0, Config.OpeningRoads - _openingBuilt) : int.MaxValue;

        public event Action<string> Log;
        public event Action StateChanged;

        public LogisticsGame(GeneratedCity city, IList<string> names, IList<bool> bots, int seed, MagnateConfig config = null, bool recordCommands = false)
            : this(city, names, bots, seed, config, recordCommands, MagnateRunIdentity.Create())
        {
        }

        // Only the validated restore path can construct a game with an existing
        // identity. Once constructed, neither path can reassign ReportRunId.
        private LogisticsGame(GeneratedCity city, IList<string> names, IList<bool> bots, int seed,
            MagnateConfig config, bool recordCommands, string runId)
        {
            if (!MagnateRunIdentity.IsValid(runId))
                throw new ArgumentException("Invalid match identity.", nameof(runId));
            ReportRunId = runId;
            City = city ?? throw new ArgumentNullException(nameof(city));
            Config = config ?? new MagnateConfig();
            if (!Enum.IsDefined(typeof(MagnateTrafficPolicy), Config.TrafficPolicy))
                throw new ArgumentOutOfRangeException(nameof(config), "Unknown traffic policy.");
            if ((Config.ProductionBacklog || Config.SpecializedProduction) && !Config.ProductionChains)
                throw new ArgumentException("Production backlog and specialization require production chains.", nameof(config));
            _rng = new Random(seed);
            var boardConfig = new GameConfig
            {
                EventsEnabled = false, TradesEnabled = false, UpgradeEnabled = false, InfluenceEnabled = false,
                MayorGoalsDealt = 0, LuckEnabled = false, FinalOrderBonus = 0, FinalAuditPercent = 0, CharacterOffer = 0
            };
            Board = new Game(city.Map, names, boardConfig, seed);
            for (int i = 0; i < names.Count; i++)
                _players.Add(new MagnatePlayer
                {
                    Index = i, Name = names[i], IsBot = bots != null && i < bots.Count && bots[i],
                    BuildPoints = Config.StartBuildPoints, Influence = Config.StartInfluence
                });
            foreach (var id in city.PublicRoads) Board.LogisticsSetOwner(id, PublicOwner);

            // Равный старт: у каждой компании одинаковый набор — k-я фура на хабе k-го вида (аэропорт, вокзал,
            // порт по кругу). Внутри вида компании расходятся по разным хабам, если их хватает.
            var groups = new[] { HubKind.Airport, HubKind.Station, HubKind.Port }
                .Select(kind => city.Hubs.Where(h => h.Kind == kind).ToList()).Where(g => g.Count > 0).ToList();
            if (groups.Count == 0) groups.Add(city.Hubs.ToList());
            int truckId = 0;
            for (int k = 0; k < Config.TrucksPerPlayer; k++)
            {
                var group = groups[k % groups.Count];
                int offset = CheckpointRandomNext(group.Count) + k / groups.Count;
                for (int p = 0; p < _players.Count; p++)
                    _trucks.Add(new Truck { Id = truckId++, Owner = p, Location = group[(offset + p) % group.Count].LocationId });
            }
            for (int i = 0; i < 2; i++) SpawnCargo();
            // Грузы, видные в раунде стройки (по ним выбирают дорогу), «появляются» в первом раунде перевозок:
            // норма скоропорта и срок жизни считаются с него.
            if (IsOpeningRound) foreach (var cargo in _cargo.Values) cargo.SpawnRound = 2;
            // Заказы мэрии — с первого раунда перевозок: в раунде стройки их всё равно не выполнить.
            if (!IsOpeningRound) RefillContracts();
            // Жребий первого хода: дальше очередь, как и раньше, сдвигается на одного каждый раунд.
            if (Config.RandomFirstPlayer && _players.Count > 1)
                _startPlayer = CheckpointRandomNext(_players.Count);
            for (int i = 0; i < _players.Count; i++) _order.Add((_startPlayer + i) % _players.Count);
            CurrentPlayerIndex = _order[0];
            UpdateClock();
            Emit($"Город {Map.Name}: {Map.Locations.Count} мест, {Hubs.Count} хабов. Сложность: {MagnateConfig.Title(Config.Difficulty)}. Раунд 1.");
            if (IsOpeningRound)
                Emit($"Раунд стройки: каждая компания строит {RoadsWord(Config.OpeningRoads)}, фуры стоят. Маршруты — со второго раунда.");
            if (Config.RandomFirstPlayer && _players.Count > 1) Emit($"Жребий: первым ходит {_players[_startPlayer].Name}.");
            if (recordCommands)
            {
                TrackRoundReports();
                BeginCheckpointRecording(seed);
            }
        }

        // ================================================================== Дороги и хабы

        public bool IsBuilt(string roadId) => Board.GetRoadOwner(roadId).HasValue;
        public bool IsPublic(string roadId) => Board.GetRoadOwner(roadId) == PublicOwner;
        public bool IsHighway(string roadId) => Board.IsRushHourRoad(roadId);
        /// <summary>Дорога закрыта событием раунда (ДТП, ремонт, фестиваль).</summary>
        public bool IsClosed(string roadId) => _closed.Contains(roadId);
        public bool HasEvent(LogisticsEventKind kind) => _events.Any(e => e.Kind == kind);

        /// <summary>Широкая дорога (для тяжеловеса и крупногабарита): бетон, мост или магистраль.</summary>
        public bool IsWide(Road road) =>
            road.Resource == Resource.Concrete || road.Resource == Resource.Steel || IsHighway(road.Id);

        public int Capacity(Road road)
        {
            int capacity = IsHighway(road.Id) ? Config.CapacityHighway : IsWide(road) ? Config.CapacityWide : Config.CapacityStreet;
            if (road.IsBridge && HasEvent(LogisticsEventKind.Storm)) capacity = Math.Max(1, capacity - 1);
            return capacity;
        }

        public int BuildCost(Road road) => road.Length + (road.IsBridge ? Config.BridgeExtraCost : 0);

        public int UpgradeCost(Road road) => IsPublic(road.Id) ? MagnateConfig.PublicHighwayCost : (road.Length + 1) / 2 + 1;

        public bool IsOwnedOrPublic(int player, Road road) =>
            IsPublic(road.Id) || Board.GetRoadOwner(road.Id) == player;

        public Hub HubAt(string locationId) => City.Hubs.FirstOrDefault(h => h.LocationId == locationId);

        public int HubUpgradeCost(Hub hub) => hub.Level >= 5 ? 0 : Config.HubUpgradeCost[hub.Level + 1];

        /// <summary>Сколько фур проехало по дороге в прошлом раунде (подсказка о загрузке).</summary>
        public int LastTraffic(string roadId) => _lastTraffic.TryGetValue(roadId, out var n) ? n : 0;

        public string CanBuild(int player, Road road)
        {
            if (Phase != MagnatePhase.Build || player != CurrentPlayerIndex) return "Сейчас не ваша стройка.";
            if (IsBuilt(road.Id))
            {
                if (!IsOwnedOrPublic(player, road)) return "Дорога уже построена.";
                if (IsHighway(road.Id)) return "Это уже магистраль.";
                if (IsOpeningRound) return "В раунде стройки магистрали не строятся.";
                int cost = UpgradeCost(road);
                return _players[player].BuildPoints < cost ? $"Магистраль стоит {cost} очков стройки." : null;
            }
            if (OpeningRoadsLeft <= 0) return $"В раунде стройки — {RoadsWord(Config.OpeningRoads)} на компанию. Остальное — со второго раунда.";
            if (_players[player].BuildPoints < BuildCost(road)) return $"Нужно очков стройки: {BuildCost(road)}.";
            return null;
        }

        /// <summary>Проверка покупки дороги или улучшения своей или городской дороги без изменения партии.</summary>
        public string GetRoadConstructionBlocker(Road road)
        {
            if (road == null) return "Нет такой дороги.";
            if (Phase != MagnatePhase.Build) return "Сейчас не стройка.";
            return CanBuild(CurrentPlayerIndex, road);
        }

        /// <summary>Купить дорогу; свою или городскую дорогу — улучшить до магистрали.</summary>
        public string BuildOrUpgrade(string roadId)
        {
            var road = Map.GetRoad(roadId);
            var error = GetRoadConstructionBlocker(road);
            if (error != null) return error;
            int p = CurrentPlayerIndex;
            var player = _players[p];
            if (IsBuilt(roadId))
            {
                int cost = UpgradeCost(road);
                player.BuildPoints -= cost;
                Board.LogisticsSetHighway(roadId);
                RecordCheckpointCommand(MagnateCommandKind.BuildRoad, roadId);
                Emit($"{player.Name}: магистраль {Map.LocationName(road.A)} — {Map.LocationName(road.B)}.");
                Changed();
                return null;
            }
            player.BuildPoints -= BuildCost(road);
            Board.LogisticsSetOwner(roadId, p);
            if (IsOpeningRound) _openingBuilt++;
            RecordCheckpointCommand(MagnateCommandKind.BuildRoad, roadId);
            Emit($"{player.Name} строит {(road.IsBridge ? "мост" : "дорогу")} {Map.LocationName(road.A)} — {Map.LocationName(road.B)}.");
            Changed();
            return null;
        }

        /// <summary>Проверка развития хаба без изменения партии.</summary>
        public string GetHubUpgradeBlocker(Hub hub)
        {
            if (hub == null) return "Здесь нет хаба.";
            if (Phase != MagnatePhase.Build) return "Хабы развиваются в стройку.";
            if (IsOpeningRound) return "В раунде стройки — только дороги. Хабы — со второго раунда.";
            if (hub.Level >= 5) return "Хаб уже максимального уровня.";
            int cost = HubUpgradeCost(hub);
            return CurrentPlayer.BuildPoints < cost ? $"Уровень {hub.Level + 1} стоит {cost} очков стройки." : null;
        }

        /// <summary>Развить хаб. Владельцем становится компания с наибольшим вложением; при равенстве владелец сохраняется.</summary>
        public string UpgradeHub(string locationId)
        {
            var hub = HubAt(locationId);
            var error = GetHubUpgradeBlocker(hub);
            if (error != null) return error;
            int p = CurrentPlayerIndex;
            int cost = HubUpgradeCost(hub);
            _players[p].BuildPoints -= cost;
            if (!_hubInvested.TryGetValue(locationId, out var invested)) _hubInvested[locationId] = invested = new int[_players.Count];
            invested[p] += cost;
            hub.Level++;
            Emit($"{_players[p].Name} развивает «{Map.LocationName(locationId)}» до уровня {hub.Level}.");
            // Владелец — кто вложил больше всех; при равенстве хаб остаётся у прежнего владельца.
            int previous = hub.Owner;
            if (previous < 0 || invested[p] > invested[previous])
            {
                hub.Owner = p;
                if (previous >= 0 && previous != p)
                    Emit($"{_players[p].Name} перехватывает «{Map.LocationName(locationId)}» у {_players[previous].Name}: вложено {invested[p]} против {invested[previous]}.");
            }
            RecordCheckpointCommand(MagnateCommandKind.UpgradeHub, locationId);
            Changed();
            return null;
        }

        /// <summary>Закончить стройку. В раунде стройки маршрутов нет — ход сразу переходит к следующему.</summary>
        public void FinishBuild()
        {
            if (Phase != MagnatePhase.Build) return;
            RecordCheckpointCommand(MagnateCommandKind.FinishBuild);
            if (IsOpeningRound)
            {
                EndTurn();
                return;
            }
            Phase = MagnatePhase.Plan;
            Changed();
        }

        static string RoadsWord(int n) => n == 1 ? "одну дорогу" : n >= 2 && n <= 4 ? $"{n} дороги" : $"{n} дорог";

        // ================================================================== Маршруты

        static bool NeedsWide(CargoKind? kind) => kind == CargoKind.Heavy || kind == CargoKind.Oversized;

        /// <summary>Можно ли везти этот груз по дороге сейчас.</summary>
        public bool Allowed(Road road, CargoKind? kind)
        {
            if (!IsBuilt(road.Id) || IsClosed(road.Id) || !Board.IsRoadOpen(road.Id)) return false;
            if (!NeedsWide(kind)) return true;
            if (!IsWide(road)) return false;
            return !(road.IsBridge && HasEvent(LogisticsEventKind.Storm));
        }

        /// <summary>Стоимость подготовки участка для груза. null, если сейчас нет доступного решения.
        /// Оценка допускает несколько раундов стройки и не расходует очки.</summary>
        public int? RoutePreparationCost(int player, Road road, CargoKind kind)
        {
            if (road == null || player < 0 || player >= _players.Count ||
                !Board.IsRoadOpen(road.Id) || IsClosed(road.Id)) return null;
            bool built = IsBuilt(road.Id);
            int cost = built ? 0 : BuildCost(road);
            if (!NeedsWide(kind)) return cost;
            if (road.IsBridge && HasEvent(LogisticsEventKind.Storm)) return null;
            if (IsWide(road)) return cost;
            if (built && !IsOwnedOrPublic(player, road)) return null;
            return cost + UpgradeCost(road);
        }

        public int SpeedOf(CargoKind? kind)
        {
            int speed = Config.TruckSpeed + (kind == CargoKind.Perishable ? 1 : NeedsWide(kind) ? -1 : 0);
            if (HasEvent(LogisticsEventKind.FuelShortage)) speed -= 2;
            return Math.Max(2, speed);
        }

        public int SpeedOf(Truck truck) => SpeedOf(KindOf(truck));

        // До выдачи грузов и таможни это прогноз. После них тот же расчёт определяет движение.
        public List<string> PlannedRoads(Truck truck)
        {
            var roads = new List<string>();
            int budget = SpeedOf(truck);
            foreach (var id in truck.Route)
            {
                var road = Map.GetRoad(id);
                if (road == null || !IsBuilt(id) || IsClosed(id)) break;
                int cost = StepCost(road, truck.Owner);
                if (cost > budget) break;
                budget -= cost;
                roads.Add(id);
            }
            return roads;
        }

        CargoKind? KindOf(Truck truck) =>
            truck.Cargo != null ? GetCargo(truck.Cargo)?.Kind : truck.PlannedCargo != null ? GetCargo(truck.PlannedCargo)?.Kind : (CargoKind?)null;

        /// <summary>
        /// Путь, по которому груз поедет, когда всё нужное будет построено: кратчайший по всем открытым дорогам карты
        /// (построенным и нет). Нужен, чтобы показать недоступный сейчас путь. null — точки не связаны дорогами.
        /// </summary>
        public List<string> IdealRoute(string from, string to)
        {
            if (from == to) return new List<string>();
            var distance = new Dictionary<string, float> { [from] = 0f };
            var via = new Dictionary<string, Road>();
            var open = new SortedSet<(float, string)> { (0f, from) };
            while (open.Count > 0)
            {
                var (du, u) = open.Min;
                open.Remove(open.Min);
                if (u == to) break;
                foreach (var road in Map.RoadsAt(u))
                {
                    if (!Board.IsRoadOpen(road.Id)) continue;
                    string v = road.A == u ? road.B : road.A;
                    float nd = du + road.Length;
                    if (distance.TryGetValue(v, out var old) && nd >= old) continue;
                    if (distance.ContainsKey(v)) open.Remove((old, v));
                    distance[v] = nd;
                    via[v] = road;
                    open.Add((nd, v));
                }
            }
            if (!via.ContainsKey(to)) return null;
            var route = new List<string>();
            for (string at = to; at != from;)
            {
                var road = via[at];
                route.Add(road.Id);
                at = road.A == at ? road.B : road.A;
            }
            route.Reverse();
            return route;
        }

        /// <summary>
        /// Лучший маршрут по построенным дорогам: длина + плата за чужие + (если avoidJams) прошлогодняя загрузка
        /// сверх пропускной способности + уже запланированные свои фуры. null — не доехать.
        /// </summary>
        public List<string> FindRoute(int player, string from, string to, CargoKind? kind, bool avoidJams = true,
            IDictionary<string, int> planned = null)
        {
            if (from == to) return new List<string>();
            var distance = new Dictionary<string, float> { [from] = 0f };
            var via = new Dictionary<string, Road>();
            var open = new SortedSet<(float, string)> { (0f, from) };
            while (open.Count > 0)
            {
                var (du, u) = open.Min;
                open.Remove(open.Min);
                if (u == to) break;
                foreach (var road in Map.RoadsAt(u))
                {
                    if (!Allowed(road, kind)) continue;
                    string v = road.A == u ? road.B : road.A;
                    float cost = StepCost(road, player);
                    var owner = Board.GetRoadOwner(road.Id);
                    if (owner.HasValue && owner != player && owner != PublicOwner) cost += Config.TollPerRoad * 1.5f;
                    if (avoidJams)
                    {
                        int load = LastTraffic(road.Id) + (planned != null && planned.TryGetValue(road.Id, out var n) ? n : 0);
                        if (load >= Capacity(road)) cost += (kind == CargoKind.Fragile ? 5f : 2.5f) * (load - Capacity(road) + 1);
                    }
                    // Опасный груз без влияния на взятку объезжает Центр (если есть объезд).
                    if (kind == CargoKind.Hazard && _players[player].Influence < Config.HazardBribe && Map.DistrictOf(v) == Config.BribeDistrict) cost += 60f;
                    float nd = du + cost;
                    if (distance.TryGetValue(v, out var old) && nd >= old) continue;
                    if (distance.ContainsKey(v)) open.Remove((old, v));
                    distance[v] = nd;
                    via[v] = road;
                    open.Add((nd, v));
                }
            }
            if (!via.ContainsKey(to)) return null;
            var route = new List<string>();
            string at = to;
            while (at != from)
            {
                var road = via[at];
                route.Add(road.Id);
                at = road.A == at ? road.B : road.A;
            }
            route.Reverse();
            return route;
        }

        public int RouteLength(IEnumerable<string> route) => route?.Sum(id => Map.GetRoad(id)?.Length ?? 0) ?? 0;

        /// <summary>
        /// Сколько хода стоит проехать дорогу: длина, а своя дорога длиной от 2 — на OwnRoadDiscount меньше
        /// (свои дороги быстрее — смысл строить, а не ездить по бесплатным городским).
        /// </summary>
        public int StepCost(Road road, int player)
        {
            if (road == null) return 0;
            bool own = player >= 0 && Board.GetRoadOwner(road.Id) == player;
            return own && road.Length >= 2 ? Math.Max(1, road.Length - Config.OwnRoadDiscount) : road.Length;
        }

        /// <summary>Сколько хода займёт маршрут у компании (с учётом своих дорог).</summary>
        public int RouteSteps(IEnumerable<string> route, int player) => route?.Sum(id => StepCost(Map.GetRoad(id), player)) ?? 0;

        /// <summary>Сколько раундов ехать по маршруту с этим грузом (player &lt; 0 — текущая компания).</summary>
        public int RouteRounds(IEnumerable<string> route, CargoKind? kind = null, int player = -1)
        {
            int speed = SpeedOf(kind);
            int steps = RouteSteps(route, player < 0 ? CurrentPlayerIndex : player);
            return Math.Max(1, (steps + speed - 1) / speed);
        }

        /// <summary>Сколько очков уйдёт за проезд по чужим дорогам маршрута.</summary>
        public int RouteTolls(int player, IEnumerable<string> route)
        {
            if (route == null) return 0;
            int count = 0;
            foreach (var id in route)
            {
                var owner = Board.GetRoadOwner(id);
                if (owner.HasValue && owner != player && owner != PublicOwner) count++;
            }
            return count * Config.TollPerRoad;
        }

        /// <summary>Сколько дорог маршрута были забиты в прошлом раунде (риск пробки).</summary>
        public int RouteRisk(IEnumerable<string> route) =>
            route == null ? 0 : route.Count(id => LastTraffic(id) >= Capacity(Map.GetRoad(id)));

        /// <summary>Заходит ли маршрут в район взяток (для опасного груза).</summary>
        public bool RouteEntersBribeZone(string from, IEnumerable<string> route)
        {
            string at = from;
            if (route == null) return false;
            foreach (var id in route)
            {
                var road = Map.GetRoad(id);
                at = road.A == at ? road.B : road.A;
                if (Map.DistrictOf(at) == Config.BribeDistrict) return true;
            }
            return false;
        }

        public IEnumerable<Cargo> WaitingAt(string locationId) =>
            _cargo.Values.Where(c => c.Truck < 0 && c.From == locationId).OrderByDescending(c => c.Value);

        public Cargo GetCargo(string id) => id != null && _cargo.TryGetValue(id, out var c) ? c : null;

        public Truck GetTruck(int id) => id >= 0 && id < _trucks.Count ? _trucks[id] : null;

        public static double LevelMultiplier(ReputationLevel level) =>
            level == ReputationLevel.Legendary ? 1.5 : level == ReputationLevel.Master ? 1.35
            : level == ReputationLevel.Professional ? 1.2 : level == ReputationLevel.Amateur ? 1.1 : 1.0;

        public static string LevelTitle(ReputationLevel level) =>
            level == ReputationLevel.Legendary ? "Легенда" : level == ReputationLevel.Master ? "Мастер"
            : level == ReputationLevel.Professional ? "Профи" : level == ReputationLevel.Amateur ? "Любитель" : "Новичок";

        /// <summary>Очки за доставку через rounds раундов от сейчас: скоропорт — со штрафом, плюс множитель репутации.</summary>
        public int ValueIfDelivered(Cargo cargo, int rounds, int player = -1)
        {
            int value = cargo.Value;
            if (cargo.Kind == CargoKind.Perishable)
            {
                int late = Math.Max(0, Round + rounds - 1 - cargo.SpawnRound - cargo.Norm);
                value = Math.Max(1, value - late * Config.PerishableLatePenalty);
            }
            if (player >= 0) value = (int)Math.Round(value * LevelMultiplier(_players[player].Level));
            return value;
        }

        /// <summary>
        /// Задать фуре план: взять груз на её хабе (cargoId) и везти его к получателю, либо ехать к месту target.
        /// Возвращает ошибку или null.
        /// </summary>
        public string PlanTruck(int truckId, string cargoId, string target, IDictionary<string, int> planned = null)
        {
            var truck = GetTruck(truckId);
            if (truck == null) return "Нет такой фуры.";
            if (IsOpeningRound) return "Маршруты фур — со второго раунда: сейчас раунд стройки.";
            if (Phase != MagnatePhase.Plan || truck.Owner != CurrentPlayerIndex) return "Сейчас не ваше планирование.";
            CargoKind? kind = truck.Cargo != null ? GetCargo(truck.Cargo)?.Kind : (CargoKind?)null;
            if (cargoId != null)
            {
                if (truck.Cargo != null) return "Фура уже везёт груз.";
                var cargo = GetCargo(cargoId);
                if (cargo == null || cargo.Truck >= 0) return "Груз уже забрали.";
                if (cargo.From != truck.Location) return "Груз на другом хабе — сначала доедьте до него.";
                if (_trucks.Any(t => t != truck && t.Owner == truck.Owner && t.PlannedCargo == cargoId)) return "Этот груз уже берёт другая ваша фура.";
                kind = cargo.Kind;
                target = cargo.To;
            }
            else if (truck.Cargo != null) target = GetCargo(truck.Cargo)?.To ?? target;
            if (target == null) return "Выберите, куда ехать.";
            var route = FindRoute(truck.Owner, truck.Location, target, kind, true, planned);
            if (route == null)
                return NeedsWide(kind) ? "Туда не проехать: этому грузу нужны широкие дороги — бетон, мосты, магистрали." : "Туда не проехать по открытым дорогам.";
            if (cargoId != null) truck.PlannedCargo = cargoId;
            else if (truck.Cargo == null) truck.PlannedCargo = null;
            truck.Target = target;
            truck.Route = route;
            RecordCheckpointCommand(MagnateCommandKind.PlanTruck, cargoId, truckId, target, planned);
            Changed();
            return null;
        }

        public void ClearTruck(int truckId)
        {
            var truck = GetTruck(truckId);
            if (truck == null || truck.Owner != CurrentPlayerIndex || Phase != MagnatePhase.Plan) return;
            truck.PlannedCargo = null;
            if (truck.Cargo == null)
            {
                truck.Target = null;
                truck.Route.Clear();
            }
            RecordCheckpointCommand(MagnateCommandKind.ClearTruck, truckId: truckId);
            Changed();
        }

        /// <summary>Игрок закончил ход. Последний в раунде — все фуры едут, начинается следующий раунд.</summary>
        public void FinishPlanning()
        {
            if (Phase != MagnatePhase.Plan) return;
            RecordCheckpointCommand(MagnateCommandKind.FinishPlanning);
            EndTurn();
        }

        /// <summary>Ход передаётся следующему; после последнего — движение (а после раунда стройки — сразу новый раунд).</summary>
        void EndTurn()
        {
            _turnInRound++;
            _openingBuilt = 0;
            if (_turnInRound < _players.Count)
            {
                CurrentPlayerIndex = _order[_turnInRound];
                Phase = MagnatePhase.Build;
                Changed();
                return;
            }
            if (IsOpeningRound)
            {
                Emit("Стройка закончена: со следующего раунда фуры берут грузы.");
                StartNextRound();
                return;
            }
            Resolve();
        }

        // ================================================================== Движение

        static void AddReputation(MagnatePlayer player, int delta) => player.Reputation = Math.Max(0, Math.Min(120, player.Reputation + delta));

        void Resolve()
        {
            var report = new RoundReport { Round = Round };
            if (_trackReports)
                foreach (var player in _players) report.Companies.Add(new CompanyRound(player));
            var pickups = _trackReports ? new Dictionary<int, (string cargo, int fee)>() : null;
            // 1. Погрузка: на развитом хабе первым грузит владелец, дальше — по очереди хода раунда.
            var loading = _trucks.Where(t => t.PlannedCargo != null)
                .OrderBy(t => HubAt(t.Location)?.Owner == t.Owner ? 0 : 1)
                .ThenBy(t => _order.IndexOf(t.Owner)).ToList();
            foreach (var truck in loading)
            {
                var cargo = GetCargo(truck.PlannedCargo);
                var owner = _players[truck.Owner];
                if (_trackReports) pickups[truck.Id] = (truck.PlannedCargo, 0);
                truck.PlannedCargo = null;
                if (cargo == null || cargo.Truck >= 0 || cargo.From != truck.Location)
                {
                    // Груз забрал соперник — фура берёт другой груз с этого хаба (самый выгодный, на который никто
                    // не нацелился), а не стоит раунд впустую.
                    var spare = SpareCargo(truck, out var spareRoute);
                    if (spare == null)
                    {
                        truck.Route.Clear();
                        truck.Target = null;
                        report.Messages.Add($"{owner.Name}: груз на «{Map.LocationName(truck.Location)}» забрал соперник — другого нет, фура ждёт.");
                        continue;
                    }
                    cargo = spare;
                    truck.Target = spare.To;
                    truck.Route = spareRoute;
                    report.Messages.Add($"{owner.Name}: груз на «{Map.LocationName(truck.Location)}» забрал соперник — фура взяла другой: " +
                                        $"{KindTitle(spare.Kind).ToLowerInvariant()} в «{Map.LocationName(spare.To)}».");
                }
                int beforeLoad = owner.Score;
                Load(truck, cargo, owner);
                if (_trackReports) pickups[truck.Id] = (pickups[truck.Id].cargo, beforeLoad - owner.Score);
            }

            // 2. Таможня: опасные и ценные грузы без взятки стоят раунд.
            var held = new HashSet<int>();
            if (HasEvent(LogisticsEventKind.CustomsCheck))
                foreach (var truck in _trucks)
                {
                    var cargo = GetCargo(truck.Cargo);
                    if (cargo == null || (cargo.Kind != CargoKind.Hazard && cargo.Kind != CargoKind.Valuable) || truck.Route.Count == 0) continue;
                    var owner = _players[truck.Owner];
                    if (owner.Influence >= Config.CustomsBribe) owner.Influence -= Config.CustomsBribe;
                    else held.Add(truck.Id);
                }

            // 3. Что каждая фура проедет за раунд: не больше своей скорости, дорога целиком, до закрытой дороги.
            var steps = new Dictionary<int, List<string>>();
            var oversizedRoads = new Dictionary<string, int>();
            foreach (var truck in _trucks)
            {
                var list = held.Contains(truck.Id) ? new List<string>() : PlannedRoads(truck);
                steps[truck.Id] = list;
                foreach (var id in list) report.Traffic[id] = (report.Traffic.TryGetValue(id, out var n) ? n : 0) + 1;
                if (GetCargo(truck.Cargo)?.Kind == CargoKind.Oversized)
                    foreach (var id in list) if (!oversizedRoads.ContainsKey(id)) oversizedRoads[id] = truck.Id;
            }
            foreach (var pair in report.Traffic)
            {
                int capacity = Capacity(Map.GetRoad(pair.Key));
                report.Capacities[pair.Key] = capacity;
                if (pair.Value > capacity)
                {
                    report.Jams.Add(pair.Key);
                    report.OverCapacity.Add(pair.Key);
                }
            }
            var trueJams = new HashSet<string>(report.Jams);
            // Reserve capacity against the same intended routes as the legacy resolver.
            // Unused reservations are deliberately not reassigned in this prototype.
            var admission = new Dictionary<string, HashSet<int>>();
            if (Config.TrafficPolicy == MagnateTrafficPolicy.PriorityAdmission)
                foreach (string id in trueJams)
                {
                    var candidates = _trucks.Where(t => steps[t.Id].Contains(id))
                        .OrderBy(t => _order.IndexOf(t.Owner)).ThenBy(t => t.Id);
                    var admitted = oversizedRoads.TryGetValue(id, out int exclusive)
                        ? candidates.Where(t => t.Id == exclusive)
                        : candidates.Take(Math.Max(0, report.Capacities[id]));
                    admission[id] = new HashSet<int>(admitted.Select(t => t.Id));
                }

            // 4. Движение.
            foreach (var truck in _trucks)
            {
                var cargoAtStart = GetCargo(truck.Cargo);
                var move = new TruckMove { Truck = truck.Id, Company = truck.Owner, From = truck.Location, CargoKind = cargoAtStart?.Kind };
                if (_trackReports)
                {
                    move.CrossedRoads = new List<string>();
                    if (pickups.TryGetValue(truck.Id, out var pickup))
                    {
                        move.MissedPickup = cargoAtStart == null;
                        move.Replacement = cargoAtStart != null && pickup.cargo != cargoAtStart.Id;
                        move.HubPaid = pickup.fee;
                    }
                }
                move.Stops.Add(truck.Location);
                var owner = _players[truck.Owner];
                if (held.Contains(truck.Id))
                {
                    move.Reason = StopReason.Customs;
                    move.StoppedBefore = truck.Route.FirstOrDefault();
                    move.Note = "таможня: не хватило влияния";
                }
                foreach (var id in steps[truck.Id])
                {
                    var road = Map.GetRoad(id);
                    bool blockedByOversized = oversizedRoads.TryGetValue(id, out var big) && big != truck.Id;
                    bool blockedByCapacity = trueJams.Contains(id) &&
                        (!admission.TryGetValue(id, out var allowed) || !allowed.Contains(truck.Id));
                    if (blockedByCapacity || blockedByOversized)
                    {
                        move.StoppedBefore = id;
                        move.Reason = blockedByCapacity ? StopReason.Jam : StopReason.Oversized;
                        owner.Score -= Config.JamPenalty;
                        owner.Jams++;
                        AddReputation(owner, -1);
                        move.Points -= Config.JamPenalty;
                        var fragile = GetCargo(truck.Cargo);
                        if (fragile != null && fragile.Kind == CargoKind.Fragile)
                        {
                            fragile.Value = Math.Max(1, fragile.Value - Config.FragileJamPenalty);
                            move.Note = $"хрупкий груз пострадал в пробке: −{Config.FragileJamPenalty}";
                        }
                        report.Jams.Add(id);
                        break;
                    }
                    string next = road.A == truck.Location ? road.B : road.A;
                    var roadOwner = Board.GetRoadOwner(id);
                    if (roadOwner.HasValue && roadOwner.Value != truck.Owner && roadOwner.Value != PublicOwner)
                    {
                        owner.Score -= Config.TollPerRoad;
                        owner.TollOut += Config.TollPerRoad;
                        _players[roadOwner.Value].Score += Config.TollPerRoad;
                        _players[roadOwner.Value].TollIn += Config.TollPerRoad;
                        move.Points -= Config.TollPerRoad;
                    }
                    truck.Location = next;
                    report.Traversals[id] = (report.Traversals.TryGetValue(id, out var crossed) ? crossed : 0) + 1;
                    truck.Route.RemoveAt(0);
                    move.Stops.Add(next);
                    move.CrossedRoads?.Add(id);

                    var cargo = GetCargo(truck.Cargo);
                    if (cargo != null && cargo.Kind == CargoKind.Hazard && !cargo.BribePaid && Map.DistrictOf(next) == Config.BribeDistrict)
                    {
                        if (owner.Influence >= Config.HazardBribe)
                        {
                            owner.Influence -= Config.HazardBribe;
                            cargo.BribePaid = true;
                            move.Note = $"взятка {Config.HazardBribe} влияния за опасный груз";
                        }
                        else
                        {
                            LoseCargo(truck, cargo, owner, Config.ConfiscationPenalty);
                            owner.Confiscated++;
                            move.Confiscated = true;
                            move.Points -= Config.ConfiscationPenalty;
                            move.Note = "опасный груз конфискован в Центре";
                            report.Messages.Add($"{owner.Name}: опасный груз конфискован — не хватило влияния на взятку.");
                            break;
                        }
                    }
                    if (cargo != null && truck.Cargo != null && next == cargo.To)
                    {
                        Deliver(truck, cargo, owner, move, report);
                        break;
                    }
                }
                // Ценный груз без охраны: риск кражи за каждый раунд в пути.
                var valuable = GetCargo(truck.Cargo);
                if (valuable != null && valuable.Kind == CargoKind.Valuable && !valuable.Escorted && CheckpointRandomDouble() < Config.TheftChance)
                {
                    LoseCargo(truck, valuable, owner, Config.TheftPenalty);
                    owner.Thefts++;
                    move.Stolen = true;
                    move.Points -= Config.TheftPenalty;
                    move.Note = "ценный груз украли — не было охраны";
                    report.Messages.Add($"{owner.Name}: ценный груз украли в пути (−{Config.TheftPenalty}).");
                }
                if (truck.Route.Count == 0 && truck.Cargo == null) truck.Target = null;
                report.Moves.Add(move);
            }
            _trucks.AddRange(_bonusTrucks);
            _bonusTrucks.Clear();
            foreach (var id in report.Jams)
            {
                var road = Map.GetRoad(id);
                report.Messages.Add(trueJams.Contains(id)
                    ? $"Пробка: {Map.LocationName(road.A)} — {Map.LocationName(road.B)} ({report.Traffic[id]} фур при пропускной {Capacity(road)})."
                    : $"Крупногабарит перекрыл {Map.LocationName(road.A)} — {Map.LocationName(road.B)}.");
            }

            _lastTraffic.Clear();
            foreach (var pair in report.Traffic) _lastTraffic[pair.Key] = pair.Value;
            Board.LogisticsSetTraffic(report.Traffic, report.Jams);
            if (_trackReports)
            {
                foreach (var company in report.Companies) company.Complete(_players[company.Company]);
                _reports.Add(report);
            }
            LastReport = report;
            foreach (var message in report.Messages) Emit(message);

            StartNextRound();
        }

        /// <summary>Конец раунда: старые грузы уходят, затем конец партии или новый раунд (очки, грузы, заказы, события).</summary>
        void StartNextRound()
        {
            foreach (var cargo in _cargo.Values.Where(c => c.Truck < 0 && Round - c.SpawnRound >= Config.CargoLifetime).ToList())
                _cargo.Remove(cargo.Id);
            if (Round >= TotalRounds)
            {
                ProductionOutputsDiscarded += _pendingProduction.Count;
                _pendingProduction.Clear();
                Phase = MagnatePhase.GameOver;
                Board.LogisticsSetPhase(GamePhase.GameOver);
                var winner = _players.OrderByDescending(p => p.Score).First();
                Emit($"Партия окончена. Победил {winner.Name}: {winner.Score} очков.");
                Changed();
                return;
            }
            Round++;
            UpdateDistrictDemand();
            ReleaseProductionOutputs();
            foreach (var player in _players)
            {
                player.BuildPoints = Math.Min(Config.MaxBuildPoints, player.BuildPoints + Config.BuildPointsPerRound);
                player.Influence += Config.InfluencePerRound;
            }
            SpawnCargo();
            RefillContracts();
            RollEvents();
            _startPlayer = (_startPlayer + 1) % _players.Count;
            _turnInRound = 0;
            ArrangeOrder();
            CurrentPlayerIndex = _order[0];
            Phase = MagnatePhase.Build;
            UpdateClock();
            Emit($"Раунд {Round}.");
            if (Config.CatchUpOrder && _players.Count > 1)
                Emit("Очерёдность: " + string.Join(" → ", _order.Select(i => _players[i].Name)) + " (первыми ходят и грузятся отстающие).");
            GrantTrailingBonus();
            Changed();
        }

        /// <summary>
        /// Очерёдность раунда. С CatchUpOrder — по счёту от меньшего к большему (равные — по кругу, как раньше),
        /// иначе — просто по кругу. Первый ходит раньше и раньше грузится, если на груз метят двое.
        /// </summary>
        void ArrangeOrder()
        {
            int n = _players.Count;
            var rotation = Enumerable.Range(0, n).Select(i => (_startPlayer + i) % n).ToList();
            _order.Clear();
            _order.AddRange(Config.CatchUpOrder
                ? rotation.OrderBy(i => _players[i].Score).ThenBy(i => rotation.IndexOf(i))
                : (IEnumerable<int>)rotation);
        }

        /// <summary>Субсидия мэрии отстающим: компаниям с наименьшим счётом (если он меньше, чем у лидера) — очки стройки.</summary>
        void GrantTrailingBonus()
        {
            if (Config.TrailingBuildBonus <= 0 || _players.Count < 2) return;
            int min = _players.Min(p => p.Score), max = _players.Max(p => p.Score);
            if (min >= max) return;
            foreach (var player in _players.Where(p => p.Score == min))
            {
                player.BuildPoints = Math.Min(Config.MaxBuildPoints + Config.TrailingBuildBonus, player.BuildPoints + Config.TrailingBuildBonus);
                Emit($"Субсидия мэрии: {player.Name} отстаёт и получает +{Config.TrailingBuildBonus} очко стройки.");
            }
        }

        /// <summary>Погрузить груз в фуру: плата владельцу хаба, охрана ценного груза.</summary>
        void Load(Truck truck, Cargo cargo, MagnatePlayer owner)
        {
            cargo.Truck = truck.Id;
            truck.Cargo = cargo.Id;
            var hub = HubAt(truck.Location);
            if (hub != null && hub.Owner >= 0 && hub.Owner != truck.Owner)
            {
                owner.Score -= Config.HubFee;
                _players[hub.Owner].Score += Config.HubFee;
                _players[hub.Owner].HubFees += Config.HubFee;
            }
            if (cargo.Kind == CargoKind.Valuable && owner.Influence >= Config.EscortCost)
            {
                owner.Influence -= Config.EscortCost;
                cargo.Escorted = true;
            }
        }

        /// <summary>
        /// Запасной груз для фуры, у которой отобрали намеченный: на её хабе, никем не намеченный, доезжает
        /// (опасный — только если хватит влияния на взятку или Центр объезжается). Самый выгодный за раунд пути.
        /// </summary>
        Cargo SpareCargo(Truck truck, out List<string> route)
        {
            route = null;
            Cargo best = null;
            double bestScore = double.MinValue;
            var owner = _players[truck.Owner];
            foreach (var cargo in WaitingAt(truck.Location).ToList())
            {
                if (_trucks.Any(t => t.PlannedCargo == cargo.Id)) continue;
                var path = FindRoute(truck.Owner, truck.Location, cargo.To, cargo.Kind);
                if (path == null) continue;
                if (cargo.Kind == CargoKind.Hazard && owner.Influence < Config.HazardBribe && RouteEntersBribeZone(truck.Location, path)) continue;
                int rounds = RouteRounds(path, cargo.Kind, truck.Owner);
                double score = ValueIfDelivered(cargo, rounds, truck.Owner) / (double)rounds;
                if (score > bestScore) { bestScore = score; best = cargo; route = path; }
            }
            return best;
        }

        void Deliver(Truck truck, Cargo cargo, MagnatePlayer owner, TruckMove move, RoundReport report)
        {
            int points = ValueIfDelivered(cargo, 1, owner.Index);
            bool onTime = cargo.Kind != CargoKind.Perishable || Round - cargo.SpawnRound <= cargo.Norm;
            owner.Score += points;
            owner.Delivered++;
            RecordDistrictDelivery(cargo.To);
            if (cargo.Kind == CargoKind.Perishable && onTime) owner.PerishableOnTime++;
            if (cargo.Kind == CargoKind.Hazard)
            {
                owner.Influence += 1;
                // Награда за опасный груз — новая фура там, где груз сдан (до предела парка).
                int fleet = _trucks.Count(t => t.Owner == owner.Index) + _bonusTrucks.Count(t => t.Owner == owner.Index);
                if (fleet < Config.MaxTrucksPerPlayer)
                {
                    _bonusTrucks.Add(new Truck { Id = _trucks.Count + _bonusTrucks.Count, Owner = owner.Index, Location = truck.Location });
                    report.Messages.Add($"{owner.Name} получает новую фуру за опасный груз ({fleet + 1} из {Config.MaxTrucksPerPlayer}).");
                }
            }
            AddReputation(owner, onTime ? 3 : 0);
            move.Delivered = cargo.Id;
            move.DeliveryPoints = points;
            move.Late = !onTime;
            move.Points += points;
            report.Messages.Add($"{owner.Name} доставил {KindTitle(cargo.Kind).ToLowerInvariant()} в «{Map.LocationName(cargo.To)}»: +{points}.");
            foreach (var contract in _contracts.Where(c => c.OpenFor(owner.Index) && (!c.Kind.HasValue || c.Kind == cargo.Kind)))
            {
                contract.Progress[owner.Index]++;
                if (contract.Progress[owner.Index] < contract.Needed) continue;
                if (contract.Winner < 0)
                {
                    contract.Winner = owner.Index;
                    owner.Score += contract.RewardPoints;
                    move.OrderPoints += contract.RewardPoints;
                    owner.Influence += contract.RewardInfluence;
                    owner.ContractsWon++;
                    AddReputation(owner, LogisticsContract.FirstReputation);
                    report.Messages.Add($"{owner.Name} выполнил заказ мэрии «{contract.Title}»: +{contract.RewardPoints} очков и +{contract.RewardInfluence} влияния. " +
                                        "Второму — половина награды.");
                }
                else
                {
                    // Второе место — половина награды, после этого заказ закрыт.
                    contract.Second = owner.Index;
                    owner.Score += contract.SecondPoints;
                    move.OrderPoints += contract.SecondPoints;
                    owner.Influence += contract.SecondInfluence;
                    AddReputation(owner, LogisticsContract.SecondReputation);
                    report.Messages.Add($"{owner.Name} вторым выполнил заказ мэрии «{contract.Title}»: +{contract.SecondPoints} очков" +
                                        (contract.SecondInfluence > 0 ? $" и +{contract.SecondInfluence} влияния." : "."));
                }
            }
            if (Config.ProductionChains)
            {
                if (cargo.ProductionLeg == 1)
                {
                    ProductionInputsDelivered++;
                    // Output appears at the processing hub no earlier than the next round.
                    var outputKind = Config.SpecializedProduction ? cargo.ProductionOutputKind : CargoKind.Fragile;
                    int speed = SpeedOf(outputKind);
                    _pendingProduction.Add(new Cargo
                    {
                        Kind = outputKind, From = cargo.To, To = cargo.FinalDestination,
                        ProductionLeg = 2, ProductionId = cargo.ProductionId, ProductionReadyRound = Round + 1,
                        Value = Math.Max(1, (int)Math.Round(BaseCargoValue(outputKind, cargo.FinalDistance) * Config.RewardMultiplier)),
                        Norm = (cargo.FinalDistance + speed - 1) / speed + 2
                    });
                }
                else if (cargo.ProductionLeg == 2)
                {
                    ProductionCompleted++;
                    _productionCompletedByKind[(int)cargo.Kind]++;
                }
            }
            _cargo.Remove(cargo.Id);
            truck.Cargo = null;
            truck.Route.Clear();
            truck.Target = null;
        }

        void LoseCargo(Truck truck, Cargo cargo, MagnatePlayer owner, int penalty)
        {
            _cargo.Remove(cargo.Id);
            truck.Cargo = null;
            truck.Route.Clear();
            truck.Target = null;
            owner.Score -= penalty;
            AddReputation(owner, -4);
        }

        // ================================================================== Грузы

        void SpawnCargo()
        {
            foreach (var hub in City.Hubs)
            {
                if (WaitingAt(hub.LocationId).Count() >= 1 + hub.Level) continue;
                if (CheckpointRandomDouble() > Config.SpawnChance + 0.08 * (hub.Level - 1)) continue;
                var kind = RollKind(hub.Kind);
                var destination = PickDestination(hub.LocationId, out int distance);
                if (destination == null) continue;
                string finalDestination = null;
                int finalDistance = 0;
                CargoKind outputKind = CargoKind.Fragile;
                // Deterministic opt-in substitution; no new random draws in the legacy mode.
                if (Config.ProductionChains && kind == CargoKind.Regular && (_cargoCounter + 1) % 3 == 0)
                {
                    var fromDistances = AllDistances(hub.LocationId);
                    var toDistances = AllDistances(destination);
                    var processor = City.Hubs
                        .Where(h => h.LocationId != hub.LocationId &&
                            fromDistances.TryGetValue(h.LocationId, out int first) && first >= 5 &&
                            toDistances.TryGetValue(h.LocationId, out int last) && last >= 5)
                        .OrderBy(h => fromDistances[h.LocationId] + toDistances[h.LocationId])
                        .ThenBy(h => h.LocationId, StringComparer.Ordinal).FirstOrDefault();
                    if (processor != null)
                    {
                        finalDestination = destination;
                        finalDistance = toDistances[processor.LocationId];
                        destination = processor.LocationId;
                        distance = fromDistances[destination];
                        if (Config.SpecializedProduction) outputKind = ProcessorOutput(processor.Kind);
                    }
                }
                int value = BaseCargoValue(kind, distance);
                value = (int)Math.Round((value + (hub.Level - 1) / 2) * Config.RewardMultiplier);
                int speed = SpeedOf(kind);
                var cargo = new Cargo
                {
                    Id = "k" + (++_cargoCounter), Kind = kind, From = hub.LocationId, To = destination, SpawnRound = Round,
                    Value = Math.Max(1, value),
                    Norm = (distance + speed - 1) / speed + 2
                };
                if (finalDestination != null)
                {
                    cargo.ProductionLeg = 1;
                    cargo.ProductionId = cargo.Id;
                    cargo.FinalDestination = finalDestination;
                    cargo.FinalDistance = finalDistance;
                    cargo.ProductionOutputKind = outputKind;
                    ProductionStarted++;
                }
                _cargo[cargo.Id] = cargo;
            }
        }

        void ReleaseProductionOutputs()
        {
            // Keep FIFO order across rounds; try the initial release plus at most two
            // subsequent rounds. Pending output consumes no waiting-cargo slot.
            var deferred = new List<Cargo>();
            foreach (var output in _pendingProduction)
            {
                var hub = HubAt(output.From);
                if (hub == null || Round > output.ProductionReadyRound + MagnateConfig.ProductionWaitRounds)
                {
                    ProductionOutputsDiscarded++;
                    continue;
                }
                if (WaitingAt(output.From).Count() >= 1 + hub.Level)
                {
                    if (Config.ProductionBacklog && Round < output.ProductionReadyRound + MagnateConfig.ProductionWaitRounds)
                    {
                        if (Round == output.ProductionReadyRound) ProductionOutputsDeferred++;
                        deferred.Add(output);
                    }
                    else ProductionOutputsDiscarded++;
                    continue;
                }
                output.Id = "k" + (++_cargoCounter);
                output.SpawnRound = Round;
                _cargo.Add(output.Id, output);
                ProductionOutputsReleased++;
                _productionReleasedByKind[(int)output.Kind]++;
            }
            _pendingProduction.Clear();
            _pendingProduction.AddRange(deferred);
        }

        // Recipe follows the processor, not the originating hub. The result is
        // frozen on the input cargo so delayed release does not change it.
        public static CargoKind ProcessorOutput(HubKind hub)
        {
            switch (hub)
            {
                case HubKind.Airport: return CargoKind.Perishable;
                case HubKind.Port: return CargoKind.Heavy;
                case HubKind.Station: return CargoKind.Fragile;
                default: throw new ArgumentOutOfRangeException(nameof(hub));
            }
        }

        static int BaseCargoValue(CargoKind kind, int distance)
        {
            switch (kind)
            {
                case CargoKind.Perishable: return 4 + (distance + 1) / 2;
                case CargoKind.Regular: return 2 + (distance + 2) / 3;
                case CargoKind.Valuable: return 5 + (distance + 1) / 2;
                case CargoKind.Oversized: return 5 + (int)Math.Ceiling(distance / 2.0);
                case CargoKind.Fragile: return 4 + (distance + 2) / 3;
                default: return 3 + (int)Math.Ceiling(distance / 2.5);
            }
        }

        void RecordDistrictDelivery(string destination)
        {
            if (!Config.DynamicCityDemand || HubAt(destination) != null) return;
            string district = Map.DistrictOf(destination);
            if (string.IsNullOrEmpty(district)) return;
            if (DistrictDemandLevel(district) > 0) DeliveriesToDevelopedDistricts++;
            _districtDeliveries[district] = (_districtDeliveries.TryGetValue(district, out int count) ? count : 0) + 1;
        }

        void UpdateDistrictDemand()
        {
            if (!Config.DynamicCityDemand) return;
            foreach (var pair in _districtDeliveries)
            {
                int level = Math.Min(MagnateConfig.MaxDistrictDemandLevel, pair.Value / MagnateConfig.DistrictDeliveriesPerLevel);
                if (level > 0) _districtDemand[pair.Key] = level;
            }
        }

        // Every eligible location remains selectable. Growth only changes its
        // relative weight, not the number of cargo slots, rewards or topology.
        public int DestinationDemandWeight(string locationId) =>
            Config.DynamicCityDemand ? 1 + DistrictDemandLevel(Map.DistrictOf(locationId)) : 1;

        CargoKind RollKind(HubKind hub)
        {
            double r = CheckpointRandomDouble();
            switch (hub)
            {
                case HubKind.Airport:
                    return r < 0.32 ? CargoKind.Perishable : r < 0.55 ? CargoKind.Regular : r < 0.72 ? CargoKind.Valuable
                        : r < 0.86 ? CargoKind.Fragile : CargoKind.Hazard;
                case HubKind.Port:
                    return r < 0.3 ? CargoKind.Heavy : r < 0.48 ? CargoKind.Oversized : r < 0.66 ? CargoKind.Hazard
                        : r < 0.84 ? CargoKind.Regular : CargoKind.Fragile;
                default:
                    return r < 0.32 ? CargoKind.Regular : r < 0.5 ? CargoKind.Heavy : r < 0.64 ? CargoKind.Perishable
                        : r < 0.76 ? CargoKind.Fragile : r < 0.86 ? CargoKind.Valuable : r < 0.94 ? CargoKind.Oversized : CargoKind.Hazard;
            }
        }

        /// <summary>Получатель: не хаб, не ближе 5 участков по всем дорогам карты (построены они или нет).</summary>
        string PickDestination(string from, out int distance)
        {
            var all = AllDistances(from);
            var hubs = new HashSet<string>(City.Hubs.Select(h => h.LocationId));
            var options = all.Where(p => p.Value >= 5 && !hubs.Contains(p.Key)).ToList();
            distance = 0;
            if (options.Count == 0) return null;
            if (!Config.DynamicCityDemand)
            {
                var pick = options[CheckpointRandomNext(options.Count)];
                distance = pick.Value;
                return pick.Key;
            }
            int draw = CheckpointRandomNext(options.Sum(p => DestinationDemandWeight(p.Key)));
            foreach (var option in options)
            {
                draw -= DestinationDemandWeight(option.Key);
                if (draw < 0)
                {
                    distance = option.Value;
                    return option.Key;
                }
            }
            throw new InvalidOperationException("Weighted destination selection failed.");
        }

        Dictionary<string, int> AllDistances(string from)
        {
            var distance = new Dictionary<string, int> { [from] = 0 };
            var open = new SortedSet<(int, string)> { (0, from) };
            while (open.Count > 0)
            {
                var (du, u) = open.Min;
                open.Remove(open.Min);
                foreach (var road in Map.RoadsAt(u))
                {
                    string v = road.A == u ? road.B : road.A;
                    int nd = du + road.Length;
                    if (distance.TryGetValue(v, out var old) && nd >= old) continue;
                    if (distance.ContainsKey(v)) open.Remove((old, v));
                    distance[v] = nd;
                    open.Add((nd, v));
                }
            }
            return distance;
        }

        // ================================================================== Заказы мэрии

        void RefillContracts()
        {
            // Выполненный заказ ждёт второго до конца срока; невыполненный по сроку — снимается.
            foreach (var contract in _contracts.Where(c => c.Second < 0 && Round > c.EndRound).ToList())
            {
                _contracts.Remove(contract);
                Emit(contract.Winner < 0 ? $"Заказ мэрии «{contract.Title}» никто не выполнил." : $"Заказ мэрии «{contract.Title}» закрыт: второго не нашлось.");
            }
            _contracts.RemoveAll(c => c.Second >= 0);
            var kinds = new CargoKind?[] { null, CargoKind.Perishable, CargoKind.Heavy, CargoKind.Fragile, CargoKind.Valuable, CargoKind.Hazard, CargoKind.Oversized };
            while (_contracts.Count(c => c.Winner < 0) < Config.ActiveContracts && Round <= TotalRounds - 3)
            {
                CargoKind? kind = kinds[CheckpointRandomNext(kinds.Length)];
                for (int attempt = 0; attempt < 10 && _contracts.Any(c => c.Kind == kind); attempt++) kind = kinds[CheckpointRandomNext(kinds.Length)];
                int needed = kind.HasValue ? 2 : 3;
                var contract = new LogisticsContract
                {
                    Id = "m" + (++_contractCounter), Kind = kind, Needed = needed, StartRound = Round, EndRound = Round + 5,
                    RewardPoints = (int)Math.Round((kind.HasValue ? 7 : 6) * Config.RewardMultiplier), RewardInfluence = 2,
                    Progress = new int[_players.Count], Title = ContractTitle(kind, needed)
                };
                _contracts.Add(contract);
                Emit($"Новый заказ мэрии: «{contract.Title}» до конца раунда {contract.EndRound}.");
            }
        }

        static string ContractTitle(CargoKind? kind, int needed)
        {
            switch (kind)
            {
                case CargoKind.Perishable: return $"Свежие продукты: {needed} скоропорта";
                case CargoKind.Heavy: return $"Стройка века: {needed} тяжеловеса";
                case CargoKind.Fragile: return $"Музейные экспонаты: {needed} хрупких груза";
                case CargoKind.Valuable: return $"Казначейство: {needed} ценных груза";
                case CargoKind.Hazard: return $"Химзавод: {needed} опасных груза";
                case CargoKind.Oversized: return $"Новый мост: {needed} крупногабарита";
                default: return $"Снабжение города: {needed} любых груза";
            }
        }

        // ================================================================== События

        void RollEvents()
        {
            _events.RemoveAll(e => e.EndRound < Round);
            if (_events.Count == 0 && CheckpointRandomDouble() < Config.EventChance)
            {
                var kind = (LogisticsEventKind)CheckpointRandomNext(Enum.GetValues(typeof(LogisticsEventKind)).Length);
                var e = new LogisticsEvent { Kind = kind, StartRound = Round, EndRound = Round };
                var built = Map.Roads.Where(r => IsBuilt(r.Id)).ToList();
                bool ok = true;
                switch (kind)
                {
                    case LogisticsEventKind.Accident:
                    {
                        var busy = built.OrderByDescending(r => LastTraffic(r.Id) + CheckpointRandomDouble()).Take(5).ToList();
                        if (busy.Count == 0) { ok = false; break; }
                        e.Road = busy[CheckpointRandomNext(busy.Count)].Id;
                        e.Title = "ДТП";
                        e.Description = $"Фура сломалась на дороге {RoadName(e.Road)}: дорога закрыта на этот раунд — фуры объезжают.";
                        break;
                    }
                    case LogisticsEventKind.RoadRepair:
                        if (built.Count == 0) { ok = false; break; }
                        e.Road = built[CheckpointRandomNext(built.Count)].Id;
                        e.EndRound = Round + 1;
                        e.Title = "Ремонт дороги";
                        e.Description = $"Дорога {RoadName(e.Road)} закрыта на ремонт на 2 раунда.";
                        break;
                    case LogisticsEventKind.FuelShortage:
                        e.Title = "Нехватка топлива";
                        e.Description = "Все фуры проезжают на 2 участка меньше в этот раунд.";
                        break;
                    case LogisticsEventKind.CustomsCheck:
                        e.Title = "Таможенная проверка";
                        e.Description = $"Опасные и ценные грузы в пути платят {Config.CustomsBribe} влияния — иначе стоят раунд.";
                        break;
                    case LogisticsEventKind.Storm:
                        e.Title = "Штормовое предупреждение";
                        e.Description = "Мосты пропускают на одну фуру меньше, тяжеловесы и крупногабарит по мостам не едут.";
                        break;
                    default:
                        e.Title = "Фестиваль";
                        e.Description = "Улицы Центра перекрыты на этот раунд.";
                        break;
                }
                if (ok)
                {
                    _events.Add(e);
                    Emit($"Событие: {e.Title}. {e.Description}");
                }
            }
            _closed.Clear();
            foreach (var e in _events)
            {
                if (e.Road != null) _closed.Add(e.Road);
                if (e.Kind == LogisticsEventKind.Festival)
                    foreach (var road in Map.Roads)
                        if (Map.DistrictOf(road.A) == Config.BribeDistrict && Map.DistrictOf(road.B) == Config.BribeDistrict) _closed.Add(road.Id);
            }
            // Маршруты через закрытые дороги — пересчитать (объезд), а если объезда нет — фура стоит.
            foreach (var truck in _trucks.Where(t => t.Target != null && t.Route.Any(IsClosed)))
                truck.Route = FindRoute(truck.Owner, truck.Location, truck.Target, KindOf(truck)) ?? new List<string>();
        }

        string RoadName(string roadId)
        {
            var road = Map.GetRoad(roadId);
            return $"{Map.LocationName(road.A)} — {Map.LocationName(road.B)}";
        }

        public static string KindTitle(CargoKind kind)
        {
            switch (kind)
            {
                case CargoKind.Perishable: return "Скоропорт";
                case CargoKind.Heavy: return "Тяжеловес";
                case CargoKind.Hazard: return "Опасный груз";
                case CargoKind.Fragile: return "Хрупкий груз";
                case CargoKind.Valuable: return "Ценный груз";
                case CargoKind.Oversized: return "Крупногабарит";
                default: return "Обычный груз";
            }
        }

        public static string KindRule(CargoKind kind, MagnateConfig config)
        {
            switch (kind)
            {
                case CargoKind.Perishable: return $"Едет быстрее (+1 участок), но за каждый раунд сверх нормы −{config.PerishableLatePenalty}.";
                case CargoKind.Heavy: return "Только широкие дороги: бетон, мосты, магистрали; едет медленнее (−1).";
                case CargoKind.Hazard: return $"Въезд в Центр — взятка {config.HazardBribe} влияния, иначе конфискация (−{config.ConfiscationPenalty}). За доставку — новая фура (до {config.MaxTrucksPerPlayer}).";
                case CargoKind.Fragile: return $"Каждая пробка на пути — груз дешевеет на {config.FragileJamPenalty}.";
                case CargoKind.Valuable: return $"Охрана — {config.EscortCost} влияния при погрузке (берётся сама, если хватает); без охраны каждый раунд риск кражи.";
                case CargoKind.Oversized: return "Только широкие дороги, медленно; на его дороге другие фуры в этот раунд стоят.";
                default: return "Без особых условий.";
            }
        }

        // ================================================================== Служебное

        /// <summary>Часы на карте: утро в начале партии, вечер к последним раундам (через запас участков доски).</summary>
        void UpdateClock()
        {
            int start = Board.Config.RoadPiecesFor(_players.Count);
            int finish = Board.Config.FinalWarningPieces;
            int pieces = start - (int)Math.Round((start - finish) * (Round - 1) / (double)Math.Max(1, TotalRounds - 1));
            foreach (var player in Board.Players) player.RoadPieces = Math.Max(0, pieces);
        }

        void Emit(string message) => Log?.Invoke(message);
        void Changed() => StateChanged?.Invoke();
    }
}
