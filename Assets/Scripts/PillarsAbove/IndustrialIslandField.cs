using System.Collections.Generic;
using UnityEngine;

namespace PillarsAbove
{
    // A seeded network of angular foundation slabs. Coast and elevation use the
    // same patches, so terraces, channels and detached districts stay coherent.
    internal sealed class IndustrialIslandField
    {
        private readonly struct Slab
        {
            public readonly Vector2 Center, HalfSize;
            public readonly float Peak;
            public Slab(Vector2 center, Vector2 halfSize, float peak)
            { Center = center; HalfSize = halfSize; Peak = peak; }
        }

        private readonly List<Slab> slabs = new List<Slab>();
        private readonly List<Slab> cuts = new List<Slab>();
        private readonly float cosine, sine;
        private readonly Vector2 phase;

        public IndustrialIslandField(int seed)
        {
            var random = new System.Random(seed);
            float Range(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());
            var angle = Range(-Mathf.PI, Mathf.PI);
            cosine = Mathf.Cos(angle); sine = Mathf.Sin(angle);
            phase = new Vector2(Range(20, 180), Range(20, 180));

            void Add(Vector2 center, Vector2 size, float peak)
            {
                center += new Vector2(Range(-.035f, .035f), Range(-.035f, .035f));
                size = Vector2.Scale(size, new Vector2(Range(.90f, 1.10f), Range(.90f, 1.10f)));
                slabs.Add(new Slab(center, size, peak));
            }

            // An offset backbone and intersecting wings, rather than concentric towers.
            Add(new Vector2(-.05f, 0), new Vector2(.55f, .22f), .78f);
            Add(new Vector2(-.43f, .17f), new Vector2(.24f, .33f), Range(.59f, .69f));
            Add(new Vector2(.34f, -.17f), new Vector2(.30f, .28f), Range(.50f, .64f));
            Add(new Vector2(.02f, .35f), new Vector2(.24f, .22f), Range(.45f, .55f));
            Add(new Vector2(-.22f, -.33f), new Vector2(.23f, .27f), Range(.36f, .50f));
            cuts.Add(new Slab(new Vector2(.43f, .10f), new Vector2(.29f, .065f), 0));
            cuts.Add(new Slab(new Vector2(-.20f, .12f), new Vector2(.075f, .085f), 0));

            var districts = random.Next(3, 6);
            var startAngle = Range(-.20f, .20f);
            for (var i = 0; i < districts; i++)
            {
                var theta = startAngle + i * Mathf.PI * 2f / districts + Range(-.08f, .08f);
                var center = new Vector2(Mathf.Cos(theta), Mathf.Sin(theta)) * Range(1.23f, 1.34f);
                var size = new Vector2(Range(.22f, .28f), Range(.18f, .24f));
                var peak = Range(.20f, .34f);
                Add(center, size, peak);
                // A smaller offset apron makes each detached district an L/T shape.
                var side = i % 2 == 0 ? 1f : -1f;
                Add(center + new Vector2(size.x * .72f * side, size.y * .78f),
                    new Vector2(size.x * .68f, size.y * .61f), peak * .72f);
            }
        }

        private Vector2 Local(Vector2 p) => new Vector2(cosine * p.x - sine * p.y, sine * p.x + cosine * p.y);

        private static float SlabDistance(Vector2 p, Slab slab)
        {
            var q = p - slab.Center;
            q = new Vector2(Mathf.Abs(q.x), Mathf.Abs(q.y)) - slab.HalfSize;
            // Chamfered corners keep the silhouettes angular without needle tips.
            return Mathf.Max(Mathf.Max(q.x, q.y), (q.x + q.y + .035f) * .7071068f);
        }

        private float CoastLocal(Vector2 p)
        {
            var distance = float.PositiveInfinity;
            foreach (var slab in slabs) distance = Mathf.Min(distance, SlabDistance(p, slab));
            foreach (var cut in cuts) distance = Mathf.Max(distance, -SlabDistance(p, cut));
            // Only a cell-scale displacement of the boundary, not a circular noise radius.
            return distance + (Mathf.PerlinNoise(phase.x + p.x * 5f, phase.y + p.y * 5f) - .5f) * .028f;
        }

        public float Coast(Vector2 p) => CoastLocal(Local(p));

        public float Elevation(Vector2 offset, IslandGenerationSettings settings)
        {
            var p = Local(offset);
            var inland = Mathf.Max(0, -CoastLocal(p));
            var core = 0f;
            foreach (var slab in slabs)
            {
                var q = p - slab.Center;
                var u = Mathf.Abs(q.x) / slab.HalfSize.x;
                var v = Mathf.Abs(q.y) / slab.HalfSize.y;
                if (Mathf.Max(u, v) > 1.12f) continue;
                // Broad decks and slightly pitched courses, not a radial peak
                // that turns every detached district into another pyramid.
                var ridge = Mathf.Clamp01(.98f - .035f * u - .025f * v);
                core = Mathf.Max(core, slab.Peak * ridge);
            }
            var apron = Mathf.SmoothStep(0, 1, Mathf.Clamp01(inland / .085f));
            var broad = Mathf.PerlinNoise(phase.x + p.x * 3.2f, phase.y + p.y * 3.2f) - .5f;
            var detail = Mathf.PerlinNoise(phase.x + p.x * 9f, phase.y + p.y * 9f) - .5f;
            var serviceCut = 1f - Mathf.SmoothStep(.015f, .070f, Mathf.Abs(p.y + .055f));
            var height = .055f + apron * (core * .90f + (broad * .07f + detail * .035f) * settings.Roughness);
            height -= serviceCut * apron * .065f;
            height = Mathf.Pow(Mathf.Clamp01(height), settings.Slope);
            // Many buildable courses, not the previous four identical altitude tiers.
            var courses = 28 + Mathf.RoundToInt(settings.Roughness * 8f);
            height = Mathf.Max(.05f, Mathf.Round(height * courses) / courses);
            return settings.Relief * height;
        }
    }
}
