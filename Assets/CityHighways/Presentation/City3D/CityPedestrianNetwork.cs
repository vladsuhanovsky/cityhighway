using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Independent, on-demand planning snapshot. No avatar traversal,
    /// no new walkable surface and no implicit connections between lanes.</summary>
    public sealed class CityPedestrianNetwork
    {
        public const int MaxConnectors = 128, MaxDetourAttempts = 24;
        readonly CityPedestrianGraph graph;
        public int OriginalNodeCount { get; }
        public int NodeCount => graph.NodeCount;
        public int EdgeCount => graph.EdgeCount;
        public int DirectCount { get; private set; }
        public int DetourCount { get; private set; }
        public int DetourAttempts { get; private set; }
        public bool Truncated { get; private set; }

        CityPedestrianNetwork(CityPedestrianGraph original)
        {
            graph = original.Copy();
            OriginalNodeCount = original.NodeCount;
        }

        public bool TryFindRoute(int from, int to, Func<string,bool> locationOpen, out Vector3[] path)
        {
            path = Array.Empty<Vector3>();
            // Private intermediate nodes are not destination IDs.
            if (from < 0 || from >= OriginalNodeCount || to < 0 || to >= OriginalNodeCount ||
                !graph.TryFindPath(from,to,locationOpen,null,out var indices)) return false;
            var points = new Vector3[indices.Length];
            for (int i = 0; i < indices.Length; i++)
                if (!graph.TryGetNode(indices[i],out points[i],out _)) return false;
            path = points;
            return true;
        }

        // The returned controller owns its points and is not attached to
        // a scene Transform. Callers must revalidate route availability.
        public bool TryCreatePlayback(int from, int to, Func<string,bool> locationOpen,
            float speed, float time, out CityPedestrianRoutePlayback playback)
        {
            playback = null;
            return TryFindRoute(from,to,locationOpen,out var points) &&
                CityPedestrianRoutePlayback.TryCreate(points,speed,time,out playback);
        }

#if UNITY_EDITOR
        // Capture every location on the exact chosen route, including intermediate
        // lanes. Do not silently substitute another path after a closure.
        internal bool TryCreatePreviewPlayback(int from, int to, Func<string,bool> locationOpen,
            float time, out CityPedestrianRoutePlayback playback, out string[] requiredLocations)
        {
            playback = null;
            requiredLocations = Array.Empty<string>();
            if (from < 0 || from >= OriginalNodeCount || to < 0 || to >= OriginalNodeCount ||
                !graph.TryFindPath(from,to,locationOpen,null,out var indices)) return false;
            return TryCreatePreviewFromIndices(indices,time,out playback,out requiredLocations);
        }

        internal bool TryCreateClearPreviewPlayback(int from,int to,Func<string,bool> locationOpen,
            IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,Func<float,float,float> height,
            float time,out CityPedestrianRoutePlayback playback,out string[] requiredLocations,
            out CityPedestrianGraph.ClearanceRouteStatus status)
        {
            playback = null;
            requiredLocations = Array.Empty<string>();
            status = CityPedestrianGraph.ClearanceRouteStatus.InvalidInput;
            if (from < 0 || from >= OriginalNodeCount || to < 0 || to >= OriginalNodeCount)
                return false;
            status = graph.FindClearPath(from,to,locationOpen,obstacles,height,out var indices);
            if (status != CityPedestrianGraph.ClearanceRouteStatus.Found) return false;
            if (TryCreatePreviewFromIndices(indices,time,out playback,out requiredLocations)) return true;
            status = CityPedestrianGraph.ClearanceRouteStatus.InvalidInput;
            return false;
        }

        internal bool TryCreateDestinationPreviewPlayback(int from,Func<string,bool> locationOpen,
            IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,Func<float,float,float> height,
            float time,out CityPedestrianRoutePlayback playback,out string[] requiredLocations,
            out int destination,out CityPedestrianGraph.ClearanceRouteStatus status,
            IReadOnlyList<string> recentLocations = null)
        {
            playback = null;
            requiredLocations = Array.Empty<string>();
            destination = -1;
            status = graph.FindClearDestination(from,OriginalNodeCount,locationOpen,obstacles,height,recentLocations,out var indices);
            if (status != CityPedestrianGraph.ClearanceRouteStatus.Found) return false;
            if (!TryCreatePreviewFromIndices(indices,time,out playback,out requiredLocations))
            {
                status = CityPedestrianGraph.ClearanceRouteStatus.InvalidInput;
                return false;
            }
            destination = indices[indices.Length-1];
            return true;
        }

        internal bool TryCreateRecoveryPreviewPlayback(Vector3 position,Vector3 edgeA,Vector3 edgeB,
            Func<string,bool> locationOpen,IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,
            Func<float,float,float> height,float time,out CityPedestrianRoutePlayback playback,
            out string[] requiredLocations,out int destination,out CityPedestrianGraph.ClearanceRouteStatus status)
        {
            playback = null;
            status = graph.FindClearRecoveryPath(position,edgeA,edgeB,OriginalNodeCount,locationOpen,
                obstacles,height,out var points,out requiredLocations,out destination);
            if (status != CityPedestrianGraph.ClearanceRouteStatus.Found) return false;
            if (CityPedestrianRoutePlayback.TryCreate(points,CityPedestrianRoutePlayback.DefaultSpeed,time,out playback))
                return true;
            requiredLocations = Array.Empty<string>();
            destination = -1;
            status = CityPedestrianGraph.ClearanceRouteStatus.InvalidInput;
            return false;
        }

        bool TryCreatePreviewFromIndices(int[] indices,float time,
            out CityPedestrianRoutePlayback playback,out string[] requiredLocations)
        {
            playback = null;
            requiredLocations = Array.Empty<string>();
            var points = new Vector3[indices.Length];
            var locations = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < indices.Length; i++)
            {
                if (!graph.TryGetNode(indices[i],out points[i],out var location)) return false;
                if (seen.Add(location)) locations.Add(location);
            }
            if (!CityPedestrianRoutePlayback.TryCreate(points,CityPedestrianRoutePlayback.DefaultSpeed,time,out playback))
                return false;
            requiredLocations = locations.ToArray();
            return true;
        }
