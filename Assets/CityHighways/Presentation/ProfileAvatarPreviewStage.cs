using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace CityHighways.Presentation
{
    /// <summary>Optional local-only profile preview. No resource paths from player data.
    /// The original turntable determines layout and remains the fallback.</summary>
    public sealed class ProfileAvatarPreviewStage : VisualElement
    {
        const int Layer = 31;
        public const string MaleResource = "CityHighways/Profile3D/Male";
        public const string FemaleResource = "CityHighways/Profile3D/Female";
        public const string MaleArtResource = "CityHighways/Profile3DArt/Male";
        public const string FemaleArtResource = "CityHighways/Profile3DArt/Female";
        public const string MaleHumanoidResource = "CityHighways/Profile3DProfessional/Male";
        public const string FemaleHumanoidResource = "CityHighways/Profile3DProfessional/Female";
        static int nextStage;
        readonly Vector3 origin = new Vector3(-8000f - 30f * (nextStage++ % 128), -8000f, -8000f);
        readonly VisualElement fallback, surface;
        readonly Button motionButton;
        ProfileAvatarMotion motion;
        ProfileHumanoidPreviewPlayer humanoid;
#if UNITY_EDITOR
        readonly Button trialButton, scenarioButton;
        readonly Label scenarioNote;
        bool trialRequested, scenarioRequested, scenarioExpanded, scenarioMapped;
        ProfileScenarioIntake.GlbTrial reviewRequested = ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants, reviewLoaded = ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants;
        GameObject scenarioModel;
        ProfileScenarioIntake.TrialWear scenarioWear;
        int scenarioTint;
        Dictionary<string,string> scenarioChoices = new Dictionary<string,string>(StringComparer.Ordinal);
        public VisualElement ScenarioControls { get; }
        ProfileRoadWorkerPreviewPlayer trialPlayer;
        ProfileScenarioMotionPreview scenarioPlayer;
        Transform trialFraming;
        float trialGroundY;
#endif
        ProfileAvatarMotionMode motionMode;
        float phase, lastMotionTime;
        readonly Func<string, ProfileAvatarRig> load;
        ProfileAppearance appearance;
        bool debugFallback, attached;
        GameObject root, pivot;
        Camera camera;
        RenderTexture texture;
        readonly List<Material> stageMaterials = new List<Material>(3);
        float yaw = 25f, zoom = 1f, lastX;
        int pointer = -1;

        public bool IsShowing3D => root != null && texture != null;
        public static string ResourceFor(string gender) =>
            gender == CharacterCatalog.Male ? MaleResource :
            gender == CharacterCatalog.Female ? FemaleResource : null;

        public static string ArtResourceFor(string gender) =>
            gender == CharacterCatalog.Male ? MaleArtResource :
            gender == CharacterCatalog.Female ? FemaleArtResource : null;

        public static string HumanoidResourceFor(string gender) =>
            gender == CharacterCatalog.Male ? MaleHumanoidResource :
            gender == CharacterCatalog.Female ? FemaleHumanoidResource : null;

        public static ProfileAvatarRig SelectPreviewRig(string gender, Func<string, ProfileAvatarRig> source)
        {
            if (source == null || ResourceFor(gender) == null) return null;
            bool Valid(ProfileAvatarRig rig) => rig != null && rig.gameObject.activeSelf &&
                rig.Gender == gender && rig.TryValidate(out _) && rig.MissingCatalogIds().Length == 0;
            var professional = source(HumanoidResourceFor(gender));
            if (Valid(professional))
            {
                var contract = professional.GetComponent<ProfileHumanoidArt>();
                if (contract != null && contract.TryValidate(out _)) return professional;
            }
            var art = source(ArtResourceFor(gender));
            if (Valid(art)) return art;
            var legacy = source(ResourceFor(gender));
            return Valid(legacy) ? legacy : null;
        }

        public ProfileAvatarPreviewStage(VisualElement fallback)
            : this(fallback, path => SelectPreviewRig(path == MaleResource ? CharacterCatalog.Male :
                path == FemaleResource ? CharacterCatalog.Female : null,
                resource => Resources.Load<GameObject>(resource)?.GetComponent<ProfileAvatarRig>())) { }

        // Injectable authored prefab source for deterministic tests; production uses fixed paths.
        public ProfileAvatarPreviewStage(VisualElement fallback, Func<string, ProfileAvatarRig> load)
        {
            this.fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
            this.load = load ?? throw new ArgumentNullException(nameof(load));
            style.flexShrink = 0f;
            style.alignSelf = Align.Center;
            Add(fallback);
            surface = new VisualElement { name = "profile-avatar-3d", focusable = true };
            Ui.Fill(surface);
            surface.style.display = DisplayStyle.None;
            surface.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            Add(surface);
            motionButton = new Button(CycleMotion) { name = "profile-avatar-motion" };
            motionButton.style.position = Position.Absolute;
            motionButton.style.bottom = 4f;
            motionButton.style.right = 4f;
            motionButton.style.display = DisplayStyle.None;
            StylePreviewButton(motionButton);
            Add(motionButton);
#if UNITY_EDITOR
            trialButton = new Button(() => { trialRequested = !trialRequested; scenarioRequested = false; Refresh(); })
                { name = "profile-road-worker-v7-demo" };
            trialButton.style.position = Position.Absolute;
            trialButton.style.top = 4f;
            trialButton.style.left = 4f;
            trialButton.style.display = DisplayStyle.None;
            StylePreviewButton(trialButton);
            Add(trialButton);
            scenarioButton = new Button(() => { scenarioRequested = !scenarioRequested; reviewRequested = ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants; trialRequested = false; Refresh(); })
                { name = "profile-scenario-v2-demo" };
            scenarioButton.style.position = Position.Absolute;
            scenarioButton.style.top = 4f;
            scenarioButton.style.right = 4f;
            scenarioButton.style.display = DisplayStyle.None;
            StylePreviewButton(scenarioButton);
            Add(scenarioButton);
            scenarioNote = new Label { name = "profile-scenario-v2-note", pickingMode = PickingMode.Ignore };
            scenarioNote.style.position = Position.Absolute;
            scenarioNote.style.left = 4f; scenarioNote.style.right = 96f; scenarioNote.style.bottom = 4f;
            scenarioNote.style.whiteSpace = WhiteSpace.Normal;
            scenarioNote.style.unityTextAlign = TextAnchor.MiddleCenter;
            scenarioNote.style.color = Color.white;
            scenarioNote.style.backgroundColor = new Color(.08f,.13f,.19f,.96f);
            scenarioNote.style.fontSize = 11f;
            scenarioNote.style.display = DisplayStyle.None;
            Add(scenarioNote);
            ScenarioControls = new VisualElement { name = "profile-scenario-local-controls" };
            ScenarioControls.style.alignSelf = Align.Stretch;
            ScenarioControls.style.marginTop = 6f;
            ScenarioControls.style.display = DisplayStyle.None;
#endif
            UpdateMotionLabel();
            RegisterCallback<AttachToPanelEvent>(_ => { attached = true; Refresh(); });
            RegisterCallback<DetachFromPanelEvent>(_ => { attached = false; Release(); });
            surface.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || !IsShowing3D) return;
                pointer = e.pointerId; lastX = e.position.x;
                surface.CapturePointer(pointer);
                e.StopPropagation();
            });
            surface.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (pointer != e.pointerId) return;
                Rotate(e.position.x - lastX);
                lastX = e.position.x;
                e.StopPropagation();
            });
            surface.RegisterCallback<PointerUpEvent>(e =>
            {
                if (pointer != e.pointerId) return;
                CancelPointer();
                e.StopPropagation();
            });
            surface.RegisterCallback<PointerCaptureOutEvent>(_ => pointer = -1);
            surface.RegisterCallback<WheelEvent>(e =>
            {
                if (!IsShowing3D) return;
                SetZoom(zoom - e.delta.y * .04f);
                e.StopPropagation();
            });
            surface.RegisterCallback<KeyDownEvent>(e =>
            {
                if (!IsShowing3D) return;
                switch (e.keyCode)
                {
                    case KeyCode.LeftArrow: Rotate(-15f); break;
                    case KeyCode.RightArrow: Rotate(15f); break;
                    case KeyCode.UpArrow: SetZoom(zoom + .1f); break;
                    case KeyCode.DownArrow: SetZoom(zoom - .1f); break;
                    case KeyCode.Home: yaw = 25f; zoom = 1f; UpdateCamera(); break;
                    default: return;
                }
                e.StopPropagation();
            });
            schedule.Execute(() =>
            {
                if (camera != null)
                {
                    if (texture == null || !texture.IsCreated()) { Release(); return; }
                    bool visible = attached && ProfileRenderVisibility.IsVisible(this);
                    camera.enabled = visible;
                    motionButton.SetEnabled(!Ui.ReducedMotion);
                    if (Ui.ReducedMotion && HasMotion && motionMode != ProfileAvatarMotionMode.Still)
                    {
                        motionMode = ProfileAvatarMotionMode.Still;
                        phase = 0f;
                        SampleMotion();
                        UpdateMotionLabel();
                    }
                    float now = Time.realtimeSinceStartup;
                    if (visible && HasMotion && motionMode != ProfileAvatarMotionMode.Still)
                    {
                        phase = Mathf.Repeat(phase + Mathf.Clamp(now - lastMotionTime, 0f, .1f) *
                            MotionRate(), 1f);
                        SampleMotion();
                    }
                    lastMotionTime = now;
                }
            }).Every(33);
        }

        public void Show(ProfileAppearance look, bool force2D = false)
        {
#if UNITY_EDITOR
            // Selecting a different actual outfit must exit the fixed-look demo.
            if (appearance?.Serialized != look?.Serialized || force2D) { trialRequested = false; scenarioRequested = false; reviewRequested = ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants; }
#endif
            appearance = look;
            debugFallback = force2D;
            Refresh();
        }

        public void SetDebugFallback(bool value)
        {
            if (debugFallback == value) return;
            debugFallback = value;
#if UNITY_EDITOR
            if (value) { trialRequested = false; scenarioRequested = false; }
#endif
            Refresh();
        }

        void Refresh()
        {
            Release();
#if UNITY_EDITOR
            trialButton.style.display = DisplayStyle.None;
            scenarioButton.style.display = DisplayStyle.None;
#endif
            if (!attached || debugFallback || appearance == null || !Application.isPlaying) return;
            string path = ResourceFor(appearance.Gender);
            if (path == null) return;
            try
            {
                ProfileAvatarRig prefab = null;
#if UNITY_EDITOR
                GameObject trialAsset = null;
                AnimationClip trialIdle = null, trialWalk = null;
                // Check local availability only while attached in Play Mode.
                var localPath = ProfileRoadWorkerTrial.AssetPath(appearance.Gender == CharacterCatalog.Female, false);
                bool localAvailable = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(localPath) != null;
                trialButton.style.display = localAvailable ? DisplayStyle.Flex : DisplayStyle.None;
                if (trialRequested && (!localAvailable ||
                    !ProfileRoadWorkerPreviewPlayer.TryLoad(appearance.Gender, out trialAsset, out trialIdle, out trialWalk, out _)))
                {
                    trialRequested = false;
                    Debug.LogWarning("Road Worker V7 demo unavailable: validate local GLB and Idle/Walk in Road Worker Trial.");
                }
                bool female = appearance.Gender == CharacterCatalog.Female;
                GameObject scenarioAsset = null;
                bool scenarioAvailable = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ProfileScenarioWardrobePreview.ExpandedPath(female)) != null;
                foreach (var candidate in ProfileScenarioWardrobePreview.CandidatePaths(female))
                    if (UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(candidate) != null)
                    { scenarioAvailable = true; break; }
                scenarioButton.style.display = scenarioAvailable ? DisplayStyle.Flex : DisplayStyle.None;
                if (scenarioRequested && reviewRequested != ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants)
                {
                    if (ProfileScenarioWardrobePreview.TryLoadExpandedReview(female, reviewRequested, out scenarioAsset, out var reviewError))
                    { scenarioExpanded = true; reviewLoaded = reviewRequested; }
                    else
                    {
                        reviewRequested = ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants;
                        Debug.LogWarning("Scenario V2 review rejected; trying original bank: " + reviewError);
                    }
                }
                if (scenarioRequested && scenarioAsset == null && !ProfileScenarioWardrobePreview.TryLoadProfile(female, out scenarioAsset, out scenarioExpanded, out var scenarioError))
                {
                    scenarioRequested = false;
                    Debug.LogWarning("Scenario V2 local demo unavailable: " + scenarioError);
                }
                UpdateTrialLabel();
                if (!trialRequested && !scenarioRequested)
#endif
                {
                    prefab = load(path);
                    if (prefab == null || !prefab.gameObject.activeSelf || !prefab.TryValidate(out _) || prefab.Gender != appearance.Gender) return;
                }
                root = new GameObject("Local profile 3D preview") { hideFlags = HideFlags.HideAndDontSave };
                root.SetActive(false);
                // Separate from the existing role-avatar stages, with a short camera frustum.
                root.transform.position = origin;
                pivot = new GameObject("Pivot");
                pivot.transform.SetParent(root.transform, false);
                ProfileAvatarRig rig = null;
                GameObject model;
                Transform framing;
#if UNITY_EDITOR
                if (scenarioRequested)
                {
                    framing = new GameObject("Local Scenario demo framing").transform;
                    framing.SetParent(pivot.transform, false);
                    model = Object.Instantiate(scenarioAsset, framing, false);
                    string key = ProfileScenarioWardrobePreview.PreferenceKey(female);
                    scenarioWear = ProfileScenarioIntake.NormalizeTrialWear((ProfileScenarioIntake.TrialWear)
                        UnityEditor.EditorPrefs.GetInt(key + ".wear", (int)ProfileScenarioIntake.DefaultTrialWear), female);
                    scenarioTint = Mathf.Clamp(UnityEditor.EditorPrefs.GetInt(key + ".tint", 0), 0, 3);
                    scenarioChoices.Clear();
                    foreach (var group in new[] { "Hair", "Beard", "Moustache" })
                        scenarioChoices[group] = ProfileScenarioIntake.NormalizeHeadVariant(group, female,
                            UnityEditor.EditorPrefs.GetString(key + ".variant." + group, ""));
                    if (!ProfileScenarioWardrobePreview.TryApply(model, female, scenarioWear, scenarioTint, out var error,
                        scenarioExpanded, scenarioChoices))
                        throw new InvalidOperationException(error);
                    scenarioModel = model;
                }
                else if (trialRequested)
                {
                    // Animation can target the imported root; framing must live outside it.
                    framing = new GameObject("Local demo framing").transform;
                    framing.SetParent(pivot.transform, false);
                    trialFraming = framing;
                    model = Object.Instantiate(trialAsset, framing, false);
                    trialPlayer = new ProfileRoadWorkerPreviewPlayer(model, trialIdle, trialWalk);
                }
                else
#endif
                {
                    rig = Object.Instantiate(prefab, pivot.transform, false);
                    if (!rig.TryApply(appearance, out _)) { Release(); return; }
                    var lod = rig.GetComponent<ProfileAvatarLod>();
                    if (lod != null && !lod.TryApply(ProfileAvatarDetail.Full, out _)) { Release(); return; }
                    model = rig.gameObject;
                    framing = rig.transform;
                }
                foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                foreach (var animator in model.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
                foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var body in model.GetComponentsInChildren<Rigidbody>(true)) { body.isKinematic = true; body.detectCollisions = false; }
                root.SetActive(true);
#if UNITY_EDITOR
                if (scenarioRequested && ProfileScenarioMotionPreferences.TryLoad(out var idle, out var walk) &&
                    !ProfileScenarioMotionPreview.TryCreate(model, idle, walk, out scenarioPlayer, out var motionError))
                    Debug.LogWarning("Scenario V2 motion unavailable; rest pose retained: " + motionError);
#endif
                var authored = rig == null ? null : rig.GetComponent<ProfileHumanoidArt>();
                if (authored != null && authored.TryValidate(out _))
                    humanoid = new ProfileHumanoidPreviewPlayer(authored);
                // Only selected renderers determine framing; hidden items do not change bounds.
                var renderers = model.GetComponentsInChildren<Renderer>(true);
                bool hasBounds = false;
                Bounds bounds = default;
                foreach (var renderer in renderers)
                {
                    if (!renderer.enabled || !IsSelected(renderer.transform, pivot.transform)) continue;
                    if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
#if UNITY_EDITOR
                if (scenarioRequested)
                {
                    if (!ProfileScenarioWardrobePreview.TryGeometryBounds(model, pivot.transform, out var geometry))
                        throw new InvalidOperationException("Scenario rest geometry unavailable.");
                    bounds = new Bounds(pivot.transform.TransformPoint(geometry.center), geometry.size);
                    hasBounds = true;
                }
                else if (trialPlayer != null && trialPlayer.TryGetGeometryBounds(pivot.transform, false, out var actual))
                {
                    // Pivot is not yet rotated/scaled. Convert the actual local
                    // geometry center to world for the existing framing calculation.
                    bounds = new Bounds(pivot.transform.TransformPoint(actual.center), actual.size);
                    hasBounds = true;
                }
#endif
                float extent = bounds.size.magnitude;
                if (!hasBounds || float.IsNaN(extent) || float.IsInfinity(extent) || extent < .001f || extent > 10000f) { Release(); return; }
                float scale = 2.12f / extent;
                Vector3 centerOffset = bounds.center - framing.position;
                framing.localScale *= scale;
                framing.position = pivot.transform.position - centerOffset * scale;
                float feet = -bounds.extents.y * scale;
                BuildPodium(feet);
#if UNITY_EDITOR
                // Top cylinder center = feet - .007; half-height = .0125.
                // Keep the platform fixed and correct the demo model, not the bones.
                trialGroundY = feet + .0055f;
                AlignTrialGround();
#endif
                texture = new RenderTexture(460, 690, 24, RenderTextureFormat.ARGB32)
                { name = "Local profile avatar", hideFlags = HideFlags.HideAndDontSave };
                if (!texture.Create()) { Release(); return; }
                var cameraObject = new GameObject("Camera");
                cameraObject.transform.SetParent(root.transform, false);
                camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.045f, .075f, .115f, 1f);
                camera.orthographic = true;
                camera.aspect = 460f / 690f;
                camera.cullingMask = 1 << Layer;
                camera.nearClipPlane = .05f;
                camera.farClipPlane = 12f;
                camera.allowHDR = false;
                camera.targetTexture = texture;
                var data = camera.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = false;
                data.renderShadows = false;
                int rendererIndex = City3DScene.FindUniversalRenderer();
                if (rendererIndex >= 0) data.SetRenderer(rendererIndex);
                AddLight(new Vector3(-2f, 3f, 3f), new Color(1f, .91f, .79f), 5.5f);
                AddLight(new Vector3(2f, 2f, -3f), new Color(.52f, .73f, 1f), 4f);
                AddLight(new Vector3(1.7f, .9f, 2.4f), new Color(.78f, .87f, 1f), 1.8f);
                UpdateCamera();
                root.SetActive(true);
                camera.enabled = true;
                surface.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(texture));
                surface.style.display = DisplayStyle.Flex;
                fallback.style.opacity = 0f;
