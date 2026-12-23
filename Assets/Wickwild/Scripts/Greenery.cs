using Unity.Collections;
using Unity.Mathematics;

namespace Wickwild
{
    using Vertex = SectionMesher.Vertex;

    /// <summary>
    /// The soft shapes of the world: rounded crowns and trunks, loose leaves and every kind of plant.
    /// Used by the island on the main thread and by the endless world in Burst jobs, so both look the same.
    /// </summary>
    public static class Greenery
    {
        const float Plant = 5f, PlantGlow = 5.5f; // material ids, see ToonWorld

        /// <summary>
        /// How far a corner of the block grid moves to turn leaves and wood into round shapes. It only depends on the
        /// eight cells around that corner, so neighbouring faces always stay closed.
        /// </summary>
        public static float3 Shift(int solids, float3 outward, int3 corner, byte family)
        {
            if (solids == 0 || solids == 8 || math.lengthsq(outward) < 0.001f) return 0f;
            float3 away = math.normalize(outward);
            if (family == 3) return away * (solids - 4) * 0.1f;
            uint h = math.hash(corner);
            float3 uneven = new float3(h & 255, h >> 8 & 255, h >> 16 & 255) / 255f - 0.5f;
            return away * (solids - 4) * 0.15f + uneven * 0.18f;
        }

        /// <summary>A few loose leaves that stand out from an open side of a crown and break up its outline.</summary>
        public static void Leaves(ref NativeList<Vertex> vertices, ref NativeList<int> indices, float3 middle, float3 n, int3 cell, int side, byte kind, float3 color, float day)
        {
            if (kind == (byte)Block.GlowCap) return;
            var random = new Random(math.hash(new int4(cell, side)) | 1u);
            int count = kind == (byte)Block.PalmLeaf ? 1 : random.NextFloat() < 0.6f ? 2 : 1;
            bool thin = kind == (byte)Block.PineLeaf;
            for (int i = 0; i < count; i++)
            {
                float3 along = random.NextFloat3Direction();
                along -= n * math.dot(along, n);
                along = math.normalizesafe(along + new float3(0f, -0.35f, 0f), math.up());
                float3 foot = middle + along * random.NextFloat(0f, 0.42f) - n * 0.1f;
                float3 aim = math.normalize(n * random.NextFloat(0.5f, 1.1f) + along);
                float3 across = math.normalizesafe(math.cross(aim, n), new float3(1f, 0f, 0f));
                float size = random.NextFloat(0.34f, 0.55f), wide = size * (thin ? 0.16f : 0.36f);
                uint normal = LandShape.Pack(math.normalize(n + aim * 0.4f)), tint = LandShape.PackColor(color * random.NextFloat(0.88f, 1.25f), day);
                int s = vertices.Length;
                Add(ref vertices, foot, normal, tint, 0f, Plant);
                Add(ref vertices, foot + aim * size * 0.5f - across * wide, normal, tint, 0.25f, Plant);
                Add(ref vertices, foot + aim * size, normal, tint, 0.5f, Plant);
                Add(ref vertices, foot + aim * size * 0.5f + across * wide, normal, tint, 0.25f, Plant);
                Quad(ref indices, s, s + 1, s + 2, s + 3);
            }
        }

        static void Add(ref NativeList<Vertex> vertices, float3 p, uint normal, uint color, float sway, float id) => vertices.Add(new Vertex
        {
            Position = p, Normal = normal, Color = color, U = (half)0.5f, V = (half)sway, Id = (half)id, Ao = (half)1f,
        });

        static void Triangle(ref NativeList<int> indices, int a, int b, int c)
        {
            // Seen from both sides.
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(a); indices.Add(c); indices.Add(b);
        }

        static void Quad(ref NativeList<int> indices, int a, int b, int c, int d)
        {
            Triangle(ref indices, a, b, c);
            Triangle(ref indices, a, c, d);
        }

        // ---------------------------------------------------------------- plants

        struct Pen
        {
            public NativeList<Vertex> V;
            public NativeList<int> I;
            public float3 Side;

            void Dot(float3 p, float3 color, float sway, float id) => Add(ref V, p, LandShape.Pack(math.up()), LandShape.PackColor(color, 1f), sway, id);

            public void Blade(float3 foot, float3 tip, float width, float3 low, float3 high)
            {
                int s = V.Length;
                float3 side = Across(tip - foot) * width;
                Dot(foot - side, low, 0f, Plant); Dot(foot + side, low, 0f, Plant); Dot(tip, high, 1f, Plant);
                Triangle(ref I, s, s + 1, s + 2);
            }

