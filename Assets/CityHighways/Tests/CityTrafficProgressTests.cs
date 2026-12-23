using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class CityTrafficProgressTests
    {
        [Test]
        public void PausedTrafficStillRespondsToJamCarsAndMovingRoads()
        {
            var frame = new City3DScene.TrafficFrame();
            var a = Vector3.zero;
            var b = Vector3.forward;
            Assert.IsTrue(frame.Changed(0, a, b, 1, false));
            Assert.IsFalse(frame.Changed(0, a, b, 1, false));
            Assert.IsTrue(frame.Changed(0, a, b, 1, true));
            Assert.IsTrue(frame.Changed(0, a, b, 2, true));
            Assert.IsTrue(frame.Changed(0, a + b, b + b, 2, true));
            Assert.IsTrue(frame.Changed(0, a + b, b, 2, true));
            Assert.IsTrue(frame.Changed(1, a + b, b, 2, true));
            Assert.IsTrue(frame.Changed(0, a + b, b, 2, true));
        }

        [Test]
        public void SegmentReusesOnlyUnchangedRoadGeometry()
        {
            var segment = new City3DScene.TrafficSegment();
            var delta = new Vector3(3f, 0f, 4f);
            Assert.IsTrue(segment.Prepare(delta));
            Assert.IsFalse(segment.Prepare(delta));
            Assert.AreEqual(5f, segment.Length);
            Assert.Less(Vector3.Distance(segment.Lane, new Vector3(-.8f, 0f, .6f) * .022f), .00001f);
            Assert.Less(Vector3.Distance(segment.Outbound * Vector3.forward, delta.normalized), .00001f);
            Assert.Less(Vector3.Distance(segment.Return * Vector3.forward, -delta.normalized), .00001f);
            var original = segment.Lane;
            Assert.IsTrue(segment.Prepare(-delta));
            Assert.AreEqual(-original, segment.Lane);
            Assert.IsTrue(segment.Prepare(-delta * 2f));
            Assert.AreEqual(10f, segment.Length);
        }

        [Test]
        public void CollapsedRoadHasNoLaneOffsetOrInvalidRotation()
        {
            var segment = new City3DScene.TrafficSegment();
            Assert.IsTrue(segment.Prepare(Vector3.zero));
            Assert.AreEqual(.01f, segment.Length);
            Assert.AreEqual(Vector3.zero, segment.Lane);
            Assert.AreEqual(Quaternion.identity, segment.Outbound);
            Assert.AreEqual(Quaternion.identity, segment.Return);
        }

        [TestCase(.1f, .02f)]
        [TestCase(.02f, .16f)]
        [TestCase(.12f, 0f)]
        public void SpeedChangePreservesPositionAndLane(float before, float after)
        {
            var clock = new City3DScene.TrafficClock();
            clock.Sample(100f, before, .37f);
            float run = clock.Sample(103f, after, .37f);
            float expected = 103f * before + .37f;
            Assert.AreEqual(expected, run, .00001f);
            float next = clock.Sample(104f, after, .37f);
            Assert.AreEqual(Mathf.Repeat(expected, 2f) + after, next, .00001f);
            Assert.AreEqual(City3DScene.TrafficProgress(expected + after, out bool original),
                City3DScene.TrafficProgress(next, out bool actual), .00001f);
            Assert.AreEqual(original, actual);
        }

        [Test]
        public void StopAndRestartAtTurnKeepReturnLane()
        {
            var clock = new City3DScene.TrafficClock();
            clock.Sample(0f, .25f, 0f);
            clock.Sample(4f, 0f, 0f);
            float run = clock.Sample(12f, .25f, 0f);
            Assert.AreEqual(1f, City3DScene.TrafficProgress(run, out bool forward));
            Assert.IsFalse(forward);
            Assert.AreEqual(1.25f, clock.Sample(13f, .25f, 0f));
            Assert.AreEqual(.5f, clock.Sample(2f, .25f, 0f));
        }

        [Test]
        public void RepeatedSamplingDoesNotAccumulateDrift()
        {
            var clock = new City3DScene.TrafficClock();
            for (int i = 0; i < 1000; i++)
            {
                float time = i * .017f;
                Assert.AreEqual(time * .137f + .41f, clock.Sample(time, .137f, .41f), .000001f);
            }
        }

        [Test]
        public void WalkBatchChecksStopsAgainAfterMovingAwayOrStartingANewFrame()
        {
            var batch = new City3DScene.WalkLocationBatch();
            Assert.IsTrue(batch.Changed("A"));
            for (int i = 1; i < 6; i++) Assert.IsFalse(batch.Changed("A"));
            Assert.IsTrue(batch.Changed("B"));
            Assert.IsTrue(batch.Changed("A"));
            Assert.IsTrue(new City3DScene.WalkLocationBatch().Changed("A"));
        }

        [TestCase(0f, true, 0f, true)]
        [TestCase(.25f, true, .25f, false)]
        [TestCase(1f, true, 1f, false)]
        [TestCase(1.25f, true, .75f, true)]
        [TestCase(-.25f, false, .25f, false)]
        [TestCase(2f, false, 0f, true)]
        public void PedestrianReversalKeepsPosition(float run, bool reverse, float expected, bool towardB)
        {
            Assert.AreEqual(expected, City3DScene.WalkProgress(run, reverse, out bool direction));
            Assert.AreEqual(towardB, direction);
        }

        [TestCase(0f, 0f, true)]
        [TestCase(0.25f, 0.25f, true)]
        [TestCase(1f, 1f, false)]
        [TestCase(1.25f, 0.75f, false)]
        [TestCase(2f, 0f, true)]
        [TestCase(-0.25f, 0.25f, false)]
        public void PositionAndLaneChangeTogether(float run, float expected, bool direction)
        {
            float t = City3DScene.TrafficProgress(run, out bool forward);
            Assert.AreEqual(expected, t);
            Assert.AreEqual(direction, forward);
        }

        [Test]
        public void MatchesOriginalMovementAcrossCycles()
        {
            for (int i = -500; i < 5000; i++)
            {
                float run = i * 0.037f;
                float t = City3DScene.TrafficProgress(run, out bool forward);
                Assert.AreEqual(Mathf.PingPong(run, 1f), t);
                Assert.AreEqual(Mathf.Repeat(run, 2f) < 1f, forward);
            }
        }
    }
}
