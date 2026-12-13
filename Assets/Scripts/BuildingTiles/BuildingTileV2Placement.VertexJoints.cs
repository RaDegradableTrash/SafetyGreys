using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PillarsAbove.BuildingTiles
{
    public static partial class BuildingTileV2Placement
    {
        private static readonly Dictionary<int, VertexJointRule> vertexJointRules = new();
        private static readonly Dictionary<(int Valence, int Mask), GameObject> radialPrefabs = new();
        private static BuildingTileCatalog vertexJointCatalog;

        private sealed class VertexJointRule
        {
            public GameObject Prefab;
            public Quaternion Rotation;
            public bool Reflected;
        }

        private sealed class VertexJoint
        {
            public string Owner;
            public HashSet<string> Participants;
            public int Mask;
            public VertexJointRule Rule;
            public Vector3[] Points;
            public int ExtrapolatedCorners;
            public bool ReverseWinding;
            public RadialCapFrame RadialCap;
        }

        private struct JointCell
        {
            public CellRecord Record;
            public int Corner;
            // Each component identifies the signed lattice direction of a local edge.
            public Vector3Int Axes;
        }

        private static int JointBit(Vector3Int direction) =>
            (direction.x > 0 ? 1 : 0) | (direction.y > 0 ? 2 : 0) | (direction.z > 0 ? 4 : 0);

        private static Vector3Int JointDirection(int bits) =>
            new((bits & 1) != 0 ? 1 : -1, (bits & 2) != 0 ? 1 : -1, (bits & 4) != 0 ? 1 : -1);

        private static void LoadVertexJointRules(BuildingTileCatalog catalog)
        {
            if (vertexJointCatalog == catalog) return;
            vertexJointRules.Clear();
            radialPrefabs.Clear();
            vertexJointCatalog = catalog;
            foreach (var prefab in catalog.Prefabs)
            {
                if (prefab == null || !prefab.TryGetComponent<BuildingTileDefinition>(out var definition) || definition.Legacy)
                {
                    continue;
                }
                if (definition.PlacementRadialCapValence != 0)
                {
                    radialPrefabs.TryAdd((definition.PlacementRadialCapValence, definition.PlacementRadialVertexMask), prefab);
                }
                if (definition.PlacementVertexMask == 0) continue;

                for (var reflected = 0; reflected < 2; reflected++)
                for (var index = 0; index < BuildingWfcRules.CubeRotationCount; index++)
                {
                    var rotation = BuildingWfcRules.CubeRotation(index);
                    var mask = 0;
                    for (var bit = 0; bit < 8; bit++)
                    {
                        if ((definition.PlacementVertexMask & (1 << bit)) == 0) continue;
                        var corner = JointDirection(bit);
                        if (reflected != 0) corner.x = -corner.x;
                        mask |= 1 << JointBit(Vector3Int.RoundToInt(rotation * corner));
                    }
                    vertexJointRules.TryAdd(mask, new VertexJointRule { Prefab = prefab, Rotation = rotation, Reflected = reflected != 0 });
                }
            }
        }

        private static VertexJoint GetVertexJoint(Vector3Int vertex, BuildingTileCatalog catalog)
        {
            if (!cellVertexCells.TryGetValue(vertex, out var participants) || participants.Count < 2)
                return null;

            LoadVertexJointRules(catalog);
            var radial = GetRadialCap(vertex, participants);
            if (radial != null || participants.Count < 4) return radial;
            if (vertexJointRules.Count == 0) return null;
            List<string> connected = null;
            foreach (var key in participants)
            {
                var component = VertexComponent(vertex, key);
                if (connected == null || component.Count > connected.Count) connected = component;
            }
            var cubical = connected.Count <= 7 ? GetCubicalVertexJoint(vertex, connected) : null;
            var result = cubical ?? GetThreeFaceRecess(vertex, connected);
            if (result != null) result.Participants = new HashSet<string>(connected);
            return result;
        }

        private static List<string> VertexComponent(Vector3Int vertex, string start)
        {
            var result = new List<string>();
            var visited = new HashSet<string> { start };
            var pending = new Queue<string>(); pending.Enqueue(start);
            while (pending.Count > 0)
            {
                var key = pending.Dequeue(); result.Add(key);
                var record = cells[key]; var corner = FindCorner(record.WorldCorners, vertex);
                if (corner < 0) continue;
                for (var axis=0;axis<3;axis++)
                {
                    var face=ExteriorFaceIndex[axis,(int)OctantUVW[corner][axis]];
                    if (!cellFaceCells.TryGetValue(FaceKey(record.WorldCorners,face),out var owners)) continue;
                    foreach(var owner in owners) if(visited.Add(owner)) pending.Enqueue(owner);
                }
            }
            return result;
        }
        private static VertexJoint GetCubicalVertexJoint(Vector3Int vertex, List<string> participants)
        {
            var root = cells[participants[0]];
            var rootCorner = FindCorner(root.WorldCorners, vertex);
            if (rootCorner < 0) return null;

            var frame = new Dictionary<string, JointCell>(participants.Count)
            {
                [participants[0]] = new JointCell { Record = root, Corner = rootCorner, Axes = new Vector3Int(1, 2, 3) }
            };
            var pending = new Queue<string>(participants.Count);
            pending.Enqueue(participants[0]);
            while (pending.Count != 0)
            {
                var key = pending.Dequeue();
                var cell = frame[key];
                for (var across = 0; across < 3; across++)
                {
                    var face = ExteriorFaceIndex[across, (int)OctantUVW[cell.Corner][across]];
                    if (!cellFaceCells.TryGetValue(FaceKey(cell.Record.WorldCorners, face), out var owners) || owners.Count < 2)
                        continue;
                    if (owners.Count != 2) return null;
                    var neighborKey = owners[0] == key ? owners[1] : owners[0];
                    if (!TryOrientJointNeighbor(cell, cells[neighborKey], vertex, across, out var neighbor)) return null;
                    if (frame.TryGetValue(neighborKey, out var previous))
                    {
                        if (previous.Axes != neighbor.Axes) return null;
                        continue;
                    }
                    frame.Add(neighborKey, neighbor);
                    pending.Enqueue(neighborKey);
                }
            }
            if (frame.Count != participants.Count) return null;

            var mask = 0;
            foreach (var cell in frame.Values)
            {
                var bit = 1 << JointBit(JointSample(cell.Axes, Vector3Int.one));
                if ((mask & bit) != 0) return null;
                mask |= bit;
            }
            if (!vertexJointRules.TryGetValue(mask, out var rule)) return null;

            var lattice = new Vector3[27];
            var known = new bool[27];
            foreach (var cell in frame.Values)
            {
                if (!WriteJointCell(cell, mask, lattice, known)) return null;
            }
            return CreateVertexJoint(participants[0], mask, rule, lattice, known, root, rootCorner);
        }

        private static VertexJoint GetThreeFaceRecess(Vector3Int vertex, List<string> participants)
        {
            const int mask = 0x7F;
            if (participants.Count < 5 || participants.Count % 2 == 0 || !vertexJointRules.TryGetValue(mask, out var rule))
                return null;

            var edges = new List<Vector3Int>(3);
            var facePairs = new HashSet<int>();
            var points = new Vector3[27];
            var known = new bool[27];
            foreach (var key in participants)
            {
                var record = cells[key];
                var corners = record.WorldCorners;
                var corner = FindCorner(corners, vertex);
                if (corner < 0) return null;
                var axisUv = OctantUVW[corner];
                var exposed = GetPlacedOctantFaces(record, corner);
                if (CountOpenFaces(exposed) > 1) return null;
                if (record.SolidContext != null)
                {
                    for (var axis = 0; axis < 3; axis++)
                    {
                        var face = ExteriorFaceIndex[axis, (int)axisUv[axis]];
                        if (!IsFaceShared(corners, face) && record.SolidContext.HasFace(corners, face)) return null;
                    }
                }
                if (exposed == TileFace.None) continue;

                var faceOffset = 0;
                var edgePair = 0;
                for (var axis = 0; axis < 3; axis++)
                {
                    if (Faces6[ExteriorFaceIndex[axis, (int)axisUv[axis]]] == exposed) continue;
                    var edgeCorner = corner ^ CornerAxisBits[axis];
                    var edge = VertexKey(corners[edgeCorner]);
                    var edgeIndex = edges.IndexOf(edge);
                    if (edgeIndex < 0)
                    {
                        if (edges.Count == 3) return null;
                        edgeIndex = edges.Count;
                        edges.Add(edge);
                    }

                    var direction = Vector3Int.zero;
                    direction[edgeIndex] = 1;
                    var slot = JointPointIndex(direction);
                    points[slot] = (corners[corner] + corners[edgeCorner]) * 0.5f;
                    known[slot] = true;
                    faceOffset ^= CornerAxisBits[axis];
                    edgePair |= 1 << edgeIndex;
                }
                if (!facePairs.Add(edgePair)) return null;
                var faceDirection = new Vector3Int(edgePair & 1, (edgePair >> 1) & 1, (edgePair >> 2) & 1);
                var faceUv = (axisUv + OctantUVW[corner ^ faceOffset]) * 0.5f;
                var facePoint = JointPointIndex(faceDirection);
                points[facePoint] = Trilinear(corners, faceUv.x, faceUv.y, faceUv.z);
                known[facePoint] = true;
                points[13] = corners[corner];
                known[13] = true;
            }

            // Only a genuine recess has all three distinct faces sharing three edges.
            if (edges.Count != 3 || facePairs.Count != 3) return null;
            var root = cells[participants[0]];
            return CreateVertexJoint(participants[0], mask, rule, points, known, root, FindCorner(root.WorldCorners, vertex));
        }

        private static VertexJoint CreateVertexJoint(string owner, int mask, VertexJointRule rule, Vector3[] lattice,
            bool[] known, CellRecord footprintCell = null, int corner = -1)
        {
            CompleteJointLattice(lattice, known);
            if (corner >= 0 && footprintCell?.Footprint != null)
            {
                RecoverFootprintCenters(footprintCell, corner, lattice, known);
            }
            var extrapolated = 0;
            for (var bit = 0; bit < 8; bit++)
            {
                if (!known[JointPointIndex(JointDirection(bit))]) extrapolated |= 1 << bit;
            }
            var rootPoint = lattice[JointPointIndex(Vector3Int.zero)];
            var a = lattice[JointPointIndex(Vector3Int.right)] - rootPoint;
            var b = lattice[JointPointIndex(Vector3Int.up)] - rootPoint;
            var c = lattice[JointPointIndex(new Vector3Int(0, 0, 1))] - rootPoint;
            return new VertexJoint
            {
                Owner = owner, Mask = mask, Rule = rule, Points = lattice, ExtrapolatedCorners = extrapolated,
                ReverseWinding = (Vector3.Dot(a, Vector3.Cross(b, c)) < 0f) != rule.Reflected
            };
        }

        private static void RecoverFootprintCenters(CellRecord cell, int corner, Vector3[] lattice, bool[] known)
        {
            var origin = lattice[13];
            var up = (cell.WorldCorners[corner ^ 4] - cell.WorldCorners[corner]).normalized;
            var verticalAxis = -1;
            for (var axis = 0; axis < 3; axis++)
            {
                var step = Vector3Int.zero;
                step[axis] = 1;
                var vector = lattice[JointPointIndex(step)] - origin;
                if (Mathf.Abs(Vector3.Dot(vector.normalized, up)) > 0.999f)
                {
                    verticalAxis = axis;
                    break;
                }
            }
            if (verticalAxis < 0) return;
            var a = (verticalAxis + 1) % 3;
            var b = (verticalAxis + 2) % 3;
            for (var x = -1; x <= 1; x += 2)
            for (var z = -1; z <= 1; z += 2)
            {
                var edgeA = Vector3Int.zero;
                var edgeB = Vector3Int.zero;
                edgeA[a] = x;
                edgeB[b] = z;
                var offsetA = lattice[JointPointIndex(edgeA)] - origin;
                var offsetB = lattice[JointPointIndex(edgeB)] - origin;
                if (!TryGetFootprintCenter(cell, corner, offsetA, offsetB, out var footprint)) continue;
                for (var h = -1; h <= 1; h++)
                {
                    var height = Vector3Int.zero;
                    height[verticalAxis] = h;
                    var index = JointPointIndex(edgeA + edgeB + height);
                    if (known[index]) continue;
                    lattice[index] = lattice[JointPointIndex(height)] + footprint;
                    known[index] = true;
                }
            }
        }

        private static bool TryOrientJointNeighbor(JointCell cell, CellRecord neighbor, Vector3Int vertex, int across, out JointCell result)
        {
            result = default;
            var corner = FindCorner(neighbor.WorldCorners, vertex);
            if (corner < 0) return false;

            var axes = Vector3Int.zero;
            for (var along = 0; along < 3; along++)
            {
                if (along == across) continue;
                var sharedEdge = VertexKey(cell.Record.WorldCorners[cell.Corner ^ CornerAxisBits[along]]);
                var otherAxis = FindCornerAxis(neighbor.WorldCorners, corner, sharedEdge);
                if (otherAxis < 0 || axes[otherAxis] != 0) return false;
                axes[otherAxis] = cell.Axes[along];
            }
            for (var axis = 0; axis < 3; axis++)
            {
                if (axes[axis] == 0) axes[axis] = -cell.Axes[across];
            }
            result = new JointCell { Record = neighbor, Corner = corner, Axes = axes };
            return true;
        }

        private static bool WriteJointCell(JointCell cell, int mask, Vector3[] points, bool[] known)
        {
            var bit = JointBit(JointSample(cell.Axes, Vector3Int.one));
            var cornerUv = OctantUVW[cell.Corner];
            var exterior = GetPlacedOctantFaces(cell.Record, cell.Corner);
            for (var axis = 0; axis < 3; axis++)
            {
                var face = Faces6[ExteriorFaceIndex[axis, (int)cornerUv[axis]]];
                var neighborBit = bit ^ (1 << (Mathf.Abs(cell.Axes[axis]) - 1));
                if (((mask & (1 << neighborBit)) == 0) != ((exterior & face) != 0)) return false;
            }

            for (var index = 0; index < 8; index++)
            {
                var sample = Vector3Int.RoundToInt(OctantUVW[index]);
                var corner = cell.Corner ^ (sample.x * CornerAxisBits[0]) ^
                    (sample.y * CornerAxisBits[1]) ^ (sample.z * CornerAxisBits[2]);
                var uv = (OctantUVW[corner] + cornerUv) * 0.5f;
                var value = Trilinear(cell.Record.WorldCorners, uv.x, uv.y, uv.z);
                var slot = JointPointIndex(JointSample(cell.Axes, sample));
                if (known[slot] && (points[slot] - value).sqrMagnitude > 1e-6f) return false;
                points[slot] = value;
                known[slot] = true;
            }
            return true;
        }

        private static Vector3Int JointSample(Vector3Int axes, Vector3Int sample)
        {
            var result = Vector3Int.zero;
            for (var axis = 0; axis < 3; axis++)
            {
                var direction = axes[axis];
                result[Mathf.Abs(direction) - 1] = direction < 0 ? -sample[axis] : sample[axis];
            }
            return result;
        }

        private static int JointPointIndex(Vector3Int p) => p.x + 3 * p.y + 9 * p.z + 13;

        private static void CompleteJointLattice(Vector3[] points, bool[] known)
        {
            // Rounded concave profiles extend into empty octants. Extend their
            // deformation frame from the adjoining authored cell edges.
            var origin = points[13];
            for (var dimension = 1; dimension <= 3; dimension++)
            for (var z = -1; z <= 1; z++)
            for (var y = -1; y <= 1; y++)
            for (var x = -1; x <= 1; x++)
            {
                if (Mathf.Abs(x) + Mathf.Abs(y) + Mathf.Abs(z) != dimension) continue;
                var point = new Vector3Int(x, y, z);
                var index = JointPointIndex(point);
                if (known[index]) continue;
                if (dimension == 1)
                {
                    points[index] = 2f * origin - points[JointPointIndex(-point)];
                    continue;
                }
                var value = dimension == 2 ? -origin : origin;
                for (var axis = 0; axis < 3; axis++)
                {
                    if (point[axis] == 0) continue;
                    var lower = point;
                    lower[axis] = 0;
                    value += points[JointPointIndex(lower)];
                    if (dimension == 3)
                    {
                        var edge = Vector3Int.zero;
                        edge[axis] = point[axis];
                        value -= points[JointPointIndex(edge)];
                    }
                }
                points[index] = value;
            }
        }

        private static Vector3 WarpJointPoint(VertexJoint joint, Vector3 point)
        {
            var points = joint.Points;
            var start = new Vector3Int(point.x < 0f ? -1 : 0, point.y < 0f ? -1 : 0, point.z < 0f ? -1 : 0);
            var t = point - start;
            var index = JointPointIndex(start);
            var a = Vector3.LerpUnclamped(
                Vector3.LerpUnclamped(points[index], points[index + 1], t.x),
                Vector3.LerpUnclamped(points[index + 3], points[index + 4], t.x), t.y);
            var b = Vector3.LerpUnclamped(
                Vector3.LerpUnclamped(points[index + 9], points[index + 10], t.x),
                Vector3.LerpUnclamped(points[index + 12], points[index + 13], t.x), t.y);
            var position = Vector3.LerpUnclamped(a, b, t.z);
            // Share one quadratic deformation through the joint interior rather
            // than changing its derivative abruptly at each octant plane. Keep
            // the outer collar exactly trilinear so neighboring tiles still fit.
            var blend = JointInteriorWeight(point.x) * JointInteriorWeight(point.y) * JointInteriorWeight(point.z);
            if (blend > 0f)
            {
                var curved = Vector3.zero;
                for (var sampleZ = -1; sampleZ <= 1; sampleZ++)
                for (var sampleY = -1; sampleY <= 1; sampleY++)
                for (var sampleX = -1; sampleX <= 1; sampleX++)
                    curved += points[JointPointIndex(new Vector3Int(sampleX,sampleY,sampleZ))] *
                        QuadraticWeight(point.x,sampleX) * QuadraticWeight(point.y,sampleY) * QuadraticWeight(point.z,sampleZ);
                position = Vector3.LerpUnclamped(position, curved, blend);
            }
            var direction = new Vector3Int(1 + 2 * start.x, 1 + 2 * start.y, 1 + 2 * start.z);
            if ((joint.ExtrapolatedCorners & (1 << JointBit(direction))) == 0) return position;

            var x = Mathf.Clamp01(Mathf.Abs(point.x));
            var y = Mathf.Clamp01(Mathf.Abs(point.y));
            var z = Mathf.Clamp01(Mathf.Abs(point.z));
            var weightX = x * (1f - y) * (1f - z);
            var weightY = y * (1f - z) * (1f - x);
            var weightZ = z * (1f - x) * (1f - y);
            var weight = weightX + weightY + weightZ;
            if (weight <= 1e-6f || x * y * z <= 1e-6f) return position;

            // Extrapolate along each seam independently. On the outside face this
            // agrees with the neighboring cap's shorter two-dimensional frame.
            var sx = new Vector3Int(direction.x, 0, 0);
            var sy = new Vector3Int(0, direction.y, 0);
            var sz = new Vector3Int(0, 0, direction.z);
            var xy = points[JointPointIndex(sx + sy)];
            var yz = points[JointPointIndex(sy + sz)];
            var zx = points[JointPointIndex(sz + sx)];
            var fromX = xy + zx - points[JointPointIndex(sx)];
            var fromY = xy + yz - points[JointPointIndex(sy)];
            var fromZ = yz + zx - points[JointPointIndex(sz)];
            var outer = (fromX * weightX + fromY * weightY + fromZ * weightZ) / weight;
            return position + (outer - points[JointPointIndex(direction)]) * (x * y * z);
        }

#if UNITY_EDITOR
        public static Vector3 EditorTestJointDeformation(Vector3[] lattice, Vector3 point) =>
            WarpJointPoint(new VertexJoint { Points = lattice }, point);
#endif
        private static float JointInteriorWeight(float coordinate) =>
            1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, Mathf.Abs(coordinate)));

        private static float QuadraticWeight(float value, int sample) =>
            sample == 0 ? 1f-value*value : 0.5f*value*(value+sample);

        private static void SpawnVertexJoint(CellRecord record, int octant, VertexJoint joint)
        {
            var prefab = joint.Rule.Prefab;
            var instance = Object.Instantiate(prefab, record.Container, false);
            instance.name = "Vertex Joint " + octant + " " + prefab.name;
            (record.SharedVisuals ??= new List<GameObject>()).Add(instance);
            instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.transform.localScale = Vector3.one;
            var runtime = instance.AddComponent<DeformedTileRuntimeMeshes>();
            var worldToLocal = record.Container.worldToLocalMatrix;
            foreach (var filter in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                var reference = filter.sharedMesh;
                if (reference == null) continue;
                var rootFromFilter = instance.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var vertices = reference.vertices;
                for (var index = 0; index < vertices.Length; index++)
                {
                    var source = rootFromFilter.MultiplyPoint3x4(vertices[index]);
                    if (joint.Rule.Reflected) source.x = -source.x;
                    var sample = joint.Rule.Rotation * source;
                    vertices[index] = worldToLocal.MultiplyPoint3x4(joint.RadialCap != null
                        ? WarpRadialCap(joint.RadialCap, sample)
                        : WarpJointPoint(joint, sample));
                }
                var mesh = Object.Instantiate(reference);
                mesh.vertices = vertices;
                if (joint.ReverseWinding) mesh.triangles = ReversedWinding(reference.triangles);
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