#if UNITY_EDITOR
                if (scenarioRequested)
                {
                    bool en = LocalizationService.Language == "en";
                    scenarioNote.text = scenarioExpanded ?
                        ProfileScenarioWardrobePreview.ReviewBankLabel(reviewLoaded, en) +
                            (en ? " · not equipped" : " · не экипировка") :
                        (en ? "Local V2 demo · not equipped" : "Локальное демо V2 · не экипировка");
                    scenarioNote.style.display = DisplayStyle.Flex;
                    BuildScenarioControls();
                }
#endif
                motion = rig == null ? null : rig.GetComponent<ProfileAvatarMotion>();
                if (motion != null && !motion.IsValid()) motion = null;
                if (HasMotion)
                {
                    motionButton.style.display = DisplayStyle.Flex;
                    lastMotionTime = Time.realtimeSinceStartup;
                    UpdateMotionLabel();
                }
            }
            catch (Exception ex)
            {
                Release();
#if UNITY_EDITOR
                trialRequested = false;
                scenarioRequested = false;
                UpdateTrialLabel();
#endif
                Debug.LogWarning("Profile 3D preview fell back to 2D: " + ex.Message);
            }
        }

        bool HasMotion =>
#if UNITY_EDITOR
            trialPlayer != null || scenarioPlayer != null ||
