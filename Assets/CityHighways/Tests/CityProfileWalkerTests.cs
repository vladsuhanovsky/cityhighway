using NUnit.Framework;
using UnityEngine;
using CityHighways.Presentation;
using Object = UnityEngine.Object;

namespace CityHighways.Tests
{
    public sealed class CityProfileWalkerTests
    {
        [TestCase(ProfileAvatarDetail.Near, .05)]
        [TestCase(ProfileAvatarDetail.Far, .125)]
        public void MotionBudgetSkipsIntermediateSamplesAndNeverCatchesUp(ProfileAvatarDetail detail, double interval)
        {
            var budget = new ProfileCityMotionBudget();
            Assert.IsTrue(budget.ShouldSample(0.0, detail));
            Assert.IsFalse(budget.ShouldSample(interval * .5, detail));
            Assert.IsTrue(budget.ShouldSample(interval, detail));
            Assert.IsTrue(budget.ShouldSample(10.0, detail));
            Assert.IsFalse(budget.ShouldSample(10.0, detail));
            Assert.IsFalse(budget.ShouldSample(10.0 + interval * .5, detail));
        }

        [Test]
        public void MotionBudgetFullDetailAndTransitionsAlwaysSample()
        {
            var budget = new ProfileCityMotionBudget();
            Assert.IsTrue(budget.ShouldSample(1.0, ProfileAvatarDetail.Far));
            Assert.IsFalse(budget.ShouldSample(1.001, ProfileAvatarDetail.Far));
            Assert.IsTrue(budget.ShouldSample(1.001, ProfileAvatarDetail.Near));
            Assert.IsFalse(budget.ShouldSample(1.002, ProfileAvatarDetail.Near));
            Assert.IsTrue(budget.ShouldSample(1.002, ProfileAvatarDetail.Full));
            Assert.IsTrue(budget.ShouldSample(1.002, ProfileAvatarDetail.Full));
            Assert.IsTrue(budget.ShouldSample(1.003, ProfileAvatarDetail.Far));
        }

