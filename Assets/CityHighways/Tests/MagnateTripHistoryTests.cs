using System.Collections.Generic;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class MagnateTripHistoryTests
    {
        static RoundReport Trip(int round, int truck, StopReason reason = StopReason.None)
        {
            var report = new RoundReport { Round = round };
            var move = new TruckMove
            {
                Truck = truck, Reason = reason, Stops = new List<string> { "A", "B", "C" },
                CrossedRoads = new List<string> { "ab", "bc" },
                StoppedBefore = reason == StopReason.None ? null : "cd"
            };
            report.Moves.Add(move);
            return report;
        }

        [TestCase(StopReason.Jam)]
        [TestCase(StopReason.Oversized)]
        [TestCase(StopReason.Closed)]
        public void StopDoesNotAddACrossingOrMoveTheTruck(StopReason reason)
        {
            var report = Trip(7, 2, reason);
            var cursor = new MagnateView.TruckHistory(new[] { report }, 2, 7);
            Assert.AreEqual("A", cursor.Location);
            Assert.IsNull(cursor.Road);
            cursor.SelectStep(1);
            Assert.AreEqual("B", cursor.Location);
            Assert.AreEqual("ab", cursor.Road);
            cursor.SelectStep(2);
            Assert.IsFalse(cursor.Blocked);
            Assert.AreEqual("bc", cursor.Road);
            cursor.SelectStep(99);
            Assert.IsTrue(cursor.Blocked);
            Assert.AreEqual("C", cursor.Location);
            Assert.AreEqual("cd", cursor.Road);
            Assert.AreEqual(2, cursor.Crossings);
            CollectionAssert.AreEqual(new[] { "ab", "bc" }, report.Moves[0].CrossedRoads);
            cursor.SelectStep(-1);
            Assert.AreEqual(0, cursor.Step);
        }

        [Test]
        public void CustomsAtOriginAndIdleTripsNeedNoRoad()
        {
            var a = Trip(2, 3, StopReason.Customs);
            var b = Trip(3, 3);
            foreach (var report in new[] { a, b })
            {
                report.Moves[0].CrossedRoads.Clear();
                report.Moves[0].Stops = new List<string> { "C" };
            }
            var cursor = new MagnateView.TruckHistory(new[] { a, b }, 3, 3);
            Assert.AreEqual(0, cursor.LastStep);
            cursor.NextIncident();
            Assert.AreEqual(2, cursor.Round.Round);
            Assert.IsTrue(cursor.Blocked);
            Assert.AreEqual("C", cursor.Location);
            cursor.SelectRound(10);
            Assert.IsNull(cursor.Road);
            Assert.IsFalse(cursor.Blocked);
        }

        [Test]
        public void BonusTruckHasNoPhantomRoundsAndTotalsExcludeOtherTrucks()
        {
            var a = Trip(2, 0);
            var b = Trip(4, 1);
            var c = Trip(5, 1);
            b.Moves[0].Points = -2;
            b.Moves[0].HubPaid = 1;
            c.Moves[0].Points = 7;
            c.Moves[0].OrderPoints = 3;
            c.Moves[0].Delivered = "cargo";
            b.Moves.Add(new TruckMove { Truck = 0, Points = 45, Delivered = "other" });
            var cursor = new MagnateView.TruckHistory(new[] { a, b, c }, 1, 5);
            Assert.AreEqual(2, cursor.Count);
            Assert.AreEqual(1, cursor.Delivered);
            Assert.AreEqual(7, cursor.Net);
            cursor.SelectStep(2);
            cursor.NextIncident();
            Assert.AreEqual(2, cursor.Step);
            cursor.SelectRound(-1);
            Assert.AreEqual(4, cursor.Round.Round);
            Assert.AreEqual(0, cursor.Step);
        }

        [Test]
        public void IncidentsWrapAndSelectTheFinalStepOfTheTrip()
        {
            var a = Trip(3, 1);
            a.Moves[0].Late = true;
            var b = Trip(4, 1);
            var c = Trip(5, 1, StopReason.Jam);
            var cursor = new MagnateView.TruckHistory(new[] { a, b, c }, 1, 3);
            Assert.AreEqual(2, cursor.Incidents);
            cursor.NextIncident();
            Assert.AreEqual(5, cursor.Round.Round);
            Assert.IsTrue(cursor.Blocked);
            cursor.NextIncident();
            Assert.AreEqual(3, cursor.Round.Round);
            Assert.AreEqual(2, cursor.Step);
            Assert.IsFalse(cursor.Blocked);
        }
    }
}
