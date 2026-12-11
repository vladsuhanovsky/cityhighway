using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Presentation only. Select a bounded subset of existing procedural
    /// building footprints; never add a footprint or use simulation RNG.</summary>
    public static class MagnateDistrictGrowth
    {
        public const int BuildingsPerLevel = 3, MaximumLevel = 2;

        public static bool Eligible(CityPlanner.Building b) =>
            !string.IsNullOrEmpty(b.District) && b.District != "_" &&
            b.Width > 0f && b.Depth > 0f && b.Height >= 0.06f &&
            (b.Kind == CityShapes.Kind.Block || b.Kind == CityShapes.Kind.Parapet ||
             b.Kind == CityShapes.Kind.Panel || b.Kind == CityShapes.Kind.LBlock ||
             b.Kind == CityShapes.Kind.Stepped);

        // Sort by stable planner coordinates/seed rather than randomizing or
        // relying on the input collection's enumeration order.
        public static CityPlanner.Building[] Select(IEnumerable<CityPlanner.Building> buildings) =>
            buildings.Where(Eligible).OrderBy(b => b.District, StringComparer.Ordinal)
                .ThenBy(b => b.Seed).ThenBy(b => b.Center.x).ThenBy(b => b.Center.y)
                .GroupBy(b => b.District, StringComparer.Ordinal)
                .SelectMany(g => g.Take(BuildingsPerLevel * MaximumLevel)).ToArray();

        public static void AppendGeometry(MeshBuilder combined, MeshBuilder scratch, CityPlanner.Building building,
            Vector3 origin, Quaternion rotation, int level, int rank)
        {
            scratch.Clear();
            CityShapes.Build(scratch, building.Kind, building.Width / CityPlanner.PixelsPerUnit,
                building.Depth / CityPlanner.PixelsPerUnit, building.Height, new System.Random(building.Seed));
            combined.Append(scratch, Matrix4x4.TRS(origin, rotation,
                new Vector3(1f, HeightMultiplier(level, rank), 1f)));
        }

        public static int ClampLevel(int level) => Mathf.Clamp(level, 0, MaximumLevel);

        public static float HeightMultiplier(int level, int rank)
        {
            level = ClampLevel(level);
            if (rank < 0 || rank >= level * BuildingsPerLevel) return 1f;
            return level == 1 || rank >= BuildingsPerLevel ? 1.25f : 1.5f;
        }
    }
}
