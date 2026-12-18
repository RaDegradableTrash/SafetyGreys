using System.Collections.Generic;
using UnityEngine;

namespace PillarsAbove.BuildingTiles
{
    /// <summary>
    /// Selects a prefab for each exposed octant and deforms it to the placement cell.
    /// Shared faces are suppressed and affected neighbors are updated when occupancy changes.
    /// </summary>
    public static partial class BuildingTileV2Placement
    {
        public const float RemoveAnimationDuration = 0.34f;


        private static readonly TileFace[] Faces6 =
        {
            TileFace.PositiveX, TileFace.NegativeX,
            TileFace.PositiveY, TileFace.NegativeY,
            TileFace.PositiveZ, TileFace.NegativeZ
        };

        // Corner indices (into the 8-corner cell) per face, matching the trilinear assignment.
        private static readonly int[][] FaceCornerIndices =
        {
            new[] { 1, 2, 5, 6 }, // +X (u=1)
            new[] { 0, 3, 4, 7 }, // -X (u=0)
            new[] { 2, 3, 6, 7 }, // +Y (v=1)
            new[] { 0, 1, 4, 5 }, // -Y (v=0)
            new[] { 4, 5, 6, 7 }, // +Z (w=1)
            new[] { 0, 1, 2, 3 }  // -Z (w=0)
        };

        // Base corner (u,v,w) per octant index, matching the trilinear assignment.
        private static readonly Vector3[] OctantUVW =
        {
            new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(0, 1, 0),
            new Vector3(0, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 1, 1), new Vector3(0, 1, 1)
        };

        // exterior cell-face index per axis value: axis 0(X)/1(Y)/2(Z), side 0(low)/1(high)
        private static readonly int[,] ExteriorFaceIndex =
        {
            { 1, 0 }, // X: low=-X(1), high=+X(0)
            { 3, 2 }, // Y: low=-Y(3), high=+Y(2)
            { 5, 4 }  // Z: low=-Z(5), high=+Z(4)
        };

        private sealed class CellRecord
        {
            public Vector3[] WorldCorners;
            public Transform Container;
            public Material Material;
            public TileCellContext SolidContext;
            public bool AnimatePlacement;
            public FootprintSector[][] Footprint;
            public List<GameObject> SharedVisuals;
            public bool HasVisualSignature;
            public string VisualSignature;
        }

        public readonly struct FootprintSector
        {
            public readonly Vector3 EdgeA;
            public readonly Vector3 EdgeB;
            public readonly Vector3 Center;

            public FootprintSector(Vector3 edgeA, Vector3 edgeB, Vector3 center)
            {
                EdgeA = edgeA;
                EdgeB = edgeB;
                Center = center;
            }
        }

        private struct TileSelection
        {
            public GameObject Prefab;
            public int Rotation;
            public TileFace OpenFaces;
            public TileFace SurfaceFaces;
        }

        private struct PrefabMetricKey
        {
            public GameObject Prefab;
            public int Rotation;

            public override int GetHashCode()
            {
                unchecked
                {
                    return ((Prefab != null ? Prefab.GetEntityId().GetHashCode() : 0) * 397) ^ Rotation;
                }
            }

            public override bool Equals(object obj)
            {
                if (!(obj is PrefabMetricKey)) return false;
                var other = (PrefabMetricKey)obj;
                return Prefab == other.Prefab && Rotation == other.Rotation;
            }
        }

        private sealed class PrefabReferenceMetrics
        {
            public bool HasBounds;
            public Bounds Bounds;
            public TileFace TouchFaces;
            public float SurfaceCoverage;
            public readonly float[] FaceSurfaceAreas = new float[6];
            public readonly float[] SignedFaceSurfaceAreas = new float[6];
            public readonly Vector3[] SurfaceCentroids = new Vector3[6];
            public readonly bool[] HasSurfaceCentroid = new bool[6];
        }

        internal sealed class SurfaceMeshBuilder
        {
            private static readonly int[][] PlanarFaceCorners =
            {
                new[] { 1, 2, 6, 5 }, new[] { 0, 4, 7, 3 },
                new[] { 2, 3, 7, 6 }, new[] { 0, 1, 5, 4 },
                new[] { 4, 5, 6, 7 }, new[] { 0, 3, 2, 1 }
            };
            private readonly Dictionary<TileFace, List<(Vector3[] Points, Vector3[] Normals, int[] Triangles)>> sourceMeshes =
                new Dictionary<TileFace, List<(Vector3[], Vector3[], int[])>>();
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<int> triangles = new List<int>();

            // Terrain faces are planar. Do not expand each one into eight authored octants.
            // Player buildings continue to use AppendCell and the original WFC geometry.
            internal void AppendPlanarCell(Vector3[] corners, TileFace exterior)
            {
                var center = Vector3.zero;
                foreach (var corner in corners) center += corner / 8f;
                for (var face = 0; face < Faces6.Length; face++)
                {
                    if ((exterior & Faces6[face]) == 0) continue;
                    var indices = PlanarFaceCorners[face];
                    var a = corners[indices[0]];
                    var b = corners[indices[1]];
                    var c = corners[indices[2]];
                    var d = corners[indices[3]];
                    var normal = Vector3.Cross(b - a, d - a).normalized;
                    var reverse = Vector3.Dot(normal, (a + b + c + d) * .25f - center) < 0f;
                    if (reverse) normal = -normal;
                    var start = vertices.Count;
                    vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                    for (var i = 0; i < 4; i++) normals.Add(normal);
                    triangles.Add(start); triangles.Add(start + (reverse ? 2 : 1)); triangles.Add(start + (reverse ? 1 : 2));
                    triangles.Add(start); triangles.Add(start + (reverse ? 3 : 2)); triangles.Add(start + (reverse ? 2 : 3));
                }
            }

            internal void AppendCell(Vector3[] corners, TileFace exterior, TileFace exactFaces)
            {
                for (var octant = 0; octant < OctantUVW.Length; octant++)
                {
                    var uvw = OctantUVW[octant];
                    var outward = Faces6[ExteriorFaceIndex[0, (int)uvw.x]] |
                        Faces6[ExteriorFaceIndex[1, (int)uvw.y]] |
                        Faces6[ExteriorFaceIndex[2, (int)uvw.z]];
                    var faces = exterior & outward;
                    if (faces == TileFace.None) continue;

                    var octantCorners = OctantWorldCorners(corners, octant);
                    if ((exactFaces & outward) == TileFace.None)
                    {
                        AppendOctant(octantCorners, faces);
                        continue;
                    }

                    foreach (var face in Faces6)
                    {
                        if ((face & faces) != 0) AppendOctant(octantCorners, face);
                    }
                }
            }

            internal void WriteMesh(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetTriangles(triangles, 0);
                vertices.Clear();
                normals.Clear();
                triangles.Clear();
            }

            private void AppendOctant(Vector3[] corners, TileFace faces)
            {
                if (!sourceMeshes.TryGetValue(faces, out var sources))
                {
                    sources = GetSurfaceSources(faces);
                    sourceMeshes.Add(faces, sources);
                }

                var reverse = IsLeftHanded(corners);
                foreach (var (points, sourceNormals, indices) in sources)
                {
                    var start = vertices.Count;
                    for (var index = 0; index < points.Length; index++)
                    {
                        var point = points[index];
                        vertices.Add(Trilinear(corners, point.x, point.y, point.z));
                        normals.Add(DeformSurfaceNormal(corners, point, sourceNormals[index], reverse));
                    }
                    for (var index = 0; index < indices.Length; index += 3)
                    {
                        triangles.Add(start + indices[index]);
                        triangles.Add(start + indices[index + (reverse ? 2 : 1)]);
                        triangles.Add(start + indices[index + (reverse ? 1 : 2)]);
                    }
                }
            }

            private static List<(Vector3[], Vector3[], int[])> GetSurfaceSources(TileFace faces)
            {
                var sources = new List<(Vector3[], Vector3[], int[])>();
                var catalog = LoadCatalog();
                if (catalog == null) return sources;
                var selection = SelectSurfaceRole(catalog, faces);
                var prefab = selection.Prefab;
                if (prefab == null) return sources;

                var bounds = SelectionSourceBounds(selection);
                var rootToLocal = prefab.transform.worldToLocalMatrix;
                var rotation = SourceRotation(selection.Rotation);
                foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var source = filter.sharedMesh;
                    if (source == null) continue;
                    var matrix = rootToLocal * filter.transform.localToWorldMatrix;
                    var normalMatrix = matrix.inverse.transpose;
                    var points = source.vertices;
                    var normals = source.normals;
                    var indices = source.triangles;
                    if (normals.Length != points.Length)
                    {
                        normals = new Vector3[points.Length];
                        for (var index = 0; index < indices.Length; index += 3)
                        {
                            var a = indices[index];
                            var b = indices[index + 1];
                            var c = indices[index + 2];
                            var normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                            normals[a] += normal;
                            normals[b] += normal;
                            normals[c] += normal;
                        }
                    }
                    var scale = bounds.size;
                    if (scale.x < 1e-6f) scale.x = 1f;
                    if (scale.y < 1e-6f) scale.y = 1f;
                    if (scale.z < 1e-6f) scale.z = 1f;
                    for (var index = 0; index < points.Length; index++)
                    {
                        points[index] = SurfaceCoordinates(rotation * matrix.MultiplyPoint3x4(points[index]), bounds, faces);
                        normals[index] = Vector3.Scale(rotation * normalMatrix.MultiplyVector(normals[index]), scale);
                    }
                    sources.Add((points, normals, indices));
                }
                return sources;
            }

            private static Vector3 DeformSurfaceNormal(Vector3[] corners, Vector3 point, Vector3 normal, bool reverse)
            {
                // The three derivatives form the local frame of the nonuniform warp.
                var a = Trilinear(corners, 1f, point.y, point.z) - Trilinear(corners, 0f, point.y, point.z);
                var b = Trilinear(corners, point.x, 1f, point.z) - Trilinear(corners, point.x, 0f, point.z);
                var c = Trilinear(corners, point.x, point.y, 1f) - Trilinear(corners, point.x, point.y, 0f);
                var result = Vector3.Cross(b, c) * normal.x + Vector3.Cross(c, a) * normal.y + Vector3.Cross(a, b) * normal.z;
                return reverse ? -result.normalized : result.normalized;
            }
        }

        public sealed class TileCellContext
        {
            private readonly Dictionary<string, Vector3[]> worldCells = new Dictionary<string, Vector3[]>();
            private readonly Dictionary<Vector3Int, List<string>> vertexCells = new Dictionary<Vector3Int, List<string>>();
            private readonly Dictionary<CellFaceKey, int> faceCounts = new Dictionary<CellFaceKey, int>();
            private readonly HashSet<CellFaceKey> carvedFaces = new HashSet<CellFaceKey>();

            public int Count => worldCells.Count;

            public void Clear()
            {
                worldCells.Clear();
                vertexCells.Clear();
                faceCounts.Clear();
                carvedFaces.Clear();
            }

            public void AddCarvedCell(Vector3[] worldCorners)
            {
                for (var face = 0; face < Faces6.Length; face++)
                {
                    carvedFaces.Add(FaceKey(worldCorners, face));
                }
            }

            public bool CarveCell(string key)
            {
                if (!worldCells.TryGetValue(key, out var corners))
                {
                    return false;
                }

                worldCells.Remove(key);
                for (var face = 0; face < Faces6.Length; face++)
                {
                    var faceKey = FaceKey(corners, face);
                    carvedFaces.Add(faceKey);
                    if (faceCounts[faceKey] == 1) faceCounts.Remove(faceKey);
                    else faceCounts[faceKey]--;
                }

                foreach (var corner in corners)
                {
                    var vertexKey = VertexKey(corner);
                    if (vertexCells.TryGetValue(vertexKey, out var owners))
                    {
                        owners.Remove(key);
                        if (owners.Count == 0) vertexCells.Remove(vertexKey);
                    }
                }
                return true;
            }

            internal bool IsCarvedFace(Vector3[] worldCorners, int faceIndex)
            {
                return carvedFaces.Contains(FaceKey(worldCorners, faceIndex));
            }

