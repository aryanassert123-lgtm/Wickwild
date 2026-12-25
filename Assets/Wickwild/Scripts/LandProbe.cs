using System.Collections.Generic;
using Unity.Burst;
using Unity.Mathematics;

namespace Wickwild
{
    /// <summary>
    /// Single questions about the land, asked from ordinary code. The rules in LandShape are heavy; compiled by Burst one
    /// answer takes a few millionths of a second instead of a few thousandths, which would be seen as a jerk.
    /// </summary>
    [BurstCompile]
    public static class LandProbe
    {
        [BurstCompile(CompileSynchronously = true)]
        static void Shape(in float2 p, int seed, in TownSet towns, out LandShape.Column column) => column = LandShape.At(p, seed, towns);

        [BurstCompile(CompileSynchronously = true)]
        static void Site(in int2 cell, int seed, out Town town) => town = LandShape.TownIn(cell, seed);

        static readonly Dictionary<int2, Town> sites = new Dictionary<int2, Town>();
        static int sitesFor = int.MinValue;

        /// <summary>The town in one square of the map. Found once, then remembered.</summary>
        public static Town TownIn(int2 cell, int seed)
        {
            if (sitesFor != seed) { sites.Clear(); sitesFor = seed; }
            if (sites.TryGetValue(cell, out Town town)) return town;
            Site(cell, seed, out town);
            return sites[cell] = town;
        }

        /// <summary>The towns whose ground reaches to within so many blocks of a place.</summary>
        public static TownSet Towns(float2 p, float around, int seed)
        {
            var set = new TownSet();
            int2 home = (int2)math.floor(p / LandShape.TownCell);
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            {
                Town t = TownIn(home + new int2(x, z), seed);
                if (t.Kind > 0 && t.Outside(p) < around * 1.42f + LandShape.Slope + 6f) set.Add(t);
            }
            return set;
        }

        [BurstCompile(CompileSynchronously = true)]
        static void Region(in float2 p, int seed, in int2 clear, out int region) => region = (int)LandShape.RegionAt(p, seed, clear);

        public static LandShape.Column At(float2 p, int seed)
        {
            Shape(p, seed, Towns(p, 0f, seed), out LandShape.Column c);
            return c;
        }

        public static Region RegionAt(float2 p, int seed, int2 clear)
        {
            Region(p, seed, clear, out int region);
            return (Region)region;
        }
    }
}
