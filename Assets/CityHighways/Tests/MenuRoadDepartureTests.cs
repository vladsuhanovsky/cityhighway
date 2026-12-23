using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class MenuRoadDepartureTests
    {
        [Test]
        public void InvalidFramesNeverPoisonTheSharedTrafficClock()
        {
            var city = new MenuBackground(MenuBackground.LightMode.Day);
            var road = new MenuHighwayOverlay();
            MainMenuView.TickScenery(city, road, .5f, false);
            var initial = road.TrafficTime;
            foreach (float dt in new[] { float.NaN, float.PositiveInfinity, -1f, 0f })
            {
                MainMenuView.TickScenery(city, road, dt, false);
                Assert.AreEqual(initial, city.OverpassTime);
                Assert.AreEqual(initial, road.TrafficTime);
            }
            MainMenuView.TickScenery(city, road, 1f, false);
            Assert.AreEqual(road.TrafficTime, city.OverpassTime);
            Assert.IsFalse(float.IsNaN(city.Darkness));
        }

        [Test]
        public void SwitchingPageInteractionDoesNotResetTheScenery()
        {
            var city = new MenuBackground(MenuBackground.LightMode.Day);
            var road = new MenuHighwayOverlay();
            var reference = new MenuHighwayOverlay();
            foreach (bool home in new[] { true, false, false, true })
            {
                city.InteractiveBuildings = home;
                city.ResetHover();
                MainMenuView.TickScenery(city, road, .25f, false);
                reference.Tick(.25f, false);
                Assert.AreEqual(reference.TrafficTime, city.OverpassTime);
                Assert.AreEqual(reference.CarX(2, 0, 1280), road.CarX(2, 0, 1280));
            }
        }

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
        public void BuildingsReactOnlyOnTheirSilhouetteAndSettleAtRest()
        {
            Assert.IsFalse(MenuBackground.HitsFacade(2, 100, 200, 0, 20));
            Assert.IsTrue(MenuBackground.HitsFacade(2, 100, 200, 99, 20));
            Assert.IsFalse(MenuBackground.HitsFacade(1, 100, 200, 5, 20));
            Assert.IsTrue(MenuBackground.HitsFacade(1, 100, 200, 50, -10));
            Assert.IsFalse(MenuBackground.HitsFacade(0, 100, 200, 101, 80));
            Assert.AreEqual(0f, MenuBackground.Sway(0f, 1f));
            Assert.Greater(MenuBackground.Sway(.12f, 1f), 0f);
            Assert.Less(MenuBackground.Sway(.12f, -1f), 0f);
            Assert.Less(MenuBackground.Sway(.42f, 1f), 0f);
            Assert.AreEqual(0f, MenuBackground.Sway(1.2f, 1f));
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void ManualLightFadesContinuouslyInBothDirections(int fps)
        {
            var light = new MenuBackground.LightTransition(13f);
            foreach (var mode in new[] { MenuBackground.LightMode.Night, MenuBackground.LightMode.Day })
            {
                for (int i = 0; i < fps * 3; i++)
                {
                    float before = light.Night;
                    light.Advance(mode, 18f, 1f / fps, false);
                    float step = light.Night - before;
                    Assert.That(mode == MenuBackground.LightMode.Night ? step : -step, Is.InRange(0f, .65f / fps));
                    if (i == fps) Assert.That(light.Night, Is.InRange(.3f, .7f));
                }
                Assert.AreEqual(mode == MenuBackground.LightMode.Night ? 1f : 0f, light.Night, .0001f);
            }
        }

        [Test]
        public void LightReversesFromDisplayedValueAndRejoinsMovingCycle()
        {
            var light = new MenuBackground.LightTransition(13f);
            light.Advance(MenuBackground.LightMode.Night, 13f, 1.2f, false);
            float midway = light.Night;
            Assert.AreEqual(.5f, midway, .001f);
            light.Advance(MenuBackground.LightMode.Day, 13f, 0f, false);
            Assert.AreEqual(midway, light.Night);
            light.Advance(MenuBackground.LightMode.Day, 13f, .4f, false);
            Assert.Less(light.Night, midway);
            float visible = light.Night;
            light.Advance(MenuBackground.LightMode.Auto, 23f, 0f, false);
            Assert.AreEqual(visible, light.Night);
            light.Advance(MenuBackground.LightMode.Auto, 20f, 3f, false);
            Assert.AreEqual(MenuBackground.LightTransition.AtHour(20f), light.Night, .001f);
        }

        [Test]
        public void ReducedMotionKeepsBothDiscsStillAndFadesLight()
        {
            var light = new MenuBackground.LightTransition(13f);
            light.Advance(MenuBackground.LightMode.Night, 13f, .3f, true);
            Assert.AreEqual(.5f, light.Night, .001f);
            foreach (bool moon in new[] { true, false })
            {
                Assert.AreEqual(MenuBackground.DiscPosition(moon, 0, true), MenuBackground.DiscPosition(moon, 1, true));
                Assert.AreNotEqual(MenuBackground.DiscPosition(moon, 0, false), MenuBackground.DiscPosition(moon, 1, false));
            }
        }

        [Test]
        public void MenuCycleRepeatsAndCanBeOverridden()
        {
            Assert.AreEqual(MenuBackground.CycleHour(0), MenuBackground.CycleHour(240), .001f);
            Assert.AreEqual(23f, MenuBackground.CycleHour(54), .001f);
            Assert.AreEqual(13f, MenuBackground.CycleHour(174), .001f);
            Assert.AreEqual(0f, new MenuBackground(MenuBackground.LightMode.Day).Darkness);
            Assert.AreEqual(1f, new MenuBackground(MenuBackground.LightMode.Night).Darkness);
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
            float top = 800f * .771f;
            Assert.AreEqual(top + (800f * .115f) * 0.72f, p.y, 0.01f);
        }

        [Test]
        public void DepartureTurnsOntoTheRamp()
        {
            var beforeTurn = MenuRoadDeparture.Position(0.55f, 1200f, 800f);
            var afterTurn = MenuRoadDeparture.Position(1f, 1200f, 800f);
            Assert.AreEqual(1200f * 0.74f, beforeTurn.x, 0.01f);
            Assert.AreEqual(1200f * 0.84f, afterTurn.x, 0.01f);
            Assert.AreEqual(800f * .771f - 55f, afterTurn.y, 0.01f);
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

        [TestCase(800, 600)]
        [TestCase(1280, 720)]
        [TestCase(1280, 800)]
        [TestCase(1440, 877)]
        [TestCase(1440, 878)]
        [TestCase(1920, 1080)]
        [TestCase(3440, 1440)]
        public void DepartureTracksLaneAndRampAcrossFooterHeightCap(int width, int height)
        {
            // The footer stops growing at 100. Only coordinates relative to the road
            // stay proportional on both sides of that breakpoint.
            float top = height - Mathf.Min(height * .114f, 100f) - height * .115f;
            float lane = top + height * .115f * .72f;
            var start = MenuRoadDeparture.Position(0, width, height);
            var turn = MenuRoadDeparture.Position(.55f, width, height);
            var exit = MenuRoadDeparture.Position(1, width, height);
            Assert.AreEqual(.61f, start.x / width, .0001f);
            Assert.AreEqual(.74f, turn.x / width, .0001f);
            Assert.AreEqual(.84f, exit.x / width, .0001f);
            Assert.AreEqual(lane, start.y, .001f);
            Assert.AreEqual(lane, turn.y, .001f);
            Assert.AreEqual(top - 55f, exit.y, .001f);
            Assert.Less(MenuRoadDeparture.LaneY(height, false), top + height * .115f / 2);
            Assert.Greater(turn.y, top + height * .115f / 2);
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