            public void AddCell(string key, Vector3[] worldCorners)
            {
                if (string.IsNullOrEmpty(key) || worldCorners == null || worldCorners.Length != 8)
                {
                    return;
                }

                worldCells[key] = (Vector3[])worldCorners.Clone();
                for (var faceIndex = 0; faceIndex < 6; faceIndex++)
                {
                    var faceKey = FaceKey(worldCorners, faceIndex);
                    faceCounts.TryGetValue(faceKey, out var count);
                    faceCounts[faceKey] = count + 1;
                }

                for (var corner = 0; corner < 8; corner++)
                {
                    var vertexKey = VertexKey(worldCorners[corner]);
                    if (!vertexCells.TryGetValue(vertexKey, out var list))
                    {
                        list = new List<string>();
                        vertexCells[vertexKey] = list;
                    }

                    if (!list.Contains(key))
                    {
                        list.Add(key);
                    }
                }
            }

            internal bool TryGetCell(string key, out Vector3[] worldCorners)
            {
                return worldCells.TryGetValue(key, out worldCorners);
            }

            internal bool TryGetVertexCells(Vector3Int vertexKey, out List<string> cellKeys)
            {
                return vertexCells.TryGetValue(vertexKey, out cellKeys);
            }

            internal bool IsFaceShared(Vector3[] worldCorners, int faceIndex)
            {
                var key = FaceKey(worldCorners, faceIndex);
                // A building joins the stone on its own side. Keep the stone behind the
                // rounded tile so its recessed edges cannot expose the pillar interior.
                return faceCounts.TryGetValue(key, out var count) && count >= 2;
            }

            internal bool HasFace(Vector3[] worldCorners, int faceIndex)
            {
                return faceCounts.ContainsKey(FaceKey(worldCorners, faceIndex));
            }

        }

        private static readonly Dictionary<string, CellRecord> cells = new Dictionary<string, CellRecord>();
        private static readonly Dictionary<CellFaceKey, int> cellFaceCount = new Dictionary<CellFaceKey, int>();
        private static readonly Dictionary<CellFaceKey, List<string>> cellFaceCells = new Dictionary<CellFaceKey, List<string>>();
        private static readonly Dictionary<Vector3Int, List<string>> cellVertexCells = new Dictionary<Vector3Int, List<string>>();
        private static BuildingTileCatalog cachedCatalog;
        private static Material missingTileMaterial;
        private static readonly Dictionary<TileFace, TileSelection> surfaceSelectionCache = new Dictionary<TileFace, TileSelection>();
        private static readonly Dictionary<TileFace, TileSelection> planeSelectionCache = new Dictionary<TileFace, TileSelection>();
        private static readonly Dictionary<PrefabMetricKey, PrefabReferenceMetrics> prefabMetricsCache = new Dictionary<PrefabMetricKey, PrefabReferenceMetrics>();
#if UNITY_EDITOR
        private static int editorTestVisualRebuildCount;
#endif

        public static GameObject SpawnDeformedTile(
            Transform parent,
            Vector3[] worldCellCorners,
            Material material,
            string name,
            string cellKey,
            Vector3? primarySurfaceNormal = null,
            bool useSurfacePlanes = true,
            TileCellContext solidContext = null,
            FootprintSector[][] footprint = null)
        {
            if (parent == null || worldCellCorners == null || worldCellCorners.Length != 8)
            {
                return null;
            }

            var catalog = LoadCatalog();
            if (catalog == null || catalog.Prefabs.Count == 0)
            {
                return null;
            }

            // If this cell somehow already exists, tear it down first (clean state + neighbor re-eval).
            if (cells.ContainsKey(cellKey))
            {
                RemoveCell(cellKey);
            }

            var container = new GameObject(name);
            container.transform.SetParent(parent, false);
            container.transform.position = Average(worldCellCorners);
            container.transform.localRotation = Quaternion.identity;
            container.transform.localScale = Vector3.one;

            cells[cellKey] = new CellRecord
            {
                WorldCorners = (Vector3[])worldCellCorners.Clone(),
                Container = container.transform,
                Material = material,
                // Placed buildings form their own topology; terrain is not a building neighbor.
                // Keep the optional context argument for existing callers, but never merge it.
                SolidContext = null,
                AnimatePlacement = solidContext == null,
                Footprint = footprint?.Length == 4 ? footprint : null
            };

            var gainedNeighbors = RegisterCellFaces(cellKey, worldCellCorners);
            var joints = new Dictionary<(Vector3Int Vertex, string Component), VertexJoint>();
            SpawnOctantsForCell(cellKey, joints);
            if (cells[cellKey].AnimatePlacement)
            {
                container.AddComponent<ElasticPlacedCellAnimator>().PlayPlace();
            }

            // Re-evaluate every block that just gained this cell as a neighbor.
            foreach (var neighborKey in gainedNeighbors)
            {
                if (cells.TryGetValue(neighborKey, out var neighbor))
                {
                    SpawnOctantsForCell(neighborKey, joints);
                    if (neighbor.AnimatePlacement)
                    {
                        PlayNeighborPulse(neighbor.Container);
                    }
                }
            }
            return container;
        }

        public static GameObject SpawnIsolatedOctantCell(
            Transform parent,
            Vector3[] worldCellCorners,
            Material material,
            string name,
            string cellKey)
        {
            return SpawnContextualOctantCell(parent, worldCellCorners, material, name, cellKey, null);
        }

        public static GameObject SpawnContextualOctantCell(
            Transform parent,
            Vector3[] worldCellCorners,
            Material material,
            string name,
            string cellKey,
            TileCellContext context)
        {
            if (parent == null || worldCellCorners == null || worldCellCorners.Length != 8)
            {
                return null;
            }

            var catalog = LoadCatalog();
            if (catalog == null || catalog.Prefabs.Count == 0)
            {
                return null;
            }

            var container = new GameObject(name);
            container.transform.SetParent(parent, false);
            container.transform.position = Average(worldCellCorners);
            container.transform.localRotation = Quaternion.identity;
            container.transform.localScale = Vector3.one;

            for (var octant = 0; octant < 8; octant++)
            {
                var exterior = GetExposedOctantFaces(worldCellCorners, octant, context != null ? context.IsFaceShared : null);
                if (exterior == TileFace.None)
                {
                    continue;
                }

                var selection = SelectSurfaceRole(catalog, exterior);
                var octantCorners = OctantWorldCorners(worldCellCorners, octant);
                if (TouchesCarvedFace(context, worldCellCorners, octant))
                {
                    SpawnPlanarOctant(container.transform, octantCorners, catalog, exterior, material,
                        "Carved Octant " + octant);
                }
                else
                {
                    SpawnOctantTile(container.transform, octantCorners, selection, material, "Octant " + octant);
                }
            }

            return container;
        }

        public static string BuildContextualCellSignature(Vector3[] worldCellCorners, string cellKey, TileCellContext context)
        {
            return BuildContextualCellSignature(worldCellCorners, cellKey, context, out _);
        }

        public static string BuildContextualCellSignature(Vector3[] worldCellCorners, string cellKey, TileCellContext context, out bool hasVisibleTile)
        {
            hasVisibleTile = false;
            var catalog = LoadCatalog();
            if (catalog == null || worldCellCorners == null || worldCellCorners.Length != 8)
            {
                return "invalid";
            }

            var signature = "context-octants:";
            for (var octant = 0; octant < 8; octant++)
            {
                var exterior = GetExposedOctantFaces(worldCellCorners, octant, context != null ? context.IsFaceShared : null);
                if (exterior == TileFace.None)
                {
                    signature += octant + "=empty;";
                    continue;
                }

                if (TouchesCarvedFace(context, worldCellCorners, octant))
                {
                    hasVisibleTile = true;
                    signature += octant + "=carved/" + exterior + ";";
                    continue;
                }

                var selection = SelectSurfaceRole(catalog, exterior);
                hasVisibleTile |= selection.Prefab != null;
                signature += octant + "=" + exterior + "/" + PrefabSignature(selection.Prefab) + ";";
            }

            return signature;
        }

        public static GameObject SpawnSolidOctantCell(
            Transform parent,
            Vector3[] worldCellCorners,
            Material material,
            string name,
            string cellKey)
        {
            if (parent == null || worldCellCorners == null || worldCellCorners.Length != 8)
            {
                return null;
            }

            var catalog = LoadCatalog();
            if (catalog == null || catalog.Prefabs.Count == 0)
            {
                return null;
            }

            var selection = SelectFullVolumeTile(catalog);
            if (selection.Prefab == null)
            {
                return null;
            }

            var container = new GameObject(name);
            container.transform.SetParent(parent, false);
            container.transform.position = Average(worldCellCorners);
            container.transform.localRotation = Quaternion.identity;
            container.transform.localScale = Vector3.one;

            for (var octant = 0; octant < 8; octant++)
            {
                SpawnOctantTile(
                    container.transform,
                    OctantWorldCorners(worldCellCorners, octant),
                    selection,
                    material,
                    "Octant " + octant);
            }

            return container;
        }

        public static GameObject SpawnSurfaceOctantCell(
            Transform parent,
            Vector3[] worldCellCorners,
            Material material,
            string name,
            string cellKey,
            bool negativeUConnected,
            bool positiveUConnected,
            bool negativeVConnected,
            bool positiveVConnected)
        {
            if (parent == null || worldCellCorners == null || worldCellCorners.Length != 8)
            {
                return null;
            }

            var catalog = LoadCatalog();
            if (catalog == null || catalog.Prefabs.Count == 0)
            {
                return null;
            }

            var container = new GameObject(name);
            container.transform.SetParent(parent, false);
            container.transform.position = Average(worldCellCorners);
            container.transform.localRotation = Quaternion.identity;
            container.transform.localScale = Vector3.one;

            for (var octant = 0; octant < 8; octant++)
            {
                if (!TryGetSurfaceOccupancyMask(
                    worldCellCorners,
                    octant,
                    negativeUConnected,
                    positiveUConnected,
                    negativeVConnected,
                    positiveVConnected,
                    out var occupancyMask))
                {
                    continue;
                }

                var selection = SelectTileForMask(catalog, occupancyMask, cellKey, octant, 4);
                if (selection.Prefab == null)
                {
                    continue;
                }

                SpawnOctantTile(
                    container.transform,
                    OctantWorldCorners(worldCellCorners, octant),
                    selection,
                    material,
                    "Octant " + octant);
            }

            return container;
        }

        public static GameObject SpawnSurfacePlaneCell(
            Transform parent,
            Vector3[] worldCellCorners,
            Material material,
            string name,
            string cellKey,
            TileFace surfaceFace)
        {
            if (parent == null || worldCellCorners == null || worldCellCorners.Length != 8)
            {
                return null;
            }

            var catalog = LoadCatalog();
            if (catalog == null || catalog.Prefabs.Count == 0)
            {
                return null;
            }

            var selection = SelectPlaneTile(catalog, surfaceFace);
            if (selection.Prefab == null)
            {
                return null;
            }

            var container = new GameObject(name);
            container.transform.SetParent(parent, false);
            container.transform.position = Average(worldCellCorners);
            container.transform.localRotation = Quaternion.identity;
            container.transform.localScale = Vector3.one;

            var faceCorners = CollapsedFaceCellCorners(worldCellCorners, surfaceFace);
            SpawnOctantTile(
                container.transform,
                faceCorners,
                selection,
                material,
                "Surface " + surfaceFace);
            return container;
        }

        private static TileSelection SelectSurfaceSolidTile(BuildingTileCatalog catalog, string cellKey, int octant)
        {
            if (catalog == null || catalog.Prefabs == null)
            {
                return new TileSelection();
            }

            var desiredNumber = 101 + Mathf.Clamp(octant, 0, 7);
            GameObject fallback = null;
            for (var index = 0; index < catalog.Prefabs.Count; index++)
            {
                var prefab = catalog.Prefabs[index];
                if (!IsPreferredFullCornerBlock(prefab))
                {
                    continue;
                }

                if (ExtractTrailingNumber(prefab.name) == desiredNumber)
                {
                    return new TileSelection
                    {
                        Prefab = prefab,
                        Rotation = 0,
                        OpenFaces = SelectionRoleFaces(prefab, 0, TileFace.None)
                    };
                }

                if (fallback == null)
                {
                    fallback = prefab;
                }
            }

            return fallback != null
                ? new TileSelection { Prefab = fallback, Rotation = 0, OpenFaces = SelectionRoleFaces(fallback, 0, TileFace.None) }
                : new TileSelection();
        }

