using Unity.Mathematics;

namespace Wickwild
{
    public enum TownKind { None, Camp, Village, Town, City }

    /// <summary>One place where people live. Everything about it follows from the seed, like the land itself.</summary>
    public struct Town
    {
        public int2 Middle;
        public int Kind, Radius;
        public int Side;         // the gate before which farms, forest and mine lie: 1 east, 2 south, 3 west, 4 north; 0 none
        public float Level; // the ground here is flat, at this height
        public uint Seed;
        public Region Region;

        public TownKind Is => (TownKind)Kind;

        /// <summary>Blocks outside the border; below zero is inside. Cities and towns are square with soft corners.</summary>
        public float Outside(float2 p)
        {
            float2 d = math.abs(p - Middle);
            float round = math.length(d);
            float body = (Kind >= (int)TownKind.Town ? math.max(math.max(d.x, d.y), round * 0.8f) : round) - Radius;
            return Side == 0 ? body : math.min(body, Before(p));
        }

        public const int Fields = 72, HalfWide = 33; // how far the land before the gate reaches

        /// <summary>From out and along to blocks from the middle, for the side of the farms.</summary>
        public int2 Turn(int outward, int along) => Side switch { 1 => new int2(outward, along), 2 => new int2(along, -outward), 3 => new int2(-outward, -along), _ => new int2(-along, outward) };

        /// <summary>How far a place is from the land before the gate; below zero on it.</summary>
        public float Before(float2 p)
        {
            if (Side == 0) return 999f;
            float2 d = p - Middle;
            float2 l = Side switch { 1 => d, 2 => new float2(-d.y, d.x), 3 => -d, _ => new float2(d.y, -d.x) }; // x out, y along
            return math.max(math.abs(l.x - (Radius - 4 + Fields * 0.5f)) - Fields * 0.5f, math.abs(l.y) - HalfWide);
        }
    }

    /// <summary>The few towns that matter for one piece of land.</summary>
    public struct TownSet
    {
        public Town A, B, C, D;
        public int Count;

        public Town this[int i] => i == 0 ? A : i == 1 ? B : i == 2 ? C : D;
        public void Add(in Town t)
        {
            if (Count == 0) A = t; else if (Count == 1) B = t; else if (Count == 2) C = t; else if (Count == 3) D = t; else return;
            Count++;
        }
    }

    /// <summary>Where towns are, how the land lies flat for them, and where their roads run.</summary>
    public static partial class LandShape
    {
        public const int TownCell = 460; // at most one town in each square of this size
        public const int Pitch = 26;     // from one street of a town to the next
        public const float Slope = 40f;  // how far around a town the land comes down to its level
        public const int WallAt = 90;    // from the middle of a city to its wall
        public const int TownWallAt = 60; // the same for a town

        static int RadiusOf(int kind) => kind == 1 ? 13 : kind == 2 ? 46 : kind == 3 ? 60 : 97;

        /// <summary>The town in one square of the map, or none.</summary>
        public static Town TownIn(int2 cell, int seed)
        {
            var town = new Town();
            uint h = math.hash(new int3(cell, seed + 401)), g = math.hash(new int3(cell, seed + 402));
            if (Unit(h) < 0.08f) return town;
            int2 middle = (int2)math.round(((float2)cell + 0.32f + 0.36f * new float2(Unit(g), Unit(g >> 16))) * TownCell);
            Column c = Raw(middle, seed);
            if (c.Land < 0.99f || c.Mount > 0.03f) return town;
            Region region = ZoneAt(middle, seed, out _);
            float luck = Unit(h >> 16);
            int kind = luck < 0.20f ? 1 : luck < 0.46f ? 2 : luck < 0.68f ? 3 : 4;
            if (region == Region.Cinderpeaks) kind = 1; // nobody builds a house there
            // What does not fit becomes something smaller.
            for (; kind > 0; kind--)
            {
                int radius = RadiusOf(kind);
                float sum = c.Top;
                bool flat = true;
                for (int i = 0; i < 12 && flat; i++)
                {
                    float a = i * 0.7854f;
                    Column e = Raw(middle + (i < 8 ? radius * 1.08f : radius * 0.55f) * new float2(math.cos(a), math.sin(a)), seed);
                    flat = e.Land > 0.97f && e.Mount < 0.08f && math.abs(e.Top - c.Top) < 4f + kind * 1.3f;
                    sum += e.Top;
                }
                if (!flat) continue;
                town.Kind = kind;
                town.Radius = kind == 3 ? radius + 7 : radius; // room for its wall
                town.Middle = middle;
                town.Level = math.round(sum / 13f);
                town.Seed = math.hash(new int3(cell, seed + 403)) | 1u;
                town.Region = region;
                if (kind >= 3)
                {
                    // The side with the best ground for farms. Where the sky is too near on all sides, they stay inside.
                    float most = 0f;
                    for (int side = 1; side <= 4; side++)
                    {
                        Town probe = town;
                        probe.Side = side;
                        float worth = 1f + 0.2f * Unit(math.hash(new int3(cell, seed + 410 + side)));
                        for (int i = 0; i < 9 && worth > 0f; i++)
                        {
                            Column e = Raw(middle + (float2)probe.Turn(town.Radius + 14 + i / 3 * 27, (i % 3 - 1) * 30), seed);
                            if (e.Land < 0.97f || e.Mount > 0.1f || math.abs(e.Top - town.Level) > 11f) worth = 0f;
                            else worth -= math.abs(e.Top - town.Level) * 0.01f;
                        }
                        if (worth > most) { most = worth; town.Side = side; }
                    }
                }
                return town;
            }
            return town;
        }