            /// <summary>A longer blade with a bend halfway.</summary>
            public void Arch(float3 foot, float3 bend, float3 tip, float width, float3 low, float3 high)
            {
                int s = V.Length;
                float3 side = Across(tip - foot) * width, middle = math.lerp(low, high, 0.55f);
                Dot(foot - side * 0.7f, low, 0f, Plant); Dot(foot + side * 0.7f, low, 0f, Plant);
                Dot(bend + side, middle, 0.6f, Plant); Dot(bend - side, middle, 0.6f, Plant);
                Dot(tip, high, 1.1f, Plant);
                Quad(ref I, s, s + 1, s + 2, s + 3);
                Triangle(ref I, s + 3, s + 2, s + 4);
            }

            static float3 Across(float3 along) => math.normalizesafe(new float3(-along.z, 0f, along.x), new float3(1f, 0f, 0f));

            /// <summary>A small cone: a mushroom cap, a bead or the middle of a flower.</summary>
            public void Cone(float3 low, float radius, float height, float3 color, float3 top, float id, float sway)
            {
                const int Sides = 6;
                int s = V.Length;
                for (int i = 0; i < Sides; i++)
                {
                    float angle = i * math.PI * 2f / Sides;
                    Dot(low + new float3(math.cos(angle), 0f, math.sin(angle)) * radius, color, sway, id);
                }
                Dot(low + new float3(0f, height, 0f), top, sway, id);
                for (int i = 0; i < Sides; i++) Triangle(ref I, s + i, s + (i + 1) % Sides, s + Sides);
            }

            public void Petal(float3 centre, float3 along, float length, float width, float3 color, float sway)
            {
                int s = V.Length;
                float3 side = Across(along) * width;
                Dot(centre, color * 0.75f, sway, Plant); Dot(centre + along * length * 0.6f - side, color, sway, Plant);
                Dot(centre + along * length, color * 1.1f, sway, Plant); Dot(centre + along * length * 0.6f + side, color, sway, Plant);
                Quad(ref I, s, s + 1, s + 2, s + 3);
            }
        }

        static float3 Tint(float r, float g, float b) => math.pow(new float3(r, g, b), 2.2f);