        private static TileSelection SelectFullVolumeTile(BuildingTileCatalog catalog)
        {
            if (catalog == null || catalog.Prefabs == null)
            {
                return new TileSelection();
            }

            GameObject fallback = null;
            for (var index = 0; index < catalog.Prefabs.Count; index++)
            {
                var prefab = catalog.Prefabs[index];
                if (prefab == null || IsAuthoredPlaneTile(prefab, 0) || IsPreferredFullCornerBlock(prefab) ||
                    !IsFullReferenceVolume(prefab, 0))
                {
                    continue;
                }

                if (ExtractTrailingNumber(prefab.name) == 119)
                {
                    return new TileSelection
                    {
                        Prefab = prefab,
                        Rotation = 0,
                        OpenFaces = SelectionRoleFaces(prefab, 0, TileFace.None)
                    };
                }

                if (fallback == null || ComparePrefabRole(fallback, prefab) < 0)
                {
                    fallback = prefab;
                }
            }

            return fallback != null
                ? new TileSelection { Prefab = fallback, Rotation = 0, OpenFaces = SelectionRoleFaces(fallback, 0, TileFace.None) }
                : new TileSelection();
        }

        public static void RemoveCell(string cellKey)
        {
            if (!cells.TryGetValue(cellKey, out var record))
            {
                return;
            }

            var lostNeighbors = UnregisterCellFaces(cellKey, record.WorldCorners);
            cells.Remove(cellKey);
            if (record.SharedVisuals != null)
            {
                foreach (var visual in record.SharedVisuals) DestroyTileInstance(visual);
                record.SharedVisuals.Clear();
            }
            if (record.Container != null)
            {
                var animator = record.Container.GetComponent<ElasticPlacedCellAnimator>();
                if (animator == null)
                {
                    animator = record.Container.gameObject.AddComponent<ElasticPlacedCellAnimator>();
                }
                animator.PlayRemoveAndDestroy();
            }

            var joints = new Dictionary<(Vector3Int Vertex, string Component), VertexJoint>();
            foreach (var neighborKey in lostNeighbors)
            {
                if (cells.TryGetValue(neighborKey, out var neighbor))
                {
                    SpawnOctantsForCell(neighborKey, joints);
                    if (neighbor.AnimatePlacement)
                    {
                        PlayNeighborPulse(neighbor.Container);
                    }
                }
            }
        }

        public static void ClearPlacementState()
        {
            cells.Clear();
            cellFaceCount.Clear();
            cellFaceCells.Clear();
            cellVertexCells.Clear();
            surfaceSelectionCache.Clear();
            insideCornerPrefab = null;
            vertexJointCatalog = null;
            vertexJointRules.Clear();
            radialPrefabs.Clear();
        }

        public static bool RefreshCellsTouching(Vector3[] corners)
        {
            var neighbors = new HashSet<string>();
            for (var face = 0; face < Faces6.Length; face++)
            {
                if (cellFaceCells.TryGetValue(FaceKey(corners, face), out var keys))
                {
                    neighbors.UnionWith(keys);
                }
            }
            foreach (var corner in corners)
            {
                if (cellVertexCells.TryGetValue(VertexKey(corner), out var keys))
                {
                    neighbors.UnionWith(keys);
                }
            }
            var joints = new Dictionary<(Vector3Int Vertex, string Component), VertexJoint>();
            foreach (var key in neighbors)
            {
                SpawnOctantsForCell(key, joints);
            }
            return neighbors.Count != 0;
        }

        private static BuildingTileCatalog LoadCatalog()
        {
            if (cachedCatalog == null)
            {
                cachedCatalog = Resources.Load<BuildingTileCatalog>("BuildingTileCatalogV3") ??
                                Resources.Load<BuildingTileCatalog>("BuildingTileCatalogV2");
                prefabMetricsCache.Clear();
                planeSelectionCache.Clear();
            }
            return cachedCatalog;
        }

        // Mark the cell's 6 faces as occupied. Returns the set of neighbor cell keys that gained a
        // shared face (i.e. faces whose occupancy went from 1 to 2).
        private static HashSet<string> RegisterCellFaces(string cellKey, Vector3[] worldCorners)
        {
            var gained = new HashSet<string>();
            for (var fi = 0; fi < 6; fi++)
            {
                var faceKey = FaceKey(worldCorners, fi);
                if (!cellFaceCount.ContainsKey(faceKey))
                {
                    cellFaceCount[faceKey] = 0;
                    cellFaceCells[faceKey] = new List<string>();
                }
                cellFaceCount[faceKey]++;
                cellFaceCells[faceKey].Add(cellKey);
                if (cellFaceCount[faceKey] == 2)
                {
                    foreach (var other in cellFaceCells[faceKey])
                    {
                        if (other != cellKey) gained.Add(other);
                    }
                }
            }
            for (var corner = 0; corner < 8; corner++)
            {
                var vertexKey = VertexKey(worldCorners[corner]);
                if (!cellVertexCells.TryGetValue(vertexKey, out var list))
                {
                    list = new List<string>();
                    cellVertexCells[vertexKey] = list;
                }
                foreach (var other in list)
                {
                    if (other != cellKey) gained.Add(other);
                }
                list.Add(cellKey);
            }
            return gained;
        }

        private static HashSet<string> UnregisterCellFaces(string cellKey, Vector3[] worldCorners)
        {
            var lost = new HashSet<string>();
            for (var fi = 0; fi < 6; fi++)
            {
                var faceKey = FaceKey(worldCorners, fi);
                if (!cellFaceCount.ContainsKey(faceKey)) continue;
                cellFaceCount[faceKey]--;
                var list = cellFaceCells[faceKey];
                list.Remove(cellKey);
                if (cellFaceCount[faceKey] == 1)
                {
                    foreach (var other in list) lost.Add(other);
                }
                if (cellFaceCount[faceKey] <= 0)
                {
                    cellFaceCount.Remove(faceKey);
                    cellFaceCells.Remove(faceKey);
                }
            }
            for (var corner = 0; corner < 8; corner++)
            {
                var vertexKey = VertexKey(worldCorners[corner]);
                if (!cellVertexCells.TryGetValue(vertexKey, out var list)) continue;
                list.Remove(cellKey);
                foreach (var other in list)
                {
                    lost.Add(other);
                }
                if (list.Count == 0)
                {
                    cellVertexCells.Remove(vertexKey);
                }
            }
            return lost;
        }
        private static void SpawnOctantsForCell(string cellKey, Dictionary<(Vector3Int Vertex, string Component), VertexJoint> joints)
        {
            if (!cells.TryGetValue(cellKey, out var record)) return;
            if (record.Container == null) return;

            var animatedScale = record.Container.localScale;
            record.Container.localScale = Vector3.one;

            var catalog = LoadCatalog();
            if (catalog == null)
            {
                record.Container.localScale = animatedScale;
                return;
            }

            var octantSelections = new TileSelection[8];
            var octantVisible = new bool[8];
            var cornerCaps = new InsideCornerCap[8];
            var vertexJoints = new VertexJoint[8];
            var cornerPrefab = LoadInsideCornerPrefab(catalog);
            var signatureBuilder = "octants:";
            for (var octant = 0; octant < 8; octant++)
            {
                var vertex = VertexKey(record.WorldCorners[octant]);
                var component = VertexComponent(vertex, cellKey);
                component.Sort(System.StringComparer.Ordinal);
                var jointKey = (vertex, component[0]);
                signatureBuilder += octant + "-component:" + string.Join(",", component) + ";";
                if (!joints.TryGetValue(jointKey, out var joint))
                {
                    joint = GetVertexJoint(vertex, catalog, component);
                    joints.Add(jointKey, joint);
                }
                if (joint != null && joint.Participants != null && !joint.Participants.Contains(cellKey)) joint = null;
                if (joint != null)
                {
                    if (joint.Owner == cellKey)
                    {
                        vertexJoints[octant] = joint;
                        signatureBuilder += octant + "=joint/" + joint.Mask + "/" + PrefabSignature(joint.Rule.Prefab) + ";";
                    }
                    else
                    {
                        signatureBuilder += octant + "=joint-participant;";
                    }
                    continue;
                }
                if (cornerPrefab != null && TryGetInsideCorner(record.WorldCorners[octant], cellKey, out var corner) &&
                    (cellKey == corner.AnchorKey || cellKey == corner.ArmAKey || cellKey == corner.ArmBKey))
                {
                    if (corner.AnchorKey == cellKey)
                    {
                        cornerCaps[octant] = corner;
                        signatureBuilder += octant + "=inside/" + corner.ArmAKey + "/" + corner.ArmBKey + ";";
                    }
                    else
                    {
                        signatureBuilder += octant + "=inside-participant;";
                    }
                    continue;
                }

                var exterior = GetPlacedOctantFaces(record, octant);
                if (exterior == TileFace.None)
                {
                    continue;
                }

                var selection = SelectSurfaceRole(catalog, exterior);
                octantVisible[octant] = true;
                octantSelections[octant] = selection;
                signatureBuilder += octant + "=" + exterior + "/" + PrefabSignature(selection.Prefab) + ";";
            }
            if (!PrepareVisualRebuild(record, signatureBuilder))
            {
                record.Container.localScale = animatedScale;
                return;
            }

            for (var octant = 0; octant < 8; octant++)
            {
                if (vertexJoints[octant] != null)
                {
                    SpawnVertexJoint(record, octant, vertexJoints[octant]);
                    continue;
                }
                if (cornerCaps[octant] != null)
                {
                    SpawnInsideCornerCap(record, cornerPrefab, octant, cornerCaps[octant]);
                    continue;
                }
                if (!octantVisible[octant])
                {
                    continue;
                }

                var octantCorners = OctantWorldCorners(record.WorldCorners, octant);
                var selection = octantSelections[octant];
                SpawnOctantTile(record.Container, octantCorners, selection, record.Material, "Octant " + octant);
            }
            record.Container.localScale = animatedScale;
        }

        private static TileFace GetPlacedOctantFaces(CellRecord record, int octant)
        {
            return GetExposedOctantFaces(record.WorldCorners, octant, (corners, face) =>
                IsFaceShared(corners, face) || (record.SolidContext != null && record.SolidContext.HasFace(corners, face)));
        }

