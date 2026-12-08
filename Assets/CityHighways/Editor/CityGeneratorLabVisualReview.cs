using System;
using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Фиксированная выборка для визуальной проверки дорог, устьев и портов в отдельном процессе Unity.</summary>
public static class CityGeneratorLabVisualReview
{
    const int Width = 1440, Height = 810, Quality = 0;

    public static void Run()
    {
        if (!Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("Запустите отдельный процесс Unity в batch mode с графическим устройством.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath,"..","artifacts",
            "city-generator-lab-visual","review-" + Guid.NewGuid().ToString("N")));
        var settings = new CityDiagnosticSettings
        {
            version = CityDiagnosticSettings.RiverVersion,
            tributaries = 2,
            meanderPercent = CityDiagnosticSettings.MaxMeanderPercent
        };
        foreach (int seed in new[] { 62,109,114 })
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
