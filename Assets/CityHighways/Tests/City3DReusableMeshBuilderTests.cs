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

        [TestCase(CityPlanner.CityStyle.Standard, 79)]
        [TestCase(CityPlanner.CityStyle.Chinese, 199)]
        [TestCase(CityPlanner.CityStyle.European, 124)]
        public void LampCopiesKeepStyleAndDistrictAcrossMixedProps(CityPlanner.CityStyle style, int count)
        {
            var build = typeof(City3DScene).GetMethod("BuildPropBatches",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.NotNull(build);
            var plan = new CityPlanner.Plan { Style = style };
            var lamp = new CityPlanner.Prop { Kind = CityPlanner.PropKind.Lamp, District = "A" };
            plan.Props.Add(lamp);
            plan.Props.Add(new CityPlanner.Prop { Kind = CityPlanner.PropKind.Bush, Size = 0.02f });
            lamp.District = "B";
            lamp.Angle = 90f;
            lamp.At = new Vector2(150f, 50f);
            lamp.Seed = 42;
            plan.Props.Add(lamp);
            plan.Props.Add(new CityPlanner.Prop { Kind = CityPlanner.PropKind.Boat });
            lamp.District = "A";
            plan.Props.Add(lamp);

            var batches = (System.Collections.Generic.Dictionary<string, MeshBuilder>)
                build.Invoke(null, new object[] { plan });
            Assert.AreEqual(2 * count, batches["A"].VertexCount);
            Assert.AreEqual(count, batches["B"].VertexCount);
            Assert.Greater(batches["_"].VertexCount, 0);
            var a = new Mesh();
            var b = new Mesh();
            try
            {
                batches["A"].WriteTo(a);
                batches["B"].WriteTo(b);
                CollectionAssert.AreEqual(b.vertices, new System.ArraySegment<Vector3>(a.vertices, count, count));
                CollectionAssert.AreEqual(b.normals, new System.ArraySegment<Vector3>(a.normals, count, count));
                CollectionAssert.AreEqual(b.uv, new System.ArraySegment<Vector2>(a.uv, count, count));
                CollectionAssert.AreEqual(b.uv, new System.ArraySegment<Vector2>(a.uv, 0, count));
                Assert.AreNotEqual(a.vertices[0], b.vertices[0]);
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AirportUpgradeKeepsApronAndAddsTaxiingPlane(bool buildings)
        {
            var build = typeof(City3DScene).GetMethod("BuildAirport",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.NotNull(build);
            var builder = new MeshBuilder();
            var apron = new Mesh();
            var upgraded = new Mesh();
            try
            {
                build.Invoke(null, new object[] { builder, new System.Random(42), buildings, 2 });
                builder.WriteTo(apron);
                builder.Clear();
                build.Invoke(null, new object[] { builder, new System.Random(42), buildings, 3 });
                builder.WriteTo(upgraded);

                // Фюзеляж с дном и три детали без дна.
                const int planeVertices = (6 + 3 * 5) * 4;
                Assert.AreEqual(apron.vertexCount + planeVertices, upgraded.vertexCount);
                var vertices = upgraded.vertices;
                CollectionAssert.AreEqual(apron.vertices,
                    new System.ArraySegment<Vector3>(vertices, 0, apron.vertexCount));
                var bounds = new Bounds(vertices[apron.vertexCount], Vector3.zero);
                for (int i = apron.vertexCount; i < vertices.Length; i++)
                    bounds.Encapsulate(vertices[i]);
                Assert.That(bounds.center.x, Is.EqualTo(0f).Within(0.00001f));
                // Киль выступает на 0.001 за фюзеляж в сторону уменьшения Z.
                Assert.That(bounds.center.z, Is.EqualTo(0.0695f).Within(0.00001f));
                Assert.That(bounds.size.x, Is.EqualTo(0.044f).Within(0.00001f));
                Assert.That(bounds.size.z, Is.EqualTo(0.041f).Within(0.00001f));
            }
            finally
            {
                Object.DestroyImmediate(apron);
                Object.DestroyImmediate(upgraded);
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