        private static bool PrepareVisualRebuild(CellRecord record, string signature)
        {
            if (record.HasVisualSignature && string.Equals(record.VisualSignature, signature, System.StringComparison.Ordinal))
            {
                return false;
            }

            record.VisualSignature = signature;
            record.HasVisualSignature = true;
            record.SharedVisuals?.Clear();
            for (var i = record.Container.childCount - 1; i >= 0; i--)
            {
                DestroyTileInstance(record.Container.GetChild(i).gameObject);
            }
            CountVisualRebuildForEditor();
            return true;
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        private static void CountVisualRebuildForEditor()
        {
#if UNITY_EDITOR
            editorTestVisualRebuildCount++;
#endif
        }

        private static string PrefabSignature(GameObject prefab)
        {
            return prefab != null ? prefab.GetEntityId().ToString() : "null";
        }

        private delegate bool FaceSharedPredicate(Vector3[] cellCorners, int faceIndex);

        private static TileFace GetExposedOctantFaces(Vector3[] corners, int octant, FaceSharedPredicate isFaceShared)
        {
            var uvw = OctantUVW[octant];
            var x = ExteriorFaceIndex[0, uvw.x > 0.5f ? 1 : 0];
            var y = ExteriorFaceIndex[1, uvw.y > 0.5f ? 1 : 0];
            var z = ExteriorFaceIndex[2, uvw.z > 0.5f ? 1 : 0];
            var exposed = TileFace.None;
            if (isFaceShared == null || !isFaceShared(corners, x)) exposed |= Faces6[x];
            if (isFaceShared == null || !isFaceShared(corners, y)) exposed |= Faces6[y];
            if (isFaceShared == null || !isFaceShared(corners, z)) exposed |= Faces6[z];
            return exposed;
        }

        private static bool TouchesCarvedFace(TileCellContext context, Vector3[] corners, int octant)
        {
            if (context == null) return false;

            var uvw = OctantUVW[octant];
            return context.IsCarvedFace(corners, ExteriorFaceIndex[0, uvw.x > 0.5f ? 1 : 0]) ||
                context.IsCarvedFace(corners, ExteriorFaceIndex[1, uvw.y > 0.5f ? 1 : 0]) ||
                context.IsCarvedFace(corners, ExteriorFaceIndex[2, uvw.z > 0.5f ? 1 : 0]);
        }

        private static TileSelection SelectSurfaceRole(BuildingTileCatalog catalog, TileFace exterior)
        {
            if (surfaceSelectionCache.TryGetValue(exterior, out var cached))
            {
                return cached;
            }

            var best = default(TileSelection);
            var bestScore = float.NegativeInfinity;
            var faceCount = CountOpenFaces(exterior);
            foreach (var prefab in catalog.Prefabs)
            {
                if (prefab == null || !prefab.TryGetComponent<BuildingTileDefinition>(out var definition) || definition.Legacy ||
                    definition.Layer != TileLayer.Cube || definition.PlacementInsideCornerCap ||
                    definition.PlacementVertexMask != 0 || definition.PlacementRadialCapValence != 0)
                {
                    continue;
                }

                var metrics = GetPrefabReferenceMetrics(prefab, 0);
                if (!metrics.HasBounds || (ThinAxisCount(metrics.Bounds) == 1) != (faceCount == 1))
                {
                    continue;
                }

                var faces = definition.PlacementSurfaceFaces;
                var authored = faces != TileFace.None;
                if (!authored)
                {
                    for (var face = 0; face < Faces6.Length; face++)
                    {
                        if (metrics.SignedFaceSurfaceAreas[face] >= 0.5f) faces |= Faces6[face];
                    }
                }
                if (faces != exterior)
                {
                    continue;
                }

                var score = authored ? 1000f : 0f;
                if ((metrics.TouchFaces & exterior) == exterior) score += 10f;
                for (var face = 0; face < Faces6.Length; face++)
                {
                    if ((exterior & Faces6[face]) != 0) score += metrics.SignedFaceSurfaceAreas[face];
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = new TileSelection { Prefab = prefab, SurfaceFaces = exterior };
                }
            }

            if (best.Prefab == null)
            {
                Debug.LogWarning("Building tile catalog has no tile for exposed surfaces " + exterior + ".");
            }
            surfaceSelectionCache[exterior] = best;
            return best;
        }

        private static bool TryGetVertexOccupancyMask(Vector3[] cellCorners, int octant, out TileFace mask, out int occupancyQuadrants)
        {
            mask = TileFace.None;
            occupancyQuadrants = 0;
            var vertexKey = VertexKey(cellCorners[octant]);
            if (!cellVertexCells.TryGetValue(vertexKey, out var vertexCellKeys))
            {
                return false;
            }

            var uniqueQuadrants = new HashSet<int>();
            var vertex = cellCorners[octant];
            var xAxis = CellAxis(cellCorners, 0);
            var yAxis = CellAxis(cellCorners, 1);
            var zAxis = CellAxis(cellCorners, 2);
            for (var index = 0; index < vertexCellKeys.Count; index++)
            {
                if (!cells.TryGetValue(vertexCellKeys[index], out var record) || record.WorldCorners == null)
                {
                    continue;
                }

                var direction = Average(record.WorldCorners) - vertex;
                var sx = Vector3.Dot(direction, xAxis) >= 0f ? 1 : -1;
                var sy = Vector3.Dot(direction, yAxis) >= 0f ? 1 : -1;
                var sz = Vector3.Dot(direction, zAxis) >= 0f ? 1 : -1;
                var quadrant = (sx > 0 ? 1 : 0) | (sy > 0 ? 2 : 0) | (sz > 0 ? 4 : 0);
                uniqueQuadrants.Add(quadrant);
                mask |= sx > 0 ? TileFace.NegativeX : TileFace.PositiveX;
                mask |= sy > 0 ? TileFace.NegativeY : TileFace.PositiveY;
                mask |= sz > 0 ? TileFace.NegativeZ : TileFace.PositiveZ;
            }

            // A completely surrounded lattice vertex is inside a larger solid and should stay empty.
            occupancyQuadrants = uniqueQuadrants.Count;
            if (occupancyQuadrants >= 8)
            {
                mask = TileFace.None;
                return false;
            }

            return mask != TileFace.None;
        }

        private static bool TryGetIsolatedVertexOccupancyMask(Vector3[] cellCorners, int octant, out TileFace mask)
        {
            mask = TileFace.None;
            if (cellCorners == null || cellCorners.Length != 8 || octant < 0 || octant >= 8)
            {
                return false;
            }

            var vertex = cellCorners[octant];
            var xAxis = CellAxis(cellCorners, 0);
            var yAxis = CellAxis(cellCorners, 1);
            var zAxis = CellAxis(cellCorners, 2);
            if (xAxis == Vector3.zero || yAxis == Vector3.zero || zAxis == Vector3.zero)
            {
                return false;
            }

            var direction = Average(cellCorners) - vertex;
            var sx = Vector3.Dot(direction, xAxis) >= 0f ? 1 : -1;
            var sy = Vector3.Dot(direction, yAxis) >= 0f ? 1 : -1;
            var sz = Vector3.Dot(direction, zAxis) >= 0f ? 1 : -1;
            mask |= sx > 0 ? TileFace.NegativeX : TileFace.PositiveX;
            mask |= sy > 0 ? TileFace.NegativeY : TileFace.PositiveY;
            mask |= sz > 0 ? TileFace.NegativeZ : TileFace.PositiveZ;
            return mask != TileFace.None;
        }

        private static bool TryGetContextVertexOccupancyMask(
            TileCellContext context,
            Vector3[] cellCorners,
            int octant,
            out TileFace mask,
            out int occupancyQuadrants)
        {
            mask = TileFace.None;
            occupancyQuadrants = 0;
            if (context == null || cellCorners == null || cellCorners.Length != 8 || octant < 0 || octant >= 8)
            {
                return false;
            }

            var vertexKey = VertexKey(cellCorners[octant]);
            if (!context.TryGetVertexCells(vertexKey, out var vertexCellKeys))
            {
                return false;
            }

            var vertex = cellCorners[octant];
            var xAxis = CellAxis(cellCorners, 0);
            var yAxis = CellAxis(cellCorners, 1);
            var zAxis = CellAxis(cellCorners, 2);
            if (xAxis == Vector3.zero || yAxis == Vector3.zero || zAxis == Vector3.zero)
            {
                return false;
            }

            var uniqueQuadrants = new HashSet<int>();
            for (var index = 0; index < vertexCellKeys.Count; index++)
            {
                if (!context.TryGetCell(vertexCellKeys[index], out var recordCorners) || recordCorners == null)
                {
                    continue;
                }

                var direction = Average(recordCorners) - vertex;
                var sx = Vector3.Dot(direction, xAxis) >= 0f ? 1 : -1;
                var sy = Vector3.Dot(direction, yAxis) >= 0f ? 1 : -1;
                var sz = Vector3.Dot(direction, zAxis) >= 0f ? 1 : -1;
                uniqueQuadrants.Add((sx > 0 ? 1 : 0) | (sy > 0 ? 2 : 0) | (sz > 0 ? 4 : 0));
                mask |= sx > 0 ? TileFace.NegativeX : TileFace.PositiveX;
                mask |= sy > 0 ? TileFace.NegativeY : TileFace.PositiveY;
                mask |= sz > 0 ? TileFace.NegativeZ : TileFace.PositiveZ;
            }

            occupancyQuadrants = uniqueQuadrants.Count;
            if (occupancyQuadrants >= 8)
            {
                mask = TileFace.None;
                return false;
            }

            return mask != TileFace.None;
        }

        private static bool TryGetSurfaceOccupancyMask(
            Vector3[] cellCorners,
            int octant,
            bool negativeUConnected,
            bool positiveUConnected,
            bool negativeVConnected,
            bool positiveVConnected,
            out TileFace mask)
        {
            if (!TryGetIsolatedVertexOccupancyMask(cellCorners, octant, out mask))
            {
                return false;
            }

            var uvw = OctantUVW[Mathf.Clamp(octant, 0, OctantUVW.Length - 1)];
            if (uvw.x < 0.5f)
            {
                if (negativeUConnected) mask |= TileFace.PositiveX;
            }
            else if (positiveUConnected)
            {
                mask |= TileFace.NegativeX;
            }

            if (uvw.y < 0.5f)
            {
                if (negativeVConnected) mask |= TileFace.PositiveY;
            }
            else if (positiveVConnected)
            {
                mask |= TileFace.NegativeY;
            }

            return mask != TileFace.None;
        }

        private static bool TryGetExposedFaces(Vector3[] cellCorners, out TileFace exposedFaces)
        {
            exposedFaces = TileFace.None;
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                if (!IsFaceShared(cellCorners, faceIndex))
                {
                    exposedFaces |= Faces6[faceIndex];
                }
            }

            return exposedFaces != TileFace.None;
        }

        private static bool TryGetPrimarySurfaceFace(Vector3[] cellCorners, Vector3 primaryNormal, TileFace exposedFaces, out TileFace face)
        {
            face = TileFace.None;
            if (cellCorners == null || cellCorners.Length != 8 || primaryNormal.sqrMagnitude < 0.000001f)
            {
                return false;
            }

            var normalized = primaryNormal.normalized;
            var bestAnyDot = -2f;
            var bestAnyFace = TileFace.None;
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                var candidate = Faces6[faceIndex];
                var normal = CellFaceNormal(cellCorners, faceIndex);
                var dot = Vector3.Dot(normal, normalized);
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

                var normal = CellFaceNormal(cellCorners, faceIndex);
                var dot = Vector3.Dot(normal, normalized);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    face = candidate;
                }
            }

            return face != TileFace.None;
        }

        private static Vector3 CellFaceNormal(Vector3[] cellCorners, int faceIndex)
        {
            var indices = FaceCornerIndices[faceIndex];
            var a = cellCorners[indices[0]];
            var b = cellCorners[indices[1]];
            var c = cellCorners[indices[3]];
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 0.000001f)
            {
                return FaceNormal(Faces6[faceIndex]);
            }

            normal.Normalize();
            var faceCenter = (cellCorners[indices[0]] + cellCorners[indices[1]] + cellCorners[indices[2]] + cellCorners[indices[3]]) * 0.25f;
            var cellCenter = Average(cellCorners);
            if (Vector3.Dot(normal, faceCenter - cellCenter) < 0f)
            {
                normal = -normal;
            }
            return normal;
        }

        private static bool IsFaceShared(Vector3[] cellCorners, int faceIndex)
        {
            var faceKey = FaceKey(cellCorners, faceIndex);
            return cellFaceCount.TryGetValue(faceKey, out var count) && count >= 2;
        }

        private static int FaceIndex(TileFace face)
        {
            for (var index = 0; index < Faces6.Length; index++)
            {
                if (Faces6[index] == face)
                {
                    return index;
                }
            }

            return -1;
        }

        // Pick the kit part whose open-face mask exactly matches the requirement. V3.1 tiles have
        // stricter roles, so conflicts are resolved deterministically by prefab role/name instead of
        // varying randomly per cell. Only fall back when the catalog truly lacks an exact role.
        private static TileSelection SelectTileForMask(BuildingTileCatalog catalog, TileFace required, string cellKey, int octant, int occupancyQuadrants)
        {
            var nativeMatches = new List<TileSelection>();
            var highConnectVolumeMatches = new List<TileSelection>();
            var requiredOpenCount = CountOpenFaces(required);
            if (requiredOpenCount == 6 && occupancyQuadrants <= 4)
            {
                var sparseFullCorner = SelectSurfaceSolidTile(catalog, cellKey, octant);
                if (sparseFullCorner.Prefab != null)
                {
                    return sparseFullCorner;
                }
            }

            for (var pi = 0; pi < catalog.Prefabs.Count; pi++)
            {
                var prefab = catalog.Prefabs[pi];
                if (IsAuthoredPlaneTile(prefab, 0) || IsPreferredFullCornerBlock(prefab))
                {
                    continue;
                }

                var mask = SelectionRoleFaces(prefab, 0, required);
                var nativeSelection = new TileSelection { Prefab = prefab, Rotation = 0, OpenFaces = mask };
                if (mask == required)
                {
                    if (requiredOpenCount != 6 ||
                        occupancyQuadrants > 4 ||
                        IsFullReferenceVolume(prefab, 0))
                    {
                        nativeMatches.Add(nativeSelection);
                    }
                }
                else if (requiredOpenCount == 6 && CountOpenFaces(mask) == 6 && IsFullReferenceVolume(prefab, 0))
                {
                    if (occupancyQuadrants >= 6)
                    {
                        highConnectVolumeMatches.Add(nativeSelection);
                    }
                }

            }

            if (requiredOpenCount == 6 && highConnectVolumeMatches.Count > 0)
            {
                return ChooseBestMatch(highConnectVolumeMatches, required, cellKey, octant, occupancyQuadrants, true);
            }
            if (nativeMatches.Count > 0)
            {
                return ChooseBestMatch(nativeMatches, required, cellKey, octant, occupancyQuadrants, requiredOpenCount == 6 && occupancyQuadrants > 4);
            }

            Debug.LogWarning("Building tile catalog has no exact V3 role for open mask " + required +
                             "; showing diagnostic marker for cell " + cellKey + " octant " + octant + ".");
            return new TileSelection();
        }