        /// <summary>Draws the plant of one cell. Grass takes its colour from the ground it stands on.</summary>
        public static void Grow(ref NativeList<Vertex> vertices, ref NativeList<int> indices, float3 cell, int3 world, byte kind, float3 ground)
        {
            var random = new Random(math.hash(world) | 1u);
            var pen = new Pen { V = vertices, I = indices };
            float3 root = cell + new float3(random.NextFloat(0.3f, 0.7f), 0f, random.NextFloat(0.3f, 0.7f));
            float3 up = math.up(), low = ground * 0.75f, high = math.min(ground * 1.4f, 1f);
            float turn = random.NextFloat(0f, 6.28f);
            float3 Around(float angle) => new float3(math.cos(angle), 0f, math.sin(angle));

            switch ((Block)kind)
            {
                case Block.TallGrass:
                {
                    int blades = random.NextInt(5, 8);
                    for (int i = 0; i < blades; i++)
                    {
                        float3 lean = Around(turn + i * 6.28f / blades + random.NextFloat(-0.4f, 0.4f)), foot = root + lean * random.NextFloat(0.04f, 0.2f);
                        float tall = random.NextFloat(0.65f, 1.15f), out1 = random.NextFloat(0.06f, 0.16f);
                        pen.Arch(foot, foot + lean * out1 + up * tall * 0.62f, foot + lean * (out1 * 3f) + up * tall, 0.05f, low, high);
                    }
                    break;
                }
                case Block.Flower:
                {
                    int stems = random.NextInt(1, 4);
                    float pick = random.NextFloat();
                    float3 petals = pick < 0.34f ? Tint(1f, 0.52f, 0.5f) : pick < 0.67f ? Tint(1f, 0.93f, 0.82f) : Tint(0.76f, 0.58f, 1f);
                    for (int k = 0; k < stems; k++)
                    {
                        float3 lean = Around(turn + k * 2.1f), foot = root + lean * 0.16f * k, head = foot + lean * 0.08f + up * random.NextFloat(0.38f, 0.66f);
                        pen.Blade(foot, head + up * 0.04f, 0.03f, low, high);
                        pen.Blade(foot, foot + Around(turn + k) * 0.2f + up * 0.2f, 0.05f, low, high);
                        pen.Blade(foot, foot - Around(turn + k) * 0.18f + up * 0.24f, 0.05f, low, high);
                        for (int i = 0; i < 5; i++) pen.Petal(head, math.normalize(Around(turn + i * 1.257f) + up * 0.45f), 0.17f, 0.055f, petals, 1f);
                        pen.Cone(head, 0.05f, 0.07f, Tint(1f, 0.74f, 0.3f), Tint(1f, 0.85f, 0.45f), Plant, 1f);
                    }
                    break;
                }
                case Block.EmberFern:
                {
                    int fronds = random.NextInt(5, 8);
                    float3 deep = Tint(0.62f, 0.2f, 0.24f), bright = Tint(1f, 0.6f, 0.26f);
                    for (int i = 0; i < fronds; i++)
                    {
                        float3 lean = Around(turn + i * 6.28f / fronds + random.NextFloat(-0.25f, 0.25f));
                        float reach = random.NextFloat(0.34f, 0.5f), rise = random.NextFloat(0.4f, 0.62f);
                        pen.Arch(root, root + lean * reach * 0.55f + up * rise, root + lean * reach * 1.15f + up * rise * 0.7f, 0.1f, deep, bright);
                    }
                    pen.Blade(root, root + up * 0.7f, 0.06f, deep, bright);
                    break;
                }
                case Block.FrostReed:
                {
                    int reeds = random.NextInt(4, 7);
                    for (int i = 0; i < reeds; i++)
                    {
                        float3 lean = Around(turn + i * 6.28f / reeds), foot = root + lean * random.NextFloat(0.05f, 0.22f);
                        float3 tip = foot + lean * random.NextFloat(0.02f, 0.12f) + up * random.NextFloat(0.5f, 1.05f);
                        pen.Blade(foot, tip, 0.032f, Tint(0.42f, 0.55f, 0.8f), Tint(0.86f, 0.96f, 1f));
                        if (i % 2 == 0) pen.Cone(tip - up * 0.12f, 0.055f, 0.2f, Tint(0.7f, 0.85f, 1f), Tint(1f, 1f, 1f), Plant, 0.95f);
                    }
                    break;
                }
                case Block.GlowButton:
                {
                    int caps = random.NextInt(2, 5);
                    bool pink = random.NextFloat() < 0.35f;
                    float3 light = pink ? Tint(1f, 0.45f, 0.78f) : Tint(0.3f, 0.95f, 0.85f), pale = Tint(0.86f, 0.8f, 0.95f);
                    for (int i = 0; i < caps; i++)
                    {
                        float3 foot = root + Around(turn + i * 2.3f) * (i == 0 ? 0f : random.NextFloat(0.14f, 0.27f));
                        float tall = random.NextFloat(0.14f, 0.42f), wide = random.NextFloat(0.1f, 0.18f);
                        pen.Cone(foot, 0.045f, tall + 0.05f, pale * 0.7f, pale, Plant, 0f);
                        pen.Cone(foot + up * tall, wide, wide * 0.8f, light * 0.7f, light, PlantGlow, 0f);
                    }
                    break;
                }
                case Block.DryBrush:
                {
                    float3 dark = Tint(0.5f, 0.33f, 0.36f), pale = Tint(0.95f, 0.74f, 0.5f);
                    for (int i = 0; i < 5; i++)
                    {
                        float3 lean = Around(turn + i * 1.3f), fork = root + lean * random.NextFloat(0.12f, 0.22f) + up * random.NextFloat(0.2f, 0.34f);
                        pen.Blade(root, fork, 0.03f, dark, dark);
                        for (int k = -1; k <= 1; k++) pen.Blade(fork, fork + Around(turn + i * 1.3f + k * 0.7f) * 0.16f + up * random.NextFloat(0.1f, 0.26f), 0.022f, dark, pale);
                    }
                    break;
                }
                default:
                {
                    int blades = random.NextInt(3, 6);
                    for (int i = 0; i < blades; i++)
                    {
                        float3 lean = Around(turn + i * 6.28f / blades + random.NextFloat(-0.4f, 0.4f)), foot = root + lean * 0.05f;
                        pen.Blade(foot, foot + lean * random.NextFloat(0.08f, 0.22f) + up * random.NextFloat(0.28f, 0.55f), 0.055f, low, high);
                    }
                    break;
                }
            }
        }
    }
}
