using System.Collections.Generic;
using UnityEngine;

namespace PillarsAbove
{
    [DisallowMultipleComponent]
    public sealed class WaterGridGenerator : MonoBehaviour
    {
        internal const float InteractiveRippleDisplacement = 0.65f;
        internal const float InteractiveRippleNormalStrength = 1f;
        internal const float PillarWaterEdgeSink = 0.04f;
        private const int MaximumShoreSegmentCount = 128;

        [SerializeField] private Color waterColor = new Color(0.08f, 0.42f, 0.62f, 1f);
        [SerializeField] private Color hoverGridColor = new Color(1f, 1f, 1f, 0.34f);
        [SerializeField, Min(0.001f)] private float hoverGridLineWidth = 0.012f;
        [SerializeField, Min(0f)] private float hoverGridYOffset = 0.045f;
        [SerializeField, Min(0.05f)] private float hoverRevealRadius = 0.8f;
        [SerializeField, Min(0.01f)] private float hoverFadeWidth = 1.9f;
        [SerializeField, Min(1f)] private float hoverRaycastDistance = 1000f;
        [SerializeField, Range(0f,3f), Tooltip("Spectral sea energy, not a single crest height. Bounded to prevent terrain-like mounds.")] private float waveAmplitude = 2.4f;
        [SerializeField, Min(0.01f)] private float waveSpeed = 4.2f;
        [SerializeField, Min(0.1f)] private float primaryWaveLength = 38f;
        [SerializeField, Min(0.1f)] private float secondaryWaveLength = 19f;
        [SerializeField, Range(0f, 1f)] private float gerstnerSteepness = 0.48f;
        [SerializeField, Range(0f, 1f)] private float realtimeShadowStrength = 0.82f;

        private Vector3[] waterCollisionVertices, outerCollisionVertices;
        private readonly RaycastHit[] waterHeightHits = new RaycastHit[16];
        public float SampleRenderedSurfaceHeight(Vector2 xz, float time)
        {
            // Follow the actual rendered triangle interpolation, including sharp troughs.
            var count=Physics.RaycastNonAlloc(new Vector3(xz.x,GetWorldWaterLevel()+2000,xz.y),Vector3.down,waterHeightHits,4000,~0,QueryTriggerInteraction.Ignore);
            for(var i=0;i<count;i++)
            {
                var hit=waterHeightHits[i];
                var surface=hit.collider.GetComponent<GeneratedGridClickSurface>();
                if(surface==null || surface.IsPillarSurface || hit.triangleIndex<0) continue;
                var collider=hit.collider as MeshCollider;
                var vertices=collider.sharedMesh==waterMesh ? waterCollisionVertices : outerCollisionVertices;
                if(vertices==null) continue;
                var v=hit.triangleIndex/2*4;
                if(v+3>=vertices.Length) continue;
                var a=hit.collider.transform.TransformPoint(vertices[v]);
                var b=hit.collider.transform.TransformPoint(vertices[v+(hit.triangleIndex%2==0 ? 2 : 3)]);
                var c=hit.collider.transform.TransformPoint(vertices[v+(hit.triangleIndex%2==0 ? 1 : 2)]);
                var weights=hit.barycentricCoordinate;
                return SampleSurfaceHeight(new Vector2(a.x,a.z),time)*weights.x
                    +SampleSurfaceHeight(new Vector2(b.x,b.z),time)*weights.y
                    +SampleSurfaceHeight(new Vector2(c.x,c.z),time)*weights.z;
            }
            return SampleSurfaceHeight(xz,time);
        }
        public float SampleSurfaceHeight(Vector2 xz, float time)
        {
            float height=0;
            for(var mode=0;mode<16;mode++)
            {
                var r=MotionHash(new Vector2(mode+1,13.7f));
                var angle=.48f+(r-.5f)*2.4f;
                if(mode%5==4) angle+=1.35f;
                var direction=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                var bandJitter=(MotionHash(new Vector2(mode+23,7.9f))-.5f)*.65f;
                var k=2*Mathf.PI/(Mathf.Max(primaryWaveLength,8f)*3.684210526f*Mathf.Pow(.88f,mode+bandJitter));
                var magnitude=Mathf.Clamp(Mathf.Sqrt(-2*Mathf.Log(Mathf.Max(MotionHash(new Vector2(mode+41,5.3f)),.0001f)))*.65f,.35f,1.6f);
                var amplitude=.22f*Mathf.Pow(.88f,mode)*magnitude*Mathf.Clamp(waveAmplitude,0,3f);
                var phase=Vector2.Dot(xz,direction)*k-Mathf.Sqrt(9.81f*k)*time*(waveSpeed/4.2f)
                    +MotionHash(new Vector2(mode+7,3.1f))*2*Mathf.PI;
                height+=amplitude*Mathf.Sin(phase);
            }
            return GetWorldWaterLevel()+height;
        }
        private static float MotionHash(Vector2 p)
        {
            p=new Vector2(Mathf.Repeat(p.x*.1031f,1),Mathf.Repeat(p.y*.1030f,1));
            var dot=p.x*(p.y+33.33f)+p.y*(p.x+33.33f);
            p+=Vector2.one*dot;
            return Mathf.Repeat((p.x+p.y)*p.x,1);
        }
        public List<Quad> WaterQuads { get; private set; } = new List<Quad>();

