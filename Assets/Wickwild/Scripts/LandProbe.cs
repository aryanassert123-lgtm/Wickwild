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
        static void Shape(in float2 p, int seed, out LandShape.Column column) => column = LandShape.At(p, seed);

        [BurstCompile(CompileSynchronously = true)]
        static void Region(in float2 p, int seed, in int2 clear, out int region) => region = (int)LandShape.RegionAt(p, seed, clear);

        public static LandShape.Column At(float2 p, int seed)
        {
            Shape(p, seed, out LandShape.Column c);
            return c;
        }

        public static Region RegionAt(float2 p, int seed, int2 clear)
        {
            Region(p, seed, clear, out int region);
            return (Region)region;
        }
    }
}
