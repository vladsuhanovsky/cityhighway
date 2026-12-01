using NUnit.Framework;
using UnityEngine;
using CityHighways.Presentation;
using Object = UnityEngine.Object;

namespace CityHighways.Tests
{
    public sealed class FleetVehicleVisualTests
    {
        static Material NewMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Assert.IsNotNull(shader);
            return new Material(shader);
        }

        // MaterialPropertyBlock color round-trips may incur tiny floating-point
        // differences (including color-space conversion). Compare every channel,
        // not exact float bits; keep the tolerance far below palette differences.
        static void AssertPaint(Color expected, Color actual, string context)
        {
            const float tolerance = 0.0001f;
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(tolerance), context + " (R)");
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(tolerance), context + " (G)");
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(tolerance), context + " (B)");
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(tolerance), context + " (A)");
        }

        [TestCase("paver", "Screed")]
        [TestCase("mixer", "Mixing drum")]
        [TestCase("grader", "Grading blade")]
        [TestCase("crane", "Boom")]
        public void FactoryCreatesDistinctBoundedVisualWithoutPhysics(string id, string feature)
        {
            var parent = new GameObject("Fleet test parent") { layer = 31 };
            var material = NewMaterial();
            try
            {
                var value = FleetLivery.Read(null, null, id);
                var model = FleetVehicleVisual.Build(value, material, parent.transform);
                Assert.IsNotNull(model);
                Assert.AreEqual(id, model.Vehicle);
                Assert.AreSame(parent.transform, model.Root.transform.parent);
                Assert.IsNotNull(model.Root.transform.Find(feature));
                Assert.IsEmpty(model.Root.GetComponentsInChildren<Collider>(true));
                Assert.IsEmpty(model.Root.GetComponentsInChildren<Rigidbody>(true));
                Assert.IsEmpty(model.Root.GetComponentsInChildren<MonoBehaviour>(true));
                var renderers = model.Root.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers.Length, Is.InRange(10, 64));
                foreach (var renderer in renderers)
                {
                    Assert.AreSame(material, renderer.sharedMaterial);
                    Assert.AreEqual(31, renderer.gameObject.layer);
                    Assert.Less(renderer.bounds.size.magnitude, 4f);
                }
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(material); }
        }

        [TestCase("paver", "Hopper conveyor")]
        [TestCase("mixer", "Rear drum ring")]
        [TestCase("grader", "Lift cylinder")]
        [TestCase("crane", "Outrigger housing")]
        public void GarageDetailAddsBoundedMechanicalPartsWithoutChangingCityModel(string id, string feature)
        {
            var parent = new GameObject("Fleet detail test") { layer = 12 };
            var material = NewMaterial();
            var cache = new FleetEmblemCache();
            try
            {
                var value = FleetLivery.Read(null, null, id);
                var city = FleetVehicleVisual.Build(value, material, parent.transform, cache);
                var garage = FleetVehicleVisual.Build(value, material, parent.transform, cache, garageDetail: true);
                Assert.IsNotNull(city);
                Assert.IsNotNull(garage);
                Assert.IsFalse(city.GarageDetail);
                Assert.IsTrue(garage.GarageDetail);
                Assert.IsNull(city.Root.transform.Find(feature));
                Assert.IsNull(city.Root.transform.Find("Roof beacon"));
                Assert.IsNotNull(garage.Root.transform.Find(feature));
                Assert.IsNotNull(garage.Root.transform.Find("Roof beacon"));
                Assert.IsNotNull(garage.Root.transform.Find("Company badge left"));
                var simple = city.Root.GetComponentsInChildren<Renderer>(true);
                var detailed = garage.Root.GetComponentsInChildren<Renderer>(true);
                Assert.Greater(detailed.Length, simple.Length);
                Assert.LessOrEqual(simple.Length, 64);
                Assert.LessOrEqual(detailed.Length, 80);
                Assert.IsEmpty(garage.Root.GetComponentsInChildren<Collider>(true));
                Assert.IsEmpty(garage.Root.GetComponentsInChildren<Rigidbody>(true));
                foreach (var renderer in detailed)
                {
                    Assert.AreSame(material, renderer.sharedMaterial);
                    Assert.AreEqual(12, renderer.gameObject.layer);
                    Assert.IsTrue(renderer.bounds.min.y >= -.01f, renderer.name);
                }
            }
            finally { Object.DestroyImmediate(parent); cache.Clear(); Object.DestroyImmediate(material); }
        }

        [TestCase("mixer", "Rear drum ring")]
        [TestCase("mixer", "Drum end cap")]
        [TestCase("crane", "Boom stripe")]
        [TestCase("crane", "Pulley housing")]
        public void AddedMovingPartsFollowAbsoluteMotionAndReset(string id, string name)
        {
            var parent = new GameObject("Garage detail motion");
            var material = NewMaterial();
            try
            {
                var model = FleetVehicleVisual.Build(FleetLivery.Read(null, null, id), material,
                    parent.transform, garageDetail: true);
                var part = model.Root.transform.Find(name);
                Assert.IsNotNull(part);
                var restPosition = part.localPosition;
                var restRotation = part.localRotation;
                model.SampleMotion(.5f, .5f, true);
                Assert.Greater(Quaternion.Angle(restRotation, part.localRotation), .1f);
                var sampledPosition = part.localPosition;
                var sampledRotation = part.localRotation;
                model.SampleMotion(.5f, .5f, true);
                Assert.That(Vector3.Distance(sampledPosition, part.localPosition), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(sampledRotation, part.localRotation), Is.LessThan(.1f));
                model.ResetMotion();
                Assert.That(Vector3.Distance(restPosition, part.localPosition), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(restRotation, part.localRotation), Is.LessThan(.1f));
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(material); }
        }

        [Test]
        public void RepaintDoesNotChangeSharedMaterialOrOtherVehicleAndRejectsMismatchedType()
        {
            var parent = new GameObject("Fleet paint test");
            var material = NewMaterial();
            try
            {
                var book = new ProfileBook();
                var a = new PlayerProfile { name = "Alpha" };
                var b = new PlayerProfile { name = "Beta" };
                CompanyIdentity.Store(book, a, CompanyIdentity.Create(a, "A", "", "green", "white"));
                CompanyIdentity.Store(book, b, CompanyIdentity.Create(b, "B", "", "blue", "steel"));
                var first = FleetVehicleVisual.Build(FleetLivery.Read(book, a, "mixer"), material, parent.transform);
                var second = FleetVehicleVisual.Build(FleetLivery.Read(book, b, "mixer"), material, parent.transform);
                int colorId = Shader.PropertyToID(material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color");
                Color original = material.GetColor(colorId);
                Color ColorOf(FleetVehicleVisual visual, string name)
                {
                    var renderer = visual.Root.transform.Find(name).GetComponent<Renderer>();
                    var block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block);
                    return block.GetColor(colorId);
                }
                AssertPaint(CompanyIdentity.Paint("green"), ColorOf(first, "Cab"), "Initial first cab");
                AssertPaint(CompanyIdentity.Paint("steel"), ColorOf(second, "Door stripe"), "Initial second stripe");
                var tire = ColorOf(first, "Tire");
                Assert.IsTrue(first.Apply(FleetLivery.Preview(book, a, "mixer", "reverse", false)));
                AssertPaint(CompanyIdentity.Paint("white"), ColorOf(first, "Cab"), "Repainted first cab");
                AssertPaint(CompanyIdentity.Paint("green"), ColorOf(first, "Door stripe"), "Repainted first stripe");
                AssertPaint(tire, ColorOf(first, "Tire"), "Mechanical tire unchanged");
                Assert.IsFalse(first.Apply(FleetLivery.Read(book, b, "crane")));
                AssertPaint(CompanyIdentity.Paint("white"), ColorOf(first, "Cab"), "First cab unchanged after rejected type");
                AssertPaint(CompanyIdentity.Paint("green"), ColorOf(first, "Door stripe"), "First stripe unchanged after rejected type");
                AssertPaint(CompanyIdentity.Paint("steel"), ColorOf(second, "Door stripe"), "Second stripe unchanged");
                AssertPaint(CompanyIdentity.Paint("blue"), ColorOf(second, "Cab"), "Second cab unchanged");
                Assert.AreEqual(original, material.GetColor(colorId));
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(material); }
        }

        [TestCase("paver", "Screed")]
        [TestCase("mixer", "Mixing drum")]
        [TestCase("grader", "Grading blade")]
        [TestCase("crane", "Boom")]
        public void WorkingMotionIsAbsoluteAndRestoresOriginalPose(string id, string name)
        {
            var parent = new GameObject("Fleet motion test");
            var material = NewMaterial();
            try
            {
                var model = FleetVehicleVisual.Build(FleetLivery.Read(null, null, id), material, parent.transform);
                Assert.IsNotNull(model);
                var part = model.Root.transform.Find(name);
                var position = part.localPosition;
                var rotation = part.localRotation;
                model.SampleMotion(.5f, .5f, true);
                Assert.IsTrue(Vector3.Distance(position, part.localPosition) > .001f ||
                    Quaternion.Angle(rotation, part.localRotation) > .1f);
                var sampledPosition = part.localPosition;
                var sampledRotation = part.localRotation;
                model.SampleMotion(.5f, .5f, true);
                Assert.That(Vector3.Distance(sampledPosition, part.localPosition), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(sampledRotation, part.localRotation), Is.LessThan(.1f));
                model.SampleMotion(float.NaN, 1f, true);
                Assert.That(Vector3.Distance(sampledPosition, part.localPosition), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(sampledRotation, part.localRotation), Is.LessThan(.1f));
                model.ResetMotion();
                Assert.That(Vector3.Distance(position, part.localPosition), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(rotation, part.localRotation), Is.LessThan(.1f));
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(material); }
        }

        [Test]
        public void PooledVehicleReappliesIndividualPaintForActualOwner()
        {
            var parent = new GameObject("Fleet individual paint pool");
            var material = NewMaterial();
            var pool = new ConstructionFleetPool(parent.transform, material);
            try
            {
                var book = new ProfileBook();
                var a = new PlayerProfile { name = "Alpha" };
                var b = new PlayerProfile { name = "Beta" };
                book.profiles.Add(a); book.profiles.Add(b);
                FleetLivery.Store(book, a, "mixer", "company", false, "red", "white");
                FleetLivery.Store(book, b, "mixer", "company", false, "green", "steel");
                var first = pool.Acquire(FleetLivery.ForActionOwner(book, a, "mixer"));
                Assert.IsNotNull(first);
                int colorId = Shader.PropertyToID(material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color");
                Color Read(FleetVehicleVisual model, string name)
                {
                    var block = new MaterialPropertyBlock();
                    model.Root.transform.Find(name).GetComponent<Renderer>().GetPropertyBlock(block);
                    return block.GetColor(colorId);
                }
                AssertPaint(CompanyIdentity.Paint("red"), Read(first, "Cab"), "Owner A primary");
                AssertPaint(CompanyIdentity.Paint("white"), Read(first, "Door stripe"), "Owner A secondary");
                pool.Release(first);
                var second = pool.Acquire(FleetLivery.ForActionOwner(book, b, "mixer"));
                Assert.AreSame(first, second);
                AssertPaint(CompanyIdentity.Paint("green"), Read(second, "Cab"), "Owner B primary");
                AssertPaint(CompanyIdentity.Paint("steel"), Read(second, "Door stripe"), "Owner B secondary");
                pool.Release(second);
                var neutral = pool.Acquire(FleetLivery.ForActionOwner(book, null, "mixer"));
                Assert.AreSame(first, neutral);
                AssertPaint(CompanyIdentity.Paint("navy"), Read(neutral, "Cab"), "Neutral primary");
                AssertPaint(CompanyIdentity.Paint("orange"), Read(neutral, "Door stripe"), "Neutral secondary");
            }
            finally { pool.Clear(); Object.DestroyImmediate(parent); Object.DestroyImmediate(material); }
        }

        [Test]
        public void PoolReleaseResetsWorkingPoseAndRootTransform()
        {
            var parent = new GameObject("Fleet reset test");
            var material = NewMaterial();
            var pool = new ConstructionFleetPool(parent.transform, material);
            try
            {
                var value = FleetLivery.Read(null, null, "mixer");
                var model = pool.Acquire(value);
                Assert.IsNotNull(model);
                var drum = model.Root.transform.Find("Mixing drum");
                var rest = drum.localRotation;
                model.SampleMotion(.5f, .5f, true);
                Assert.Greater(Quaternion.Angle(rest, drum.localRotation), .1f);
                model.Root.transform.localPosition = Vector3.one;
                model.Root.transform.localScale = Vector3.one * .03f;
                pool.Release(model);
                Assert.IsFalse(model.Root.activeSelf);
                var next = pool.Acquire(value);
                Assert.AreSame(model, next);
                Assert.AreEqual(Vector3.zero, next.Root.transform.localPosition);
                Assert.AreEqual(Vector3.one, next.Root.transform.localScale);
                Assert.That(Quaternion.Angle(rest, drum.localRotation), Is.LessThan(.1f));
            }
            finally { pool.Clear(); Object.DestroyImmediate(parent); Object.DestroyImmediate(material); }
        }

        [Test]
        public void DetachedGarageStageUsesFallbackAndReleaseIsIdempotent()
        {
            var stage = new FleetGarageStage();
            stage.Show(FleetLivery.Read(null, null, "paver"));
            stage.Show(FleetLivery.Read(null, null, "crane"));
            Assert.IsFalse(stage.IsShowing3D);
            stage.Release();
            stage.Release();
            Assert.IsFalse(stage.IsShowing3D);
        }

        [Test]
        public void MissingMaterialOrLiveryDoesNotCreateObjects()
        {
            var parent = new GameObject("Fleet invalid inputs");
            var material = NewMaterial();
            try
            {
                Assert.IsNull(FleetVehicleVisual.Build(null, material, parent.transform));
                Assert.IsNull(FleetVehicleVisual.Build(FleetLivery.Read(null, null, "crane"), null, parent.transform));
                Assert.AreEqual(0, parent.transform.childCount);
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(material); }
        }

        [Test]
        public void ActionLiveryRequiresExplicitVerifiedLocalOwner()
        {
            var book = new ProfileBook();
            var a = new PlayerProfile { name = "Alpha" };
            var b = new PlayerProfile { name = "Beta" };
            book.profiles.Add(a); book.profiles.Add(b); book.active = a.name;
            CompanyIdentity.Store(book, a, CompanyIdentity.Create(a, "A", "", "green", "white"));
            CompanyIdentity.Store(book, b, CompanyIdentity.Create(b, "B", "", "blue", "steel"));
            FleetLivery.Store(book, b, "crane", "reverse", false);
            var actual = FleetLivery.ForActionOwner(book, b, "crane");
            Assert.AreEqual("B", actual.CompanyName);
            Assert.AreEqual(CompanyIdentity.Paint("steel"), actual.Primary);
            Assert.AreEqual("", FleetLivery.ForActionOwner(book, null, "crane").CompanyName);
            Assert.AreEqual("", FleetLivery.ForActionOwner(book, new PlayerProfile { name = "Beta" }, "crane").CompanyName);
            Assert.AreEqual(CompanyIdentity.Paint("navy"), FleetLivery.ForActionOwner(book, null, "crane").Primary);
            Assert.IsNull(FleetLivery.ForActionOwner(book, b, "unknown"));
        }
    }
}
