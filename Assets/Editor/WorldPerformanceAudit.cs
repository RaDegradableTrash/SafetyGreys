using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using PillarsAbove;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

[InitializeOnLoad]
public static class WorldPerformanceAudit
{
    private const string ActiveKey = "SafetyGreys.PerformanceAudit";
    private static readonly List<double> Frames = new List<double>();
    private static readonly Stopwatch Clock = new Stopwatch();
    private static int stage, warmup;
    private static PillarGridGenerator world;
    private static string report;
    private static RenderTexture target;
    private static int lastFrame = -1;
    static WorldPerformanceAudit() { EditorApplication.update += Tick; }

    [MenuItem("Tools/Pillars Above/Audit World Performance")]
    public static void Run()
    {
        stage = 0; warmup = 0; lastFrame = -1; world = null;
        Frames.Clear(); Clock.Reset();
        SessionState.SetBool(ActiveKey, true);
        SessionState.SetFloat(ActiveKey + ".Start", (float)EditorApplication.timeSinceStartup);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(ActiveKey, false) || !EditorApplication.isPlaying || Time.frameCount < 3 || lastFrame == Time.frameCount) return;
        lastFrame = Time.frameCount;
        try
        {
            if (world == null)
            {
                world = UnityEngine.Object.FindAnyObjectByType<PillarGridGenerator>();
                var meshes = world.GetComponentsInChildren<MeshFilter>(true).Select(filter => filter.sharedMesh)
                    .Where(mesh => mesh != null).Distinct().ToArray();
                var waterMeshes = meshes.Where(mesh => mesh.name.Contains("Water")).ToArray();
                report = $"startupSeconds={EditorApplication.timeSinceStartup - SessionState.GetFloat(ActiveKey + ".Start", 0):F3}\n" +
                    $"quads={world.Quads.Count}\nrenderers={world.GetComponentsInChildren<Renderer>(true).Length}\n" +
                    $"meshVertices={meshes.Sum(mesh => (long)mesh.vertexCount)}\nwaterVertices={waterMeshes.Sum(mesh => (long)mesh.vertexCount)}\n" +
                    $"meshBytes={meshes.Sum(mesh => Profiler.GetRuntimeMemorySizeLong(mesh))}\n" +
                    $"allocatedBytes={Profiler.GetTotalAllocatedMemoryLong()}\n";
                Debug.Log("PERFORMANCE STARTUP\n" + report);
                target = new RenderTexture(960, 540, 24);
                target.Create();
                Clock.Start(); warmup = 10;
            }
            var before = Clock.Elapsed.TotalMilliseconds;
            var camera = Camera.main;
            camera.targetTexture = target;
            camera.Render();
            AsyncGPUReadback.Request(target).WaitForCompletion();
            camera.targetTexture = null;
            var elapsed = Clock.Elapsed.TotalMilliseconds - before;
            if (warmup-- > 0) return;
            Frames.Add(elapsed);
            if (Frames.Count < (stage == 0 ? 24 : 12)) return;
            Frames.Sort();
            var scenario = stage == 0 ? "idle" : stage == 1 ? "birds" : "allGrid";
            report += $"{scenario}: meanMs={Frames.Average():F3}, medianMs={Frames[Frames.Count / 2]:F3}, p95Ms={Frames[(int)(Frames.Count * .95)]:F3}\n";
            var previousTarget = RenderTexture.active;
            RenderTexture.active = target;
            var capture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            capture.Apply();
            File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "SafetyGreys-performance-" + scenario + ".png"), capture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(capture);
            RenderTexture.active = previousTarget;
            Frames.Clear();
            if (stage++ == 0)
            {
                UnityEngine.Object.FindAnyObjectByType<AmbientBirdFlock>().BeginPass();
                warmup = 3;
                return;
            }
            if (stage == 2)
            {
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                ((GameObject)typeof(PillarGridGenerator).GetField("pillarHighlightGridLinesObject", flags).GetValue(world)).SetActive(true);
                var material = (Material)typeof(PillarGridGenerator).GetField("pillarHighlightGridMaterial", flags).GetValue(world);
                typeof(PillarGridGenerator).GetMethod("SetHighlightMaterial", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { material, Vector3.zero, 10000f, 1000f, 1f });
                world.enabled = false;
                world.GetComponent<WaterGridGenerator>().ShowGlobalHoverGrid(Color.yellow);
                warmup = 3;
                return;
            }
            CheckInteraction();
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "SafetyGreys-performance.txt"), report);
            Debug.Log("PERFORMANCE AUDIT PASSED\n" + report);
            SessionState.SetBool(ActiveKey, false);
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            if (Application.isBatchMode) EditorApplication.Exit(0);
            else EditorApplication.ExitPlaymode();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SessionState.SetBool(ActiveKey, false);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else EditorApplication.ExitPlaymode();
        }
    }

    private static void CheckInteraction()
    {
        var point = Enumerable.Range(0, world.PillarQuads.Count).Select(world.GetIslandSurfaceCenter)
            .OrderByDescending(position => position.y).First();
        var ray = new Ray(point + Vector3.up * 20f, Vector3.down);
        var watch = Stopwatch.StartNew();
        var placed = world.EditorTestPlaceFromWorldRay(ray, out var key, out _);
        if (placed == null) throw new InvalidOperationException("Placement performance fixture failed.");
        report += $"placeMs={watch.Elapsed.TotalMilliseconds:F3}\n";
        var center = placed.GetComponent<GeneratedPlacedCellSurface>().WorldBounds.center;
        watch.Restart();
        var allocated = world.EditorTestMeasurePlacedHoverAllocatedBytes(new Ray(center + Vector3.up * 20f, Vector3.down), 1000, out var hits);
        report += $"hover1000Ms={watch.Elapsed.TotalMilliseconds:F3}, hoverAllocatedBytes={allocated}, hits={hits}\n";
        if (hits != 1000) throw new InvalidOperationException("Hover performance fixture lost its placed building.");
        watch.Restart();
        if (!world.EditorTestRemoveCellByKey(key)) throw new InvalidOperationException("Building removal failed.");
        report += $"removeMs={watch.Elapsed.TotalMilliseconds:F3}\n";
        watch.Restart();
        if (!world.EditorTestRemoveInitialPillarCellFromWorldRay(ray, out var before, out var after) || after != before + 1)
            throw new InvalidOperationException("Terrain carving regression failed.");
        report += $"carveMs={watch.Elapsed.TotalMilliseconds:F3}\n";
    }
}
