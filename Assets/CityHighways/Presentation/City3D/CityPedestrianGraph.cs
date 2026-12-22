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

        // Independent graph with stable original node IDs.
        internal CityPedestrianGraph Copy()
        {
            var copy = new CityPedestrianGraph();
            for (int i = 0; i < NodeCount; i++) copy.AddNode(positions[i], locations[i]);
            for (int i = 0; i < NodeCount; i++)
                foreach (int j in links[i])
                    if (i < j) copy.TryConnect(i,j);
            return copy;
        }

        // All intermediate nodes are private to this connector. They inherit
        // the first location, and the final edge still requires the other
        // endpoint to be open. No implicit links at geometric intersections.
        // Caller validates obstacle clearance before insertion.
        internal bool TryConnectPolyline(int from, int to, IReadOnlyList<Vector3> points)
        {
            if (!ValidNode(from) || !ValidNode(to) || from == to || points == null ||
                points.Count < 2 || points.Count > 4 ||
                !positions[from].Equals(points[0]) || !positions[to].Equals(points[points.Count-1]) ||
                links[from].Contains(to) || NodeCount > MaxNodes - (points.Count-2) ||
                EdgeCount > MaxEdges - (points.Count-1)) return false;
            for (int i = 1; i < points.Count; i++)
                if (!ValidSegment(points[i-1],points[i])) return false;
            int previous = from;
            for (int i = 1; i < points.Count-1; i++)
            {
                int next = AddNode(points[i],locations[from]);
                TryConnect(previous,next);
                previous = next;
            }
            return TryConnect(previous,to);
        }

        // No snapping: a mid-edge or ambiguous position is not a valid
        // origin for a new route. IDs are always from this fresh snapshot.
        public bool TryFindUniqueEndpoint(Vector3 position,out int node)
        {
            node = -1;
            if (!CharacterObservation.IsFinite(position)) return false;
            for (int i = 0; i < NodeCount; i++)
            {
                if (!positions[i].Equals(position)) continue;
                if (node >= 0) { node = -1; return false; }
                node = i;
            }
            return node >= 0;
        }

        // Identify an unambiguous original edge without changing the position.
        // Do not infer a nearby lane or choose arbitrarily at intersections.
        public bool TryFindUniqueInteriorEdge(Vector3 position,string location,out Vector3 edgeA,out Vector3 edgeB)
        {
            edgeA = edgeB = default;
            if (!CharacterObservation.IsFinite(position) || string.IsNullOrEmpty(location)) return false;
            for (int i = 0; i < NodeCount; i++)
                if (positions[i].Equals(position)) return false;

            int foundA = -1, foundB = -1;
            for (int i = 0; i < NodeCount; i++)
                foreach (int j in links[i])
                {
                    if (i >= j || !IsInteriorPosition(position,positions[i],positions[j])) continue;
                    if (foundA >= 0) return false;
                    foundA = i;
                    foundB = j;
                }
            if (foundA < 0 || locations[foundA] != location || locations[foundB] != location)
                return false;
            var a = positions[foundA];
            var b = positions[foundB];
            if (!TryFindUniqueEndpoint(a,out _) || !TryFindUniqueEndpoint(b,out _)) return false;
            edgeA = a;
            edgeB = b;
            return true;
        }

        static bool IsInteriorPosition(Vector3 position,Vector3 a,Vector3 b)
        {
            if (!ValidSegment(a,position) || !ValidSegment(position,b)) return false;
            var delta = b-a;
            float t = Vector3.Dot(position-a,delta)/delta.sqrMagnitude;
            return t > 0f && t < 1f && (Vector3.Lerp(a,b,t)-position).sqrMagnitude <= 1e-12f;
        }

        // A temporary origin is linked only to the two endpoints of the
        // exact previous edge, if that edge still exists in the fresh graph.
        // Never project onto a different edge or create a proximity shortcut.
        public ClearanceRouteStatus FindClearRecoveryPath(Vector3 position,Vector3 edgeA,Vector3 edgeB,
            int originalNodeCount,Func<string,bool> locationOpen,
            IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,Func<float,float,float> height,
            out Vector3[] path,out string[] requiredLocations,out int destination)
        {
            path = Array.Empty<Vector3>();
            requiredLocations = Array.Empty<string>();
            destination = -1;
            if (originalNodeCount <= 0 || originalNodeCount > NodeCount ||
                !CharacterObservation.IsFinite(position) || !TryFindUniqueEndpoint(edgeA,out int a) ||
                !TryFindUniqueEndpoint(edgeB,out int b) || !links[a].Contains(b) ||
                !ValidSegment(edgeA,position) || !ValidSegment(position,edgeB) ||
                obstacles == null || obstacles.Count > CityPedestrianConnectorAudit.MaxObstacles || height == null)
                return ClearanceRouteStatus.InvalidInput;
            if (!IsInteriorPosition(position,edgeA,edgeB))
                return ClearanceRouteStatus.InvalidInput;
            if (locationOpen != null && (!locationOpen(locations[a]) || !locationOpen(locations[b])))
                return ClearanceRouteStatus.NoRoute;
            if (NodeCount >= MaxNodes || EdgeCount > MaxEdges-2 ||
                (long)(EdgeCount+3)*obstacles.Count > CityPedestrianConnectorAudit.MaxRouteObstacleChecks)
                return ClearanceRouteStatus.BudgetExceeded;
            foreach (var obstacle in obstacles)
                if (!obstacle.IsValid) return ClearanceRouteStatus.InvalidInput;
            if (CityPedestrianConnectorAudit.Evaluate(edgeA,edgeB,obstacles,height) != PedestrianConnectorIssue.None)
                return ClearanceRouteStatus.NoRoute;
            var copy = Copy();
            int origin = copy.AddNode(position,locations[a]);
            if (!copy.TryConnect(origin,a) || !copy.TryConnect(origin,b))
                return ClearanceRouteStatus.InvalidInput;
            var status = copy.FindClearPathTo(origin,node=>node < originalNodeCount,true,
                locationOpen,obstacles,height,out var indices);
            if (status != ClearanceRouteStatus.Found) return status;
            var points = new Vector3[indices.Length];
            var required = new List<string> { locations[a] };
            if (!required.Contains(locations[b])) required.Add(locations[b]);
            for (int i = 0; i < indices.Length; i++)
            {
                copy.TryGetNode(indices[i],out points[i],out var location);
                if (!required.Contains(location)) required.Add(location);
            }
            path = points;
            requiredLocations = required.ToArray();
            destination = indices[indices.Length-1];
            return status;
        }

        public enum ClearanceRouteStatus { Found, InvalidInput, BudgetExceeded, NoRoute }

        /// <summary>Shortest path among edges passing the conservative clearance
        /// policy. Explicit failure rather than an unchecked fallback.</summary>
        public ClearanceRouteStatus FindClearPath(int from, int to, Func<string,bool> locationOpen,
            IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,
            Func<float,float,float> height, out int[] path)
        {
            return FindClearPathTo(from,node=>node == to,ValidNode(to) && from != to,
                locationOpen,obstacles,height,out path);
        }

        // Single bounded Dijkstra search: select the nearest reachable original
        // endpoint in another location, not a private connector waypoint.
        public ClearanceRouteStatus FindClearDestination(int from,int originalNodeCount,
            Func<string,bool> locationOpen,IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,
            Func<float,float,float> height,out int[] path)
        {
            return FindClearDestination(from,originalNodeCount,locationOpen,obstacles,height,null,out path);
        }

        public const int MaxRecentLocations = 3;

        // Prefer an unvisited-in-recent-history destination; if none is
        // reachable, return the nearest eligible recent one from the SAME
        // search. Recent locations remain valid intermediate nodes.
        public ClearanceRouteStatus FindClearDestination(int from,int originalNodeCount,
            Func<string,bool> locationOpen,IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,
            Func<float,float,float> height,IReadOnlyList<string> recentLocations,out int[] path)
        {
            bool valid = originalNodeCount > 0 && originalNodeCount <= NodeCount &&
                from >= 0 && from < originalNodeCount &&
                (recentLocations == null || recentLocations.Count <= MaxRecentLocations);
            bool Eligible(int node) => node < originalNodeCount && locations[node] != locations[from];
            bool Preferred(int node)
            {
                if (!Eligible(node)) return false;
                if (recentLocations != null)
                    for (int i = 0; i < recentLocations.Count; i++)
                        if (recentLocations[i] == locations[node]) return false;
                return true;
            }
            return FindClearPathTo(from,Preferred,valid,locationOpen,obstacles,height,out path,Eligible);
        }

        ClearanceRouteStatus FindClearPathTo(int from,Func<int,bool> destination,bool validDestination,
            Func<string,bool> locationOpen,IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> obstacles,
            Func<float,float,float> height,out int[] path,Func<int,bool> fallback = null)
        {
            path = Array.Empty<int>();
            if (!ValidNode(from) || !validDestination || obstacles == null ||
                obstacles.Count > CityPedestrianConnectorAudit.MaxObstacles || height == null)
                return ClearanceRouteStatus.InvalidInput;
            foreach (var obstacle in obstacles)
                if (!obstacle.IsValid) return ClearanceRouteStatus.InvalidInput;
            // Each undirected edge is considered at most once by Dijkstra
            // (the opposite direction points to a visited node).
            if ((long)EdgeCount*obstacles.Count > CityPedestrianConnectorAudit.MaxRouteObstacleChecks)
                return ClearanceRouteStatus.BudgetExceeded;
            bool OnBoard(Vector3 p) => Mathf.Abs(p.x) <= BoardLayout.WorldWidth*.5f &&
                Mathf.Abs(p.z) <= BoardLayout.WorldDepth*.5f;
            bool Clear(int a,int b) => OnBoard(positions[a]) && OnBoard(positions[b]) &&
                CityPedestrianConnectorAudit.Evaluate(positions[a],positions[b],obstacles,height)
                    == PedestrianConnectorIssue.None;
            return TryFindPathTo(from,destination,locationOpen,Clear,out path,fallback)
                ? ClearanceRouteStatus.Found : ClearanceRouteStatus.NoRoute;
        }

        /// <summary>Dijkstra with deterministic node-index tie breaking.
        /// Predicates must be stable for this query; both endpoints of every
        /// edge must be open. Failed queries return an empty caller-owned path.</summary>
        public bool TryFindPath(int from, int to, Func<string, bool> locationOpen,
            Func<int, int, bool> connectionOpen, out int[] path)
        {
            path = Array.Empty<int>();
            if (!ValidNode(to)) return false;
            return TryFindPathTo(from,node=>node == to,locationOpen,connectionOpen,out path);
        }

        // Одна запись на узел. При равной длине сохраняем прежний порядок по индексу.
        sealed class SearchBuffer
        {
            public readonly double[] Distance;
            public readonly int[] Previous;
            readonly int[] heap, slot;
            int count;
            const int Unseen = -1, Closed = -2;

            public SearchBuffer(int capacity)
            {
                Distance = new double[capacity];
                Previous = new int[capacity];
                heap = new int[capacity];
                slot = new int[capacity];
            }

            public void Reset(List<string> ids, int n, Func<string, bool> open)
            {
                count = 0;
                for (int i = 0; i < n; i++)
                {
                    slot[i] = open == null || open(ids[i]) ? Unseen : Closed;
                    Distance[i] = double.PositiveInfinity;
                    Previous[i] = -1;
                }
            }

            public bool IsClosed(int node) => slot[node] == Closed;

            bool Before(int a, int b) => Distance[a] < Distance[b] ||
                (Distance[a] == Distance[b] && a < b);

            void Put(int index, int node)
            {
                heap[index] = node;
                slot[node] = index;
            }

            public void Improve(int node, double distance, int previous)
            {
                Distance[node] = distance;
                Previous[node] = previous;
                int index = slot[node] == Unseen ? count++ : slot[node];
                while (index > 0)
                {
                    int parent = (index - 1) / 2;
                    if (!Before(node, heap[parent])) break;
                    Put(index, heap[parent]);
                    index = parent;
                }
                Put(index, node);
            }

            public bool TryPop(out int node)
            {
                node = -1;
                if (count == 0) return false;
                node = heap[0];
                slot[node] = Closed;
                int last = heap[--count];
                if (count == 0) return true;
                int index = 0;
                while (2 * index + 1 < count)
                {
                    int child = 2 * index + 1;
                    if (child + 1 < count && Before(heap[child + 1], heap[child])) child++;
                    if (!Before(heap[child], last)) break;
                    Put(index, heap[child]);
                    index = child;
                }
                Put(index, last);
                return true;
            }
        }

        SearchBuffer spareSearch;

        bool TryFindPathTo(int from,Func<int,bool> destination,Func<string,bool> locationOpen,
            Func<int,int,bool> connectionOpen,out int[] path,Func<int,bool> fallback = null)
        {
            path = Array.Empty<int>();
            if (!ValidNode(from)) return false;
            int n = NodeCount;
            // Предикаты могут запустить вложенный поиск. Активный буфер не разделяем.
            var search = System.Threading.Interlocked.Exchange(ref spareSearch, null);
            if (search == null || search.Distance.Length < n)
                search = new SearchBuffer(Mathf.NextPowerOfTwo(n));
            try
            {
                search.Reset(locations, n, locationOpen);
                if (search.IsClosed(from)) return false;
                search.Improve(from, 0d, -1);
                int fallbackNode = -1;
                while (search.TryPop(out int current))
                {
                    double best = search.Distance[current];
                    if (destination(current))
                    {
                        path = ReconstructPath(current,search.Previous);
                        return true;
                    }
                    if (fallbackNode < 0 && fallback != null && fallback(current))
                        fallbackNode = current;
                    foreach (int next in links[current])
                    {
                        if (search.IsClosed(next) ||
                            (connectionOpen != null && !connectionOpen(current, next))) continue;
                        double candidate = best + Vector3.Distance(positions[current], positions[next]);
                        if (candidate < search.Distance[next])
                            search.Improve(next, candidate, current);
                    }
                }
                if (fallbackNode < 0) return false;
                path = ReconstructPath(fallbackNode,search.Previous);
                return true;
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref spareSearch, search);
            }
        }

        static int[] ReconstructPath(int destination,int[] previous)
        {
            int length = 0;
            for (int i = destination; i >= 0; i = previous[i]) length++;
            var route = new int[length];
            for (int i = destination; i >= 0; i = previous[i]) route[--length] = i;
            return route;
        }
    }
}
