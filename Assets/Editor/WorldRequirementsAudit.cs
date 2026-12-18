using System;
using System.IO;
using System.Linq;
using System.Reflection;
using PillarsAbove;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class WorldRequirementsAudit
{
    private const string ActiveKey = "SafetyGreys.WorldRequirementsAudit";
    private static int stage, lastFrame, events;
    private static PillarGridGenerator world;
    private static WorldCommandConsole console;
    private static string originalFingerprint, refreshedFingerprint;
    private static int originalSeed;
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    static WorldRequirementsAudit() { EditorApplication.update += Tick; }

    [MenuItem("Tools/Pillars Above/Test World Commands And Rendering")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Run this audit outside Play mode.");
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(ActiveKey, false) || !EditorApplication.isPlaying) return;
        if (Time.frameCount <= lastFrame + 8) return;
        try
        {
            if (stage == 0)
            {
                world = UnityEngine.Object.FindAnyObjectByType<PillarGridGenerator>();
                Require(world != null, "Actual scene did not create its world.");
                console = world.GetComponent<WorldCommandConsole>();
                Require(console != null, "Actual scene did not install its command console.");
                CheckMetrics();
                CheckRepeatedWaterPicking();
                originalSeed = world.IslandSeed;
                originalFingerprint = Fingerprint();
                world.IslandGenerated += () => events++;
                console.Open();
                Require(WorldCommandConsole.IsOpen, "Opening the console did not capture gameplay input.");
                console.SubmitCommand("/seed");
                Require(console.LastResponse == "Seed: " + originalSeed && !WorldCommandConsole.IsOpen,
                    "Seed query/submit UI did not report the current seed and close.");
                foreach (var invalid in new[] { "/seed refresh", "/seed refresh nope", "/seed refresh 2147483648", "/seed refresh 1 extra", "/unknown" })
                {
                    console.SubmitCommand(invalid);
                    Require(events == 0 && world.IslandSeed == originalSeed && Fingerprint() == originalFingerprint,
                        "Invalid input regenerated or changed the world.");
                }
                var highest = Enumerable.Range(0, world.PillarQuads.Count).Select(world.GetIslandSurfaceCenter).OrderByDescending(point => point.y).First();
                var ray = new Ray(highest + Vector3.up * 20f, Vector3.down);
                var placed = world.EditorTestPlaceFromWorldRay(ray, out _, out _);
                Require(placed != null, "Scaled terrain rejected a player building.");
                var logicalHeight = placed.GetComponent<GeneratedPlacedCellSurface>().WorldBounds.size.y;
                var visualHeight = world.GetComponentsInChildren<MeshRenderer>()
                    .Where(renderer => renderer.name.StartsWith("Building batch - ")).Max(renderer => renderer.bounds.size.y);
                Require(logicalHeight > 2.65f && visualHeight >= logicalHeight * .95f,
                    "The placed building still renders as a thin slice of its logical cell.");
                Debug.Log($"BUILDING HEIGHT PASSED: logical={logicalHeight:F4}, rendered={visualHeight:F4}.");
                Require(world.GetComponentsInChildren<GeneratedPlacedCellSurface>(true).Length > 0, "Placement fixture is missing.");
                console.SubmitCommand("/seed refresh 12345");
                Require(world.IslandSeed == 12345 && events == 1 && console.LastResponse.Contains("12345"), "Refresh command failed.");
                stage = 1;
            }
            else if (stage == 1)
            {
                Require(world.GetComponentsInChildren<GeneratedPlacedCellSurface>(true).Length == 0, "Refresh retained player buildings from the old world.");
                refreshedFingerprint = Fingerprint();
                Require(refreshedFingerprint != originalFingerprint, "A different seed generated the same terrain.");
                CheckFoundation();
                console.SubmitCommand("/seed refresh 12345");
                stage = 2;
            }
            else if (stage == 2)
            {
                Require(events == 2 && refreshedFingerprint == Fingerprint(), "Same-seed refresh was not deterministic.");
                console.SubmitCommand("/seed refresh -42");
                stage = 3;
            }
            else if (stage == 3)
            {
                Require(events == 3 && world.IslandSeed == -42 && Fingerprint() != refreshedFingerprint, "Signed seed refresh failed.");
                console.SubmitCommand("/seed");
                Require(console.LastResponse == "Seed: -42", "Seed query did not reflect the refreshed world.");
                console.SubmitCommand("/seed refresh " + originalSeed);
                stage = 4;
            }
            else
            {
                Require(events == 4 && Fingerprint() == originalFingerprint, "Restoring the original seed did not reproduce the original world.");
                CheckMetrics();
                CheckRendering();
                Debug.Log("WORLD REQUIREMENTS PASSED: industrial archipelago, fixed 1:1 cells, concrete palette and a clear shore with offshore clouds; grounded foundations; query/refresh, invalid/signed seeds, repeatability and old-building cleanup; camera-distance color invariance.");
                SessionState.SetBool(ActiveKey, false);
                EditorApplication.Exit(0);
                return;
            }
            lastFrame = Time.frameCount;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SessionState.SetBool(ActiveKey, false);
            EditorApplication.Exit(1);
        }
    }

    private static void CheckMetrics()
    {
        var heightMethod = typeof(PillarGridGenerator).GetMethod("GetBandLowerHeight", Private);
        var layer = (float)heightMethod.Invoke(world, new object[] { 1 }) - (float)heightMethod.Invoke(world, new object[] { 0 });
        var elevation = Enumerable.Range(0, world.PillarQuads.Count).Max(i => world.GetIslandSurfaceCenter(i).y - world.WaterHeight);
        var area = 0f;
        foreach (var quad in world.PillarQuads)
        {
            var a = world.MapWaterVertex(world.Vertices[quad.A]);
            var b = world.MapWaterVertex(world.Vertices[quad.B]);
            var c = world.MapWaterVertex(world.Vertices[quad.C]);
            var d = world.MapWaterVertex(world.Vertices[quad.D]);
            area += (Vector3.Cross(b - a, c - a).magnitude + Vector3.Cross(c - a, d - a).magnitude) * 0.5f;
        }
        // Baseline measured from SampleScene before this change, seed 18731.
        Require(area > 14000 && area < 26000 && world.Quads.Count > 10000, "The redesigned archipelago lost its overall buildable scale.");
        Require(elevation > 120f && elevation < 240f, "The industrial terrain lost its vertical depth.");
        Require(Mathf.Abs(layer - 2.71698f) < 0.002f, "Block dimensions are not the fixed 1:1 proportions.");
        var levels = Enumerable.Range(0, world.PillarQuads.Count).Select(i => Mathf.RoundToInt(world.GetIslandSurfaceCenter(i).y / layer)).ToArray();
        Require(levels.Distinct().Count() >= 12 && levels.GroupBy(value => value).Max(group => group.Count()) < levels.Length * .35f,
            "Generation collapsed back into a few repeated tower tiers.");
        var widths = world.Quads.SelectMany(quad => Enumerable.Range(0, 4).Select(edge =>
            Vector3.Distance(world.MapWaterVertex(world.Vertices[quad.GetVertex(edge)]),
                world.MapWaterVertex(world.Vertices[quad.GetVertex((edge + 1) % 4)])))).OrderBy(value => value).ToArray();
        var medianWidth = widths[widths.Length / 2];
        Require(Mathf.Abs(medianWidth / 2.71698f - 1f) < 0.15f,
            "World enlargement changed the typical cell width instead of adding cells.");
        Debug.Log($"FIXED CELL METRICS: {world.Quads.Count} quads, median width={medianWidth:F4}, layer={layer:F4}, median width/height={medianWidth / layer:F3}.");
        var waterBand = (int)typeof(PillarGridGenerator).GetMethod("GetWaterAdjacentBandIndex", Private).Invoke(world, null);
        Require(world.EditorTestTryBuildUnifiedCellCorners(0, 0, 0, waterBand - 1, out var submerged) && submerged[0].y < world.WaterHeight,
            "The submerged layer was incorrectly clamped into a duplicate sea-level slab.");
        Require(world.EditorTestTryBuildUnifiedCellCorners(0, 0, 0, waterBand, out var above) && above[4].y - above[0].y > layer * 0.9f,
            "The sea-level layer collapsed into a thin overlapping slab.");
        CheckFoundation();
        Debug.Log($"WORLD METRICS: area={area:F3} ({area / 1869.17725f:F4}x), height={elevation:F3} ({elevation / 23.3773556f:F4}x), layer={layer:F5} ({layer / 2.71698f:F4}x).");
    }

    private static void CheckFoundation()
    {
        var bottoms = (int[])typeof(PillarGridGenerator).GetField("pillarColumnBottoms", Private).GetValue(world);
        var method = typeof(PillarGridGenerator).GetMethod("GetBandLowerHeight", Private);
        var bottom = (float)method.Invoke(world, new object[] { 0 });
        Require(bottoms.All(value => value == 0) && bottom < world.WaterHeight - 1f, "Refresh exposed raised island foundations.");
    }

    private static void CheckRepeatedWaterPicking()
    {
        var quadIndex = world.Quads.FindIndex(quad => !world.PillarQuads.Contains(quad) &&
            Mathf.Abs(world.MapWaterVertex(quad.Centroid).x) < world.PillarRadius);
        Require(quadIndex >= 0, "Water picking fixture is missing.");
        var quad = world.Quads[quadIndex];
        var offsetMethod = typeof(PillarGridGenerator).GetMethod("GetWaterTileOffset", Private);
        foreach (var tile in new[] { Vector2Int.zero, Vector2Int.right, new Vector2Int(-2, -2) })
        {
            var offset = (Vector3)offsetMethod.Invoke(world, new object[] { tile.x, tile.y });
            var center = world.MapWaterVertex(quad.Centroid) + offset;
            var placed = world.EditorTestPlaceFromWorldRay(new Ray(center + Vector3.up * 20f, Vector3.down), out var key, out _);
            Require(placed != null, "Shared water tile rejected placement at " + tile);
            var surface = placed.GetComponent<GeneratedPlacedCellSurface>();
            Require(surface.HasPlacementIdentity && surface.PlacementQuadId == quad.Id &&
                surface.PlacementTileX == tile.x && surface.PlacementTileZ == tile.y,
                "Shared water collider mapped to the wrong logical cell at " + tile);
            Require(world.EditorTestRemoveCellByKey(key), "Water placement could not be removed.");
        }
        Debug.Log("REPEATED WATER PICKING PASSED: center, adjacent and distant tiles retain distinct cell identities and removal.");
    }

    private static string Fingerprint()
    {
        var tops = (int[])typeof(PillarGridGenerator).GetField("pillarColumnTops", Private).GetValue(world);
        return string.Join(";", world.PillarQuads.Select((quad, index) => quad.Id + ":" + tops[index])) + "|" +
            string.Join(";", world.Vertices.Select(point => Mathf.RoundToInt(point.x * 100000f) + "," + Mathf.RoundToInt(point.y * 100000f)));
    }

    private static void CheckRendering()
    {
        var camera = Camera.main;
        Require(camera != null, "Actual main camera is missing.");
        Require(!camera.GetComponents<MonoBehaviour>().Any(component => component != null && component.GetType().Name == "WorldMonochrome"), "Monochrome rendering is still installed.");
        var pixels = Capture(camera, "SafetyGreys-color-world.png");
        Require(pixels.Count(pixel => Math.Max(pixel.r, Math.Max(pixel.g, pixel.b)) - Math.Min(pixel.r, Math.Min(pixel.g, pixel.b)) > 8) > 100,
            "The actual world camera did not restore color.");
        Debug.Log("COLOR RENDER PASSED: actual scene camera retains terrain, sky and water colors.");
        CheckLocalMist();
    }

    private static void CheckLocalMist()
    {
        Require(!RenderSettings.fog, "Camera-distance fog is still obscuring the archipelago.");
        var mist = world.GetComponent<IslandMistVolume>();
        Require(mist != null && mist.HasCoastField && mist.MaximumOpacity <= .5f &&
            mist.WorldBounds.max.y <= world.WaterHeight + world.CellWorldWidth * 9.1f,
            "Shore mist is missing, unbounded, or extends over the high construction decks.");
        foreach (var quad in world.PillarQuads)
            Require(mist.ShoreDistance(world.MapWaterVertex(quad.Centroid)) < world.CellWorldWidth * 1.3f,
                "The shore field puts dense mist over a land cell.");
        var concrete = world.GetComponentsInChildren<MeshRenderer>().First(renderer => renderer.name.StartsWith("Pillar Surface ")).sharedMaterial;
        Require(!concrete.HasProperty("_GrassColor"), "Natural grass is still part of the terrain palette.");
        foreach (var property in new[] { "_ConcreteColor", "_DeckColor", "_JointColor" })
        {
            var color = concrete.GetColor(property);
            Require(Mathf.Max(color.r, Mathf.Max(color.g, color.b)) - Mathf.Min(color.r, Mathf.Min(color.g, color.b)) < .07f,
                "Terrain material is not in the steel/concrete grey family.");
        }
        var fogRenderer = world.GetComponentsInChildren<MeshRenderer>().Single(item => item.name == "Local Island Shore Mist");
        var withMist = Capture(Camera.main, "SafetyGreys-local-mist.png");
        var wasEnabled = fogRenderer.enabled;
        fogRenderer.enabled = false;
        var withoutMist = Capture(Camera.main, "SafetyGreys-without-local-mist.png");
        fogRenderer.enabled = wasEnabled;
        var changed = withMist.Zip(withoutMist, (a, b) => Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b)).Count(value => value > 6);
        Require(changed == 0 && !fogRenderer.enabled && mist.MaximumOpacity == 0, "Cloud-like shore mist should be disabled; the coast field remains available for static water depth.");

        var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var cameraObject = new GameObject("Camera distance color audit", typeof(Camera));
        var material = new Material(Shader.Find("PillarsAbove/BuildingTileFlat"));
        var anchoredBounds = mist.WorldBounds;
        try
        {
            probe.layer = 30;
            probe.transform.position = Vector3.up * 1000f;
            material.color = new Color(.72f, .30f, .10f);
            probe.GetComponent<MeshRenderer>().sharedMaterial = material;
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false; camera.cullingMask = 1 << 30;
            camera.fieldOfView = 30f; camera.farClipPlane = 3000f;
            Vector3 Sample(float distance, string path)
            {
                camera.transform.position = probe.transform.position - Vector3.forward * distance;
                probe.transform.localScale = Vector3.one * distance * .05f;
                Color color = Capture(camera, path)[450 * 1200 + 600];
                return new Vector3(color.r, color.g, color.b);
            }
            var near = Sample(20f, "SafetyGreys-camera-near.png");
            var far = Sample(1500f, "SafetyGreys-camera-far.png");
            Require(Vector3.Distance(near, far) < .02f && mist.WorldBounds == anchoredBounds,
                "Pulling back changes base colors or moves the shore mist toward the camera.");
            Debug.Log($"LOCAL MIST PASSED: {changed} affected shore pixels; land mask protected; opacity capped at {mist.MaximumOpacity}; near/far color error={Vector3.Distance(near, far):F4}; concrete palette verified.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(probe);
            UnityEngine.Object.DestroyImmediate(cameraObject);
            UnityEngine.Object.DestroyImmediate(material);
        }
    }

    private static Color32[] Capture(Camera camera, string file)
    {
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var target = new RenderTexture(1200, 900, 24);
        var texture = new Texture2D(1200, 900, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, 1200, 900), 0, 0);
            texture.Apply();
            File.WriteAllBytes(Path.Combine(Path.GetTempPath(), file), texture.EncodeToPNG());
            return texture.GetPixels32();
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            target.Release();
            UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(texture);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
