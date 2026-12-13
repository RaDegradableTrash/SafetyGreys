using System;
using UnityEngine;

namespace PillarsAbove
{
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

        private void IndexIslandColumns()
        {
            if (!island.Terraces)
            {
                pillarColumnTops = null;
                return;
            }

            var settings = island.Normalized();
            pillarColumnTops = new int[PillarQuads.Count];
            var waterBand = GetWaterAdjacentBandIndex();
            for (var index = 0; index < PillarQuads.Count; index++)
            {
                var offset = ParameterDeltaFromPillarCenter(PillarQuads[index].Centroid) / pillarRadius;
                var height = waterHeight + SampleIslandElevation(offset, randomSeed, settings);
                var fraction = Mathf.InverseLerp(PillarBottomHeight, PillarTopHeight, height);
                pillarColumnTops[index] = Mathf.Clamp(
                    Mathf.CeilToInt(fraction * pillarVerticalBands), waterBand + 2, pillarVerticalBands);
            }
        }

        private static float SampleIslandElevation(Vector2 offset, int seed, IslandGenerationSettings settings)
        {
            // Coherent distortion breaks radial symmetry without disconnected spikes.
            offset += new Vector2(
                Mathf.PerlinNoise(seed * 0.013f + 31f, offset.y * 1.1f + 47f) - 0.5f,
                Mathf.PerlinNoise(offset.x * 1.1f + 83f, seed * 0.017f + 59f) - 0.5f) * 0.3f;
            var interior = 1f - Mathf.Clamp01(offset.magnitude);
            var falloff = Mathf.Pow(Mathf.Clamp01(interior / 0.72f), settings.Slope);
            var phaseX = StableSignedNoise(seed, 67) * 180f + 200f;
            var phaseY = StableSignedNoise(seed, 149) * 180f + 200f;
            var hills = Mathf.PerlinNoise(phaseX + offset.x * 1.6f, phaseY + offset.y * 1.6f);
            var ridges = Mathf.PerlinNoise(phaseX + offset.x * 4.8f, phaseY + offset.y * 4.8f);
            var noise = (hills - 0.5f) * 0.85f + (ridges - 0.5f) * 0.35f;
            return 1.1f + settings.Relief * Mathf.Clamp01(falloff + noise * settings.Roughness * Mathf.Sqrt(interior));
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
            const int radiusInSamples = 13;
            var step = pillarWorldRadius / radiusInSamples;

            Gizmos.color = new Color(0.15f, 0.39f, 0.49f, 0.34f);
            Gizmos.DrawCube(new Vector3(0f, waterHeight - 0.07f, 0f),
                new Vector3(pillarWorldRadius * 4f, 0.1f, pillarWorldRadius * 4f));
            for (var x = -radiusInSamples; x <= radiusInSamples; x++)
            for (var z = -radiusInSamples; z <= radiusInSamples; z++)
            {
                var offset = new Vector2(x, z) / radiusInSamples;
                if (offset.sqrMagnitude > 1f) continue;
                var height = Mathf.Ceil(SampleIslandElevation(offset, randomSeed, settings));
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