        private PillarGridGenerator pillarGrid;
        private Mesh waterMesh;
        private Material waterMaterial;
        private Material hoverGridMaterial;
        private GameObject waterSurface;
        private GameObject hoverGridLines;
        private Mesh hoverGridMesh;
        private Mesh distantSeaMesh;
        private Mesh outerWaterMesh, waterRenderMesh, outerWaterRenderMesh, outerGridMesh;
        private GameObject waterSprayTrigger;
        private ShallowWaterSimulation shallowWaterSimulation;
        private readonly Vector4[] shoreSegments = new Vector4[MaximumShoreSegmentCount];
        private int cachedShoreSegmentCount;
        private Vector2 cachedShoreCenter;
        private float cachedShoreRadius = 1f;
        private float cachedShoreOuterRadius;
        private Vector4 cachedWaterUvMin;
        private Vector4 cachedWaterUvSize = new Vector4(1f, 1f, 0f, 0f);
        private bool materialBindingsDirty = true;
#if UNITY_EDITOR
        public int EditorTestFullMaterialRefreshCount { get; private set; }
        public void EditorTestResetMaterialRefreshCount() => EditorTestFullMaterialRefreshCount = 0;
#endif
        private float cachedDynamicWaterLevel = float.NaN;
        private RenderTexture cachedSimulationTexture;
        private Material boundPillarSurfaceMaterial;
        private Material boundPillarHighlightMaterial;

        public TownscaperGridData GenerateGlobalTownscaperGrid(
            int nodesPerRing,
            int levelCount,
            float yMin,
            float yMax,
            float dissolutionProbability,
            int randomSeed,
            int relaxationIterations,
            float relaxationStrength)
        {
            return TownscaperGridTopology.Generate(
                nodesPerRing,
                levelCount,
                yMin,
                yMax,
                dissolutionProbability,
                randomSeed,
                relaxationIterations,
                relaxationStrength);
        }

