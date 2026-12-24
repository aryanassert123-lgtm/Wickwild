using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>How much room a creature needs to stand somewhere.</summary>
    public struct CreatureBody
    {
        public int Reach;    // cells of free space needed on every side
        public int High;     // cells of free space needed above the ground
        public int Drop;     // blocks it dares to go down in one step
        public float Radius;
        public bool SandOnly;
    }

    /// <summary>
    /// Finds ways over the blocks for all creatures: round walls, up and down single steps, never into water, over a cliff
    /// or out of the home region. Every search spreads out from the creature, so a chosen goal can always be reached.
    /// The work is spread over frames, so that thinking never makes the game stutter.
    /// </summary>
    public sealed class CreaturePaths
    {
        public enum Aim { Stroll, Flee, Reach }

        const double Budget = 0.5; // milliseconds in a frame

        struct Node { public Vector3Int Cell; public int Parent; public float Cost; public bool Done; }
        class Wish { public Creature Who; public Aim Aim; public Vector3 About; public float Short; public int Limit; }

        static readonly Vector3Int[] Sides =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(0, 0, 1), new Vector3Int(-1, 0, 0), new Vector3Int(0, 0, -1),
            new Vector3Int(1, 0, 1), new Vector3Int(-1, 0, 1), new Vector3Int(-1, 0, -1), new Vector3Int(1, 0, -1),
        };

        readonly BlockWorld world;
        readonly Creatures herd;
        readonly LinkedList<Wish> waiting = new LinkedList<Wish>();
        readonly List<Node> nodes = new List<Node>();
        readonly Dictionary<Vector3Int, int> known = new Dictionary<Vector3Int, int>();
        readonly Dictionary<Vector3Int, float> prices = new Dictionary<Vector3Int, float>();
        readonly List<(float key, int node)> heap = new List<(float, int)>();
        readonly Dictionary<Vector2Int, Region> regions = new Dictionary<Vector2Int, Region>();
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        readonly Dictionary<Vector3Int, float> fits = new Dictionary<Vector3Int, float>();
        bool searching;
        Wish now;
        int best, looked;
        float bestScore;

        public CreaturePaths(BlockWorld blocks, Creatures owner)
        {
            world = blocks;
            herd = owner;
        }

        // ---------------------------------------------------------------- questions about places

        /// <summary>Region of a column, remembered in squares of two blocks because asking the land is slow.</summary>
        public Region RegionAt(Vector3 p)
        {
            var key = new Vector2Int(Mathf.FloorToInt(p.x) >> 1, Mathf.FloorToInt(p.z) >> 1);
            if (regions.TryGetValue(key, out Region region)) return region;
            if (regions.Count > 20000) regions.Clear();
            return regions[key] = world.RegionAt(new Vector3(key.x * 2 + 1f, p.y, key.y * 2 + 1f));
        }

        /// <summary>Extra cost of standing in this cell, or -1 when the body does not fit there.</summary>
        public float Stand(Vector3Int c, in CreatureBody body)
        {
            if (!searching) return Fit(c, body);
            // One search asks for the same cells many times.
            if (!fits.TryGetValue(c, out float cost)) fits[c] = cost = Fit(c, body);
            return cost;
        }

        float Fit(Vector3Int c, in CreatureBody body)
        {
            Block ground = world.BlockIn(c + Vector3Int.down);
            if (body.SandOnly ? ground != Block.Sand : !Kinds.IsGround((byte)ground)) return -1f;
            for (int y = 0; y < body.High; y++)
            {
                Block b = world.BlockIn(new Vector3Int(c.x, c.y + y, c.z));
                if (b == Block.Water || b.IsSolid()) return -1f;
            }
            float cost = 0f;
            for (int i = 0; i < (body.Reach > 0 ? 8 : 4); i++)
            {
                Vector3Int side = c + Sides[i];
                // One block up beside it is a step, more is a wall.
                if (body.Reach > 0) for (int y = 1; y < body.High; y++) if (world.SolidAt(new Vector3Int(side.x, side.y + y, side.z))) return -1f;
                if (world.SolidAt(side)) { cost += 0.15f; continue; }
                Block under = world.BlockIn(side + Vector3Int.down);
                if (under == Block.Water || world.BlockIn(side) == Block.Water) cost += 0.6f;
                else if (!under.IsSolid() && !world.SolidAt(side + Vector3Int.down * 2)) cost += body.Reach > 0 ? 1.5f : 0.7f;
            }
            return Mathf.Min(cost, 2f);
        }

        /// <summary>The cell to stand in when moving into this column from a given height. False when there is none.</summary>
        public bool Enter(int x, int z, int level, in CreatureBody body, out Vector3Int cell)
        {
            for (int y = level + 1; y >= level - body.Drop; y--)
            {
                cell = new Vector3Int(x, y, z);
                if (Stand(cell, body) < 0f) continue;
                if (y < level) // the way down must be open too
                {
                    bool open = true;
                    for (int up = y + body.High; up < level + body.High && open; up++) open = !world.SolidAt(new Vector3Int(x, up, z));
                    if (!open) continue;
                }
                return true;
            }
            cell = default;
            return false;
        }

        /// <summary>True when the creature can go straight from one place to another without touching anything.</summary>
        public bool Straight(Vector3 from, Vector3 to, Creature who)
        {
            CreatureBody body = who.Body;
            var way = new Vector3(to.x - from.x, 0f, to.z - from.z);
            float far = way.magnitude;
            if (far < 0.01f) return true;
            way /= far;
            Vector3 beside = new Vector3(way.z, 0f, -way.x) * body.Radius;
            Vector3Int at = world.CellAt(from + Vector3.up * 0.3f), left = at, right = at;
            int steps = Mathf.CeilToInt(far / 0.25f);
            for (int i = 1; i <= steps; i++)
            {
                Vector3Int c = world.CellAt(from + way * (far * i / steps));
                if (c.x != at.x || c.z != at.z)
                {
                    // Across a corner both cells beside it must be free as well.
                    if (c.x != at.x && c.z != at.z && (!Enter(c.x, at.z, at.y, body, out _) || !Enter(at.x, c.z, at.y, body, out _))) return false;
                    if (!Enter(c.x, c.z, at.y, body, out Vector3Int next) || !who.AtHome(world.CellCenter(next)) && who.AtHome(world.CellCenter(at))) return false;
                    at = next;
                }
                if (body.Reach > 0) continue;
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3Int edge = world.CellAt(from + way * (far * i / steps) + beside * s);
                    Vector3Int before = s < 0 ? left : right;
                    if (edge.x == before.x && edge.z == before.z && before.y == at.y) continue;
                    // Brushing past a step counts as a wall; steps are climbed squarely.
                    if ((edge.x != at.x || edge.z != at.z) && (world.SolidAt(new Vector3Int(edge.x, at.y, edge.z)) || !Enter(edge.x, edge.z, at.y, body, out _))) return false;
                    edge.y = at.y;
                    if (s < 0) left = edge; else right = edge;
                }
            }
            return Mathf.Abs(at.y - world.CellAt(to + Vector3.up * 0.3f).y) <= 0;
        }

        /// <summary>Nothing solid between two points.</summary>
        public bool Clear(Vector3 from, Vector3 to)
        {
            Vector3 gap = to - from;
            int steps = Mathf.CeilToInt(gap.magnitude / 0.4f);
            for (int i = 1; i < steps; i++) if (world.SolidAt(world.CellAt(from + gap * ((float)i / steps)))) return false;
            return true;
        }

        // ---------------------------------------------------------------- searching

        /// <summary>Asks for a way. The creature is told when it is found.</summary>
        public void Ask(Creature who, Aim aim, Vector3 about, float near = 0f)
        {
            Forget(who);
            var wish = new Wish { Who = who, Aim = aim, About = about, Short = near, Limit = aim == Aim.Stroll ? 170 : aim == Aim.Flee ? 260 : 520 };
            if (aim == Aim.Flee) waiting.AddFirst(wish); else waiting.AddLast(wish);
        }

        public void Forget(Creature who)
        {
            if (now != null && now.Who == who) now = null;
            for (var n = waiting.First; n != null;)
            {
                var next = n.Next;
                if (n.Value.Who == who) waiting.Remove(n);
                n = next;
            }
        }

        public void Work()
        {
            if (now == null && waiting.Count == 0) return;
            clock.Restart();
            searching = true;
            Search();
            searching = false;
            clock.Stop();
        }

        void Search()
        {
            while (clock.Elapsed.TotalMilliseconds < Budget)
            {
                if (now == null)
                {
                    if (waiting.Count == 0) return;
                    now = waiting.First.Value;
                    waiting.RemoveFirst();
                    if (now.Who == null) { now = null; continue; }
                    Begin();
                }
                if (now.Who == null) { now = null; continue; }
                if (!Spread()) Finish();
            }
        }

        void Begin()
        {
            nodes.Clear();
            known.Clear();
            prices.Clear();
            fits.Clear();
            heap.Clear();
            looked = 0;
            best = -1;
            bestScore = float.NegativeInfinity;
            Vector3Int start = world.CellAt(now.Who.Start + Vector3.up * 0.3f);
            nodes.Add(new Node { Cell = start, Parent = -1 });
            known[start] = 0;
            Push(Guess(start), 0);
        }

        float Guess(Vector3Int c)
        {
            if (now.Aim != Aim.Reach) return 0f;
            Vector3 gap = now.About - world.CellCenter(c);
            return (new Vector2(gap.x, gap.z).magnitude + Mathf.Abs(gap.y) * 0.5f) * 1.15f;
        }

        /// <summary>Looks at one more place. False when the search is over.</summary>
        bool Spread()
        {
            int i;
            do
            {
                if (heap.Count == 0 || looked >= now.Limit) return false;
                i = Pop();
            } while (nodes[i].Done);
            looked++;
            Node here = nodes[i];
            here.Done = true;
            nodes[i] = here;

            Creature who = now.Who;
            CreatureBody body = who.Body;
            Vector3 place = world.CellCenter(here.Cell);
            float score;
            if (now.Aim == Aim.Reach)
            {
                Vector3 gap = now.About - place;
                float left = new Vector2(gap.x, gap.z).magnitude;
                score = -left - Mathf.Abs(gap.y) * 0.5f;
                if (left <= now.Short + 0.4f && Mathf.Abs(gap.y) < 2f) { best = i; return false; }
            }
            else if (now.Aim == Aim.Flee) score = Mathf.Min(Vector3.Distance(place, now.About), 26f) * 1.3f - here.Cost * 0.3f + Random.value * 1.5f;
            else score = i == 0 ? -1000f : who.Rate(here.Cell, place, here.Cost) - (body.Reach > 0 ? Stand(here.Cell, body) * 3f : 0f); // level ground is nicer to rest on
            if (i != 0 && !who.AtHome(place)) score -= 500f; // only passing through
            if (score > bestScore && (i == 0 || now.Aim != Aim.Stroll || Good(here.Cell, place, who)))
            {
                bestScore = score;
                best = i;
            }

            int open = 0; // which of the four straight sides can be entered at the same height
            for (int s = 0; s < 8; s++)
            {
                Vector3Int to = here.Cell + Sides[s];
                // Corners are only cut where both sides are free and level.
                if (s >= 4 && ((open >> (s - 4) & 1) == 0 || (open >> ((s - 3) & 3) & 1) == 0)) continue;
                for (int up = 1; up >= -body.Drop; up--)
                {
                    if (s >= 4 && up != 0) continue;
                    var c = new Vector3Int(to.x, to.y + up, to.z);
                    float price = Price(c, who, body);
                    if (price < 0f) continue;
                    if (up > 0 && world.SolidAt(here.Cell + Vector3Int.up * body.High)) break; // no headroom to climb
                    if (up < 0 && world.SolidAt(new Vector3Int(to.x, to.y + body.High - 1, to.z))) break;
                    if (up == 0 && s < 4) open |= 1 << s;
                    float cost = here.Cost + (s >= 4 ? 1.414f : 1f) + (up > 0 ? 0.7f : up < 0 ? 0.35f * -up : 0f) + price;
                    if (known.TryGetValue(c, out int old))
                    {
                        if (nodes[old].Done || nodes[old].Cost <= cost) break;
                        nodes[old] = new Node { Cell = c, Parent = i, Cost = cost };
                        Push(cost + Guess(c), old);
                    }
                    else
                    {
                        known[c] = nodes.Count;
                        nodes.Add(new Node { Cell = c, Parent = i, Cost = cost });
                        Push(cost + Guess(c), nodes.Count - 1);
                    }
                    break;
                }
            }
            return true;
        }

        /// <summary>A good place to stay: well inside the region, and with room to turn round for long animals.</summary>
        bool Good(Vector3Int c, Vector3 place, Creature who)
        {
            for (int i = 0; i < 4; i++) if (!who.AtHome(place + (Vector3)Sides[i] * 3f)) return false;
            if (who.Body.Reach == 0) return true;
            for (int i = 0; i < 8; i++) if (world.SolidAt(c + Sides[i] * 2 + Vector3Int.up)) return false;
            return true;
        }

        float Price(Vector3Int c, Creature who, in CreatureBody body)
        {
            if (prices.TryGetValue(c, out float price)) return price;
            price = Stand(c, body);
            if (price >= 0f)
            {
                Vector3 place = world.CellCenter(c);
                if (!who.AtHome(place)) price = who.Astray ? price + 5f : -1f; // someone lost may walk back home
                if (price >= 0f)
                {
                    price += herd.Crowd(place, who);
                    if (now.Aim == Aim.Flee) price += Mathf.Max(0f, 6f - Vector3.Distance(place, now.About)) * 1.5f;
                }
            }
            return prices[c] = price;
        }

        void Finish()
        {
            Creature who = now.Who;
            Aim aim = now.Aim;
            now = null;
            var way = new List<Vector3>();
            for (int i = best; i > 0; i = nodes[i].Parent) way.Add(world.CellCenter(nodes[i].Cell) + Vector3.down * 0.5f);
            way.Reverse();
            who.TakeWay(way, aim);
        }

        void Push(float key, int node)
        {
            heap.Add((key, node));
            int i = heap.Count - 1;
            while (i > 0 && heap[(i - 1) / 2].key > heap[i].key)
            {
                (heap[i], heap[(i - 1) / 2]) = (heap[(i - 1) / 2], heap[i]);
                i = (i - 1) / 2;
            }
        }

        int Pop()
        {
            int node = heap[0].node, last = heap.Count - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            for (int i = 0; ;)
            {
                int a = i * 2 + 1, b = a + 1, least = i;
                if (a < last && heap[a].key < heap[least].key) least = a;
                if (b < last && heap[b].key < heap[least].key) least = b;
                if (least == i) return node;
                (heap[i], heap[least]) = (heap[least], heap[i]);
                i = least;
            }
        }
    }
}
