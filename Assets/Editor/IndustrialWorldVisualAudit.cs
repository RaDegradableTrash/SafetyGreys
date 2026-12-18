using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PillarsAbove;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class IndustrialWorldVisualAudit
{
    private const string Active = "SafetyGreys.IndustrialVisualAudit";
    private static readonly int[] Seeds = { 18731, 18749, 12345 };
    private static int stage, frame;
    private static PillarGridGenerator world;
    private static string report;
    static IndustrialWorldVisualAudit() { EditorApplication.update += Tick; }

    [MenuItem("Tools/Pillars Above/Audit Industrial Islands And Shore Mist")]
    public static void Run()
    {
        stage = 0; frame = 0; world = null; report = "";
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        SessionState.SetBool(Active, true);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(Active, false) || !EditorApplication.isPlaying || Time.frameCount < frame + 8) return;
        try
        {
            if (world == null)
            {
                world = UnityEngine.Object.FindAnyObjectByType<PillarGridGenerator>();
                foreach (var lighting in UnityEngine.Object.FindObjectsByType<DayNightSkyboxController>()) lighting.enabled = false;
                Camera.main.GetComponent<V2OrbitCameraController>().enabled = false;
            }
            CheckLayout();
            if (stage == 0)
            {
                foreach (var distance in new[] { 260f, 480f, 1100f, 1200f }) CheckView(distance);
                Camera.main.transform.position = new Vector3(230, 12, -180);
                Camera.main.transform.LookAt(new Vector3(0, 10, 0));
                Capture("SafetyGreys-industrial-shore-mist-close.png");
            }
            else CheckView(480f);
            if (++stage < Seeds.Length)
            {
                world.RegenerateIsland(Seeds[stage], world.IslandSettings);
                frame = Time.frameCount;
                return;
            }
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "SafetyGreys-industrial-visual.txt"), report);
            Debug.Log("INDUSTRIAL VISUAL AUDIT PASSED\n" + report);
            Finish(0);
        }
        catch (Exception exception) { Debug.LogException(exception); Finish(1); }
    }

    private static void CheckLayout()
    {
        var levels = Enumerable.Range(0, world.PillarQuads.Count)
            .Select(index => Mathf.RoundToInt(world.GetIslandSurfaceCenter(index).y / world.BlockLayerHeight)).ToArray();
        var largestLevel = levels.GroupBy(value => value).Max(group => group.Count()) / (float)levels.Length;
        var parents = Enumerable.Range(0, world.PillarQuads.Count).ToArray();
        var edges = new Dictionary<(int, int), int>();
        for (var index = 0; index < parents.Length; index++)
        for (var edge = 0; edge < 4; edge++)
        {
            var quad = world.PillarQuads[index];
            var a = quad.GetVertex(edge); var b = quad.GetVertex((edge + 1) % 4);
            var key = (Math.Min(a, b), Math.Max(a, b));
            if (edges.TryGetValue(key, out var other)) parents[Root(index)] = Root(other);
            else edges.Add(key, index);
        }
        var groups = Enumerable.Range(0, parents.Length).GroupBy(Root).Where(group => group.Count() >= 4).ToArray();
        if (levels.Distinct().Count() < 12 || largestLevel > .35f || groups.Length < 4)
            throw new InvalidOperationException("Layout lacks varied, separated industrial districts.");
        var main = groups.OrderByDescending(group => group.Count()).First();
        var mainLevels = main.Select(index => levels[index]).Distinct().Count();
        if (mainLevels < 10) throw new InvalidOperationException("The main island has reverted to a repeated shelf tower.");
        report += $"seed={world.IslandSeed}, landCells={levels.Length}, districts={groups.Length}, altitudeLevels={levels.Distinct().Count()}, mainLevels={mainLevels}, dominantLevelShare={largestLevel:F3}\n";
        return;
        int Root(int index)
        {
            while (parents[index] != index) { parents[index] = parents[parents[index]]; index = parents[index]; }
            return index;
        }
    }

    private static void CheckView(float distance)
    {
        var camera = Camera.main;
        var target = new Vector3(0, 55, 0);
        camera.transform.position = target + Quaternion.Euler(32, 42, 0) * Vector3.back * distance;
        camera.transform.LookAt(target);
        camera.depthTextureMode |= DepthTextureMode.Depth;
        var mist = world.GetComponentsInChildren<MeshRenderer>().Single(renderer => renderer.name == "Local Island Shore Mist");
        var prefix = $"SafetyGreys-industrial-{world.IslandSeed}-zoom-{distance:F0}";
        var fogged = Capture(prefix + ".png");
        var wasEnabled=mist.enabled;
        mist.enabled = false;
        var clear = Capture(prefix + "-clear.png");
        mist.enabled = wasEnabled;
        var terrain = world.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.name.StartsWith("Pillar Surface ")).ToArray();
        var layers = terrain.Select(renderer => renderer.gameObject.layer).ToArray();
        var oldMask = camera.cullingMask; var oldFlags = camera.clearFlags; var oldBackground = camera.backgroundColor;
        Color32[] mask;
        try
        {
            foreach (var renderer in terrain) renderer.gameObject.layer = 29;
            camera.cullingMask = 1 << 29; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            mask = Capture(prefix + "-land-mask.png");
        }
        finally
        {
            for (var index = 0; index < terrain.Length; index++) terrain[index].gameObject.layer = layers[index];
            camera.cullingMask = oldMask; camera.clearFlags = oldFlags; camera.backgroundColor = oldBackground;
        }
        var landPixels = 0; var obscured = 0; long difference = 0;
        for (var index = 0; index < mask.Length; index++)
        {
            if (mask[index].r < 20 && mask[index].g < 20 && mask[index].b < 20) continue;
            landPixels++;
            var delta = Math.Abs(fogged[index].r - clear[index].r) + Math.Abs(fogged[index].g - clear[index].g) + Math.Abs(fogged[index].b - clear[index].b);
            difference += delta;
            if (delta > 18) obscured++;
        }
        var meanChange = difference / (3f * Math.Max(1, landPixels));
        var affected = obscured / (float)Math.Max(1, landPixels);
        if (RenderSettings.fog || landPixels < 500 || meanChange > 8f || affected > .25f)
            throw new InvalidOperationException($"Camera pullback obscures the island at {distance}: mean={meanChange}, affected={affected}.");
        report += $"zoom={distance}, terrainPixels={landPixels}, terrainMeanFogChange={meanChange:F3}/255, affectedTerrainShare={affected:F4}\n";
    }

    private static Color32[] Capture(string path)
    {
        var camera = Camera.main;
        var previous = RenderTexture.active; var oldTarget = camera.targetTexture;
        var target = new RenderTexture(960, 640, 24);
        var texture = new Texture2D(960, 640, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, 960, 640), 0, 0); texture.Apply();
            File.WriteAllBytes(Path.Combine(Path.GetTempPath(), path), texture.EncodeToPNG());
            return texture.GetPixels32();
        }
        finally
        {
            camera.targetTexture = oldTarget; RenderTexture.active = previous;
            target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    private static void Finish(int result)
    {
        SessionState.SetBool(Active, false);
        if (Application.isBatchMode) EditorApplication.Exit(result);
        else EditorApplication.ExitPlaymode();
    }
}