        /// <summary>The shape of the land with room made for towns.</summary>
        public static Column At(float2 p, int seed, in TownSet towns, in Unity.Collections.NativeArray<RoadSeg> roads, int count)
        {
            Column c = At(p, seed, towns);
            MakeRoom(ref c, p, roads, count);
            return c;
        }

        public static Column At(float2 p, int seed, in TownSet towns)
        {
            Column c = Raw(p, seed);
            for (int i = 0; i < towns.Count; i++)
            {
                Town t = towns[i];
                float w = 1f - math.smoothstep(5f, Slope, t.Outside(p));
                if (w <= 0f) continue;
                c.Top = math.lerp(c.Top, t.Level, w);
                c.Hills *= 1f - w;
                c.Mount *= 1f - w;
                c.Town = math.max(c.Town, w);
            }
            return c;
        }

        static bool InTown(float2 p, in TownSet towns, float around, out Town town)
        {
            for (int i = 0; i < towns.Count; i++)
            {
                town = towns[i];
                if (town.Outside(p) < around) return true;
            }
            town = default;
            return false;
        }

        /// <summary>How far a village road wanders from its straight line.</summary>
        public static int Wander(in Town t, int along, int road)
        {
            float phase = Unit(t.Seed >> (road * 5)) * 6.28f;
            return (int)math.round(3.4f * math.sin(along * 0.062f + phase) * math.saturate((math.abs(along) - 6) / 16f));
        }

        /// <summary>The middle of the castle, seen from the middle of its city.</summary>
        public static int2 CastleIn(in Town t) => new int2((t.Seed & 1) == 0 ? -52 : 52, (t.Seed & 2) == 0 ? -52 : 52);

        /// <summary>What lies on the ground of a town: 0 nothing, 1 lawn, 2 road, 3 trodden earth.</summary>
        public static int Floor(in Town t, int2 place)
        {
            int2 d = place - t.Middle, a = math.abs(d);
            float far = math.length(d);
            switch (t.Kind)
            {
                case 1: return far < 5.5f ? 3 : far < t.Radius ? 1 : 0;
                case 2:
                {
                    if (far < 9.5f) return 2;
                    bool east = math.abs(d.y - Wander(t, d.x, 0)) <= 1 && a.x < t.Radius + 10, north = math.abs(d.x - Wander(t, d.y, 1)) <= 1 && a.y < t.Radius + 10;
                    return east || north ? 3 : far < t.Radius ? 1 : 0;
                }
                default:
                {
                    bool city = t.Kind == 4;
                    if (t.Side > 0 && t.Before(place) < 0f && math.max(a.x, a.y) >= t.Radius - 2)
                    {
                        // The road runs through the farm land to its end.
                        int across = (t.Side & 1) == 1 ? a.y : a.x;
                        return across <= 3 ? 2 : 1;
                    }
                    int end = city ? 84 : 54, square = city ? 16 : 13;
                    if (a.x <= 3 && a.y < t.Radius + 14 || a.y <= 3 && a.x < t.Radius + 14) return 2; // the main roads lead out
                    int most = math.max(a.x, a.y);
                    if (most > end) return t.Outside(place) < 0 ? 1 : 0;
                    if (most <= square) return 2;
                    if (city)
                    {
                        if (most >= 80) return 2; // a road along the inside of the wall
                        int2 c = math.abs(d - CastleIn(t));
                        if (math.max(c.x, c.y) <= 23) return math.max(c.x, c.y) <= 17 ? 2 : 1;
                    }
                    int2 m = ((d % Pitch) + Pitch) % Pitch;
                    m = math.min(m, Pitch - m);
                    return m.x <= 1 || m.y <= 1 ? 2 : 1;
                }
            }
        }
    }
}
