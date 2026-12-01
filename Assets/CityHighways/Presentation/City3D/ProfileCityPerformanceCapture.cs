using System;

namespace CityHighways.Presentation
{
    // Bounded, opt-in measurement. Frame intervals are whole-city wall time,
    // pose timings are caller-measured CPU wall time, not GPU skinning cost.
    public sealed class ProfileCityPerformanceCapture
    {
        public const int MaxFrames = 4096;
        public const int MinimumFrames = 60;
        readonly float[] frames = new float[MaxFrames];
        int frameCount;
        int droppedFrames;
        int updates, animationSamples, portraitSamples;
        double animationMs, animationMaxMs;
        long minTriangles = long.MaxValue, maxTriangles;
        int minRenderers = int.MaxValue, maxRenderers;
        readonly int[] motionLevels = new int[3], bodyLevels = new int[3];
        bool invalidated;

        [Serializable]
        public sealed class Report
        {
            public bool Invalidated;
            public int Frames, DroppedFrames, RouteUpdates, AnimationSamples, PortraitSamples;
            public double DurationSeconds, MeanFrameMs, P95FrameMs, P99FrameMs, EstimatedFps;
            public double TotalAnimationMs, MeanAnimationMs, MaxAnimationMs, AnimationSamplesPerSecond;
            public long MinEnabledTriangles, MaxEnabledTriangles;
            public int MinEnabledRenderers, MaxEnabledRenderers;
            public int[] MotionLevels, BodyLevels;
            public bool HasEnoughSamples => !Invalidated && DroppedFrames == 0 &&
                Frames >= MinimumFrames && RouteUpdates > 0 && AnimationSamples > 0 && DurationSeconds > 0;
        }

        public void Invalidate() => invalidated = true;

        public void RecordFrame(float milliseconds)
        {
            if (invalidated || float.IsNaN(milliseconds) || float.IsInfinity(milliseconds) || milliseconds <= 0f) return;
            if (frameCount == frames.Length) { droppedFrames++; return; }
            frames[frameCount++] = milliseconds;
        }

        public void RecordAnimation(double milliseconds, bool portrait)
        {
            if (invalidated || double.IsNaN(milliseconds) || double.IsInfinity(milliseconds) || milliseconds < 0d) return;
            animationSamples++;
            if (portrait) portraitSamples++;
            animationMs += milliseconds;
            animationMaxMs = Math.Max(animationMaxMs, milliseconds);
        }

        public void RecordRoute(ProfileAvatarDetail motion, ProfileAvatarDetail body, int renderers, long triangles)
        {
            int m = (int)motion, b = (int)body;
            if (invalidated) return;
            if (m < 0 || m >= 3 || b < 0 || b >= 3 || renderers <= 0 || triangles <= 0)
            { Invalidate(); return; }
            updates++;
            motionLevels[m]++;
            bodyLevels[b]++;
            minRenderers = Math.Min(minRenderers, renderers);
            maxRenderers = Math.Max(maxRenderers, renderers);
            minTriangles = Math.Min(minTriangles, triangles);
            maxTriangles = Math.Max(maxTriangles, triangles);
        }

        public Report Finish(double seconds)
        {
            bool validDuration = !double.IsNaN(seconds) && !double.IsInfinity(seconds) && seconds > 0d;
            var result = new Report
            {
                Invalidated = invalidated || !validDuration,
                Frames = frameCount, DroppedFrames = droppedFrames,
                RouteUpdates = updates, AnimationSamples = animationSamples, PortraitSamples = portraitSamples,
                DurationSeconds = validDuration ? seconds : 0d,
                TotalAnimationMs = animationMs,
                MeanAnimationMs = animationSamples == 0 ? 0d : animationMs / animationSamples,
                MaxAnimationMs = animationMaxMs,
                AnimationSamplesPerSecond = validDuration ? animationSamples / seconds : 0d,
                MinEnabledTriangles = updates == 0 ? 0 : minTriangles, MaxEnabledTriangles = maxTriangles,
                MinEnabledRenderers = updates == 0 ? 0 : minRenderers, MaxEnabledRenderers = maxRenderers,
                MotionLevels = (int[])motionLevels.Clone(), BodyLevels = (int[])bodyLevels.Clone()
            };
            if (frameCount == 0) return result;
            var values = new float[frameCount];
            Array.Copy(frames, values, frameCount);
            Array.Sort(values);
            double sum = 0d;
            foreach (var value in values) sum += value;
            result.MeanFrameMs = sum / frameCount;
            result.EstimatedFps = 1000d / result.MeanFrameMs;
            result.P95FrameMs = values[(int)Math.Ceiling(frameCount * .95d) - 1];
            result.P99FrameMs = values[(int)Math.Ceiling(frameCount * .99d) - 1];
            return result;
        }
    }
}
