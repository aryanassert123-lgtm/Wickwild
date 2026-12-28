using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Wickwild
{
    /// <summary>
    /// The rules that shape the endless world: huge floating lands with open sky between them, hills, cliffs, mountains
    /// and caves. Everything follows from the seed and the place, so any part can be made at any time, in any order.
    /// </summary>
    public static partial class LandShape
    {
        public const int Size = 32, Height = 192;
        public const byte SprigCode = (byte)Block.Sprig; // stored like a block, but it is a plant
        const byte Crystal = (byte)Block.Crystal;

        const float LandSize = 1700f;   // blocks from the middle of one land to the next
        const float SnowLine = 128f;   // bare stone above this
        const int TreeCell = 8, Rim = 4;

        public struct Column
        {
            public float Land;         // 0 open sky, 1 well inside a land
            public float Edge;         // blocks to the middle of the nearest sky channel
            public float Top, Bottom, Mount, Hills;
            public float Town;         // 1 where the ground is flat for a town
        }

        static float Fbm(float2 p) => noise.snoise(p) * 0.6f + noise.snoise(p * 2.1f + 17f) * 0.27f + noise.snoise(p * 4.3f + 51f) * 0.13f;
        static float Unit(uint h) => (h & 0xffff) / 65535f;
        static float2 Middle(int2 cell, int seed)
        {
            uint h = math.hash(new int3(cell, seed));
            return (float2)cell + 0.15f + 0.7f * new float2(Unit(h), Unit(h >> 16));
        }

        /// <summary>The land as it would be without anybody living there.</summary>
        public static Column Raw(float2 p, int seed)
        {
            float2 s = p + new float2(seed * 37.7f % 5000f, seed * 91.3f % 5000f);
            float2 bent = p + 60f * new float2(noise.snoise(s / 310f), noise.snoise(s / 310f + 71f));

            // Lands are the cells of a crooked net; the threads of the net are open sky.
            float2 g = bent / LandSize;
            int2 home = (int2)math.floor(g), nearest = home;
            float best = 99f;
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            {
                float d = math.distancesq(g, Middle(home + new int2(x, y), seed));
                if (d < best) { best = d; nearest = home + new int2(x, y); }
            }
            float2 mine = Middle(nearest, seed);
            float edge = 99f;
            for (int x = -2; x <= 2; x++)
            for (int y = -2; y <= 2; y++)
            {
                if (x == 0 && y == 0) continue;
                float2 other = Middle(nearest + new int2(x, y), seed);
                edge = math.min(edge, math.dot((mine + other) * 0.5f - g, math.normalize(other - mine)));
            }

            var c = new Column { Edge = edge * LandSize };
            c.Land = math.smoothstep(42f, 100f, c.Edge + 13f * noise.snoise(s / 85f));
            float level = 64f + 12f * Unit(math.hash(new int3(nearest, seed + 5)));
            // Most of the land is a wide plain. Hills stand together, and mountains mostly in the regions made for them.
            ZoneAt(p, seed, out float wild);
            float lie = Fbm(s / 330f + 1100f);
            c.Hills = math.smoothstep(0.02f, 0.5f, lie + wild - 0.52f) * c.Land;
            float from = math.lerp(0.62f, -0.05f, wild);
            c.Mount = math.smoothstep(from, from + 0.42f, Fbm(s / 520f + 300f)) * math.smoothstep(0.5f, 1f, c.Land);
            float ridge = 1f - math.abs(noise.snoise(s / 200f + 90f));
            float cliff = math.smoothstep(0.12f, 0.17f, noise.snoise(s / 210f + 40f));
            c.Top = level + (1.3f + 6f * c.Hills) * Fbm(s / 190f + 700f) + 9f * cliff * c.Hills + c.Mount * (8f + 62f * ridge * ridge) - 6f * (1f - c.Land);
            c.Bottom = math.max(6f, level - 3f - 56f * math.pow(c.Land, 0.8f) + 9f * noise.snoise(s / 34f + 33f) * c.Land);
            return c;
        }

        /// <summary>Above zero is ground. Overhangs and lumps come from the 3D noise.</summary>
        static float Density(in Column c, float3 q)
        {
            float amp = math.lerp(0.35f + 2.2f * c.Hills, 13f, c.Mount) * (1f - c.Town);
            float above = c.Top - q.y, below = q.y - c.Bottom;
            if (above < -amp * 1.5f || below < -4.5f || c.Land < 0.02f) return math.max(math.min(above, below), -20f) - (c.Land < 0.02f ? 20f : 0f);
            if (above > amp * 1.5f && below > 4.5f) return math.min(math.min(above, below), 20f);
            float n = noise.snoise(q / new float3(64f, 44f, 64f)) + 0.4f * noise.snoise(q / 22f + 9f);
            return math.min(above + n * amp, below + n * 3f);
        }

        // ---------------------------------------------------------------- regions

        const float ZoneSize = 640f; // blocks from the middle of one region to the next

        /// <summary>How hilly a region is: 0 flat, 1 all mountains.</summary>
        static float Wild(Region r) => r switch { Region.Sunflats => 0.12f, Region.Glowmere => 0.18f, Region.Puffwood => 0.24f, Region.Emberwood => 0.36f, Region.Frostfell => 0.62f, _ => 0.72f };

        /// <summary>
        /// Every region is one large area. Its neighbours follow the climate: snow is never next to the desert without
        /// something between them, as far as the climate changes slowly.
        /// </summary>
        static Region ZoneAt(float2 p, int seed, out float wild)
        {
            float2 s = p + new float2(seed * 53.1f % 5000f, seed * 17.9f % 5000f);
            // Long, soft borders with a slightly ragged edge.
            s += 85f * new float2(noise.snoise(s / 420f), noise.snoise(s / 420f + 33f)) + 4f * new float2(noise.snoise(s / 23f), noise.snoise(s / 23f + 33f));
            float2 g = s / ZoneSize;
            int2 home = (int2)math.floor(g);
            float least = 99f;
            Region best = Region.Puffwood;
            var away = new float3x3();
            var how = new float3x3();
            for (int x = 0; x < 3; x++)
            for (int y = 0; y < 3; y++)
            {
                int2 cell = home + new int2(x - 1, y - 1);
                float d = math.distance(g, Middle(cell, seed + 31));
                Region r = ZoneOf(cell, seed);
                away[x][y] = d;
                how[x][y] = Wild(r);
                if (d >= least) continue;
                least = d;
                best = r;
            }
            // Heights change slowly from one region to the next.
            float sum = 0f, all = 0f;
            for (int x = 0; x < 3; x++)
            for (int y = 0; y < 3; y++)
            {
                float w = math.exp((least - away[x][y]) * (ZoneSize / 38f));
                sum += w * how[x][y];
                all += w;
            }
            wild = sum / all;
            return best;
        }

        static Region ZoneOf(int2 cell, int seed)
        {
            float warm = noise.snoise((float2)cell * 0.31f + seed % 100 * 3.7f + 60f), luck = Unit(math.hash(new int3(cell, seed + 77)));
            if (warm > 0.22f) return luck < 0.46f ? Region.Sunflats : luck < 0.72f ? Region.Emberwood : luck < 0.88f ? Region.Cinderpeaks : Region.Puffwood;
            if (warm < -0.22f) return luck < 0.52f ? Region.Frostfell : luck < 0.80f ? Region.Glowmere : Region.Puffwood;
            return luck < 0.44f ? Region.Puffwood : luck < 0.66f ? Region.Emberwood : luck < 0.84f ? Region.Glowmere : Region.Cinderpeaks;
        }

        /// <summary>Which region a place belongs to.</summary>
        public static Region RegionAt(float2 p, int seed, int2 clear) => ZoneAt(p, seed, out _);

        /// <summary>What a region is made of: x the ground cover, y what lies under it, z the rock, w the wood.</summary>
        public static int4 Ground(Region r) => r switch
        {
            Region.Emberwood => new int4((int)Block.EmberMoss, (int)Block.Soil, (int)Block.RedStone, (int)Block.EmberWood),
            Region.Frostfell => new int4((int)Block.Frost, (int)Block.Soil, (int)Block.FrostStone, (int)Block.PineWood),
            Region.Glowmere => new int4((int)Block.GloomMoss, (int)Block.Soil, (int)Block.GloomStone, (int)Block.GlowStem),
            Region.Cinderpeaks => new int4((int)Block.Ash, (int)Block.CinderStone, (int)Block.CinderStone, (int)Block.CharWood),
            Region.Sunflats => new int4((int)Block.Sand, (int)Block.Sand, (int)Block.SunStone, (int)Block.PalmWood),
            _ => new int4((int)Block.Moss, (int)Block.Soil, (int)Block.Stone, (int)Block.Trunk),
        };

        /// <summary>Which plant grows here; luck is random from 0 to 1. Plants of one kind stand together.</summary>
        public static byte PlantFor(Region r, int2 at, float luck)
        {
            float tall = noise.snoise((float2)at / 17f + 40f), own = noise.snoise((float2)at / 13f + 80f);
            switch (r)
            {
                case Region.Sunflats: return (byte)Block.DryBrush;
                case Region.Cinderpeaks: return own > 0f ? (byte)Block.EmberFern : (byte)Block.DryBrush;
                case Region.Emberwood: if (own > -0.1f && luck < 0.6f) return (byte)Block.EmberFern; break;
                case Region.Frostfell: if (own > 0f && luck < 0.6f) return (byte)Block.FrostReed; break;
                case Region.Glowmere: if (own > -0.1f && luck < 0.55f) return (byte)Block.GlowButton; break;
                default: if (own > 0.3f && luck < 0.65f) return (byte)Block.Flower; break;
            }
            return tall > 0.05f && luck > 0.35f ? (byte)Block.TallGrass : SprigCode;
        }

        // ---------------------------------------------------------------- trees

        enum Shape : byte { Bush, Puff, Grand, Layers, Pine, Mushroom, Palm, Bare }

        struct Tree { public int X, Z, Tall, Ground; public byte Wood, Leaf; public Shape Shape; public uint Hash; }

        /// <summary>The one tree that may grow in each 8x8 patch, wherever it is asked from.</summary>
        static bool TreeIn(int2 patch, int seed, int2 clear, in TownSet towns, in NativeArray<RoadSeg> roads, int roadCount, out Tree tree)
        {
            uint h = math.hash(new int3(patch, seed + 11));
            tree = new Tree { X = patch.x * TreeCell + 1 + (int)(h % 5), Z = patch.y * TreeCell + 1 + (int)((h >> 4) % 5), Hash = h };
            var p = new float2(tree.X, tree.Z);
            if (math.distance(p, clear) < 7f || InTown(p, towns, 7f, out _)) return false;
            if (InTown(p, towns, 20f, out Town town)) // nor on the roads that lead there
                for (int x = -4; x <= 4; x += 4)
                for (int z = -4; z <= 4; z += 4)
                    if (Floor(town, new int2(tree.X + x, tree.Z + z)) > 1) return false;
            if (roadCount > 0 && RoadAt(p, roads, roadCount, out _, out _) < 6.5f) return false;
            Region region = RegionAt(p, seed, clear);
            float chance = 0.05f + 0.6f * math.smoothstep(-0.1f, 0.45f, Fbm(p / 170f + seed % 100 + 500f));
            if (region == Region.Sunflats) chance = 0.04f + chance * 0.16f;
            if (region == Region.Cinderpeaks) chance *= 0.45f;
            if (Unit(math.hash(new int3(patch, seed + 12))) >= chance) return false;

            tree.Wood = (byte)Ground(region).w;
            int more = (int)((h >> 8) % 4);
            float kind = Unit(h >> 12);
            switch (region)
            {
                case Region.Emberwood: tree.Shape = Shape.Layers; tree.Tall = 6 + more; tree.Leaf = (byte)Block.AmberLeaf; break;
                case Region.Frostfell: tree.Shape = Shape.Pine; tree.Tall = 7 + more + (int)(h >> 30); tree.Leaf = (byte)Block.PineLeaf; break;
                case Region.Glowmere: tree.Shape = Shape.Mushroom; tree.Tall = 4 + more + (int)(h >> 31); tree.Leaf = (byte)Block.GlowCap; break;
                case Region.Cinderpeaks: tree.Shape = Shape.Bare; tree.Tall = 4 + more; tree.Leaf = tree.Wood; break;
                case Region.Sunflats: tree.Shape = Shape.Palm; tree.Tall = 5 + more % 3; tree.Leaf = (byte)Block.PalmLeaf; break;
                default:
                    tree.Shape = kind < 0.25f ? Shape.Bush : kind < 0.75f ? Shape.Puff : Shape.Grand;
                    tree.Tall = tree.Shape == Shape.Bush ? 2 + more % 2 : tree.Shape == Shape.Puff ? 4 + more % 3 : 7 + more % 2;
                    float color = Unit(h >> 15) + 0.35f * noise.snoise(p / 200f + 900f);
                    tree.Leaf = color < 0.4f ? (byte)Block.CoralPuff : color < 0.72f ? (byte)Block.GoldPuff : (byte)Block.LilacPuff;
                    break;
            }
            return true;
        }

        // ---------------------------------------------------------------- close by: every block

        /// <summary>Fills one 32 x 192 x 32 piece. The shape is worked out every 4 blocks and filled in between.</summary>
        [BurstCompile(CompileSynchronously = true)]
        public struct Fill : IJob
        {
            public int2 Origin, Clear;
            public int Seed;
            public TownSet Towns;
            [ReadOnly, DeallocateOnJobCompletion] public NativeArray<RoadSeg> Roads;
            public int RoadCount;
            public NativeArray<byte> Blocks;
            public NativeArray<short> Top, Bottom; // highest open ground and lowest block of each column

            const int L = 11, Levels = Height / 4 + 1;

            public void Execute()
            {
                var net = new NativeArray<float4>(L * L * Levels, Allocator.Temp);
                for (int x = 0; x < L; x++)
                for (int z = 0; z < L; z++)
                {
                    float2 p = Origin + new float2(x * 4 - Rim, z * 4 - Rim);
                    Column c = At(p, Seed, Towns, Roads, RoadCount);
                    for (int y = 0; y < Levels; y++)
                    {
                        var q = new float3(p.x, y * 4, p.y);
                        float solid = Density(c, q);
                        // Caves only matter inside the ground.
                        float4 v = new float4(solid, 1f, 1f, 1f);
                        if (solid > -6f)
                        {
                            float3 far = q + new float3(Seed % 977 * 13f, 0f, 0f);
                            v.y = noise.snoise(far / new float3(75f, 38f, 75f) + 200f) + math.saturate((q.y - c.Top + 22f) / 20f) * 1.2f;
                            v.z = noise.snoise(far / new float3(66f, 42f, 66f) + 400f);
                            v.w = noise.snoise(far / new float3(66f, 42f, 66f) + 600f);
                            if (c.Town > 0f && q.y > c.Top - 18f) v.z = math.lerp(v.z, 1f, math.saturate(c.Town * 3f)); // no cave opens under a house
                        }
                        net[(x * L + z) * Levels + y] = v;
                    }
                }

                var line = new NativeArray<float4>(Levels, Allocator.Temp);
                for (int x = 0; x < Size; x++)
                for (int z = 0; z < Size; z++) FillColumn(net, line, x, z);
                GrowTrees(net, line);
                if (RoadCount > 0) BuildBridges();
            }

            static void Line(NativeArray<float4> net, NativeArray<float4> line, int x, int z)
            {
                int ax = x + Rim, az = z + Rim, a = ((ax >> 2) * L + (az >> 2)) * Levels;
                float fx = (ax & 3) / 4f, fz = (az & 3) / 4f;
                for (int y = 0; y < Levels; y++)
                    line[y] = math.lerp(math.lerp(net[a + y], net[a + L * Levels + y], fx), math.lerp(net[a + Levels + y], net[a + (L + 1) * Levels + y], fx), fz);
            }

            static bool Solid(NativeArray<float4> line, int y)
            {
                float4 v = math.lerp(line[y >> 2], line[(y >> 2) + 1], (y & 3) / 4f);
                return v.x > 0f && v.y > -0.62f && v.z * v.z + v.w * v.w > 0.014f;
            }

            void FillColumn(NativeArray<float4> net, NativeArray<float4> line, int x, int z)
            {
                Line(net, line, x, z);
                int start = (x * Size + z) * Height, air = 0, deep = 0, top = 0, bottom = Height;
                bool green = false;
                int2 at = Origin + new int2(x, z);
                Region region = RegionAt(at, Seed, Clear);
                int floor = InTown(at, Towns, 16f, out Town town) ? Floor(town, at) : 0;
                bool path = false, paved = false;
                if (floor < 2 && RoadCount > 0)
                {
                    float off = RoadAt((float2)at + 0.5f, Roads, RoadCount, out _, out paved);
                    path = off < (paved ? 2.6f : 1.7f) + 0.5f * Unit(math.hash(new int3(at, Seed + 9)));
                    if (off < 3.4f && floor == 0) floor = 1; // nothing grows at its edge
                }
                int4 made = Ground(region);
                for (int y = Height - 1; y >= 0; y--)
                {
                    if (!Solid(line, y))
                    {
                        air++;
                        deep = 0;
                        continue;
                    }
                    uint h = math.hash(new int4(at.x, y, at.y, Seed));
                    if (deep++ == 0)
                    {
                        bool open = top == 0;
                        if (open) top = y + 1;
                        green = (open || (air >= 10 && y > top - 26)) && y < SnowLine + 6f * Unit(h);
                        if (green && floor == 0 && y + 1 < Height && Unit(h) < (region == Region.Sunflats ? 0.025f : region == Region.Cinderpeaks ? 0.05f : 0.06f + 0.24f * math.smoothstep(0f, 0.5f, noise.snoise((float2)at / 23f))))
                            Blocks[start + y + 1] = PlantFor(region, at, Unit(h >> 16));
                        if (!open && !green && air >= 3)
                        {
                            // Crystals light the caves, some places far more than others.
                            float rich = math.smoothstep(0.45f, 0.75f, noise.snoise(new float3(at.x, y, at.y) / 31f + 70f));
                            if (Unit(h >> 8) < 0.004f + 0.1f * rich)
                                for (int i = 1; i <= 1 + (int)(h >> 28) % 3 && i < air; i++) Blocks[start + y + i] = Crystal;
                        }
                        air = 0;
                    }
                    // Snow lies on the peaks, and far down all rock turns dark.
                    int rock = y < top - 30 + (int)(h >> 29) ? (int)Block.GloomStone : made.z;
                    if (region == Region.Cinderpeaks)
                    {
                        // Cracks full of fire run over the black land and down its cliffs.
                        rock = made.z;
                        if (deep < 7 && math.abs(noise.snoise(new float3(at.x, y * 0.6f, at.y) / 26f + 310f)) < 0.045f)
                        {
                            Blocks[start + y] = (byte)Block.MagmaStone;
                            if (deep == 1 && y + 1 < Height && Kinds.IsPlant(Blocks[start + y + 1])) Blocks[start + y + 1] = 0;
                            bottom = y;
                            continue;
                        }
                    }
                    Blocks[start + y] = (byte)(green ? deep == 1 ? made.x : deep < 4 ? made.y : rock : deep == 1 && y + 1 == top && y >= SnowLine && region != Region.Cinderpeaks ? (int)Block.Frost : rock);
                    if (deep == 1 && y + 1 == top && floor > 1 && math.abs(top - town.Level) < 12f)
                        Blocks[start + y] = (byte)(floor == 3 && region != Region.Sunflats && region != Region.Cinderpeaks ? (int)Block.Soil : made.z);
                    if (path && deep == 1 && y + 1 == top) Blocks[start + y] = (byte)(paved || region == Region.Sunflats || region == Region.Cinderpeaks ? Block.Cobble : Block.Soil);
                    bottom = y;
                }
                Top[x * Size + z] = (short)top;
                Bottom[x * Size + z] = (short)bottom;
            }

            /// <summary>Bridges are made of blocks, so everybody can walk on them and Wick can take them apart.</summary>
            void BuildBridges()
            {
                for (int x = 0; x < Size; x++)
                for (int z = 0; z < Size; z++)
                {
                    float2 p = Origin + new float2(x + 0.5f, z + 0.5f);
                    if (!BridgeAt(p, Roads, RoadCount, 4.6f, out float off, out float height, out float s, out RoadSeg b)) continue;
                    float left = b.Long - s, end = math.min(s, left); // blocks to the nearer end
                    int deck = (int)math.ceil(height) - 1;
                    if (b.Kind == 1)
                    {
                        if (off > 2.5f) continue;
                        // Hangs a little in the middle.
                        float t = s / b.Long;
                        deck -= (int)math.round(4f * t * (1f - t) * b.Long * 0.035f);
                        if (off <= 1.6f) { Put(x, deck, z, Block.Planks); Open(x, deck + 1, z); continue; }
                        bool post = (int)(s / 6f) != (int)((s + 1f) / 6f);
                        Put(x, deck, z, post ? Block.Trunk : Block.Planks);
                        Put(x, deck + 1, z, post ? Block.Trunk : Block.Planks);
                        if (post) { Put(x, deck + 2, z, Block.Trunk); Put(x, deck - 1, z, Block.Trunk); }
                        continue;
                    }
                    // Stone: arches between pillars that end in rocks floating in the sky.
                    const float Arch = 26f;
                    int arches = math.max(1, (int)math.round(b.Long / Arch));
                    float u = math.frac(s / b.Long * arches) * 2f - 1f, pillar = math.abs(u);
                    int deep = 2 + (int)(9f * (1f - math.sqrt(math.max(0f, 1f - pillar * pillar))));
                    if (off <= 3.5f)
                    {
                        for (int k = 0; k < deep; k++) Put(x, deck - k, z, k == 0 ? Block.Cobble : off > 2.6f && k == deep - 1 ? Block.GloomStone : Block.Stone);
                        if (off > 2.6f)
                        {
                            Put(x, deck + 1, z, Block.Stone);
                            if ((int)(s / 5f) != (int)((s + 1f) / 5f)) Put(x, deck + 2, z, Block.Stone);
                        }
                        else Open(x, deck + 1, z);
                    }
                    if (end > Arch * 0.4f && pillar > 0.62f)
                    {
                        // The rock: a cone that hangs down, a little ragged.
                        float away = (1f - pillar) * b.Long / arches * 0.5f, r = math.sqrt(away * away + off * off);
                        int low = (int)(20f - r * 4.6f + 3f * Unit(math.hash(new int3((int2)p, Seed + 21))));
                        for (int k = 9; k < 9 + low; k++) Put(x, deck - k, z, k > 9 + low - 3 || Unit(math.hash(new int4((int2)p, k, Seed))) < 0.3f ? Block.GloomStone : Block.Stone);
                    }
                }
            }

            void Put(int x, int y, int z, Block kind)
            {
                if (y < 1 || y >= Height) return;
                int column = x * Size + z;
                Blocks[column * Height + y] = (byte)kind;
                if (!Kinds.IsGround((byte)kind)) return;
                if (y + 1 > Top[column]) Top[column] = (short)(y + 1);
                if (y < Bottom[column]) Bottom[column] = (short)y;
            }

            /// <summary>Keeps the way free where the bridge meets the land.</summary>
            void Open(int x, int y, int z)
            {
                int column = x * Size + z;
                for (int k = 0; k < 4 && y + k < Height; k++) Blocks[column * Height + y + k] = 0;
                if (Top[column] > y && Top[column] <= y + 4) Top[column] = (short)y;
            }

            void GrowTrees(NativeArray<float4> net, NativeArray<float4> line)
            {
                int2 low = (int2)math.floor((float2)(Origin - Rim) / TreeCell), high = (int2)math.floor((float2)(Origin + Size + Rim - 1) / TreeCell);
                var trees = new NativeList<Tree>(64, Allocator.Temp);
                for (int px = low.x; px <= high.x; px++)
                for (int pz = low.y; pz <= high.y; pz++)
                {
                    if (!TreeIn(new int2(px, pz), Seed, Clear, Towns, Roads, RoadCount, out Tree t)) continue;
                    t.X -= Origin.x;
                    t.Z -= Origin.y;
                    if (t.X < -Rim || t.Z < -Rim || t.X >= Size + Rim || t.Z >= Size + Rim) continue;
                    Line(net, line, t.X, t.Z);
                    int y = (int)SnowLine + 8;
                    while (y >= 0 && !Solid(line, y)) y--;
                    if (y < 0 || y >= SnowLine - 4f) continue;
                    t.Ground = y + 1;
                    trees.Add(t);
                }
                // All trunks first, so a crown never swallows the trunk of another tree.
                for (int i = 0; i < trees.Length; i++) Wood(trees[i]);
                for (int i = 0; i < trees.Length; i++) Crown(trees[i]);
            }

            /// <summary>Palms lean to one side halfway up.</summary>
            static int2 Lean(in Tree t)
            {
                if (t.Shape != Shape.Palm) return 0;
                int side = (int)(t.Hash >> 20) & 3;
                return side == 0 ? new int2(1, 0) : side == 1 ? new int2(-1, 0) : side == 2 ? new int2(0, 1) : new int2(0, -1);
            }

            void Wood(in Tree t)
            {
                int2 lean = Lean(t);
                int bend = t.Shape == Shape.Palm ? t.Tall / 2 : t.Tall;
                for (int y = 0; y < t.Tall; y++)
                {
                    if (y <= bend) Set(t.X, t.Ground + y, t.Z, t.Wood, true);
                    if (y >= bend) Set(t.X + lean.x, t.Ground + y, t.Z + lean.y, t.Wood, true);
                }
                if (t.Shape != Shape.Bare) return;
                // Burnt trees: two bent arms and no leaves.
                for (int arm = 0; arm < 2; arm++)
                {
                    int way = (int)(t.Hash >> 20 & 1) * 2 - 1, y = t.Ground + t.Tall - 2 - arm;
                    int2 side = (t.Hash >> 22 & 1) == (uint)arm ? new int2(way, 0) : new int2(0, way);
                    if (arm == 1) side = -side;
                    Set(t.X + side.x, y, t.Z + side.y, t.Wood, true);
                    Set(t.X + side.x * 2, y, t.Z + side.y * 2, t.Wood, true);
                    Set(t.X + side.x * 2, y + 1, t.Z + side.y * 2, t.Wood, true);
                }
            }

            // No crown reaches further than Rim blocks from the foot of its tree, or it would be cut at the border of a piece.
            void Crown(in Tree t)
            {
                var top = new int3(t.X, t.Ground + t.Tall, t.Z);
                uint h = t.Hash;
                switch (t.Shape)
                {
                    case Shape.Bush:
                        Puff(top, 2.3f, 2f, t.Leaf);
                        break;
                    case Shape.Puff:
                        Puff(top, 2.9f, 2.5f, t.Leaf);
                        Puff(top + new int3((int)(h >> 20) % 3 - 1, 3, (int)(h >> 23) % 3 - 1), 1.9f, 1.6f, t.Leaf);
                        break;
                    case Shape.Grand:
                        int2 side = (h >> 20 & 1) == 0 ? new int2(2, (int)(h >> 23) % 3 - 1) : new int2((int)(h >> 23) % 3 - 1, 2);
                        Puff(top, 3.5f, 2.6f, t.Leaf);
                        Puff(top + new int3(side.x, -2, side.y), 1.9f, 1.5f, t.Leaf);
                        Puff(top + new int3(-side.x, -1, -side.y), 1.9f, 1.5f, t.Leaf);
                        Puff(top + new int3(0, 3, 0), 2.3f, 2f, t.Leaf);
                        break;
                    case Shape.Layers:
                        Puff(top + new int3((int)(h >> 20) % 3 - 1, -3, (int)(h >> 23) % 3 - 1), 2.4f, 0.8f, t.Leaf);
                        Puff(top, 3.8f, 1.2f, t.Leaf);
                        Puff(top + new int3(0, 1, 0), 2.6f, 1.2f, t.Leaf);
                        break;
                    case Shape.Pine:
                        for (int y = 2; y <= t.Tall + 1; y++)
                        {
                            // Three rows to a tier: thin, wide, widest. Each tier is wider than the one above.
                            int down = t.Tall + 1 - y;
                            int row = (down + 1) % 3, tier = (down + 1) / 3;
                            float radius = down < 2 ? 0.5f : row == 0 ? 1.1f : math.min(3.7f, 0.65f + tier * 0.7f * row);
                            Disc(new int3(t.X, t.Ground + y, t.Z), radius, -1f, t.Leaf);
                        }
                        break;
                    case Shape.Mushroom:
                        float wide = (h >> 24 & 1) == 0 ? 3.2f : 4f;
                        Disc(top + new int3(0, 1, 0), wide - 2.1f, -1f, t.Leaf);
                        Disc(top, wide - 0.9f, -1f, t.Leaf);
                        Disc(top - new int3(0, 1, 0), wide, wide - 1.9f, t.Leaf);
                        break;
                    case Shape.Palm:
                        int2 lean = Lean(t);
                        top += new int3(lean.x, 0, lean.y);
                        for (int x = -3; x <= 3; x++)
                        for (int z = -3; z <= 3; z++)
                        {
                            int far = math.max(math.abs(x), math.abs(z));
                            if (x != 0 && z != 0 && far > 1) continue;
                            Set(top.x + x, top.y - (far == 3 ? 1 : 0), top.z + z, t.Leaf, false);
                            if (far == 2) Set(top.x + x, top.y - 1, top.z + z, t.Leaf, false); // holds the drooping tip
                        }
                        break;
                }
            }

            void Puff(int3 c, float radius, float half, byte kind)
            {
                int r = (int)radius, up = (int)half;
                for (int x = -r; x <= r; x++)
                for (int y = -up; y <= up; y++)
                for (int z = -r; z <= r; z++)
                    if ((x * x + z * z) / (radius * radius) + y * y / (half * half) <= 1f) Set(c.x + x, c.y + y, c.z + z, kind, false);
            }

            void Disc(int3 c, float radius, float hole, byte kind)
            {
                int r = (int)radius;
                for (int x = -r; x <= r; x++)
                for (int z = -r; z <= r; z++)
                {
                    float away = math.sqrt(x * x + z * z);
                    if (away <= radius && away > hole) Set(c.x + x, c.y, c.z + z, kind, false);
                }
            }

            void Set(int x, int y, int z, byte kind, bool always)
            {
                if (x < 0 || z < 0 || x >= Size || z >= Size || y >= Height) return;
                int i = (x * Size + z) * Height + y;
                if (always || Blocks[i] == 0 || Kinds.IsPlant(Blocks[i])) Blocks[i] = kind;
            }
        }

        // ---------------------------------------------------------------- far away: only the shape, in steps of 4 or 8 blocks

        public struct FarVertex { public float3 Position; public uint Normal, Color; }

        /// <summary>One 128 x 128 tile of distant land with simple trees.</summary>
        [BurstCompile(CompileSynchronously = true)]
        public struct Far : IJob
        {
            public const int Tile = 128;
            public int Step;

            public int2 Origin, Clear;
            public int Seed;
            public TownSet Towns;
            [ReadOnly, DeallocateOnJobCompletion] public NativeArray<RoadSeg> Roads;
            public int RoadCount;
            [ReadOnly] public NativeArray<float4> Look; // linear colour of every kind of block
            public NativeList<FarVertex> Vertices;
            public NativeList<int> Indices;

            public void Execute()
            {
                int Cells = Tile / Step, P = Cells + 2, Levels = Height / Step;
                var solid = new NativeArray<bool>(P * P * Levels, Allocator.Temp);
                var ground = new NativeArray<int>(P * P, Allocator.Temp);
                bool any = false;
                for (int x = 0; x < P; x++)
                for (int z = 0; z < P; z++)
                {
                    float2 p = Origin + (new float2(x, z) - 1f) * Step;
                    Column c = At(p, Seed, Towns, Roads, RoadCount);
                    ground[x * P + z] = -1;
                    if (c.Land < 0.02f) continue;
                    for (int y = 0; y < Levels; y++)
                    {
                        if (Density(c, new float3(p.x, y * Step + Step * 0.5f, p.y)) <= 0f) continue;
                        solid[(x * P + z) * Levels + y] = true;
                        ground[x * P + z] = y;
                        any = true;
                    }
                }
                if (!any) return;

                for (int x = 1; x <= Cells; x++)
                for (int z = 1; z <= Cells; z++)
                {
                    int i = (x * P + z) * Levels, top = ground[x * P + z];
                    if (top < 0) continue;
                    int4 made = Ground(RegionAt(Origin + (new float2(x, z) - 0.5f) * Step, Seed, Clear));
                    bool road = Step == 4 && RoadCount > 0 && RoadAt(Origin + (new float2(x, z) - 0.5f) * Step, Roads, RoadCount, out _, out _) < 2.6f;
                    if (road) made.x = (int)Block.Cobble;
                    float3 cover = Look[made.x].xyz, under = Look[made.y].xyz, rock = Look[made.z].xyz, snow = Look[(int)Block.Frost].xyz, dark = made.x == (int)Block.Ash ? rock : Look[(int)Block.GloomStone].xyz;
                    if (made.x == (int)Block.Ash) snow = rock;
                    for (int y = 0; y <= top; y++)
                    {
                        if (!solid[i + y]) continue;
                        bool cap = y + 1 >= Levels || !solid[i + y + 1], green = cap && y * Step < SnowLine;
                        float3 at = new float3(x - 1, y, z - 1) * Step, size = Step;
                        float3 stone = (top - y) * Step > 28 ? dark : rock;
                        float3 side = green ? math.lerp(cover, under, 0.6f) : y >= top - 1 && y * Step < SnowLine ? under : stone;
                        if (cap) Face(at, size, 2, green ? cover : y == top ? snow : stone);
                        if (y == 0 || !solid[i + y - 1]) Face(at, size, 3, stone);
                        if (!solid[i + P * Levels + y]) Face(at, size, 0, side);
                        if (!solid[i - P * Levels + y]) Face(at, size, 1, side);
                        if (!solid[i + Levels + y]) Face(at, size, 4, side);
                        if (!solid[i - Levels + y]) Face(at, size, 5, side);
                    }
                }

                // Bridges, as a row of simple boxes.
                for (int i = 0; i < RoadCount; i++)
                {
                    RoadSeg s = Roads[i];
                    float2 middle = (s.A + s.B) * 0.5f - Origin;
                    if (s.Kind == 0 || math.any(middle < 0f) || math.any(middle >= Tile)) continue;
                    float high = (s.Ha + s.Hb) * 0.5f, wide = s.Kind == 1 ? 4.5f : 7f, deep = s.Kind == 1 ? 1f : 3.5f;
                    Box(new float3(middle.x - wide * 0.5f, high - deep, middle.y - wide * 0.5f), new float3(wide, deep, wide), Look[(int)(s.Kind == 1 ? Block.Planks : Block.Cobble)].xyz, false);
                }

                int2 low = Origin / TreeCell;
                for (int px = 0; px < Tile / TreeCell; px++)
                for (int pz = 0; pz < Tile / TreeCell; pz++)
                {
                    if (!TreeIn(low + new int2(px, pz), Seed, Clear, Towns, Roads, RoadCount, out Tree t)) continue;
                    int2 at = new int2(t.X, t.Z) - Origin;
                    int top = ground[(at.x / Step + 1) * P + at.y / Step + 1];
                    if (top < 0 || top * Step >= SnowLine - 4f) continue;
                    float3 foot = new float3(at.x, (top + 0.5f) * Step, at.y);
                    float3 leaf = Look[t.Leaf].xyz, wood = Look[t.Wood].xyz;
                    bool simple = Step > 4; // too far away to tell
                    float up = t.Tall;
                    if (!simple) Box(foot, new float3(1f, up + 1f, 1f), wood, true);
                    switch (t.Shape)
                    {
                        case Shape.Pine:
                            Box(foot + new float3(-2f, 2f, -2f), new float3(5f, up * 0.45f, 5f), leaf, false);
                            Box(foot + new float3(-1f, 2f + up * 0.45f, -1f), new float3(3f, up * 0.5f, 3f), leaf, false);
                            break;
                        case Shape.Layers:
                            Box(foot + new float3(-3f, up - 0.5f, -3f), new float3(7f, 2f, 7f), leaf, false);
                            break;
                        case Shape.Mushroom:
                            Box(foot + new float3(-3f, up - 0.5f, -3f), new float3(7f, 1.5f, 7f), leaf, false);
                            if (!simple) Box(foot + new float3(-1f, up + 1f, -1f), new float3(3f, 1f, 3f), leaf, false);
                            break;
                        case Shape.Palm:
                            Box(foot + new float3(-2f, up, -2f), new float3(5f, 1f, 5f), leaf, false);
                            break;
                        case Shape.Bare: break;
                        case Shape.Bush:
                            Box(foot + new float3(-1.5f, up - 1f, -1.5f), new float3(4f, 3f, 4f), leaf, false);
                            break;
                        default:
                            float wide = t.Shape == Shape.Grand ? 6f : 5f;
                            Box(foot + new float3(0.5f - wide * 0.5f, up - 1f, 0.5f - wide * 0.5f), new float3(wide, 3f, wide), leaf, false);
                            if (!simple) Box(foot + new float3(-1f, up + 2f, -1f), new float3(3f, 2f, 3f), leaf, false);
                            break;
                    }
                }
            }

            void Box(float3 low, float3 size, float3 color, bool sidesOnly)
            {
                for (int f = 0; f < 6; f++)
                {
                    if (f == 3 && Step > 4 || sidesOnly && (f == 2 || f == 3)) continue;
                    Face(low, size, f, color);
                }
            }

            void Face(float3 low, float3 size, int f, float3 color)
            {
                int axis = f >> 1;
                float3 n = 0f, u = 0f, v = 0f;
                n[axis] = (f & 1) == 0 ? 1f : -1f;
                u[axis == 0 ? 2 : 0] = 1f;
                v[axis == 1 ? 2 : 1] = 1f;
                float3 o = low + math.max(n, 0f) * size;
                int s = Vertices.Length;
                uint packed = Pack(n), tint = PackColor(color, 1f);
                Vertices.Add(new FarVertex { Position = o, Normal = packed, Color = tint });
                Vertices.Add(new FarVertex { Position = o + u * size, Normal = packed, Color = tint });
                Vertices.Add(new FarVertex { Position = o + (u + v) * size, Normal = packed, Color = tint });
                Vertices.Add(new FarVertex { Position = o + v * size, Normal = packed, Color = tint });
                bool flip = math.dot(math.cross(u, v), n) < 0f;
                Indices.Add(s); Indices.Add(s + (flip ? 2 : 1)); Indices.Add(s + (flip ? 1 : 2));
                Indices.Add(s); Indices.Add(s + (flip ? 3 : 2)); Indices.Add(s + (flip ? 2 : 3));
            }
        }

        public static uint Pack(float3 v)
        {
            int3 i = (int3)math.round(math.clamp(v, -1f, 1f) * 127f);
            return (uint)(i.x & 255) | (uint)(i.y & 255) << 8 | (uint)(i.z & 255) << 16;
        }

        public static uint PackColor(float3 c, float alpha)
        {
            uint4 i = (uint4)math.round(math.saturate(new float4(c, alpha)) * 255f);
            return i.x | i.y << 8 | i.z << 16 | i.w << 24;
        }
    }
}
