using System;
using System.IO;
using System.Linq;
using System.Reflection;
using PillarsAbove;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class SeaAtmosphereAudit
{
    private const string Active = "SafetyGreys.SeaAtmosphereAudit";
    private const int Width = 960, Height = 640;
    static SeaAtmosphereAudit() { EditorApplication.update += Tick; }

    [MenuItem("Tools/Pillars Above/Audit Sea Sky And Island Visibility")]
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        SessionState.SetBool(Active, true);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(Active, false) || !EditorApplication.isPlaying || Time.frameCount < 8) return;
        try
        {
            var world = UnityEngine.Object.FindAnyObjectByType<PillarGridGenerator>();
            var cycle = UnityEngine.Object.FindAnyObjectByType<DayNightSkyboxController>();
            cycle.autoAdvance = false; cycle.enabled = false;
            var camera = Camera.main;
            camera.GetComponent<V2OrbitCameraController>().enabled = false;
            camera.aspect = Width / (float)Height;
            camera.depthTextureMode |= DepthTextureMode.Depth;
            var report = "";
            var matchedSeamViews = 0;
            foreach (var phase in new[] { .36f, .90f })
            {
                cycle.timeOfDay = phase;
                typeof(DayNightSkyboxController).GetMethod("ApplyCycle", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(cycle, new object[] { 0f, false });
                foreach (var pose in new[] { new Vector2(260, 32), new Vector2(480, 32), new Vector2(480, 8), new Vector2(1200, 12) })
                {
                    var target = new Vector3(0, 55, 0);
                    camera.transform.position = target + Quaternion.Euler(pose.y, 42, 0) * Vector3.back * pose.x;
                    camera.transform.LookAt(target);
                    var prefix = $"SafetyGreys-sea-{phase:F2}-{pose.x:F0}-{pose.y:F0}";
                    Shader.SetGlobalFloat("_SeaHazeStrength", 1f);
                    var full = Capture(camera, prefix + ".png");
                    Shader.SetGlobalFloat("_SeaHazeStrength", 0f);
                    var noHaze = Capture(camera, prefix + "-no-aerial.png");
                    Shader.SetGlobalFloat("_SeaHazeStrength", 1f);
                    var water = world.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.sharedMaterial != null &&
                        renderer.sharedMaterial.shader.name == "PillarsAbove/OceanFoam").ToArray();
                    var waterBounds = water.Select(renderer => renderer.bounds).ToArray();
                    foreach (var renderer in water) renderer.enabled = false;
                    var sky = Capture(camera, prefix + "-sky-reference.png");
                    foreach (var renderer in water) renderer.enabled = true;

                    var terrain = world.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.name.StartsWith("Pillar Surface ") ||
                        renderer.name.StartsWith("Building batch - ")).ToArray();
                    var layers = terrain.Select(renderer => renderer.gameObject.layer).ToArray();
                    var oldMask = camera.cullingMask; var oldFlags = camera.clearFlags; var oldBackground = camera.backgroundColor;
                    Color32[] landMask;
                    try
                    {
                        foreach (var renderer in terrain) renderer.gameObject.layer = 29;
                        camera.cullingMask = 1 << 29; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
                        landMask = Capture(camera, prefix + "-land-mask.png");
                    }
                    finally
                    {
                        for (var i = 0; i < terrain.Length; i++) terrain[i].gameObject.layer = layers[i];
                        camera.cullingMask = oldMask; camera.clearFlags = oldFlags; camera.backgroundColor = oldBackground;
                    }
                    long landError = 0, farError = 0, nearError = 0;
                    var landCount = 0; var farCount = 0; var nearCount = 0;
                    var mist = world.GetComponent<IslandMistVolume>();
                    var plane = new Plane(Vector3.up, Vector3.up * world.WaterHeight);
                    for (var y = 0; y < Height; y++)
                    for (var x = 0; x < Width; x++)
                    {
                        var i = y * Width + x;
                        if (landMask[i].r + landMask[i].g + landMask[i].b > 8)
                        {
                            landCount++; landError += Difference(full[i], noHaze[i]);
                            continue;
                        }
                        // Reflected sky can legitimately match the sky reference.
                        // Select sea samples by geometry, not by colour contrast.
                        if (x % 6 != 0 || y % 6 != 0) continue;
                        var ray = camera.ViewportPointToRay(new Vector3((x + .5f) / Width, (y + .5f) / Height, 0));
                        if (!plane.Raycast(ray, out var distance)) continue;
                        var p = ray.GetPoint(distance);
                        if (!waterBounds.Any(bounds => p.x >= bounds.min.x && p.x <= bounds.max.x && p.z >= bounds.min.z && p.z <= bounds.max.z)) continue;
                        var clamped = new Vector3(Mathf.Clamp(p.x, mist.WorldBounds.min.x, mist.WorldBounds.max.x), p.y,
                            Mathf.Clamp(p.z, mist.WorldBounds.min.z, mist.WorldBounds.max.z));
                        var coast = mist.ShoreDistance(clamped) + Vector3.Distance(p, clamped);
                        if (Vector3.Distance(camera.transform.position, p) > Shader.GetGlobalVector("_SeaHazeDistances").y + 150f && coast > Shader.GetGlobalVector("_SeaHazeDistances").w + 55f)
                        {
                            farCount++; farError += Difference(full[i], sky[i]);
                        }
                        if (coast >= 0 && coast < 30f)
                        {
                            nearCount++; nearError += Difference(full[i], noHaze[i]);
                        }
                    }
                    var landMean = landError / (3f * Math.Max(1, landCount));
                    var farMean = farError / (3f * Math.Max(1, farCount));
                    var nearMean = nearError / (3f * Math.Max(1, nearCount));
                    report += $"phase={phase}, distance={pose.x}, pitch={pose.y}: islandPixels={landCount}, islandChange={landMean:F4}/255, farSamples={farCount}, seaSkyError={farMean:F4}/255, nearSamples={nearCount}, coastalChange={nearMean:F4}/255\n";
                    if (RenderSettings.fog || landCount < 500 || landMean > 1f || (farCount > 100 && farMean > 3f) || (nearCount > 20 && nearMean > (pose.x < 1000 ? 2f : 15f)))
                        throw new InvalidOperationException("Sea atmosphere hides islands or leaves a visible horizon discontinuity.\n" + report);
                    if (farCount > 100) matchedSeamViews++;
                }
            }
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "SafetyGreys-sea-atmosphere-metrics.txt"), report);
            if (matchedSeamViews < 4) throw new InvalidOperationException("Not enough low-horizon and maximum-zoom sea/sky seam samples.\n" + report);
            Debug.Log("SEA ATMOSPHERE AUDIT PASSED\n" + report);
            Finish(0);
        }
        catch (Exception exception) { Debug.LogException(exception); Finish(1); }
    }

    private static int Difference(Color32 a, Color32 b) => Math.Abs(a.r-b.r) + Math.Abs(a.g-b.g) + Math.Abs(a.b-b.b);

    private static Color32[] Capture(Camera camera, string name)
    {
        var oldTarget = camera.targetTexture; var previous = RenderTexture.active;
        var target = new RenderTexture(Width, Height, 24);
        var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            texture.ReadPixels(new Rect(0,0,Width,Height), 0, 0); texture.Apply();
            File.WriteAllBytes(Path.Combine(Path.GetTempPath(), name), texture.EncodeToPNG());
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
        if (Application.isBatchMode) EditorApplication.Exit(result); else EditorApplication.ExitPlaymode();
    }
}
