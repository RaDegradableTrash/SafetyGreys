using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PillarsAbove.BuildingTiles
{
    public static partial class BuildingTileV2Placement
    {
        private static readonly int[] CornerAxisBits = { 1, 3, 4 };
        private static GameObject insideCornerPrefab;

        private sealed class InsideCornerCap
        {
            public string AnchorKey;
            public string ArmAKey;
            public string ArmBKey;
            public Vector3[] Anchor;
            public Vector3[] ArmA;
            public Vector3[] ArmB;
            public Vector3[] EmptySide;
        }

        private static GameObject LoadInsideCornerPrefab(BuildingTileCatalog catalog)
        {
            if (insideCornerPrefab != null) return insideCornerPrefab;
            foreach (var prefab in catalog.Prefabs)
            {
                if (prefab != null && prefab.TryGetComponent<BuildingTileDefinition>(out var rule) &&
                    !rule.Legacy && rule.PlacementInsideCornerCap)
                {
                    insideCornerPrefab = prefab;
                    break;
                }
            }
            return insideCornerPrefab;
        }

        private static bool TryGetInsideCorner(Vector3 point, out InsideCornerCap cap)
        {
            cap = null;
            var vertex = VertexKey(point);
            if (!cellVertexCells.TryGetValue(vertex, out var touching) || touching.Count < 3) return false;
            foreach (var key in touching)
            {
                if (VertexComponent(vertex, key).Count != 3) continue;
                var cell = cells[key];
                var octant = FindCorner(cell.WorldCorners, vertex);
                if (octant < 0) continue;
                var exterior = GetPlacedOctantFaces(cell, octant);
                if (CountOpenFaces(exterior) != 1) continue;

                var axes = OctantUVW[octant];
                var depth = -1;
                var a = -1;
                var b = -1;
                for (var axis = 0; axis < 3; axis++)
                {
                    var face = Faces6[ExteriorFaceIndex[axis, (int)axes[axis]]];
                    if (face == exterior) depth = axis;
                    else if (a < 0) a = axis;
                    else b = axis;
                }

                if (!TryFindCornerArm(cell, octant, key, a, depth, b, vertex, out var armAKey, out var armA) ||
                    !TryFindCornerArm(cell, octant, key, b, depth, a, vertex, out var armBKey, out var armB) ||
                    armAKey == armBKey)
                {
                    continue;
                }

                var anchor = OrderedOctant(cell.WorldCorners, octant, a, depth, b);
                var empty = new[]
                {
                    anchor[0], armA[1], armA[2], anchor[3],
                    armB[4], armA[1] + armB[4] - anchor[0],
                    armA[2] + armB[7] - anchor[3], armB[7]
                };
                var directions = new[] { armA[1] - anchor[0], anchor[3] - anchor[0], armB[4] - anchor[0] };
                var heightAxis = a == 2 ? 0 : depth == 2 ? 1 : 2;
                if (TryGetFootprintCenter(cell, octant, directions[(heightAxis + 1) % 3],
                    directions[(heightAxis + 2) % 3], out var center))
                {
                    if (heightAxis == 1) empty[5] = anchor[0] + center;
                    empty[6] = anchor[0] + center + directions[heightAxis];
                }
                cap = new InsideCornerCap
                {
                    AnchorKey = key,
                    ArmAKey = armAKey,
                    ArmBKey = armBKey,
                    Anchor = anchor,
                    ArmA = armA,
                    ArmB = armB,
                    EmptySide = empty
                };
                return true;
            }
            return false;
        }

        private static bool TryGetFootprintCenter(CellRecord cell, int corner, Vector3 a, Vector3 b, out Vector3 center)
        {
            center = Vector3.zero;
            var sectors = cell.Footprint?[corner % 4];
            if (sectors == null) return false;
            foreach (var sector in sectors)
            {
                const float tolerance = 1e-6f;
                if (((sector.EdgeA - a).sqrMagnitude <= tolerance && (sector.EdgeB - b).sqrMagnitude <= tolerance) ||
                    ((sector.EdgeA - b).sqrMagnitude <= tolerance && (sector.EdgeB - a).sqrMagnitude <= tolerance))
                {
                    center = sector.Center;
                    return true;
                }
            }
            return false;
        }

        private static bool TryFindCornerArm(
            CellRecord anchor, int octant, string anchorKey, int across, int depth, int along,
            Vector3Int vertex, out string armKey, out Vector3[] corners)
        {
            corners = null;
            armKey = null;
            var face = ExteriorFaceIndex[across, (int)OctantUVW[octant][across]];
            if (!cellFaceCells.TryGetValue(FaceKey(anchor.WorldCorners, face), out var owners) || owners.Count != 2)
            {
                return false;
            }

            armKey = owners[0] == anchorKey ? owners[1] : owners[0];
            var arm = cells[armKey];
            var armOctant = FindCorner(arm.WorldCorners, vertex);
            if (armOctant < 0 || CountOpenFaces(GetPlacedOctantFaces(arm, armOctant)) != 2) return false;

            var alongCorner = VertexKey(anchor.WorldCorners[octant ^ CornerAxisBits[along]]);
            var depthCorner = VertexKey(anchor.WorldCorners[octant ^ CornerAxisBits[depth]]);
            var alongAxis = FindCornerAxis(arm.WorldCorners, armOctant, alongCorner);
            var depthAxis = FindCornerAxis(arm.WorldCorners, armOctant, depthCorner);
            if (alongAxis < 0 || depthAxis < 0 || alongAxis == depthAxis) return false;

            var acrossAxis = 3 - alongAxis - depthAxis;
            corners = across < along
                ? OrderedOctant(arm.WorldCorners, armOctant, acrossAxis, depthAxis, alongAxis)
                : OrderedOctant(arm.WorldCorners, armOctant, alongAxis, depthAxis, acrossAxis);
            return true;
        }

        private static int FindCorner(Vector3[] corners, Vector3Int target)
        {
            for (var index = 0; index < corners.Length; index++)
            {
                if (VertexKey(corners[index]) == target) return index;
            }
            return -1;
        }

        private static int FindCornerAxis(Vector3[] corners, int corner, Vector3Int target)
        {
            for (var axis = 0; axis < CornerAxisBits.Length; axis++)
            {
                if (VertexKey(corners[corner ^ CornerAxisBits[axis]]) == target) return axis;
            }
            return -1;
        }

        private static Vector3[] OrderedOctant(Vector3[] corners, int index, int a, int depth, int b)
        {
            var result = new Vector3[8];
            var aBit = CornerAxisBits[a];
            var depthBit = CornerAxisBits[depth];
            var bBit = CornerAxisBits[b];
            for (var vertex = 0; vertex < result.Length; vertex++)
            {
                var uvw = OctantUVW[vertex];
                var source = index ^ ((int)uvw.x * aBit) ^ ((int)uvw.y * depthBit) ^ ((int)uvw.z * bBit);
                var sample = (OctantUVW[index] + OctantUVW[source]) * 0.5f;
                result[vertex] = Trilinear(corners, sample.x, sample.y, sample.z);
            }
            return result;
        }

        private static void SpawnInsideCornerCap(CellRecord record, GameObject prefab, int octant, InsideCornerCap cap)
        {
            var container = record.Container;
            var instance = Object.Instantiate(prefab, container, false);
            instance.name = "Inside Corner " + octant + " " + prefab.name;
            (record.SharedVisuals ??= new List<GameObject>()).Add(instance);
            instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.transform.localScale = Vector3.one;
            var runtime = instance.AddComponent<DeformedTileRuntimeMeshes>();
            var worldToLocal = container.worldToLocalMatrix;
            var bounds = SelectionSourceBounds(new TileSelection { Prefab = prefab });
            // The reference cap occupies +X and +Z around its center. The two arms
            // extend across the axes and the rounded inner lip reaches the empty quadrant.
            foreach (var filter in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                var reference = filter.sharedMesh;
                if (reference == null) continue;
                var mesh = Object.Instantiate(reference);
                var rootFromFilter = instance.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var vertices = reference.vertices;
                for (var index = 0; index < vertices.Length; index++)
                {
                    var source = rootFromFilter.MultiplyPoint3x4(vertices[index]);
                    var a = -(source.x - bounds.center.x) / bounds.extents.x;
                    var b = -(source.z - bounds.center.z) / bounds.extents.z;
                    var depth = Mathf.InverseLerp(bounds.min.y, bounds.max.y, source.y);
                    var quadrant = a <= 0f ? (b <= 0f ? cap.Anchor : cap.ArmB) : (b <= 0f ? cap.ArmA : cap.EmptySide);
                    vertices[index] = worldToLocal.MultiplyPoint3x4(
                        Trilinear(quadrant, Mathf.Abs(a), depth, Mathf.Abs(b)));
                }

                mesh.vertices = vertices;
                if (IsLeftHanded(cap.Anchor)) mesh.triangles = ReversedWinding(reference.triangles);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                runtime.Track(mesh);
                filter.sharedMesh = mesh;
                filter.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                filter.transform.localScale = Vector3.one;
            }
            ConfigureOctantRenderers(instance, record.Material);
        }
    }
}