        public void GenerateFrom(PillarGridGenerator pillarGrid, List<Quad> waterQuads)
        {
            this.pillarGrid = pillarGrid;
            WaterQuads.Clear();
            WaterQuads.AddRange(waterQuads);
            if (waterSurface != null)
            {
                PillarGridGenerator.DestroyRuntimeObject(waterSurface);
            }
            if (hoverGridLines != null)
            {
                PillarGridGenerator.DestroyRuntimeObject(hoverGridLines);
            }
            if (waterSprayTrigger != null)
            {
                PillarGridGenerator.DestroyRuntimeObject(waterSprayTrigger);
            }
            PillarGridGenerator.DestroyRuntimeObject(waterMesh);
            PillarGridGenerator.DestroyRuntimeObject(hoverGridMesh);
            DestroySharedWaterMeshes();

            waterSurface = new GameObject("Planar Organic Water Quads", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider), typeof(GeneratedGridClickSurface));
            waterSurface.transform.SetParent(pillarGrid.GetGeneratedRoot(), false);
            waterMesh = pillarGrid.BuildWaterQuadMesh(WaterQuads, "Planar Townscaper Water Grid", true);
            outerWaterMesh = pillarGrid.BuildWaterQuadMesh(pillarGrid.Quads, "Shared Outer Water Collision", true);
            waterCollisionVertices=waterMesh.vertices;
            outerCollisionVertices=outerWaterMesh.vertices;
            waterRenderMesh = WeldWaterMesh(waterMesh);
            outerWaterRenderMesh = WeldWaterMesh(outerWaterMesh);
            ExpandWaveBounds(waterRenderMesh);
            ExpandWaveBounds(outerWaterRenderMesh);
            waterSurface.GetComponent<MeshFilter>().sharedMesh = waterRenderMesh;
            waterSurface.GetComponent<MeshCollider>().sharedMesh = waterMesh;
            waterSurface.GetComponent<GeneratedGridClickSurface>().Initialize(pillarGrid, false, pillarGrid.WaterOutputQuadOffset(0, 0));
            CacheWaterUvBounds();
            CacheWaterShoreSegments();
            materialBindingsDirty = true;
            if (waterMaterial == null)
            {
                waterMaterial = CreateWaterEffectsMaterial("Generated Organic Water Effects");
            }
            var waterRenderer = waterSurface.GetComponent<MeshRenderer>();
            waterRenderer.sharedMaterial = waterMaterial;
            waterRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            waterRenderer.receiveShadows = true;
            shallowWaterSimulation = waterSurface.AddComponent<ShallowWaterSimulation>();
            shallowWaterSimulation.ConfigureSurface(InteractiveRippleDisplacement,InteractiveRippleNormalStrength);
            ConfigureWaterSurfaceMaterial(waterMaterial);

            if (hoverGridMaterial == null)
            {
                hoverGridMaterial = PillarGridGenerator.CreateHighlightGridMaterial("Water Hover Glow Grid Lines", hoverGridColor, true);
            }
            ConfigureWaterHighlightMaterial();

            hoverGridLines = new GameObject("Water Hover Glow Grid Lines", typeof(MeshFilter), typeof(MeshRenderer));
            hoverGridLines.transform.SetParent(pillarGrid.GetGeneratedRoot(), false);
            hoverGridMesh = pillarGrid.BuildWaterGridLineMesh(
                WaterQuads,
                hoverGridLineWidth,
                hoverGridYOffset,
                "Water Hover Glow Grid Lines", true);
            outerGridMesh = pillarGrid.BuildWaterGridLineMesh(pillarGrid.Quads, hoverGridLineWidth,
                hoverGridYOffset, "Shared Outer Water Grid Lines", true);
            ExpandWaveBounds(hoverGridMesh);
            ExpandWaveBounds(outerGridMesh);
            pillarGrid.ValidateWaterGridLineCoverage(hoverGridMesh);
            hoverGridLines.GetComponent<MeshFilter>().sharedMesh = hoverGridMesh;
            var hoverGridRenderer = hoverGridLines.GetComponent<MeshRenderer>();
            hoverGridRenderer.sharedMaterial = hoverGridMaterial;
            hoverGridRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hoverGridRenderer.receiveShadows = false;
            var repeat = pillarGrid.WaterTileRepeat;
            var start = -repeat / 2;
            for (var z = start; z < start + repeat; z++)
            for (var x = start; x < start + repeat; x++)
            {
                if (x == 0 && z == 0) continue;
                var offset = pillarGrid.GetWaterTileOffset(x, z);
                var tile = new GameObject($"Water Tile {x},{z}", typeof(MeshFilter), typeof(MeshRenderer),
                    typeof(MeshCollider), typeof(GeneratedGridClickSurface));
                tile.transform.SetParent(waterSurface.transform, false);
                tile.transform.position += offset;
                tile.GetComponent<MeshFilter>().sharedMesh = outerWaterRenderMesh;
                tile.GetComponent<MeshCollider>().sharedMesh = outerWaterMesh;
                tile.GetComponent<GeneratedGridClickSurface>().Initialize(pillarGrid, false, pillarGrid.WaterOutputQuadOffset(x, z));
                var renderer = tile.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = waterMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;

                var lines = new GameObject($"Water Grid Tile {x},{z}", typeof(MeshFilter), typeof(MeshRenderer));
                lines.transform.SetParent(hoverGridLines.transform, false);
                lines.transform.position += offset;
                lines.GetComponent<MeshFilter>().sharedMesh = outerGridMesh;
                var lineRenderer = lines.GetComponent<MeshRenderer>();
                lineRenderer.sharedMaterial = hoverGridMaterial;
                lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lineRenderer.receiveShadows = false;
                var properties = new MaterialPropertyBlock();
                properties.SetVector("_GridWorldOffset", offset);
                lineRenderer.SetPropertyBlock(properties);
            }
            hoverGridLines.SetActive(false);

