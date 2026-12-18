using UnityEngine;
using UnityEngine.Rendering;

namespace PillarsAbove
{
    [DisallowMultipleComponent]
    public sealed class IslandMistVolume : MonoBehaviour
    {
        private const int Resolution = 256;
        private GameObject surface;
        private Mesh mesh;
        private Material material;
        private Texture2D coastField;
        private Color lastColor;
        public Bounds WorldBounds { get; private set; }
        public float BandWidth { get; private set; }
        public float MaximumOpacity => 0f;
        public bool HasCoastField => coastField != null && surface != null;
        public Texture2D CoastDistanceTexture => coastField;

        public void Generate(PillarGridGenerator owner)
        {
            Clear();
            if (owner.PillarQuads.Count == 0) return;
            BandWidth = owner.CellWorldWidth * 8f;
            var bounds = new Bounds(owner.MapWaterVertex(owner.Vertices[owner.PillarQuads[0].A]), Vector3.zero);
            foreach (var quad in owner.PillarQuads)
            for (var corner = 0; corner < 4; corner++)
                bounds.Encapsulate(owner.MapWaterVertex(owner.Vertices[quad.GetVertex(corner)]));
            bounds.Expand(new Vector3(BandWidth * 2.2f, 0, BandWidth * 2.2f));
            bounds.center = new Vector3(bounds.center.x, owner.WaterHeight + owner.CellWorldWidth * 4.5f, bounds.center.z);
            bounds.size = new Vector3(bounds.size.x, owner.CellWorldWidth * 9f, bounds.size.z);
            WorldBounds = bounds;

            var mask = RasterizeLand(owner, bounds);
            var toLand = DistanceTo(mask, true, bounds.size.x / Resolution, bounds.size.z / Resolution);
            var toWater = DistanceTo(mask, false, bounds.size.x / Resolution, bounds.size.z / Resolution);
            for (var i = 0; i < mask.Length; i++) toLand[i] = mask[i] ? -toWater[i] : toLand[i];
            coastField = new Texture2D(Resolution, Resolution, TextureFormat.RFloat, false, true)
            { name = "Island Mist Coast Distance", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            coastField.SetPixelData(toLand, 0);
            coastField.Apply(false, false);

            var shader = Shader.Find("PillarsAbove/IslandMistVolume");
            if (shader == null) throw new System.InvalidOperationException("Island mist shader is missing.");
            material = new Material(shader) { name = "World Anchored Shore Mist" };
            material.SetTexture("_CoastField", coastField);
            material.SetVector("_BoundsMin", bounds.min);
            material.SetVector("_BoundsMax", bounds.max);
            material.SetFloat("_BandWidth", BandWidth);
            material.SetFloat("_Clearance", owner.CellWorldWidth * 1.3f);
            material.SetFloat("_MaxOpacity", MaximumOpacity);
            lastColor = RenderSettings.fogColor;
            material.SetColor("_MistColor", LitMistColor(lastColor));

            surface = new GameObject("Local Island Shore Mist", typeof(MeshFilter), typeof(MeshRenderer));
            surface.transform.SetParent(owner.GetGeneratedRoot(), false);
            mesh = BuildBox(surface.transform, bounds);
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            // Keep the coast field for water depth; cloud volumes belong offshore.
            renderer.enabled = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public float ShoreDistance(Vector3 worldPosition)
        {
            if (coastField == null) return float.PositiveInfinity;
            return coastField.GetPixelBilinear((worldPosition.x - WorldBounds.min.x) / WorldBounds.size.x,
                (worldPosition.z - WorldBounds.min.z) / WorldBounds.size.z).r;
        }

        private void LateUpdate()
        {
            if (material == null || lastColor == RenderSettings.fogColor) return;
            lastColor = RenderSettings.fogColor;
            material.SetColor("_MistColor", LitMistColor(lastColor));
        }

        private static Color LitMistColor(Color atmosphere) =>
            Color.Lerp(atmosphere, Color.white, Mathf.InverseLerp(.08f, .48f, atmosphere.grayscale) * .5f);

        private static bool[] RasterizeLand(PillarGridGenerator owner, Bounds bounds)
        {
            var mask = new bool[Resolution * Resolution];
            var points = new Vector2[4];
            foreach (var quad in owner.PillarQuads)
            {
                var min = new Vector2(float.MaxValue, float.MaxValue);
                var max = new Vector2(float.MinValue, float.MinValue);
                for (var i = 0; i < 4; i++)
                {
                    var world = owner.MapWaterVertex(owner.Vertices[quad.GetVertex(i)]);
                    points[i] = new Vector2((world.x - bounds.min.x) / bounds.size.x * Resolution,
                        (world.z - bounds.min.z) / bounds.size.z * Resolution);
                    min = Vector2.Min(min, points[i]); max = Vector2.Max(max, points[i]);
                }
                for (var z = Mathf.Max(0, Mathf.FloorToInt(min.y)); z <= Mathf.Min(Resolution - 1, Mathf.CeilToInt(max.y)); z++)
                for (var x = Mathf.Max(0, Mathf.FloorToInt(min.x)); x <= Mathf.Min(Resolution - 1, Mathf.CeilToInt(max.x)); x++)
                {
                    var p = new Vector2(x + .5f, z + .5f);
                    var positive = false; var negative = false;
                    for (var i = 0; i < 4; i++)
                    {
                        var a = points[(i + 1) % 4] - points[i];
                        var b = p - points[i];
                        var cross = a.x * b.y - a.y * b.x;
                        positive |= cross > .00001f; negative |= cross < -.00001f;
                    }
                    if (!(positive && negative)) mask[z * Resolution + x] = true;
                }
            }
            return mask;
        }

        private static float[] DistanceTo(bool[] land, bool targetLand, float dx, float dz)
        {
            var values = new float[land.Length];
            for (var i = 0; i < values.Length; i++) values[i] = land[i] == targetLand ? 0 : 100000f;
            var diagonal = Mathf.Sqrt(dx * dx + dz * dz);
            for (var z = 0; z < Resolution; z++)
            for (var x = 0; x < Resolution; x++)
            {
                var i = z * Resolution + x;
                if (x > 0) values[i] = Mathf.Min(values[i], values[i - 1] + dx);
                if (z == 0) continue;
                values[i] = Mathf.Min(values[i], values[i - Resolution] + dz);
                if (x > 0) values[i] = Mathf.Min(values[i], values[i - Resolution - 1] + diagonal);
                if (x + 1 < Resolution) values[i] = Mathf.Min(values[i], values[i - Resolution + 1] + diagonal);
            }
            for (var z = Resolution - 1; z >= 0; z--)
            for (var x = Resolution - 1; x >= 0; x--)
            {
                var i = z * Resolution + x;
                if (x + 1 < Resolution) values[i] = Mathf.Min(values[i], values[i + 1] + dx);
                if (z + 1 == Resolution) continue;
                values[i] = Mathf.Min(values[i], values[i + Resolution] + dz);
                if (x > 0) values[i] = Mathf.Min(values[i], values[i + Resolution - 1] + diagonal);
                if (x + 1 < Resolution) values[i] = Mathf.Min(values[i], values[i + Resolution + 1] + diagonal);
            }
            return values;
        }

        private static Mesh BuildBox(Transform root, Bounds bounds)
        {
            var a = bounds.min; var b = bounds.max;
            var vertices = new[]
            {
                new Vector3(a.x,a.y,a.z), new Vector3(b.x,a.y,a.z), new Vector3(b.x,b.y,a.z), new Vector3(a.x,b.y,a.z),
                new Vector3(a.x,a.y,b.z), new Vector3(b.x,a.y,b.z), new Vector3(b.x,b.y,b.z), new Vector3(a.x,b.y,b.z)
            };
            for (var i = 0; i < vertices.Length; i++) vertices[i] = root.InverseTransformPoint(vertices[i]);
            var result = new Mesh { name = "Bounded Shore Mist Box" };
            result.vertices = vertices;
            result.triangles = new[] { 0,2,1,0,3,2,4,5,6,4,6,7,0,4,7,0,7,3,1,2,6,1,6,5,0,1,5,0,5,4,3,7,6,3,6,2 };
            result.RecalculateBounds();
            return result;
        }

        private void Clear()
        {
            if (surface != null) surface.SetActive(false);
            PillarGridGenerator.DestroyRuntimeObject(surface);
            PillarGridGenerator.DestroyRuntimeObject(mesh);
            PillarGridGenerator.DestroyRuntimeObject(material);
            PillarGridGenerator.DestroyRuntimeObject(coastField);
            surface = null; mesh = null; material = null; coastField = null;
        }
        private void OnDestroy() => Clear();
    }
}
