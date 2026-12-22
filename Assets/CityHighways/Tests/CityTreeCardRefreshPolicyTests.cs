using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class CityTreeCardRefreshPolicyTests
    {
        [TestCase(0, 125f)]
        [TestCase(1, 100f)]
        [TestCase(2, 80f)]
        public void ZoomKeepsTenPixelGapBetweenTransitions(int quality, float threshold)
        {
            Assert.IsFalse(CityTreeCardRefreshPolicy.UseCards(threshold, quality, false));
            Assert.IsTrue(CityTreeCardRefreshPolicy.UseCards(threshold - 0.1f, quality, false));
            Assert.IsTrue(CityTreeCardRefreshPolicy.UseCards(threshold + 9.9f, quality, true));
            Assert.IsFalse(CityTreeCardRefreshPolicy.UseCards(threshold + 10f, quality, true));
        }

        [Test]
        public void FirstZoomOutBuildsCardsEvenAtZeroAngles()
        {
            bool cards = CityTreeCardRefreshPolicy.UseCards(90f, 1, false);
            Assert.IsTrue(CityTreeCardRefreshPolicy.ShouldRefresh(cards,
                float.NaN, float.NaN, 0f, 0f));
            Assert.IsFalse(CityTreeCardRefreshPolicy.ShouldRefresh(cards, 0f, 0f, 0f, 0f));
        }

        [TestCase(0f, 0f)]
        [TestCase(50f, 359f)]
        [TestCase(70f, -90f)]
        public void SharedFrameMatchesCameraAndTreeLighting(float tilt, float yaw)
        {
            var frame = new CityTreeCardFrame(tilt, yaw);
            var rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-tilt, 0f, 0f);
            var normal = (Vector3.up + rotation * Vector3.up * 0.4f).normalized;
            Assert.Less(Vector3.Distance(frame.Right, rotation * Vector3.right), 0.00001f);
            Assert.Less(Vector3.Distance(frame.Up, rotation * Vector3.forward), 0.00001f);
            Assert.Less(Vector3.Distance(frame.Normal, normal), 0.00001f);
        }

        [Test]
        public void HiddenCardsNeverNeedRebuild()
        {
            Assert.IsFalse(CityTreeCardRefreshPolicy.ShouldRefresh(false,
                float.NaN, float.NaN, 65f, 100f));
        }

        [Test]
        public void VisibleCardsWithNoPreviouslyRenderedOrientationNeedRebuild()
        {
            Assert.IsTrue(CityTreeCardRefreshPolicy.ShouldRefresh(true,
                float.NaN, float.NaN, 60f, 25f));
        }

        [Test]
        public void SmallCameraChangesDoNotRebuildCards()
        {
            Assert.IsFalse(CityTreeCardRefreshPolicy.ShouldRefresh(true,
                50f, 120f, 52f, 123f));
        }

        [Test]
        public void TiltAndWrappedYawUseStableHysteresis()
        {
            Assert.IsTrue(CityTreeCardRefreshPolicy.ShouldRefresh(true,
                50f, 120f, 54f, 120f));
            Assert.IsFalse(CityTreeCardRefreshPolicy.ShouldRefresh(true,
                50f, 359f, 50f, 1f));
            Assert.IsTrue(CityTreeCardRefreshPolicy.ShouldRefresh(true,
                50f, 359f, 50f, 6f));
        }

        [Test]
        public void InvalidCameraValuesDoNotTriggerMeshWrite()
        {
            Assert.IsFalse(CityTreeCardRefreshPolicy.ShouldRefresh(true,
                45f, 30f, float.PositiveInfinity, 30f));
        }
    }
}
