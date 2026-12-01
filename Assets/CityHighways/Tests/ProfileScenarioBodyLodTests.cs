using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using CityHighways.Presentation;
using Object = UnityEngine.Object;

namespace CityHighways.Tests
{
    public sealed class ProfileScenarioBodyLodTests
    {
        readonly List<Mesh> owned = new List<Mesh>();
        readonly List<GameObject> roots = new List<GameObject>();

        GameObject Model(int triangles)
        {
            var root = new GameObject("Test body LOD");
            roots.Add(root);
            var bone = new GameObject("Hips").transform;
            bone.SetParent(root.transform, false);
            var head = new GameObject("Head").transform;
            head.SetParent(bone, false);
            foreach (var name in new[] { "Mesh_0", ProfileScenarioIntake.FeetCoverageNode, "RW02_SkinnedTrial" })
            {
                var node = new GameObject(name);
                node.transform.SetParent(root.transform, false);
                var mesh = new Mesh();
                owned.Add(mesh);
                mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
                var indices = new int[triangles * 3];
                for (int i = 0; i < triangles; i++) { indices[i*3] = 0; indices[i*3+1] = 1; indices[i*3+2] = 2; }
                mesh.triangles = indices;
                mesh.bindposes = new[] { Matrix4x4.identity, Matrix4x4.identity };
                mesh.boneWeights = new[] { new BoneWeight { weight0 = 1 }, new BoneWeight { weight0 = 1 }, new BoneWeight { weight0 = 1 } };
                var skin = node.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = mesh;
                skin.bones = new[] { bone, head };
                skin.rootBone = bone;
                skin.sharedMaterials = new Material[1];
            }
            return root;
        }

        static SkinnedMeshRenderer Skin(GameObject root, string name) =>
            root.transform.Find(name).GetComponent<SkinnedMeshRenderer>();

        [TearDown]
        public void Cleanup()
        {
            foreach (var root in roots) if (root != null) Object.DestroyImmediate(root);
            foreach (var mesh in owned) if (mesh != null) Object.DestroyImmediate(mesh);
            roots.Clear(); owned.Clear();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExactArchivePathsAndDigestsAreAvailable(bool female)
        {
            var body = female ? "F01-B3-v2" : "M03-3";
            foreach (var detail in new[] { ProfileAvatarDetail.Full, ProfileAvatarDetail.Near, ProfileAvatarDetail.Far })
            {
                StringAssert.Contains(body, ProfileScenarioBodyLod.AssetPath(female, detail));
                Assert.That(ProfileScenarioBodyLod.ExpectedHash(female, detail), Does.Match("^[a-f0-9]{64}$"));
            }
            StringAssert.EndsWith("_WardrobeHeadVariantsTrial.glb", ProfileScenarioBodyLod.AssetPath(female, ProfileAvatarDetail.Full));
            StringAssert.EndsWith("_WardrobeLOD1Trial.glb", ProfileScenarioBodyLod.AssetPath(female, ProfileAvatarDetail.Near));
            StringAssert.EndsWith("_WardrobeLOD2Trial.glb", ProfileScenarioBodyLod.AssetPath(female, ProfileAvatarDetail.Far));
        }

        [Test]
        public void OnlyBodyAndFeetSwitchAndOriginalVisibilityAndSkeletonArePreserved()
        {
            var full = Model(4); var near = Model(2); var far = Model(1);
            var body = Skin(full, "Mesh_0");
            var feet = Skin(full, ProfileScenarioIntake.FeetCoverageNode);
            var jacket = Skin(full, "RW02_SkinnedTrial");
            var originalBody = body.sharedMesh;
            var originalFeet = feet.sharedMesh;
            var originalJacket = jacket.sharedMesh;
            var originalBones = body.bones;
            feet.enabled = false;
            Assert.IsTrue(ProfileScenarioBodyLod.TryBind(full, near, far, out var lod, out var error), error);
            Assert.IsTrue(lod.TryApply(ProfileAvatarDetail.Near, out error), error);
            Assert.AreSame(Skin(near, "Mesh_0").sharedMesh, body.sharedMesh);
            Assert.AreSame(Skin(near, ProfileScenarioIntake.FeetCoverageNode).sharedMesh, feet.sharedMesh);
            Assert.IsTrue(lod.TryApply(ProfileAvatarDetail.Far, out error), error);
            Assert.AreSame(Skin(far, "Mesh_0").sharedMesh, body.sharedMesh);
            Assert.AreSame(originalJacket, jacket.sharedMesh);
            Assert.IsFalse(feet.enabled);
            CollectionAssert.AreEqual(originalBones, body.bones);
            Assert.IsTrue(lod.TryApply(ProfileAvatarDetail.Full, out error), error);
            Assert.AreSame(originalBody, body.sharedMesh);
            Assert.AreSame(originalFeet, feet.sharedMesh);
        }

        [TestCase("missing")]
        [TestCase("bone-order")]
        [TestCase("bind-pose")]
        [TestCase("transform")]
        [TestCase("triangle-count")]
        [TestCase("material-layout")]
        public void IncompatibleDonorIsRejectedBeforeChangingAnyMesh(string defect)
        {
            var full = Model(4); var near = Model(2); var far = Model(1);
            var original = Skin(full, "Mesh_0").sharedMesh;
            var feet = Skin(far, ProfileScenarioIntake.FeetCoverageNode);
            if (defect == "missing") Object.DestroyImmediate(feet.gameObject);
            else if (defect == "bone-order") { var bones = feet.bones; feet.bones = new[] { bones[1], bones[0] }; }
            else if (defect == "bind-pose") feet.sharedMesh.bindposes = new[] { Matrix4x4.Translate(Vector3.up), Matrix4x4.identity };
            else if (defect == "transform") feet.transform.localPosition = Vector3.up;
            else if (defect == "triangle-count") feet.sharedMesh = Skin(near, ProfileScenarioIntake.FeetCoverageNode).sharedMesh;
            else if (defect == "material-layout") feet.sharedMaterials = new Material[0];
            Assert.IsFalse(ProfileScenarioBodyLod.TryBind(full, near, far, out var lod, out var error));
            Assert.IsNull(lod);
            Assert.IsNotEmpty(error);
            Assert.AreSame(original, Skin(full, "Mesh_0").sharedMesh);
        }

        [Test]
        public void ChangedBindingRejectsSwitchWithoutPartiallyUpdatingBody()
        {
            var full = Model(4); var near = Model(2); var far = Model(1);
            var original = Skin(full, "Mesh_0").sharedMesh;
            Assert.IsTrue(ProfileScenarioBodyLod.TryBind(full, near, far, out var lod, out var error), error);
            Skin(full, ProfileScenarioIntake.FeetCoverageNode).sharedMesh = Skin(far, ProfileScenarioIntake.FeetCoverageNode).sharedMesh;
            Assert.IsFalse(lod.TryApply(ProfileAvatarDetail.Near, out error));
            Assert.AreSame(original, Skin(full, "Mesh_0").sharedMesh);
            Assert.AreEqual(ProfileAvatarDetail.Full, lod.Current);
        }
    }
}