#if UNITY_EDITOR
        public static int EditorTestVisualRebuildCount => editorTestVisualRebuildCount;

        public static void EditorTestResetVisualRebuildCount()
        {
            editorTestVisualRebuildCount = 0;
        }

        public static string EditorTestSelectTilePrefabName(TileFace required, int octant, int occupancyQuadrants, string cellKey)
        {
            var catalog = LoadCatalog();
            if (catalog == null || catalog.Prefabs.Count == 0)
            {
                return string.Empty;
            }

            var selection = SelectTileForMask(catalog, required, cellKey, octant, occupancyQuadrants);
            return selection.Prefab != null ? selection.Prefab.name : string.Empty;
        }

        public static bool EditorTestIsTilePrefabReachable(TileFace required, string prefabName, out string reason)
        {
            reason = string.Empty;
            var catalog = LoadCatalog();
            if (catalog == null || catalog.Prefabs.Count == 0)
            {
                reason = "missing catalog";
                return false;
            }

            GameObject target = null;
            for (var index = 0; index < catalog.Prefabs.Count; index++)
            {
                if (catalog.Prefabs[index] != null && catalog.Prefabs[index].name == prefabName)
                {
                    target = catalog.Prefabs[index];
                    break;
                }
            }
            if (target == null)
            {
                reason = "missing prefab";
                return false;
            }
            if (IsPreferredFullCornerBlock(target))
            {
                var sixFaceMask = TileFace.PositiveX | TileFace.NegativeX |
                                  TileFace.PositiveY | TileFace.NegativeY |
                                  TileFace.PositiveZ | TileFace.NegativeZ;
                for (var octant = 0; octant < 8; octant++)
                {
                    var selection = SelectTileForMask(catalog, sixFaceMask, "editor-test-reachability", octant, 4);
                    if (selection.Prefab == target)
                    {
                        return true;
                    }
                }
            }

            var requiredOpenCount = CountOpenFaces(required);
            for (var octant = 0; octant < 8; octant++)
            {
                for (var occupancyQuadrants = 1; occupancyQuadrants <= 7; occupancyQuadrants++)
                {
                    var matches = CandidateMatchesForRole(catalog, required, occupancyQuadrants);
                    if (!ContainsPrefab(matches, target))
                    {
                        continue;
                    }

                    var bestScore = int.MinValue;
                    for (var matchIndex = 0; matchIndex < matches.Count; matchIndex++)
                    {
                        bestScore = Mathf.Max(bestScore, TileSelectionFitScore(matches[matchIndex], required, octant, occupancyQuadrants));
                    }

                    var targetSelection = new TileSelection { Prefab = target, Rotation = 0, OpenFaces = SelectionRoleFaces(target, 0, required) };
                    var targetScore = TileSelectionFitScore(targetSelection, required, octant, occupancyQuadrants);
                    var variantWindow = requiredOpenCount == 6 && occupancyQuadrants > 4 ? 3600 : requiredOpenCount >= 5 ? 900 : 2400;
                    if (targetScore >= bestScore - variantWindow)
                    {
                        return true;
                    }
                }
            }

            reason = "outside variant score window for role " + required;
            return false;
        }

        private static List<TileSelection> CandidateMatchesForRole(BuildingTileCatalog catalog, TileFace required, int occupancyQuadrants)
        {
            var nativeMatches = new List<TileSelection>();
            var highConnectVolumeMatches = new List<TileSelection>();
            var requiredOpenCount = CountOpenFaces(required);
            for (var pi = 0; pi < catalog.Prefabs.Count; pi++)
            {
                var prefab = catalog.Prefabs[pi];
                if (IsAuthoredPlaneTile(prefab, 0) || IsPreferredFullCornerBlock(prefab))
                {
                    continue;
                }

                var mask = SelectionRoleFaces(prefab, 0, required);
                var selection = new TileSelection { Prefab = prefab, Rotation = 0, OpenFaces = mask };
                if (mask == required)
                {
                    if (requiredOpenCount != 6 ||
                        occupancyQuadrants > 4 ||
                        IsFullReferenceVolume(prefab, 0))
                    {
                        nativeMatches.Add(selection);
                    }
                }
                else if (requiredOpenCount == 6 && CountOpenFaces(mask) == 6 && IsFullReferenceVolume(prefab, 0) && occupancyQuadrants >= 6)
                {
                    highConnectVolumeMatches.Add(selection);
                }
            }

            return requiredOpenCount == 6 && highConnectVolumeMatches.Count > 0 ? highConnectVolumeMatches : nativeMatches;
        }

        private static bool ContainsPrefab(List<TileSelection> selections, GameObject prefab)
        {
            for (var index = 0; index < selections.Count; index++)
            {
                if (selections[index].Prefab == prefab)
                {
                    return true;
                }
            }
            return false;
        }
