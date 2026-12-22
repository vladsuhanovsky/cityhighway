using System;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Lightweight frame-interval sampling for the active generated 3D scene.
    /// Captures wall-clock frame intervals, NOT isolated CPU/GPU rendering times.
    /// </summary>
    public sealed class City3DFrameMonitor : MonoBehaviour
    {
        const int Capacity = 600;
        public const int MinimumFrames = 60;
        public const float WarmupSeconds = 2f;
        readonly float[] frameMs = new float[Capacity];
        int next, count;
        float[] sorted;
        bool dirty = true;

        // Both views share one sorted prefix. Never sort the ring itself.
        float[] SortedSamples()
        {
            if (dirty)
            {
                sorted ??= new float[Capacity];
                Array.Copy(frameMs, sorted, count);
                Array.Sort(sorted, 0, count);
                dirty = false;
            }
            return sorted;
        }
        float warmupUntil;

#if UNITY_EDITOR || CITY_HIGHWAYS_STANDALONE_SMOKE
        public event Action<float> FrameRecorded;
#endif
        public int SampleCount => count;
        public int SampleCapacity => Capacity;
        public bool IsWarmingUp => Time.realtimeSinceStartup < warmupUntil;
        public bool HasMinimumSamples => count >= MinimumFrames;

        [Serializable]
        public struct Snapshot
        {
            public int Frames;
            public float AverageMs;
            public float P95Ms;
            public float P99Ms;
            public float MaxMs;
            public float EstimatedFps;
            public float OnePercentLowFps;
        }

        /// <summary>
        /// Advisory heuristics for unstable sampling, independent from saved
        /// Snapshot fields. Does not invalidate isolated frame spikes.
        /// </summary>
        public struct Stability
        {
            public int Frames;
            public float MedianMs;
            public float P95ToMedianRatio;
            public int SpikeFrames;
            public float SpikePercent;
            public bool HasEnoughSamples;
            public bool HasWarning;
            public string Explanation;
        }

        public Stability AnalyzeStability()
        {
            var result = new Stability { Frames = count };
            if (count < MinimumFrames)
            {
                result.Explanation = "Collect at least " + MinimumFrames +
                    " accepted frame intervals to inspect stability.";
                return result;
            }

            var values = SortedSamples();
            // Even sample counts: average the two middle entries.
            int middle = count / 2;
            result.MedianMs = count % 2 == 0
                ? (float)(((double)values[middle - 1] + values[middle]) / 2d)
                : values[middle];
            float p95 = Percentile(values, count, .95f);
            result.P95ToMedianRatio = p95 / result.MedianMs;
            // A spike is strictly greater than twice the median; ties
            // at exactly 2x are not spikes.
            double threshold = 2d * result.MedianMs;
            for (int i = 0; i < count; i++)
                if (values[i] > threshold) result.SpikeFrames++;
            result.SpikePercent = 100f * result.SpikeFrames / count;
            result.HasEnoughSamples = true;
            result.HasWarning = result.P95ToMedianRatio > 1.5f ||
                result.SpikePercent >= 5f;
            result.Explanation = result.HasWarning
                ? "Variable frame intervals detected. Inspect load and repeat " +
                  "the measurement; this is an advisory, not an automatic rejection."
                : "No large variability under the current advisory thresholds.";
            return result;
        }

        void OnEnable() => BeginFreshWindow();

        /// <summary>Discard previous measurements and allow a fresh warm-up window.</summary>
        public void BeginFreshWindow()
        {
            ResetSamples();
            warmupUntil = Time.realtimeSinceStartup + WarmupSeconds;
        }

        void Update()
        {
            if (IsWarmingUp) return;
            RecordFrame(Time.unscaledDeltaTime * 1000f);
        }

        public void ResetSamples()
        {
            dirty = true;
            next = 0;
            count = 0;
        }

        /// <summary>Pure ring-buffer insertion; public to allow deterministic Edit Mode tests.</summary>
        public void RecordFrame(float milliseconds)
        {
            if (float.IsNaN(milliseconds) || float.IsInfinity(milliseconds) ||
                milliseconds <= 0f) return;
            dirty = true;
            frameMs[next] = milliseconds;
            next = (next + 1) % Capacity;
            if (count < Capacity) count++;
#if UNITY_EDITOR || CITY_HIGHWAYS_STANDALONE_SMOKE
            FrameRecorded?.Invoke(milliseconds);
#endif
        }

        /// <summary>Computes percentiles only when requested, never during Update.</summary>
        public Snapshot Capture() =>
            count == 0 ? default : SummarizeSorted(SortedSamples(), count);

        internal static Snapshot Summarize(float[] values)
        {
            Array.Sort(values);
            return SummarizeSorted(values, values.Length);
        }

        static Snapshot SummarizeSorted(float[] values, int count)
        {
            var result = new Snapshot { Frames = count };
            if (count == 0) return result;
            double sum = 0d;
            for (int i = 0; i < count; i++) sum += values[i];
            result.AverageMs = (float)(sum / count);
            result.P95Ms = Percentile(values, count, 0.95f);
            result.P99Ms = Percentile(values, count, 0.99f);
            result.MaxMs = values[count - 1];
            result.EstimatedFps = 1000f / result.AverageMs;
            result.OnePercentLowFps = 1000f / result.P99Ms;
            return result;
        }

        static float Percentile(float[] sorted, int count, float percentile)
        {
            int index = Mathf.Clamp(Mathf.CeilToInt(count * percentile) - 1,
                0, count - 1);
            return sorted[index];
        }
    }
}
