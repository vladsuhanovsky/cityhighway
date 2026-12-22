using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class CityTrafficProgressTests
    {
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