            CreateDistantSea(pillarGrid);
            // Contact foam is rendered on the coast; no offshore white spray particles.
        }

        private void CreateDistantSea(PillarGridGenerator owner)
        {
            PillarGridGenerator.DestroyRuntimeObject(distantSeaMesh);
            const int size = 64;
            var vertices = new Vector3[(size+1)*(size+1)];
            var triangles = new int[size*size*6];
            for (var z=0; z<=size; z++)
            for (var x=0; x<=size; x++)
                vertices[z*(size+1)+x] = new Vector3((x/(float)size-.5f)*18000, owner.WaterHeight-24f,
                    (z/(float)size-.5f)*18000);
            for (var z=0; z<size; z++)
            for (var x=0; x<size; x++)
            {
                var v=z*(size+1)+x; var t=(z*size+x)*6;
                triangles[t]=v; triangles[t+1]=v+size+1; triangles[t+2]=v+1;
                triangles[t+3]=v+1; triangles[t+4]=v+size+1; triangles[t+5]=v+size+2;
            }
            distantSeaMesh=new Mesh { name="Distant Sea Underlay" };
            distantSeaMesh.vertices=vertices; distantSeaMesh.triangles=triangles;
            distantSeaMesh.RecalculateNormals(); distantSeaMesh.RecalculateBounds(); ExpandWaveBounds(distantSeaMesh);
            var sea=new GameObject("Distant Sea", typeof(MeshFilter), typeof(MeshRenderer));
            sea.transform.SetParent(waterSurface.transform,false);
            sea.GetComponent<MeshFilter>().sharedMesh=distantSeaMesh;
            var renderer=sea.GetComponent<MeshRenderer>(); renderer.sharedMaterial=waterMaterial;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            var properties=new MaterialPropertyBlock();
            properties.SetFloat("_WaveAmplitude",0f);
            properties.SetFloat("_ShadowStrength",0f);
            renderer.SetPropertyBlock(properties);
        }

        private void ExpandWaveBounds(Mesh mesh)
        {
            // GPU displacement is invisible to Unity's CPU frustum culling.
            var bounds = mesh.bounds;
            bounds.Expand(new Vector3(0, 2f * (waveAmplitude * 1.84f + InteractiveRippleDisplacement * 4f), 0));
            mesh.bounds = bounds;
        }