#endif
            humanoid != null || motion != null;

        float MotionRate()
        {
#if UNITY_EDITOR
            if (scenarioPlayer != null) return scenarioPlayer.Rate(motionMode);
            if (trialPlayer != null) return trialPlayer.Rate(motionMode);
#endif
            return motionMode == ProfileAvatarMotionMode.Walk ? 1.1f : .35f;
        }

#if UNITY_EDITOR
        void BuildScenarioControls()
        {
            ScenarioControls.Clear();
            ScenarioControls.style.display = DisplayStyle.None;
            if (!scenarioRequested || !scenarioExpanded || scenarioModel == null) return;
            bool female = appearance.Gender == CharacterCatalog.Female;
            bool en = LocalizationService.Language == "en";
            ScenarioControls.style.display = DisplayStyle.Flex;
            var caption = new Label(en ? "Local V2 appearance (not inventory)" : "Локальная внешность V2 (не инвентарь)");
            caption.style.whiteSpace = WhiteSpace.Normal;
            caption.style.color = new Color(.93f,.74f,.38f);
            ScenarioControls.Add(caption);
            var report = new Label();
            report.style.whiteSpace = WhiteSpace.Normal;
            report.style.color = new Color(.93f,.74f,.38f);
            var mappedButton = new Button(() =>
            {
                try
                {
                    bool ok;
                    string error;
                    if (scenarioMapped)
                    {
                        ok = ProfileScenarioWardrobePreview.TryApplySelection(scenarioModel, female, scenarioWear,
                            scenarioTint, out error, true, scenarioChoices);
                        if (ok) scenarioMapped = false;
                    }
                    else
                    {
                        var json = UnityEditor.EditorPrefs.GetString(ProfileScenarioBindingPlan.LocalPreferenceKey, "{}");
                        var plan = JsonUtility.FromJson<ProfileScenarioBindingPlan>(json);
                        if (!ProfileScenarioCatalogLook.TryResolve(appearance, plan, out var selection, out var issues))
                        {
                            report.text = string.Join("\n", issues);
                            return;
                        }
                        ok = ProfileScenarioWardrobePreview.TryApplySelection(scenarioModel, female, selection.Wear,
                            0, out error, true, selection.Choices);
                        if (ok) scenarioMapped = true;
                    }
                    if (!ok) { report.text = error; return; }
                    BuildScenarioControls();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Catalog mapping preview failed: " + ex.Message);
                    scenarioRequested = false;
                    Refresh();
                }
            })
            {
                text = scenarioMapped ? (en ? "Return to local selection" : "Вернуться к локальной примерке") :
                    (en ? "Preview catalog mapping" : "Примерить привязки каталога")
            };
            StylePreviewButton(mappedButton);
            ScenarioControls.Add(mappedButton);
            ScenarioControls.Add(report);
            if (scenarioMapped)
            {
                report.text = en ? "Mapped catalog outfit · diagnostic only" : "Комплект каталога по схеме привязок · только диагностика";
                return;
            }
            var banks = new List<ProfileScenarioIntake.GlbTrial>(
                ProfileScenarioWardrobePreview.AvailableReviewBanks(female, path =>
                    UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path) != null));
            // An already cloned model can remain available even if its file
            // was removed; still show the true current bank.
            if (!banks.Contains(reviewLoaded)) banks.Insert(0, reviewLoaded);
            var bankLabels = banks.ConvertAll(b => ProfileScenarioWardrobePreview.ReviewBankLabel(b, en));
            var bankField = new DropdownField(en ? "Comparison model" : "Модель для сравнения",
                bankLabels, banks.IndexOf(reviewLoaded));
            bankField.tooltip = en ? "Local installed banks only. Reloads in Still pose; retains local outfit and tint." :
                "Только установленные локальные модели. Перезагрузка в статичной позе с сохранением комплекта и оттенка.";
            bankField.RegisterValueChangedCallback(change =>
            {
                int index = bankLabels.IndexOf(change.newValue);
                if (index < 0)
                {
                    bankField.SetValueWithoutNotify(change.previousValue);
                    return;
                }
                if (!ProfileScenarioWardrobePreview.TryLoadExpandedReview(female, banks[index], out _, out var error))
                {
                    bankField.SetValueWithoutNotify(change.previousValue);
                    report.text = error;
                    return;
                }
                reviewRequested = banks[index];
                Refresh();
            });
            ScenarioControls.Add(bankField);
            var bankNote = new Label(en ? "Experimental comparison only. The original model remains the default." :
                "Экспериментальная примерка. Исходная модель остаётся основной.");
            bankNote.style.whiteSpace = WhiteSpace.Normal;
            ScenarioControls.Add(bankNote);
            var kitTitle = new Label(en ? "Road Worker review kits" : "Комплекты «Дорожный строитель»");
            kitTitle.style.whiteSpace = WhiteSpace.Normal;
            ScenarioControls.Add(kitTitle);
            void KitButton(string label, ProfileScenarioIntake.RoadWorkerReview preset)
            {
                var button = new Button(() =>
                {
                    if (ApplyScenarioSelection(ProfileScenarioIntake.RoadWorkerReviewWear(preset),
                        scenarioTint, scenarioChoices)) BuildScenarioControls();
                }) { text = label };
                StylePreviewButton(button);
                ScenarioControls.Add(button);
            }
            KitButton(en ? "Hair + glasses (review)" : "Причёска + очки (проверка)", ProfileScenarioIntake.RoadWorkerReview.HairAndGlasses);
            KitButton(en ? "Starter kit" : "Стартовый комплект", ProfileScenarioIntake.RoadWorkerReview.Starter);
            KitButton(en ? "Kit + gloves (review)" : "Комплект + перчатки (проверка)", ProfileScenarioIntake.RoadWorkerReview.Gloves);
            KitButton(en ? "Vest + gloves (review)" : "Жилет + перчатки (проверка)", ProfileScenarioIntake.RoadWorkerReview.Vest);
            var kitNote = new Label(en ?
                "Local try-on only. Gloves and vest still require fit review; vest hides the jacket." :
                "Только примерка. Перчатки и жилет требуют проверки посадки; жилет скрывает куртку.");
            kitNote.style.whiteSpace = WhiteSpace.Normal;
            ScenarioControls.Add(kitNote);
            if (female)
            {
                foreach (string hair in new[] { "FH02", "FH04" })
                {
                    string selectedHair = hair;
                    var presetButton = new Button(() =>
                    {
                        if (!ProfileScenarioIntake.TryHairMotionReviewWear(female, selectedHair, out var wear)) return;
                        var choices = new Dictionary<string,string>(scenarioChoices, StringComparer.Ordinal);
                        choices["Hair"] = selectedHair;
                        if (ApplyScenarioSelection(wear, 0, choices)) BuildScenarioControls();
                    }) { text = selectedHair == "FH02" ?
                        (en ? "FH02 / jacket review" : "FH02 / проверка куртки") :
                        (en ? "FH04 / vest review" : "FH04 / проверка жилета") };
                    StylePreviewButton(presetButton);
                    ScenarioControls.Add(presetButton);
                }
            }
            // Report coverage from the same pure visibility policy used by the
            // actual selection, not from stale requested flags in UI controls.
            var visible = ProfileScenarioIntake.VisibleTrialWear(scenarioWear, female);
            if ((scenarioWear & ~visible & (ProfileScenarioIntake.TrialWear.Hair | ProfileScenarioIntake.TrialWear.Jacket)) != 0)
            {
                var covered = new Label(en ?
                    "Covered items stay selected: helmet hides hair; vest hides jacket." :
                    "Скрытые предметы остаются выбранными: каска скрывает волосы, жилет — куртку.");
                covered.style.whiteSpace = WhiteSpace.Normal;
                ScenarioControls.Add(covered);
            }
            foreach (var group in new[] { "Hair", "Beard", "Moustache" })
            {
                var ids = ProfileScenarioIntake.HeadVariantIds(group, female);
                if (ids.Length == 0) continue;
                string groupKey = group;
                var flag = ProfileScenarioIntake.TrialWearForGroup(group);
                var options = new List<string> { en ? "None" : "Нет" };
                options.AddRange(ids);
                string selected = ProfileScenarioIntake.NormalizeHeadVariant(group, female, scenarioChoices[group]);
                int index = (scenarioWear & flag) != 0 ? options.IndexOf(selected) : 0;
                string label = en ? group : group == "Hair" ? "Причёска" : group == "Beard" ? "Борода" : "Усы";
                var field = new DropdownField(label, options, Mathf.Max(0,index));
                field.tooltip = en ? "Local preview only; not a purchased catalog item." : "Только локальная примерка, не покупка.";
                field.RegisterValueChangedCallback(e =>
                {
                    if (scenarioModel == null || !scenarioExpanded) return;
                    var choices = new Dictionary<string,string>(scenarioChoices, StringComparer.Ordinal);
                    var next = scenarioWear;
                    if (e.newValue == options[0]) next &= ~flag;
                    else if (options.Contains(e.newValue)) { next |= flag; choices[groupKey] = e.newValue; }
                    else { field.SetValueWithoutNotify(e.previousValue); return; }
                    if (!ApplyScenarioSelection(next, scenarioTint, choices))
                        field.SetValueWithoutNotify(e.previousValue);
                    else BuildScenarioControls();
                });
                ScenarioControls.Add(field);
            }
            var helmet = new Toggle(en ? "Hardhat (hides hair)" : "Каска (скрывает волосы)")
            { value = (scenarioWear & ProfileScenarioIntake.TrialWear.Hardhat) != 0 };
            helmet.RegisterValueChangedCallback(e =>
            {
                var next = e.newValue ? scenarioWear | ProfileScenarioIntake.TrialWear.Hardhat :
                    scenarioWear & ~ProfileScenarioIntake.TrialWear.Hardhat;
                if (!ApplyScenarioSelection(next, scenarioTint, scenarioChoices))
                    helmet.SetValueWithoutNotify(e.previousValue);
                else BuildScenarioControls();
            });
            ScenarioControls.Add(helmet);
            void WearToggle(string label, ProfileScenarioIntake.TrialWear flag)
            {
                var toggle = new Toggle(label) { value = (scenarioWear & flag) != 0 };
                toggle.RegisterValueChangedCallback(e =>
                {
                    var next = e.newValue ? scenarioWear | flag : scenarioWear & ~flag;
                    if (!ApplyScenarioSelection(next, scenarioTint, scenarioChoices))
                        toggle.SetValueWithoutNotify(e.previousValue);
                    else BuildScenarioControls();
                });
                ScenarioControls.Add(toggle);
            }
            WearToggle(en ? "Jacket" : "Куртка", ProfileScenarioIntake.TrialWear.Jacket);
            WearToggle(en ? "Trousers" : "Брюки", ProfileScenarioIntake.TrialWear.Trousers);
            WearToggle(en ? "Boots" : "Ботинки", ProfileScenarioIntake.TrialWear.Boots);
            WearToggle(en ? "Safety glasses" : "Защитные очки", ProfileScenarioIntake.TrialWear.Glasses);
            WearToggle(en ? "Gloves (review)" : "Перчатки (проверка)", ProfileScenarioIntake.TrialWear.Gloves);
            WearToggle(en ? "Vest (hides jacket; review)" : "Жилет (скрывает куртку; проверка)", ProfileScenarioIntake.TrialWear.Vest);
            var tints = new List<string>(en ? new[] { "Original", "Dark", "Warm brown", "Cool brown" } :
                new[] { "Исходный", "Тёмный", "Тёплый каштан", "Холодный каштан" });
            var tint = new DropdownField(en ? "Hair tint" : "Оттенок волос", tints, scenarioTint);
            tint.RegisterValueChangedCallback(e =>
            {
                int next = tints.IndexOf(e.newValue);
                if (next < 0 || !ApplyScenarioSelection(scenarioWear, next, scenarioChoices))
                    tint.SetValueWithoutNotify(e.previousValue);
            });
            ScenarioControls.Add(tint);
        }

        bool ApplyScenarioSelection(ProfileScenarioIntake.TrialWear wear, int tint, Dictionary<string,string> choices)
        {
            if (!scenarioRequested || !scenarioExpanded || scenarioModel == null || appearance == null) return false;
            bool female = appearance.Gender == CharacterCatalog.Female;
            try
            {
                if (!ProfileScenarioWardrobePreview.TryApplySelection(scenarioModel, female, wear, tint,
                    out var error, true, choices))
                {
                    Debug.LogWarning("Scenario V2 selection rejected: " + error);
                    return false;
                }
                scenarioWear = ProfileScenarioIntake.NormalizeTrialWear(wear, female);
                scenarioTint = tint;
                scenarioChoices = new Dictionary<string,string>(choices, StringComparer.Ordinal);
                string key = ProfileScenarioWardrobePreview.PreferenceKey(female);
                UnityEditor.EditorPrefs.SetInt(key + ".wear", (int)scenarioWear);
                UnityEditor.EditorPrefs.SetInt(key + ".tint", tint);
                foreach (var choice in scenarioChoices)
                    if (!string.IsNullOrEmpty(choice.Value))
                        UnityEditor.EditorPrefs.SetString(key + ".variant." + choice.Key, choice.Value);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Scenario V2 selection failed; restoring regular preview: " + ex.Message);
                scenarioRequested = false;
                Refresh();
                return false;
            }
        }

        void UpdateTrialLabel()
        {
            bool en = LocalizationService.Language == "en";
            trialButton.text = trialRequested ? (en ? "Exit demo" : "Выйти из демо") :
                (en ? "Worker demo" : "Демо рабочего");
            trialButton.tooltip = en ? "Editor only. Fixed outfit, not equipped or purchased." :
                "Только редактор. Фиксированный комплект, не покупка и не примерка.";
            scenarioButton.text = scenarioRequested ? (en ? "Exit V2 demo" : "Выйти из V2") : "Scenario V2";
            scenarioButton.tooltip = en ? "Editor only. Local wardrobe and optional review motions, not equipped or purchased." :
                "Только редактор. Локальный комплект и проверочные анимации, не покупка и не примерка.";
            if (scenarioRequested) trialButton.style.display = DisplayStyle.None;
            if (trialRequested) scenarioButton.style.display = DisplayStyle.None;
        }
