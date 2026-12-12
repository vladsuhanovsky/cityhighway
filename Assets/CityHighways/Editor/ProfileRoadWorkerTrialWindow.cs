using System;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CityHighways.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>Local, opt-in, Editor-only test bench. Never installs the fixed outfit
/// in Resources or alters live profile, ownership, saves, or active game scenes.</summary>
public sealed class ProfileRoadWorkerTrialWindow : EditorWindow
{
    bool female, fbx, playing, loaded;
    int assetSet, selectedModule, selectedHair;
    bool hairHelmet, maskFeet, reducedBeard, faceTrial;
    bool IsFaceTrial => assetSet == 4 && !female && faceTrial;
    ProfileScenarioIntake.TrialWear wardrobeWear;
    int wardrobeTint;
    bool IsAccessoryRebuild => assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeAccessoryRebuildStatic;
    bool IsStaticOnly => assetSet >= 5 && ProfileScenarioIntake.IsStaticOnlyTrial((ProfileScenarioIntake.GlbTrial)(assetSet - 5));
    bool IsHeadVariants => assetSet >= 5 && ProfileScenarioIntake.HasExpandedHeadVariants((ProfileScenarioIntake.GlbTrial)(assetSet - 5));
    readonly Dictionary<string,string> headChoices = new Dictionary<string,string>(StringComparer.Ordinal);
    bool wardrobeReady;
    const int WardrobeSet = 14;
    bool IsWardrobeSet => assetSet >= 5 && ProfileScenarioIntake.IsWardrobeTrial((ProfileScenarioIntake.GlbTrial)(assetSet - 5));
    float relativeScreenHeight = .15f;
    string budgetReport = "";
    Renderer[] feetCoverage = Array.Empty<Renderer>(), leftBoot = Array.Empty<Renderer>(), rightBoot = Array.Empty<Renderer>();
    string[] moduleNames = Array.Empty<string>();
    Renderer[][] moduleRenderers = Array.Empty<Renderer[]>();
    float phase, yaw = 180f, zoom = 1f;
    bool focusHead;
    Material lensPreviewMaterial;
    readonly Dictionary<Renderer, Material[]> originalLensMaterials = new Dictionary<Renderer, Material[]>();
    double lastTick;
    int selectedClip;
    string status = "";
    string motionAuditCsv = "", motionAuditSummary = "";
    string crossingCsv = "", crossingSummary = "";
    string interfaceCsv = "", headCsv = "";
    ProfileRoadWorkerTrial.Inspection inspection;
    AnimationClip[] clips = Array.Empty<AnimationClip>(), embeddedClips = Array.Empty<AnimationClip>();
    AnimationClip externalIdle, externalWalk, externalRun;
    Avatar temporaryAvatar;
    float playbackRate = 1f;
    bool repeatMotion = true, lockPreviewRoot = true, applyFootIK;
    Vector3 initialRootPosition;
    Quaternion initialRootRotation;
    Vector2 previewScroll;
    PreviewRenderUtility preview;
    GameObject instance;
    Animator animator;
    Transform[] nodes;
    Vector3[] positions, scales;
    Quaternion[] rotations;
    Bounds bounds;
    PlayableGraph graph;
    AnimationClipPlayable clipPlayable;
    AnimationClip graphClip;

    [MenuItem("City Highways/Profile/Road Worker V4 Trial")]
    static void Open() => GetWindow<ProfileRoadWorkerTrialWindow>("Road Worker V4");

    [MenuItem("City Highways/Profile/Scenario V2 Trial")]
    static void OpenScenario()
    {
        var window = GetWindow<ProfileRoadWorkerTrialWindow>("Road Worker V4");
        window.Release(); window.assetSet = 8; window.fbx = false;
        window.Load(ProfileScenarioIntake.GlbTrialPath(window.female, ProfileScenarioIntake.GlbTrial.Trousers));
    }

    [MenuItem("City Highways/Profile/Scenario V2 Modular Wardrobe")]
    static void OpenWardrobe()
    {
        var window = GetWindow<ProfileRoadWorkerTrialWindow>("Scenario V2 Wardrobe");
        window.Release(); window.assetSet = WardrobeSet; window.fbx = false;
        window.Load(ProfileScenarioIntake.GlbTrialPath(window.female, ProfileScenarioIntake.GlbTrial.Wardrobe));
    }

    void OnDisable() => Release();

