using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class MagnateDistrictGrowthTests
    {
        static CityPlanner.Building Site(string district, int seed, CityShapes.Kind kind = CityShapes.Kind.Block) =>
            new CityPlanner.Building
            {
                District = district, Seed = seed, Center = new Vector2(seed * 3, 10),
                Width = 12f, Depth = 10f, Height = 0.1f, Angle = 30f, Kind = kind
            };

        [Test]
        public void SelectionIsStableCappedAndPerDistrict()
        {
            var sites = Enumerable.Range(1, 12).Select(i => Site("a", i))
                .Concat(Enumerable.Range(1, 8).Select(i => Site("b", i))).ToArray();
            var selected = MagnateDistrictGrowth.Select(sites);
            Assert.AreEqual(12, selected.Length);
            CollectionAssert.AreEqual(Enumerable.Range(1, 6), selected.Where(b => b.District == "a").Select(b => b.Seed));
            CollectionAssert.AreEqual(Enumerable.Range(1, 6), selected.Where(b => b.District == "b").Select(b => b.Seed));
            CollectionAssert.AreEqual(selected, MagnateDistrictGrowth.Select(sites.Reverse()));
        }

        [Test]
        public void PreservesLandmarksIndustrialHubsAndOutskirts()
        {
            var sites = new[] { Site("a", 1), Site("a", 2, CityShapes.Kind.Parapet),
                Site("a", 3, CityShapes.Kind.Landmark), Site("a", 4, CityShapes.Kind.Station),
                Site("a", 5, CityShapes.Kind.Factory), Site("a", 6, CityShapes.Kind.Church),
                Site(null, 7), Site("_", 8), Site("a", 9, CityShapes.Kind.Terminal) };
            CollectionAssert.AreEqual(new[] { 1, 2 }, MagnateDistrictGrowth.Select(sites).Select(b => b.Seed));
        }

        [TestCase(-1, 0, 1f)]
        [TestCase(0, 0, 1f)]
        [TestCase(1, 0, 1.25f)]
        [TestCase(1, 3, 1f)]
        [TestCase(2, 0, 1.5f)]
        [TestCase(2, 3, 1.25f)]
        [TestCase(2, 6, 1f)]
        [TestCase(99, 0, 1.5f)]
        public void LevelsAreBoundedAndProgressive(int level, int rank, float expected) =>
            Assert.AreEqual(expected, MagnateDistrictGrowth.HeightMultiplier(level, rank));

        [TestCase(CityShapes.Kind.Block)]
        [TestCase(CityShapes.Kind.Parapet)]
        [TestCase(CityShapes.Kind.Panel)]
        [TestCase(CityShapes.Kind.LBlock)]
        [TestCase(CityShapes.Kind.Stepped)]
        public void ActualMeshGrowthPreservesHorizontalFootprintAndBase(CityShapes.Kind kind)
        {
            var site = Site("a", 7, kind);
            var origin = new Vector3(1.2f, 0.3f, -0.8f);
            var rotation = Quaternion.Euler(0f, site.Angle, 0f);
            Mesh Build(int level)
            {
                var combined = new MeshBuilder();
                MagnateDistrictGrowth.AppendGeometry(combined, new MeshBuilder(), site, origin, rotation, level, 0);
                return combined.ToMesh("test growth");
            }
            var baseMesh = Build(0);
            var first = Build(1);
            var second = Build(2);
            try
            {
                Assert.Greater(baseMesh.vertexCount, 0);
                Assert.AreEqual(baseMesh.vertexCount, first.vertexCount);
                Assert.AreEqual(baseMesh.vertexCount, second.vertexCount);
                var a = baseMesh.vertices; var b = first.vertices; var c = second.vertices;
                for (int i = 0; i < a.Length; i++)
                {
                    Assert.AreEqual(a[i].x, b[i].x, 0.00001f);
                    Assert.AreEqual(a[i].z, b[i].z, 0.00001f);
                    Assert.AreEqual(a[i].x, c[i].x, 0.00001f);
                    Assert.AreEqual(a[i].z, c[i].z, 0.00001f);
                    Assert.AreEqual(origin.y + (a[i].y - origin.y) * 1.25f, b[i].y, 0.00001f);
                    Assert.AreEqual(origin.y + (a[i].y - origin.y) * 1.5f, c[i].y, 0.00001f);
                }
                Assert.Greater(first.bounds.max.y, baseMesh.bounds.max.y);
                Assert.Greater(second.bounds.max.y, first.bounds.max.y);
                CollectionAssert.AreEqual(baseMesh.uv, second.uv);
                CollectionAssert.AreEqual(baseMesh.triangles, second.triangles);
            }
            finally
            {
                Object.DestroyImmediate(baseMesh);
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }
    }
}
