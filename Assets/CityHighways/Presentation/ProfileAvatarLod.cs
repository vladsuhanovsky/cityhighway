using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    public enum ProfileAvatarDetail { Full, Near, Far }

    // Camera-independent selection with hysteresis. Invalid projection retains
    // full detail; a close-up must override the board camera.
    public static class ProfileAvatarLodPolicy
    {
        public static ProfileAvatarDetail Select(float height, ProfileAvatarDetail previous, bool closeup)
        {
            if (closeup || float.IsNaN(height) || float.IsInfinity(height) || height < 0f)
                return ProfileAvatarDetail.Full;
            switch (previous)
            {
                case ProfileAvatarDetail.Full:
                    return height >= .18f ? ProfileAvatarDetail.Full :
                        height >= .055f ? ProfileAvatarDetail.Near : ProfileAvatarDetail.Far;
                case ProfileAvatarDetail.Near:
                    return height >= .22f ? ProfileAvatarDetail.Full :
                        height >= .055f ? ProfileAvatarDetail.Near : ProfileAvatarDetail.Far;
                case ProfileAvatarDetail.Far:
                    return height >= .22f ? ProfileAvatarDetail.Full :
                        height >= .065f ? ProfileAvatarDetail.Near : ProfileAvatarDetail.Far;
                default: return ProfileAvatarDetail.Full;
            }
        }

        public static float ScreenHeight(Camera camera, Vector3 feet, float height) =>
            ScreenHeight(camera, feet, height, out _);

        internal static float ScreenHeight(Camera camera, Vector3 feet, float height, out bool behind)
        {
            behind = false;
            if (camera == null || !ProfileScenarioIntake.IsFiniteDiagnostic(feet) ||
                float.IsNaN(height) || float.IsInfinity(height) || height <= 0f) return -1f;
            // Project the vertical span; use viewport units independent of pixels.
            Vector3 a = camera.WorldToViewportPoint(feet);
            Vector3 b = camera.WorldToViewportPoint(feet + Vector3.up * height);
            if (!ProfileScenarioIntake.IsFiniteDiagnostic(a) || !ProfileScenarioIntake.IsFiniteDiagnostic(b)) return -1f;
            // Не смешиваем положение за камерой с ошибкой проекции или пересечением ближней плоскости.
            behind = a.z < 0f && b.z < 0f;
            if (a.z <= camera.nearClipPlane || b.z <= camera.nearClipPlane) return -1f;
            return Mathf.Abs(b.y - a.y);
        }
    }

    /// <summary>Optional author-reviewed mesh variants on a persistent renderer.
    /// No new skeletons, materials or objects; visibility and coverage stay with
    /// ProfileAvatarRig. Never enables unapproved trial GLBs automatically.</summary>
    [DisallowMultipleComponent]
    public sealed class ProfileAvatarLod : MonoBehaviour
    {
        [Serializable]
        public sealed class Binding
        {
            public SkinnedMeshRenderer renderer;
            public Mesh full, near, far;
        }

        [SerializeField] Binding[] bindings = Array.Empty<Binding>();
        public ProfileAvatarDetail Current { get; private set; }

        public bool TryValidate(out string error)
        {
            error = null;
            var rig = GetComponent<ProfileAvatarRig>();
            if (rig == null || bindings == null || bindings.Length == 0)
            { error = "Expected a wardrobe rig and authored LOD bindings."; return false; }
            var seen = new HashSet<SkinnedMeshRenderer>();
            foreach (var binding in bindings)
            {
                var renderer = binding?.renderer;
                if (renderer == null || !renderer.transform.IsChildOf(transform) ||
                    !seen.Add(renderer) || binding.full == null || binding.near == null || binding.far == null ||
                    (renderer.sharedMesh != binding.full && renderer.sharedMesh != binding.near && renderer.sharedMesh != binding.far))
                { error = "Invalid or duplicate LOD renderer binding."; return false; }
                if (renderer.bones.Length == 0 || renderer.rootBone == null ||
                    !rig.IsStableSkeletonTransform(renderer.rootBone))
                { error = "LOD renderer needs persistent skeleton bones."; return false; }
                foreach (var bone in renderer.bones)
                    if (!rig.IsStableSkeletonTransform(bone))
                    { error = "LOD bone outside persistent skeleton."; return false; }
                if (binding.full.blendShapeCount != 0 || binding.near.blendShapeCount != 0 || binding.far.blendShapeCount != 0)
                { error = "Blend shape LODs require a separate authored contract."; return false; }
                if (!Compatible(binding.full, binding.near, renderer.bones.Length, renderer.sharedMaterials.Length) ||
                    !Compatible(binding.full, binding.far, renderer.bones.Length, renderer.sharedMaterials.Length) ||
                    Triangles(binding.near) > Triangles(binding.full) || Triangles(binding.far) > Triangles(binding.near))
                { error = "LOD mesh layout, bind poses or triangle order is incompatible: " + renderer.name; return false; }
            }
            return true;
        }

        static long Triangles(Mesh mesh)
        {
            long count = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) count += mesh.GetIndexCount(i) / 3;
            return count;
        }

        static bool Compatible(Mesh full, Mesh other, int bones, int materials)
        {
            if (full.vertexCount == 0 || other.vertexCount == 0 || full.subMeshCount == 0 ||
                other.subMeshCount != full.subMeshCount || full.subMeshCount != materials) return false;
            for (int i = 0; i < full.subMeshCount; i++)
                if (full.GetTopology(i) != MeshTopology.Triangles || other.GetTopology(i) != MeshTopology.Triangles ||
                    full.GetIndexCount(i) == 0 || other.GetIndexCount(i) == 0) return false;
            var a = full.bindposes; var b = other.bindposes;
            if (a.Length != bones || b.Length != bones) return false;
            for (int i = 0; i < bones; i++)
                for (int j = 0; j < 16; j++)
                {
                    float x = a[i][j], y = b[i][j];
                    if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y) ||
                        Mathf.Abs(x-y) > .00001f) return false;
                }
            return true;
        }

        // All bindings are checked before any mesh is changed. This does not
        // change renderer.enabled, GameObject activity, appearance or ownership.
        public bool TryApply(ProfileAvatarDetail level, out string error)
        {
            if (level != ProfileAvatarDetail.Full && level != ProfileAvatarDetail.Near && level != ProfileAvatarDetail.Far)
            { error = "Unknown avatar detail."; return false; }
            if (!TryValidate(out error)) return false;
            foreach (var binding in bindings)
                binding.renderer.sharedMesh = level == ProfileAvatarDetail.Full ? binding.full :
                    level == ProfileAvatarDetail.Near ? binding.near : binding.far;
            Current = level;
            return true;
        }
    }
}