#endif

#if UNITY_EDITOR
        void AlignTrialGround()
        {
            if (trialPlayer == null || trialFraming == null || pivot == null ||
                !trialPlayer.TryGetGeometryBounds(pivot.transform, true, out var geometry)) return;
            var position = trialFraming.localPosition;
            position.y += trialGroundY - geometry.min.y;
            trialFraming.localPosition = position;
        }
#endif

        static void StylePreviewButton(Button button)
        {
            button.style.color = new Color(.95f, .96f, .98f);
            button.style.backgroundColor = new Color(.08f, .13f, .19f, .96f);
            button.style.fontSize = 12f;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.style.minHeight = 24f;
            button.style.paddingLeft = button.style.paddingRight = 8f;
            button.style.paddingTop = button.style.paddingBottom = 3f;
            Ui.Radius(button, 5f);
            Ui.Border(button, 1f, new Color(.58f, .65f, .74f, .8f));
        }

        void SampleMotion()
        {
#if UNITY_EDITOR
            if (scenarioPlayer != null)
            {
                try { scenarioPlayer.Sample(motionMode, phase); }
                catch (Exception ex)
                {
                    scenarioPlayer.Dispose(); scenarioPlayer = null;
                    motionMode = ProfileAvatarMotionMode.Still; phase = 0f;
                    motionButton.style.display = DisplayStyle.None;
                    Debug.LogWarning("Scenario V2 motion stopped; rest pose restored: " + ex.Message);
                }
                return;
            }
            if (trialPlayer != null)
            {
                trialPlayer.Sample(motionMode, phase);
                AlignTrialGround();
                return;
            }
#endif
            if (humanoid != null) humanoid.Sample(motionMode,phase);
            else motion?.SampleValidated(motionMode,phase);
        }

        void CycleMotion()
        {
            if (!HasMotion || Ui.ReducedMotion) return;
            motionMode = motionMode == ProfileAvatarMotionMode.Still ? ProfileAvatarMotionMode.Idle :
                motionMode == ProfileAvatarMotionMode.Idle ? ProfileAvatarMotionMode.Walk : ProfileAvatarMotionMode.Still;
            phase = 0f;
            lastMotionTime = Time.realtimeSinceStartup;
            SampleMotion();
            UpdateMotionLabel();
        }

        void UpdateMotionLabel()
        {
            bool en = LocalizationService.Language == "en";
            motionButton.text = motionMode == ProfileAvatarMotionMode.Idle ? (en ? "Idle" : "Ожидание") :
                motionMode == ProfileAvatarMotionMode.Walk ? (en ? "Walk" : "Ходьба") : (en ? "Still" : "Статично");
            motionButton.tooltip = en ? "Change preview motion" : "Сменить анимацию предпросмотра";
        }

        static bool IsSelected(Transform child, Transform stop)
        {
            for (var t = child; t != null && t != stop; t = t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }

        void BuildPodium(float feet)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null || !shader.isSupported) return;
            void Disc(string name, float y, float diameter, float height, Color color)
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                obj.name = name;
                obj.layer = Layer;
                obj.transform.SetParent(root.transform, false);
                obj.transform.localPosition = new Vector3(0f, y, 0f);
                obj.transform.localScale = new Vector3(diameter, height * .5f, diameter);
                var collider = obj.GetComponent<Collider>();
                if (collider != null) { collider.enabled = false; DestroyOwned(collider); }
                var material = new Material(shader) { color = color, hideFlags = HideFlags.HideAndDontSave };
                stageMaterials.Add(material);
                if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .32f);
                var renderer = obj.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            Disc("Exhibition base", feet - .105f, 1.24f, .17f, new Color(.09f,.14f,.20f));
            Disc("Amber trim", feet - .025f, 1.25f, .028f, new Color(.93f,.57f,.18f));
            Disc("Exhibition top", feet - .007f, 1.19f, .025f, new Color(.19f,.26f,.33f));
        }

        void AddLight(Vector3 position, Color color, float intensity)
        {
            var obj = new GameObject("Preview light");
            obj.transform.SetParent(root.transform, false);
            obj.transform.localPosition = position;
            var light = obj.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 8f;
            light.cullingMask = 1 << Layer;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }

        // Explicit controls for wardrobe UI (keyboard/pointer drag remain supported).
        // Do not advertise 360-degree control when only the 2D fallback is present.
        public void RotateView(float degrees)
        {
            if (IsShowing3D) Rotate(degrees);
        }

        public void ZoomView(float delta)
        {
            if (IsShowing3D) SetZoom(zoom + delta);
        }

        // Absolute model rotation, not a claim about an imported model's forward axis.
        public void SetViewAngle(float degrees)
        {
            if (IsShowing3D && TryNormalizeViewAngle(degrees, out var angle))
            {
                yaw = angle;
                UpdateCamera();
            }
        }

        public static bool TryNormalizeViewAngle(float degrees, out float angle)
        {
            angle = 0f;
            if (float.IsNaN(degrees) || float.IsInfinity(degrees)) return false;
            angle = degrees % 360f;
            if (angle < 0f) angle += 360f;
            if (angle >= 360f) angle = 0f;
            return true;
        }

        public void ResetView()
        {
            yaw = 25f; zoom = 1f; UpdateCamera();
        }

        void Rotate(float delta)
        {
            if (!TryNormalizeViewAngle(delta, out var angle) ||
                !TryNormalizeViewAngle(yaw + angle, out var next)) return;
            yaw = next;
            UpdateCamera();
        }

        void SetZoom(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return;
            zoom = Mathf.Clamp(value, .75f, 1.5f);
            UpdateCamera();
        }

        void UpdateCamera()
        {
            if (pivot == null || camera == null) return;
            pivot.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            camera.transform.localPosition = new Vector3(0f, .39f, 4f);
            camera.transform.LookAt(pivot.transform.position - Vector3.up * .09f);
            camera.orthographicSize = 1.43f / zoom;
        }

        void CancelPointer()
        {
            int captured = pointer;
            pointer = -1;
            if (captured >= 0 && surface.HasPointerCapture(captured)) surface.ReleasePointer(captured);
        }

        public void Release()
        {
            CancelPointer();
            humanoid?.Dispose();
            humanoid = null;
#if UNITY_EDITOR
            scenarioPlayer?.Dispose();
            scenarioPlayer = null;
            trialPlayer?.Dispose();
            trialPlayer = null;
            trialFraming = null;
            scenarioNote.style.display = DisplayStyle.None;
            ScenarioControls.Clear();
            ScenarioControls.style.display = DisplayStyle.None;
            scenarioModel = null;
            scenarioExpanded = false;
            reviewLoaded = ProfileScenarioIntake.GlbTrial.WardrobeHeadVariants;
            scenarioMapped = false;
            scenarioChoices.Clear();
#endif
            motion = null;
            motionMode = ProfileAvatarMotionMode.Still;
            phase = 0f;
            motionButton.style.display = DisplayStyle.None;
            surface.style.backgroundImage = StyleKeyword.None;
            surface.style.display = DisplayStyle.None;
            fallback.style.opacity = 1f;
            if (camera != null) { camera.enabled = false; camera.targetTexture = null; }
            if (root != null) { root.SetActive(false); DestroyOwned(root); }
            if (texture != null) { texture.Release(); DestroyOwned(texture); }
            foreach (var material in stageMaterials) if (material != null) DestroyOwned(material);
            stageMaterials.Clear();
            camera = null; root = null; pivot = null; texture = null;
        }

        static void DestroyOwned(Object obj)
        {
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
