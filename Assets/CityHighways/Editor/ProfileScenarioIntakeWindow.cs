using System;
using System.IO;
using System.Linq;
using CityHighways.Presentation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public sealed class ProfileScenarioIntakeWindow : EditorWindow
{
    int selected, bodyIndex;
    AnimationClip idle, walk, run;
    Vector2 scroll;
    string status = "";
    string mappingCatalogId = "";
    bool attachForCalibration, attachAllImported, restPoseOnly = true;
    static readonly string[] SocketNames = { "HairSocket", "BeardSocket", "MoustacheSocket", "HeadwearSocket", "GlassesSocket" };

    [MenuItem("City Highways/Profile/Scenario V2 Intake")]
    static void Open() => GetWindow<ProfileScenarioIntakeWindow>("Scenario V2 Intake");

    void OnGUI()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { EditorGUILayout.HelpBox("Exit Play Mode before importing or authoring assets.", MessageType.Warning); return; }
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.HelpBox("Local intake only. Existing catalog, profiles and production prefabs remain unchanged.", MessageType.Info);
        var entries = ProfileScenarioIntake.Entries;
        selected = EditorGUILayout.Popup("Source", selected, entries.Select(e => e.Id + " / " + e.Kind).ToArray());
        var entry = entries[selected];
        EditorGUILayout.SelectableLabel(entry.LocalPath, EditorStyles.wordWrappedLabel, GUILayout.Height(38));
        if (GUILayout.Button("Open source in Scenario")) Application.OpenURL(entry.SourceUrl);
        if (GUILayout.Button("Choose downloaded " + entry.Extension.ToUpperInvariant())) Import(entry);
        if (GUILayout.Button("Import folder (exact filenames)")) ImportFolder();
        EditorGUILayout.LabelField("Imported sources", entries.Count(e => AssetDatabase.LoadAssetAtPath<GameObject>(e.LocalPath) != null) + "/" + entries.Count);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(entry.LocalPath);
        EditorGUILayout.LabelField("Imported model", source != null ? "Present" : "Missing");
        if (source != null && GUILayout.Button("Show imported model")) { Selection.activeObject = source; EditorGUIUtility.PingObject(source); }
        if (entry.Kind == ProfileScenarioIntake.Slot.Body && source != null && GUILayout.Button("Configure FBX Humanoid"))
            Configure(entry);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Human Basic Motions / other Humanoid clips", EditorStyles.boldLabel);
        idle = (AnimationClip)EditorGUILayout.ObjectField("Idle", idle, typeof(AnimationClip), false);
        walk = (AnimationClip)EditorGUILayout.ObjectField("Walk", walk, typeof(AnimationClip), false);
        run = (AnimationClip)EditorGUILayout.ObjectField("Run", run, typeof(AnimationClip), false);
        EditorGUILayout.HelpBox("Assign imported Humanoid clips from ignored local art. Each must be non-legacy, loopable and in-place; visual retargeting is a separate check.", MessageType.Info);
        bodyIndex = EditorGUILayout.Popup("Base avatar", bodyIndex, new[] { "M03-3", "F01-B3-v2" });
        var body = entries[bodyIndex];
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Catalog mapping preflight (read-only)", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Target slot", ProfileScenarioIntake.CatalogSlot(entry.Kind));
        mappingCatalogId = EditorGUILayout.TextField("Existing catalog ID", mappingCatalogId);
        if (GUILayout.Button("Check source / catalog compatibility"))
        {
            bool compatible = ProfileScenarioIntake.TryCheckCatalogMapping(entry.Id, mappingCatalogId.Trim(),
                body.Gender, out var error);
            status = compatible ? "Slot and gender compatible. This is not a saved mapping or visual approval." : error;
        }
        if (GUILayout.Button("Audit base Avatar and finger mapping")) Audit(body);
        restPoseOnly = EditorGUILayout.Toggle("Rest-pose fitting (no clips required)", restPoseOnly);
        attachAllImported = EditorGUILayout.Toggle("Add all imported compatible head items", attachAllImported);
        using (new EditorGUI.DisabledScope(attachAllImported))
            attachForCalibration = EditorGUILayout.Toggle("Add selected rigid item (inactive)", attachForCalibration);
        if (GUILayout.Button("Create local socket trial prefab"))
        {
            var items = attachAllImported ? ProfileScenarioIntake.CompatibleRigidEntries(body.Gender)
                .Where(e => AssetDatabase.LoadAssetAtPath<GameObject>(e.LocalPath) != null).ToArray() :
                attachForCalibration ? new[] { entry } : Array.Empty<ProfileScenarioIntake.Entry>();
            Build(body, items);
        }
        EditorGUILayout.HelpBox("Rest-pose trials do not need an animation package. Every accessory is inactive until fitted. Fit one variant at a time in Prefab Mode using its ID-named parent; clothing needs skinning.", MessageType.Info);
        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.None);
        EditorGUILayout.EndScrollView();
    }

    static string FullPath(string relative) => Path.GetFullPath(relative);

    void Import(ProfileScenarioIntake.Entry entry)
    {
        string source = EditorUtility.OpenFilePanel("Select downloaded source", "", entry.Extension);
        if (string.IsNullOrEmpty(source)) return;
        try
        {
            if (!string.Equals(Path.GetExtension(source), "." + entry.Extension, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unexpected file extension.");
            string target = FullPath(entry.LocalPath);
            if (File.Exists(target)) throw new IOException("Target already exists; existing art was not replaced.");
            if (!EditorUtility.DisplayDialog("Import local art", "Copy only this file to " + entry.LocalPath + "?", "Copy", "Cancel")) return;
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(source, target, false);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            status = AssetDatabase.LoadAssetAtPath<GameObject>(entry.LocalPath) != null
                ? "Imported. Inspect geometry and materials before fitting."
                : "Copied but no model GameObject was imported. See Console.";
        }
        catch (Exception ex) { status = ex.Message; }
    }

    void ImportFolder()
    {
        string folder = EditorUtility.OpenFolderPanel("Select folder with ID-named GLB/FBX files", "", "");
        if (string.IsNullOrEmpty(folder)) return;
        var entries = ProfileScenarioIntake.Entries;
        var pending = entries.Where(e => File.Exists(Path.Combine(folder, Path.GetFileName(e.LocalPath))) &&
            !File.Exists(FullPath(e.LocalPath))).ToArray();
        if (pending.Length == 0) { status = "No new exact filenames found. Existing sources are never replaced."; return; }
        if (!EditorUtility.DisplayDialog("Import local sources", "Copy " + pending.Length + " missing files only?", "Copy", "Cancel")) return;
        int copied = 0;
        try
        {
            foreach (var e in pending)
            {
                string target = FullPath(e.LocalPath);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(Path.Combine(folder, Path.GetFileName(e.LocalPath)), target, false);
                copied++;
            }
            status = "Copied " + copied + " files. Check imported model count and Console; copying is not import validation.";
        }
        catch (Exception ex) { status = "Copied " + copied + " files before error: " + ex.Message; }
        finally { AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); }
    }

    void Configure(ProfileScenarioIntake.Entry entry)
    {
        try
        {
            var importer = AssetImporter.GetAtPath(entry.LocalPath) as ModelImporter;
            if (importer == null) throw new InvalidOperationException("Expected a local FBX ModelImporter.");
            if (!EditorUtility.DisplayDialog("Configure local FBX", "Set Humanoid, Create From This Model, import animations and retain bone transforms?", "Configure", "Cancel")) return;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.optimizeGameObjects = false;
            importer.importAnimation = true;
            importer.SaveAndReimport();
            status = "Configured importer; open Rig > Configure to verify mapping and T-pose. Run the audit.";
        }
        catch (Exception ex) { status = ex.Message; }
    }

    static Animator CheckedAnimator(GameObject clone)
    {
        var animators = clone.GetComponentsInChildren<Animator>(true);
        if (animators.Length != 1 || !ProfileScenarioIntake.TryGetHead(animators[0], out _))
            throw new InvalidOperationException("Expected exactly one valid Humanoid Animator with a mapped Head.");
        return animators[0];
    }

    static GameObject LoadModel(ProfileScenarioIntake.Entry body)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(body.LocalPath);
        if (model == null) throw new InvalidOperationException("Missing local model: " + body.LocalPath);
        return model;
    }

    void Audit(ProfileScenarioIntake.Entry body)
    {
        Scene scene = default;
        try
        {
            var model = LoadModel(body);
            scene = EditorSceneManager.NewPreviewScene();
            var clone = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            var animator = CheckedAnimator(clone);
            int mapped = 0, fingers = 0;
            for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
            {
                if (animator.GetBoneTransform((HumanBodyBones)i) == null) continue;
                mapped++;
                if (i >= (int)HumanBodyBones.LeftThumbProximal && i <= (int)HumanBodyBones.RightLittleDistal) fingers++;
            }
            status = "Valid Humanoid Avatar. Mapped human bones: " + mapped + "; fingers: " + fingers + "/30. " +
                "This checks mapping only, not skin weights or animation quality.";
        }
        catch (Exception ex) { status = ex.Message; }
        finally { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); }
    }

    static bool LocalClip(AnimationClip clip) => ProfileScenarioIntake.ValidHumanoidClip(clip) &&
        AssetDatabase.GetAssetPath(clip).StartsWith("Assets/CityHighwaysLicensedArt/", StringComparison.Ordinal) &&
        AnimationUtility.GetAnimationClipSettings(clip).loopTime;

    void Build(ProfileScenarioIntake.Entry body, ProfileScenarioIntake.Entry[] items)
    {
        Scene scene = default;
        string controllerPath = null;
        bool saved = false;
        try
        {
            if (!restPoseOnly && (!LocalClip(idle) || !LocalClip(walk) || !LocalClip(run)))
                throw new InvalidOperationException("Assign three valid looping Humanoid clips from the ignored local art folder.");
            var model = LoadModel(body);
            var itemModels = new GameObject[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (!item.Fits(body.Gender) || !ProfileScenarioIntake.TryRigidBone(item.Kind, out _))
                    throw new InvalidOperationException("Select a compatible head accessory. Clothing requires skinning first.");
                var itemModel = LoadModel(item);
                itemModels[i] = itemModel;
                if (itemModel.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length != 0 ||
                    itemModel.GetComponentsInChildren<Animator>(true).Length != 0 ||
                    itemModel.GetComponentsInChildren<MonoBehaviour>(true).Length != 0 ||
                    itemModel.GetComponentsInChildren<MeshRenderer>(true).Length == 0)
                    throw new InvalidOperationException("Expected a static accessory without skinning, Animator or runtime scripts.");
            }
            scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject(body.Id + "_SocketTrial");
            SceneManager.MoveGameObjectToScene(root, scene);
            var clone = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            clone.transform.SetParent(root.transform, false);
            var animator = CheckedAnimator(clone);
            ProfileScenarioIntake.TryGetHead(animator, out var head);
            foreach (var name in SocketNames)
            {
                if (head.Find(name) != null) throw new InvalidOperationException("Socket already exists: " + name);
                var socket = new GameObject(name).transform;
                socket.SetParent(head, false);
            }
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                string socketName = item.Kind + "Socket";
                var socket = head.Find(socketName);
                if (socket == null) throw new InvalidOperationException("Missing socket: " + socketName);
                var variant = new GameObject(item.Id);
                variant.transform.SetParent(socket, false);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(itemModels[i], scene);
                instance.transform.SetParent(variant.transform, false);
                variant.SetActive(false);
            }
            string folder = ProfileScenarioIntake.Root + "Trials";
            Directory.CreateDirectory(FullPath(folder));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (!restPoseOnly)
            {
            controllerPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + body.Id + "_Locomotion.controller");
            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            if (controller == null) throw new InvalidOperationException("Could not create controller.");
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            var state = controller.CreateBlendTreeInController("Locomotion", out var tree);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 1f);
            tree.AddChild(run, 2f);
            controller.layers[0].stateMachine.defaultState = state;
            animator.runtimeAnimatorController = controller;
            }
            else animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.fireEvents = false;
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + root.name + ".prefab");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            if (prefab == null) throw new InvalidOperationException("Could not save local trial prefab.");
            saved = true;
            AssetDatabase.SaveAssets();
            Selection.activeObject = prefab;
            status = "Local trial saved: " + path + ". " + items.Length + " inactive accessories. Fit one at a time in Prefab Mode. " +
                (restPoseOnly ? "Rest pose only." : "Check Speed 0/1/2 and foot sliding.");
        }
        catch (Exception ex) { status = ex.Message; }
        finally
        {
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            if (!saved && controllerPath != null) AssetDatabase.DeleteAsset(controllerPath);
        }
    }
}
