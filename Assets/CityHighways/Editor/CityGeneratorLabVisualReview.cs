using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CityHighways.Core;
using CityHighways.Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Stopwatch = System.Diagnostics.Stopwatch;

/// <summary>Фиксированная выборка для визуальной проверки дорог, устьев и портов в отдельном процессе Unity.</summary>
public static class CityGeneratorLabVisualReview
{
    const int Width = 1440, Height = 810, Quality = 0;
    static readonly int[] ReviewSeeds = { 62,109,114 };

    public static void Run()
    {
        PrepareBatchScene();
        string directory = OutputDirectory("review");
        var settings = ReviewSettings();
        foreach (int seed in ReviewSeeds)
        {
            var report = CitySeedDiagnostics.RunCustom(seed,settings,true);
            if (!report.Passed)
                throw new InvalidOperationException($"Seed {seed}: {string.Join(", ",report.issues)}");
            GeneratedCity city = CityGenerator.GenerateCustomDiagnostic(seed,settings);
            if (city.Seed != report.actualSeed)
                throw new InvalidOperationException($"Seed {seed}: диагностика и отрисовка выбрали разные карты.");
            CitySeedDiagnostics.Write(report,directory);
            CaptureCity(city,seed,report.layout3D,directory);
        }
        Debug.Log("Визуальная проверка City Generator Lab: " + directory);
    }

    public static void RunStartup()
    {
        int seed = ReadArgument("-cityLabSeed",ReviewSeeds[0]);
        int quality = ReadArgument("-cityLabQuality",1);
        if (!ReviewSeeds.Contains(seed) || quality < 0 || quality > 2)
            throw new ArgumentException("Для проверки выберите seed 62, 109 или 114 и качество 0–2.");
        PrepareBatchScene();
        var settings = ReviewSettings();
        var city = CityGenerator.GenerateCustomDiagnostic(seed,settings);
        var hubIds = city.Hubs.Select(h => h.LocationId).ToArray();
        string directory = OutputDirectory("startup");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory,"environment.json"),
            JsonUtility.ToJson(City3DPerformanceEnvironment.Capture(),true));
        File.WriteAllText(Path.Combine(directory,"layout-settings.json"),JsonUtility.ToJson(settings,true));
        var summary = new StringBuilder("requested_seed,actual_seed,quality,run,phase,create_ms,stages_ms,buildings,trees\n");
        for (int run = 1; run <= 4; run++)
        {
            long start = Stopwatch.GetTimestamp();
            using var scene = City3DScene.TryCreate(city.Map,quality,hubIds);
            double elapsed = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
            if (scene == null) throw new InvalidOperationException($"Не удалось построить 3D-город для seed {seed}.");
            var timing = scene.GenerationTiming;
            summary.AppendLine(FormattableString.Invariant(
                $"{seed},{city.Seed},{quality},{run},{(run == 1 ? "first" : "repeat")},{elapsed:F3},{timing.TotalMilliseconds:F3},{scene.BuildingCount},{scene.TreeCount}"));
            File.WriteAllText(Path.Combine(directory,$"build-{run}-stages.csv"),timing.ExportCsv(Application.unityVersion));
            File.WriteAllText(Path.Combine(directory,$"build-{run}-hotspots.csv"),scene.HotspotTiming.ExportCsv(Application.unityVersion));
        }
        File.WriteAllText(Path.Combine(directory,"startup.csv"),summary.ToString());
        Debug.Log("Время построения контрольной 3D-сцены: " + directory);
    }

    static int ReadArgument(string name,int defaultValue)
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args,name);
        if (index < 0) return defaultValue;
        if (index + 1 >= args.Length || !int.TryParse(args[index + 1],NumberStyles.Integer,
            CultureInfo.InvariantCulture,out int value))
            throw new ArgumentException("Укажите целое число после " + name + ".");
        return value;
    }

    static CityDiagnosticSettings ReviewSettings() => new CityDiagnosticSettings
    {
        version = CityDiagnosticSettings.RiverVersion,
        tributaries = 2,
        meanderPercent = CityDiagnosticSettings.MaxMeanderPercent
    };

    static string OutputDirectory(string kind) => Path.GetFullPath(Path.Combine(Application.dataPath,"..","artifacts",
        "city-generator-lab-visual",kind + "-" + Guid.NewGuid().ToString("N")));

    static void PrepareBatchScene()
    {
        if (!Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("Запустите отдельный процесс Unity в batch mode с графическим устройством.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
    }

    static void CaptureCity(GeneratedCity city,int seed,City3DLayoutReport audit,string directory)
    {
        var game = new LogisticsGame(city,new[] { "Review A","Review B" },null,seed);
        using var scene = City3DScene.TryCreate(city.Map,Quality,city.Hubs.Select(h => h.LocationId));
        if (scene == null) throw new InvalidOperationException("Не удалось построить 3D-город.");
        scene.SyncRoads(game.Board);
        foreach (var hub in city.Hubs) scene.SetHub(hub.LocationId,(int)hub.Kind,hub.Level);

        var panel = new Vector2(Width,Height);
        var board = new BoardLayout(city.Map);
        board.SetPerspective(true,38f);
        board.Fit(new Rect(Vector2.zero,panel),1f);
        scene.Sync(board,panel,Vector2.zero,new CityLight { Hour = 13f, Daylight = 1f },null,0f);

        var camera = scene.GeneratedRoot.GetComponentInChildren<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.nearClipPlane = 0.02f;
        camera.farClipPlane = 100f;
        camera.ResetProjectionMatrix();
        Capture(camera,Vector2.zero,4.72f,false,Path.Combine(directory,$"city-{seed}-overview.png"));

        float span = 1.12f;
        Vector2 focus;
        if (seed == 62)
        {
            var road = city.Map.GetRoad("r039");
            var a = city.Map.GetLocation(road.A);
            var b = city.Map.GetLocation(road.B);
            focus = HubPlacement.World((a.X + b.X) / 2f,(a.Y + b.Y) / 2f);
            span = 1.42f;
        }
        else
        {
            var port = city.Hubs.Single(h => h.Kind == HubKind.Port);
            var corners = audit.hubFootprints.Single(h => h.id == port.LocationId).corners;
            focus = HubPlacement.World(corners.Average(p => p.x),corners.Average(p => p.y));
        }
        Capture(camera,focus,span,true,Path.Combine(directory,$"city-{seed}-detail.png"));
    }

    static void Capture(Camera camera,Vector2 focus,float span,bool angled,string path)
    {
        var target = new Vector3(focus.x,0f,focus.y);
        var offset = angled ? new Vector3(-1.6f,6f,-3.3f) : new Vector3(0f,11f,-4.5f);
        camera.transform.SetPositionAndRotation(target + offset,Quaternion.LookRotation(-offset));
        camera.orthographicSize = span;
        var rt = RenderTexture.GetTemporary(Width,Height,24,RenderTextureFormat.ARGB32);
        Texture2D image = null;
        var previous = RenderTexture.active;
        try
        {
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (!RenderPipeline.SupportsRenderRequest(camera,request))
                throw new InvalidOperationException("Текущий рендерер Unity не поддерживает снимок камеры.");
            // Первый кадр в новом процессе прогревает URP и материалы сцены.
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderTexture.active = rt;
            image = new Texture2D(Width,Height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,Width,Height),0,0);
            image.Apply();
            File.WriteAllBytes(path,image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            if (image != null) UnityEngine.Object.DestroyImmediate(image);
            RenderTexture.ReleaseTemporary(rt);
        }
    }
}
