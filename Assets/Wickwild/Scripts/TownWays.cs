using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// The ground of one town as a map of squares, and the search for ways over it. People like roads better than lawns.
    /// Searches run beside the game, a few at a time.
    /// </summary>
    public class TownWays : IDisposable
    {
        public const byte Wall = 0, House = 11, Road = 10, Lawn = 17;

        [BurstCompile(CompileSynchronously = true)]
        struct Search : IJob
        {
            [ReadOnly] public NativeArray<byte> Map;
            public int Size, From, To;
            public NativeList<int> Way;

            public void Execute()
            {
                var cost = new NativeArray<int>(Map.Length, Allocator.Temp);
                var from = new NativeArray<int>(Map.Length, Allocator.Temp);
                var heap = new NativeList<int2>(1024, Allocator.Temp);
                cost[From] = 1;
                from[From] = -1;
                Push(ref heap, new int2(Guess(From), From));
                int looked = 0;
                while (heap.Length > 0)
                {
                    int2 top = Pop(ref heap);
                    int at = top.y;
                    if (at == To) break;
                    if (top.x > cost[at] + Guess(at)) continue; // an older, longer way to the same place
                    if (++looked > 24000) return;
                    int x = at % Size, z = at / Size;
                    for (int i = 0; i < 8; i++)
                    {
                        int dx = i < 2 ? 1 - i * 2 : i < 4 ? 0 : (i & 1) * 2 - 1, dz = i < 2 ? 0 : i < 4 ? 5 - i * 2 : (i & 2) - 1;
                        int nx = x + dx, nz = z + dz;
                        if (nx < 0 || nz < 0 || nx >= Size || nz >= Size) continue;
                        int to = nz * Size + nx;
                        byte ground = Map[to];
                        if (ground == Wall) continue;
                        bool slant = dx != 0 && dz != 0;
                        if (slant && (Map[z * Size + nx] == Wall || Map[nz * Size + x] == Wall)) continue; // never round a corner through the wall
                        int sum = cost[at] + (slant ? ground * 14 / 10 : ground);
                        if (cost[to] != 0 && cost[to] <= sum) continue;
                        cost[to] = sum;
                        from[to] = at;
                        Push(ref heap, new int2(sum + Guess(to), to));
                    }
                }
                if (cost[To] == 0) return;
                for (int at = To; at >= 0; at = from[at]) Way.Add(at);
            }

            int Guess(int at)
            {
                int x = math.abs(at % Size - To % Size), z = math.abs(at / Size - To / Size);
                return 10 * math.max(x, z) + 4 * math.min(x, z);
            }

            static void Push(ref NativeList<int2> heap, int2 v)
            {
                heap.Add(v);
                int i = heap.Length - 1;
                while (i > 0 && heap[(i - 1) / 2].x > heap[i].x) { int up = (i - 1) / 2; (heap[i], heap[up]) = (heap[up], heap[i]); i = up; }
            }

            static int2 Pop(ref NativeList<int2> heap)
            {
                int2 top = heap[0];
                heap[0] = heap[heap.Length - 1];
                heap.RemoveAt(heap.Length - 1);
                for (int i = 0; ;)
                {
                    int a = i * 2 + 1, b = a + 1, least = i;
                    if (a < heap.Length && heap[a].x < heap[least].x) least = a;
                    if (b < heap.Length && heap[b].x < heap[least].x) least = b;
                    if (least == i) return top;
                    (heap[i], heap[least]) = (heap[least], heap[i]);
                    i = least;
                }
            }
        }

        class Wish { public Person Who; public Vector3 To; public int Number; public JobHandle Work; public NativeList<int> Way; }

        readonly Town town;
        readonly int half, size;
        NativeArray<byte> map;
        readonly Queue<Wish> waiting = new Queue<Wish>();
        readonly List<Wish> working = new List<Wish>();

        readonly BlockWorld world;
        int drawn; // squares of the map that are known already
        public bool Ready => drawn >= size * size;

        public TownWays(Town t, BlockWorld blocks)
        {
            town = t;
            world = blocks;
            half = t.Radius + (t.Side > 0 ? Town.Fields + 6 : 16);
            size = half * 2;
            map = new NativeArray<byte>(size * size, Allocator.Persistent);
        }

        /// <summary>Draws a part of the map each time it is called, so that arriving at a city is not felt.</summary>
        public void Draw()
        {
            Town t = town;
            int level = Mathf.RoundToInt(t.Level);
            for (int end = Mathf.Min(size * size, drawn + 3200); drawn < end; drawn++)
            {
                int x = drawn % size, z = drawn / size;
                var c = new int2(t.Middle.x - half + x, t.Middle.y - half + z);
                bool wall = world.IsBuilt(new Vector3Int(c.x, level, c.y)) || world.IsBuilt(new Vector3Int(c.x, level + 1, c.y));
                // Beyond the flat ground nobody of the town goes.
                int floor = t.Outside(c) < 3f ? LandShape.Floor(t, c) : -1;
                map[drawn] = wall || floor < 0 ? Wall : world.Carries(new Vector3Int(c.x, level - 1, c.y)) ? House : floor > 1 ? Road : Lawn;
            }
        }

        public void Dispose()
        {
            foreach (Wish w in working) { w.Work.Complete(); w.Way.Dispose(); }
            working.Clear();
            waiting.Clear();
            if (map.IsCreated) map.Dispose();
        }

        int Index(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x) - town.Middle.x + half, z = Mathf.FloorToInt(p.z) - town.Middle.y + half;
            return x < 0 || z < 0 || x >= size || z >= size ? -1 : z * size + x;
        }
        Vector3 Place(int i) => new Vector3(town.Middle.x - half + i % size + 0.5f, town.Level, town.Middle.y - half + i / size + 0.5f);

        public byte At(Vector3 p) { int i = Index(p); return i < 0 ? Wall : map[i]; }
        public bool Open(Vector3 p) => At(p) != Wall;

        /// <summary>Somebody built here while people live in the town. The searches in work are finished first.</summary>
        public void Block(Vector3 p)
        {
            int i = Index(p);
            if (i < 0) return;
            foreach (Wish w in working) w.Work.Complete();
            map[i] = Wall;
        }

        /// <summary>The free square nearest to a place.</summary>
        bool Near(Vector3 p, out int found)
        {
            found = -1;
            float best = 9f;
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                int i = Index(p + new Vector3(x, 0f, z));
                if (i < 0 || map[i] == Wall) continue;
                Vector3 d = Place(i) - p;
                float far = d.x * d.x + d.z * d.z;
                if (far >= best) continue;
                best = far;
                found = i;
            }
            return found >= 0;
        }

        /// <summary>A place on a road, for a walk without a goal.</summary>
        public bool Somewhere(System.Random luck, Vector3 about, float far, out Vector3 place)
        {
            place = about;
            for (int i = 0; i < 14; i++)
            {
                Vector3 p = about + new Vector3((float)(luck.NextDouble() * 2 - 1) * far, 0f, (float)(luck.NextDouble() * 2 - 1) * far);
                if (At(p) != Road && (i < 10 || At(p) != Lawn)) continue;
                place = new Vector3(Mathf.Floor(p.x) + 0.5f, town.Level, Mathf.Floor(p.z) + 0.5f);
                return true;
            }
            return false;
        }

        /// <summary>Asks for a way. Person.Follow gets the answer some frames later; null when there is none.</summary>
        public void Ask(Person who, Vector3 to) => waiting.Enqueue(new Wish { Who = who, To = to, Number = who.Wish });

        public void Step()
        {
            for (int i = working.Count - 1; i >= 0; i--)
            {
                Wish w = working[i];
                if (!w.Work.IsCompleted) continue;
                w.Work.Complete();
                if (w.Number == w.Who.Wish) w.Who.Follow(w.Way.Length > 0 ? Smooth(w) : null);
                w.Way.Dispose();
                working.RemoveAt(i);
            }
            while (working.Count < 4 && waiting.Count > 0)
            {
                Wish w = waiting.Dequeue();
                if (w.Number != w.Who.Wish) continue; // changed their mind
                if (!Near(w.Who.Place, out int from) || !Near(w.To, out int to)) { w.Who.Follow(null); continue; }
                w.Way = new NativeList<int>(256, Allocator.Persistent);
                w.Work = new Search { Map = map, Size = size, From = from, To = to, Way = w.Way }.Schedule();
                working.Add(w);
            }
            if (working.Count > 0) JobHandle.ScheduleBatchedJobs();
        }

        /// <summary>Leaves out corners that can be cut, so nobody walks in steps like a tower on a chess board.</summary>
        List<Vector3> Smooth(Wish w)
        {
            var way = new List<Vector3>();
            int at = w.Way.Length - 1; // the way comes back to front
            Vector3 here = w.Who.Place;
            while (at > 0)
            {
                int next = at - 1;
                byte ground = map[w.Way[at]];
                for (int far = Mathf.Max(0, at - 14); far < at - 1; far++)
                    if (Straight(here, Place(w.Way[far]), ground)) { next = far; break; }
                here = Place(w.Way[next]);
                way.Add(here);
                at = next;
            }
            way.Add(w.To);
            return way;
        }

        bool Straight(Vector3 a, Vector3 b, byte ground)
        {
            Vector3 way = b - a;
            way.y = 0f;
            float far = way.magnitude;
            Vector3 aside = far > 0.01f ? new Vector3(-way.z, 0f, way.x) / far * 0.34f : Vector3.zero;
            for (float t = 0f; t < far; t += 0.35f)
            {
                Vector3 p = a + way * (t / far);
                byte l = At(p + aside), r = At(p - aside);
                if (l == Wall || r == Wall || ground == Road && (l == Lawn || r == Lawn)) return false;
            }
            return true;
        }
    }
}