#endif

        private static TileSelection SelectPlaneTile(BuildingTileCatalog catalog, TileFace face)
        {
            if (planeSelectionCache.TryGetValue(face, out var cached) && cached.Prefab != null)
            {
                return cached;
            }

            if (TrySelectAuthoredPlaneTileByName(catalog, face, out var named))
            {
                planeSelectionCache[face] = named;
                return named;
            }

            var best = new TileSelection { Prefab = null, Rotation = 0, OpenFaces = TileFace.None };
            var bestScore = int.MinValue;
            var faceAxis = FaceAxis(face);
            var expectedOpenFaces = TileFace.None;
            for (var axis = 0; axis < 3; axis++)
            {
                if (axis == faceAxis) continue;
                expectedOpenFaces |= Faces6[ExteriorFaceIndex[axis, 0]];
                expectedOpenFaces |= Faces6[ExteriorFaceIndex[axis, 1]];
            }

            for (var pi = 0; pi < catalog.Prefabs.Count; pi++)
            {
                var prefab = catalog.Prefabs[pi];
                if (!TryGetPrefabReferenceBounds(prefab, 0, out var bounds))
                {
                    continue;
                }

                var touchFaces = ReferenceTouchFaces(prefab, 0);
                var thinAxis = ThinAxis(bounds);
                if (ThinAxisCount(bounds) != 1 || thinAxis != faceAxis)
                {
                    continue;
                }

                var signedArea = SignedFaceSurfaceArea(prefab, 0, face);
                if (signedArea <= 0.5f)
                {
                    continue;
                }

                var selection = new TileSelection { Prefab = prefab, Rotation = 0, OpenFaces = touchFaces };
                var score = Mathf.RoundToInt(signedArea * 1000f);
                score += touchFaces == expectedOpenFaces ? 500 : ScoreFallbackMask(touchFaces, expectedOpenFaces) * 10;
                score -= Mathf.RoundToInt(Mathf.Abs(AxisExtent(bounds, faceAxis)) * 1000f);
                if (score > bestScore || score == bestScore && CompareTileSelectionStable(selection, best) < 0)
                {
                    bestScore = score;
                    best = selection;
                }
            }

            if (best.Prefab == null)
            {
                Debug.LogWarning("Building tile catalog has no authored flat plane tile for face " + face + ".");
            }
            planeSelectionCache[face] = best;
            return best;
        }

        private static bool TrySelectAuthoredPlaneTileByName(BuildingTileCatalog catalog, TileFace face, out TileSelection selection)
        {
            selection = new TileSelection { Prefab = null, Rotation = 0, OpenFaces = TileFace.None };
            var expectedName = AuthoredPlanePrefabName(face);
            if (string.IsNullOrEmpty(expectedName) || catalog == null)
            {
                return false;
            }

            for (var index = 0; index < catalog.Prefabs.Count; index++)
            {
                var prefab = catalog.Prefabs[index];
                if (prefab == null || prefab.name != expectedName)
                {
                    continue;
                }

                selection = new TileSelection
                {
                    Prefab = prefab,
                    Rotation = 0,
                    OpenFaces = ReferenceTouchFaces(prefab, 0)
                };
                return true;
            }

            return false;
        }

        private static string AuthoredPlanePrefabName(TileFace face)
        {
            if (face == TileFace.PositiveX) return "V31_Cube_045";
            if (face == TileFace.NegativeX) return "V31_Cube_051";
            if (face == TileFace.PositiveY) return "V31_Cube_063";
            if (face == TileFace.NegativeY) return "V31_Cube_062";
            if (face == TileFace.PositiveZ) return "V31_Cube_047";
            if (face == TileFace.NegativeZ) return "V31_Cube_049";
            return string.Empty;
        }

        private static bool IsFullReferenceVolume(GameObject prefab, int rotation)
        {
            if (!TryGetPrefabReferenceBounds(prefab, rotation, out var bounds))
            {
                return false;
            }

            var volume = Mathf.Max(0f, bounds.size.x) * Mathf.Max(0f, bounds.size.y) * Mathf.Max(0f, bounds.size.z);
            return ThinAxisCount(bounds) == 0 && volume >= 7.2f;
        }

        private static bool IsAuthoredPlaneTile(GameObject prefab, int rotation)
        {
            if (!TryGetPrefabReferenceBounds(prefab, rotation, out var bounds))
            {
                return false;
            }

            var volume = Mathf.Max(0f, bounds.size.x) * Mathf.Max(0f, bounds.size.y) * Mathf.Max(0f, bounds.size.z);
            return ThinAxisCount(bounds) == 1 && volume <= 0.01f;
        }

        private static int ScoreFallbackMask(TileFace mask, TileFace required)
        {
            var score = 0;
            for (var fi = 0; fi < 6; fi++)
            {
                var face = Faces6[fi];
                var maskOpen = (mask & face) != 0;
                var requiredOpen = (required & face) != 0;
                if (maskOpen == requiredOpen)
                {
                    score += 10;
                }
                else if (!requiredOpen && maskOpen)
                {
                    score -= 8;
                }
                else
                {
                    score -= 5;
                }
            }
            score -= Mathf.Abs(CountOpenFaces(mask) - CountOpenFaces(required));
            return score;
        }

        private static int CountOpenFaces(TileFace mask)
        {
            var count = 0;
            for (var fi = 0; fi < 6; fi++)
            {
                if ((mask & Faces6[fi]) != 0) count++;
            }
            return count;
        }

        private static int ComparePrefabRole(GameObject left, GameObject right)
        {
            if (left == right) return 0;
            if (left == null) return 1;
            if (right == null) return -1;
            var leftRank = ExtractTrailingNumber(left.name);
            var rightRank = ExtractTrailingNumber(right.name);
            var numberCompare = leftRank.CompareTo(rightRank);
            return numberCompare != 0 ? numberCompare : string.CompareOrdinal(left.name, right.name);
        }

        private static TileSelection ChooseBestMatch(List<TileSelection> matches, TileFace required, string cellKey, int octant, int occupancyQuadrants, bool allowFullVariantSpread)
        {
            var bestScore = int.MinValue;
            for (var i = 0; i < matches.Count; i++)
            {
                bestScore = Mathf.Max(bestScore, TileSelectionFitScore(matches[i], required, octant, occupancyQuadrants));
            }

            var best = new List<TileSelection>();
            var openCount = CountOpenFaces(required);
            var variantWindow = allowFullVariantSpread ? 3600 : openCount >= 5 ? 900 : 2400;
            for (var i = 0; i < matches.Count; i++)
            {
                var score = TileSelectionFitScore(matches[i], required, octant, occupancyQuadrants);
                if (score >= bestScore - variantWindow)
                {
                    best.Add(matches[i]);
                }
            }

            best.Sort(CompareTileSelectionStable);
            var choice = PositiveHash((int)required, octant, occupancyQuadrants, cellKey) % best.Count;
            return best[choice];
        }

        private static int PositiveHash(int required, int octant, int occupancyQuadrants, string cellKey)
        {
            unchecked
            {
                var hash = 17;
                hash = hash * 31 + required;
                hash = hash * 31 + octant;
                hash = hash * 31 + occupancyQuadrants;
                if (!string.IsNullOrEmpty(cellKey))
                {
                    for (var index = 0; index < cellKey.Length; index++)
                    {
                        hash = hash * 31 + cellKey[index];
                    }
                }
                return hash & 0x7fffffff;
            }
        }

        private static int CompareTileSelectionStable(TileSelection left, TileSelection right)
        {
            if (left.Prefab == right.Prefab && left.Rotation == right.Rotation) return 0;
            if (left.Prefab == null) return 1;
            if (right.Prefab == null) return -1;
            var prefabCompare = ComparePrefabRole(left.Prefab, right.Prefab);
            return prefabCompare != 0 ? prefabCompare : left.Rotation.CompareTo(right.Rotation);
        }

        private static int TileSelectionFitScore(TileSelection selection, TileFace required, int octant, int occupancyQuadrants)
        {
            if (!TryGetPrefabReferenceBounds(selection.Prefab, selection.Rotation, out var bounds))
            {
                return int.MinValue;
            }

            var score = 0;
            if (selection.Rotation == 0) score += 1000;
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                var face = Faces6[faceIndex];
                if ((required & face) == 0) continue;
                score += TouchesReferenceFace(bounds, face) ? 12 : -24;
            }
            score -= Mathf.RoundToInt(ExtentError(bounds.size.x, ExpectedAxisExtent(required, TileFace.NegativeX, TileFace.PositiveX)) * 40f);
            score -= Mathf.RoundToInt(ExtentError(bounds.size.y, ExpectedAxisExtent(required, TileFace.NegativeY, TileFace.PositiveY)) * 40f);
            score -= Mathf.RoundToInt(ExtentError(bounds.size.z, ExpectedAxisExtent(required, TileFace.NegativeZ, TileFace.PositiveZ)) * 40f);
            score += OpenVolumeRoleScore(selection, required, bounds, occupancyQuadrants);
            score += AuthoredNormalVariantScore(selection, required, octant);
            score += FiveFaceVariantScore(selection, required, octant);
            return score;
        }

        private static int AuthoredNormalVariantScore(TileSelection selection, TileFace required, int octant)
        {
            var score = 0;
            score += AxisNormalVariantScore(selection, required, octant, 0, TileFace.NegativeX, TileFace.PositiveX);
            score += AxisNormalVariantScore(selection, required, octant, 1, TileFace.NegativeY, TileFace.PositiveY);
            score += AxisNormalVariantScore(selection, required, octant, 2, TileFace.NegativeZ, TileFace.PositiveZ);
            return score;
        }

        private static int AxisNormalVariantScore(TileSelection selection, TileFace required, int octant, int axis, TileFace negativeFace, TileFace positiveFace)
        {
            var negativeOpen = (required & negativeFace) != 0;
            var positiveOpen = (required & positiveFace) != 0;
            TileFace targetFace;
            if (negativeOpen == positiveOpen)
            {
                targetFace = OctantAxisSign(octant, axis) > 0 ? positiveFace : negativeFace;
            }
            else
            {
                targetFace = negativeOpen ? positiveFace : negativeFace;
            }

            var targetArea = SignedFaceSurfaceArea(selection.Prefab, selection.Rotation, targetFace);
            var oppositeArea = SignedFaceSurfaceArea(selection.Prefab, selection.Rotation, OppositeFace(targetFace));
            return Mathf.RoundToInt(targetArea * 180f - oppositeArea * 60f);
        }

        private static int OpenVolumeRoleScore(TileSelection selection, TileFace required, Bounds bounds, int occupancyQuadrants)
        {
            var openCount = CountOpenFaces(required);
            var score = 0;
            var volume = Mathf.Max(0f, bounds.size.x) * Mathf.Max(0f, bounds.size.y) * Mathf.Max(0f, bounds.size.z);
            var surfaceFill = SurfaceCoverageScore(selection.Prefab, selection.Rotation);

            if (openCount == 6)
            {
                score += Mathf.RoundToInt(volume * (occupancyQuadrants >= 6 ? 100f : 18f));
                score += Mathf.RoundToInt(surfaceFill * 80f);
                score -= ThinAxisCount(bounds) * 300;
                if (occupancyQuadrants <= 4 && IsFullReferenceVolume(selection.Prefab, selection.Rotation))
                {
                    score -= 900;
                }
                if (occupancyQuadrants <= 4 && volume > 7f)
                {
                    score -= 1500;
                }
            }
            else if (openCount == 5)
            {
                var missing = MissingFace(required);
                score += Mathf.RoundToInt(FaceSurfaceArea(selection.Prefab, selection.Rotation, missing) * 520f);
                score += Mathf.RoundToInt(volume * 45f);
                score += Mathf.RoundToInt(surfaceFill * 12f);
                score -= ThinAxisCount(bounds) * 220;
                if (CountOpenFaces(selection.OpenFaces) == 6)
                {
                    score -= 1200;
                }
            }
            return score;
        }

        private static bool IsPreferredFullCornerBlock(GameObject prefab)
        {
            if (prefab == null)
            {
                return false;
            }

            var number = ExtractTrailingNumber(prefab.name);
            return number >= 101 && number <= 108;
        }

        private static int ThinAxisCount(Bounds bounds)
        {
            var count = 0;
            if (bounds.size.x < 0.25f) count++;
            if (bounds.size.y < 0.25f) count++;
            if (bounds.size.z < 0.25f) count++;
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

        private static float AxisExtent(Bounds bounds, int axis)
        {
            return axis == 0 ? bounds.size.x : axis == 1 ? bounds.size.y : bounds.size.z;
        }

        private static float SurfaceCoverageScore(GameObject prefab, int rotation)
        {
            return GetPrefabReferenceMetrics(prefab, rotation).SurfaceCoverage;
        }

        private static float FaceSurfaceArea(GameObject prefab, int rotation, TileFace face)
        {
            var faceIndex = FaceIndex(face);
            return faceIndex >= 0 ? GetPrefabReferenceMetrics(prefab, rotation).FaceSurfaceAreas[faceIndex] : 0f;
        }

        private static float SignedFaceSurfaceArea(GameObject prefab, int rotation, TileFace face)
        {
            var faceIndex = FaceIndex(face);
            return faceIndex >= 0 ? GetPrefabReferenceMetrics(prefab, rotation).SignedFaceSurfaceAreas[faceIndex] : 0f;
        }

        private static int FiveFaceVariantScore(TileSelection selection, TileFace required, int octant)
        {
            if (CountOpenFaces(required) != 5)
            {
                return 0;
            }

            var missing = MissingFace(required);
            if (missing == TileFace.None)
            {
                return 0;
            }

            if (!TryGetSurfaceCentroid(selection.Prefab, selection.Rotation, FaceNormal(missing), out var centroid))
            {
                return 0;
            }

            var score = 0;
            var missingAxis = FaceAxis(missing);
            for (var axis = 0; axis < 3; axis++)
            {
                if (axis == missingAxis) continue;
                var desired = -OctantAxisSign(octant, axis);
                var actual = AxisValue(centroid, axis);
                score += Mathf.Sign(actual) == desired ? 160 : -160;
                score += Mathf.RoundToInt(Mathf.Abs(actual) * 20f);
            }
            return score;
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

        private static int FaceAxis(TileFace face)
        {
            if (face == TileFace.PositiveX || face == TileFace.NegativeX) return 0;
            if (face == TileFace.PositiveY || face == TileFace.NegativeY) return 1;
            return 2;
        }

        private static int OctantAxisSign(int octant, int axis)
        {
            var uvw = OctantUVW[Mathf.Clamp(octant, 0, OctantUVW.Length - 1)];
            var value = axis == 0 ? uvw.x : axis == 1 ? uvw.y : uvw.z;
            return value > 0.5f ? 1 : -1;
        }

        private static float AxisValue(Vector3 value, int axis)
        {
            return axis == 0 ? value.x : axis == 1 ? value.y : value.z;
        }

        private static float ExpectedAxisExtent(TileFace mask, TileFace negativeFace, TileFace positiveFace)
        {
            var negativeOpen = (mask & negativeFace) != 0;
            var positiveOpen = (mask & positiveFace) != 0;
            return negativeOpen && positiveOpen ? 2f : 1f;
        }

        private static float ExtentError(float actual, float expected)
        {
            var error = Mathf.Abs(actual - expected);
            if (actual > 2.02f) error += (actual - 2.02f) * 4f;
            return error;
        }

        private static TileFace ReferenceTouchFaces(GameObject prefab, int rotation)
        {
            return GetPrefabReferenceMetrics(prefab, rotation).TouchFaces;
        }

        private static TileFace SelectionRoleFaces(GameObject prefab, int rotation, TileFace required)
        {
            return ReferenceTouchFaces(prefab, rotation);
        }

        private static bool TryGetPrefabReferenceBounds(GameObject prefab, int rotation, out Bounds bounds)
        {
            var metrics = GetPrefabReferenceMetrics(prefab, rotation);
            bounds = metrics.Bounds;
            return metrics.HasBounds;
        }

        private static bool TryGetSurfaceCentroid(GameObject prefab, int rotation, Vector3 normal, out Vector3 centroid)
        {
            centroid = Vector3.zero;
            var face = NormalToFace(normal);
            var faceIndex = FaceIndex(face);
            if (faceIndex < 0)
            {
                return false;
            }

            var metrics = GetPrefabReferenceMetrics(prefab, rotation);
            if (!metrics.HasSurfaceCentroid[faceIndex])
            {
                return false;
            }

            centroid = metrics.SurfaceCentroids[faceIndex];
            return true;
        }

        private static PrefabReferenceMetrics GetPrefabReferenceMetrics(GameObject prefab, int rotation)
        {
            var key = new PrefabMetricKey { Prefab = prefab, Rotation = rotation };
            if (prefabMetricsCache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var metrics = BuildPrefabReferenceMetrics(prefab, rotation);
            prefabMetricsCache[key] = metrics;
            return metrics;
        }

        private static PrefabReferenceMetrics BuildPrefabReferenceMetrics(GameObject prefab, int rotation)
        {
            var metrics = new PrefabReferenceMetrics();
            if (prefab == null)
            {
                return metrics;
            }

            var centroidSums = new Vector3[6];
            var centroidCounts = new int[6];
            var referenceRotation = SourceRotation(rotation);
            var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            var rootToLocal = prefab.transform.worldToLocalMatrix;
            for (var f = 0; f < filters.Length; f++)
            {
                var mesh = filters[f].sharedMesh;
                if (mesh == null) continue;
                var matrix = rootToLocal * filters[f].transform.localToWorldMatrix;
                var normalMatrix = matrix.inverse.transpose;
                var vertices = mesh.vertices;
                var normals = mesh.normals;
                for (var v = 0; v < vertices.Length; v++)
                {
                    var point = referenceRotation * matrix.MultiplyPoint3x4(vertices[v]);
                    if (!metrics.HasBounds)
                    {
                        metrics.Bounds = new Bounds(point, Vector3.zero);
                        metrics.HasBounds = true;
                    }
                    else
                    {
                        metrics.Bounds.Encapsulate(point);
                    }
                }

                var triangles = mesh.triangles;
                for (var t = 0; t + 2 < triangles.Length; t += 3)
                {
                    var a = referenceRotation * matrix.MultiplyPoint3x4(vertices[triangles[t]]);
                    var b = referenceRotation * matrix.MultiplyPoint3x4(vertices[triangles[t + 1]]);
                    var c = referenceRotation * matrix.MultiplyPoint3x4(vertices[triangles[t + 2]]);
                    var cross = Vector3.Cross(b - a, c - a);
                    var area = cross.magnitude * 0.5f;
                    if (area <= 1e-5f)
                    {
                        continue;
                    }

                    metrics.SurfaceCoverage += area;
                    var triangleNormal = cross / cross.magnitude;
                    for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
                    {
                        var dot = Vector3.Dot(triangleNormal, FaceNormal(Faces6[faceIndex]));
                        if (Mathf.Abs(dot) > 0.72f)
                        {
                            metrics.FaceSurfaceAreas[faceIndex] += area;
                        }
                        if (dot > 0.72f)
                        {
                            metrics.SignedFaceSurfaceAreas[faceIndex] += area;
                        }
                    }
                }

                for (var v = 0; v < vertices.Length; v++)
                {
                    if (normals == null || normals.Length <= v) continue;
                    var rotatedNormal = referenceRotation * normalMatrix.MultiplyVector(normals[v]).normalized;
                    var point = referenceRotation * matrix.MultiplyPoint3x4(vertices[v]);
                    for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
                    {
                        if (Vector3.Dot(rotatedNormal, FaceNormal(Faces6[faceIndex])) < 0.75f) continue;
                        centroidSums[faceIndex] += point;
                        centroidCounts[faceIndex]++;
                    }
                }
            }

            if (metrics.HasBounds)
            {
                metrics.TouchFaces = ReferenceTouchFaces(metrics.Bounds);
            }

            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                if (centroidCounts[faceIndex] == 0)
                {
                    continue;
                }

                metrics.SurfaceCentroids[faceIndex] = centroidSums[faceIndex] / centroidCounts[faceIndex];
                metrics.HasSurfaceCentroid[faceIndex] = true;
            }
            return metrics;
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

        private static TileFace NormalToFace(Vector3 normal)
        {
            if (normal == Vector3.zero)
            {
                return TileFace.None;
            }

            var normalized = normal.normalized;
            var bestFace = TileFace.None;
            var bestDot = 0.7f;
            for (var faceIndex = 0; faceIndex < Faces6.Length; faceIndex++)
            {
                var dot = Vector3.Dot(normalized, FaceNormal(Faces6[faceIndex]));
                if (dot <= bestDot) continue;
                bestDot = dot;
                bestFace = Faces6[faceIndex];
            }
            return bestFace;
        }

        private static bool TryGetPrefabReferenceBounds(GameObject prefab, out Bounds bounds)
        {
            var hasBounds = false;
            bounds = new Bounds();
            if (prefab == null)
            {
                return false;
            }

            var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            var rootToLocal = prefab.transform.worldToLocalMatrix;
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

        private static bool TouchesReferenceFace(Bounds bounds, TileFace face)
        {
            const float tolerance = 0.035f;
            if (face == TileFace.PositiveX) return Mathf.Abs(bounds.max.x - 1f) <= tolerance;
            if (face == TileFace.NegativeX) return Mathf.Abs(bounds.min.x + 1f) <= tolerance;
            if (face == TileFace.PositiveY) return Mathf.Abs(bounds.max.y - 1f) <= tolerance;
            if (face == TileFace.NegativeY) return Mathf.Abs(bounds.min.y + 1f) <= tolerance;
            if (face == TileFace.PositiveZ) return Mathf.Abs(bounds.max.z - 1f) <= tolerance;
            if (face == TileFace.NegativeZ) return Mathf.Abs(bounds.min.z + 1f) <= tolerance;
            return false;
        }

        private static int ExtractTrailingNumber(string name)
        {
            if (string.IsNullOrEmpty(name)) return int.MaxValue;
            var value = 0;
            var multiplier = 1;
            var found = false;
            for (var index = name.Length - 1; index >= 0; index--)
            {
                var c = name[index];
                if (c < '0' || c > '9')
                {
                    break;
                }
                found = true;
                value += (c - '0') * multiplier;
                multiplier *= 10;
            }
            return found ? value : int.MaxValue;
        }

        private static void SpawnPlanarOctant(
            Transform container, Vector3[] corners, BuildingTileCatalog catalog, TileFace exterior,
            Material material, string name)
        {
            foreach (var face in Faces6)
            {
                if ((exterior & face) != 0)
                {
                    SpawnOctantTile(container, corners, SelectSurfaceRole(catalog, face), material, name + " " + face);
                }
            }
        }

        private static void SpawnOctantTile(Transform container, Vector3[] worldOctantCorners, TileSelection selection, Material material, string name)
        {
            if (selection.Prefab == null)
            {
                SpawnMissingTileMarker(container, worldOctantCorners, name + " Missing BuildingTile");
                return;
            }

            var instance = Object.Instantiate(selection.Prefab, container, false);
            instance.name = selection.Prefab != null ? name + " " + selection.Prefab.name + " r" + selection.Rotation : name;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            var localCorners = new Vector3[8];
            for (var i = 0; i < 8; i++)
            {
                localCorners[i] = container.InverseTransformPoint(worldOctantCorners[i]);
            }
            var sourceBounds = SelectionSourceBounds(selection);
            if (selection.SurfaceFaces != TileFace.None ||
                !FitAuthoredTileToCell(instance, localCorners, sourceBounds, selection.Rotation))
            {
                DeformToCell(instance, localCorners, sourceBounds, selection.Rotation, selection.SurfaceFaces);
            }
            ConfigureOctantRenderers(instance, material);
        }

        private static void ConfigureOctantRenderers(GameObject instance, Material material)
        {
            DisableVisualColliders(instance);

            if (material != null)
            {
                foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    ApplyMaterialToAllSlots(renderer, material);
                    var isPillar = material.shader.name == "PillarsAbove/StratifiedPillar";
                    renderer.shadowCastingMode = isPillar
                        ? UnityEngine.Rendering.ShadowCastingMode.Off
                        : UnityEngine.Rendering.ShadowCastingMode.On;
                    renderer.receiveShadows = !isPillar;
                }
            }
            else
            {
                foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = true;
                }
            }
        }

        private static void SpawnMissingTileMarker(Transform container, Vector3[] worldOctantCorners, string name)
        {
            if (container == null || worldOctantCorners == null || worldOctantCorners.Length != 8)
            {
                return;
            }

            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = name;
            marker.AddComponent<MissingBuildingTileDiagnostic>();
            marker.transform.SetParent(container, false);
            var localCorners = new Vector3[8];
            for (var i = 0; i < 8; i++)
            {
                localCorners[i] = container.InverseTransformPoint(worldOctantCorners[i]);
            }

            var bounds = new Bounds(localCorners[0], Vector3.zero);
            for (var i = 1; i < localCorners.Length; i++)
            {
                bounds.Encapsulate(localCorners[i]);
            }

            marker.transform.localPosition = bounds.center;
            marker.transform.localRotation = Quaternion.identity;
            marker.transform.localScale = Vector3.Max(bounds.size, Vector3.one * 0.025f);
            var collider = marker.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider);
            }

            var renderer = marker.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = GetMissingTileMaterial();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private static Material GetMissingTileMaterial()
        {
            if (missingTileMaterial != null)
            {
                return missingTileMaterial;
            }

            missingTileMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard"))
            {
                name = "Missing BuildingTile Diagnostic"
            };
            missingTileMaterial.color = new Color(1f, 0.05f, 0.08f, 0.82f);
            return missingTileMaterial;
        }

        private static void ApplyMaterialToAllSlots(MeshRenderer renderer, Material material)
        {
            if (renderer == null || material == null)
            {
                return;
            }

            var slotCount = renderer.sharedMaterials == null ? 1 : Mathf.Max(1, renderer.sharedMaterials.Length);
            var materials = new Material[slotCount];
            for (var index = 0; index < materials.Length; index++)
            {
                materials[index] = material;
            }
            renderer.sharedMaterials = materials;
        }

        private static void DisableVisualColliders(GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            var colliders = instance.GetComponentsInChildren<Collider>(true);
            for (var index = 0; index < colliders.Length; index++)
            {
                colliders[index].enabled = false;
            }
        }

        private static Quaternion SourceRotation(int rotation)
        {
            return rotation == 0 ? Quaternion.identity : BuildingWfcRules.CubeRotation(rotation);
        }

        private static bool FitAuthoredTileToCell(GameObject instance, Vector3[] localCorners, Bounds sourceBounds, int sourceRotation)
        {
            if (instance == null || localCorners == null || localCorners.Length != 8)
            {
                return false;
            }

            var xRaw = localCorners[1] - localCorners[0];
            var yRaw = localCorners[3] - localCorners[0];
            var zRaw = localCorners[4] - localCorners[0];
            var xLength = xRaw.magnitude;
            var yLength = yRaw.magnitude;
            var zLength = zRaw.magnitude;
            if (xLength < 0.0001f || yLength < 0.0001f || zLength < 0.0001f)
            {
                return false;
            }

            var zAxis = zRaw / zLength;
            var yAxis = yRaw - zAxis * Vector3.Dot(yRaw, zAxis);
            if (yAxis.sqrMagnitude < 0.000001f)
            {
                return false;
            }
            yAxis.Normalize();

            var xAxis = Vector3.Cross(yAxis, zAxis);
            if (xAxis.sqrMagnitude < 0.000001f)
            {
                return false;
            }
            xAxis.Normalize();
            if (Vector3.Dot(xAxis, xRaw) < 0f)
            {
                xAxis = -xAxis;
                yAxis = -yAxis;
            }

            var sourceSize = sourceBounds.size;
            if (sourceSize.x < 0.0001f || sourceSize.y < 0.0001f || sourceSize.z < 0.0001f)
            {
                return false;
            }

            var targetRotation = Quaternion.LookRotation(zAxis, yAxis) * SourceRotation(sourceRotation);
            var scale = new Vector3(
                xLength / sourceSize.x,
                yLength / sourceSize.y,
                zLength / sourceSize.z);
            var center = Average(localCorners);
            instance.transform.localPosition = center - targetRotation * Vector3.Scale(sourceBounds.center, scale);
            instance.transform.localRotation = targetRotation;
            instance.transform.localScale = new Vector3(
                scale.x,
                scale.y,
                scale.z);
            return true;
        }

        private static void PlayNeighborPulse(Transform container)
        {
            if (container == null)
            {
                return;
            }

            var animator = container.GetComponent<ElasticPlacedCellAnimator>();
            if (animator == null)
            {
                animator = container.gameObject.AddComponent<ElasticPlacedCellAnimator>();
            }
            animator.PlayNeighborPulse();
        }

        private static Vector3 Average(Vector3[] points)
        {
            var sum = Vector3.zero;
            for (var index = 0; index < points.Length; index++)
            {
                sum += points[index];
            }
            return sum / Mathf.Max(1, points.Length);
        }

        private static Vector3[] OctantWorldCorners(Vector3[] cellCorners, int octant)
        {
            var base0 = OctantUVW[octant];
            var u = base0.x < 0.5f ? new[] { 0f, 0.5f } : new[] { 0.5f, 1f };
            var v = base0.y < 0.5f ? new[] { 0f, 0.5f } : new[] { 0.5f, 1f };
            var w = base0.z < 0.5f ? new[] { 0f, 0.5f } : new[] { 0.5f, 1f };
            var sub = new Vector3[8];
            sub[0] = Trilinear(cellCorners, u[0], v[0], w[0]);
            sub[1] = Trilinear(cellCorners, u[1], v[0], w[0]);
            sub[2] = Trilinear(cellCorners, u[1], v[1], w[0]);
            sub[3] = Trilinear(cellCorners, u[0], v[1], w[0]);
            sub[4] = Trilinear(cellCorners, u[0], v[0], w[1]);
            sub[5] = Trilinear(cellCorners, u[1], v[0], w[1]);
            sub[6] = Trilinear(cellCorners, u[1], v[1], w[1]);
            sub[7] = Trilinear(cellCorners, u[0], v[1], w[1]);
            return sub;
        }

        private static Vector3[] CollapsedFaceCellCorners(Vector3[] cellCorners, TileFace face)
        {
            var result = (Vector3[])cellCorners.Clone();
            if (face == TileFace.PositiveX)
            {
                result[0] = result[1];
                result[3] = result[2];
                result[4] = result[5];
                result[7] = result[6];
            }
            else if (face == TileFace.NegativeX)
            {
                result[1] = result[0];
                result[2] = result[3];
                result[5] = result[4];
                result[6] = result[7];
            }
            else if (face == TileFace.PositiveY)
            {
                result[0] = result[3];
                result[1] = result[2];
                result[4] = result[7];
                result[5] = result[6];
            }
            else if (face == TileFace.NegativeY)
            {
                result[2] = result[1];
                result[3] = result[0];
                result[6] = result[5];
                result[7] = result[4];
            }
            else if (face == TileFace.PositiveZ)
            {
                result[0] = result[4];
                result[1] = result[5];
                result[2] = result[6];
                result[3] = result[7];
            }
            else if (face == TileFace.NegativeZ)
            {
                result[4] = result[0];
                result[5] = result[1];
                result[6] = result[2];
                result[7] = result[3];
            }
            return result;
        }

        private readonly struct CellFaceKey : System.IEquatable<CellFaceKey>
        {
            private readonly Vector3Int a;
            private readonly Vector3Int b;
            private readonly Vector3Int c;
            private readonly Vector3Int d;

            public CellFaceKey(Vector3Int a, Vector3Int b, Vector3Int c, Vector3Int d)
            {
                Order(ref a, ref b);
                Order(ref c, ref d);
                Order(ref a, ref c);
                Order(ref b, ref d);
                Order(ref b, ref c);
                this.a = a;
                this.b = b;
                this.c = c;
                this.d = d;
            }

            public bool Equals(CellFaceKey other) => a == other.a && b == other.b && c == other.c && d == other.d;
            public override bool Equals(object obj) => obj is CellFaceKey other && Equals(other);
            public override int GetHashCode() => System.HashCode.Combine(a, b, c, d);

            private static void Order(ref Vector3Int a, ref Vector3Int b)
            {
                if (a.x > b.x || (a.x == b.x && (a.y > b.y || (a.y == b.y && a.z > b.z))))
                {
                    (a, b) = (b, a);
                }
            }
        }

        private static CellFaceKey FaceKey(Vector3[] corners, int faceIndex)
        {
            var indices = FaceCornerIndices[faceIndex];
            return new CellFaceKey(VertexKey(corners[indices[0]]), VertexKey(corners[indices[1]]),
                VertexKey(corners[indices[2]]), VertexKey(corners[indices[3]]));
        }

        private static Vector3Int VertexKey(Vector3 point) => Vector3Int.RoundToInt(point * 1000f);

        private static Vector3 CellAxis(Vector3[] corners, int axis)
        {
            Vector3 result;
            if (axis == 0)
            {
                result = (corners[1] - corners[0]) + (corners[2] - corners[3]) +
                         (corners[5] - corners[4]) + (corners[6] - corners[7]);
            }
            else if (axis == 1)
            {
                result = (corners[3] - corners[0]) + (corners[2] - corners[1]) +
                         (corners[7] - corners[4]) + (corners[6] - corners[5]);
            }
            else
            {
                result = (corners[4] - corners[0]) + (corners[5] - corners[1]) +
                         (corners[7] - corners[3]) + (corners[6] - corners[2]);
            }

            return result.sqrMagnitude > 1e-8f ? result.normalized : Vector3.zero;
        }

        private static Bounds SelectionSourceBounds(TileSelection selection)
        {
            if (TryGetPrefabReferenceBounds(selection.Prefab, out var bounds))
            {
                return bounds;
            }

            return new Bounds(Vector3.zero, Vector3.one * 2f);
        }

        private static Vector3 SurfaceCoordinates(Vector3 point, Bounds bounds, TileFace faces)
        {
            var min = bounds.min;
            var size = bounds.size;
            return new Vector3(
                faces == TileFace.PositiveX ? 1f : size.x > 1e-6f ? Mathf.Clamp01((point.x - min.x) / size.x) : 0f,
                faces == TileFace.PositiveY ? 1f : size.y > 1e-6f ? Mathf.Clamp01((point.y - min.y) / size.y) : 0f,
                faces == TileFace.PositiveZ ? 1f : size.z > 1e-6f ? Mathf.Clamp01((point.z - min.z) / size.z) : 0f);
        }

        private static void DeformToCell(GameObject instance, Vector3[] localCorners, Bounds sourceBounds, int sourceRotation, TileFace surfaceFaces)
        {
            var filters = instance.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length == 0)
            {
                return;
            }

            var runtimeMeshes = instance.GetComponent<DeformedTileRuntimeMeshes>();
            if (runtimeMeshes == null)
            {
                runtimeMeshes = instance.AddComponent<DeformedTileRuntimeMeshes>();
            }
            runtimeMeshes.ReleaseNow();

            var rootToLocal = instance.transform.worldToLocalMatrix;
            var referenceRotation = SourceRotation(sourceRotation);

            for (var f = 0; f < filters.Length; f++)
            {
                var filter = filters[f];
                var source = filter.sharedMesh;
                if (source == null) continue;

                var runtime = Object.Instantiate(source);
                runtime.name = source.name + " (Deformed)";
                runtimeMeshes.Track(runtime);
                var matrix = rootToLocal * filter.transform.localToWorldMatrix;
                var vertices = source.vertices;
                var deformed = new Vector3[vertices.Length];
                for (var v = 0; v < vertices.Length; v++)
                {
                    var point = referenceRotation * matrix.MultiplyPoint3x4(vertices[v]);
                    var uvw = SurfaceCoordinates(point, sourceBounds, surfaceFaces);
                    deformed[v] = Trilinear(localCorners, uvw.x, uvw.y, uvw.z);
                }
                runtime.vertices = deformed;
                var triangles = source.triangles;
                if (surfaceFaces != TileFace.None ? IsLeftHanded(localCorners) : DeformedWindingPointsInward(deformed, triangles, localCorners))
                {
                    triangles = ReversedWinding(triangles);
                }
                runtime.triangles = triangles;

                runtime.RecalculateNormals();
                runtime.RecalculateBounds();
                runtime.RecalculateTangents();
                filter.sharedMesh = runtime;

                filter.transform.localPosition = Vector3.zero;
                filter.transform.localRotation = Quaternion.identity;
                filter.transform.localScale = Vector3.one;

                var collider = filter.GetComponent<MeshCollider>();
                if (collider != null)
                {
                    collider.sharedMesh = null;
                    collider.sharedMesh = runtime;
                }
            }
        }

        private static bool DeformedWindingPointsInward(Vector3[] vertices, int[] triangles, Vector3[] cellCorners)
        {
            if (vertices == null || triangles == null || cellCorners == null || cellCorners.Length == 0)
            {
                return false;
            }

            var cellCenter = Average(cellCorners);
            var score = 0f;
            for (var triangle = 0; triangle + 2 < triangles.Length; triangle += 3)
            {
                var a = vertices[triangles[triangle]];
                var b = vertices[triangles[triangle + 1]];
                var c = vertices[triangles[triangle + 2]];
                var normal = Vector3.Cross(b - a, c - a);
                var area = normal.magnitude;
                if (area < 0.000001f)
                {
                    continue;
                }

                var center = (a + b + c) / 3f;
                var outward = center - cellCenter;
                if (outward.sqrMagnitude < 0.000001f)
                {
                    continue;
                }

                score += Vector3.Dot(normal / area, outward.normalized) * area;
            }

            return score < -0.0001f;
        }

        private static void DestroyTileInstance(GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            var runtimeMeshes = instance.GetComponent<DeformedTileRuntimeMeshes>();
            if (runtimeMeshes != null)
            {
                runtimeMeshes.ReleaseNow();
            }

            if (Application.isPlaying)
            {
                instance.SetActive(false);
                instance.transform.SetParent(null, false);
                Object.Destroy(instance);
            }
            else
            {
                Object.DestroyImmediate(instance);
            }
        }

        // Left-handed corner frame ⇒ the trilinear map mirrors orientation ⇒ triangle winding must be
        // reversed to keep normals facing outward. Uses c0,c1(+u),c3(+v),c4(+w).
        private static bool IsLeftHanded(Vector3[] c)
        {
            var u = c[1] - c[0];
            var v = c[3] - c[0];
            var w = c[4] - c[0];
            return Vector3.Dot(u, Vector3.Cross(v, w)) < 0f;
        }

        private static int[] ReversedWinding(int[] triangles)
        {
            var reversed = new int[triangles.Length];
            for (var t = 0; t + 2 < triangles.Length; t += 3)
            {
                reversed[t] = triangles[t];
                reversed[t + 1] = triangles[t + 2];
                reversed[t + 2] = triangles[t + 1];
            }
            return reversed;
        }

        private static Vector3 Trilinear(Vector3[] c, float u, float v, float w)
        {
            var ou = 1f - u;
            var ov = 1f - v;
            var ow = 1f - w;
            return c[0] * (ou * ov * ow) + c[1] * (u * ov * ow) + c[2] * (u * v * ow) + c[3] * (ou * v * ow)
                 + c[4] * (ou * ov * w) + c[5] * (u * ov * w) + c[6] * (u * v * w) + c[7] * (ou * v * w);
        }
    }

    public sealed class DeformedTileRuntimeMeshes : MonoBehaviour
    {
        private readonly List<Mesh> meshes = new List<Mesh>();
        private bool released;

        public void Track(Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            released = false;
            meshes.Add(mesh);
        }

        public void ReleaseNow()
        {
            if (released && meshes.Count == 0)
            {
                return;
            }

            for (var index = 0; index < meshes.Count; index++)
            {
                var mesh = meshes[index];
                if (mesh == null)
                {
                    continue;
                }

                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
            meshes.Clear();
            released = true;
        }

        private void OnDestroy()
        {
            ReleaseNow();
        }
    }

    public sealed class MissingBuildingTileDiagnostic : MonoBehaviour
    {
    }

    public sealed class ElasticPlacedCellAnimator : MonoBehaviour
    {
        private enum Mode
        {
            None,
            Place,
            Neighbor,
            Remove
        }

        private Mode mode;
        private float elapsed;
        private bool destroyOnComplete;

        public void PlayPlace()
        {
            transform.localScale = Vector3.one * 0.8f;
            Begin(Mode.Place, false);
        }

        public void PlayNeighborPulse()
        {
            if (mode == Mode.Remove)
            {
                return;
            }
            transform.localScale = Vector3.one;
            Begin(Mode.Neighbor, false);
        }

        public void PlayRemoveAndDestroy()
        {
            Begin(Mode.Remove, true);
        }

#if UNITY_EDITOR
        public void EditorComplete()
        {
            mode = Mode.None;
            elapsed = 0f;
            destroyOnComplete = false;
            transform.localScale = Vector3.one;
            enabled = false;
        }
#endif

        private void Begin(Mode nextMode, bool destroy)
        {
            mode = nextMode;
            elapsed = 0f;
            destroyOnComplete = destroy;
            enabled = true;
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

#if UNITY_EDITOR
        public void EditorStep(float deltaTime)
        {
            Step(deltaTime);
        }

        public bool EditorIsAnimating
        {
            get { return mode != Mode.None; }
        }
#endif

        private void Step(float deltaTime)
        {
            elapsed += Mathf.Max(0f, deltaTime);
            var scale = 1f;
            var duration = 0.34f;

            if (mode == Mode.Place)
            {
                duration = 0.48f;
                scale = elapsed <= 0.3f
                    ? Mathf.Lerp(0.8f, 1.1f, EaseOutCubic(Mathf.Clamp01(elapsed / 0.3f)))
                    : Mathf.Lerp(1.1f, 1f, EaseOutCubic(Mathf.Clamp01((elapsed - 0.3f) / 0.18f)));
            }
            else if (mode == Mode.Neighbor)
            {
                duration = 0.26f;
                scale = elapsed <= 0.13f
                    ? Mathf.Lerp(1f, 1.035f, EaseOutCubic(Mathf.Clamp01(elapsed / 0.13f)))
                    : Mathf.Lerp(1.035f, 1f, EaseOutCubic(Mathf.Clamp01((elapsed - 0.13f) / 0.13f)));
            }
            else if (mode == Mode.Remove)
            {
                duration = BuildingTileV2Placement.RemoveAnimationDuration;
                scale = elapsed <= 0.12f
                    ? Mathf.Lerp(1f, 1.08f, EaseOutCubic(Mathf.Clamp01(elapsed / 0.12f)))
                    : Mathf.Lerp(1.08f, 0.8f, EaseInCubic(Mathf.Clamp01((elapsed - 0.12f) / (duration - 0.12f))));
            }

            transform.localScale = Vector3.one * scale;
            if (elapsed < duration)
            {
                return;
            }

            transform.localScale = mode == Mode.Remove ? Vector3.one * 0.8f : Vector3.one;
            var shouldDestroy = destroyOnComplete;
            mode = Mode.None;
            enabled = false;
            if (shouldDestroy)
            {
                if (Application.isPlaying) Destroy(gameObject);
                else DestroyImmediate(gameObject);
            }
        }

        private static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            var inverse = 1f - t;
            return 1f - inverse * inverse * inverse;
        }

        private static float EaseInCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t;
        }

        private static float EaseOutBack(float t)
        {
            t = Mathf.Clamp01(t) - 1f;
            const float overshoot = 1.45f;
            return 1f + t * t * ((overshoot + 1f) * t + overshoot);
        }
    }
}
