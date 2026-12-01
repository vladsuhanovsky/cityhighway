using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    // Preview-only surface crossing test. No closed-volume or coplanar contact claim.
    public static class ProfileSurfaceCrossingAudit
    {
        const float Epsilon = .00001f; // Unity world units
        public struct Triangle
        {
            public readonly Vector3 A, B, C;
            public readonly Bounds Bounds;
            public readonly Vector3 Normal;
            public readonly bool Valid;
            public Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                A = a; B = b; C = c;
                var bounds = new Bounds(a, Vector3.zero);
                bounds.Encapsulate(b); bounds.Encapsulate(c); Bounds = bounds;
                var cross = Vector3.Cross(b - a, c - a);
                Valid = ProfileScenarioIntake.IsFiniteDiagnostic(a) &&
                    ProfileScenarioIntake.IsFiniteDiagnostic(b) && ProfileScenarioIntake.IsFiniteDiagnostic(c) &&
                    ProfileScenarioIntake.IsFiniteDiagnostic(cross) && cross.sqrMagnitude > 1e-20f;
                Normal = Valid ? cross / cross.magnitude : Vector3.zero;
            }
        }

        static bool Straddles(Triangle t, Triangle plane)
        {
            float a = Vector3.Dot(t.A - plane.A, plane.Normal);
            float b = Vector3.Dot(t.B - plane.A, plane.Normal);
            float c = Vector3.Dot(t.C - plane.A, plane.Normal);
            return Mathf.Min(a, Mathf.Min(b, c)) < -Epsilon &&
                Mathf.Max(a, Mathf.Max(b, c)) > Epsilon;
        }

        static bool EdgeHits(Vector3 a, Vector3 b, Triangle t)
        {
            float da = Vector3.Dot(a - t.A, t.Normal);
            float db = Vector3.Dot(b - t.A, t.Normal);
            if ((da > 0f && db > 0f) || (da < 0f && db < 0f) ||
                Mathf.Abs(da - db) < Epsilon) return false;
            float u = da / (da - db);
            if (u < 0f || u > 1f) return false;
            Vector3 p = Vector3.LerpUnclamped(a, b, u);
            // Signed distances from the three oriented edge lines in the plane.
            bool Inside(Vector3 x, Vector3 y)
            {
                var edge = y - x;
                return Vector3.Dot(Vector3.Cross(edge, p - x), t.Normal) >= -Epsilon * edge.magnitude;
            }
            return Inside(t.A, t.B) && Inside(t.B, t.C) && Inside(t.C, t.A);
        }

        public static bool Crosses(Triangle a, Triangle b)
        {
            if (!a.Valid || !b.Valid || !a.Bounds.Intersects(b.Bounds) ||
                !Straddles(a, b) || !Straddles(b, a)) return false;
            return EdgeHits(a.A, a.B, b) || EdgeHits(a.B, a.C, b) || EdgeHits(a.C, a.A, b) ||
                EdgeHits(b.A, b.B, a) || EdgeHits(b.B, b.C, a) || EdgeHits(b.C, b.A, a);
        }

        public sealed class Surface
        {
            sealed class Node
            {
                public Bounds Bounds;
                public int Start, Count;
                public Node Left, Right;
            }
            readonly Triangle[] triangles;
            readonly Node root;
            public int ValidCount => triangles.Length;
            public int InvalidCount { get; }
            public Surface(IEnumerable<Triangle> source)
            {
                if (source == null) throw new ArgumentNullException(nameof(source));
                var valid = new List<Triangle>();
                int invalid = 0;
                foreach (var t in source)
                    if (t.Valid) valid.Add(t); else invalid++;
                triangles = valid.ToArray();
                InvalidCount = invalid;
                if (triangles.Length > 0) root = Build(0, triangles.Length);
            }

            Node Build(int start, int count)
            {
                var bounds = triangles[start].Bounds;
                for (int i = start + 1; i < start + count; i++) bounds.Encapsulate(triangles[i].Bounds);
                var node = new Node { Bounds = bounds, Start = start, Count = count };
                if (count <= 12) return node;
                var size = bounds.size;
                int axis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
                Array.Sort(triangles, start, count, Comparer<Triangle>.Create((a, b) =>
                    a.Bounds.center[axis].CompareTo(b.Bounds.center[axis])));
                int half = count / 2;
                node.Left = Build(start, half); node.Right = Build(start + half, count - half);
                return node;
            }

            // Count distinct triangles of this surface, not intersection pairs.
            // Reversing the call counts the affected triangles of the other surface.
            public int CountCrossingTriangles(Surface other)
            {
                if (other == null) throw new ArgumentNullException(nameof(other));
                int count = 0;
                foreach (var triangle in triangles)
                    if (other.CrossesAny(triangle)) count++;
                return count;
            }

            // Bounds of affected triangle centroids in the requested coordinate frame.
            // These are not intersection points, clearance, or penetration depth.
            // Zero hits has no meaningful bounds; callers must check the count.
            public int CountCrossingTriangles(Surface other, Matrix4x4 worldToFrame, out Bounds centroidBounds)
            {
                if (other == null) throw new ArgumentNullException(nameof(other));
                centroidBounds = default;
                int count = 0;
                foreach (var triangle in triangles)
                {
                    if (!other.CrossesAny(triangle)) continue;
                    var point = worldToFrame.MultiplyPoint3x4(triangle.A / 3f + triangle.B / 3f + triangle.C / 3f);
                    if (!ProfileScenarioIntake.IsFiniteDiagnostic(point))
                        throw new InvalidOperationException("Nonfinite crossing centroid in diagnostic frame.");
                    if (count == 0) centroidBounds = new Bounds(point, Vector3.zero);
                    else centroidBounds.Encapsulate(point);
                    count++;
                }
                return count;
            }

            public bool CrossesAny(Triangle query) => query.Valid && Search(root, query);
            bool Search(Node node, Triangle query)
            {
                if (node == null || !node.Bounds.Intersects(query.Bounds)) return false;
                if (node.Left != null) return Search(node.Left, query) || Search(node.Right, query);
                for (int i = node.Start; i < node.Start + node.Count; i++)
                    if (Crosses(triangles[i], query)) return true;
                return false;
            }
        }
    }
}