        private static Mesh WeldWaterMesh(Mesh source)
        {
            var points = source.vertices;
            var indices = source.triangles;
            var unique = new Dictionary<Vector3, int>();
            var vertices = new List<Vector3>();
            var remap = new int[points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                if (!unique.TryGetValue(points[i], out var index))
                {
                    index = vertices.Count;
                    unique.Add(points[i], index);
                    vertices.Add(points[i]);
                }
                remap[i] = index;
            }
            for (var i = 0; i < indices.Length; i++) indices[i] = remap[indices[i]];
            var mesh = new Mesh { name = source.name + " Render", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void DestroySharedWaterMeshes()
        {
            PillarGridGenerator.DestroyRuntimeObject(distantSeaMesh);
            PillarGridGenerator.DestroyRuntimeObject(outerWaterMesh);
            PillarGridGenerator.DestroyRuntimeObject(waterRenderMesh);
            PillarGridGenerator.DestroyRuntimeObject(outerWaterRenderMesh);
            PillarGridGenerator.DestroyRuntimeObject(outerGridMesh);
        }

        private void Update()
        {
            RefreshSimulationTextureBindings();
        }

        public void RefreshHoverGridMaterial()
        {
            if (!materialBindingsDirty)
            {
                RefreshSimulationTextureBindings();
                return;
            }

            ConfigureWaterSurfaceMaterial(waterMaterial);
            ConfigureWaterHighlightMaterial();
            materialBindingsDirty = false;
#if UNITY_EDITOR
                EditorTestFullMaterialRefreshCount++;
#endif
            RefreshSimulationTextureBindings(true);
        }

        public void RefreshDynamicWaterBindings(Material pillarSurfaceMaterial, Material pillarHighlightMaterial, float waterLevel)
        {
            if (boundPillarSurfaceMaterial != pillarSurfaceMaterial || boundPillarHighlightMaterial != pillarHighlightMaterial)
            {
                boundPillarSurfaceMaterial = pillarSurfaceMaterial;
                boundPillarHighlightMaterial = pillarHighlightMaterial;
                materialBindingsDirty = true;
            }

            var waterLevelChanged = float.IsNaN(cachedDynamicWaterLevel) || Mathf.Abs(cachedDynamicWaterLevel - waterLevel) > 0.0001f;
            if (materialBindingsDirty || waterLevelChanged)
            {
                cachedDynamicWaterLevel = waterLevel;
                ConfigureWaterSurfaceMaterial(waterMaterial);
                ConfigureWaterHighlightMaterial();
                ConfigurePillarSurfaceWater(pillarSurfaceMaterial, waterLevel);
                ConfigurePillarHighlightClip(pillarHighlightMaterial, waterLevel);
                materialBindingsDirty = false;
#if UNITY_EDITOR
                EditorTestFullMaterialRefreshCount++;
#endif
                RefreshSimulationTextureBindings(true);
                return;
            }

            RefreshSimulationTextureBindings();
        }

        public void ConfigurePillarHighlightClip(Material material, float waterLevel)
        {
            if (material == null)
            {
                return;
            }

            ApplyWaveParameters(material);
            material.SetFloat("_WaterLevel", waterLevel);
            material.SetFloat("_ClipBelowDynamicWater", 1f);
            material.SetFloat("_WaterClipSoftness", 0.006f);
            material.SetFloat("_UseClipRipple", 1f);
            material.SetFloat("_AnchorBottomToDynamicWater", 1f);
            material.SetFloat("_DynamicWaterAnchorRange", 0.08f);
            material.SetFloat("_DynamicWaterAnchorOffset", hoverGridYOffset);
            material.SetFloat("_Displacement", InteractiveRippleDisplacement);
            material.SetFloat("_NormalStrength", InteractiveRippleNormalStrength);
            material.SetFloat("_ShadowStrength", realtimeShadowStrength);
            ApplyWaterUvBounds(material);
            if (shallowWaterSimulation != null && shallowWaterSimulation.CurrentSimulationTexture != null)
            {
                material.SetTexture("_SimulationTex", shallowWaterSimulation.CurrentSimulationTexture);
            }
        }

        public void ConfigurePillarSurfaceWater(Material material, float waterLevel)
        {
            if (material == null)
            {
                return;
            }

            ApplyWaveParameters(material);
            material.SetFloat("_DynamicWaterClip", 1f);
            material.SetFloat("_WaterLevel", waterLevel);
            material.SetFloat("_WaterEdgeSink", PillarWaterEdgeSink);
            material.SetFloat("_Displacement", InteractiveRippleDisplacement);
            material.SetFloat("_NormalStrength", InteractiveRippleNormalStrength);
            ApplyWaterUvBounds(material);
            if (shallowWaterSimulation != null && shallowWaterSimulation.CurrentSimulationTexture != null)
            {
                material.SetTexture("_SimulationTex", shallowWaterSimulation.CurrentSimulationTexture);
            }
        }

        public bool TryRaycast(Ray ray, out RaycastHit hit)
        {
            hit = default(RaycastHit);
            if (waterSurface == null)
            {
                return false;
            }

            var collider = waterSurface.GetComponent<MeshCollider>();
            return collider != null && collider.Raycast(ray, out hit, hoverRaycastDistance);
        }

        public void ShowGlobalHoverGrid(Color? color = null)
        {
            if (hoverGridLines == null || hoverGridMaterial == null)
            {
                return;
            }

            hoverGridMaterial.SetColor("_Color", color ?? hoverGridColor);
            hoverGridMaterial.SetColor("_EmissionColor", (color ?? hoverGridColor) * 1.15f);
            PillarGridGenerator.SetHighlightMaterial(hoverGridMaterial, Vector3.zero, 10000f, 1000f, 1f);
            hoverGridLines.SetActive(true);
        }

        public void ShowHoverGrid(Vector3 center)
        {
            if (pillarGrid == null || waterSurface == null || hoverGridLines == null || hoverGridMaterial == null)
            {
                return;
            }

            hoverGridMaterial.SetColor("_Color", hoverGridColor);
            hoverGridMaterial.SetColor("_EmissionColor", hoverGridColor * 1.15f);
            if (materialBindingsDirty)
            {
                ConfigureWaterHighlightMaterial();
            }
            RefreshSimulationTextureBindings();
            PillarGridGenerator.SetHighlightMaterial(
                hoverGridMaterial,
                center,
                hoverRevealRadius,
                hoverFadeWidth,
                1f);
            hoverGridLines.SetActive(true);
        }

        public void HideHoverGrid()
        {
            if (hoverGridLines != null)
            {
                hoverGridLines.SetActive(false);
            }
        }

        private Material CreateWaterEffectsMaterial(string materialName)
        {
            var shader = Shader.Find("PillarsAbove/OceanFoam") ?? Shader.Find("PillarsAbove/ShallowWaterSurface") ?? Shader.Find("Standard");
            var opaqueWaterColor = waterColor;
            opaqueWaterColor.a = 1f;
            var material = new Material(shader) { name = materialName, color = opaqueWaterColor };
            material.SetColor("_Color", opaqueWaterColor);
            material.SetColor("_BaseColor", opaqueWaterColor);

            if (shader != null && shader.name == "PillarsAbove/OceanFoam")
            {
                material.SetColor("_ShallowColor", new Color(0.16f, 0.38f, 0.43f, 1f));
                material.SetColor("_MidColor", new Color(0.09f, 0.28f, 0.36f, 1f));
                material.SetColor("_DeepColor", new Color(0.055f, 0.205f, 0.29f, 1f));
                material.SetColor("_HorizonColor", new Color(0.42f, 0.58f, 0.64f, 1f));
                material.SetColor("_DiffuseTint", new Color(0.14f, 0.22f, 0.25f, 1f));
                material.SetColor("_ShoreRippleColor", new Color(0.54f, 0.68f, 0.70f, 1f));
                material.SetColor("_FoamColor", new Color(0.76f, 0.83f, 0.82f, 1f));
                material.SetFloat("_Alpha", 1f);
                material.SetFloat("_WaveAmplitude", waveAmplitude);
                material.SetFloat("_WaveSpeed", waveSpeed);
                material.SetFloat("_PrimaryWaveLength", primaryWaveLength);
                material.SetFloat("_SecondaryWaveLength", secondaryWaveLength);
                material.SetFloat("_GerstnerSteepness", gerstnerSteepness);
                material.SetFloat("_MicroRippleStrength", 0f);
                material.SetFloat("_ShoreFoamDistance", 1.1f);
                material.SetFloat("_ShoreFoamStrength", 0.95f);
                material.SetFloat("_CrestFoamThreshold", 0.64f);
                material.SetFloat("_CrestFoamWidth", 0.24f);
                material.SetFloat("_CrestFoamStrength", 0f);
                material.SetFloat("_FoamScale", 0.28f);
                material.SetFloat("_FoamDrift", 0.5f);
                ApplyWaterReflectionAndRingParameters(material);
                material.SetFloat("_Smoothness", 96f);
                material.SetFloat("_SunGlitterStrength", 0f);
                material.SetFloat("_ReflectionStrength", 0f);
                material.SetFloat("_DiffuseStrength", 0.34f);
                material.SetFloat("_FresnelPower", 3.2f);
                material.SetFloat("_DepthColorRange", 65f);
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 20;
            }

            return material;
        }

        private void ConfigureWaterSurfaceMaterial(Material material)
        {
            if (material == null) return;
            ApplyWaveParameters(material);
            ApplyWaterReflectionAndRingParameters(material);
            ApplyWaterShoreSegments(material);
            material.SetFloat("_Displacement", InteractiveRippleDisplacement);
            material.SetFloat("_NormalStrength", InteractiveRippleNormalStrength);
            material.SetFloat("_ShadowStrength", realtimeShadowStrength);
            ApplyWaterUvBounds(material);
            if (shallowWaterSimulation != null && shallowWaterSimulation.CurrentSimulationTexture != null)
            {
                material.SetTexture("_SimulationTex", shallowWaterSimulation.CurrentSimulationTexture);
            }
        }

        private static void ApplyWaterReflectionAndRingParameters(Material material)
        {
            material.SetColor("_CloudReflectionColor", new Color(0.78f, 0.89f, 0.91f, 1f));
            material.SetFloat("_CloudReflectionStrength", 0f);
            material.SetFloat("_CloudReflectionScale", 0.0065f);
            material.SetFloat("_CloudReflectionDrift", 0.16f);
            material.SetFloat("_ShoreRingDistance", 5.5f);
            material.SetFloat("_ShoreRingStrength", 0.20f);
            material.SetFloat("_ShoreRingCount", 1.35f);
            material.SetFloat("_ShoreRingSpread", 0.88f);
        }

        private void ApplyWaterShoreSegments(Material material)
        {
            if (material == null || pillarGrid == null)
            {
                return;
            }

            material.SetFloat("_ShoreSegmentCount", cachedShoreSegmentCount);
            material.SetVector("_ShoreCenterRadius", new Vector4(cachedShoreCenter.x, cachedShoreCenter.y, cachedShoreRadius, cachedShoreOuterRadius));
            if (cachedShoreSegmentCount > 0)
            {
                material.SetVectorArray("_ShoreSegments", shoreSegments);
            }
        }

        public void SetAtmosphereCoast(Texture2D distanceField, Bounds bounds)
        {
            if (waterMaterial == null) return;
            waterMaterial.SetTexture("_CoastDistanceField", distanceField);
            waterMaterial.SetVector("_CoastFieldMinSize", new Vector4(bounds.min.x, bounds.min.z, bounds.size.x, bounds.size.z));
            Shader.SetGlobalVector("_SeaIslandBounds", new Vector4(bounds.center.x, bounds.center.z, Mathf.Max(bounds.extents.x,bounds.extents.z)+650f, pillarGrid.WaterHeight));
            waterMaterial.SetFloat("_HasCoastDistanceField", distanceField != null ? 1f : 0f);
        }

        private void ConfigureWaterHighlightMaterial()
        {
            if (hoverGridMaterial == null) return;
            ConfigureWaterLineMaterial(hoverGridMaterial);
        }

        private void ConfigureWaterLineMaterial(Material material)
        {
            if (material == null) return;
            Shader.SetGlobalFloat("_PlacementGridCellWidth", pillarGrid.CellWorldWidth);
            ApplyWaveParameters(material);
            material.SetFloat("_WaterMode", 1f);
            material.SetFloat("_WaterLevel", GetWorldWaterLevel());
            material.SetFloat("_ClipBelowDynamicWater", 0f);
            material.SetFloat("_UseClipRipple", 0f);
            material.SetFloat("_AnchorBottomToDynamicWater", 0f);
            material.SetFloat("_Displacement", InteractiveRippleDisplacement);
            material.SetFloat("_NormalStrength", InteractiveRippleNormalStrength);
            material.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            ApplyWaterUvBounds(material);
            if (shallowWaterSimulation != null && shallowWaterSimulation.CurrentSimulationTexture != null)
            {
                material.SetTexture("_SimulationTex", shallowWaterSimulation.CurrentSimulationTexture);
            }
        }

        private void ApplyWaveParameters(Material material)
        {
            material.SetFloat("_WaveAmplitude", waveAmplitude);
            material.SetFloat("_WaveSpeed", waveSpeed);
            material.SetFloat("_PrimaryWaveLength", primaryWaveLength);
            material.SetFloat("_SecondaryWaveLength", secondaryWaveLength);
            material.SetFloat("_GerstnerSteepness", gerstnerSteepness);
        }

        private float GetWorldWaterLevel()
        {
            return pillarGrid != null
                ? pillarGrid.transform.TransformPoint(new Vector3(0f, pillarGrid.WaterHeight, 0f)).y
                : 0f;
        }

        private void ApplyWaterUvBounds(Material material)
        {
            if (material == null)
            {
                return;
            }

            material.SetVector("_WaterUvMin", cachedWaterUvMin);
            material.SetVector("_WaterUvSize", cachedWaterUvSize);
        }

        private void CacheWaterUvBounds()
        {
            cachedWaterUvMin = Vector4.zero;
            cachedWaterUvSize = new Vector4(1f, 1f, 0f, 0f);
            if (waterSurface == null || waterMesh == null)
            {
                return;
            }

            var bounds = waterMesh.bounds;
            var minX = float.PositiveInfinity;
            var maxX = float.NegativeInfinity;
            var minZ = float.PositiveInfinity;
            var maxZ = float.NegativeInfinity;
            for (var corner = 0; corner < 4; corner++)
            {
                var x = (corner & 1) == 0 ? bounds.min.x : bounds.max.x;
                var z = (corner & 2) == 0 ? bounds.min.z : bounds.max.z;
                var world = waterSurface.transform.TransformPoint(new Vector3(x, bounds.center.y, z));
                minX = Mathf.Min(minX, world.x);
                maxX = Mathf.Max(maxX, world.x);
                minZ = Mathf.Min(minZ, world.z);
                maxZ = Mathf.Max(maxZ, world.z);
            }

            cachedWaterUvMin = new Vector4(minX, minZ, 0f, 0f);
            cachedWaterUvSize = new Vector4(Mathf.Max(0.001f, maxX - minX), Mathf.Max(0.001f, maxZ - minZ), 0f, 0f);
        }

        private void CacheWaterShoreSegments()
        {
            cachedShoreCenter = Vector2.zero;
            cachedShoreRadius = 1f;
            cachedShoreSegmentCount = pillarGrid != null
                ? pillarGrid.FillWaterShoreSegments(shoreSegments, out cachedShoreCenter, out cachedShoreRadius)
                : 0;

            var maxDistanceSquared = 0f;
            for (var index = 0; index < cachedShoreSegmentCount; index++)
            {
                var segment = shoreSegments[index];
                var a = new Vector2(segment.x, segment.y) - cachedShoreCenter;
                var b = new Vector2(segment.z, segment.w) - cachedShoreCenter;
                maxDistanceSquared = Mathf.Max(maxDistanceSquared, Mathf.Max(a.sqrMagnitude, b.sqrMagnitude));
            }
            cachedShoreOuterRadius = Mathf.Sqrt(maxDistanceSquared);
        }

        private void RefreshSimulationTextureBindings(bool force = false)
        {
            var texture = shallowWaterSimulation != null ? shallowWaterSimulation.CurrentSimulationTexture : null;
            if (!force && texture == cachedSimulationTexture)
            {
                return;
            }

            cachedSimulationTexture = texture;
            ApplySimulationTexture(waterMaterial, texture);
            ApplySimulationTexture(hoverGridMaterial, texture);
            ApplySimulationTexture(boundPillarSurfaceMaterial, texture);
            ApplySimulationTexture(boundPillarHighlightMaterial, texture);
        }

        private static void ApplySimulationTexture(Material material, Texture texture)
        {
            if (material != null && texture != null)
            {
                material.SetTexture("_SimulationTex", texture);
            }
        }

        private void CreateSprayTrigger(PillarGridGenerator pillarGrid)
        {
            if (waterMesh == null) return;

            waterSprayTrigger = new GameObject("Water Contact Spray Trigger", typeof(BoxCollider), typeof(Rigidbody), typeof(ProceduralWaveSpraySystem));
            waterSprayTrigger.transform.SetParent(pillarGrid.GetGeneratedRoot(), false);
            var box = waterSprayTrigger.GetComponent<BoxCollider>();
            var bounds = waterMesh.bounds;
            box.center = new Vector3(bounds.center.x, bounds.center.y, bounds.center.z);
            box.size = new Vector3(Mathf.Max(0.1f, bounds.size.x), Mathf.Max(1.2f, waveAmplitude * 8f), Mathf.Max(0.1f, bounds.size.z));
            box.isTrigger = true;

            var body = waterSprayTrigger.GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            var spray = waterSprayTrigger.GetComponent<ProceduralWaveSpraySystem>();
            spray.ConfigureWaveSource(
                waterSurface.GetComponent<MeshFilter>(),
                waterSurface.transform,
                pillarGrid.WaterHeight,
                Mathf.Max(0.05f, waveAmplitude),
                primaryWaveLength,
                waveSpeed,
                4);
        }

        private void OnDestroy()
        {
            if (waterSprayTrigger != null)
            {
                PillarGridGenerator.DestroyRuntimeObject(waterSprayTrigger);
            }
            PillarGridGenerator.DestroyRuntimeObject(waterMesh);
            PillarGridGenerator.DestroyRuntimeObject(hoverGridMesh);
            DestroySharedWaterMeshes();
            PillarGridGenerator.DestroyRuntimeObject(waterMaterial);
            PillarGridGenerator.DestroyRuntimeObject(hoverGridMaterial);
        }
    }
}
