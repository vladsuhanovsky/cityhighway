using NUnit.Framework;
using CityHighways.Presentation;

namespace CityHighways.Tests
{
    public sealed class ProfileCityPerformanceCaptureTests
    {
        [Test]
        public void CapturesFramePercentilesAndSeparateAnimationAndGeometryMetrics()
        {
            var capture = new ProfileCityPerformanceCapture();
            for (int i = 1; i <= 100; i++) capture.RecordFrame(i);
            capture.RecordRoute(ProfileAvatarDetail.Full, ProfileAvatarDetail.Full, 12, 30000);
            capture.RecordRoute(ProfileAvatarDetail.Near, ProfileAvatarDetail.Near, 12, 12000);
            capture.RecordRoute(ProfileAvatarDetail.Far, ProfileAvatarDetail.Near, 12, 12000);
            capture.RecordAnimation(.5d, false);
            capture.RecordAnimation(1.5d, true);
            var report = capture.Finish(10d);
            Assert.IsTrue(report.HasEnoughSamples);
            Assert.AreEqual(100, report.Frames);
            Assert.AreEqual(50.5d, report.MeanFrameMs, .000001d);
            Assert.AreEqual(95d, report.P95FrameMs);
            Assert.AreEqual(99d, report.P99FrameMs);
            Assert.AreEqual(1000d / 50.5d, report.EstimatedFps, .000001d);
            Assert.AreEqual(3, report.RouteUpdates);
            Assert.AreEqual(2, report.AnimationSamples);
            Assert.AreEqual(1, report.PortraitSamples);
            Assert.AreEqual(2d, report.TotalAnimationMs);
            Assert.AreEqual(1d, report.MeanAnimationMs);
            Assert.AreEqual(1.5d, report.MaxAnimationMs);
            Assert.AreEqual(.2d, report.AnimationSamplesPerSecond, .000001d);
            Assert.AreEqual(12000L, report.MinEnabledTriangles);
            Assert.AreEqual(30000L, report.MaxEnabledTriangles);
            CollectionAssert.AreEqual(new[] {1,1,1}, report.MotionLevels);
            CollectionAssert.AreEqual(new[] {1,2,0}, report.BodyLevels);
        }

        [Test]
        public void InvalidSamplesAreIgnoredAndInsufficientFramesAreNotComparable()
        {
            var capture = new ProfileCityPerformanceCapture();
            capture.RecordFrame(float.NaN);
            capture.RecordFrame(float.PositiveInfinity);
            capture.RecordFrame(0f);
            capture.RecordFrame(-1f);
            capture.RecordAnimation(double.NaN, false);
            capture.RecordAnimation(-1d, false);
            capture.RecordRoute(ProfileAvatarDetail.Full, ProfileAvatarDetail.Full, 1, 100);
            capture.RecordFrame(16f);
            capture.RecordAnimation(0d, false);
            var report = capture.Finish(10d);
            Assert.AreEqual(1, report.Frames);
            Assert.AreEqual(1, report.AnimationSamples);
            Assert.IsFalse(report.HasEnoughSamples);
        }

        [Test]
        public void CaptureIsBoundedAndOverflowIsExplicit()
        {
            var capture = new ProfileCityPerformanceCapture();
            for (int i = 0; i < ProfileCityPerformanceCapture.MaxFrames + 3; i++)
                capture.RecordFrame(1f);
            capture.RecordRoute(ProfileAvatarDetail.Full, ProfileAvatarDetail.Full, 1, 100);
            capture.RecordAnimation(1d, false);
            var report = capture.Finish(10d);
            Assert.AreEqual(ProfileCityPerformanceCapture.MaxFrames, report.Frames);
            Assert.AreEqual(3, report.DroppedFrames);
            Assert.IsFalse(report.HasEnoughSamples);
        }

        [Test]
        public void InvalidatedCaptureStopsRecordingAndCannotBeCompared()
        {
            var capture = new ProfileCityPerformanceCapture();
            for (int i = 0; i < 60; i++) capture.RecordFrame(16f);
            capture.RecordRoute(ProfileAvatarDetail.Full, ProfileAvatarDetail.Full, 1, 100);
            capture.RecordAnimation(1d, false);
            Assert.IsTrue(capture.Finish(10d).HasEnoughSamples);
            capture.Invalidate();
            capture.RecordFrame(16f);
            capture.RecordRoute(ProfileAvatarDetail.Far, ProfileAvatarDetail.Far, 1, 5);
            capture.RecordAnimation(1d, true);
            var report = capture.Finish(10d);
            Assert.IsTrue(report.Invalidated);
            Assert.IsFalse(report.HasEnoughSamples);
            Assert.AreEqual(60, report.Frames);
            Assert.AreEqual(1, report.RouteUpdates);
            Assert.AreEqual(1, report.AnimationSamples);
        }

        [TestCase(0d)]
        [TestCase(-1d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void InvalidDurationIsRejected(double duration)
        {
            var report = new ProfileCityPerformanceCapture().Finish(duration);
            Assert.IsTrue(report.Invalidated);
            Assert.IsFalse(report.HasEnoughSamples);
            Assert.AreEqual(0d, report.DurationSeconds);
            Assert.AreEqual(0d, report.AnimationSamplesPerSecond);
        }

        [Test]
        public void InvalidGeometryInvalidatesCapture()
        {
            var capture = new ProfileCityPerformanceCapture();
            capture.RecordRoute(ProfileAvatarDetail.Full, ProfileAvatarDetail.Far, 0, 0);
            Assert.IsTrue(capture.Finish(10d).Invalidated);
        }

        [Test]
        public void ReportsOwnTheirLevelCounts()
        {
            var capture = new ProfileCityPerformanceCapture();
            capture.RecordRoute(ProfileAvatarDetail.Full, ProfileAvatarDetail.Full, 1, 100);
            var first = capture.Finish(1d);
            first.BodyLevels[0] = 100;
            capture.RecordRoute(ProfileAvatarDetail.Far, ProfileAvatarDetail.Far, 1, 10);
            var second = capture.Finish(2d);
            CollectionAssert.AreEqual(new[] {1,0,1}, second.BodyLevels);
            CollectionAssert.AreEqual(new[] {1,0,0}, first.MotionLevels);
        }
    }
}
