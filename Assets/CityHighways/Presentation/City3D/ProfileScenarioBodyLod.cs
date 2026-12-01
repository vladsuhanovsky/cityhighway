#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using Trial = CityHighways.Presentation.ProfileScenarioIntake.GlbTrial;

namespace CityHighways.Presentation
{
    // Only the two unchanged body surfaces may borrow the previous diagnostic LOD meshes.
    // The full expanded bank remains the owner of the skeleton, materials and outfit.
    public sealed class ProfileScenarioBodyLod
    {
        public const string PreferenceKey = "CityHighways.ScenarioV2.CityTrial.BodyLod";
        static readonly string[] Names = { "Mesh_0", ProfileScenarioIntake.FeetCoverageNode };
        readonly SkinnedMeshRenderer[] renderers;
        readonly Mesh[][] meshes;
        public ProfileAvatarDetail Current { get; private set; }

        ProfileScenarioBodyLod(SkinnedMeshRenderer[] renderers, Mesh[][] meshes)
        { this.renderers = renderers; this.meshes = meshes; }

        public static string ExpectedHash(bool female, ProfileAvatarDetail detail)
        {
            switch (detail)
            {
                case ProfileAvatarDetail.Full: return female ?
                    "58fb8a0c4d4407835a866ede8842a9f6a869318af37327c1947c8e4ecca7fe27" :
                    "3a377cb009880a236586da253cf7e928f2de21c8be34572b9e532dd8b324b7b7";
                case ProfileAvatarDetail.Near: return female ?
                    "7da80177361c0bd877ab4fdb924900ee27795f6db73965d62eb5703495cfaee8" :
                    "8687ca8bef487b717382f686bb996f5e7031c37c49104b1c3cbeeb4ab97a5294";
                case ProfileAvatarDetail.Far: return female ?
                    "86dc30313ad816d49977fba71a0e3e03ea92294e7088568e901c97a045d8eac3" :
                    "18fa1cedc690735b2afc31ad42f8891a65a79897d7fbee025f5ec8db07d6184a";
                default: return null;
            }
        }

        public static string AssetPath(bool female, ProfileAvatarDetail detail)
        {
            switch (detail)
            {
                case ProfileAvatarDetail.Full: return ProfileScenarioWardrobePreview.ExpandedPath(female);
                case ProfileAvatarDetail.Near: return ProfileScenarioIntake.GlbTrialPath(female, Trial.WardrobeLOD1);
                case ProfileAvatarDetail.Far: return ProfileScenarioIntake.GlbTrialPath(female, Trial.WardrobeLOD2);
                default: return null;
            }
        }

