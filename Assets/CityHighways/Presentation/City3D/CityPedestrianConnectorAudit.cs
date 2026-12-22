using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    [Flags]
    public enum PedestrianConnectorIssue
    {
        None = 0, InvalidGeometry = 1, Road = 2, Water = 4,
        Building = 8, Station = 16, Hub = 32, Terrain = 64, PrefabBounds = 128
    }

    /// <summary>Planning-only geometry. A clear candidate is not an authored
    /// sidewalk or proof of actual prefab/prop clearance.</summary>
    public sealed class CityPedestrianConnectorAudit
    {
        public const int MaxCandidates = 512, MaxObstacles = 50000;
        public const float MaxDistance = .75f, Clearance = .012f;
        public const float TerrainStep = .01f, MaxGrade = .35f, MaxGroundDeviation = .012f;

        public readonly struct Candidate
        {
            public readonly int From, To;
            public readonly Vector3 A, B;
            public readonly PedestrianConnectorIssue Issues;
            public Candidate(int from, int to, Vector3 a, Vector3 b, PedestrianConnectorIssue issues)
            { From = from; To = to; A = a; B = b; Issues = issues; }
        }

        public readonly struct Obstacle
        {
            readonly Vector2 a, b;
            readonly Vector2 min, max;
            readonly float reachSquared, cos, sin;
            readonly bool box;
            public readonly PedestrianConnectorIssue Issue;
            Obstacle(Vector2 a, Vector2 b, float radius, float yaw, bool box, PedestrianConnectorIssue issue)
            {
                this.a = a;
                this.box = box;
                Issue = issue;
                IsValid = Finite(a.x) && Finite(a.y) && Finite(b.x) && Finite(b.y) &&
                    Finite(radius) && Finite(yaw) && radius >= 0f &&
                    (!box || (b.x > 0f && b.y > 0f)) && issue != PedestrianConnectorIssue.None;

                // Снимок неизменяем. Для здания b хранит полуразмер с отступом,
                // для дороги или реки — вторую точку осевой линии.
                var extent = box ? b + Vector2.one * Clearance : b;
                this.b = extent;
                float reach = box ? extent.magnitude : radius + Clearance;
                var margin = Vector2.one * reach;
                min = (box ? a : Vector2.Min(a, b)) - margin;
                max = (box ? a : Vector2.Max(a, b)) + margin;
                reachSquared = reach * reach;
                float angle = box && Finite(yaw) ? yaw * Mathf.Deg2Rad : 0f;
                cos = box ? Mathf.Cos(angle) : 1f;
                sin = box ? Mathf.Sin(angle) : 0f;
            }

            public static Obstacle Corridor(Vector2 a, Vector2 b, float radius, PedestrianConnectorIssue issue) =>
                new Obstacle(a, b, radius, 0f, false, issue);
            public static Obstacle Footprint(Vector2 center, Vector2 halfSize, float yaw, PedestrianConnectorIssue issue) =>
                new Obstacle(center, halfSize, 0f, yaw, true, issue);

            public bool IsValid { get; }

            public bool Blocks(Vector2 start, Vector2 end)
            {
                return !IsValid || BlocksValid(start,end);
            }

            // Call only after validating this immutable obstacle value.
            internal bool BlocksValid(Vector2 start,Vector2 end)
            {
                if (!Overlaps(start, end, min, max)) return false;
                if (!box) return SegmentDistanceSquared(start, end, a, b) <= reachSquared;
                var half = b;
                // Pass the center explicitly; a struct's local function
                // cannot capture instance members of this (CS1673).
                static Vector2 Local(Vector2 point, Vector2 center, float cosine, float sine)
                {
                    var d = point - center;
                    return new Vector2(cosine * d.x - sine * d.y, sine * d.x + cosine * d.y);
                }
                var s = Local(start, a, cos, sin); var e = Local(end, a, cos, sin);
                float low = 0f, high = 1f;
                return Clip(s.x, e.x - s.x, half.x, ref low, ref high) &&
                    Clip(s.y, e.y - s.y, half.y, ref low, ref high);
            }
        }

        public const int MaxPrefabRoots = 2048, MaxPrefabRenderers = 8192;

        // Snapshot only explicitly registered city instances. Do not query
        // district batches, terrain, animated cars or the pedestrian itself.
        // Include hidden/inactive mesh renderers conservatively so a district
        // visibility or LOD change cannot turn a blocked path into a false clear.
        public static bool TryAppendPrefabBounds(IReadOnlyList<GameObject> roots,
            List<Obstacle> obstacles, out int rendererCount)
        {
            rendererCount = 0;
            if (roots == null || obstacles == null || roots.Count > MaxPrefabRoots ||
                obstacles.Count > MaxObstacles) return false;
            var pending = new List<Obstacle>();
            var renderers = new List<Renderer>();
            foreach (var root in roots)
            {
                if (root == null) return false;
                int before = pending.Count;
                root.GetComponentsInChildren(true, renderers);
                foreach (var renderer in renderers)
                {
                    if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
                    if (pending.Count >= MaxPrefabRenderers ||
                        pending.Count >= MaxObstacles - obstacles.Count) return false;
                    Bounds bounds = renderer.bounds;
                    if (!CharacterObservation.IsFinite(bounds.center) ||
                        !CharacterObservation.IsFinite(bounds.size) || bounds.size.x < 0f ||
                        bounds.size.y < 0f || bounds.size.z < 0f || bounds.size.sqrMagnitude <= 0f) return false;
                    // Treat even planar geometry as a thin obstacle; projected
                    // AABBs deliberately block overhangs as well as solid walls.
                    var obstacle = Obstacle.Footprint(Flat(bounds.center),
                        new Vector2(Mathf.Max(.0001f,bounds.extents.x),Mathf.Max(.0001f,bounds.extents.z)),
                        0f,PedestrianConnectorIssue.PrefabBounds);
                    if (!obstacle.IsValid) return false;
                    pending.Add(obstacle);
                }
                // A tracked root with no supported geometry is unknown, not empty.
                if (before == pending.Count) return false;
            }
            obstacles.AddRange(pending);
            rendererCount = pending.Count;
            return true;
        }

        public int PrefabRendererCount { get; private set; }

        public static bool TryBuildWithPrefabBounds(CityPedestrianGraph graph, List<Obstacle> planned,
            IReadOnlyList<GameObject> roots, Func<float,float,float> height, out CityPedestrianConnectorAudit audit)
        {
            audit = null;
            if (planned == null) return false;
            var combined = new List<Obstacle>(planned);
            if (!TryAppendPrefabBounds(roots,combined,out var count) ||
                !TryBuild(graph,combined,height,out audit)) return false;
            audit.PrefabRendererCount = count;
            return true;
        }

        public IReadOnlyList<Candidate> Candidates { get; }
        public int ClearCount { get; }
        public bool Truncated { get; }

        CityPedestrianConnectorAudit(List<Candidate> candidates, int clear, bool truncated)
        { Candidates = candidates.AsReadOnly(); ClearCount = clear; Truncated = truncated; }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
        static bool Overlaps(Vector2 a, Vector2 b, Vector2 min, Vector2 max) =>
            Mathf.Min(a.x,b.x) <= max.x && Mathf.Max(a.x,b.x) >= min.x &&
            Mathf.Min(a.y,b.y) <= max.y && Mathf.Max(a.y,b.y) >= min.y;

        static bool Clip(float origin, float delta, float half, ref float low, ref float high)
        {
            if (Mathf.Abs(delta) < 1e-8f) return Mathf.Abs(origin) <= half;
            float a = (-half - origin) / delta, b = (half - origin) / delta;
            low = Mathf.Max(low, Mathf.Min(a,b)); high = Mathf.Min(high, Mathf.Max(a,b));
            return low <= high;
        }

        static double Cross(Vector2 a, Vector2 b) => (double)a.x*b.y - (double)a.y*b.x;

        static float PointDistanceSquared(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b-a;
            float length = d.sqrMagnitude;
            float t = length > 0f ? Mathf.Clamp01(Vector2.Dot(p-a,d)/length) : 0f;
            return (p-a-d*t).sqrMagnitude;
        }

        static float SegmentDistanceSquared(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            var r = b-a; var s = d-c; var q = c-a;
            double den = Cross(r,s);
            if (den != 0d)
            {
                double t = Cross(q,s)/den, u = Cross(q,r)/den;
                if (t >= 0d && t <= 1d && u >= 0d && u <= 1d) return 0f;
            }
            // Also covers parallel/collinear segments and point obstacles.
            return Mathf.Min(Mathf.Min(PointDistanceSquared(a,c,d), PointDistanceSquared(b,c,d)),
                Mathf.Min(PointDistanceSquared(c,a,b), PointDistanceSquared(d,a,b)));
        }

        public static PedestrianConnectorIssue Evaluate(Vector3 a, Vector3 b,
            IReadOnlyList<Obstacle> obstacles, Func<float,float,float> height)
        {
            if (!CharacterObservation.IsFinite(a) || !CharacterObservation.IsFinite(b) ||
                obstacles == null || obstacles.Count > MaxObstacles || height == null)
                return PedestrianConnectorIssue.InvalidGeometry;
            var start = Flat(a);
            var end = Flat(b);
            float distance = Vector2.Distance(start,end);
            if (!Finite(distance) || distance < CityPedestrianGraph.MinimumHorizontalLength || distance > MaxDistance)
                return PedestrianConnectorIssue.InvalidGeometry;
            var issues = PedestrianConnectorIssue.None;
            for (int index = 0; index < obstacles.Count; index++)
            {
                var obstacle = obstacles[index];
                if (!obstacle.IsValid) issues |= PedestrianConnectorIssue.InvalidGeometry;
                else if (obstacle.BlocksValid(start,end)) issues |= obstacle.Issue;
            }
            int steps = Mathf.CeilToInt(distance / TerrainStep);
            float previous = 0f;
            for (int i = 0; i <= steps; i++)
            {
                var point = Vector3.Lerp(a,b,i/(float)steps);
                float ground = height(point.x,point.z);
                if (!Finite(ground)) { issues |= PedestrianConnectorIssue.InvalidGeometry; break; }
                if (Mathf.Abs(point.y-ground) > MaxGroundDeviation ||
                    (i > 0 && Mathf.Abs(ground-previous) > MaxGrade * (distance/steps)))
                    issues |= PedestrianConnectorIssue.Terrain;
                previous = ground;
            }
            return issues;
        }

        // Audit the exact playback polyline, including legacy lanes. The
        // conservative footprint policy can flag intentional hub-pad movement.
        // A clear result does not certify a walkable surface.
        public const int MaxRouteObstacleChecks = 2000000;

        public static bool TryAuditRoute(IReadOnlyList<Vector3> points, IReadOnlyList<Obstacle> obstacles,
            Func<float,float,float> height, out PedestrianConnectorIssue[] segmentIssues)
        {
            segmentIssues = Array.Empty<PedestrianConnectorIssue>();
            if (points == null || points.Count < 2 || points.Count > CityPedestrianGraph.MaxNodes ||
                obstacles == null || obstacles.Count > MaxObstacles || height == null ||
                (long)(points.Count-1)*obstacles.Count > MaxRouteObstacleChecks) return false;
            foreach (var obstacle in obstacles)
                if (!obstacle.IsValid) return false;
            var result = new PedestrianConnectorIssue[points.Count-1];
            for (int i = 0; i < result.Length; i++)
                result[i] = Evaluate(points[i],points[i+1],obstacles,height);
            segmentIssues = result;
            return true;
        }

        // Stable node-index order, bounded expensive evaluations, no graph
        // mutation. Deliberately only different locations, not same-pad links.
        public static bool TryBuild(CityPedestrianGraph graph, IReadOnlyList<Obstacle> obstacles,
            Func<float,float,float> height, out CityPedestrianConnectorAudit audit)
        {
            audit = null;
            if (graph == null || graph.NodeCount == 0 || obstacles == null ||
                obstacles.Count > MaxObstacles || height == null) return false;
            foreach (var obstacle in obstacles) if (!obstacle.IsValid) return false;
            var candidates = new List<Candidate>();
            int clear = 0;
            for (int i = 0; i < graph.NodeCount; i++)
            {
                graph.TryGetNode(i,out var a,out var location);
                for (int j = i+1; j < graph.NodeCount; j++)
                {
                    graph.TryGetNode(j,out var b,out var other);
                    if (location == other) continue;
                    float distance = Vector2.Distance(Flat(a),Flat(b));
                    if (distance < CityPedestrianGraph.MinimumHorizontalLength || distance > MaxDistance) continue;
                    if (candidates.Count >= MaxCandidates)
                    { audit = new CityPedestrianConnectorAudit(candidates,clear,true); return true; }
                    var issues = Evaluate(a,b,obstacles,height);
                    candidates.Add(new Candidate(i,j,a,b,issues));
                    if (issues == PedestrianConnectorIssue.None) clear++;
                }
            }
            audit = new CityPedestrianConnectorAudit(candidates,clear,false);
            return true;
        }
    }
}
