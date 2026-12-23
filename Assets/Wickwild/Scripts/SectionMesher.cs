using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Wickwild
{
    /// <summary>Turns 32 x 32 x 32 blocks of the endless world into a mesh, on another processor core.</summary>
    public static class SectionMesher
    {
        const int Size = LandShape.Size, Height = LandShape.Height;
        public const int P = Size + 2, CellCount = P * P * P;
        const int Reach = 8; // daylight reaches this far under a roof
        public const int Glow = 7; // blocks lit by a crystal

        internal static int Index(int x, int y, int z) => (x * P + z) * P + y;

        /// <summary>
        /// Copies a section and one block around it out of the nine pieces it touches, so the mesh can be made while
        /// the player goes on changing the world. Also works out how far daylight comes down in each column.
        /// </summary>
        [BurstCompile(CompileSynchronously = true)]
        public struct Gather : IJob
        {
            // Pieces in order: x - 1, x, x + 1, and for each of those z - 1, z, z + 1.
            [ReadOnly] public NativeArray<byte> B0, B1, B2, B3, B4, B5, B6, B7, B8;
            [ReadOnly] public NativeArray<short> T0, T1, T2, T3, T4, T5, T6, T7, T8;
            [ReadOnly] public NativeArray<short> U0, U1, U2, U3, U4, U5, U6, U7, U8;
            public int Low; // y of the lowest block in the section
            public NativeArray<byte> Cells;
            public NativeArray<float2> Light; // light falls down to x, and shines up from below to y
            public NativeList<float3> Crystals; // near enough to light this section

            NativeArray<byte> Blocks(int i) => i switch { 0 => B0, 1 => B1, 2 => B2, 3 => B3, 4 => B4, 5 => B5, 6 => B6, 7 => B7, _ => B8 };
            NativeArray<short> Tops(int i) => i switch { 0 => T0, 1 => T1, 2 => T2, 3 => T3, 4 => T4, 5 => T5, 6 => T6, 7 => T7, _ => T8 };
            NativeArray<short> Bottoms(int i) => i switch { 0 => U0, 1 => U1, 2 => U2, 3 => U3, 4 => U4, 5 => U5, 6 => U6, 7 => U7, _ => U8 };

            public void Execute()
            {
                const int W = Size + 2 + Reach * 2;
                var top = new NativeArray<float>(W * W, Allocator.Temp);
                var bottom = new NativeArray<float>(W * W, Allocator.Temp);
                Crystals.Clear();
                for (int px = 0; px < 3; px++)
                for (int pz = 0; pz < 3; pz++)
                {
                    NativeArray<byte> from = Blocks(px * 3 + pz);
                    NativeArray<short> t = Tops(px * 3 + pz), u = Bottoms(px * 3 + pz);
                    int ox = (px - 1) * Size, oz = (pz - 1) * Size;
                    for (int x = math.max(-1 - Reach, ox); x < math.min(Size + 1 + Reach, ox + Size); x++)
                    for (int z = math.max(-1 - Reach, oz); z < math.min(Size + 1 + Reach, oz + Size); z++)
                    {
                        int column = (x - ox) * Size + z - oz, w = (x + 1 + Reach) * W + z + 1 + Reach;
                        top[w] = t[column];
                        bottom[w] = u[column];
                        if (x >= -Glow && z >= -Glow && x < Size + Glow && z < Size + Glow)
                            for (int y = math.max(Low - Glow, u[column]); y < math.min(Low + Size + Glow, t[column]); y++)
                                if (from[column * Height + y] == (byte)Block.Crystal) Crystals.Add(new float3(x, y - Low, z) + 0.5f);
                        if (x < -1 || z < -1 || x > Size || z > Size) continue;
                        int first = math.max(Low - 1, 0), last = math.min(Low + Size, Height - 1), to = Index(x + 1, 0, z + 1);
                        for (int y = 0; y < P; y++) Cells[to + y] = 0;
                        NativeArray<byte>.Copy(from, column * Height + first, Cells, to + first - Low + 1, last - first + 1);
                    }
                }
                for (int x = 0; x < P; x++)
                for (int z = 0; z < P; z++)
                {
                    float2 best = new float2(9999f, -9999f);
                    for (int dx = -Reach; dx <= Reach; dx += 4)
                    for (int dz = -Reach; dz <= Reach; dz += 4)
                    {
                        int w = (x + Reach + dx) * W + z + Reach + dz;
                        float away = math.max(math.abs(dx), math.abs(dz)) * 0.7f;
                        best.x = math.min(best.x, top[w] + away);
                        best.y = math.max(best.y, bottom[w] - away);
                    }
                    Light[x * P + z] = best;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Vertex // the same 36 bytes as BlockWorld.Vertex
        {
            public float3 Position;
            public uint Normal, Color;
            public half U, V, Id, Ao;
            public uint Edges, Corner;
        }

        public const int HardVertices = 0, HardIndices = 1, LitFaces = 2, SeeThrough = 3, InfoSize = 5;

        [BurstCompile(CompileSynchronously = true)]
        public struct Build : IJob
        {
            [ReadOnly] public NativeArray<byte> Cells;
            [ReadOnly] public NativeArray<float2> Light;
            [ReadOnly] public NativeList<float3> Crystals;
            [ReadOnly] public NativeArray<float4> Look; // per block: linear colour, material id
            public int3 Origin;
            public NativeList<Vertex> Vertices;
            public NativeList<int> Indices;
            public NativeList<float3> Hard; // positions only, for physics
            public NativeArray<int> Info;

            bool Solid(int i) => Kinds.IsSolid(Cells[i]);

            public void Execute()
            {
                Vertices.Clear(); Indices.Clear(); Hard.Clear();
                int lit = 0;
                for (int x = 1; x <= Size; x++)
                for (int z = 1; z <= Size; z++)
                for (int y = 1; y <= Size; y++)
                {
                    int here = Index(x, y, z);
                    if (Solid(here)) for (int f = 0; f < 6; f++) AddFace(new int3(x, y, z), here, f, ref lit);
                }
                Info[HardVertices] = Vertices.Length;
                Info[HardIndices] = Indices.Length;
                for (int x = 1; x <= Size; x++)
                for (int z = 1; z <= Size; z++)
                for (int y = 1; y <= Size; y++)
                {
                    int here = Index(x, y, z);
                    byte kind = Cells[here];
                    if (kind == 0) continue;
                    var cell = new int3(x, y, z) - 1;
                    if (Kinds.IsPlant(kind))
                    {
                        byte ground = Cells[here - 1];
                        Greenery.Grow(ref Vertices, ref Indices, cell, cell + Origin, kind, Look[Kinds.IsMossy(ground) ? ground : (byte)Block.Moss].xyz);
                        lit++;
                    }
                    else if (Kinds.IsLeaf(kind))
                    {
                        for (int f = 0; f < 6; f++)
                        {
                            int front = here + ((f & 1) == 0 ? 1 : -1) * (f < 2 ? P * P : f < 4 ? 1 : P);
                            if (f == 3 || Solid(front)) continue;
                            int3 n = 0;
                            n[f >> 1] = (f & 1) == 0 ? 1 : -1;
                            Greenery.Leaves(ref Vertices, ref Indices, (float3)cell + 0.5f + (float3)n * 0.45f, n, cell + Origin, f, kind, Look[kind].xyz, 1f);
                        }
                    }
                }
                Info[LitFaces] = lit;
                ulong through = FindOpenings();
                Info[SeeThrough] = (int)(through & 0x3ffff);
                Info[SeeThrough + 1] = (int)(through >> 18);
            }

            /// <summary>
            /// Which sides of the section are joined by open space: bit a * 6 + b says that one can look in through
            /// side a and out through side b. Sides are +x -x +y -y +z -z.
            /// </summary>
            ulong FindOpenings()
            {
                var seen = new NativeArray<bool>(Size * Size * Size, Allocator.Temp);
                var stack = new NativeList<int>(4096, Allocator.Temp);
                ulong through = 0;
                for (int start = 0; start < seen.Length; start++)
                {
                    int sx = start / (Size * Size), sz = start / Size % Size, sy = start % Size;
                    if (sx % (Size - 1) != 0 && sz % (Size - 1) != 0 && sy % (Size - 1) != 0) continue; // only space that touches a side matters
                    if (seen[start] || Solid(Index(sx + 1, sy + 1, sz + 1))) continue;
                    seen[start] = true;
                    stack.Add(start);
                    uint sides = 0;
                    while (stack.Length > 0)
                    {
                        int i = stack[stack.Length - 1];
                        stack.RemoveAt(stack.Length - 1);
                        var c = new int3(i / (Size * Size), i % Size, i / Size % Size);
                        for (int f = 0; f < 6; f++)
                        {
                            int3 n = c;
                            n[f >> 1] += (f & 1) == 0 ? 1 : -1;
                            if (n[f >> 1] < 0 || n[f >> 1] >= Size) { sides |= 1u << f; continue; }
                            int next = (n.x * Size + n.z) * Size + n.y;
                            if (seen[next] || Solid(Index(n.x + 1, n.y + 1, n.z + 1))) continue;
                            seen[next] = true;
                            stack.Add(next);
                        }
                    }
                    for (int a = 0; a < 6; a++) if ((sides >> a & 1) != 0) through |= (ulong)sides << (a * 6);
                }
                return through;
            }

            uint Open(int beside, int front) => Solid(beside) || Solid(beside + front) ? 0u : 255u;

            void AddFace(int3 c, int here, int f, ref int lit)
            {
                const int StepX = P * P, StepZ = P;
                int axis = f >> 1, sign = (f & 1) == 0 ? 1 : -1;
                int front = here + sign * (axis == 0 ? StepX : axis == 1 ? 1 : StepZ), sn = front - here;
                if (Solid(front)) return;
                int3 n = 0, u = 0, v = 0;
                n[axis] = sign;
                u[axis == 0 ? 2 : 0] = 1;
                v[axis == 1 ? 2 : 1] = 1;
                int su = axis == 0 ? StepZ : StepX, sv = axis == 1 ? StepZ : 1;

                float2 light = Light[(c.x + n.x) * P + c.z + n.z];
                float height = c.y + n.y - 1 + Origin.y;
                float day = math.saturate(math.max(1f - (light.x - height) / 10f, 1f - (height - light.y) / 10f));
                if (day > 0.02f) lit++;

                float4 look = Look[Cells[here]];
                byte family = Kinds.Family(Cells[here]);
                int3 w = c - 1 + Origin;
                float shade = 0.94f + 0.12f * math.frac(math.sin(math.dot(new float3(w.x & 1023, w.y, w.z & 1023), new float3(12.99f, 37.7f, 78.23f))) * 437.58f);
                uint color = LandShape.PackColor(look.xyz * shade, day), normal = LandShape.Pack(n);
                uint edges = Open(here - su, sn) | Open(here + su, sn) << 8 | Open(here - sv, sn) << 16 | Open(here + sv, sn) << 24;
                float3 origin = c - 1 + math.max(n, 0);
                int first = here + (sign > 0 ? sn : 0), s = Vertices.Length;
                int4 dark = 0;
                float3 middle = origin + (float3)(u + v) * 0.5f;
                bool shine = false;
                if (day < 0.7f) for (int i = 0; i < Crystals.Length && !shine; i++) shine = math.distancesq(Crystals[i], middle) < Glow * Glow;
                for (int i = 0; i < 4; i++)
                {
                    int cu = i == 1 || i == 2 ? 1 : 0, cv = i >= 2 ? 1 : 0;
                    int a = cu == 1 ? su : -su, b = cv == 1 ? sv : -sv;
                    bool sideA = Solid(front + a), sideB = Solid(front + b);
                    dark[i] = sideA && sideB ? 3 : (sideA ? 1 : 0) + (sideB ? 1 : 0) + (Solid(front + a + b) ? 1 : 0);
                    int corner = first + cu * su + cv * sv;
                    float3 sum = 0f;
                    int solids = 0;
                    bool same = family > 1;
                    for (int k = 0; k < 8; k++)
                    {
                        var d = new int3(k & 1, (k >> 1) & 1, (k >> 2) & 1);
                        byte there = Kinds.Family(Cells[corner - d.x * StepX - d.y - d.z * StepZ]);
                        if (there == 0) { sum += 0.5f - (float3)d; continue; }
                        solids++;
                        same &= there == family;
                    }
                    float3 place = origin + (float3)u * cu + (float3)v * cv;
                    Hard.Add(place); // physics keeps plain blocks, so walking feels the same everywhere
                    if (same) place += Greenery.Shift(solids, sum, (int3)place + Origin, family);
                    uint glow = shine ? GlowAt(place, n) : 0u;
                    Vertices.Add(new Vertex
                    {
                        Position = place,
                        Normal = normal | glow << 24, Color = color,
                        U = (half)cu, V = (half)cv, Id = (half)look.w, Ao = (half)(1f - dark[i] / 3f),
                        Edges = edges,
                        Corner = math.lengthsq(sum) < 0.001f ? 0u : LandShape.Pack(math.normalize(sum)),
                    });
                }
                // Split along the brighter diagonal so corner shading interpolates evenly.
                bool even = dark.x + dark.z <= dark.y + dark.w, flip = math.dot(math.cross((float3)u, (float3)v), n) < 0f;
                Triangle(s, even ? 0 : 1, even ? 1 : 2, even ? 2 : 3, flip);
                Triangle(s, even ? 0 : 1, even ? 2 : 3, even ? 3 : 0, flip);
            }

            uint GlowAt(float3 p, float3 n)
            {
                float sum = 0f;
                for (int i = 0; i < Crystals.Length; i++)
                {
                    float3 d = Crystals[i] - p;
                    float near = math.saturate(1f - math.length(d) / Glow);
                    if (near > 0f && math.dot(d, n) > -0.6f) sum += near * near;
                }
                return (uint)math.round(math.saturate(sum) * 127f);
            }

            void Triangle(int s, int a, int b, int c, bool flip)
            {
                Indices.Add(s + a);
                Indices.Add(s + (flip ? c : b));
                Indices.Add(s + (flip ? b : c));
            }
        }
    }
}
