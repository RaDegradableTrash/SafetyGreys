using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PillarsAbove.BuildingTiles
{
    /// <summary>
    /// Renders the BuildingTilesV2 prefab set in-game so the imported tiles are actually exercised at
    /// runtime. In SampleScene it spawns a BuildingWfcGenerator driven by the V2 catalog, solving a
    /// small WFC grid of V2 tiles with seam stitching. This is a preview of the tile pipeline
    /// (deformed octants on the pillar/placed cells arrive in later phases). Delete this file to
    /// disable the preview.
    /// </summary>
    internal static class BuildingTileV2PreviewBootstrap
    {
        private const float PreviewCellSize = 3f;
        private const int PreviewSeed = 1701;
        private const string PreviewName = "V2 Tile WFC Preview";
        private const string FlatTileShaderName = "PillarsAbove/BuildingTileFlat";
        private static readonly bool EnableRuntimePreview = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!EnableRuntimePreview)
            {
                RemoveExistingPreview();
                return;
            }

            if (!string.Equals(SceneManager.GetActiveScene().name, "SampleScene", System.StringComparison.Ordinal))
            {
                return;
            }

            var catalog = Resources.Load<BuildingTileCatalog>("BuildingTileCatalogV2");
            if (catalog == null || catalog.Prefabs.Count == 0)
            {
                return;
            }

            // Don't duplicate if the scene already has a generator (or a previous preview leaked).
            if (Object.FindAnyObjectByType<BuildingWfcGenerator>() != null)
            {
                return;
            }

            var host = new GameObject(PreviewName);
            // Offset from the pillar/water so the preview reads as its own block of tiles.
            host.transform.position = new Vector3(0f, 0f, 26f);
            var generator = host.AddComponent<BuildingWfcGenerator>();
            generator.Configure(catalog, new Vector3Int(4, 2, 4), PreviewCellSize, PreviewSeed, true);
            generator.Generate();

            ConfigurePreviewLighting();
            ApplyFlatTileMaterial(host);
        }

        private static void RemoveExistingPreview()
        {
            var existing = GameObject.Find(PreviewName);
            if (existing == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(existing);
            }
            else
            {
                Object.DestroyImmediate(existing);
            }
        }

        // Strong single key light + a modest cool ambient for a flat, vibrant, high-contrast read
        // (Chants of Sennaar / Bad North direction). These override the scene light at play time so
        // the preview is consistent regardless of the scene's authored lighting.
        private static void ConfigurePreviewLighting()
        {
            var sun = Object.FindAnyObjectByType<Light>();
            if (sun == null)
            {
                var sunObject = new GameObject("Preview Sun");
                sun = sunObject.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            }

            sun.intensity = 1.5f;
            sun.color = new Color(1f, 0.95f, 0.86f, 1f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.9f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.25f;
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.40f, 0.38f, 0.34f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.25f, 0.23f, 1f);
            RenderSettings.ambientIntensity = 0.6f;
        }

        // Swap the imported FBX materials on every spawned tile for the stylized flat shader so
        // block faces shade as crisp facets with strong shadows and a subtle rim.
        private static void ApplyFlatTileMaterial(GameObject root)
        {
            var material = CreateFlatTileMaterial();
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var slotCount = renderer.sharedMaterials == null ? 1 : Mathf.Max(1, renderer.sharedMaterials.Length);
                var materials = new Material[slotCount];
                for (var i = 0; i < materials.Length; i++)
                {
                    materials[i] = material;
                }
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }
        }

        private static Material CreateFlatTileMaterial()
        {
            var shader = Shader.Find(FlatTileShaderName);
            var material = new Material(shader != null ? shader : Shader.Find("Standard"));
            material.name = "Runtime V2 Flat Tile";
            var color = new Color(0.86f, 0.82f, 0.72f, 1f);
            material.color = color;
            if (material.shader != null && material.shader.name == FlatTileShaderName)
            {
                material.SetColor("_Color", color);
                material.SetColor("_ShadowTint", new Color(0.46f, 0.46f, 0.52f, 1f));
                material.SetColor("_LightTint", new Color(1.10f, 1.04f, 0.92f, 1f));
                material.SetFloat("_AmbientBoost", 0.5f);
                material.SetFloat("_Bands", 3f);
                material.SetColor("_RimColor", new Color(0.18f, 0.20f, 0.26f, 1f));
                material.SetFloat("_RimPower", 3f);
                material.SetFloat("_RimStrength", 0.3f);
                material.SetFloat("_Cull", (float)CullMode.Off);
            }
            return material;
        }
    }
}
