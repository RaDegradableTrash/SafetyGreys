using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PillarsAbove;
using UnityEngine;

public static class IslandTerrainVolumeTester
{
    [UnityEditor.MenuItem("Tools/Pillars Above/Test Grounded Island Volume")]
    public static void Run()
    {
        var host = new GameObject("Grounded island volume audit");
        Mesh visualMesh = null;
        GameObject visualColliderObject = null;
        try
        {
            var grid = host.AddComponent<PillarGridGenerator>();
            grid.Generate();
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var tops = (int[])typeof(PillarGridGenerator).GetField("pillarColumnTops", flags).GetValue(grid);
            var bottoms = (int[])typeof(PillarGridGenerator).GetField("pillarColumnBottoms", flags).GetValue(grid);
            var height = typeof(PillarGridGenerator).GetMethod("GetBandLowerHeight", flags);
            float Band(int band) => (float)height.Invoke(grid, new object[] { band });
            if (bottoms.Any(bottom => bottom != 0) || Band(0) >= grid.WaterHeight - 1f)
                throw new InvalidOperationException("Island foundations do not extend below sea level.");
            var layer = Band(1) - Band(0);
            if (Mathf.Abs(layer / 2.71698f - 0.5f) > 0.002f)
                throw new InvalidOperationException("Block height is not half the measured previous height.");
            if (Mathf.Abs(Mathf.Pow(grid.PillarRadius / 27f, 2f) - 10f) > 0.01f)
                throw new InvalidOperationException("Island area scale is not ten times the previous scale.");
            var collider = host.GetComponentsInChildren<MeshCollider>().Single(item => item.name == "Covered-Tile Pillar");
            var renderRoot = host.GetComponentsInChildren<Transform>().Single(item => item.name == "Covered-Tile Pillar BuildingTiles");
            visualMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            visualMesh.CombineMeshes(renderRoot.GetComponentsInChildren<MeshFilter>()
                .Where(filter => filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0)
                .Select(filter => new CombineInstance { mesh = filter.sharedMesh, transform = filter.transform.localToWorldMatrix }).ToArray());
            visualColliderObject = new GameObject("Visible island geometry audit", typeof(MeshCollider));
            var visible = visualColliderObject.GetComponent<MeshCollider>();
            visible.sharedMesh = visualMesh;
            Physics.SyncTransforms();
            for (var i = 0; i < tops.Length; i++)
            {
                var point = grid.GetIslandSurfaceCenter(i);
                var ray = new Ray(point + Vector3.up * 10f, Vector3.down);
                if (!collider.Raycast(ray, out var hit, 20f) || Mathf.Abs(hit.point.y - point.y) > 0.02f)
                    throw new InvalidOperationException("Terrain top picking mismatch.");
            }
            var edges = new Dictionary<(int, int), (int Count, int Quad)>();
            for (var i = 0; i < grid.PillarQuads.Count; i++)
            for (var edge = 0; edge < 4; edge++)
            {
                var a = grid.PillarQuads[i].GetVertex(edge);
                var b = grid.PillarQuads[i].GetVertex((edge + 1) % 4);
                var key = (Math.Min(a, b), Math.Max(a, b));
                edges[key] = edges.TryGetValue(key, out var previous) ? (previous.Count + 1, i) : (1, i);
            }
            var shoreSamples = 0;
            foreach (var pair in edges.Where(pair => pair.Value.Count == 1))
            {
                var a = grid.MapWaterVertex(grid.Vertices[pair.Key.Item1]);
                var b = grid.MapWaterVertex(grid.Vertices[pair.Key.Item2]);
                var midpoint = (a + b) * 0.5f;
                var center = grid.MapWaterVertex(grid.PillarQuads[pair.Value.Quad].Centroid);
                var outward = (midpoint - center).normalized;
                var origin = midpoint + outward * 0.25f + Vector3.up * 0.4f;
                var ray = new Ray(origin, -outward);
                if (!collider.Raycast(ray, out _, 1f) || !visible.Raycast(ray, out _, 1f))
                    throw new InvalidOperationException("A shoreline side exposes a gap above sea level.");
                shoreSamples++;
            }
            Debug.Log($"GROUNDED VOLUME PASSED: {tops.Length} solid columns; {shoreSamples} shoreline rays hit collision and visible mesh; layer={layer:F5}; area ratio={Mathf.Pow(grid.PillarRadius / 27f, 2f):F3}.");
        }
        finally
        {
            if (visualColliderObject != null) UnityEngine.Object.DestroyImmediate(visualColliderObject);
            if (visualMesh != null) UnityEngine.Object.DestroyImmediate(visualMesh);
            UnityEngine.Object.DestroyImmediate(host);
            PillarsAbove.BuildingTiles.BuildingTileV2Placement.ClearPlacementState();
        }
    }
}
