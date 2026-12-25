using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>What a look into the world ended on.</summary>
    public struct BlockHit
    {
        public Vector3Int Cell, Normal; // the normal is zero when the look started inside the block
        public Vector3 Point;           // world space
        public Block Block;             // Air for a plant
        public bool IsPlant;
    }

    /// <summary>Changing the world while playing: aiming, breaking, placing, plants and felling trees.</summary>
    public partial class BlockWorld
    {
        const byte NoPlant = 0, Weed = 1; // any other number is a Block

        byte[,,] plants;
        HashSet<Vector3Int> only; // while set, only these cells count as solid
        readonly HashSet<Vector3Int> placed = new HashSet<Vector3Int>(); // built by hand, so never part of a tree
        readonly List<Vector2Int> waitingChunks = new List<Vector2Int>();
        readonly List<Vector2Int> urgentChunks = new List<Vector2Int>();

        // ---- what stands here without being made of blocks: the walls of houses, and the ground that carries them
        readonly HashSet<Vector3Int> built = new HashSet<Vector3Int>(), under = new HashSet<Vector3Int>();

        public void AddBuilt(List<Vector3Int> walls, int fromWall, List<Vector3Int> ground, int fromGround)
        {
            for (int i = fromWall; i < walls.Count; i++) built.Add(walls[i]);
            for (int i = fromGround; i < ground.Count; i++) under.Add(ground[i]);
        }
        public void RemoveBuilt(List<Vector3Int> walls, List<Vector3Int> ground)
        {
            foreach (Vector3Int c in walls) built.Remove(c);
            foreach (Vector3Int c in ground) under.Remove(c);
        }
        /// <summary>A wall of a house and not a block.</summary>
        public bool IsBuilt(Vector3Int c) => built.Contains(c);
        /// <summary>This block carries a house and stays where it is.</summary>
        public bool Carries(Vector3Int c) => under.Contains(c);

        public bool InBounds(Vector3Int c) => Inside(c.x, c.y, c.z);
/// <summary>No block stands between two places.</summary>
        public bool Free(Vector3 from, Vector3 to)
        {
            float far = Vector3.Distance(from, to);
            for (float t = 0.4f; t < far - 0.4f; t += 0.4f) if (SolidAt(CellAt(Vector3.Lerp(from, to, t / far)))) return false;
            return true;
        }
        public Block BlockIn(Vector3Int c) => Get(c.x, c.y, c.z);
        public bool PlantAt(Vector3Int c) => Inside(c.x, c.y, c.z) && PlantIn(c) != NoPlant;
        public Vector3 CellCenter(Vector3Int c) => transform.TransformPoint(c + Vector3.one * 0.5f);

        // ---------------------------------------------------------------- plants

        int CellSeed(int x, int y, int z) => unchecked((x * 73856093) ^ (y * 19349663) ^ (z * 83492791) ^ (seed * 486187739));

        void GrowPlants()
        {
            plants = new byte[SizeX, SizeY, SizeZ];
            var random = new System.Random(seed + 1);
            for (int x = 0; x < SizeX; x++)
            for (int y = 1; y < SizeY; y++)
            for (int z = 0; z < SizeZ; z++)
            {
                Block ground = blocks[x, y - 1, z], here = blocks[x, y, z];
                if (ground == Block.Sand && here == Block.Water && random.NextDouble() < 0.3) plants[x, y, z] = Weed;
                if (ground.IsMossy() && here == Block.Air && random.NextDouble() < sprigDensity)
                    plants[x, y, z] = LandShape.PlantFor(IslandRegion(x, z), new Unity.Mathematics.int2(x, z), Mathf.Repeat(CellSeed(x, y, z) * 0.00137f, 1f));
            }
        }

        public bool CanPlant(Vector3Int c, Block plant = Block.Sprig)
        {
            Block ground = Get(c.x, c.y - 1, c.z);
            return Inside(c.x, c.y, c.z) && BlockIn(c) == Block.Air && !PlantAt(c) && (ground.IsMossy() || ground == Block.Soil || ground == Block.Ash || ground == Block.Sand && plant == Block.DryBrush);
        }

        public bool PlacePlant(Vector3Int c, Block plant)
        {
            if (!plant.IsPlant() || !CanPlant(c, plant)) return false;
            SetPlant(c, (byte)plant);
            Remember(c);
            Redraw(c);
            return true;
        }

        /// <summary>Which plant stands here; Air for none.</summary>
        public Block PlantOf(Vector3Int c)
        {
            byte plant = Inside(c.x, c.y, c.z) ? PlantIn(c) : NoPlant;
            return plant == Weed ? Block.Sprig : (Block)plant;
        }

        public bool PickPlant(Vector3Int c)
        {
            if (!PlantAt(c)) return false;
            SetPlant(c, NoPlant);
            Remember(c);
            Redraw(c);
            return true;
        }

        /// <summary>Cuts many plants and redraws once.</summary>
        public void PickPlants(List<Vector3Int> cells)
        {
            foreach (Vector3Int c in cells)
            {
                if (!PlantAt(c)) continue;
                SetPlant(c, NoPlant);
                Remember(c);
                MarkChunks(c);
            }
            FlushChunks();
        }

        // ---------------------------------------------------------------- blocks

        /// <summary>Takes a block out. Water next to it starts to run, and a plant on top of it is lost.</summary>
        public bool Break(Vector3Int c, out Block was, out bool lostPlant)
        {
            if (under.Contains(c)) { was = Block.Air; lostPlant = false; return false; }
            was = BlockIn(c);
            lostPlant = false;
            if (!Solid(c)) return false;
            Clear(c, ref lostPlant);
            Redraw(c);
            return true;
        }

        public bool Place(Vector3Int c, Block block)
        {
            if (!Inside(c.x, c.y, c.z) || Solid(c) || !block.IsSolid()) return false;
            if (Level(c) != 0) SetWater(c, 0);
            poured.Remove(c);
            SetPlant(c, NoPlant);
            SetBlock(c, block);
            placed.Add(c);
            Remember(c);
            foreach (Vector3Int n in FaceNormals) Wake(c + n);
            RedrawWaterAround(c);
            Redraw(c);
            return true;
        }

        /// <summary>Takes out many blocks and redraws once.</summary>
        public void Remove(ICollection<Vector3Int> cells)
        {
            bool lost = false;
            foreach (Vector3Int c in cells) if (Solid(c)) Clear(c, ref lost);
            foreach (Vector3Int c in cells) MarkChunks(c);
            FlushChunks();
        }

        void Clear(Vector3Int c, ref bool lostPlant)
        {
            SetBlock(c, Block.Air);
            placed.Remove(c);
            Remember(c);
            Vector3Int above = c + Vector3Int.up;
            if (PlantAt(above))
            {
                SetPlant(above, NoPlant);
                Remember(above);
                lostPlant = true;
            }
            Wake(c);
            foreach (Vector3Int n in FaceNormals) Wake(c + n);
            RedrawWaterAround(c);
        }

        void Redraw(Vector3Int c)
        {
            MarkChunks(c);
            FlushChunks();
        }

        /// <summary>
        /// Chunks that touch the block's sides gain or lose faces and must be redrawn at once. A chunk that only
        /// touches a corner just changes its shading a little and can wait a frame.
        /// </summary>
        void MarkChunks(Vector3Int c)
        {
            if (endless)
            {
                MarkSections(c);
                return;
            }
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (!Inside(c.x + dx, 0, c.z + dz)) continue;
                var chunk = new Vector2Int((c.x + dx) / ChunkSize, (c.z + dz) / ChunkSize);
                List<Vector2Int> list = dx == 0 || dz == 0 ? urgentChunks : waitingChunks;
                if (!list.Contains(chunk)) list.Add(chunk);
            }
        }

        void FlushChunks()
        {
            if (endless)
            {
                FlushSections();
                return;
            }
            foreach (Vector2Int chunk in urgentChunks)
            {
                waitingChunks.Remove(chunk);
                BuildChunk(chunk);
            }
            urgentChunks.Clear();
        }

        void BuildNextWaitingChunk()
        {
            BuildChunk(waitingChunks[0]);
            waitingChunks.RemoveAt(0);
        }

        /// <summary>The start cell, moved up or aside when the player has dug or built there.</summary>
        Vector3Int SafeSpawnCell(int x, int z)
        {
            for (int ring = 0; ring < 12; ring++)
            for (int dx = -ring; dx <= ring; dx++)
            for (int dz = -ring; dz <= ring; dz++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring) continue;
                int y = SurfaceHeight(x + dx, z + dz);
                if (y == 0) continue;
                var c = new Vector3Int(x + dx, y, z + dz);
                while (c.y < SizeY && (Solid(c) || Solid(c + Vector3Int.up))) c.y++;
                return c;
            }
            return new Vector3Int(x, SizeY, z);
        }

        // ---------------------------------------------------------------- aiming

        /// <summary>Follows a look through the grid, cell by cell, to the first block or plant. Water is looked through.</summary>
        public bool Look(Vector3 origin, Vector3 direction, float length, out BlockHit hit)
        {
            hit = default;
            Vector3 p = transform.InverseTransformPoint(origin), d = transform.InverseTransformDirection(direction).normalized;
            Vector3Int c = Vector3Int.FloorToInt(p), step = default, normal = default;
            Vector3 next = default, delta = default;
            for (int i = 0; i < 3; i++)
            {
                step[i] = d[i] > 0f ? 1 : -1;
                delta[i] = Mathf.Abs(d[i]) < 1e-6f ? 1e9f : Mathf.Abs(1f / d[i]);
                next[i] = Mathf.Abs(d[i]) < 1e-6f ? 1e9f : (d[i] > 0f ? c[i] + 1 - p[i] : p[i] - c[i]) * delta[i];
            }
            float t = 0f;
            while (t <= length)
            {
                if (built.Count > 0 && built.Contains(c)) return false; // nobody builds through the wall of a house
                bool solid = Solid(c), plant = !solid && PlantAt(c) && CrossesPlant(p - c, d, length, ref t);
                if (solid || plant)
                {
                    hit = new BlockHit { Cell = c, Normal = normal, Point = transform.TransformPoint(p + d * t), Block = solid ? BlockIn(c) : Block.Air, IsPlant = plant };
                    return true;
                }
                int axis = next.x < next.y ? (next.x < next.z ? 0 : 2) : (next.y < next.z ? 1 : 2);
                t = next[axis];
                next[axis] += delta[axis];
                c[axis] += step[axis];
                normal = default;
                normal[axis] = -step[axis];
            }
            return false;
        }

        /// <summary>Plants fill only the lower middle of their cell.</summary>
        static bool CrossesPlant(Vector3 p, Vector3 d, float length, ref float t)
        {
            Vector3 low = new Vector3(0.15f, 0f, 0.15f), high = new Vector3(0.85f, 0.55f, 0.85f);
            float enter = 0f, leave = length;
            for (int i = 0; i < 3; i++)
            {
                if (Mathf.Abs(d[i]) < 1e-6f)
                {
                    if (p[i] < low[i] || p[i] > high[i]) return false;
                    continue;
                }
                float a = (low[i] - p[i]) / d[i], b = (high[i] - p[i]) / d[i];
                enter = Mathf.Max(enter, Mathf.Min(a, b));
                leave = Mathf.Min(leave, Mathf.Max(a, b));
            }
            if (enter > leave) return false;
            t = enter;
            return true;
        }

        // ---------------------------------------------------------------- trees

        /// <summary>True for blocks the player has put there.</summary>
        public bool BuiltByHand(Vector3Int cell) => placed.Contains(cell);

        bool WildWood(Vector3Int c) => BlockIn(c).IsWood() && !placed.Contains(c);
        bool WildLeaf(Vector3Int c) => BlockIn(c).IsLeaf() && !placed.Contains(c);

        /// <summary>
        /// Everything that comes down when this trunk block is cut: the trunk above it and the puffs that hang on that
        /// trunk rather than on a neighbouring tree. Empty when the rest still stands on something.
        /// </summary>
        public List<Vector3Int> TreeAbove(Vector3Int cut)
        {
            var falling = new List<Vector3Int>();
            if (!WildWood(cut)) return falling;
            // Follows the wood upwards, also where a trunk leans to the side.
            var mineWood = new HashSet<Vector3Int> { cut };
            var climb = new Stack<Vector3Int>();
            climb.Push(cut);
            while (climb.Count > 0 && falling.Count < 64)
            {
                Vector3Int from = climb.Pop();
                for (int x = -1; x <= 1; x++)
                for (int y = 0; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    Vector3Int c = from + new Vector3Int(x, y, z);
                    if (mineWood.Contains(c) || !WildWood(c)) continue;
                    mineWood.Add(c);
                    falling.Add(c);
                    climb.Push(c);
                }
            }
            bool stump = WildWood(cut + Vector3Int.down);
            if (falling.Count == 0 && stump) return falling; // only the top was cut off; the crown rests on the stump

            // Spread out from all trunks at the same speed. Each puff belongs to the trunk that reaches it first.
            const int Reach = 9;
            var owner = new Dictionary<Vector3Int, bool>();
            var open = new Queue<(Vector3Int cell, int steps)>();
            for (int x = -Reach; x <= Reach; x++)
            for (int y = -Reach; y <= Reach + 6; y++)
            for (int z = -Reach; z <= Reach; z++)
            {
                Vector3Int c = cut + new Vector3Int(x, y, z);
                if (!WildWood(c)) continue;
                bool mine = mineWood.Contains(c);
                owner[c] = mine;
                open.Enqueue((c, 0));
            }
            while (open.Count > 0)
            {
                (Vector3Int cell, int steps) = open.Dequeue();
                if (steps >= Reach) continue;
                foreach (Vector3Int n in FaceNormals)
                {
                    Vector3Int c = cell + n;
                    if (owner.ContainsKey(c) || !WildLeaf(c)) continue;
                    owner[c] = owner[cell];
                    if (owner[c]) falling.Add(c);
                    open.Enqueue((c, steps + 1));
                }
            }
            return falling;
        }

        /// <summary>A mesh of just these blocks, as if nothing else were around them.</summary>
        public Mesh MeshOf(ICollection<Vector3Int> cells)
        {
            vertices.Clear();
            solidIndices.Clear();
            only = new HashSet<Vector3Int>(cells);
            Vector3Int low = Vector3Int.one * int.MaxValue;
            cubeCorners.Clear();
            foreach (Vector3Int c in cells) low = Vector3Int.Min(low, c);
            LookAround(new Vector3Int(low.x, endless ? low.y : 0, low.z) - Vector3Int.one * NearRim); // a tree is never wider than a chunk
            only = null;
            foreach (Vector3Int c in cells) AddFaces(c);
            BeginGreens();
            foreach (Vector3Int c in cells) if (BlockIn(c).IsLeaf()) AddLeaves(c);
            EndGreens();
            Mesh mesh = NewMesh("Loose Blocks");
            FillMesh(mesh);
            return mesh;
        }

        public Material BlockMaterial => blockMaterial;

        /// <summary>One block or plant all by itself, exactly as it looks in the world, around the middle of its cell.</summary>
        public Mesh ItemMesh(Block kind)
        {
            vertices.Clear();
            solidIndices.Clear();
            cubeCorners.Clear();
            System.Array.Clear(near, 0, near.Length);
            nearOrigin = Vector3Int.one * -NearRim;
            BeginGreens();
            if (kind.IsPlant()) Greenery.Grow(ref greens, ref greenIndices, Vector3.zero, Unity.Mathematics.int3.zero, (byte)kind, Linear(Block.Moss));
            else
            {
                int here = NearIndex(0, 0, 0);
                near[here] = Kinds.Family((byte)kind);
                Color32 color = Tinted(kind, Vector3Int.zero);
                ushort id = Mathf.FloatToHalf(MaterialId(kind));
                for (int f = 0; f < FaceSides.Length; f++)
                {
                    AddFace(Vector3Int.zero, FaceSides[f], here, here + FaceSides[f].N, color, id);
                    Vector3 n = FaceNormals[f];
                    if (kind.IsLeaf() && f != 3) Greenery.Leaves(ref greens, ref greenIndices, Vector3.one * 0.5f + n * 0.45f, n, Unity.Mathematics.int3.zero, f, (byte)kind, Linear(kind), 1f);
                }
            }
            EndGreens();
            for (int i = 0; i < vertices.Count; i++)
            {
                Vertex v = vertices[i];
                v.Position -= Vector3.one * 0.5f;
                vertices[i] = v;
            }
            Mesh mesh = NewMesh("Item " + kind);
            FillMesh(mesh);
            return mesh;
        }
    }
}
