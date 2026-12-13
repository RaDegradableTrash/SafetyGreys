using System;
using System.Collections.Generic;
using System.Linq;
using PillarsAbove;
using PillarsAbove.BuildingTiles;
using UnityEditor;
using UnityEngine;

public static class BuildingTileV3CombinationTester
{
    private const float CellSize = 2f;
    private const float TouchTolerance = 0.035f;

    private static readonly TileFace[] Faces6 =
    {
        TileFace.PositiveX, TileFace.NegativeX,
        TileFace.PositiveY, TileFace.NegativeY,
        TileFace.PositiveZ, TileFace.NegativeZ
    };

    private static readonly Vector3Int[] FaceOffsets =
    {
        new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0),
        new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0),
        new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1)
    };

    private static readonly Vector3[] OctantUVW =
    {
        new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(0, 1, 0),
        new Vector3(0, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 1, 1), new Vector3(0, 1, 1)
    };

    [MenuItem("Tools/Pillars Above/Test V3 Building Tile Combinations")]
    public static void Run()
    {
        var catalog = Resources.Load<BuildingTileCatalog>("BuildingTileCatalogV3");
        if (catalog == null) throw new InvalidOperationException("Missing Resources/BuildingTileCatalogV3.");

        LogDuplicateRoleBounds(catalog);
        ValidatePrefabReferenceEdges(catalog);
        RunCombination("single", new[] { Vector3Int.zero });
        RunCombination("primary-surface-single-z", new[] { Vector3Int.zero }, Vector3.forward);
        RunCombination("primary-surface-single-x", new[] { Vector3Int.zero }, Vector3.right);
        RunCombination("primary-surface-covered-z", new[] { Vector3Int.zero, new Vector3Int(0, 0, 1) }, Vector3.forward);
        RunCombination("primary-surface-lateral-z", new[] { Vector3Int.zero, new Vector3Int(1, 0, 0) }, Vector3.forward);
        RunCombination("straight-x", new[] { Vector3Int.zero, new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0) });
        RunCombination("long-straight-x", new[]
        {
            new Vector3Int(-3, 0, 0), new Vector3Int(-2, 0, 0), new Vector3Int(-1, 0, 0), Vector3Int.zero,
            new Vector3Int(1, 0, 0), new Vector3Int(2, 0, 0), new Vector3Int(3, 0, 0)
        });
        RunCombination("straight-y", new[] { Vector3Int.zero, new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0) });
        RunCombination("straight-z", new[] { Vector3Int.zero, new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) });
        RunCombination("corner-xy", new[] { Vector3Int.zero, new Vector3Int(1, 0, 0), new Vector3Int(0, 1, 0) });
        RunCombination("corner-xz", new[] { Vector3Int.zero, new Vector3Int(1, 0, 0), new Vector3Int(0, 0, 1) });
        RunCombination("corner-yz", new[] { Vector3Int.zero, new Vector3Int(0, 1, 0), new Vector3Int(0, 0, 1) });
        RunCombination("corner-negatives", new[] { Vector3Int.zero, new Vector3Int(-1, 0, 0), new Vector3Int(0, -1, 0), new Vector3Int(0, 0, -1) });
        RunCombination("tee-xyz", new[] { Vector3Int.zero, new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0), new Vector3Int(0, 1, 0), new Vector3Int(0, 0, 1) });
        RunCombination("vertical-stair", new[] { Vector3Int.zero, new Vector3Int(1, 0, 0), new Vector3Int(1, 1, 0), new Vector3Int(1, 1, 1) });
        RunCombination("small-ring", new[]
        {
            Vector3Int.zero, new Vector3Int(1, 0, 0), new Vector3Int(1, 1, 0),
            new Vector3Int(0, 1, 0), new Vector3Int(0, 1, 1), new Vector3Int(0, 0, 1)
        });
        RunCombination("solid-2x2-xy", BuildPlane2x2());
        RunCombination("solid-3x3-xy", BuildPlane3x3());
        RunCombination("face-neighbor-cavity", BuildFaceNeighborCavity());
        RunCombination("solid-3x3x3", BuildSolid3x3x3());
        RunPillarGridPlacementSurfaceTest();
        RunPillarGridMultiPlacementSurfaceTest();
        RunPillarGridAllFaceSurfaceTest();
        RunPillarGridRawSurfacePlacementTest();
        RunPillarGridLargeFlatSurfaceTest();
        RunPillarGridCoveredVolumeSurfaceTest();
        RunPillarGridPlacementStressTest();
        RunPillarGridPlacedCellFaceMappingTest();
        RunPillarGridPlacedCellExpansionPlaneTest();
        RunPillarGridResolvedPlacedExpansionIdentityTest();
        RunPillarGridPlacedCellRaycastTest();
        RunPillarGridPlacedCellRaycastStressTest();
        RunPillarGridPlacedHoverRaycastStressTest();
        RunPillarGridPlacedHoverRaycastLargeStressTest();
        RunLongInteractionStabilityTest();
        RunPillarGridPlacedHoverStabilityTest();
        RunWaterMaterialRefreshStabilityTest();
        RunElasticPlacedCellAnimationTest();
        RunPillarGridSkewedSurfaceTest();
        ValidateCatalogSelectionReachability(catalog);

        Debug.Log("V3 combination tests passed.");
    }

    [MenuItem("Tools/Pillars Above/Test V3 Placement Surface Rules")]
    public static void RunPlacementSurfaceRules()
    {
        ValidateRuntimeMeshReadability();
        ValidatePlacementSurfaceArrangement("single", new[] { Vector3Int.zero });
        foreach (var direction in FaceOffsets)
        {
            ValidatePlacementSurfaceArrangement("pair " + direction, new[] { Vector3Int.zero, direction });
        }
        var corner = new[] { Vector3Int.zero, Vector3Int.right, Vector3Int.forward };
        ValidatePlacementSurfaceArrangement("L corner", corner);
        ValidatePlacementSurfaceArrangement("T junction", new[]
        {
            Vector3Int.zero, Vector3Int.right, Vector3Int.left, Vector3Int.up
        });
        var stair = new[]
        {
            Vector3Int.zero, Vector3Int.right, Vector3Int.right + Vector3Int.up
        };
        ValidatePlacementSurfaceArrangement("stair", stair);
        ValidateSkewedInsideCorner("skewed L corner", corner);
        ValidateSkewedInsideCorner("skewed stair", stair);
        ValidatePlacementSurfaceArrangement("sheet", BuildPlane3x3());
        ValidatePlacementSurfaceArrangement("covered center", BuildFaceNeighborCavity());
        ValidatePlacementSurfaceArrangement("solid", BuildSolid3x3x3());
        ValidateSkewedPlacementSurfaceRoles();
        ValidateStoneBuildingContact();
        ValidateVertexJointShells();
        ValidateSplitRadialJointShell();
        ValidateDisconnectedRadialSectors();
        Debug.Log("V3 placement surface rules passed, including skewed multi-cell joints, removal, refill, and stone contacts.");
    }

    private static void ValidateRuntimeMeshReadability()
    {
        var catalog = Resources.Load<BuildingTileCatalog>("BuildingTileCatalogV3");
        foreach (var prefab in catalog.Prefabs)
        {
            if (prefab == null) continue;
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh != null && !mesh.isReadable)
                {
                    var path = AssetDatabase.GetAssetPath(mesh);
                    throw new InvalidOperationException($"{prefab.name} needs a readable mesh for runtime deformation: {path}.");
                }
            }
        }
    }

    private static bool exhaustiveJoints;
    private static readonly List<int> failingJointMasks = new List<int>();
    public static void RunExhaustiveJointAudit()
    {
        exhaustiveJoints=true;failingJointMasks.Clear();
        try { ValidateVertexJointShells(); }
        finally { exhaustiveJoints=false; }
        if(failingJointMasks.Count>0) throw new InvalidOperationException("Unclosed joint masks: " + string.Join(",",failingJointMasks.Select(mask=>mask.ToString("X2"))));
        Debug.Log("All 254 joint occupancy patterns are closed before/after removal and refill.");
    }
    private static void ValidateVertexJointShells()
    {
        foreach (var mask in exhaustiveJoints ? Enumerable.Range(1,254) : new[] { 0x17, 0x1B, 0x1D, 0x1F, 0x3D, 0x3F, 0x6F, 0x7E, 0x7F })
        {
            BuildingTileV2Placement.ClearPlacementState();
            var root = new GameObject("Skewed multi-cell joint " + mask);
            var occupants = new Dictionary<int, Transform>();
            var context = new BuildingTileV2Placement.TileCellContext();
            try
            {
                for (var bit = 0; bit < 8; bit++)
                {
                    if ((mask & (1 << bit)) != 0) Place(bit);
                }
                Verify(mask);
                if (exhaustiveJoints)
                {
                    var bit = Enumerable.Range(0,8).First(b => (mask & (1<<b)) != 0);
                    BuildingTileV2Placement.RemoveCell(bit.ToString()); occupants.Remove(bit);
                    Verify(mask & ~(1<<bit));
                    Place(bit); Verify(mask);
                }
                if (mask == 0x7F)
                {
                    BuildingTileV2Placement.RemoveCell("6");
                    occupants.Remove(6);
                    Verify(0x3F);
                    Place(6);
                    Verify(0x7F);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                BuildingTileV2Placement.ClearPlacementState();
            }

            void Place(int bit)
            {
                var cell = new Vector3Int(bit & 1, (bit >> 1) & 1, (bit >> 2) & 1);
                var corners = Array.ConvertAll(CellCorners(cell), point => point + new Vector3(
                    0.08f * point.x * point.z + 0.1f * point.y, 0f, 0.09f * point.x + 0.035f * point.x * point.y));
                occupants.Add(bit, BuildingTileV2Placement.SpawnDeformedTile(
                    root.transform, corners, null, "Cell " + bit, bit.ToString(), solidContext: context).transform);
            }

            void Verify(int expected)
            {
                var edges = new Dictionary<(Vector3Int, Vector3Int), int>();
                var vertices = new List<Vector3>();
                var modeledJoint = false;
                foreach (var cell in occupants.Values)
                {
                    modeledJoint |= cell.Cast<Transform>().Any(child =>
                        child.GetComponent<BuildingTileDefinition>()?.PlacementVertexMask > 0);
                    AccumulateSurfaceEdges(cell, edges, vertices);
                }
                if(exhaustiveJoints)
                {
                    var defects=CountOpenVertexJointEdges(edges);
                    if(defects!=0) { failingJointMasks.Add(expected); Debug.Log($"JOINT DEFECT {expected:X2}: {defects} boundary/nonmanifold edges"); }
                    return;
                }
                if (!modeledJoint || CountOpenVertexJointEdges(edges) != 0)
                {
                    throw new InvalidOperationException("Skewed vertex joint " + expected.ToString("X2") + " has an open or missing surface.");
                }
            }
        }
    }

    private static void ValidateDisconnectedRadialSectors()
    {
        var spokes = new[]
        {
            new Vector3(-0.55f, 0f, 0f), new Vector3(-0.35f, 0f, -0.64f),
            new Vector3(0.31f, 0f, -0.52f), new Vector3(0.58f, 0f, 0f),
            new Vector3(0.04f, 0f, 0.29f)
        };
        var sectors = new BuildingTileV2Placement.FootprintSector[spokes.Length];
        for (var index = 0; index < spokes.Length; index++)
        {
            var a = spokes[index];
            var b = spokes[(index + 1) % spokes.Length];
            var center = (a + b) * 0.87f;
            sectors[index] = new BuildingTileV2Placement.FootprintSector(a, b, center);
        }

        var root = new GameObject("Split five-sector joint test");
        BuildingTileV2Placement.ClearPlacementState();
        try
        {
            var solid = new BuildingTileV2Placement.TileCellContext();
            Place(2, 0);
            var standalone = IsolatedGeometry();
            Place(0, 0); Place(4, 0);
            CheckIsolated();
            BuildingTileV2Placement.RemoveCell("Sector 0, layer 0");
            CheckIsolated();
            Place(0, 0); CheckIsolated();
            void CheckIsolated()
            {
                var isolated = root.transform.Find("Sector 2, layer 0");
                if (isolated == null || isolated.childCount != 8)
                    throw new InvalidOperationException("An isolated five-valence sector was consumed by another component's radial joint.");
                if (!standalone.SequenceEqual(IsolatedGeometry()))
                    throw new InvalidOperationException("Edge-only neighbors changed the isolated sector's surface geometry.");
            }
            Vector3Int[] IsolatedGeometry() => root.transform.Find("Sector 2, layer 0")
                .GetComponentsInChildren<MeshFilter>()
                .Where(filter => filter.sharedMesh != null)
                .SelectMany(filter => filter.sharedMesh.vertices.Select(vertex =>
                    Vector3Int.RoundToInt(filter.transform.TransformPoint(vertex) * 10000f)))
                .OrderBy(vertex => vertex.x).ThenBy(vertex => vertex.y).ThenBy(vertex => vertex.z).ToArray();
            void Place(int index, int layer)
            {
                var sector = sectors[index];
                var a = 2f * sector.EdgeA;
                var b = 2f * sector.EdgeB;
                var opposite = 4f * sector.Center - a - b;
                var bottom = layer * Vector3.up;
                var top = (layer + 1) * Vector3.up;
                var corners = new[] { bottom, a + bottom, opposite + bottom, b + bottom, top, a + top, opposite + top, b + top };
                var key = $"Sector {index}, layer {layer}";
                var footprint = new BuildingTileV2Placement.FootprintSector[][] { sectors, null, null, null };
                BuildingTileV2Placement.SpawnDeformedTile(
                    root.transform, corners, null, key, key, solidContext: solid, footprint: footprint);
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void ValidateSplitRadialJointShell()
    {
        var spokes = new[]
        {
            new Vector3(-0.55f, 0f, 0f), new Vector3(-0.35f, 0f, -0.64f),
            new Vector3(0.31f, 0f, -0.52f), new Vector3(0.58f, 0f, 0f),
            new Vector3(0.04f, 0f, 0.29f)
        };
        var sectors = new BuildingTileV2Placement.FootprintSector[spokes.Length];
        for (var index = 0; index < spokes.Length; index++)
        {
            var a = spokes[index];
            var b = spokes[(index + 1) % spokes.Length];
            var center = (a + b) * 0.87f;
            sectors[index] = new BuildingTileV2Placement.FootprintSector(a, b, center);
        }

        var root = new GameObject("Split five-sector joint test");
        BuildingTileV2Placement.ClearPlacementState();
        try
        {
            var solid = new BuildingTileV2Placement.TileCellContext();
            Place(0, -1);
            Place(1, -1);
            Place(0, 0);
            Place(2, 0);
            var edges = new Dictionary<(Vector3Int, Vector3Int), int>();
            AccumulateSurfaceEdges(root.transform, edges, new List<Vector3>());
            var modeledJoint = root.GetComponentsInChildren<BuildingTileDefinition>().Any(
                definition => definition.PlacementRadialCapValence == 5 && definition.PlacementRadialVertexMask == 0xA3);
            var openEdges = CountOpenVertexJointEdges(edges);
            var isolated = root.transform.Find("Sector 2, layer 0");
            if (modeledJoint || openEdges != 0 || isolated == null || isolated.childCount != 8)
                throw new InvalidOperationException($"Split five-sector step must keep its edge-only branch independent: {openEdges} open edges, bridging prefab {modeledJoint}.");

            void Place(int index, int layer)
            {
                var sector = sectors[index];
                var a = 2f * sector.EdgeA;
                var b = 2f * sector.EdgeB;
                var opposite = 4f * sector.Center - a - b;
                var bottom = layer * Vector3.up;
                var top = (layer + 1) * Vector3.up;
                var corners = new[] { bottom, a + bottom, opposite + bottom, b + bottom, top, a + top, opposite + top, b + top };
                var key = $"Sector {index}, layer {layer}";
                var footprint = new BuildingTileV2Placement.FootprintSector[][] { sectors, null, null, null };
                BuildingTileV2Placement.SpawnDeformedTile(
                    root.transform, corners, null, key, key, solidContext: solid, footprint: footprint);
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    public static void RunJointDeformationAudit()
    {
        var lattice=new Vector3[27];
        for(var z=-1;z<=1;z++)for(var y=-1;y<=1;y++)for(var x=-1;x<=1;x++)
            lattice[x+3*y+9*z+13]=new Vector3(x+0.18f*x*x+0.05f*y*y,y,z);
        Vector3 Sample(Vector3 p)=>BuildingTileV2Placement.EditorTestJointDeformation(lattice,p);
        const float epsilon=0.001f;
        var center=new Vector3(0,0.2f,0.3f);
        var left=(Sample(center)-Sample(center-Vector3.right*epsilon))/epsilon;
        var right=(Sample(center+Vector3.right*epsilon)-Sample(center))/epsilon;
        var jump=(left-right).magnitude;
        if(jump>0.003f)throw new InvalidOperationException($"Joint deformation retains a tangent discontinuity of {jump}.");
        var collar=new Vector3(0.85f,0.85f,0.3f);
        var collarLeft=(Sample(collar)-Sample(collar-Vector3.right*epsilon))/epsilon;
        var collarRight=(Sample(collar+Vector3.right*epsilon)-Sample(collar))/epsilon;
        if((collarLeft-collarRight).magnitude>0.01f)
            throw new InvalidOperationException("Joint outer collar introduced a diagonal tangent crease.");
        for(var z=-1;z<=1;z++)for(var y=-1;y<=1;y++)for(var x=-1;x<=1;x++)
            if((Sample(new Vector3(x,y,z))-lattice[x+3*y+9*z+13]).sqrMagnitude>1e-10f)
                throw new InvalidOperationException("Joint deformation moved an authored control point.");
        var boundary=Sample(new Vector3(1f,0.27f,0.31f));
        if((boundary-new Vector3(1.1935f,0.27f,0.31f)).sqrMagnitude>1e-10f)
            throw new InvalidOperationException("Joint deformation changed the neighboring tile boundary.");
        Debug.Log($"Joint deformation audit passed: tangent jump {jump:F6}, control points and outer boundary preserved.");
    }
    public static void RunPlacementGridAngleAudit()
    {
        var minimum = 180f;
        var maximum = 0f;
        foreach (var resolution in new[] { 8, 18, 27 })
        foreach (var seed in new[] { 0, 1, 42, 18731, -9281 })
        {
            var grid = TownscaperGridTopology.GenerateSoftQuadGrid(resolution, 21, -3.1f, 3.1f, seed);
            if (!TownscaperGridTopology.HasValidCornerAngles(grid, 70f, 110f))
                throw new InvalidOperationException($"Placement grid angle bound failed for resolution {resolution}, seed {seed}.");
            var repeat = TownscaperGridTopology.GenerateSoftQuadGrid(resolution, 21, -3.1f, 3.1f, seed);
            if (!grid.Vertices.SequenceEqual(repeat.Vertices))
                throw new InvalidOperationException("Placement grid generation is not deterministic.");
            var columns = resolution * 2;
            var top = grid.Vertices.Count - columns;
            for (var i = 0; i < columns; i++)
                if (Mathf.Abs(TownscaperGridTopology.ShortestThetaDelta(grid.Vertices[i].x, grid.Vertices[top + i].x)) > 0.00001f ||
                    Mathf.Abs(grid.Vertices[i].y + 3.1f) > 0.00001f || Mathf.Abs(grid.Vertices[top + i].y - 3.1f) > 0.00001f)
                    throw new InvalidOperationException("Soft placement grid broke its repeated water boundary.");
            foreach (var quad in grid.Quads)
            for (var corner = 0; corner < 4; corner++)
            {
                var center = grid.Vertices[quad.GetVertex(corner)];
                var a = grid.Vertices[quad.GetVertex((corner + 3) % 4)];
                var b = grid.Vertices[quad.GetVertex((corner + 1) % 4)];
                var angle = Vector2.Angle(new Vector2(TownscaperGridTopology.ShortestThetaDelta(center.x, a.x), a.y - center.y),
                    new Vector2(TownscaperGridTopology.ShortestThetaDelta(center.x, b.x), b.y - center.y));
                minimum = Mathf.Min(minimum, angle);
                maximum = Mathf.Max(maximum, angle);
            }
        }
        Debug.Log($"Placement grid angle audit passed: 15 seed/resolution combinations, corners {minimum:F3}..{maximum:F3} degrees; convexity, determinism and repeated boundaries verified.");
    }

    public static void RunFinalBuildingAudit()
    {
        RunPlacementGridAngleAudit();
        RunJointDeformationAudit();
        RunPlacementSurfaceRules();
        RunExhaustiveJointAudit();
        RunPlacementOrderAudit();
        RunPillarGridPlacementStressTest();
        RunNativeIntersectionAudit();
        RunNativeCoverageAudit();
        BuildingInteractionLightingAudit.Run();
    }
    private static bool coverageRender;
    public static void RunNativeCoverageAudit()
    {
        coverageRender=true;
        try { RunNativeBuildingSeams(); }
        finally { coverageRender=false; }
    }
    private static bool auditIntersections;
    public static void RunNativeIntersectionAudit()
    {
        auditIntersections=true;
        try { RunNativeBuildingSeams(); }
        finally { auditIntersections=false; }
    }
    [MenuItem("Tools/Pillars Above/Test Native Building Seams")]
    public static void RunNativeBuildingSeams()
    {
        var host = new GameObject("Native building seam audit");
        BuildingTileV2Placement.ClearPlacementState();
        try
        {
            var grid = host.AddComponent<PillarGridGenerator>();
            grid.Generate();
            var candidates = grid.Quads.Select((quad, index) => (quad, index))
                .Where(item => !grid.PillarQuads.Contains(item.quad))
                .OrderBy(item => (grid.MapWaterVertex(item.quad.Centroid) - Vector3.forward * 12f).sqrMagnitude)
                .Take(18).Select(item => item.index).ToArray();
            var band = Enumerable.Range(0, grid.EditorTestVerticalBandCount).First(b =>
                grid.EditorTestTryBuildUnifiedCellCorners(candidates[0], 0, 0, b, out var c) && c[0].y >= grid.WaterHeight);
            var placed = new List<GameObject>();
            for (var layer = 0; layer < 2; layer++)
            for (var i = 0; i < candidates.Length - layer * 9; i++)
            {
                var tile = grid.EditorTestPlaceUnifiedCellByIdentity(candidates[i], 0, 0, band + layer,
                    Vector3.up, out _, out _);
                if (tile == null) throw new InvalidOperationException("Native seam test placement failed.");
                placed.Add(tile);
                grid.EditorTestRebuildBuildingVisualBatch();
                var edges = new Dictionary<(Vector3Int, Vector3Int), int>();
                foreach (var filter in host.GetComponentsInChildren<MeshFilter>())
                    if (filter.name.StartsWith("Building batch - "))
                        AccumulateSurfaceEdges(filter.transform, edges, new List<Vector3>());
                var open = CountOpenVertexJointEdges(edges);
                if (open != 0) throw new InvalidOperationException($"Native building seams: {open} open edges after {placed.Count} cells, quad {candidates[i]}, layer {layer}.");
            }
            var removed = placed[21].GetComponent<GeneratedPlacedCellSurface>().PlacementKey;
            if (!grid.EditorTestRemoveCellByKey(removed)) throw new InvalidOperationException("Seam regression removal failed.");
            VerifyBatch();
            if (grid.EditorTestPlaceUnifiedCellByIdentity(candidates[3], 0, 0, band + 1,
                Vector3.up, out _, out _) == null) throw new InvalidOperationException("Seam regression refill failed.");
            VerifyBatch();
            for (var layer = 2; layer < 6; layer++)
            {
                grid.EditorTestPlaceUnifiedCellByIdentity(candidates[0], 0, 0, band + layer, Vector3.up, out _, out _);
                grid.EditorTestPlaceUnifiedCellByIdentity(candidates[8], 0, 0, band + layer, Vector3.up, out _, out _);
                VerifyBatch();
            }
            if(auditIntersections)
            {
                var intersections=0;
                var previousBackfaces=Physics.queriesHitBackfaces;Physics.queriesHitBackfaces=true;
                try
                {
                    foreach(var filter in host.GetComponentsInChildren<MeshFilter>())
                    {
                        if(!filter.name.StartsWith("Building batch - ")) continue;
                        var probe=new GameObject("Mesh intersection probe",typeof(MeshCollider));
                        probe.transform.SetPositionAndRotation(filter.transform.position,filter.transform.rotation);
                        probe.transform.localScale=filter.transform.lossyScale;
                        var collider=probe.GetComponent<MeshCollider>();collider.sharedMesh=filter.sharedMesh;
                        try
                        {
                            var vertices=filter.sharedMesh.vertices;var triangles=filter.sharedMesh.triangles;
                            for(var t=0;t<triangles.Length;t+=3)
                            for(var edge=0;edge<3;edge++)
                            {
                                var a=filter.transform.TransformPoint(vertices[triangles[t+edge]]);
                                var b=filter.transform.TransformPoint(vertices[triangles[t+(edge+1)%3]]);
                                var delta=b-a;var length=delta.magnitude;
                                if(length<0.0004f)continue;
                                if(collider.Raycast(new Ray(a+delta.normalized*0.0001f,delta.normalized),out var hit,length-0.0002f))
                                {
                                    if(hit.triangleIndex==t/3 || Mathf.Abs(Vector3.Dot(hit.normal,delta.normalized))<0.0001f) continue;
                                    var bary=hit.barycentricCoordinate;
                                    if(Mathf.Min(bary.x,Mathf.Min(bary.y,bary.z))<0.0001f)continue;
                                    var hitStart=hit.triangleIndex*3;
                                    var contactAtVertex=false;
                                    for(var corner=0;corner<3;corner++)
                                        contactAtVertex|=(filter.transform.TransformPoint(vertices[triangles[hitStart+corner]])-hit.point).sqrMagnitude<1e-8f;
                                    if(contactAtVertex)continue;
                                    if(intersections<20)Debug.Log($"SELF INTERSECTION at {hit.point} triangle {t/3} against {hit.triangleIndex}");
                                    intersections++;
                                }
                            }
                        }
                        finally{UnityEngine.Object.DestroyImmediate(probe);}
                    }
                }
                finally{Physics.queriesHitBackfaces=previousBackfaces;}
                if(intersections>0)throw new InvalidOperationException($"Native building mesh has {intersections} potential surface crossings.");
                Debug.Log("Native building mesh intersection audit passed.");
            }
            var bounds = new Bounds();
            var haveBounds = false;
            foreach (var renderer in host.GetComponentsInChildren<MeshRenderer>())
                if (renderer.name.StartsWith("Building batch - "))
                {
                    renderer.gameObject.layer = 30;
                    if(coverageRender) renderer.sharedMaterial = new Material(Shader.Find("Hidden/NativeMeshCoverage"));
                    if (!haveBounds) { bounds=renderer.bounds; haveBounds=true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
            var lightHost = new GameObject("Seam render light", typeof(Light));
            lightHost.GetComponent<Light>().type = LightType.Directional;
            lightHost.GetComponent<Light>().intensity = 1.1f;
            lightHost.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
            var cameraHost = new GameObject("Seam render camera", typeof(Camera));
            var rt = new RenderTexture(1200, 1000, 24);
            var capture = new Texture2D(1200, 1000, TextureFormat.RGB24, false);
            try
            {
                var camera = cameraHost.GetComponent<Camera>();
                camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.14f,0.18f,0.22f);
                camera.orthographic = true;
                camera.orthographicSize = bounds.extents.magnitude * 0.8f;
                camera.targetTexture = rt;
                for (var angle = 0; angle < 4; angle++)
                {
                    camera.transform.position = bounds.center + Quaternion.Euler(0, angle*90f+35f,0)*new Vector3(0,6,-10);
                    camera.transform.LookAt(bounds.center);
                    camera.Render();
                    RenderTexture.active=rt;
                    capture.ReadPixels(new Rect(0,0,1200,1000),0,0);
                    capture.Apply();
                    if(coverageRender)
                    {
                        var pixels=capture.GetPixels32();var holes=0;
                        for(var y=1;y<999;y++)for(var x=1;x<1199;x++)
                        {
                            var i=y*1200+x;
                            if(pixels[i].r<100 && pixels[i-1].r>250 && pixels[i+1].r>250 && pixels[i-1200].r>250 && pixels[i+1200].r>250)holes++;
                        }
                        if(holes>0)throw new InvalidOperationException($"Coverage render contains {holes} enclosed background pixels.");
                        Debug.Log($"Coverage view {angle}: no enclosed background pixels.");
                    }
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(System.IO.Path.GetTempPath(), (coverageRender ? "SafetyGreys-coverage-" : "SafetyGreys-seams-") + angle + ".png"),capture.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active=null;
                UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(lightHost);
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(capture);
            }
            Debug.Log("Native building seam audit passed: 35 placements across irregular quads, stepped bases and six-layer towers; removal, refill and four rendered views.");

            void VerifyBatch()
            {
                grid.EditorTestRebuildBuildingVisualBatch();
                var edges = new Dictionary<(Vector3Int, Vector3Int), int>();
                foreach (var filter in host.GetComponentsInChildren<MeshFilter>())
                    if (filter.name.StartsWith("Building batch - "))
                        AccumulateSurfaceEdges(filter.transform, edges, new List<Vector3>());
                if (grid.EditorTestBatchedBuildingVertexCount() != grid.EditorTestAuthoredTileSourceVertexCount())
                    throw new InvalidOperationException("Seam repair introduced new off-contour vertices.");
                if (CountOpenVertexJointEdges(edges) != 0)
                    throw new InvalidOperationException("Native building seams reopened after removal/refill.");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }
    public static void RunPlacementOrderAudit()
    {
        string reference=null;
        for(var reverse=0;reverse<2;reverse++)
        {
            BuildingTileV2Placement.ClearPlacementState();
            var host=new GameObject("Placement order audit");
            try
            {
                var grid=host.AddComponent<PillarGridGenerator>();grid.Generate();
                var quads=grid.Quads.Select((q,i)=>(q,i)).Where(x=>!grid.PillarQuads.Contains(x.q))
                    .OrderBy(x=>(grid.MapWaterVertex(x.q.Centroid)-Vector3.forward*12).sqrMagnitude).Take(18).Select(x=>x.i).ToArray();
                var band=Enumerable.Range(0,grid.EditorTestVerticalBandCount).First(b=>grid.EditorTestTryBuildUnifiedCellCorners(quads[0],0,0,b,out var c)&&c[0].y>=grid.WaterHeight);
                var sequence=Enumerable.Range(0,27).ToArray();if(reverse!=0)Array.Reverse(sequence);
                foreach(var index in sequence) grid.EditorTestPlaceUnifiedCellByIdentity(quads[index%18],0,0,band+index/18,Vector3.up,out _,out _);
                grid.EditorTestRebuildBuildingVisualBatch();
                var points=host.GetComponentsInChildren<MeshFilter>().Where(f=>f.name.StartsWith("Building batch - "))
                    .SelectMany(f=>f.sharedMesh.vertices.Select(v=>Vector3Int.RoundToInt(f.transform.TransformPoint(v)*10000))).OrderBy(v=>v.x).ThenBy(v=>v.y).ThenBy(v=>v.z);
                var signature=string.Join(";",points.Select(v=>v.ToString()));
                if(reference==null)reference=signature;
                else if(reference!=signature)throw new InvalidOperationException("Identical occupied cells produced different geometry when placed in reverse order.");
            }
            finally{UnityEngine.Object.DestroyImmediate(host);BuildingTileV2Placement.ClearPlacementState();}
        }
        Debug.Log("Placement order audit passed: forward/reverse native grid geometry is identical.");
    }
    private static int CountOpenVertexJointEdges(Dictionary<(Vector3Int, Vector3Int), int> edges)
    {
        var boundary = edges.Where(edge => edge.Value == 1).Select(edge => edge.Key).ToArray();
        var vertices = boundary.SelectMany(edge => new[] { edge.Item1, edge.Item2 }).Distinct().ToArray();
        var segments = new Dictionary<(Vector3Int, Vector3Int), int>();
        foreach (var (a, b) in boundary)
        {
            var direction = (Vector3)(b - a);
            var points = vertices.Where(point =>
            {
                var delta = (Vector3)(point - a);
                var fraction = Vector3.Dot(direction, delta) / direction.sqrMagnitude;
                return fraction >= 0f && fraction <= 1f &&
                    Vector3.Cross(direction.normalized, delta).sqrMagnitude < 2f;
            }).OrderBy(point => Vector3.Dot(point - a, direction)).ToArray();
            for (var index = 1; index < points.Length; index++)
            {
                var pair = (points[index - 1], points[index]);
                segments.TryGetValue(pair, out var count);
                segments[pair] = count + 1;
            }
        }
        return edges.Count(edge => edge.Value > 2) + segments.Count(edge => edge.Value != 2);
    }

    private static void ValidatePlacementSurfaceArrangement(string label, Vector3Int[] positions)
    {
        BuildingTileV2Placement.ClearPlacementState();
        var root = new GameObject("V3 Placement Surface Test");
        try
        {
            var occupied = new HashSet<Vector3Int>(positions);
            var containers = new Dictionary<Vector3Int, Transform>();
            foreach (var position in positions)
            {
                containers.Add(position, BuildingTileV2Placement.SpawnDeformedTile(
                    root.transform, CellCorners(position), null, "Cell " + Key(position), Key(position)).transform);
            }
            foreach (var position in positions)
            {
                var container = containers[position];
                ValidatePlacementSurfaceRoles(label, position, container, ExposedFaces(position, occupied), occupied);
                if (positions.Length == 1)
                {
                    ValidateRoundedShell(container, position, TileFace.None);
                }
            }
            if (label == "L corner" || label == "stair")
            {
                ValidateInsideCornerShell(label, occupied, containers);
            }

            if (positions.Length > 1)
            {
                var removed = positions[1];
                BuildingTileV2Placement.RemoveCell(Key(removed));
                occupied.Remove(removed);
                foreach (var position in occupied)
                {
                    ValidatePlacementSurfaceRoles(label + " after removal", position, containers[position],
                        ExposedFaces(position, occupied), occupied);
                }
                containers[removed] = BuildingTileV2Placement.SpawnDeformedTile(
                    root.transform, CellCorners(removed), null, "Restored cell", Key(removed)).transform;
                occupied.Add(removed);
                foreach (var position in occupied)
                {
                    ValidatePlacementSurfaceRoles(label + " after refill", position, containers[position],
                        ExposedFaces(position, occupied), occupied);
                }
                if (label == "L corner" || label == "stair")
                {
                    ValidateInsideCornerShell(label + " after refill", occupied, containers);
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void ValidatePlacementSurfaceRoles(
        string label, Vector3Int position, Transform container, TileFace exposed, HashSet<Vector3Int> occupied = null)
    {
        container.localScale = Vector3.one;
        for (var octant = 0; octant < OctantUVW.Length; octant++)
        {
            var expected = SingleCellOctantMask(octant) & exposed;
            var tile = FindOctantChild(container, octant);
            if (occupied != null && HasModeledJointAtOctant(position, octant, occupied))
            {
                if (tile != null)
                {
                    throw new InvalidOperationException(label + " retained a single-octant tile inside a modeled vertex joint.");
                }
                continue;
            }
            if (occupied != null && HasInsideCornerAtOctant(position, octant, occupied))
            {
                var cap = container.Cast<Transform>().FirstOrDefault(child =>
                    child.name.StartsWith("Inside Corner " + octant + " ", StringComparison.Ordinal));
                if (tile != null || ((cap != null) != (CountOpenFaces(expected) == 1)) ||
                    (cap != null && !cap.GetComponent<BuildingTileDefinition>().PlacementInsideCornerCap))
                {
                    throw new InvalidOperationException(label + " has an incorrect inside-corner rule at " + position + " octant " + octant);
                }
                continue;
            }
            if (expected == TileFace.None && tile == null)
            {
                continue;
            }

            var definition = tile != null ? tile.GetComponent<BuildingTileDefinition>() : null;
            if (expected == TileFace.None || definition == null || definition.PlacementSurfaceFaces != expected)
            {
                throw new InvalidOperationException(label + " " + position + " octant " + octant +
                    " expected " + expected + ", got " + (tile != null ? tile.name : "no tile") + ".");
            }

            var mesh = tile.GetComponentInChildren<MeshFilter>();
            if (mesh == null || mesh.sharedMesh == null || mesh.sharedMesh.vertexCount == 0)
            {
                throw new InvalidOperationException(label + " " + tile.name + " lost its modeled mesh.");
            }

            foreach (var face in Faces6)
            {
                var area = RuntimeSignedFaceArea(tile, face);
                if (((expected & face) != 0) != (area >= 0.1f))
                {
                    throw new InvalidOperationException(label + " " + tile.name + " has unexpected geometry for " + face + ".");
                }
            }
        }
    }

    private static bool HasModeledJointAtOctant(Vector3Int position, int octant, HashSet<Vector3Int> occupied)
    {
        var vertex = position + Vector3Int.RoundToInt(OctantUVW[octant]);
        var neighboring = occupied.Where(cell =>
            cell.x <= vertex.x && cell.x >= vertex.x - 1 &&
            cell.y <= vertex.y && cell.y >= vertex.y - 1 &&
            cell.z <= vertex.z && cell.z >= vertex.z - 1).ToArray();
        if (neighboring.Length < 4 || neighboring.Length == 8) return false;
        if (neighboring.Length == 4 && Enumerable.Range(0, 3).Any(axis =>
            neighboring.All(cell => cell[axis] == neighboring[0][axis])))
        {
            return false;
        }
        var reached = new HashSet<Vector3Int> { neighboring[0] };
        for (var pass = 0; pass < neighboring.Length; pass++)
        {
            foreach (var cell in neighboring)
            {
                if (FaceOffsets.Any(offset => reached.Contains(cell + offset))) reached.Add(cell);
            }
        }
        return reached.Count == neighboring.Length;
    }

    private static bool HasInsideCornerAtOctant(Vector3Int position, int octant, HashSet<Vector3Int> occupied)
    {
        var vertex = position + Vector3Int.RoundToInt(OctantUVW[octant]);
        var neighbors = occupied.Where(cell =>
            cell.x <= vertex.x && cell.x >= vertex.x - 1 &&
            cell.y <= vertex.y && cell.y >= vertex.y - 1 &&
            cell.z <= vertex.z && cell.z >= vertex.z - 1).ToArray();
        return neighbors.Length == 3 && neighbors.Any(cell =>
            neighbors.Count(other => (other - cell).sqrMagnitude == 1) == 2);
    }

    private static void ValidateInsideCornerShell(
        string label, HashSet<Vector3Int> occupied, Dictionary<Vector3Int, Transform> containers)
    {
        var edges = new Dictionary<(Vector3Int, Vector3Int), int>();
        var vertices = new List<Vector3>();
        var capCount = 0;
        foreach (var cell in occupied)
        {
            var container = containers[cell];
            capCount += container.Cast<Transform>().Count(child =>
                child.GetComponent<BuildingTileDefinition>()?.PlacementInsideCornerCap == true);
            AccumulateSurfaceEdges(container, edges, vertices);
        }

        if (capCount != 2 || edges.Count == 0 || edges.Any(edge => edge.Value != 2))
        {
            throw new InvalidOperationException(label + " is open after assigning " + capCount + " authored inside corner caps.");
        }
    }

    private static void ValidateSkewedInsideCorner(string label, Vector3Int[] positions)
    {
        BuildingTileV2Placement.ClearPlacementState();
        var root = new GameObject(label);
        try
        {
            var containers = new Dictionary<Vector3Int, Transform>();
            foreach (var position in positions)
            {
                var corners = Array.ConvertAll(CellCorners(position), point => point + new Vector3(
                    0.08f * point.x * point.z + 0.1f * point.y, 0f, 0.09f * point.x + 0.035f * point.x * point.y));
                containers.Add(position, BuildingTileV2Placement.SpawnDeformedTile(
                    root.transform, corners, null, "Cell " + Key(position), Key(position)).transform);
            }
            foreach (var container in containers.Values) container.localScale = Vector3.one;
            ValidateInsideCornerShell(label, new HashSet<Vector3Int>(positions), containers);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void ValidateRoundedShell(Transform container, Vector3Int cell, TileFace contact)
    {
        var edgeCounts = new Dictionary<(Vector3Int, Vector3Int), int>();
        AccumulateSurfaceEdges(container, edgeCounts, new List<Vector3>());

        var normal = FaceNormal(contact);
        var center = (CellMin(cell) + CellMax(cell)) * 0.5f;
        var contactPlane = Vector3.Dot(center + normal * CellSize * 0.5f, normal) * 10000f;
        foreach (var pair in edgeCounts)
        {
            if (pair.Value == 2) continue;
            var (a, b) = pair.Key;
            var onContact = contact != TileFace.None && pair.Value == 1 &&
                Mathf.Abs(Vector3.Dot(a, normal) - contactPlane) <= 1f &&
                Mathf.Abs(Vector3.Dot(b, normal) - contactPlane) <= 1f;
            if (!onContact)
            {
                throw new InvalidOperationException("The modeled rounded block has an open edge away from its contact face.");
            }
        }

        if (edgeCounts.Count == 0 || RuntimeSignedFaceArea(container, TileFace.PositiveY) >= CellSize * CellSize - 0.01f)
        {
            throw new InvalidOperationException("Expected a modeled rounded silhouette.");
        }
    }

    private static void AccumulateSurfaceEdges(
        Transform container, Dictionary<(Vector3Int, Vector3Int), int> edgeCounts, List<Vector3> weldedPositions)
    {
        foreach (var filter in container.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = filter.sharedMesh;
            var vertices = Array.ConvertAll(mesh.vertices, point => Weld(filter.transform.TransformPoint(point)));
            var triangles = mesh.triangles;
            for (var index = 0; index < triangles.Length; index += 3)
            {
                AddEdge(vertices[triangles[index]], vertices[triangles[index + 1]]);
                AddEdge(vertices[triangles[index + 1]], vertices[triangles[index + 2]]);
                AddEdge(vertices[triangles[index + 2]], vertices[triangles[index]]);
            }
        }

        Vector3Int Weld(Vector3 point)
        {
            const float toleranceSquared = 1e-8f;
            foreach (var existing in weldedPositions)
            {
                if ((existing - point).sqrMagnitude <= toleranceSquared)
                {
                    return Vector3Int.RoundToInt(existing * 10000f);
                }
            }
            weldedPositions.Add(point);
            return Vector3Int.RoundToInt(point * 10000f);
        }

        void AddEdge(Vector3Int a, Vector3Int b)
        {
            if (a == b) return;
            if (a.x > b.x || (a.x == b.x && (a.y > b.y || (a.y == b.y && a.z > b.z))))
            {
                (a, b) = (b, a);
            }
            var edge = (a, b);
            edgeCounts.TryGetValue(edge, out var count);
            edgeCounts[edge] = count + 1;
        }
    }

    private static void ValidateStoneBuildingContact()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var root = new GameObject("V3 Stone Contact Test");
        try
        {
            foreach (var direction in FaceOffsets)
            {
                var stone = CellCorners(Vector3Int.zero);
                var context = new BuildingTileV2Placement.TileCellContext();
                context.AddCell("stone", stone);
                var original = BuildingTileV2Placement.BuildContextualCellSignature(stone, "stone", context);
                var corners = CellCorners(direction);
                var building = BuildingTileV2Placement.SpawnDeformedTile(
                    root.transform, corners, null, "Building", "building", solidContext: context);
                var expected = ExposedFaces(direction, new HashSet<Vector3Int> { direction });
                ValidatePlacementSurfaceRoles("attached to stone", direction, building.transform, expected);
                var front = Faces6[Array.IndexOf(FaceOffsets, direction)];
                ValidateRoundedShell(building.transform, direction, TileFace.None);

                if (original != BuildingTileV2Placement.BuildContextualCellSignature(stone, "stone", context))
                {
                    throw new InvalidOperationException("Attaching a building opened the stone face at " + direction + ".");
                }

                var opposite = Faces6[Array.IndexOf(FaceOffsets, direction)];
                context.AddCarvedCell(corners);
                var carved = BuildingTileV2Placement.SpawnContextualOctantCell(
                    root.transform, stone, null, "Carved stone", "stone", context);
                var facePlanes = 0;
                foreach (Transform tile in carved.transform)
                {
                    var definition = tile.GetComponent<BuildingTileDefinition>();
                    if (tile.name.StartsWith("Carved Octant ", StringComparison.Ordinal) &&
                        definition != null && definition.PlacementSurfaceFaces == opposite)
                    {
                        facePlanes++;
                    }
                }
                if (facePlanes != 4)
                {
                    throw new InvalidOperationException("Carved face " + opposite + " needs four flush rule tiles.");
                }

                context.Clear();
                BuildingTileV2Placement.RefreshCellsTouching(stone);
                ValidatePlacementSurfaceRoles("after stone removal", direction, building.transform,
                    ExposedFaces(direction, new HashSet<Vector3Int> { direction }));
                BuildingTileV2Placement.RemoveCell("building");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void ValidateSkewedPlacementSurfaceRoles()
    {
        var root = new GameObject("Skewed V3 Placement Surface Test");
        var context = new BuildingTileV2Placement.TileCellContext();
        try
        {
            var center = CellCorners(Vector3Int.zero);
            foreach (var offset in FaceOffsets)
            {
                if (offset == Vector3Int.up) continue;
                var neighbor = CellCorners(offset);
                Skew(neighbor);
                context.AddCell(Key(offset), neighbor);
            }
            Skew(center);
            context.AddCell(Key(Vector3Int.zero), center);
            var cell = BuildingTileV2Placement.SpawnContextualOctantCell(
                root.transform, center, null, "Skewed top", Key(Vector3Int.zero), context);
            if (cell.transform.childCount != 4)
            {
                throw new InvalidOperationException("A covered skewed cell should have four top octants.");
            }

            var referenceCorners = new[] { center[2], center[3], center[6], center[7] };
            foreach (var point in referenceCorners)
            {
                var found = false;
                foreach (var filter in cell.GetComponentsInChildren<MeshFilter>())
                {
                    foreach (var vertex in filter.sharedMesh.vertices)
                    {
                        found |= (filter.transform.TransformPoint(vertex) - point).sqrMagnitude < 0.00001f;
                    }
                }
                if (!found) throw new InvalidOperationException("Skewed surface mesh missed grid corner " + point + ".");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }

        static void Skew(Vector3[] corners)
        {
            for (var index = 0; index < corners.Length; index++)
            {
                var point = corners[index];
                corners[index] = point + new Vector3(0.15f * point.z + 0.08f * point.x * point.z, 0f, 0f);
            }
        }
    }

    [MenuItem("Tools/Pillars Above/Test V3 Single Cell Uses 8 Corner Blocks")]
    public static void RunSingleCellCornerBlockTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var root = new GameObject("V3 Single Cell Corner Block Test");
        try
        {
            var placed = BuildingTileV2Placement.SpawnIsolatedOctantCell(
                root.transform,
                CellCorners(Vector3Int.zero),
                null,
                "Single Cell",
                "editor-test-single-cell-corners");
            if (placed == null)
            {
                throw new InvalidOperationException("Single cell placement did not create a BuildingTile container.");
            }

            if (placed.transform.childCount != 8)
            {
                throw new InvalidOperationException("Single cell should spawn exactly 8 authored octants, got " +
                                                    placed.transform.childCount + ".");
            }

            var cornerBlocks = new HashSet<string>();
            for (var index = 0; index < placed.transform.childCount; index++)
            {
                var prefabName = ExtractPrefabName(placed.transform.GetChild(index).name);
                if (!IsFullCornerBlock(prefabName))
                {
                    throw new InvalidOperationException("Single cell octant " + index +
                                                        " should use one of the authored 8 small corner blocks, got " +
                                                        (string.IsNullOrEmpty(prefabName) ? "unknown" : prefabName) + ".");
                }
                cornerBlocks.Add(prefabName);
                ValidateSmallCornerRuntimeBounds("Single cell", placed.transform.GetChild(index));
            }

            if (cornerBlocks.Count != 8)
            {
                throw new InvalidOperationException("Single cell should use all 8 authored corner variants, got " +
                                                    cornerBlocks.Count + ": " +
                                                    string.Join(", ", new List<string>(cornerBlocks).ToArray()) + ".");
            }

            UnityEngine.Object.DestroyImmediate(root);
            root = new GameObject("V3 Player Placement Corner Block Test");
            var generator = root.AddComponent<PillarGridGenerator>();
            var playerPlaced = generator.EditorTestPlaceUnifiedCell(
                CellCorners(Vector3Int.zero),
                Vector3.forward,
                "editor-test-player-single-cell-corners",
                false);
            var detail = playerPlaced != null ? playerPlaced.transform.Find("Building Tile Detail") : null;
            if (detail == null)
            {
                throw new InvalidOperationException("Player placement did not create Building Tile Detail.");
            }

            if (detail.childCount != 8)
            {
                throw new InvalidOperationException("Player placement should spawn exactly 8 authored octants, got " +
                                                    detail.childCount + ".");
            }

            cornerBlocks.Clear();
            for (var index = 0; index < detail.childCount; index++)
            {
                var prefabName = ExtractPrefabName(detail.GetChild(index).name);
                if (!IsFullCornerBlock(prefabName))
                {
                    throw new InvalidOperationException("Player placement octant " + index +
                                                        " should use one of the authored 8 small corner blocks, got " +
                                                        (string.IsNullOrEmpty(prefabName) ? "unknown" : prefabName) + ".");
                }
                cornerBlocks.Add(prefabName);
                ValidateSmallCornerRuntimeBounds("Player placement", detail.GetChild(index));
            }

            if (cornerBlocks.Count != 8)
            {
                throw new InvalidOperationException("Player placement should use all 8 authored corner variants, got " +
                                                    cornerBlocks.Count + ": " +
                                                    string.Join(", ", new List<string>(cornerBlocks).ToArray()) + ".");
            }

            Debug.Log("V3 single cell corner block test passed.");
        }
        finally
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    [MenuItem("Tools/Pillars Above/Test Pillar Cell Mesh Placement")]
    public static void RunPillarPlacementUsesVolumeTiles()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var cameraObject = new GameObject("Pillar Grid Cell Mesh Test Camera");
        var host = new GameObject("Pillar Grid Cell Mesh Placement Test");
        try
        {
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            cameraObject.transform.position = new Vector3(0f, 0f, -28f);
            cameraObject.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
            camera.fieldOfView = 60f;

            var generator = host.AddComponent<PillarGridGenerator>();
            generator.Generate();
            if (generator.EditorTestPillarRenderVertexCount <= 0 || generator.EditorTestPillarBuildingTileCellCount <= 0)
            {
                throw new InvalidOperationException("The pillar has no authored surface meshes.");
            }

            var chunks = host.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.name.StartsWith("Pillar Surface ", StringComparison.Ordinal)).ToArray();
            if (chunks.Length == 0 || chunks.Any(renderer =>
                renderer.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.On || !renderer.receiveShadows))
            {
                throw new InvalidOperationException("Pillar surface chunks must cast and receive shadows.");
            }

            var pillarRay = new Ray(cameraObject.transform.position, cameraObject.transform.forward);
            var rayPlaced = generator.EditorTestPlaceFromWorldRay(pillarRay, out var rayPlacementKey, out var rayMeshQuadIndex);
            if (rayPlaced == null || string.IsNullOrEmpty(rayPlacementKey) || rayMeshQuadIndex < 0)
            {
                throw new InvalidOperationException("PillarGridGenerator could not place from the pillar collider ray. key=" +
                                                    rayPlacementKey + " quad=" + rayMeshQuadIndex + ".");
            }
            generator.EditorTestRemoveCellByKey(rayPlacementKey);

            if (!generator.EditorTestRemoveInitialPillarCellFromWorldRay(pillarRay, out var pillarCellsBeforeRemove, out var pillarCellsAfterRemove) ||
                pillarCellsAfterRemove <= pillarCellsBeforeRemove)
            {
                throw new InvalidOperationException("PillarGridGenerator could not remove an initial pillar BuildingTile cell. before=" +
                                                    pillarCellsBeforeRemove + " after=" + pillarCellsAfterRemove + ".");
            }

            var placed = generator.EditorTestPlaceUnifiedCell(
                CellCorners(Vector3Int.zero),
                Vector3.forward,
                "editor-test-volume-tile-placement:0:0:0");
            if (placed == null)
            {
                throw new InvalidOperationException("PillarGridGenerator cell placement did not create a placed cell.");
            }

            var detail = placed.transform.Find("Building Tile Detail");
            if (detail == null)
            {
                throw new InvalidOperationException("PillarGridGenerator cell placement did not spawn authored BuildingTile visual detail.");
            }
            var placementAnimator = detail.GetComponentInParent<ElasticPlacedCellAnimator>();
            if (placementAnimator != null)
            {
                placementAnimator.EditorComplete();
            }
            ValidateGeneratedPlacedPlane(
                "PillarGridGenerator cell placement",
                "editor-test-volume-tile-placement:0:0:0",
                placed,
                TileFace.PositiveZ,
                CellCorners(Vector3Int.zero));

            var authoredRenderers = detail.GetComponentsInChildren<MeshRenderer>(true);
            if (authoredRenderers.Length == 0)
            {
                throw new InvalidOperationException("PillarGridGenerator authored cell visual has no renderers.");
            }

            var collider = placed.GetComponent<MeshCollider>();
            if (collider == null || collider.enabled || collider.sharedMesh == null)
            {
                throw new InvalidOperationException("PillarGridGenerator cell placement should keep the cell mesh collider disabled for custom raycast selection.");
            }

            var mesh = placed.GetComponent<MeshFilter>() != null ? placed.GetComponent<MeshFilter>().sharedMesh : null;
            if (mesh == null || mesh.vertexCount != 24)
            {
                throw new InvalidOperationException("PillarGridGenerator cell placement expected a 6-face cell mesh, got vertexCount=" +
                                                    (mesh != null ? mesh.vertexCount : 0) + ".");
            }

            var ray = new Ray(new Vector3(1f, 1f, 5f), Vector3.back);
            if (!generator.EditorTestRaycastPlacedCells(ray, out var hitKey, out var faceIndex) ||
                hitKey != "editor-test-volume-tile-placement:0:0:0" ||
                faceIndex != 1)
            {
                throw new InvalidOperationException("PillarGridGenerator cell placement raycast/hover target failed. key=" +
                                                    hitKey + " face=" + faceIndex + ".");
            }

            generator.EditorTestResetActiveCellOutlineBuildCount();
            var hoverHitCount = generator.EditorTestRaycastAndShowPlacedOutlineRepeated(ray, 2);
            if (hoverHitCount != 2 ||
                generator.EditorTestActiveCellOutlineBuildCount != 1 ||
                generator.EditorTestActiveCellOutlineVertexCount <= 0)
            {
                throw new InvalidOperationException("PillarGridGenerator cell hover outline failed. hits=" + hoverHitCount +
                                                    " builds=" + generator.EditorTestActiveCellOutlineBuildCount +
                                                    " vertices=" + generator.EditorTestActiveCellOutlineVertexCount + ".");
            }

            Debug.Log("PillarGridGenerator cell mesh placement test passed: vertices=" + mesh.vertexCount +
                      " triangles=" + (mesh.triangles.Length / 3) +
                      " outlineVertices=" + generator.EditorTestActiveCellOutlineVertexCount +
                      " pillarRenderVertices=" + generator.EditorTestPillarRenderVertexCount +
                      " pillarBuildingTileCells=" + generator.EditorTestPillarBuildingTileCellCount + ".");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(cameraObject);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunElasticPlacedCellAnimationTest()
    {
        var host = new GameObject("Elastic Placed Cell Animator Test");
        try
        {
            var animator = host.AddComponent<ElasticPlacedCellAnimator>();

            animator.PlayPlace();
            AssertScale("place start", host.transform.localScale.x, 0.8f, 0.0001f);
            animator.EditorStep(0.15f);
            AssertScaleBetween("place mid", host.transform.localScale.x, 1.0f, 1.1f);
            animator.EditorStep(0.15f);
            AssertScale("place overshoot target", host.transform.localScale.x, 1.1f, 0.002f);
            animator.EditorStep(0.18f);
            AssertScale("place settle", host.transform.localScale.x, 1f, 0.0001f);
            if (animator.EditorIsAnimating)
            {
                throw new InvalidOperationException("Place animation did not finish at the expected time.");
            }

            animator.PlayNeighborPulse();
            animator.EditorStep(0.13f);
            AssertScale("neighbor pulse peak", host.transform.localScale.x, 1.035f, 0.002f);
            animator.EditorStep(0.13f);
            AssertScale("neighbor pulse settle", host.transform.localScale.x, 1f, 0.0001f);
            if (animator.EditorIsAnimating)
            {
                throw new InvalidOperationException("Neighbor pulse animation did not finish at the expected time.");
            }

            animator.PlayRemoveAndDestroy();
            animator.EditorStep(0.12f);
            AssertScale("remove pulse peak", host.transform.localScale.x, 1.08f, 0.002f);
            animator.EditorStep(BuildingTileV2Placement.RemoveAnimationDuration - 0.121f);
            AssertScaleBetween("remove shrink", host.transform.localScale.x, 0.8f, 1.08f);

            Debug.Log("Elastic placed cell animation test passed.");
        }
        finally
        {
            if (host != null)
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }

    private static void AssertScale(string label, float actual, float expected, float tolerance)
    {
        if (Mathf.Abs(actual - expected) > tolerance)
        {
            throw new InvalidOperationException(label + " scale mismatch. actual=" +
                                                actual.ToString("F4") + " expected=" +
                                                expected.ToString("F4") + " tolerance=" +
                                                tolerance.ToString("F4") + ".");
        }
    }

    private static void AssertScaleBetween(string label, float actual, float minInclusive, float maxInclusive)
    {
        const float tolerance = 0.0001f;
        if (actual < minInclusive - tolerance || actual > maxInclusive + tolerance)
        {
            throw new InvalidOperationException(label + " scale is outside expected range. actual=" +
                                                actual.ToString("F4") + " range=" +
                                                minInclusive.ToString("F4") + ".." +
                                                maxInclusive.ToString("F4") + ".");
        }
    }

    [MenuItem("Tools/Pillars Above/Render V3 Large Flat Surface Snapshot")]
    public static void RunLargeFlatSurfaceSnapshot()
    {
        const string outputPath = "/tmp/PillarsAboveLargeFlatSurface.png";
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Large Flat Surface Snapshot");
        var lightObject = new GameObject("Snapshot Directional Light");
        var cameraObject = new GameObject("Snapshot Camera");
        Material snapshotMaterial = null;
        RenderTexture renderTexture = null;
        Texture2D texture = null;
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var placed = new List<GameObject>();
            for (var y = 0; y < 10; y++)
            {
                for (var x = 0; x < 10; x++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    placed.Add(generator.EditorTestPlaceUnifiedCell(
                        CellCorners(cell),
                        Vector3.forward,
                        "editor-snapshot-large-flat:" + Key(cell)));
                }
            }

            for (var index = 0; index < placed.Count; index++)
            {
                ValidateGeneratedPlacedPlane(
                    "PillarGridGenerator snapshot large flat placement",
                    index.ToString(),
                    placed[index],
                    TileFace.PositiveZ);
            }

            var snapshotShader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            snapshotMaterial = new Material(snapshotShader)
            {
                color = Color.white
            };
            snapshotMaterial.SetInt("_Cull", 0);
            DisableNonPlacedRenderers(host, placed);
            ApplySnapshotMaterial(placed, snapshotMaterial);

            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            lightObject.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
            RenderSettings.ambientLight = Color.white;

            var camera = cameraObject.AddComponent<Camera>();
            camera.backgroundColor = Color.red;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.orthographic = true;
            camera.orthographicSize = 11.5f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 80f;
            camera.transform.position = new Vector3(9f, 9f, 32f);
            camera.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);

            renderTexture = new RenderTexture(1024, 768, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = renderTexture;
            camera.Render();

            RenderTexture.active = renderTexture;
            texture = new Texture2D(renderTexture.width, renderTexture.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
            texture.Apply();
            RenderTexture.active = null;
            camera.targetTexture = null;

            ValidateSnapshotHasSolidWhiteSurface(texture);

            System.IO.File.WriteAllBytes(outputPath, texture.EncodeToPNG());
            var info = new System.IO.FileInfo(outputPath);
            if (!info.Exists || info.Length < 4096)
            {
                throw new InvalidOperationException("Snapshot render did not produce a useful image at " + outputPath + ".");
            }

            Debug.Log("V3 large flat surface snapshot saved: " + outputPath + " bytes=" + info.Length + ".");
        }
        finally
        {
            if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
            if (lightObject != null) UnityEngine.Object.DestroyImmediate(lightObject);
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            if (snapshotMaterial != null) UnityEngine.Object.DestroyImmediate(snapshotMaterial);
            if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
            if (renderTexture != null) UnityEngine.Object.DestroyImmediate(renderTexture);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    [MenuItem("Tools/Pillars Above/Render V3 Occupied Tile Visibility Snapshot")]
    public static void RunOccupiedTileVisibilitySnapshot()
    {
        const string outputPath = "/tmp/PillarsAboveOccupiedTileVisibility.png";
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Occupied Tile Visibility Snapshot");
        var lightObject = new GameObject("Occupied Visibility Directional Light");
        var cameraObject = new GameObject("Occupied Visibility Camera");
        Material snapshotMaterial = null;
        RenderTexture renderTexture = null;
        Texture2D texture = null;
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var placed = new List<GameObject>();
            for (var y = 0; y < 6; y++)
            {
                for (var x = 0; x < 6; x++)
                {
                    var cell = new Vector3Int(x, 0, y);
                    placed.Add(generator.EditorTestPlaceUnifiedCell(
                        CellCorners(cell),
                        Vector3.up,
                        "editor-snapshot-occupied-visibility:" + Key(cell)));
                }
            }

            for (var index = 0; index < placed.Count; index++)
            {
                ValidateGeneratedPlacedPlane(
                    "PillarGridGenerator occupied visibility snapshot placement",
                    index.ToString(),
                    placed[index],
                    TileFace.PositiveY,
                    CellCorners(new Vector3Int(index % 6, 0, index / 6)));
            }

            DisableNonPlacedRenderers(host, placed);
            var snapshotShader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            snapshotMaterial = new Material(snapshotShader)
            {
                color = Color.white
            };
            snapshotMaterial.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            ApplySnapshotMaterial(placed, snapshotMaterial);

            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
            RenderSettings.ambientLight = Color.white;

            var camera = cameraObject.AddComponent<Camera>();
            camera.backgroundColor = new Color(0.06f, 0.055f, 0.05f, 1f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.orthographic = true;
            camera.orthographicSize = 7.2f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 80f;
            camera.transform.position = new Vector3(5f, 32f, 5f);
            camera.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);

            renderTexture = new RenderTexture(1024, 768, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = renderTexture;
            camera.Render();

            RenderTexture.active = renderTexture;
            texture = new Texture2D(renderTexture.width, renderTexture.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
            texture.Apply();
            RenderTexture.active = null;
            camera.targetTexture = null;

            ValidateSnapshotHasVisibleWhiteSurface(texture, "occupied tile visibility");

            System.IO.File.WriteAllBytes(outputPath, texture.EncodeToPNG());
            var info = new System.IO.FileInfo(outputPath);
            if (!info.Exists || info.Length < 4096)
            {
                throw new InvalidOperationException("Occupied tile visibility snapshot did not produce a useful image at " + outputPath + ".");
            }

            Debug.Log("V3 occupied tile visibility snapshot saved: " + outputPath + " bytes=" + info.Length + ".");
        }
        finally
        {
            if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
            if (lightObject != null) UnityEngine.Object.DestroyImmediate(lightObject);
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            if (snapshotMaterial != null) UnityEngine.Object.DestroyImmediate(snapshotMaterial);
            if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
            if (renderTexture != null) UnityEngine.Object.DestroyImmediate(renderTexture);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void ApplySnapshotMaterial(List<GameObject> placed, Material snapshotMaterial)
    {
        for (var index = 0; index < placed.Count; index++)
        {
            var detail = placed[index] != null ? placed[index].transform.Find("Building Tile Detail") : null;
            if (detail == null)
            {
                continue;
            }

            var renderers = detail.GetComponentsInChildren<MeshRenderer>(true);
            for (var rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                if (renderers[rendererIndex] != null)
                {
                    renderers[rendererIndex].sharedMaterial = snapshotMaterial;
                }
            }
        }
    }

    private static void DisableNonPlacedRenderers(GameObject host, List<GameObject> placed)
    {
        if (host == null)
        {
            return;
        }

        var renderers = host.GetComponentsInChildren<MeshRenderer>(true);
        for (var index = 0; index < renderers.Length; index++)
        {
            var renderer = renderers[index];
            if (renderer == null)
            {
                continue;
            }
            renderer.enabled = IsRendererUnderPlacedDetail(renderer.transform, placed);
        }
    }

    private static bool IsRendererUnderPlacedDetail(Transform rendererTransform, List<GameObject> placed)
    {
        for (var index = 0; index < placed.Count; index++)
        {
            var detail = placed[index] != null ? placed[index].transform.Find("Building Tile Detail") : null;
            if (detail == null)
            {
                continue;
            }

            var current = rendererTransform;
            while (current != null)
            {
                if (current == detail)
                {
                    return true;
                }
                current = current.parent;
            }
        }

        return false;
    }

    private static Bounds CalculatePlacedVisualBounds(List<GameObject> placed)
    {
        var hasBounds = false;
        var bounds = new Bounds(Vector3.zero, Vector3.zero);
        for (var index = 0; index < placed.Count; index++)
        {
            var detail = placed[index] != null ? placed[index].transform.Find("Building Tile Detail") : null;
            if (detail == null)
            {
                continue;
            }

            var renderers = detail.GetComponentsInChildren<MeshRenderer>(true);
            for (var rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                var renderer = renderers[rendererIndex];
                if (renderer == null)
                {
                    continue;
                }
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
        }

        return hasBounds ? bounds : new Bounds(Vector3.zero, Vector3.one);
    }

    private static Vector3 AveragePrimaryNormal(List<GameObject> placed)
    {
        var sum = Vector3.zero;
        var count = 0;
        for (var index = 0; index < placed.Count; index++)
        {
            var surface = placed[index] != null ? placed[index].GetComponent<GeneratedPlacedCellSurface>() : null;
            if (surface == null || surface.PrimarySurfaceNormal.sqrMagnitude < 0.000001f)
            {
                continue;
            }

            sum += surface.PrimarySurfaceNormal.normalized;
            count++;
        }

        return count > 0 ? sum / count : Vector3.zero;
    }

    private static Vector3 AveragePlacedPlaneNormal(List<GameObject> placed)
    {
        var sum = Vector3.zero;
        var count = 0;
        for (var index = 0; index < placed.Count; index++)
        {
            var surface = placed[index] != null ? placed[index].GetComponent<GeneratedPlacedCellSurface>() : null;
            if (surface == null || surface.WorldCorners == null || surface.WorldCorners.Length != 8)
            {
                continue;
            }

            if (!TryGetSinglePlacedPlaneFace(placed[index], out var face))
            {
                continue;
            }

            var normal = SkewedFaceNormal(surface.WorldCorners, face);
            if (normal.sqrMagnitude < 0.000001f)
            {
                continue;
            }

            sum += normal.normalized;
            count++;
        }

        return count > 0 ? sum / count : AveragePrimaryNormal(placed);
    }

    [MenuItem("Tools/Pillars Above/Render V3 Real Wall Expansion Snapshot")]
    public static void RunRealWallExpansionSnapshot()
    {
        const string outputPath = "/tmp/PillarsAboveRealWallExpansion.png";
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Real Wall Expansion Snapshot");
        var lightObject = new GameObject("Real Wall Snapshot Directional Light");
        var cameraObject = new GameObject("Real Wall Snapshot Camera");
        Material snapshotMaterial = null;
        RenderTexture renderTexture = null;
        Texture2D texture = null;
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            generator.Generate();

            var placed = new List<GameObject>();
            var center = generator.EditorTestPlaceUnifiedCellByIdentity(
                0,
                0,
                0,
                4,
                Vector3.forward,
                out _,
                out _);
            if (center == null)
            {
                throw new InvalidOperationException("Real wall snapshot could not place the center cell.");
            }
            placed.Add(center);

            var primaryFace = generator.EditorTestBestPrimaryFaceIndex(center);
            for (var face = 2; face <= 5; face++)
            {
                if (face == primaryFace)
                {
                    continue;
                }

                var expanded = generator.EditorTestPlaceResolvedFromPlacedCellFace(
                    center,
                    face,
                    "editor-snapshot-real-wall:" + face,
                    out _,
                    out _,
                    out _);
                if (expanded != null)
                {
                    ValidateGeneratedPlacedSinglePlane(
                        "PillarGridGenerator real wall snapshot expansion face " + face,
                        face.ToString(),
                        expanded);
                    placed.Add(expanded);
                }
            }

            if (placed.Count < 3)
            {
                throw new InvalidOperationException("Real wall snapshot did not create enough adjacent surface cells. count=" + placed.Count + ".");
            }

            var snapshotShader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            snapshotMaterial = new Material(snapshotShader)
            {
                color = Color.white
            };
            DisableNonPlacedRenderers(host, placed);
            ApplySnapshotMaterial(placed, snapshotMaterial);

            var bounds = CalculatePlacedVisualBounds(placed);
            var viewNormal = AveragePlacedPlaneNormal(placed);
            if (viewNormal.sqrMagnitude < 0.000001f)
            {
                viewNormal = Vector3.forward;
            }
            viewNormal.Normalize();

            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            lightObject.transform.rotation = Quaternion.LookRotation(-viewNormal, Vector3.up);
            RenderSettings.ambientLight = Color.white;

            var camera = cameraObject.AddComponent<Camera>();
            camera.backgroundColor = Color.red;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(0.5f, Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y, bounds.extents.z)) * 1.25f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 120f;
            camera.transform.position = bounds.center + viewNormal * 28f;
            camera.transform.rotation = Quaternion.LookRotation(-viewNormal, Vector3.up);

            renderTexture = new RenderTexture(1024, 768, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = renderTexture;
            camera.Render();

            RenderTexture.active = renderTexture;
            texture = new Texture2D(renderTexture.width, renderTexture.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
            texture.Apply();
            if (CountWhiteSamples(texture) < 96)
            {
                camera.transform.position = bounds.center - viewNormal * 28f;
                camera.transform.rotation = Quaternion.LookRotation(viewNormal, Vector3.up);
                camera.Render();
                texture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
                texture.Apply();
            }
            RenderTexture.active = null;
            camera.targetTexture = null;

            System.IO.File.WriteAllBytes(outputPath, texture.EncodeToPNG());
            var info = new System.IO.FileInfo(outputPath);
            if (!info.Exists || info.Length < 4096)
            {
                throw new InvalidOperationException("Real wall snapshot render did not produce a useful image at " + outputPath + ".");
            }
            ValidateSnapshotHasVisibleWhiteSurface(texture, "real wall expansion");

            Debug.Log("V3 real wall expansion snapshot saved: " + outputPath + " bytes=" + info.Length + ".");
        }
        finally
        {
            if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
            if (lightObject != null) UnityEngine.Object.DestroyImmediate(lightObject);
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            if (snapshotMaterial != null) UnityEngine.Object.DestroyImmediate(snapshotMaterial);
            if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
            if (renderTexture != null) UnityEngine.Object.DestroyImmediate(renderTexture);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    [MenuItem("Tools/Pillars Above/Render V3 Real Wall Patch Snapshot")]
    public static void RunRealWallPatchSnapshot()
    {
        const string outputPath = "/tmp/PillarsAboveRealWallPatch.png";
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Real Wall Patch Snapshot");
        var lightObject = new GameObject("Real Wall Patch Snapshot Directional Light");
        var cameraObject = new GameObject("Real Wall Patch Snapshot Camera");
        Material snapshotMaterial = null;
        RenderTexture renderTexture = null;
        Texture2D texture = null;
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            generator.Generate();

            var placed = new List<GameObject>();
            var seenKeys = new HashSet<string>();
            var queue = new Queue<GameObject>();
            var center = generator.EditorTestPlaceUnifiedCellByIdentity(
                0,
                0,
                0,
                4,
                Vector3.forward,
                out var centerKey,
                out _);
            if (center == null)
            {
                throw new InvalidOperationException("Real wall patch snapshot could not place the center cell.");
            }

            placed.Add(center);
            seenKeys.Add(centerKey);
            queue.Enqueue(center);
            var patchNormal = center.GetComponent<GeneratedPlacedCellSurface>().PrimarySurfaceNormal.normalized;

            while (queue.Count > 0 && placed.Count < 9)
            {
                var source = queue.Dequeue();
                var sourcePrimaryFace = generator.EditorTestBestPrimaryFaceIndex(source);
                for (var face = 2; face <= 5 && placed.Count < 9; face++)
                {
                    if (face == sourcePrimaryFace)
                    {
                        continue;
                    }

                    var expanded = generator.EditorTestPlaceResolvedFromPlacedCellFace(
                        source,
                        face,
                        "editor-snapshot-real-wall-patch:" + placed.Count + ":" + face,
                        out var expandedKey,
                        out _,
                        out _);
                    if (expanded == null || !seenKeys.Add(expandedKey))
                    {
                        continue;
                    }

                    var expandedSurface = expanded.GetComponent<GeneratedPlacedCellSurface>();
                    var samePatchSurface = expandedSurface != null &&
                                           expandedSurface.PrimarySurfaceNormal.sqrMagnitude > 0.000001f &&
                                           Vector3.Dot(expandedSurface.PrimarySurfaceNormal.normalized, patchNormal) > 0.78f;
                    if (!samePatchSurface || !TryGetSinglePlacedPlaneFace(expanded, out _))
                    {
                        generator.EditorTestRemoveCellByKey(expandedKey);
                        continue;
                    }
                    ValidateGeneratedPlacedSinglePlane(
                        "PillarGridGenerator real wall patch expansion face " + face,
                        expandedKey,
                        expanded);
                    placed.Add(expanded);
                    queue.Enqueue(expanded);
                }
            }

            if (placed.Count < 6)
            {
                throw new InvalidOperationException("Real wall patch snapshot did not create enough adjacent surface cells. count=" + placed.Count + ".");
            }

            var snapshotShader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            snapshotMaterial = new Material(snapshotShader)
            {
                color = Color.white
            };
            snapshotMaterial.SetInt("_Cull", 0);
            DisableNonPlacedRenderers(host, placed);
            ApplySnapshotMaterial(placed, snapshotMaterial);

            var bounds = CalculatePlacedVisualBounds(placed);
            var viewNormal = AveragePlacedPlaneNormal(placed);
            if (viewNormal.sqrMagnitude < 0.000001f)
            {
                viewNormal = Vector3.forward;
            }
            viewNormal.Normalize();

            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            lightObject.transform.rotation = Quaternion.LookRotation(-viewNormal, Vector3.up);
            RenderSettings.ambientLight = Color.white;

            var camera = cameraObject.AddComponent<Camera>();
            camera.backgroundColor = Color.red;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(0.5f, Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y, bounds.extents.z)) * 1.35f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 120f;
            camera.transform.position = bounds.center + viewNormal * 28f;
            camera.transform.rotation = Quaternion.LookRotation(-viewNormal, Vector3.up);

            renderTexture = new RenderTexture(1024, 768, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = renderTexture;
            camera.Render();

            RenderTexture.active = renderTexture;
            texture = new Texture2D(renderTexture.width, renderTexture.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
            texture.Apply();
            if (CountWhiteSamples(texture) < 96)
            {
                camera.transform.position = bounds.center - viewNormal * 28f;
                camera.transform.rotation = Quaternion.LookRotation(viewNormal, Vector3.up);
                camera.Render();
                texture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
                texture.Apply();
            }
            RenderTexture.active = null;
            camera.targetTexture = null;

            System.IO.File.WriteAllBytes(outputPath, texture.EncodeToPNG());
            var info = new System.IO.FileInfo(outputPath);
            if (!info.Exists || info.Length < 4096)
            {
                throw new InvalidOperationException("Real wall patch snapshot render did not produce a useful image at " + outputPath + ".");
            }
            ValidateSnapshotHasVisibleWhiteSurface(texture, "real wall patch");

            Debug.Log("V3 real wall patch snapshot saved: " + outputPath + " bytes=" + info.Length + " cells=" + placed.Count + ".");
        }
        finally
        {
            if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
            if (lightObject != null) UnityEngine.Object.DestroyImmediate(lightObject);
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            if (snapshotMaterial != null) UnityEngine.Object.DestroyImmediate(snapshotMaterial);
            if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
            if (renderTexture != null) UnityEngine.Object.DestroyImmediate(renderTexture);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    [MenuItem("Tools/Pillars Above/Render V3 Raw Wall Patch Snapshot")]
    public static void RunRawWallPatchSnapshot()
    {
        const string outputPath = "/tmp/PillarsAboveRawWallPatch.png";
        const int band = 4;
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Raw Wall Patch Snapshot");
        var lightObject = new GameObject("Raw Wall Patch Snapshot Directional Light");
        var cameraObject = new GameObject("Raw Wall Patch Snapshot Camera");
        Material snapshotMaterial = null;
        RenderTexture renderTexture = null;
        Texture2D texture = null;
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            generator.Generate();

            if (!TryFindRawWallPatch(generator, band, 9, out var patchCells, out var patchNormal))
            {
                throw new InvalidOperationException("Raw wall patch snapshot could not find a same-surface quad patch.");
            }

            var placed = new List<GameObject>();
            for (var index = 0; index < patchCells.Count; index++)
            {
                var patchCell = patchCells[index];
                var placedCell = generator.EditorTestPlaceUnifiedCellByIdentity(
                    patchCell.QuadIndex,
                    patchCell.TileX,
                    patchCell.TileZ,
                    patchCell.Band,
                    patchCell.Normal,
                    out var key,
                    out _);
                if (placedCell == null)
                {
                    throw new InvalidOperationException("Raw wall patch could not place cell " + patchCell + ".");
                }

                if (!TryGetSinglePlacedPlaneFace(placedCell, out var planeFace) || planeFace != patchCell.Face)
                {
                    generator.EditorTestRemoveCellByKey(key);
                    continue;
                }

                ValidateGeneratedPlacedSinglePlane("PillarGridGenerator raw wall patch", key, placedCell);
                placed.Add(placedCell);
            }

            if (placed.Count < 3)
            {
                throw new InvalidOperationException("Raw wall patch kept too few visible same-surface cells. count=" + placed.Count + ".");
            }

            var snapshotShader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            snapshotMaterial = new Material(snapshotShader)
            {
                color = Color.white
            };
            snapshotMaterial.SetInt("_Cull", 0);
            DisableNonPlacedRenderers(host, placed);
            ApplySnapshotMaterial(placed, snapshotMaterial);

            var bounds = CalculatePlacedVisualBounds(placed);
            var viewNormal = AveragePlacedPlaneNormal(placed);
            if (viewNormal.sqrMagnitude < 0.000001f)
            {
                viewNormal = patchNormal;
            }
            viewNormal.Normalize();

            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            lightObject.transform.rotation = Quaternion.LookRotation(-viewNormal, Vector3.up);
            RenderSettings.ambientLight = Color.white;

            var camera = cameraObject.AddComponent<Camera>();
            camera.backgroundColor = Color.red;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(0.5f, Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y, bounds.extents.z)) * 1.35f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 120f;
            camera.transform.position = bounds.center + viewNormal * 28f;
            camera.transform.rotation = Quaternion.LookRotation(-viewNormal, Vector3.up);

            renderTexture = new RenderTexture(1024, 768, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = renderTexture;
            camera.Render();

            RenderTexture.active = renderTexture;
            texture = new Texture2D(renderTexture.width, renderTexture.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
            texture.Apply();
            if (CountWhiteSamples(texture) < 96)
            {
                camera.transform.position = bounds.center - viewNormal * 28f;
                camera.transform.rotation = Quaternion.LookRotation(viewNormal, Vector3.up);
                camera.Render();
                texture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
                texture.Apply();
            }
            RenderTexture.active = null;
            camera.targetTexture = null;

            System.IO.File.WriteAllBytes(outputPath, texture.EncodeToPNG());
            var info = new System.IO.FileInfo(outputPath);
            if (!info.Exists || info.Length < 4096)
            {
                throw new InvalidOperationException("Raw wall patch snapshot render did not produce a useful image at " + outputPath + ".");
            }
            ValidateSnapshotHasVisibleWhiteSurface(texture, "raw wall patch");

            Debug.Log("V3 raw wall patch snapshot saved: " + outputPath + " bytes=" + info.Length + " cells=" + placed.Count + ".");
        }
        finally
        {
            if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
            if (lightObject != null) UnityEngine.Object.DestroyImmediate(lightObject);
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            if (snapshotMaterial != null) UnityEngine.Object.DestroyImmediate(snapshotMaterial);
            if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
            if (renderTexture != null) UnityEngine.Object.DestroyImmediate(renderTexture);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private struct RawWallPatchCell
    {
        public int QuadIndex;
        public int TileX;
        public int TileZ;
        public int Band;
        public TileFace Face;
        public Vector3 Normal;
        public Vector3 Center;

        public override string ToString()
        {
            return "quad=" + QuadIndex + " tile=(" + TileX + "," + TileZ + ") band=" + Band + " face=" + Face;
        }
    }

    private static bool TryFindRawWallPatch(PillarGridGenerator generator, int band, int targetCount, out List<RawWallPatchCell> patchCells, out Vector3 patchNormal)
    {
        patchCells = null;
        patchNormal = Vector3.zero;
        var candidates = BuildRawWallPatchCandidates(generator, band);
        for (var seedIndex = 0; seedIndex < candidates.Count; seedIndex++)
        {
            var result = BuildSameNormalRawWallPatch(generator, candidates, seedIndex, targetCount);
            if (result.Count < Mathf.Min(4, targetCount))
            {
                continue;
            }

            patchCells = result;
            patchNormal = candidates[seedIndex].Normal;
            return true;
        }

        return false;
    }

    private static List<RawWallPatchCell> BuildRawWallPatchCandidates(PillarGridGenerator generator, int seedBand)
    {
        var candidates = new List<RawWallPatchCell>();
        var minimumBand = Mathf.Max(0, seedBand - 4);
        var maximumBand = Mathf.Min(generator.EditorTestVerticalBandCount - 1, seedBand + 8);
        for (var quadIndex = 0; quadIndex < generator.EditorTestQuadCount; quadIndex++)
        {
            for (var band = minimumBand; band <= maximumBand; band++)
            {
                if (!generator.EditorTestTryBuildUnifiedCellCorners(quadIndex, 0, 0, band, out var corners))
                {
                    continue;
                }

                for (var faceIndex = 2; faceIndex < Faces6.Length; faceIndex++)
                {
                    var face = Faces6[faceIndex];
                    var normal = SkewedFaceNormal(corners, face);
                    if (normal.sqrMagnitude < 0.000001f)
                    {
                        continue;
                    }

                    normal.Normalize();
                    if (Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.35f)
                    {
                        continue;
                    }

                    candidates.Add(new RawWallPatchCell
                    {
                        QuadIndex = quadIndex,
                        TileX = 0,
                        TileZ = 0,
                        Band = band,
                        Face = face,
                        Normal = normal,
                        Center = FaceCenter(corners, face)
                    });
                }
            }
        }

        return candidates;
    }

    private static List<RawWallPatchCell> BuildSameNormalRawWallPatch(PillarGridGenerator generator, List<RawWallPatchCell> candidates, int seedIndex, int targetCount)
    {
        var result = new List<RawWallPatchCell>();
        if (seedIndex < 0 || seedIndex >= candidates.Count)
        {
            return result;
        }

        var seed = candidates[seedIndex];
        var normal = seed.Normal;
        var edgeCandidates = new Dictionary<string, List<int>>();
        for (var index = 0; index < candidates.Count; index++)
        {
            if (Vector3.Dot(candidates[index].Normal, normal) < 0.96f)
            {
                continue;
            }

            if (!TryBuildRawWallPatchFaceEdges(generator, candidates[index], out var edges))
            {
                continue;
            }

            for (var edgeIndex = 0; edgeIndex < edges.Length; edgeIndex++)
            {
                if (!edgeCandidates.TryGetValue(edges[edgeIndex], out var list))
                {
                    list = new List<int>();
                    edgeCandidates.Add(edges[edgeIndex], list);
                }

                list.Add(index);
            }
        }

        var seen = new HashSet<int>();
        var queue = new Queue<int>();
        seen.Add(seedIndex);
        queue.Enqueue(seedIndex);
        while (queue.Count > 0)
        {
            var index = queue.Dequeue();
            var cell = candidates[index];
            if (Vector3.Dot(cell.Normal, normal) < 0.96f)
            {
                continue;
            }

            result.Add(cell);
            if (!TryBuildRawWallPatchFaceEdges(generator, cell, out var edges))
            {
                continue;
            }

            for (var edgeIndex = 0; edgeIndex < edges.Length; edgeIndex++)
            {
                if (!edgeCandidates.TryGetValue(edges[edgeIndex], out var neighbors))
                {
                    continue;
                }

                for (var neighborIndex = 0; neighborIndex < neighbors.Count; neighborIndex++)
                {
                    var neighbor = neighbors[neighborIndex];
                    if (neighbor != index && seen.Add(neighbor))
                    {
                        queue.Enqueue(neighbor);
                    }
                }
            }
        }

        if (result.Count < targetCount)
        {
            return result;
        }

        return SelectBroadConnectedRawWallPatch(result, targetCount);
    }

    private static List<RawWallPatchCell> SelectBroadConnectedRawWallPatch(List<RawWallPatchCell> component, int targetCount)
    {
        var selected = new List<RawWallPatchCell>();
        if (component.Count <= targetCount)
        {
            selected.AddRange(component);
            return selected;
        }

        var center = Vector3.zero;
        for (var index = 0; index < component.Count; index++)
        {
            center += component[index].Center;
        }
        center /= component.Count;

        component.Sort((a, b) =>
            Vector3.SqrMagnitude(a.Center - center).CompareTo(Vector3.SqrMagnitude(b.Center - center)));

        for (var index = 0; index < component.Count && selected.Count < targetCount * 3; index++)
        {
            selected.Add(component[index]);
        }

        selected.Sort((a, b) =>
        {
            var ay = a.Center.y.CompareTo(b.Center.y);
            return ay != 0 ? ay : a.Center.x.CompareTo(b.Center.x);
        });

        while (selected.Count > targetCount)
        {
            var bestRemove = -1;
            var bestArea = -1f;
            for (var index = 0; index < selected.Count; index++)
            {
                var candidate = new List<RawWallPatchCell>(selected);
                candidate.RemoveAt(index);
                var area = ProjectedPatchArea(candidate);
                if (area > bestArea)
                {
                    bestArea = area;
                    bestRemove = index;
                }
            }

            if (bestRemove < 0)
            {
                break;
            }

            selected.RemoveAt(bestRemove);
        }

        return selected;
    }

    private static float ProjectedPatchArea(List<RawWallPatchCell> cells)
    {
        if (cells == null || cells.Count == 0)
        {
            return 0f;
        }

        var normal = cells[0].Normal.sqrMagnitude > 0.000001f ? cells[0].Normal.normalized : Vector3.forward;
        var axisU = Vector3.Cross(Vector3.up, normal);
        if (axisU.sqrMagnitude < 0.000001f)
        {
            axisU = Vector3.Cross(Vector3.right, normal);
        }
        axisU.Normalize();
        var axisV = Vector3.Cross(normal, axisU).normalized;
        var minU = float.MaxValue;
        var maxU = float.MinValue;
        var minV = float.MaxValue;
        var maxV = float.MinValue;
        for (var index = 0; index < cells.Count; index++)
        {
            var center = cells[index].Center;
            var u = Vector3.Dot(center, axisU);
            var v = Vector3.Dot(center, axisV);
            minU = Mathf.Min(minU, u);
            maxU = Mathf.Max(maxU, u);
            minV = Mathf.Min(minV, v);
            maxV = Mathf.Max(maxV, v);
        }

        var width = maxU - minU;
        var height = maxV - minV;
        if (width <= 0.0001f || height <= 0.0001f)
        {
            return 0f;
        }

        var aspect = Mathf.Min(width, height) / Mathf.Max(width, height);
        return width * height * Mathf.Clamp01(aspect * 2f);
    }

    private static bool TryBuildRawWallPatchFaceEdges(PillarGridGenerator generator, RawWallPatchCell cell, out string[] edges)
    {
        edges = null;
        if (generator == null ||
            !generator.EditorTestTryBuildUnifiedCellCorners(cell.QuadIndex, cell.TileX, cell.TileZ, cell.Band, out var corners))
        {
            return false;
        }

        edges = FaceEdgeKeys(corners, cell.Face);
        return true;
    }

    private static bool TryGetMatchingWallFace(Vector3[] corners, Vector3 normal, out TileFace face)
    {
        face = TileFace.None;
        var bestDot = 0.92f;
        for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
        {
            var candidate = SkewedFaceNormal(corners, Faces6[faceIndex]);
            if (candidate.sqrMagnitude > 0.000001f &&
                Mathf.Abs(Vector3.Dot(candidate.normalized, Vector3.up)) <= 0.35f &&
                Vector3.Dot(candidate.normalized, normal) > bestDot)
            {
                bestDot = Vector3.Dot(candidate.normalized, normal);
                face = Faces6[faceIndex];
            }
        }

        return face != TileFace.None;
    }

    private static bool FacesShareEdge(Vector3[] aCorners, TileFace aFace, Vector3[] bCorners, TileFace bFace)
    {
        var aEdges = FaceEdgeKeys(aCorners, aFace);
        var bEdges = FaceEdgeKeys(bCorners, bFace);
        for (var a = 0; a < aEdges.Length; a++)
        {
            for (var b = 0; b < bEdges.Length; b++)
            {
                if (aEdges[a] == bEdges[b])
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string[] FaceEdgeKeys(Vector3[] corners, TileFace face)
    {
        var indices = FaceCornerIndicesFor(face);
        return new[]
        {
            EdgeKey(corners[indices[0]], corners[indices[1]]),
            EdgeKey(corners[indices[1]], corners[indices[2]]),
            EdgeKey(corners[indices[2]], corners[indices[3]]),
            EdgeKey(corners[indices[3]], corners[indices[0]])
        };
    }

    private static Vector3 FaceCenter(Vector3[] corners, TileFace face)
    {
        var indices = FaceCornerIndicesFor(face);
        return (corners[indices[0]] + corners[indices[1]] + corners[indices[2]] + corners[indices[3]]) * 0.25f;
    }

    private static string EdgeKey(Vector3 a, Vector3 b)
    {
        var first = PointKey(a);
        var second = PointKey(b);
        return string.CompareOrdinal(first, second) <= 0 ? first + "|" + second : second + "|" + first;
    }

    private static string PointKey(Vector3 point)
    {
        return point.x.ToString("F2") + "," + point.y.ToString("F2") + "," + point.z.ToString("F2");
    }

    private static int CountWhiteSamples(Texture2D texture)
    {
        var whiteCount = 0;
        for (var y = texture.height / 5; y < texture.height * 4 / 5; y += 3)
        {
            for (var x = texture.width / 5; x < texture.width * 4 / 5; x += 3)
            {
                var pixel = texture.GetPixel(x, y);
                if (pixel.r > 0.8f && pixel.g > 0.8f && pixel.b > 0.8f)
                {
                    whiteCount++;
                }
            }
        }

        return whiteCount;
    }

    private static void ValidateSnapshotHasSolidWhiteSurface(Texture2D texture)
    {
        var sampleCount = 0;
        var redHoleCount = 0;
        for (var y = texture.height / 4; y < texture.height * 3 / 4; y += 4)
        {
            for (var x = texture.width / 4; x < texture.width * 3 / 4; x += 4)
            {
                var pixel = texture.GetPixel(x, y);
                if (pixel.r > 0.8f && pixel.g < 0.2f && pixel.b < 0.2f)
                {
                    redHoleCount++;
                }
                sampleCount++;
            }
        }

        if (sampleCount == 0 || redHoleCount > sampleCount / 10)
        {
            throw new InvalidOperationException("Snapshot large flat surface still shows background holes. redSamples=" +
                                                redHoleCount + " totalSamples=" + sampleCount + ".");
        }
    }

    private static void ValidateSnapshotHasVisibleWhiteSurface(Texture2D texture, string label)
    {
        var whiteCount = 0;
        var redCount = 0;
        for (var y = texture.height / 5; y < texture.height * 4 / 5; y += 3)
        {
            for (var x = texture.width / 5; x < texture.width * 4 / 5; x += 3)
            {
                var pixel = texture.GetPixel(x, y);
                if (pixel.r > 0.8f && pixel.g > 0.8f && pixel.b > 0.8f)
                {
                    whiteCount++;
                }
                else if (pixel.r > 0.8f && pixel.g < 0.2f && pixel.b < 0.2f)
                {
                    redCount++;
                }
            }
        }

        if (whiteCount < 96)
        {
            throw new InvalidOperationException("Snapshot " + label + " did not render enough visible surface. whiteSamples=" + whiteCount + ".");
        }
        if (redCount > whiteCount * 6)
        {
            throw new InvalidOperationException("Snapshot " + label + " is dominated by background gaps. whiteSamples=" +
                                                whiteCount + " redSamples=" + redCount + ".");
        }
    }

    private static void ValidateSnapshotHasVisibleOccupiedTiles(Texture2D texture)
    {
        var brightTileCount = 0;
        var darkCount = 0;
        for (var y = texture.height / 5; y < texture.height * 4 / 5; y += 3)
        {
            for (var x = texture.width / 5; x < texture.width * 4 / 5; x += 3)
            {
                var pixel = texture.GetPixel(x, y);
                if (pixel.r > 0.82f && pixel.g > 0.62f && pixel.b > 0.25f)
                {
                    brightTileCount++;
                }
                else if (pixel.r < 0.16f && pixel.g < 0.16f && pixel.b < 0.16f)
                {
                    darkCount++;
                }
            }
        }

        if (brightTileCount < 96)
        {
            throw new InvalidOperationException("Occupied tile visibility snapshot did not render enough bright occupied tiles. brightSamples=" +
                                                brightTileCount + ".");
        }
        if (darkCount > brightTileCount * 20)
        {
            throw new InvalidOperationException("Occupied tile visibility snapshot is still dominated by dark pixels. brightSamples=" +
                                                brightTileCount + " darkSamples=" + darkCount + ".");
        }
    }

    private static void LogDuplicateRoleBounds(BuildingTileCatalog catalog)
    {
        var byMask = new Dictionary<TileFace, List<GameObject>>();
        for (var index = 0; index < catalog.Prefabs.Count; index++)
        {
            var prefab = catalog.Prefabs[index];
            var definition = prefab != null ? prefab.GetComponent<BuildingTileDefinition>() : null;
            if (definition == null) continue;
            if (!TryGetBounds(prefab.transform, prefab.transform, out var prefabBounds)) continue;
            var mask = ReferenceTouchFaces(prefabBounds);
            if (!byMask.TryGetValue(mask, out var prefabs))
            {
                prefabs = new List<GameObject>();
                byMask.Add(mask, prefabs);
            }
            prefabs.Add(prefab);
        }

        foreach (var pair in byMask)
        {
            if (pair.Value.Count <= 1) continue;
            var parts = new List<string>();
            for (var i = 0; i < pair.Value.Count; i++)
            {
                var prefab = pair.Value[i];
                if (TryGetBounds(prefab.transform, prefab.transform, out var bounds))
                {
                    parts.Add(prefab.name + " " + FormatBounds(bounds));
                }
            }
            Debug.Log("V3 duplicate role " + pair.Key + ": " + string.Join(" || ", parts.ToArray()));
        }
    }

    private static void ValidatePrefabReferenceEdges(BuildingTileCatalog catalog)
    {
        for (var index = 0; index < catalog.Prefabs.Count; index++)
        {
            var prefab = catalog.Prefabs[index];
            if (prefab == null) throw new InvalidOperationException("Catalog contains a null prefab at index " + index + ".");
            var definition = prefab.GetComponent<BuildingTileDefinition>();
            if (definition == null) throw new InvalidOperationException(prefab.name + " has no BuildingTileDefinition.");
            if (definition.PlacementVertexMask != 0 || definition.PlacementRadialCapValence != 0) continue;
            if (definition.RotationCount != 1)
            {
                throw new InvalidOperationException(prefab.name + " is configured as rotatable. V3 authored direction variants must be selected directly, not rotated in code.");
            }
            if (!TryGetBounds(prefab.transform, prefab.transform, out var bounds)) continue;

            var mask = ReferenceTouchFaces(bounds);
            if (mask == TileFace.None)
            {
                throw new InvalidOperationException(prefab.name + " does not touch any reference cube edge. bounds=" + FormatBounds(bounds));
            }
            if (bounds.size.x > 2.05f || bounds.size.y > 2.05f || bounds.size.z > 2.05f)
            {
                throw new InvalidOperationException(prefab.name + " exceeds the reference cube. bounds=" + FormatBounds(bounds));
            }
        }
    }

    private static void ValidateCatalogSelectionReachability(BuildingTileCatalog catalog)
    {
        var expected = new HashSet<string>();
        var rolesByPrefab = new Dictionary<string, TileFace>();
        for (var index = 0; index < catalog.Prefabs.Count; index++)
        {
            var prefab = catalog.Prefabs[index];
            if (prefab == null) continue;
            if (!TryGetBounds(prefab.transform, prefab.transform, out var bounds)) continue;
            if (ThinAxisCount(bounds) > 0) continue;

            var definition = prefab.GetComponent<BuildingTileDefinition>();
            if (definition == null || definition.CanonicalOpenFaces == TileFace.None) continue;
            expected.Add(prefab.name);
            rolesByPrefab[prefab.name] = definition.CanonicalOpenFaces;
        }

        var selected = new HashSet<string>();
        foreach (var pair in rolesByPrefab)
        {
            if (BuildingTileV2Placement.EditorTestIsTilePrefabReachable(pair.Value, pair.Key, out var reason))
            {
                selected.Add(pair.Key);
            }
        }

        var missing = new List<string>();
        foreach (var name in expected)
        {
            if (!selected.Contains(name))
            {
                missing.Add(name);
            }
        }
        missing.Sort(StringComparer.Ordinal);
        if (missing.Count > 0)
        {
            throw new InvalidOperationException("V3 catalog selector cannot reach " + missing.Count +
                                                " authored volume prefabs: " + string.Join(", ", missing.ToArray()));
        }

        Debug.Log("V3 catalog selection reachability test passed: selected " + selected.Count + " volume prefabs.");
    }

    private static void RunCombination(string label, Vector3Int[] cells, Vector3? primarySurfaceNormal = null)
    {
        BuildingTileV2Placement.ClearPlacementState();
        var root = new GameObject("V3 Combination Test " + label);
        var occupied = new HashSet<Vector3Int>(cells);
        try
        {
            for (var index = 0; index < cells.Length; index++)
            {
                var cell = cells[index];
                BuildingTileV2Placement.SpawnDeformedTile(
                    root.transform,
                    CellCorners(cell),
                    null,
                    "Cell " + Key(cell),
                    Key(cell),
                    primarySurfaceNormal);
            }

            for (var index = 0; index < cells.Length; index++)
            {
                var cell = cells[index];
                var container = root.transform.Find("Cell " + Key(cell));
                if (container == null) throw new InvalidOperationException(label + " missing spawned cell " + Key(cell) + ".");
                container.localScale = Vector3.one;
                var selected = new List<string>();
                var planarFaces = ExposedFaces(cell, occupied);
                if (planarFaces != TileFace.None)
                {
                    if (primarySurfaceNormal.HasValue)
                    {
                        if (!TryGetExpectedPrimaryFace(primarySurfaceNormal.Value, planarFaces, out var primaryFace))
                        {
                            ValidateEmptyCell(label, cell, container);
                            if (cell == Vector3Int.zero)
                            {
                                Debug.Log("V3 combination " + label + " center selection: empty covered primary surface");
                            }
                            continue;
                        }

                        planarFaces = primaryFace;
                    }
                    ValidatePlanarCell(label, cell, container, planarFaces);
                    if (cell == Vector3Int.zero)
                    {
                        Debug.Log("V3 combination " + label + " center selection: planar " + planarFaces);
                    }
                    continue;
                }

                for (var octant = 0; octant < 8; octant++)
                {
                    var hasVisible = TryOccupancyMask(cell, octant, occupied, out var required, out var occupancyQuadrants);
                    var child = container.Find("Octant " + octant + " " + ExpectedPrefabSuffix(container, octant));
                    if (child == null)
                    {
                        child = FindOctantChild(container, octant);
                    }
                    if (!hasVisible)
                    {
                        if (child != null)
                        {
                            throw new InvalidOperationException(label + " " + Key(cell) + " octant " + octant +
                                                                " is fully internal but spawned " + child.name + ".");
                        }
                        continue;
                    }
                    if (child == null) throw new InvalidOperationException(label + " missing octant " + octant + " for cell " + Key(cell) + " required " + required + ".");
                    selected.Add(octant + ":" + child.name);

                    var rotation = ExtractRotation(child.name);
                    if (rotation != 0)
                    {
                        throw new InvalidOperationException(label + " " + child.name +
                                                            " used a rotated fallback. V3.1 placement should use native role variants.");
                    }
                    var definition = child.GetComponent<BuildingTileDefinition>();
                    if (definition == null)
                    {
                        throw new InvalidOperationException(label + " " + child.name + " has no definition.");
                    }
                    if (definition.CanonicalOpenFaces != required)
                    {
                        throw new InvalidOperationException(label + " " + child.name + " expected occupied role " +
                                                            required + " but selected " + definition.CanonicalOpenFaces + ".");
                    }

                    if (!TryGetBounds(child, null, out var bounds))
                    {
                        continue;
                    }
                    if (label == "solid-3x3-xy" && cell == Vector3Int.zero && CountOpenFaces(required) == 5)
                    {
                        var volume = bounds.size.x * bounds.size.y * bounds.size.z;
                        if (volume < 0.35f)
                        {
                            throw new InvalidOperationException(label + " center planar octant selected a sparse connector " +
                                                                child.name + " instead of a filled surface block. bounds=" + FormatBounds(bounds));
                        }
                    }
                    var actual = RuntimeTouchFaces(bounds, OctantMin(cell, octant), OctantMax(cell, octant));
                    if (CountOpenFaces(required) < 5 && actual != required)
                    {
                        throw new InvalidOperationException(label + " " + child.name + " expected touch faces " + required +
                                                            " but touched " + actual + ". bounds=" + FormatBounds(bounds));
                    }
                    if (CountOpenFaces(required) == 5)
                    {
                        ValidateHighConnectVolume(label, cell, octant, required, child.name, bounds);
                        if (IsFullCornerBlock(ExtractPrefabName(child.name)))
                        {
                            throw new InvalidOperationException(label + " " + Key(cell) + " octant " + octant +
                                                                " should not use a three-way corner block for a five-face planar join: " +
                                                                child.name + ".");
                        }
                    }
                    if (CountOpenFaces(required) == 6)
                    {
                        ValidateSixFaceVolume(label, cell, octant, occupancyQuadrants, child.name, bounds);
                    }
                    if (CountOpenFaces(required) < 5)
                    {
                        ValidateRuntimeTouches(label, cell, octant, required, child.name, bounds);
                    }
                    if (ThinAxisCount(bounds) > 0)
                    {
                        throw new InvalidOperationException(label + " " + Key(cell) + " octant " + octant + " " + child.name +
                                                            " used an authored flat plane inside octant connection logic. bounds=" +
                                                            FormatBounds(bounds));
                    }
                }

                if (cell == Vector3Int.zero)
                {
                    Debug.Log("V3 combination " + label + " center selection: " + string.Join(" | ", selected.ToArray()));
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            BuildingTileV2Placement.ClearPlacementState();
        }
        Debug.Log("V3 combination test passed: " + label);
    }

    private static void RunPillarGridPlacementSurfaceTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Placement Surface Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var placed = generator.EditorTestPlaceUnifiedCell(
                CellCorners(Vector3Int.zero),
                Vector3.forward,
                "editor-test-grid-cell:0:0:0");

            if (placed == null)
            {
                throw new InvalidOperationException("PillarGridGenerator placement test did not create a placed cell.");
            }

            var placedRenderer = placed.GetComponent<MeshRenderer>();
            if (placedRenderer == null || placedRenderer.enabled)
            {
                throw new InvalidOperationException("PillarGridGenerator placement should hide the generated block renderer and show authored BuildingTiles.");
            }

            var detail = placed.transform.Find("Building Tile Detail");
            if (detail == null)
            {
                throw new InvalidOperationException("PillarGridGenerator placement did not spawn the authored tile detail container.");
            }

            if (detail.childCount != 1)
            {
                throw new InvalidOperationException("PillarGridGenerator placement should spawn one authored primary surface plane, but spawned " + detail.childCount + ".");
            }

            var plane = detail.GetChild(0);
            if (!plane.name.StartsWith("Plane PositiveZ ", StringComparison.Ordinal) ||
                !IsExpectedPlanePrefab(plane.name, TileFace.PositiveZ))
            {
                throw new InvalidOperationException("PillarGridGenerator placement selected the wrong primary plane: " + plane.name + ".");
            }

            if (FindAnyChildWithPrefix(detail, "Octant ") != null)
            {
                throw new InvalidOperationException("PillarGridGenerator placement should not use octant connector tiles on a flat primary surface.");
            }

            Debug.Log("PillarGridGenerator primary placement surface test passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridMultiPlacementSurfaceTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Multi Placement Surface Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var cells = BuildPlane2x2();
            var placed = new Dictionary<Vector3Int, GameObject>();
            for (var index = 0; index < cells.Length; index++)
            {
                var cell = cells[index];
                placed[cell] = generator.EditorTestPlaceUnifiedCell(
                    CellCorners(cell),
                    Vector3.forward,
                    "editor-test-grid-cell:" + Key(cell));
            }

            ValidateInheritedExpansionNormal(generator, placed[Vector3Int.zero], 2, Vector3.down, Vector3.forward);
            ValidateInheritedExpansionNormal(generator, placed[Vector3Int.zero], 3, Vector3.right, Vector3.forward);
            ValidateInheritedExpansionNormal(generator, placed[Vector3Int.zero], 4, Vector3.up, Vector3.forward);
            ValidateInheritedExpansionNormal(generator, placed[Vector3Int.zero], 5, Vector3.left, Vector3.forward);

            for (var index = 0; index < cells.Length; index++)
            {
                ValidateGeneratedPlacedPlane(
                    "PillarGridGenerator 2x2 flat placement",
                    Key(cells[index]),
                    placed[cells[index]],
                    TileFace.PositiveZ,
                    CellCorners(cells[index]));
            }

            var covered = generator.EditorTestPlaceUnifiedCell(
                CellCorners(new Vector3Int(0, 0, 1)),
                Vector3.forward,
                "editor-test-grid-cell:0,0,1");
            placed[new Vector3Int(0, 0, 1)] = covered;

            ValidateGeneratedPlacedEmpty(
                "PillarGridGenerator covered flat placement",
                Key(Vector3Int.zero),
                placed[Vector3Int.zero]);
            ValidateGeneratedPlacedPlane(
                "PillarGridGenerator raised flat placement",
                Key(new Vector3Int(0, 0, 1)),
                covered,
                TileFace.PositiveZ,
                CellCorners(new Vector3Int(0, 0, 1)));

            Debug.Log("PillarGridGenerator multi placement surface test passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridAllFaceSurfaceTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid All Face Surface Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                var face = Faces6[faceIndex];
                var cell = new Vector3Int(faceIndex * 2, 0, 0);
                var corners = CellCorners(cell);
                var placed = generator.EditorTestPlaceUnifiedCell(
                    corners,
                    FaceNormal(face),
                    "editor-test-grid-cell:face:" + face);
                ValidateGeneratedPlacedPlane(
                    "PillarGridGenerator all face placement",
                    face.ToString(),
                    placed,
                    face,
                    corners);
            }

            Debug.Log("PillarGridGenerator all face surface test passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridSkewedSurfaceTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Skewed Surface Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var cells = BuildPlane2x2();
            var placed = new Dictionary<Vector3Int, GameObject>();
            for (var index = 0; index < cells.Length; index++)
            {
                var cell = cells[index];
                var corners = SkewedCellCorners(cell);
                placed[cell] = generator.EditorTestPlaceUnifiedCell(
                    corners,
                    SkewedFaceNormal(corners, TileFace.PositiveZ),
                    "editor-test-skewed-cell:" + Key(cell));
            }

            for (var index = 0; index < cells.Length; index++)
            {
                var cell = cells[index];
                ValidateGeneratedPlacedPlane(
                    "PillarGridGenerator skewed 2x2 flat placement",
                    Key(cell),
                    placed[cell],
                    TileFace.PositiveZ,
                    SkewedCellCorners(cell));
            }

            Debug.Log("PillarGridGenerator skewed surface test passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridRawSurfacePlacementTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Raw Surface Placement Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var surfaceCorners = new[]
            {
                new Vector3(-1f, -1f, 0f),
                new Vector3(1f, -1f, 0f),
                new Vector3(1f, 1f, 0f),
                new Vector3(-1f, 1f, 0f)
            };
            var placed = generator.EditorTestPlaceSurfaceCell(
                surfaceCorners,
                Vector3.forward,
                "editor-test-raw-surface:0");
            ValidateGeneratedPlacedPlane(
                "PillarGridGenerator raw surface placement",
                "raw-surface",
                placed,
                TileFace.PositiveZ);

            Debug.Log("PillarGridGenerator raw surface placement test passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridLargeFlatSurfaceTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Large Flat Surface Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var placed = new Dictionary<Vector3Int, GameObject>();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            for (var y = 0; y < 10; y++)
            {
                for (var x = 0; x < 10; x++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    placed[cell] = generator.EditorTestPlaceUnifiedCell(
                        CellCorners(cell),
                        Vector3.forward,
                        "editor-test-large-flat:" + Key(cell));
                }
            }
            stopwatch.Stop();

            var planeCount = 0;
            foreach (var pair in placed)
            {
                ValidateGeneratedPlacedPlane(
                    "PillarGridGenerator large flat placement",
                    Key(pair.Key),
                    pair.Value,
                    TileFace.PositiveZ,
                    CellCorners(pair.Key));
                var detail = pair.Value.transform.Find("Building Tile Detail");
                planeCount += detail != null ? detail.childCount : 0;
            }

            if (planeCount != 100)
            {
                throw new InvalidOperationException("Large flat placement should produce exactly 100 authored plane tiles, got " + planeCount + ".");
            }

            Debug.Log("PillarGridGenerator large flat surface test passed: cells=100 elapsedMs=" + stopwatch.ElapsedMilliseconds + ".");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridCoveredVolumeSurfaceTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Covered Volume Surface Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var lower = new Dictionary<Vector3Int, GameObject>();
            var upper = new Dictionary<Vector3Int, GameObject>();
            for (var y = 0; y < 8; y++)
            {
                for (var x = 0; x < 8; x++)
                {
                    var lowerCell = new Vector3Int(x, y, 0);
                    var upperCell = new Vector3Int(x, y, 1);
                    lower[lowerCell] = generator.EditorTestPlaceUnifiedCell(
                        CellCorners(lowerCell),
                        Vector3.forward,
                        "editor-test-covered-lower:" + Key(lowerCell));
                    upper[upperCell] = generator.EditorTestPlaceUnifiedCell(
                        CellCorners(upperCell),
                        Vector3.forward,
                        "editor-test-covered-upper:" + Key(upperCell));
                }
            }

            foreach (var pair in lower)
            {
                ValidateGeneratedPlacedEmpty(
                    "PillarGridGenerator covered volume lower placement",
                    Key(pair.Key),
                    pair.Value);
            }

            var upperPlaneCount = 0;
            foreach (var pair in upper)
            {
                ValidateGeneratedPlacedPlane(
                    "PillarGridGenerator covered volume upper placement",
                    Key(pair.Key),
                    pair.Value,
                    TileFace.PositiveZ,
                    CellCorners(pair.Key));
                var detail = pair.Value.transform.Find("Building Tile Detail");
                upperPlaneCount += detail != null ? detail.childCount : 0;
            }

            if (upperPlaneCount != 64)
            {
                throw new InvalidOperationException("Covered volume should leave only the upper visible plane tiles, got " + upperPlaneCount + ".");
            }

            Debug.Log("PillarGridGenerator covered volume surface test passed: lowerEmpty=64 upperPlanes=64.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    [MenuItem("Tools/Pillars Above/Test Native Grid Placement Stress")]
    public static void RunPillarGridPlacementStressTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Native Grid Placement Stress Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            generator.Generate();
            var quads = generator.Quads
                .Select((quad, index) => (Quad: quad, Index: index))
                .Where(item => !generator.PillarQuads.Contains(item.Quad))
                .OrderBy(item => (generator.MapWaterVertex(item.Quad.Centroid) - Vector3.forward * 12f).sqrMagnitude)
                .Take(400).Select(item => item.Index).ToArray();
            if (quads.Length != 400)
                throw new InvalidOperationException("The native grid must supply 400 water cells for the stress test.");

            var waterBand = Enumerable.Range(0, generator.EditorTestVerticalBandCount)
                .First(band => generator.EditorTestTryBuildUnifiedCellCorners(quads[0], 0, 0, band, out var corners) &&
                    corners[0].y >= generator.WaterHeight);
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var placed = new List<GeneratedPlacedCellSurface>(quads.Length);
            for (var index = 0; index < quads.Length; index++)
            {
                var tile = generator.EditorTestPlaceUnifiedCellByIdentity(
                    quads[index], 0, 0, waterBand + 2 * (index % 3), Vector3.up, out var key, out _);
                if (tile == null || !tile.TryGetComponent<GeneratedPlacedCellSurface>(out var surface) ||
                    tile.GetComponent<Collider>() != null || tile.GetComponent<Renderer>() != null)
                    throw new InvalidOperationException($"Placement {key} must have a pickable cell identity without a proxy collider or renderer.");
                var detail = tile.transform.Find("Building Tile Detail");
                if (detail == null || !detail.GetComponentsInChildren<MeshFilter>().Any(filter =>
                    filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0) ||
                    detail.GetComponentInChildren<MissingBuildingTileDiagnostic>() != null)
                    throw new InvalidOperationException($"Placement {key} needs an authored volume without missing pieces.");
                placed.Add(surface);
            }
            stopwatch.Stop();

            AssertBatch("after placement");
            generator.EditorTestInvalidateBuildingVisualBatchForAnimation();
            if (generator.EditorTestEnabledBatchedBuildingRendererCount() != 0 ||
                generator.EditorTestEnabledAuthoredTileRendererCount() < placed.Count)
                throw new InvalidOperationException("Invalidation did not restore the authored renderers.");
            AssertBatch("after invalidation");

            var first = placed[0];
            var keyToRemove = first.PlacementKey;
            var ray = new Ray(first.WorldBounds.center + Vector3.up * 20f, Vector3.down);
            if (!generator.EditorTestRaycastPlacedCells(ray, out var picked, out var face) ||
                picked != keyToRemove || face != 1 || !generator.EditorTestRemoveCellByKey(picked) ||
                generator.EditorTestRaycastPlacedCells(ray, out _, out _))
                throw new InvalidOperationException("Removal must remove the exact cell from picking and rendering.");
            AssertBatch("after removal");
            if (generator.EditorTestPlaceUnifiedCellByIdentity(quads[0], 0, 0, waterBand,
                    Vector3.up, out var refilled, out _) == null || refilled != keyToRemove)
                throw new InvalidOperationException("Refill must restore the removed grid identity.");
            AssertBatch("after refill");

            Debug.Log($"Native grid placement stress passed. 400 authored volumes in {stopwatch.ElapsedMilliseconds} ms, picking, invalidation, removal and refill verified.");

            void AssertBatch(string phase)
            {
                var authored = generator.EditorTestAuthoredTileSourceVertexCount();
                generator.EditorTestRebuildBuildingVisualBatch();
                if (authored <= 0 || generator.EditorTestBatchedBuildingVertexCount() < authored ||
                    generator.EditorTestEnabledBatchedBuildingRendererCount() != 1 ||
                    generator.EditorTestEnabledAuthoredTileRendererCount() != 0)
                    throw new InvalidOperationException($"The building batch lost authored geometry or left duplicate renderers {phase}.");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunWaterMaterialRefreshStabilityTest()
    {
        var host = new GameObject("Water Material Refresh Stability Test");
        Material pillarMaterial = null;
        Material highlightMaterial = null;
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            generator.Generate();
            var water = host.GetComponent<WaterGridGenerator>();
            if (water == null)
            {
                throw new InvalidOperationException("Water material refresh stability test did not create a WaterGridGenerator.");
            }

            var shader = Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            pillarMaterial = new Material(shader) { name = "Editor Test Pillar Material" };
            highlightMaterial = new Material(shader) { name = "Editor Test Highlight Material" };
            var waterLevel = host.transform.TransformPoint(new Vector3(0f, generator.WaterHeight, 0f)).y;

            water.EditorTestResetMaterialRefreshCount();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            for (var frame = 0; frame < 3600; frame++)
            {
                water.RefreshDynamicWaterBindings(pillarMaterial, highlightMaterial, waterLevel);
                water.RefreshHoverGridMaterial();
            }
            stopwatch.Stop();

            if (water.EditorTestFullMaterialRefreshCount != 1)
            {
                throw new InvalidOperationException("Water material bindings should fully refresh once for stable 3600-frame state, got " +
                                                    water.EditorTestFullMaterialRefreshCount + ".");
            }

            water.RefreshDynamicWaterBindings(pillarMaterial, highlightMaterial, waterLevel + 0.01f);
            if (water.EditorTestFullMaterialRefreshCount != 2)
            {
                throw new InvalidOperationException("Water material bindings should refresh once when water level changes, got " +
                                                    water.EditorTestFullMaterialRefreshCount + ".");
            }

            Debug.Log("Water material refresh stability test passed: stableFrames=3600 fullRefreshes=2 elapsedMs=" +
                      stopwatch.ElapsedMilliseconds + ".");
        }
        finally
        {
            if (pillarMaterial != null) UnityEngine.Object.DestroyImmediate(pillarMaterial);
            if (highlightMaterial != null) UnityEngine.Object.DestroyImmediate(highlightMaterial);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    private static void RunPillarGridPlacedHoverStabilityTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Placed Hover Stability Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var placed = generator.EditorTestPlaceUnifiedCell(
                CellCorners(Vector3Int.zero),
                Vector3.forward,
                "editor-test-hover-stability:0");
            ValidateGeneratedPlacedPlane(
                "PillarGridGenerator placed hover stability",
                "hover-stability",
                placed,
                TileFace.PositiveZ,
                CellCorners(Vector3Int.zero));

            generator.EditorTestResetActiveCellOutlineBuildCount();
            generator.EditorTestShowActiveCellOutlineForPlacedCell(placed, 1, 1000);
            if (generator.EditorTestActiveCellOutlineBuildCount != 1)
            {
                throw new InvalidOperationException("Placed flat hover should cache no-outline result after one build, got " +
                                                    generator.EditorTestActiveCellOutlineBuildCount + " builds.");
            }

            Debug.Log("PillarGridGenerator placed hover stability test passed: repeats=1000 outlineBuilds=1.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridPlacedCellFaceMappingTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Placed Cell Face Mapping Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            generator.EditorTestPlaceUnifiedCell(
                CellCorners(Vector3Int.zero),
                Vector3.forward,
                "editor-test-face-map:" + Key(Vector3Int.zero));

            AssertPlacedRayFace(generator, new Ray(new Vector3(1f, 1f, -5f), Vector3.forward), 0, "negative z");
            AssertPlacedRayFace(generator, new Ray(new Vector3(1f, 1f, 5f), Vector3.back), 1, "positive z");
            AssertPlacedRayFace(generator, new Ray(new Vector3(1f, -5f, 1f), Vector3.up), 2, "negative y");
            AssertPlacedRayFace(generator, new Ray(new Vector3(5f, 1f, 1f), Vector3.left), 3, "positive x");
            AssertPlacedRayFace(generator, new Ray(new Vector3(1f, 5f, 1f), Vector3.down), 4, "positive y");
            AssertPlacedRayFace(generator, new Ray(new Vector3(-5f, 1f, 1f), Vector3.right), 5, "negative x");

            Debug.Log("PillarGridGenerator placed cell face mapping test passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridPlacedCellExpansionPlaneTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Placed Cell Expansion Plane Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            var center = generator.EditorTestPlaceUnifiedCell(
                CellCorners(Vector3Int.zero),
                Vector3.forward,
                "editor-test-expansion-center:" + Key(Vector3Int.zero));

            AssertExpandedPlacedPlane(generator, center, 2, new Vector3Int(0, -1, 0), "negative y");
            AssertExpandedPlacedPlane(generator, center, 3, new Vector3Int(1, 0, 0), "positive x");
            AssertExpandedPlacedPlane(generator, center, 4, new Vector3Int(0, 1, 0), "positive y");
            AssertExpandedPlacedPlane(generator, center, 5, new Vector3Int(-1, 0, 0), "negative x");

            Debug.Log("PillarGridGenerator placed cell expansion plane test passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void AssertExpandedPlacedPlane(PillarGridGenerator generator, GameObject center, int meshFaceIndex, Vector3Int cell, string label)
    {
        var key = "editor-test-expansion-" + label + ":" + Key(cell);
        var expanded = generator.EditorTestPlaceFromPlacedCellFace(
            center,
            meshFaceIndex,
            CellCorners(cell),
            key);
        ValidateGeneratedPlacedPlane(
            "PillarGridGenerator placed expansion " + label,
            Key(cell),
            expanded,
            TileFace.PositiveZ,
            CellCorners(cell));
    }

    public static void RunPillarGridResolvedPlacedExpansionIdentityTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Resolved Placed Expansion Identity Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            generator.Generate();
            const int startQuadIndex = 0;
            const int startBand = 4;
            var primaryNormal = Vector3.forward;
            var center = generator.EditorTestPlaceUnifiedCellByIdentity(
                startQuadIndex,
                0,
                0,
                startBand,
                primaryNormal,
                out var centerKey,
                out _);
            if (center == null || string.IsNullOrEmpty(centerKey))
            {
                throw new InvalidOperationException("Could not place identity-backed cell for resolved expansion test.");
            }
            var centerPrimaryFace = generator.EditorTestBestPrimaryFaceIndex(center);

            AssertResolvedExpansionBand(generator, center, 0, startBand - 1, "lower face");
            AssertResolvedExpansionBand(generator, center, 1, startBand + 1, "upper face");

            var checkedSideFace = false;
            for (var face = 2; face <= 5; face++)
            {
                if (face == centerPrimaryFace)
                {
                    continue;
                }

                var expanded = generator.EditorTestPlaceResolvedFromPlacedCellFace(
                    center,
                    face,
                    "editor-test-resolved-expansion:" + face,
                    out var expandedKey,
                    out var resolvedCorners,
                    out var resolvedNormal);
                if (expanded == null)
                {
                    continue;
                }

                checkedSideFace = true;
                if (!TryParseBand(expandedKey, out var expandedBand) || expandedBand != startBand)
                {
                    throw new InvalidOperationException("Side face expansion changed band on face " + face +
                                                        ". key=" + expandedKey + " expectedBand=" + startBand + ".");
                }
                if (resolvedNormal.sqrMagnitude < 0.000001f)
                {
                    throw new InvalidOperationException("Side face expansion resolved an invalid primary surface normal on face " +
                                                        face + ". normal=" + resolvedNormal + ".");
                }
                ValidateGeneratedPlacedSinglePlane(
                    "PillarGridGenerator resolved side expansion face " + face,
                    expandedKey,
                    expanded);
                if (!TryGetSinglePlacedPlaneFace(expanded, out var resolvedFace))
                {
                    throw new InvalidOperationException("Side face expansion could not read the authored plane face on face " +
                                                        face + ". key=" + expandedKey + ".");
                }
                ValidateGeneratedPlacedPlane(
                    "PillarGridGenerator resolved side expansion face " + face,
                    expandedKey,
                    expanded,
                    resolvedFace,
                    resolvedCorners);
            }

            if (!checkedSideFace)
            {
                throw new InvalidOperationException("Resolved placed expansion identity test could not find any adjacent side face.");
            }

            Debug.Log("PillarGridGenerator resolved placed expansion identity test passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void AssertResolvedExpansionBand(PillarGridGenerator generator, GameObject center, int face, int expectedBand, string label)
    {
        var expanded = generator.EditorTestPlaceResolvedFromPlacedCellFace(
            center,
            face,
            "editor-test-resolved-expansion:" + label,
            out var expandedKey,
            out _,
            out _);
        if (expanded == null)
        {
            throw new InvalidOperationException("Resolved expansion failed for " + label + ".");
        }
        if (!TryParseBand(expandedKey, out var band) || band != expectedBand)
        {
            throw new InvalidOperationException("Resolved expansion band mismatch for " + label +
                                                ". key=" + expandedKey + " expectedBand=" + expectedBand + ".");
        }
    }

    private static bool TryParseBand(string key, out int band)
    {
        band = 0;
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }

        var separator = key.LastIndexOf(':');
        return separator >= 0 && separator + 1 < key.Length &&
               int.TryParse(key.Substring(separator + 1), out band);
    }

        private static void ValidateGeneratedPlacedSinglePlane(string label, string key, GameObject placed)
        {
        var detail = placed != null ? placed.transform.Find("Building Tile Detail") : null;
        if (detail == null)
        {
            throw new InvalidOperationException(label + " " + key + " has no authored tile detail.");
        }

        var children = detail.GetComponentsInChildren<MeshFilter>(true);
        if (children.Length != 1)
        {
            throw new InvalidOperationException(label + " " + key + " should use exactly one authored plane tile, got " +
                                                children.Length + " mesh filters.");
        }
        if (children[0] == null || children[0].sharedMesh == null || children[0].sharedMesh.vertexCount == 0)
        {
            throw new InvalidOperationException(label + " " + key + " has no valid plane mesh.");
        }
        if (children[0].transform.parent == null ||
            children[0].transform.parent.name.IndexOf("Plane ", StringComparison.Ordinal) < 0 &&
            children[0].name.IndexOf("Plane ", StringComparison.Ordinal) < 0)
        {
            throw new InvalidOperationException(label + " " + key + " did not select a plane prefab. object=" +
                                                children[0].name + ".");
        }
    }

    private static bool TryGetSinglePlacedPlaneFace(GameObject placed, out TileFace face)
    {
        face = TileFace.None;
        var detail = placed != null ? placed.transform.Find("Building Tile Detail") : null;
        if (detail == null || detail.childCount != 1)
        {
            return false;
        }

        var childName = detail.GetChild(0).name;
        for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
        {
            var candidate = Faces6[faceIndex];
            if (childName.StartsWith("Plane " + candidate + " ", StringComparison.Ordinal))
            {
                face = candidate;
                return true;
            }
        }

        return false;
    }

    private static void AssertPlacedRayFace(PillarGridGenerator generator, Ray ray, int expectedFace, string label)
    {
        if (!generator.EditorTestRaycastPlacedCells(ray, out var key, out var faceIndex))
        {
            throw new InvalidOperationException("Placed cell face mapping missed ray from " + label + ".");
        }
        if (faceIndex != expectedFace)
        {
            throw new InvalidOperationException("Placed cell face mapping ray from " + label +
                                                " expected face " + expectedFace + " but hit " + faceIndex +
                                                " on " + key + ".");
        }
    }

    private static void RunPillarGridPlacedCellRaycastTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Placed Cell Raycast Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            const string placementKey = "editor-test-placed-raycast:0";
            var placed = generator.EditorTestPlaceUnifiedCell(
                CellCorners(Vector3Int.zero),
                Vector3.forward,
                placementKey);
            ValidateGeneratedPlacedPlane(
                "PillarGridGenerator placed raycast",
                "placed-raycast",
                placed,
                TileFace.PositiveZ,
                CellCorners(Vector3Int.zero));

            var meshCollider = placed.GetComponent<MeshCollider>();
            if (meshCollider == null || meshCollider.enabled)
            {
                throw new InvalidOperationException("Building placed cells should keep their MeshCollider disabled and use custom raycast selection.");
            }

            var ray = new Ray(new Vector3(1f, 1f, 5f), Vector3.back);
            if (!generator.EditorTestRaycastPlacedCells(ray, out var hitKey, out var faceIndex) ||
                hitKey != placementKey ||
                faceIndex != 1)
            {
                throw new InvalidOperationException("Custom placed-cell raycast missed the placed building cell. key=" +
                                                    hitKey + " face=" + faceIndex + ".");
            }

            Debug.Log("PillarGridGenerator placed cell raycast test passed: meshColliderDisabled=true face=1.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridPlacedCellRaycastStressTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Placed Cell Raycast Stress Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            for (var y = 0; y < 20; y++)
            {
                for (var x = 0; x < 20; x++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    generator.EditorTestPlaceUnifiedCell(
                        CellCorners(cell),
                        Vector3.forward,
                        "editor-test-placed-raycast-stress:" + Key(cell));
                }
            }

            var ray = new Ray(new Vector3(1f, 1f, 5f), Vector3.back);
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var hitCount = generator.EditorTestRaycastPlacedCellsRepeated(ray, 1000);
            stopwatch.Stop();

            if (hitCount != 1000)
            {
                throw new InvalidOperationException("Repeated custom placed-cell raycast should hit every time, got " + hitCount + ".");
            }
            if (stopwatch.ElapsedMilliseconds > 500)
            {
                throw new InvalidOperationException("Repeated custom placed-cell raycast is too slow: " + stopwatch.ElapsedMilliseconds + "ms.");
            }

            Debug.Log("PillarGridGenerator placed cell raycast stress test passed: cells=400 repeats=1000 elapsedMs=" +
                      stopwatch.ElapsedMilliseconds + ".");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridPlacedHoverRaycastStressTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Placed Hover Raycast Stress Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            for (var y = 0; y < 20; y++)
            {
                for (var x = 0; x < 20; x++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    generator.EditorTestPlaceUnifiedCell(
                        CellCorners(cell),
                        Vector3.forward,
                        "editor-test-placed-hover-raycast-stress:" + Key(cell));
                }
            }

            generator.EditorTestResetActiveCellOutlineBuildCount();
            var authoredSourceVertexCount = generator.EditorTestAuthoredTileSourceVertexCount();
            generator.EditorTestRebuildBuildingVisualBatch();
            if (generator.EditorTestEnabledAuthoredTileRendererCount() != 0 ||
                generator.EditorTestEnabledBatchedBuildingRendererCount() != 1)
            {
                throw new InvalidOperationException("Large repeated placed-cell hover should batch stable authored tile renderers into one renderer. authored=" +
                                                    generator.EditorTestEnabledAuthoredTileRendererCount() +
                                                    " batched=" + generator.EditorTestEnabledBatchedBuildingRendererCount() + ".");
            }
            if (authoredSourceVertexCount <= 0 || generator.EditorTestBatchedBuildingVertexCount() != authoredSourceVertexCount)
            {
                throw new InvalidOperationException("Large repeated placed-cell hover batched mesh should preserve authored tile mesh vertices. source=" +
                                                    authoredSourceVertexCount + " batched=" +
                                                    generator.EditorTestBatchedBuildingVertexCount() + ".");
            }
            var ray = new Ray(new Vector3(1f, 1f, 5f), Vector3.back);
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var hitCount = generator.EditorTestRaycastAndShowPlacedOutlineRepeated(ray, 1000);
            stopwatch.Stop();

            if (hitCount != 1000)
            {
                throw new InvalidOperationException("Repeated placed-cell hover raycast should hit every time, got " + hitCount + ".");
            }
            if (generator.EditorTestActiveCellOutlineBuildCount != 1)
            {
                throw new InvalidOperationException("Repeated placed-cell hover should reuse the active outline, got " +
                                                    generator.EditorTestActiveCellOutlineBuildCount + " builds.");
            }
            if (stopwatch.ElapsedMilliseconds > 700)
            {
                throw new InvalidOperationException("Repeated placed-cell hover raycast is too slow: " + stopwatch.ElapsedMilliseconds + "ms.");
            }

            Debug.Log("PillarGridGenerator placed hover raycast stress test passed: cells=400 repeats=1000 outlineBuilds=" +
                      generator.EditorTestActiveCellOutlineBuildCount + " elapsedMs=" + stopwatch.ElapsedMilliseconds + ".");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunPillarGridPlacedHoverRaycastLargeStressTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Pillar Grid Placed Hover Raycast Large Stress Test");
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            for (var y = 0; y < 40; y++)
            {
                for (var x = 0; x < 40; x++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    generator.EditorTestPlaceUnifiedCell(
                        CellCorners(cell),
                        Vector3.forward,
                        "editor-test-placed-hover-raycast-large-stress:" + Key(cell));
                }
            }

            generator.EditorTestResetActiveCellOutlineBuildCount();
            var ray = new Ray(new Vector3(1f, 1f, 5f), Vector3.back);
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var hitCount = generator.EditorTestRaycastAndShowPlacedOutlineRepeated(ray, 1000);
            stopwatch.Stop();

            if (hitCount != 1000)
            {
                throw new InvalidOperationException("Large repeated placed-cell hover raycast should hit every time, got " + hitCount + ".");
            }
            if (generator.EditorTestActiveCellOutlineBuildCount != 1)
            {
                throw new InvalidOperationException("Large repeated placed-cell hover should reuse the active outline, got " +
                                                    generator.EditorTestActiveCellOutlineBuildCount + " builds.");
            }
            if (stopwatch.ElapsedMilliseconds > 2500)
            {
                throw new InvalidOperationException("Large repeated placed-cell hover raycast is too slow: " + stopwatch.ElapsedMilliseconds + "ms.");
            }

            var allocatedBytes = generator.EditorTestMeasurePlacedHoverAllocatedBytes(ray, 10000, out var allocationHitCount);
            if (allocationHitCount != 10000)
            {
                throw new InvalidOperationException("Large repeated placed-cell hover allocation test should hit every time, got " +
                                                    allocationHitCount + ".");
            }
            if (allocatedBytes > 16 * 1024)
            {
                throw new InvalidOperationException("Large repeated placed-cell hover allocated too much managed memory: " +
                                                    allocatedBytes + " bytes.");
            }

            Debug.Log("PillarGridGenerator placed hover raycast large stress test passed: cells=1600 repeats=1000 outlineBuilds=" +
                      generator.EditorTestActiveCellOutlineBuildCount + " elapsedMs=" + stopwatch.ElapsedMilliseconds +
                      " allocatedBytes10k=" + allocatedBytes + ".");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void RunLongInteractionStabilityTest()
    {
        BuildingTileV2Placement.ClearPlacementState();
        var host = new GameObject("Long Interaction Stability Test");
        Material pillarMaterial = null;
        Material highlightMaterial = null;
        try
        {
            var generator = host.AddComponent<PillarGridGenerator>();
            generator.Generate();
            var water = host.GetComponent<WaterGridGenerator>();
            if (water == null)
            {
                throw new InvalidOperationException("Long interaction stability test did not create a WaterGridGenerator.");
            }

            for (var y = 0; y < 30; y++)
            {
                for (var x = 0; x < 30; x++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    generator.EditorTestPlaceUnifiedCell(
                        CellCorners(cell),
                        Vector3.forward,
                        "editor-test-long-stability:" + Key(cell));
                }
            }

            generator.EditorTestRebuildBuildingVisualBatch();
            if (generator.EditorTestEnabledBatchedBuildingRendererCount() != 1 ||
                generator.EditorTestEnabledAuthoredTileRendererCount() != 0)
            {
                throw new InvalidOperationException("Long interaction stability test should start from one stable batched renderer. authored=" +
                                                    generator.EditorTestEnabledAuthoredTileRendererCount() +
                                                    " batched=" + generator.EditorTestEnabledBatchedBuildingRendererCount() + ".");
            }

            var shader = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Unlit/Color");
            pillarMaterial = new Material(shader);
            highlightMaterial = new Material(shader);
            water.EditorTestResetMaterialRefreshCount();
            generator.EditorTestResetActiveCellOutlineBuildCount();

            var ray = new Ray(new Vector3(1f, 1f, 5f), Vector3.back);
            water.RefreshDynamicWaterBindings(pillarMaterial, highlightMaterial, 0f);
            generator.EditorTestRaycastAndShowPlacedOutlineRepeated(ray, 1);
            var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var hitCount = 0;
            const int stableFrames = 1800;
            for (var frame = 0; frame < stableFrames; frame++)
            {
                water.RefreshDynamicWaterBindings(pillarMaterial, highlightMaterial, 0f);
                hitCount += generator.EditorTestRaycastAndShowPlacedOutlineRepeated(ray, 1);
            }
            stopwatch.Stop();
            var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

            if (hitCount != stableFrames)
            {
                throw new InvalidOperationException("Long interaction stability hover should hit every frame, got " +
                                                    hitCount + " of " + stableFrames + ".");
            }
            if (generator.EditorTestActiveCellOutlineBuildCount != 1)
            {
                throw new InvalidOperationException("Long interaction stability hover should reuse the cached outline result, got " +
                                                    generator.EditorTestActiveCellOutlineBuildCount + " builds.");
            }
            if (water.EditorTestFullMaterialRefreshCount != 1)
            {
                throw new InvalidOperationException("Long interaction stability should not fully refresh water materials every frame, got " +
                                                    water.EditorTestFullMaterialRefreshCount + " full refreshes.");
            }
            if (generator.EditorTestEnabledBatchedBuildingRendererCount() != 1 ||
                generator.EditorTestEnabledAuthoredTileRendererCount() != 0)
            {
                throw new InvalidOperationException("Long interaction stability should keep stable building visuals batched. authored=" +
                                                    generator.EditorTestEnabledAuthoredTileRendererCount() +
                                                    " batched=" + generator.EditorTestEnabledBatchedBuildingRendererCount() + ".");
            }
            if (allocatedBytes > 64 * 1024)
            {
                throw new InvalidOperationException("Long interaction stability allocated too much managed memory: " +
                                                    allocatedBytes + " bytes.");
            }
            if (stopwatch.ElapsedMilliseconds > 3000)
            {
                throw new InvalidOperationException("Long interaction stability took too long: " +
                                                    stopwatch.ElapsedMilliseconds + "ms.");
            }

            Debug.Log("Long interaction stability test passed: cells=900 frames=" + stableFrames +
                      " elapsedMs=" + stopwatch.ElapsedMilliseconds +
                      " allocatedBytes=" + allocatedBytes +
                      " fullWaterRefreshes=" + water.EditorTestFullMaterialRefreshCount + ".");
        }
        finally
        {
            if (pillarMaterial != null) UnityEngine.Object.DestroyImmediate(pillarMaterial);
            if (highlightMaterial != null) UnityEngine.Object.DestroyImmediate(highlightMaterial);
            UnityEngine.Object.DestroyImmediate(host);
            BuildingTileV2Placement.ClearPlacementState();
        }
    }

    private static void ValidateInheritedExpansionNormal(PillarGridGenerator generator, GameObject placed, int meshQuadIndex, Vector3 hitNormal, Vector3 expected)
    {
        var actual = generator.EditorTestResolvePlacedExpansionNormal(placed, meshQuadIndex, hitNormal);
        if (Vector3.Dot(actual.normalized, expected.normalized) < 0.99f)
        {
            throw new InvalidOperationException("Placed side expansion should inherit the primary surface normal. meshQuadIndex=" +
                                                meshQuadIndex + " actual=" + actual + " expected=" + expected + ".");
        }
    }

    private static void ValidateGeneratedPlacedPlane(string label, string key, GameObject placed, TileFace face, Vector3[] cellCorners = null)
    {
        if (placed == null)
        {
            throw new InvalidOperationException(label + " missing placed object for " + key + ".");
        }
        CompleteTileAnimations(placed);

        var placedRenderer = placed.GetComponent<MeshRenderer>();
        if (placedRenderer == null || placedRenderer.enabled)
        {
            throw new InvalidOperationException(label + " must hide the generated block renderer and use authored BuildingTiles for " + key + ".");
        }

        var detail = placed.transform.Find("Building Tile Detail");
        if (detail == null)
        {
            throw new InvalidOperationException(label + " missing authored tile detail container for " + key + ".");
        }

        if (detail.childCount != 1)
        {
            throw new InvalidOperationException(label + " should show one flat plane for " + key + ", but showed " + detail.childCount + ".");
        }

        var plane = detail.GetChild(0);
        if (!plane.name.StartsWith("Plane " + face + " ", StringComparison.Ordinal) ||
            !IsExpectedPlanePrefab(plane.name, face))
        {
            throw new InvalidOperationException(label + " selected wrong plane for " + key +
                                                ": expected " + face + " but got " + plane.name + ".");
        }

        if (FindAnyChildWithPrefix(detail, "Octant ") != null)
        {
            throw new InvalidOperationException(label + " spawned octant pieces for flat placed cell " + key + ".");
        }
        ValidateAuthoredTileRuntimeCost(label, key, detail);

        if (!TryGetBounds(plane, null, out var bounds) ||
            ThinAxisCount(bounds) != 1 ||
            ThinAxis(bounds) != FaceAxis(face))
        {
            var geometryError = "no target cell corners";
            if (cellCorners == null || !ValidatePlaneMeshOnCellFace(plane, cellCorners, face, out geometryError))
            {
                throw new InvalidOperationException(label + " plane has wrong flat geometry for " + key + ". bounds=" + FormatBounds(bounds) +
                                                    " detail=" + geometryError);
            }
        }

        if (cellCorners != null && !ValidatePlaneMeshOnCellFace(plane, cellCorners, face, out var faceError))
        {
            throw new InvalidOperationException(label + " plane does not cover the target cell face for " + key + ". detail=" + faceError);
        }
    }

    private static void ValidateGeneratedPlacedOctants(string label, string key, GameObject placed)
    {
        if (placed == null)
        {
            throw new InvalidOperationException(label + " missing placed object for " + key + ".");
        }
        CompleteTileAnimations(placed);

        var placedRenderer = placed.GetComponent<MeshRenderer>();
        if (placedRenderer == null || placedRenderer.enabled)
        {
            throw new InvalidOperationException(label + " must hide the generated block renderer and use authored BuildingTiles for " + key + ".");
        }

        var detail = placed.transform.Find("Building Tile Detail");
        if (detail == null)
        {
            throw new InvalidOperationException(label + " missing authored tile detail container for " + key + ".");
        }

        if (detail.childCount != 8)
        {
            throw new InvalidOperationException(label + " should show 8 authored octants for " + key + ", but showed " + detail.childCount + ".");
        }

        if (FindAnyChildWithPrefix(detail, "Plane ") != null)
        {
            throw new InvalidOperationException(label + " used a flat plane for visible placed cell " + key + ".");
        }

        if (UsesSingleForcedSolidPrefab(detail))
        {
            throw new InvalidOperationException(label + " forced every octant to the same volume prefab for " + key + ".");
        }

        ValidateAuthoredTileRuntimeCost(label, key, detail);
    }

    private static void ValidateGeneratedPlacedEmpty(string label, string key, GameObject placed)
    {
        if (placed == null)
        {
            throw new InvalidOperationException(label + " missing placed object for " + key + ".");
        }
        CompleteTileAnimations(placed);

        var placedRenderer = placed.GetComponent<MeshRenderer>();
        if (placedRenderer == null || placedRenderer.enabled)
        {
            throw new InvalidOperationException(label + " should hide the generated block renderer for " + key + ".");
        }

        var detail = placed.transform.Find("Building Tile Detail");
        if (detail == null)
        {
            throw new InvalidOperationException(label + " missing authored tile detail container for " + key + ".");
        }

        if (detail.childCount != 0)
        {
            throw new InvalidOperationException(label + " should leave covered internal cell empty for " + key + ", but showed " + detail.childCount + " children.");
        }
    }

    private static void ValidateAuthoredTileRuntimeCost(string label, string key, Transform detail)
    {
        var colliders = detail.GetComponentsInChildren<Collider>(true);
        for (var index = 0; index < colliders.Length; index++)
        {
            if (colliders[index] != null && colliders[index].enabled)
            {
                throw new InvalidOperationException(label + " left authored tile collider enabled for " + key + ".");
            }
        }

        var renderers = detail.GetComponentsInChildren<MeshRenderer>(true);
        for (var index = 0; index < renderers.Length; index++)
        {
            var renderer = renderers[index];
            if (renderer != null && renderer.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)
            {
                throw new InvalidOperationException(label + " left authored tile shadow casting enabled for " + key + ".");
            }
        }
    }

    private static void CompleteTileAnimations(GameObject placed)
    {
        var animators = placed.GetComponentsInChildren<ElasticPlacedCellAnimator>(true);
        for (var index = 0; index < animators.Length; index++)
        {
            animators[index].EditorComplete();
        }
    }

    private static Vector3Int[] BuildPlane3x3()
    {
        var cells = new List<Vector3Int>();
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                cells.Add(new Vector3Int(x, y, 0));
            }
        }
        return cells.ToArray();
    }

    private static Vector3Int[] BuildPlane2x2()
    {
        return new[]
        {
            Vector3Int.zero,
            new Vector3Int(1, 0, 0),
            new Vector3Int(0, 1, 0),
            new Vector3Int(1, 1, 0)
        };
    }

    private static Vector3Int[] BuildSolid3x3x3()
    {
        var cells = new List<Vector3Int>();
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                for (var z = -1; z <= 1; z++)
                {
                    cells.Add(new Vector3Int(x, y, z));
                }
            }
        }
        return cells.ToArray();
    }

    private static Vector3Int[] BuildFaceNeighborCavity()
    {
        return new[]
        {
            Vector3Int.zero,
            new Vector3Int(1, 0, 0),
            new Vector3Int(-1, 0, 0),
            new Vector3Int(0, 1, 0),
            new Vector3Int(0, -1, 0),
            new Vector3Int(0, 0, 1),
            new Vector3Int(0, 0, -1)
        };
    }

        private static string ExpectedPrefabSuffix(Transform container, int octant)
        {
            return string.Empty;
        }

        private static void ValidatePlanarCell(string label, Vector3Int cell, Transform container, TileFace planarFaces)
        {
            var expectedCount = CountOpenFaces(planarFaces);
            var foundCount = 0;
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                var face = Faces6[faceIndex];
                if ((planarFaces & face) == 0) continue;
                var child = FindPlaneChild(container, face);
                if (child == null)
                {
                    throw new InvalidOperationException(label + " missing planar face " + face + " for cell " + Key(cell) + ".");
                }

                foundCount++;
                if (!TryGetBounds(child, null, out var bounds))
                {
                    continue;
                }

                if (!IsExpectedPlanePrefab(child.name, face))
                {
                    throw new InvalidOperationException(label + " " + Key(cell) + " " + child.name +
                                                        " should use the authored pure plane prefab for " + face + ".");
                }

                if (ThinAxisCount(bounds) != 1 || ThinAxis(bounds) != FaceAxis(face))
                {
                    throw new InvalidOperationException(label + " " + Key(cell) + " " + child.name +
                                                        " should be a flat plane for " + face +
                                                        ", bounds=" + FormatBounds(bounds));
                }

                if (!TouchesOctantFace(bounds, face, CellMin(cell), CellMax(cell)))
                {
                    throw new InvalidOperationException(label + " " + Key(cell) + " " + child.name +
                                                        " should lie on the cell face " + face +
                                                        ", bounds=" + FormatBounds(bounds));
                }

                var outwardArea = RuntimeSignedFaceArea(child, face);
                var inwardArea = RuntimeSignedFaceArea(child, OppositeFace(face));
                if (outwardArea < 0.5f || outwardArea <= inwardArea)
                {
                    throw new InvalidOperationException(label + " " + Key(cell) + " " + child.name +
                                                        " has the wrong planar normal for " + face +
                                                        ". outwardArea=" + outwardArea.ToString("F3") +
                                                        " inwardArea=" + inwardArea.ToString("F3") +
                                                        " bounds=" + FormatBounds(bounds));
                }
            }

            for (var childIndex = 0; childIndex < container.childCount; childIndex++)
            {
                var child = container.GetChild(childIndex);
                if (child.name.StartsWith("Octant ", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(label + " " + Key(cell) +
                                                        " is planar but spawned octant child " + child.name + ".");
                }
                if (child.name.StartsWith("Plane ", StringComparison.Ordinal))
                {
                    var expected = false;
                    for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
                    {
                        var face = Faces6[faceIndex];
                        if ((planarFaces & face) != 0 &&
                            child.name.StartsWith("Plane " + face + " ", StringComparison.Ordinal))
                        {
                            expected = true;
                            break;
                        }
                    }

                    if (!expected)
                    {
                        throw new InvalidOperationException(label + " " + Key(cell) +
                                                            " spawned unexpected planar child " + child.name +
                                                            " while expected only " + planarFaces + ".");
                    }
                }
            }

            if (foundCount != expectedCount)
            {
                throw new InvalidOperationException(label + " " + Key(cell) +
                                                    " expected " + expectedCount + " planar faces but found " + foundCount + ".");
            }
        }

        private static bool IsExpectedPlanePrefab(string childName, TileFace face)
        {
            if (face == TileFace.PositiveX) return childName.Contains(" V31_Cube_045 ");
            if (face == TileFace.NegativeX) return childName.Contains(" V31_Cube_051 ");
            if (face == TileFace.PositiveY) return childName.Contains(" V31_Cube_063 ");
            if (face == TileFace.NegativeY) return childName.Contains(" V31_Cube_062 ");
            if (face == TileFace.PositiveZ) return childName.Contains(" V31_Cube_047 ");
            if (face == TileFace.NegativeZ) return childName.Contains(" V31_Cube_049 ");
            return false;
        }

        private static void ValidateEmptyCell(string label, Vector3Int cell, Transform container)
        {
            if (container.childCount == 0)
            {
                return;
            }

            var children = new List<string>();
            for (var childIndex = 0; childIndex < container.childCount; childIndex++)
            {
                children.Add(container.GetChild(childIndex).name);
            }
            throw new InvalidOperationException(label + " " + Key(cell) +
                                                " primary surface is covered but spawned " +
                                                string.Join(", ", children.ToArray()) + ".");
        }

        private static Transform FindPlaneChild(Transform container, TileFace face)
        {
            var prefix = "Plane " + face + " ";
            for (var i = 0; i < container.childCount; i++)
            {
                var child = container.GetChild(i);
                if (child.name.StartsWith(prefix, StringComparison.Ordinal)) return child;
            }
            return null;
        }

        private static bool TryGetExpectedPrimaryFace(Vector3 primaryNormal, TileFace exposedFaces, out TileFace face)
        {
            face = TileFace.None;
            if (primaryNormal.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            primaryNormal.Normalize();
            var bestAnyDot = -2f;
            var bestAnyFace = TileFace.None;
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                var candidate = Faces6[faceIndex];
                var dot = Vector3.Dot(FaceNormal(candidate), primaryNormal);
                if (dot > bestAnyDot)
                {
                    bestAnyDot = dot;
                    bestAnyFace = candidate;
                }
            }

            if (bestAnyDot >= 0.35f && (exposedFaces & bestAnyFace) == 0)
            {
                return false;
            }

            var bestDot = -2f;
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                var candidate = Faces6[faceIndex];
                if ((exposedFaces & candidate) == 0)
                {
                    continue;
                }

                var dot = Vector3.Dot(FaceNormal(candidate), primaryNormal);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    face = candidate;
                }
            }

            return face != TileFace.None;
        }

        private static bool TryGetExpectedPrimaryFaceForCell(Vector3[] cellCorners, Vector3 primaryNormal, out TileFace face)
        {
            face = TileFace.None;
            if (cellCorners == null || cellCorners.Length != 8 || primaryNormal.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            primaryNormal.Normalize();
            var bestDot = -2f;
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                var candidate = Faces6[faceIndex];
                var normal = SkewedFaceNormal(cellCorners, candidate);
                var dot = Vector3.Dot(normal, primaryNormal);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    face = candidate;
                }
            }

            return face != TileFace.None;
        }

        private static float RuntimeSignedFaceArea(Transform root, TileFace face)
        {
            var targetNormal = FaceNormal(face);
            if (targetNormal == Vector3.zero) return 0f;

            var total = 0f;
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (var f = 0; f < filters.Length; f++)
            {
                var mesh = filters[f].sharedMesh;
                if (mesh == null) continue;

                var matrix = filters[f].transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (var t = 0; t + 2 < triangles.Length; t += 3)
                {
                    var a = matrix.MultiplyPoint3x4(vertices[triangles[t]]);
                    var b = matrix.MultiplyPoint3x4(vertices[triangles[t + 1]]);
                    var c = matrix.MultiplyPoint3x4(vertices[triangles[t + 2]]);
                    var cross = Vector3.Cross(b - a, c - a);
                    var area = cross.magnitude * 0.5f;
                    if (area <= 1e-5f) continue;

                    var normal = cross / cross.magnitude;
                    if (Vector3.Dot(normal, targetNormal) > 0.72f)
                    {
                        total += area;
                    }
                }
            }

            return total;
        }

    private static Transform FindOctantChild(Transform container, int octant)
    {
        var prefix = "Octant " + octant;
        for (var i = 0; i < container.childCount; i++)
        {
            var child = container.GetChild(i);
            if (child.name.StartsWith(prefix, StringComparison.Ordinal)) return child;
        }
        return null;
    }

    private static Transform FindAnyChildWithPrefix(Transform root, string prefix)
    {
        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            if (child.name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return child;
            }

            var nested = FindAnyChildWithPrefix(child, prefix);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }

    private static void ValidatePlacedDetailCoversCell(Transform detail, Vector3[] worldCellCorners)
    {
        if (detail == null || worldCellCorners == null || worldCellCorners.Length != 8)
        {
            throw new InvalidOperationException("Missing placed detail coverage input.");
        }

        if (!TryGetBounds(detail, null, out var bounds))
        {
            throw new InvalidOperationException("Placed BuildingTiles have no mesh bounds.");
        }

        var expected = new Bounds(worldCellCorners[0], Vector3.zero);
        for (var index = 1; index < worldCellCorners.Length; index++)
        {
            expected.Encapsulate(worldCellCorners[index]);
        }

        const float tolerance = 0.06f;
        if (Mathf.Abs(bounds.min.x - expected.min.x) > tolerance ||
            Mathf.Abs(bounds.min.y - expected.min.y) > tolerance ||
            Mathf.Abs(bounds.min.z - expected.min.z) > tolerance ||
            Mathf.Abs(bounds.max.x - expected.max.x) > tolerance ||
            Mathf.Abs(bounds.max.y - expected.max.y) > tolerance ||
            Mathf.Abs(bounds.max.z - expected.max.z) > tolerance)
        {
            throw new InvalidOperationException("Placed BuildingTiles do not cover the full cell. bounds=" +
                                                FormatBounds(bounds) + " expected=" + FormatBounds(expected) + ".");
        }
    }

    private static int CountChildrenWithPrefix(Transform root, string prefix)
    {
        var count = 0;
        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            if (child.name.StartsWith(prefix, StringComparison.Ordinal))
            {
                count++;
            }

            count += CountChildrenWithPrefix(child, prefix);
        }

        return count;
    }

    private static TileFace SingleCellOctantMask(int octant)
    {
        var uvw = OctantUVW[Mathf.Clamp(octant, 0, OctantUVW.Length - 1)];
        var mask = TileFace.None;
        mask |= uvw.x < 0.5f ? TileFace.NegativeX : TileFace.PositiveX;
        mask |= uvw.y < 0.5f ? TileFace.NegativeY : TileFace.PositiveY;
        mask |= uvw.z < 0.5f ? TileFace.NegativeZ : TileFace.PositiveZ;
        return mask;
    }

    private static void ValidateWorldMeshWindingOutward(string label, Transform root, Vector3[] worldCellCorners)
    {
        var center = Vector3.zero;
        for (var index = 0; index < worldCellCorners.Length; index++)
        {
            center += worldCellCorners[index];
        }
        center /= worldCellCorners.Length;
        var score = 0f;
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        for (var filterIndex = 0; filterIndex < filters.Length; filterIndex++)
        {
            var filter = filters[filterIndex];
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
            {
                continue;
            }

            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            for (var triangle = 0; triangle + 2 < triangles.Length; triangle += 3)
            {
                var a = filter.transform.TransformPoint(vertices[triangles[triangle]]);
                var b = filter.transform.TransformPoint(vertices[triangles[triangle + 1]]);
                var c = filter.transform.TransformPoint(vertices[triangles[triangle + 2]]);
                var normal = Vector3.Cross(b - a, c - a);
                var area = normal.magnitude;
                if (area < 0.000001f)
                {
                    continue;
                }

                var triangleCenter = (a + b + c) / 3f;
                var outward = triangleCenter - center;
                if (outward.sqrMagnitude < 0.000001f)
                {
                    continue;
                }

                score += Vector3.Dot(normal / area, outward.normalized) * area;
            }
        }

        if (score < -0.0001f)
        {
            throw new InvalidOperationException(label + " has inward-facing BuildingTile triangle winding: score=" +
                                                score.ToString("F6") + ".");
        }
    }

    private static void ValidateRuntimeTouches(string label, Vector3Int cell, int octant, TileFace required, string childName, Bounds bounds)
    {
        var octantMin = OctantMin(cell, octant);
        var octantMax = OctantMax(cell, octant);
        for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
        {
            var face = Faces6[faceIndex];
            if ((required & face) == 0) continue;
            if (!TouchesOctantFace(bounds, face, octantMin, octantMax))
            {
                throw new InvalidOperationException(label + " " + Key(cell) + " octant " + octant + " " + childName +
                                                    " open face " + face + " does not touch its octant boundary. bounds=" +
                                                    FormatBounds(bounds) + " octantMin=" + octantMin + " octantMax=" + octantMax);
            }
        }
    }

    private static void ValidateHighConnectVolume(string label, Vector3Int cell, int octant, TileFace required, string childName, Bounds bounds)
    {
        var volume = bounds.size.x * bounds.size.y * bounds.size.z;
        if (volume < 0.18f)
        {
            throw new InvalidOperationException(label + " " + Key(cell) + " octant " + octant + " " + childName +
                                                " selected a thin/sparse high-connect tile for " + required +
                                                ". bounds=" + FormatBounds(bounds));
        }

        if (ThinAxisCount(bounds) > 0)
        {
            throw new InvalidOperationException(label + " " + Key(cell) + " octant " + octant + " " + childName +
                                                " should use a thick volume tile for " + required +
                                                ", not a zero-thickness plane. bounds=" + FormatBounds(bounds));
        }
    }

    private static void ValidateSixFaceVolume(string label, Vector3Int cell, int octant, int occupancyQuadrants, string childName, Bounds bounds)
    {
        var volume = bounds.size.x * bounds.size.y * bounds.size.z;
        if (volume < 0.85f || ThinAxisCount(bounds) > 0)
        {
            throw new InvalidOperationException(label + " " + Key(cell) + " octant " + octant + " " + childName +
                                                " selected a non-full-volume tile for a six-face connection. bounds=" +
                                                FormatBounds(bounds));
        }

        if (occupancyQuadrants <= 4 && !IsFullCornerBlock(ExtractPrefabName(childName)))
        {
            throw new InvalidOperationException(label + " " + Key(cell) + " octant " + octant + " " + childName +
                                                " should use one of the eight authored full corner variants for a sparse six-face connection.");
        }
    }

        private static TileFace RequiredMask(Vector3Int cell, int octant, HashSet<Vector3Int> occupied)
        {
        var uvw = OctantUVW[octant];
        var eu = uvw.x > 0.5f ? 1 : 0;
        var ev = uvw.y > 0.5f ? 1 : 0;
        var ew = uvw.z > 0.5f ? 1 : 0;
        var mask = TileFace.None;
        mask |= eu == 1 ? TileFace.NegativeX : TileFace.PositiveX;
        mask |= ev == 1 ? TileFace.NegativeY : TileFace.PositiveY;
        mask |= ew == 1 ? TileFace.NegativeZ : TileFace.PositiveZ;
        TryOpenExterior(cell, occupied, eu == 1 ? 0 : 1, ref mask);
        TryOpenExterior(cell, occupied, ev == 1 ? 2 : 3, ref mask);
        TryOpenExterior(cell, occupied, ew == 1 ? 4 : 5, ref mask);
            return mask;
        }

        private static bool TryOccupancyMask(Vector3Int cell, int octant, HashSet<Vector3Int> occupied, out TileFace mask, out int occupancyQuadrants)
        {
            mask = TileFace.None;
            occupancyQuadrants = 0;
            var uvw = OctantUVW[octant];
            var currentX = uvw.x > 0.5f ? -1 : 1;
            var currentY = uvw.y > 0.5f ? -1 : 1;
            var currentZ = uvw.z > 0.5f ? -1 : 1;
            var uniqueQuadrants = new HashSet<int>();

            for (var xi = 0; xi < 2; xi++)
            {
                var sx = xi == 0 ? currentX : -currentX;
                for (var yi = 0; yi < 2; yi++)
                {
                    var sy = yi == 0 ? currentY : -currentY;
                    for (var zi = 0; zi < 2; zi++)
                    {
                        var sz = zi == 0 ? currentZ : -currentZ;
                        var neighbor = cell;
                        if (sx != currentX) neighbor.x += sx;
                        if (sy != currentY) neighbor.y += sy;
                        if (sz != currentZ) neighbor.z += sz;
                        if (!occupied.Contains(neighbor))
                        {
                            continue;
                        }

                        var quadrant = (sx > 0 ? 1 : 0) | (sy > 0 ? 2 : 0) | (sz > 0 ? 4 : 0);
                        uniqueQuadrants.Add(quadrant);
                        mask |= sx > 0 ? TileFace.NegativeX : TileFace.PositiveX;
                        mask |= sy > 0 ? TileFace.NegativeY : TileFace.PositiveY;
                        mask |= sz > 0 ? TileFace.NegativeZ : TileFace.PositiveZ;
                    }
                }
            }

            occupancyQuadrants = uniqueQuadrants.Count;
            if (uniqueQuadrants.Count >= 8)
            {
                mask = TileFace.None;
                return false;
            }
            return mask != TileFace.None;
        }

        private static void TryOpenExterior(Vector3Int cell, HashSet<Vector3Int> occupied, int faceIndex, ref TileFace mask)
        {
            if (occupied.Contains(cell + FaceOffsets[faceIndex]))
            {
                mask |= Faces6[faceIndex];
            }
        }

        private static TileFace ExposedFaces(Vector3Int cell, HashSet<Vector3Int> occupied)
        {
            var result = TileFace.None;
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                if (!occupied.Contains(cell + FaceOffsets[faceIndex]))
                {
                    result |= Faces6[faceIndex];
                }
            }

            return result;
        }

    private static int CountOpenFaces(TileFace mask)
    {
        var count = 0;
        for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
        {
            if ((mask & Faces6[faceIndex]) != 0) count++;
        }
        return count;
    }

    private static TileFace MissingFace(TileFace mask)
    {
        for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
        {
            var face = Faces6[faceIndex];
            if ((mask & face) == 0)
            {
                return face;
            }
        }
        return TileFace.None;
    }

    private static TileFace OppositeFace(TileFace face)
    {
        if (face == TileFace.PositiveX) return TileFace.NegativeX;
        if (face == TileFace.NegativeX) return TileFace.PositiveX;
        if (face == TileFace.PositiveY) return TileFace.NegativeY;
        if (face == TileFace.NegativeY) return TileFace.PositiveY;
        if (face == TileFace.PositiveZ) return TileFace.NegativeZ;
        if (face == TileFace.NegativeZ) return TileFace.PositiveZ;
        return TileFace.None;
    }

    private static int FaceAxis(TileFace face)
    {
        if (face == TileFace.PositiveX || face == TileFace.NegativeX) return 0;
        if (face == TileFace.PositiveY || face == TileFace.NegativeY) return 1;
        return 2;
    }

    private static Vector3 FaceNormal(TileFace face)
    {
        if (face == TileFace.PositiveX) return Vector3.right;
        if (face == TileFace.NegativeX) return Vector3.left;
        if (face == TileFace.PositiveY) return Vector3.up;
        if (face == TileFace.NegativeY) return Vector3.down;
        if (face == TileFace.PositiveZ) return Vector3.forward;
        if (face == TileFace.NegativeZ) return Vector3.back;
        return Vector3.zero;
    }

    private static int ThinAxisCount(Bounds bounds)
    {
        var count = 0;
        if (bounds.size.x < 0.035f) count++;
        if (bounds.size.y < 0.035f) count++;
        if (bounds.size.z < 0.035f) count++;
        return count;
    }

    private static int ThinAxis(Bounds bounds)
    {
        var axis = 0;
        var size = bounds.size.x;
        if (bounds.size.y < size)
        {
            axis = 1;
            size = bounds.size.y;
        }
        if (bounds.size.z < size)
        {
            axis = 2;
        }
        return axis;
    }

    private static int ExtractRotation(string name)
    {
        var marker = name.LastIndexOf(" r", StringComparison.Ordinal);
        if (marker < 0) return 0;
        return int.TryParse(name.Substring(marker + 2), out var rotation) ? rotation : 0;
    }

    private static string ChoiceName(string name)
    {
        var prefixEnd = name.IndexOf(" V31_", StringComparison.Ordinal);
        return prefixEnd >= 0 ? name.Substring(prefixEnd + 1) : name;
    }

    private static string ExtractPrefabName(string name)
    {
        var prefix = name.IndexOf(" V31_", StringComparison.Ordinal);
        if (prefix < 0) return string.Empty;
        var start = prefix + 1;
        var rotation = name.IndexOf(" r", start, StringComparison.Ordinal);
        return rotation > start ? name.Substring(start, rotation - start) : name.Substring(start);
    }

    private static bool IsFullCornerBlock(string prefabName)
    {
        return prefabName == "V31_Cube_035" || prefabName == "V31_Cube_037" ||
               prefabName == "V31_Cube_041" || prefabName == "V31_Cube_043" ||
               prefabName == "V31_Cube_053" || prefabName == "V31_Cube_055" ||
               prefabName == "V31_Cube_059" || prefabName == "V31_Cube_061";
    }

    private static void ValidateSmallCornerRuntimeBounds(string label, Transform child)
    {
        if (child == null || !TryGetBounds(child, null, out var bounds))
        {
            throw new InvalidOperationException(label + " corner block has no runtime bounds.");
        }

        var maxExtent = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        var minExtent = Mathf.Min(bounds.size.x, Mathf.Min(bounds.size.y, bounds.size.z));
        if (maxExtent > 1.05f || minExtent < 0.35f)
        {
            throw new InvalidOperationException(label + " corner block should fit one octant, got bounds=" +
                                                FormatBounds(bounds) + " child=" + child.name + ".");
        }
    }

    private static bool IsPillarForcedSolidVolumeTile(string prefabName)
    {
        return prefabName == "V31_Cube_119";
    }

    private static bool UsesSingleForcedSolidPrefab(Transform detail)
    {
        var prefabName = string.Empty;
        var found = 0;
        for (var index = 0; index < detail.childCount; index++)
        {
            var childPrefab = ExtractPrefabName(detail.GetChild(index).name);
            if (string.IsNullOrEmpty(childPrefab))
            {
                continue;
            }

            if (string.IsNullOrEmpty(prefabName))
            {
                prefabName = childPrefab;
            }
            else if (prefabName != childPrefab)
            {
                return false;
            }

            found++;
        }

        return found > 1 && prefabName == "V31_Cube_119";
    }

    private static bool TouchesReferenceFace(Bounds bounds, TileFace face)
    {
        if (face == TileFace.PositiveX) return Mathf.Abs(bounds.max.x - 1f) <= TouchTolerance;
        if (face == TileFace.NegativeX) return Mathf.Abs(bounds.min.x + 1f) <= TouchTolerance;
        if (face == TileFace.PositiveY) return Mathf.Abs(bounds.max.y - 1f) <= TouchTolerance;
        if (face == TileFace.NegativeY) return Mathf.Abs(bounds.min.y + 1f) <= TouchTolerance;
        if (face == TileFace.PositiveZ) return Mathf.Abs(bounds.max.z - 1f) <= TouchTolerance;
        if (face == TileFace.NegativeZ) return Mathf.Abs(bounds.min.z + 1f) <= TouchTolerance;
        return false;
    }

    private static TileFace ReferenceTouchFaces(Bounds bounds)
    {
        var mask = TileFace.None;
        for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
        {
            var face = Faces6[faceIndex];
            if (TouchesReferenceFace(bounds, face))
            {
                mask |= face;
            }
        }
        return mask;
    }

    private static TileFace RuntimeTouchFaces(Bounds bounds, Vector3 octantMin, Vector3 octantMax)
    {
        var mask = TileFace.None;
        for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
        {
            var face = Faces6[faceIndex];
            if (TouchesOctantFace(bounds, face, octantMin, octantMax))
            {
                mask |= face;
            }
        }
        return mask;
    }

    private static bool IsSingleOpenSide(TileFace mask, TileFace face)
    {
        if (face == TileFace.PositiveX || face == TileFace.NegativeX)
        {
            return ((mask & TileFace.PositiveX) != 0) != ((mask & TileFace.NegativeX) != 0);
        }
        if (face == TileFace.PositiveY || face == TileFace.NegativeY)
        {
            return ((mask & TileFace.PositiveY) != 0) != ((mask & TileFace.NegativeY) != 0);
        }
        if (face == TileFace.PositiveZ || face == TileFace.NegativeZ)
        {
            return ((mask & TileFace.PositiveZ) != 0) != ((mask & TileFace.NegativeZ) != 0);
        }
        return false;
    }

    private static bool TouchesOctantFace(Bounds bounds, TileFace face, Vector3 octantMin, Vector3 octantMax)
    {
        if (face == TileFace.PositiveX) return Mathf.Abs(bounds.max.x - octantMax.x) <= TouchTolerance;
        if (face == TileFace.NegativeX) return Mathf.Abs(bounds.min.x - octantMin.x) <= TouchTolerance;
        if (face == TileFace.PositiveY) return Mathf.Abs(bounds.max.y - octantMax.y) <= TouchTolerance;
        if (face == TileFace.NegativeY) return Mathf.Abs(bounds.min.y - octantMin.y) <= TouchTolerance;
        if (face == TileFace.PositiveZ) return Mathf.Abs(bounds.max.z - octantMax.z) <= TouchTolerance;
        if (face == TileFace.NegativeZ) return Mathf.Abs(bounds.min.z - octantMin.z) <= TouchTolerance;
        return false;
    }

    private static Vector3[] CellCorners(Vector3Int cell)
    {
        var min = new Vector3(cell.x, cell.y, cell.z) * CellSize;
        var max = min + Vector3.one * CellSize;
        return new[]
        {
            new Vector3(min.x, min.y, min.z),
            new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, max.y, min.z),
            new Vector3(min.x, max.y, min.z),
            new Vector3(min.x, min.y, max.z),
            new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, max.z),
            new Vector3(min.x, max.y, max.z)
        };
    }

    private static Vector3[] SkewedCellCorners(Vector3Int cell)
    {
        return new[]
        {
            SkewedLatticePoint(cell.x, cell.y, cell.z),
            SkewedLatticePoint(cell.x + 1, cell.y, cell.z),
            SkewedLatticePoint(cell.x + 1, cell.y + 1, cell.z),
            SkewedLatticePoint(cell.x, cell.y + 1, cell.z),
            SkewedLatticePoint(cell.x, cell.y, cell.z + 1),
            SkewedLatticePoint(cell.x + 1, cell.y, cell.z + 1),
            SkewedLatticePoint(cell.x + 1, cell.y + 1, cell.z + 1),
            SkewedLatticePoint(cell.x, cell.y + 1, cell.z + 1)
        };
    }

    private static Vector3 SkewedLatticePoint(int x, int y, int z)
    {
        var axisX = new Vector3(2.05f, 0.18f, 0.04f);
        var axisY = new Vector3(-0.16f, 1.92f, 0.12f);
        var axisZ = new Vector3(0.22f, -0.10f, 2.08f);
        return axisX * x + axisY * y + axisZ * z;
    }

    private static Vector3 SkewedFaceNormal(Vector3[] corners, TileFace face)
    {
        var indices = FaceCornerIndicesFor(face);
        var normal = Vector3.Cross(corners[indices[1]] - corners[indices[0]], corners[indices[3]] - corners[indices[0]]);
        if (normal.sqrMagnitude < 0.000001f)
        {
            return FaceNormal(face);
        }

        normal.Normalize();
        var faceCenter = (corners[indices[0]] + corners[indices[1]] + corners[indices[2]] + corners[indices[3]]) * 0.25f;
        var cellCenter = Vector3.zero;
        for (var index = 0; index < corners.Length; index++)
        {
            cellCenter += corners[index];
        }
        cellCenter /= corners.Length;
        return Vector3.Dot(normal, faceCenter - cellCenter) >= 0f ? normal : -normal;
    }

    private static bool ValidatePlaneMeshOnCellFace(Transform plane, Vector3[] cellCorners, TileFace face, out string error)
    {
        error = string.Empty;
        var faceIndices = FaceCornerIndicesFor(face);
        var faceCorners = new[]
        {
            cellCorners[faceIndices[0]],
            cellCorners[faceIndices[1]],
            cellCorners[faceIndices[2]],
            cellCorners[faceIndices[3]]
        };
        var normal = SkewedFaceNormal(cellCorners, face);
        var axisU = faceCorners[1] - faceCorners[0];
        var axisV = faceCorners[3] - faceCorners[0];
        if (axisU.sqrMagnitude < 0.000001f || axisV.sqrMagnitude < 0.000001f || normal.sqrMagnitude < 0.000001f)
        {
            error = "degenerate target face";
            return false;
        }

        axisU.Normalize();
        axisV = Vector3.Cross(normal, axisU);
        if (axisV.sqrMagnitude < 0.000001f)
        {
            error = "degenerate projection basis";
            return false;
        }
        axisV.Normalize();

        var expectedMin = new Vector2(float.MaxValue, float.MaxValue);
        var expectedMax = new Vector2(float.MinValue, float.MinValue);
        for (var index = 0; index < faceCorners.Length; index++)
        {
            EncapsulateProjected(faceCorners[index], faceCorners[0], axisU, axisV, ref expectedMin, ref expectedMax);
        }

        var actualMin = new Vector2(float.MaxValue, float.MaxValue);
        var actualMax = new Vector2(float.MinValue, float.MinValue);
        var vertexCount = 0;
        var maxPlaneDistance = 0f;
        var filters = plane.GetComponentsInChildren<MeshFilter>(true);
        for (var filterIndex = 0; filterIndex < filters.Length; filterIndex++)
        {
            var filter = filters[filterIndex];
            var mesh = filter.sharedMesh;
            if (mesh == null) continue;

            var matrix = filter.transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            for (var vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
            {
                var point = matrix.MultiplyPoint3x4(vertices[vertexIndex]);
                maxPlaneDistance = Mathf.Max(maxPlaneDistance, Mathf.Abs(Vector3.Dot(point - faceCorners[0], normal)));
                EncapsulateProjected(point, faceCorners[0], axisU, axisV, ref actualMin, ref actualMax);
                vertexCount++;
            }
        }

        if (vertexCount == 0)
        {
            error = "no mesh vertices";
            return false;
        }

        const float planeTolerance = 0.05f;
        if (maxPlaneDistance > planeTolerance)
        {
            error = "vertices are off target plane by " + maxPlaneDistance.ToString("F4");
            return false;
        }

        const float edgeTolerance = 0.08f;
        if (actualMin.x > expectedMin.x + edgeTolerance ||
            actualMin.y > expectedMin.y + edgeTolerance ||
            actualMax.x < expectedMax.x - edgeTolerance ||
            actualMax.y < expectedMax.y - edgeTolerance)
        {
            error = "projected range actual=" + actualMin + ".." + actualMax +
                    " expected=" + expectedMin + ".." + expectedMax;
            return false;
        }

        return true;
    }

    private static void EncapsulateProjected(Vector3 point, Vector3 origin, Vector3 axisU, Vector3 axisV, ref Vector2 min, ref Vector2 max)
    {
        var local = point - origin;
        var projected = new Vector2(Vector3.Dot(local, axisU), Vector3.Dot(local, axisV));
        min = Vector2.Min(min, projected);
        max = Vector2.Max(max, projected);
    }

    private static int[] FaceCornerIndicesFor(TileFace face)
    {
        if (face == TileFace.PositiveX) return new[] { 1, 2, 5, 6 };
        if (face == TileFace.NegativeX) return new[] { 0, 3, 4, 7 };
        if (face == TileFace.PositiveY) return new[] { 2, 3, 6, 7 };
        if (face == TileFace.NegativeY) return new[] { 0, 1, 4, 5 };
        if (face == TileFace.PositiveZ) return new[] { 4, 5, 6, 7 };
        return new[] { 0, 1, 2, 3 };
    }

        private static Vector3 OctantMin(Vector3Int cell, int octant)
        {
            var baseMin = new Vector3(cell.x, cell.y, cell.z) * CellSize;
            var uvw = OctantUVW[octant];
            return baseMin + new Vector3(uvw.x > 0.5f ? 1f : 0f, uvw.y > 0.5f ? 1f : 0f, uvw.z > 0.5f ? 1f : 0f);
        }

        private static Vector3 OctantMax(Vector3Int cell, int octant)
        {
            return OctantMin(cell, octant) + Vector3.one;
        }

        private static Vector3 CellMin(Vector3Int cell)
        {
            return new Vector3(cell.x, cell.y, cell.z) * CellSize;
        }

        private static Vector3 CellMax(Vector3Int cell)
        {
            return CellMin(cell) + Vector3.one * CellSize;
        }

    private static bool TryGetBounds(Transform root, Transform relativeTo, out Bounds bounds)
    {
        var hasBounds = false;
        bounds = new Bounds();
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        var rootToLocal = relativeTo == null ? Matrix4x4.identity : relativeTo.worldToLocalMatrix;
        for (var f = 0; f < filters.Length; f++)
        {
            var mesh = filters[f].sharedMesh;
            if (mesh == null) continue;
            var matrix = rootToLocal * filters[f].transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            for (var v = 0; v < vertices.Length; v++)
            {
                var point = matrix.MultiplyPoint3x4(vertices[v]);
                if (!hasBounds)
                {
                    bounds = new Bounds(point, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(point);
                }
            }
        }
        return hasBounds;
    }

    private static string Key(Vector3Int cell)
    {
        return cell.x + "," + cell.y + "," + cell.z;
    }

    private static string FormatBounds(Bounds bounds)
    {
        return "min=" + bounds.min + " max=" + bounds.max + " size=" + bounds.size;
    }
}
