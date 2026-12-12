using System;
using System.Collections.Generic;
using System.Linq;

namespace CityHighways.Core
{
    public enum BalanceMode { Classic, Cooperative, Magnate }
    public enum BalancePolicy { Random, Smart, Mixed, Logistics }
    public enum BalanceSmartVariant { Standard = 0, CompactNetworks = 1, OwnRoads = 2, ReserveBuilder = 3, Expansionist = 4, RiskAverse = 5, NoTrades = 6, NoUpgrades = 7, MinimumContracts = 8, BlindResources = 9 }

    [Serializable]
    public sealed class BalanceRunOptions
    {
        public BalanceMode mode;
        public BalancePolicy policy = BalancePolicy.Smart;
        public ScenarioKind scenario;
        public CoopDifficultyKind coopDifficulty;
        public MagnateDifficulty magnateDifficulty = MagnateDifficulty.Normal;
        public MagnateTrafficPolicy magnateTrafficPolicy;
        public bool magnateProductionChains;
        public bool magnateProductionBacklog, magnateFleetUpgrades;
        public bool magnateSpecializedProduction, magnateDynamicCityDemand;
        // Lab-only counterfactual: keep the subsidy, rotate order instead of sorting by score.
        public bool magnateRotateOrder;
        public string mapId = "moscow";
        public int players = 3, firstSeed = 42, matches = 8, actionLimit = 5000;

        internal BalanceRunOptions Snapshot() => (BalanceRunOptions)MemberwiseClone();
    }

    [Serializable]
    public sealed class BalanceSeatResult
    {
        public int seat;
        public string policy;
        public bool won;
        public int score, influence, contractsCompleted, contractsFailed, deliveries, tollsPaid, tollsEarned, jamCost, hubFees;
        // Magnate diagnostics; Classic/Cooperative retain default values.
        public int openingOrder = -1, jams, reputation, hubsOwned, hubInvestment, highwaysOwned, roadsOwned;
        public string[] startingHubs;
    }

    [Serializable]
    public sealed class BalanceMatchResult
    {
        public int seed, mapSeed = -1, actions, turns, rounds;
        public string mapName, status, phase, detail;
        public bool teamWon, tied;
        // Magnate-only cumulative diagnostics (including completed rounds of limited runs).
        public int intendedTraversals, actualTraversals, overloadedRoadRounds, jamStops, oversizedStops;
        public int productionStarted, productionInputsDelivered, productionOutputsReleased, productionCompleted, productionOutputsDiscarded;
        public int productionOutputsDeferred, productionOutputsPending, fleetUpgradesPurchased, fleetUpgradeSpending;
        public int[] productionReleasedByKind, productionCompletedByKind;
        public int developedDistricts, districtGrowthLevels, deliveriesToDevelopedDistricts;
        public int hubCount, hubGrowthLevels, initialTruckCount;
        public BalanceSeatResult[] seats = Array.Empty<BalanceSeatResult>();
    }

    [Serializable]
    public sealed class BalanceWinRate
    {
        public int wins, trials;
        public double rate, lower95, upper95;

        internal static BalanceWinRate Wilson(int wins, int trials)
        {
            var result = new BalanceWinRate { wins = wins, trials = trials };
            if (trials == 0) return result;
            const double z = 1.959963984540054;
            double p = (double)wins / trials;
            double adjust = z * z / trials;
            double center = (p + adjust * .5) / (1 + adjust);
            double margin = z * Math.Sqrt((p * (1 - p) + adjust * .25) / trials) / (1 + adjust);
            result.rate = p;
            result.lower95 = Math.Max(0, center - margin);
            result.upper95 = Math.Min(1, center + margin);
            return result;
        }
    }

    [Serializable]
    public sealed class BalanceRunReport
    {
        public int version = 1;
        public BalanceRunOptions options;
        public string mode, policy;
        public bool cancelled;
        public int completed, actionLimitReached, rejectedActions, noProgress, generationFailed, ties;
        public double meanActions, meanTurns, meanRounds;
        public BalanceWinRate[] seatWins;
        public BalanceWinRate teamWins;
        public BalanceMatchResult[] matches;
    }

