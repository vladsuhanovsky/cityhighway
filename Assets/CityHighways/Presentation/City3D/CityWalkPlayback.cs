using UnityEngine;

namespace CityHighways.Presentation
{
    // Only the selected pedestrian uses this clock. A pause or reversal starts
    // at its last displayed position, independent of the other city actors.
    internal sealed class CityWalkPlayback
    {
        public float StartTime { get; private set; }
        public float Elapsed { get; private set; }
        // Фаза шага растёт в обоих направлениях и замирает на время осмотра.
        public float MovingSeconds { get; private set; }
        public bool Paused { get; set; }
        public bool Reversed { get; set; }
        float lastTime;

        public void Start(float time)
        {
            lastTime = StartTime = time;
            Elapsed = MovingSeconds = 0f;
            hasHeading = false;
            ResumeForward();
        }

        public void Advance(float time)
        {
            if (float.IsNaN(time) || float.IsInfinity(time)) return;
            float delta = time - lastTime;
            lastTime = time;
            if (delta > 0f && !Paused)
            {
                Elapsed += Reversed ? -delta : delta;
                MovingSeconds += delta;
            }
        }

        const float TurnSeconds = .24f;
        bool hasHeading, lastInspecting, lastReversed;
        float turnStart, lastSample;
        Quaternion startHeading, displayed;

        // Сглаживаем только смену режима или направления, не меняя маршрут и позицию.
        internal Quaternion Facing(Quaternion target, float time, bool inspecting, bool reducedMotion)
        {
            if (!hasHeading || reducedMotion || time < lastSample)
            {
                hasHeading = !reducedMotion;
                startHeading = displayed = target;
                turnStart = float.NegativeInfinity;
            }
            else if (inspecting != lastInspecting || Reversed != lastReversed)
            {
                startHeading = displayed;
                turnStart = time;
            }
            lastSample = time;
            lastInspecting = inspecting;
            lastReversed = Reversed;
            float t = Mathf.Clamp01((time - turnStart) / TurnSeconds);
            displayed = t <= 0f ? startHeading : t >= 1f ? target :
                Quaternion.Slerp(startHeading, target, t * t * (3f - 2f * t));
            return displayed;
        }

        public void ResumeForward()
        {
            Paused = false;
            Reversed = false;
        }
    }

    // Deterministic cycling over distinct location IDs. The caller only
    // supplies existing open lanes; no allocations or route graph needed.
    internal static class CityWalkLocations
    {
        public static void Consider(string current, string candidate, ref string first, ref string after)
        {
            if (string.IsNullOrEmpty(current) || string.IsNullOrEmpty(candidate) ||
                string.Equals(current, candidate, System.StringComparison.Ordinal)) return;
            if (first == null || string.CompareOrdinal(candidate, first) < 0) first = candidate;
            if (string.CompareOrdinal(candidate, current) > 0 &&
                (after == null || string.CompareOrdinal(candidate, after) < 0)) after = candidate;
        }
    }

    // Local, explicit opt-in scheduling. No game clock mutation, RNG,
    // persistence or coroutine; a scene owns one scheduler.
    internal sealed class CityInspectionSchedule
    {
        public const float ScanInterval = .5f, Cooldown = 3f;
        public bool Enabled { get; private set; }
        float lastTime, nextScan;
        long lastSite;

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public bool Enable(float time)
        {
            if (!Finite(time)) return false;
            if (Enabled) return true;
            Enabled = true;
            lastTime = nextScan = time;
            lastSite = 0;
            return true;
        }

        public void Disable()
        {
            Enabled = false;
            lastSite = 0;
        }

        public bool ShouldScan(float time)
        {
            if (!Enabled || !Finite(time)) return false;
            // Do not trigger an immediate inspection on clock rollback.
            if (time < lastTime) { lastTime = time; nextScan = time + Cooldown; return false; }
            lastTime = time;
            if (time < nextScan) return false;
            nextScan = time + ScanInterval;
            return true;
        }

        public bool TryAccept(long site, float time)
        {
            if (!Enabled || !Finite(time) || site <= 0 || site == lastSite) return false;
            lastSite = site;
            return true;
        }

        public void Finished(float time)
        {
            if (!Enabled || !Finite(time)) return;
            lastTime = time;
            nextScan = time + Cooldown;
        }
    }
}
