using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace CityHighways.Tests
{
    public sealed class MagnateEconomyCoachTests
    {
        [Test]
        public void ItineraryUsesWholeRoadsAndDropsPartialPredictionsOnBlockage()
        {
            var legs = new List<int> { 88 };
            Assert.AreEqual(3, MagnateView.TravelRounds(new[] { 4, 4, 2, 1, 4 }, 6, legs));
            CollectionAssert.AreEqual(new[] { 1, 2, 2, 3, 3 }, legs);
            Assert.IsNull(MagnateView.TravelRounds(new[] { 2, 7, 1 }, 6, legs));
            Assert.IsEmpty(legs);
            Assert.AreEqual(0, MagnateView.TravelRounds(new int[0], 6, legs));
            Assert.IsEmpty(legs);
        }

        [Test]
        public void FreeTruckIsNotAWarningButBlockedAndConflictingTripsAre()
        {
            var truck = new Truck { Id = 4, Owner = 1 };
            var idle = new MagnateView.TripReview(truck, null, 0, 3, 10, new List<string>());
            Assert.IsTrue(idle.Visible(MagnateView.FleetScope.Free));
            Assert.IsFalse(idle.Visible(MagnateView.FleetScope.Attention));
            truck.Target = "destination";
            var blocked = new MagnateView.TripReview(truck, null, null, 3, 10, new List<string>());
            Assert.IsTrue(blocked.Blocked);
            Assert.IsTrue(blocked.Visible(MagnateView.FleetScope.Attention));
            Assert.IsFalse(blocked.Visible(MagnateView.FleetScope.Free));
            var busy = new MagnateView.TripReview(truck, null, 1, 3, 10, new List<string> { "road A", "road B" });
            Assert.IsTrue(busy.Attention);
            Assert.IsTrue(busy.Visible(MagnateView.FleetScope.All));
            Assert.IsFalse(busy.PerishableLate);
            Assert.AreEqual("destination", truck.Target);
            Assert.IsEmpty(truck.Route);
        }

        [TestCase(2, 5, false, false)]
        [TestCase(3, 5, true, false)]
        [TestCase(4, 5, true, true)]
        public void FleetReviewComparesEstimatedArrivalWithBothDeadlines(int duration, int last, bool late, bool pastFinish)
        {
            var cargo = new Cargo { Id = "fruit", Kind = CargoKind.Perishable, SpawnRound = 1, Norm = 3 };
            var truck = new Truck { PlannedCargo = cargo.Id };
            var trip = new MagnateView.TripReview(truck, cargo, duration, 3, last, new List<string>());
            Assert.AreEqual(late, trip.PerishableLate);
            Assert.AreEqual(pastFinish, trip.PastFinish);
            Assert.AreEqual(late || pastFinish, trip.Attention);
            Assert.IsFalse(trip.Free);
        }

        [Test]
        public void OrdersOnTheMapAndInTheListAgreeOnDeadlineAndRemainingWork()
        {
            LogisticsContract Order(int deadline, int done) =>
                new LogisticsContract { EndRound = deadline, Needed = 3, Progress = new[] { done } };
            var close = Order(7, 2);
            var early = Order(6, 0);
            var far = Order(7, 0);
            var won = Order(5, 3);
            won.Winner = 0;
            var input = new[] { won, far, close, early };
            CollectionAssert.AreEqual(new[] { early, close, far },
                MagnateView.RankedOrders(input, 0, 5, MagnateView.OrderScope.Available));
            CollectionAssert.AreEqual(new[] { early, close, far, won },
                MagnateView.RankedOrders(input, 0, 5, MagnateView.OrderScope.All));
            CollectionAssert.AreEqual(new[] { early },
                MagnateView.RankedOrders(input, 0, 5, MagnateView.OrderScope.Urgent));
        }

        [TestCase(8, true)]
        [TestCase(9, true)]
        [TestCase(10, false)]
        [TestCase(7, false)]
        public void UrgentOrdersIncludeOnlyTheCurrentAndNextDeadline(int deadline, bool urgent)
        {
            var order = new LogisticsContract { EndRound = deadline };
            Assert.AreEqual(urgent, MagnateView.ShowOrder(order, 0, 8, MagnateView.OrderScope.Urgent));
            Assert.AreEqual(deadline >= 8, MagnateView.ShowOrder(order, 0, 8, MagnateView.OrderScope.Available));
        }

        [Test]
        public void SecondPlaceIsOnlyOfferedToCompaniesThatCanStillWinIt()
        {
            var order = new LogisticsContract { EndRound = 9, Winner = 1 };
            Assert.IsFalse(MagnateView.ShowOrder(order, 1, 8, MagnateView.OrderScope.Urgent));
            Assert.IsFalse(MagnateView.ShowOrder(order, 1, 8, MagnateView.OrderScope.Available));
            Assert.IsTrue(MagnateView.ShowOrder(order, 0, 8, MagnateView.OrderScope.Urgent));
            order.Second = 2;
            Assert.IsFalse(MagnateView.ShowOrder(order, 0, 8, MagnateView.OrderScope.Available));
            Assert.IsTrue(MagnateView.ShowOrder(order, 0, 8, MagnateView.OrderScope.All));
        }

        [Test]
        public void PrioritySwitchChangesTheLoadButNeverAssignsATruckTwice()
        {
            var urgent = new Cargo { Id = "u", Value = 3 };
            var high = new Cargo { Id = "v", Value = 12 };
            var options = new[] { high, urgent }.ToDictionary(c => c, c => new List<int> { 7 });
            int Slack(Cargo cargo) => cargo == urgent ? 0 : 2;
            var early = MagnateView.FleetPlan(options, Slack);
            var valuable = MagnateView.FleetPlan(options, Slack, MagnateView.FleetPriority.Value);
            Assert.AreSame(urgent, early.Single().Key);
            Assert.AreSame(high, valuable.Single().Key);
            Assert.AreEqual(7, valuable.Single().Value);
            high.Value = urgent.Value;
            Assert.AreSame(urgent, MagnateView.FleetPlan(options, Slack, MagnateView.FleetPriority.Value).Single().Key);
        }

        [Test]
        public void LocalPlanExcludesEmptyRunsWithoutChangingOtherChoices()
        {
            var near = new Cargo { Id = "a" };
            var far = new Cargo { Id = "b" };
            var options = new[] { near, far }.ToDictionary(c => c, c => new List<int> { 4, 8 });
            var local = MagnateView.FleetChoices(options, MagnateView.FleetPriority.Local,
                (c, id) => c == near && id == 8);
            Assert.AreEqual(1, local.Count);
            Assert.AreEqual(8, local[near].Single());
            Assert.AreEqual(8, MagnateView.FleetPlan(local, _ => 0).Single().Value);
            Assert.AreEqual(2, MagnateView.FleetPlan(options, _ => 0).Count);
            Assert.IsEmpty(MagnateView.FleetChoices(options, MagnateView.FleetPriority.Local, (_, id) => false));
            CollectionAssert.AreEqual(new[] { 4, 8 }, options[near]);
        }

        [Test]
        public void CapacityPlanKeepsChosenPriorityWhenTwoRoutesConflict()
        {
            var urgent = new Cargo { Id = "u", Value = 2 };
            var valuable = new Cargo { Id = "v", Value = 10 };
            var options = new Dictionary<Cargo, List<int>>
            {
                [urgent] = new List<int> { 1 }, [valuable] = new List<int> { 2 }
            };
            foreach (var mode in new[] { MagnateView.FleetPriority.Urgent, MagnateView.FleetPriority.Value })
            {
                int Slack(Cargo c) => c == urgent ? 0 : 1;
                var preferred = MagnateView.FleetPlan(options, Slack, mode);
                var actual = MagnateView.CapacityPlan(options, preferred, Slack,
                    (c, id) => new Truck { Id = id }, trips => trips.Count > 1, mode);
                Assert.AreSame(mode == MagnateView.FleetPriority.Value ? valuable : urgent, actual.Single().Key);
                Assert.AreEqual(2, preferred.Count);
            }
        }

        [Test]
        public void CapacityPlanKeepsOriginalMatchingWhenRoadsAreClear()
        {
            var a = new Cargo { Id = "a" };
            var b = new Cargo { Id = "b" };
            var choices = new Dictionary<Cargo, List<int>>
            {
                [a] = new List<int> { 2, 4 }, [b] = new List<int> { 2 }
            };
            var original = MagnateView.FleetPlan(choices, _ => 0);
            var result = MagnateView.CapacityPlan(choices, original, _ => 0,
                (c, id) => new Truck { Id = id }, _ => false);
            Assert.AreEqual(4, result[a]);
            Assert.AreEqual(2, result[b]);
            Assert.AreEqual(2, result.Count);
        }

        [Test]
        public void CapacityPlanTriesAnotherTruckBeforeDroppingTheLoad()
        {
            var a = new Cargo { Id = "a", Value = 4 };
            var b = new Cargo { Id = "b", Value = 9 };
            var c = new Cargo { Id = "c", Value = 1 };
            var choices = new Dictionary<Cargo, List<int>>
            {
                [a] = new List<int> { 0 }, [b] = new List<int> { 1, 2 }, [c] = new List<int> { 1 }
            };
            var standard = new Dictionary<Cargo, int> { [a] = 0, [b] = 1 };
            var result = MagnateView.CapacityPlan(choices, standard, cargo => cargo == a ? 0 : 1,
                (cargo, id) => new Truck { Id = id, Route = { id == 2 ? "other" : "shared" } },
                plan => plan.Values.Count(t => t.Route.Contains("shared")) > 1);
            Assert.AreEqual(0, result[a]);
            Assert.AreEqual(2, result[b]);
            Assert.IsFalse(result.ContainsKey(c));
            Assert.AreEqual(1, standard[b]);
            CollectionAssert.AreEqual(new[] { 1, 2 }, choices[b]);
        }

        [Test]
        public void CapacityPlanExcludesTripsSharingAnOversizedRoute()
        {
            var game = Match(false);
            int owner = game.CurrentPlayerIndex;
            var cargo = game.AllCargo.First();
            cargo.Kind = CargoKind.Oversized;
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && game.StepCost(r, owner) <= game.SpeedOf(cargo.Kind));
            var busy = new Truck { Owner = owner, Id = 0, PlannedCargo = cargo.Id, Route = { road.Id } };
            var idle = new Truck { Owner = owner, Id = 1 };
            var waiting = new Cargo { Id = "other" };
            var options = new Dictionary<Cargo, List<int>> { [waiting] = new List<int> { 1 } };
            var result = MagnateView.CapacityPlan(options, MagnateView.FleetPlan(options, _ => 0),
                _ => 0, (c, id) => new Truck { Id = id, Owner = owner, Route = { road.Id } },
                proposed => MagnateView.PlanConflicts(game, new[] { busy, idle }, proposed, owner).Any());
            Assert.IsEmpty(result);
            Assert.IsEmpty(idle.Route);
            Assert.AreEqual(cargo.Id, busy.PlannedCargo);
        }

        [Test]
        public void FleetPreviewUsesOnlyTheCurrentLegAndCopiesRoutes()
        {
            var cargo = new Cargo { Id = "load", From = "hub", To = "end" };
            var truck = new Truck { Id = 3, Owner = 1, Location = "other" };
            var approach = new List<string> { "road1" };
            var delivery = new List<string> { "road2" };
            var empty = MagnateView.PreviewTrip(truck, cargo, approach, delivery);
            Assert.IsNull(empty.PlannedCargo);
            Assert.AreEqual("hub", empty.Target);
            Assert.AreEqual("road1", empty.Route.Single());
            truck.Location = cargo.From;
            var loaded = MagnateView.PreviewTrip(truck, cargo, approach, delivery);
            Assert.AreEqual("load", loaded.PlannedCargo);
            Assert.AreEqual("end", loaded.Target);
            Assert.AreEqual("road2", loaded.Route.Single());
            loaded.Route.Clear();
            empty.Route.Clear();
            Assert.AreEqual(1, approach.Count);
            Assert.AreEqual(1, delivery.Count);
            Assert.IsNull(truck.PlannedCargo);
            Assert.IsEmpty(truck.Route);
        }

        [Test]
        public void PlanCombinesExistingAndSuggestedRoutesWithoutRecordingCommands()
        {
            var game = Match(false);
            int commands = game.CaptureCommandCheckpoint().commands.Length;
            int owner = game.CurrentPlayerIndex;
            var cargo = game.AllCargo.First();
            cargo.Kind = CargoKind.Oversized;
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && game.StepCost(r, owner) <= game.SpeedOf(cargo.Kind));
            var first = new Truck { Id = 1, Owner = owner, Location = cargo.From };
            var other = new Truck { Id = 2, Owner = owner, Route = { road.Id } };
            var fleet = new[] { first, other };
            var proposed = new Dictionary<int, Truck>
            {
                [1] = MagnateView.PreviewTrip(first, cargo, new List<string>(), new List<string> { road.Id })
            };
            var conflict = MagnateView.PlanConflicts(game, fleet, proposed, owner).Single();
            Assert.IsTrue(conflict.exclusive);
            Assert.AreEqual(2, conflict.load);
            Assert.AreSame(road, conflict.road);
            Assert.IsEmpty(first.Route);
            Assert.IsNull(first.PlannedCargo);
            other.Owner = 1 - owner;
            Assert.IsEmpty(MagnateView.PlanConflicts(game, fleet, proposed, owner));
            Assert.AreEqual(commands, game.CaptureCommandCheckpoint().commands.Length);
        }

        [Test]
        public void ExistingJamAloneDoesNotFlagAnUnrelatedSuggestion()
        {
            var game = Match(false);
            int owner = game.CurrentPlayerIndex;
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && game.StepCost(r, owner) <= game.Config.TruckSpeed);
            var fleet = Enumerable.Range(0, game.Capacity(road) + 1)
                .Select(i => new Truck { Id = i, Owner = owner, Route = { road.Id } }).ToList();
            var idle = new Truck { Id = 1000, Owner = owner };
            fleet.Add(idle);
            Assert.IsNotEmpty(MagnateView.FleetConflicts(game, fleet, owner));
            Assert.IsEmpty(MagnateView.PlanConflicts(game, fleet,
                new Dictionary<int, Truck> { [idle.Id] = idle }, owner));
        }

        [Test]
        public void FleetPlanReassignsFlexibleCargoWithoutDroppingUrgentTrips()
        {
            var a = new Cargo { Id = "a" };
            var b = new Cargo { Id = "b" };
            var c = new Cargo { Id = "c" };
            var choices = new Dictionary<Cargo, List<int>>
            {
                [a] = new List<int> { 2, 4 },
                [b] = new List<int> { 4, 9 },
                [c] = new List<int> { 2 }
            };
            var plan = MagnateView.FleetPlan(choices, _ => 0);
            Assert.AreEqual(4, plan[a]);
            Assert.AreEqual(9, plan[b]);
            Assert.AreEqual(2, plan[c]);
            Assert.AreEqual(-1, a.Truck);
            CollectionAssert.AreEqual(new[] { 2, 4 }, choices[a]);
        }

        [Test]
        public void FleetPlanUsesSlackThenValueThenStableId()
        {
            var urgent = new Cargo { Id = "u", Value = 1 };
            var high = new Cargo { Id = "a", Value = 8 };
            var tie = new Cargo { Id = "b", Value = 8 };
            var low = new Cargo { Id = "c", Value = 3 };
            var choices = new[] { low, tie, high, urgent }.ToDictionary(x => x, x => new List<int> { 4, 7 });
            var plan = MagnateView.FleetPlan(choices, c => c == urgent ? 0 : 1);
            Assert.AreEqual(2, plan.Count);
            Assert.AreEqual(4, plan[urgent]);
            Assert.AreEqual(7, plan[high]);
        }

        [Test]
        public void FleetPlanMatchesExhaustiveThreeTruckSchedules()
        {
            var loads = new[] { new Cargo { Id = "a" }, new Cargo { Id = "b" }, new Cargo { Id = "c" } };
            for (int mask = 0; mask < 512; mask++)
            {
                var choices = new Dictionary<Cargo, List<int>>();
                for (int i = 0; i < loads.Length; i++)
                    choices.Add(loads[i], Enumerable.Range(0, 3).Where(t => (mask & (1 << (i * 3 + t))) != 0).ToList());
                int Best(int index, int used)
                {
                    if (index == loads.Length) return 0;
                    int best = Best(index + 1, used);
                    foreach (int truck in choices[loads[index]])
                        if ((used & (1 << truck)) == 0)
                            best = System.Math.Max(best, 1 + Best(index + 1, used | (1 << truck)));
                    return best;
                }
                var plan = MagnateView.FleetPlan(choices, _ => 0);
                Assert.AreEqual(Best(0, 0), plan.Count);
                Assert.AreEqual(plan.Count, plan.Values.Distinct().Count());
                foreach (var pair in plan) Assert.IsTrue(choices[pair.Key].Contains(pair.Value));
            }
        }

        [Test]
        public void DispatchMarginNamesTheFirstBindingDeadline()
        {
            var cargo = new Cargo { SpawnRound = 10, Kind = CargoKind.Heavy };
            var storage = new MagnateView.PickupTiming(cargo, 12, 20, 4, 1, 2);
            Assert.AreEqual(1, storage.Slack);
            Assert.AreEqual("storage", storage.Limit);
            var end = new MagnateView.PickupTiming(cargo, 12, 15, 8, 1, 3);
            Assert.AreEqual(0, end.Slack);
            Assert.AreEqual("finish", end.Limit);
            cargo.Kind = CargoKind.Perishable;
            cargo.Norm = 5;
            var fresh = new MagnateView.PickupTiming(cargo, 12, 20, 8, 1, 1);
            Assert.AreEqual(2, fresh.Slack);
            Assert.AreEqual("fresh", fresh.Limit);
        }

        [Test]
        public void LastChanceExcludesLateBlockedAndUnassignedTripsWithoutAnEstimate()
        {
            var filter = MagnateView.RouteFilter.Now;
            Assert.IsTrue(MagnateView.MatchesRoute(filter, true, false, true, 0));
            Assert.IsFalse(MagnateView.MatchesRoute(filter, true, false, true, 1));
            Assert.IsFalse(MagnateView.MatchesRoute(filter, false, false, true, 0));
            Assert.IsFalse(MagnateView.MatchesRoute(filter, true));
            var cargo = new Cargo { SpawnRound = 1, Kind = CargoKind.Perishable, Norm = 2 };
            Assert.IsNull(new MagnateView.PickupTiming(cargo, 2, 20, 5, 1, 2).Slack);
            Assert.IsNull(new MagnateView.PickupTiming(cargo, 2, 20, 5, 1, null).Slack);
        }

        [Test]
        public void SlackEqualsMaximumSafeDelayOnUnchangedRoads()
        {
            foreach (var kind in new[] { CargoKind.Heavy, CargoKind.Perishable })
            for (int round = 9; round <= 20; round++)
            for (int approach = 0; approach <= 3; approach++)
            for (int trip = 1; trip <= 5; trip++)
            {
                var cargo = new Cargo { SpawnRound = 9, Kind = kind, Norm = 5 };
                MagnateView.PickupTiming At(int delay) =>
                    new MagnateView.PickupTiming(cargo, round + delay, 20, 7, approach, trip);
                var timing = At(0);
                Assert.AreEqual(timing.OnTime, timing.Slack.HasValue);
                if (!timing.Slack.HasValue) continue;
                Assert.IsTrue(At(timing.Slack.Value).OnTime);
                Assert.IsFalse(At(timing.Slack.Value + 1).OnTime);
            }
        }

        [Test]
        public void OnTimeFilterRequiresOpenRouteAndAnAvailableTrip()
        {
            var filter = MagnateView.RouteFilter.OnTime;
            Assert.IsFalse(MagnateView.MatchesRoute(filter, false, true, true));
            Assert.IsFalse(MagnateView.MatchesRoute(filter, true));
            Assert.IsTrue(MagnateView.MatchesRoute(filter, true, false, true));
            Assert.IsTrue(MagnateView.MatchesRoute(MagnateView.RouteFilter.Open, true, false, false));
        }

        [Test]
        public void DispatchChecksFreshnessStorageAndFinalRoundSeparately()
        {
            var cargo = new Cargo { SpawnRound = 14, Norm = 4, Kind = CargoKind.Perishable };
            bool Fits(int? empty, int? trip, int lifetime = 6) =>
                new MagnateView.PickupTiming(cargo, 16, 20, lifetime, empty, trip).OnTime;
            Assert.IsTrue(Fits(1, 2));
            Assert.IsFalse(Fits(1, 3));
            Assert.IsFalse(Fits(1, 2, 2));
            Assert.IsFalse(Fits(null, 1));
            Assert.IsFalse(Fits(1, null));
            cargo.Kind = CargoKind.Heavy;
            Assert.IsTrue(Fits(1, 4));
            Assert.IsFalse(Fits(1, 5));
        }

        [Test]
        public void ArrivalEstimateDoesNotSplitRoadsAcrossRounds()
        {
            Assert.AreEqual(0, MagnateView.TravelRounds(new int[0], 6));
            Assert.AreEqual(1, MagnateView.TravelRounds(new[] { 1, 2, 3 }, 6));
            Assert.AreEqual(3, MagnateView.TravelRounds(new[] { 4, 4, 4 }, 6));
            Assert.AreEqual(2, MagnateView.TravelRounds(new[] { 3, 3, 4, 2 }, 6));
            Assert.IsNull(MagnateView.TravelRounds(new[] { 2, 7, 1 }, 6));
            Assert.IsNull(MagnateView.TravelRounds(new[] { 0 }, 6));
        }

        [Test]
        public void DetourWaypointSkipsSharedApproach()
        {
            var map = Match(false).Map;
            var first = map.Roads.First(r => map.RoadsAt(r.B).Count >= 3);
            var branches = map.RoadsAt(first.B).Where(r => r.Id != first.Id).Take(2).ToArray();
            var original = new[] { first.Id, branches[0].Id };
            var alternative = new[] { first.Id, branches[1].Id };
            Assert.AreEqual(branches[1].OtherEnd(first.B),
                MagnateView.DetourWaypoint(map, first.A, original, alternative));
            Assert.IsNull(MagnateView.DetourWaypoint(map, first.A, original, original));
            Assert.IsNull(MagnateView.DetourWaypoint(map, first.A, original, new[] { "missing" }));
        }

        static (LogisticsGame game, Truck truck, Truck other) DetourExample()
        {
            var city = CityGenerator.Generate(42);
            foreach (var road in city.Map.Roads) city.PublicRoads.Add(road.Id);
            var rules = MagnateEconomyLesson.PreviewConfig();
            rules.OpeningBuildRound = rules.RandomFirstPlayer = false;
            rules.CapacityStreet = rules.CapacityWide = 1;
            var game = new LogisticsGame(city, new[] { "A", "B" }, new[] { false, false }, 197, rules, true);
            game.FinishBuild();
            var fleet = game.Trucks.Where(t => t.Owner == game.CurrentPlayerIndex).ToArray();
            foreach (var road in game.Map.Roads)
            {
                if (!game.Allowed(road, null) || road.Length > rules.TruckSpeed) continue;
                var traffic = new System.Collections.Generic.Dictionary<string, int> { [road.Id] = 1 };
                var path = game.FindRoute(fleet[0].Owner, road.A, road.B, null);
                var alternative = game.FindRoute(fleet[0].Owner, road.A, road.B, null, true, traffic);
                if (path == null || path.Count != 1 || path[0] != road.Id || alternative == null ||
                    alternative.Contains(road.Id)) continue;
                foreach (var t in fleet.Take(2))
                {
                    t.Location = road.A;
                    Assert.IsNull(game.PlanTruck(t.Id, null, road.B));
                }
                return (game, fleet[0], fleet[1]);
            }
            throw new System.InvalidOperationException("Missing detour fixture");
        }

        [Test]
        public void DetourPreviewIsReadOnlyAndAcceptRecordsTraffic()
        {
            var (game, truck, other) = DetourExample();
            int before = game.CaptureCommandCheckpoint().commands.Length;
            var offer = MagnateView.SuggestDetour(game, truck);
            Assert.IsNotNull(offer);
            Assert.AreEqual(1, offer.before);
            Assert.AreEqual(0, offer.after);
            Assert.AreEqual(before, game.CaptureCommandCheckpoint().commands.Length);
            CollectionAssert.AreEqual(offer.original, truck.Route);
            Assert.IsTrue(MagnateView.ApplyDetour(game, offer));
            CollectionAssert.AreEqual(offer.alternative, truck.Route);
            CollectionAssert.AreEqual(offer.original, other.Route);
            Assert.AreEqual(offer.target, truck.Target);
            var commands = game.CaptureCommandCheckpoint().commands;
            Assert.AreEqual(before + 1, commands.Length);
            Assert.AreEqual(other.Route.Single(), commands.Last().planned.Single().road);
            Assert.IsFalse(MagnateView.ApplyDetour(game, offer));
        }

        [Test]
        public void DetourRejectsChangedFleetAndRivals()
        {
            var (game, truck, other) = DetourExample();
            var offer = MagnateView.SuggestDetour(game, truck);
            var rival = game.Trucks.First(t => t.Owner != truck.Owner);
            rival.Route = truck.Route.ToList();
            Assert.IsNull(MagnateView.SuggestDetour(game, rival));
            Assert.AreEqual(1, MagnateView.OtherFleetTraffic(game, truck).Single().Value);
            game.ClearTruck(other.Id);
            Assert.IsEmpty(MagnateView.OtherFleetTraffic(game, truck));
            Assert.IsFalse(MagnateView.ApplyDetour(game, offer));
            CollectionAssert.AreEqual(offer.original, truck.Route);
            Assert.IsNull(MagnateView.SuggestDetour(game, truck));
        }

        [Test]
        public void ExclusiveLoadReservesTheWholeRoad()
        {
            var (game, truck, other) = DetourExample();
            game.Config.CapacityStreet = game.Config.CapacityWide = 4;
            var cargo = game.AllCargo.First();
            cargo.Kind = CargoKind.Oversized;
            other.PlannedCargo = cargo.Id;
            Assert.AreEqual(4, MagnateView.OtherFleetTraffic(game, truck).Single().Value);
            other.PlannedCargo = null;
            truck.PlannedCargo = cargo.Id;
            Assert.AreEqual(4, MagnateView.OtherFleetTraffic(game, truck).Single().Value);
        }

        [Test]
        public void ForecastCountsOnlyOwnedTrafficAboveCapacity()
        {
            var game = Match(false);
            game.FinishBuild();
            int commands = game.CaptureCommandCheckpoint().commands.Length;
            int owner = game.CurrentPlayerIndex;
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && game.StepCost(r, owner) <= game.Config.TruckSpeed);
            int capacity = game.Capacity(road);
            var fleet = Enumerable.Range(0, capacity + 1).Select(i => new Truck
            {
                Id = i, Location = road.A, Owner = i == capacity ? 1 - owner : owner, Route = { road.Id }
            }).ToArray();
            Assert.IsEmpty(MagnateView.FleetConflicts(game, fleet, owner));
            fleet.Last().Owner = owner;
            var conflict = MagnateView.FleetConflicts(game, fleet, owner).Single();
            Assert.AreSame(road, conflict.road);
            Assert.AreEqual(capacity + 1, conflict.load);
            Assert.IsFalse(conflict.exclusive);
            CollectionAssert.AreEqual(fleet, conflict.trucks);
            Assert.AreEqual(commands, game.CaptureCommandCheckpoint().commands.Length);
            Assert.IsTrue(fleet.All(t => t.Route.Single() == road.Id));
        }

        [Test]
        public void ForecastStopsAtUnbuiltRoadAndSpeedLimit()
        {
            var game = Match(false);
            int owner = game.CurrentPlayerIndex;
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id));
            var missing = game.Map.Roads.First(r => !game.IsBuilt(r.Id));
            var truck = new Truck { Owner = owner, Location = road.A, Route = { missing.Id, road.Id } };
            Assert.IsEmpty(game.PlannedRoads(truck));
            truck.Route = Enumerable.Repeat(road.Id, game.Config.TruckSpeed + 1).ToList();
            Assert.AreEqual(game.SpeedOf(truck) / game.StepCost(road, owner), game.PlannedRoads(truck).Count);
        }

        [Test]
        public void ForecastFlagsPlannedOversizedFreight()
        {
            var game = Match(false);
            int owner = game.CurrentPlayerIndex;
            var cargo = game.AllCargo.First();
            cargo.Kind = CargoKind.Oversized;
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && game.StepCost(r, owner) <= game.SpeedOf(cargo.Kind));
            var first = new Truck { Id = 1, Owner = owner, PlannedCargo = cargo.Id, Route = { road.Id } };
            var second = new Truck { Id = 2, Owner = owner, Route = { road.Id } };
            Assert.IsEmpty(MagnateView.FleetConflicts(game, new[] { first }, owner));
            Assert.IsTrue(MagnateView.FleetConflicts(game, new[] { first, second }, owner).Single().exclusive);
        }

        [TestCase(false, true, true, false, false, MagnatePhase.Build)]
        [TestCase(true, false, true, false, false, MagnatePhase.Build)]
        [TestCase(true, true, false, false, false, MagnatePhase.Build)]
        [TestCase(true, true, true, true, false, MagnatePhase.Plan)]
        [TestCase(true, true, true, true, true, MagnatePhase.Build)]
        [TestCase(true, true, true, false, true, MagnatePhase.GameOver)]
        public void CoachHiddenOutsideEligibleTurn(bool preview, bool enabled, bool human, bool blocked,
            bool movement, MagnatePhase phase)
        {
            Assert.AreEqual(MagnateEconomyCoach.Step.Hidden,
                MagnateEconomyCoach.Choose(preview, enabled, human, blocked, movement, phase, false, 1, false, false));
        }

        [TestCase(MagnatePhase.Build, true, 1, false, false, false, MagnateEconomyCoach.Step.OpeningRoad, null)]
        [TestCase(MagnatePhase.Build, true, 0, false, false, false, MagnateEconomyCoach.Step.OpeningDone, "next")]
        [TestCase(MagnatePhase.Build, false, 0, false, false, false, MagnateEconomyCoach.Step.Build, "next")]
        [TestCase(MagnatePhase.Plan, false, 0, false, false, false, MagnateEconomyCoach.Step.SelectTruck, "truck")]
        [TestCase(MagnatePhase.Plan, false, 0, false, true, false, MagnateEconomyCoach.Step.PlanCargo, "cargo")]
        [TestCase(MagnatePhase.Plan, false, 0, true, true, false, MagnateEconomyCoach.Step.FinishPlanning, "done")]
        [TestCase(MagnatePhase.Plan, false, 0, true, false, false, MagnateEconomyCoach.Step.FinishPlanning, "done")]
        [TestCase(MagnatePhase.Build, false, 0, true, true, true, MagnateEconomyCoach.Step.Watch, null)]
        public void CoachFollowsRealPhaseWithoutRequiringRandomEconomicEvents(MagnatePhase phase, bool opening,
            int roads, bool plan, bool selected, bool movement, MagnateEconomyCoach.Step expected, string highlight)
        {
            var step = MagnateEconomyCoach.Choose(true, true, true, false, movement, phase, opening, roads, plan, selected);
            Assert.AreEqual(expected, step);
            Assert.AreEqual(highlight, MagnateEconomyCoach.Highlight(step));
        }

        static LogisticsGame Match(bool opening, int? rounds = null)
        {
            var c = MagnateEconomyLesson.PreviewConfig();
            c.OpeningBuildRound = opening;
            if (rounds.HasValue) c.Rounds = rounds.Value;
            c.RandomFirstPlayer = false;
            return new LogisticsGame(CityGenerator.Generate(42), new[] { "A", "B" }, new[] { false, false }, 197, c, true);
        }

        [Test]
        public void PickupEligibilityRejectsCommittedAndRivalTrucks()
        {
            var t = new Truck { Owner = 0 };
            Assert.IsTrue(MagnateView.IdleTruck(t, 0));
            Assert.IsFalse(MagnateView.IdleTruck(t, 1));
            t.Cargo = "loaded";
            Assert.IsFalse(MagnateView.IdleTruck(t, 0));
            t.Cargo = null;
            t.PlannedCargo = "reserved";
            Assert.IsFalse(MagnateView.IdleTruck(t, 0));
            Assert.AreSame(t, MagnateView.AssignedPickup(new[] { t }, 0, "reserved"));
            Assert.IsNull(MagnateView.AssignedPickup(new[] { t }, 1, "reserved"));
            t.PlannedCargo = null;
            t.Target = "hub";
            Assert.IsFalse(MagnateView.IdleTruck(t, 0));
            t.Target = null;
            t.Route.Add("link");
            Assert.IsFalse(MagnateView.IdleTruck(t, 0));
        }

        [Test]
        public void PickupComparisonKeepsItineraryAndCommandHistoryIntact()
        {
            var game = Match(false);
            var fleet = game.Trucks.Where(t => t.Owner == game.CurrentPlayerIndex).ToList();
            var local = fleet.First();
            var other = fleet.Last();
            Assert.AreNotSame(local, other);
            var cargo = new Cargo { Id = "test", From = local.Location, To = other.Location };
            Assert.IsEmpty(MagnateView.PickupOptions(game, cargo, local.Id));
            game.FinishBuild();
            int commands = game.CaptureCommandCheckpoint().commands.Length;
            other.PlannedCargo = "existing";
            var options = MagnateView.PickupOptions(game, cargo, other.Id);
            Assert.AreSame(local, options.First().truck);
            Assert.IsEmpty(options.First().path);
            Assert.IsFalse(options.Any(x => x.truck == other));
            Assert.AreEqual("existing", other.PlannedCargo);
            local.PlannedCargo = cargo.Id;
            Assert.IsEmpty(MagnateView.PickupOptions(game, cargo, other.Id));
            Assert.AreEqual(commands, game.CaptureCommandCheckpoint().commands.Length);
        }

        [Test]
        public void JournalRetainsRoundAndUnreadBoundaryWhenFull()
        {
            var log = new System.Collections.Generic.List<(int round, string text)>();
            int seen = 0;
            for (int i = 0; i < MagnateView.JournalLimit; i++)
                seen = MagnateView.AppendJournal(log, seen, i / 20 + 1, i.ToString());
            Assert.AreEqual(0, seen);
            seen = MagnateView.AppendJournal(log, log.Count, 21, "next");
            Assert.AreEqual(MagnateView.JournalLimit, log.Count);
            Assert.AreEqual(1, log.Count - seen);
            Assert.AreEqual("1", log[0].text);
            Assert.AreEqual(21, log[seen].round);
            Assert.AreEqual("next", log[seen].text);
            Assert.AreEqual(0, MagnateView.AppendJournal(log, 0, 21, "last"));
        }

        [Test]
        public void OrderCargoChecksKindAndAvailabilityForEachCompany()
        {
            var order = new LogisticsContract { Kind = CargoKind.Heavy };
            var item = new Cargo { Kind = CargoKind.Regular };
            Assert.IsFalse(MagnateView.MatchesOrder(order, 0, item));
            item.Kind = CargoKind.Heavy;
            Assert.IsTrue(MagnateView.MatchesOrder(order, 0, item));
            order.Winner = 0;
            Assert.IsFalse(MagnateView.MatchesOrder(order, 0, item));
            Assert.IsTrue(MagnateView.MatchesOrder(order, 1, item));
            order.Second = 1;
            Assert.IsFalse(MagnateView.MatchesOrder(order, 2, item));
        }

        [Test]
        public void AnyKindOrderExcludesCargoAlreadyMoving()
        {
            var order = new LogisticsContract();
            var item = new Cargo { Kind = CargoKind.Perishable, Truck = 0 };
            Assert.IsFalse(MagnateView.MatchesOrder(order, 1, item));
            item.Truck = -1;
            Assert.IsTrue(MagnateView.MatchesOrder(order, 1, item));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CargoFiltersPartitionTheList(bool open)
        {
            Assert.IsTrue(MagnateView.MatchesRoute(MagnateView.RouteFilter.All, open));
            Assert.AreEqual(open, MagnateView.MatchesRoute(MagnateView.RouteFilter.Open, open));
            Assert.AreEqual(!open, MagnateView.MatchesRoute(MagnateView.RouteFilter.Blocked, open));
        }

        [Test]
        public void DeadlineSortKeepsOverdueCargoFirstAndOrdinaryCargoLast()
        {
            var cargo = new Cargo { Kind = CargoKind.Perishable, SpawnRound = 2, Norm = 3 };
            Assert.AreEqual(-1, MagnateView.CargoPriority(cargo, 6));
            Assert.AreEqual(2, MagnateView.CargoPriority(cargo, 3));
            cargo.Kind = CargoKind.Regular;
            Assert.AreEqual(int.MaxValue, MagnateView.CargoPriority(cargo, 6));
        }

        [TestCase(CargoKind.Heavy)]
        [TestCase(CargoKind.Oversized)]
        public void PlannerPricesBothStepsAndSkipsRivalStreets(CargoKind cargo)
        {
            var game = Match(false);
            var road = game.Map.Roads.First(r => !game.IsBuilt(r.Id) && !game.IsWide(r) &&
                game.GetRoadConstructionBlocker(r) == null && !game.IsClosed(r.Id));
            int player = game.CurrentPlayerIndex;
            Assert.AreEqual(game.BuildCost(road) + game.UpgradeCost(road), game.RoutePreparationCost(player, road, cargo));
            Assert.IsNull(game.BuildOrUpgrade(road.Id));
            Assert.AreEqual(game.UpgradeCost(road), game.RoutePreparationCost(player, road, cargo));
            Assert.IsNull(game.RoutePreparationCost(1 - player, road, cargo));
            Assert.AreEqual(0, game.RoutePreparationCost(1 - player, road, CargoKind.Regular));
            game.FinishBuild();
            game.FinishPlanning();
            Assert.AreNotEqual(player, game.CurrentPlayerIndex);
            var route = MagnateView.ConstructionRoute(game, road.A, road.B, cargo, out _);
            if (route != null) CollectionAssert.DoesNotContain(route, road.Id);
        }

        [TestCase(CargoKind.Heavy)]
        [TestCase(CargoKind.Oversized)]
        public void PlanItemizesBuildingThenWidening(CargoKind kind)
        {
            var game = Match(false);
            var road = game.Map.Roads.First(r => !game.IsBuilt(r.Id) && !game.IsWide(r) &&
                game.GetRoadConstructionBlocker(r) == null && !game.IsClosed(r.Id));
            var route = new[] { road.Id };
            int points = game.CurrentPlayer.BuildPoints;
            var work = MagnateView.ConstructionSteps(game, route, kind).Single();
            Assert.AreEqual(game.BuildCost(road), work.build);
            Assert.AreEqual(game.UpgradeCost(road), work.upgrade);
            Assert.AreEqual(points, game.CurrentPlayer.BuildPoints);
            Assert.AreEqual(0, MagnateView.ConstructionSteps(game, route, CargoKind.Regular).Single().upgrade);
            Assert.IsNull(game.BuildOrUpgrade(road.Id));
            Assert.AreEqual(0, MagnateView.ConstructionSteps(game, route, kind).Single().build);
            Assert.IsEmpty(MagnateView.ConstructionSteps(game, route, CargoKind.Regular));
        }

        [Test]
        public void PickupForecastUsesNextPlanningRoundAfterEmptyApproach()
        {
            var cargo = new Cargo { SpawnRound = 1, Kind = CargoKind.Regular };
            var here = new MagnateView.PickupTiming(cargo, 3, 20, 6, 0, 1);
            Assert.AreEqual(3, here.Pickup);
            Assert.AreEqual(3, here.Delivery);
            var empty = new MagnateView.PickupTiming(cargo, 3, 20, 6, 2, 3);
            Assert.AreEqual(5, empty.Pickup);
            Assert.AreEqual(7, empty.Delivery);
            Assert.IsTrue(empty.InTime);
            Assert.AreEqual(0, empty.Late);
        }

        [Test]
        public void WaitingCargoExpiresOnlyAfterItsFinalPickupRound()
        {
            var cargo = new Cargo { SpawnRound = 4, Kind = CargoKind.Regular };
            var last = new MagnateView.PickupTiming(cargo, 8, 20, 6, 2, 4);
            Assert.AreEqual(10, last.LastPickup);
            Assert.AreEqual(13, last.Delivery);
            Assert.IsTrue(last.InTime);
            var missed = new MagnateView.PickupTiming(cargo, 8, 20, 6, 3, 1);
            Assert.IsTrue(missed.Expires);
            Assert.IsFalse(missed.InTime);
            var zero = new MagnateView.PickupTiming(cargo, 4, 20, 0, 0, 2);
            Assert.IsTrue(zero.InTime);
        }

        [Test]
        public void PerishablePenaltyAndMatchEndAreIndependent()
        {
            var cargo = new Cargo { SpawnRound = 14, Norm = 4, Kind = CargoKind.Perishable };
            var timely = new MagnateView.PickupTiming(cargo, 16, 20, 6, 0, 3);
            Assert.AreEqual(0, timely.Late);
            var final = new MagnateView.PickupTiming(cargo, 16, 20, 6, 1, 4);
            Assert.AreEqual(20, final.Delivery);
            Assert.AreEqual(2, final.Late);
            Assert.IsTrue(final.InTime);
            var missed = new MagnateView.PickupTiming(cargo, 16, 20, 6, 1, 5);
            Assert.IsTrue(missed.TooLate);
            Assert.IsFalse(missed.Expires);
            Assert.IsFalse(missed.InTime);
        }

        [Test]
        public void PickupForecastDoesNotInventArrivalForBlockedRoads()
        {
            var cargo = new Cargo { SpawnRound = 1 };
            var blocked = new MagnateView.PickupTiming(cargo, 1, 20, 6, 2, null);
            Assert.AreEqual(3, blocked.Pickup);
            Assert.IsNull(blocked.Delivery);
            Assert.IsFalse(blocked.InTime);
            var noApproach = new MagnateView.PickupTiming(cargo, 1, 20, 6, null, 2);
            Assert.IsNull(noApproach.Pickup);
            Assert.IsNull(noApproach.Delivery);
            Assert.IsFalse(noApproach.InTime);
            var longRoad = MagnateView.TravelRounds(new[] { 4, 4, 4 }, 6);
            var estimate = new MagnateView.PickupTiming(cargo, 2, 20, 6, longRoad, 1);
            Assert.AreEqual(5, estimate.Delivery);
        }

        [Test]
        public void ComparingLinksCountsEachWaitingShipmentOncePerAction()
        {
            var city = CityGenerator.Generate(42);
            city.PublicRoads.Clear();
            var config = MagnateEconomyLesson.PreviewConfig();
            config.OpeningBuildRound = false;
            var game = new LogisticsGame(city, new[] { "A", "B" }, new[] { false, false }, 197, config, true);
            game.CurrentPlayer.BuildPoints = 30;
            var roads = game.Map.Roads.Where(r => !game.IsBuilt(r.Id) && new MagnateView.LinkQuote(game, r).Valid(game));
            var first = roads.First();
            var second = roads.First(r => r.A != first.A && r.B != first.A && r.A != first.B && r.B != first.B);
            var cargo = new[]
            {
                new Cargo { Id = "a", From = first.A, To = first.B, Kind = CargoKind.Regular, Value = 9 },
                new Cargo { Id = "b", From = first.B, To = first.A, Kind = CargoKind.Regular, Value = 6 },
                new Cargo { Id = "c", From = second.A, To = second.B, Kind = CargoKind.Perishable,
                    SpawnRound = game.Round, Norm = 1, Value = 5 },
                new Cargo { Id = "d", From = second.A, To = second.B, Truck = 2, Value = 100 }
            };
            var links = MagnateView.CompareLinks(game, new[] { first, second, first }, "c", cargo);
            Assert.AreEqual(2, links.Count);
            Assert.AreEqual(2, links[0].Count);
            Assert.AreEqual(15, links[0].Value);
            Assert.IsFalse(links[0].OpensSelected);
            Assert.AreEqual(1, links[1].UrgentCount);
            Assert.AreEqual(5, links[1].Value);
            Assert.IsTrue(links[1].OpensSelected);
            Assert.AreEqual(first.Id, MagnateView.RankLinks(links, MagnateView.LinkOrder.Reach).First().Quote.Id);
            Assert.AreEqual(second.Id, MagnateView.RankLinks(links, MagnateView.LinkOrder.Urgent).First().Quote.Id);
            Assert.AreEqual(links.Min(x => x.Quote.Cost),
                MagnateView.RankLinks(links, MagnateView.LinkOrder.Cost).First().Quote.Cost);
            Assert.AreEqual(30, game.CurrentPlayer.BuildPoints);
            Assert.IsFalse(game.IsBuilt(first.Id));
            Assert.IsFalse(game.IsBuilt(second.Id));
        }

        [Test]
        public void ComparisonRespectsOpeningLimitsAndKeepsRouteOrderForTies()
        {
            var game = Match(true);
            game.CurrentPlayer.BuildPoints = 30;
            var locked = game.Map.Roads.First(r => game.IsPublic(r.Id) && !game.IsWide(r));
            var available = game.Map.Roads.First(r => !game.IsBuilt(r.Id) && new MagnateView.LinkQuote(game, r).Valid(game));
            var links = MagnateView.CompareLinks(game, new[] { locked, available }, "a", new Cargo[0]);
            foreach (MagnateView.LinkOrder order in System.Enum.GetValues(typeof(MagnateView.LinkOrder)))
            {
                var result = MagnateView.RankLinks(links, order).ToList();
                Assert.IsTrue(result[0].Available);
                Assert.IsFalse(result[1].Available);
                Assert.AreEqual(0, result[1].Value);
                Assert.AreEqual(2, result[0].Position);
            }
            var quote = links[1].Quote;
            var tied = new[] { new MagnateView.LinkImpact(quote, 2, true, null, new Cargo[0], game.Round),
                new MagnateView.LinkImpact(quote, 1, true, null, new Cargo[0], game.Round) };
            Assert.AreEqual(1, MagnateView.RankLinks(tied, MagnateView.LinkOrder.Cost).First().Position);
            Assert.AreEqual(locked.Id, links[0].Quote.Id);
        }

        [Test]
        public void ConstructionImpactMatchesActualRoutesAfterOneAction()
        {
            // Compare the preview with the normal route finder, including reverse travel,
            // wide freight and endpoints beyond the road being purchased.
            foreach (bool upgrade in new[] { false, true })
            {
                var game = Match(false);
                game.CurrentPlayer.BuildPoints = 30;
                var road = game.Map.Roads.First(r => game.IsBuilt(r.Id) == upgrade && !game.IsWide(r) &&
                    (!upgrade || game.IsPublic(r.Id)) && new MagnateView.LinkQuote(game, r).Valid(game));
                var quote = new MagnateView.LinkQuote(game, road);
                var waiting = new System.Collections.Generic.List<Cargo>();
                foreach (var kind in new[] { CargoKind.Heavy, CargoKind.Oversized, CargoKind.Regular, CargoKind.Perishable })
                foreach (string end in new[] { road.B, game.Hubs.First().LocationId })
                {
                    waiting.Add(new Cargo { Id = "out" + waiting.Count, From = road.A, To = end, Kind = kind });
                    waiting.Add(new Cargo { Id = "back" + waiting.Count, From = end, To = road.A, Kind = kind });
                }
                waiting.Add(new Cargo { Id = "loaded", From = road.A, To = road.B, Kind = CargoKind.Heavy, Truck = 4 });
                bool Open(Cargo c) => game.FindRoute(game.CurrentPlayerIndex, c.From, c.To, c.Kind) != null;
                var blocked = waiting.Where(c => c.Truck < 0 && !Open(c)).ToList();
                var predicted = MagnateView.NewlyConnectedCargo(game, quote, waiting);
                Assert.AreEqual(30, game.CurrentPlayer.BuildPoints);
                Assert.IsTrue(quote.Valid(game));
                Assert.IsNull(game.BuildOrUpgrade(road.Id));
                CollectionAssert.AreEquivalent(blocked.Where(Open).ToList(), predicted);
                Assert.IsEmpty(MagnateView.NewlyConnectedCargo(game, quote, waiting));
            }
        }

        [Test]
        public void ImpactExcludesLiveRoutesAndOrdersUrgentShipmentsFirst()
        {
            var city = CityGenerator.Generate(42);
            city.PublicRoads.Clear();
            var config = MagnateEconomyLesson.PreviewConfig();
            config.OpeningBuildRound = false;
            var game = new LogisticsGame(city, new[] { "A", "B" }, new[] { false, false }, 197, config, true);
            game.CurrentPlayer.BuildPoints = 30;
            foreach (var road in game.Map.Roads.Where(r => !game.IsBuilt(r.Id)))
            {
                var quote = new MagnateView.LinkQuote(game, road);
                if (!quote.Valid(game) || game.FindRoute(quote.Player, road.A, road.B, CargoKind.Regular) != null) continue;
                var a = new Cargo { Id = "a", From = road.A, To = road.B, Value = 9, Kind = CargoKind.Regular };
                var b = new Cargo { Id = "b", From = road.B, To = road.A, Value = 3, Kind = CargoKind.Perishable };
                var c = new Cargo { Id = "c", From = road.A, To = road.A, Value = 12 };
                var result = MagnateView.NewlyConnectedCargo(game, quote, new[] { a, c, b });
                CollectionAssert.AreEqual(new[] { b, a }, result);
                game.CurrentPlayer.BuildPoints = 0;
                Assert.IsEmpty(MagnateView.NewlyConnectedCargo(game, quote, new[] { a, b }));
                game.CurrentPlayer.BuildPoints = 30;
                Assert.IsNull(game.BuildOrUpgrade(road.Id));
                Assert.IsNotNull(game.FindRoute(quote.Player, a.From, a.To, a.Kind));
                Assert.IsNotNull(game.FindRoute(quote.Player, b.From, b.To, b.Kind));
                return;
            }
            Assert.Fail("Expected a road joining disconnected areas");
        }

        [Test]
        public void BudgetPricesPublicHighwaysAtTheExactThreshold()
        {
            var game = Match(false);
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && !game.IsWide(r));
            var route = new System.Collections.Generic.List<string> { road.Id };
            game.CurrentPlayer.BuildPoints = 3;
            var quote = new MagnateView.RouteBudget(game, route, CargoKind.Heavy);
            Assert.AreEqual(4, quote.Cost);
            Assert.AreEqual(1, quote.Missing);
            Assert.AreEqual(1, quote.Actions);
            Assert.IsFalse(quote.CanFinish);
            game.CurrentPlayer.BuildPoints++;
            Assert.IsTrue(new MagnateView.RouteBudget(game, route, CargoKind.Oversized).CanFinish);
            Assert.IsFalse(new MagnateView.RouteBudget(game, route, CargoKind.Regular).CanFinish);
            Assert.AreEqual(4, game.CurrentPlayer.BuildPoints);
            Assert.IsFalse(game.IsHighway(road.Id));
        }

        [Test]
        public void BudgetRejectsOpeningUpgradeEvenWithEnoughPoints()
        {
            var game = Match(true);
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && !game.IsWide(r));
            var route = new System.Collections.Generic.List<string> { road.Id };
            game.CurrentPlayer.BuildPoints = 20;
            var quote = new MagnateView.RouteBudget(game, route, CargoKind.Oversized);
            Assert.IsTrue(quote.OpeningLimit);
            Assert.AreEqual(0, quote.Missing);
            Assert.IsFalse(quote.CanFinish);
            Assert.IsFalse(new MagnateView.RouteBudget(game, null, CargoKind.Heavy).Feasible);
            Assert.IsFalse(MagnateView.MatchesRoute(MagnateView.RouteFilter.Buildable, false, false));
            Assert.IsFalse(MagnateView.MatchesRoute(MagnateView.RouteFilter.Buildable, true, true));
            Assert.IsTrue(MagnateView.MatchesRoute(MagnateView.RouteFilter.Buildable, false, true));
        }

        [Test]
        public void BudgetCountsBuildingAndWideningSeparately()
        {
            var game = Match(false);
            game.CurrentPlayer.BuildPoints = 30;
            var road = game.Map.Roads.First(r => !game.IsBuilt(r.Id) && !game.IsWide(r)
                && game.RoutePreparationCost(game.CurrentPlayerIndex, r, CargoKind.Heavy).HasValue);
            var route = new System.Collections.Generic.List<string> { road.Id };
            var quote = new MagnateView.RouteBudget(game, route, CargoKind.Heavy);
            Assert.AreEqual(2, quote.Actions);
            Assert.AreEqual(game.BuildCost(road) + game.UpgradeCost(road), quote.Cost);
            Assert.IsTrue(quote.CanFinish);
            Assert.IsNull(game.BuildOrUpgrade(road.Id));
            var after = new MagnateView.RouteBudget(game, route, CargoKind.Heavy);
            Assert.AreEqual(1, after.Actions);
            Assert.AreEqual(game.UpgradeCost(road), after.Cost);
        }

        [Test]
        public void PublicLinkQuoteRequiresExactBalanceAndExpiresAfterUpgrade()
        {
            var game = Match(false);
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && !game.IsWide(r));
            game.CurrentPlayer.BuildPoints = 4;
            var quote = new MagnateView.LinkQuote(game, road);
            Assert.IsTrue(quote.Valid(game));
            Assert.AreEqual(4, quote.Cost);
            Assert.IsTrue(quote.Upgrade);
            game.CurrentPlayer.BuildPoints = 5;
            Assert.IsFalse(quote.Valid(game));
            game.CurrentPlayer.BuildPoints = 4;
            Assert.IsNull(game.BuildOrUpgrade(quote.Id));
            Assert.AreEqual(0, game.CurrentPlayer.BuildPoints);
            game.CurrentPlayer.BuildPoints = 4;
            Assert.IsFalse(quote.Valid(game));
            Assert.IsTrue(game.IsPublic(quote.Id));
        }

        [Test]
        public void PublicLinkQuoteRespectsOpeningAndInsufficientPoints()
        {
            foreach (bool opening in new[] { false, true })
            {
                var game = Match(opening);
                var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && !game.IsWide(r));
                int balance = opening ? 10 : 3;
                game.CurrentPlayer.BuildPoints = balance;
                Assert.IsFalse(new MagnateView.LinkQuote(game, road).Valid(game));
                Assert.AreEqual(balance, game.CurrentPlayer.BuildPoints);
            }
        }

        [Test]
        public void QuoteOnlyAppliesToUncollectedBlockedCargo()
        {
            var game = Match(false);
            game.CurrentPlayer.BuildPoints = 30;
            foreach (var road in game.Map.Roads)
            {
                if (game.FindRoute(game.CurrentPlayerIndex, road.A, road.B, CargoKind.Heavy) != null) continue;
                var route = MagnateView.ConstructionRoute(game, road.A, road.B, CargoKind.Heavy, out _);
                if (route == null) continue;
                var step = MagnateView.ConstructionSteps(game, route, CargoKind.Heavy).FirstOrDefault();
                if (step.road == null) continue;
                var quote = new MagnateView.LinkQuote(game, step.road);
                var cargo = new Cargo { From = road.A, To = road.B, Kind = CargoKind.Heavy };
                Assert.IsTrue(MagnateView.StillNeeded(game, cargo, quote));
                Assert.IsFalse(MagnateView.StillNeeded(game, null, quote));
                cargo.Truck = 1;
                Assert.IsFalse(MagnateView.StillNeeded(game, cargo, quote));
                Assert.AreEqual(30, game.CurrentPlayer.BuildPoints);
                return;
            }
            Assert.Fail("Expected a blocked heavy route");
        }

        [Test]
        public void PublicUpgradeLeavesThePlanAfterConstruction()
        {
            var game = Match(false);
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && !game.IsWide(r));
            var route = new[] { road.Id };
            var work = MagnateView.ConstructionSteps(game, route, CargoKind.Heavy).Single();
            Assert.AreEqual(0, work.build);
            Assert.AreEqual(4, work.upgrade);
            Assert.IsNull(game.BuildOrUpgrade(road.Id));
            Assert.IsEmpty(MagnateView.ConstructionSteps(game, route, CargoKind.Heavy));
            Assert.IsTrue(game.IsPublic(road.Id));
        }

        [Test]
        public void PlannerRepricesPublicLinkWithoutSpendingOrChangingOwnership()
        {
            var game = Match(false);
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && !game.IsWide(r));
            int player = game.CurrentPlayerIndex, points = game.CurrentPlayer.BuildPoints;
            Assert.AreEqual(4, game.RoutePreparationCost(player, road, CargoKind.Heavy));
            var route = MagnateView.ConstructionRoute(game, road.A, road.B, CargoKind.Heavy, out int cost);
            Assert.IsNotEmpty(route);
            Assert.That(cost, Is.InRange(1, 4));
            Assert.AreEqual(cost, route.Sum(id => game.RoutePreparationCost(player, game.Map.GetRoad(id), CargoKind.Heavy).Value));
            Assert.AreEqual(points, game.CurrentPlayer.BuildPoints);
            Assert.IsFalse(game.IsHighway(road.Id));
            Assert.IsNull(game.BuildOrUpgrade(road.Id));
            MagnateView.ConstructionRoute(game, road.A, road.B, CargoKind.Heavy, out int after);
            Assert.AreEqual(0, after);
            Assert.IsTrue(game.IsPublic(road.Id));
        }

        [Test]
        public void PublicHighwayIsSharedFreeAndSurvivesReplay()
        {
            var game = Match(false);
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id) && !game.IsWide(r));
            int before = game.CurrentPlayer.BuildPoints;
            Assert.IsNull(game.FindRoute(0, road.A, road.B, CargoKind.Heavy));
            Assert.IsNull(game.GetRoadConstructionBlocker(road));
            Assert.IsNull(game.BuildOrUpgrade(road.Id));
            Assert.AreEqual(before - 4, game.CurrentPlayer.BuildPoints);
            Assert.IsNotNull(game.BuildOrUpgrade(road.Id));
            Assert.AreEqual(before - 4, game.CurrentPlayer.BuildPoints);
            var restored = LogisticsGame.RestoreCommandCheckpoint(game.CaptureCommandCheckpoint());
            Assert.IsTrue(restored.IsPublic(road.Id));
            Assert.IsTrue(restored.IsHighway(road.Id));
            Assert.AreEqual(restored.Config.CapacityHighway, restored.Capacity(road));
            foreach (int seat in new[] { 0, 1 })
            {
                var route = restored.FindRoute(seat, road.A, road.B, CargoKind.Oversized);
                CollectionAssert.AreEqual(new[] { road.Id }, route);
                Assert.AreEqual(0, restored.RouteTolls(seat, route));
            }
        }

        [TestCase(CargoKind.Heavy)]
        [TestCase(CargoKind.Oversized)]
        public void UpgradedStreetUnlocksPickup(CargoKind kind)
        {
            var game = Match(false);
            var truck = game.Trucks.First(t => t.Owner == game.CurrentPlayerIndex);
            var road = game.Map.RoadsAt(truck.Location).First(r => game.IsPublic(r.Id) && !game.IsWide(r));
            var cargo = game.AllCargo.First(c => c.From == truck.Location);
            cargo.Kind = kind;
            cargo.To = road.OtherEnd(truck.Location);
            Assert.IsNull(game.FindRoute(truck.Owner, cargo.From, cargo.To, kind));
            Assert.IsNull(game.BuildOrUpgrade(road.Id));
            game.FinishBuild();
            Assert.IsNull(game.PlanTruck(truck.Id, cargo.Id, null));
            Assert.AreEqual(cargo.Id, truck.PlannedCargo);
            CollectionAssert.AreEqual(new[] { road.Id }, truck.Route);
        }

        [Test]
        public void PublicUpgradeRespectsOpeningBudgetAndPhase()
        {
            var game = Match(true);
            Assert.AreEqual(20, game.TotalRounds);
            var road = game.Map.Roads.First(r => game.IsPublic(r.Id));
            int points = game.CurrentPlayer.BuildPoints;
            Assert.IsNotNull(game.BuildOrUpgrade(road.Id));
            Assert.AreEqual(points, game.CurrentPlayer.BuildPoints);
            game.FinishBuild();
            game.FinishBuild();
            game.CurrentPlayer.BuildPoints = 3;
            Assert.IsNotNull(game.GetRoadConstructionBlocker(road));
            Assert.IsNotNull(game.BuildOrUpgrade(road.Id));
            Assert.AreEqual(3, game.CurrentPlayer.BuildPoints);
            game.CurrentPlayer.BuildPoints = 4;
            game.FinishBuild();
            Assert.IsNotNull(game.BuildOrUpgrade(road.Id));
            Assert.IsFalse(game.IsHighway(road.Id));
        }

        [Test]
        public void PreviousSeasonRestoresWithOriginalLength()
        {
            var game = Match(true, 15);
            var restored = LogisticsGame.RestoreCommandCheckpoint(game.CaptureCommandCheckpoint());
            Assert.AreEqual(16, restored.TotalRounds);
        }

        [Test]
        public void OpeningRoadObservationOnlyAdvancesAfterAcceptedConstruction()
        {
            var game = Match(true);
            Assert.AreEqual(MagnateEconomyCoach.Step.OpeningRoad, MagnateEconomyCoach.Observe(game, true, true, true, false, false, -1));
            Assert.IsNotNull(game.BuildOrUpgrade("missing-road"));
            Assert.AreEqual(MagnateEconomyCoach.Step.OpeningRoad, MagnateEconomyCoach.Observe(game, true, true, true, false, false, -1));
            var road = game.Map.Roads.First(r => !game.IsBuilt(r.Id) && game.GetRoadConstructionBlocker(r) == null);
            Assert.IsNull(game.BuildOrUpgrade(road.Id));
            Assert.AreEqual(MagnateEconomyCoach.Step.OpeningDone, MagnateEconomyCoach.Observe(game, true, true, true, false, false, -1));
        }

        [Test]
        public void RouteObservationUsesOnlyActiveSeatAndReactsToClearAndRestore()
        {
            var game = Match(false);
            game.FinishBuild();
            var truck = game.Trucks.First(t => t.Owner == game.CurrentPlayerIndex);
            var rival = game.Trucks.First(t => t.Owner != game.CurrentPlayerIndex);
            MagnateEconomyCoach.Step Observe(int selected) => MagnateEconomyCoach.Observe(game, true, true, true, false, false, selected);
            Assert.AreEqual(MagnateEconomyCoach.Step.SelectTruck, Observe(rival.Id));
            Assert.AreEqual(MagnateEconomyCoach.Step.PlanCargo, Observe(truck.Id));
            var target = game.Map.RoadsAt(truck.Location).First(r => game.IsPublic(r.Id)).OtherEnd(truck.Location);
            Assert.IsNull(game.PlanTruck(truck.Id, null, target));
            Assert.AreEqual(MagnateEconomyCoach.Step.FinishPlanning, Observe(truck.Id));
            var restored = LogisticsGame.RestoreCommandCheckpoint(game.CaptureCommandCheckpoint());
            Assert.AreEqual(MagnateEconomyCoach.Step.FinishPlanning,
                MagnateEconomyCoach.Observe(restored, true, true, true, false, false, -1));
            game.ClearTruck(truck.Id);
            Assert.AreEqual(MagnateEconomyCoach.Step.PlanCargo, Observe(truck.Id));
            Assert.IsNull(game.PlanTruck(truck.Id, null, target));
            game.FinishPlanning();
            game.FinishBuild();
            Assert.AreNotEqual(truck.Owner, game.CurrentPlayerIndex);
            Assert.AreEqual(MagnateEconomyCoach.Step.SelectTruck, Observe(truck.Id));
        }

        [Test]
        public void ExamplesDeepLinkOpensOnlyForActiveMagnateEconomy()
        {
            var preview = MenuRulesPage.BuildForGame(new GameConfig(), () => { }, GameMode.Magnate,
                MagnateEconomyLesson.PreviewConfig(), economyExamples: true);
            foreach (string topic in new[] { "traffic", "production", "queue", "demand" })
                Assert.IsNotNull(preview.Q("magnate-economy-lesson-" + topic));
            var legacy = MenuRulesPage.BuildForGame(new GameConfig(), () => { }, GameMode.Magnate,
                MagnateConfig.For(MagnateDifficulty.Normal), economyExamples: true);
            Assert.IsNull(legacy.Q("magnate-economy-lesson-traffic"));
        }

        [Test]
        public void CoachObservationNeverChangesRecordedMatchOrBotDecisionStream()
        {
            var game = Match(true);
            var rng = new MagnateBotRandom();
            int limit = game.TotalRounds * game.Players.Count * 2 + 1;
            while (game.Phase != MagnatePhase.GameOver && limit-- > 0)
            {
                string before = game.CheckpointFingerprint();
                int commands = game.CaptureCommandCheckpoint().commands.Length, draws = rng.Draws;
                var step = MagnateEconomyCoach.Observe(game, true, true, true, false, false, -1);
                MagnateEconomyCoach.EconomyContext(game, step);
                MagnateEconomyCoach.EconomyContext(game, MagnateEconomyCoach.Step.Watch);
                Assert.AreEqual(before, game.CheckpointFingerprint());
                Assert.AreEqual(commands, game.CaptureCommandCheckpoint().commands.Length);
                Assert.AreEqual(draws, rng.Draws);
                if (game.Phase == MagnatePhase.Build) LogisticsBot.Build(game, rng);
                else LogisticsBot.Plan(game, rng);
            }
            Assert.AreEqual(MagnatePhase.GameOver, game.Phase);
        }
    }
}
