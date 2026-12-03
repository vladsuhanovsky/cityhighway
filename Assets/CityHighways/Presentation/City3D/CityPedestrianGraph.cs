using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Bounded read-only route queries over explicitly supplied pedestrian
    /// connections. No implicit proximity links or road-to-sidewalk conversion.</summary>
    public sealed class CityPedestrianGraph
    {
        public const int MaxNodes = 2048, MaxEdges = 4096;
        public const float MinimumHorizontalLength = .0001f;
        readonly List<Vector3> positions = new List<Vector3>();
        readonly List<string> locations = new List<string>();
        readonly List<List<int>> links = new List<List<int>>();
        public int NodeCount => positions.Count;
        public int EdgeCount { get; private set; }

        bool ValidNode(int node) => node >= 0 && node < NodeCount;

        static bool ValidSegment(Vector3 a, Vector3 b)
        {
            if (!CharacterObservation.IsFinite(a) || !CharacterObservation.IsFinite(b)) return false;
            var delta = b - a;
            float length = delta.magnitude;
            delta.y = 0f;
            return !float.IsNaN(length) && !float.IsInfinity(length) &&
                delta.sqrMagnitude >= MinimumHorizontalLength * MinimumHorizontalLength;
        }

        public bool TryGetNode(int node, out Vector3 position, out string location)
        {
            position = default; location = null;
            if (!ValidNode(node)) return false;
            position = positions[node]; location = locations[node];
            return true;
        }

        int AddNode(Vector3 position, string location)
        {
            int index = NodeCount;
            positions.Add(position);
            locations.Add(location);
            links.Add(new List<int>());
            return index;
        }

        public bool TryAddLane(string location, Vector3 a, Vector3 b, out int start, out int end)
        {
            start = end = -1;
            if (string.IsNullOrWhiteSpace(location) || !ValidSegment(a, b) ||
                NodeCount > MaxNodes - 2 || EdgeCount >= MaxEdges) return false;
            start = AddNode(a, location); end = AddNode(b, location);
            return TryConnect(start, end);
        }

        // A caller must explicitly validate any added connection against the
        // relevant city geometry. A matching endpoint alone proves nothing.
        public bool TryConnect(int a, int b)
        {
            if (!ValidNode(a) || !ValidNode(b) || a == b || !ValidSegment(positions[a], positions[b])) return false;
            if (links[a].Contains(b)) return true;
            if (EdgeCount >= MaxEdges) return false;
            links[a].Add(b); links[b].Add(a); EdgeCount++;
            return true;
        }

        /// <summary>Dijkstra with deterministic node-index tie breaking.
        /// Predicates must be stable for this query; both endpoints of every
        /// edge must be open. Failed queries return an empty caller-owned path.</summary>
        public bool TryFindPath(int from, int to, Func<string, bool> locationOpen,
            Func<int, int, bool> connectionOpen, out int[] path)
        {
            path = Array.Empty<int>();
            if (!ValidNode(from) || !ValidNode(to)) return false;
            int n = NodeCount;
            var allowed = new bool[n];
            var visited = new bool[n];
            var distance = new double[n];
            var previous = new int[n];
            for (int i = 0; i < n; i++)
            {
                allowed[i] = locationOpen == null || locationOpen(locations[i]);
                distance[i] = double.PositiveInfinity;
                previous[i] = -1;
            }
            if (!allowed[from] || !allowed[to]) return false;
            distance[from] = 0d;
            for (int count = 0; count < n; count++)
            {
                int current = -1;
                double best = double.PositiveInfinity;
                for (int i = 0; i < n; i++)
                    if (allowed[i] && !visited[i] && distance[i] < best)
                    { current = i; best = distance[i]; }
                if (current < 0) break;
                if (current == to)
                {
                    var route = new List<int>();
                    for (int i = to; i >= 0; i = previous[i]) route.Add(i);
                    route.Reverse();
                    path = route.ToArray();
                    return true;
                }
                visited[current] = true;
                foreach (int next in links[current])
                {
                    if (!allowed[next] || visited[next] ||
                        (connectionOpen != null && !connectionOpen(current, next))) continue;
                    double candidate = best + Vector3.Distance(positions[current], positions[next]);
                    if (candidate < distance[next])
                    { distance[next] = candidate; previous[next] = current; }
                }
            }
            return false;
        }
    }
}
