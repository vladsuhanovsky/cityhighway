#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace CityHighways.Presentation
{
    // Local review configuration. GUID + local ID identifies imported subclips;
    // no asset references enter player saves or build resources.
    public static class ProfileScenarioMotionPreferences
    {
        const string Prefix = "CityHighways.ScenarioV2.ProfileMotion.";

        public static bool IsUsable(AnimationClip clip) =>
            clip != null && clip.humanMotion && !clip.legacy && clip.length > .001f &&
            !float.IsInfinity(clip.length) && AnimationUtility.GetAnimationClipSettings(clip).loopTime &&
            AnimationUtility.GetAnimationEvents(clip).Length == 0 &&
            AnimationUtility.GetObjectReferenceCurveBindings(clip).Length == 0;

        public static bool TrySave(AnimationClip idle, AnimationClip walk, out string error)
        {
            error = null;
            if (!IsUsable(idle) || !IsUsable(walk) || idle == walk ||
                !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(idle, out string ig, out long ii) ||
                !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(walk, out string wg, out long wi) ||
                string.IsNullOrEmpty(ig) || string.IsNullOrEmpty(wg))
            { error = "Choose two distinct imported looping Humanoid clips without events or object curves."; return false; }
            EditorPrefs.SetString(Prefix + "idle", ig + ":" + ii.ToString(System.Globalization.CultureInfo.InvariantCulture));
            EditorPrefs.SetString(Prefix + "walk", wg + ":" + wi.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return true;
        }

        public static void Clear()
        {
            EditorPrefs.DeleteKey(Prefix + "idle"); EditorPrefs.DeleteKey(Prefix + "walk");
        }

        public static bool TryLoad(out AnimationClip idle, out AnimationClip walk)
        {
            idle = Resolve(EditorPrefs.GetString(Prefix + "idle", ""));
            walk = Resolve(EditorPrefs.GetString(Prefix + "walk", ""));
            return IsUsable(idle) && IsUsable(walk) && idle != walk;
        }

        static AnimationClip Resolve(string key)
        {
            var parts = key.Split(':');
            if (parts.Length != 2 || !long.TryParse(parts[1], System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out long id)) return null;
            string path = AssetDatabase.GUIDToAssetPath(parts[0]);
            if (string.IsNullOrEmpty(path)) return null;
            foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out string guid, out long local) &&
                    guid == parts[0] && local == id) return clip;
            return null;
        }
    }

    public sealed class ProfileScenarioMotionPreview : IDisposable
    {
        readonly GameObject model;
        readonly AnimationClip idle, walk;
        readonly Transform[] nodes;
        readonly Vector3[] positions, scales;
        readonly Quaternion[] rotations;
        Animator animator;
        Avatar temporaryAvatar;
        PlayableGraph graph;
        AnimationClipPlayable playable;
        AnimationClip current;
        bool disposed;

        ProfileScenarioMotionPreview(GameObject model, AnimationClip idle, AnimationClip walk)
        {
            this.model = model; this.idle = idle; this.walk = walk;
            nodes = model.GetComponentsInChildren<Transform>(true);
            positions = nodes.Select(n => n.localPosition).ToArray();
            rotations = nodes.Select(n => n.localRotation).ToArray();
            scales = nodes.Select(n => n.localScale).ToArray();
        }

        public static bool TryCreate(GameObject model, AnimationClip idle, AnimationClip walk,
            out ProfileScenarioMotionPreview player, out string error)
        {
            player = null; error = null;
            if (model == null || EditorUtility.IsPersistent(model) ||
                !ProfileScenarioMotionPreferences.IsUsable(idle) ||
                !ProfileScenarioMotionPreferences.IsUsable(walk) || idle == walk)
            { error = "Expected a disposable model and distinct looping Humanoid clips."; return false; }
            var candidate = new ProfileScenarioMotionPreview(model, idle, walk);
            try
            {
                var animators = model.GetComponentsInChildren<Animator>(true);
                if (animators.Length > 1 || (animators.Length == 1 && animators[0].gameObject != model))
                    throw new InvalidOperationException("Expected zero or one root Animator.");
                candidate.animator = animators.FirstOrDefault();
                if (candidate.animator == null || candidate.animator.avatar == null ||
                    !candidate.animator.avatar.isValid || !candidate.animator.avatar.isHuman)
                {
                    if (!ProfileScenarioAvatarBuilder.TryBuildAvatar(model, out candidate.temporaryAvatar,
                        out var report, true)) throw new InvalidOperationException(report);
                    if (candidate.animator == null) candidate.animator = model.AddComponent<Animator>();
                    candidate.animator.avatar = candidate.temporaryAvatar;
                }
                candidate.animator.enabled = false;
                candidate.animator.runtimeAnimatorController = null;
                candidate.animator.applyRootMotion = false;
                candidate.animator.fireEvents = false;
                candidate.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                candidate.Restore();
                player = candidate;
                return true;
            }
            catch (Exception ex) { candidate.Dispose(); error = ex.Message; return false; }
        }

        void Restore()
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i] == null) continue;
                nodes[i].localPosition = positions[i]; nodes[i].localRotation = rotations[i];
                nodes[i].localScale = scales[i];
            }
        }

        void Stop()
        {
            if (graph.IsValid()) graph.Destroy();
            if (animator != null) animator.enabled = false;
            current = null;
            Restore();
        }

        public float Rate(ProfileAvatarMotionMode mode) =>
            1f / (mode == ProfileAvatarMotionMode.Walk ? walk.length : idle.length);

        public void Sample(ProfileAvatarMotionMode mode, float phase)
        {
            if (disposed || model == null) return;
            if (mode == ProfileAvatarMotionMode.Still) { Stop(); return; }
            if (float.IsNaN(phase) || float.IsInfinity(phase)) throw new ArgumentOutOfRangeException(nameof(phase));
            var clip = mode == ProfileAvatarMotionMode.Walk ? walk : idle;
            if (current != clip || !graph.IsValid())
            {
                Stop();
                animator.enabled = true;
                graph = PlayableGraph.Create("Local Scenario profile motion");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(false); playable.SetApplyPlayableIK(false);
                var output = AnimationPlayableOutput.Create(graph, "Scenario", animator);
                output.SetSourcePlayable(playable);
                graph.Play(); current = clip;
            }
            var root = model.transform;
            root.localPosition = positions[0]; root.localRotation = rotations[0]; root.localScale = scales[0];
            playable.SetTime(Mathf.Repeat(phase,1f) * clip.length);
            graph.Evaluate(0f);
            root.localPosition = positions[0]; root.localRotation = rotations[0]; root.localScale = scales[0];
            foreach (var node in nodes)
            {
                if (node == null || !ProfileScenarioIntake.IsFiniteDiagnostic(node.localPosition) ||
                    !ProfileScenarioIntake.IsFiniteDiagnostic(node.localScale))
                    throw new InvalidOperationException("Nonfinite sampled skeleton transform.");
                var q = node.localRotation;
                if (float.IsNaN(q.x) || float.IsInfinity(q.x) || float.IsNaN(q.y) || float.IsInfinity(q.y) ||
                    float.IsNaN(q.z) || float.IsInfinity(q.z) || float.IsNaN(q.w) || float.IsInfinity(q.w))
                    throw new InvalidOperationException("Nonfinite sampled skeleton rotation.");
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Stop();
            if (temporaryAvatar != null)
            {
                if (animator != null) animator.avatar = null;
                if (Application.isPlaying) Object.Destroy(temporaryAvatar);
                else Object.DestroyImmediate(temporaryAvatar);
            }
            temporaryAvatar = null;
        }
    }
}
#endif
