using System;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class CityDistrictGrowthTests
    {
        [TestCase(-1, 1f)]
        [TestCase(0, 1f)]
        [TestCase(1, 1.22f)]
        [TestCase(2, 1.45f)]
        [TestCase(3, 1.45f)]
        public void GrowthScaleIsBoundedByDemandLevel(int level, float expected)
        {
            Assert.AreEqual(expected, CityDistrictGrowth.HeightScale(level));
        }

        [TestCase(CityShapes.Kind.Block, true)]
        [TestCase(CityShapes.Kind.Panel, true)]
        [TestCase(CityShapes.Kind.Warehouse, true)]
        [TestCase(CityShapes.Kind.Factory, true)]
        [TestCase(CityShapes.Kind.Station, false)]
        [TestCase(CityShapes.Kind.Terminal, false)]
        [TestCase(CityShapes.Kind.Landmark, false)]
        [TestCase(CityShapes.Kind.Church, false)]
        public void OnlyOrdinaryBuildingsParticipate(CityShapes.Kind kind, bool expected)
        {
            Assert.AreEqual(expected, CityDistrictGrowth.Eligible(kind));
        }

        [Test]
        public void RangePreservesFootprintsFoundationsAndNonselectedGeometry()
        {
            // A selected building on a slope with an excluded plinth,
            // followed by another building outside the range.
            var vertices = new[]
            {
                new Vector3(1, 2, 3), new Vector3(1, 3, 3),
                new Vector3(2, 2.5f, 4), new Vector3(2, 1.8f, 4),
                new Vector3(1, 1.7f, 3), new Vector3(9, 6, 8)
            };
            var normals = new[] { Vector3.right, Vector3.up,
                new Vector3(1, 1, 0).normalized, Vector3.right, Vector3.up, Vector3.forward };
            var original = (Vector3[])vertices.Clone();
            var originalNormals = (Vector3[])normals.Clone();
            var range = new CityDistrictGrowth.Range(0, 4, 2f);
            range.Apply(vertices, normals, 1);
            Assert.AreEqual(3.22f, vertices[1].y, 0.00001f);
            range.Apply(vertices, normals, 2);
            Assert.AreEqual(3.45f, vertices[1].y, 0.00001f);
            Assert.AreEqual(2.725f, vertices[2].y, 0.00001f);
            for (int i = 0; i < vertices.Length; i++)
            {
                Assert.AreEqual(original[i].x, vertices[i].x);
                Assert.AreEqual(original[i].z, vertices[i].z);
            }
            foreach (int i in new[] { 0, 3, 4, 5 }) Assert.AreEqual(original[i], vertices[i]);
            Assert.AreEqual(1f, normals[2].magnitude, 0.00001f);
            Assert.Less(normals[2].y, originalNormals[2].y);
            Assert.AreEqual(originalNormals[4], normals[4]);
            range.Apply(vertices, normals, 0);
            CollectionAssert.AreEqual(original, vertices);
            CollectionAssert.AreEqual(originalNormals, normals);
        }

        [Test]
        public void MeshUpdatesInPlaceWithoutChangingIndicesUvsOrHorizontalBounds()
        {
            var builder = new MeshBuilder();
            var uv = new Rect(0f, 0f, 1f, 1f);
            builder.Box(1f, 2f, 0.4f, 0.5f, 0.3f, 0.4f, uv, uv);
            int growthCount = builder.VertexCount;
            builder.Box(1f, 2f, 0.4f, 0.5f, 0.1f, 0.2f, uv, uv);
            var mesh = builder.ToMesh("District growth test");
            try
            {
                var original = mesh.vertices;
                var triangles = mesh.triangles;
                var uvs = mesh.uv;
                var bounds = mesh.bounds;
                var batch = new CityDistrictGrowth.Batch();
                Assert.IsTrue(batch.Add(0, growthCount, 0.3f));
                Assert.IsFalse(batch.Apply(mesh, 0));
                Assert.IsTrue(batch.Apply(mesh, 2));
                Assert.IsFalse(batch.Apply(mesh, 2));
                Assert.AreEqual(2, batch.Level);
                Assert.Greater(mesh.bounds.max.y, bounds.max.y);
                Assert.AreEqual(bounds.min.x, mesh.bounds.min.x, 0.00001f);
                Assert.AreEqual(bounds.max.x, mesh.bounds.max.x, 0.00001f);
                Assert.AreEqual(bounds.min.z, mesh.bounds.min.z, 0.00001f);
                Assert.AreEqual(bounds.max.z, mesh.bounds.max.z, 0.00001f);
                CollectionAssert.AreEqual(triangles, mesh.triangles);
                CollectionAssert.AreEqual(uvs, mesh.uv);
                var grown = mesh.vertices;
                for (int i = growthCount; i < original.Length; i++) Assert.AreEqual(original[i], grown[i]);
                Assert.IsTrue(batch.Apply(mesh, 0));
                CollectionAssert.AreEqual(original, mesh.vertices);
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void DistrictWorkIsCappedAndEmptyBatchesDoNotTouchMeshes()
        {
            var batch = new CityDistrictGrowth.Batch();
            Assert.IsFalse(batch.Add(0, 0, 0f));
            Assert.IsFalse(batch.Apply(null, 2));
            for (int i = 0; i < CityDistrictGrowth.MaxBuildingsPerDistrict; i++)
                Assert.IsTrue(batch.Add(i * 4, 4, 0f));
            Assert.IsFalse(batch.Add(1000, 4, 0f));
            Assert.AreEqual(32, batch.Count);
        }

        [Test]
        public void DirectResumeAtLevelTwoMatchesIncrementalGrowth()
        {
            var original = new[] { new Vector3(1, 1.8f, 2), new Vector3(2, 2.7f, 3) };
            var originalNormals = new[] { Vector3.right, new Vector3(1f, 1f, 0f).normalized };
            var a = (Vector3[])original.Clone();
            var b = (Vector3[])original.Clone();
            var na = (Vector3[])originalNormals.Clone();
            var nb = (Vector3[])originalNormals.Clone();
            var live = new CityDistrictGrowth.Range(0, 2, 1.8f);
            live.Apply(a, na, 1);
            live.Apply(a, na, 2);
            new CityDistrictGrowth.Range(0, 2, 1.8f).Apply(b, nb, 2);
            CollectionAssert.AreEqual(a, b);
            CollectionAssert.AreEqual(na, nb);
        }
    }
}