    [Serializable]
    public sealed class BalancePairedBlock
    {
        public int seed;
        public bool complete;
        public double smartWinShare, scoreDifference;
        public BalanceMatchResult[] rotations;
    }

    [Serializable]
    public sealed class BalancePairedReport
    {
        public string format = "cityhighways-balance-paired";
        public int version = 1;
        public BalanceRunOptions options;
        public string challengerPolicy = "Smart", opponentPolicy = "Random";
        public string adjustedParameter;
        public float adjustedValue;
        public bool cancelled, hasScoreInterval;
        public int completedBlocks, completedMatches;
        public double meanSmartWinShare, meanScoreDifference, scoreLower95, scoreUpper95;
        public BalancePairedBlock[] blocks;
    }

    /// <summary>Прогоны правил без сцены, профиля или сетевых служб.</summary>
    public static class BalanceSimulation
    {
        public const int MaxMatches = 64;
        public const int MaxActions = 5000;
        const string Completed = "completed";
        const string ActionLimit = "action-limit";
        const string Rejected = "action-rejected";
        const string NoProgress = "no-progress";
        const string GenerationFailed = "generation-failed";

        public static BalanceRunReport Run(BalanceRunOptions options, CityMap map, Func<int, int, bool> cancel = null)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var input = options.Snapshot();
            Validate(input, map);
            var rows = new List<BalanceMatchResult>(input.matches);
            for (int index = 0; index < input.matches; index++)
            {
                if (cancel?.Invoke(index, input.matches) == true) break;
                int seed = input.firstSeed + index;
                rows.Add(input.mode == BalanceMode.Magnate ? RunMagnate(input, seed) : RunClassic(input, map, seed));
            }
            var complete = rows.Where(row => row.status == Completed).ToArray();
            bool coop = input.mode == BalanceMode.Cooperative;
            return new BalanceRunReport
            {
                options = input,
                mode = input.mode.ToString(),
                policy = input.policy.ToString(),
                cancelled = rows.Count != input.matches,
                completed = complete.Length,
                actionLimitReached = rows.Count(row => row.status == ActionLimit),
                rejectedActions = rows.Count(row => row.status == Rejected),
                noProgress = rows.Count(row => row.status == NoProgress),
                generationFailed = rows.Count(row => row.status == GenerationFailed),
                ties = complete.Count(row => row.tied),
                meanActions = complete.Length == 0 ? 0d : complete.Average(row => row.actions),
                meanTurns = complete.Length == 0 ? 0d : complete.Average(row => row.turns),
                meanRounds = complete.Length == 0 ? 0d : complete.Average(row => row.rounds),
                seatWins = coop ? Array.Empty<BalanceWinRate>() : Enumerable.Range(0, input.players)
                    .Select(seat => BalanceWinRate.Wilson(complete.Count(row => row.seats[seat].won), complete.Length)).ToArray(),
                teamWins = coop ? BalanceWinRate.Wilson(complete.Count(row => row.teamWon), complete.Length) : null,
                matches = rows.ToArray()
            };
        }

        /// <summary>Один умный бот играет с каждого места при одинаковом seed партии.</summary>
        public static BalancePairedReport RunPaired(BalanceRunOptions options, CityMap map, Func<int, int, bool> cancel = null) =>
            RunPairedCore(options, map, null, cancel);

        /// <summary>Сравнивает лабораторный вариант SmartBot со штатными умными ботами.</summary>
        public static BalancePairedReport RunSmartComparison(BalanceRunOptions options, CityMap map,
            BalanceSmartVariant variant, Func<int, int, bool> cancel = null)
        {
            if (!Enum.IsDefined(typeof(BalanceSmartVariant), variant))
                throw new ArgumentOutOfRangeException(nameof(variant));
            return RunPairedCore(options, map, variant, cancel);
        }

        static BalancePairedReport RunPairedCore(BalanceRunOptions options, CityMap map,
            BalanceSmartVariant? variant, Func<int, int, bool> cancel)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var input = options.Snapshot();
            Validate(input, map);
            var requiredPolicy = variant.HasValue ? BalancePolicy.Smart : BalancePolicy.Mixed;
            if (input.mode != BalanceMode.Classic || input.policy != requiredPolicy)
                throw new ArgumentException($"Для сравнения выберите классический режим и политику {requiredPolicy}.");
            if (input.matches > MaxMatches / input.players)
                throw new ArgumentOutOfRangeException(nameof(options), "С учётом перестановок разрешено до 64 партий.");

