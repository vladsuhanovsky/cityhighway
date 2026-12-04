using CityHighways.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class CityPedestrianPreviewWindow : EditorWindow
{
    City3DScene owner, snapshotScene;
    CityPedestrianGraph endpoints;
    int from, to = 1;
    string status = "";
    Vector2 scroll;

    [MenuItem("City Highways/Profile/Navigation Preview (Play Mode)")]
    static void Open() => GetWindow<CityPedestrianPreviewWindow>("Navigation Preview");

    void OnEnable() => EditorApplication.update += Tick;
    void OnDisable()
    {
        EditorApplication.update -= Tick;
        Stop();
    }

    void Tick()
    {
        if (owner != null && (!EditorApplication.isPlaying || City3DScene.ActiveScene != owner))
            Stop();
        if (snapshotScene != City3DScene.ActiveScene || !EditorApplication.isPlaying)
        { endpoints = null; snapshotScene = null; }
        if (owner != null) Repaint();
    }

    void Stop()
    {
        owner?.StopNavigationPreview();
        owner = null;
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox("Editor-only diagnostic avatar. Start a local 3D game with a profile and pedestrians enabled. " +
            "Proposed paths are NOT certified sidewalks; the ordinary player walker remains unchanged. " +
            "Use Scene View to inspect the separate NAVIGATION PREVIEW object. Closing this window removes it.",MessageType.Warning);
        var city = City3DScene.ActiveScene;
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || city == null))
        {
            if (GUILayout.Button("Refresh existing lane endpoints"))
            {
                endpoints = city.TryGetNavigationPreviewGraph(out var graph) ? graph : null;
                snapshotScene = endpoints == null ? null : city;
                status = endpoints == null ? "No current pedestrian snapshot." : "Choose endpoint IDs from this snapshot.";
            }
            from = EditorGUILayout.IntField("From node",from);
            to = EditorGUILayout.IntField("To node",to);
            if (endpoints != null)
            {
                EditorGUILayout.LabelField("Endpoints",endpoints.NodeCount.ToString());
                scroll = EditorGUILayout.BeginScrollView(scroll,GUILayout.MaxHeight(180));
                for (int i = 0; i < endpoints.NodeCount; i++)
                    if (endpoints.TryGetNode(i,out var point,out var location))
                        EditorGUILayout.LabelField(i + ": " + location,point.ToString("F3"));
                EditorGUILayout.EndScrollView();
            }
            using (new EditorGUI.DisabledScope(endpoints == null || snapshotScene != city))
                if (GUILayout.Button("Start diagnostic route"))
                {
                    Stop();
                    // The city rechecks the exact endpoints against a fresh snapshot.
                    if (city.TryStartNavigationPreview(endpoints,from,to))
                    { owner = city; status = "Preview running. Inspect geometry before accepting any route."; }
                    else status = "Route unavailable, snapshot changed, or validated profile model missing.";
                }
        }
        var preview = owner?.NavigationPreview;
        if (preview != null)
        {
            EditorGUILayout.LabelField("State",preview.Arrived ? "Arrived" : preview.Paused ? "Paused" : "Moving");
            EditorGUILayout.LabelField("Route position",(preview.Progress*100f).ToString("F1") + "%");
            if (GUILayout.Button(preview.Paused ? "Resume" : "Pause")) preview.SetPaused(!preview.Paused);
            if (GUILayout.Button("Reverse")) preview.Reverse();
            if (GUILayout.Button("Select preview in Hierarchy") && preview.Root != null)
                Selection.activeGameObject = preview.Root;
            if (GUILayout.Button("Stop preview")) { Stop(); status = "Stopped."; }
        }
        else if (owner != null) { owner = null; status = "Preview ended or route became unavailable."; }
        EditorGUILayout.HelpBox(status,MessageType.None);
    }
}
