using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Bounded local connector planning, not general city pathfinding.
    /// Returned points are a diagnostic proposal, not a walkable surface.</summary>
    public static class CityPedestrianDetourPlanner
    {
        public const int MaxAlternatives = 16;
        public const float MaxRouteLength = 1.25f;
        static readonly float[] Offsets = { .03f, .06f, .12f, .18f };

        static bool OnBoard(Vector3 point)
        {
            return CharacterObservation.IsFinite(point) &&
                Mathf.Abs(point.x) <= BoardLayout.WorldWidth * .5f &&
                Mathf.Abs(point.z) <= BoardLayout.WorldDepth * .5f;
        }

        public static bool TryPlan(Vector3 start, Vector3 end,
            IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,
            Func<float,float,float> height, out Vector3[] path)
        {
            return TryPlanCore(start,end,obstacles,height,null,out path);
        }

        // Only the network builder calls this with a candidate from the
        // immediately preceding audit of the same stable geometry snapshot.
        // Never cache or reuse this verdict across scene changes.
        internal static bool TryPlanAudited(CityPedestrianConnectorAudit.Candidate candidate,
            IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,
            Func<float,float,float> height,out Vector3[] path)
        {
            return TryPlanCore(candidate.A,candidate.B,obstacles,height,candidate.Issues,out path);
        }

        static bool TryPlanCore(Vector3 start,Vector3 end,
            IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,
            Func<float,float,float> height,PedestrianConnectorIssue? auditedDirect,out Vector3[] path)
        {
            path = Array.Empty<Vector3>();
            if (!OnBoard(start) || !OnBoard(end) || obstacles == null ||
                obstacles.Count > CityPedestrianConnectorAudit.MaxObstacles || height == null) return false;
            if (!auditedDirect.HasValue)
                foreach (var obstacle in obstacles) if (!obstacle.IsValid) return false;
            var flat = end - start;
            flat.y = 0f;
            float distance = flat.magnitude;
            if (distance < CityPedestrianGraph.MinimumHorizontalLength ||
                distance > CityPedestrianConnectorAudit.MaxDistance) return false;

            var direct = auditedDirect ?? CityPedestrianConnectorAudit.Evaluate(start,end,obstacles,height);
            if (direct == PedestrianConnectorIssue.None)
            {
                path = new[] { start,end };
                return true;
            }
            if ((direct & PedestrianConnectorIssue.InvalidGeometry) != 0) return false;

            Vector3 side = new Vector3(-flat.z,0f,flat.x) / distance;
            Vector3[] best = null;
            float bestLength = MaxRouteLength;
            Vector3 GroundPoint(float along, float offset)
            {
                var point = start + flat * along + side * offset;
                point.y = height(point.x,point.z);
                return point;
            }
            void Consider(Vector3[] proposed)
            {
                float length = 0f;
                for (int i = 0; i < proposed.Length; i++)
                {
                    if (!OnBoard(proposed[i])) return;
                    if (i > 0) length += Vector3.Distance(proposed[i-1],proposed[i]);
                }
                // Keep the first equal-length candidate for stable tie breaking.
                if (length > MaxRouteLength || (best != null && length >= bestLength - .000001f)) return;
                for (int i = 1; i < proposed.Length; i++)
                    if (CityPedestrianConnectorAudit.Evaluate(proposed[i-1],proposed[i],obstacles,height)
                        != PedestrianConnectorIssue.None) return;
                best = proposed;
                bestLength = length;
            }
            // Four offsets, two sides, one- and two-bend candidates.
            // Every segment independently clears the same obstacle/terrain policy.
            foreach (float offset in Offsets)
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    float lateral = offset * sign;
                    Consider(new[] { start,GroundPoint(.5f,lateral),end });
                    Consider(new[] { start,GroundPoint(.25f,lateral),GroundPoint(.75f,lateral),end });
                }
            if (best == null) return false;
            path = best;
            return true;
        }
    }
}
