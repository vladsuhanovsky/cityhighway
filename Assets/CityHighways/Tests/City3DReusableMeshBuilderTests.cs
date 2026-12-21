using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class City3DReusableMeshBuilderTests
    {
        static readonly Rect Uv = new Rect(0f, 0f, 1f, 1f);

        static void OneQuad(MeshBuilder builder, float offset)
        {
            builder.QuadWithNormal(
                new Vector3(offset, 0f, 0f),
                new Vector3(offset, 1f, 0f),
                new Vector3(offset + 1f, 1f, 0f),
                new Vector3(offset + 1f, 0f, 0f), Uv, Vector3.forward);
        }

        [Test]
        public void RotatedRoofAndFollowingBeamsMatchIndependentParts()
        {
            var actual = new MeshBuilder();
            var expected = new MeshBuilder();
            var roof = new MeshBuilder();
            roof.ChineseRoof(0f, 0f, 4f, 2f, 1f, 0.5f, 0.1f, Uv, Uv);
            expected.Append(roof, Matrix4x4.TRS(new Vector3(3f, 0f, 5f),
                Quaternion.Euler(0f, 90f, 0f), Vector3.one));
            actual.ChineseRoof(3f, 5f, 2f, 4f, 1f, 0.5f, 0.1f, Uv, Uv);

            for (int i = 1; i <= 3; i++)
            {
                var a = new Vector3(i, 0f, 0f);
                var b = new Vector3(0f, 0f, i);
                var box = new MeshBuilder();
                box.Box(0f, 0f, 0.2f, (b - a).magnitude, -0.05f, 0.1f, Uv, Uv, true);
                expected.Append(box, Matrix4x4.TRS((a + b) / 2f,
                    Quaternion.LookRotation((b - a).normalized, Vector3.up), Vector3.one));
                actual.Beam(a, b, 0.2f, 0.1f, Uv, Uv);
            }

            var reference = expected.ToMesh("Reference");
            var result = actual.ToMesh("Reused");
            try
            {
                CollectionAssert.AreEqual(reference.vertices, result.vertices);
                CollectionAssert.AreEqual(reference.normals, result.normals);
                CollectionAssert.AreEqual(reference.uv, result.uv);
                CollectionAssert.AreEqual(reference.triangles, result.triangles);
            }
            finally
            {
                Object.DestroyImmediate(reference);
                Object.DestroyImmediate(result);
            }
        }

        [TestCase(1, 16)]
        [TestCase(32, 2)]
        [TestCase(16251, 1)]
        public void SharedBufferKeepsIndependentChunkGeometry(int firstCount, int secondCount)
        {
            var builder = new MeshBuilder(Mathf.Max(firstCount, secondCount));
            var first = new Mesh();
            var second = new Mesh();
            try
            {
                for (int i = 0; i < firstCount; i++) OneQuad(builder, i);
                builder.WriteTo(first);
                var bounds = first.bounds;
                builder.Clear();
                for (int i = 0; i < secondCount; i++) OneQuad(builder, i + 100f);
                builder.WriteTo(second);
                Assert.AreEqual(firstCount * 4, first.vertexCount);
                Assert.AreEqual(firstCount * 6, first.triangles.Length);
                Assert.AreEqual(bounds, first.bounds);
                Assert.AreEqual(0f, first.vertices[0].x);
                Assert.AreEqual(secondCount * 4, second.vertexCount);
                Assert.AreEqual(100f, second.vertices[0].x);
                builder.Clear();
                OneQuad(builder, -10f);
                builder.WriteTo(first);
                Assert.AreEqual(4, first.vertexCount);
                Assert.AreEqual(UnityEngine.Rendering.IndexFormat.UInt16, first.indexFormat);
                Assert.AreEqual(100f, second.vertices[0].x);
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void ReservedBuilderProducesExpectedGeometry()
        {
            var builder = new MeshBuilder(3);
            OneQuad(builder, 0f);
            OneQuad(builder, 2f);
            var mesh = builder.ToMesh("reserved");
            try
            {
                Assert.AreEqual(8, mesh.vertexCount);
                Assert.AreEqual(12, mesh.triangles.Length);
                Assert.AreEqual(8, mesh.normals.Length);
                Assert.AreEqual(8, mesh.uv.Length);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void ReuseAndClearWritesOnlyNewGeometry()
        {
            var builder = new MeshBuilder(2);
            var mesh = new Mesh();
            try
            {
                OneQuad(builder, 0f);
                OneQuad(builder, 2f);
                builder.WriteTo(mesh);
                Assert.AreEqual(8, mesh.vertexCount);
                Assert.AreEqual(12, mesh.triangles.Length);

                builder.Clear();
                OneQuad(builder, 5f);
                builder.WriteTo(mesh);
                Assert.AreEqual(4, mesh.vertexCount);
                Assert.AreEqual(6, mesh.triangles.Length);
                Assert.That(mesh.vertices[0].x, Is.EqualTo(5f));

                builder.Clear();
                builder.WriteTo(mesh);
                Assert.AreEqual(0, mesh.vertexCount);
                Assert.AreEqual(0, mesh.triangles.Length);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void DefaultBuilderIsStillSupported()
        {
            var builder = new MeshBuilder();
            OneQuad(builder, 0f);
            var mesh = builder.ToMesh("default");
            try
            {
                Assert.AreEqual(4, mesh.vertexCount);
                Assert.AreEqual(6, mesh.triangles.Length);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void RepeatedRebuildDoesNotAccumulateVertices()
        {
            var builder = new MeshBuilder(1);
            var mesh = new Mesh();
            try
            {
                for (int i = 0; i < 30; i++)
                {
                    builder.Clear();
                    OneQuad(builder, i);
                    builder.WriteTo(mesh);
                    Assert.AreEqual(4, mesh.vertexCount);
                    Assert.AreEqual(6, mesh.triangles.Length);
                    Assert.That(mesh.vertices[0].x, Is.EqualTo((float)i));
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }
    }
}
