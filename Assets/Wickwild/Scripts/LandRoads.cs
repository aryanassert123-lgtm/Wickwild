using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Wickwild
{
    /// <summary>A short straight piece of a road or bridge.</summary>
    public struct RoadSeg
    {
        public float2 A, B;
        public float Ha, Hb;     // height of the surface at both ends
        public float Sa, Sb;     // blocks from the beginning of the bridge
        public float Long;       // length of the whole bridge
        public byte Kind;        // 0 on the ground, 1 a bridge of wood, 2 a bridge of stone
        public byte Paved;       // stone instead of earth

        /// <summary>How far a place is from the middle of it, and where along it.</summary>
        public float Off(float2 p, out float along)
        {
            float2 d = B - A;
            along = math.saturate(math.dot(p - A, d) / math.max(math.lengthsq(d), 0.0001f));
            return math.distance(p, A + d * along);
        }
    }

    /// <summary>Roads from town to town: how they find their way, how the land makes room, and the bridges over the sky.</summary>
    public static partial class LandShape
    {
        const float WoodenTo = 140f;       // longer bridges are made of stone
        public const float LongestBridge = 300f;

        /// <summary>Where the street of a town leaves it on the side of another place.</summary>
        public static float2 Exit(in Town t, float2 towards, out float2 way)
        {
            float2 d = towards - t.Middle;
            bool east = math.abs(d.x) > math.abs(d.y);
            int sign = (east ? d.x : d.y) >= 0f ? 1 : -1, out_ = t.Radius + (t.Kind == 2 ? 8 : t.Side == (east ? sign > 0 ? 1 : 3 : sign > 0 ? 4 : 2) ? Town.Fields + 2 : 12);
            int bend = t.Kind == 2 ? Wander(t, sign * out_, east ? 0 : 1) : 0;
            way = east ? new float2(sign, 0) : new float2(0, sign);
            return (float2)t.Middle + 0.5f + (east ? new float2(sign * out_, bend) : new float2(bend, sign * out_));
        }

        /// <summary>Finds the way between two towns: round mountains and other towns, over the sky where it is narrow.</summary>
        [BurstCompile(CompileSynchronously = true)]
        public struct Route : IJob
        {
            public Town From, To;
            [ReadOnly] public NativeArray<Town> Others;
            public int Seed;
            public NativeList<RoadSeg> Road;

            const int Step = 16;
            const float Fine = 4f;

            struct Spot { public float Land, Top, Rough; public bool Known; }

            public void Execute()
            {
                float2 a = Exit(From, To.Middle, out float2 wayA), b = Exit(To, From.Middle, out float2 wayB);
                float2 a2 = a + wayA * 22f, b2 = b + wayB * 22f; // straight out of the gate first
                int2 low = (int2)math.floor(math.min(a2, b2) / Step) - 20, high = (int2)math.ceil(math.max(a2, b2) / Step) + 20, size = high - low + 1;
                int n = size.x * size.y;
                var spots = new NativeArray<Spot>(n, Allocator.Temp);
                var cost = new NativeArray<float>(n, Allocator.Temp);
                var from = new NativeArray<int>(n, Allocator.Temp);
                var heap = new NativeList<float2>(2048, Allocator.Temp);
                int start = Index((int2)math.round(a2 / Step) - low, size), end = Index((int2)math.round(b2 / Step) - low, size);
                for (int i = 0; i < n; i++) cost[i] = float.MaxValue;
                cost[start] = 0f;
                from[start] = -1;
                Push(ref heap, new float2(0f, start));
                float2 goal = Place(end, low, size);
                while (heap.Length > 0)
                {
                    float2 top = Pop(ref heap);
                    int at = (int)top.y;
                    if (at == end) break;
                    float2 p = Place(at, low, size);
                    if (top.x > cost[at] + math.distance(p, goal) + 0.5f) continue;
                    Spot here = Look(ref spots, at, p);
                    for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x == 0 && z == 0) continue;
                        int2 c = new int2(at % size.x + x, at / size.x + z);
                        if (c.x < 0 || c.y < 0 || c.x >= size.x || c.y >= size.y) continue;
                        int to = Index(c, size);
                        float2 q = Place(to, low, size);
                        Spot there = Look(ref spots, to, q);
                        float far = math.length(new float2(x, z)) * Step;
                        bool sky = there.Land < 0.95f || here.Land < 0.95f;
                        float price = far * (sky ? 5.5f : 1f + there.Rough) + (sky ? 0f : math.abs(there.Top - here.Top) * 3.2f);
                        float sum = cost[at] + price;
                        if (sum >= cost[to]) continue;
                        cost[to] = sum;
                        from[to] = at;
                        Push(ref heap, new float2(sum + math.distance(q, goal), to));
                    }
                }
                if (cost[end] == float.MaxValue) return;

                // ---- a point every few blocks
                var rough = new NativeList<float2>(256, Allocator.Temp);
                rough.Add(b);
                for (int at = end; at >= 0; at = from[at]) rough.Add(at == end ? b2 : from[at] < 0 ? a2 : Place(at, low, size));
                rough.Add(a);
                var line = new NativeList<float2>(1024, Allocator.Temp);
                for (int i = rough.Length - 1; i > 0; i--)
                {
                    float far = math.distance(rough[i], rough[i - 1]);
                    int parts = math.max(1, (int)math.round(far / Fine));
                    for (int k = 0; k < parts; k++) line.Add(math.lerp(rough[i], rough[i - 1], (float)k / parts));
                }
                line.Add(b);
                Soften(ref line, default, 14);

                // ---- where there is no ground: straight across
                int m = line.Length;
                var span = new NativeArray<int>(m, Allocator.Temp); // number of the bridge, 0 on the ground
                int bridges = 0;
                for (int i = 0; i < m; i++)
                {
                    if (i < 3 || i > m - 5 || Raw(line[i], Seed).Land > 0.985f) continue; // the ends belong to the towns
                    int first = math.max(3, i - 2), last = i;
                    float least = 1f;
                    // A narrow strip of land in between belongs to the same bridge.
                    for (int k = i; k < m && k < last + 6; k++) { float land = Raw(line[k], Seed).Land; least = math.min(least, land); if (land <= 0.985f) last = k; }
                    if (least > 0.4f) { i = last; continue; } // only a dip at the edge, there is still ground
                    last = math.max(i, math.min(m - 4, last + 2));
                    float2 p0 = line[first], p1 = line[last];
                    if (last <= first || math.distance(p0, p1) > LongestBridge) return; // too wide: no road here
                    bridges++;
                    for (int k = first; k <= last; k++) { line[k] = math.lerp(p0, p1, (float)(k - first) / (last - first)); span[k] = bridges; }
                    i = last;
                }
                Soften(ref line, span, 6);

                // ---- heights: the land, without its bumps
                var high1 = new NativeArray<float>(m, Allocator.Temp);
                for (int i = 0; i < m; i++)
                {
                    Column c = Raw(line[i], Seed);
                    float t0 = 1f - math.smoothstep(5f, Slope, From.Outside(line[i])), t1 = 1f - math.smoothstep(5f, Slope, To.Outside(line[i]));
                    high1[i] = math.lerp(math.lerp(c.Top, From.Level, t0), To.Level, t1);
                }
                high1[0] = From.Level;
                high1[m - 1] = To.Level;
                for (int round = 0; round < 40; round++)
                {
                    float was = high1[0];
                    for (int i = 1; i < m - 1; i++)
                    {
                        float now = high1[i];
                        if (span[i] == 0) high1[i] = (was + now * 2f + high1[i + 1]) * 0.25f;
                        was = now;
                    }
                }
                for (int i = 0; i < m;)
                {
                    if (span[i] == 0) { i++; continue; }
                    int last = i;
                    while (last + 1 < m && span[last + 1] == span[i]) last++;
                    float h0 = high1[math.max(0, i - 1)], h1 = high1[math.min(m - 1, last + 1)];
                    for (int k = i; k <= last; k++) high1[k] = math.lerp(h0, h1, (float)(k - i + 1) / (last - i + 2));
                    i = last + 1;
                }

                bool paved = From.Kind >= 3 && To.Kind >= 3;
                for (int i = 0; i + 1 < m; i++)
                {
                    var seg = new RoadSeg { A = line[i], B = line[i + 1], Ha = high1[i], Hb = high1[i + 1], Paved = (byte)(paved ? 1 : 0) };
                    int number = span[i] != 0 && span[i] == span[i + 1] ? span[i] : 0;
                    if (number != 0)
                    {
                        int first = i, last = i + 1;
                        while (first > 0 && span[first - 1] == number) first--;
                        while (last + 1 < m && span[last + 1] == number) last++;
                        seg.Long = math.distance(line[first], line[last]);
                        seg.Sa = math.distance(line[first], line[i]);
                        seg.Sb = math.distance(line[first], line[i + 1]);
                        seg.Kind = (byte)(seg.Long <= WoodenTo && !paved ? 1 : 2);
                    }
                    Road.Add(seg);
                }
            }

            static int Index(int2 c, int2 size) => c.y * size.x + c.x;
            static float2 Place(int i, int2 low, int2 size) => (float2)(low + new int2(i % size.x, i / size.x)) * Step;

            Spot Look(ref NativeArray<Spot> spots, int i, float2 p)
            {
                Spot s = spots[i];
                if (s.Known) return s;
                Column c = Raw(p, Seed);
                s = new Spot { Known = true, Land = c.Land, Top = c.Top, Rough = 9f * c.Mount + 2.2f * c.Hills };
                for (int k = 0; k < Others.Length; k++) if (Others[k].Outside(p) < 16f) s.Rough += 14f;
                if (From.Outside(p) < 10f || To.Outside(p) < 10f) s.Rough += 6f;
                return spots[i] = s;
            }

            /// <summary>Takes the corners out of a line. Its ends and the bridges stay where they are.</summary>
            static void Soften(ref NativeList<float2> line, NativeArray<int> still, int rounds)
            {
                for (int round = 0; round < rounds; round++)
                {
                    float2 was = line[0];
                    for (int i = 1; i < line.Length - 1; i++)
                    {
                        float2 now = line[i];
                        if (i > 5 && i < line.Length - 6 && !(still.IsCreated && still[i] != 0)) line[i] = (was + now * 2f + line[i + 1]) * 0.25f;
                        was = now;
                    }
                }
            }

            static void Push(ref NativeList<float2> heap, float2 v)
            {
                heap.Add(v);
                int i = heap.Length - 1;
                while (i > 0 && heap[(i - 1) / 2].x > heap[i].x) { int up = (i - 1) / 2; float2 t = heap[i]; heap[i] = heap[up]; heap[up] = t; i = up; }
            }

            static float2 Pop(ref NativeList<float2> heap)
            {
                float2 top = heap[0];
                heap[0] = heap[heap.Length - 1];
                heap.RemoveAt(heap.Length - 1);
                for (int i = 0; ;)
                {
                    int a = i * 2 + 1, b = a + 1, least = i;
                    if (a < heap.Length && heap[a].x < heap[least].x) least = a;
                    if (b < heap.Length && heap[b].x < heap[least].x) least = b;
                    if (least == i) return top;
                    float2 t = heap[i]; heap[i] = heap[least]; heap[least] = t;
                    i = least;
                }
            }
        }

        // ---------------------------------------------------------------- what the land does for a road

        /// <summary>The nearest piece of road on the ground; far away when there is none.</summary>
        static float RoadAt(float2 p, in NativeArray<RoadSeg> roads, int count, out float height, out bool paved)
        {
            float best = 1e6f;
            height = 0f;
            paved = false;
            for (int i = 0; i < count; i++)
            {
                RoadSeg s = roads[i];
                if (s.Kind != 0) continue;
                float off = s.Off(p, out float along);
                if (off >= best) continue;
                best = off;
                height = math.lerp(s.Ha, s.Hb, along);
                paved = s.Paved != 0;
            }
            return best;
        }

        static void MakeRoom(ref Column c, float2 p, in NativeArray<RoadSeg> roads, int count)
        {
            if (count == 0 || c.Land < 0.5f) return;
            float off = RoadAt(p, roads, count, out float height, out _), w = 1f - math.smoothstep(4.5f, 17f, off);
            if (w <= 0f) return;
            c.Top = math.lerp(c.Top, height, w);
            c.Hills *= 1f - w;
            c.Mount *= 1f - w;
            c.Town = math.max(c.Town, w);
        }

        /// <summary>The nearest piece of bridge over a place.</summary>
        static bool BridgeAt(float2 p, in NativeArray<RoadSeg> roads, int count, float wide, out float off, out float height, out float s, out RoadSeg bridge)
        {
            off = wide;
            height = s = 0f;
            bridge = default;
            for (int i = 0; i < count; i++)
            {
                RoadSeg seg = roads[i];
                if (seg.Kind == 0) continue;
                float d = seg.Off(p, out float along);
                // Open at both ends, so the railing does not close them.
                if (d >= off || along <= 0f && seg.Sa <= 0.01f || along >= 1f && seg.Sb >= seg.Long - 0.01f) continue;
                off = d;
                height = math.lerp(seg.Ha, seg.Hb, along);
                s = math.lerp(seg.Sa, seg.Sb, along);
                bridge = seg;
            }
            return off < wide;
        }
    }
}