    void Update()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            if (loaded) Release();
            return;
        }
        if (!loaded || !playing || selectedClip == 0) return;
        double now = EditorApplication.timeSinceStartup;
        if (now - lastTick < 1d / 30d) return;
        float dt = Mathf.Clamp((float)(now - lastTick), 0f, .1f);
        lastTick = now;
        phase = ProfileScenarioIntake.AdvancePreviewPhase(phase, dt * playbackRate / clips[selectedClip - 1].length, repeatMotion, out bool finished);
        if (finished) playing = false;
        Repaint();
    }

    void OnGUI()
    {
        using (var scroll = new EditorGUILayout.ScrollViewScope(previewScroll))
        {
            previewScroll = scroll.scrollPosition;
            DrawContents();
        }
    }

    void DrawContents()
    {
        EditorGUILayout.HelpBox("Local art trial only. Scenario V2 previews fitted head accessories and experimental skinned workwear; no production wardrobe or animation acceptance.", MessageType.Info);
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorGUILayout.HelpBox("Exit Play Mode to use this Editor-only preview.", MessageType.Warning);
            return;
        }
        EditorGUI.BeginChangeCheck();
        assetSet = EditorGUILayout.Popup("Asset set", assetSet, new[] {"V8 / original path", "V9 Workwear", "V9 Restored base", "V11 Hair trial", "V13 Auto hair", "Scenario V2 / Base", "Scenario V2 / Hair & facial hair", "Scenario V2 / Hardhat", "Scenario V2 / Trousers (skinned)", "Scenario V2 / Jacket + trousers (skinned)", "Scenario V2 / Workwear + boots", "Scenario V2 / Gloves diagnostic", "Scenario V2 / Vest diagnostic", "Scenario V2 / Safety glasses", "Scenario V2 / Modular wardrobe (2K)", "Scenario V2 / Modular wardrobe Lite (1K)", "Scenario V2 / Wardrobe LOD1 diagnostic", "Scenario V2 / Wardrobe LOD2 diagnostic", "Scenario V2 / Wardrobe fit review (2K)", "Scenario V2 / Wardrobe fit review (1K)", "Scenario V2 / PPE fit review (1K)", "Scenario V2 / Vest fit review (1K)", "Scenario V2 / Head variants (1K)", "Scenario V2 / Glove fit review (1K)", "Scenario V2 / Vest refinement (1K)", "Scenario V2 / Head fit review (1K)", "Scenario V2 / Hair fit review (1K)", "Scenario V2 / Head detail review (1K)", "Scenario V2 / Skin index review (1K)", "Scenario V2 / Hair motion candidate (1K)", "Scenario V2 / Workwear motion candidate (REJECTED)", "Scenario V2 / Vest rebuild (STATIC ONLY)", "Scenario V2 / Accessory rebuild (STATIC ONLY)"});
        female = EditorGUILayout.Popup("Character", female ? 1 : 0, assetSet >= 5 ? new[] {"M03-3", "F01-B3 v2"} : new[] {"M02", "F01"}) == 1;
        if (assetSet == 4 && !female) faceTrial = EditorGUILayout.Toggle("V14 face trial", faceTrial);
        if (assetSet == 0)
            fbx = EditorGUILayout.Popup("Format", fbx ? 1 : 0, new[] {"GLB (direct)", "FBX (Humanoid trial)"}) == 1;
        else fbx = false;
        if (EditorGUI.EndChangeCheck()) { Release(); status = ""; }
        string path = assetSet >= 5 ? ProfileScenarioIntake.GlbTrialPath(female, (ProfileScenarioIntake.GlbTrial)(assetSet - 5)) :
            assetSet == 0 ? ProfileRoadWorkerTrial.AssetPath(female, fbx) :
            IsFaceTrial ? ProfileHairTrial.FaceAssetPath :
            assetSet == 4 ? ProfileHairTrial.AutoAssetPath(female) :
            assetSet == 3 ? ProfileHairTrial.AssetPath(female) :
            ProfileRoadWorkerTrial.ModularAssetPath(female, assetSet == 2);
        EditorGUILayout.LabelField("Local asset", EditorStyles.boldLabel);
        EditorGUILayout.SelectableLabel(path, EditorStyles.wordWrappedLabel, GUILayout.Height(35));
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Load / Reload")) Load(path);
            if (GUILayout.Button("Release")) { Release(); status = ""; }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Choose local file...")) ChooseFile(path);
            if (GUILayout.Button("Reimport")) Reimport(path);
        }
        if (GUILayout.Button("Show asset in Project"))
        {
            var obj = AssetDatabase.LoadMainAssetAtPath(path);
            if (obj != null) { Selection.activeObject = obj; EditorGUIUtility.PingObject(obj); }
            else status = "Asset not present in the Unity Asset Database. Choose a file or Reimport.";
        }
        if (fbx && GUILayout.Button("Configure local FBX as Humanoid")) ConfigureFbx(path);
        if (!string.IsNullOrEmpty(status))
            EditorGUILayout.HelpBox(status, loaded ? MessageType.Warning : MessageType.Info);
        if (!loaded) return;
        EditorGUILayout.LabelField($"Skins: {inspection.Skins}  |  bones: {inspection.Bones}  |  triangles: {inspection.Triangles:N0}");
        EditorGUILayout.LabelField("Valid Humanoid Avatar: " + (inspection.ValidHumanoid ? "yes" : "no / not verified"));
        if (IsStaticOnly)
            EditorGUILayout.HelpBox("Static review only. The rebuilt vest has temporary rigid Chest weights. Motion playback, profile motion saving and motion batches are unavailable.", MessageType.Warning);
        if (assetSet >= 5 && !IsStaticOnly)
        {
            EditorGUILayout.LabelField("External Humanoid motions (local preview)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Slots are labels only: a Turn, Jump or Sprint is not an Idle or Walk. Compare with straight Idle / Walk / Run first; root-motion clips are previewed in place.", MessageType.Info);
            externalIdle = (AnimationClip)EditorGUILayout.ObjectField("Idle", externalIdle, typeof(AnimationClip), false);
            externalWalk = (AnimationClip)EditorGUILayout.ObjectField("Walk", externalWalk, typeof(AnimationClip), false);
            externalRun = (AnimationClip)EditorGUILayout.ObjectField("Run", externalRun, typeof(AnimationClip), false);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Apply external clips")) ApplyExternalClips();
                if (GUILayout.Button("Clear external clips")) ClearExternalClips();
            }
            EditorGUILayout.HelpBox("Profile demo uses explicitly selected looping Idle and Walk, shared across both bodies. Save only after reviewing both motions. Run remains in the trial window.", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Load saved Idle / Walk")) LoadSavedProfilePair();
                if (GUILayout.Button("Save Idle / Walk for profile demo"))
                    status = ProfileScenarioMotionPreferences.TrySave(externalIdle, externalWalk, out var error) ?
                        "Local profile demo motions saved." : error;
                if (GUILayout.Button("Clear profile demo motions"))
                { ProfileScenarioMotionPreferences.Clear(); status = "Local profile demo returns to rest pose."; }
            }
        }
        var labels = new[] {"Rest pose"}.Concat(clips.Select(c => c.name +
            (c.humanMotion ? " [Humanoid]" : c.legacy ? " [Legacy]" : " [Generic]"))).ToArray();
        int next = EditorGUILayout.Popup("Animation", selectedClip, labels);
        if (next != selectedClip)
        {
            StopGraph(); selectedClip = next; phase = 0f; playing = false;
            ClearPoseAudits();
            if (assetSet >= 5 && next > 0) repeatMotion = AnimationUtility.GetAnimationClipSettings(clips[next - 1]).loopTime;
        }
        using (new EditorGUI.DisabledScope(selectedClip == 0))
        {
            if (assetSet >= 5)
            {
                repeatMotion = EditorGUILayout.Toggle("Repeat clip", repeatMotion);
                bool rootLock = EditorGUILayout.Toggle("Lock preview root (in-place)", lockPreviewRoot);
                bool footIK = EditorGUILayout.Toggle("Foot IK (diagnostic)", applyFootIK);
                if (rootLock != lockPreviewRoot || footIK != applyFootIK)
                {
                    lockPreviewRoot = rootLock; applyFootIK = footIK;
                    StopGraph(); ResetPose(); ClearPoseAudits();
                }
            }
            bool play = GUILayout.Toggle(playing, assetSet >= 5 && !repeatMotion ? "Play once" : "Play loop", "Button");
            if (play != playing)
            {
                if (play && phase >= 1f) { phase = 0f; StopGraph(); }
                playing = play; lastTick = EditorApplication.timeSinceStartup;
            }
            EditorGUI.BeginChangeCheck();
            phase = EditorGUILayout.Slider("Normalized time", phase, 0f, 1f);
            if (EditorGUI.EndChangeCheck()) playing = false;
            playbackRate = EditorGUILayout.Slider("Playback speed", playbackRate, .25f, 2f);
        }
        if (assetSet >= 3 && assetSet < 5)
        {
            var ids = ProfileHairTrial.ItemIds(female);
            var names = ids.Select(id => CharacterCatalog.Item(id)?.DisplayName ?? id).ToArray();
            int requested = EditorGUILayout.Popup("Hairstyle", selectedHair, names);
            bool helmet = EditorGUILayout.Toggle(assetSet >= 4 ? "Hardhat (auto fit)" : "Show hardhat (fit test)", hairHelmet);
            bool face = IsFaceTrial && EditorGUILayout.Popup("Beard", reducedBeard ? 1 : 0,
                new[] {"Original", "Reduced (prototype)"}) == 1;
            if (requested != selectedHair || helmet != hairHelmet || face != reducedBeard)
            {
                string error;
                bool ok = IsFaceTrial
                    ? ProfileHairTrial.TrySelectFaceWithHat(instance, ids[requested], helmet, face, out error)
                    : assetSet == 4
                        ? ProfileHairTrial.TrySelectWithHat(instance, female, ids[requested], helmet, out error)
                        : ProfileHairTrial.TrySelect(instance, female, ids[requested], out error);
                if (ok)
                {
                    selectedHair = requested; hairHelmet = helmet; reducedBeard = face;
                    if (assetSet == 3) ProfileHairTrial.SetHardhatVisible(instance, female, helmet);
                }
                else status = error;
            }
            if (assetSet >= 4)
                EditorGUILayout.LabelField("Active mesh", hairHelmet ? "Hardhat fitted" : "Normal");
        }
        if (assetSet >= 5 && !IsStaticOnly)
        {
            EditorGUILayout.LabelField("Motion diagnostics", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Samples 17 poses, including the endpoints. Checks mapped limb and finger lengths and visible skinned mesh edge deformation. Flags are diagnostic, not collision or fit approval.", MessageType.Info);
            using (new EditorGUI.DisabledScope(selectedClip == 0 || !clips[selectedClip - 1].humanMotion || !inspection.ValidHumanoid))
            {
                if (GUILayout.Button("Audit selected motion (17 poses)")) AuditSelectedMotion();
            }
            if (!string.IsNullOrEmpty(motionAuditSummary))
            {
                EditorGUILayout.HelpBox(motionAuditSummary, MessageType.Info);
                if (!string.IsNullOrEmpty(motionAuditCsv) && GUILayout.Button("Copy last audit CSV"))
                    EditorGUIUtility.systemCopyBuffer = motionAuditCsv;
            }
        }
        if (IsWardrobeSet && wardrobeReady) DrawWardrobeControls();
        if ((assetSet == 1 || assetSet == 2 || (assetSet >= 8 && !IsWardrobeSet)) && moduleNames.Length != 0)
        {
            selectedModule = EditorGUILayout.Popup("Modules", selectedModule, moduleNames);
            using (new EditorGUILayout.HorizontalScope())
            {
                var chosen = moduleRenderers[selectedModule];
                bool visible = chosen.All(r => r.enabled);
                if (GUILayout.Button(visible ? "Hide selected" : "Show selected"))
                {
                    foreach (var r in chosen) r.enabled = !visible;
                    ClearPoseAudits();
                }
                if (GUILayout.Button("Isolate"))
                {
                    for (int i = 0; i < moduleRenderers.Length; i++)
                        foreach (var r in moduleRenderers[i]) r.enabled = i == selectedModule;
                    ClearPoseAudits();
                }
                if (GUILayout.Button("Show all"))
                {
                    foreach (var group in moduleRenderers)
                        foreach (var r in group) r.enabled = true;
                    ClearPoseAudits();
                }
            }
        }
        if ((assetSet == 10 || IsWardrobeSet) && feetCoverage.Length != 0)
        {
            bool nextMask = EditorGUILayout.Toggle("Mask feet under both boots", maskFeet);
            if (nextMask != maskFeet)
            {
                maskFeet = nextMask;
                budgetReport = "";
                motionAuditSummary = ""; motionAuditCsv = ""; crossingSummary = ""; crossingCsv = ""; interfaceCsv = ""; headCsv = "";
            }
            ApplyFeetCoverage();
        }
        if (assetSet >= 8)
        {
            EditorGUILayout.LabelField("Clothing and head surface crossings", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Visible skinned clothing and head accessories versus visible body, including hair/beard against jacket/vest. Counts both directions per visible renderer pair. Head CSV includes root-local affected triangle centroid bounds. Checks rest and 9 animated poses for a Humanoid clip. Does not detect full containment or coplanar contact.", MessageType.Info);
            using (new EditorGUI.DisabledScope(selectedClip != 0 &&
                (!inspection.ValidHumanoid || !clips[selectedClip - 1].humanMotion)))
            {
                if (GUILayout.Button("Audit clothing crossings")) AuditClothingCrossings();
            }
            if (!string.IsNullOrEmpty(crossingSummary))
            {
                EditorGUILayout.HelpBox(crossingSummary, MessageType.Info);
                if (!string.IsNullOrEmpty(crossingCsv) && GUILayout.Button("Copy crossing audit CSV"))
                    EditorGUIUtility.systemCopyBuffer = crossingCsv;
                if (!string.IsNullOrEmpty(interfaceCsv) && GUILayout.Button("Copy clothing interface CSV"))
                    EditorGUIUtility.systemCopyBuffer = interfaceCsv;
                if (!string.IsNullOrEmpty(headCsv) && GUILayout.Button("Copy head accessory CSV"))
                    EditorGUIUtility.systemCopyBuffer = headCsv;
            }
        }
        if (IsWardrobeSet && wardrobeReady)
        {
            EditorGUILayout.LabelField("Geometry and texture budget", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Loaded quality", ProfileScenarioIntake.WardrobeTrialLabel((ProfileScenarioIntake.GlbTrial)(assetSet - 5)));
            relativeScreenHeight = EditorGUILayout.Slider("City screen height (trial)", relativeScreenHeight, .01f, .5f);
            var recommended = ProfileScenarioIntake.RecommendWardrobeTrial(relativeScreenHeight);
            EditorGUILayout.LabelField("Suggested comparison", ProfileScenarioIntake.WardrobeTrialLabel(recommended));
            EditorGUILayout.HelpBox("Manual LOD comparison only. Screen height bands are provisional; no automatic LODGroup. Reduced geometry may distort texture patterns and skinning.", MessageType.Info);
            if (GUILayout.Button("Measure current outfit")) MeasureBudget();
            if (!string.IsNullOrEmpty(budgetReport))
            {
                EditorGUILayout.HelpBox(budgetReport, MessageType.Info);
                if (GUILayout.Button("Copy budget report")) EditorGUIUtility.systemCopyBuffer = budgetReport;
            }
            if (IsHeadVariants)
            {
                EditorGUILayout.LabelField("Combined outfit review", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("Save the current diagnostics together with the exact selected kit and clip. An absent report remains absent; this is not visual approval.", MessageType.Info);
                using (new EditorGUI.DisabledScope(selectedClip != 0 &&
                    (!inspection.ValidHumanoid || !clips[selectedClip - 1].humanMotion)))
                    if (GUILayout.Button("Run outfit review checks"))
                    {
                        ClearPoseAudits();
                        budgetReport = "";
                        if (selectedClip != 0) AuditSelectedMotion();
                        if (selectedClip == 0 || !string.IsNullOrEmpty(motionAuditCsv))
                        {
                            AuditClothingCrossings();
                            if (HasCrossingReport()) MeasureBudget();
                        }
                    }
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(crossingCsv) && string.IsNullOrEmpty(headCsv) &&
                    string.IsNullOrEmpty(motionAuditCsv) && string.IsNullOrEmpty(budgetReport)))
                    if (GUILayout.Button("Export outfit review JSON...")) ExportOutfitReview();
                if (!IsStaticOnly)
                {
                    EditorGUILayout.HelpBox("Apply distinct imported Humanoid clips first. Idle / Walk is a partial profile-motion review; Run remains unverified. The full batch also requires Run. Both use the same outfit and settings; cancellation or failure writes no batch file.", MessageType.Info);
                    if (GUILayout.Button("Audit Idle / Walk and export partial JSON...")) ExportMotionBatch(false);
                    if (GUILayout.Button("Audit Idle / Walk / Run and export JSON...")) ExportMotionBatch(true);
                }
                EditorGUILayout.HelpBox("Export the selected pose in four fixed directions, full outfit and head/collar crop, with local review metadata. Save outside the repository. This is visual evidence, not approval.", MessageType.Info);
                if (GUILayout.Button("Export visual review ZIP (8 PNGs)...")) ExportVisualReview();
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Front (+Z)")) yaw = 180f;
            if (GUILayout.Button("Side (+X)")) yaw = 270f;
            if (GUILayout.Button("Back (-Z)")) yaw = 0f;
            if (GUILayout.Button("Side (-X)")) yaw = 90f;
        }
        if (IsHeadVariants)
            focusHead = EditorGUILayout.ToggleLeft("Head close-up (rest bounds)", focusHead);
        yaw = EditorGUILayout.Slider("Orbit", yaw, 0f, 360f);
        zoom = EditorGUILayout.Slider("Zoom", zoom, .7f, 2f);
        Rect rect = GUILayoutUtility.GetRect(100f, Mathf.Clamp(position.height - (assetSet == 0 ? 330f : IsFaceTrial ? 405f : 370f), 180f, 900f), GUILayout.ExpandWidth(true));
        if (Event.current.type != EventType.Repaint || rect.width < 10 || rect.height < 10) return;
        try { Sample(); }
        catch (Exception ex)
        {
            StopGraph(); ResetPose(); playing = false; selectedClip = 0; phase = 0f;
            ClearPoseAudits();
            status = "Motion sampling failed: " + ex.Message + ". Rest pose restored.";
            Repaint();
        }
        try { Draw(rect); }
        catch (Exception ex) { Release(); status = "Preview rendering failed: " + ex.Message; Repaint(); }
    }

    void Load(string path)
    {
        Release(); status = "";
        string diskPath = FullPath(path);
        if (!File.Exists(diskPath))
        {
            status = "File not found on disk: " + diskPath +
                "\nUse Choose local file... to install the extracted " + (fbx ? "FBX" : "GLB") + ".";
            return;
        }
        if (!fbx && !ProfileRoadWorkerTrial.TryCheckGlbFile(diskPath, out var fileError))
        { status = fileError; return; }
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null)
        {
            var main = AssetDatabase.LoadMainAssetAtPath(path);
            var importer = AssetImporter.GetAtPath(path);
            status = "File exists but Unity has not imported a GameObject. " +
                "Importer: " + (importer == null ? "none" : importer.GetType().Name) +
                "; main asset: " + (main == null ? "none" : main.GetType().Name) +
                ". Use Reimport; check Console and the GLB Inspector for import errors. " +
                "Confirm glTFast is installed in Package Manager.";
            return;
        }
        if (!ProfileRoadWorkerTrial.TryInspect(asset, out inspection, out var error))
        { status = "Imported model failed validation: " + error; return; }
        if (IsHeadVariants && !ProfileScenarioWardrobePreview.TryValidate(asset, female, out error, true))
        { status = "Expanded wardrobe failed shared preflight: " + error; return; }
        try
        {
            clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(c => c.length > .001f && !c.name.StartsWith("__preview__", StringComparison.Ordinal))
                .OrderBy(c => c.name, StringComparer.Ordinal).ToArray();
            if (IsStaticOnly) clips = Array.Empty<AnimationClip>();
            embeddedClips = clips;
            preview = new PreviewRenderUtility();
            instance = preview.InstantiatePrefabInScene(asset);
            if (instance == null) throw new InvalidOperationException("Could not instantiate imported model.");
            foreach (var a in instance.GetComponentsInChildren<Animation>(true)) a.enabled = false;
            animator = instance.GetComponentInChildren<Animator>(true);
            if (animator != null)
            {
                animator.runtimeAnimatorController = null;
                animator.applyRootMotion = false;
                animator.fireEvents = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.enabled = false;
            }
            foreach (var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                skin.updateWhenOffscreen = true;
            initialRootPosition = instance.transform.localPosition;
            initialRootRotation = instance.transform.localRotation;
            nodes = instance.GetComponentsInChildren<Transform>(true);
            positions = nodes.Select(n => n.localPosition).ToArray();
            rotations = nodes.Select(n => n.localRotation).ToArray();
            scales = nodes.Select(n => n.localScale).ToArray();
            if (assetSet >= 3 && assetSet < 5)
            {
                selectedHair = 0;
                hairHelmet = false;
                reducedBeard = false;
                var id = ProfileHairTrial.ItemIds(female)[0];
                string hairError;
                bool ok = IsFaceTrial
                    ? ProfileHairTrial.TrySelectFaceWithHat(instance, id, false, false, out hairError)
                    : assetSet == 4
                        ? ProfileHairTrial.TrySelectWithHat(instance, female, id, false, out hairError)
                        : ProfileHairTrial.TrySelect(instance, female, id, out hairError);
                if (!ok) throw new InvalidOperationException(hairError);
                if (assetSet == 3) ProfileHairTrial.SetHardhatVisible(instance, female, false);
            }
            var renderers = instance.GetComponentsInChildren<Renderer>(false);
            if (assetSet >= 3 && assetSet < 5) renderers = renderers.Where(r => r.enabled).ToArray();
            if (renderers.Length == 0) throw new InvalidOperationException("No visible renderers.");
            bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            if (!(bounds.size.y > .001f) || float.IsInfinity(bounds.size.magnitude))
                throw new InvalidOperationException("Invalid rest bounds.");
            if (assetSet == 1 || assetSet == 2 || assetSet >= 8)
            {
                string Group(Renderer renderer)
                {
                    for (var t = renderer.transform; t != null; t = t.parent)
                    {
                        string name = assetSet >= 8 ? ProfileScenarioIntake.WorkwearGroup(t.name) : ProfileRoadWorkerTrial.ModularGroup(t.name);
                        if (name != null) return name;
                        if (t == instance.transform) break;
                    }
                    return assetSet >= 8 ? "Body / other" : "Other / unmatched";
                }
                if (assetSet == 10 || IsWardrobeSet)
                {
                    var feet = renderers.Where(r => HasAncestorNamed(r, ProfileScenarioIntake.FeetCoverageNode)).ToArray();
                    var left = renderers.Where(r => HasAncestorNamed(r, ProfileScenarioIntake.LeftBootNode)).ToArray();
                    var right = renderers.Where(r => HasAncestorNamed(r, ProfileScenarioIntake.RightBootNode)).ToArray();
                    // Fail open if any required authored node is missing or renamed by import.
                    if (feet.Length != 0 && left.Length != 0 && right.Length != 0 &&
                        !feet.Intersect(left).Any() && !feet.Intersect(right).Any() && !left.Intersect(right).Any() &&
                        renderers.Except(feet).Any(r => Group(r) == "Body / other"))
                    {
                        feetCoverage = feet; leftBoot = left; rightBoot = right; maskFeet = true;
                    }
                }
                var groups = renderers.Except(feetCoverage).GroupBy(Group).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
                moduleNames = groups.Select(g => g.Key).ToArray();
                moduleRenderers = groups.Select(g => g.ToArray()).ToArray();
                selectedModule = 0;
            }
            if (IsWardrobeSet)
            {
                if (!ProfileScenarioIntake.TrialWearIsComplete(moduleNames, female) || feetCoverage.Length == 0 ||
                    !renderers.Any(r => HasAncestorNamed(r, "RW06_Left_GloveTrial")) ||
                    !renderers.Any(r => HasAncestorNamed(r, "RW06_Right_GloveTrial")) ||
                    !renderers.Where(r => r.enabled).All(r => HasAncestorNamed(r, "Mesh_0") ||
                        HasAncestorNamed(r, ProfileScenarioIntake.FeetCoverageNode) ||
                        ProfileScenarioIntake.TrialWearForGroup(GroupWardrobeRenderer(r)) != ProfileScenarioIntake.TrialWear.None))
                    throw new InvalidOperationException("Combined wardrobe has missing or unrecognized module nodes. Reimport the supplied GLB.");
                headChoices.Clear();
                if (IsHeadVariants)
                {
                    var found = renderers.Select(FindHeadVariant).Where(id => id != null).Distinct().ToArray();
                    if (!ProfileScenarioIntake.HeadVariantsComplete(found, female))
                        throw new InvalidOperationException("Incomplete or unexpected head variants. Import the correct body archive.");
                    foreach (var group in new[] { "Hair", "Beard", "Moustache" })
                        headChoices[group] = ProfileScenarioIntake.NormalizeHeadVariant(group, female,
                            EditorPrefs.GetString(WardrobePreferenceKey + ".variant." + group, ""));
                }
                wardrobeReady = true;
                wardrobeWear = ProfileScenarioIntake.NormalizeTrialWear((ProfileScenarioIntake.TrialWear)
                    EditorPrefs.GetInt(WardrobePreferenceKey + ".wear", (int)ProfileScenarioIntake.DefaultTrialWear), female);
                if (IsStaticOnly)
                    wardrobeWear = ProfileScenarioIntake.TrialWear.Vest | ProfileScenarioIntake.TrialWear.Trousers | ProfileScenarioIntake.TrialWear.Boots;
                if (IsAccessoryRebuild)
                {
                    wardrobeWear |= ProfileScenarioIntake.TrialWear.Gloves | ProfileScenarioIntake.TrialWear.Hair;
                    if (!female) wardrobeWear |= ProfileScenarioIntake.TrialWear.Beard;
                }
                wardrobeTint = Mathf.Clamp(EditorPrefs.GetInt(WardrobePreferenceKey + ".tint", 0), 0, HairTintLabels.Length - 1);
                ApplyWardrobe();
            }
            ApplyFeetCoverage();
            selectedClip = 0; phase = 0f; playing = false; loaded = true;
            status = IsAccessoryRebuild ?
                "Static candidate: rebuilt thin gloves from body hand surfaces, simplified colors, local beard fit. Remaining female intersections/self-crossings and minor B01/B02 corrections. Vest retained. Not visually approved; no animation." :
                IsStaticOnly ?
                "Rebuilt vest: original RW01 triangles, UV and 2K texture. Temporary rigid Chest binding. Static candidate only; inspect armholes, collar, hem and waist. Not approved." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeWorkwearMotionCandidate ?
                "REJECTED by visual review: displaced gloves and holes in clothing. Comparison evidence only. Return to Hair motion candidate or Head detail review for diagnosis; earlier banks are not approved either." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeHairMotionCandidate ?
                "Experimental FH02/FH04 head-neck-chest weights. Male unchanged control. Synthetic poses only; compare with Skin index review using real clips." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeSkinIndexReview ?
                "Skin index review: zero-weight joint indices normalized. Active weights and geometry unchanged; deformation and material fit remain unapproved." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeHeadDetailReview ?
                "Compare head details with Hair fit review using the same body, outfit, head variants and pose." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeHairFitReview ?
                "Hair fit review is the source bank for the head detail comparison." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeHeadFitReview ?
                "Head fit review: bounded hardhat correction on the cumulative vest/glove bank. Hair and glasses remain unchanged; inspect their interfaces and helmet contact. No animated or visual approval." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeVestRefinement ?
                "Vest refinement: cumulative glove correction plus tapered torso correction. Open shell and remaining static/animated intersections require review. Compare with Glove fit review using the same kit." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeGloveFitReview ?
                "Glove fit review: tapered hand-space correction, unchanged skin weights and clothing. Reduced static crossings on both hands; finger fit and animated quality are not approved. Compare with Head variants using the same kit." :
                IsHeadVariants ?
                "Head variants diagnostic: select one hair, beard and moustache. All added variants use the Head joint only; long hair is rigid. Static fit, intersections and animated quality require review." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobeVestReview ?
                "Vest static fit review: tapered torso expansion and corrected zero-length vest normals. Previous jacket, trouser and PPE corrections retained. Open shell, remaining intersections and animation fit are unresolved. Enable Vest to compare with PPE fit review." :
                assetSet >= 5 && (ProfileScenarioIntake.GlbTrial)(assetSet - 5) == ProfileScenarioIntake.GlbTrial.WardrobePpeReview ?
                "PPE static fit review: localized boot and glove corrections on top of jacket/trouser review. Glove intersections and finger fit remain; vest unchanged. Compare against 1K fit review. Animation not approved." :
                assetSet >= 5 && ProfileScenarioIntake.IsFitReviewTrial((ProfileScenarioIntake.GlbTrial)(assetSet - 5)) ?
                "Static fit review: localized jacket corrections and female trouser correction. Rest crossings reduced; glove/vest defects and animation fit are unresolved. Compare with the original using the same outfit." :
                IsWardrobeSet ? "Combined wardrobe prototype. Helmet suppresses hair; vest suppresses jacket. Glove/vest/jacket fit and animated clipping require review." :
                assetSet == 10 ? (feetCoverage.Length > 0 ?
                "Experimental paired boots. Feet coverage is reversible; inspect ankle seams and animated fit." :
                "Boot coverage nodes missing: all body geometry is retained. Check imported node names.") :
                assetSet == 11 ? "Diagnostic gloves only: finger intersections remain. No hand coverage mask is applied." :
                assetSet == 12 ? "Extracted vest shell: rough edges and possible clipping remain. No body mask is applied." :
                assetSet == 13 ? "Safety glasses: inspect lens transparency and contact with nose and ears. Rest-pose trial only." :
                assetSet >= 8 ? "Experimental workwear: shared skin and transferred weights. Inspect jacket seams, sleeves and trousers; body coverage and animated clipping are not verified." :
                assetSet >= 5 ? "Scenario V2 rest-pose trial. No embedded clips; actual Humanoid retargeting and fit acceptance are pending." :
                clips.Length == 0 ? "No imported animation clips. Check the importer's animation setting." :
                IsFaceTrial ? "V14: original or reduced-beard material on identical face geometry. Not a clean scalp or finished shave; artistic work remains." :
                assetSet == 4 ? "V13: paired normal and fitted meshes on one skeleton. Hardhat toggles the mesh automatically. Prototype fit still needs visual acceptance." :
                assetSet == 3 ? "V11: seven hairstyle candidates, five are rough silhouette prototypes. Beard is baked into M02. Helmet fit is not corrected." :
                assetSet == 2 ? "Full original surface; hair, shirt and shorts remain baked. Hiding segments reveals open boundaries." :
                assetSet == 1 ? "V8 visible surfaces split into modules; hidden lower body is not present in this file. Inspect only." :
                "Inspect clothing intersections, fingers, feet and cycle seams. This is not a production prefab.";
        }
        catch (Exception ex) { Release(); status = "Import preview failed: " + ex.Message; }
        Repaint();
    }

    string WardrobePreferenceKey => ProfileScenarioWardrobePreview.PreferenceKey(female);
    static readonly string[] HairTintLabels = { "Original", "Dark", "Warm brown", "Cool brown" };


    string GroupWardrobeRenderer(Renderer renderer)
    {
        for (var t = renderer.transform; t != null; t = t.parent)
        {
            string group = ProfileScenarioIntake.WorkwearGroup(t.name);
            if (group != null) return group;
            if (t == instance.transform) break;
        }
        return "Body / other";
    }

    [Serializable]
    sealed class OutfitReviewFile
    {
        public int version = 4;
        public string character, assetPath, clipName, clipAssetPath, motionSlot;
        public string sourceFileSha256, importedDependencyHash, clipGuid;
        public string headLocationFrame = "preview-root-local";
        public long clipLocalId;
        public int requestedWear, visibleWear, tint;
        public string[] headVariants;
        public bool footIK, rootLock, feetMaskEnabled, feetActuallyHidden;
        public bool hasMotionCsv, hasCrossingCsv, hasInterfaceCsv, hasHeadCsv;
        public string motionSummary, motionCsv, crossingSummary, crossingsCsv, interfaceCrossingsCsv, headCrossingsCsv, geometrySummary;
    }

    bool HasCrossingReport() => !string.IsNullOrEmpty(crossingCsv) || !string.IsNullOrEmpty(headCsv);

    OutfitReviewFile CreateOutfitReview(string motionSlot = null)
    {
            var clip = selectedClip == 0 ? null : clips[selectedClip - 1];
            var report = new OutfitReviewFile
            {
                character = female ? "F01-B3-v2" : "M03-3",
                assetPath = ProfileScenarioIntake.GlbTrialPath(female, (ProfileScenarioIntake.GlbTrial)(assetSet - 5)),
                clipName = clip == null ? "Rest only" : clip.name,
                clipAssetPath = clip == null ? "" : AssetDatabase.GetAssetPath(clip),
                motionSlot = motionSlot,
                requestedWear = (int)wardrobeWear,
                visibleWear = (int)ProfileScenarioIntake.VisibleTrialWear(wardrobeWear, female),
                tint = wardrobeTint,
                headVariants = headChoices.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Where(pair => !string.IsNullOrEmpty(pair.Value))
                    .Select(pair => pair.Key + "=" + pair.Value).ToArray(),
                footIK = applyFootIK, rootLock = lockPreviewRoot, feetMaskEnabled = maskFeet,
                feetActuallyHidden = feetCoverage.Length > 0 && feetCoverage.All(r => !r.enabled),
                hasMotionCsv = !string.IsNullOrEmpty(motionAuditCsv), hasCrossingCsv = !string.IsNullOrEmpty(crossingCsv),
                motionSummary = motionAuditSummary, motionCsv = motionAuditCsv,
                crossingSummary = crossingSummary, crossingsCsv = crossingCsv, geometrySummary = budgetReport,
                hasInterfaceCsv = !string.IsNullOrEmpty(interfaceCsv), interfaceCrossingsCsv = interfaceCsv,
                hasHeadCsv = !string.IsNullOrEmpty(headCsv), headCrossingsCsv = headCsv
            };
            // Record the source file on disk and current AssetDatabase identity
            // independently; neither is proof that visual quality was approved.
            using (var stream = File.OpenRead(FullPath(report.assetPath)))
            using (var sha = System.Security.Cryptography.SHA256.Create())
                report.sourceFileSha256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            report.importedDependencyHash = AssetDatabase.GetAssetDependencyHash(report.assetPath).ToString();
            if (clip != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out string clipGuid, out long clipLocalId))
            { report.clipGuid = clipGuid; report.clipLocalId = clipLocalId; }
            return report;
    }

    void ExportOutfitReview()
    {
        var path = EditorUtility.SaveFilePanel("Export local outfit review", "",
            (female ? "F01-B3-v2" : "M03-3") + "-outfit-review", "json");
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            File.WriteAllText(path, JsonUtility.ToJson(CreateOutfitReview(), true));
            status = "Local outfit review exported. Visual approval remains separate.";
        }
        catch (Exception ex) { status = "Review export failed: " + ex.Message; }
    }

    [Serializable]
    sealed class MotionBatchReviewFile
    {
        public int version = 1;
        public OutfitReviewFile[] reviews;
    }

    [Serializable]
    sealed class IdleWalkReviewFile
    {
        public int version = 1;
        public string reviewKind = "idle-walk-partial";
        public string[] unreviewedSlots = { "Run" };
        public OutfitReviewFile[] reviews;
    }

    void ExportMotionBatch(bool includeRun)
    {
        if (!loaded || !IsHeadVariants || !wardrobeReady || IsStaticOnly) return;
        AnimationClip[] selected;
        string error;
        bool valid = includeRun
            ? ProfileScenarioIntake.TryCompleteMotionSet(externalIdle, externalWalk, externalRun, out selected, out error)
            : ProfileScenarioIntake.TryIdleWalkMotionSet(externalIdle, externalWalk, out selected, out error);
        if (!valid) { status = error; return; }
        if (!inspection.ValidHumanoid || animator == null ||
            selected.Any(c => Array.IndexOf(clips, c) < 0 || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(c))))
        { status = "Apply the required imported external clips to the loaded Humanoid preview first."; return; }
        var path = EditorUtility.SaveFilePanel(includeRun ? "Export three-motion local review" : "Export partial Idle / Walk review", "",
            (female ? "F01-B3-v2" : "M03-3") + (includeRun ? "-motion-batch-review" : "-idle-walk-partial-review"), "json");
        if (string.IsNullOrEmpty(path)) return;

        int previousClip = selectedClip;
        float previousPhase = phase;
        bool previousRepeat = repeatMotion;
        var labels = includeRun ? new[] { "Idle", "Walk", "Run" } : new[] { "Idle", "Walk" };
        var reviews = new List<OutfitReviewFile>();
        playing = false;
        try
        {
            ClearPoseAudits();
            MeasureBudget();
            if (string.IsNullOrEmpty(budgetReport) || budgetReport.StartsWith("Budget measurement failed:", StringComparison.Ordinal))
                throw new InvalidOperationException(budgetReport);
            for (int i = 0; i < selected.Length; i++)
            {
                StopGraph(); ResetPose(); ClearPoseAudits();
                selectedClip = Array.IndexOf(clips, selected[i]) + 1;
                phase = 0f;
                AuditSelectedMotion();
                if (string.IsNullOrEmpty(motionAuditCsv))
                { status = labels[i] + ": " + motionAuditSummary + " No batch file written."; return; }
                AuditClothingCrossings();
                if (!HasCrossingReport())
                { status = labels[i] + ": " + crossingSummary + " No batch file written."; return; }
                var report = CreateOutfitReview(labels[i]);
                if (reviews.Count > 0 && (report.sourceFileSha256 != reviews[0].sourceFileSha256 ||
                    report.importedDependencyHash != reviews[0].importedDependencyHash))
                    throw new InvalidOperationException("Model identity changed during batch; reload and repeat.");
                reviews.Add(report);
            }
            string json = includeRun
                ? JsonUtility.ToJson(new MotionBatchReviewFile { reviews = reviews.ToArray() }, true)
                : JsonUtility.ToJson(new IdleWalkReviewFile { reviews = reviews.ToArray() }, true);
            File.WriteAllText(path, json);
            status = includeRun
                ? "Idle / Walk / Run review exported. Diagnostic flags still require visual review."
                : "Partial Idle / Walk review exported. Run remains unreviewed; visual acceptance is separate.";
        }
        catch (Exception ex) { status = "Motion batch failed: " + ex.Message; }
        finally
        {
            // Do not display a completed clip's CSV under the restored selection.
            StopGraph(); ResetPose(); selectedClip = previousClip; phase = previousPhase;
            repeatMotion = previousRepeat; ClearPoseAudits();
            Repaint();
        }
    }

    [Serializable]
    sealed class VisualReviewFile
    {
        public int version = 1;
        public float normalizedPhase;
        public bool restPose;
        public int width = 1024, height = 1024;
        public float cameraElevation = 8f, cameraZoom = 1f;
        public string[] pngFiles, visibleRendererPaths;
        public string lensMaterialMode;
        public OutfitReviewFile outfitReview;
    }

    void ExportVisualReview()
    {
        if (!loaded || !IsHeadVariants || !wardrobeReady || preview == null) return;
        var path = EditorUtility.SaveFilePanel("Export local visual review", "",
            (female ? "F01-B3-v2" : "M03-3") + "-visual-review", "zip");
        if (string.IsNullOrEmpty(path)) return;
        // Never overwrite an earlier review. Publish only after all images
        // and metadata have been written and the archive has been closed.
        if (File.Exists(path)) { status = "Choose a new ZIP filename; an existing review will not be overwritten."; return; }
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        playing = false;
        try
        {
            var report = new VisualReviewFile
            {
                lensMaterialMode = lensPreviewMaterial != null ? "transparent-unlit-review" : "imported",
                restPose = selectedClip == 0,
                normalizedPhase = selectedClip == 0 ? 0f : Mathf.Clamp01(phase),
                outfitReview = CreateOutfitReview(),
                visibleRendererPaths = instance.GetComponentsInChildren<Renderer>(true)
                    .Where(r => r.enabled && r.gameObject.activeInHierarchy)
                    .Select(r => AnimationUtility.CalculateTransformPath(r.transform, instance.transform))
                    .OrderBy(x => x, StringComparer.Ordinal).ToArray()
            };
            Sample();
            var names = new List<string>();
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (bool head in new[] { false, true })
                    foreach (var view in ProfileScenarioIntake.VisualReviewViews)
                    {
                        string name = view.PngName(head);
                        if (EditorUtility.DisplayCancelableProgressBar("Local visual review", name, names.Count / 8f))
                            throw new OperationCanceledException();
                        byte[] png = CaptureVisualReviewPng(view.Yaw, head);
                        using (var entry = archive.CreateEntry(name, System.IO.Compression.CompressionLevel.NoCompression).Open())
                            entry.Write(png, 0, png.Length);
                        names.Add(name);
                    }
                report.pngFiles = names.ToArray();
                byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(report, true));
                using (var entry = archive.CreateEntry("review.json").Open())
                    entry.Write(json, 0, json.Length);
            }
            File.Move(temporary, path);
            status = "Visual review exported: eight PNGs and review.json. Playback paused.";
        }
        catch (OperationCanceledException) { status = "Visual review canceled; no ZIP published."; }
        catch (Exception ex) { status = "Visual review failed: " + ex.Message; }
        finally
        {
            EditorUtility.ClearProgressBar();
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception ex) { status += " Temporary file cleanup failed: " + ex.Message; }
            Repaint();
        }
    }

    byte[] CaptureVisualReviewPng(float viewYaw, bool head)
    {
        var rect = new Rect(0f, 0f, 1024f, 1024f);
        ConfigurePreviewCamera(rect, viewYaw, 1f, head);
        Texture2D image = null;
        try
        {
            preview.BeginStaticPreview(rect);
            try
            {
                preview.camera.rect = new Rect(0f, 0f, 1f, 1f);
                preview.Render(true, false);
            }
            finally { image = preview.EndStaticPreview(); }
            if (image == null || image.width != 1024 || image.height != 1024)
                throw new InvalidOperationException("Unexpected preview image dimensions.");
            byte[] png = image.EncodeToPNG();
            if (png == null || png.Length == 0)
                throw new InvalidOperationException("PNG encoding failed.");
            return png;
        }
        finally { if (image != null) DestroyImmediate(image); }
    }

    void MeasureBudget()
    {
        try
        {
            var all = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => r.sharedMesh != null).ToArray();
            var visible = all.Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            long Triangles(IEnumerable<SkinnedMeshRenderer> source)
            {
                long total = 0;
                foreach (var renderer in source)
                    for (int i = 0; i < renderer.sharedMesh.subMeshCount; i++)
                        if (renderer.sharedMesh.GetTopology(i) == MeshTopology.Triangles)
                            total += renderer.sharedMesh.GetIndexCount(i) / 3;
                return total;
            }
            HashSet<Texture2D> Textures(IEnumerable<SkinnedMeshRenderer> source)
            {
                var textures = new HashSet<Texture2D>();
                foreach (var material in source.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct())
                    foreach (var property in material.GetTexturePropertyNames())
                        if (material.GetTexture(property) is Texture2D texture) textures.Add(texture);
                return textures;
            }
            long Estimate(IEnumerable<Texture2D> textures) => textures.Sum(t =>
                ProfileScenarioIntake.EstimateRgba32Bytes(t.width, t.height));
            string MiB(long bytes) => (bytes / 1048576d).ToString("F1", CultureInfo.InvariantCulture);
            long triangles = Triangles(visible);
            var activeTextures = Textures(visible);
            var allTextures = Textures(all);
            budgetReport = "Last measurement: " + (female ? "F01-B3-v2" : "M03-3") +
                " / " + ProfileScenarioIntake.WardrobeTrialLabel((ProfileScenarioIntake.GlbTrial)(assetSet - 5)) +
                "\nVisible / all triangles: " + triangles + " / " + Triangles(all) +
                "\nVisible / all skinned renderers: " + visible.Length + " / " + all.Length +
                "\nVisible material slots (not draw calls): " + visible.Sum(r => r.sharedMaterials.Length) +
                "\nUnique referenced Texture2D (visible / all): " + activeTextures.Count + " / " + allTextures.Count +
                "\nRGBA32 base level estimate (visible / all): " + MiB(Estimate(activeTextures)) + " / " +
                MiB(Estimate(allTextures)) + " MiB" +
                "\nProvisional reduction needed (profile / city near / city far): " +
                ProfileScenarioIntake.RequiredReductionPercent(triangles, ProfileScenarioIntake.ProfileTriangleTarget) + "% / " +
                ProfileScenarioIntake.RequiredReductionPercent(triangles, ProfileScenarioIntake.CityNearTriangleTarget) + "% / " +
                ProfileScenarioIntake.RequiredReductionPercent(triangles, ProfileScenarioIntake.CityFarTriangleTarget) + "%" +
                "\nCounts/estimates only. Not measured memory, FPS or draw calls. LOD1/2 are geometry trials; Lite retains original geometry.";
        }
        catch (Exception ex) { budgetReport = "Budget measurement failed: " + ex.Message; }
    }

    string FindHeadVariant(Renderer renderer)
    {
        for (var t = renderer.transform; t != null; t = t.parent)
        {
            string id = ProfileScenarioIntake.HeadVariantId(t.name);
            if (id != null) return id;
            if (t == instance.transform) break;
        }
        return null;
    }

    void DrawWardrobeControls()
    {
        EditorGUILayout.LabelField("Modular wardrobe (local prototype)", EditorStyles.boldLabel);
        var visible = ProfileScenarioIntake.VisibleTrialWear(wardrobeWear, female);
        var next = wardrobeWear;
        for (int i = 0; i < moduleNames.Length; i++)
        {
            var flag = ProfileScenarioIntake.TrialWearForGroup(moduleNames[i]);
            if (flag == ProfileScenarioIntake.TrialWear.None) continue;
            bool equipped = (wardrobeWear & flag) != 0;
            string label = moduleNames[i] + (equipped && (visible & flag) == 0 ? " (covered)" : "");
            if (flag == ProfileScenarioIntake.TrialWear.Gloves || flag == ProfileScenarioIntake.TrialWear.Vest)
                label += " [diagnostic]";
            bool enabled = EditorGUILayout.ToggleLeft(label, equipped);
            if (enabled) next |= flag; else next &= ~flag;
        }
        bool variantChanged = false;
        if (IsHeadVariants)
        {
            foreach (var group in new[] { "Hair", "Beard", "Moustache" })
            {
                var ids = ProfileScenarioIntake.HeadVariantIds(group, female);
                if (ids.Length == 0) continue;
                headChoices.TryGetValue(group, out var saved);
                int oldIndex = Math.Max(0, Array.IndexOf(ids, saved));
                int choice = EditorGUILayout.Popup(group + " variant", oldIndex, ids);
                if (choice == oldIndex) continue;
                headChoices[group] = ids[choice];
                EditorPrefs.SetString(WardrobePreferenceKey + ".variant." + group, ids[choice]);
                variantChanged = true;
            }
        }
        int tint = EditorGUILayout.Popup("Hair / facial hair tint", wardrobeTint, HairTintLabels);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Base appearance")) next = ProfileScenarioIntake.TrialWear.Hair;
            if (GUILayout.Button("Road Worker preset"))
                next = ProfileScenarioIntake.RoadWorkerReviewWear(ProfileScenarioIntake.RoadWorkerReview.Starter);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Gloves review"))
                next = ProfileScenarioIntake.RoadWorkerReviewWear(ProfileScenarioIntake.RoadWorkerReview.Gloves);
            if (GUILayout.Button("Hair + glasses"))
                next = ProfileScenarioIntake.RoadWorkerReviewWear(ProfileScenarioIntake.RoadWorkerReview.HairAndGlasses);
            if (GUILayout.Button("Vest + gloves review"))
                next = ProfileScenarioIntake.RoadWorkerReviewWear(ProfileScenarioIntake.RoadWorkerReview.Vest);
        }
        EditorGUILayout.HelpBox("Review presets retain the chosen hair IDs/tint. Gloves and vest still require fit checks; vest hides the jacket.", MessageType.Info);
        if (IsHeadVariants && female)
        {
            string reviewHair = null;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("FH02 / jacket review")) reviewHair = "FH02";
                if (GUILayout.Button("FH04 / vest review")) reviewHair = "FH04";
            }
            if (reviewHair != null && ProfileScenarioIntake.TryHairMotionReviewWear(female, reviewHair, out var reviewWear))
            {
                headChoices["Hair"] = reviewHair;
                EditorPrefs.SetString(WardrobePreferenceKey + ".variant.Hair", reviewHair);
                next = reviewWear;
                tint = 0;
                variantChanged = true;
            }
            EditorGUILayout.HelpBox("Matches the audited wardrobe and original tint. Select the same clip, phase, root lock, Foot IK and imported lens mode separately.", MessageType.Info);
        }
        if (next != wardrobeWear || tint != wardrobeTint || variantChanged)
        {
            wardrobeWear = ProfileScenarioIntake.NormalizeTrialWear(next, female);
            wardrobeTint = tint;
            EditorPrefs.SetInt(WardrobePreferenceKey + ".wear", (int)wardrobeWear);
            EditorPrefs.SetInt(WardrobePreferenceKey + ".tint", wardrobeTint);
            ApplyWardrobe();
            budgetReport = "";
            motionAuditSummary = ""; motionAuditCsv = ""; crossingSummary = ""; crossingCsv = ""; interfaceCsv = ""; headCsv = "";
            Repaint();
        }
        EditorGUILayout.HelpBox("Selections are saved in EditorPrefs for each body, not the player profile. Colors multiply the existing hair texture; no material asset is modified.", MessageType.Info);
        if (IsHeadVariants)
        {
            EditorGUILayout.HelpBox("Lens comparison: enable glasses, compare imported material with a local transparent unlit replacement. Only exact RW07_Lens slots change; frame and asset remain unchanged.", MessageType.Info);
            bool nextLens = EditorGUILayout.ToggleLeft("Use transparent unlit review lenses", lensPreviewMaterial != null);
            if (nextLens != (lensPreviewMaterial != null))
            {
                if (nextLens) EnableReviewLenses(); else RestoreReviewLenses();
                budgetReport = "";
                Repaint();
            }
        }
    }

    void EnableReviewLenses()
    {
        if (instance == null || lensPreviewMaterial != null) return;
        try
        {
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (GroupWardrobeRenderer(renderer) != "Glasses / RW07") continue;
                var materials = renderer.sharedMaterials;
                if (materials.Any(m => m != null && ProfileScenarioIntake.IsReviewLensMaterialName(m.name)))
                    originalLensMaterials.Add(renderer, materials);
            }
            if (originalLensMaterials.Count == 0)
                throw new InvalidOperationException("No exact RW07_Lens material slot found on RW07.");
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("URP Unlit shader unavailable.");
            lensPreviewMaterial = new Material(shader) { name = "Local RW07 transparent lens", hideFlags = HideFlags.HideAndDontSave };
            if (!ProfileScenarioIntake.TryConfigureReviewLens(lensPreviewMaterial))
                throw new InvalidOperationException("URP Unlit material lacks required blend properties.");
            foreach (var pair in originalLensMaterials)
                pair.Key.sharedMaterials = pair.Value.Select(m => m != null &&
                    ProfileScenarioIntake.IsReviewLensMaterialName(m.name) ? lensPreviewMaterial : m).ToArray();
            status = "Transparent unlit lens comparison enabled. Imported material retained.";
        }
        catch (Exception ex)
        {
            RestoreReviewLenses();
            status = "Lens comparison unavailable: " + ex.Message;
        }
    }

    void RestoreReviewLenses()
    {
        foreach (var pair in originalLensMaterials)
            if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
        originalLensMaterials.Clear();
        if (lensPreviewMaterial != null) DestroyImmediate(lensPreviewMaterial);
        lensPreviewMaterial = null;
    }

    void ApplyWardrobe()
    {
        var visible = ProfileScenarioIntake.VisibleTrialWear(wardrobeWear, female);
        for (int i = 0; i < moduleNames.Length; i++)
        {
            var flag = ProfileScenarioIntake.TrialWearForGroup(moduleNames[i]);
            foreach (var renderer in moduleRenderers[i])
            {
                renderer.enabled = flag == ProfileScenarioIntake.TrialWear.None || (visible & flag) != 0;
                if (IsHeadVariants && (flag & (ProfileScenarioIntake.TrialWear.Hair |
                    ProfileScenarioIntake.TrialWear.Beard | ProfileScenarioIntake.TrialWear.Moustache)) != 0)
                {
                    headChoices.TryGetValue(moduleNames[i], out var selected);
                    renderer.enabled = ProfileScenarioIntake.ShowHeadVariant(moduleNames[i], female,
                        selected, FindHeadVariant(renderer), wardrobeWear);
                }
                if ((flag & (ProfileScenarioIntake.TrialWear.Hair | ProfileScenarioIntake.TrialWear.Beard |
                    ProfileScenarioIntake.TrialWear.Moustache)) == 0) continue;
                var materials = renderer.sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    var material = materials[m];
                    if (material == null) continue;
                    string property = material.HasProperty("_BaseColor") ? "_BaseColor" :
                        material.HasProperty("_Color") ? "_Color" : null;
                    if (property == null) continue;
                    var block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block, m);
                    var original = material.GetColor(property);
                    var multiplier = ProfileScenarioWardrobePreview.HairTint(wardrobeTint);
                    block.SetColor(property, new Color(original.r * multiplier.r, original.g * multiplier.g,
                        original.b * multiplier.b, original.a));
                    renderer.SetPropertyBlock(block, m);
                }
            }
        }
        ApplyFeetCoverage();
    }

    bool HasAncestorNamed(Renderer renderer, string name)
    {
        for (var t = renderer.transform; t != null; t = t.parent)
        {
            if (t.name == name) return true;
            if (t == instance.transform) break;
        }
        return false;
    }

    void ApplyFeetCoverage()
    {
        if (feetCoverage.Length == 0) return;
        int body = Array.IndexOf(moduleNames, "Body / other");
        bool bodyVisible = body >= 0 && moduleRenderers[body].Any(r => r.enabled);
        bool show = ProfileScenarioIntake.ShowFeetCoverage(bodyVisible,
            leftBoot.Length != 0 && leftBoot.All(r => r.enabled),
            rightBoot.Length != 0 && rightBoot.All(r => r.enabled), maskFeet);
        foreach (var r in feetCoverage) r.enabled = show;
    }

    static string FullPath(string assetPath) =>
        Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));

    void ChooseFile(string path)
    {
        string source = EditorUtility.OpenFilePanel("Select the approved " + (assetSet >= 5 ? (female ? "F01-B3 v2" : "M03-3") : (female ? "F01" : "M02")) + " model",
            "", fbx ? "fbx" : "glb");
        if (string.IsNullOrEmpty(source)) return;
        if (!string.Equals(Path.GetExtension(source), fbx ? ".fbx" : ".glb", StringComparison.OrdinalIgnoreCase))
        { status = "Wrong file extension for the selected format."; return; }
        if (!fbx && !ProfileRoadWorkerTrial.TryCheckGlbFile(source, out var fileError))
        { status = fileError; return; }
        string destination = FullPath(path);
        if (string.Equals(Path.GetFullPath(source), destination,
            Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        { Reimport(path); return; }
        if (File.Exists(destination))
        { status = "A local model already exists. To protect it, remove or move it manually before choosing a replacement."; return; }
        if (!EditorUtility.DisplayDialog("Install local trial model",
            "Copy " + Path.GetFileName(source) + " to " + path +
            "? Confirm the file matches the selected character. The original is not modified.", "Copy and import", "Cancel")) return;
        Release();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Copy(source, destination, false);
            Reimport(path);
        }
        catch (Exception ex) { status = "Local copy failed: " + ex.Message; }
    }

    void Reimport(string path)
    {
        Release();
        if (!File.Exists(FullPath(path))) { Load(path); return; }
        try
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            Load(path);
        }
        catch (Exception ex) { status = "Unity import failed: " + ex.Message; }
    }

    void LoadSavedProfilePair()
    {
        if (!loaded || !ProfileScenarioMotionPreferences.TryLoad(out var idle, out var walk))
        { status = "Save two distinct usable profile Idle and Walk clips first."; return; }
        try
        {
            StopGraph(); ResetPose(); playing = false; selectedClip = 0; phase = 0f;
            ClearPoseAudits();
            if (!EnsurePreviewHumanoid(out var report)) { status = report; return; }
            externalIdle = idle; externalWalk = walk; externalRun = null;
            clips = embeddedClips.Concat(new[] { idle, walk }).Distinct().ToArray();
            selectedClip = Array.IndexOf(clips, idle) + 1;
            repeatMotion = true; lockPreviewRoot = true; applyFootIK = false;
            status = report + " Saved profile Idle and Walk loaded. Run is not required.";
        }
        catch (Exception ex) { status = "Saved motion setup failed: " + ex.Message; }
        Repaint();
    }

    void ApplyExternalClips()
    {
        if (!loaded || assetSet < 5 || IsStaticOnly) return;
        if (!ProfileScenarioIntake.TryMotionSet(externalIdle, externalWalk, externalRun, out var selected, out var error))
        { status = error; return; }
        if (selected.Any(c => string.IsNullOrEmpty(AssetDatabase.GetAssetPath(c))))
        { status = "External clips must be imported project assets."; return; }
        StopGraph(); ResetPose(); playing = false; selectedClip = 0; phase = 0f;
        ClearPoseAudits();
        try
        {
            if (!EnsurePreviewHumanoid(out var report))
            { status = report + " Rest-pose preview remains available."; return; }
            motionAuditSummary = ""; motionAuditCsv = "";
            clips = embeddedClips.Concat(selected).Distinct().ToArray();
            selectedClip = Array.IndexOf(clips, selected[0]) + 1;
            repeatMotion = AnimationUtility.GetAnimationClipSettings(selected[0]).loopTime;
            status = report + " External clips assigned: " + selected.Length +
                ". Select a motion and Play loop; inspect deformation and floor contact.";
        }
        catch (Exception ex) { status = "External motion setup failed: " + ex.Message; }
        Repaint();
    }

    bool EnsurePreviewHumanoid(out string report)
    {
        if (animator != null && animator.avatar != null && animator.avatar.isHuman && animator.avatar.isValid)
        { inspection.ValidHumanoid = true; report = "Valid Humanoid Avatar already available on preview clone."; return true; }
        if (animator != null && animator.gameObject != instance)
        { report = "Cannot safely attach a root Avatar: existing Animator is on a child. Use the FBX intake path."; return false; }
        if (!ProfileRoadWorkerHumanoidAudit.TryBuildAvatar(instance, out var avatar, out report, calibrateReferencePose: true)) return false;
        if (temporaryAvatar != null) DestroyImmediate(temporaryAvatar);
        temporaryAvatar = avatar;
        if (animator == null) animator = instance.AddComponent<Animator>();
        animator.enabled = false;
        animator.runtimeAnimatorController = null;
        animator.avatar = temporaryAvatar;
        animator.applyRootMotion = false;
        animator.fireEvents = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        inspection.ValidHumanoid = animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman;
        return inspection.ValidHumanoid;
    }

    void ClearExternalClips()
    {
        StopGraph(); ResetPose(); playing = false; selectedClip = 0; phase = 0f;
        clips = embeddedClips;
        ClearPoseAudits();
        externalIdle = externalWalk = externalRun = null;
        status = "External motions cleared; rest pose restored.";
        Repaint();
    }

    void ResetPose()
    {
        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i].localPosition = positions[i];
            nodes[i].localRotation = rotations[i];
            nodes[i].localScale = scales[i];
        }
    }

    void Sample()
    {
        if (IsStaticOnly || selectedClip == 0) { StopGraph(); ResetPose(); return; }
        var clip = clips[selectedClip - 1];
        float t = Mathf.Clamp01(phase) * clip.length;
        if (clip.humanMotion)
        {
            if (animator == null || !inspection.ValidHumanoid)
                throw new InvalidOperationException("Humanoid clip requires a valid imported Avatar.");
            if (graphClip != clip || !graph.IsValid())
            {
                StopGraph(); ResetPose();
                animator.enabled = true;
                graph = PlayableGraph.Create("Road Worker local trial");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                clipPlayable = AnimationClipPlayable.Create(graph, clip);
                clipPlayable.SetApplyFootIK(assetSet >= 5 && applyFootIK); clipPlayable.SetApplyPlayableIK(false);
                var output = AnimationPlayableOutput.Create(graph, "Trial", animator);
                output.SetSourcePlayable(clipPlayable);
                graph.Play(); graphClip = clip;
            }
            // Explicitly isolate root transform from RM clips while retaining
            // the animated pelvis/limbs. This is a fixed-position inspection,
            // not a locomotion or root-motion trajectory simulation.
            if (assetSet >= 5 && lockPreviewRoot) ResetPreviewRoot();
            clipPlayable.SetTime(t);
            graph.Evaluate(0f);
            if (assetSet >= 5 && lockPreviewRoot) ResetPreviewRoot();
        }
        else
        {
            StopGraph(); ResetPose();
            // The imported clip's bindings must resolve on this imported scene root.
            var curves = AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Transform)).ToArray();
            if (curves.Length == 0 || curves.Any(b => !string.IsNullOrEmpty(b.path) && instance.transform.Find(b.path) == null))
                throw new InvalidOperationException("Transform curves do not resolve on the imported root.");
            clip.SampleAnimation(instance, t);
        }
    }

    sealed class AuditMesh
    {
        public SkinnedMeshRenderer Renderer;
        public Mesh Baked;
        public int[] A, B;
        public float[] Rest;
    }

    static string Csv(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    static string Num(float f) => f.ToString("G9", CultureInfo.InvariantCulture);

    // BakeMesh returns vertices in renderer space. Measure world-space lengths
    // using the renderer transform, not just raw local vertex differences.
    static AuditMesh PrepareAuditMesh(SkinnedMeshRenderer renderer, Mesh baked)
    {
        renderer.BakeMesh(baked);
        var vertices = baked.vertices;
        var source = renderer.sharedMesh;
        if (source == null || vertices.Length != source.vertexCount)
            throw new InvalidOperationException("Unexpected baked vertex count: " + renderer.name);
        if (vertices.Any(v => !ProfileScenarioIntake.IsFiniteDiagnostic(v)))
            throw new InvalidOperationException("Non-finite rest vertices: " + renderer.name);
        var a = new List<int>();
        var b = new List<int>();
        var rest = new List<float>();
        var seen = new HashSet<long>();
        void Edge(int x, int y)
        {
            int lo = Mathf.Min(x, y), hi = Mathf.Max(x, y);
            long key = ((long)lo << 32) | (uint)hi;
            if (!seen.Add(key)) return;
            float length = renderer.transform.TransformVector(vertices[x] - vertices[y]).magnitude;
            if (!ProfileScenarioIntake.TryDiagnosticRatio(length, length, out _)) return;
            a.Add(x); b.Add(y); rest.Add(length);
        }
        for (int sub = 0; sub < source.subMeshCount; sub++)
        {
            if (source.GetTopology(sub) != MeshTopology.Triangles) continue;
            var triangles = source.GetTriangles(sub);
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                Edge(triangles[i], triangles[i + 1]);
                Edge(triangles[i + 1], triangles[i + 2]);
                Edge(triangles[i + 2], triangles[i]);
            }
        }
        return new AuditMesh { Renderer = renderer, Baked = baked, A = a.ToArray(), B = b.ToArray(), Rest = rest.ToArray() };
    }

    void ClearPoseAudits()
    {
        motionAuditSummary = ""; motionAuditCsv = "";
        crossingSummary = ""; crossingCsv = ""; interfaceCsv = ""; headCsv = "";
    }

    void AuditSelectedMotion()
    {
        if (!loaded || selectedClip == 0 || animator == null || !inspection.ValidHumanoid ||
            !clips[selectedClip - 1].humanMotion) return;
        const int count = 17;
        float oldPhase = phase;
        playing = false;
        motionAuditCsv = ""; motionAuditSummary = "";
        var meshes = new List<AuditMesh>();
        var allocated = new List<Mesh>();
        try
        {
            StopGraph(); ResetPose();
            var clip = clips[selectedClip - 1];
            var pairs = new[] {
                (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm),
                (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
                (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm),
                (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand),
                (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg),
                (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
                (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg),
                (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot)
            };
            var bones = pairs.Select(p => (a: animator.GetBoneTransform(p.Item1), b: animator.GetBoneTransform(p.Item2))).ToArray();
            if (bones.Any(p => p.a == null || p.b == null))
                throw new InvalidOperationException("Missing mapped major limb bone.");
            var lengths = bones.Select(p => Vector3.Distance(p.a.position, p.b.position)).ToArray();
            if (lengths.Any(l => !ProfileScenarioIntake.TryDiagnosticRatio(l, l, out _)))
                throw new InvalidOperationException("Invalid rest limb length.");
            var fingerPairs = ProfileScenarioIntake.FingerDiagnosticPairs();
            var fingerBones = fingerPairs.Select(p => (a: animator.GetBoneTransform(p.Item1),
                b: animator.GetBoneTransform(p.Item2))).ToArray();
            var fingerLengths = fingerBones.Select(p => p.a == null || p.b == null ? 0f :
                Vector3.Distance(p.a.position, p.b.position)).ToArray();
            int measuredFingerPairs = fingerLengths.Count(l => ProfileScenarioIntake.TryDiagnosticRatio(l, l, out _));
            foreach (var renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>(false).Where(r => r.enabled))
            {
                var baked = new Mesh();
                allocated.Add(baked);
                meshes.Add(PrepareAuditMesh(renderer, baked));
            }
            if (meshes.Count == 0) throw new InvalidOperationException("No visible skinned meshes to audit.");
            var csv = new StringBuilder("character,asset_set,clip,phase,foot_ik,root_lock,kind,name,checked,invalid,flagged,min_ratio,max_ratio\n");
            int flaggedFrames = 0, invalidFrames = 0;
            float maxLimbDeviation = 0f, maxFingerDeviation = 0f;
            void Row(string kind, string name, int checkedCount, int invalid, int flagged, float min, float max)
            {
                csv.Append(Csv(female ? "F01-B3 v2" : "M03-3")).Append(',').Append(assetSet - 5)
                    .Append(',').Append(Csv(clip.name)).Append(',').Append(Num(phase))
                    .Append(',').Append(applyFootIK ? "1" : "0").Append(',').Append(lockPreviewRoot ? "1" : "0")
                    .Append(',').Append(Csv(kind)).Append(',').Append(Csv(name))
                    .Append(',').Append(checkedCount).Append(',').Append(invalid).Append(',').Append(flagged)
                    .Append(',').Append(checkedCount == 0 ? "" : Num(min)).Append(',')
                    .Append(checkedCount == 0 ? "" : Num(max)).Append('\n');
            }
            for (int i = 0; i < count; i++)
            {
                if (EditorUtility.DisplayCancelableProgressBar("Motion audit",
                    "Sampling pose " + (i + 1) + "/" + count, (float)i / count))
                { motionAuditSummary = "Audit canceled; no partial report retained."; return; }
                // Start each sample from identical rest transforms. This
                // deliberately tests isolated poses, not accumulated RM.
                StopGraph(); ResetPose();
                phase = ProfileScenarioIntake.DiagnosticSamplePhase(i, count);
                Sample();
                bool frameFlag = false, frameInvalid = false;
                for (int j = 0; j < bones.Length; j++)
                {
                    bool ok = ProfileScenarioIntake.TryDiagnosticRatio(lengths[j],
                        Vector3.Distance(bones[j].a.position, bones[j].b.position), out var ratio);
                    bool flag = ok && Mathf.Abs(ratio - 1f) > .05f;
                    if (ok) maxLimbDeviation = Mathf.Max(maxLimbDeviation, Mathf.Abs(ratio - 1f));
                    frameFlag |= flag; frameInvalid |= !ok;
                    Row("limb", pairs[j].Item1 + "-" + pairs[j].Item2, ok ? 1 : 0, ok ? 0 : 1, flag ? 1 : 0, ratio, ratio);
                }
                for (int j = 0; j < fingerBones.Length; j++)
                {
                    var pair = fingerBones[j];
                    float ratio = 0f;
                    bool ok = pair.a != null && pair.b != null &&
                        ProfileScenarioIntake.TryDiagnosticRatio(fingerLengths[j],
                            Vector3.Distance(pair.a.position, pair.b.position), out ratio);
                    bool flag = ok && Mathf.Abs(ratio - 1f) > .05f;
                    if (ok) maxFingerDeviation = Mathf.Max(maxFingerDeviation, Mathf.Abs(ratio - 1f));
                    frameFlag |= flag; frameInvalid |= !ok;
                    Row("finger", fingerPairs[j].Item1 + "-" + fingerPairs[j].Item2,
                        ok ? 1 : 0, ok ? 0 : 1, flag ? 1 : 0, ratio, ratio);
                }
                foreach (var mesh in meshes)
                {
                    mesh.Renderer.BakeMesh(mesh.Baked);
                    var vertices = mesh.Baked.vertices;
                    if (vertices.Length != mesh.Renderer.sharedMesh.vertexCount)
                        throw new InvalidOperationException("Baked vertex count changed.");
                    int invalid = vertices.Count(v => !ProfileScenarioIntake.IsFiniteDiagnostic(v));
                    int checkedCount = 0, flagged = 0;
                    float min = float.PositiveInfinity, max = 0f;
                    for (int j = 0; j < mesh.Rest.Length; j++)
                    {
                        float length = mesh.Renderer.transform.TransformVector(vertices[mesh.A[j]] - vertices[mesh.B[j]]).magnitude;
                        if (!ProfileScenarioIntake.TryDiagnosticRatio(mesh.Rest[j], length, out var ratio))
                        { invalid++; continue; }
                        checkedCount++;
                        min = Mathf.Min(min, ratio); max = Mathf.Max(max, ratio);
                        if (ProfileScenarioIntake.IsDiagnosticStretch(ratio)) flagged++;
                    }
                    frameFlag |= flagged > 0;
                    frameInvalid |= invalid > 0 || checkedCount == 0;
                    Row("mesh", AnimationUtility.CalculateTransformPath(mesh.Renderer.transform, instance.transform), checkedCount, invalid, flagged, min, max);
                }
                if (frameFlag) flaggedFrames++;
                if (frameInvalid) invalidFrames++;
            }
            motionAuditCsv = csv.ToString();
            motionAuditSummary = "Last audit: " + clip.name + " (Foot IK " + (applyFootIK ? "on" : "off") +
                ", root lock " + (lockPreviewRoot ? "on" : "off") + "). " + count + " poses, " + meshes.Count +
                " visible skinned renderers. Flagged poses: " + flaggedFrames + "/" + count +
                "; invalid/unmeasurable poses: " + invalidFrames + "/" + count +
                "; maximum limb length deviation: " + (maxLimbDeviation * 100f).ToString("F1", CultureInfo.InvariantCulture) +
                "%; measurable rest finger pairs: " + measuredFingerPairs + "/" + fingerPairs.Length +
                "; maximum measured finger length deviation: " + (maxFingerDeviation * 100f).ToString("F1", CultureInfo.InvariantCulture) +
                "%. Flags: limb/finger change >5%, edge ratio outside 0.5–2.0. Not a clipping test.";
        }
        catch (Exception ex) { motionAuditCsv = ""; motionAuditSummary = "Audit failed: " + ex.Message; }
        finally
        {
            EditorUtility.ClearProgressBar();
            StopGraph(); ResetPose(); phase = oldPhase;
            foreach (var mesh in allocated) DestroyImmediate(mesh);
            Repaint();
        }
    }

    sealed class CrossingMesh
    {
        public SkinnedMeshRenderer Renderer;
        public Mesh Baked;
        public int[] Indices;
        public string Name;
        public string Group;
    }

    CrossingMesh PrepareCrossingMesh(SkinnedMeshRenderer renderer, string group, List<Mesh> owned)
    {
        var source = renderer.sharedMesh;
        if (source == null) throw new InvalidOperationException("Missing shared mesh: " + renderer.name);
        var indices = new List<int>();
        for (int sub = 0; sub < source.subMeshCount; sub++)
            if (source.GetTopology(sub) == MeshTopology.Triangles)
                indices.AddRange(source.GetTriangles(sub));
        if (indices.Count == 0) throw new InvalidOperationException("No triangle surfaces: " + renderer.name);
        var baked = new Mesh();
        owned.Add(baked);
        return new CrossingMesh { Renderer = renderer, Baked = baked, Indices = indices.ToArray(),
            Name = AnimationUtility.CalculateTransformPath(renderer.transform, instance.transform), Group = group };
    }

    static ProfileSurfaceCrossingAudit.Triangle[] BakeCrossingMesh(CrossingMesh mesh)
    {
        mesh.Renderer.BakeMesh(mesh.Baked);
        var vertices = mesh.Baked.vertices;
        if (vertices.Length != mesh.Renderer.sharedMesh.vertexCount)
            throw new InvalidOperationException("Unexpected baked vertex count: " + mesh.Name);
        var matrix = mesh.Renderer.localToWorldMatrix;
        for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
        var triangles = new ProfileSurfaceCrossingAudit.Triangle[mesh.Indices.Length / 3];
        for (int i = 0; i < triangles.Length; i++)
            triangles[i] = new ProfileSurfaceCrossingAudit.Triangle(vertices[mesh.Indices[3*i]],
                vertices[mesh.Indices[3*i+1]], vertices[mesh.Indices[3*i+2]]);
        return triangles;
    }

    void AuditClothingCrossings()
    {
        if (!loaded || assetSet < 8) return;
        float oldPhase = phase;
        int oldClip = selectedClip;
        playing = false;
        crossingCsv = ""; crossingSummary = ""; interfaceCsv = ""; headCsv = "";
        var owned = new List<Mesh>();
        try
        {
            StopGraph(); ResetPose(); ApplyFeetCoverage();
            int bodyIndex = Array.IndexOf(moduleNames, "Body / other");
            if (bodyIndex < 0) throw new InvalidOperationException("Body renderer group not found.");
            var body = moduleRenderers[bodyIndex].Concat(feetCoverage).OfType<SkinnedMeshRenderer>()
                .Where(r => r.enabled && r.gameObject.activeInHierarchy).Distinct()
                .Select(r => PrepareCrossingMesh(r, "Body / other", owned)).ToArray();
            if (body.Length == 0) throw new InvalidOperationException("Show the body before running the audit.");
            var garments = new List<CrossingMesh>();
            var head = new List<CrossingMesh>();
            for (int i = 0; i < moduleNames.Length; i++)
            {
                if (i == bodyIndex || moduleNames[i] == "Feet coverage") continue;
                bool isHead = ProfileScenarioIntake.IsHeadReviewGroup(moduleNames[i]);
                foreach (var r in moduleRenderers[i].OfType<SkinnedMeshRenderer>()
                    .Where(r => r.enabled && r.gameObject.activeInHierarchy).Distinct())
                    (isHead ? head : garments).Add(PrepareCrossingMesh(r, moduleNames[i], owned));
            }
            if (garments.Count == 0 && head.Count == 0)
                throw new InvalidOperationException("Show at least one skinned clothing or head module.");
            int sampleCount = oldClip == 0 ? 1 : 10;
            string clipName = oldClip == 0 ? "Rest only" : clips[oldClip - 1].name;
            var csv = new StringBuilder("character,asset_set,clip,pose,phase,foot_ik,root_lock,feet_mask,group,renderer,body_valid,body_invalid,garment_valid,garment_invalid,crossing_triangles,body_crossing_triangles\n");
            var interfaces = new StringBuilder("character,asset_set,clip,pose,phase,foot_ik,root_lock,group_a,renderer_a,group_b,renderer_b,valid_a,invalid_a,valid_b,invalid_b,crossing_a,crossing_b\n");
            var headReport = new StringBuilder("character,asset_set,clip,pose,phase,foot_ik,root_lock,group_a,renderer_a,group_b,renderer_b,valid_a,invalid_a,valid_b,invalid_b,crossing_a,crossing_b,a_min_x,a_min_y,a_min_z,a_max_x,a_max_y,a_max_z,b_min_x,b_min_y,b_min_z,b_max_x,b_max_y,b_max_z\n");
            int headRows = 0, headPeak = 0, headFlaggedPoses = 0;
            string headPeakPair = "", headPeakPose = "";
            void AppendCentroidBounds(int hits, Bounds value)
            {
                if (hits == 0) { headReport.Append(",,,,,,"); return; }
                var min = value.min; var max = value.max;
                headReport.Append(',').Append(Num(min.x)).Append(',').Append(Num(min.y)).Append(',').Append(Num(min.z))
                    .Append(',').Append(Num(max.x)).Append(',').Append(Num(max.y)).Append(',').Append(Num(max.z));
            }
            int interfaceRows = 0, interfacePeak = 0;
            int flaggedPoses = 0, invalidPoses = 0, peak = 0, reversePeak = 0;
            string peakPose = "";
            for (int i = 0; i < sampleCount; i++)
            {
                if (EditorUtility.DisplayCancelableProgressBar("Clothing crossing audit",
                    "Sampling pose " + (i + 1) + "/" + sampleCount, (float)i / sampleCount))
                { crossingSummary = "Audit canceled; no partial report retained."; return; }
                StopGraph(); ResetPose();
                selectedClip = i == 0 ? 0 : oldClip;
                phase = i == 0 ? 0f : ProfileScenarioIntake.DiagnosticSamplePhase(i - 1, 9);
                Sample();
                var surface = new ProfileSurfaceCrossingAudit.Surface(body.SelectMany(BakeCrossingMesh));
                if (surface.ValidCount == 0) throw new InvalidOperationException("No usable body triangles.");
                bool invalid = surface.InvalidCount > 0;
                int total = 0, reverseTotal = 0;
                var garmentSurfaces = garments.Select(g => new ProfileSurfaceCrossingAudit.Surface(BakeCrossingMesh(g))).ToArray();
                for (int g = 0; g < garments.Count; g++)
                {
                    var garment = garments[g];
                    var garmentSurface = garmentSurfaces[g];
                    int valid = garmentSurface.ValidCount, invalidTriangles = garmentSurface.InvalidCount;
                    int hits = garmentSurface.CountCrossingTriangles(surface);
                    int reverseHits = surface.CountCrossingTriangles(garmentSurface);
                    total += hits;
                    reverseTotal += reverseHits;
                    invalid |= invalidTriangles > 0 || valid == 0;
                    csv.Append(Csv(female ? "F01-B3 v2" : "M03-3")).Append(',').Append(assetSet - 5)
                        .Append(',').Append(Csv(clipName)).Append(',').Append(i == 0 ? "rest" : "animation")
                        .Append(',').Append(i == 0 ? "" : Num(phase)).Append(',')
                        .Append(applyFootIK ? "1" : "0").Append(',').Append(lockPreviewRoot ? "1" : "0")
                        .Append(',').Append(feetCoverage.Length > 0 && feetCoverage.All(r => !r.enabled) ? "1" : "0")
                        .Append(',').Append(Csv(garment.Group)).Append(',').Append(Csv(garment.Name)).Append(',')
                        .Append(surface.ValidCount).Append(',').Append(surface.InvalidCount).Append(',')
                        .Append(valid).Append(',').Append(invalidTriangles).Append(',').Append(hits).Append(',').Append(reverseHits).Append('\n');
                }
                for (int a = 0; a < garments.Count; a++)
                    for (int b = a + 1; b < garments.Count; b++)
                    {
                        if (!ProfileScenarioIntake.IsWorkwearInterface(garments[a].Group, garments[b].Group)) continue;
                        var sa = garmentSurfaces[a]; var sb = garmentSurfaces[b];
                        int ab = sa.CountCrossingTriangles(sb), ba = sb.CountCrossingTriangles(sa);
                        interfacePeak = Math.Max(interfacePeak, Math.Max(ab, ba));
                        interfaceRows++;
                        interfaces.Append(Csv(female ? "F01-B3 v2" : "M03-3")).Append(',').Append(assetSet - 5)
                            .Append(',').Append(Csv(clipName)).Append(',').Append(i == 0 ? "rest" : "animation")
                            .Append(',').Append(i == 0 ? "" : Num(phase)).Append(',')
                            .Append(applyFootIK ? "1" : "0").Append(',').Append(lockPreviewRoot ? "1" : "0").Append(',')
                            .Append(Csv(garments[a].Group)).Append(',').Append(Csv(garments[a].Name)).Append(',')
                            .Append(Csv(garments[b].Group)).Append(',').Append(Csv(garments[b].Name)).Append(',')
                            .Append(sa.ValidCount).Append(',').Append(sa.InvalidCount).Append(',')
                            .Append(sb.ValidCount).Append(',').Append(sb.InvalidCount).Append(',')
                            .Append(ab).Append(',').Append(ba).Append('\n');
                    }
                var headSurfaces = head.Select(g => new ProfileSurfaceCrossingAudit.Surface(BakeCrossingMesh(g))).ToArray();
                bool headFlag = false;
                void HeadRow(string aGroup, string aName, ProfileSurfaceCrossingAudit.Surface sa,
                    string bGroup, string bName, ProfileSurfaceCrossingAudit.Surface sb)
                {
                    var frame = instance.transform.worldToLocalMatrix;
                    int ab = sa.CountCrossingTriangles(sb, frame, out var aBounds);
                    int ba = sb.CountCrossingTriangles(sa, frame, out var bBounds);
                    int peakCount = Math.Max(ab, ba);
                    if (peakCount > headPeak)
                    {
                        headPeak = peakCount;
                        headPeakPair = aGroup + " / " + aName + " vs " + bGroup + " / " + bName +
                            (ab >= ba ? " (A direction)" : " (B direction)");
                        headPeakPose = i == 0 ? "rest" : Num(phase);
                    }
                    headRows++;
                    headFlag |= ab > 0 || ba > 0;
                    invalid |= sa.InvalidCount > 0 || sb.InvalidCount > 0 || sa.ValidCount == 0 || sb.ValidCount == 0;
                    headReport.Append(Csv(female ? "F01-B3 v2" : "M03-3")).Append(',').Append(assetSet - 5)
                        .Append(',').Append(Csv(clipName)).Append(',').Append(i == 0 ? "rest" : "animation")
                        .Append(',').Append(i == 0 ? "" : Num(phase)).Append(',')
                        .Append(applyFootIK ? "1" : "0").Append(',').Append(lockPreviewRoot ? "1" : "0").Append(',')
                        .Append(Csv(aGroup)).Append(',').Append(Csv(aName)).Append(',')
                        .Append(Csv(bGroup)).Append(',').Append(Csv(bName)).Append(',')
                        .Append(sa.ValidCount).Append(',').Append(sa.InvalidCount).Append(',')
                        .Append(sb.ValidCount).Append(',').Append(sb.InvalidCount).Append(',')
                        .Append(ab).Append(',').Append(ba);
                    AppendCentroidBounds(ab, aBounds);
                    AppendCentroidBounds(ba, bBounds);
                    headReport.Append('\n');
                }
                for (int a = 0; a < head.Count; a++)
                {
                    HeadRow(head[a].Group, head[a].Name, headSurfaces[a],
                        "Body / other", "(combined visible body)", surface);
                    for (int b = a + 1; b < head.Count; b++)
                        if (ProfileScenarioIntake.IsHeadReviewInterface(head[a].Group, head[b].Group))
                            HeadRow(head[a].Group, head[a].Name, headSurfaces[a],
                                head[b].Group, head[b].Name, headSurfaces[b]);
                    for (int b = 0; b < garments.Count; b++)
                        if (ProfileScenarioIntake.IsHeadClothingInterface(head[a].Group, garments[b].Group))
                            HeadRow(head[a].Group, head[a].Name, headSurfaces[a],
                                garments[b].Group, garments[b].Name, garmentSurfaces[b]);
                }
                if (headFlag) headFlaggedPoses++;
                reversePeak = Math.Max(reversePeak, reverseTotal);
                if (total > 0 || reverseTotal > 0) flaggedPoses++;
                if (invalid) invalidPoses++;
                if (total > peak) { peak = total; peakPose = i == 0 ? "rest" : Num(phase); }
            }
            crossingCsv = garments.Count == 0 ? "" : csv.ToString();
            interfaceCsv = interfaceRows == 0 ? "" : interfaces.ToString();
            headCsv = headRows == 0 ? "" : headReport.ToString();
            crossingSummary = "Last crossing audit: " + clipName + ". " + sampleCount + " poses; " +
                garments.Count + " clothing renderers. Poses with crossings: " + flaggedPoses + "/" + sampleCount +
                "; poses with invalid/degenerate triangles: " + invalidPoses + "/" + sampleCount +
                "; peak crossing garment triangles: " + peak + (peak > 0 ? " at " + peakPose : "") +
                "; peak body crossing sum per renderer: " + reversePeak +
                " (a body triangle can be counted against multiple garments). Clothing interface rows: " + interfaceRows +
                "; peak directional interface count: " + interfacePeak + "; head rows: " + headRows +
                "; head poses with crossings: " + headFlaggedPoses + "/" + sampleCount +
                "; peak directional head count: " + headPeak +
                (headPeak > 0 ? " at " + headPeakPose + " (" + headPeakPair + ")" : "") +
                ". Head CSV includes root-local affected triangle centroid bounds, not penetration depth. Zero crossings is not a fit pass.";
        }
        catch (Exception ex)
        {
            crossingCsv = ""; interfaceCsv = ""; headCsv = "";
            crossingSummary = "Crossing audit failed: " + ex.Message;
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            StopGraph(); ResetPose(); selectedClip = oldClip; phase = oldPhase;
            foreach (var mesh in owned) DestroyImmediate(mesh);
            Repaint();
        }
    }

    void ResetPreviewRoot()
    {
        if (instance == null) return;
        instance.transform.localPosition = initialRootPosition;
        instance.transform.localRotation = initialRootRotation;
    }

    void ConfigurePreviewCamera(Rect rect, float viewYaw, float viewZoom, bool head)
    {
        var camera = preview.camera;
        float aspect = rect.width / rect.height;
        var view = bounds;
        if (head && IsHeadVariants)
        {
            // Fixed upper-body crop based on the loaded rest bounds; no
            // sampling, camera-follow or change to the actual model.
            float h = bounds.size.y;
            view = new Bounds(new Vector3(bounds.center.x, bounds.max.y - .15f * h, bounds.center.z),
                new Vector3(.30f * h, .34f * h, .30f * h));
        }
        float radius = view.extents.magnitude;
        camera.orthographic = true;
        camera.orthographicSize = Mathf.Max(view.extents.y * 1.25f, radius / Mathf.Max(.2f, aspect) * 1.12f) / viewZoom;
        camera.nearClipPlane = .01f; camera.farClipPlane = Mathf.Max(10f, radius * 10f);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.09f, .12f, .17f);
        camera.transform.position = view.center + Quaternion.Euler(8f, viewYaw, 0f) * Vector3.back * Mathf.Max(2f, radius * 3f);
        camera.transform.LookAt(view.center);
        preview.lights[0].intensity = 1.2f;
        preview.lights[0].transform.rotation = Quaternion.Euler(35f, 30f, 0f);
        preview.lights[1].intensity = .8f;
        preview.lights[1].transform.rotation = Quaternion.Euler(20f, 210f, 0f);
        preview.ambientColor = new Color(.45f, .45f, .45f);
    }

    void Draw(Rect rect)
    {
        ConfigurePreviewCamera(rect, yaw, zoom, focusHead);
        preview.BeginPreview(rect, GUIStyle.none);
        try { preview.Render(true, false); }
        finally { preview.EndAndDrawPreview(rect); }
    }

    void ConfigureFbx(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) { status = "No local FBX at the displayed path."; return; }
        if (!EditorUtility.DisplayDialog("Local FBX only",
            "Set this local FBX to Humanoid, Create From This Model, import animations and retain bone transforms? Check the mapping and clips in the Inspector after reimport.", "Configure", "Cancel")) return;
        Release();
        try
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.optimizeGameObjects = false;
            importer.SaveAndReimport();
            Load(path);
        }
        catch (Exception ex) { status = "FBX configuration failed: " + ex.Message; }
    }

    void StopGraph()
    {
        if (graph.IsValid()) graph.Destroy();
        graphClip = null;
        if (animator != null) animator.enabled = false;
    }

    void Release()
    {
        playing = false; loaded = false;
        StopGraph();
        RestoreReviewLenses();
        if (instance != null) DestroyImmediate(instance);
        instance = null; animator = null;
        if (temporaryAvatar != null) DestroyImmediate(temporaryAvatar);
        temporaryAvatar = null;
        if (preview != null) { preview.Cleanup(); preview = null; }
        nodes = null; positions = null; rotations = null; scales = null;
        moduleNames = Array.Empty<string>(); moduleRenderers = Array.Empty<Renderer[]>(); selectedModule = 0;
        selectedHair = 0; hairHelmet = false; reducedBeard = false;
        feetCoverage = Array.Empty<Renderer>(); leftBoot = Array.Empty<Renderer>(); rightBoot = Array.Empty<Renderer>(); maskFeet = false;
        clips = Array.Empty<AnimationClip>(); embeddedClips = Array.Empty<AnimationClip>(); selectedClip = 0; phase = 0f;
        repeatMotion = true; applyFootIK = false; lockPreviewRoot = true;
        motionAuditCsv = ""; motionAuditSummary = "";
        crossingCsv = ""; crossingSummary = ""; interfaceCsv = ""; headCsv = "";
        wardrobeReady = false;
        focusHead = false;
        budgetReport = "";
    }
}
