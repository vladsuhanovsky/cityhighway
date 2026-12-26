using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class MagnateOverviewTests
    {
        [TestCase(0, 4)]
        [TestCase(3, 3)]
        [TestCase(5, 4)]
        public void PeriodUsesCompletedReportsAndKeepsOriginalRoundNumbers(int last, int count)
        {
            var rounds = new[] { 2, 4, 5, 9 }.Select(n => new RoundReport { Round = n }).ToList();
            var window = MagnateView.OverviewWindow(rounds, last);
            CollectionAssert.AreEqual(rounds.Skip(4 - count), window);
            Assert.AreEqual(9, window.Last().Round);
            Assert.AreEqual(4, rounds.Count);
        }

        [Test]
        public void CargoTravellingAcrossRoundsIsOnlyPaidOnceAndLossesAreSeparate()
        {
            var a = new RoundReport { Round = 4 };
            var b = new RoundReport { Round = 5 };
            a.Moves.Add(new TruckMove { Company = 0, Truck = 1, CargoKind = CargoKind.Perishable });
            a.Moves.Add(new TruckMove { Company = 0, Truck = 2, MissedPickup = true });
            b.Moves.Add(new TruckMove { Company = 0, Truck = 1, CargoKind = CargoKind.Perishable,
                Delivered = "a", DeliveryPoints = 7, Late = true, OrderPoints = 20, Points = 5 });
            b.Moves.Add(new TruckMove { Company = 1, CargoKind = CargoKind.Valuable, Stolen = true });
            b.Moves.Add(new TruckMove { Company = 0, CargoKind = CargoKind.Hazard, Confiscated = true });
            var rounds = new[] { a, b };
            var all = MagnateView.CargoTotals(rounds, -1);
            Assert.AreEqual(3, all.Count);
            Assert.AreEqual(CargoKind.Perishable, all[0].Kind);
            Assert.AreEqual(1, all[0].Delivered);
            Assert.AreEqual(7, all[0].Points);
            Assert.AreEqual(1, all[0].Late);
            Assert.AreEqual(5, all[0].LastRound);
            Assert.AreEqual(2, all.Sum(c => c.Lost));
            Assert.AreEqual(1, MagnateView.CargoTotals(rounds, 0).Sum(c => c.Lost));
            Assert.AreEqual(CargoKind.Valuable, MagnateView.CargoTotals(rounds, 1).Single().Kind);
            Assert.IsEmpty(MagnateView.CargoTotals(new[] { a }, 1));
        }

        [Test]
        public void RepeatedJamsRankFirstAndCountActualStopsExcludingCustoms()
        {
            var a = new RoundReport { Round = 3 };
            a.Jams.UnionWith(new[] { "west", "east", "south" });
            a.OverCapacity.Add("west");
            a.Moves.Add(new TruckMove { Reason = StopReason.Customs, StoppedBefore = "west" });
            a.Moves.Add(new TruckMove { Reason = StopReason.Jam, StoppedBefore = "west" });
            var b = new RoundReport { Round = 6 };
            b.Jams.Add("west");
            b.Moves.Add(new TruckMove { Reason = StopReason.Oversized, StoppedBefore = "west" });
            var roads = MagnateView.TrafficProblems(new[] { a, b });
            CollectionAssert.AreEqual(new[] { "west", "east", "south" }, roads.Select(r => r.Road));
            Assert.AreEqual(2, roads[0].Rounds);
            Assert.AreEqual(2, roads[0].Stops);
            Assert.AreEqual(1, roads[0].OverCapacity);
            Assert.AreEqual(6, roads[0].LastRound);
            Assert.AreEqual(0, roads[1].Stops);
            Assert.IsEmpty(MagnateView.TrafficProblems(new[] { new RoundReport() }));
        }
    }
}
