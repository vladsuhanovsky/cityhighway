using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class CityTrafficProgressTests
    {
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