        [Test]
        public void MotionBudgetResetAndClockRollbackForceFreshPose()
        {
            var budget = new ProfileCityMotionBudget();
            Assert.IsTrue(budget.ShouldSample(5.0, ProfileAvatarDetail.Far));
            Assert.IsFalse(budget.ShouldSample(5.001, ProfileAvatarDetail.Far));
            budget.Reset();
            Assert.IsTrue(budget.ShouldSample(5.001, ProfileAvatarDetail.Far));
            Assert.IsTrue(budget.ShouldSample(2.0, ProfileAvatarDetail.Far));
            Assert.IsFalse(budget.ShouldSample(2.001, ProfileAvatarDetail.Far));
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        public void NonfiniteClockDoesNotLeaveMotionThrottled(double invalid)
        {
            var budget = new ProfileCityMotionBudget();
            Assert.IsTrue(budget.ShouldSample(1.0, ProfileAvatarDetail.Far));
            Assert.IsTrue(budget.ShouldSample(invalid, ProfileAvatarDetail.Far));
            Assert.IsTrue(budget.ShouldSample(1.001, ProfileAvatarDetail.Far));
        }

        [TestCase(1, 1, true)]
        [TestCase(48, 80000, true)]
        [TestCase(49, 80000, false)]
        [TestCase(48, 80001, false)]
        [TestCase(0, 100, false)]
        [TestCase(1, 0, false)]
        [TestCase(-1, 100, false)]
        [TestCase(1, -1, false)]
        public void LocalHumanoidTrialHasExplicitGeometryLimits(int renderers, long triangles, bool expected)
        {
            Assert.AreEqual(expected, ProfileScenarioCityTrial.WithinBudget(renderers, triangles));
        }

        [TestCase("m")]
        [TestCase("f")]
        public void ProceduralAvatarFitsCityScaleAndPreservesSource(string gender)
        {
            var parent = new GameObject("City pedestrian test") { layer = 12 };
            var prefab = ProfileAvatarPrototype.Build(gender, _ => null);
            try
            {
                var rig = prefab.GetComponent<ProfileAvatarRig>();
                var outfit = Outfit.DefaultFor(gender);
                var appearance = ProfileAppearance.FromOutfit(outfit);
                var walker = CityProfileWalker.TryCreate(appearance, parent.transform, path =>
                {
                    Assert.AreEqual(ProfileAvatarPreviewStage.ResourceFor(gender), path);
                    return rig;
                });
                Assert.IsNotNull(walker);
                Assert.IsFalse(walker.Root.activeSelf);
                var position = new Vector3(1f, .2f, 3f);
                walker.SetPose(position, Quaternion.identity, .25f);
                Assert.IsTrue(walker.Root.activeSelf);
                Assert.AreEqual(position, walker.Root.transform.position);
                bool hasBounds = false;
                Bounds bounds = default;
                foreach (var renderer in walker.Root.GetComponentsInChildren<Renderer>())
                {
                    Assert.AreEqual(12, renderer.gameObject.layer);
                    if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
                Assert.IsTrue(hasBounds);
                Assert.That(bounds.size.y, Is.InRange(.010f, .018f));
                Assert.That(bounds.min.y, Is.InRange(position.y - .003f, position.y + .003f));
                Assert.AreEqual(Vector3.one, prefab.transform.localScale);
                Assert.AreEqual(Vector3.zero, prefab.transform.position);
                Assert.IsTrue(prefab.activeSelf);
                walker.Hide();
                Assert.IsFalse(walker.Root.activeSelf);
                walker.SetPose(position, Quaternion.Euler(0,90,0), .5f);
                Assert.IsTrue(walker.Root.activeSelf);
                walker.Release();
                walker.Release();
                Assert.IsFalse(walker.SetPose(position, Quaternion.identity, .5f));
                Assert.AreEqual(0, parent.transform.childCount);
                Assert.IsTrue(prefab != null);
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [TestCase("m")]
        [TestCase("f")]
        public void DistantRigidWalkerMovesEveryTickAndRefreshesPendingPoseForPortrait(string gender)
        {
            var parent = new GameObject("Walker budget test");
            var camera = parent.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 2f;
            var prefab = ProfileAvatarPrototype.Build(gender, _ => null);
            try
            {
                var walker = CityProfileWalker.TryCreate(ProfileAppearance.FromOutfit(Outfit.DefaultFor(gender)),
                    parent.transform, _ => prefab.GetComponent<ProfileAvatarRig>());
                Assert.IsNotNull(walker);
                var first = Vector3.forward * 2f;
                var next = first + Vector3.right * .1f;
                void Pose(Vector3 p, float phase, double seconds, ProfileAvatarMotionMode mode)
                {
                    Assert.IsTrue(walker.SetPoseAt(p, Quaternion.identity, phase, camera, false, mode, seconds));
                }
                Pose(first, 0f, 1.0, ProfileAvatarMotionMode.Walk);
                var leg = System.Array.Find(walker.Root.GetComponentsInChildren<Transform>(),
                    node => node.name == "Joint_LeftLeg");
                Assert.IsNotNull(leg);
                var rest = leg.localRotation;
                Pose(next, .25f, 1.01, ProfileAvatarMotionMode.Walk);
                Assert.AreEqual(next, walker.Root.transform.position);
                Assert.That(Quaternion.Angle(rest, leg.localRotation), Is.LessThan(.01f));
                Assert.IsTrue(walker.RefreshMotionForCloseup());
                Assert.That(Quaternion.Angle(rest, leg.localRotation), Is.GreaterThan(20f));
                Pose(next, .25f, 1.02, ProfileAvatarMotionMode.Walk);
                Pose(next, .25f, 1.03, ProfileAvatarMotionMode.Idle);
                Assert.That(Quaternion.Angle(rest, leg.localRotation), Is.LessThan(.01f));
                Pose(next, .25f, 1.04, ProfileAvatarMotionMode.Walk);
                walker.Hide();
                Pose(first, 0f, 1.05, ProfileAvatarMotionMode.Walk);
                Assert.That(Quaternion.Angle(rest, leg.localRotation), Is.LessThan(.01f));
                walker.Release();
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [Test]
        public void MissingOrUnsafePrefabKeepsOrdinaryPedestrianFallback()
        {
            var parent = new GameObject("City pedestrian fallback test");
            var prefab = ProfileAvatarPrototype.Build("m", _ => null);
            try
            {
                var appearance = ProfileAppearance.FromOutfit(Outfit.DefaultFor("m"));
                var rig = prefab.GetComponent<ProfileAvatarRig>();
                Assert.IsNull(CityProfileWalker.TryCreate(appearance, parent.transform, _ => null));
                Assert.IsNull(CityProfileWalker.TryCreate(null, parent.transform, _ => rig));
                Assert.IsNull(CityProfileWalker.TryCreate(ProfileAppearance.FromOutfit(Outfit.DefaultFor("f")), parent.transform, _ => rig));
                var camera = prefab.AddComponent<Camera>();
                camera.enabled = false;
                Assert.IsNull(CityProfileWalker.TryCreate(appearance, parent.transform, _ => rig));
                Object.DestroyImmediate(camera);
                var collider = prefab.AddComponent<BoxCollider>();
                Assert.IsNull(CityProfileWalker.TryCreate(appearance, parent.transform, _ => rig));
                Object.DestroyImmediate(collider);
                Assert.AreEqual(0, parent.transform.childCount);
                Assert.IsTrue(prefab.activeSelf);
            }
            finally { Object.DestroyImmediate(parent); Object.DestroyImmediate(prefab); }
        }

        [TestCase(.19f, ProfileAvatarDetail.Full, false, ProfileAvatarDetail.Full)]
        [TestCase(.19f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Near)]
        [TestCase(.23f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Full)]
        [TestCase(.17f, ProfileAvatarDetail.Full, false, ProfileAvatarDetail.Near)]
        [TestCase(.06f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Near)]
        [TestCase(.06f, ProfileAvatarDetail.Far, false, ProfileAvatarDetail.Far)]
        [TestCase(.07f, ProfileAvatarDetail.Far, false, ProfileAvatarDetail.Near)]
        [TestCase(.05f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Far)]
        [TestCase(.01f, ProfileAvatarDetail.Far, true, ProfileAvatarDetail.Full)]
        [TestCase(float.NaN, ProfileAvatarDetail.Far, false, ProfileAvatarDetail.Full)]
        [TestCase(-1f, ProfileAvatarDetail.Near, false, ProfileAvatarDetail.Full)]
        public void CityDetailUsesHysteresisAndCloseupPriority(float height, ProfileAvatarDetail previous,
            bool closeup, ProfileAvatarDetail expected)
        {
            Assert.AreEqual(expected, ProfileAvatarLodPolicy.Select(height, previous, closeup));
        }

        [Test]
        public void ProjectedHeightWorksForOrthographicCameraAndRejectsBehindCamera()
        {
            var owner = new GameObject("LOD projection");
            try
            {
                var camera = owner.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true; camera.orthographicSize = 2f;
                Assert.AreEqual(.25f, ProfileAvatarLodPolicy.ScreenHeight(camera, new Vector3(0,0,5), 1f), .00001f);
                Assert.AreEqual(-1f, ProfileAvatarLodPolicy.ScreenHeight(camera, new Vector3(0,0,-5), 1f));
                Assert.AreEqual(-1f, ProfileAvatarLodPolicy.ScreenHeight(null, Vector3.zero, 1f));
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void AuthoredMeshLodPreservesVisibilityAndRejectsIncompatibleBindPose()
        {
            var prefab = ProfileAvatarPrototype.Build("m", _ => null);
            Mesh full = null, near = null, far = null;
            Mesh Make(int count)
            {
                var mesh = new Mesh();
                mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
                var indices = new int[count * 3];
                for (int i = 0; i < count; i++) { indices[i*3] = 0; indices[i*3+1] = 1; indices[i*3+2] = 2; }
                mesh.triangles = indices;
                mesh.bindposes = new[] { Matrix4x4.identity };
                mesh.boneWeights = new[] { new BoneWeight { weight0 = 1f }, new BoneWeight { weight0 = 1f },
                    new BoneWeight { weight0 = 1f } };
                return mesh;
            }
            try
            {
                var child = new GameObject("Authored mesh");
                child.transform.SetParent(prefab.transform, false);
                var renderer = child.AddComponent<SkinnedMeshRenderer>();
                full = Make(4); near = Make(2); far = Make(1);
                renderer.sharedMesh = full;
                renderer.sharedMaterials = new Material[1];
                renderer.bones = new[] { prefab.transform }; renderer.rootBone = prefab.transform;
                renderer.enabled = false;
                var lod = prefab.AddComponent<ProfileAvatarLod>();
                var serialized = new UnityEditor.SerializedObject(lod);
                var entries = serialized.FindProperty("bindings");
                entries.arraySize = 1;
                var entry = entries.GetArrayElementAtIndex(0);
                entry.FindPropertyRelative("renderer").objectReferenceValue = renderer;
                entry.FindPropertyRelative("full").objectReferenceValue = full;
                entry.FindPropertyRelative("near").objectReferenceValue = near;
                entry.FindPropertyRelative("far").objectReferenceValue = far;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.IsTrue(lod.TryApply(ProfileAvatarDetail.Near, out var error), error);
                Assert.AreSame(near, renderer.sharedMesh);
                Assert.IsFalse(renderer.enabled);
                Assert.AreEqual(ProfileAvatarDetail.Near, lod.Current);
                far.bindposes = new[] { Matrix4x4.Translate(Vector3.up) };
                Assert.IsFalse(lod.TryApply(ProfileAvatarDetail.Far, out error));
                Assert.AreSame(near, renderer.sharedMesh);
                Assert.AreEqual(ProfileAvatarDetail.Near, lod.Current);
                far.bindposes = new[] { Matrix4x4.identity };
                Assert.IsTrue(lod.TryApply(ProfileAvatarDetail.Full, out error), error);
                Assert.AreSame(full, renderer.sharedMesh);
                Assert.IsFalse(renderer.enabled);
            }
            finally
            {
                Object.DestroyImmediate(prefab);
                Object.DestroyImmediate(full); Object.DestroyImmediate(near); Object.DestroyImmediate(far);
            }
        }

        [Test]
        public void WalkerUsesCommittedOwnedAppearanceOfVerifiedSeatOnly()
        {
            var book = new ProfileBook();
            var a = new PlayerProfile { name = "Alpha", outfit = Outfit.DefaultFor("m").Serialize() };
            var b = new PlayerProfile { name = "Beta", outfit = Outfit.DefaultFor("f").Serialize() };
            book.profiles.Add(a); book.profiles.Add(b); book.active = a.name;
            var setup = new GameSetup();
            setup.players.Add(new PlayerSlot("Alpha", false));
            setup.players.Add(new PlayerSlot("Beta", false));
            var appearance = ConstructionFleetPolicy.ResolveWalker(book, setup, 1, "Beta", false, false);
            Assert.IsNotNull(appearance);
            Assert.AreEqual(ProfileAppearance.FromProfile(b).Serialized, appearance.Serialized);
            Assert.AreEqual("f", appearance.Gender);
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 1, "Beta", true, false));
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 1, "Beta", false, true));
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 0, "Beta", false, false));
            setup.magnateTutorialMap = true;
            Assert.IsNull(ConstructionFleetPolicy.ResolveWalker(book, setup, 1, "Beta", false, false));
        }
    }
}
