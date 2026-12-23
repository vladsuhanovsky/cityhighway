using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CityHighways.Presentation
{
    /// <summary>One optional city-scale avatar, reusing a validated profile prefab.
    /// No autonomous behaviour, navigation, physics or material instances.</summary>
    public sealed class CityProfileWalker
    {
        public const float Height = .014f;
        public const int MaxTransforms = 512, MaxVisibleRenderers = 48;
        public GameObject Root { get; }
        SpriteRenderer _pixelBody;
        Sprite[] _frames;
        Texture2D _atlas;
        Vector3 _heading;
        readonly ProfileAvatarMotion motion;
        readonly ProfileAvatarLod lod;
        bool lodFailed, released;
        readonly ProfileCityMotionBudget motionBudget = new ProfileCityMotionBudget();
        ProfileAvatarDetail motionDetail;
        float requestedPhase;
        bool pendingMotion;
        ProfileAvatarMotionMode requestedMode;
        bool hasMotion;
        bool wasBehindCamera;

#if UNITY_EDITOR
        ProfileScenarioMotionPreview scenarioMotion;
        ProfileScenarioBodyLod scenarioLod;
        ProfileCityPerformanceCapture performanceCapture;
        SkinnedMeshRenderer[] captureRenderers;
        public bool HasScenarioBodyLod => scenarioLod != null && !lodFailed;
        // A lane-specific performance capture cannot continue under a
        // different navigation controller.
        internal void PrepareNavigationHandoff() => InvalidatePerformanceCapture();

        public bool TryBeginPerformanceCapture(ProfileCityPerformanceCapture capture)
        {
            if (capture == null || performanceCapture != null || released || Root == null ||
                !Root.activeInHierarchy || scenarioMotion == null) return false;
            captureRenderers = Root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            performanceCapture = capture;
            return true;
        }

        public void EndPerformanceCapture(ProfileCityPerformanceCapture capture)
        {
            if (performanceCapture != capture) return;
            performanceCapture = null;
            captureRenderers = null;
        }

        void InvalidatePerformanceCapture()
        {
            performanceCapture?.Invalidate();
            EndPerformanceCapture(performanceCapture);
        }

        public void RecordPerformanceRoute()
        {
            if (performanceCapture == null) return;
            long triangles = 0;
            int count = 0;
            foreach (var renderer in captureRenderers)
            {
                if (renderer == null) { InvalidatePerformanceCapture(); return; }
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var mesh = renderer.sharedMesh;
                if (mesh == null) { InvalidatePerformanceCapture(); return; }
                count++;
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    if (mesh.GetTopology(i) != MeshTopology.Triangles)
                    { InvalidatePerformanceCapture(); return; }
                    triangles += mesh.GetIndexCount(i) / 3;
                }
            }
            performanceCapture.RecordRoute(motionDetail, scenarioLod?.Current ?? ProfileAvatarDetail.Full, count, triangles);
        }
#endif

        CityProfileWalker(GameObject root, ProfileAvatarMotion motion, ProfileAvatarLod lod)
        { Root = root; this.motion = motion; this.lod = lod; hasMotion = motion != null; }

        // Use the same point-sampled frames on the existing local pedestrian route.
        // The root still owns the navigation heading and camera follow target.
        static CityProfileWalker CreatePixel(PixelCitizen citizen, Transform parent)
        {
            var root = new GameObject("Local citizen " + citizen.Id) { layer = parent.gameObject.layer };
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            var walker = new CityProfileWalker(root, null, null);
            try
            {
                const int w = PixelCitizen.Width, h = PixelCitizen.Height;
                walker._frames = new Sprite[PixelCitizen.Frames + 1];
                var atlas = walker._atlas = new Texture2D(w * walker._frames.Length, h,
                    TextureFormat.RGBA32, false)
                {
                    name = "Citizen " + citizen.Id, filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
                };
                for (int i = 0; i < walker._frames.Length; i++)
                    atlas.SetPixels32(i * w, 0, w, h, citizen.Pixels(i - 1));
                atlas.Apply(false, false);
                for (int i = 0; i < walker._frames.Length; i++)
                {
                    var sprite = Sprite.Create(atlas, new Rect(i * w, 0, w, h),
                        new Vector2(.5f, 0), h / Height, 0, SpriteMeshType.FullRect);
                    walker._frames[i] = sprite;
                    sprite.hideFlags = HideFlags.DontSave;
                }
                var body = new GameObject("Pixel pedestrian") { layer = root.layer };
                body.transform.SetParent(root.transform, false);
                walker._pixelBody = body.AddComponent<SpriteRenderer>();
                walker._pixelBody.sprite = walker._frames[0];
                walker._pixelBody.shadowCastingMode = ShadowCastingMode.Off;
                walker._pixelBody.receiveShadows = false;
                RenderPipelineManager.beginCameraRendering += walker.FaceCamera;
                return walker;
            }
            catch (Exception ex)
            {
                walker.Release();
                Debug.LogWarning("Cannot create pixel pedestrian: " + ex.Message);
                return null;
            }
        }

        void FaceCamera(ScriptableRenderContext context, Camera camera)
        {
            if (Root == null || _pixelBody == null) { Release(); return; }
            if (camera == null || !Root.activeInHierarchy || (camera.cullingMask & (1 << Root.layer)) == 0) return;
            _pixelBody.transform.rotation = camera.transform.rotation;
            _pixelBody.flipX = Vector3.Dot(_heading, camera.transform.right) < 0;
        }

        public static CityProfileWalker TryCreate(ProfileAppearance appearance, Transform parent,
            Func<string, ProfileAvatarRig> load = null)
        {
            if (appearance == null || parent == null) return null;
            if (appearance.Citizen != null && load == null) return CreatePixel(appearance.Citizen, parent);
            if (load == null)
            {
#if UNITY_EDITOR
                if (Application.isPlaying && UnityEditor.EditorPrefs.GetBool(ProfileScenarioCityTrial.PreferenceKey, false))
                {
                    var local = TryCreateScenario(appearance, parent, out _, true);
                    if (local != null) return local;
                }
#endif
            }
            GameObject holder = null;
            try
            {
                string path = ProfileAvatarPreviewStage.ResourceFor(appearance.Gender);
                if (path == null) return null;
                var prefab = load != null ? load(path) : Resources.Load<GameObject>(path)?.GetComponent<ProfileAvatarRig>();
                if (prefab == null || !prefab.gameObject.activeSelf || prefab.Gender != appearance.Gender ||
                    !prefab.TryValidate(out _) ||
                    prefab.GetComponentsInChildren<Transform>(true).Length > MaxTransforms) return null;
                // Reject authored behaviour before instantiating anything in the city.
                foreach (var behaviour in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour == null || !(behaviour is ProfileAvatarRig || behaviour is ProfileAvatarMotion ||
                        (behaviour is ProfileAvatarLod && behaviour.transform == prefab.transform))) return null;
                if (prefab.GetComponentsInChildren<ProfileAvatarRig>(true).Length != 1 ||
                    prefab.GetComponentsInChildren<ProfileAvatarMotion>(true).Length > 1 ||
                    prefab.GetComponentsInChildren<Camera>(true).Length != 0 ||
                    prefab.GetComponentsInChildren<Light>(true).Length != 0 ||
                    prefab.GetComponentsInChildren<AudioSource>(true).Length != 0 ||
                    prefab.GetComponentsInChildren<ParticleSystem>(true).Length != 0 ||
                    prefab.GetComponentsInChildren<Rigidbody>(true).Length != 0 ||
                    prefab.GetComponentsInChildren<Collider>(true).Length != 0 ||
                    prefab.GetComponentsInChildren<Animator>(true).Length != 0 ||
                    prefab.GetComponentsInChildren<Animation>(true).Length != 0) return null;

                holder = new GameObject("Local profile pedestrian") { layer = parent.gameObject.layer };
                holder.SetActive(false);
                holder.transform.SetParent(parent, false);
                var rig = Object.Instantiate(prefab, holder.transform, false);
                if (!rig.TryApply(appearance, out _)) return Fail(holder);
                var lod = rig.GetComponent<ProfileAvatarLod>();
                if (lod != null && !lod.TryApply(ProfileAvatarDetail.Full, out _)) return Fail(holder);
                foreach (var child in holder.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = parent.gameObject.layer;
                var motion = rig.GetComponent<ProfileAvatarMotion>();
                if (motion != null && !motion.IsValid()) return Fail(holder);
                if (motion != null) motion.SampleValidated(ProfileAvatarMotionMode.Still, 0f);

                holder.SetActive(true);
                bool hasBounds = false;
                Bounds bounds = default;
                int count = 0;
                foreach (var renderer in rig.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    if (++count > MaxVisibleRenderers) return Fail(holder);
                    if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
                float height = bounds.size.y;
                if (!hasBounds || height < .001f || !Finite(height) ||
                    !Finite(bounds.size.x) || !Finite(bounds.size.z) ||
                    bounds.size.x > height * 2f || bounds.size.z > height * 2f) return Fail(holder);
                var bottom = holder.transform.InverseTransformPoint(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
                if (!Finite(bottom.x) || !Finite(bottom.y) || !Finite(bottom.z)) return Fail(holder);
                rig.transform.localPosition -= bottom;
                holder.transform.localScale = Vector3.one * (Height / height);
                holder.SetActive(false);
                return new CityProfileWalker(holder, motion, lod);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Profile pedestrian unavailable: " + ex.Message);
                return Fail(holder);
            }
        }

#if UNITY_EDITOR
        // Use the real city trial factory with no procedural fallback. The
        // caller owns a disposable preview scene, not an active game scene.
        public static bool TryCheckLocalScenarioTrial(ProfileAppearance appearance, Transform parent,
            out string diagnostic)
        {
            diagnostic = "Preflight requires a disposable Editor preview scene and an outfit.";
            if (Application.isPlaying || appearance == null || parent == null ||
                !UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(parent.gameObject.scene))
                return false;
            var walker = TryCreateScenario(appearance,parent,out diagnostic,false);
            if (walker == null) return false;
            try
            {
                walker.Root.SetActive(true);
                // Smoke sample the real motion player, not the procedural
                // fallback. This cannot establish visual fit or foot contact.
                foreach (var mode in new[]{ProfileAvatarMotionMode.Idle,ProfileAvatarMotionMode.Walk})
                    foreach (float phase in new[]{0f,.5f})
                        walker.scenarioMotion.Sample(mode,phase);
                diagnostic = "Technical preflight passed. " + diagnostic +
                    " Visual fit, animation and target-device performance remain unverified.";
                return true;
            }
            catch (Exception ex)
            {
                diagnostic = "Motion sampling failed: " + ex.Message;
                return false;
            }
            finally { walker.Release(); }
        }

        static CityProfileWalker TryCreateScenario(ProfileAppearance appearance, Transform parent,
            out string diagnostic, bool logFailure)
        {
            diagnostic = "";
            GameObject holder = null;
            ProfileScenarioMotionPreview player = null;
            try
            {
                bool female = appearance.Gender == CharacterCatalog.Female;
                var plan = JsonUtility.FromJson<ProfileScenarioBindingPlan>(
                    UnityEditor.EditorPrefs.GetString(ProfileScenarioBindingPlan.LocalPreferenceKey, "{}"));
                if (!ProfileScenarioCatalogLook.TryResolve(appearance, plan, out var selection, out var issues))
                    throw new InvalidOperationException(string.Join("; ", issues));
                var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    ProfileScenarioWardrobePreview.ExpandedPath(female));
                if (!ProfileScenarioWardrobePreview.TryValidate(asset, female, out var error, true))
                    throw new InvalidOperationException(error);
                if (asset.GetComponentsInChildren<Transform>(true).Length > MaxTransforms)
                    throw new InvalidOperationException("City trial transform budget exceeded.");
                if (!ProfileScenarioMotionPreferences.TryLoad(out var idle, out var walk))
                    throw new InvalidOperationException("Save reviewed local Idle/Walk clips first.");

                holder = new GameObject("Local Scenario V2 city trial") { layer = parent.gameObject.layer };
                holder.SetActive(false);
                holder.transform.SetParent(parent, false);
                var model = Object.Instantiate(asset, holder.transform, false);
                if (!ProfileScenarioWardrobePreview.TryApply(model, female, selection.Wear, 0,
                    out error, true, selection.Choices))
                    throw new InvalidOperationException(error);
                ProfileScenarioBodyLod bodyLod = null;
                string lodStatus = "Body LOD not requested.";
                if (UnityEditor.EditorPrefs.GetBool(ProfileScenarioBodyLod.PreferenceKey, false))
                {
                    if (!ProfileScenarioBodyLod.TryLoad(model, female, out bodyLod, out var lodError))
                    {
                        lodStatus = "Body LOD unavailable; retaining full geometry: " + lodError;
                        if (logFailure) Debug.LogWarning("Scenario V2 " + lodStatus);
                    }
                    else lodStatus = "Body LOD loaded (switching not validated).";
                }
                long triangles = 0;
                int count = 0;
                foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    if (!renderer.enabled) continue;
                    count++;
                    for (int i = 0; i < renderer.sharedMesh.subMeshCount; i++)
                        triangles += renderer.sharedMesh.GetIndexCount(i) / 3;
                }
                if (!ProfileScenarioCityTrial.WithinBudget(count, triangles))
                    throw new InvalidOperationException("Visible city trial geometry exceeds the review budget.");
                foreach (var child in holder.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = parent.gameObject.layer;
                holder.SetActive(true);
                if (!ProfileScenarioWardrobePreview.TryGeometryBounds(model, holder.transform, out var bounds))
                    throw new InvalidOperationException("Missing local rest geometry.");
                float height = bounds.size.y;
                if (!Finite(height) || height < .001f ||
                    !Finite(bounds.size.x) || !Finite(bounds.size.z) ||
                    bounds.size.x > height * 2f || bounds.size.z > height * 2f)
                    throw new InvalidOperationException("Invalid local rest geometry bounds.");
                model.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                holder.transform.localScale = Vector3.one * (Height / height);
                // Capture the framed root, so root locking cannot undo the offset.
                if (!ProfileScenarioMotionPreview.TryCreate(model, idle, walk, out player, out error))
                    throw new InvalidOperationException(error);
                player.Sample(ProfileAvatarMotionMode.Walk, 0f);
                player.Sample(ProfileAvatarMotionMode.Still, 0f);
                holder.SetActive(false);
                diagnostic = count + " visible renderers, " + triangles + " triangles. " + lodStatus;
                return new CityProfileWalker(holder, null, null) { scenarioMotion = player, scenarioLod = bodyLod, hasMotion = true };
            }
            catch (Exception ex)
            {
                player?.Dispose();
                diagnostic = ex.Message;
                if (logFailure) Debug.LogWarning("Scenario V2 city trial unavailable; using existing pedestrian: " + ex.Message);
                return Fail(holder);
            }
        }
#endif

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        static CityProfileWalker Fail(GameObject root)
        {
            Remove(root);
            return null;
        }

        public bool SetPose(Vector3 position, Quaternion rotation, float phase, Camera camera = null,
            bool closeup = false, ProfileAvatarMotionMode mode = ProfileAvatarMotionMode.Walk) =>
            SetPoseAt(position, rotation, phase, camera, closeup, mode, Time.realtimeSinceStartupAsDouble);

        internal bool SetPoseAt(Vector3 position, Quaternion rotation, float phase, Camera camera,
            bool closeup, ProfileAvatarMotionMode mode, double now)
        {
            if (released || Root == null) return false;
            Root.transform.SetPositionAndRotation(position, rotation);
            if (!Root.activeSelf) Root.SetActive(true);
            if (_frames != null)
            {
                if (_pixelBody == null) return false;
                _heading = rotation * Vector3.forward;
                int index = !Ui.ReducedMotion && mode == ProfileAvatarMotionMode.Walk && Finite(phase)
                    ? 1 + PixelCitizen.Step(phase) : 0;
                _pixelBody.sprite = _frames[index];
                if (camera != null) FaceCamera(default, camera);
                return true;
            }
            bool behind = false;
            float height = !closeup && (hasMotion || (lod != null && !lodFailed))
                ? ProfileAvatarLodPolicy.ScreenHeight(camera, position, Height, out behind) : -1f;
            if (hasMotion && Finite(phase))
            {
                if (mode != requestedMode) motionBudget.Reset();
                requestedMode = mode;
                requestedPhase = phase;
                pendingMotion = true;
                if (wasBehindCamera && !behind) motionBudget.Reset();
                wasBehindCamera = behind;
                if (!behind) motionDetail = ProfileAvatarLodPolicy.Select(height, motionDetail, closeup);
                var sampleDetail = behind ? ProfileAvatarDetail.Far : motionDetail;
                if (motionBudget.ShouldSample(now, sampleDetail) && !SampleRequestedMotion()) return false;
            }
            if (!behind) ApplyDetail(height, closeup);
            return true;
        }

        // Only the rigid-part articulation has a reviewed code-level Inspect
        // pose. Never apply arbitrary joint offsets to the local Humanoid bank.
        public static ProfileAvatarMotionMode MotionForRig(ProfileAvatarMotionMode mode, bool rigidArticulation) =>
            mode == ProfileAvatarMotionMode.Inspect && !rigidArticulation ? ProfileAvatarMotionMode.Idle : mode;

        bool SampleRequestedMotion(bool portrait = false)
        {
            if (motion != null)
            {
                motion.SampleValidated(requestedMode, requestedPhase);
                pendingMotion = false;
                return true;
            }
#if UNITY_EDITOR
            try
            {
                var capture = performanceCapture;
                long start = capture == null ? 0L : System.Diagnostics.Stopwatch.GetTimestamp();
                scenarioMotion.Sample(MotionForRig(requestedMode, false), requestedPhase);
                if (capture != null)
                    capture.RecordAnimation((System.Diagnostics.Stopwatch.GetTimestamp() - start) *
                        (1000d / System.Diagnostics.Stopwatch.Frequency), portrait);
                pendingMotion = false;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Scenario V2 city trial motion failed: " + ex.Message);
                Release();
                return false;
            }
#else
            return false;
#endif
        }

        // The portrait camera can open between city updates. Do not expose a
        // stale throttled pose, or sample twice when the pose is already current.
        public bool RefreshMotionForCloseup()
        {
            if (released || Root == null) return false;
            if (hasMotion)
            {
                if (motionDetail != ProfileAvatarDetail.Full)
                {
                    motionDetail = ProfileAvatarDetail.Full;
                    motionBudget.Reset();
                }
                if (pendingMotion && !SampleRequestedMotion(true)) return false;
            }
            return true;
        }

        // Only opt-in authored LODs are switched. Do not repeatedly revalidate
        // an unchanged level. A close-up gets priority over the board camera.
        public void UpdateDetail(Camera camera, bool closeup)
        {
            if (Root == null || released || lodFailed) return;
            if (!Root.activeInHierarchy) return;
#if UNITY_EDITOR
            if (lod == null && scenarioLod == null) return;
#else
            if (lod == null) return;
#endif
            bool behind = false;
            float height = closeup ? -1f : ProfileAvatarLodPolicy.ScreenHeight(camera, Root.transform.position, Height, out behind);
            if (!behind) ApplyDetail(height, closeup);
        }

        void ApplyDetail(float height, bool closeup)
        {
            if (lodFailed) return;
#if UNITY_EDITOR
            if (scenarioLod != null)
            {
                var bodyDetail = ProfileAvatarLodPolicy.Select(height, scenarioLod.Current, closeup);
                if (bodyDetail != scenarioLod.Current && !scenarioLod.TryApply(bodyDetail, out var bodyError))
                {
                    lodFailed = true;
                    Debug.LogWarning("Scenario V2 body LOD switching disabled: " + bodyError);
                }
                return;
            }
#endif
            if (lod == null) return;
            var next = ProfileAvatarLodPolicy.Select(height, lod.Current, closeup);
            if (next == lod.Current) return;
            if (!lod.TryApply(next, out var error))
            {
                lodFailed = true;
                Debug.LogWarning("Profile pedestrian LOD disabled: " + error);
            }
        }

        public void Hide()
        {
            if (released || Root == null || !Root.activeSelf) return;
#if UNITY_EDITOR
            InvalidatePerformanceCapture();
            scenarioMotion?.Sample(ProfileAvatarMotionMode.Still, 0f);
#endif
            motionBudget.Reset();
            pendingMotion = false;
            motionDetail = ProfileAvatarDetail.Full;
            Root.SetActive(false);
        }

        public void Release()
        {
            if (released) return;
            released = true;
#if UNITY_EDITOR
            InvalidatePerformanceCapture();
            scenarioMotion?.Dispose();
            scenarioMotion = null;
            scenarioLod = null;
#endif
            if (_frames != null)
            {
                RenderPipelineManager.beginCameraRendering -= FaceCamera;
                if (_pixelBody != null) _pixelBody.sprite = null;
                foreach (var sprite in _frames) FreePixelResource(sprite);
                FreePixelResource(_atlas);
                _frames = null;
            }
            Remove(Root);
        }

        static void FreePixelResource(Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) Object.Destroy(asset); else Object.DestroyImmediate(asset);
        }

        static void Remove(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
        }
    }
}