#endif

        public static bool TryBuild(CityPedestrianGraph original,
            IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,
            Func<float,float,float> height, out CityPedestrianNetwork network)
        {
            network = null;
            if (!CityPedestrianConnectorAudit.TryBuild(original,obstacles,height,out var audit)) return false;
            var next = new CityPedestrianNetwork(original) { Truncated = audit.Truncated };
            var candidates = new List<CityPedestrianConnectorAudit.Candidate>(audit.Candidates);
            // Within the bounded audit, prioritize shorter endpoint separation
            // and then stable IDs. Direct links are attempted before detours.
            candidates.Sort((a,b) =>
            {
                int order = (a.B-a.A).sqrMagnitude.CompareTo((b.B-b.A).sqrMagnitude);
                if (order != 0) return order;
                order = a.From.CompareTo(b.From);
                return order != 0 ? order : a.To.CompareTo(b.To);
            });
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var candidate in candidates)
                {
                    bool direct = candidate.Issues == PedestrianConnectorIssue.None;
                    if ((pass == 0) != direct ||
                        (candidate.Issues & PedestrianConnectorIssue.InvalidGeometry) != 0) continue;
                    if (next.DirectCount + next.DetourCount >= MaxConnectors)
                    { next.Truncated = true; break; }
                    if (!direct)
                    {
                        if (next.DetourAttempts >= MaxDetourAttempts)
                        { next.Truncated = true; break; }
                        next.DetourAttempts++;
                    }
                    // Audit and planning share one stable geometry snapshot.
                    // Board limits still apply and all detour edges are audited.
                    if (!CityPedestrianDetourPlanner.TryPlanAudited(candidate,obstacles,height,out var points)) continue;
                    if (!next.graph.TryConnectPolyline(candidate.From,candidate.To,points))
                    { next.Truncated = true; continue; }
                    if (points.Length == 2) next.DirectCount++;
                    else next.DetourCount++;
                }
            }
            network = next;
            return true;
        }
    }
}
