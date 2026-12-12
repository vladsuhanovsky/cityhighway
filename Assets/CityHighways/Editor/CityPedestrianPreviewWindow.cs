using CityHighways.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class CityPedestrianPreviewWindow : EditorWindow
{
    City3DScene owner, snapshotScene;
    CityPedestrianGraph endpoints;
    CityPedestrianCrosswalk[] crossings;
    City3DScene crossingScene;
    int from, to = 1, crossingIndex;
    string status = "";
    string reportScenario = "", reportStatus = "";
    Vector2 scroll;
    bool showRoute = true, showWaypoints = true;
    bool requireClearance, continuous;
    CityPedestrianAvatarPreview drawnPreview;
    Vector3[] route;
    int drawnVersion = -1, auditedVersion = -1;
    CityPedestrianAvatarPreview auditedPreview;
    PedestrianConnectorIssue[] segmentIssues;
    string auditStatus = "";
    Vector2 auditScroll;

    void DrawRoute(SceneView view)
    {
        var preview = owner?.NavigationPreview;
        if (!showRoute || !EditorApplication.isPlaying || owner != City3DScene.ActiveScene ||
            preview == null || preview.Root == null || Event.current.type != EventType.Repaint) return;
        if (!ReferenceEquals(drawnPreview,preview) || drawnVersion != preview.RouteVersion)
        {
            drawnPreview = preview;
            drawnVersion = preview.RouteVersion;
            route = preview.CopyRoutePoints();
        }
        if (route == null || route.Length < 2) return;
        using (new Handles.DrawingScope(new Color(.2f,.85f,1f)))
        {
            // Exact world-space path, no artificial lifting or smoothing.
            Handles.DrawAAPolyLine(3f,route);
            if (showWaypoints)
                for (int i = 1; i < route.Length-1; i++)
                    Handles.DotHandleCap(0,route[i],Quaternion.identity,
                        HandleUtility.GetHandleSize(route[i])*.035f,EventType.Repaint);
        }
        if (ReferenceEquals(auditedPreview,preview) && auditedVersion == preview.RouteVersion && segmentIssues != null &&
            segmentIssues.Length == route.Length-1)
            using (new Handles.DrawingScope(new Color(1f,.3f,.18f)))
                for (int i = 0; i < segmentIssues.Length; i++)
                    if (segmentIssues[i] != PedestrianConnectorIssue.None)
                        Handles.DrawAAPolyLine(5f,route[i],route[i+1]);
        DrawEndpoint(route[0],preview.Reversed ? "Destination" : "Start",
            preview.Reversed ? Color.yellow : Color.green);
        DrawEndpoint(route[route.Length-1],preview.Reversed ? "Start" : "Destination",
            preview.Reversed ? Color.green : Color.yellow);
    }

    static void DrawEndpoint(Vector3 point,string label,Color color)
    {
        using (new Handles.DrawingScope(color))
        {
            Handles.DotHandleCap(0,point,Quaternion.identity,
                HandleUtility.GetHandleSize(point)*.075f,EventType.Repaint);
            Handles.Label(point,label);
        }
    }

    [MenuItem("City Highways/Profile/Navigation Preview (Play Mode)")]
    static void Open() => GetWindow<CityPedestrianPreviewWindow>("Navigation Preview");

    void OnEnable()
    {
        EditorApplication.update += Tick;
        SceneView.duringSceneGui += DrawRoute;
    }
    void OnDisable()
    {
        EditorApplication.update -= Tick;
        SceneView.duringSceneGui -= DrawRoute;
        Stop();
    }

    void Tick()
    {
        if (owner != null && (!EditorApplication.isPlaying || City3DScene.ActiveScene != owner))
            Stop();
        if (snapshotScene != City3DScene.ActiveScene || !EditorApplication.isPlaying)
        { endpoints = null; snapshotScene = null; }
        if (crossingScene != City3DScene.ActiveScene || !EditorApplication.isPlaying)
        { crossings = null; crossingScene = null; }
        if (owner != null)
        {
            Repaint();
            if (showRoute) SceneView.RepaintAll();
        }
    }

    void Stop()
    {
        owner?.StopNavigationPreview();
        owner = null;
        drawnPreview = null;
        route = null;
        drawnVersion = auditedVersion = -1;
        auditedPreview = null;
        segmentIssues = null;
        auditStatus = "";
        reportStatus = "";
        SceneView.RepaintAll();
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox("Editor-only diagnostic avatar. Start a local 3D game with a profile and pedestrians enabled. " +
            "Proposed paths are NOT certified sidewalks; ordinary walker is unchanged unless explicitly adopted or exclusive mode is enabled. " +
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
            requireClearance = EditorGUILayout.Toggle("Exclude flagged segments",requireClearance);
            if (requireClearance)
                EditorGUILayout.HelpBox("Find a route using only edges passing the conservative snapshot audit. No fallback to unchecked edges.",MessageType.Info);
            bool validIds = endpoints != null && from >= 0 && to >= 0 &&
                from < endpoints.NodeCount && to < endpoints.NodeCount && from != to;
            if (endpoints != null && !validIds)
                EditorGUILayout.HelpBox("Choose two distinct endpoint IDs inside this snapshot.",MessageType.Info);
            using (new EditorGUI.DisabledScope(!validIds || snapshotScene != city))
                if (GUILayout.Button("Start diagnostic route"))
                {
                    Stop();
                    // The city rechecks the exact endpoints against a fresh snapshot.
                    if (city.TryStartNavigationPreview(endpoints,from,to,requireClearance,out var diagnostic))
                        owner = city;
                    status = diagnostic;
                }
            using (new EditorGUI.DisabledScope(city == null || city.NavigationPreview != null))
                if (GUILayout.Button("Adopt current profile without relocation"))
                {
                    if (city.TryAdoptProfileNavigation(out var diagnostic))
                    {
                        owner = city;
                        continuous = true;
                    }
                    status = diagnostic;
                }
            EditorGUILayout.HelpBox("Handoff requires a unique original endpoint or an unambiguous original edge in the current location. No snapping; curved terrain, overlapping lanes or blocked geometry may prevent adoption. A refused handoff leaves the ordinary avatar unchanged.",MessageType.Info);
            continuous = EditorGUILayout.Toggle("Continue after arrival",continuous);
            using (new EditorGUI.DisabledScope(endpoints == null || snapshotScene != city ||
                from < 0 || from >= endpoints.NodeCount))
                if (GUILayout.Button("Choose reachable destination and start"))
                {
                    Stop();
                    // Automatic selection always uses the clearance filter.
                    if (city.TryStartAutomaticNavigationPreview(endpoints,from,continuous,out int selected,out var diagnostic))
                    {
                        to = selected;
                        owner = city;
                    }
                    status = diagnostic;
                }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Painted crosswalk trial",EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Traffic must be disabled. Only the exact painted crossing is sampled; approaches are not connected.",MessageType.Info);
            if (GUILayout.Button("Refresh painted crosswalks"))
            {
                crossings = city.GetPaintedCrosswalks();
                crossingScene = city;
                crossingIndex = 0;
                status = crossings.Length + " captured painted crosswalks.";
            }
            if (crossings != null && crossings.Length > 0 && crossingScene == city)
            {
                var labels = new string[crossings.Length];
                for (int i=0;i<crossings.Length;i++)
                    labels[i]=i + ": " + crossings[i].Location + " / " + (crossings[i].RoadTarget ?? "ambiguous arm");
                crossingIndex = EditorGUILayout.Popup("Crosswalk",crossingIndex,labels);
                using (new EditorGUI.DisabledScope(city.ShowTraffic || !crossings[crossingIndex].HasUniqueRoad))
                    if (GUILayout.Button("Start crosswalk preview"))
                    {
                        Stop();
                        if (city.TryStartCrosswalkPreview(crossings[crossingIndex]))
                        { owner=city; status="Crosswalk preview running with traffic off."; }
                        else status="Crosswalk blocked, stale, closed, or profile unavailable.";
                    }
            }
        }
        var preview = owner?.NavigationPreview;
        if (preview != null)
        {
            EditorGUILayout.LabelField("State",preview.Blocked ? "Blocked" : preview.Arrived ? "Arrived" : preview.Paused ? "Paused" : "Moving");
            EditorGUILayout.HelpBox(owner.NavigationPreviewStatus,MessageType.Info);
            EditorGUILayout.LabelField("Journey mode",owner.NavigationPreviewContinuous ? "Continuous" : "One shot");
            if (owner.NavigationPreviewContinuous && preview.Arrived && !preview.Blocked)
                EditorGUILayout.LabelField("Arrival dwell",preview.ArrivalWait.ToString("F2") + " / " +
                    CityPedestrianAvatarPreview.DestinationDwellSeconds.ToString("F2") + " s");
            EditorGUILayout.LabelField("Route version",preview.RouteVersion.ToString());
            if (owner.NavigationPreviewContinuous)
                EditorGUILayout.LabelField("Recent origins",owner.NavigationRecentLocations);
            EditorGUILayout.LabelField("Successful replans",owner.NavigationReplanSuccesses +
                " / " + owner.NavigationReplanAttempts);
            if (owner.NavigationReplanAttempts > 0)
                EditorGUILayout.LabelField("Replan elapsed time (ms)",
                    owner.NavigationLastReplanMilliseconds.ToString("F2") + " last / " +
                    owner.NavigationPeakReplanMilliseconds.ToString("F2") + " peak");
            var sample = owner.LastNavigationReplanSample;
            if (sample != null)
            {
                string Phase(double ms) => ms < 0d ? "not reached" : ms.ToString("F2") + " ms";
                EditorGUILayout.LabelField("Last replan: graph",Phase(sample.graphMs));
                EditorGUILayout.LabelField("Obstacle collection",Phase(sample.obstaclesMs));
                EditorGUILayout.LabelField("Network construction",Phase(sample.networkMs));
                EditorGUILayout.LabelField("Route search / playback",Phase(sample.searchMs));
                EditorGUILayout.LabelField("Route handoff",Phase(sample.handoffMs));
                EditorGUILayout.LabelField("Network nodes / edges / obstacles",
                    sample.networkNodes + " / " + sample.networkEdges + " / " + sample.obstacleCount);
                reportScenario = EditorGUILayout.TextField("Scenario (seed / quality)",reportScenario);
                if (GUILayout.Button("Export navigation replan report (JSON)"))
                {
                    var path = EditorUtility.SaveFilePanel("Navigation replan report","","navigation-replans","json");
                    if (!string.IsNullOrEmpty(path))
                    {
                        try
                        {
                            var json = owner.BuildNavigationReplanReport(reportScenario);
                            if (string.IsNullOrEmpty(json)) reportStatus = "No replan samples available.";
                            else
                            {
                                System.IO.File.WriteAllText(path,json);
                                reportStatus = "Report saved.";
                            }
                        }
                        catch (System.Exception ex) { reportStatus = "Export failed: " + ex.Message; }
                    }
                }
                if (!string.IsNullOrEmpty(reportStatus)) EditorGUILayout.HelpBox(reportStatus,MessageType.Info);
            }
            bool observe = EditorGUILayout.Toggle("Use game HUD camera",owner.NavigationPreviewObservationEnabled);
            if (observe != owner.NavigationPreviewObservationEnabled)
            {
                owner.SetNavigationPreviewObservation(observe);
                if (owner.NavigationPreview == null) { Stop(); status = "Exclusive trial ended."; return; }
            }
            bool exclusive = EditorGUILayout.Toggle("Use as sole profile avatar (trial)",owner.NavigationPreviewExclusiveProfile);
            if (exclusive != owner.NavigationPreviewExclusiveProfile)
            {
                if (!owner.SetNavigationPreviewExclusiveProfile(exclusive))
                    status = "Exclusive trial requires an automatic preview and a verified local profile seat.";
                if (owner.NavigationPreview == null) { Stop(); status = "Exclusive trial ended."; return; }
            }
            if (owner.NavigationPreviewExclusiveProfile)
                EditorGUILayout.HelpBox("Ordinary profile binding suspended; generic pedestrians remain. Disabling ends the preview and restores ordinary profile on the next city tick. This is a deliberate visual mode switch, not continuous handoff.",MessageType.Warning);
            if (owner.NavigationPreviewObservationEnabled)
                EditorGUILayout.HelpBox("Use Follow navigation preview in the game HUD. Walk and portrait controls remain in the diagnostic window or ordinary walker mode respectively.",MessageType.Info);
            if (preview.Blocked && GUILayout.Button("Retry from current position"))
                owner.TryReplanNavigationPreview();
            EditorGUI.BeginChangeCheck();
            showRoute = EditorGUILayout.Toggle("Scene route overlay",showRoute);
            showWaypoints = EditorGUILayout.Toggle("Intermediate points",showWaypoints);
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
            EditorGUILayout.LabelField("Route distance",preview.Distance.ToString("F4") +
                " / " + preview.Length.ToString("F4") + " world units");
            EditorGUILayout.LabelField("Route position",(preview.Progress*100f).ToString("F1") + "%");
            if (GUILayout.Button("Audit current route clearance"))
            {
                auditedPreview = preview;
                auditedVersion = preview.RouteVersion;
                segmentIssues = null;
                if (owner.TryAuditNavigationPreview(out var issues))
                {
                    segmentIssues = issues;
                    int flagged = 0;
                    foreach (var issue in issues)
                        if (issue != PedestrianConnectorIssue.None) flagged++;
                    auditStatus = flagged + " / " + issues.Length + " segments flagged.";
                }
                else auditStatus = "Audit unavailable (geometry or workload limit).";
                SceneView.RepaintAll();
            }
            if (ReferenceEquals(auditedPreview,preview) && auditedVersion == preview.RouteVersion)
            {
                EditorGUILayout.HelpBox(auditStatus +
                    " Snapshot only; re-run after scene changes. Hub/legacy lanes may be flagged. " +
                    "No sidewalk certification.",MessageType.Info);
                if (segmentIssues != null)
                {
                    auditScroll = EditorGUILayout.BeginScrollView(auditScroll,GUILayout.MaxHeight(140));
                    for (int i = 0; i < segmentIssues.Length; i++)
                        if (segmentIssues[i] != PedestrianConnectorIssue.None)
                            EditorGUILayout.LabelField("Segment " + i + " - " + (i+1),segmentIssues[i].ToString());
                    EditorGUILayout.EndScrollView();
                }
            }
            using (new EditorGUI.DisabledScope(preview.Blocked))
            {
                if (GUILayout.Button(preview.Paused ? "Resume" : "Pause")) preview.SetPaused(!preview.Paused);
                if (GUILayout.Button("Reverse")) preview.Reverse();
            }
            if (GUILayout.Button("Select preview in Hierarchy") && preview.Root != null)
                Selection.activeGameObject = preview.Root;
            if (preview.IsAdopted)
            {
                if (preview.QueuedReturnAttemptsRemaining > 0)
                {
                    EditorGUILayout.LabelField("Return attempts remaining",preview.QueuedReturnAttemptsRemaining.ToString());
                    if (GUILayout.Button("Cancel queued return")) owner.CancelNavigationReturn();
                }
                else
                {
                    using (new EditorGUI.DisabledScope(preview.Blocked))
                        if (GUILayout.Button("Return at next suitable arrival"))
                        {
                            if (!owner.RequestNavigationReturn()) status = "Return request unavailable.";
                        }
                }
                if (!string.IsNullOrEmpty(owner.NavigationReturnStatus))
                    EditorGUILayout.HelpBox(owner.NavigationReturnStatus,MessageType.Info);
                if (GUILayout.Button("Return adopted profile without relocation"))
                {
                    bool returned = owner.TryReturnAdoptedProfile(out var diagnostic);
                    if (returned) Stop();
                    status = diagnostic;
                    if (returned) return;
                }
                EditorGUILayout.HelpBox("Return requires an exact position on one open original lane that clears the fresh audit. On refusal the autonomous avatar is unchanged. Stop preview remains an unconditional exit and may relocate the ordinary avatar.",MessageType.Info);
            }
            if (GUILayout.Button("Stop preview")) { Stop(); status = "Stopped."; }
        }
        else if (owner != null)
        {
            string outcome = owner.NavigationReturnStatus;
            Stop();
            status = string.IsNullOrEmpty(outcome) ? "Preview ended or route became unavailable." : outcome;
        }
        EditorGUILayout.HelpBox(status,MessageType.None);
    }
}