        static bool CheckHash(string path, string expected)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""),
                    expected, StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryLoad(GameObject clone, bool female, out ProfileScenarioBodyLod lod, out string error)
        {
            lod = null; error = null;
            try
            {
                var assets = new GameObject[3];
                foreach (var detail in new[] { ProfileAvatarDetail.Full, ProfileAvatarDetail.Near, ProfileAvatarDetail.Far })
                {
                    string path = AssetPath(female, detail);
                    if (!CheckHash(path, ExpectedHash(female, detail)))
                    { error = "Missing or changed diagnostic GLB: " + path; return false; }
                    assets[(int)detail] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (assets[(int)detail] == null)
                    { error = "Import the diagnostic GLB first: " + path; return false; }
                }
                // The caller already validated and instantiated the expanded bank.
                if (!TryBind(clone, assets[1], assets[2], out var candidate, out error)) return false;
                for (int i = 0; i < Names.Length; i++)
                {
                    var original = FindUnique(assets[0], Names[i]);
                    if (original == null || original.sharedMesh != candidate.meshes[0][i])
                    { error = "Clone body mesh does not match the verified full asset."; return false; }
                }
                lod = candidate;
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        static SkinnedMeshRenderer FindUnique(GameObject model, string name)
        {
            if (model == null) return null;
            SkinnedMeshRenderer found = null;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                for (var t = skin.transform; t != null; t = t.parent)
                {
                    if (t.name == name)
                    {
                        if (found != null) return null;
                        found = skin;
                        break;
                    }
                    if (t == model.transform) break;
                }
            }
            return found;
        }

        static bool SameMatrix(Matrix4x4 a, Matrix4x4 b)
        {
            for (int i = 0; i < 16; i++)
                if (float.IsNaN(a[i]) || float.IsInfinity(a[i]) ||
                    float.IsNaN(b[i]) || float.IsInfinity(b[i]) ||
                    Mathf.Abs(a[i] - b[i]) > .00001f) return false;
            return true;
        }

        static bool SameTransform(Transform a, Transform ar, Transform b, Transform br)
        {
            return a != null && b != null && (a == ar || a.IsChildOf(ar)) &&
                (b == br || b.IsChildOf(br)) &&
                AnimationUtility.CalculateTransformPath(a, ar) == AnimationUtility.CalculateTransformPath(b, br) &&
                SameMatrix(ar.worldToLocalMatrix * a.localToWorldMatrix,
                    br.worldToLocalMatrix * b.localToWorldMatrix);
        }

        static long Triangles(Mesh mesh)
        {
            if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount == 0 || mesh.blendShapeCount != 0) return -1;
            long total = 0;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                if (mesh.GetTopology(i) != MeshTopology.Triangles || mesh.GetIndexCount(i) == 0 ||
                    mesh.GetIndexCount(i) % 3 != 0) return -1;
                total += mesh.GetIndexCount(i) / 3;
            }
            return total;
        }

        static bool Compatible(SkinnedMeshRenderer full, GameObject fullRoot,
            SkinnedMeshRenderer donor, GameObject donorRoot)
        {
            if (full == null || donor == null || full.sharedMesh == null || donor.sharedMesh == null ||
                !SameTransform(full.transform, fullRoot.transform, donor.transform, donorRoot.transform) ||
                !SameTransform(full.rootBone, fullRoot.transform, donor.rootBone, donorRoot.transform)) return false;
            var a = full.sharedMesh; var b = donor.sharedMesh;
            if (Triangles(a) <= 0 || Triangles(b) <= 0 || a.subMeshCount != b.subMeshCount ||
                a.subMeshCount != full.sharedMaterials.Length ||
                b.subMeshCount != donor.sharedMaterials.Length) return false;
            var bones = full.bones; var otherBones = donor.bones;
            var bind = a.bindposes; var otherBind = b.bindposes;
            if (bones.Length == 0 || bones.Length != otherBones.Length ||
                bones.Length != bind.Length || bind.Length != otherBind.Length) return false;
            for (int i = 0; i < bones.Length; i++)
                if (!SameTransform(bones[i], fullRoot.transform, otherBones[i], donorRoot.transform) ||
                    !SameMatrix(bind[i], otherBind[i])) return false;
            return true;
        }

        // Structural preflight is independently testable. Runtime loading additionally
        // requires exact archive hashes. No donor GameObject is ever instantiated.
        public static bool TryBind(GameObject clone, GameObject near, GameObject far,
            out ProfileScenarioBodyLod lod, out string error)
        {
            lod = null; error = null;
            if (clone == null || near == null || far == null || EditorUtility.IsPersistent(clone) ||
                clone == near || clone == far || near == far)
            { error = "Expected a disposable full model and distinct donors."; return false; }
            var targets = new SkinnedMeshRenderer[Names.Length];
            var variants = new[] { new Mesh[Names.Length], new Mesh[Names.Length], new Mesh[Names.Length] };
            for (int i = 0; i < Names.Length; i++)
            {
                var full = FindUnique(clone, Names[i]);
                var n = FindUnique(near, Names[i]); var f = FindUnique(far, Names[i]);
                if (!Compatible(full, clone, n, near) || !Compatible(full, clone, f, far) ||
                    Triangles(n.sharedMesh) >= Triangles(full.sharedMesh) || Triangles(f.sharedMesh) >= Triangles(n.sharedMesh))
                { error = "Incompatible body LOD renderer: " + Names[i]; return false; }
                targets[i] = full;
                variants[0][i] = full.sharedMesh; variants[1][i] = n.sharedMesh; variants[2][i] = f.sharedMesh;
            }
            if (targets[0] == targets[1])
            { error = "Body and feet must be distinct renderers."; return false; }
            lod = new ProfileScenarioBodyLod(targets, variants);
            return true;
        }

        public bool TryApply(ProfileAvatarDetail detail, out string error)
        {
            error = null;
            int next = (int)detail;
            if (next < 0 || next >= meshes.Length)
            { error = "Unknown body LOD."; return false; }
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] == null || meshes[next][i] == null ||
                    renderers[i].sharedMesh != meshes[(int)Current][i])
                { error = "Body LOD binding changed after preflight."; return false; }
            if (Current == detail) return true;
            for (int i = 0; i < renderers.Length; i++)
                renderers[i].sharedMesh = meshes[next][i];
            Current = detail;
            return true;
        }
    }
}
#endif
