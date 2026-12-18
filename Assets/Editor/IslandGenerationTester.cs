using System;
using System.Collections.Generic;
using System.Linq;
using PillarsAbove;
using UnityEditor;
using UnityEngine;

public static class IslandGenerationTester
{
    [MenuItem("Tools/Pillars Above/Test Island Generation")]
    public static void Run()
    {
        var host = new GameObject("Island Generation Test");
        try
        {
            var grid = host.AddComponent<PillarGridGenerator>();
            var draft = new IslandGenerationSettings { Terraces = true, Relief = 11f, Slope = 1.2f, Roughness = 0.5f };
            var generationCount = 0;
            grid.IslandGenerated += () => generationCount++;
            grid.RegenerateIsland(18731, draft);

            var baseline = SurfaceCenters();
            if (baseline.Length < 100 || baseline.Max(point => point.y) - baseline.Min(point => point.y) < 3f)
                throw new InvalidOperationException("The island needs a substantial stepped elevation range.");
            if (baseline.Any(point => point.y <= grid.WaterHeight))
                throw new InvalidOperationException("An island column was generated below sea level.");
            var levels = baseline.Select(point => Mathf.RoundToInt(point.y * 1000f)).Distinct().Count();
            if (levels < 12)
                throw new InvalidOperationException($"Expected varied connected industrial decks, got only {levels} elevation levels.");
            var incidence = grid.Quads.SelectMany(quad => new[] { quad.A, quad.B, quad.C, quad.D })
                .GroupBy(vertex => vertex).Select(group => group.Count()).ToArray();
            if (!incidence.Any(count => count == 3) || !incidence.Any(count => count > 4))
                throw new InvalidOperationException("The original irregular grid junctions were replaced.");
            CheckArchipelago();
            CheckPicking(baseline);
            CheckVisibleSurface();

            draft.Relief = 7f;
            if (generationCount != 1 || !baseline.SequenceEqual(SurfaceCenters()))
                throw new InvalidOperationException("Changing the draft changed the existing island.");
            draft.Relief = 11f;
            grid.RegenerateIsland(18731, draft);
            if (!baseline.SequenceEqual(SurfaceCenters()) || generationCount != 2)
                throw new InvalidOperationException("Reapplying the same settings must generate the same island.");
            grid.RegenerateIsland(18749, draft);
            var changed = SurfaceCenters();
            if (generationCount != 3 || changed.SequenceEqual(baseline))
                throw new InvalidOperationException("Applying a different seed must generate a different island.");
            CheckPicking(changed);
            CheckArchipelago();
            var target = changed.OrderByDescending(point => point.y).First();
            var ray = new Ray(target + Vector3.up * 20f, Vector3.down);
            if (grid.EditorTestPlaceFromWorldRay(ray, out var key, out _) == null ||
                !grid.EditorTestRaycastPlacedCells(ray, out var picked, out _) || picked != key)
                throw new InvalidOperationException("A terrace must accept and pick a placed block.");
            grid.RegenerateIsland(18749, draft);
            if (grid.EditorTestRaycastPlacedCells(ray, out _, out _) || !SurfaceCenters().SequenceEqual(changed))
                throw new InvalidOperationException("Regeneration must clear old placements and preserve the chosen seed.");
            Debug.Log($"Island generation passed. {baseline.Length} terraces, deterministic regeneration, picking and placement verified.");

            Vector3[] SurfaceCenters() => Enumerable.Range(0, grid.PillarQuads.Count)
                .Select(grid.GetIslandSurfaceCenter).ToArray();

            void CheckArchipelago()
            {
                var parents = Enumerable.Range(0, grid.PillarQuads.Count).ToArray();
                var owners = new Dictionary<(int, int), int>();
                for (var i = 0; i < grid.PillarQuads.Count; i++)
                for (var edge = 0; edge < 4; edge++)
                {
                    var a = grid.PillarQuads[i].GetVertex(edge);
                    var b = grid.PillarQuads[i].GetVertex((edge + 1) % 4);
                    var key = (Math.Min(a, b), Math.Max(a, b));
                    if (owners.TryGetValue(key, out var neighbor)) parents[Root(i)] = Root(neighbor);
                    else owners.Add(key, i);
                }
                var islands = Enumerable.Range(0, parents.Length).GroupBy(Root).Count(group => group.Count() >= 4);
                if (islands < 4) throw new InvalidOperationException($"Expected separated buildable islands, found {islands}.");
                Debug.Log($"Archipelago connectivity passed: {islands} separate landmasses with at least four cells each.");
                int Root(int index)
                {
                    while (parents[index] != index) { parents[index] = parents[parents[index]]; index = parents[index]; }
                    return index;
                }
            }

            void CheckVisibleSurface()
            {
                var renderRoot = host.GetComponentsInChildren<Transform>()
                    .Single(item => item.name == "Covered-Tile Pillar BuildingTiles");
                var reference = host.GetComponentsInChildren<MeshCollider>()
                    .Single(item => item.name == "Covered-Tile Pillar");
                var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                var surface = new GameObject("Island visible mesh audit", typeof(MeshCollider));
                try
                {
                    mesh.CombineMeshes(renderRoot.GetComponentsInChildren<MeshFilter>()
                        .Where(filter => filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0)
                        .Select(filter => new CombineInstance
                        {
                            mesh = filter.sharedMesh,
                            transform = filter.transform.localToWorldMatrix
                        }).ToArray());
                    var visual = surface.GetComponent<MeshCollider>();
                    visual.sharedMesh = mesh;
                    Physics.SyncTransforms();
                    var sampled = 0;
                    var missed = 0;
                    var radius = grid.PillarRadius * 2f;
                    var top = SurfaceCenters().Max(point => point.y);
                    for (var direction = 0; direction < 12; direction++)
                    {
                        var angle = direction * 30f;
                        var rotation = Quaternion.Euler(0f, angle, 0f);
                        for (var row = 0; row < 12; row++)
                        for (var column = 0; column < 21; column++)
                        {
                            var origin = rotation * new Vector3((column - 10) * radius / 10f,
                                grid.WaterHeight + (top - grid.WaterHeight) * (row + .5f) / 12f, -radius * 2f);
                            var ray = new Ray(origin, rotation * new Vector3(0f, -.15f, 1f).normalized);
                            if (!reference.Raycast(ray, out var hit, radius * 4f) || hit.point.y < grid.WaterHeight + 0.3f) continue;
                            sampled++;
                            if (!visual.Raycast(ray, out _, radius * 4f)) missed++;
                        }
                    }
                    Debug.Log($"Terrace visible mesh coverage: {sampled - missed}/{sampled} rays.");
                    if (sampled < 100 || missed > sampled * 0.03f)
                        throw new InvalidOperationException("Too many terrace rays hit the cell collider but pass through the visible mesh.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(surface);
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            }

            void CheckPicking(Vector3[] centers)
            {
                Physics.SyncTransforms();
                var collider = host.GetComponentsInChildren<MeshCollider>()
                    .Single(item => item.name == "Covered-Tile Pillar");
                foreach (var point in centers)
                {
                    var drop = new Ray(point + Vector3.up * 25f, Vector3.down);
                    if (!collider.Raycast(drop, out var hit, 50f) || Mathf.Abs(hit.point.y - point.y) > 0.01f)
                        throw new InvalidOperationException($"Terrace collision did not agree with height at {point}.");
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            PillarsAbove.BuildingTiles.BuildingTileV2Placement.ClearPlacementState();
        }
    }
}
