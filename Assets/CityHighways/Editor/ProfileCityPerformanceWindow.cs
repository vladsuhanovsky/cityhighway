using System;
using System.IO;
using CityHighways.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class ProfileCityPerformanceWindow : EditorWindow
{
    const double CaptureSeconds = 10d;

    [Serializable]
    sealed class CaptureFile
    {
        public int Version = 1;
        public string Scenario, City, UnityVersion, Gpu;
        public int GraphicsQuality, Width, Height, VSync, TargetFps;
        public bool BodyLodBound;
        public ProfileCityPerformanceCapture.Report Metrics;
    }

    [SerializeField] string scenario = "";
    CaptureFile baseline, candidate, pending;
    ProfileCityPerformanceCapture capture;
    City3DScene scene;
    CityProfileWalker walker;
    City3DFrameMonitor monitor;
    double start;
    bool asBaseline;
    string status = "";
    Vector2 scroll;

    [MenuItem("City Highways/Profile/City Humanoid Performance")]
    static void Open() => GetWindow<ProfileCityPerformanceWindow>("Humanoid Performance");

    void OnEnable() => EditorApplication.update += Tick;
    void OnDisable()
    {
        EditorApplication.update -= Tick;
        Stop(false);
    }

    void Tick()
    {
        if (capture == null) return;
        if (!EditorApplication.isPlaying || City3DScene.ActiveScene != scene ||
            scene.ActiveProfilePerformanceWalker != walker || monitor == null ||
            Screen.width != pending.Width || Screen.height != pending.Height ||
            QualitySettings.vSyncCount != pending.VSync || Application.targetFrameRate != pending.TargetFps ||
            scene.GraphicsQuality != pending.GraphicsQuality || walker.HasScenarioBodyLod != pending.BodyLodBound ||
            EditorApplication.isPaused)
        {
            capture.Invalidate();
            Stop(true);
            return;
        }
        if (Time.realtimeSinceStartupAsDouble - start >= CaptureSeconds) Stop(true);
        Repaint();
    }

    void Begin(bool storeBaseline)
    {
        if (capture != null || string.IsNullOrWhiteSpace(scenario)) return;
        var active = City3DScene.ActiveScene;
        var local = active?.ActiveProfilePerformanceWalker;
        var frameMonitor = active?.FrameMonitor;
        if (!EditorApplication.isPlaying || local == null || frameMonitor == null || frameMonitor.IsWarmingUp)
        { status = "Start a local Humanoid city trial and let the scene settle."; return; }
        var collector = new ProfileCityPerformanceCapture();
        if (!local.TryBeginPerformanceCapture(collector))
        { status = "No active experimental Humanoid, or another capture is running."; return; }
        scene = active; walker = local; monitor = frameMonitor;
        pending = new CaptureFile
        {
            Scenario = scenario.Trim(), City = active.CityName, GraphicsQuality = active.GraphicsQuality,
            UnityVersion = Application.unityVersion, Gpu = SystemInfo.graphicsDeviceName,
            Width = Screen.width, Height = Screen.height,
            VSync = QualitySettings.vSyncCount, TargetFps = Application.targetFrameRate,
            BodyLodBound = local.HasScenarioBodyLod
        };
        start = Time.realtimeSinceStartupAsDouble;
        asBaseline = storeBaseline;
        capture = collector;
        monitor.FrameRecorded += capture.RecordFrame;
        status = "Measuring; keep map, zoom and observation camera unchanged.";
    }

    void Stop(bool retain)
    {
        if (capture == null) return;
        if (monitor != null) monitor.FrameRecorded -= capture.RecordFrame;
        walker?.EndPerformanceCapture(capture);
        if (retain)
        {
            pending.Metrics = capture.Finish(Time.realtimeSinceStartupAsDouble - start);
            if (asBaseline) baseline = pending; else candidate = pending;
            status = pending.Metrics.HasEnoughSamples ? "Capture finished." :
                "Incomplete or interrupted capture; repeat before comparing.";
        }
        capture = null; scene = null; walker = null; monitor = null; pending = null;
        Repaint();
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox("Compare the same city, seed, owned outfit, camera, viewport and workload. " +
            "Capture for 10 seconds after the scene settles. Export baseline before restarting Play Mode. " +
            "FPS is whole-city frame timing; animation duration is measured CPU wall time. " +
            "Enabled geometry is not GPU-visible triangle count.", MessageType.Info);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        using (new EditorGUI.DisabledScope(capture != null))
        {
            scenario = EditorGUILayout.TextField("Scenario / seed / view", scenario);
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || string.IsNullOrWhiteSpace(scenario)))
            {
                if (GUILayout.Button("Capture baseline (10 s)")) Begin(true);
                if (GUILayout.Button("Capture candidate (10 s)")) Begin(false);
            }
            if (GUILayout.Button("Load baseline JSON...")) LoadBaseline();
        }
        if (capture != null)
        {
            EditorGUILayout.LabelField("Elapsed", (Time.realtimeSinceStartupAsDouble - start).ToString("F1") + " / 10 s");
            if (GUILayout.Button("Cancel capture")) { Stop(false); status = "Cancelled."; }
        }
        EditorGUILayout.HelpBox(status, MessageType.None);
        DrawReport("Baseline", baseline);
        DrawReport("Candidate", candidate);
        if (baseline != null && candidate != null && baseline.Metrics != null && candidate.Metrics != null)
        {
            if (Comparable(baseline, candidate))
            {
                EditorGUILayout.LabelField("Candidate minus baseline", EditorStyles.boldLabel);
                var a = baseline.Metrics; var b = candidate.Metrics;
                EditorGUILayout.LabelField("Estimated FPS", (b.EstimatedFps - a.EstimatedFps).ToString("+0.00;-0.00;0"));
                EditorGUILayout.LabelField("P95 frame ms", (b.P95FrameMs - a.P95FrameMs).ToString("+0.00;-0.00;0"));
                EditorGUILayout.LabelField("Enabled triangles delta (min / max)",
                    $"{b.MinEnabledTriangles - a.MinEnabledTriangles:+0;-0;0} / {b.MaxEnabledTriangles - a.MaxEnabledTriangles:+0;-0;0}");
                EditorGUILayout.LabelField("Animation CPU ms / second",
                    (b.TotalAnimationMs / b.DurationSeconds - a.TotalAnimationMs / a.DurationSeconds).ToString("+0.000;-0.000;0"));
                EditorGUILayout.HelpBox("Manual A/B comparison only. Match camera and workload; check the actual LOD distributions below each report. Repeat runs to distinguish noise from improvement.", MessageType.Info);
            }
            else EditorGUILayout.HelpBox("Reports have incomplete samples or different recorded conditions. No comparison computed.", MessageType.Warning);
        }
        EditorGUILayout.EndScrollView();
    }

    static bool Valid(CaptureFile file)
    {
        var m = file?.Metrics;
        return file != null && file.Version == 1 && !string.IsNullOrWhiteSpace(file.Scenario) &&
            m != null && m.HasEnoughSamples && m.DurationSeconds >= 10d && m.DurationSeconds <= 12d &&
            m.Frames <= ProfileCityPerformanceCapture.MaxFrames &&
            m.MeanFrameMs > 0 && !double.IsInfinity(m.MeanFrameMs) &&
            m.P95FrameMs > 0 && !double.IsInfinity(m.P95FrameMs) &&
            m.EstimatedFps > 0 && !double.IsInfinity(m.EstimatedFps) &&
            m.TotalAnimationMs >= 0 && !double.IsInfinity(m.TotalAnimationMs) &&
            m.MotionLevels != null && m.MotionLevels.Length == 3 &&
            m.BodyLevels != null && m.BodyLevels.Length == 3;
    }

    static bool Comparable(CaptureFile a, CaptureFile b) =>
        Valid(a) && Valid(b) && a.Scenario == b.Scenario && a.City == b.City &&
        a.GraphicsQuality == b.GraphicsQuality && a.Width == b.Width && a.Height == b.Height &&
        a.UnityVersion == b.UnityVersion && a.Gpu == b.Gpu && a.VSync == b.VSync && a.TargetFps == b.TargetFps;

    void DrawReport(string label, CaptureFile file)
    {
        if (file?.Metrics == null) return;
        var m = file.Metrics;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(label + " — " + file.City, EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Scenario", file.Scenario);
        EditorGUILayout.LabelField("Body LOD bound", file.BodyLodBound ? "Yes" : "No");
        EditorGUILayout.LabelField("Window / frames", m.DurationSeconds.ToString("F2") + " s / " + m.Frames);
        EditorGUILayout.LabelField("Estimated FPS / P95 / P99", $"{m.EstimatedFps:F2} / {m.P95FrameMs:F2} ms / {m.P99FrameMs:F2} ms");
        EditorGUILayout.LabelField("Route updates / samples", $"{m.RouteUpdates} / {m.AnimationSamples} (portrait: {m.PortraitSamples})");
        EditorGUILayout.LabelField("Samples per second", m.AnimationSamplesPerSecond.ToString("F2"));
        EditorGUILayout.LabelField("Animation ms (mean / max)", $"{m.MeanAnimationMs:F3} / {m.MaxAnimationMs:F3}");
        EditorGUILayout.LabelField("Enabled triangles (min / max)", $"{m.MinEnabledTriangles} / {m.MaxEnabledTriangles}");
        EditorGUILayout.LabelField("Enabled renderers (min / max)", $"{m.MinEnabledRenderers} / {m.MaxEnabledRenderers}");
        EditorGUILayout.LabelField("Motion Full / Near / Far", string.Join(" / ", m.MotionLevels ?? Array.Empty<int>()));
        EditorGUILayout.LabelField("Body Full / Near / Far", string.Join(" / ", m.BodyLevels ?? Array.Empty<int>()));
        if (!Valid(file)) EditorGUILayout.HelpBox("Not a complete comparable report.", MessageType.Warning);
        if (GUILayout.Button("Export " + label.ToLowerInvariant() + " JSON..."))
        {
            var path = EditorUtility.SaveFilePanel("Export capture", "", "city-humanoid-" + label.ToLowerInvariant(), "json");
            if (string.IsNullOrEmpty(path)) return;
            try { File.WriteAllText(path, JsonUtility.ToJson(file, true)); }
            catch (Exception ex) { status = ex.Message; }
        }
    }

    void LoadBaseline()
    {
        var path = EditorUtility.OpenFilePanel("Load baseline capture", "", "json");
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (new FileInfo(path).Length > 65536) throw new InvalidOperationException("Report too large.");
            var file = JsonUtility.FromJson<CaptureFile>(File.ReadAllText(path));
            if (!Valid(file)) throw new InvalidOperationException("Invalid or incomplete capture report.");
            baseline = file; status = "Baseline loaded.";
        }
        catch (Exception ex) { status = ex.Message; }
    }
}
