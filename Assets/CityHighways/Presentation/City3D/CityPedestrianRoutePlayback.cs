using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>One-shot polyline playback for a caller-owned preview.
    /// No Transform mutation, animation controller or match-clock writes.
    /// The caller must certify walkable surfaces before live traversal.</summary>
    public sealed class CityPedestrianRoutePlayback
    {
        public const float DefaultSpeed = ProfilePadRoute.Speed;
        public const float MaxTimeStep = .25f, MaxSpeed = .04f;
        readonly Vector3[] points;
        readonly float[] distances;
        readonly float speed;
        float lastTime;
        public float Length => distances[distances.Length-1];
        public float Distance { get; private set; }
        public bool Paused { get; private set; }
        public bool Reversed { get; private set; }
        public bool Cancelled { get; private set; }
        public bool Arrived => !Cancelled && (Reversed ? Distance <= 0f : Distance >= Length);
        public bool Moving => !Paused && !Cancelled && !Arrived;

        CityPedestrianRoutePlayback(Vector3[] points, float[] distances, float speed, float time)
        {
            this.points = points; this.distances = distances;
            this.speed = speed; lastTime = time;
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public static bool TryCreate(IReadOnlyList<Vector3> route, float speed, float time,
            out CityPedestrianRoutePlayback playback)
        {
            playback = null;
            if (route == null || route.Count < 2 || route.Count > CityPedestrianGraph.MaxNodes ||
                !Finite(speed) || speed <= 0f || speed > MaxSpeed || !Finite(time)) return false;
            var points = new Vector3[route.Count];
            var distances = new float[route.Count];
            for (int i = 0; i < route.Count; i++)
            {
                var point = route[i];
                if (!CharacterObservation.IsFinite(point) ||
                    Mathf.Abs(point.x) > BoardLayout.WorldWidth*.5f ||
                    Mathf.Abs(point.z) > BoardLayout.WorldDepth*.5f) return false;
                points[i] = point;
                if (i == 0) continue;
                var delta = point-points[i-1];
                float length = delta.magnitude;
                delta.y = 0f;
                if (!Finite(length) || delta.sqrMagnitude <
                    CityPedestrianGraph.MinimumHorizontalLength*CityPedestrianGraph.MinimumHorizontalLength) return false;
                distances[i] = distances[i-1]+length;
                if (!Finite(distances[i]) || distances[i] <= distances[i-1]) return false;
            }
            playback = new CityPedestrianRoutePlayback(points,distances,speed,time);
            return true;
        }

#if UNITY_EDITOR
        // Editor visualization gets an independent snapshot, not mutable playback storage.
        internal Vector3[] CopyRoutePoints() => (Vector3[])points.Clone();

        internal bool TryGetInteriorSegment(out Vector3 a,out Vector3 b)
        {
            a = b = default;
            for (int i = 0; i < distances.Length-1; i++)
                if (Distance > distances[i] && Distance < distances[i+1])
                { a = points[i]; b = points[i+1]; return true; }
            return false;
        }
#endif

        public void SetPaused(bool paused)
        {
            if (!Cancelled) Paused = paused;
        }

        public void Reverse()
        {
            if (!Cancelled) Reversed = !Reversed;
        }

        public void Cancel()
        {
            Cancelled = true;
            Paused = true;
        }

        // Availability is supplied for the whole route, not just its
        // destination. A lost route freezes at the last displayed position.
        // Never catch up a paused frame or a long rendering stall.
        public void Advance(float time, bool routeAvailable)
        {
            if (Cancelled) return;
            if (!routeAvailable) { Cancel(); return; }
            if (!Finite(time)) return;
            double delta = (double)time-lastTime;
            lastTime = time;
            if (!Moving || delta <= 0d) return;
            float step = speed*(float)Math.Min(delta,MaxTimeStep);
            Distance = Mathf.Clamp(Distance+(Reversed ? -step : step),0f,Length);
        }

        // At an exact bend, face the next edge in the direction of travel.
        // Heading is horizontal; slope affects distance/position, not pitch.
        public void Sample(out Vector3 position, out Quaternion heading)
        {
            int edge = 0, last = points.Length-2;
            while (edge < last && (Reversed ? Distance > distances[edge+1] :
                Distance >= distances[edge+1])) edge++;
            float t = (Distance-distances[edge])/(distances[edge+1]-distances[edge]);
            // Exact endpoints are required for a continuous route handoff.
            position = Distance == distances[edge] ? points[edge] :
                Distance == distances[edge+1] ? points[edge+1] :
                Vector3.Lerp(points[edge],points[edge+1],t);
            var direction = points[edge+1]-points[edge];
            direction.y = 0f;
            heading = Quaternion.LookRotation((Reversed ? -direction : direction).normalized,Vector3.up);
        }
    }
}
