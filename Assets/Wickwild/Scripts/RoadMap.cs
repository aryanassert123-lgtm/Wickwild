using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Wickwild
{
    /// <summary>One road from a town to a neighbour.</summary>
    public class Road
    {
        public Town From, To;
        public RoadSeg[] Way = { };  // empty when the sky between them is too wide
        public float2 Low, High;     // no part of it lies outside
        public JobHandle Work;
        public NativeList<RoadSeg> Making;
        public NativeArray<Town> Others;
        public bool Done;
        public float Long;           // blocks from end to end

        public void Finish()
        {
            if (Done) return;
            Work.Complete();
            Way = Making.AsArray().ToArray();
            Making.Dispose();
            Others.Dispose();
            Done = true;
            Low = new float2(1e9f);
            High = new float2(-1e9f);
            foreach (RoadSeg s in Way)
            {
                Low = math.min(Low, math.min(s.A, s.B));
                High = math.max(High, math.max(s.A, s.B));
                Long += math.distance(s.A, s.B);
            }
        }
    }

    /// <summary>
    /// Which towns are joined by roads. Two towns are neighbours when no third one is nearer to both, so there are no
    /// useless roads and nearly every town can be reached. Found on the way, beside the game, and remembered.
    /// </summary>
    public static class RoadMap
    {
        const float Longest = 1350f;
        const int Cells = 3; // how far around a town neighbours are looked for

        static readonly Dictionary<int4, Road> roads = new Dictionary<int4, Road>();
        static readonly Dictionary<int2, List<Road>> byTown = new Dictionary<int2, List<Road>>();
        static int madeFor = int.MinValue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear()
        {
            foreach (Road r in roads.Values) if (!r.Done) r.Finish();
            roads.Clear();
            byTown.Clear();
        }

        static int2 CellOf(in Town t) => (int2)math.floor((float2)t.Middle / LandShape.TownCell);

        /// <summary>All roads that begin or end in the town of one square of the map.</summary>
        public static List<Road> Of(int2 cell, int seed)
        {
            if (madeFor != seed) { Clear(); madeFor = seed; }
            if (byTown.TryGetValue(cell, out List<Road> list)) return list;
            byTown[cell] = list = new List<Road>();
            Town t = LandProbe.TownIn(cell, seed);
            if (t.Kind < 2) return list;
            var near = new List<Town>();
            for (int x = -Cells; x <= Cells; x++)
            for (int z = -Cells; z <= Cells; z++)
            {
                if (x == 0 && z == 0) continue;
                Town o = LandProbe.TownIn(cell + new int2(x, z), seed);
                if (o.Kind >= 2) near.Add(o);
            }
            foreach (Town o in near)
            {
                float far = math.distance(t.Middle, o.Middle);
                if (far > Longest) continue;
                bool joined = true;
                foreach (Town c in near) if (!c.Middle.Equals(o.Middle) && math.max(math.distance(c.Middle, t.Middle), math.distance(c.Middle, o.Middle)) < far) { joined = false; break; }
                if (!joined) continue;
                // The same road from both sides: the smaller square always comes first.
                int2 other = CellOf(o);
                bool first = cell.x < other.x || cell.x == other.x && cell.y < other.y;
                int4 key = first ? new int4(cell, other) : new int4(other, cell);
                if (!roads.TryGetValue(key, out Road road)) roads[key] = road = Begin(first ? t : o, first ? o : t, seed);
                list.Add(road);
            }
            return list;
        }

        static Road Begin(in Town a, in Town b, int seed)
        {
            var road = new Road { From = a, To = b, Making = new NativeList<RoadSeg>(512, Allocator.Persistent) };
            var others = new List<Town>();
            int2 low = math.min(CellOf(a), CellOf(b)) - 1, high = math.max(CellOf(a), CellOf(b)) + 1;
            for (int x = low.x; x <= high.x; x++)
            for (int z = low.y; z <= high.y; z++)
            {
                Town o = LandProbe.TownIn(new int2(x, z), seed);
                if (o.Kind > 0 && !o.Middle.Equals(a.Middle) && !o.Middle.Equals(b.Middle)) others.Add(o);
            }
            road.Others = new NativeArray<Town>(others.ToArray(), Allocator.Persistent);
            road.Work = new LandShape.Route { From = a, To = b, Others = road.Others, Seed = seed, Road = road.Making }.Schedule();
            // Before it is known, it may be anywhere in this area.
            road.Low = math.min((float2)a.Middle, b.Middle) - 340f;
            road.High = math.max((float2)a.Middle, b.Middle) + 340f;
            return road;
        }

        /// <summary>Starts on everything that may be needed soon.</summary>
        public static void Prepare(float2 p, int seed)
        {
            int2 home = (int2)math.floor(p / LandShape.TownCell);
            for (int x = -4; x <= 4; x++)
            for (int z = -4; z <= 4; z++) Of(home + new int2(x, z), seed);
            JobHandle.ScheduleBatchedJobs();
        }

        /// <summary>Every road that comes near a place.</summary>
        public static void Around(float2 p, float around, int seed, List<Road> found)
        {
            found.Clear();
            int2 home = (int2)math.floor(p / LandShape.TownCell);
            for (int x = -4; x <= 4; x++)
            for (int z = -4; z <= 4; z++)
                foreach (Road r in Of(home + new int2(x, z), seed))
                {
                    if (Misses(r, p, around)) continue;
                    if (!r.Done) { r.Finish(); if (Misses(r, p, around)) continue; }
                    if (r.Way.Length > 0 && !found.Contains(r)) found.Add(r);
                }
        }

        static bool Misses(Road r, float2 p, float around) => p.x < r.Low.x - around || p.y < r.Low.y - around || p.x > r.High.x + around || p.y > r.High.y + around;

        static readonly List<Road> some = new List<Road>();
        static readonly List<RoadSeg> pieces = new List<RoadSeg>();

        /// <summary>The pieces of road that one part of the land needs to know. The job that uses them throws them away.</summary>
        public static NativeArray<RoadSeg> Pieces(float2 middle, float half, int seed, out int count)
        {
            pieces.Clear();
            Around(middle, half + 26f, seed, some);
            float2 low = middle - half - 26f, high = middle + half + 26f;
            foreach (Road r in some)
                foreach (RoadSeg s in r.Way)
                    if (math.all(math.max(s.A, s.B) > low) && math.all(math.min(s.A, s.B) < high)) pieces.Add(s);
            count = pieces.Count;
            var array = new NativeArray<RoadSeg>(math.max(1, count), Allocator.Persistent, NativeArrayOptions.ClearMemory);
            for (int i = 0; i < count; i++) array[i] = pieces[i];
            return array;
        }
    }
}
