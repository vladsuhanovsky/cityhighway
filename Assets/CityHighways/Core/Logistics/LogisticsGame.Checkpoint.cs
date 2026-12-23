using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace CityHighways.Core
{
    public enum MagnateCommandKind { BuildRoad = 1, UpgradeHub = 2, FinishBuild = 3, PlanTruck = 4, ClearTruck = 5, FinishPlanning = 6 }

    [Serializable]
    public sealed class MagnatePlannedTraffic
    {
        public string road;
        public int count;
    }

    [Serializable]
    public sealed class MagnateRecordedCommand
    {
        public MagnateCommandKind kind;
        public int round, seat, truck;
        public MagnatePhase phase;
        public string id, target;
        public MagnatePlannedTraffic[] planned;
        internal MagnateRecordedCommand Copy() => new MagnateRecordedCommand
        {
            kind = kind, round = round, seat = seat, truck = truck, phase = phase, id = id, target = target,
            planned = planned.Select(p => new MagnatePlannedTraffic { road = p.road, count = p.count }).ToArray()
        };
    }

    // In-memory versioned replay envelope. Not a public disk format yet.
    [Serializable]
    public sealed class MagnateCommandCheckpoint
    {
        public const int CurrentVersion = 1, MaxCommands = 8192;
        public int version, mapSeed, simulationSeed;
        public string runId, initialFingerprint, finalFingerprint;
        public string[] names;
        public bool[] bots;
        public MagnateConfig config;
        public MagnateRecordedCommand[] commands;
    }

    public sealed partial class LogisticsGame
    {
        MagnateCommandCheckpoint _checkpointStart;
        List<MagnateRecordedCommand> _checkpointCommands;
        bool _checkpointOverflow;
        long _randomCalls;

        int CheckpointRandomNext(int max) { _randomCalls++; return _rng.Next(max); }
        double CheckpointRandomDouble() { _randomCalls++; return _rng.NextDouble(); }

        void BeginCheckpointRecording(int seed)
        {
            _checkpointCommands = new List<MagnateRecordedCommand>();
            _checkpointStart = new MagnateCommandCheckpoint
            {
                version = MagnateCommandCheckpoint.CurrentVersion, mapSeed = City.Seed, simulationSeed = seed,
                runId = ReportRunId, names = Players.Select(p => p.Name).ToArray(),
                bots = Players.Select(p => p.IsBot).ToArray(), config = Config.CheckpointCopy(),
                initialFingerprint = CheckpointFingerprint()
            };
        }

        void RecordCheckpointCommand(MagnateCommandKind kind, string id = null, int truckId = -1,
            string target = null, IDictionary<string, int> planned = null)
        {
            if (_checkpointCommands == null || _checkpointOverflow) return;
            if (_checkpointCommands.Count >= MagnateCommandCheckpoint.MaxCommands)
            {
                _checkpointOverflow = true;
                return;
            }
            _checkpointCommands.Add(new MagnateRecordedCommand
            {
                kind = kind, round = Round, seat = CurrentPlayerIndex, phase = Phase, truck = truckId,
                id = id ?? "", target = target ?? "",
                planned = planned == null ? Array.Empty<MagnatePlannedTraffic>() :
                    planned.OrderBy(p => p.Key, StringComparer.Ordinal)
                        .Select(p => new MagnatePlannedTraffic { road = p.Key, count = p.Value }).ToArray()
            });
        }

        // Capture at a stable boundary, after a command has returned. All returned
        // arrays and mutable config are independent from live gameplay.
        public MagnateCommandCheckpoint CaptureCommandCheckpoint()
        {
            if (_checkpointStart == null || _checkpointOverflow)
                throw new InvalidOperationException("Command checkpoint recording is unavailable or exceeded its limit.");
            return new MagnateCommandCheckpoint
            {
                version = _checkpointStart.version, mapSeed = _checkpointStart.mapSeed,
                simulationSeed = _checkpointStart.simulationSeed, runId = _checkpointStart.runId,
                names = (string[])_checkpointStart.names.Clone(), bots = (bool[])_checkpointStart.bots.Clone(),
                config = _checkpointStart.config.CheckpointCopy(), initialFingerprint = _checkpointStart.initialFingerprint,
                finalFingerprint = CheckpointFingerprint(), commands = _checkpointCommands.Select(c => c.Copy()).ToArray()
            };
        }

        // Restore into a fresh isolated game. No live object or storage is changed on failure.
        // This is a same-rules/same-runtime prototype, not a backwards-compatible disk loader.
        public static LogisticsGame RestoreCommandCheckpoint(MagnateCommandCheckpoint data)
        {
            ValidateCheckpoint(data);
            GeneratedCity city;
            try { city = CityGenerator.Generate(data.mapSeed); }
            catch (InvalidOperationException ex) { throw new InvalidDataException("Recorded city cannot be generated.", ex); }
            if (city.Seed != data.mapSeed)
                throw new InvalidDataException("Generated city seed changed.");
            // The validated original ID is assigned at construction, before recording
            // the initial checkpoint. There is no setter or post-construction reassignment.
            var game = new LogisticsGame(city, data.names, data.bots, data.simulationSeed,
                data.config.CheckpointCopy(), true, data.runId);
            if (!string.Equals(game._checkpointStart.initialFingerprint, data.initialFingerprint, StringComparison.Ordinal))
                throw new InvalidDataException("Initial state or map changed.");
            foreach (var command in data.commands)
            {
                if (game.Round != command.round || game.Phase != command.phase || game.CurrentPlayerIndex != command.seat)
                    throw new InvalidDataException("Command boundary mismatch.");
                int before = game._checkpointCommands.Count;
                string error = null;
                switch (command.kind)
                {
                    case MagnateCommandKind.BuildRoad:
                        error = game.BuildOrUpgrade(command.id); break;
                    case MagnateCommandKind.UpgradeHub:
                        error = game.UpgradeHub(command.id); break;
                    case MagnateCommandKind.FinishBuild:
                        game.FinishBuild(); break;
                    case MagnateCommandKind.FinishPlanning:
                        game.FinishPlanning(); break;
                    case MagnateCommandKind.ClearTruck:
                        game.ClearTruck(command.truck); break;
                    case MagnateCommandKind.PlanTruck:
                        var planned = new Dictionary<string, int>(StringComparer.Ordinal);
                        foreach (var item in command.planned)
                        {
                            if (game.Map.GetRoad(item.road) == null || planned.ContainsKey(item.road))
                                throw new InvalidDataException("Invalid planned traffic road.");
                            planned.Add(item.road, item.count);
                        }
                        if (!string.IsNullOrEmpty(command.target) && game.Map.GetLocation(command.target) == null)
                            throw new InvalidDataException("Invalid recorded destination.");
                        error = game.PlanTruck(command.truck, EmptyToNull(command.id), EmptyToNull(command.target), planned);
                        break;
                }
                if (error != null || game._checkpointCommands.Count != before + 1)
                    throw new InvalidDataException("Recorded command rejected.");
            }
            if (!string.Equals(game.CheckpointFingerprint(), data.finalFingerprint, StringComparison.Ordinal))
                throw new InvalidDataException("Restored state differs from checkpoint.");
            return game;
        }

        static string EmptyToNull(string value) => string.IsNullOrEmpty(value) ? null : value;

        static void ValidateCheckpoint(MagnateCommandCheckpoint data)
        {
            if (data == null || data.version != MagnateCommandCheckpoint.CurrentVersion)
                throw new InvalidDataException("Unsupported checkpoint version.");
            if (!MagnateRunIdentity.IsValid(data.runId) || !IsFingerprint(data.initialFingerprint) || !IsFingerprint(data.finalFingerprint) ||
                data.names == null || data.bots == null || data.names.Length < 2 || data.names.Length > 5 ||
                data.bots.Length != data.names.Length || data.names.Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 128) ||
                data.commands == null || data.commands.Length > MagnateCommandCheckpoint.MaxCommands)
                throw new InvalidDataException("Malformed checkpoint header.");
            // Limit this prototype to supported default difficulty presets with the
            // agreed economy flags and normal opening/first-player options.
            // Avoid arbitrary save-supplied simulation sizes or numeric parameters.
            var cfg = data.config;
            if (cfg == null || cfg.HubUpgradeCost == null || cfg.HubUpgradeCost.Length != 6 ||
                !Enum.IsDefined(typeof(MagnateDifficulty), cfg.Difficulty) ||
                !Enum.IsDefined(typeof(MagnateTrafficPolicy), cfg.TrafficPolicy) ||
                ((cfg.ProductionBacklog || cfg.SpecializedProduction) && !cfg.ProductionChains))
                throw new InvalidDataException("Invalid checkpoint configuration.");
            var expected = MagnateConfig.For(cfg.Difficulty);
            expected.TrafficPolicy = cfg.TrafficPolicy;
            expected.ProductionChains = cfg.ProductionChains;
            expected.ProductionBacklog = cfg.ProductionBacklog;
            expected.SpecializedProduction = cfg.SpecializedProduction;
            expected.DynamicCityDemand = cfg.DynamicCityDemand;
            expected.OpeningBuildRound = cfg.OpeningBuildRound;
            // Keep the original duration when replaying saves made before the 20-round season.
            if (cfg.Rounds == 15 || (!cfg.OpeningBuildRound && cfg.Rounds == MagnateConfig.StandardRounds))
                expected.Rounds = cfg.Rounds;
            expected.RandomFirstPlayer = cfg.RandomFirstPlayer;
            if (ConfigFingerprint(cfg) != ConfigFingerprint(expected))
                throw new InvalidDataException("Unsupported checkpoint configuration.");
            foreach (var c in data.commands)
            {
                if (c == null || !Enum.IsDefined(typeof(MagnateCommandKind), c.kind) ||
                    (c.phase != MagnatePhase.Build && c.phase != MagnatePhase.Plan) ||
                    c.round < 1 || c.round > cfg.Rounds + 1 || c.seat < 0 || c.seat >= data.names.Length ||
                    c.truck < -1 || c.truck >= 25 || (c.id != null && c.id.Length > 128) ||
                    (c.target != null && c.target.Length > 128) || c.planned == null || c.planned.Length > 256 ||
                    c.planned.Any(p => p == null || string.IsNullOrEmpty(p.road) || p.road.Length > 128 || p.count < 0 || p.count > 25) ||
                    (c.kind != MagnateCommandKind.PlanTruck && c.planned.Length != 0))
                    throw new InvalidDataException("Malformed checkpoint command.");
            }
        }

        static bool IsFingerprint(string value) => value != null && value.Length == 64 &&
            value.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

        static string ConfigFingerprint(MagnateConfig config) => HashCheckpoint(w => WriteConfig(w, config));

        static void WriteConfig(BinaryWriter w, MagnateConfig c)
        {
            foreach (int i in new[] { (int)c.Difficulty, c.Rounds, c.TrucksPerPlayer, c.MaxTrucksPerPlayer, c.TruckSpeed,
                c.StartBuildPoints, c.BuildPointsPerRound, c.MaxBuildPoints, c.BridgeExtraCost, c.StartInfluence,
                c.InfluencePerRound, c.CapacityStreet, c.CapacityWide, c.CapacityHighway, (int)c.TrafficPolicy,
                c.TollPerRoad, c.JamPenalty, c.HazardBribe, c.ConfiscationPenalty, c.PerishableLatePenalty,
                c.FragileJamPenalty, c.EscortCost, c.TheftPenalty, c.CustomsBribe, c.HubFee, c.CargoLifetime,
                c.ActiveContracts, c.OpeningRoads, c.TrailingBuildBonus, c.OwnRoadDiscount }) w.Write(i);
            foreach (bool b in new[] { c.ProductionChains, c.ProductionBacklog, c.SpecializedProduction, c.DynamicCityDemand,
                c.RandomFirstPlayer, c.OpeningBuildRound, c.CatchUpOrder }) w.Write(b);
            w.Write(c.TheftChance); w.Write(c.SpawnChance); w.Write(c.RewardMultiplier); w.Write(c.EventChance);
            WriteText(w, c.BribeDistrict);
            w.Write(c.HubUpgradeCost == null ? -1 : c.HubUpgradeCost.Length);
            if (c.HubUpgradeCost != null) foreach (int cost in c.HubUpgradeCost) w.Write(cost);
        }

        static string HashCheckpoint(Action<BinaryWriter> write)
        {
            using (var buffer = new MemoryStream())
            using (var writer = new BinaryWriter(buffer, System.Text.Encoding.UTF8, true))
            using (var sha = SHA256.Create())
            {
                write(writer);
                writer.Flush();
                return BitConverter.ToString(sha.ComputeHash(buffer.ToArray())).Replace("-", "").ToLowerInvariant();
            }
        }

        static void WriteText(BinaryWriter w, string text)
        {
            w.Write(text != null);
            if (text != null) w.Write(text);
        }
        static void WriteSeq<T>(BinaryWriter w, IEnumerable<T> items, Action<T> write)
        {
            var a = items.ToArray();
            w.Write(a.Length);
            foreach (var item in a) write(item);
        }

        static void WriteCounts(BinaryWriter w, IDictionary<string, int> items)
        {
            // Preserve enumeration order for state whose order might affect later choices.
            WriteSeq(w, items, p => { WriteText(w, p.Key); w.Write(p.Value); });
        }

        static void WriteCargo(BinaryWriter w, Cargo c)
        {
            WriteText(w, c.Id); WriteText(w, c.From); WriteText(w, c.To); WriteText(w, c.ProductionId); WriteText(w, c.FinalDestination);
            foreach (int n in new[] { (int)c.Kind, c.Value, c.Norm, c.SpawnRound, c.Truck, c.ProductionLeg,
                c.FinalDistance, c.ProductionReadyRound, (int)c.ProductionOutputKind }) w.Write(n);
            w.Write(c.BribePaid); w.Write(c.Escorted);
        }

        // Canonical binary fingerprint for generated-map logical state. No object hash
        // codes, localized UI text, frame timing, or random report identity.
        public string CheckpointFingerprint() => HashCheckpoint(w =>
        {
            w.Write(MagnateCommandCheckpoint.CurrentVersion);
            WriteConfig(w, Config);
            w.Write(City.Seed);
            WriteText(w, Map.Name); w.Write(Map.PiecesScale);
            WriteSeq(w, Map.Districts, d => { WriteText(w, d.Id); WriteText(w, d.Name); w.Write(d.IsExpansion); });
            WriteSeq(w, Map.Locations, l => { WriteText(w, l.Id); WriteText(w, l.Name); WriteText(w, l.DistrictId); w.Write(l.X); w.Write(l.Y); });
            WriteSeq(w, Map.Roads, r =>
            {
                WriteText(w, r.Id); WriteText(w, r.A); WriteText(w, r.B); w.Write(r.Length);
                w.Write(r.Resource.HasValue ? (int)r.Resource.Value : -1);
                w.Write(Board.GetRoadOwner(r.Id) ?? -1); w.Write(IsHighway(r.Id)); w.Write(IsClosed(r.Id));
            });
            WriteSeq(w, Map.Contracts, c => { WriteText(w, c.Id); w.Write((int)c.Kind); WriteText(w, c.DistrictA); WriteText(w, c.DistrictB); WriteText(w, c.DistrictC); w.Write(c.Points); });
            WriteSeq(w, Map.Rivers, river => WriteSeq(w, river, p => { w.Write(p.X); w.Write(p.Y); }));
            WriteSeq(w, City.PublicRoads.OrderBy(id => id, StringComparer.Ordinal), id => WriteText(w, id));
            WriteSeq(w, Hubs, h =>
            {
                WriteText(w, h.LocationId); w.Write((int)h.Kind); w.Write(h.Level); w.Write(h.Owner);
                for (int p = 0; p < Players.Count; p++) w.Write(HubInvestment(h.LocationId, p));
            });
            foreach (int n in new[] { Round, (int)Phase, CurrentPlayerIndex, _cargoCounter, _contractCounter,
                _startPlayer, _turnInRound, _openingBuilt, ProductionStarted, ProductionInputsDelivered,
                ProductionOutputsReleased, ProductionCompleted, ProductionOutputsDiscarded, ProductionOutputsDeferred,
                DeliveriesToDevelopedDistricts }) w.Write(n);
            w.Write(_randomCalls);
            w.Write((int)Board.Phase);
            WriteSeq(w, Board.Players, p => w.Write(p.RoadPieces));
            WriteSeq(w, _order, n => w.Write(n));
            WriteSeq(w, Players, p =>
            {
                WriteText(w, p.Name); w.Write(p.IsBot);
                foreach (int n in new[] { p.Index, p.Score, p.Influence, p.BuildPoints, p.Reputation, p.Delivered,
                    p.Jams, p.TollIn, p.TollOut, p.Confiscated, p.Thefts, p.ContractsWon, p.PerishableOnTime, p.HubFees }) w.Write(n);
            });
            WriteSeq(w, Trucks, t =>
            {
                w.Write(t.Id); w.Write(t.Owner); WriteText(w, t.Location); WriteText(w, t.Cargo);
                WriteText(w, t.PlannedCargo); WriteText(w, t.Target); WriteSeq(w, t.Route, id => WriteText(w, id));
            });
            WriteSeq(w, _cargo.Values, c => WriteCargo(w, c));
            WriteSeq(w, _pendingProduction, c => WriteCargo(w, c));
            WriteSeq(w, _productionReleasedByKind, n => w.Write(n)); WriteSeq(w, _productionCompletedByKind, n => w.Write(n));
            WriteCounts(w, _districtDeliveries); WriteCounts(w, _districtDemand); WriteCounts(w, _lastTraffic);
            WriteSeq(w, _contracts, c =>
            {
                WriteText(w, c.Id); WriteText(w, c.Title); w.Write(c.Kind.HasValue ? (int)c.Kind.Value : -1);
                foreach (int n in new[] { c.Needed, c.StartRound, c.EndRound, c.RewardPoints, c.RewardInfluence, c.Winner, c.Second }) w.Write(n);
                WriteSeq(w, c.Progress, n => w.Write(n));
            });
            WriteSeq(w, _events, e =>
            {
                w.Write((int)e.Kind); WriteText(w, e.Title); WriteText(w, e.Description); WriteText(w, e.Road);
                w.Write(e.StartRound); w.Write(e.EndRound);
            });
            w.Write(LastReport != null);
            if (LastReport != null)
            {
                w.Write(LastReport.Round);
                WriteCounts(w, LastReport.Traffic); WriteCounts(w, LastReport.Traversals); WriteCounts(w, LastReport.Capacities);
                WriteSeq(w, LastReport.Jams.OrderBy(id => id, StringComparer.Ordinal), id => WriteText(w, id));
                WriteSeq(w, LastReport.OverCapacity.OrderBy(id => id, StringComparer.Ordinal), id => WriteText(w, id));
                WriteSeq(w, LastReport.Moves, m =>
                {
                    w.Write(m.Truck); WriteText(w, m.From); WriteSeq(w, m.Stops, id => WriteText(w, id));
                    WriteText(w, m.StoppedBefore); w.Write((int)m.Reason); WriteText(w, m.Delivered);
                    w.Write(m.CargoKind.HasValue ? (int)m.CargoKind.Value : -1); w.Write(m.Points); WriteText(w, m.Note);
                });
                WriteSeq(w, LastReport.Messages, s => WriteText(w, s));
            }
        });
    }
}
