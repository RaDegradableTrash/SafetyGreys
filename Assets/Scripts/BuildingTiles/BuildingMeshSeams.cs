using System.Collections.Generic;
using UnityEngine;

namespace PillarsAbove.BuildingTiles
{
    // Close small boundary loops left where independently deformed authored tiles meet.
    public static class BuildingMeshSeams
    {
        public static int Seal(Mesh mesh)
        {
            var vertices = new List<Vector3>(mesh.vertices);
            var triangles = new List<int>(mesh.triangles);
            var originalNormals = mesh.normals;
            var keys = new Vector3Int[vertices.Count];
            var representatives = new Dictionary<Vector3Int, int>();
            var order = new List<int>();
            for(var i=0;i<vertices.Count;i++)order.Add(i);
            order.Sort((a,b) => Compare(Vector3Int.RoundToInt(vertices[a]*10000f),Vector3Int.RoundToInt(vertices[b]*10000f)));
            foreach (var i in order)
            {
                var bucket = Vector3Int.RoundToInt(vertices[i] * 10000f);
                keys[i] = bucket;
                var matched = false;
                for(var x=-1;x<=1 && !matched;x++)
                for(var y=-1;y<=1 && !matched;y++)
                for(var z=-1;z<=1;z++)
                {
                    var neighbor=bucket+new Vector3Int(x,y,z);
                    if(representatives.TryGetValue(neighbor,out var candidate) && (vertices[candidate]-vertices[i]).sqrMagnitude<=1e-8f)
                    { keys[i]=neighbor;matched=true;break; }
                }
                representatives.TryAdd(keys[i], i);
                vertices[i] = vertices[representatives[keys[i]]];
            }
            for(var i=0;i<vertices.Count;i++) vertices[i]=(Vector3)keys[i]*0.0001f;
            var counts = new Dictionary<(Vector3Int, Vector3Int), int>();
            for (var i = 0; i < triangles.Count; i += 3)
            {
                Add(keys[triangles[i]], keys[triangles[i + 1]]);
                Add(keys[triangles[i + 1]], keys[triangles[i + 2]]);
                Add(keys[triangles[i + 2]], keys[triangles[i]]);
            }
            // Split boundary T junctions before tracing loops; authored tiles can use
            // different subdivisions along the same straight seam.
            var boundary = new List<(Vector3Int, Vector3Int)>();
            var boundaryPoints = new HashSet<Vector3Int>();
            foreach (var edge in counts)
                if (edge.Value == 1)
                {
                    boundary.Add(edge.Key);
                    boundaryPoints.Add(edge.Key.Item1);
                    boundaryPoints.Add(edge.Key.Item2);
                }
            var subdivisions = new Dictionary<(Vector3Int,Vector3Int), List<Vector3Int>>();
            counts.Clear();
            foreach (var edge in boundary)
            {
                var a = edge.Item1; var b = edge.Item2;
                var direction = (Vector3)(b - a);
                var points = new List<Vector3Int>();
                foreach (var point in boundaryPoints)
                {
                    var delta = (Vector3)(point - a);
                    var t = Vector3.Dot(direction, delta) / direction.sqrMagnitude;
                    if (t >= 0f && t <= 1f && Vector3.Cross(direction.normalized, delta).sqrMagnitude < 2f)
                        points.Add(point);
                }

                points.Sort((x, y) => Vector3.Dot(x - a, direction).CompareTo(Vector3.Dot(y - a, direction)));
                if(points.Count>2)
                {
                    subdivisions[(a,b)]=points;
                }
                for (var i = 1; i < points.Count; i++) Add(points[i-1], points[i]);
            }
            var graph = new Dictionary<Vector3Int, List<Vector3Int>>();
            foreach (var edge in counts)
            {
                if (edge.Value != 1) continue;
                Connect(edge.Key.Item1, edge.Key.Item2);
                Connect(edge.Key.Item2, edge.Key.Item1);
            }
            var used = new HashSet<(Vector3Int, Vector3Int)>();
            var patches = 0;
            foreach (var entry in graph)
            foreach (var first in entry.Value)
            {
                if (Used(entry.Key, first)) continue;
                var ordered = new List<Vector3Int> { entry.Key };
                var previous = entry.Key;
                var current = first;
                Mark(previous, current);
                while (current != entry.Key && ordered.Count <= graph.Count * 2)
                {
                    ordered.Add(current);
                    var found = false;
                    foreach (var next in graph[current])
                    {
                        if (Used(current, next)) continue;
                        previous = current;
                        current = next;
                        Mark(previous, current);
                        found = true;
                        break;
                    }
                    if (!found) break;
                }
                if (current != entry.Key || ordered.Count < 3) continue;
                var path = new List<Vector3Int>();
                ordered.Add(ordered[0]);
                foreach (var point in ordered)
                {
                    var repeated = path.IndexOf(point);
                    if (repeated >= 0)
                    {
                        var cycle = path.GetRange(repeated, path.Count - repeated);
                        if (cycle.Count >= 3) Patch(cycle);
                        path.RemoveRange(repeated, path.Count - repeated);
                    }
                    path.Add(point);
                }
            }
            var faces = new Dictionary<(int,int,int),(int A,int B,int C,int Balance)>();
            var queue = new Queue<(int A,int B,int C)>();
            for(var t=0;t<triangles.Count;t+=3)queue.Enqueue((triangles[t],triangles[t+1],triangles[t+2]));
            while(queue.Count>0)
            {
                var tri=queue.Dequeue();var ids=new[]{tri.A,tri.B,tri.C};var split=false;
                if(Vector3.Cross(vertices[tri.B]-vertices[tri.A],vertices[tri.C]-vertices[tri.A]).sqrMagnitude<1e-16f)continue;
                for(var edge=0;edge<3;edge++)
                {
                    var a=keys[ids[edge]];var b=keys[ids[(edge+1)%3]];var pair=Compare(a,b)<0?(a,b):(b,a);
                    if(!subdivisions.TryGetValue(pair,out var points))continue;
                    var forward=a==points[0];var opposite=ids[(edge+2)%3];
                    for(var i=1;i<points.Count;i++)
                        queue.Enqueue((representatives[points[forward?i-1:points.Count-i]],representatives[points[forward?i:points.Count-i-1]],opposite));
                    split=true;break;
                }
                if(split)continue;
                var aId=representatives[keys[tri.A]];var bId=representatives[keys[tri.B]];var cId=representatives[keys[tri.C]];
                if(aId==bId||aId==cId||bId==cId)continue;
                var parity=((aId>bId?1:0)+(aId>cId?1:0)+(bId>cId?1:0))%2==0?1:-1;
                var sorted=new[]{aId,bId,cId};System.Array.Sort(sorted);var face=(sorted[0],sorted[1],sorted[2]);
                if(faces.TryGetValue(face,out var previous)) faces[face]=(previous.A,previous.B,previous.C,previous.Balance+parity);
                else faces[face]=(aId,bId,cId,parity);
            }
            triangles.Clear();
            foreach(var face in faces)
            {
                if(face.Value.Balance==0)continue;
                var a=face.Key.Item1;var b=face.Key.Item2;var c=face.Key.Item3;
                triangles.Add(a);triangles.Add(face.Value.Balance>0?b:c);triangles.Add(face.Value.Balance>0?c:b);
            }
            for(var i=0;i<vertices.Count;i++)vertices[i]=vertices[representatives[keys[i]]];
            mesh.SetVertices(vertices);
            if (patches > 0 || subdivisions.Count > 0)
            {
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
            // Reconcile normals after geometric welding and seam triangulation.
            var normals = mesh.normals;
            var groups = new Dictionary<Vector3Int, List<int>>();
            for (var i=0;i<keys.Length;i++)
            {
                if (!groups.TryGetValue(keys[i],out var group)) groups[keys[i]]=group=new List<int>();
                group.Add(i);
            }
            var smooth = new Vector3[normals.Length];
            for (var i=0;i<normals.Length;i++)
            {
                var sum = Vector3.zero;
                foreach(var other in groups[keys[i]])
                    if(Vector3.Dot(normals[i],normals[other]) > 0.5f) sum += normals[other];
                smooth[i] = sum.sqrMagnitude > 1e-12f ? sum.normalized : normals[i];
            }
            mesh.normals = smooth;
            return patches;

            void Patch(List<Vector3Int> ordered)
            {
                var center = Vector3.zero;
                foreach (var point in ordered) center += vertices[representatives[point]];
                center /= ordered.Count;
                var area = Vector3.zero;
                for (var i = 0; i < ordered.Count; i++)
                    area += Vector3.Cross(vertices[representatives[ordered[i]]] - center,
                        vertices[representatives[ordered[(i + 1) % ordered.Count]]] - center);
                // Collinear loops are ordinary T junctions and require no extra surface.
                if (area.sqrMagnitude < 1e-12f) return;
                var outward = Vector3.zero;
                foreach (var point in ordered)
                    if (originalNormals.Length == vertices.Count) outward += originalNormals[representatives[point]];
                if (Vector3.Dot(area, outward) < 0f) { ordered.Reverse(); area = -area; }
                // Triangulate the contour itself. A centroid fan can lie outside a
                // concave seam and creates the visible spikes at stepped corners.
                var axis = Mathf.Abs(area.x) > Mathf.Abs(area.y)
                    ? (Mathf.Abs(area.x) > Mathf.Abs(area.z) ? 0 : 2)
                    : (Mathf.Abs(area.y) > Mathf.Abs(area.z) ? 1 : 2);
                var projected = new List<Vector2>();
                foreach (var point in ordered)
                {
                    var v = vertices[representatives[point]];
                    projected.Add(axis == 0 ? new Vector2(v.y, v.z) : axis == 1 ? new Vector2(v.z, v.x) : new Vector2(v.x, v.y));
                }
                var signedArea = 0f;
                for (var i = 0; i < projected.Count; i++) signedArea += Cross(projected[i], projected[(i+1)%projected.Count]);
                var sign = signedArea >= 0f ? 1f : -1f;
                var remaining = new List<int>();
                for (var i = 0; i < ordered.Count; i++) remaining.Add(i);
                var patchTriangles = new List<int>();
                while (remaining.Count > 3)
                {
                    var best = -1;
                    var bestCost = float.PositiveInfinity;
                    for (var slot = 0; slot < remaining.Count; slot++)
                    {
                        var a = remaining[(slot + remaining.Count - 1) % remaining.Count];
                        var b = remaining[slot];
                        var c = remaining[(slot + 1) % remaining.Count];
                        if (sign * Cross(projected[b]-projected[a], projected[c]-projected[a]) <= 1e-10f) continue;
                        var blocked = false;
                        foreach (var index in remaining)
                        {
                            if (index == a || index == b || index == c) continue;
                            var point = projected[index];
                            if (sign * Cross(projected[b]-projected[a],point-projected[a]) >= -1e-10f &&
                                sign * Cross(projected[c]-projected[b],point-projected[b]) >= -1e-10f &&
                                sign * Cross(projected[a]-projected[c],point-projected[c]) >= -1e-10f) { blocked=true; break; }
                        }
                        if (blocked) continue;
                        var cost = (vertices[representatives[ordered[a]]]-vertices[representatives[ordered[c]]]).sqrMagnitude;
                        if (cost < bestCost) { bestCost=cost; best=slot; }
                    }
                    if (best < 0) return; // Reject folded contours instead of making crossing triangles.
                    patchTriangles.Add(representatives[ordered[remaining[(best+remaining.Count-1)%remaining.Count]]]);
                    patchTriangles.Add(representatives[ordered[remaining[best]]]);
                    patchTriangles.Add(representatives[ordered[remaining[(best+1)%remaining.Count]]]);
                    remaining.RemoveAt(best);
                }
                foreach (var index in remaining) patchTriangles.Add(representatives[ordered[index]]);
                triangles.AddRange(patchTriangles);
                patches++;
            }

            bool Used(Vector3Int a, Vector3Int b) => used.Contains(Compare(a,b) < 0 ? (a,b) : (b,a));
            void Mark(Vector3Int a, Vector3Int b) => used.Add(Compare(a,b) < 0 ? (a,b) : (b,a));
            void Add(Vector3Int a, Vector3Int b)
            {
                if (a == b) return;
                if (Compare(a, b) > 0) (a, b) = (b, a);
                counts.TryGetValue((a, b), out var count);
                counts[(a, b)] = count + 1;
            }
            void Connect(Vector3Int a, Vector3Int b)
            {
                if (!graph.TryGetValue(a, out var list)) graph[a] = list = new List<Vector3Int>();
                list.Add(b);
            }
        }
        private static float Cross(Vector2 a, Vector2 b) => a.x*b.y-a.y*b.x;
        private static int Compare(Vector3Int a, Vector3Int b) =>
            a.x != b.x ? a.x.CompareTo(b.x) : a.y != b.y ? a.y.CompareTo(b.y) : a.z.CompareTo(b.z);
    }
}