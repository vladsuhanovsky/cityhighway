using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    // Presentation only. Keep the planner's collision-checked footprints and
    // terrain bases. No road, cargo, demand or simulation RNG changes.
    public static class CityDistrictGrowth
    {
        public const int MaxBuildingsPerDistrict = 32;

        public static bool Eligible(CityShapes.Kind kind)
        {
            switch (kind)
            {
                case CityShapes.Kind.Block:
                case CityShapes.Kind.Parapet:
                case CityShapes.Kind.Stepped:
                case CityShapes.Kind.LBlock:
                case CityShapes.Kind.Panel:
                case CityShapes.Kind.Factory:
                case CityShapes.Kind.Warehouse:
                case CityShapes.Kind.Sawtooth:
                    return true;
                default: return false;
            }
        }

        public static float HeightScale(int level) => level <= 0 ? 1f : level == 1 ? 1.22f : 1.45f;

        // Only the original building geometry (not the foundation/plinth) is
        // included in a range. World-space Y is measured from its own base.
        public sealed class Range
        {
            readonly int _start, _count;
            readonly float _baseY;
            Vector3[] _originalVertices, _originalNormals;

            public Range(int start, int count, float baseY)
            {
                if (start < 0 || count < 1 || float.IsNaN(baseY) || float.IsInfinity(baseY))
                    throw new ArgumentOutOfRangeException(nameof(start));
                _start = start;
                _count = count;
                _baseY = baseY;
            }

            public void Apply(Vector3[] vertices, Vector3[] normals, int level)
            {
                if (vertices == null || normals == null || vertices.Length != normals.Length ||
                    _start > vertices.Length - _count)
                    throw new ArgumentException("Invalid growth mesh range.");
                if (_originalVertices == null)
                {
                    _originalVertices = new Vector3[_count];
                    _originalNormals = new Vector3[_count];
                    Array.Copy(vertices, _start, _originalVertices, 0, _count);
                    Array.Copy(normals, _start, _originalNormals, 0, _count);
                }
                float scale = HeightScale(level);
                for (int i = 0; i < _count; i++)
                {
                    var v = _originalVertices[i];
                    var n = _originalNormals[i];
                    // Preserve the exact base and any geometry beneath it.
                    if (scale != 1f && v.y >= _baseY)
                    {
                        v.y = _baseY + (v.y - _baseY) * scale;
                        n = new Vector3(n.x, n.y / scale, n.z).normalized;
                    }
                    vertices[_start + i] = v;
                    normals[_start + i] = n;
                }
            }
        }

        // Reuse the existing district batch/mesh/material. No new renderers
        // or meshes, and no mesh access at all when the level is unchanged.
        public sealed class Batch
        {
            readonly List<Range> _ranges = new List<Range>();
            public int Count => _ranges.Count;
            public int Level { get; private set; }

            public bool Add(int start, int count, float baseY)
            {
                if (count <= 0 || Count >= MaxBuildingsPerDistrict) return false;
                _ranges.Add(new Range(start, count, baseY));
                return true;
            }

            public bool Apply(Mesh mesh, int level)
            {
                level = Mathf.Clamp(level, 0, 2);
                if (mesh == null || Count == 0 || level == Level) return false;
                var vertices = mesh.vertices;
                var normals = mesh.normals;
                foreach (var range in _ranges) range.Apply(vertices, normals, level);
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.RecalculateBounds();
                Level = level;
                return true;
            }
        }
    }

    public sealed partial class City3DScene
    {
        bool _districtGrowthEnabled;
        readonly Dictionary<string, CityDistrictGrowth.Batch> _districtGrowth =
            new Dictionary<string, CityDistrictGrowth.Batch>(StringComparer.Ordinal);

        void RecordDistrictGrowth(CityPlanner.Building building, int start, int count, float baseY)
        {
            if (!_districtGrowthEnabled || building.District == null || !CityDistrictGrowth.Eligible(building.Kind))
                return;
            if (!_districtGrowth.TryGetValue(building.District, out var batch))
                _districtGrowth.Add(building.District, batch = new CityDistrictGrowth.Batch());
            batch.Add(start, count, baseY);
        }

        public bool SetDistrictGrowth(string districtId, int level)
        {
            if (!_districtGrowthEnabled || districtId == null ||
                !_districtGrowth.TryGetValue(districtId, out var batch) ||
                !_districts.TryGetValue(districtId, out var go) || go == null) return false;
            var filter = go.GetComponent<MeshFilter>();
            return filter != null && batch.Apply(filter.sharedMesh, level);
        }
    }
}
