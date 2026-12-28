namespace Wickwild
{
    /// <summary>
    /// Everything a cell can hold. The numbers are written into saved worlds, so never change them; only add new ones.
    /// Blocks are below 64, plants above.
    /// </summary>
    public enum Block : byte
    {
        Air = 0, Moss = 1, Soil = 2, Stone = 3, Sand = 4, Trunk = 5, CoralPuff = 6, GoldPuff = 7, Crystal = 8, Water = 9, Sprig = 10,
        EmberMoss = 11, Frost = 12, GloomMoss = 13,
        FrostStone = 14, GloomStone = 15, SunStone = 16, RedStone = 17,
        PineWood = 18, EmberWood = 19, GlowStem = 20, PalmWood = 21,
        PineLeaf = 22, AmberLeaf = 23, GlowCap = 24, PalmLeaf = 25, LilacPuff = 26,
        Ash = 27, CinderStone = 28, MagmaStone = 29, CharWood = 30,
        Planks = 31, Cobble = 32,

        TallGrass = 64, Flower = 65, EmberFern = 66, FrostReed = 67, GlowButton = 68, DryBrush = 69,
    }

    /// <summary>The kinds of land, each with its own ground, rock, trees, plants and creatures.</summary>
    public enum Region : byte { Puffwood, Emberwood, Frostfell, Glowmere, Sunflats, Cinderpeaks }

    /// <summary>Which family a kind of block belongs to. Usable from Burst jobs.</summary>
    public static class Kinds
    {
        public const int Count = 33, Plants = 64, End = 70;

        public static bool IsPlant(byte b) => b == (byte)Block.Sprig || b >= Plants;
        public static bool IsSolid(byte b) => b != 0 && b != (byte)Block.Water && !IsPlant(b);
        public static bool IsWood(byte b) => b == (byte)Block.Trunk || b >= (byte)Block.PineWood && b <= (byte)Block.PalmWood || b == (byte)Block.CharWood;
        public static bool IsLeaf(byte b) => b == (byte)Block.CoralPuff || b == (byte)Block.GoldPuff || b >= (byte)Block.PineLeaf && b <= (byte)Block.LilacPuff;
        public static bool IsGround(byte b) => IsSolid(b) && !IsWood(b) && !IsLeaf(b);
        public static bool IsRock(byte b) => b == (byte)Block.Stone || b >= (byte)Block.FrostStone && b <= (byte)Block.RedStone || b == (byte)Block.CinderStone || b == (byte)Block.MagmaStone || b == (byte)Block.Cobble;
        /// <summary>Soft ground cover that hangs over the soil under it.</summary>
        public static bool IsMossy(byte b) => b == (byte)Block.Moss || b >= (byte)Block.EmberMoss && b <= (byte)Block.GloomMoss;

        public static bool IsPlant(this Block b) => IsPlant((byte)b);
        public static bool IsSolid(this Block b) => IsSolid((byte)b);
        public static bool IsWood(this Block b) => IsWood((byte)b);
        public static bool IsLeaf(this Block b) => IsLeaf((byte)b);
        public static bool IsRock(this Block b) => IsRock((byte)b);
        public static bool IsMossy(this Block b) => IsMossy((byte)b);

        /// <summary>For meshing: 0 open, 1 hard edges, 2 leaves, 3 wood. Leaves and wood are drawn rounded.</summary>
        public static byte Family(byte b) => !IsSolid(b) ? (byte)0 : IsLeaf(b) ? (byte)2 : IsWood(b) ? (byte)3 : (byte)1;
    }
}