            var adjustment = Adjustment(variant);
            var blocks = new List<BalancePairedBlock>(input.matches);
            for (int index = 0; index < input.matches; index++)
            {
                if (cancel?.Invoke(index, input.matches) == true) break;
                int seed = input.firstSeed + index;
                var rotations = Enumerable.Range(0, input.players)
                    .Select(seat => RunClassic(input, map, seed, seat, variant)).ToArray();
                var block = new BalancePairedBlock { seed = seed, rotations = rotations,
                    complete = rotations.All(row => row.status == Completed) };
                if (block.complete)
                {
                    for (int seat = 0; seat < rotations.Length; seat++)
                    {
                        var results = rotations[seat].seats;
                        var smart = results[seat];
                        if (smart.won) block.smartWinShare += 1d / results.Count(player => player.won);
                        block.scoreDifference += smart.score - results.Where(player => player.seat != seat).Average(player => player.score);
                    }
                    block.smartWinShare /= rotations.Length;
                    block.scoreDifference /= rotations.Length;
                }
                blocks.Add(block);
            }

            var completed = blocks.Where(block => block.complete).ToArray();
            var report = new BalancePairedReport
            {
                options = input,
                challengerPolicy = variant.HasValue ? VariantName(variant.Value) : "Smart",
                opponentPolicy = variant.HasValue ? "Smart" : "Random",
                adjustedParameter = adjustment.parameter,
                adjustedValue = adjustment.value,
                cancelled = blocks.Count != input.matches,
                completedBlocks = completed.Length,
                completedMatches = blocks.Sum(block => block.rotations.Count(row => row.status == Completed)),
                blocks = blocks.ToArray()
            };
            if (completed.Length == 0) return report;
            report.meanSmartWinShare = completed.Average(block => block.smartWinShare);
            double[] differences = completed.Select(block => block.scoreDifference).ToArray();
            report.meanScoreDifference = differences.Average();
            if (differences.Length >= 2)
            {
                (report.scoreLower95, report.scoreUpper95) = BootstrapScoreInterval(differences);
                report.hasScoreInterval = true;
            }
            return report;
        }

        static (double lower, double upper) BootstrapScoreInterval(double[] differences)
        {
            const int sampleCount = 2000;
            var means = new double[sampleCount];
            var rng = new Random(71);
            for (int i = 0; i < means.Length; i++)
            {
                double sum = 0;
                for (int draw = 0; draw < differences.Length; draw++)
                    sum += differences[rng.Next(differences.Length)];
                means[i] = sum / differences.Length;
            }
            Array.Sort(means);
            return (means[(int)((sampleCount - 1) * .025)], means[(int)((sampleCount - 1) * .975)]);
        }

        static void Validate(BalanceRunOptions input, CityMap map)
        {
            if (!Enum.IsDefined(typeof(BalanceMode), input.mode) || !Enum.IsDefined(typeof(BalancePolicy), input.policy) ||
                !Enum.IsDefined(typeof(ScenarioKind), input.scenario) ||
                !Enum.IsDefined(typeof(CoopDifficultyKind), input.coopDifficulty) ||
                !Enum.IsDefined(typeof(MagnateDifficulty), input.magnateDifficulty) ||
                !Enum.IsDefined(typeof(MagnateTrafficPolicy), input.magnateTrafficPolicy))
                throw new ArgumentException("Неизвестный режим, сценарий, сложность или тип бота.");
            if (input.matches < 1 || input.matches > MaxMatches || input.players < 2 || input.players > 5 ||
                input.actionLimit < 1 || input.actionLimit > MaxActions ||
                input.firstSeed < 0 || input.firstSeed > int.MaxValue - (input.matches - 1))
                throw new ArgumentOutOfRangeException(nameof(input), "Число партий, игроков, действий или диапазон seed вне допустимых пределов.");
            bool magnate = input.mode == BalanceMode.Magnate;
            if (magnate != (input.policy == BalancePolicy.Logistics) ||
                (magnate && input.scenario != ScenarioKind.Standard))
                throw new ArgumentException("Сценарий или политика ботов несовместимы с режимом.");
            if ((input.magnateProductionBacklog || input.magnateSpecializedProduction) && !input.magnateProductionChains)
                throw new ArgumentException("Production backlog and specialization require production chains.");
            if (input.magnateFleetUpgrades) throw new ArgumentException("Individual fleet upgrades have been retired.");
            if (!magnate && (input.magnateProductionChains || input.magnateProductionBacklog || input.magnateFleetUpgrades || input.magnateSpecializedProduction || input.magnateDynamicCityDemand || input.magnateRotateOrder || input.magnateTrafficPolicy != MagnateTrafficPolicy.LegacyGridlock))
                throw new ArgumentException("Magnate experiments require Magnate mode.");
            if (!magnate && (map == null || string.IsNullOrWhiteSpace(input.mapId)))
                throw new ArgumentException("Для этого режима нужна карта.");
            if (magnate) input.mapId = "generated";
        }

        static string[] Names(int players) => Enumerable.Range(1, players).Select(index => "Bot " + index).ToArray();

        static string VariantName(BalanceSmartVariant variant) => "Smart-" + variant;

        static (string parameter, float value) Adjustment(BalanceSmartVariant? variant)
        {
            if (variant == BalanceSmartVariant.CompactNetworks) return (nameof(SmartBot.Lambda), ClassicBotFactory.CompactNetworkLambda);
            if (variant == BalanceSmartVariant.OwnRoads) return (nameof(SmartBot.ForeignCost), ClassicBotFactory.OwnRoadForeignCost);
            if (variant == BalanceSmartVariant.ReserveBuilder) return (nameof(SmartBot.PieceReserve), ClassicBotFactory.ReserveBuilderPieces);
            if (variant == BalanceSmartVariant.Expansionist) return (nameof(SmartBot.PieceReserve), ClassicBotFactory.ExpansionistPieces);
            if (variant == BalanceSmartVariant.RiskAverse) return (nameof(SmartBot.UseLuck), 0f);
            if (variant == BalanceSmartVariant.NoTrades) return (nameof(SmartBot.UseTrades), 0f);
            if (variant == BalanceSmartVariant.NoUpgrades) return (nameof(SmartBot.UseUpgrades), 0f);
            if (variant == BalanceSmartVariant.MinimumContracts) return (nameof(SmartBot.MinimumContractsOnly), 1f);
            if (variant == BalanceSmartVariant.BlindResources) return (nameof(SmartBot.PreferBlindResources), 1f);
            return (null, 0f);
        }

        static BalanceMatchResult RunClassic(BalanceRunOptions input, CityMap map, int seed, int smartSeat = -1,
            BalanceSmartVariant? variant = null)
        {
            var config = Scenarios.Apply(new GameConfig(), input.scenario);
            if (input.mode == BalanceMode.Cooperative)
                config = CooperativeDifficulty.Apply(config, input.coopDifficulty);
            var game = new Game(map, Names(input.players), config, seed);
            if (smartSeat < 0) smartSeat = seed % input.players;
            var policies = Enumerable.Range(0, input.players).Select(seat => input.policy == BalancePolicy.Mixed
                ? (seat == smartSeat ? BalancePolicy.Smart : BalancePolicy.Random) : input.policy).ToArray();
            var bots = policies.Select((policy, seat) =>
            {
                int botSeed = unchecked(seed * 397 + seat + 71);
                if (policy == BalancePolicy.Random) return ClassicBotFactory.Create(botSeed, ClassicBotDifficulty.Training);
                if (seat == smartSeat && variant == BalanceSmartVariant.CompactNetworks)
                    return ClassicBotFactory.CreateExperimental(botSeed, ClassicBotPersonality.CompactNetworks);
                if (seat == smartSeat && variant == BalanceSmartVariant.OwnRoads)
                    return ClassicBotFactory.CreateExperimental(botSeed, ClassicBotPersonality.OwnRoads);
                if (seat == smartSeat && variant == BalanceSmartVariant.ReserveBuilder)
                    return ClassicBotFactory.CreateExperimental(botSeed, ClassicBotPersonality.ReserveBuilder);
                if (seat == smartSeat && variant == BalanceSmartVariant.Expansionist)
                    return ClassicBotFactory.CreateExperimental(botSeed, ClassicBotPersonality.Expansionist);
                if (seat == smartSeat && variant == BalanceSmartVariant.RiskAverse)
                    return ClassicBotFactory.CreateExperimental(botSeed, ClassicBotPersonality.RiskAverse);
                if (seat == smartSeat && variant == BalanceSmartVariant.NoTrades)
                    return ClassicBotFactory.CreateExperimental(botSeed, ClassicBotPersonality.Balanced, ClassicBotSkillTrial.NoTrades);
                if (seat == smartSeat && variant == BalanceSmartVariant.NoUpgrades)
                    return ClassicBotFactory.CreateExperimental(botSeed, ClassicBotPersonality.Balanced, ClassicBotSkillTrial.NoUpgrades);
                if (seat == smartSeat && variant == BalanceSmartVariant.MinimumContracts)
                    return ClassicBotFactory.CreateExperimental(botSeed, ClassicBotPersonality.Balanced, ClassicBotSkillTrial.MinimumContracts);
                if (seat == smartSeat && variant == BalanceSmartVariant.BlindResources)
                    return ClassicBotFactory.CreateExperimental(botSeed, ClassicBotPersonality.Balanced, ClassicBotSkillTrial.BlindResources);
                return ClassicBotFactory.Create(botSeed, ClassicBotDifficulty.Standard);
            }).ToArray();
            var row = new BalanceMatchResult { seed = seed, mapName = map.Name, status = ActionLimit };
            while (game.Phase != GamePhase.GameOver && row.actions < input.actionLimit)
            {
                var action = bots[game.ActingPlayerIndex].Act(game);
                row.actions++;
                if (action.Success) continue;
                row.status = Rejected;
                row.detail = action.Error;
                break;
            }
            row.phase = game.Phase.ToString();
            row.turns = game.TurnNumber;
            if (game.Result == null) return row;
            row.status = Completed;
            row.teamWon = game.Result.Cooperative && game.Result.TeamWon;
            row.tied = !game.Result.Cooperative && game.Result.Winners.Count > 1;
            if (game.Result.Cooperative) row.detail = game.Result.CoopOutcome;
            var winners = new HashSet<int>(game.Result.Winners.Select(score => score.PlayerIndex));
            row.seats = game.Result.Ranking.OrderBy(score => score.PlayerIndex).Select(score => new BalanceSeatResult
            {
                seat = score.PlayerIndex, policy = variant.HasValue && score.PlayerIndex == smartSeat
                    ? VariantName(variant.Value) : policies[score.PlayerIndex].ToString(),
                won = winners.Contains(score.PlayerIndex), score = score.Total, influence = score.Influence,
                contractsCompleted = score.CompletedContracts, contractsFailed = score.FailedContracts,
                tollsPaid = score.TollsPaid, tollsEarned = score.TollsEarned, jamCost = score.JamFees
            }).ToArray();
            return row;
        }

        static BalanceMatchResult RunMagnate(BalanceRunOptions input, int seed)
        {
            GeneratedCity city;
            try { city = CityGenerator.Generate(seed); }
            catch (InvalidOperationException failure)
            {
                return new BalanceMatchResult { seed = seed, status = GenerationFailed, detail = failure.Message };
            }
            var config = MagnateConfig.For(input.magnateDifficulty);
            config.RandomFirstPlayer = true;
            config.TrafficPolicy = input.magnateTrafficPolicy;
            config.ProductionChains = input.magnateProductionChains;
            config.ProductionBacklog = input.magnateProductionBacklog;
            config.SpecializedProduction = input.magnateSpecializedProduction;
            config.DynamicCityDemand = input.magnateDynamicCityDemand;
            if (input.magnateRotateOrder) config.CatchUpOrder = false;
            var game = new LogisticsGame(city, Names(input.players), Enumerable.Repeat(true, input.players).ToArray(), seed, config);
            var rng = new Random(unchecked(seed * 397 + 71));
            var openingOrder = game.TurnOrder.ToArray();
            var startingHubs = game.Players.Select(p => game.Trucks.Where(t => t.Owner == p.Index)
                .OrderBy(t => t.Id).Select(t => t.Location).ToArray()).ToArray();
            var row = new BalanceMatchResult { seed = seed, mapSeed = city.Seed, mapName = city.Map.Name, status = ActionLimit };
            int lastReportedRound = 0;
            while (game.Phase != MagnatePhase.GameOver && row.actions < input.actionLimit)
            {
                var before = (game.Round, game.Phase, game.CurrentPlayerIndex);
                if (game.Phase == MagnatePhase.Build) LogisticsBot.Build(game, rng);
                else LogisticsBot.Plan(game, rng);
                var report = game.LastReport;
                if (report != null && report.Round != lastReportedRound)
                {
                    lastReportedRound = report.Round;
                    row.intendedTraversals += report.Traffic.Values.Sum();
                    row.actualTraversals += report.Traversals.Values.Sum();
                    row.overloadedRoadRounds += report.OverCapacity.Count;
                    row.jamStops += report.Moves.Count(move => move.Reason == StopReason.Jam);
                    row.oversizedStops += report.Moves.Count(move => move.Reason == StopReason.Oversized);
                }
                row.actions++;
                if (before != (game.Round, game.Phase, game.CurrentPlayerIndex)) continue;
                row.status = NoProgress;
                break;
            }
            row.phase = game.Phase.ToString();
            row.rounds = game.Round;
            row.productionStarted = game.ProductionStarted;
            row.productionInputsDelivered = game.ProductionInputsDelivered;
            row.productionOutputsReleased = game.ProductionOutputsReleased;
            row.productionCompleted = game.ProductionCompleted;
            row.productionOutputsDiscarded = game.ProductionOutputsDiscarded;
            row.productionOutputsDeferred = game.ProductionOutputsDeferred;
            row.productionOutputsPending = game.ProductionOutputsPending;
            row.productionReleasedByKind = game.ProductionReleasedByKind;
            row.productionCompletedByKind = game.ProductionCompletedByKind;
            row.developedDistricts = game.DevelopedDistricts;
            row.districtGrowthLevels = game.DistrictGrowthLevels;
            row.deliveriesToDevelopedDistricts = game.DeliveriesToDevelopedDistricts;
            row.hubCount = game.Hubs.Count;
            row.hubGrowthLevels = game.Hubs.Sum(h => h.Level - 1);
            row.initialTruckCount = config.TrucksPerPlayer * input.players;
            if (game.Phase != MagnatePhase.GameOver) return row;
            row.status = Completed;
            // Сохраняем тот же порядок при равном счёте, что и на экране итогов.
            int winner = game.Players.OrderByDescending(player => player.Score).First().Index;
            row.tied = game.Players.Count(player => player.Score == game.Players[winner].Score) > 1;
            row.seats = game.Players.Select(player => new BalanceSeatResult
            {
                seat = player.Index, policy = BalancePolicy.Logistics.ToString(),
                won = player.Index == winner, score = player.Score, influence = player.Influence,
                contractsCompleted = player.ContractsWon, deliveries = player.Delivered,
                tollsPaid = player.TollOut, tollsEarned = player.TollIn, hubFees = player.HubFees,
                openingOrder = Array.IndexOf(openingOrder, player.Index), startingHubs = startingHubs[player.Index],
                jams = player.Jams, reputation = player.Reputation,
                hubsOwned = game.Hubs.Count(h => h.Owner == player.Index),
                hubInvestment = game.Hubs.Sum(h => game.HubInvestment(h.LocationId, player.Index)),
                roadsOwned = game.Map.Roads.Count(r => game.Board.GetRoadOwner(r.Id) == player.Index),
                highwaysOwned = game.Map.Roads.Count(r => game.Board.GetRoadOwner(r.Id) == player.Index && game.IsHighway(r.Id))
            }).ToArray();
            return row;
        }
    }
}
