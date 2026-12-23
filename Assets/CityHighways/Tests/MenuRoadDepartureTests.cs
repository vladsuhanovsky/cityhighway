using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class MenuRoadDepartureTests
    {
        [Test]
        public void BeaconFadesAtDawnAndStaysStableWithReducedMotion()
        {
            Assert.AreEqual(0f, MenuBackground.BeaconIntensity(0, .2f, false));
            Assert.AreEqual(.65f, MenuBackground.BeaconIntensity(0, 1, true), .001f);
            Assert.AreEqual(.65f, MenuBackground.BeaconIntensity(37, 1, true), .001f);
            Assert.Greater(MenuBackground.BeaconIntensity(0, 1, false),
                MenuBackground.BeaconIntensity(1.5f, 1, false));
        }

        [Test]
        public void PortraitReturnsToCenterAndRespectsReducedMotion()
        {
            Assert.AreEqual(2f, ProfileCard.PortraitOffset(5f, false).x, .001f);
            Assert.AreEqual(0f, ProfileCard.PortraitOffset(7f, false).x, .001f);
            Assert.AreEqual(Vector2.zero, ProfileCard.PortraitOffset(5f, true));
        }

        [Test]
        public void ApartmentsLightUpInOrderAndSomeRemainDark()
        {
            Assert.AreEqual(0f, MenuBackground.WindowPower(0f, 0f));
            Assert.AreEqual(.5f, MenuBackground.WindowPower(.1f, .26f), .001f);
            Assert.AreEqual(0f, MenuBackground.WindowPower(.4f, .26f));
            Assert.AreEqual(1f, MenuBackground.WindowPower(.4f, 1f));
            Assert.AreEqual(0f, MenuBackground.WindowPower(.7f, 1f));
        }

        [TestCase(0f, 25f)]
        [TestCase(50f, 12.5f)]
        [TestCase(100f, 0f)]
        public void GlassFacadeFollowsSlopedRoof(float x, float drop)
        {
            Assert.AreEqual(drop, MenuBackground.RoofDrop(100f, x));
        }

        [TestCase(0f, 0f)]
        [TestCase(.08f, 0f)]
        [TestCase(.4f, .5f)]
        [TestCase(.72f, 1f)]
        [TestCase(1f, 1f)]
        public void StreetLampsFadeAtDusk(float darkness, float power)
        {
            Assert.AreEqual(power, MenuHighwayOverlay.StreetLight(darkness), .001f);
        }

        [Test]
        public void PausedTrafficStillAcceptsLightingChanges()
        {
            var road = new MenuHighwayOverlay();
            float x = road.CarX(1, 0, 1280f);
            road.Darkness = 1f;
            road.Tick(3f, true);
            Assert.AreEqual(1f, road.Darkness);
            Assert.AreEqual(x, road.CarX(1, 0, 1280f));
            road.Darkness = 0f;
            Assert.AreEqual(0f, road.Darkness);
        }

        [TestCase(-5f, 0f)]
        [TestCase(0f, 0f)]
        [TestCase(0.425f, 0.5f)]
        [TestCase(0.85f, 1f)]
        [TestCase(8f, 1f)]
        public void DepartureProgressIsClamped(float elapsed, float expected)
        {
            Assert.AreEqual(expected, MenuRoadDeparture.Progress(elapsed), 0.001f);
        }

        [TestCase(0f, false, 0f)]
        [TestCase(12f, false, .5f)]
        [TestCase(24f, false, -1f)]
        [TestCase(42f, false, -1f)]
        [TestCase(43f, false, 0f)]
        [TestCase(55f, true, -1f)]
        public void SkyEventsRespectQuietIntervalsAndReducedMotion(float seconds, bool reduced, float expected)
        {
            Assert.AreEqual(expected, MenuBackground.SkyEvent(seconds, 43f, 24f, reduced), .00001f);
        }

        [Test]
        public void MenuCycleRepeatsAndCanBeOverridden()
        {
            Assert.AreEqual(MenuBackground.CycleHour(0), MenuBackground.CycleHour(240), .001f);
            Assert.AreEqual(23f, MenuBackground.CycleHour(54), .001f);
            Assert.AreEqual(13f, MenuBackground.CycleHour(174), .001f);
            var city = new MenuBackground { Mode = MenuBackground.LightMode.Night };
            city.Tick(3);
            Assert.IsTrue(city.IsNight);
            city.Mode = MenuBackground.LightMode.Day;
            city.Tick(3);
            Assert.IsFalse(city.IsNight);
        }

        [TestCase(960f)]
        [TestCase(1280f)]
        [TestCase(1920f)]
        [TestCase(3440f)]
        public void EvenTheLongestVehiclesKeepTheirDistanceAcrossWrap(float width)
        {
            var road = new MenuHighwayOverlay();
            for (int step = 0; step < 100; step++)
            {
                road.Tick(.75f, false);
                for (int lane = 0; lane < 2; lane++)
                {
                    int count = MenuHighwayOverlay.Count(width, lane);
                    for (int i = 0; i < count; i++)
                    {
                        float gap = road.CarX((i + 1) % count, lane, width) - road.CarX(i, lane, width);
                        Assert.Greater(Mathf.Repeat(gap, width + 200f), 72f);
                    }
                }
            }
        }

        [Test]
        public void CarStartsInVisibleRoadLane()
        {
            var p = MenuRoadDeparture.Position(0f, 1200f, 800f);
            Assert.AreEqual(1200f * 0.61f, p.x, 0.01f);
            float top = 800f * 0.755f;
            Assert.AreEqual(top + (800f * .115f) * 0.72f, p.y, 0.01f);
        }

        [Test]
        public void DepartureTurnsOntoTheRamp()
        {
            var beforeTurn = MenuRoadDeparture.Position(0.55f, 1200f, 800f);
            var afterTurn = MenuRoadDeparture.Position(1f, 1200f, 800f);
            Assert.AreEqual(1200f * 0.74f, beforeTurn.x, 0.01f);
            Assert.AreEqual(1200f * 0.84f, afterTurn.x, 0.01f);
            Assert.AreEqual(800f * 0.755f - 55f, afterTurn.y, 0.01f);
            Assert.Less(afterTurn.y, beforeTurn.y);
        }

        [Test]
        public void MovementIsMonotonicTowardCity()
        {
            var previous = MenuRoadDeparture.Position(0f, 1920f, 1080f);
            for (int step = 1; step <= 100; step++)
            {
                var next = MenuRoadDeparture.Position(step / 100f, 1920f, 1080f);
                Assert.GreaterOrEqual(next.x, previous.x - 0.001f);
                Assert.LessOrEqual(next.y, previous.y + 0.001f);
                previous = next;
            }
        }

        [Test]
        public void DepartureIsResolutionIndependent()
        {
            var small = MenuRoadDeparture.Position(0.55f, 1280f, 720f);
            var wide = MenuRoadDeparture.Position(0.55f, 1920f, 1080f);
            Assert.AreEqual(small.x / 1280f, wide.x / 1920f, 0.0001f);
            Assert.AreEqual(small.y / 720f, wide.y / 1080f, 0.0001f);
        }

        [Test]
        public void PositionClampsProgressBeyondBothEnds()
        {
            var beginning = MenuRoadDeparture.Position(0f, 1200f, 800f);
            var ending = MenuRoadDeparture.Position(1f, 1200f, 800f);
            Assert.AreEqual(beginning, MenuRoadDeparture.Position(-10f, 1200f, 800f));
            Assert.AreEqual(ending, MenuRoadDeparture.Position(10f, 1200f, 800f));
        }

        [Test]
        public void CancelDepartureResetsSignalAndLeavesTrafficAlone()
        {
            var road = new MenuHighwayOverlay();
            road.BeginDeparture();
            road.Tick(.2f, false);
            float time = road.TrafficTime;
            road.CancelDeparture();
            road.CancelDeparture();
            Assert.IsFalse(road.Departing);
            Assert.AreEqual(time, road.TrafficTime);
            road.BeginDeparture();
            Assert.IsTrue(road.Departing);
            Assert.AreEqual(0f, road.DepartureProgress);
        }

        [Test]
        public void PixelRoadCanRestartDepartureWithoutStaleProgress()
        {
            var road = new MenuHighwayOverlay();
            Assert.IsFalse(road.Departing);
            road.BeginDeparture();
            Assert.IsTrue(road.Departing);
            road.Tick(MenuRoadDeparture.DurationSeconds / 2f, false);
            Assert.AreEqual(0.5f, road.DepartureProgress, 0.001f);
            road.BeginDeparture();
            Assert.AreEqual(0f, road.DepartureProgress, 0.001f);
            road.Tick(MenuRoadDeparture.DurationSeconds, false);
            Assert.IsFalse(road.Departing);
            Assert.AreEqual(1f, road.DepartureProgress, 0.001f);
        }

        [Test]
        public void NonPositiveDeltaDoesNotAdvanceDeparture()
        {
            var road = new MenuHighwayOverlay();
            road.BeginDeparture();
            road.Tick(-0.5f, false);
            road.Tick(0f, false);
            Assert.AreEqual(0f, road.DepartureProgress, 0.001f);
        }
    }
}
