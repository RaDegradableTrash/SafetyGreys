using System;
using System.Collections;
using System.Collections.Generic;
using PillarsAbove.BuildingTiles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PillarsAbove
{
    public sealed partial class PillarGridGenerator : MonoBehaviour
    {
        [Header("Global Townscaper lattice")]
        [SerializeField] private bool useNearRightAngleGrid;
        [SerializeField, Min(4)] private int nodesPerRing = 18;
        [SerializeField, Min(3)] private int yLevels = 11;
        [SerializeField] private float yMin = -3.1f;
        [SerializeField] private float yMax = 3.1f;
        [SerializeField, Range(0f, 1f)] private float edgeDissolution = 1f;
        [SerializeField, Min(0)] private int relaxationIterations = 8;
        [SerializeField, Range(0f, 1f)] private float relaxationStrength = 0.35f;
        [SerializeField] private int randomSeed = 18731;

        [Header("Boolean pillar")]
        [SerializeField] private Vector2 pillarCenter = new Vector2(Mathf.PI, 0f);
        [Tooltip("Island footprint scale in the relaxed 2D lattice; terrace mode uses bays, headlands and an offshore islet.")]
        [SerializeField, Min(0.1f)] private float pillarRadius = 1.62f;
        [Tooltip("Approximate world-space radius after the selected tile footprint is scaled.")]
        [UnityEngine.Serialization.FormerlySerializedAs("pillarWorldRadius")]
        [SerializeField, Min(0.1f)] private float baseIslandRadius = 9f;
        [SerializeField, Min(0.1f)] private float islandHorizontalScale = 10.6885f;
        [SerializeField, Min(0.1f)] private float islandVerticalScale = 20.64f;
        [SerializeField, Min(0.05f)] private float blockLayerHeight = 1.35849f;
        [SerializeField, Range(1f, 8f)] private float blockWidthToHeight = 3f;
        [SerializeField, Min(0.1f)] private float cellWorldWidth = 2.71698f;
        private float pillarWorldRadius => baseIslandRadius * islandHorizontalScale;
        [SerializeField, Min(0.1f)] private float pillarHeight = 6f;
        [SerializeField, Min(1f)] private float pillarHeightMultiplier = 10f;
        [SerializeField] private float waterHeight = -3f;
        [SerializeField, Min(1)] private int pillarVerticalBands = 36;
        [SerializeField, Min(1)] private int waterTileRepeat = 11;
        [SerializeField, Min(0)] private int waterUniformRelaxationIterations = 36;
        [SerializeField, Range(0f, 1f)] private float waterUniformRelaxationStrength = 0.24f;
        [SerializeField, Range(0.01f, 0.35f)] private float waterUniformIrregularity = 0.22f;
        [SerializeField, Range(0.2f, 0.95f)] private float waterUniformMinimumEdgeRatio = 0.58f;
        [SerializeField, Range(1.1f, 4f)] private float waterUniformMaximumAreaRatio = 2.15f;
        [SerializeField, Min(0)] private int waterEdgeLengthRelaxationIterations = 24;
        [SerializeField, Range(0f, 1f)] private float waterEdgeLengthRelaxationStrength = 0.42f;
        [SerializeField, Min(0)] private int waterAngleRelaxationIterations = 30;
        [SerializeField, Range(0f, 1f)] private float waterAngleRelaxationStrength = 0.45f;
        [SerializeField, Range(1f, 89f)] private float waterMinimumCornerAngle = 60f;
        [SerializeField, Range(91f, 179f)] private float waterMaximumCornerAngle = 120f;
        [SerializeField, Range(0f, 1f)] private float waterMinimumEdgeRatio = 0.75f;
        [Tooltip("Only relaxes grid corners sharper than this angle; all other cells keep their generated shape.")]
        [SerializeField, Range(30f, 89f)] private float acuteCornerMinimumAngle = 55f;
        [SerializeField, Min(0)] private int acuteCornerRelaxationIterations = 24;
        [SerializeField, Range(0f, 1f)] private float acuteCornerRelaxationStrength = 0.7f;
        [SerializeField, Range(0.01f, 0.35f)] private float acuteCornerMaximumStepRatio = 0.16f;
        [SerializeField, Range(60f, 75f)] private float placementMinimumAngle = 65f;

        [Header("Generated rendering")]
        [SerializeField] private Color pillarColor = new Color(0.42f, 0.39f, 0.34f, 1f);
        [SerializeField] private Color pillarGridColor = new Color(0.08f, 0.065f, 0.05f, 1f);
        [SerializeField, Min(0.001f)] private float pillarGridLineWidth = 0.018f;
        [SerializeField] private Color pillarHighlightGridColor = new Color(1f, 1f, 1f, 0.45f);
        [SerializeField, Min(0.001f)] private float pillarHighlightGridLineWidth = 0.012f;
        [SerializeField] private Color buildingPlacementColor = new Color(0.82f, 0.82f, 0.78f, 1f);
        [SerializeField] private Color occupiedTileVisualColor = new Color(0.98f, 0.88f, 0.50f, 1f);
        [SerializeField, Min(0.001f)] private float placementSurfaceOffset = 0.025f;
        [SerializeField, Range(0.2f, 2f)] private float placementDepthScale = 1f;
        [SerializeField, Min(0.001f)] private float activeCellLineWidth = 0.055f;
        [SerializeField, Min(0.001f)] private float activeCellSurfaceOffset = 0.09f;
        [SerializeField] private Color activeCellColor = new Color(1f, 0.84f, 0.16f, 1f);
        [SerializeField, Range(1f, 89f)] private float activeCellProjectionMaxAngle = 40f;
        [SerializeField, Min(0.01f)] private float activeCellProjectionDepth = 100f;
        [SerializeField, Range(8, 64)] private int activeCellProjectionSamples = 40;

        public List<Quad> Quads { get; private set; } = new List<Quad>();
        public List<Quad> PillarQuads { get; private set; } = new List<Quad>();
        public List<Vector2> Vertices { get; private set; } = new List<Vector2>();
        public IReadOnlyCollection<int> SeamVertexIds => seamVertexIds;
        public int NodesPerRing => nodesPerRing;
        public float PillarRadius => pillarWorldRadius;
        public float WaterHeight => waterHeight;

        private readonly List<Quad> waterQuads = new List<Quad>();
        private readonly HashSet<int> seamVertexIds = new HashSet<int>();
        private readonly List<Vector2Int> seamEdges = new List<Vector2Int>();
        private readonly List<Vector3> seamOutwardNormals = new List<Vector3>();
        private TownscaperGridData gridData;
        private Transform generatedRoot;
        private Material pillarMaterial;
        private Material pillarGridMaterial;
        private Material pillarHighlightGridMaterial;
        private Mesh pillarMesh;
        private Mesh pillarGridMesh;
        private Mesh pillarHighlightGridMesh;
        private GameObject pillarSurfaceObject;
        private GameObject pillarBuildingTilesObject;
        private GameObject pillarGridLinesObject;
        private GameObject pillarHighlightGridLinesObject;
        private WaterGridGenerator waterGenerator;
        private Light realtimeSunLight;
        private float globalHighlightUntil;
        private Bounds cachedBaseWaterTileBounds;
        private bool hasCachedBaseWaterTileBounds;
#if UNITY_EDITOR
        private bool editorTestUseSurfacePlanesForNextBuildingVisual;
#endif
        private GameObject activeCellOutlineObject;
        private Mesh activeCellOutlineMesh;
        private Material activeCellOutlineMaterial;
        private readonly Vector3[] outlineStarts = new Vector3[4];
        private readonly Vector3[] outlineEnds = new Vector3[4];
        private readonly Vector3[] outlineNormals = new Vector3[4];
        private readonly WorldLineMeshBuffers outlineBuffers = new WorldLineMeshBuffers();
        private Collider outlinedCollider;
        private GeneratedPlacedCellSurface outlinedPlacedCell;
        private int outlinedQuadIndex = -1;
#if UNITY_EDITOR
        private int editorTestActiveCellOutlineBuildCount;
#endif
        private Transform placementRoot;
        private Material buildingPlacementMaterial;
        private Material occupiedTileVisualMaterial;
        private readonly Dictionary<string, GameObject> placedCells = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, GeneratedPlacedCellSurface> placedCellSurfaces = new Dictionary<string, GeneratedPlacedCellSurface>();
        private readonly Dictionary<Mesh, Vector3[]> meshVertexCache = new Dictionary<Mesh, Vector3[]>();
        private readonly Vector3[] gridHitCornerBuffer = new Vector3[4];
        private readonly Vector3[] placedRaycastCornerBuffer = new Vector3[4];
        private sealed class BuildingVisualBatch
        {
            public GameObject Object;
            public Mesh Mesh;
            public readonly List<CombineInstance> Parts = new List<CombineInstance>();
        }

        private readonly Dictionary<Material, BuildingVisualBatch> buildingBatches = new Dictionary<Material, BuildingVisualBatch>();
        private Coroutine buildingVisualBatchCoroutine;
        private readonly List<MeshRenderer> batchedBuildingRenderers = new List<MeshRenderer>();
        private readonly List<MeshFilter> buildingVisualFilters = new List<MeshFilter>();
        private readonly BuildingTileV2Placement.TileCellContext pillarBuildingTileContext = new BuildingTileV2Placement.TileCellContext();
        private readonly Dictionary<int, BuildingTileV2Placement.FootprintSector[][]> placementFootprints =
            new Dictionary<int, BuildingTileV2Placement.FootprintSector[][]>();
        private readonly HashSet<Vector2Int> removedPillarBuildingTileCells = new HashSet<Vector2Int>();
        private bool pillarBuildingTileContextDirty = true;
        private readonly RaycastHit[] gridHitBuffer = new RaycastHit[512];
        private readonly List<PillarFace> pillarColliderFaces = new List<PillarFace>();
        private int[,] pillarNeighbors;
        private int[] gridBoundaryPartners;
        private readonly Dictionary<ulong, List<Quad>> gridEdgeOwners = new Dictionary<ulong, List<Quad>>();

        private struct PillarFace
        {
            public int QuadIndex;
            public int Band;
            public int FaceIndex;
            public Vector3 A;
            public Vector3 B;
            public Vector3 C;
            public Vector3 D;
            public bool Forward;
        }

        // Faces follow the footprint winding: bottom, top, then the four footprint edges.
        private static readonly int[][] PlacementFaceCorners =
        {
            new[] { 0, 1, 2, 3 },
            new[] { 4, 5, 6, 7 },
            new[] { 0, 1, 5, 4 },
            new[] { 1, 2, 6, 5 },
            new[] { 2, 3, 7, 6 },
            new[] { 3, 0, 4, 7 }
        };
        private static readonly int[,] PlacedCellFaceVertexIndices =
        {
            { 0, 1, 2, 3 },
            { 4, 5, 6, 7 },
            { 8, 9, 10, 11 },
            { 12, 13, 14, 15 },
            { 16, 17, 18, 19 },
            { 20, 21, 22, 23 }
        };

        private const int PillarMeshBandsPerChunk = 8;
        private const float PillarMeshChunkSize = 8f;
        private static readonly TileFace[] PillarSurfaceFaces =
        {
            TileFace.NegativeY, TileFace.PositiveY, TileFace.NegativeZ,
            TileFace.PositiveX, TileFace.PositiveZ, TileFace.NegativeX
        };

        private sealed class PillarSurfaceChunk
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public int SurfaceCellCount;
        }

        private readonly Dictionary<Vector2Int, List<int>> pillarChunkFootprints = new Dictionary<Vector2Int, List<int>>();
        private readonly Dictionary<Vector3Int, PillarSurfaceChunk> pillarSurfaceChunks = new Dictionary<Vector3Int, PillarSurfaceChunk>();
        private Vector2Int[] pillarQuadChunkFootprint;
        private BuildingTileV2Placement.SurfaceMeshBuilder pillarSurfaceBuilder;

        private struct AcuteCornerCandidate
        {
            public Quad Quad;
            public int Corner;
            public float Angle;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            var scene = SceneManager.GetActiveScene();
            var isGridScene = string.Equals(scene.name, "SampleScene", StringComparison.Ordinal) ||
                scene.path.IndexOf("Temp/__Backupscenes/", StringComparison.Ordinal) >= 0;
            if (!isGridScene || FindAnyObjectByType<PillarGridGenerator>() != null)
            {
                return;
            }

            var host = new GameObject("Boolean Townscaper Grid");
            host.AddComponent<PillarGridGenerator>();
        }

        private void Awake()
        {
            var sourceTiles = GameObject.Find("BuildingTiles");
            if (sourceTiles != null)
            {
                sourceTiles.SetActive(false);
            }

            var camera = Camera.main;
            if (camera != null && camera.GetComponent<V2OrbitCameraController>() == null)
            {
                camera.gameObject.AddComponent<V2OrbitCameraController>();
            }

            ConfigureRealtimeLighting();
            if (GetComponent<WorldCommandConsole>() == null) gameObject.AddComponent<WorldCommandConsole>();
            Generate();
        }

        private void OnDestroy()
        {
            DestroyRuntimeObject(pillarMaterial);
            DestroyRuntimeObject(pillarGridMaterial);
            DestroyRuntimeObject(pillarHighlightGridMaterial);
            DestroyRuntimeObject(activeCellOutlineMaterial);
            DestroyRuntimeObject(buildingPlacementMaterial);
            DestroyRuntimeObject(occupiedTileVisualMaterial);
            DestroyRuntimeObject(pillarMesh);
            DestroyRuntimeObject(pillarGridMesh);
            DestroyRuntimeObject(pillarHighlightGridMesh);
            DestroyRuntimeObject(activeCellOutlineMesh);
            ClearBuildingBatches();
            ClearPillarSurfaceChunks();
            meshVertexCache.Clear();
        }

        [ContextMenu("Generate Boolean Townscaper Grid")]
        public void Generate()
        {
            nodesPerRing = Mathf.Max(4, nodesPerRing);
            yLevels = Mathf.Max(3, yLevels);
            if (yMax <= yMin)
            {
                yMax = yMin + 0.1f;
            }

            // Start with roughly equilateral triangles before pairing and subdividing them.
            var worldScale = pillarWorldRadius / Mathf.Max(0.0001f, pillarRadius);
            var latticeColumns = Mathf.Clamp(Mathf.RoundToInt(2f * Mathf.PI * worldScale / (2f * cellWorldWidth)), 4, 512);
            var latticeRows = Mathf.Max(2, Mathf.RoundToInt((yMax - yMin) * worldScale / (2f * cellWorldWidth)));
            var triangleRowHeight = Mathf.PI * 2f / latticeColumns * Mathf.Sqrt(3f) * 0.5f;
            // Use an even number of intervals so the stagger matches at both tiled boundaries.
            yLevels = 2 * Mathf.Max(1, Mathf.RoundToInt((yMax - yMin) / (2f * triangleRowHeight))) + 1;
            nodesPerRing = latticeColumns;
            if (useNearRightAngleGrid) yLevels = latticeRows + 1;

            if (waterGenerator == null)
            {
                waterGenerator = GetComponent<WaterGridGenerator>();
                if (waterGenerator == null)
                {
                    waterGenerator = gameObject.AddComponent<WaterGridGenerator>();
                }
            }

            meshVertexCache.Clear();
            gridData = useNearRightAngleGrid
                ? TownscaperGridTopology.GenerateNearRightAngleQuads(latticeColumns, latticeRows, yMin, yMax, randomSeed)
                : waterGenerator.GenerateGlobalTownscaperGrid(
                    latticeColumns, yLevels, yMin, yMax, edgeDissolution, randomSeed,
                    relaxationIterations, relaxationStrength);
            ClearRuntimePlacements();
            HideActiveCellOutline();
            ClearActiveCellOutlineCache();
            hasCachedBaseWaterTileBounds = false;
            Vertices = gridData.Vertices;
            Quads = gridData.Quads;
            if (!useNearRightAngleGrid)
            {
                PartitionAfterRelaxation();
                ExtractSharedBoundaryEdges();
                RelaxAcuteWaterCorners();
                RelaxWaterQuadUniformity();
                RelaxWaterEdgeLengths();
                RelaxWaterQuadAngles();
                TownscaperGridTopology.RecalculateCentroids(gridData);
            }
            PartitionAfterRelaxation();
            ExtractSharedBoundaryEdges();
            FitPillarVerticalBandsToSurfaceCells();
            IndexIslandColumns();
            IndexGridEdges();
            IndexPlacementFootprints();
            ValidateTopologyAndSeam();
            BuildPillarMesh();
            waterGenerator.GenerateFrom(this, waterQuads);
        }

        public bool IsInPillar(Vector2 quadCentroid)
        {
            var delta = ParameterDeltaFromPillarCenter(quadCentroid);
            if (island.Terraces) return IslandCoastDistance(delta / pillarRadius, randomSeed) <= 0f;
            return delta.sqrMagnitude <= pillarRadius * pillarRadius;
        }

        /// <summary>Maps the global lattice to the horizontal water/top plane.</summary>
        public Vector3 MapWaterVertex(Vector2 parameter)
        {
            var delta = ParameterDeltaFromPillarCenter(parameter);
            var scale = pillarWorldRadius / Mathf.Max(0.0001f, pillarRadius);
            return transform.TransformPoint(new Vector3(delta.x * scale, waterHeight, delta.y * scale));
        }

        internal int FillWaterShoreSegments(Vector4[] segments, out Vector2 center, out float radius)
        {
            center = Vector2.zero;
            radius = Mathf.Max(0.001f, pillarWorldRadius);
            if (segments == null || segments.Length == 0 || seamEdges.Count == 0)
            {
                return 0;
            }

            var count = Mathf.Min(segments.Length, seamEdges.Count);
            var midpointSum = Vector2.zero;
            var radiusSum = 0f;
            for (var index = 0; index < count; index++)
            {
                var edge = seamEdges[index];
                var a = MapWaterVertex(Vertices[edge.x]);
                var b = MapWaterVertex(Vertices[edge.y]);
                var a2 = new Vector2(a.x, a.z);
                var b2 = new Vector2(b.x, b.z);
                segments[index] = new Vector4(a2.x, a2.y, b2.x, b2.y);
                var midpoint = (a2 + b2) * 0.5f;
                midpointSum += midpoint;
                radiusSum += midpoint.magnitude;
            }

            center = midpointSum / count;
            radius = Mathf.Max(0.001f, radiusSum / count);
            return count;
        }

        internal Vector3 MapWaterTileVertex(int vertexId, float anchorTheta, int tileX, int tileZ)
        {
            var basePoint = MapPlanarVertex(Vertices[vertexId], anchorTheta, waterHeight);
            return basePoint + GetWaterTileOffset(tileX, tileZ);
        }

        public Vector3 MapPillarTopVertex(Vector2 parameter)
        {
            var point = MapWaterVertex(parameter);
            return point + transform.up * (PillarTopHeight - waterHeight);
        }

        internal Vector3 MapPlanarVertex(Vector2 parameter, float anchorTheta, float worldY)
        {
            var scale = pillarWorldRadius / Mathf.Max(0.0001f, pillarRadius);
            var anchorFromCenter = TownscaperGridTopology.ShortestThetaDelta(pillarCenter.x, anchorTheta);
            var unwrappedX = anchorFromCenter + TownscaperGridTopology.ShortestThetaDelta(anchorTheta, parameter.x);
            return transform.TransformPoint(new Vector3(
                unwrappedX * scale,
                worldY,
                (parameter.y - pillarCenter.y) * scale));
        }

        private float EffectivePillarHeight => pillarHeight * pillarHeightMultiplier * islandVerticalScale;
        private float PillarOriginalCenterHeight => waterHeight + pillarHeight * 0.5f;
        private float PillarBottomHeight => island.Terraces ? waterHeight - blockLayerHeight * 4f : PillarOriginalCenterHeight - EffectivePillarHeight * 0.5f;
        private float PillarTopHeight => island.Terraces ? PillarBottomHeight + pillarVerticalBands * blockLayerHeight : PillarOriginalCenterHeight + EffectivePillarHeight * 0.5f;

        public bool TryGetQuadAtTriangle(int triangleIndex, bool pillarSurface, out Quad quad)
        {
            if (pillarSurface)
            {
                quad = null;
                return false;
            }
            var source = waterQuads;
            var quadIndex = triangleIndex / 2;
            if (quadIndex >= 0 && quadIndex < source.Count)
            {
                quad = source[quadIndex];
                return true;
            }
            quad = null;
            return false;
        }

        private void PartitionAfterRelaxation()
        {
            PillarQuads.Clear();
            waterQuads.Clear();
            for (var quadIndex = 0; quadIndex < Quads.Count; quadIndex++)
            {
                var quad = Quads[quadIndex];
                if (IsQuadCoveredByPillar(quad)) PillarQuads.Add(quad);
                else waterQuads.Add(quad);
            }
        }

        public bool IsQuadCoveredByPillar(Quad quad)
        {
            if (island.Terraces)
            {
                // Select whole cells from the existing topology. Sampling edges
                // conservatively keeps the visible coastline and collision in sync.
                if (IsInPillar(quad.Centroid)) return true;
                for (var corner = 0; corner < 4; corner++)
                {
                    var a = Vertices[quad.GetVertex(corner)];
                    var b = Vertices[quad.GetVertex((corner + 1) % 4)];
                    var delta = new Vector2(TownscaperGridTopology.ShortestThetaDelta(a.x, b.x), b.y - a.y);
                    for (var sample = 0; sample < 4; sample++)
                        if (IsInPillar(a + delta * (sample * 0.25f))) return true;
                }
                return false;
            }
            var points = new Vector2[4];
            var centerInQuadSpace = new Vector2(
                TownscaperGridTopology.ShortestThetaDelta(quad.Centroid.x, pillarCenter.x),
                pillarCenter.y - quad.Centroid.y);
            for (var corner = 0; corner < 4; corner++)
            {
                var vertex = Vertices[quad.GetVertex(corner)];
                points[corner] = new Vector2(
                    TownscaperGridTopology.ShortestThetaDelta(quad.Centroid.x, vertex.x),
                    vertex.y - quad.Centroid.y);
                if ((points[corner] - centerInQuadSpace).sqrMagnitude <= pillarRadius * pillarRadius) return true;
            }

            if (PointInsidePolygon(centerInQuadSpace, points)) return true;
            for (var edge = 0; edge < 4; edge++)
            {
                if (DistanceToSegment(centerInQuadSpace, points[edge], points[(edge + 1) % 4]) <= pillarRadius)
                {
                    return true;
                }
            }
            return false;
        }

        private void ExtractSharedBoundaryEdges()
        {
            seamVertexIds.Clear();
            seamEdges.Clear();
            seamOutwardNormals.Clear();
            var edgeFlags = new Dictionary<ulong, int>();
            var edgeVertices = new Dictionary<ulong, Vector2Int>();
            var pillarOwners = new Dictionary<ulong, Quad>();
            AccumulateEdgeFlags(PillarQuads, 1, edgeFlags, edgeVertices, pillarOwners);
            AccumulateEdgeFlags(waterQuads, 2, edgeFlags, edgeVertices, null);

            foreach (var pair in edgeFlags)
            {
                if (pair.Value != 3) continue;
                var edge = edgeVertices[pair.Key];
                seamEdges.Add(edge);
                var owner = pillarOwners[pair.Key];
                seamOutwardNormals.Add(CalculateBoundaryOutwardNormal(edge, owner));
                seamVertexIds.Add(edge.x);
                seamVertexIds.Add(edge.y);
            }
        }

        private void RelaxWaterEdgeLengths()
        {
            if (waterEdgeLengthRelaxationIterations <= 0 || waterQuads.Count == 0 || Vertices.Count == 0)
            {
                return;
            }

            waterMinimumEdgeRatio = Mathf.Clamp01(waterMinimumEdgeRatio);
            if (waterMinimumEdgeRatio <= 0f)
            {
                return;
            }

            bool[] lockY;
            var movable = BuildWaterMovableVertexMask(out lockY);
            var strength = Mathf.Clamp01(waterEdgeLengthRelaxationStrength);
            var previousPenalty = CalculateWaterEdgeLengthPenalty();

            for (var iteration = 0; iteration < waterEdgeLengthRelaxationIterations; iteration++)
            {
                TownscaperGridTopology.RecalculateCentroids(gridData);
                var deltas = new Vector2[Vertices.Count];
                var counts = new int[Vertices.Count];

                for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
                {
                    var quad = waterQuads[quadIndex];
                    Vector2[] points;
                    if (!TryGetQuadParameterPoints(quad, out points))
                    {
                        continue;
                    }

                    var longest = 0f;
                    var lengths = new float[4];
                    for (var edge = 0; edge < 4; edge++)
                    {
                        lengths[edge] = Vector2.Distance(points[edge], points[(edge + 1) % 4]);
                        longest = Mathf.Max(longest, lengths[edge]);
                    }
                    if (longest <= 0.000001f)
                    {
                        continue;
                    }

                    var minimumAllowed = longest * waterMinimumEdgeRatio;
                    for (var edge = 0; edge < 4; edge++)
                    {
                        var length = lengths[edge];
                        if (length >= minimumAllowed || length <= 0.000001f)
                        {
                            continue;
                        }

                        var startCorner = edge;
                        var endCorner = (edge + 1) % 4;
                        var startVertex = quad.GetVertex(startCorner);
                        var endVertex = quad.GetVertex(endCorner);
                        var direction = (points[endCorner] - points[startCorner]) / length;
                        var correction = direction * ((minimumAllowed - length) * 0.5f);
                        if (movable[startVertex])
                        {
                            deltas[startVertex] -= correction;
                            counts[startVertex]++;
                        }
                        if (movable[endVertex])
                        {
                            deltas[endVertex] += correction;
                            counts[endVertex]++;
                        }
                    }
                }

                var originalVertices = Vertices.ToArray();
                var accepted = false;
                var candidateStrength = strength;
                while (candidateStrength >= 0.01f)
                {
                    var changed = false;
                    for (var vertex = 0; vertex < Vertices.Count; vertex++)
                    {
                        if (counts[vertex] == 0)
                        {
                            continue;
                        }

                        var current = originalVertices[vertex];
                        var delta = deltas[vertex] / counts[vertex] * candidateStrength;
                        var next = new Vector2(
                            TownscaperGridTopology.WrapTheta(current.x + delta.x),
                            Mathf.Clamp(current.y + delta.y, yMin, yMax));
                        if (lockY[vertex])
                        {
                            next.y = current.y;
                        }
                        if ((next - current).sqrMagnitude > 0.0000001f)
                        {
                            changed = true;
                        }
                        Vertices[vertex] = next;
                    }

                    StitchWaterVerticalBoundary();
                    TownscaperGridTopology.RecalculateCentroids(gridData);
                    var candidatePenalty = CalculateWaterEdgeLengthPenalty();
                    if (changed && candidatePenalty <= previousPenalty)
                    {
                        previousPenalty = candidatePenalty;
                        accepted = true;
                        break;
                    }

                    for (var vertex = 0; vertex < Vertices.Count; vertex++)
                    {
                        Vertices[vertex] = originalVertices[vertex];
                    }
                    TownscaperGridTopology.RecalculateCentroids(gridData);
                    candidateStrength *= 0.5f;
                }

                if (!accepted)
                {
                    break;
                }
            }
        }

        private float CalculateWaterEdgeLengthPenalty()
        {
            var penalty = 0f;
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                Vector2[] points;
                if (!TryGetQuadParameterPoints(waterQuads[quadIndex], out points))
                {
                    penalty += 100000f;
                    continue;
                }

                var shortest = float.MaxValue;
                var longest = 0f;
                for (var edge = 0; edge < 4; edge++)
                {
                    var length = Vector2.Distance(points[edge], points[(edge + 1) % 4]);
                    shortest = Mathf.Min(shortest, length);
                    longest = Mathf.Max(longest, length);
                }

                if (longest <= 0.000001f)
                {
                    penalty += 100000f;
                    continue;
                }

                var ratio = shortest / longest;
                if (ratio < waterMinimumEdgeRatio)
                {
                    var deficit = waterMinimumEdgeRatio - ratio;
                    penalty += deficit * deficit;
                }
            }
            return penalty;
        }

        private void RelaxWaterQuadUniformity()
        {
            if (waterUniformRelaxationIterations <= 0 || waterQuads.Count == 0 || Vertices.Count == 0)
            {
                return;
            }

            bool[] lockY;
            var movable = BuildWaterMovableVertexMask(out lockY);
            var strength = Mathf.Clamp01(waterUniformRelaxationStrength);
            var irregularity = Mathf.Clamp(waterUniformIrregularity, 0.01f, 0.35f);
            var targetEdgeLength = CalculateMedianWaterEdgeLength();
            var medianArea = CalculateMedianWaterArea();
            if (targetEdgeLength <= 0.000001f)
            {
                return;
            }

            for (var iteration = 0; iteration < waterUniformRelaxationIterations; iteration++)
            {
                TownscaperGridTopology.RecalculateCentroids(gridData);
                var targets = new Vector2[Vertices.Count];
                var counts = new int[Vertices.Count];

                for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
                {
                    var quad = waterQuads[quadIndex];
                    Vector2[] points;
                    if (!TryGetQuadParameterPoints(quad, out points))
                    {
                        continue;
                    }
                    if (!WaterQuadNeedsUniformRelaxation(points, targetEdgeLength, medianArea))
                    {
                        continue;
                    }

                    Vector2[] rectified;
                    if (!TryGetOrganicRelaxedQuadTargets(points, targetEdgeLength, medianArea, irregularity, quad.Id, out rectified))
                    {
                        continue;
                    }

                    for (var corner = 0; corner < 4; corner++)
                    {
                        var vertex = quad.GetVertex(corner);
                        if (!movable[vertex])
                        {
                            continue;
                        }

                        var current = Vertices[vertex];
                        targets[vertex] += new Vector2(
                            current.x + TownscaperGridTopology.ShortestThetaDelta(current.x, rectified[corner].x),
                            rectified[corner].y);
                        counts[vertex]++;
                    }
                }

                var originalVertices = Vertices.ToArray();
                var originalPenalty = CalculateWaterUniformityPenalty(targetEdgeLength, medianArea);
                var accepted = false;
                var candidateStrength = strength;
                while (candidateStrength >= 0.015f)
                {
                    var changed = false;
                    for (var vertex = 0; vertex < Vertices.Count; vertex++)
                    {
                        if (counts[vertex] == 0)
                        {
                            continue;
                        }

                        var current = originalVertices[vertex];
                        var target = targets[vertex] / counts[vertex];
                        var next = new Vector2(
                            TownscaperGridTopology.WrapTheta(current.x + TownscaperGridTopology.ShortestThetaDelta(current.x, target.x) * candidateStrength),
                            Mathf.Lerp(current.y, Mathf.Clamp(target.y, yMin, yMax), candidateStrength));
                        if (lockY[vertex])
                        {
                            next.y = current.y;
                        }
                        if ((next - current).sqrMagnitude > 0.0000001f)
                        {
                            changed = true;
                        }
                        Vertices[vertex] = next;
                    }

                    StitchWaterVerticalBoundary();
                    TownscaperGridTopology.RecalculateCentroids(gridData);
                    if (changed && CalculateWaterUniformityPenalty(targetEdgeLength, medianArea) <= originalPenalty + 0.0001f)
                    {
                        accepted = true;
                        break;
                    }

                    for (var vertex = 0; vertex < Vertices.Count; vertex++)
                    {
                        Vertices[vertex] = originalVertices[vertex];
                    }
                    TownscaperGridTopology.RecalculateCentroids(gridData);
                    candidateStrength *= 0.5f;
                }

                if (!accepted)
                {
                    break;
                }
            }

            StitchWaterVerticalBoundary();
            TownscaperGridTopology.RecalculateCentroids(gridData);
        }

        private float CalculateMedianWaterEdgeLength()
        {
            var lengths = new List<float>(waterQuads.Count * 4);
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                Vector2[] points;
                if (!TryGetQuadParameterPoints(waterQuads[quadIndex], out points))
                {
                    continue;
                }

                for (var edge = 0; edge < 4; edge++)
                {
                    var length = Vector2.Distance(points[edge], points[(edge + 1) % 4]);
                    if (length > 0.000001f)
                    {
                        lengths.Add(length);
                    }
                }
            }

            if (lengths.Count == 0)
            {
                return 0f;
            }
            lengths.Sort();
            return lengths[lengths.Count / 2];
        }

        private float CalculateMedianWaterArea()
        {
            var areas = new List<float>(waterQuads.Count);
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                Vector2[] points;
                if (!TryGetQuadParameterPoints(waterQuads[quadIndex], out points))
                {
                    continue;
                }

                var area = Mathf.Abs(SignedPolygonArea(points));
                if (area > 0.000001f)
                {
                    areas.Add(area);
                }
            }

            if (areas.Count == 0)
            {
                return 0f;
            }
            areas.Sort();
            return areas[areas.Count / 2];
        }

        private bool WaterQuadNeedsUniformRelaxation(Vector2[] points, float targetEdgeLength, float medianArea)
        {
            var shortest = float.MaxValue;
            var longest = 0f;
            for (var edge = 0; edge < 4; edge++)
            {
                var length = Vector2.Distance(points[edge], points[(edge + 1) % 4]);
                shortest = Mathf.Min(shortest, length);
                longest = Mathf.Max(longest, length);
            }
            if (longest <= 0.000001f)
            {
                return true;
            }

            var area = Mathf.Abs(SignedPolygonArea(points));
            var areaRatio = medianArea > 0.000001f
                ? Mathf.Max(area / medianArea, medianArea / Mathf.Max(0.000001f, area))
                : 1f;
            return shortest / longest < waterUniformMinimumEdgeRatio ||
                   areaRatio > waterUniformMaximumAreaRatio ||
                   longest > targetEdgeLength * 1.85f ||
                   shortest < targetEdgeLength * 0.42f;
        }

        private float CalculateWaterUniformityPenalty(float targetEdgeLength, float medianArea)
        {
            var penalty = 0f;
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                Vector2[] points;
                if (!TryGetQuadParameterPoints(waterQuads[quadIndex], out points))
                {
                    penalty += 100000f;
                    continue;
                }

                var area = Mathf.Abs(SignedPolygonArea(points));
                if (area <= 0.000001f)
                {
                    penalty += 100000f;
                    continue;
                }

                if (!WaterQuadNeedsUniformRelaxation(points, targetEdgeLength, medianArea))
                {
                    continue;
                }

                var shortest = float.MaxValue;
                var longest = 0f;
                for (var edge = 0; edge < 4; edge++)
                {
                    var length = Vector2.Distance(points[edge], points[(edge + 1) % 4]);
                    shortest = Mathf.Min(shortest, length);
                    longest = Mathf.Max(longest, length);
                }
                if (longest > 0.000001f)
                {
                    var edgeRatioDeficit = Mathf.Max(0f, waterUniformMinimumEdgeRatio - shortest / longest);
                    penalty += edgeRatioDeficit * edgeRatioDeficit * 4f;
                }

                if (medianArea > 0.000001f)
                {
                    var areaRatio = Mathf.Max(area / medianArea, medianArea / Mathf.Max(0.000001f, area));
                    var areaExcess = Mathf.Max(0f, areaRatio - waterUniformMaximumAreaRatio);
                    penalty += areaExcess * areaExcess;
                }
            }
            return penalty;
        }

        private static bool TryGetOrganicRelaxedQuadTargets(
            Vector2[] points,
            float targetEdgeLength,
            float medianArea,
            float irregularity,
            int seed,
            out Vector2[] targets)
        {
            targets = new Vector2[4];
            var center = (points[0] + points[1] + points[2] + points[3]) * 0.25f;
            var axisU = (points[1] - points[0]) + (points[2] - points[3]);
            var axisV = (points[3] - points[0]) + (points[2] - points[1]);
            if (axisU.sqrMagnitude < 0.000001f) axisU = points[2] - points[0];
            if (axisV.sqrMagnitude < 0.000001f) axisV = points[3] - points[1];
            if (axisU.sqrMagnitude < 0.000001f || axisV.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            axisU.Normalize();
            axisV -= axisU * Vector2.Dot(axisV, axisU);
            if (axisV.sqrMagnitude < 0.000001f) axisV = new Vector2(-axisU.y, axisU.x);
            else axisV.Normalize();

            var area = Mathf.Abs(SignedPolygonArea(points));
            var localLength = Mathf.Sqrt(Mathf.Max(0.000001f, area));
            var areaLength = medianArea > 0.000001f ? Mathf.Sqrt(medianArea) : targetEdgeLength;
            var relaxedLength = Mathf.Lerp(localLength, Mathf.Lerp(targetEdgeLength, areaLength, 0.5f), 0.38f);
            var widthJitter = 1f + StableSignedNoise(seed, 17) * irregularity;
            var heightJitter = 1f + StableSignedNoise(seed, 41) * irregularity;
            var skew = StableSignedNoise(seed, 73) * irregularity * 0.7f;
            var lean = StableSignedNoise(seed, 109) * irregularity * 0.34f;
            var halfU = axisU * (relaxedLength * widthJitter * 0.5f);
            var halfV = axisV * (relaxedLength * heightJitter * 0.5f);
            var skewVector = axisU * (relaxedLength * skew);
            var leanVector = axisV * (relaxedLength * lean);

            targets[0] = Vector2.Lerp(points[0], center - halfU - halfV - skewVector - leanVector, 0.58f);
            targets[1] = Vector2.Lerp(points[1], center + halfU - halfV + skewVector - leanVector, 0.58f);
            targets[2] = Vector2.Lerp(points[2], center + halfU + halfV + skewVector + leanVector, 0.58f);
            targets[3] = Vector2.Lerp(points[3], center - halfU + halfV - skewVector + leanVector, 0.58f);
            return true;
        }

        private static float StableSignedNoise(int seed, int salt)
        {
            unchecked
            {
                var value = (uint)(seed * 73856093 ^ salt * 19349663);
                value ^= value >> 13;
                value *= 1274126177u;
                value ^= value >> 16;
                return value / (float)uint.MaxValue * 2f - 1f;
            }
        }

        private void FitPillarVerticalBandsToSurfaceCells()
        {
            // Keep a consistent block proportion when the island footprint changes.
            blockLayerHeight = cellWorldWidth / Mathf.Max(1f, blockWidthToHeight);
            var span = island.Terraces
                ? island.Normalized().Relief * islandVerticalScale + blockLayerHeight * 8f
                : EffectivePillarHeight;
            pillarVerticalBands = Mathf.Clamp(Mathf.CeilToInt(span / blockLayerHeight), 1, 2048);
        }

        private float CalculateMedianPillarSideEdgeLength()
        {
            if (seamEdges.Count == 0)
            {
                return 0f;
            }

            var lengths = new List<float>(seamEdges.Count);
            for (var edgeIndex = 0; edgeIndex < seamEdges.Count; edgeIndex++)
            {
                var edge = seamEdges[edgeIndex];
                var length = Vector3.Distance(MapWaterVertex(Vertices[edge.x]), MapWaterVertex(Vertices[edge.y]));
                if (length > 0.0001f)
                {
                    lengths.Add(length);
                }
            }
            if (lengths.Count == 0)
            {
                return 0f;
            }

            lengths.Sort();
            return lengths[lengths.Count / 2];
        }

        private void RelaxAcuteWaterCorners()
        {
            RelaxAcuteCorners(Quads, false);
        }

        private void RelaxAcuteCorners(List<Quad> candidateQuads, bool prioritizeCandidateQuads)
        {
            if (acuteCornerRelaxationIterations <= 0 || candidateQuads.Count == 0 || Vertices.Count == 0)
            {
                return;
            }

            var minimumAngle = Mathf.Clamp(acuteCornerMinimumAngle, 30f, 89f);
            var strength = Mathf.Clamp01(acuteCornerRelaxationStrength);
            var maximumStepRatio = Mathf.Clamp(acuteCornerMaximumStepRatio, 0.01f, 0.35f);
            bool[] lockY;
            BuildWaterMovableVertexMask(out lockY);
            var incidentQuads = BuildIncidentQuadMap();
            var boundaryPartners = BuildVerticalBoundaryPartnerMap();
            var candidateSet = prioritizeCandidateQuads ? new HashSet<Quad>(candidateQuads) : null;
            for (var iteration = 0; iteration < acuteCornerRelaxationIterations; iteration++)
            {
                TownscaperGridTopology.RecalculateCentroids(gridData);
                var candidates = new List<AcuteCornerCandidate>();
                for (var quadIndex = 0; quadIndex < candidateQuads.Count; quadIndex++)
                {
                    var quad = candidateQuads[quadIndex];
                    Vector2[] points;
                    if (!TryGetQuadParameterPoints(quad, out points))
                    {
                        continue;
                    }
                    for (var corner = 0; corner < 4; corner++)
                    {
                        var angle = CalculateCornerAngle(points, corner);
                        if (angle < minimumAngle)
                        {
                            candidates.Add(new AcuteCornerCandidate { Quad = quad, Corner = corner, Angle = angle });
                        }
                    }
                }
                candidates.Sort((left, right) => left.Angle.CompareTo(right.Angle));

                var movedVertices = new HashSet<int>();
                var acceptedMoves = 0;
                for (var candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
                {
                    var candidate = candidates[candidateIndex];
                    Vector2[] points;
                    if (!TryGetQuadParameterPoints(candidate.Quad, out points))
                    {
                        continue;
                    }
                    var currentAngle = CalculateCornerAngle(points, candidate.Corner);
                    if (currentAngle >= minimumAngle)
                    {
                        continue;
                    }

                    Vector2[] targets;
                    if (!TryGetRectifiedQuadTargets(points, out targets))
                    {
                        continue;
                    }
                    for (var relaxationOrder = 0; relaxationOrder < 4; relaxationOrder++)
                    {
                        var relaxationCorner = relaxationOrder == 0
                            ? candidate.Corner
                            : relaxationOrder == 1
                                ? (candidate.Corner + 3) % 4
                                : relaxationOrder == 2
                                    ? (candidate.Corner + 1) % 4
                                    : (candidate.Corner + 2) % 4;
                        var vertex = candidate.Quad.GetVertex(relaxationCorner);
                        if (movedVertices.Contains(vertex))
                        {
                            continue;
                        }

                        var currentPoint = points[relaxationCorner];
                        var previousPoint = points[(relaxationCorner + 3) % 4];
                        var nextPoint = points[(relaxationCorner + 1) % 4];
                        var correction = targets[relaxationCorner] - currentPoint;
                        var shortestAdjacentEdge = Mathf.Min(
                            Vector2.Distance(currentPoint, previousPoint),
                            Vector2.Distance(currentPoint, nextPoint));
                        var maximumStep = shortestAdjacentEdge * maximumStepRatio;
                        if (correction.magnitude > maximumStep)
                        {
                            correction = correction.normalized * maximumStep;
                        }
                        correction *= Mathf.Clamp01((minimumAngle - currentAngle) / minimumAngle + 0.35f);
                        if (correction.sqrMagnitude < 0.0000001f)
                        {
                            continue;
                        }

                        var boundaryPartner = lockY[vertex] ? boundaryPartners[vertex] : -1;
                        if (lockY[vertex]) correction.y = 0f;
                        var affectedIncident = boundaryPartner >= 0
                            ? CombineIncidentQuads(incidentQuads[vertex], incidentQuads[boundaryPartner])
                            : incidentQuads[vertex];
                        var qualityIncident = prioritizeCandidateQuads
                            ? FilterIncidentQuads(affectedIncident, candidateSet)
                            : affectedIncident;
                        if (TryAcceptIncidentVertexMove(
                                vertex,
                                boundaryPartner,
                                correction,
                                strength,
                                minimumAngle,
                                qualityIncident,
                                affectedIncident,
                                prioritizeCandidateQuads))
                        {
                            movedVertices.Add(vertex);
                            if (boundaryPartner >= 0) movedVertices.Add(boundaryPartner);
                            acceptedMoves++;
                            break;
                        }
                    }
                }

                if (acceptedMoves == 0)
                {
                    break;
                }
            }
            StitchWaterVerticalBoundary();
            TownscaperGridTopology.RecalculateCentroids(gridData);
        }

        private bool TryAcceptIncidentVertexMove(
            int vertex,
            int boundaryPartner,
            Vector2 correction,
            float strength,
            float minimumAngle,
            List<Quad> qualityIncident,
            List<Quad> affectedIncident,
            bool focusedPass)
        {
            int beforeCount;
            float beforePenalty;
            float beforeMinimum;
            float beforeMinimumEdgeRatio;
            float beforeMaximumAngle;
            bool beforeValid;
            EvaluateIncidentCornerQuality(
                qualityIncident, minimumAngle,
                out beforeCount, out beforePenalty, out beforeMinimum,
                out beforeMinimumEdgeRatio, out beforeMaximumAngle, out beforeValid);
            if (!beforeValid)
            {
                return false;
            }

            var original = Vertices[vertex];
            var originalPartner = boundaryPartner >= 0 ? Vertices[boundaryPartner] : Vector2.zero;
            var candidateStrength = strength;
            while (candidateStrength >= 0.02f)
            {
                Vertices[vertex] = new Vector2(
                    TownscaperGridTopology.WrapTheta(original.x + correction.x * candidateStrength),
                    Mathf.Clamp(original.y + correction.y * candidateStrength, yMin, yMax));
                if (boundaryPartner >= 0)
                {
                    Vertices[boundaryPartner] = new Vector2(
                        TownscaperGridTopology.WrapTheta(originalPartner.x + correction.x * candidateStrength),
                        originalPartner.y);
                }

                int afterCount;
                float afterPenalty;
                float afterMinimum;
                float afterMinimumEdgeRatio;
                float afterMaximumAngle;
                bool afterValid;
                EvaluateIncidentCornerQuality(
                    qualityIncident, minimumAngle,
                    out afterCount, out afterPenalty, out afterMinimum,
                    out afterMinimumEdgeRatio, out afterMaximumAngle, out afterValid);
                int ignoredCount;
                float ignoredPenalty;
                float affectedMinimum;
                float affectedMinimumEdgeRatio;
                float affectedMaximumAngle;
                bool affectedValid;
                EvaluateIncidentCornerQuality(
                    affectedIncident, minimumAngle,
                    out ignoredCount, out ignoredPenalty, out affectedMinimum,
                    out affectedMinimumEdgeRatio, out affectedMaximumAngle, out affectedValid);
                var improvesQuality = afterCount < beforeCount ||
                                      afterCount == beforeCount && afterPenalty < beforePenalty - 0.0001f;
                var preservesEdgeQuality = affectedMinimumEdgeRatio >= 0.29f;
                var preservesMaximumAngle = affectedMaximumAngle <= Mathf.Max(beforeMaximumAngle, 145f) + 0.1f;
                var preservesMinimumAngle = focusedPass
                    ? affectedMinimum >= 40f
                    : afterMinimum >= beforeMinimum - 0.05f;
                if (afterValid && affectedValid && improvesQuality && preservesMinimumAngle &&
                    preservesEdgeQuality && preservesMaximumAngle)
                {
                    return true;
                }

                Vertices[vertex] = original;
                if (boundaryPartner >= 0) Vertices[boundaryPartner] = originalPartner;
                candidateStrength *= 0.5f;
            }
            Vertices[vertex] = original;
            if (boundaryPartner >= 0) Vertices[boundaryPartner] = originalPartner;
            return false;
        }

        private int[] BuildVerticalBoundaryPartnerMap()
        {
            var partners = new int[Vertices.Count];
            for (var vertex = 0; vertex < partners.Length; vertex++) partners[vertex] = -1;
            var bottom = new List<int>();
            var top = new List<int>();
            var tolerance = Mathf.Max(0.0001f, (yMax - yMin) * 0.0005f);
            for (var vertex = 0; vertex < Vertices.Count; vertex++)
            {
                if (Mathf.Abs(Vertices[vertex].y - yMin) <= tolerance) bottom.Add(vertex);
                else if (Mathf.Abs(Vertices[vertex].y - yMax) <= tolerance) top.Add(vertex);
            }
            bottom.Sort((left, right) => Vertices[left].x.CompareTo(Vertices[right].x));
            top.Sort((left, right) => Vertices[left].x.CompareTo(Vertices[right].x));
            var count = Mathf.Min(bottom.Count, top.Count);
            for (var index = 0; index < count; index++)
            {
                partners[bottom[index]] = top[index];
                partners[top[index]] = bottom[index];
            }
            return partners;
        }

        private static List<Quad> CombineIncidentQuads(List<Quad> first, List<Quad> second)
        {
            var combined = new List<Quad>(first.Count + second.Count);
            for (var index = 0; index < first.Count; index++) combined.Add(first[index]);
            for (var index = 0; index < second.Count; index++)
            {
                if (!combined.Contains(second[index])) combined.Add(second[index]);
            }
            return combined;
        }

        private static List<Quad> FilterIncidentQuads(List<Quad> incident, HashSet<Quad> allowed)
        {
            var filtered = new List<Quad>(incident.Count);
            for (var index = 0; index < incident.Count; index++)
            {
                if (allowed.Contains(incident[index])) filtered.Add(incident[index]);
            }
            return filtered;
        }

        private List<Quad>[] BuildIncidentQuadMap()
        {
            var incident = new List<Quad>[Vertices.Count];
            for (var vertex = 0; vertex < incident.Length; vertex++) incident[vertex] = new List<Quad>(6);
            for (var quadIndex = 0; quadIndex < Quads.Count; quadIndex++)
            {
                var quad = Quads[quadIndex];
                for (var corner = 0; corner < 4; corner++)
                {
                    var vertex = quad.GetVertex(corner);
                    if (!incident[vertex].Contains(quad)) incident[vertex].Add(quad);
                }
            }
            return incident;
        }

        private void EvaluateIncidentCornerQuality(
            List<Quad> incident,
            float minimumAngle,
            out int acuteCount,
            out float acutePenalty,
            out float minimumIncidentAngle,
            out float minimumIncidentEdgeRatio,
            out float maximumIncidentAngle,
            out bool valid)
        {
            acuteCount = 0;
            acutePenalty = 0f;
            minimumIncidentAngle = 180f;
            minimumIncidentEdgeRatio = 1f;
            maximumIncidentAngle = 0f;
            valid = true;
            for (var quadIndex = 0; quadIndex < incident.Count; quadIndex++)
            {
                Vector2[] points;
                if (!TryGetQuadParameterPoints(incident[quadIndex], out points) || Mathf.Abs(SignedPolygonArea(points)) < 0.0001f)
                {
                    valid = false;
                    return;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    var angle = CalculateCornerAngle(points, corner);
                    minimumIncidentAngle = Mathf.Min(minimumIncidentAngle, angle);
                    maximumIncidentAngle = Mathf.Max(maximumIncidentAngle, angle);
                    if (angle < minimumAngle)
                    {
                        var deficit = minimumAngle - angle;
                        acuteCount++;
                        acutePenalty += deficit * deficit;
                    }
                }

                var shortestEdge = float.MaxValue;
                var longestEdge = 0f;
                for (var edge = 0; edge < 4; edge++)
                {
                    var length = Vector2.Distance(points[edge], points[(edge + 1) % 4]);
                    shortestEdge = Mathf.Min(shortestEdge, length);
                    longestEdge = Mathf.Max(longestEdge, length);
                }
                if (longestEdge <= 0.000001f)
                {
                    valid = false;
                    return;
                }
                minimumIncidentEdgeRatio = Mathf.Min(minimumIncidentEdgeRatio, shortestEdge / longestEdge);
            }
        }

        private Dictionary<int, List<int>> BuildSeamNeighborMap()
        {
            var neighbors = new Dictionary<int, List<int>>();
            for (var edgeIndex = 0; edgeIndex < seamEdges.Count; edgeIndex++)
            {
                var edge = seamEdges[edgeIndex];
                AddSeamNeighbor(neighbors, edge.x, edge.y);
                AddSeamNeighbor(neighbors, edge.y, edge.x);
            }
            return neighbors;
        }

        private static void AddSeamNeighbor(Dictionary<int, List<int>> neighbors, int vertex, int neighbor)
        {
            List<int> values;
            if (!neighbors.TryGetValue(vertex, out values))
            {
                values = new List<int>(2);
                neighbors.Add(vertex, values);
            }
            if (!values.Contains(neighbor)) values.Add(neighbor);
        }

        private float CalculateAcuteSeamBoundaryPenalty(Dictionary<int, List<int>> seamNeighbors, float minimumAngle)
        {
            var penalty = 0f;
            foreach (var pair in seamNeighbors)
            {
                float angle;
                if (!TryCalculateSeamBoundaryAngle(pair.Key, pair.Value, out angle))
                {
                    continue;
                }
                if (angle < minimumAngle)
                {
                    var deficit = minimumAngle - angle;
                    penalty += deficit * deficit;
                }
            }
            return penalty;
        }

        private bool TryCalculateSeamBoundaryAngle(int vertex, List<int> neighbors, out float angle)
        {
            angle = 180f;
            if (neighbors == null || neighbors.Count != 2)
            {
                return false;
            }
            var current = Vertices[vertex];
            var first = Vertices[neighbors[0]];
            var second = Vertices[neighbors[1]];
            var firstDirection = new Vector2(
                TownscaperGridTopology.ShortestThetaDelta(current.x, first.x),
                first.y - current.y);
            var secondDirection = new Vector2(
                TownscaperGridTopology.ShortestThetaDelta(current.x, second.x),
                second.y - current.y);
            if (firstDirection.sqrMagnitude < 0.000001f || secondDirection.sqrMagnitude < 0.000001f)
            {
                return false;
            }
            angle = Vector2.Angle(firstDirection, secondDirection);
            return true;
        }

        private void RelaxWaterQuadAngles()
        {
            if (waterAngleRelaxationIterations <= 0 || waterQuads.Count == 0 || Vertices.Count == 0)
            {
                return;
            }

            waterMinimumCornerAngle = Mathf.Clamp(waterMinimumCornerAngle, 1f, 89f);
            waterMaximumCornerAngle = Mathf.Clamp(waterMaximumCornerAngle, 91f, 179f);
            if (waterMinimumCornerAngle >= waterMaximumCornerAngle)
            {
                waterMinimumCornerAngle = 75f;
                waterMaximumCornerAngle = 105f;
            }

            bool[] lockY;
            var movable = BuildWaterMovableVertexMask(out lockY);
            var strength = Mathf.Clamp01(waterAngleRelaxationStrength);
            var previousPenalty = CalculateWaterAnglePenalty();
            for (var iteration = 0; iteration < waterAngleRelaxationIterations; iteration++)
            {
                TownscaperGridTopology.RecalculateCentroids(gridData);
                var sums = new Vector2[Vertices.Count];
                var counts = new int[Vertices.Count];
                for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
                {
                    var quad = waterQuads[quadIndex];
                    Vector2[] points;
                    if (!TryGetQuadParameterPoints(quad, out points) || QuadAnglesAreWithinWaterRange(points))
                    {
                        continue;
                    }

                    Vector2[] targets;
                    if (!TryGetRectifiedQuadTargets(points, out targets))
                    {
                        continue;
                    }

                    for (var corner = 0; corner < 4; corner++)
                    {
                        var vertex = quad.GetVertex(corner);
                        if (!movable[vertex])
                        {
                            continue;
                        }

                        var current = Vertices[vertex];
                        var target = new Vector2(
                            current.x + TownscaperGridTopology.ShortestThetaDelta(current.x, targets[corner].x),
                            targets[corner].y);
                        sums[vertex] += target;
                        counts[vertex]++;
                    }
                }

                var originalVertices = Vertices.ToArray();
                var accepted = false;
                var candidateStrength = strength;
                while (candidateStrength >= 0.015f)
                {
                    var changed = false;
                    for (var vertex = 0; vertex < Vertices.Count; vertex++)
                    {
                        if (counts[vertex] == 0)
                        {
                            continue;
                        }

                        var current = originalVertices[vertex];
                        var target = sums[vertex] / counts[vertex];
                        var next = new Vector2(
                            TownscaperGridTopology.WrapTheta(current.x + TownscaperGridTopology.ShortestThetaDelta(current.x, target.x) * candidateStrength),
                            Mathf.Lerp(current.y, Mathf.Clamp(target.y, yMin, yMax), candidateStrength));
                        if (lockY[vertex])
                        {
                            next.y = current.y;
                        }
                        if ((next - current).sqrMagnitude > 0.0000001f)
                        {
                            changed = true;
                        }
                        Vertices[vertex] = next;
                    }

                    StitchWaterVerticalBoundary();
                    TownscaperGridTopology.RecalculateCentroids(gridData);
                    var candidatePenalty = CalculateWaterAnglePenalty();
                    if (changed && candidatePenalty <= previousPenalty)
                    {
                        previousPenalty = candidatePenalty;
                        accepted = true;
                        break;
                    }

                    for (var vertex = 0; vertex < Vertices.Count; vertex++)
                    {
                        Vertices[vertex] = originalVertices[vertex];
                    }
                    TownscaperGridTopology.RecalculateCentroids(gridData);
                    candidateStrength *= 0.5f;
                }

                if (!accepted)
                {
                    break;
                }
            }
        }

        private bool[] BuildWaterMovableVertexMask(out bool[] lockY)
        {
            var movable = new bool[Vertices.Count];
            lockY = new bool[Vertices.Count];
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                var quad = waterQuads[quadIndex];
                for (var corner = 0; corner < 4; corner++)
                {
                    movable[quad.GetVertex(corner)] = true;
                }
            }

            for (var quadIndex = 0; quadIndex < PillarQuads.Count; quadIndex++)
            {
                var quad = PillarQuads[quadIndex];
                for (var corner = 0; corner < 4; corner++)
                {
                    var vertex = quad.GetVertex(corner);
                    if (!movable[vertex])
                    {
                        movable[vertex] = false;
                    }
                }
            }

            var boundaryTolerance = Mathf.Max(0.0001f, (yMax - yMin) * 0.0005f);
            for (var vertex = 0; vertex < Vertices.Count; vertex++)
            {
                var point = Vertices[vertex];
                if (Mathf.Abs(point.y - yMin) <= boundaryTolerance ||
                    Mathf.Abs(point.y - yMax) <= boundaryTolerance)
                {
                    lockY[vertex] = true;
                }
            }

            return movable;
        }

        private void StitchWaterVerticalBoundary()
        {
            var bottom = new List<int>();
            var top = new List<int>();
            var tolerance = Mathf.Max(0.0001f, (yMax - yMin) * 0.0005f);
            for (var vertex = 0; vertex < Vertices.Count; vertex++)
            {
                var point = Vertices[vertex];
                if (Mathf.Abs(point.y - yMin) <= tolerance)
                {
                    bottom.Add(vertex);
                }
                else if (Mathf.Abs(point.y - yMax) <= tolerance)
                {
                    top.Add(vertex);
                }
            }

            bottom.Sort((left, right) => Vertices[left].x.CompareTo(Vertices[right].x));
            top.Sort((left, right) => Vertices[left].x.CompareTo(Vertices[right].x));
            var count = Mathf.Min(bottom.Count, top.Count);
            for (var index = 0; index < count; index++)
            {
                var bottomVertex = bottom[index];
                var topVertex = top[index];
                var bottomPoint = Vertices[bottomVertex];
                var topPoint = Vertices[topVertex];
                var theta = TownscaperGridTopology.WrapTheta(
                    bottomPoint.x + TownscaperGridTopology.ShortestThetaDelta(bottomPoint.x, topPoint.x) * 0.5f);
                Vertices[bottomVertex] = new Vector2(theta, yMin);
                Vertices[topVertex] = new Vector2(theta, yMax);
            }
        }

        private bool TryGetQuadParameterPoints(Quad quad, out Vector2[] points)
        {
            points = new Vector2[4];
            var center = CalculateQuadParameterCenter(quad);
            for (var corner = 0; corner < 4; corner++)
            {
                var vertex = Vertices[quad.GetVertex(corner)];
                points[corner] = new Vector2(
                    center.x + TownscaperGridTopology.ShortestThetaDelta(center.x, vertex.x),
                    vertex.y);
            }
            return SignedPolygonArea(points) > 0.000001f || SignedPolygonArea(points) < -0.000001f;
        }

        private Vector2 CalculateQuadParameterCenter(Quad quad)
        {
            var anchor = Vertices[quad.A].x;
            var theta = 0f;
            var y = 0f;
            for (var corner = 0; corner < 4; corner++)
            {
                var point = Vertices[quad.GetVertex(corner)];
                theta += anchor + TownscaperGridTopology.ShortestThetaDelta(anchor, point.x);
                y += point.y;
            }
            return new Vector2(TownscaperGridTopology.WrapTheta(theta * 0.25f), y * 0.25f);
        }

        private float CalculateWaterAnglePenalty()
        {
            var penalty = 0f;
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                Vector2[] points;
                if (!TryGetQuadParameterPoints(waterQuads[quadIndex], out points))
                {
                    penalty += 100000f;
                    continue;
                }

                var area = Mathf.Abs(SignedPolygonArea(points));
                if (area < 0.0001f)
                {
                    penalty += (0.0001f - area) * 100000f;
                }

                for (var corner = 0; corner < 4; corner++)
                {
                    var angle = CalculateCornerAngle(points, corner);
                    if (angle < waterMinimumCornerAngle)
                    {
                        var delta = waterMinimumCornerAngle - angle;
                        penalty += delta * delta;
                    }
                    else if (angle > waterMaximumCornerAngle)
                    {
                        var delta = angle - waterMaximumCornerAngle;
                        penalty += delta * delta;
                    }
                }
            }
            return penalty;
        }

        private bool QuadAnglesAreWithinWaterRange(Vector2[] points)
        {
            for (var corner = 0; corner < 4; corner++)
            {
                var angle = CalculateCornerAngle(points, corner);
                if (angle < waterMinimumCornerAngle || angle > waterMaximumCornerAngle)
                {
                    return false;
                }
            }
            return true;
        }

        private static bool TryGetRectifiedQuadTargets(Vector2[] points, out Vector2[] targets)
        {
            targets = new Vector2[4];
            var center = (points[0] + points[1] + points[2] + points[3]) * 0.25f;
            var axisU = (points[1] - points[0]) + (points[2] - points[3]);
            var axisV = (points[3] - points[0]) + (points[2] - points[1]);
            if (axisU.sqrMagnitude < 0.000001f)
            {
                axisU = points[2] - points[0];
            }
            if (axisV.sqrMagnitude < 0.000001f)
            {
                axisV = points[3] - points[1];
            }
            if (axisU.sqrMagnitude < 0.000001f || axisV.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            axisU.Normalize();
            axisV -= axisU * Vector2.Dot(axisV, axisU);
            if (axisV.sqrMagnitude < 0.000001f)
            {
                axisV = new Vector2(-axisU.y, axisU.x);
            }
            else
            {
                axisV.Normalize();
            }

            var width = (Mathf.Abs(Vector2.Dot(points[1] - points[0], axisU)) +
                         Mathf.Abs(Vector2.Dot(points[2] - points[3], axisU))) * 0.5f;
            var height = (Mathf.Abs(Vector2.Dot(points[3] - points[0], axisV)) +
                          Mathf.Abs(Vector2.Dot(points[2] - points[1], axisV))) * 0.5f;
            width = Mathf.Max(width, 0.0001f);
            height = Mathf.Max(height, 0.0001f);

            var halfU = axisU * (width * 0.5f);
            var halfV = axisV * (height * 0.5f);
            targets[0] = center - halfU - halfV;
            targets[1] = center + halfU - halfV;
            targets[2] = center + halfU + halfV;
            targets[3] = center - halfU + halfV;
            return true;
        }

        private static float CalculateCornerAngle(Vector2[] points, int corner)
        {
            var previous = points[(corner + 3) % 4] - points[corner];
            var next = points[(corner + 1) % 4] - points[corner];
            if (previous.sqrMagnitude < 0.000001f || next.sqrMagnitude < 0.000001f)
            {
                return 0f;
            }
            return Vector2.Angle(previous, next);
        }

        private static float SignedPolygonArea(Vector2[] points)
        {
            var area = 0f;
            for (var index = 0; index < points.Length; index++)
            {
                var next = (index + 1) % points.Length;
                area += points[index].x * points[next].y - points[next].x * points[index].y;
            }
            return area * 0.5f;
        }

        private static void AccumulateEdgeFlags(
            List<Quad> quads,
            int flag,
            Dictionary<ulong, int> edgeFlags,
            Dictionary<ulong, Vector2Int> edgeVertices,
            Dictionary<ulong, Quad> owners)
        {
            for (var quadIndex = 0; quadIndex < quads.Count; quadIndex++)
            {
                var quad = quads[quadIndex];
                for (var edgeIndex = 0; edgeIndex < 4; edgeIndex++)
                {
                    var a = quad.GetVertex(edgeIndex);
                    var b = quad.GetVertex((edgeIndex + 1) % 4);
                    var min = Mathf.Min(a, b);
                    var max = Mathf.Max(a, b);
                    var key = ((ulong)(uint)min << 32) | (uint)max;
                    int current;
                    edgeFlags.TryGetValue(key, out current);
                    edgeFlags[key] = current | flag;
                    if (!edgeVertices.ContainsKey(key)) edgeVertices.Add(key, new Vector2Int(a, b));
                    if (owners != null && !owners.ContainsKey(key)) owners.Add(key, quad);
                }
            }
        }

        private Vector3 CalculateBoundaryOutwardNormal(Vector2Int edge, Quad pillarOwner)
        {
            var a = MapPlanarVertex(Vertices[edge.x], pillarOwner.Centroid.x, waterHeight);
            var b = MapPlanarVertex(Vertices[edge.y], pillarOwner.Centroid.x, waterHeight);
            var ownerCenter = Vector3.zero;
            for (var corner = 0; corner < 4; corner++)
            {
                ownerCenter += MapPlanarVertex(
                    Vertices[pillarOwner.GetVertex(corner)],
                    pillarOwner.Centroid.x,
                    waterHeight);
            }
            ownerCenter *= 0.25f;

            var edgeDirection = b - a;
            edgeDirection -= transform.up * Vector3.Dot(edgeDirection, transform.up);
            var candidate = Vector3.Cross(transform.up, edgeDirection).normalized;
            var fromOwnerToEdge = (a + b) * 0.5f - ownerCenter;
            if (Vector3.Dot(candidate, fromOwnerToEdge) < 0f) candidate = -candidate;
            return candidate;
        }

        private static bool PointInsidePolygon(Vector2 point, Vector2[] polygon)
        {
            var inside = false;
            for (var i = 0; i < polygon.Length; i++)
            {
                var j = (i + polygon.Length - 1) % polygon.Length;
                if ((polygon[i].y > point.y) != (polygon[j].y > point.y) &&
                    point.x < (polygon[j].x - polygon[i].x) * (point.y - polygon[i].y) /
                    (polygon[j].y - polygon[i].y) + polygon[i].x)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            var segment = b - a;
            if (segment.sqrMagnitude < 0.000001f) return Vector2.Distance(point, a);
            var t = Mathf.Clamp01(Vector2.Dot(point - a, segment) / segment.sqrMagnitude);
            return Vector2.Distance(point, a + segment * t);
        }

        private void BuildPillarMesh()
        {
            EnsureGeneratedRoot();
            var existing = generatedRoot.Find("Covered-Tile Pillar");
            if (existing != null)
            {
                existing.gameObject.SetActive(false);
                DestroyRuntimeObject(existing.gameObject);
            }
            var existingBuildingTiles = generatedRoot.Find("Covered-Tile Pillar BuildingTiles");
            if (existingBuildingTiles != null)
            {
                existingBuildingTiles.gameObject.SetActive(false);
                DestroyRuntimeObject(existingBuildingTiles.gameObject);
            }
            ClearPillarSurfaceChunks();
            removedPillarBuildingTileCells.Clear();
            pillarBuildingTileContextDirty = true;
            var existingLines = generatedRoot.Find("Covered-Tile Pillar Grid Lines");
            if (existingLines != null) DestroyRuntimeObject(existingLines.gameObject);
            var existingHighlightLines = generatedRoot.Find("Covered-Tile Pillar Highlight Grid Lines");
            if (existingHighlightLines != null) DestroyRuntimeObject(existingHighlightLines.gameObject);
            ClearOrphanedActiveCellOutlines();
            DestroyRuntimeObject(pillarMesh);
            DestroyRuntimeObject(pillarGridMesh);
            DestroyRuntimeObject(pillarHighlightGridMesh);

            var surface = new GameObject("Covered-Tile Pillar", typeof(MeshCollider), typeof(GeneratedGridClickSurface));
            surface.transform.SetParent(generatedRoot, false);
            pillarSurfaceObject = surface;
            IndexPillarNeighbors();
            IndexInitialPillarColliderFaces();
            pillarMesh = BuildExtrudedPillarMesh();
            surface.GetComponent<MeshCollider>().sharedMesh = pillarMesh;
            surface.GetComponent<GeneratedGridClickSurface>().Initialize(this, true);
            if (pillarMaterial == null)
            {
                pillarMaterial = CreatePillarMaterial("Generated Pillar Grid", pillarColor);
            }
            pillarMaterial.SetFloat("_IslandPalette", island.Terraces ? 1f : 0f);
            pillarMaterial.SetFloat("_IslandWaterHeight", transform.TransformPoint(Vector3.up * waterHeight).y);
            pillarMaterial.SetFloat("_IslandRelief", island.Normalized().Relief * islandVerticalScale * transform.TransformVector(Vector3.up).magnitude);
            pillarMaterial.SetFloat("_IslandHeightScale", islandVerticalScale);
            pillarBuildingTilesObject = new GameObject("Covered-Tile Pillar BuildingTiles");
            pillarBuildingTilesObject.transform.SetParent(generatedRoot, false);
            BuildPillarSurfaceChunks();
            RebuildPillarBuildingTileContext();

            var gridLines = new GameObject("Covered-Tile Pillar Grid Lines", typeof(MeshFilter), typeof(MeshRenderer));
            gridLines.transform.SetParent(generatedRoot, false);
            pillarGridLinesObject = gridLines;
            pillarGridMesh = BuildExtrudedPillarGridLines(pillarGridLineWidth, "Covered-Tile Pillar Grid Lines");
            gridLines.GetComponent<MeshFilter>().sharedMesh = pillarGridMesh;
            if (pillarGridMaterial == null)
            {
                pillarGridMaterial = CreateGridMaterial("Pillar Grid Lines", pillarGridColor);
            }
            var gridRenderer = gridLines.GetComponent<MeshRenderer>();
            gridRenderer.sharedMaterial = pillarGridMaterial;
            gridRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gridRenderer.receiveShadows = false;
            gridLines.SetActive(false);

            var highlightLines = new GameObject("Covered-Tile Pillar Highlight Grid Lines", typeof(MeshFilter), typeof(MeshRenderer));
            highlightLines.transform.SetParent(generatedRoot, false);
            pillarHighlightGridLinesObject = highlightLines;
            pillarHighlightGridMesh = BuildExtrudedPillarGridLines(
                pillarHighlightGridLineWidth,
                "Covered-Tile Pillar Highlight Grid Lines",
                true);
            highlightLines.GetComponent<MeshFilter>().sharedMesh = pillarHighlightGridMesh;
            if (pillarHighlightGridMaterial == null)
            {
                pillarHighlightGridMaterial = CreateHighlightGridMaterial("Pillar Highlight Grid Lines", pillarHighlightGridColor, false);
            }
            var highlightRenderer = highlightLines.GetComponent<MeshRenderer>();
            highlightRenderer.sharedMaterial = pillarHighlightGridMaterial;
            highlightRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            highlightRenderer.receiveShadows = false;
            highlightLines.SetActive(false);
        }

        private void IndexPillarNeighbors()
        {
            pillarNeighbors = new int[PillarQuads.Count, 4];
            var edges = new Dictionary<ulong, Vector2Int>();
            for (var quadIndex = 0; quadIndex < PillarQuads.Count; quadIndex++)
            {
                var quad = PillarQuads[quadIndex];
                for (var edge = 0; edge < 4; edge++)
                {
                    pillarNeighbors[quadIndex, edge] = -1;
                    var key = EdgeKey(quad.GetVertex(edge), quad.GetVertex((edge + 1) % 4));
                    if (edges.TryGetValue(key, out var other))
                    {
                        pillarNeighbors[quadIndex, edge] = other.x;
                        pillarNeighbors[other.x, other.y] = quadIndex;
                    }
                    else
                    {
                        edges.Add(key, new Vector2Int(quadIndex, edge));
                    }
                }
            }
        }

        private bool IsSolidPillarCell(int quadIndex, int band)
        {
            return quadIndex >= 0 && band >= PillarColumnBottom(quadIndex) && band < PillarColumnTop(quadIndex) &&
                !removedPillarBuildingTileCells.Contains(new Vector2Int(quadIndex, band));
        }

        private void IndexInitialPillarColliderFaces()
        {
            pillarColliderFaces.Clear();
            for (var quad = 0; quad < PillarQuads.Count; quad++)
            {
                var top = PillarColumnTop(quad);
                for (var band = PillarColumnBottom(quad); band < top; band++)
                {
                    if (band == PillarColumnBottom(quad)) AddPillarColliderFace(quad, band, 0);
                    if (band == top - 1) AddPillarColliderFace(quad, band, 1);
                    for (var edge = 0; edge < 4; edge++)
                    {
                        var neighbor = pillarNeighbors[quad, edge];
                        if (!IsSolidPillarCell(neighbor, band))
                            AddPillarColliderFace(quad, band, edge + 2);
                    }
                }
            }
        }

        private void AddPillarColliderFace(int quad, int band, int face)
        {
            TryBuildUnifiedCellCorners(PillarQuads[quad], 0, 0, band, false, out var corners);
            var indices = PlacementFaceCorners[face];
            var a = corners[indices[0]];
            var b = corners[indices[1]];
            var c = corners[indices[2]];
            var d = corners[indices[3]];
            var normal = CalculateUnifiedCellFaceNormal(corners, face);
            pillarColliderFaces.Add(new PillarFace
            {
                QuadIndex = quad,
                Band = band,
                FaceIndex = face,
                A = generatedRoot.InverseTransformPoint(a),
                B = generatedRoot.InverseTransformPoint(b),
                C = generatedRoot.InverseTransformPoint(c),
                D = generatedRoot.InverseTransformPoint(d),
                Forward = Vector3.Dot(Vector3.Cross(b - a, d - a), normal) >= 0f
            });
        }

        private void UpdatePillarColliderFacesAfterCarve(int quad, int band)
        {
            pillarColliderFaces.RemoveAll(face => face.QuadIndex == quad && face.Band == band);
            if (IsSolidPillarCell(quad, band - 1)) AddPillarColliderFace(quad, band - 1, 1);
            if (IsSolidPillarCell(quad, band + 1)) AddPillarColliderFace(quad, band + 1, 0);

            for (var edge = 0; edge < 4; edge++)
            {
                var neighbor = pillarNeighbors[quad, edge];
                if (!IsSolidPillarCell(neighbor, band)) continue;
                for (var opposite = 0; opposite < 4; opposite++)
                {
                    if (pillarNeighbors[neighbor, opposite] == quad)
                        AddPillarColliderFace(neighbor, band, opposite + 2);
                }
            }
        }

        private Mesh BuildExtrudedPillarMesh()
        {
            var mesh = new Mesh
            {
                name = "Covered-Tile Extruded Pillar",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };
            var vertices = new Vector3[pillarColliderFaces.Count * 4];
            var triangles = new int[pillarColliderFaces.Count * 6];
            for (var index = 0; index < pillarColliderFaces.Count; index++)
            {
                var face = pillarColliderFaces[index];
                var vertexBase = index * 4;
                vertices[vertexBase] = face.A;
                vertices[vertexBase + 1] = face.B;
                vertices[vertexBase + 2] = face.C;
                vertices[vertexBase + 3] = face.D;
                var triangleBase = index * 6;
                triangles[triangleBase] = vertexBase;
                triangles[triangleBase + 1] = face.Forward ? vertexBase + 1 : vertexBase + 2;
                triangles[triangleBase + 2] = face.Forward ? vertexBase + 2 : vertexBase + 1;
                triangles[triangleBase + 3] = vertexBase;
                triangles[triangleBase + 4] = face.Forward ? vertexBase + 2 : vertexBase + 3;
                triangles[triangleBase + 5] = face.Forward ? vertexBase + 3 : vertexBase + 2;
            }

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void ClearPillarSurfaceChunks()
        {
            foreach (var chunk in pillarSurfaceChunks.Values)
            {
                DestroyRuntimeObject(chunk.Mesh);
            }
            pillarSurfaceChunks.Clear();
            pillarChunkFootprints.Clear();
        }

        private void BuildPillarSurfaceChunks()
        {
            pillarSurfaceBuilder = new BuildingTileV2Placement.SurfaceMeshBuilder();
            pillarQuadChunkFootprint = new Vector2Int[PillarQuads.Count];
            for (var index = 0; index < PillarQuads.Count; index++)
            {
                var center = transform.InverseTransformPoint(MapWaterVertex(PillarQuads[index].Centroid));
                var footprint = new Vector2Int(
                    Mathf.FloorToInt(center.x / PillarMeshChunkSize),
                    Mathf.FloorToInt(center.z / PillarMeshChunkSize));
                pillarQuadChunkFootprint[index] = footprint;
                if (!pillarChunkFootprints.TryGetValue(footprint, out var indices))
                {
                    indices = new List<int>();
                    pillarChunkFootprints.Add(footprint, indices);
                }
                indices.Add(index);
            }

            foreach (var footprint in pillarChunkFootprints.Keys)
            {
                for (var band = 0; band < pillarVerticalBands; band += PillarMeshBandsPerChunk)
                {
                    BuildPillarSurfaceChunk(new Vector3Int(footprint.x, band / PillarMeshBandsPerChunk, footprint.y));
                }
            }
        }

        private void RefreshPillarSurfaceChunks(int quad, int band)
        {
            var changed = new HashSet<Vector3Int>();
            AddChunk(quad, band);
            AddChunk(quad, band - 1);
            AddChunk(quad, band + 1);
            for (var edge = 0; edge < 4; edge++)
            {
                AddChunk(pillarNeighbors[quad, edge], band);
            }
            foreach (var key in changed) BuildPillarSurfaceChunk(key);

            void AddChunk(int index, int targetBand)
            {
                if (index < 0 || targetBand < 0 || targetBand >= pillarVerticalBands) return;
                var footprint = pillarQuadChunkFootprint[index];
                changed.Add(new Vector3Int(footprint.x, targetBand / PillarMeshBandsPerChunk, footprint.y));
            }
        }

        private void BuildPillarSurfaceChunk(Vector3Int key)
        {
            var firstBand = key.y * PillarMeshBandsPerChunk;
            var lastBand = Mathf.Min(firstBand + PillarMeshBandsPerChunk, pillarVerticalBands);
            var indices = pillarChunkFootprints[new Vector2Int(key.x, key.z)];
            var worldToLocal = pillarBuildingTilesObject.transform.worldToLocalMatrix;
            var surfaceCellCount = 0;
            foreach (var quad in indices)
            {
                for (var band = firstBand; band < lastBand; band++)
                {
                    if (!IsSolidPillarCell(quad, band)) continue;

                    var exposed = TileFace.None;
                    var carved = TileFace.None;
                    for (var face = 0; face < PillarSurfaceFaces.Length; face++)
                    {
                        var neighborQuad = face < 2 ? quad : pillarNeighbors[quad, face - 2];
                        var neighborBand = face == 0 ? band - 1 : face == 1 ? band + 1 : band;
                        if (IsSolidPillarCell(neighborQuad, neighborBand)) continue;
                        exposed |= PillarSurfaceFaces[face];
                        if (removedPillarBuildingTileCells.Contains(new Vector2Int(neighborQuad, neighborBand)))
                        {
                            carved |= PillarSurfaceFaces[face];
                        }
                    }
                    if (exposed == TileFace.None) continue;

                    var corners = BuildPillarSolidCellCorners(PillarQuads[quad], band);
                    for (var index = 0; index < corners.Length; index++)
                    {
                        corners[index] = worldToLocal.MultiplyPoint3x4(corners[index]);
                    }
                    // Terrace edges join at different band heights. Keep the authored face
                    // at the cell boundary wherever bevels would leave the substrate open.
                    var exactFaces = pillarColumnTops != null ? exposed : carved;
                    pillarSurfaceBuilder.AppendCell(corners, exposed, exactFaces);
                    surfaceCellCount++;
                }
            }

            if (!pillarSurfaceChunks.TryGetValue(key, out var chunk))
            {
                if (surfaceCellCount == 0) return;
                var name = "Pillar Surface " + key;
                var visual = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                visual.transform.SetParent(pillarBuildingTilesObject.transform, false);
                var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                visual.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = visual.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = pillarMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = true;
                chunk = new PillarSurfaceChunk { Mesh = mesh, Renderer = renderer };
                pillarSurfaceChunks.Add(key, chunk);
            }
            pillarSurfaceBuilder.WriteMesh(chunk.Mesh);
            chunk.Renderer.enabled = chunk.Mesh.vertexCount > 0;
            chunk.SurfaceCellCount = surfaceCellCount;
        }

        private void RebuildPillarBuildingTileContext()
        {
            if (!pillarBuildingTileContextDirty)
            {
                return;
            }

            pillarBuildingTileContext.Clear();
            for (var quadIndex = 0; quadIndex < PillarQuads.Count; quadIndex++)
            {
                var quad = PillarQuads[quadIndex];
                for (var band = PillarColumnBottom(quadIndex); band < PillarColumnTop(quadIndex); band++)
                {
                    var key = BuildPillarSolidCellKey(quadIndex, band);
                    var corners = BuildPillarSolidCellCorners(quad, band);
                    if (removedPillarBuildingTileCells.Contains(new Vector2Int(quadIndex, band)))
                    {
                        pillarBuildingTileContext.AddCarvedCell(corners);
                    }
                    else
                    {
                        pillarBuildingTileContext.AddCell(key, corners);
                    }
                }
            }
            pillarBuildingTileContextDirty = false;
        }

        private static string BuildPillarSolidCellKey(int quadIndex, int band)
        {
            return "pillar-cell:" + quadIndex + ":" + band;
        }

        private Vector3[] BuildPillarSolidCellCorners(Quad quad, int band)
        {
            var lower = (float)band / pillarVerticalBands;
            var upper = (float)(band + 1) / pillarVerticalBands;
            var lowerHeight = Mathf.Lerp(PillarBottomHeight, PillarTopHeight, lower);
            var upperHeight = Mathf.Lerp(PillarBottomHeight, PillarTopHeight, upper);

            var a0 = MapWaterVertex(Vertices[quad.A]) + transform.up * (lowerHeight - waterHeight);
            var b0 = MapWaterVertex(Vertices[quad.B]) + transform.up * (lowerHeight - waterHeight);
            var c0 = MapWaterVertex(Vertices[quad.C]) + transform.up * (lowerHeight - waterHeight);
            var d0 = MapWaterVertex(Vertices[quad.D]) + transform.up * (lowerHeight - waterHeight);
            var a1 = MapWaterVertex(Vertices[quad.A]) + transform.up * (upperHeight - waterHeight);
            var b1 = MapWaterVertex(Vertices[quad.B]) + transform.up * (upperHeight - waterHeight);
            var c1 = MapWaterVertex(Vertices[quad.C]) + transform.up * (upperHeight - waterHeight);
            var d1 = MapWaterVertex(Vertices[quad.D]) + transform.up * (upperHeight - waterHeight);

            return new[]
            {
                a0,
                b0,
                b1,
                a1,
                d0,
                c0,
                c1,
                d1
            };
        }

        private void WriteWorldQuad(
            Vector3[] outputVertices,
            int[] outputTriangles,
            int quadIndex,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d)
        {
            var vertexBase = quadIndex * 4;
            outputVertices[vertexBase] = generatedRoot.InverseTransformPoint(a);
            outputVertices[vertexBase + 1] = generatedRoot.InverseTransformPoint(b);
            outputVertices[vertexBase + 2] = generatedRoot.InverseTransformPoint(c);
            outputVertices[vertexBase + 3] = generatedRoot.InverseTransformPoint(d);
            var triangleBase = quadIndex * 12;
            outputTriangles[triangleBase] = vertexBase;
            outputTriangles[triangleBase + 1] = vertexBase + 1;
            outputTriangles[triangleBase + 2] = vertexBase + 2;
            outputTriangles[triangleBase + 3] = vertexBase;
            outputTriangles[triangleBase + 4] = vertexBase + 2;
            outputTriangles[triangleBase + 5] = vertexBase + 3;
            outputTriangles[triangleBase + 6] = vertexBase;
            outputTriangles[triangleBase + 7] = vertexBase + 2;
            outputTriangles[triangleBase + 8] = vertexBase + 1;
            outputTriangles[triangleBase + 9] = vertexBase;
            outputTriangles[triangleBase + 10] = vertexBase + 3;
            outputTriangles[triangleBase + 11] = vertexBase + 2;
        }

        private Mesh BuildExtrudedPillarGridLines(float lineWidth, string meshName, bool onlyAboveWater = false)
        {
            if (pillarColumnTops != null) return BuildTerraceGridLines(lineWidth, meshName, onlyAboveWater);
            var starts = new List<Vector3>();
            var ends = new List<Vector3>();
            var normals = new List<Vector3>();

            var vertexNormals = new Dictionary<int, Vector3>();
            for (var edgeIndex = 0; edgeIndex < seamEdges.Count; edgeIndex++)
            {
                AccumulateVertexNormal(vertexNormals, seamEdges[edgeIndex].x, seamOutwardNormals[edgeIndex]);
                AccumulateVertexNormal(vertexNormals, seamEdges[edgeIndex].y, seamOutwardNormals[edgeIndex]);
            }

            foreach (var vertexId in seamVertexIds)
            {
                var water = MapWaterVertex(Vertices[vertexId]);
                var bottomHeight = onlyAboveWater ? Mathf.Max(PillarBottomHeight, waterHeight + 0.025f) : PillarBottomHeight;
                var bottom = water + transform.up * (bottomHeight - waterHeight);
                var top = water + transform.up * (PillarTopHeight - waterHeight);
                AddLineSegment(starts, ends, normals, bottom, top, vertexNormals[vertexId].normalized);
            }

            for (var edgeIndex = 0; edgeIndex < seamEdges.Count; edgeIndex++)
            {
                var edge = seamEdges[edgeIndex];
                var waterA = MapWaterVertex(Vertices[edge.x]);
                var waterB = MapWaterVertex(Vertices[edge.y]);
                if (onlyAboveWater)
                {
                    var anchoredA = waterA + transform.up * 0.025f;
                    var anchoredB = waterB + transform.up * 0.025f;
                    AddLineSegment(starts, ends, normals, anchoredA, anchoredB, seamOutwardNormals[edgeIndex]);
                }

                for (var level = 0; level <= pillarVerticalBands; level++)
                {
                    var height = Mathf.Lerp(PillarBottomHeight, PillarTopHeight, (float)level / pillarVerticalBands);
                    if (onlyAboveWater && height < waterHeight + 0.025f)
                    {
                        continue;
                    }
                    var a = waterA + transform.up * (height - waterHeight);
                    var b = waterB + transform.up * (height - waterHeight);
                    AddLineSegment(starts, ends, normals, a, b, seamOutwardNormals[edgeIndex]);
                }
            }

            var topEdges = new HashSet<ulong>();
            for (var quadIndex = 0; quadIndex < PillarQuads.Count; quadIndex++)
            {
                var quad = PillarQuads[quadIndex];
                for (var edgeIndex = 0; edgeIndex < 4; edgeIndex++)
                {
                    var aId = quad.GetVertex(edgeIndex);
                    var bId = quad.GetVertex((edgeIndex + 1) % 4);
                    var min = Mathf.Min(aId, bId);
                    var max = Mathf.Max(aId, bId);
                    var key = ((ulong)(uint)min << 32) | (uint)max;
                    if (topEdges.Add(key))
                    {
                        AddLineSegment(
                            starts,
                            ends,
                            normals,
                            MapPillarTopVertex(Vertices[aId]),
                            MapPillarTopVertex(Vertices[bId]),
                            transform.up);
                    }
                }
            }

            return BuildWorldLineMesh(starts, ends, normals, lineWidth, 0.018f, meshName);
        }

        private static void AccumulateVertexNormal(Dictionary<int, Vector3> normals, int vertexId, Vector3 normal)
        {
            Vector3 current;
            normals.TryGetValue(vertexId, out current);
            normals[vertexId] = current + normal;
        }

        private Vector3 FootprintNormal(Vector3 worldPoint)
        {
            var local = transform.InverseTransformPoint(worldPoint);
            local.y = 0f;
            return transform.TransformDirection(local.sqrMagnitude > 0.000001f ? local.normalized : Vector3.forward);
        }

        private static void AddLineSegment(
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals,
            Vector3 start,
            Vector3 end,
            Vector3 normal)
        {
            starts.Add(start);
            ends.Add(end);
            normals.Add(normal);
        }

        private Mesh BuildWorldLineMesh(
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals,
            float lineWidth,
            float surfaceOffset,
            string meshName)
        {
            var mesh = new Mesh { name = meshName };
            WriteWorldLineMesh(mesh, starts, ends, normals, lineWidth, surfaceOffset, new WorldLineMeshBuffers());
            ValidateLineMeshWaterSamples(mesh);
            return mesh;
        }

        private sealed class WorldLineMeshBuffers
        {
            public Vector3[] Vertices = Array.Empty<Vector3>();
            public Vector2[] WaterSamples = Array.Empty<Vector2>();
            public int[] Indices = Array.Empty<int>();
            public readonly List<Vector3> JointCenters = new List<Vector3>();
            public readonly List<Vector3> JointNormals = new List<Vector3>();
            public readonly HashSet<Vector3Int> JointKeys = new HashSet<Vector3Int>();

            public void Reset(int maxQuads)
            {
                if (Vertices.Length < maxQuads * 4)
                {
                    Vertices = new Vector3[maxQuads * 4];
                    WaterSamples = new Vector2[maxQuads * 4];
                    Indices = new int[maxQuads * 12];
                }
                JointCenters.Clear();
                JointNormals.Clear();
                JointKeys.Clear();
            }
        }

        private void WriteWorldLineMesh(
            Mesh mesh,
            IReadOnlyList<Vector3> starts,
            IReadOnlyList<Vector3> ends,
            IReadOnlyList<Vector3> normals,
            float lineWidth,
            float surfaceOffset,
            WorldLineMeshBuffers buffers)
        {
            buffers.Reset(starts.Count * 3);
            var lineVertices = buffers.Vertices;
            var waterSampleCoordinates = buffers.WaterSamples;
            var triangles = buffers.Indices;
            var jointCenters = buffers.JointCenters;
            var jointNormals = buffers.JointNormals;
            var halfWidth = Mathf.Max(0.0005f, lineWidth * 0.5f);
            var outputQuad = 0;
            for (var lineIndex = 0; lineIndex < starts.Count; lineIndex++)
            {
                var segment = ends[lineIndex] - starts[lineIndex];
                if (segment.sqrMagnitude < 0.000001f)
                {
                    continue;
                }
                var normal = normals[lineIndex].normalized;
                var direction = segment.normalized;
                var side = Vector3.Cross(normal, direction).normalized * halfWidth;
                var sampleStart = starts[lineIndex];
                var sampleEnd = ends[lineIndex];
                var start = starts[lineIndex] + normal * surfaceOffset;
                var end = ends[lineIndex] + normal * surfaceOffset;
                WriteWorldQuad(
                    lineVertices,
                    triangles,
                    outputQuad++,
                    start - side,
                    start + side,
                    end + side,
                    end - side);
                var vertexBase = (outputQuad - 1) * 4;
                waterSampleCoordinates[vertexBase] = new Vector2(sampleStart.x, sampleStart.z);
                waterSampleCoordinates[vertexBase + 1] = new Vector2(sampleStart.x, sampleStart.z);
                waterSampleCoordinates[vertexBase + 2] = new Vector2(sampleEnd.x, sampleEnd.z);
                waterSampleCoordinates[vertexBase + 3] = new Vector2(sampleEnd.x, sampleEnd.z);
                RegisterWorldLineJoint(jointCenters, jointNormals, buffers.JointKeys, sampleStart, normal);
                RegisterWorldLineJoint(jointCenters, jointNormals, buffers.JointKeys, sampleEnd, normal);
            }
            for (var jointIndex = 0; jointIndex < jointCenters.Count; jointIndex++)
            {
                WriteWorldJointVertices(
                    lineVertices,
                    waterSampleCoordinates,
                    triangles,
                    outputQuad++,
                    jointCenters[jointIndex],
                    jointNormals[jointIndex],
                    halfWidth,
                    surfaceOffset);
            }

            mesh.Clear();
            mesh.SetVertices(lineVertices, 0, outputQuad * 4);
            mesh.SetUVs(1, waterSampleCoordinates, 0, outputQuad * 4);
            mesh.SetIndices(triangles, 0, outputQuad * 12, MeshTopology.Triangles, 0);
            mesh.RecalculateNormals();
        }

        private void WriteWorldJointVertices(
            Vector3[] lineVertices,
            Vector2[] waterSampleCoordinates,
            int[] triangles,
            int outputQuad,
            Vector3 center,
            Vector3 normal,
            float halfWidth,
            float surfaceOffset)
        {
            normal = normal.normalized;
            if (normal.sqrMagnitude < 0.000001f)
            {
                normal = transform.up;
            }

            var tangentA = Vector3.Cross(normal, transform.up);
            if (tangentA.sqrMagnitude < 0.000001f)
            {
                tangentA = transform.right;
            }
            tangentA = tangentA.normalized * halfWidth;
            var tangentB = Vector3.Cross(normal, tangentA).normalized * halfWidth;
            var displayedCenter = center + normal * surfaceOffset;
            var vertexBase = outputQuad * 4;
            lineVertices[vertexBase] = generatedRoot.InverseTransformPoint(displayedCenter - tangentA - tangentB);
            lineVertices[vertexBase + 1] = generatedRoot.InverseTransformPoint(displayedCenter + tangentA - tangentB);
            lineVertices[vertexBase + 2] = generatedRoot.InverseTransformPoint(displayedCenter + tangentA + tangentB);
            lineVertices[vertexBase + 3] = generatedRoot.InverseTransformPoint(displayedCenter - tangentA + tangentB);
            waterSampleCoordinates[vertexBase] = new Vector2(center.x, center.z);
            waterSampleCoordinates[vertexBase + 1] = new Vector2(center.x, center.z);
            waterSampleCoordinates[vertexBase + 2] = new Vector2(center.x, center.z);
            waterSampleCoordinates[vertexBase + 3] = new Vector2(center.x, center.z);
            var triangleBase = outputQuad * 12;
            triangles[triangleBase] = vertexBase;
            triangles[triangleBase + 1] = vertexBase + 1;
            triangles[triangleBase + 2] = vertexBase + 2;
            triangles[triangleBase + 3] = vertexBase;
            triangles[triangleBase + 4] = vertexBase + 2;
            triangles[triangleBase + 5] = vertexBase + 3;
            triangles[triangleBase + 6] = vertexBase;
            triangles[triangleBase + 7] = vertexBase + 2;
            triangles[triangleBase + 8] = vertexBase + 1;
            triangles[triangleBase + 9] = vertexBase;
            triangles[triangleBase + 10] = vertexBase + 3;
            triangles[triangleBase + 11] = vertexBase + 2;
        }

        private static void RegisterWorldLineJoint(
            List<Vector3> centers,
            List<Vector3> normals,
            HashSet<Vector3Int> keys,
            Vector3 center,
            Vector3 normal)
        {
            var key = new Vector3Int(
                Mathf.RoundToInt(center.x * 1000f),
                Mathf.RoundToInt(center.y * 1000f),
                Mathf.RoundToInt(center.z * 1000f));
            if (keys.Add(key))
            {
                centers.Add(center);
                normals.Add(normal);
            }
            else
            {
                var index = centers.FindIndex(existing => Vector3.SqrMagnitude(existing - center) < 0.000001f);
                if (index >= 0)
                {
                    normals[index] = (normals[index] + normal).normalized;
                }
            }
        }

        private void Update()
        {
            UpdatePillarHighlightGrid();
        }

        private void ConfigureRealtimeLighting()
        {
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
            QualitySettings.shadowDistance = 260f;
            QualitySettings.shadowCascades = 4;
            QualitySettings.shadowNearPlaneOffset = 1.5f;

            realtimeSunLight = RenderSettings.sun;
            if (realtimeSunLight == null)
            {
                var lights = FindObjectsByType<Light>();
                for (var index = 0; index < lights.Length; index++)
                {
                    if (lights[index] != null && lights[index].type == LightType.Directional)
                    {
                        realtimeSunLight = lights[index];
                        break;
                    }
                }
            }
            if (realtimeSunLight == null)
            {
                var sunObject = new GameObject("V2 Realtime Shadow Sun");
                realtimeSunLight = sunObject.AddComponent<Light>();
                realtimeSunLight.type = LightType.Directional;
            }

            realtimeSunLight.name = "V2 Realtime Shadow Sun";
            realtimeSunLight.enabled = true;
            realtimeSunLight.type = LightType.Directional;
            realtimeSunLight.transform.rotation = Quaternion.Euler(38f, -42f, 0f);
            realtimeSunLight.color = new Color(1f, 0.94f, 0.82f, 1f);
            realtimeSunLight.intensity = 0.60f;
            realtimeSunLight.shadows = LightShadows.Soft;
            realtimeSunLight.shadowStrength = 0.48f;
            realtimeSunLight.shadowBias = 0.025f;
            realtimeSunLight.shadowNormalBias = 0.18f;
            realtimeSunLight.shadowNearPlane = 0.08f;
            realtimeSunLight.shadowCustomResolution = 4096;
            RenderSettings.sun = realtimeSunLight;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.76f, 0.81f, 0.84f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.63f, 0.67f, 0.70f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.43f, 0.46f, 0.47f, 1f);
            RenderSettings.ambientIntensity = 0.72f;
            Shader.SetGlobalColor("_IslandSkyLight", RenderSettings.ambientSkyColor * RenderSettings.ambientIntensity);
            Shader.SetGlobalColor("_IslandGroundLight", RenderSettings.ambientGroundColor * RenderSettings.ambientIntensity);

            var mainCamera = Camera.main;
            if (mainCamera != null)
            {
                mainCamera.depthTextureMode |= DepthTextureMode.Depth;
            }
        }

        private void UpdatePillarHighlightGrid()
        {
            if (WorldCommandConsole.IsOpen) { HideActiveCellOutline(); return; }
            if (pillarSurfaceObject == null || pillarHighlightGridLinesObject == null || pillarHighlightGridMaterial == null)
            {
                return;
            }

            if (waterGenerator != null)
            {
                waterGenerator.RefreshDynamicWaterBindings(
                    pillarMaterial,
                    pillarHighlightGridMaterial,
                    transform.TransformPoint(new Vector3(0f, waterHeight, 0f)).y);
            }
            else
            {
                pillarHighlightGridMaterial.SetFloat("_WaterLevel", transform.TransformPoint(new Vector3(0f, waterHeight, 0f)).y);
                pillarHighlightGridMaterial.SetFloat("_ClipBelowDynamicWater", 1f);
            }

            if (Input.GetKeyDown(KeyCode.Backspace))
            {
                globalHighlightUntil = Time.unscaledTime + 0.4f;
            }

            var showAllPlacementCells = Application.isFocused && Input.GetKey(KeyCode.Tab);
            var gridColor = showAllPlacementCells ? activeCellColor : pillarHighlightGridColor;
            pillarHighlightGridMaterial.SetColor("_Color", gridColor);
            pillarHighlightGridMaterial.SetColor("_EmissionColor", gridColor * 1.15f);
            if (showAllPlacementCells || Input.GetKey(KeyCode.Backspace) || Time.unscaledTime < globalHighlightUntil)
            {
                SetHighlightMaterial(pillarHighlightGridMaterial, Vector3.zero, 10000f, 1000f, 1f);
                pillarHighlightGridLinesObject.SetActive(true);
                HideActiveCellOutline();
                if (waterGenerator != null)
                {
                    waterGenerator.ShowGlobalHoverGrid(showAllPlacementCells ? activeCellColor : (Color?)null);
                }
                return;
            }

            pillarHighlightGridLinesObject.SetActive(false);
            if (waterGenerator != null) waterGenerator.HideHoverGrid();

            GridSurfaceHit gridHit;
            if (TryGetCurrentGridHit(out gridHit, resolvePlacement: false))
            {
                ShowActiveCellOutline(gridHit);
            }
            else
            {
                HideActiveCellOutline();
            }
        }

        private void OnGUI()
        {
            var input = Event.current;
            if (!Application.isPlaying || WorldCommandConsole.IsOpen || input.type != EventType.MouseDown ||
                input.button > 1 || input.shift || Input.GetMouseButton(2)) return;
            var camera = Camera.main;
            if (camera == null) return;
            var point = new Vector2(input.mousePosition.x, Screen.height - input.mousePosition.y);
            if (!TryGetGridHitFromRay(camera.ScreenPointToRay(point), out var hit)) return;
            if (input.button == 1) RemoveCell(hit);
            else PlaceCell(hit);
            input.Use();
        }
        private bool TryGetCurrentGridHit(out GridSurfaceHit gridHit, bool resolvePlacement = true)
        {
            gridHit = default(GridSurfaceHit);
            var camera = Camera.main;
            if (camera == null)
            {
                return false;
            }

            var ray = camera.ScreenPointToRay(Input.mousePosition);
            return resolvePlacement ? TryGetGridHitFromRay(ray, out gridHit) : TryPickGridSurface(ray, out gridHit);
        }

        private bool TryGetGridHitFromRay(Ray ray, out GridSurfaceHit gridHit)
        {
            if (!TryPickGridSurface(ray, out gridHit)) return false;
            gridHit.Key = gridHit.PlacedCell != null
                ? gridHit.PlacedCell.PlacementKey
                : gridHit.Collider.GetEntityId() + ":" + gridHit.MeshQuadIndex;
            ResolveUnifiedPlacementCell(ref gridHit);
            return true;
        }

        private bool TryPickGridSurface(Ray ray, out GridSurfaceHit gridHit)
        {
            gridHit = default(GridSurfaceHit);
            TryRaycastPlacedCells(ray, out var placedGridHit, out var placedDistance);
            var hitCount = Physics.RaycastNonAlloc(ray, gridHitBuffer, 2000f, ~0, QueryTriggerInteraction.Ignore);
            var hits = gridHitBuffer;
            if (hitCount >= gridHitBuffer.Length)
            {
                hits = Physics.RaycastAll(ray, 2000f, ~0, QueryTriggerInteraction.Ignore);
                hitCount = hits != null ? hits.Length : 0;
            }
            if (hitCount == 0)
            {
                if (placedDistance < float.MaxValue)
                {
                    gridHit = placedGridHit;
                    return true;
                }
                return false;
            }

            var selectedIndex = -1;
            var selectedPlacedSurface = default(GeneratedPlacedCellSurface);
            var selectedGridSurface = default(GeneratedGridClickSurface);
            var selectedDistance = placedDistance;
            for (var index = 0; index < hitCount; index++)
            {
                var placedSurfaceCandidate = hits[index].collider.GetComponent<GeneratedPlacedCellSurface>();
                if (placedSurfaceCandidate != null &&
                    placedSurfaceCandidate.Generator == this &&
                    hits[index].distance < selectedDistance)
                {
                    selectedIndex = index;
                    selectedDistance = hits[index].distance;
                    selectedPlacedSurface = placedSurfaceCandidate;
                    selectedGridSurface = null;
                    continue;
                }

                var gridSurfaceCandidate = hits[index].collider.GetComponent<GeneratedGridClickSurface>();
                if (gridSurfaceCandidate != null &&
                    gridSurfaceCandidate.Generator == this &&
                    hits[index].distance < selectedDistance)
                {
                    selectedIndex = index;
                    selectedDistance = hits[index].distance;
                    selectedPlacedSurface = null;
                    selectedGridSurface = gridSurfaceCandidate;
                }
            }
            if (selectedIndex < 0)
            {
                if (placedDistance < float.MaxValue)
                {
                    gridHit = placedGridHit;
                    return true;
                }
                return false;
            }
            if (placedDistance < selectedDistance)
            {
                gridHit = placedGridHit;
                return true;
            }

            var hit = hits[selectedIndex];
            var meshCollider = hit.collider as MeshCollider;
            var mesh = meshCollider != null ? meshCollider.sharedMesh : null;
            if (mesh == null)
            {
                var meshFilter = hit.collider.GetComponent<MeshFilter>();
                mesh = meshFilter != null ? meshFilter.sharedMesh : null;
            }
            if (mesh == null)
            {
                return false;
            }

            var meshVertices = GetCachedMeshVertices(mesh);
            var corners = gridHitCornerBuffer;
            var meshQuadIndex = hit.triangleIndex / 2;
            if (selectedPlacedSurface != null)
            {
                var face = meshQuadIndex;
                if (face < 0 || face >= PlacedCellFaceVertexIndices.GetLength(0))
                {
                    return false;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    corners[corner] = hit.collider.transform.TransformPoint(meshVertices[PlacedCellFaceVertexIndices[face, corner]]);
                }
            }
            else
            {
                var vertexBase = meshQuadIndex * 4;
                if (vertexBase < 0 || vertexBase + 3 >= meshVertices.Length)
                {
                    return false;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    corners[corner] = hit.collider.transform.TransformPoint(meshVertices[vertexBase + corner]);
                }
            }

            var normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]);
            if (normal.sqrMagnitude < 0.000001f)
            {
                normal = hit.normal;
            }
            else
            {
                normal.Normalize();
                if (Vector3.Dot(normal, hit.normal) < 0f)
                {
                    normal = -normal;
                    Array.Reverse(corners);
                }
            }

            gridHit = new GridSurfaceHit
            {
                Collider = hit.collider,
                MeshQuadIndex = meshQuadIndex,
                IsPillar = selectedGridSurface != null && selectedGridSurface.IsPillarSurface,
                PlacedCell = selectedPlacedSurface,
                Corners = corners,
                Normal = normal,
                PlacementSurfaceNormal = selectedPlacedSurface != null ? selectedPlacedSurface.PrimarySurfaceNormal : normal,
                Point = hit.point
            };
            return true;
        }

        private bool TryRaycastPlacedCells(Ray ray, out GridSurfaceHit gridHit, out float distance)
        {
            gridHit = default(GridSurfaceHit);
            distance = float.MaxValue;
            var found = false;
            foreach (var entry in placedCellSurfaces)
            {
                var surface = entry.Value;
                var cellCorners = surface != null ? surface.WorldCorners : null;
                if (surface == null || surface.Generator != this || cellCorners == null || cellCorners.Length != 8)
                {
                    continue;
                }
                if (!surface.WorldBounds.IntersectRay(ray, out var boundsDistance) || boundsDistance >= distance)
                {
                    continue;
                }

                for (var face = 0; face < PlacedCellFaceVertexIndices.GetLength(0); face++)
                {
                    var cornerIndices = PlacementFaceCorners[face];
                    var a = cellCorners[cornerIndices[0]];
                    var b = cellCorners[cornerIndices[1]];
                    var c = cellCorners[cornerIndices[2]];
                    var d = cellCorners[cornerIndices[3]];
                    if (!TryRaycastQuad(ray, a, b, c, d, out var faceDistance, out var point) || faceDistance >= distance)
                    {
                        continue;
                    }

                    var corners = placedRaycastCornerBuffer;
                    corners[0] = a;
                    corners[1] = b;
                    corners[2] = c;
                    corners[3] = d;
                    var normal = Vector3.Cross(b - a, c - a);
                    if (normal.sqrMagnitude < 0.000001f)
                    {
                        continue;
                    }

                    normal.Normalize();
                    if (Vector3.Dot(normal, -ray.direction) < 0f)
                    {
                        normal = -normal;
                        Array.Reverse(corners);
                    }

                    distance = faceDistance;
                    gridHit = new GridSurfaceHit
                    {
                        Collider = null,
                        MeshQuadIndex = face,
                        IsPillar = false,
                        PlacedCell = surface,
                        Corners = corners,
                        Normal = normal,
                        PlacementSurfaceNormal = surface.PrimarySurfaceNormal,
                        Point = point,
                        Key = surface.PlacementKey
                    };
                    found = true;
                }
            }

            return found;
        }

        private Vector3[] GetCachedMeshVertices(Mesh mesh)
        {
            if (mesh == null)
            {
                return Array.Empty<Vector3>();
            }

            if (!meshVertexCache.TryGetValue(mesh, out var vertices) || vertices == null || vertices.Length != mesh.vertexCount)
            {
                vertices = mesh.vertices;
                meshVertexCache[mesh] = vertices;
            }

            return vertices;
        }

        private static bool TryRaycastQuad(Ray ray, Vector3 a, Vector3 b, Vector3 c, Vector3 d, out float distance, out Vector3 point)
        {
            if (TryRaycastTriangle(ray, a, b, c, out distance, out point))
            {
                return true;
            }
            return TryRaycastTriangle(ray, a, c, d, out distance, out point);
        }

        private static bool TryRaycastTriangle(Ray ray, Vector3 a, Vector3 b, Vector3 c, out float distance, out Vector3 point)
        {
            distance = 0f;
            point = Vector3.zero;
            var edge1 = b - a;
            var edge2 = c - a;
            var p = Vector3.Cross(ray.direction, edge2);
            var det = Vector3.Dot(edge1, p);
            if (Mathf.Abs(det) < 0.000001f)
            {
                return false;
            }

            var invDet = 1f / det;
            var t = ray.origin - a;
            var u = Vector3.Dot(t, p) * invDet;
            if (u < 0f || u > 1f)
            {
                return false;
            }

            var q = Vector3.Cross(t, edge1);
            var v = Vector3.Dot(ray.direction, q) * invDet;
            if (v < 0f || u + v > 1f)
            {
                return false;
            }

            distance = Vector3.Dot(edge2, q) * invDet;
            if (distance < 0f)
            {
                return false;
            }

            point = ray.origin + ray.direction * distance;
            return true;
        }

        private void ShowActiveCellOutline(GridSurfaceHit hit)
        {
            if (hit.Corners == null || hit.Corners.Length < 4)
            {
                HideActiveCellOutline();
                return;
            }

            if (activeCellOutlineObject != null && outlinedQuadIndex == hit.MeshQuadIndex &&
                outlinedCollider == hit.Collider && outlinedPlacedCell == hit.PlacedCell)
            {
                activeCellOutlineObject.SetActive(activeCellOutlineMesh.vertexCount > 0);
                return;
            }

            EnsureGeneratedRoot();
            if (activeCellOutlineObject == null)
            {
                ClearOrphanedActiveCellOutlines();
                activeCellOutlineObject = new GameObject("Active Grid Cell Projected Outline", typeof(MeshFilter), typeof(MeshRenderer));
                activeCellOutlineObject.transform.SetParent(generatedRoot, false);
                activeCellOutlineMesh = new Mesh { name = "Placement Preview Active Cell Outline" };
                activeCellOutlineMesh.MarkDynamic();
                activeCellOutlineObject.GetComponent<MeshFilter>().sharedMesh = activeCellOutlineMesh;
                if (activeCellOutlineMaterial == null)
                {
                    activeCellOutlineMaterial = CreateOverlayLineMaterial("Active Grid Cell Outline", activeCellColor);
                }
                activeCellOutlineObject.GetComponent<MeshRenderer>().sharedMaterial = activeCellOutlineMaterial;
            }

            var normal = hit.Normal.sqrMagnitude > 0.000001f ? hit.Normal.normalized : Vector3.up;
            for (var index = 0; index < 4; index++)
            {
                outlineStarts[index] = hit.Corners[index];
                outlineEnds[index] = hit.Corners[(index + 1) % 4];
                outlineNormals[index] = normal;
            }

            CountActiveCellOutlineBuildForEditor();
            WriteWorldLineMesh(activeCellOutlineMesh, outlineStarts, outlineEnds, outlineNormals,
                activeCellLineWidth, activeCellSurfaceOffset, outlineBuffers);
            outlinedCollider = hit.Collider;
            outlinedPlacedCell = hit.PlacedCell;
            outlinedQuadIndex = hit.MeshQuadIndex;
            activeCellOutlineObject.SetActive(activeCellOutlineMesh.vertexCount > 0);
        }

        private void HideActiveCellOutline()
        {
            if (activeCellOutlineObject != null) activeCellOutlineObject.SetActive(false);
        }

        private void DestroyActiveCellOutlineVisual()
        {
            if (activeCellOutlineObject != null)
            {
                activeCellOutlineObject.GetComponent<MeshFilter>().sharedMesh = null;
                DestroyRuntimeObject(activeCellOutlineObject);
                activeCellOutlineObject = null;
            }
            DestroyRuntimeObject(activeCellOutlineMesh);
            activeCellOutlineMesh = null;
            ClearOrphanedActiveCellOutlines();
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        private void CountActiveCellOutlineBuildForEditor()
        {
#if UNITY_EDITOR
            editorTestActiveCellOutlineBuildCount++;
#endif
        }

        private void ClearActiveCellOutlineCache()
        {
            outlinedCollider = null;
            outlinedPlacedCell = null;
            outlinedQuadIndex = -1;
        }

        private void ClearOrphanedActiveCellOutlines()
        {
            if (generatedRoot == null)
            {
                return;
            }

            ClearOrphanedActiveCellOutline("Active Grid Cell Rounded Outline");
            ClearOrphanedActiveCellOutline("Active Grid Cell Projected Outline");
        }

        private void ClearOrphanedActiveCellOutline(string objectName)
        {
            for (var childIndex = generatedRoot.childCount - 1; childIndex >= 0; childIndex--)
            {
                var child = generatedRoot.GetChild(childIndex);
                if (child == null || child.gameObject == activeCellOutlineObject || !string.Equals(child.name, objectName, StringComparison.Ordinal))
                {
                    continue;
                }

                var meshFilter = child.GetComponent<MeshFilter>();
                if (meshFilter != null)
                {
                    DestroyRuntimeObject(meshFilter.sharedMesh);
                }
                DestroyRuntimeObject(child.gameObject);
            }
        }

        private bool TryBuildProjectedActiveCellSegments(
            GridSurfaceHit hit,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            if ((hit.Collider == null && hit.PlacedCell == null) || hit.Corners == null || hit.Corners.Length < 4)
            {
                return false;
            }

            var origin = hit.Corners[0];
            var normal = hit.Normal.sqrMagnitude > 0.000001f ? hit.Normal.normalized : transform.up;
            var axisU = hit.Corners[1] - hit.Corners[0];
            if (axisU.sqrMagnitude < 0.000001f)
            {
                axisU = Vector3.Cross(normal, transform.up);
            }
            if (axisU.sqrMagnitude < 0.000001f)
            {
                axisU = transform.right;
            }
            axisU.Normalize();
            var axisV = Vector3.Cross(normal, axisU).normalized;
            if (axisV.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            var candidates = GatherProjectionMeshCandidates(hit);
            var minimumNormalDot = Mathf.Cos(activeCellProjectionMaxAngle * Mathf.Deg2Rad);
            var maximumDepth = Mathf.Max(0.01f, activeCellProjectionDepth);
            var minimumDepth = CalculateHoverProjectionMinimumDepth(hit, origin, normal);
            var clippingPolygon = BuildHoverProjectionPolygon(hit, candidates, origin, normal, axisU, axisV);

            var boundsMin = clippingPolygon[0];
            var boundsMax = clippingPolygon[0];
            for (var index = 1; index < clippingPolygon.Count; index++)
            {
                boundsMin = Vector2.Min(boundsMin, clippingPolygon[index]);
                boundsMax = Vector2.Max(boundsMax, clippingPolygon[index]);
            }

            var cellSize = new Vector2(
                (boundsMax.x - boundsMin.x) / Mathf.Max(1, Mathf.Clamp(activeCellProjectionSamples, 8, 64) - 1),
                (boundsMax.y - boundsMin.y) / Mathf.Max(1, Mathf.Clamp(activeCellProjectionSamples, 8, 64) - 1));

            if (candidates.Count == 0 || cellSize.x <= 0.000001f || cellSize.y <= 0.000001f)
            {
                return false;
            }

            if (hit.PlacedCell != null &&
                TryBuildProjectedSurfaceSampledRegionSegments(
                    candidates,
                    origin,
                    normal,
                    axisU,
                    axisV,
                    clippingPolygon,
                    boundsMin,
                    boundsMax,
                    minimumNormalDot,
                    minimumDepth,
                    maximumDepth,
                    Mathf.Clamp(activeCellProjectionSamples, 8, 64),
                    starts,
                    ends,
                    normals) &&
                starts.Count == normals.Count)
            {
                return true;
            }

            BuildProjectedSurfaceOutlineFromClippedTriangles(
                candidates,
                origin,
                normal,
                axisU,
                axisV,
                clippingPolygon,
                minimumNormalDot,
                minimumDepth,
                maximumDepth,
                starts,
                ends,
                normals);
            if (starts.Count == 0)
            {
                starts.Clear();
                ends.Clear();
                normals.Clear();
                AddProjectedSurfaceCreaseFallback(
                    candidates,
                    origin,
                    normal,
                    axisU,
                    axisV,
                    clippingPolygon,
                    minimumNormalDot,
                    minimumDepth,
                    maximumDepth,
                    starts,
                    ends,
                    normals);
                if (starts.Count > 0)
                {
                    return starts.Count == normals.Count;
                }

                starts.Clear();
                ends.Clear();
                normals.Clear();
                return false;
            }

            return starts.Count > 0 && starts.Count == normals.Count;
        }

        private static List<Vector2> BuildHoverProjectionPolygon(
            GridSurfaceHit hit,
            List<MeshFilter> candidates,
            Vector3 origin,
            Vector3 normal,
            Vector3 axisU,
            Vector3 axisV)
        {
            if (hit.PlacedCell != null && candidates.Count > 0)
            {
                var projected = new List<Vector2>();
                for (var filterIndex = 0; filterIndex < candidates.Count; filterIndex++)
                {
                    var filter = candidates[filterIndex];
                    var mesh = filter != null ? filter.sharedMesh : null;
                    if (mesh == null)
                    {
                        continue;
                    }

                    var vertices = mesh.vertices;
                    for (var vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
                    {
                        var world = filter.transform.TransformPoint(vertices[vertexIndex]);
                        if (Vector3.Dot(origin - world, normal) < -0.01f)
                        {
                            continue;
                        }

                        AddUniqueProjectedPoint(projected, ProjectToHoverPlane(world, origin, axisU, axisV), 0.01f);
                    }
                }

                var hull = BuildConvexHull(projected);
                if (hull.Count >= 3)
                {
                    if (SignedPolygonArea(hull) < 0f)
                    {
                        hull.Reverse();
                    }
                    return hull;
                }
            }

            var clippingPolygon = new List<Vector2>(4);
            for (var index = 0; index < 4; index++)
            {
                clippingPolygon.Add(ProjectToHoverPlane(hit.Corners[index], origin, axisU, axisV));
            }
            if (SignedPolygonArea(clippingPolygon) < 0f)
            {
                clippingPolygon.Reverse();
            }

            return clippingPolygon;
        }

        private static bool TryBuildConnectedProjectedSurfaceSegments(
            List<MeshFilter> candidates,
            Vector3 hoverPoint,
            Vector3 hoverNormal,
            Vector3 origin,
            Vector3 axisU,
            Vector3 axisV,
            float minimumNormalDot,
            float minimumDepth,
            float maximumDepth,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            var rayOrigin = hoverPoint + hoverNormal * 0.02f;
            var rayDirection = -hoverNormal;
            var seedFilterIndex = -1;
            var seedTriangle = -1;
            var nearest = float.MaxValue;
            for (var filterIndex = 0; filterIndex < candidates.Count; filterIndex++)
            {
                var filter = candidates[filterIndex];
                var mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null)
                {
                    continue;
                }

                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (var triangleIndex = 0; triangleIndex + 2 < triangles.Length; triangleIndex += 3)
                {
                    var a = filter.transform.TransformPoint(vertices[triangles[triangleIndex]]);
                    var b = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 1]]);
                    var c = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 2]]);
                    var triangleNormal = Vector3.Cross(b - a, c - a);
                    if (triangleNormal.sqrMagnitude < 0.000001f)
                    {
                        continue;
                    }
                    if (!TryOrientProjectedNormal(triangleNormal.normalized, hoverNormal, minimumNormalDot, out triangleNormal))
                    {
                        continue;
                    }

                    float distance;
                    if (!RayTriangle(rayOrigin, rayDirection, a, b, c, out distance) ||
                        distance <= minimumDepth ||
                        distance > maximumDepth ||
                        distance >= nearest)
                    {
                        continue;
                    }

                    nearest = distance;
                    seedFilterIndex = filterIndex;
                    seedTriangle = triangleIndex / 3;
                }
            }

            if (seedFilterIndex < 0 || seedTriangle < 0)
            {
                return false;
            }

            BuildConnectedSurfaceSegmentsForFilter(
                candidates[seedFilterIndex],
                seedTriangle,
                hoverNormal,
                origin,
                axisU,
                axisV,
                minimumNormalDot,
                starts,
                ends,
                normals);

            if (starts.Count == 0)
            {
                return false;
            }

            var tolerance = CalculateProjectedSegmentTolerance(starts, ends, origin, axisU, axisV);
            if (ProjectedSegmentsFormSimpleFourSidedLoop(starts, ends, origin, axisU, axisV, new Vector2(tolerance, tolerance)))
            {
                starts.Clear();
                ends.Clear();
                normals.Clear();
                return false;
            }

            return starts.Count == normals.Count;
        }

        private static bool TryBuildProjectedSurfaceSampledRegionSegments(
            List<MeshFilter> candidates,
            Vector3 origin,
            Vector3 hoverNormal,
            Vector3 axisU,
            Vector3 axisV,
            List<Vector2> clippingPolygon,
            Vector2 boundsMin,
            Vector2 boundsMax,
            float minimumNormalDot,
            float minimumDepth,
            float maximumDepth,
            int sampleCount,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            var selected = new HashSet<int>[candidates.Count];
            for (var index = 0; index < selected.Length; index++)
            {
                selected[index] = new HashSet<int>();
            }

            var width = boundsMax.x - boundsMin.x;
            var height = boundsMax.y - boundsMin.y;
            if (width <= 0.000001f || height <= 0.000001f)
            {
                return false;
            }

            var step = new Vector2(width / sampleCount, height / sampleCount);
            for (var y = 0; y < sampleCount; y++)
            {
                for (var x = 0; x < sampleCount; x++)
                {
                    var sample = new Vector2(
                        boundsMin.x + (x + 0.5f) * step.x,
                        boundsMin.y + (y + 0.5f) * step.y);
                    if (!PointInsideProjectedPolygon(sample, clippingPolygon))
                    {
                        continue;
                    }

                    CollectNearestProjectedSurfaceRayTriangle(
                        candidates,
                        origin + axisU * sample.x + axisV * sample.y,
                        hoverNormal,
                        minimumNormalDot,
                        minimumDepth,
                        maximumDepth,
                        selected);
                }
            }

            var anySelected = false;
            for (var filterIndex = 0; filterIndex < candidates.Count; filterIndex++)
            {
                if (selected[filterIndex].Count == 0)
                {
                    continue;
                }

                anySelected = true;
                BuildSelectedSurfaceSegmentsForFilter(
                    candidates[filterIndex],
                    selected[filterIndex],
                    starts,
                    ends,
                    normals);
            }

            if (!anySelected || starts.Count == 0 || starts.Count != normals.Count)
            {
                starts.Clear();
                ends.Clear();
                normals.Clear();
                return false;
            }

            var tolerance = CalculateProjectedSegmentTolerance(starts, ends, origin, axisU, axisV);
            if (ProjectedSegmentsFormSimpleFourSidedLoop(starts, ends, origin, axisU, axisV, new Vector2(tolerance, tolerance)))
            {
                starts.Clear();
                ends.Clear();
                normals.Clear();
                return false;
            }

            return true;
        }

        private static void CollectNearestProjectedSurfaceRayTriangle(
            List<MeshFilter> candidates,
            Vector3 hoverPoint,
            Vector3 hoverNormal,
            float minimumNormalDot,
            float minimumDepth,
            float maximumDepth,
            HashSet<int>[] selected)
        {
            var rayOrigin = hoverPoint + hoverNormal * 0.02f;
            var rayDirection = -hoverNormal;
            var bestFilterIndex = -1;
            var bestTriangle = -1;
            var nearest = float.MaxValue;
            for (var filterIndex = 0; filterIndex < candidates.Count; filterIndex++)
            {
                var filter = candidates[filterIndex];
                var mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null)
                {
                    continue;
                }

                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (var triangleIndex = 0; triangleIndex + 2 < triangles.Length; triangleIndex += 3)
                {
                    var a = filter.transform.TransformPoint(vertices[triangles[triangleIndex]]);
                    var b = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 1]]);
                    var c = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 2]]);
                    var triangleNormal = Vector3.Cross(b - a, c - a);
                    if (triangleNormal.sqrMagnitude < 0.000001f)
                    {
                        continue;
                    }
                    if (!TryOrientProjectedNormal(triangleNormal.normalized, hoverNormal, minimumNormalDot, out triangleNormal))
                    {
                        continue;
                    }

                    float distance;
                    if (!RayTriangle(rayOrigin, rayDirection, a, b, c, out distance) ||
                        distance <= minimumDepth ||
                        distance > maximumDepth ||
                        distance >= nearest)
                    {
                        continue;
                    }

                    nearest = distance;
                    bestFilterIndex = filterIndex;
                    bestTriangle = triangleIndex / 3;
                }
            }

            if (bestFilterIndex >= 0 && bestTriangle >= 0)
            {
                selected[bestFilterIndex].Add(bestTriangle);
            }
        }

        private static void BuildSelectedSurfaceSegmentsForFilter(
            MeshFilter filter,
            HashSet<int> selectedTriangles,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || selectedTriangles.Count == 0)
            {
                return;
            }

            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var triangleCount = triangles.Length / 3;
            var selected = new bool[triangleCount];
            foreach (var triangle in selectedTriangles)
            {
                if (triangle >= 0 && triangle < triangleCount)
                {
                    selected[triangle] = true;
                }
            }

            BuildSegmentsForSelectedTriangleMask(filter, selected, starts, ends, normals);
        }

        private static void BuildConnectedSurfaceSegmentsForFilter(
            MeshFilter filter,
            int seedTriangle,
            Vector3 hoverNormal,
            Vector3 origin,
            Vector3 axisU,
            Vector3 axisV,
            float minimumNormalDot,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
            {
                return;
            }

            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var triangleCount = triangles.Length / 3;
            if (seedTriangle < 0 || seedTriangle >= triangleCount)
            {
                return;
            }

            var accepted = new bool[triangleCount];
            var selected = new bool[triangleCount];
            var triA = new Vector3[triangleCount];
            var triB = new Vector3[triangleCount];
            var triC = new Vector3[triangleCount];
            var triNormals = new Vector3[triangleCount];
            var edgeTriangles = new Dictionary<string, List<int>>();
            for (var triangle = 0; triangle < triangleCount; triangle++)
            {
                var baseIndex = triangle * 3;
                var a = filter.transform.TransformPoint(vertices[triangles[baseIndex]]);
                var b = filter.transform.TransformPoint(vertices[triangles[baseIndex + 1]]);
                var c = filter.transform.TransformPoint(vertices[triangles[baseIndex + 2]]);
                var triangleNormal = Vector3.Cross(b - a, c - a);
                if (triangleNormal.sqrMagnitude < 0.000001f)
                {
                    continue;
                }
                triangleNormal.Normalize();

                triA[triangle] = a;
                triB[triangle] = b;
                triC[triangle] = c;
                accepted[triangle] = TryOrientProjectedNormal(triangleNormal, hoverNormal, minimumNormalDot, out var orientedNormal);
                triNormals[triangle] = orientedNormal;
                if (!accepted[triangle])
                {
                    continue;
                }

                RegisterTriangleEdge(edgeTriangles, a, b, triangle);
                RegisterTriangleEdge(edgeTriangles, b, c, triangle);
                RegisterTriangleEdge(edgeTriangles, c, a, triangle);
            }

            if (!accepted[seedTriangle])
            {
                return;
            }

            var queue = new Queue<int>();
            selected[seedTriangle] = true;
            queue.Enqueue(seedTriangle);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                EnqueueConnectedTriangles(edgeTriangles, selected, accepted, triA[current], triB[current], current, queue);
                EnqueueConnectedTriangles(edgeTriangles, selected, accepted, triB[current], triC[current], current, queue);
                EnqueueConnectedTriangles(edgeTriangles, selected, accepted, triC[current], triA[current], current, queue);
            }

            const float creaseAngle = 25f;
            var creaseDot = Mathf.Cos(creaseAngle * Mathf.Deg2Rad);
            BuildSegmentsForSelectedTriangleMask(filter, selected, starts, ends, normals);
        }

        private static void BuildSegmentsForSelectedTriangleMask(
            MeshFilter filter,
            bool[] selected,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || selected == null)
            {
                return;
            }

            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var triangleCount = Mathf.Min(selected.Length, triangles.Length / 3);
            var triA = new Vector3[triangleCount];
            var triB = new Vector3[triangleCount];
            var triC = new Vector3[triangleCount];
            var triNormals = new Vector3[triangleCount];
            var edgeTriangles = new Dictionary<string, List<int>>();
            for (var triangle = 0; triangle < triangleCount; triangle++)
            {
                var baseIndex = triangle * 3;
                var a = filter.transform.TransformPoint(vertices[triangles[baseIndex]]);
                var b = filter.transform.TransformPoint(vertices[triangles[baseIndex + 1]]);
                var c = filter.transform.TransformPoint(vertices[triangles[baseIndex + 2]]);
                var triangleNormal = Vector3.Cross(b - a, c - a);
                if (triangleNormal.sqrMagnitude < 0.000001f)
                {
                    continue;
                }
                triangleNormal.Normalize();

                triA[triangle] = a;
                triB[triangle] = b;
                triC[triangle] = c;
                triNormals[triangle] = triangleNormal;

                RegisterTriangleEdge(edgeTriangles, a, b, triangle);
                RegisterTriangleEdge(edgeTriangles, b, c, triangle);
                RegisterTriangleEdge(edgeTriangles, c, a, triangle);
            }

            const float creaseAngle = 25f;
            var creaseDot = Mathf.Cos(creaseAngle * Mathf.Deg2Rad);
            for (var triangle = 0; triangle < triangleCount; triangle++)
            {
                if (!selected[triangle])
                {
                    continue;
                }

                AddConnectedRegionEdge(edgeTriangles, selected, triA[triangle], triB[triangle], triNormals[triangle], starts, ends, normals);
                AddConnectedRegionEdge(edgeTriangles, selected, triB[triangle], triC[triangle], triNormals[triangle], starts, ends, normals);
                AddConnectedRegionEdge(edgeTriangles, selected, triC[triangle], triA[triangle], triNormals[triangle], starts, ends, normals);

                AddConnectedRegionCrease(edgeTriangles, selected, triA[triangle], triB[triangle], triNormals, creaseDot, starts, ends, normals);
                AddConnectedRegionCrease(edgeTriangles, selected, triB[triangle], triC[triangle], triNormals, creaseDot, starts, ends, normals);
                AddConnectedRegionCrease(edgeTriangles, selected, triC[triangle], triA[triangle], triNormals, creaseDot, starts, ends, normals);
            }
        }

        private static float CalculateProjectedSegmentTolerance(
            List<Vector3> starts,
            List<Vector3> ends,
            Vector3 origin,
            Vector3 axisU,
            Vector3 axisV)
        {
            var min = ProjectToHoverPlane(starts[0], origin, axisU, axisV);
            var max = min;
            for (var index = 0; index < starts.Count; index++)
            {
                var a = ProjectToHoverPlane(starts[index], origin, axisU, axisV);
                var b = ProjectToHoverPlane(ends[index], origin, axisU, axisV);
                min = Vector2.Min(min, Vector2.Min(a, b));
                max = Vector2.Max(max, Vector2.Max(a, b));
            }

            return Mathf.Max(0.01f, Mathf.Max(max.x - min.x, max.y - min.y) * 0.01f);
        }

        private static void RegisterTriangleEdge(Dictionary<string, List<int>> edgeTriangles, Vector3 a, Vector3 b, int triangle)
        {
            var key = EdgeKey(a, b);
            List<int> triangles;
            if (!edgeTriangles.TryGetValue(key, out triangles))
            {
                triangles = new List<int>();
                edgeTriangles[key] = triangles;
            }
            triangles.Add(triangle);
        }

        private static void EnqueueConnectedTriangles(
            Dictionary<string, List<int>> edgeTriangles,
            bool[] selected,
            bool[] accepted,
            Vector3 a,
            Vector3 b,
            int current,
            Queue<int> queue)
        {
            List<int> neighbors;
            if (!edgeTriangles.TryGetValue(EdgeKey(a, b), out neighbors))
            {
                return;
            }

            for (var index = 0; index < neighbors.Count; index++)
            {
                var neighbor = neighbors[index];
                if (neighbor == current || selected[neighbor] || !accepted[neighbor])
                {
                    continue;
                }

                selected[neighbor] = true;
                queue.Enqueue(neighbor);
            }
        }

        private static void AddConnectedRegionEdge(
            Dictionary<string, List<int>> edgeTriangles,
            bool[] selected,
            Vector3 a,
            Vector3 b,
            Vector3 normal,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            List<int> neighbors;
            if (!edgeTriangles.TryGetValue(EdgeKey(a, b), out neighbors))
            {
                return;
            }

            var selectedCount = 0;
            for (var index = 0; index < neighbors.Count; index++)
            {
                if (selected[neighbors[index]])
                {
                    selectedCount++;
                }
            }
            if (selectedCount > 1)
            {
                return;
            }

            AddUniqueWorldSegment(a, b, normal, starts, ends, normals);
        }

        private static void AddConnectedRegionCrease(
            Dictionary<string, List<int>> edgeTriangles,
            bool[] selected,
            Vector3 a,
            Vector3 b,
            Vector3[] triNormals,
            float creaseDot,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            List<int> neighbors;
            if (!edgeTriangles.TryGetValue(EdgeKey(a, b), out neighbors) || neighbors.Count < 2)
            {
                return;
            }

            var first = -1;
            var second = -1;
            for (var index = 0; index < neighbors.Count; index++)
            {
                if (!selected[neighbors[index]])
                {
                    continue;
                }
                if (first < 0) first = neighbors[index];
                else
                {
                    second = neighbors[index];
                    break;
                }
            }
            if (first < 0 || second < 0 || Vector3.Dot(triNormals[first], triNormals[second]) >= creaseDot)
            {
                return;
            }

            AddUniqueWorldSegment(a, b, (triNormals[first] + triNormals[second]).normalized, starts, ends, normals);
        }

        private static void AddUniqueWorldSegment(
            Vector3 a,
            Vector3 b,
            Vector3 normal,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            if ((b - a).sqrMagnitude < 0.000001f)
            {
                return;
            }

            var key = EdgeKey(a, b);
            for (var index = 0; index < starts.Count; index++)
            {
                if (string.Equals(EdgeKey(starts[index], ends[index]), key, StringComparison.Ordinal))
                {
                    return;
                }
            }

            starts.Add(a);
            ends.Add(b);
            normals.Add(normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up);
        }

        private static string EdgeKey(Vector3 a, Vector3 b)
        {
            var aKey = QuantizedWorldPointKey(a);
            var bKey = QuantizedWorldPointKey(b);
            return string.CompareOrdinal(aKey, bKey) < 0 ? aKey + "|" + bKey : bKey + "|" + aKey;
        }

        private static List<Vector2> BuildConvexHull(List<Vector2> points)
        {
            var hull = new List<Vector2>();
            if (points == null || points.Count < 3)
            {
                return hull;
            }

            points.Sort(CompareProjectedPoints);
            var lower = new List<Vector2>();
            for (var index = 0; index < points.Count; index++)
            {
                while (lower.Count >= 2 && Cross(lower[lower.Count - 2], lower[lower.Count - 1], points[index]) <= 0f)
                {
                    lower.RemoveAt(lower.Count - 1);
                }
                lower.Add(points[index]);
            }

            var upper = new List<Vector2>();
            for (var index = points.Count - 1; index >= 0; index--)
            {
                while (upper.Count >= 2 && Cross(upper[upper.Count - 2], upper[upper.Count - 1], points[index]) <= 0f)
                {
                    upper.RemoveAt(upper.Count - 1);
                }
                upper.Add(points[index]);
            }

            lower.RemoveAt(lower.Count - 1);
            upper.RemoveAt(upper.Count - 1);
            hull.AddRange(lower);
            hull.AddRange(upper);
            return hull;
        }

        private static int CompareProjectedPoints(Vector2 a, Vector2 b)
        {
            var xCompare = a.x.CompareTo(b.x);
            return xCompare != 0 ? xCompare : a.y.CompareTo(b.y);
        }

        private static float Cross(Vector2 origin, Vector2 a, Vector2 b)
        {
            return (a.x - origin.x) * (b.y - origin.y) - (a.y - origin.y) * (b.x - origin.x);
        }

        private float CalculateHoverProjectionMinimumDepth(GridSurfaceHit hit, Vector3 origin, Vector3 normal)
        {
            if (hit.PlacedCell == null)
            {
                return hit.IsPillar ? 0f : 0.04f;
            }

            Vector3[] placedCellCorners;
            if (!TryGetPlacedCellCorners(hit.PlacedCell, out placedCellCorners))
            {
                return 0.04f;
            }

            var deepest = 0f;
            for (var index = 0; index < placedCellCorners.Length; index++)
            {
                deepest = Mathf.Max(deepest, Vector3.Dot(origin - placedCellCorners[index], normal));
            }

            return Mathf.Clamp(deepest * 0.14f, 0.08f, 0.35f);
        }

        private bool TryGetPlacedCellCorners(GeneratedPlacedCellSurface placedCell, out Vector3[] corners)
        {
            corners = null;
            if (placedCell == null)
            {
                return false;
            }

            int quadId;
            int tileX;
            int tileZ;
            int band;
            if (!TryParseUnifiedCellKey(placedCell.PlacementKey, out quadId, out tileX, out tileZ, out band))
            {
                return false;
            }

            Quad sourceQuad;
            if (!TryFindQuadById(quadId, out sourceQuad))
            {
                return false;
            }

            return TryBuildUnifiedCellCorners(
                sourceQuad,
                tileX,
                tileZ,
                band,
                BandOverlapsWaterSurface(band),
                out corners);
        }

        private static bool ProjectedSegmentsAreRectangularFace(
            List<Vector3> starts,
            List<Vector3> ends,
            Vector3 origin,
            Vector3 axisU,
            Vector3 axisV,
            Vector2 boundsMin,
            Vector2 boundsMax,
            Vector2 cellSize)
        {
            if (starts.Count < 4 || starts.Count != ends.Count)
            {
                return false;
            }

            if (ProjectedSegmentsFormSimpleFourSidedLoop(starts, ends, origin, axisU, axisV, cellSize))
            {
                return true;
            }

            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            var projected = new List<Vector2>(starts.Count * 2);
            for (var index = 0; index < starts.Count; index++)
            {
                var a = ProjectToHoverPlane(starts[index], origin, axisU, axisV);
                var b = ProjectToHoverPlane(ends[index], origin, axisU, axisV);
                projected.Add(a);
                projected.Add(b);
                min = Vector2.Min(min, Vector2.Min(a, b));
                max = Vector2.Max(max, Vector2.Max(a, b));
            }

            var tolerance = Mathf.Max(cellSize.x, cellSize.y) * 1.5f;

            for (var index = 0; index < projected.Count; index++)
            {
                var point = projected[index];
                var onRectEdge =
                    Mathf.Abs(point.x - min.x) <= tolerance ||
                    Mathf.Abs(point.x - max.x) <= tolerance ||
                    Mathf.Abs(point.y - min.y) <= tolerance ||
                    Mathf.Abs(point.y - max.y) <= tolerance;
                if (!onRectEdge)
                {
                    return false;
                }
            }

            var width = max.x - min.x;
            var height = max.y - min.y;
            if (width <= tolerance || height <= tolerance)
            {
                return false;
            }

            return true;
        }

        private static bool ProjectedSegmentsFormSimpleFourSidedLoop(
            List<Vector3> starts,
            List<Vector3> ends,
            Vector3 origin,
            Vector3 axisU,
            Vector3 axisV,
            Vector2 cellSize)
        {
            var tolerance = Mathf.Max(cellSize.x, cellSize.y) * 1.5f;
            var unique = new List<Vector2>();
            for (var index = 0; index < starts.Count; index++)
            {
                AddUniqueProjectedPoint(unique, ProjectToHoverPlane(starts[index], origin, axisU, axisV), tolerance);
                AddUniqueProjectedPoint(unique, ProjectToHoverPlane(ends[index], origin, axisU, axisV), tolerance);
                if (unique.Count > 4)
                {
                    return false;
                }
            }

            if (unique.Count != 4)
            {
                return false;
            }

            var edgeUse = new int[4];
            for (var line = 0; line < starts.Count; line++)
            {
                var a = FindProjectedPointIndex(unique, ProjectToHoverPlane(starts[line], origin, axisU, axisV), tolerance);
                var b = FindProjectedPointIndex(unique, ProjectToHoverPlane(ends[line], origin, axisU, axisV), tolerance);
                if (a < 0 || b < 0 || a == b)
                {
                    return false;
                }
                edgeUse[a]++;
                edgeUse[b]++;
            }

            for (var index = 0; index < edgeUse.Length; index++)
            {
                if (edgeUse[index] != 2)
                {
                    return false;
                }
            }

            return true;
        }

        private static void AddUniqueProjectedPoint(List<Vector2> points, Vector2 point, float tolerance)
        {
            if (FindProjectedPointIndex(points, point, tolerance) >= 0)
            {
                return;
            }

            points.Add(point);
        }

        private static int FindProjectedPointIndex(List<Vector2> points, Vector2 point, float tolerance)
        {
            var toleranceSqr = tolerance * tolerance;
            for (var index = 0; index < points.Count; index++)
            {
                if ((points[index] - point).sqrMagnitude <= toleranceSqr)
                {
                    return index;
                }
            }

            return -1;
        }

        private static bool ProjectedSegmentNormalsMatchHoverFace(List<Vector3> normals, Vector3 hoverNormal)
        {
            if (normals.Count == 0)
            {
                return true;
            }

            var minimumDot = Mathf.Cos(8f * Mathf.Deg2Rad);
            for (var index = 0; index < normals.Count; index++)
            {
                if (normals[index].sqrMagnitude < 0.000001f)
                {
                    continue;
                }

                if (Vector3.Dot(normals[index].normalized, hoverNormal) < minimumDot)
                {
                    return false;
                }
            }

            return true;
        }

        private List<MeshFilter> GatherProjectionMeshCandidates(GridSurfaceHit hit)
        {
            var candidates = new List<MeshFilter>();
            if (hit.PlacedCell != null)
            {
                AddProjectionVolumeCandidate(candidates, hit.PlacedCell.GetComponent<MeshFilter>());
                var childFilters = hit.PlacedCell.GetComponentsInChildren<MeshFilter>(true);
                for (var index = 0; index < childFilters.Length; index++)
                {
                    var filter = childFilters[index];
                    if (filter == null || filter.transform == hit.PlacedCell.transform)
                    {
                        continue;
                    }

                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (renderer == null || !renderer.enabled || filter.sharedMesh == null ||
                        IsProjectionPlaneOnlyMesh(filter.sharedMesh))
                    {
                        continue;
                    }

                    candidates.Add(filter);
                }
            }
            else
            {
                if (hit.Collider != null)
                {
                    AddProjectionVolumeCandidate(candidates, hit.Collider.GetComponent<MeshFilter>());
                }
                if (hit.IsPillar && pillarBuildingTilesObject != null)
                {
                    AddChildProjectionVolumeCandidates(candidates, pillarBuildingTilesObject.transform);
                }
                foreach (var entry in placedCells)
                {
                    var placed = entry.Value;
                    if (placed == null)
                    {
                        continue;
                    }

                    AddProjectionVolumeCandidate(candidates, placed.GetComponent<MeshFilter>());
                    var childFilters = placed.GetComponentsInChildren<MeshFilter>(true);
                    for (var index = 0; index < childFilters.Length; index++)
                    {
                        var filter = childFilters[index];
                        if (filter == null || filter.transform == placed.transform)
                        {
                            continue;
                        }

                        var renderer = filter.GetComponent<MeshRenderer>();
                        if (renderer == null || !renderer.enabled || filter.sharedMesh == null ||
                            IsProjectionPlaneOnlyMesh(filter.sharedMesh))
                        {
                            continue;
                        }

                        candidates.Add(filter);
                    }
                }
            }

            return candidates;
        }

        private static void AddChildProjectionVolumeCandidates(List<MeshFilter> candidates, Transform root)
        {
            if (root == null)
            {
                return;
            }

            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (var index = 0; index < filters.Length; index++)
            {
                var filter = filters[index];
                var renderer = filter != null ? filter.GetComponent<MeshRenderer>() : null;
                if (renderer == null || !renderer.enabled || filter.sharedMesh == null ||
                    IsProjectionPlaneOnlyMesh(filter.sharedMesh))
                {
                    continue;
                }

                candidates.Add(filter);
            }
        }

        private static void AddProjectionVolumeCandidate(List<MeshFilter> candidates, MeshFilter filter)
        {
            if (filter == null || filter.sharedMesh == null || IsProjectionPlaneOnlyMesh(filter.sharedMesh))
            {
                return;
            }

            candidates.Add(filter);
        }

        private static void BuildProjectedSurfaceBoundary(
            List<MeshFilter> candidates,
            Vector3 origin,
            Vector3 normal,
            Vector3 axisU,
            Vector3 axisV,
            List<Vector2> clippingPolygon,
            Vector2 boundsMin,
            Vector2 boundsMax,
            float minimumNormalDot,
            float minimumDepth,
            float maximumDepth,
            int sampleCount,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            var width = boundsMax.x - boundsMin.x;
            var height = boundsMax.y - boundsMin.y;
            if (width <= 0.000001f || height <= 0.000001f || sampleCount < 2)
            {
                return;
            }

            var samples = new ProjectedSurfaceSample[sampleCount, sampleCount];
            var step = new Vector2(width / sampleCount, height / sampleCount);
            for (var y = 0; y < sampleCount; y++)
            {
                for (var x = 0; x < sampleCount; x++)
                {
                    var sample = new Vector2(
                        boundsMin.x + (x + 0.5f) * step.x,
                        boundsMin.y + (y + 0.5f) * step.y);
                    if (!PointInsideProjectedPolygon(sample, clippingPolygon))
                    {
                        continue;
                    }

                    var hoverPoint = origin + axisU * sample.x + axisV * sample.y;
                    Vector3 hitPoint;
                    Vector3 hitNormal;
                    if (!TryProjectSurfaceHit(candidates, hoverPoint, normal, minimumNormalDot, minimumDepth, maximumDepth, out hitPoint, out hitNormal))
                    {
                        continue;
                    }

                    samples[x, y] = new ProjectedSurfaceSample
                    {
                        Accepted = true,
                        Point = hitPoint,
                        Normal = hitNormal
                    };
                }
            }

            if (ProjectedSurfaceSamplesFillRectangle(samples, sampleCount))
            {
                AddProjectedSurfaceCreaseFallback(
                    candidates,
                    origin,
                    normal,
                    axisU,
                    axisV,
                    clippingPolygon,
                    minimumNormalDot,
                    minimumDepth,
                    maximumDepth,
                    starts,
                    ends,
                    normals);
                return;
            }

            for (var y = 0; y < sampleCount; y++)
            {
                for (var x = 0; x < sampleCount; x++)
                {
                    if (!samples[x, y].Accepted)
                    {
                        continue;
                    }

                    var min = new Vector2(boundsMin.x + x * step.x, boundsMin.y + y * step.y);
                    var max = min + step;
                    if (y == 0 || !samples[x, y - 1].Accepted)
                    {
                        AddProjectedSurfaceBoundaryEdge(candidates, origin, normal, axisU, axisV, minimumNormalDot, minimumDepth, maximumDepth, min, new Vector2(max.x, min.y), samples[x, y], starts, ends, normals);
                    }

                    if (x == sampleCount - 1 || !samples[x + 1, y].Accepted)
                    {
                        AddProjectedSurfaceBoundaryEdge(candidates, origin, normal, axisU, axisV, minimumNormalDot, minimumDepth, maximumDepth, new Vector2(max.x, min.y), max, samples[x, y], starts, ends, normals);
                    }

                    if (y == sampleCount - 1 || !samples[x, y + 1].Accepted)
                    {
                        AddProjectedSurfaceBoundaryEdge(candidates, origin, normal, axisU, axisV, minimumNormalDot, minimumDepth, maximumDepth, max, new Vector2(min.x, max.y), samples[x, y], starts, ends, normals);
                    }

                    if (x == 0 || !samples[x - 1, y].Accepted)
                    {
                        AddProjectedSurfaceBoundaryEdge(candidates, origin, normal, axisU, axisV, minimumNormalDot, minimumDepth, maximumDepth, new Vector2(min.x, max.y), min, samples[x, y], starts, ends, normals);
                    }
                }
            }
        }

        private static void BuildProjectedSurfaceOutlineFromClippedTriangles(
            List<MeshFilter> candidates,
            Vector3 origin,
            Vector3 normal,
            Vector3 axisU,
            Vector3 axisV,
            List<Vector2> clippingPolygon,
            float minimumNormalDot,
            float minimumDepth,
            float maximumDepth,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            var edgeStarts = new Dictionary<string, Vector3>();
            var edgeEnds = new Dictionary<string, Vector3>();
            var edgeNormals = new Dictionary<string, List<Vector3>>();
            for (var filterIndex = 0; filterIndex < candidates.Count; filterIndex++)
            {
                var filter = candidates[filterIndex];
                var mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null)
                {
                    continue;
                }

                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (var triangleIndex = 0; triangleIndex + 2 < triangles.Length; triangleIndex += 3)
                {
                    var a = filter.transform.TransformPoint(vertices[triangles[triangleIndex]]);
                    var b = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 1]]);
                    var c = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 2]]);
                    var triangleNormal = Vector3.Cross(b - a, c - a);
                    if (triangleNormal.sqrMagnitude < 0.000001f)
                    {
                        continue;
                    }
                    if (!TryOrientProjectedNormal(triangleNormal.normalized, normal, minimumNormalDot, out triangleNormal))
                    {
                        continue;
                    }

                    var polygon = new List<Vector3>(3) { a, b, c };
                    ClipProjectedSurfacePolygon(polygon, origin, normal, axisU, axisV, clippingPolygon, minimumDepth, maximumDepth);
                    if (polygon.Count < 3)
                    {
                        continue;
                    }

                    for (var index = 0; index < polygon.Count; index++)
                    {
                        RegisterCreaseCandidateEdge(
                            edgeStarts,
                            edgeEnds,
                            edgeNormals,
                            polygon[index],
                            polygon[(index + 1) % polygon.Count],
                            triangleNormal);
                    }
                }
            }

            foreach (var pair in edgeStarts)
            {
                List<Vector3> edgeNormalList;
                if (!edgeNormals.TryGetValue(pair.Key, out edgeNormalList) || edgeNormalList.Count != 1)
                {
                    continue;
                }

                Vector3 end;
                if (!edgeEnds.TryGetValue(pair.Key, out end) || (end - pair.Value).sqrMagnitude < 0.000001f)
                {
                    continue;
                }

                starts.Add(pair.Value);
                ends.Add(end);
                normals.Add(edgeNormalList[0]);
            }
        }

        private static void ClipProjectedSurfacePolygon(
            List<Vector3> polygon,
            Vector3 origin,
            Vector3 normal,
            Vector3 axisU,
            Vector3 axisV,
            List<Vector2> clippingPolygon,
            float minimumDepth,
            float maximumDepth)
        {
            ClipWorldPolygonByValue(
                polygon,
                delegate(Vector3 point)
                {
                    return Vector3.Dot(origin - point, normal) - minimumDepth;
                });
            ClipWorldPolygonByValue(
                polygon,
                delegate(Vector3 point)
                {
                    return maximumDepth - Vector3.Dot(origin - point, normal);
                });

            for (var edgeIndex = 0; edgeIndex < clippingPolygon.Count && polygon.Count >= 3; edgeIndex++)
            {
                var clipA = clippingPolygon[edgeIndex];
                var clipB = clippingPolygon[(edgeIndex + 1) % clippingPolygon.Count];
                var clipEdge = clipB - clipA;
                ClipWorldPolygonByValue(
                    polygon,
                    delegate(Vector3 point)
                    {
                        var projected = ProjectToHoverPlane(point, origin, axisU, axisV);
                        var toPoint = projected - clipA;
                        return clipEdge.x * toPoint.y - clipEdge.y * toPoint.x;
                    });
            }
        }

        private static void ClipWorldPolygonByValue(List<Vector3> polygon, Func<Vector3, float> signedDistance)
        {
            const float epsilon = 0.00001f;
            if (polygon.Count == 0)
            {
                return;
            }

            var input = new List<Vector3>(polygon);
            polygon.Clear();
            var previous = input[input.Count - 1];
            var previousValue = signedDistance(previous);
            var previousInside = previousValue >= -epsilon;
            for (var index = 0; index < input.Count; index++)
            {
                var current = input[index];
                var currentValue = signedDistance(current);
                var currentInside = currentValue >= -epsilon;
                if (currentInside != previousInside)
                {
                    var denominator = previousValue - currentValue;
                    var t = Mathf.Abs(denominator) > 0.000001f ? previousValue / denominator : 0f;
                    polygon.Add(Vector3.Lerp(previous, current, Mathf.Clamp01(t)));
                }
                if (currentInside)
                {
                    polygon.Add(current);
                }

                previous = current;
                previousValue = currentValue;
                previousInside = currentInside;
            }
        }

        private struct ProjectedSurfaceSample
        {
            public bool Accepted;
            public Vector3 Point;
            public Vector3 Normal;
        }

        private static bool ProjectedSurfaceSamplesFillRectangle(ProjectedSurfaceSample[,] samples, int sampleCount)
        {
            var acceptedCount = 0;
            var minX = sampleCount;
            var minY = sampleCount;
            var maxX = -1;
            var maxY = -1;
            for (var y = 0; y < sampleCount; y++)
            {
                for (var x = 0; x < sampleCount; x++)
                {
                    if (!samples[x, y].Accepted)
                    {
                        continue;
                    }

                    acceptedCount++;
                    minX = Mathf.Min(minX, x);
                    minY = Mathf.Min(minY, y);
                    maxX = Mathf.Max(maxX, x);
                    maxY = Mathf.Max(maxY, y);
                }
            }

            if (acceptedCount == 0 || minX > maxX || minY > maxY)
            {
                return false;
            }

            var boundingArea = (maxX - minX + 1) * (maxY - minY + 1);
            if (acceptedCount != boundingArea)
            {
                return false;
            }

            return minX == 0 && minY == 0 && maxX == sampleCount - 1 && maxY == sampleCount - 1;
        }

        private static void AddProjectedSurfaceCreaseFallback(
            List<MeshFilter> candidates,
            Vector3 origin,
            Vector3 hoverNormal,
            Vector3 axisU,
            Vector3 axisV,
            List<Vector2> clippingPolygon,
            float minimumNormalDot,
            float minimumDepth,
            float maximumDepth,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            const float creaseAngle = 25f;
            var creaseDot = Mathf.Cos(creaseAngle * Mathf.Deg2Rad);
            for (var filterIndex = 0; filterIndex < candidates.Count; filterIndex++)
            {
                var filter = candidates[filterIndex];
                var mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null)
                {
                    continue;
                }

                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                var edges = new Dictionary<string, ProjectedFeatureEdge>();
                for (var triangleIndex = 0; triangleIndex + 2 < triangles.Length; triangleIndex += 3)
                {
                    var a = filter.transform.TransformPoint(vertices[triangles[triangleIndex]]);
                    var b = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 1]]);
                    var c = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 2]]);
                    var triangleNormal = Vector3.Cross(b - a, c - a);
                    if (triangleNormal.sqrMagnitude < 0.000001f)
                    {
                        continue;
                    }
                    var accepted = TryOrientProjectedNormal(triangleNormal.normalized, hoverNormal, minimumNormalDot, out triangleNormal);

                    RegisterProjectedFeatureEdge(edges, a, b, triangleNormal, accepted);
                    RegisterProjectedFeatureEdge(edges, b, c, triangleNormal, accepted);
                    RegisterProjectedFeatureEdge(edges, c, a, triangleNormal, accepted);
                }

                foreach (var pair in edges)
                {
                    var edge = pair.Value;
                    if (edge.AcceptedCount == 0)
                    {
                        continue;
                    }

                    var isCrease = edge.AcceptedCount < edge.TotalCount || edge.TotalCount == 1;
                    for (var a = 0; a < edge.AcceptedNormals.Count && !isCrease; a++)
                    {
                        for (var b = a + 1; b < edge.AcceptedNormals.Count; b++)
                        {
                            if (Vector3.Dot(edge.AcceptedNormals[a], edge.AcceptedNormals[b]) < creaseDot)
                            {
                                isCrease = true;
                                break;
                            }
                        }
                    }
                    if (!isCrease)
                    {
                        continue;
                    }

                    if ((edge.End - edge.Start).sqrMagnitude < 0.000001f)
                    {
                        continue;
                    }
                    Vector3 clippedStart;
                    Vector3 clippedEnd;
                    if (!TryClipProjectedFeatureSegment(
                            edge.Start,
                            edge.End,
                            origin,
                            hoverNormal,
                            axisU,
                            axisV,
                            clippingPolygon,
                            minimumDepth,
                            maximumDepth,
                            out clippedStart,
                            out clippedEnd))
                    {
                        continue;
                    }

                    starts.Add(clippedStart);
                    ends.Add(clippedEnd);
                    normals.Add(CalculateProjectedFeatureEdgeNormal(edge));
                }
            }
        }

        private struct ProjectedFeatureEdge
        {
            public Vector3 Start;
            public Vector3 End;
            public int TotalCount;
            public int AcceptedCount;
            public List<Vector3> AllNormals;
            public List<Vector3> AcceptedNormals;
        }

        private static void RegisterProjectedFeatureEdge(
            Dictionary<string, ProjectedFeatureEdge> edges,
            Vector3 a,
            Vector3 b,
            Vector3 normal,
            bool accepted)
        {
            var aKey = QuantizedWorldPointKey(a);
            var bKey = QuantizedWorldPointKey(b);
            var key = string.CompareOrdinal(aKey, bKey) < 0 ? aKey + "|" + bKey : bKey + "|" + aKey;
            ProjectedFeatureEdge edge;
            if (!edges.TryGetValue(key, out edge))
            {
                edge = new ProjectedFeatureEdge
                {
                    Start = a,
                    End = b,
                    AllNormals = new List<Vector3>(),
                    AcceptedNormals = new List<Vector3>()
                };
            }

            edge.TotalCount++;
            edge.AllNormals.Add(normal);
            if (accepted)
            {
                edge.AcceptedCount++;
                edge.AcceptedNormals.Add(normal);
            }
            edges[key] = edge;
        }

        private static Vector3 CalculateProjectedFeatureEdgeNormal(ProjectedFeatureEdge edge)
        {
            var normal = Vector3.zero;
            for (var index = 0; index < edge.AllNormals.Count; index++)
            {
                normal += edge.AllNormals[index];
            }
            if (normal.sqrMagnitude > 0.000001f)
            {
                return normal.normalized;
            }

            for (var index = 0; index < edge.AcceptedNormals.Count; index++)
            {
                normal += edge.AcceptedNormals[index];
            }
            return normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up;
        }

        private static bool TryClipProjectedFeatureSegment(
            Vector3 start,
            Vector3 end,
            Vector3 origin,
            Vector3 hoverNormal,
            Vector3 axisU,
            Vector3 axisV,
            List<Vector2> clippingPolygon,
            float minimumDepth,
            float maximumDepth,
            out Vector3 clippedStart,
            out Vector3 clippedEnd)
        {
            clippedStart = start;
            clippedEnd = end;
            var segment = end - start;
            if (segment.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            var tMin = 0f;
            var tMax = 1f;
            if (!ClipSegmentByValue(ref tMin, ref tMax, start, segment, delegate(Vector3 point)
                {
                    return Vector3.Dot(origin - point, hoverNormal) - minimumDepth;
                }) ||
                !ClipSegmentByValue(ref tMin, ref tMax, start, segment, delegate(Vector3 point)
                {
                    return maximumDepth - Vector3.Dot(origin - point, hoverNormal);
                }))
            {
                return false;
            }

            for (var edgeIndex = 0; edgeIndex < clippingPolygon.Count; edgeIndex++)
            {
                var clipA = clippingPolygon[edgeIndex];
                var clipB = clippingPolygon[(edgeIndex + 1) % clippingPolygon.Count];
                var clipEdge = clipB - clipA;
                if (!ClipSegmentByValue(ref tMin, ref tMax, start, segment, delegate(Vector3 point)
                    {
                        var projected = ProjectToHoverPlane(point, origin, axisU, axisV);
                        var toPoint = projected - clipA;
                        return clipEdge.x * toPoint.y - clipEdge.y * toPoint.x;
                    }))
                {
                    return false;
                }
            }

            if (tMax - tMin <= 0.0001f)
            {
                return false;
            }

            clippedStart = start + segment * tMin;
            clippedEnd = start + segment * tMax;
            return (clippedEnd - clippedStart).sqrMagnitude > 0.000001f;
        }

        private static bool ClipSegmentByValue(
            ref float tMin,
            ref float tMax,
            Vector3 start,
            Vector3 segment,
            Func<Vector3, float> signedDistance)
        {
            const float epsilon = 0.00001f;
            var startValue = signedDistance(start);
            var endValue = signedDistance(start + segment);
            if (startValue >= -epsilon && endValue >= -epsilon)
            {
                return true;
            }
            if (startValue < -epsilon && endValue < -epsilon)
            {
                return false;
            }

            var denominator = startValue - endValue;
            if (Mathf.Abs(denominator) <= 0.000001f)
            {
                return false;
            }

            var t = Mathf.Clamp01(startValue / denominator);
            if (startValue < endValue)
            {
                tMin = Mathf.Max(tMin, t);
            }
            else
            {
                tMax = Mathf.Min(tMax, t);
            }

            return tMin <= tMax;
        }

        private static bool ProjectedEdgeInsideHoverVolume(
            Vector3 start,
            Vector3 end,
            Vector3 origin,
            Vector3 hoverNormal,
            Vector3 axisU,
            Vector3 axisV,
            List<Vector2> clippingPolygon,
            float minimumDepth,
            float maximumDepth)
        {
            return ProjectedPointInsideHoverVolume(start, origin, hoverNormal, axisU, axisV, clippingPolygon, minimumDepth, maximumDepth) ||
                ProjectedPointInsideHoverVolume(end, origin, hoverNormal, axisU, axisV, clippingPolygon, minimumDepth, maximumDepth) ||
                ProjectedPointInsideHoverVolume((start + end) * 0.5f, origin, hoverNormal, axisU, axisV, clippingPolygon, minimumDepth, maximumDepth);
        }

        private static bool ProjectedPointInsideHoverVolume(
            Vector3 point,
            Vector3 origin,
            Vector3 hoverNormal,
            Vector3 axisU,
            Vector3 axisV,
            List<Vector2> clippingPolygon,
            float minimumDepth,
            float maximumDepth)
        {
            var projected = ProjectToHoverPlane(point, origin, axisU, axisV);
            if (!PointInsideProjectedPolygon(projected, clippingPolygon))
            {
                return false;
            }

            var depth = Vector3.Dot(origin - point, hoverNormal);
            return depth >= minimumDepth && depth <= maximumDepth;
        }

        private static void RegisterCreaseCandidateEdge(
            Dictionary<string, Vector3> edgeStarts,
            Dictionary<string, Vector3> edgeEnds,
            Dictionary<string, List<Vector3>> edgeNormals,
            Vector3 a,
            Vector3 b,
            Vector3 normal)
        {
            var aKey = QuantizedWorldPointKey(a);
            var bKey = QuantizedWorldPointKey(b);
            var key = string.CompareOrdinal(aKey, bKey) < 0 ? aKey + "|" + bKey : bKey + "|" + aKey;
            edgeStarts[key] = a;
            edgeEnds[key] = b;
            List<Vector3> normalList;
            if (!edgeNormals.TryGetValue(key, out normalList))
            {
                normalList = new List<Vector3>();
                edgeNormals[key] = normalList;
            }
            normalList.Add(normal);
        }

        private static void AddProjectedSurfaceBoundaryEdge(
            List<MeshFilter> candidates,
            Vector3 origin,
            Vector3 normal,
            Vector3 axisU,
            Vector3 axisV,
            float minimumNormalDot,
            float minimumDepth,
            float maximumDepth,
            Vector2 edgeStart,
            Vector2 edgeEnd,
            ProjectedSurfaceSample fallbackSample,
            List<Vector3> starts,
            List<Vector3> ends,
            List<Vector3> normals)
        {
            Vector3 start;
            Vector3 startNormal;
            if (!TryProjectSurfaceHit(
                    candidates,
                    origin + axisU * edgeStart.x + axisV * edgeStart.y,
                    normal,
                    minimumNormalDot,
                    minimumDepth,
                    maximumDepth,
                    out start,
                    out startNormal))
            {
                start = fallbackSample.Point;
                startNormal = fallbackSample.Normal;
            }

            Vector3 end;
            Vector3 endNormal;
            if (!TryProjectSurfaceHit(
                    candidates,
                    origin + axisU * edgeEnd.x + axisV * edgeEnd.y,
                    normal,
                    minimumNormalDot,
                    minimumDepth,
                    maximumDepth,
                    out end,
                    out endNormal))
            {
                end = fallbackSample.Point;
                endNormal = fallbackSample.Normal;
            }

            if ((end - start).sqrMagnitude < 0.000001f)
            {
                return;
            }

            starts.Add(start);
            ends.Add(end);
            normals.Add((startNormal + endNormal).sqrMagnitude > 0.000001f ? (startNormal + endNormal).normalized : fallbackSample.Normal);
        }

        private static bool TryOrientProjectedNormal(
            Vector3 triangleNormal,
            Vector3 hoverNormal,
            float minimumNormalDot,
            out Vector3 orientedNormal)
        {
            orientedNormal = triangleNormal;
            if (triangleNormal.sqrMagnitude < 0.000001f || hoverNormal.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            triangleNormal.Normalize();
            hoverNormal.Normalize();
            var dot = Vector3.Dot(triangleNormal, hoverNormal);
            if (Mathf.Abs(dot) < minimumNormalDot)
            {
                return false;
            }

            orientedNormal = dot >= 0f ? triangleNormal : -triangleNormal;
            return true;
        }

        private static bool TryProjectSurfaceHit(
            List<MeshFilter> candidates,
            Vector3 hoverPoint,
            Vector3 hoverNormal,
            float minimumNormalDot,
            float minimumDepth,
            float maximumDepth,
            out Vector3 hitPoint,
            out Vector3 hitNormal)
        {
            hitPoint = hoverPoint;
            hitNormal = hoverNormal;
            var rayOrigin = hoverPoint + hoverNormal * 0.02f;
            var rayDirection = -hoverNormal;
            var nearest = float.MaxValue;
            var found = false;
            for (var filterIndex = 0; filterIndex < candidates.Count; filterIndex++)
            {
                var filter = candidates[filterIndex];
                var mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null)
                {
                    continue;
                }

                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (var triangleIndex = 0; triangleIndex + 2 < triangles.Length; triangleIndex += 3)
                {
                    var a = filter.transform.TransformPoint(vertices[triangles[triangleIndex]]);
                    var b = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 1]]);
                    var c = filter.transform.TransformPoint(vertices[triangles[triangleIndex + 2]]);
                    var triangleNormal = Vector3.Cross(b - a, c - a);
                    if (triangleNormal.sqrMagnitude < 0.000001f)
                    {
                        continue;
                    }
                    if (!TryOrientProjectedNormal(triangleNormal.normalized, hoverNormal, minimumNormalDot, out triangleNormal))
                    {
                        continue;
                    }

                    float distance;
                    if (!RayTriangle(rayOrigin, rayDirection, a, b, c, out distance) ||
                        distance <= minimumDepth ||
                        distance > maximumDepth ||
                        distance >= nearest)
                    {
                        continue;
                    }

                    nearest = distance;
                    hitPoint = rayOrigin + rayDirection * distance;
                    hitNormal = triangleNormal;
                    found = true;
                }
            }

            return found;
        }

        private static bool PointInsideProjectedPolygon(Vector2 point, List<Vector2> polygon)
        {
            for (var index = 0; index < polygon.Count; index++)
            {
                var a = polygon[index];
                var b = polygon[(index + 1) % polygon.Count];
                var edge = b - a;
                var toPoint = point - a;
                if (edge.x * toPoint.y - edge.y * toPoint.x < -0.00001f)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool RayTriangle(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c, out float distance)
        {
            distance = 0f;
            var edge1 = b - a;
            var edge2 = c - a;
            var p = Vector3.Cross(direction, edge2);
            var determinant = Vector3.Dot(edge1, p);
            if (Mathf.Abs(determinant) < 0.000001f)
            {
                return false;
            }

            var inverseDeterminant = 1f / determinant;
            var t = origin - a;
            var u = Vector3.Dot(t, p) * inverseDeterminant;
            if (u < -0.00001f || u > 1.00001f)
            {
                return false;
            }

            var q = Vector3.Cross(t, edge1);
            var v = Vector3.Dot(direction, q) * inverseDeterminant;
            if (v < -0.00001f || u + v > 1.00001f)
            {
                return false;
            }

            distance = Vector3.Dot(edge2, q) * inverseDeterminant;
            return distance > 0f;
        }

        private static bool IsProjectionPlaneOnlyMesh(Mesh mesh)
        {
            if (mesh == null)
            {
                return true;
            }

            var bounds = mesh.bounds;
            var thinAxes = 0;
            if (bounds.size.x < 0.03f) thinAxes++;
            if (bounds.size.y < 0.03f) thinAxes++;
            if (bounds.size.z < 0.03f) thinAxes++;
            if (thinAxes > 0)
            {
                return true;
            }

            var triangles = mesh.triangles;
            var vertices = mesh.vertices;
            var normalBuckets = 0;
            var bucketNormals = new Vector3[6];
            for (var triangle = 0; triangle + 2 < triangles.Length; triangle += 3)
            {
                var a = vertices[triangles[triangle]];
                var b = vertices[triangles[triangle + 1]];
                var c = vertices[triangles[triangle + 2]];
                var cross = Vector3.Cross(b - a, c - a);
                if (cross.sqrMagnitude < 0.000001f)
                {
                    continue;
                }

                var triangleNormal = cross.normalized;
                var matched = false;
                for (var bucket = 0; bucket < normalBuckets; bucket++)
                {
                    if (Mathf.Abs(Vector3.Dot(bucketNormals[bucket], triangleNormal)) > 0.98f)
                    {
                        matched = true;
                        break;
                    }
                }

                if (!matched)
                {
                    if (normalBuckets >= bucketNormals.Length)
                    {
                        return false;
                    }
                    bucketNormals[normalBuckets++] = triangleNormal;
                }
            }

            return normalBuckets <= 1;
        }

        private static Vector2 ProjectToHoverPlane(Vector3 point, Vector3 origin, Vector3 axisU, Vector3 axisV)
        {
            var local = point - origin;
            return new Vector2(Vector3.Dot(local, axisU), Vector3.Dot(local, axisV));
        }

        private static string QuantizedWorldPointKey(Vector3 point)
        {
            const float scale = 10000f;
            return Mathf.RoundToInt(point.x * scale) + ":" +
                   Mathf.RoundToInt(point.y * scale) + ":" +
                   Mathf.RoundToInt(point.z * scale);
        }

        private static float SignedPolygonArea(List<Vector2> polygon)
        {
            var area = 0f;
            for (var index = 0; index < polygon.Count; index++)
            {
                var a = polygon[index];
                var b = polygon[(index + 1) % polygon.Count];
                area += a.x * b.y - b.x * a.y;
            }

            return area * 0.5f;
        }

        private void ResolveUnifiedPlacementCell(ref GridSurfaceHit hit)
        {
            if (hit.PlacedCell != null)
            {
                ResolvePlacedPlacementCell(ref hit);
                return;
            }

            if (hit.IsPillar)
            {
                ResolvePillarPlacementCell(ref hit);
                return;
            }

            ResolveWaterPlacementCell(ref hit);
        }

        private void ResolvePlacedPlacementCell(ref GridSurfaceHit hit)
        {
            var parsedQuadId = 0;
            var parsedTileX = 0;
            var parsedTileZ = 0;
            var parsedBand = 0;
            if (!hit.PlacedCell.HasPlacementIdentity &&
                !TryParseUnifiedCellKey(
                    hit.PlacedCell.PlacementKey,
                    out parsedQuadId,
                    out parsedTileX,
                    out parsedTileZ,
                    out parsedBand))
            {
                return;
            }

            var quadId = hit.PlacedCell.HasPlacementIdentity ? hit.PlacedCell.PlacementQuadId : parsedQuadId;
            var tileX = hit.PlacedCell.HasPlacementIdentity ? hit.PlacedCell.PlacementTileX : parsedTileX;
            var tileZ = hit.PlacedCell.HasPlacementIdentity ? hit.PlacedCell.PlacementTileZ : parsedTileZ;
            var band = hit.PlacedCell.HasPlacementIdentity ? hit.PlacedCell.PlacementBand : parsedBand;

            Quad sourceQuad;
            if (!TryFindQuadById(quadId, out sourceQuad))
            {
                return;
            }

            var targetQuad = sourceQuad;
            var targetTileX = tileX;
            var targetTileZ = tileZ;
            var targetBand = band;

            if (hit.MeshQuadIndex == 0)
            {
                targetBand = band - 1;
            }
            else if (hit.MeshQuadIndex == 1)
            {
                targetBand = band + 1;
            }
            else if (hit.MeshQuadIndex >= 2 && hit.MeshQuadIndex <= 5)
            {
                var edgeIndex = hit.MeshQuadIndex - 2;
                if (!TryFindAdjacentQuadAcrossEdge(sourceQuad, edgeIndex, out targetQuad, ref targetTileX, ref targetTileZ))
                {
                    return;
                }
            }
            else
            {
                return;
            }

            if (targetBand < GetWaterAdjacentBandIndex())
            {
                return;
            }

            SetPlacementIdentity(ref hit, targetQuad.Id, targetTileX, targetTileZ, targetBand);
            hit.HasPlacementCell = TryBuildUnifiedCellCorners(
                targetQuad,
                targetTileX,
                targetTileZ,
                targetBand,
                BandOverlapsWaterSurface(targetBand),
                out hit.PlacementCellCorners);
            hit.PlacementSurfaceNormal = ResolvePlacedExpansionSurfaceNormal(hit);
        }

        private void ResolveWaterPlacementCell(ref GridSurfaceHit hit)
        {
            Quad sourceQuad;
            int tileX;
            int tileZ;
            if (!TryResolveWaterOutputQuad(hit.MeshQuadIndex, out sourceQuad, out tileX, out tileZ))
            {
                return;
            }

            var band = GetWaterAdjacentBandIndex();
            SetPlacementIdentity(ref hit, sourceQuad.Id, tileX, tileZ, band);
            hit.HasPlacementCell = TryBuildUnifiedCellCorners(sourceQuad, tileX, tileZ, band, true, out hit.PlacementCellCorners);
            hit.PlacementSurfaceNormal = hit.Normal;
        }

        private void ResolvePillarPlacementCell(ref GridSurfaceHit hit)
        {
            if (hit.MeshQuadIndex < 0 || hit.MeshQuadIndex >= pillarColliderFaces.Count)
            {
                return;
            }

            var face = pillarColliderFaces[hit.MeshQuadIndex];
            var target = PillarQuads[face.QuadIndex];
            var band = face.Band;
            var tileX = 0;
            var tileZ = 0;
            if (face.FaceIndex < 2)
            {
                band += face.FaceIndex == 0 ? -1 : 1;
            }
            else if (!TryFindAdjacentQuadAcrossEdge(target, face.FaceIndex - 2, out target, ref tileX, ref tileZ))
            {
                return;
            }

            SetPlacementIdentity(ref hit, target.Id, tileX, tileZ, band);
            hit.HasPlacementCell = TryBuildUnifiedCellCorners(target, tileX, tileZ, band, BandOverlapsWaterSurface(band), out hit.PlacementCellCorners);
            hit.PlacementSurfaceNormal = hit.Normal;
        }

        private static void SetPlacementIdentity(ref GridSurfaceHit hit, int quadId, int tileX, int tileZ, int band)
        {
            hit.HasPlacementIdentity = true;
            hit.PlacementQuadId = quadId;
            hit.PlacementTileX = tileX;
            hit.PlacementTileZ = tileZ;
            hit.PlacementBand = band;
            hit.PlacementCellKey = null;
        }

        private static string GetPlacementCellKey(ref GridSurfaceHit hit)
        {
            if (string.IsNullOrEmpty(hit.PlacementCellKey) && hit.HasPlacementIdentity)
            {
                hit.PlacementCellKey = BuildUnifiedCellKey(
                    hit.PlacementQuadId,
                    hit.PlacementTileX,
                    hit.PlacementTileZ,
                    hit.PlacementBand);
            }

            return hit.PlacementCellKey;
        }

        private Vector3 ResolvePlacedExpansionSurfaceNormal(GridSurfaceHit hit)
        {
            if (hit.PlacedCell == null)
            {
                return hit.Normal;
            }

            var inherited = hit.PlacedCell.PrimarySurfaceNormal;
            if (inherited.sqrMagnitude < 0.000001f)
            {
                inherited = hit.Normal;
            }

            if (hit.MeshQuadIndex >= 2 && hit.MeshQuadIndex <= 5)
            {
                if (hit.PlacementCellCorners != null && hit.PlacementCellCorners.Length == 8 &&
                    TryFindMatchingUnifiedFaceIndex(
                        hit.PlacedCell.WorldCorners,
                        hit.MeshQuadIndex,
                        hit.PlacementCellCorners,
                        out var sharedTargetFaceIndex) &&
                    TryFindBestUnifiedCellFaceIndexExcept(
                        hit.PlacementCellCorners,
                        inherited,
                        sharedTargetFaceIndex,
                        out var targetPrimaryFaceIndex))
                {
                    return CalculateUnifiedCellFaceNormal(hit.PlacementCellCorners, targetPrimaryFaceIndex);
                }

                return inherited.normalized;
            }

            return hit.Normal.sqrMagnitude > 0.000001f ? hit.Normal.normalized : inherited.normalized;
        }

        private static bool TryFindBestUnifiedCellFaceIndex(Vector3[] cellCorners, Vector3 normal, out int faceIndex)
        {
            faceIndex = -1;
            if (cellCorners == null || cellCorners.Length != 8 || normal.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            var normalized = normal.normalized;
            var bestDot = 0.15f;
            for (var index = 0; index < PlacementFaceCorners.Length; index++)
            {
                var candidateNormal = CalculateUnifiedCellFaceNormal(cellCorners, index);
                var dot = Vector3.Dot(candidateNormal, normalized);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    faceIndex = index;
                }
            }

            return faceIndex >= 0;
        }

        private bool TryFindBestUnifiedCellFaceIndexExcept(Vector3[] cellCorners, Vector3 normal, int excludedFaceIndex, out int faceIndex)
        {
            faceIndex = -1;
            if (cellCorners == null || cellCorners.Length != 8 || normal.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            var normalized = normal.normalized;
            var bestDot = -2f;
            for (var index = 0; index < PlacementFaceCorners.Length; index++)
            {
                if (index == excludedFaceIndex)
                {
                    continue;
                }
                if (IsUnifiedFaceOccupiedByPlacedCell(cellCorners, index))
                {
                    continue;
                }

                var candidateNormal = CalculateUnifiedCellFaceNormal(cellCorners, index);
                var dot = Vector3.Dot(candidateNormal, normalized);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    faceIndex = index;
                }
            }

            return faceIndex >= 0;
        }

        private bool IsUnifiedFaceOccupiedByPlacedCell(Vector3[] cellCorners, int faceIndex)
        {
            if (cellCorners == null || cellCorners.Length != 8)
            {
                return false;
            }

            var key = UnifiedFaceKey(cellCorners, faceIndex);
            foreach (var entry in placedCellSurfaces)
            {
                var surface = entry.Value;
                var placedCorners = surface != null ? surface.WorldCorners : null;
                if (placedCorners == null || placedCorners.Length != 8)
                {
                    continue;
                }

                for (var placedFaceIndex = 0; placedFaceIndex < PlacementFaceCorners.Length; placedFaceIndex++)
                {
                    if (UnifiedFaceKey(placedCorners, placedFaceIndex) == key)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryFindMatchingUnifiedFaceIndex(Vector3[] sourceCorners, int sourceFaceIndex, Vector3[] targetCorners, out int targetFaceIndex)
        {
            targetFaceIndex = -1;
            if (sourceCorners == null || sourceCorners.Length != 8 ||
                targetCorners == null || targetCorners.Length != 8 ||
                sourceFaceIndex < 0 || sourceFaceIndex >= PlacementFaceCorners.Length)
            {
                return false;
            }

            var sourceKey = UnifiedFaceKey(sourceCorners, sourceFaceIndex);
            for (var faceIndex = 0; faceIndex < PlacementFaceCorners.Length; faceIndex++)
            {
                if (UnifiedFaceKey(targetCorners, faceIndex) == sourceKey)
                {
                    targetFaceIndex = faceIndex;
                    return true;
                }
            }

            return false;
        }

        private static string UnifiedFaceKey(Vector3[] corners, int faceIndex)
        {
            var indices = PlacementFaceCorners[faceIndex];
            var parts = new string[4];
            for (var index = 0; index < 4; index++)
            {
                var point = corners[indices[index]];
                parts[index] = point.x.ToString("F3") + "," + point.y.ToString("F3") + "," + point.z.ToString("F3");
            }

            Array.Sort(parts);
            return parts[0] + "|" + parts[1] + "|" + parts[2] + "|" + parts[3];
        }

        private bool TryResolveWaterOutputQuad(int outputQuadIndex, out Quad sourceQuad, out int tileX, out int tileZ)
        {
            sourceQuad = null;
            tileX = 0;
            tileZ = 0;
            var repeat = Mathf.Max(1, waterTileRepeat);
            var startTile = -repeat / 2;
            var endTile = startTile + repeat - 1;
            var cursor = 0;
            for (var z = startTile; z <= endTile; z++)
            {
                for (var x = startTile; x <= endTile; x++)
                {
                    var source = x == 0 && z == 0 ? waterQuads : Quads;
                    if (outputQuadIndex >= cursor && outputQuadIndex < cursor + source.Count)
                    {
                        sourceQuad = source[outputQuadIndex - cursor];
                        tileX = x;
                        tileZ = z;
                        return true;
                    }
                    cursor += source.Count;
                }
            }
            return false;
        }

        private bool TryFindQuadById(int quadId, out Quad quad)
        {
            for (var index = 0; index < Quads.Count; index++)
            {
                if (Quads[index].Id == quadId)
                {
                    quad = Quads[index];
                    return true;
                }
            }

            quad = null;
            return false;
        }

        private void IndexPlacementFootprints()
        {
            var sectors = new List<BuildingTileV2Placement.FootprintSector>[Vertices.Count];
            var corners = new Vector3[4];
            foreach (var quad in Quads)
            {
                var center = Vector3.zero;
                for (var corner = 0; corner < 4; corner++)
                {
                    corners[corner] = MapWaterTileVertex(quad.GetVertex(corner), quad.Centroid.x, 0, 0);
                    center += corners[corner] * 0.25f;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    var vertex = quad.GetVertex(corner);
                    var point = corners[corner];
                    (sectors[vertex] ??= new List<BuildingTileV2Placement.FootprintSector>()).Add(
                        new BuildingTileV2Placement.FootprintSector(
                            (corners[(corner + 1) % 4] - point) * 0.5f,
                            (corners[(corner + 3) % 4] - point) * 0.5f, center - point));
                }
            }
            var byVertex = new BuildingTileV2Placement.FootprintSector[sectors.Length][];
            for (var vertex = 0; vertex < sectors.Length; vertex++)
            {
                var local = sectors[vertex];
                if (local == null) continue;
                var partner = gridBoundaryPartners[vertex];
                if (partner >= 0 && partner != vertex && sectors[partner] != null)
                {
                    var wrapped = new List<BuildingTileV2Placement.FootprintSector>(local);
                    wrapped.AddRange(sectors[partner]);
                    byVertex[vertex] = wrapped.ToArray();
                }
                else
                {
                    byVertex[vertex] = local.ToArray();
                }
            }
            placementFootprints.Clear();
            foreach (var quad in Quads)
            {
                placementFootprints.Add(quad.Id, new[]
                {
                    byVertex[quad.A], byVertex[quad.B], byVertex[quad.C], byVertex[quad.D]
                });
            }
        }

        private void IndexGridEdges()
        {
            gridBoundaryPartners = BuildVerticalBoundaryPartnerMap();
            gridEdgeOwners.Clear();
            foreach (var quad in Quads)
            {
                for (var edge = 0; edge < 4; edge++)
                {
                    var key = EdgeKey(quad.GetVertex(edge), quad.GetVertex((edge + 1) % 4));
                    if (!gridEdgeOwners.TryGetValue(key, out var owners))
                    {
                        owners = new List<Quad>(2);
                        gridEdgeOwners.Add(key, owners);
                    }
                    owners.Add(quad);
                }
            }
        }

        private bool TryFindAdjacentQuadAcrossEdge(Quad sourceQuad, int edgeIndex, out Quad adjacentQuad, ref int tileX, ref int tileZ)
        {
            var a = sourceQuad.GetVertex(edgeIndex);
            var b = sourceQuad.GetVertex((edgeIndex + 1) % 4);
            var targetVertex = a;
            var depthOffset = 0;
            var owners = gridEdgeOwners[EdgeKey(a, b)];
            if (owners.Count == 1)
            {
                targetVertex = gridBoundaryPartners[a];
                var partnerB = gridBoundaryPartners[b];
                if (targetVertex < 0 || partnerB < 0 ||
                    !gridEdgeOwners.TryGetValue(EdgeKey(targetVertex, partnerB), out owners))
                {
                    adjacentQuad = null;
                    return false;
                }
                depthOffset = Vertices[a].y < Vertices[targetVertex].y ? -1 : 1;
            }

            adjacentQuad = owners[0] == sourceQuad && owners.Count == 2 ? owners[1] : owners[0];
            var sourcePoint = MapWaterTileVertex(a, sourceQuad.Centroid.x, 0, 0);
            var targetPoint = MapWaterTileVertex(targetVertex, adjacentQuad.Centroid.x, 0, 0);
            var tileWidth = GetWaterTileOffset(1, 0).magnitude;
            tileX += Mathf.RoundToInt(Vector3.Dot(sourcePoint - targetPoint, transform.right) / tileWidth);
            tileZ += depthOffset;
            return true;
        }

        private static bool TryParseUnifiedCellKey(string key, out int quadId, out int tileX, out int tileZ, out int band)
        {
            quadId = 0;
            tileX = 0;
            tileZ = 0;
            band = 0;
            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            const string prefix = "grid-cell:";
            if (!key.StartsWith(prefix, StringComparison.Ordinal))
            {
                return false;
            }

            var index = prefix.Length;
            return TryReadKeyInt(key, ref index, out quadId) &&
                   TryConsumeKeySeparator(key, ref index) &&
                   TryReadKeyInt(key, ref index, out tileX) &&
                   TryConsumeKeySeparator(key, ref index) &&
                   TryReadKeyInt(key, ref index, out tileZ) &&
                   TryConsumeKeySeparator(key, ref index) &&
                   TryReadKeyInt(key, ref index, out band) &&
                   index == key.Length;
        }

        private static bool TryConsumeKeySeparator(string key, ref int index)
        {
            if (index >= key.Length || key[index] != ':')
            {
                return false;
            }

            index++;
            return true;
        }

        private static bool TryReadKeyInt(string key, ref int index, out int value)
        {
            value = 0;
            if (index >= key.Length)
            {
                return false;
            }

            var sign = 1;
            if (key[index] == '-')
            {
                sign = -1;
                index++;
            }

            var found = false;
            while (index < key.Length)
            {
                var c = key[index];
                if (c < '0' || c > '9')
                {
                    break;
                }

                found = true;
                value = value * 10 + c - '0';
                index++;
            }

            value *= sign;
            return found;
        }

        private int GetWaterAdjacentBandIndex()
        {
            var t = Mathf.InverseLerp(PillarBottomHeight, PillarTopHeight, waterHeight);
            return Mathf.Clamp(Mathf.FloorToInt(t * pillarVerticalBands + 0.0001f), 0, pillarVerticalBands - 1);
        }

        private bool BandOverlapsWaterSurface(int band)
        {
            var lower = GetBandLowerHeight(band);
            var upper = GetBandUpperHeight(band);
            // The top boundary belongs to the next band. Counting both bands
            // created an overlapping 0.05m slab when sea level landed on a layer.
            return waterHeight >= lower - 0.0001f && waterHeight < upper - 0.0001f;
        }

        private float GetBandLowerHeight(int band)
        {
            return Mathf.LerpUnclamped(PillarBottomHeight, PillarTopHeight, (float)band / pillarVerticalBands);
        }

        private float GetBandUpperHeight(int band)
        {
            return GetBandLowerHeight(band + 1);
        }

        private static string BuildUnifiedCellKey(int quadId, int tileX, int tileZ, int band)
        {
            return "grid-cell:" + quadId + ":" + tileX + ":" + tileZ + ":" + band;
        }

        private bool TryBuildUnifiedCellCorners(
            Quad footprintQuad,
            int tileX,
            int tileZ,
            int band,
            bool clampLowerToWater,
            out Vector3[] cellCorners)
        {
            cellCorners = null;
            if (footprintQuad == null)
            {
                return false;
            }

            if (clampLowerToWater && GetBandUpperHeight(band) <= waterHeight + 0.0001f) return false;

            var lowerHeight = clampLowerToWater ? Mathf.Max(waterHeight, GetBandLowerHeight(band)) : GetBandLowerHeight(band);
            var upperHeight = Mathf.Max(lowerHeight + 0.05f, GetBandUpperHeight(band));
            var lowerSurfaceOffset = clampLowerToWater && lowerHeight <= waterHeight + 0.0001f
                ? placementSurfaceOffset : 0f;
            cellCorners = new Vector3[8];
            for (var corner = 0; corner < 4; corner++)
            {
                var vertexId = footprintQuad.GetVertex(corner);
                cellCorners[corner] = MapWaterTileVertex(vertexId, footprintQuad.Centroid.x, tileX, tileZ) +
                                      transform.up * (lowerHeight - waterHeight + lowerSurfaceOffset);
                cellCorners[corner + 4] = MapWaterTileVertex(vertexId, footprintQuad.Centroid.x, tileX, tileZ) +
                                          transform.up * (upperHeight - waterHeight);
            }
            return true;
        }

        private void EnforcePlacementFootprintMinimumAngle(Vector3[] cellCorners, float minimumAngle)
        {
            if (cellCorners == null || cellCorners.Length < 8)
            {
                return;
            }

            var original = new Vector2[4];
            var lowerLocal = new Vector3[4];
            var upperLocal = new Vector3[4];
            for (var corner = 0; corner < 4; corner++)
            {
                lowerLocal[corner] = transform.InverseTransformPoint(cellCorners[corner]);
                upperLocal[corner] = transform.InverseTransformPoint(cellCorners[corner + 4]);
                original[corner] = new Vector2(lowerLocal[corner].x, lowerLocal[corner].z);
            }

            var originalMinimum = 180f;
            for (var corner = 0; corner < 4; corner++)
            {
                originalMinimum = Mathf.Min(originalMinimum, CalculateCornerAngle(original, corner));
            }
            if (originalMinimum >= minimumAngle)
            {
                return;
            }

            Vector2[] rectified;
            if (!TryGetRectifiedQuadTargets(original, out rectified))
            {
                return;
            }

            var adjusted = new Vector2[4];
            var accepted = false;
            for (var step = 1; step <= 20 && !accepted; step++)
            {
                var blend = step / 20f;
                var adjustedMinimum = 180f;
                for (var corner = 0; corner < 4; corner++)
                {
                    adjusted[corner] = Vector2.Lerp(original[corner], rectified[corner], blend);
                }
                if (Mathf.Sign(SignedPolygonArea(adjusted)) != Mathf.Sign(SignedPolygonArea(original)))
                {
                    continue;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    adjustedMinimum = Mathf.Min(adjustedMinimum, CalculateCornerAngle(adjusted, corner));
                }
                accepted = adjustedMinimum >= minimumAngle;
            }
            if (!accepted)
            {
                return;
            }

            for (var corner = 0; corner < 4; corner++)
            {
                lowerLocal[corner].x = adjusted[corner].x;
                lowerLocal[corner].z = adjusted[corner].y;
                upperLocal[corner].x = adjusted[corner].x;
                upperLocal[corner].z = adjusted[corner].y;
                cellCorners[corner] = transform.TransformPoint(lowerLocal[corner]);
                cellCorners[corner + 4] = transform.TransformPoint(upperLocal[corner]);
            }
        }

        private void PlaceCell(GridSurfaceHit hit)
        {
            if (!hit.HasPlacementCell && (hit.Collider != null || hit.PlacedCell != null))
            {
                return;
            }

            var placementKey = hit.HasPlacementCell ? GetPlacementCellKey(ref hit) : hit.Key;
            if (placedCells.ContainsKey(placementKey) ||
                (hit.HasPlacementIdentity && hit.PlacementTileX == 0 && hit.PlacementTileZ == 0 &&
                 IsSolidPillarCell(PillarQuads.FindIndex(quad => quad.Id == hit.PlacementQuadId), hit.PlacementBand)))
            {
                return;
            }

            EnsurePlacementRoot();
            ClearActiveCellOutlineCache();
            var material = GetBuildingPlacementMaterial();
            var placedCellCorners = hit.HasPlacementCell
                ? hit.PlacementCellCorners
                : BuildExtrudedPlacementCellCorners(
                    hit.Corners,
                    hit.Normal,
                    placementSurfaceOffset,
                    CalculateAdjacentCellDepth(hit.Corners) * placementDepthScale);
            var placed = new GameObject("Placed Building Cell", typeof(GeneratedPlacedCellSurface));
            placed.transform.SetParent(placementRoot, false);
            var primarySurfaceNormal = ResolvePlacementSurfaceNormal(hit);
            var placedSurface = placed.GetComponent<GeneratedPlacedCellSurface>();
            placedSurface.Initialize(this, placementKey, primarySurfaceNormal, placedCellCorners);
            if (hit.HasPlacementIdentity)
            {
                placedSurface.SetPlacementIdentity(
                    hit.PlacementQuadId,
                    hit.PlacementTileX,
                    hit.PlacementTileZ,
                    hit.PlacementBand);
            }
            placedCells[placementKey] = placed;
            placedCellSurfaces[placementKey] = placedSurface;

            RebuildPillarBuildingTileContext();
            BuildingTileV2Placement.FootprintSector[][] footprint = null;
            if (hit.HasPlacementIdentity) placementFootprints.TryGetValue(hit.PlacementQuadId, out footprint);
            SpawnV2TileVisual(placed, placedCellCorners, material, placementKey, primarySurfaceNormal, footprint);
            ScheduleBuildingVisualBatchRebuild();
        }

        private static Vector3 ResolvePlacementSurfaceNormal(GridSurfaceHit hit)
        {
            var normal = hit.PlacementSurfaceNormal.sqrMagnitude > 0.000001f
                ? hit.PlacementSurfaceNormal.normalized
                : hit.Normal.sqrMagnitude > 0.000001f ? hit.Normal.normalized : Vector3.zero;
            if (!hit.HasPlacementCell || hit.PlacementCellCorners == null || hit.PlacementCellCorners.Length != 8 || normal == Vector3.zero)
            {
                return normal;
            }

            var bestNormal = normal;
            var bestDot = 0.15f;
            for (var faceIndex = 0; faceIndex < PlacementFaceCorners.Length; faceIndex++)
            {
                var faceNormal = CalculateUnifiedCellFaceNormal(hit.PlacementCellCorners, faceIndex);
                var dot = Vector3.Dot(faceNormal, normal);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    bestNormal = faceNormal;
                }
            }

            return bestNormal;
        }

        private static Vector3 CalculateUnifiedCellFaceNormal(Vector3[] cellCorners, int faceIndex)
        {
            var indices = PlacementFaceCorners[faceIndex];
            var a = cellCorners[indices[0]];
            var b = cellCorners[indices[1]];
            var d = cellCorners[indices[3]];
            var normal = Vector3.Cross(b - a, d - a);
            if (normal.sqrMagnitude < 0.000001f)
            {
                return Vector3.up;
            }

            normal.Normalize();
            var faceCenter = (cellCorners[indices[0]] + cellCorners[indices[1]] + cellCorners[indices[2]] + cellCorners[indices[3]]) * 0.25f;
            var cellCenter = Vector3.zero;
            for (var index = 0; index < cellCorners.Length; index++)
            {
                cellCenter += cellCorners[index];
            }
            cellCenter /= cellCorners.Length;
            return Vector3.Dot(normal, faceCenter - cellCenter) >= 0f ? normal : -normal;
        }

        private bool SpawnV2TileVisual(GameObject placed, Vector3[] cellCorners, Material material, string cellKey,
            Vector3 primarySurfaceNormal, BuildingTileV2Placement.FootprintSector[][] footprint)
        {
#if UNITY_EDITOR
            var useSurfacePlanes = editorTestUseSurfacePlanesForNextBuildingVisual;
            editorTestUseSurfacePlanesForNextBuildingVisual = false;
#else
            const bool useSurfacePlanes = false;
#endif
            var tile = BuildingTiles.BuildingTileV2Placement.SpawnDeformedTile(
                placed.transform,
                cellCorners,
                material,
                "Building Tile Detail",
                cellKey,
                primarySurfaceNormal,
                useSurfacePlanes,
                pillarBuildingTileContext, // Retains animation policy; excluded from building topology.
                footprint);
            return tile != null;
        }

        private void RemoveCell(GridSurfaceHit hit)
        {
            if (hit.PlacedCell != null)
            {
                RemoveCellByKey(hit.PlacedCell.PlacementKey);
            }
            else if (hit.IsPillar)
            {
                TryRemoveInitialPillarCell(hit);
            }
        }

        private bool TryRemoveInitialPillarCell(GridSurfaceHit hit)
        {
            if (!TryGetPillarBuildingTileKey(hit.MeshQuadIndex, out var key))
            {
                return false;
            }

            var face = pillarColliderFaces[hit.MeshQuadIndex];
            if (!removedPillarBuildingTileCells.Add(new Vector2Int(face.QuadIndex, face.Band)))
            {
                return false;
            }

            if (!pillarBuildingTileContextDirty)
            {
                pillarBuildingTileContextDirty = !pillarBuildingTileContext.CarveCell(key);
            }
            RebuildPillarBuildingTileContext();
            if (BuildingTileV2Placement.RefreshCellsTouching(
                BuildPillarSolidCellCorners(PillarQuads[face.QuadIndex], face.Band)))
            {
                ScheduleBuildingVisualBatchRebuild();
            }
            UpdatePillarColliderFacesAfterCarve(face.QuadIndex, face.Band);
            RebuildPillarColliderMesh();
            RefreshPillarSurfaceChunks(face.QuadIndex, face.Band);
            ClearActiveCellOutlineCache();
            return true;
        }

        private void RebuildPillarColliderMesh()
        {
            if (pillarSurfaceObject == null)
            {
                return;
            }

            var oldMesh = pillarMesh;
            pillarMesh = BuildExtrudedPillarMesh();
            var collider = pillarSurfaceObject.GetComponent<MeshCollider>();
            if (collider != null)
            {
                collider.sharedMesh = pillarMesh;
            }

            if (oldMesh != null)
            {
                meshVertexCache.Remove(oldMesh);
                DestroyRuntimeObject(oldMesh);
            }
        }

        private bool TryGetPillarBuildingTileKey(int meshQuadIndex, out string key)
        {
            key = null;
            if (meshQuadIndex < 0 || meshQuadIndex >= pillarColliderFaces.Count)
            {
                return false;
            }

            var face = pillarColliderFaces[meshQuadIndex];
            key = BuildPillarSolidCellKey(face.QuadIndex, face.Band);
            return true;
        }

        private void RemoveCellByKey(string key)
        {
            GameObject existing;
            if (!placedCells.TryGetValue(key, out existing))
            {
                return;
            }

            ClearActiveCellOutlineCache();
            InvalidateBuildingVisualBatchForAnimation();
            BuildingTiles.BuildingTileV2Placement.RemoveCell(key);
            var removedDetail = existing.transform.Find("Building Tile Detail");
            if (removedDetail != null) removedDetail.gameObject.SetActive(false);
            placedCells.Remove(key);
            placedCellSurfaces.Remove(key);
            ScheduleBuildingVisualBatchRebuild();
            var meshFilter = existing.GetComponent<MeshFilter>();
            var mesh = meshFilter != null ? meshFilter.sharedMesh : null;
            var collider = existing.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
            }
            var renderer = existing.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.enabled = false;
            }
            if (Application.isPlaying)
            {
                StartCoroutine(DestroyPlacedCellAfterAnimation(existing, mesh));
                return;
            }

            if (meshFilter != null)
            {
                DestroyRuntimeObject(mesh);
            }
            DestroyRuntimeObject(existing);
        }

        private IEnumerator DestroyPlacedCellAfterAnimation(GameObject placed, Mesh mesh)
        {
            yield return new WaitForSeconds(BuildingTiles.BuildingTileV2Placement.RemoveAnimationDuration);
            DestroyRuntimeObject(mesh);
            DestroyRuntimeObject(placed);
        }

        private void ScheduleBuildingVisualBatchRebuild()
        {
            InvalidateBuildingVisualBatchForAnimation();

            if (buildingVisualBatchCoroutine != null)
            {
                StopCoroutine(buildingVisualBatchCoroutine);
                buildingVisualBatchCoroutine = null;
            }
            // Publish the repaired mesh during this edit. Rendering the authored
            // pieces for one frame changes normals, seam geometry and shadows.
            RebuildBuildingVisualBatch();
        }
        private void InvalidateBuildingVisualBatchForAnimation()
        {
            if (batchedBuildingRenderers.Count == 0) return;
            HideGeneratedBuildingFillRenderers();
            foreach (var renderer in batchedBuildingRenderers)
            {
                if (renderer != null) renderer.enabled = true;
            }
            batchedBuildingRenderers.Clear();
            foreach (var batch in buildingBatches.Values)
                batch.Object.SetActive(false);
        }

        private IEnumerator RebuildBuildingVisualBatchNextFrame()
        {
            yield return null;
            buildingVisualBatchCoroutine = null;
            RebuildBuildingVisualBatch();
        }

        private void RebuildBuildingVisualBatch()
        {
            HideGeneratedBuildingFillRenderers();
            batchedBuildingRenderers.Clear();
            if (placementRoot == null || placedCells.Count == 0)
            {
                ClearBuildingBatches();
                return;
            }

            var worldToPlacement = placementRoot.worldToLocalMatrix;
            foreach (var placed in placedCells.Values)
            {
                var detail = placed != null ? placed.transform.Find("Building Tile Detail") : null;
                if (detail == null) continue;

                detail.GetComponentsInChildren(true, buildingVisualFilters);
                foreach (var filter in buildingVisualFilters)
                {
                    var mesh = filter != null ? filter.sharedMesh : null;
                    if (mesh == null || mesh.vertexCount == 0 ||
                        filter.GetComponentInParent<MissingBuildingTileDiagnostic>() != null ||
                        !filter.TryGetComponent<MeshRenderer>(out var renderer))
                        continue;

                    var material = renderer.sharedMaterial != null ? renderer.sharedMaterial : GetBuildingPlacementMaterial();
                    if (!buildingBatches.TryGetValue(material, out var batch))
                    {
                        var batchObject = new GameObject("Building batch - " + material.name,
                            typeof(MeshFilter), typeof(MeshRenderer));
                        batchObject.transform.SetParent(placementRoot, false);
                        var meshRenderer = batchObject.GetComponent<MeshRenderer>();
                        meshRenderer.sharedMaterial = material;
                        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                        meshRenderer.receiveShadows = true;
                        var batchMesh = new Mesh
                        {
                            name = batchObject.name,
                            indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
                        };
                        batchObject.GetComponent<MeshFilter>().sharedMesh = batchMesh;
                        batch = new BuildingVisualBatch { Object = batchObject, Mesh = batchMesh };
                        buildingBatches.Add(material, batch);
                    }
                    batch.Parts.Add(new CombineInstance
                    {
                        mesh = mesh,
                        transform = worldToPlacement * filter.transform.localToWorldMatrix
                    });
                    batchedBuildingRenderers.Add(renderer);
                }
            }
            buildingVisualFilters.Clear();

            foreach (var batch in buildingBatches.Values)
            {
                batch.Mesh.Clear();
                var active = batch.Parts.Count > 0;
                if (active)
                {
                    batch.Mesh.CombineMeshes(batch.Parts.ToArray(), true, true, false);
                    BuildingMeshSeams.Seal(batch.Mesh);
                    batch.Mesh.RecalculateBounds();
                    batch.Parts.Clear();
                }
                batch.Object.SetActive(active);
            }
            foreach (var renderer in batchedBuildingRenderers) renderer.enabled = false;
        }

        private void ClearBuildingBatches()
        {
            foreach (var batch in buildingBatches.Values)
            {
                batch.Object.SetActive(false);
                DestroyRuntimeObject(batch.Mesh);
                DestroyRuntimeObject(batch.Object);
            }
            buildingBatches.Clear();
        }

        private void HideGeneratedBuildingFillRenderers()
        {
            if (placementRoot == null)
            {
                if (generatedRoot == null)
                {
                    return;
                }

                var existing = generatedRoot.Find("Runtime Placed Cells");
                if (existing == null)
                {
                    return;
                }

                placementRoot = existing;
            }

            var renderers = placementRoot.GetComponentsInChildren<MeshRenderer>(true);
            for (var index = 0; index < renderers.Length; index++)
            {
                var renderer = renderers[index];
                if (renderer == null ||
                    !renderer.gameObject.name.StartsWith("Placed Building", StringComparison.Ordinal))
                {
                    continue;
                }

                renderer.enabled = false;
            }
        }

        private void ClearRuntimePlacements()
        {
            foreach (var entry in placedCells)
            {
                if (entry.Value == null)
                {
                    continue;
                }

                var meshFilter = entry.Value.GetComponent<MeshFilter>();
                if (meshFilter != null)
                {
                    DestroyRuntimeObject(meshFilter.sharedMesh);
                }
                DestroyRuntimeObject(entry.Value);
            }
            placedCells.Clear();
            placedCellSurfaces.Clear();
            batchedBuildingRenderers.Clear();
            if (buildingVisualBatchCoroutine != null)
            {
                StopCoroutine(buildingVisualBatchCoroutine);
                buildingVisualBatchCoroutine = null;
            }
            ClearBuildingBatches();
            if (placementRoot != null)
            {
                DestroyRuntimeObject(placementRoot.gameObject);
                placementRoot = null;
            }
            BuildingTiles.BuildingTileV2Placement.ClearPlacementState();
        }

        private void EnsurePlacementRoot()
        {
            EnsureGeneratedRoot();
            if (placementRoot != null)
            {
                return;
            }

            var existing = generatedRoot.Find("Runtime Placed Cells");
            placementRoot = existing != null ? existing : new GameObject("Runtime Placed Cells").transform;
            placementRoot.SetParent(generatedRoot, false);
        }

        private Material GetBuildingPlacementMaterial()
        {
            if (buildingPlacementMaterial == null)
            {
                var shader = Shader.Find("PillarsAbove/BuildingTileFlat");
                buildingPlacementMaterial = shader != null
                    ? new Material(shader) { name = "Runtime Building Placement", color = buildingPlacementColor }
                    : CreateMaterial("Runtime Building Placement", buildingPlacementColor, 0f, 0.24f);
                if (buildingPlacementMaterial.HasProperty("_Banding")) buildingPlacementMaterial.SetFloat("_Banding", 0f);
                ConfigureOpaquePlacementMaterial(buildingPlacementMaterial, buildingPlacementColor);
            }
            return buildingPlacementMaterial;
        }

        private Material GetOccupiedTileVisualMaterial()
        {
            if (occupiedTileVisualMaterial == null)
            {
                occupiedTileVisualMaterial = CreateUnlitOpaqueMaterial("Runtime Occupied Tile Visual", occupiedTileVisualColor);
            }
            return occupiedTileVisualMaterial;
        }

        private static Material CreateUnlitOpaqueMaterial(string materialName, Color color)
        {
            color.a = 1f;
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                         Shader.Find("Unlit/Color") ??
                         Shader.Find("Standard");
            var material = new Material(shader) { name = materialName, color = color };
            material.SetColor("_Color", color);
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", color);
            material.SetFloat("_Surface", 0f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_AlphaClip", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            material.SetFloat("_ZWrite", 1f);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
            return material;
        }

        private static void ConfigureOpaquePlacementMaterial(Material material, Color color)
        {
            if (material == null)
            {
                return;
            }

            color.a = 1f;
            material.color = color;
            material.SetColor("_Color", color);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", 0f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_AlphaClip", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            material.SetFloat("_ZWrite", 1f);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
        }

        private static float CalculateAdjacentCellDepth(Vector3[] corners)
        {
            var total = 0f;
            var count = 0;
            for (var index = 0; index < corners.Length; index++)
            {
                var length = Vector3.Distance(corners[index], corners[(index + 1) % corners.Length]);
                if (length > 0.0001f)
                {
                    total += length;
                    count++;
                }
            }
            return count > 0 ? Mathf.Max(0.05f, total / count) : 0.5f;
        }

        private static Vector3[] BuildExtrudedPlacementCellCorners(Vector3[] corners, Vector3 normal, float surfaceOffset, float depth)
        {
            var cellCorners = new Vector3[8];
            var safeNormal = normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.forward;
            var backOffset = safeNormal * Mathf.Max(0.001f, surfaceOffset);
            var frontOffset = safeNormal * (Mathf.Max(0.001f, surfaceOffset) + Mathf.Max(0.01f, depth));
            for (var index = 0; index < 4; index++)
            {
                cellCorners[index] = corners[index] + backOffset;
                cellCorners[index + 4] = corners[index] + frontOffset;
            }
            return cellCorners;
        }

#if UNITY_EDITOR
        public GameObject EditorTestPlaceUnifiedCell(Vector3[] cellCorners, Vector3 primarySurfaceNormal, string placementKey, bool useSurfacePlanes = true)
        {
            editorTestUseSurfacePlanesForNextBuildingVisual = useSurfacePlanes;
            var normal = primarySurfaceNormal.sqrMagnitude > 0.000001f ? primarySurfaceNormal.normalized : Vector3.forward;
            var hit = new GridSurfaceHit
            {
                Normal = normal,
                PlacementSurfaceNormal = normal,
                Key = placementKey,
                HasPlacementCell = true,
                PlacementCellKey = placementKey,
                PlacementCellCorners = cellCorners != null ? (Vector3[])cellCorners.Clone() : null
            };

            PlaceCell(hit);
            placedCells.TryGetValue(placementKey, out var placed);
            return placed;
        }

        public GameObject EditorTestPlaceSurfaceCell(Vector3[] surfaceCorners, Vector3 primarySurfaceNormal, string placementKey)
        {
            var normal = primarySurfaceNormal.sqrMagnitude > 0.000001f ? primarySurfaceNormal.normalized : Vector3.forward;
            var hit = new GridSurfaceHit
            {
                Normal = normal,
                PlacementSurfaceNormal = normal,
                Corners = surfaceCorners != null ? (Vector3[])surfaceCorners.Clone() : null,
                Key = placementKey,
                HasPlacementCell = false
            };

            PlaceCell(hit);
            placedCells.TryGetValue(placementKey, out var placed);
            return placed;
        }

        public GameObject EditorTestPlaceFromWorldRay(Ray ray, out string placementKey, out int meshQuadIndex)
        {
            placementKey = string.Empty;
            meshQuadIndex = -1;
            Physics.SyncTransforms();
            GridSurfaceHit hit;
            if (!TryGetGridHitFromRay(ray, out hit))
            {
                return null;
            }

            placementKey = hit.HasPlacementCell ? GetPlacementCellKey(ref hit) : hit.Key;
            meshQuadIndex = hit.MeshQuadIndex;
            PlaceCell(hit);
            placedCells.TryGetValue(placementKey, out var placed);
            return placed;
        }

        public Vector3 EditorTestResolvePlacedExpansionNormal(GameObject placed, int meshQuadIndex, Vector3 hitNormal)
        {
            var surface = placed != null ? placed.GetComponent<GeneratedPlacedCellSurface>() : null;
            var hit = new GridSurfaceHit
            {
                PlacedCell = surface,
                MeshQuadIndex = meshQuadIndex,
                Normal = hitNormal.sqrMagnitude > 0.000001f ? hitNormal.normalized : Vector3.zero
            };
            return ResolvePlacedExpansionSurfaceNormal(hit);
        }

        public GameObject EditorTestPlaceFromPlacedCellFace(
            GameObject placed,
            int meshFaceIndex,
            Vector3[] targetCellCorners,
            string placementKey)
        {
            var surface = placed != null ? placed.GetComponent<GeneratedPlacedCellSurface>() : null;
            if (surface == null)
            {
                throw new InvalidOperationException("Missing placed surface for expansion placement test.");
            }

            var faceNormal = CalculateUnifiedCellFaceNormal(surface.WorldCorners, meshFaceIndex);
            var hit = new GridSurfaceHit
            {
                PlacedCell = surface,
                MeshQuadIndex = meshFaceIndex,
                Normal = faceNormal,
                PlacementSurfaceNormal = ResolvePlacedExpansionSurfaceNormal(new GridSurfaceHit
                {
                    PlacedCell = surface,
                    MeshQuadIndex = meshFaceIndex,
                    Normal = faceNormal
                }),
                Key = placementKey,
                HasPlacementCell = true,
                PlacementCellKey = placementKey,
                PlacementCellCorners = targetCellCorners != null ? (Vector3[])targetCellCorners.Clone() : null
            };

            PlaceCell(hit);
            placedCells.TryGetValue(placementKey, out var result);
            return result;
        }

        public GameObject EditorTestPlaceUnifiedCellByIdentity(
            int quadIndex,
            int tileX,
            int tileZ,
            int band,
            Vector3 primarySurfaceNormal,
            out string placementKey,
            out Vector3[] cellCorners)
        {
            placementKey = string.Empty;
            cellCorners = null;
            if (quadIndex < 0 || quadIndex >= Quads.Count)
            {
                return null;
            }

            var quad = Quads[quadIndex];
            if (!TryBuildUnifiedCellCorners(quad, tileX, tileZ, band, BandOverlapsWaterSurface(band), out cellCorners))
            {
                return null;
            }

            var normal = primarySurfaceNormal.sqrMagnitude > 0.000001f ? primarySurfaceNormal.normalized : Vector3.forward;
            var hit = new GridSurfaceHit
            {
                Normal = normal,
                PlacementSurfaceNormal = normal,
                Key = BuildUnifiedCellKey(quad.Id, tileX, tileZ, band),
                HasPlacementCell = true,
                PlacementCellCorners = (Vector3[])cellCorners.Clone()
            };
            SetPlacementIdentity(ref hit, quad.Id, tileX, tileZ, band);
            placementKey = GetPlacementCellKey(ref hit);
            PlaceCell(hit);
            placedCells.TryGetValue(placementKey, out var placed);
            return placed;
        }

        public int EditorTestQuadCount => Quads.Count;

        public BuildingTileV2Placement.FootprintSector[][] EditorTestQuadFootprint(int quadIndex) =>
            placementFootprints[Quads[quadIndex].Id];

        public int EditorTestVerticalBandCount => pillarVerticalBands;

        public bool EditorTestTryBuildUnifiedCellCorners(
            int quadIndex,
            int tileX,
            int tileZ,
            int band,
            out Vector3[] cellCorners)
        {
            cellCorners = null;
            if (quadIndex < 0 || quadIndex >= Quads.Count)
            {
                return false;
            }

            return TryBuildUnifiedCellCorners(
                Quads[quadIndex],
                tileX,
                tileZ,
                band,
                BandOverlapsWaterSurface(band),
                out cellCorners);
        }

        public int EditorTestFindAdjacentQuadIndex(int quadIndex, int edgeIndex)
        {
            if (quadIndex < 0 || quadIndex >= Quads.Count || edgeIndex < 0 || edgeIndex > 3)
            {
                return -1;
            }

            var tileX = 0;
            var tileZ = 0;
            return TryFindAdjacentQuadAcrossEdge(Quads[quadIndex], edgeIndex, out var adjacentQuad, ref tileX, ref tileZ)
                ? Quads.IndexOf(adjacentQuad)
                : -1;
        }

        public GameObject EditorTestPlaceResolvedFromPlacedCellFace(
            GameObject placed,
            int meshFaceIndex,
            string fallbackKey,
            out string placementKey,
            out Vector3[] resolvedCellCorners,
            out Vector3 resolvedSurfaceNormal)
        {
            placementKey = string.Empty;
            resolvedCellCorners = null;
            resolvedSurfaceNormal = Vector3.zero;
            var surface = placed != null ? placed.GetComponent<GeneratedPlacedCellSurface>() : null;
            if (surface == null)
            {
                return null;
            }

            var faceNormal = CalculateUnifiedCellFaceNormal(surface.WorldCorners, meshFaceIndex);
            var hit = new GridSurfaceHit
            {
                PlacedCell = surface,
                MeshQuadIndex = meshFaceIndex,
                Normal = faceNormal,
                PlacementSurfaceNormal = surface.PrimarySurfaceNormal,
                Key = fallbackKey
            };
            ResolvePlacedPlacementCell(ref hit);
            if (!hit.HasPlacementCell || hit.PlacementCellCorners == null)
            {
                return null;
            }

            placementKey = GetPlacementCellKey(ref hit);
            resolvedCellCorners = (Vector3[])hit.PlacementCellCorners.Clone();
            resolvedSurfaceNormal = hit.PlacementSurfaceNormal;
            PlaceCell(hit);
            placedCells.TryGetValue(placementKey, out var result);
            return result;
        }

        public int EditorTestBestPrimaryFaceIndex(GameObject placed)
        {
            var surface = placed != null ? placed.GetComponent<GeneratedPlacedCellSurface>() : null;
            if (surface == null)
            {
                return -1;
            }

            return TryFindBestUnifiedCellFaceIndex(surface.WorldCorners, surface.PrimarySurfaceNormal, out var faceIndex)
                ? faceIndex
                : -1;
        }

        public int EditorTestActiveCellOutlineBuildCount => editorTestActiveCellOutlineBuildCount;
        public int EditorTestActiveCellOutlineVertexCount => activeCellOutlineMesh != null ? activeCellOutlineMesh.vertexCount : 0;
        public int EditorTestPillarRenderVertexCount
        {
            get
            {
                var count = 0;
                foreach (var chunk in pillarSurfaceChunks.Values) count += chunk.Mesh.vertexCount;
                return count;
            }
        }

        public int EditorTestPillarBuildingTileCellCount
        {
            get
            {
                var count = 0;
                foreach (var chunk in pillarSurfaceChunks.Values) count += chunk.SurfaceCellCount;
                return count;
            }
        }

        public void EditorTestResetActiveCellOutlineBuildCount()
        {
            editorTestActiveCellOutlineBuildCount = 0;
            ClearActiveCellOutlineCache();
            DestroyActiveCellOutlineVisual();
        }

        public void EditorTestShowActiveCellOutlineForPlacedCell(GameObject placed, int meshFaceIndex, int repeatCount)
        {
            var surface = placed != null ? placed.GetComponent<GeneratedPlacedCellSurface>() : null;
            var collider = placed != null ? placed.GetComponent<Collider>() : null;
            var meshFilter = placed != null ? placed.GetComponent<MeshFilter>() : null;
            var mesh = meshFilter != null ? meshFilter.sharedMesh : null;
            if (surface == null || collider == null || mesh == null)
            {
                throw new InvalidOperationException("Missing placed cell test surface.");
            }
            if (meshFaceIndex < 0 || meshFaceIndex >= PlacedCellFaceVertexIndices.GetLength(0))
            {
                throw new InvalidOperationException("Invalid placed cell face index " + meshFaceIndex + ".");
            }

            var vertices = mesh.vertices;
            var corners = new Vector3[4];
            for (var corner = 0; corner < 4; corner++)
            {
                corners[corner] = collider.transform.TransformPoint(vertices[PlacedCellFaceVertexIndices[meshFaceIndex, corner]]);
            }

            var normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]);
            normal = normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.forward;
            var hit = new GridSurfaceHit
            {
                Collider = collider,
                MeshQuadIndex = meshFaceIndex,
                PlacedCell = surface,
                Corners = corners,
                Normal = normal,
                PlacementSurfaceNormal = surface.PrimarySurfaceNormal,
                Key = surface.PlacementKey + ":face:" + meshFaceIndex
            };
            ResolveUnifiedPlacementCell(ref hit);
            for (var index = 0; index < repeatCount; index++)
            {
                ShowActiveCellOutline(hit);
            }
        }

        public bool EditorTestRaycastPlacedCells(Ray ray, out string placementKey, out int faceIndex)
        {
            placementKey = string.Empty;
            faceIndex = -1;
            if (!TryRaycastPlacedCells(ray, out var hit, out _))
            {
                return false;
            }

            placementKey = hit.PlacedCell != null ? hit.PlacedCell.PlacementKey : string.Empty;
            faceIndex = hit.MeshQuadIndex;
            return hit.PlacedCell != null;
        }

        public int EditorTestRaycastPlacedCellsRepeated(Ray ray, int repeatCount)
        {
            var hitCount = 0;
            for (var index = 0; index < repeatCount; index++)
            {
                GridSurfaceHit hit;
                float distance;
                if (TryRaycastPlacedCells(ray, out hit, out distance) && hit.PlacedCell != null)
                {
                    hitCount++;
                }
            }

            return hitCount;
        }

        public int EditorTestRaycastAndShowPlacedOutlineRepeated(Ray ray, int repeatCount)
        {
            var hitCount = 0;
            for (var index = 0; index < repeatCount; index++)
            {
                GridSurfaceHit hit;
                float distance;
                if (!TryRaycastPlacedCells(ray, out hit, out distance) || hit.PlacedCell == null)
                {
                    continue;
                }

                ShowActiveCellOutline(hit);
                hitCount++;
            }

            return hitCount;
        }

        public long EditorTestMeasurePlacedHoverAllocatedBytes(Ray ray, int repeatCount, out int hitCount)
        {
            EditorTestRaycastAndShowPlacedOutlineRepeated(ray, 1);
            var before = GC.GetAllocatedBytesForCurrentThread();
            hitCount = EditorTestRaycastAndShowPlacedOutlineRepeated(ray, repeatCount);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        public void EditorTestRebuildBuildingVisualBatch()
        {
            RebuildBuildingVisualBatch();
        }

        public void EditorTestInvalidateBuildingVisualBatchForAnimation()
        {
            InvalidateBuildingVisualBatchForAnimation();
        }

        public int EditorTestEnabledAuthoredTileRendererCount()
        {
            var count = 0;
            foreach (var entry in placedCells)
            {
                var placed = entry.Value;
                var detail = placed != null ? placed.transform.Find("Building Tile Detail") : null;
                if (detail == null)
                {
                    continue;
                }

                var renderers = detail.GetComponentsInChildren<MeshRenderer>(true);
                for (var index = 0; index < renderers.Length; index++)
                {
                    if (renderers[index] != null && renderers[index].enabled)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        public int EditorTestEnabledBatchedBuildingRendererCount()
        {
            var count = 0;
            foreach (var batch in buildingBatches.Values)
                if (batch.Object.activeSelf) count++;
            return count;
        }

        public int EditorTestAuthoredTileSourceVertexCount()
        {
            var count = 0;
            foreach (var entry in placedCells)
            {
                var placed = entry.Value;
                var detail = placed != null ? placed.transform.Find("Building Tile Detail") : null;
                if (detail == null)
                {
                    continue;
                }

                var filters = detail.GetComponentsInChildren<MeshFilter>(true);
                for (var index = 0; index < filters.Length; index++)
                {
                    var mesh = filters[index] != null ? filters[index].sharedMesh : null;
                    if (mesh != null)
                    {
                        count += mesh.vertexCount;
                    }
                }
            }

            return count;
        }

        public int EditorTestBatchedBuildingVertexCount()
        {
            var count = 0;
            foreach (var batch in buildingBatches.Values) count += batch.Mesh.vertexCount;
            return count;
        }

        public bool EditorTestRemoveCellByKey(string key)
        {
            if (!placedCells.ContainsKey(key))
            {
                return false;
            }

            RemoveCellByKey(key);
            return true;
        }

        public bool EditorTestRemoveInitialPillarCellFromWorldRay(Ray ray, out int beforeCount, out int afterCount)
        {
            beforeCount = removedPillarBuildingTileCells.Count;
            afterCount = removedPillarBuildingTileCells.Count;
            GridSurfaceHit hit;
            if (!TryGetGridHitFromRay(ray, out hit) || !hit.IsPillar || hit.PlacedCell != null)
            {
                return false;
            }

            var removed = TryRemoveInitialPillarCell(hit);
            afterCount = removedPillarBuildingTileCells.Count;
            return removed;
        }
#endif

        private struct GridSurfaceHit
        {
            public Collider Collider;
            public int MeshQuadIndex;
            public bool IsPillar;
            public GeneratedPlacedCellSurface PlacedCell;
            public Vector3[] Corners;
            public Vector3 Normal;
            public Vector3 PlacementSurfaceNormal;
            public Vector3 Point;
            public string Key;
            public bool HasPlacementCell;
            public string PlacementCellKey;
            public bool HasPlacementIdentity;
            public int PlacementQuadId;
            public int PlacementTileX;
            public int PlacementTileZ;
            public int PlacementBand;
            public Vector3[] PlacementCellCorners;
        }

        internal Mesh BuildWaterQuadMesh(List<Quad> quads, string meshName)
        {
            var repeat = Mathf.Max(1, waterTileRepeat);
            var startTile = -repeat / 2;
            var endTile = startTile + repeat - 1;
            var centralQuadCount = quads.Count;
            var outerTileCount = repeat * repeat - 1;
            var totalQuadCount = centralQuadCount + outerTileCount * Quads.Count;
            var mesh = new Mesh { name = meshName };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            var meshVertices = new Vector3[totalQuadCount * 4];
            var uvs = new Vector2[totalQuadCount * 4];
            var triangles = new int[totalQuadCount * 6];
            var outputQuad = 0;

            for (var tileZ = startTile; tileZ <= endTile; tileZ++)
            {
                for (var tileX = startTile; tileX <= endTile; tileX++)
                {
                    var source = tileX == 0 && tileZ == 0 ? quads : Quads;
                    for (var quadIndex = 0; quadIndex < source.Count; quadIndex++)
                    {
                        WriteWaterQuadVertices(meshVertices, triangles, outputQuad++, source[quadIndex], tileX, tileZ);
                    }
                }
            }

            var bounds = new Bounds(meshVertices.Length > 0 ? meshVertices[0] : Vector3.zero, Vector3.zero);
            for (var vertexIndex = 1; vertexIndex < meshVertices.Length; vertexIndex++)
            {
                bounds.Encapsulate(meshVertices[vertexIndex]);
            }
            for (var vertexIndex = 0; vertexIndex < meshVertices.Length; vertexIndex++)
            {
                var vertex = meshVertices[vertexIndex];
                uvs[vertexIndex] = new Vector2(
                    Mathf.InverseLerp(bounds.min.x, bounds.max.x, vertex.x),
                    Mathf.InverseLerp(bounds.min.z, bounds.max.z, vertex.z));
            }
            mesh.vertices = meshVertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void WriteWaterQuadVertices(
            Vector3[] meshVertices,
            int[] triangles,
            int outputQuad,
            Quad quad,
            int tileX,
            int tileZ)
        {
            var vertexBase = outputQuad * 4;
            for (var corner = 0; corner < 4; corner++)
            {
                meshVertices[vertexBase + corner] = generatedRoot.InverseTransformPoint(
                    MapWaterTileVertex(quad.GetVertex(corner), quad.Centroid.x, tileX, tileZ));
            }

            var triangleBase = outputQuad * 6;
            triangles[triangleBase] = vertexBase;
            triangles[triangleBase + 1] = vertexBase + 2;
            triangles[triangleBase + 2] = vertexBase + 1;
            triangles[triangleBase + 3] = vertexBase;
            triangles[triangleBase + 4] = vertexBase + 3;
            triangles[triangleBase + 5] = vertexBase + 2;
        }

        internal Mesh BuildWaterGridLineMesh(List<Quad> quads, float lineWidth, float surfaceOffset, string meshName)
        {
            var repeat = Mathf.Max(1, waterTileRepeat);
            var startTile = -repeat / 2;
            var endTile = startTile + repeat - 1;
            var tileEdgePairs = new List<Vector2Int>();
            var tileEdgeAnchors = new List<float>();
            CollectWaterEdges(Quads, tileEdgePairs, tileEdgeAnchors);
            var centralEdgePairs = new List<Vector2Int>();
            var centralEdgeAnchors = new List<float>();
            CollectWaterEdges(quads, centralEdgePairs, centralEdgeAnchors);
            var wrapEdgePairs = new List<Vector2Int>();
            CollectPeriodicWrapEdges(Quads, wrapEdgePairs);
            var zStitchPairs = new List<Vector2Int>();
            CollectVerticalTileStitchPairs(zStitchPairs);

            var totalEdgeCount = centralEdgePairs.Count +
                                 (repeat * repeat - 1) * tileEdgePairs.Count +
                                 wrapEdgePairs.Count * repeat * Mathf.Max(0, repeat - 1) +
                                 zStitchPairs.Count * repeat * Mathf.Max(0, repeat - 1);
            var mesh = new Mesh { name = meshName };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            var maximumJointCount = totalEdgeCount * 2;
            var maximumQuadCount = totalEdgeCount + maximumJointCount;
            var lineVertices = new Vector3[maximumQuadCount * 4];
            var waterSampleCoordinates = new Vector2[maximumQuadCount * 4];
            var triangles = new int[maximumQuadCount * 12];
            var halfWidth = Mathf.Max(0.0005f, lineWidth * 0.5f);
            var outputEdge = 0;
            var waterJointCenters = new List<Vector3>();
            var waterJointKeys = new HashSet<Vector2Int>();

            for (var tileZ = startTile; tileZ <= endTile; tileZ++)
            {
                for (var tileX = startTile; tileX <= endTile; tileX++)
                {
                    var edgePairs = tileX == 0 && tileZ == 0 ? centralEdgePairs : tileEdgePairs;
                    var edgeAnchors = tileX == 0 && tileZ == 0 ? centralEdgeAnchors : tileEdgeAnchors;
                    for (var edgeIndex = 0; edgeIndex < edgePairs.Count; edgeIndex++)
                    {
                        WriteWaterLineVertices(
                            lineVertices,
                            waterSampleCoordinates,
                            triangles,
                            outputEdge++,
                            edgePairs[edgeIndex],
                            edgeAnchors[edgeIndex],
                            tileX,
                            tileZ,
                            halfWidth,
                            surfaceOffset,
                            waterJointCenters,
                            waterJointKeys);
                    }
                }
            }
            for (var tileZ = startTile; tileZ < endTile; tileZ++)
            {
                for (var tileX = startTile; tileX <= endTile; tileX++)
                {
                    for (var edgeIndex = 0; edgeIndex < zStitchPairs.Count; edgeIndex++)
                    {
                        var pair = zStitchPairs[edgeIndex];
                        WriteWaterLineVertices(
                            lineVertices,
                            waterSampleCoordinates,
                            triangles,
                            outputEdge++,
                            pair.x,
                            Vertices[pair.x].x,
                            tileX,
                            tileZ,
                            pair.y,
                            Vertices[pair.y].x,
                            tileX,
                            tileZ + 1,
                            halfWidth,
                            surfaceOffset,
                            waterJointCenters,
                            waterJointKeys);
                    }
                }
            }
            for (var tileZ = startTile; tileZ <= endTile; tileZ++)
            {
                for (var tileX = startTile; tileX < endTile; tileX++)
                {
                    for (var edgeIndex = 0; edgeIndex < wrapEdgePairs.Count; edgeIndex++)
                    {
                        var pair = wrapEdgePairs[edgeIndex];
                        WriteWaterLineVertices(
                            lineVertices,
                            waterSampleCoordinates,
                            triangles,
                            outputEdge++,
                            pair.x,
                            Vertices[pair.x].x,
                            tileX,
                            tileZ,
                            pair.y,
                            Vertices[pair.y].x,
                            tileX + 1,
                            tileZ,
                            halfWidth,
                            surfaceOffset,
                            waterJointCenters,
                            waterJointKeys);
                    }
                }
            }

            for (var jointIndex = 0; jointIndex < waterJointCenters.Count; jointIndex++)
            {
                WriteWaterJointVertices(
                    lineVertices,
                    waterSampleCoordinates,
                    triangles,
                    outputEdge++,
                    waterJointCenters[jointIndex],
                    halfWidth,
                    surfaceOffset);
            }

            Array.Resize(ref lineVertices, outputEdge * 4);
            Array.Resize(ref waterSampleCoordinates, outputEdge * 4);
            Array.Resize(ref triangles, outputEdge * 12);

            var bounds = new Bounds(lineVertices.Length > 0 ? lineVertices[0] : Vector3.zero, Vector3.zero);
            for (var vertexIndex = 1; vertexIndex < lineVertices.Length; vertexIndex++)
            {
                bounds.Encapsulate(lineVertices[vertexIndex]);
            }
            var uvs = new Vector2[lineVertices.Length];
            for (var vertexIndex = 0; vertexIndex < lineVertices.Length; vertexIndex++)
            {
                var vertex = lineVertices[vertexIndex];
                uvs[vertexIndex] = new Vector2(
                    Mathf.InverseLerp(bounds.min.x, bounds.max.x, vertex.x),
                    Mathf.InverseLerp(bounds.min.z, bounds.max.z, vertex.z));
            }
            mesh.vertices = lineVertices;
            mesh.uv = uvs;
            mesh.uv2 = waterSampleCoordinates;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            ValidateLineMeshWaterSamples(mesh);
            return mesh;
        }

        private static void ValidateLineMeshWaterSamples(Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            var samples = mesh.uv2;
            if (samples == null || samples.Length != mesh.vertexCount || mesh.vertexCount % 4 != 0)
            {
                Debug.LogWarning("Grid line mesh is missing per-endpoint water sample coordinates: " + mesh.name);
                return;
            }

            for (var vertexBase = 0; vertexBase < samples.Length; vertexBase += 4)
            {
                var sampleA = samples[vertexBase];
                var sampleB = samples[vertexBase + 1];
                var sampleC = samples[vertexBase + 2];
                var sampleD = samples[vertexBase + 3];
                if (!IsFinite(sampleA) || !IsFinite(sampleB) || !IsFinite(sampleC) || !IsFinite(sampleD))
                {
                    Debug.LogWarning("Grid line mesh has invalid water sample coordinates: " + mesh.name);
                    return;
                }

                if ((sampleA - sampleB).sqrMagnitude > 0.000001f ||
                    (sampleC - sampleD).sqrMagnitude > 0.000001f)
                {
                    Debug.LogWarning("Grid line mesh has split water samples on a widened endpoint: " + mesh.name);
                    return;
                }

                var looksLikeJointPatch = (sampleA - sampleC).sqrMagnitude <= 0.000001f;
                if (looksLikeJointPatch && (sampleA - sampleD).sqrMagnitude > 0.000001f)
                {
                    Debug.LogWarning("Grid line joint patch has split water samples: " + mesh.name);
                    return;
                }
            }
        }

        private static bool IsFinite(Vector2 value)
        {
            return !float.IsNaN(value.x) && !float.IsNaN(value.y) &&
                   !float.IsInfinity(value.x) && !float.IsInfinity(value.y);
        }

        internal void ValidateWaterGridLineCoverage(Mesh waterLineMesh)
        {
            if (waterLineMesh == null)
            {
                throw new InvalidOperationException("Water grid line mesh is missing; seam coverage cannot be verified.");
            }

            var samples = waterLineMesh.uv2;
            if (samples == null || samples.Length != waterLineMesh.vertexCount || waterLineMesh.vertexCount % 4 != 0)
            {
                throw new InvalidOperationException("Water grid line mesh is missing sample coordinates; seam coverage cannot be verified.");
            }

            var renderedWaterEdges = new HashSet<string>();
            for (var vertexBase = 0; vertexBase < samples.Length; vertexBase += 4)
            {
                var start = samples[vertexBase];
                var end = samples[vertexBase + 2];
                if ((start - end).sqrMagnitude <= 0.000001f)
                {
                    continue;
                }
                renderedWaterEdges.Add(WaterSampleEdgeKey(start, end));
            }

            if (renderedWaterEdges.Count == 0)
            {
                throw new InvalidOperationException("Water grid line mesh did not render any valid grid edge.");
            }
        }

        private static string WaterSampleEdgeKey(Vector2 a, Vector2 b)
        {
            var qa = QuantizeWaterSample(a);
            var qb = QuantizeWaterSample(b);
            if (qa.x > qb.x || qa.x == qb.x && qa.y > qb.y)
            {
                var swap = qa;
                qa = qb;
                qb = swap;
            }
            return qa.x + "," + qa.y + "|" + qb.x + "," + qb.y;
        }

        private static Vector2Int QuantizeWaterSample(Vector2 sample)
        {
            return new Vector2Int(
                Mathf.RoundToInt(sample.x * 1000f),
                Mathf.RoundToInt(sample.y * 1000f));
        }

        private void CollectWaterEdges(List<Quad> quads, List<Vector2Int> edgePairs, List<float> edgeAnchors)
        {
            var uniqueEdges = new HashSet<ulong>();
            for (var quadIndex = 0; quadIndex < quads.Count; quadIndex++)
            {
                var quad = quads[quadIndex];
                for (var edge = 0; edge < 4; edge++)
                {
                    var a = quad.GetVertex(edge);
                    var b = quad.GetVertex((edge + 1) % 4);
                    var key = EdgeKey(a, b);
                    if (!uniqueEdges.Add(key)) continue;
                    edgePairs.Add(new Vector2Int(a, b));
                    edgeAnchors.Add(quad.Centroid.x);
                }
            }
        }

        private void CollectVerticalTileStitchPairs(List<Vector2Int> stitchPairs)
        {
            var bottom = new List<int>();
            var top = new List<int>();
            var tolerance = Mathf.Max(0.0001f, (yMax - yMin) * 0.0005f);
            for (var vertex = 0; vertex < Vertices.Count; vertex++)
            {
                var point = Vertices[vertex];
                if (Mathf.Abs(point.y - yMin) <= tolerance)
                {
                    bottom.Add(vertex);
                }
                else if (Mathf.Abs(point.y - yMax) <= tolerance)
                {
                    top.Add(vertex);
                }
            }

            bottom.Sort((left, right) => Vertices[left].x.CompareTo(Vertices[right].x));
            top.Sort((left, right) => Vertices[left].x.CompareTo(Vertices[right].x));
            if (bottom.Count == 0 || top.Count == 0)
            {
                return;
            }

            var usedTop = new HashSet<int>();
            for (var bottomIndex = 0; bottomIndex < bottom.Count; bottomIndex++)
            {
                var bottomVertex = bottom[bottomIndex];
                var topVertex = FindNearestUnusedThetaVertex(Vertices[bottomVertex].x, top, usedTop);
                if (topVertex < 0)
                {
                    continue;
                }
                stitchPairs.Add(new Vector2Int(topVertex, bottomVertex));
                usedTop.Add(topVertex);
            }
        }

        private int FindNearestUnusedThetaVertex(float theta, List<int> candidates, HashSet<int> used)
        {
            var bestVertex = -1;
            var bestDistance = float.MaxValue;
            for (var index = 0; index < candidates.Count; index++)
            {
                var candidate = candidates[index];
                if (used.Contains(candidate))
                {
                    continue;
                }
                var distance = Mathf.Abs(TownscaperGridTopology.ShortestThetaDelta(theta, Vertices[candidate].x));
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestVertex = candidate;
                }
            }
            return bestVertex;
        }

        private void CollectPeriodicWrapEdges(List<Quad> quads, List<Vector2Int> wrapEdgePairs)
        {
            var uniqueEdges = new HashSet<ulong>();
            for (var quadIndex = 0; quadIndex < quads.Count; quadIndex++)
            {
                var quad = quads[quadIndex];
                for (var edge = 0; edge < 4; edge++)
                {
                    var a = quad.GetVertex(edge);
                    var b = quad.GetVertex((edge + 1) % 4);
                    var key = EdgeKey(a, b);
                    if (!uniqueEdges.Add(key)) continue;

                    var rawThetaDelta = Vertices[b].x - Vertices[a].x;
                    if (rawThetaDelta > Mathf.PI)
                    {
                        wrapEdgePairs.Add(new Vector2Int(b, a));
                    }
                    else if (rawThetaDelta < -Mathf.PI)
                    {
                        wrapEdgePairs.Add(new Vector2Int(a, b));
                    }
                }
            }
        }

        private static ulong EdgeKey(int a, int b)
        {
            var min = Mathf.Min(a, b);
            var max = Mathf.Max(a, b);
            return ((ulong)(uint)min << 32) | (uint)max;
        }

        private void WriteWaterLineVertices(
            Vector3[] lineVertices,
            Vector2[] waterSampleCoordinates,
            int[] triangles,
            int outputEdge,
            Vector2Int pair,
            float anchor,
            int tileX,
            int tileZ,
            float halfWidth,
            float surfaceOffset,
            List<Vector3> waterJointCenters,
            HashSet<Vector2Int> waterJointKeys)
        {
            var start = MapWaterTileVertex(pair.x, anchor, tileX, tileZ);
            var end = MapWaterTileVertex(pair.y, anchor, tileX, tileZ);
            WriteWaterLineVertices(lineVertices, waterSampleCoordinates, triangles, outputEdge, start, end, halfWidth, surfaceOffset);
            RegisterWaterJoint(waterJointCenters, waterJointKeys, start);
            RegisterWaterJoint(waterJointCenters, waterJointKeys, end);
        }

        private void WriteWaterLineVertices(
            Vector3[] lineVertices,
            Vector2[] waterSampleCoordinates,
            int[] triangles,
            int outputEdge,
            int startVertex,
            float startAnchor,
            int startTileX,
            int startTileZ,
            int endVertex,
            float endAnchor,
            int endTileX,
            int endTileZ,
            float halfWidth,
            float surfaceOffset,
            List<Vector3> waterJointCenters,
            HashSet<Vector2Int> waterJointKeys)
        {
            var start = MapWaterTileVertex(startVertex, startAnchor, startTileX, startTileZ);
            var end = MapWaterTileVertex(endVertex, endAnchor, endTileX, endTileZ);
            WriteWaterLineVertices(lineVertices, waterSampleCoordinates, triangles, outputEdge, start, end, halfWidth, surfaceOffset);
            RegisterWaterJoint(waterJointCenters, waterJointKeys, start);
            RegisterWaterJoint(waterJointCenters, waterJointKeys, end);
        }

        private void WriteWaterLineVertices(
            Vector3[] lineVertices,
            Vector2[] waterSampleCoordinates,
            int[] triangles,
            int outputEdge,
            Vector3 start,
            Vector3 end,
            float halfWidth,
            float surfaceOffset)
        {
            var normal = transform.up;
            var segment = end - start;
            var direction = segment.sqrMagnitude > 0.000001f ? segment.normalized : transform.right;
            var side = Vector3.Cross(normal, direction).normalized * halfWidth;
            var sampleStart = start;
            var sampleEnd = end;
            start += normal * surfaceOffset;
            end += normal * surfaceOffset;
            var vertexBase = outputEdge * 4;
            lineVertices[vertexBase] = generatedRoot.InverseTransformPoint(start - side);
            lineVertices[vertexBase + 1] = generatedRoot.InverseTransformPoint(start + side);
            lineVertices[vertexBase + 2] = generatedRoot.InverseTransformPoint(end + side);
            lineVertices[vertexBase + 3] = generatedRoot.InverseTransformPoint(end - side);
            waterSampleCoordinates[vertexBase] = new Vector2(sampleStart.x, sampleStart.z);
            waterSampleCoordinates[vertexBase + 1] = new Vector2(sampleStart.x, sampleStart.z);
            waterSampleCoordinates[vertexBase + 2] = new Vector2(sampleEnd.x, sampleEnd.z);
            waterSampleCoordinates[vertexBase + 3] = new Vector2(sampleEnd.x, sampleEnd.z);
            var triangleBase = outputEdge * 12;
            triangles[triangleBase] = vertexBase;
            triangles[triangleBase + 1] = vertexBase + 1;
            triangles[triangleBase + 2] = vertexBase + 2;
            triangles[triangleBase + 3] = vertexBase;
            triangles[triangleBase + 4] = vertexBase + 2;
            triangles[triangleBase + 5] = vertexBase + 3;
            triangles[triangleBase + 6] = vertexBase;
            triangles[triangleBase + 7] = vertexBase + 2;
            triangles[triangleBase + 8] = vertexBase + 1;
            triangles[triangleBase + 9] = vertexBase;
            triangles[triangleBase + 10] = vertexBase + 3;
            triangles[triangleBase + 11] = vertexBase + 2;
        }

        private void WriteWaterJointVertices(
            Vector3[] lineVertices,
            Vector2[] waterSampleCoordinates,
            int[] triangles,
            int outputQuad,
            Vector3 center,
            float halfWidth,
            float surfaceOffset)
        {
            var normal = transform.up;
            var right = transform.right.normalized * halfWidth;
            var forward = transform.forward.normalized * halfWidth;
            var sampleCenter = center;
            center += normal * surfaceOffset;
            var vertexBase = outputQuad * 4;
            lineVertices[vertexBase] = generatedRoot.InverseTransformPoint(center - right - forward);
            lineVertices[vertexBase + 1] = generatedRoot.InverseTransformPoint(center + right - forward);
            lineVertices[vertexBase + 2] = generatedRoot.InverseTransformPoint(center + right + forward);
            lineVertices[vertexBase + 3] = generatedRoot.InverseTransformPoint(center - right + forward);
            waterSampleCoordinates[vertexBase] = new Vector2(sampleCenter.x, sampleCenter.z);
            waterSampleCoordinates[vertexBase + 1] = new Vector2(sampleCenter.x, sampleCenter.z);
            waterSampleCoordinates[vertexBase + 2] = new Vector2(sampleCenter.x, sampleCenter.z);
            waterSampleCoordinates[vertexBase + 3] = new Vector2(sampleCenter.x, sampleCenter.z);
            var triangleBase = outputQuad * 12;
            triangles[triangleBase] = vertexBase;
            triangles[triangleBase + 1] = vertexBase + 1;
            triangles[triangleBase + 2] = vertexBase + 2;
            triangles[triangleBase + 3] = vertexBase;
            triangles[triangleBase + 4] = vertexBase + 2;
            triangles[triangleBase + 5] = vertexBase + 3;
            triangles[triangleBase + 6] = vertexBase;
            triangles[triangleBase + 7] = vertexBase + 2;
            triangles[triangleBase + 8] = vertexBase + 1;
            triangles[triangleBase + 9] = vertexBase;
            triangles[triangleBase + 10] = vertexBase + 3;
            triangles[triangleBase + 11] = vertexBase + 2;
        }

        private static void RegisterWaterJoint(List<Vector3> centers, HashSet<Vector2Int> keys, Vector3 center)
        {
            var key = new Vector2Int(
                Mathf.RoundToInt(center.x * 1000f),
                Mathf.RoundToInt(center.z * 1000f));
            if (keys.Add(key))
            {
                centers.Add(center);
            }
        }

        private Vector3 GetWaterTileOffset(int tileX, int tileZ)
        {
            var scale = pillarWorldRadius / Mathf.Max(0.0001f, pillarRadius);
            var tileWidth = Mathf.PI * 2f * scale;
            var tileDepth = (yMax - yMin) * scale;
            return transform.right * (tileWidth * tileX) + transform.forward * (tileDepth * tileZ);
        }

        private Vector3 ProjectPointToWaterHeight(Vector3 worldPoint)
        {
            var local = transform.InverseTransformPoint(worldPoint);
            local.y = waterHeight;
            return transform.TransformPoint(local);
        }

        private Bounds GetBaseWaterTileBounds()
        {
            if (hasCachedBaseWaterTileBounds)
            {
                return cachedBaseWaterTileBounds;
            }

            var bounds = new Bounds(MapPlanarVertex(Vertices[Quads[0].A], Quads[0].Centroid.x, waterHeight), Vector3.zero);
            for (var quadIndex = 0; quadIndex < Quads.Count; quadIndex++)
            {
                var quad = Quads[quadIndex];
                for (var corner = 0; corner < 4; corner++)
                {
                    bounds.Encapsulate(MapPlanarVertex(Vertices[quad.GetVertex(corner)], quad.Centroid.x, waterHeight));
                }
            }
            cachedBaseWaterTileBounds = bounds;
            hasCachedBaseWaterTileBounds = true;
            return bounds;
        }

        private void ValidateTopologyAndSeam()
        {
            if (Quads.Count == 0 || PillarQuads.Count == 0 || waterQuads.Count == 0)
            {
                throw new InvalidOperationException("Boolean Townscaper partition must produce pillar and water quads.");
            }
            if (seamVertexIds.Count == 0 || seamEdges.Count == 0)
            {
                throw new InvalidOperationException("Boolean partition did not create a shared pillar/water seam.");
            }
            var expectedQuadCount = useNearRightAngleGrid
                ? 4 * nodesPerRing * (yLevels - 1)
                : gridData.DissolvedRhombusCount * 4 + gridData.RemainingTriangleCount * 3;
            if (Quads.Count != expectedQuadCount ||
                (!useNearRightAngleGrid && (gridData.DissolvedRhombusCount == 0 || gridData.RemainingTriangleCount == 0)))
            {
                throw new InvalidOperationException("Grid subdivision did not produce the expected number of quads.");
            }

            for (var quadIndex = 0; quadIndex < PillarQuads.Count; quadIndex++)
            {
                if (!IsQuadCoveredByPillar(PillarQuads[quadIndex]))
                {
                    throw new InvalidOperationException("Pillar partition contains a tile outside the island footprint.");
                }
            }
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                if (IsQuadCoveredByPillar(waterQuads[quadIndex]))
                {
                    throw new InvalidOperationException("Water partition retained a tile covered by the island footprint.");
                }
            }

            var waterEdgeKeys = BuildEdgeKeySet(waterQuads);
            for (var edgeIndex = 0; edgeIndex < seamEdges.Count; edgeIndex++)
            {
                if (!waterEdgeKeys.Contains(EdgeKey(seamEdges[edgeIndex].x, seamEdges[edgeIndex].y)))
                {
                    throw new InvalidOperationException("Pillar/water seam edge is missing from the water grid edge set.");
                }
            }

            var minimumSeamSpacing = float.MaxValue;
            var maximumSeamSpacing = 0f;
            for (var edgeIndex = 0; edgeIndex < seamEdges.Count; edgeIndex++)
            {
                var edge = seamEdges[edgeIndex];
                var spacing = Vector3.Distance(MapWaterVertex(Vertices[edge.x]), MapWaterVertex(Vertices[edge.y]));
                minimumSeamSpacing = Mathf.Min(minimumSeamSpacing, spacing);
                maximumSeamSpacing = Mathf.Max(maximumSeamSpacing, spacing);
            }
            var verticalTileBoundaryError = CalculateVerticalTileBoundaryError();
            float minimumWaterAngle;
            float maximumWaterAngle;
            CalculateWaterAngleRange(out minimumWaterAngle, out maximumWaterAngle);
            float minimumPillarAngle;
            float maximumPillarAngle;
            CalculateAngleRange(PillarQuads, out minimumPillarAngle, out maximumPillarAngle);
            if (useNearRightAngleGrid &&
                (Mathf.Min(minimumWaterAngle, minimumPillarAngle) < 90f - TownscaperGridTopology.NearRightAngleTolerance ||
                 Mathf.Max(maximumWaterAngle, maximumPillarAngle) > 90f + TownscaperGridTopology.NearRightAngleTolerance ||
                 verticalTileBoundaryError > 0.0001f))
            {
                throw new InvalidOperationException("The near-right-angle grid exceeded its angle or boundary alignment tolerance.");
            }
            const float diagnosticAcuteAngle = 60f;
            var acuteCornerCount = CountWaterCornersBelow(diagnosticAcuteAngle);
            var acutePillarCornerCount = CountCornersBelow(PillarQuads, diagnosticAcuteAngle);
            float minimumPlacementAngle;
            float maximumPlacementAngle;
            int acutePlacementCornerCount;
            CalculatePlacementAngleRange(
                placementMinimumAngle,
                out minimumPlacementAngle,
                out maximumPlacementAngle,
                out acutePlacementCornerCount);
            var extremeCornerCount40 = CountWaterCornersBelow(40f);
            var extremeCornerCount45 = CountWaterCornersBelow(45f);
            var targetCornerCount = CountWaterCornersBelow(acuteCornerMinimumAngle);
            string extremeCornerDetails;
            DescribeWaterCornersBelow(40f, out extremeCornerDetails);
            var acuteSeamCornerCount = CountWaterCornersBelowAtSeam(diagnosticAcuteAngle);
            var acuteSeamCornerDetails = DescribeWaterCornersBelowAtSeam(diagnosticAcuteAngle);
            string acuteBoundaryDetails;
            var acuteBoundaryCount = DescribeSeamBoundaryAnglesBelow(diagnosticAcuteAngle, out acuteBoundaryDetails);
            float minimumWaterEdgeRatio;
            float maximumWaterEdgeRatio;
            CalculateWaterEdgeRatioRange(out minimumWaterEdgeRatio, out maximumWaterEdgeRatio);
            float minimumWaterWorldEdge;
            float maximumWaterWorldEdge;
            float minimumWaterAreaRatio;
            float maximumWaterAreaRatio;
            CalculateWaterWorldCellSizeRange(
                out minimumWaterWorldEdge,
                out maximumWaterWorldEdge,
                out minimumWaterAreaRatio,
                out maximumWaterAreaRatio);
            float minimumPillarSideRatio;
            float maximumPillarSideRatio;
            CalculatePillarSideCellRatioRange(out minimumPillarSideRatio, out maximumPillarSideRatio);

            Debug.Log("Boolean Townscaper grid valid: quads=" + Quads.Count +
                      ", pillar=" + PillarQuads.Count +
                      ", water=" + waterQuads.Count +
                      ", seamVertices=" + seamVertexIds.Count +
                      ", seamEdges=" + seamEdges.Count +
                      ", seamSpacing=" + minimumSeamSpacing.ToString("F3") + ".." + maximumSeamSpacing.ToString("F3") +
                      ", tileZBoundaryError=" + verticalTileBoundaryError.ToString("F6") +
                      ", waterAngles=" + minimumWaterAngle.ToString("F1") + ".." + maximumWaterAngle.ToString("F1") +
                      ", cornersBelow60=" + acuteCornerCount +
                      ", pillarAngles=" + minimumPillarAngle.ToString("F1") + ".." + maximumPillarAngle.ToString("F1") +
                      ", pillarCornersBelow60=" + acutePillarCornerCount +
                      ", placementAngles=" + minimumPlacementAngle.ToString("F1") + ".." + maximumPlacementAngle.ToString("F1") +
                      ", placementTargetAngle=" + placementMinimumAngle.ToString("F1") +
                      ", placementCornersBelowTarget=" + acutePlacementCornerCount +
                      ", cornersBelow45=" + extremeCornerCount45 +
                      ", cornersBelow40=" + extremeCornerCount40 +
                      ", extremeCornerDetails=" + extremeCornerDetails +
                      ", cornersBelowTarget=" + targetCornerCount +
                      ", seamCornersBelow60=" + acuteSeamCornerCount +
                      ", acuteSeamDetails=" + acuteSeamCornerDetails +
                      ", boundaryCornersBelow60=" + acuteBoundaryCount +
                      ", acuteBoundaryDetails=" + acuteBoundaryDetails +
                      ", waterEdgeRatio=" + minimumWaterEdgeRatio.ToString("F3") + ".." + maximumWaterEdgeRatio.ToString("F3") +
                      ", waterWorldEdge=" + minimumWaterWorldEdge.ToString("F3") + ".." + maximumWaterWorldEdge.ToString("F3") +
                      ", waterAreaRatio=" + minimumWaterAreaRatio.ToString("F3") + ".." + maximumWaterAreaRatio.ToString("F3") +
                      ", pillarSideCellRatio=" + minimumPillarSideRatio.ToString("F3") + ".." + maximumPillarSideRatio.ToString("F3") +
                      ", dissolvedRhombi=" + gridData.DissolvedRhombusCount +
                      ", remainingTriangles=" + gridData.RemainingTriangleCount +
                      ", verticalBands=" + pillarVerticalBands +
                      ", pillarHeight=" + EffectivePillarHeight.ToString("F2"), this);
        }

        private void CalculateWaterEdgeRatioRange(out float minimumRatio, out float maximumRatio)
        {
            minimumRatio = 1f;
            maximumRatio = 0f;
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                Vector2[] points;
                if (!TryGetQuadParameterPoints(waterQuads[quadIndex], out points))
                {
                    minimumRatio = 0f;
                    continue;
                }

                var shortest = float.MaxValue;
                var longest = 0f;
                for (var edge = 0; edge < 4; edge++)
                {
                    var length = Vector2.Distance(points[edge], points[(edge + 1) % 4]);
                    shortest = Mathf.Min(shortest, length);
                    longest = Mathf.Max(longest, length);
                }

                if (longest <= 0.000001f)
                {
                    minimumRatio = 0f;
                    continue;
                }

                var ratio = shortest / longest;
                minimumRatio = Mathf.Min(minimumRatio, ratio);
                maximumRatio = Mathf.Max(maximumRatio, ratio);
            }
        }

        private void CalculateWaterWorldCellSizeRange(
            out float minimumEdge,
            out float maximumEdge,
            out float minimumAreaRatio,
            out float maximumAreaRatio)
        {
            minimumEdge = float.MaxValue;
            maximumEdge = 0f;
            minimumAreaRatio = 1f;
            maximumAreaRatio = 1f;
            var areas = new List<float>(waterQuads.Count);
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                var quad = waterQuads[quadIndex];
                var points = new Vector3[4];
                for (var corner = 0; corner < 4; corner++)
                {
                    points[corner] = MapPlanarVertex(Vertices[quad.GetVertex(corner)], quad.Centroid.x, waterHeight);
                }

                for (var edge = 0; edge < 4; edge++)
                {
                    var length = Vector3.Distance(points[edge], points[(edge + 1) % 4]);
                    if (length > 0.0001f)
                    {
                        minimumEdge = Mathf.Min(minimumEdge, length);
                        maximumEdge = Mathf.Max(maximumEdge, length);
                    }
                }

                var area = QuadArea(points);
                if (area > 0.0001f)
                {
                    areas.Add(area);
                }
            }

            if (minimumEdge == float.MaxValue)
            {
                minimumEdge = 0f;
            }
            if (areas.Count == 0)
            {
                minimumAreaRatio = 0f;
                maximumAreaRatio = 0f;
                return;
            }

            areas.Sort();
            var medianArea = areas[areas.Count / 2];
            minimumAreaRatio = areas[0] / Mathf.Max(0.0001f, medianArea);
            maximumAreaRatio = areas[areas.Count - 1] / Mathf.Max(0.0001f, medianArea);
        }

        private void CalculatePillarSideCellRatioRange(out float minimumRatio, out float maximumRatio)
        {
            minimumRatio = 1f;
            maximumRatio = 0f;
            if (seamEdges.Count == 0 || pillarVerticalBands <= 0)
            {
                minimumRatio = 0f;
                return;
            }

            var bandHeight = EffectivePillarHeight / pillarVerticalBands;
            for (var edgeIndex = 0; edgeIndex < seamEdges.Count; edgeIndex++)
            {
                var edge = seamEdges[edgeIndex];
                var width = Vector3.Distance(MapWaterVertex(Vertices[edge.x]), MapWaterVertex(Vertices[edge.y]));
                if (width <= 0.0001f || bandHeight <= 0.0001f)
                {
                    continue;
                }

                var ratio = Mathf.Min(width, bandHeight) / Mathf.Max(width, bandHeight);
                minimumRatio = Mathf.Min(minimumRatio, ratio);
                maximumRatio = Mathf.Max(maximumRatio, ratio);
            }
        }

        private static float QuadArea(Vector3[] points)
        {
            return Vector3.Cross(points[1] - points[0], points[2] - points[0]).magnitude * 0.5f +
                   Vector3.Cross(points[2] - points[0], points[3] - points[0]).magnitude * 0.5f;
        }

        private void CalculateWaterAngleRange(out float minimumAngle, out float maximumAngle)
        {
            CalculateAngleRange(waterQuads, out minimumAngle, out maximumAngle);
        }

        private void CalculatePlacementAngleRange(
            float angleThreshold,
            out float minimumAngle,
            out float maximumAngle,
            out int cornersBelowThreshold)
        {
            minimumAngle = 180f;
            maximumAngle = 0f;
            cornersBelowThreshold = 0;
            var band = GetWaterAdjacentBandIndex();
            for (var quadIndex = 0; quadIndex < Quads.Count; quadIndex++)
            {
                Vector3[] corners;
                if (!TryBuildUnifiedCellCorners(Quads[quadIndex], 0, 0, band, true, out corners))
                {
                    continue;
                }
                var points = new Vector2[4];
                for (var corner = 0; corner < 4; corner++)
                {
                    var local = transform.InverseTransformPoint(corners[corner]);
                    points[corner] = new Vector2(local.x, local.z);
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    var angle = CalculateCornerAngle(points, corner);
                    minimumAngle = Mathf.Min(minimumAngle, angle);
                    maximumAngle = Mathf.Max(maximumAngle, angle);
                    if (angle < angleThreshold - 0.01f) cornersBelowThreshold++;
                }
            }
            if (minimumAngle == 180f) minimumAngle = 0f;
        }

        private void CalculateAngleRange(List<Quad> source, out float minimumAngle, out float maximumAngle)
        {
            minimumAngle = 180f;
            maximumAngle = 0f;
            for (var quadIndex = 0; quadIndex < source.Count; quadIndex++)
            {
                Vector2[] points;
                if (!TryGetQuadParameterPoints(source[quadIndex], out points))
                {
                    minimumAngle = 0f;
                    continue;
                }

                for (var corner = 0; corner < 4; corner++)
                {
                    var angle = CalculateCornerAngle(points, corner);
                    minimumAngle = Mathf.Min(minimumAngle, angle);
                    maximumAngle = Mathf.Max(maximumAngle, angle);
                }
            }

            if (minimumAngle == 180f && maximumAngle == 0f)
            {
                minimumAngle = 0f;
            }
        }

        private int CountWaterCornersBelow(float angleThreshold)
        {
            return CountCornersBelow(waterQuads, angleThreshold);
        }

        private int CountCornersBelow(List<Quad> source, float angleThreshold)
        {
            var count = 0;
            for (var quadIndex = 0; quadIndex < source.Count; quadIndex++)
            {
                Vector2[] points;
                if (!TryGetQuadParameterPoints(source[quadIndex], out points))
                {
                    continue;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    if (CalculateCornerAngle(points, corner) < angleThreshold)
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        private int DescribeWaterCornersBelow(float angleThreshold, out string description)
        {
            var details = new List<string>();
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                var quad = waterQuads[quadIndex];
                Vector2[] points;
                if (!TryGetQuadParameterPoints(quad, out points))
                {
                    continue;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    var angle = CalculateCornerAngle(points, corner);
                    if (angle < angleThreshold)
                    {
                        var vertex = quad.GetVertex(corner);
                        details.Add("q" + quad.Id + ":v" + vertex + ":" + angle.ToString("F1") + ":y" + Vertices[vertex].y.ToString("F2"));
                    }
                }
            }
            description = details.Count == 0 ? "none" : string.Join("|", details.ToArray());
            return details.Count;
        }

        private int CountWaterCornersBelowAtSeam(float angleThreshold)
        {
            var count = 0;
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                var quad = waterQuads[quadIndex];
                Vector2[] points;
                if (!TryGetQuadParameterPoints(quad, out points))
                {
                    continue;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    if (seamVertexIds.Contains(quad.GetVertex(corner)) &&
                        CalculateCornerAngle(points, corner) < angleThreshold)
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        private string DescribeWaterCornersBelowAtSeam(float angleThreshold)
        {
            var details = new List<string>();
            for (var quadIndex = 0; quadIndex < waterQuads.Count; quadIndex++)
            {
                var quad = waterQuads[quadIndex];
                Vector2[] points;
                if (!TryGetQuadParameterPoints(quad, out points))
                {
                    continue;
                }
                for (var corner = 0; corner < 4; corner++)
                {
                    var vertex = quad.GetVertex(corner);
                    var angle = CalculateCornerAngle(points, corner);
                    if (seamVertexIds.Contains(vertex) && angle < angleThreshold)
                    {
                        details.Add("q" + quad.Id + ":v" + vertex + ":" + angle.ToString("F1"));
                    }
                }
            }
            return details.Count == 0 ? "none" : string.Join("|", details.ToArray());
        }

        private int DescribeSeamBoundaryAnglesBelow(float angleThreshold, out string description)
        {
            var details = new List<string>();
            var seamNeighbors = BuildSeamNeighborMap();
            foreach (var pair in seamNeighbors)
            {
                float angle;
                if (TryCalculateSeamBoundaryAngle(pair.Key, pair.Value, out angle) && angle < angleThreshold)
                {
                    details.Add("v" + pair.Key + ":" + angle.ToString("F1"));
                }
            }
            description = details.Count == 0 ? "none" : string.Join("|", details.ToArray());
            return details.Count;
        }

        private float CalculateVerticalTileBoundaryError()
        {
            var bottom = new List<int>();
            var top = new List<int>();
            var tolerance = Mathf.Max(0.0001f, (yMax - yMin) * 0.0005f);
            for (var vertex = 0; vertex < Vertices.Count; vertex++)
            {
                var point = Vertices[vertex];
                if (Mathf.Abs(point.y - yMin) <= tolerance)
                {
                    bottom.Add(vertex);
                }
                else if (Mathf.Abs(point.y - yMax) <= tolerance)
                {
                    top.Add(vertex);
                }
            }

            bottom.Sort((left, right) => Vertices[left].x.CompareTo(Vertices[right].x));
            top.Sort((left, right) => Vertices[left].x.CompareTo(Vertices[right].x));
            var count = Math.Min(bottom.Count, top.Count);
            float maximumError = Mathf.Abs(bottom.Count - top.Count);
            for (var index = 0; index < count; index++)
            {
                float thetaError = Mathf.Abs(TownscaperGridTopology.ShortestThetaDelta(Vertices[bottom[index]].x, Vertices[top[index]].x));
                if (thetaError > maximumError)
                {
                    maximumError = thetaError;
                }
            }
            return maximumError;
        }

        private static HashSet<ulong> BuildEdgeKeySet(List<Quad> quads)
        {
            var keys = new HashSet<ulong>();
            for (var quadIndex = 0; quadIndex < quads.Count; quadIndex++)
            {
                var quad = quads[quadIndex];
                for (var edgeIndex = 0; edgeIndex < 4; edgeIndex++)
                {
                    keys.Add(EdgeKey(quad.GetVertex(edgeIndex), quad.GetVertex((edgeIndex + 1) % 4)));
                }
            }
            return keys;
        }

        private Vector2 ParameterDeltaFromPillarCenter(Vector2 point)
        {
            return new Vector2(
                TownscaperGridTopology.ShortestThetaDelta(pillarCenter.x, point.x),
                point.y - pillarCenter.y);
        }

        private void EnsureGeneratedRoot()
        {
            if (generatedRoot != null) return;
            generatedRoot = new GameObject("Generated Boolean Grid Surfaces").transform;
            generatedRoot.SetParent(transform, false);
        }

        internal static Material CreateMaterial(string materialName, Color color, float metallic, float smoothness)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = materialName, color = color };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private Material CreatePillarMaterial(string materialName, Color color)
        {
            var shader = Shader.Find("PillarsAbove/StratifiedPillar") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = materialName, color = color };
            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);
            material.SetColor("_BottomColor", color * 0.72f);
            material.SetColor("_MiddleColor", color);
            material.SetColor("_TopColor", Color.Lerp(color, Color.white, 0.12f));
            material.SetFloat("_GradientBottom", PillarBottomHeight);
            material.SetFloat("_GradientMiddle", Mathf.Lerp(PillarBottomHeight, PillarTopHeight, 0.48f));
            material.SetFloat("_GradientTop", PillarTopHeight);
            material.SetFloat("_DrySmoothness", 0.11f);
            material.SetFloat("_WetSmoothness", island.Terraces ? 0.18f : 0.46f);
            material.SetFloat("_WetFadeDistance", 1.8f);
            material.SetFloat("_WaterEdgeSink", WaterGridGenerator.PillarWaterEdgeSink);
            material.SetFloat("_IslandPalette", island.Terraces ? 1f : 0f);
            material.SetColor("_SandColor", new Color(0.82f, 0.78f, 0.69f));
            material.SetColor("_GrassColor", new Color(0.59f, 0.63f, 0.52f));
            material.SetColor("_CliffColor", new Color(0.64f, 0.58f, 0.51f));
            if (island.Terraces)
            {
                material.SetColor("_StoneSpecular", new Color(0.025f, 0.025f, 0.025f));
                material.SetColor("_WetSpecular", new Color(0.06f, 0.07f, 0.07f));
            }
            material.SetFloat("_IslandWaterHeight", transform.TransformPoint(Vector3.up * waterHeight).y);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            return material;
        }

        internal static Material CreateGridMaterial(string materialName, Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = materialName, color = color };
            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);
            return material;
        }

        private static Material CreateOverlayLineMaterial(string materialName, Color color)
        {
            var shader = Shader.Find("Hidden/Internal-Colored") ??
                         Shader.Find("Universal Render Pipeline/Unlit") ??
                         Shader.Find("Unlit/Color") ??
                         Shader.Find("Standard");
            var material = new Material(shader) { name = materialName, color = color };
            material.SetColor("_Color", color);
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", color * 1.4f);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Overlay;
            return material;
        }

        internal static Material CreateHighlightGridMaterial(string materialName, Color color, bool waterMode)
        {
            var shader = Shader.Find("PillarsAbove/GridHighlight") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = materialName, color = color };
            material.SetColor("_Color", color);
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", color * 1.15f);
            material.SetFloat("_WaterMode", waterMode ? 1f : 0f);
            material.SetFloat("_UseWorldDistance", waterMode ? 0f : 1f);
            material.SetFloat("_ClipBelowDynamicWater", waterMode ? 0f : 1f);
            material.SetFloat("_UseClipRipple", 0f);
            material.SetFloat("_AnchorBottomToDynamicWater", 0f);
            material.SetFloat("_DynamicWaterAnchorRange", 0.08f);
            material.SetFloat("_DynamicWaterAnchorOffset", 0.006f);
            material.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            material.SetFloat("_Alpha", color.a);
            material.SetFloat("_HighlightRadius", 0f);
            material.SetFloat("_HighlightFadeWidth", 0.01f);
            material.SetFloat("_WaterClipSoftness", 0.006f);
            return material;
        }

        internal static void SetHighlightMaterial(Material material, Vector3 center, float radius, float fadeWidth, float alpha)
        {
            if (material == null) return;
            material.SetVector("_HighlightCenter", new Vector4(center.x, center.y, center.z, 1f));
            material.SetFloat("_HighlightRadius", Mathf.Max(0f, radius));
            material.SetFloat("_HighlightFadeWidth", Mathf.Max(0.001f, fadeWidth));
            material.SetFloat("_Alpha", Mathf.Clamp01(alpha));
        }

        internal Transform GetGeneratedRoot()
        {
            EnsureGeneratedRoot();
            return generatedRoot;
        }

        internal static void DestroyRuntimeObject(UnityEngine.Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }

    public sealed class GeneratedGridClickSurface : MonoBehaviour
    {
        private PillarGridGenerator generator;
        private bool pillarSurface;

        public PillarGridGenerator Generator => generator;
        public bool IsPillarSurface => pillarSurface;

        public void Initialize(PillarGridGenerator owner, bool isPillar)
        {
            generator = owner;
            pillarSurface = isPillar;
        }

        private void OnMouseDown()
        {
        }
    }

    public sealed class GeneratedPlacedCellSurface : MonoBehaviour
    {
        public PillarGridGenerator Generator { get; private set; }
        public string PlacementKey { get; private set; }
        public Vector3 PrimarySurfaceNormal { get; private set; }
        public Vector3[] WorldCorners { get; private set; }
        public Bounds WorldBounds { get; private set; }
        public bool HasPlacementIdentity { get; private set; }
        public int PlacementQuadId { get; private set; }
        public int PlacementTileX { get; private set; }
        public int PlacementTileZ { get; private set; }
        public int PlacementBand { get; private set; }

        public void Initialize(PillarGridGenerator owner, string placementKey, Vector3 primarySurfaceNormal, Vector3[] worldCorners)
        {
            Generator = owner;
            PlacementKey = placementKey;
            PrimarySurfaceNormal = primarySurfaceNormal.sqrMagnitude > 0.000001f ? primarySurfaceNormal.normalized : Vector3.zero;
            WorldCorners = worldCorners != null ? (Vector3[])worldCorners.Clone() : null;
            WorldBounds = CalculateBounds(WorldCorners);
        }

        public void SetPlacementIdentity(int quadId, int tileX, int tileZ, int band)
        {
            HasPlacementIdentity = true;
            PlacementQuadId = quadId;
            PlacementTileX = tileX;
            PlacementTileZ = tileZ;
            PlacementBand = band;
        }

        private static Bounds CalculateBounds(Vector3[] corners)
        {
            if (corners == null || corners.Length == 0)
            {
                return new Bounds(Vector3.zero, Vector3.zero);
            }

            var bounds = new Bounds(corners[0], Vector3.zero);
            for (var index = 1; index < corners.Length; index++)
            {
                bounds.Encapsulate(corners[index]);
            }
            return bounds;
        }
    }
    [Serializable]
    public struct IslandGenerationSettings : IEquatable<IslandGenerationSettings>
    {
        public bool Terraces;
        [Range(3f, 18f)] public float Relief;
        [Range(0.5f, 2.5f)] public float Slope;
        [Range(0f, 1f)] public float Roughness;

        public IslandGenerationSettings Normalized()
        {
            return new IslandGenerationSettings
            {
                Terraces = Terraces,
                Relief = Mathf.Clamp(IsFinite(Relief) ? Relief : 11f, 3f, 18f),
                Slope = Mathf.Clamp(IsFinite(Slope) ? Slope : 1.2f, 0.5f, 2.5f),
                Roughness = Mathf.Clamp01(IsFinite(Roughness) ? Roughness : 0.5f)
            };
        }

        public bool Equals(IslandGenerationSettings other) =>
            Terraces == other.Terraces && Relief == other.Relief &&
            Slope == other.Slope && Roughness == other.Roughness;

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    public sealed partial class PillarGridGenerator
    {
        [Header("Island terrain")]
        [SerializeField] private IslandGenerationSettings island = new IslandGenerationSettings
        {
            Terraces = true,
            Relief = 11f,
            Slope = 1.2f,
            Roughness = 0.5f
        };
        private int[] pillarColumnTops;
        private int[] pillarColumnBottoms;

        public int IslandSeed => randomSeed;
        public IslandGenerationSettings IslandSettings => island;
        public event Action IslandGenerated;

        public void RegenerateIsland(int seed, IslandGenerationSettings settings)
        {
            randomSeed = seed;
            island = settings.Normalized();
            Generate();
            IslandGenerated?.Invoke();
        }

        public Vector3 GetIslandSurfaceCenter(int pillarQuadIndex)
        {
            var point = MapWaterVertex(PillarQuads[pillarQuadIndex].Centroid);
            return point + transform.up * (GetBandLowerHeight(PillarColumnTop(pillarQuadIndex)) - waterHeight);
        }

        private int PillarColumnTop(int quad) => pillarColumnTops == null ? pillarVerticalBands : pillarColumnTops[quad];
        private int PillarColumnBottom(int quad) => pillarColumnBottoms == null ? 0 : pillarColumnBottoms[quad];

        private void IndexIslandColumns()
        {
            if (!island.Terraces)
            {
                pillarColumnTops = null;
                pillarColumnBottoms = null;
                return;
            }

            var settings = island.Normalized();
            pillarColumnTops = new int[PillarQuads.Count];
            pillarColumnBottoms = new int[PillarQuads.Count];
            var waterBand = GetWaterAdjacentBandIndex();
            for (var index = 0; index < PillarQuads.Count; index++)
            {
                var offset = ParameterDeltaFromPillarCenter(PillarQuads[index].Centroid) / pillarRadius;
                var elevation = SampleIslandElevation(offset, randomSeed, settings) * islandVerticalScale;
                var height = waterHeight + elevation;
                var fraction = Mathf.InverseLerp(PillarBottomHeight, PillarTopHeight, height);
                pillarColumnTops[index] = Mathf.Clamp(
                    Mathf.CeilToInt(fraction * pillarVerticalBands), waterBand + 2, pillarVerticalBands);
                // Fill the whole footprint down through the sea. Raised underside
                // contours exposed sky/water gaps around the island perimeter.
                pillarColumnBottoms[index] = 0;
            }
        }

        private static Vector2 IslandLocalPoint(Vector2 offset, int seed)
        {
            var angle = StableSignedNoise(seed, 307) * Mathf.PI;
            var c = Mathf.Cos(angle);
            var s = Mathf.Sin(angle);
            return new Vector2(c * offset.x - s * offset.y, s * offset.x + c * offset.y);
        }

        // Center and radii in the shared lattice's island-local coordinates.
        private static readonly Vector4[] ArchipelagoIslands =
        {
            new Vector4(1.18f, 0.48f, 0.36f, 0.28f),
            new Vector4(-0.95f, 0.95f, 0.33f, 0.30f),
            new Vector4(0.15f, -1.20f, 0.42f, 0.30f),
            new Vector4(-1.12f, -0.45f, 0.24f, 0.20f)
        };

        private static float SatelliteCoastDistance(Vector2 p, Vector4 island, float phase)
        {
            var local = new Vector2((p.x - island.x) / island.z, (p.y - island.y) / island.w);
            var radius = 1f + 0.08f * Mathf.Sin(3f * Mathf.Atan2(local.y, local.x) + phase);
            return (local.magnitude - radius) * Mathf.Min(island.z, island.w);
        }

        private static float IslandCoastDistance(Vector2 offset, int seed)
        {
            var p = IslandLocalPoint(offset, seed);
            var distance = MainIslandCoastDistance(p / 0.58f, seed) * 0.58f;
            for (var i = 0; i < ArchipelagoIslands.Length; i++)
                distance = Mathf.Min(distance, SatelliteCoastDistance(p, ArchipelagoIslands[i],
                    StableSignedNoise(seed, 401 + i) * Mathf.PI));
            return distance;
        }

        private static float MainIslandCoastDistance(Vector2 p, int seed)
        {
            var theta = Mathf.Atan2(p.y, p.x);
            var phase = StableSignedNoise(seed, 311) * Mathf.PI;
            var radius = 0.86f + 0.10f * Mathf.Sin(3f * theta + phase) + 0.05f * Mathf.Sin(5f * theta - phase);
            var mainland = new Vector2(p.x, p.y / 0.83f).magnitude - radius;
            // An open cove cuts into one flank; a narrow headland extends the other.
            var bay = (p - new Vector2(0.69f, -0.13f)).magnitude - 0.38f;
            mainland = Mathf.Max(mainland, -bay);
            var a = new Vector2(-0.52f, 0.18f);
            var axis = new Vector2(-0.46f, 0.30f);
            var along = Mathf.Clamp01(Vector2.Dot(p - a, axis) / axis.sqrMagnitude);
            var headland = (p - a - axis * along).magnitude - 0.18f;
            return Mathf.Min(mainland, headland);
        }

        private static float SampleIslandElevation(Vector2 offset, int seed, IslandGenerationSettings settings)
        {
            var p = IslandLocalPoint(offset, seed);
            var inland = Mathf.Max(0f, -IslandCoastDistance(offset, seed));
            var coast = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(inland / 0.16f));
            var main = p / 0.58f;
            var west = new Vector2((main.x + 0.24f) / 0.66f, (main.y - 0.12f) / 0.48f).sqrMagnitude;
            var east = new Vector2((main.x - 0.29f) / 0.39f, (main.y - 0.25f) / 0.32f).sqrMagnitude;
            var uplands = Mathf.Max(Mathf.Exp(-west), Mathf.Exp(-east) * 0.85f);
            for (var i = 0; i < ArchipelagoIslands.Length; i++)
            {
                var part = ArchipelagoIslands[i];
                var local = new Vector2((p.x - part.x) / part.z, (p.y - part.y) / part.w);
                var plateau = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.05f, local.magnitude));
                uplands = Mathf.Max(uplands, plateau * (0.68f - i * 0.10f));
            }
            var noise = ContourNoise(p, seed) * settings.Roughness * 0.32f;
            var elevation = Mathf.Pow(Mathf.Clamp01(uplands + noise), settings.Slope) * coast;
            // Broad shelves instead of a new narrow contour at every cell height.
            var tier = Mathf.Min(3, Mathf.FloorToInt(elevation * 4f));
            return 0.8f + settings.Relief * tier / 4f;
        }

        // Broad domain-warped drift, secondary lobes, then fine contour variation.
        private static float ContourNoise(Vector2 p, int seed)
        {
            var phase = new Vector2(StableSignedNoise(seed, 503) * 80f + 100f,
                StableSignedNoise(seed, 509) * 80f + 100f);
            var warp = new Vector2(Mathf.PerlinNoise(phase.x + p.x, phase.y + p.y),
                Mathf.PerlinNoise(phase.x + p.x + 29f, phase.y + p.y + 17f)) - Vector2.one * 0.5f;
            p += warp * 0.24f;
            return (Mathf.PerlinNoise(phase.x + p.x * 1.4f, phase.y + p.y * 1.4f) - 0.5f) * 0.65f +
                (Mathf.PerlinNoise(phase.x + p.x * 3.2f, phase.y + p.y * 3.2f) - 0.5f) * 0.25f +
                (Mathf.PerlinNoise(phase.x + p.x * 7f, phase.y + p.y * 7f) - 0.5f) * 0.10f;
        }

        private Mesh BuildTerraceGridLines(float lineWidth, string meshName, bool onlyAboveWater)
        {
            var starts = new System.Collections.Generic.List<Vector3>();
            var ends = new System.Collections.Generic.List<Vector3>();
            var normals = new System.Collections.Generic.List<Vector3>();
            var seen = new System.Collections.Generic.HashSet<(Vector3Int, Vector3Int)>();
            var firstVisibleBand = onlyAboveWater ? GetWaterAdjacentBandIndex() : 0;
            foreach (var face in pillarColliderFaces)
            {
                if (face.Band < firstVisibleBand) continue;
                var a = generatedRoot.TransformPoint(face.A);
                var b = generatedRoot.TransformPoint(face.B);
                var c = generatedRoot.TransformPoint(face.C);
                var d = generatedRoot.TransformPoint(face.D);
                var normal = Vector3.Cross(b - a, d - a).normalized * (face.Forward ? 1f : -1f);
                AddEdge(a, b, normal);
                AddEdge(b, c, normal);
                AddEdge(c, d, normal);
                AddEdge(d, a, normal);
            }
            return BuildWorldLineMesh(starts, ends, normals, lineWidth, 0.018f, meshName);

            void AddEdge(Vector3 a, Vector3 b, Vector3 normal)
            {
                if (onlyAboveWater && Mathf.Max(a.y, b.y) < transform.TransformPoint(Vector3.up * waterHeight).y)
                    return;
                var start = Vector3Int.RoundToInt(a * 1000f);
                var end = Vector3Int.RoundToInt(b * 1000f);
                if (seen.Contains((end, start)) || !seen.Add((start, end))) return;
                AddLineSegment(starts, ends, normals, a, b, normal);
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (Application.isPlaying || !island.Terraces) return;

            var before = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            var settings = island.Normalized();
            const int radiusInSamples = 18;
            const float samplesPerRadius = 13f;
            var step = pillarWorldRadius / samplesPerRadius;

            Gizmos.color = new Color(0.15f, 0.39f, 0.49f, 0.34f);
            Gizmos.DrawCube(new Vector3(0f, waterHeight - 0.07f, 0f),
                new Vector3(pillarWorldRadius * 4f, 0.1f, pillarWorldRadius * 4f));
            for (var x = -radiusInSamples; x <= radiusInSamples; x++)
            for (var z = -radiusInSamples; z <= radiusInSamples; z++)
            {
                var offset = new Vector2(x, z) / samplesPerRadius;
                if (IslandCoastDistance(offset, randomSeed) > 0f) continue;
                var height = Mathf.Ceil(SampleIslandElevation(offset, randomSeed, settings) * islandVerticalScale);
                Gizmos.color = Color.Lerp(new Color(0.43f, 0.34f, 0.26f),
                    new Color(0.36f, 0.51f, 0.34f), Mathf.InverseLerp(1f, settings.Relief, height));
                Gizmos.DrawCube(new Vector3(x * step, waterHeight + 0.5f * height, z * step),
                    new Vector3(step, height, step));
            }
            Gizmos.matrix = before;
        }
#endif
    }
}
