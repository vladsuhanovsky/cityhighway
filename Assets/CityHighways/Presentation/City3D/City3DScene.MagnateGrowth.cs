using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    public sealed partial class City3DScene
    {
        sealed class GrowthBatch
        {
            public readonly List<(CityPlanner.Building building, Vector3 origin, Quaternion rotation)> Sites =
                new List<(CityPlanner.Building, Vector3, Quaternion)>();
            public MeshFilter Filter;
            public int Level;
        }

        readonly Dictionary<string, GrowthBatch> _growthBatches =
            new Dictionary<string, GrowthBatch>(StringComparer.Ordinal);

        void RegisterGrowthBuilding(CityPlanner.Building building, Vector3 origin, Quaternion rotation)
        {
            if (!_growthBatches.TryGetValue(building.District, out var batch))
                _growthBatches.Add(building.District, batch = new GrowthBatch());
            batch.Sites.Add((building, origin, rotation));
        }

        void BuildGrowthBatches()
        {
            foreach (var pair in _growthBatches)
            {
                var batch = pair.Value;
                // Rank must match the deterministic selection policy.
                batch.Sites.Sort((a, b) =>
                {
                    int cmp = a.building.Seed.CompareTo(b.building.Seed);
                    if (cmp != 0) return cmp;
                    cmp = a.building.Center.x.CompareTo(b.building.Center.x);
                    return cmp != 0 ? cmp : a.building.Center.y.CompareTo(b.building.Center.y);
                });
                var go = AddMesh("District growth " + pair.Key, CreateGrowthMesh(pair.Key, batch, 0),
                    _buildings, _root.transform, true);
                batch.Filter = go.GetComponent<MeshFilter>();
                _districts[pair.Key + "#growth"] = go;
            }
        }

        static Mesh CreateGrowthMesh(string district, GrowthBatch batch, int level)
        {
            var combined = new MeshBuilder();
            var local = new MeshBuilder();
            for (int i = 0; i < batch.Sites.Count; i++)
            {
                var site = batch.Sites[i];
                var b = site.building;
                local.Clear();
                CityShapes.Build(local, b.Kind, b.Width / CityPlanner.PixelsPerUnit,
                    b.Depth / CityPlanner.PixelsPerUnit, b.Height, new System.Random(b.Seed));
                // No change in X/Z, random decorations or terrain foundations.
                float scale = MagnateDistrictGrowth.HeightMultiplier(level, i);
                combined.Append(local, Matrix4x4.TRS(site.origin, site.rotation, new Vector3(1f, scale, 1f)));
            }
            return combined.ToMesh("City3D growth " + district + " L" + level);
        }

        // Called from Magnate view refresh, not per-frame Sync. No work if
        // the authoritative demand level did not change.
        public void SetMagnateDistrictGrowth(string district, int level)
        {
            if (!_magnateGrowthEnabled || string.IsNullOrEmpty(district) ||
                !_growthBatches.TryGetValue(district, out var batch) || batch.Filter == null) return;
            level = MagnateDistrictGrowth.ClampLevel(level);
            if (batch.Level == level) return;
            var old = batch.Filter.sharedMesh;
            var next = CreateGrowthMesh(district, batch, level);
            _owned.Add(next);
            batch.Filter.sharedMesh = next;
            batch.Level = level;
            if (old != null)
            {
                _owned.Remove(old);
                Destroy(old);
            }
        }

        public int MagnateGrowthBatchCount => _growthBatches.Count;
    }
}
