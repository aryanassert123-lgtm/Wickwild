using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// Water that behaves like blocks: springs never run dry, water runs up to 7 blocks on the flat, looks for the
    /// nearest drop, falls, and drains away when its source is gone. Only cells that may change are looked at.
    /// </summary>
    public partial class BlockWorld
    {
        const byte Source = 8;       // 1..7 is running water, stronger when higher
        const byte Falling = 16 | 8; // has water above it
        const float WaterFill = 0.78f; // the surface sits a little below the top of its block
        const float StepTime = 0.18f;
        const int CellsPerStep = 500, PouredLimit = 24, LookAhead = 4;

        static readonly Vector3Int[] Sides = { new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0), new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) };

        byte[,,] water;
        readonly Queue<Vector3Int> pending = new Queue<Vector3Int>();
        readonly HashSet<Vector3Int> queued = new HashSet<Vector3Int>();
        readonly HashSet<Vector2Int> dirtyChunks = new HashSet<Vector2Int>();
        readonly HashSet<Vector2Int> riverColumns = new HashSet<Vector2Int>();
        readonly Dictionary<Vector2Int, Mesh> waterMeshes = new Dictionary<Vector2Int, Mesh>();
        readonly Dictionary<Vector2Int, List<Vector3>> fallsByChunk = new Dictionary<Vector2Int, List<Vector3>>();
        readonly List<Vector3Int> poured = new List<Vector3Int>();
        readonly int[,] landHeight = new int[SizeX, SizeZ]; // before any river was cut
        float nextStep;

        /// <summary>True while water is still finding its way.</summary>
        public bool WaterMoving => pending.Count > 0;

        /// <summary>Every place where falling water hits something, for spray and sound.</summary>
        public IEnumerable<Vector3> FallBases
        {
            get
            {
                foreach (List<Vector3> list in fallsByChunk.Values)
                    foreach (Vector3 p in list) yield return transform.TransformPoint(p);
            }
        }

        // ---------------------------------------------------------------- asking about water

        bool Inside(int x, int y, int z) => endless ? y >= 0 && y < Tall && PieceAt(x, z) != null : x >= 0 && y >= 0 && z >= 0 && x < SizeX && y < SizeY && z < SizeZ;
        byte Level(int x, int y, int z) => Inside(x, y, z) ? WaterIn(x, y, z) : (byte)0;
        byte Level(Vector3Int c) => Level(c.x, c.y, c.z);

        /// <summary>How full a water cell is, 0..1.</summary>
        float Fill(Vector3Int c)
        {
            byte level = Level(c);
            if (level == 0) return 0f;
            return Level(c + Vector3Int.up) != 0 ? 1f : WaterFill * (level & 15) / 8f;
        }

        Vector3Int WaterCell(Vector3 worldPosition, out Vector3 local)
        {
            local = transform.InverseTransformPoint(worldPosition);
            // Feet resting on the lake bed can sit a hair inside the block below.
            return Vector3Int.FloorToInt(local + Vector3.up * 0.05f);
        }

        /// <summary>How far this point is below the water surface; 0 when it is not in water.</summary>
        public float WaterDepthAt(Vector3 worldPosition)
        {
            Vector3Int c = WaterCell(worldPosition, out Vector3 local);
            if (Level(c) == 0) return 0f;
            while (Level(c + Vector3Int.up) != 0) c.y++;
            return Mathf.Max(0f, c.y + Fill(c) - local.y);
        }

        /// <summary>True inside a waterfall.</summary>
        public bool FallingAt(Vector3 worldPosition) => Level(WaterCell(worldPosition, out _)) == Falling;

        /// <summary>Direction the water runs at this point, or zero in still water.</summary>
        public Vector3 FlowAt(Vector3 worldPosition)
        {
            Vector3Int c = WaterCell(worldPosition, out _);
            return Level(c) == 0 ? Vector3.zero : transform.TransformDirection(Flow(c));
        }

        Vector3 Flow(Vector3Int c)
        {
            byte level = Level(c);
            if (level == Falling && !Solid(c + Vector3Int.down)) return Vector3.zero; // straight down
            float height = Fill(c);
            Vector3 sum = Vector3.zero;
            foreach (Vector3Int d in Sides)
            {
                Vector3Int n = c + d;
                if (Solid(n)) continue;
                byte other = Level(n);
                if (other != 0)
                {
                    if (other == Falling && Level(n + Vector3Int.up) != 0) sum -= (Vector3)d * 0.6f; // away from a waterfall
                    else sum += (Vector3)d * (height - Fill(n));
                }
                else if (Level(n + Vector3Int.down) != 0) sum += d; // over an edge
            }
            return sum.sqrMagnitude < 0.0004f ? Vector3.zero : sum.normalized;
        }

        // ---------------------------------------------------------------- changing water

        /// <summary>Pours a spring into a cell, or scoops up the one that is there. Returns false if neither is possible.</summary>
        public bool PourOrScoop(Vector3Int cell, out bool scooped)
        {
            scooped = false;
            if (!Inside(cell.x, cell.y, cell.z) || Solid(cell)) return false;
            scooped = Level(cell) == Source;
            if (!scooped)
            {
                poured.Add(cell);
                if (poured.Count > PouredLimit)
                {
                    // The oldest poured spring dries up, so a flood can never grow without end.
                    if (Level(poured[0]) == Source)
                    {
                        SetWater(poured[0], 0);
                        Remember(poured[0]);
                    }
                    poured.RemoveAt(0);
                }
            }
            else poured.Remove(cell);
            if (!scooped && PlantAt(cell)) PickPlant(cell);
            SetWater(cell, scooped ? (byte)0 : Source);
            Remember(cell);
            return true;
        }

        public Vector3Int CellAt(Vector3 worldPosition) => Vector3Int.FloorToInt(transform.InverseTransformPoint(worldPosition));
        public bool SolidAt(Vector3Int cell) => Solid(cell) || built.Count > 0 && built.Contains(cell);
        public bool IsSpring(Vector3Int cell) => Level(cell) == Source;

        void SetWater(Vector3Int c, byte level)
        {
            if (!Inside(c.x, c.y, c.z) || WaterIn(c.x, c.y, c.z) == level) return;
            SetWaterIn(c, level);
            SetBlock(c, level == 0 ? Block.Air : Block.Water);
            Wake(c);
            foreach (Vector3Int n in FaceNormals) Wake(c + n);
            RedrawWaterAround(c);
        }

        void RedrawWaterAround(Vector3Int c)
        {
            // Corner heights reach one cell into the chunk next door.
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                if (Inside(c.x + dx, 0, c.z + dz)) dirtyChunks.Add(endless ? PieceOf(c.x + dx, c.z + dz) : new Vector2Int((c.x + dx) / ChunkSize, (c.z + dz) / ChunkSize));
        }

        void Wake(Vector3Int c)
        {
            if (Inside(c.x, c.y, c.z) && !Solid(c) && queued.Add(c)) pending.Enqueue(c);
        }

        void Update()
        {
            if (!Application.isPlaying || (water == null && !endless)) return;
            if (pending.Count > 0 && Time.time >= nextStep)
            {
                nextStep = Time.time + StepTime;
                StepWater(CellsPerStep);
            }
            if (endless) Stream();
            if (waitingChunks.Count > 0)
            {
                BuildNextWaitingChunk();
                return;
            }
            // One small mesh per frame keeps a spreading flood from causing a hitch.
            foreach (Vector2Int chunk in dirtyChunks)
            {
                BuildWaterChunk(chunk);
                dirtyChunks.Remove(chunk);
                break;
            }
        }

        void StepWater(int most)
        {
            for (int left = Mathf.Min(pending.Count, most); left > 0; left--)
            {
                Vector3Int c = pending.Dequeue();
                queued.Remove(c);
                if (Level(c) != Source && !Solid(c)) SetWater(c, NextLevel(c));
            }
        }

        /// <summary>Lets everything run its course at once, so the island starts with full rivers.</summary>
        void SettleWater()
        {
            for (int x = 0; x < SizeX; x++)
            for (int y = 0; y < SizeY; y++)
            for (int z = 0; z < SizeZ; z++)
                if (water[x, y, z] != 0)
                    foreach (Vector3Int n in FaceNormals) Wake(new Vector3Int(x, y, z) + n);
            for (int i = 0; i < 400 && pending.Count > 0; i++) StepWater(int.MaxValue);
        }

        byte NextLevel(Vector3Int c)
        {
            if (Level(c + Vector3Int.up) != 0) return Falling;
            int springs = 0, best = 0;
            for (int i = 0; i < 4; i++)
            {
                Vector3Int n = c - Sides[i];
                byte level = Level(n);
                if (level == 0) continue;
                if (level == Source) springs++;
                int strength = level & 15;
                // Springs spread over solid ground and still water; running water merges into still water instead.
                bool rests = level == Source ? Holds(n + Vector3Int.down) : Solid(n + Vector3Int.down);
                if (strength - 1 <= best || !rests) continue;
                if ((Spread(n) & (1 << i)) != 0) best = strength - 1;
            }
            return springs >= 2 && Holds(c + Vector3Int.down) ? Source : (byte)best;
        }

        /// <summary>Solid ground or still water.</summary>
        bool Holds(Vector3Int below) => Solid(below) || Level(below) == Source;
        bool Open(Vector3Int c) => Inside(c.x, c.y, c.z) && !Solid(c) && Level(c) != Source;

        /// <summary>Which of the four sides water runs to: only toward the nearest drop, or everywhere when there is none.</summary>
        int Spread(Vector3Int c)
        {
            int mask = 0, nearest = int.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3Int n = c + Sides[i];
                if (!Open(n)) continue;
                int distance = DropDistance(n, i, 0);
                if (distance < nearest) { nearest = distance; mask = 0; }
                if (distance == nearest) mask |= 1 << i;
            }
            return mask;
        }

        int DropDistance(Vector3Int c, int from, int steps)
        {
            if (!Solid(c + Vector3Int.down)) return steps;
            int nearest = 1000;
            if (steps >= LookAhead) return nearest;
            for (int i = 0; i < 4; i++)
            {
                if (i == (from ^ 1)) continue; // no turning straight back
                Vector3Int n = c + Sides[i];
                if (Open(n)) nearest = Mathf.Min(nearest, DropDistance(n, i, steps + 1));
            }
            return nearest;
        }

        // ---------------------------------------------------------------- rivers

        /// <summary>A spring on high ground runs into the lake, and the lake runs over the edge of the island.</summary>
        void CarveRivers()
        {
            riverColumns.Clear();
            for (int x = 0; x < SizeX; x++)
            for (int z = 0; z < SizeZ; z++) landHeight[x, z] = SurfaceHeight(x, z);
            var lake = Vector2Int.RoundToInt(LakeCenter);

            var spring = Vector2Int.zero;
            float best = 0f;
            for (int x = 4; x < SizeX - 4; x++)
            for (int z = 4; z < SizeZ - 4; z++)
            {
                var p = new Vector2(x, z);
                float away = Vector2.Distance(p, LakeCenter);
                if (away < 13f || away > 22f || z < LakeCenter.y || Vector2.Distance(p, SpawnColumn) < 12f || Vector2.Distance(p, Islands[0].Center) > 19f) continue;
                float score = SurfaceHeight(x, z) - away * 0.05f;
                if (score > best) { best = score; spring = new Vector2Int(x, z); }
            }
            if (best > WaterLevel) CarveChannel(spring, lake, SurfaceHeight(spring.x, spring.y) - 1, 1, true);
            CarveChannel(lake, new Vector2Int(lake.x + 2, 2), WaterLevel - 1, 2, false);
        }

        void CarveChannel(Vector2Int from, Vector2Int to, int bed, int width, bool startsAtSpring)
        {
            Vector2Int at = from;
            int flat = 0;
            bool started = false;
            for (int guard = 0; guard < 120 && at != to; guard++)
            {
                int ground = landHeight[at.x, at.y];
                bool inLake = ground < WaterLevel && Vector2.Distance(at, LakeCenter) < LakeRadius * 1.6f;
                if (!startsAtSpring && ground == 0)                      // ran off the island
                {
                    ShapeBanks(at, width, bed);
                    ShapeBanks(at + Vector2Int.down * 2, width, bed);
                    break;
                }
                if (startsAtSpring && inLake) break;                     // reached the lake
                if (!inLake)
                {
                    int next = Mathf.Min(bed, ground - 1);
                    if (next == bed && ++flat >= 5) next--;              // keep it running: water fades after 7 flat blocks
                    if (startsAtSpring) next = Mathf.Max(next, WaterLevel - 1);
                    if (next < bed) flat = 0;
                    bed = next;
                    for (int w = 0; w < width; w++) CarveBed(at.x + w, at.y, bed);
                    ShapeBanks(at, width, bed);
                    if (!started)
                    {
                        // Fed across its whole width: running water alone takes the shortest way and leaves the rest dry.
                        for (int w = 0; w < width; w++) SetSpring(at.x + w, bed, at.y);
                        started = true;
                    }
                    else if (startsAtSpring && bed == WaterLevel - 1 && flat >= 4) { SetSpring(at.x, bed, at.y); flat = 0; }
                }
                // One axis at a time, so the water always has a side to run through.
                Vector2Int left = to - at;
                if (Mathf.Abs(left.x) > Mathf.Abs(left.y) || (left.x != 0 && guard % 5 == 4)) at.x += System.Math.Sign(left.x);
                else at.y += System.Math.Sign(left.y);
            }
        }

        void CarveBed(int x, int z, int bed)
        {
            if (!Inside(x, bed, z)) return;
            riverColumns.Add(new Vector2Int(x, z));
            for (int y = bed; y < SizeY; y++) if (blocks[x, y, z] != Block.Water) blocks[x, y, z] = Block.Air;
            blocks[x, bed - 1, z] = Block.Sand;
            if (blocks[x, bed - 2, z] == Block.Air) blocks[x, bed - 2, z] = Block.Stone;
        }

        /// <summary>Closes gaps beside the water and slopes tall walls back, so the river is easy to walk up to.</summary>
        void ShapeBanks(Vector2Int at, int width, int bed)
        {
            for (int dx = -3; dx < width + 3; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                int x = at.x + dx, z = at.y + dz;
                if (!Inside(x, 0, z) || riverColumns.Contains(new Vector2Int(x, z))) continue;
                int away = Mathf.Max(dx < 0 ? -dx : dx - width + 1, Mathf.Abs(dz)), ground = SurfaceHeight(x, z);
                if (ground == 0 || (ground < WaterLevel && Vector2.Distance(new Vector2(x, z), LakeCenter) < LakeRadius * 1.6f)) continue;
                if (away == 1 && ground <= bed)
                    for (int y = ground; y <= bed; y++) blocks[x, y, z] = y == bed ? Block.Moss : Block.Soil;
                int highest = bed + away;
                if (width < 2 || ground <= highest) continue;
                for (int y = highest; y < ground; y++) blocks[x, y, z] = Block.Air;
                blocks[x, highest - 1, z] = Block.Moss;
            }
        }

        void SetSpring(int x, int y, int z) => SetWater(new Vector3Int(x, y, z), Source);

        // ---------------------------------------------------------------- drawing

        void BuildWater()
        {
            fallsByChunk.Clear();
            for (int x = 0; x < SizeX / ChunkSize; x++)
            for (int z = 0; z < SizeZ / ChunkSize; z++)
                BuildWaterChunk(new Vector2Int(x, z));
            dirtyChunks.Clear();
        }

        void ReleaseWater()
        {
            foreach (Mesh m in waterMeshes.Values)
            {
                Mesh mesh = m;
                Release(ref mesh);
            }
            waterMeshes.Clear();
        }

        void BuildWaterChunk(Vector2Int chunk)
        {
            if (endless)
            {
                EndlessWater(chunk);
                return;
            }
            vertices.Clear();
            waterIndices.Clear();
            if (!fallsByChunk.TryGetValue(chunk, out List<Vector3> falls)) fallsByChunk[chunk] = falls = new List<Vector3>();
            falls.Clear();

            int cx = chunk.x * ChunkSize, cz = chunk.y * ChunkSize;
            for (int x = cx; x < cx + ChunkSize; x++)
            for (int y = 0; y < SizeY; y++)
            for (int z = cz; z < cz + ChunkSize; z++)
                if (water[x, y, z] != 0) AddWater(new Vector3Int(x, y, z), falls);

            FillWaterMesh(chunk, ChunkRenderer($"Water {chunk.x},{chunk.y}"));
        }

        void FillWaterMesh(Vector2Int chunk, MeshRenderer renderer)
        {
            renderer.enabled = vertices.Count > 0;
            if (vertices.Count == 0) return;

            if (!waterMeshes.TryGetValue(chunk, out Mesh mesh)) waterMeshes[chunk] = mesh = NewMesh(renderer.name);
            mesh.Clear();
            mesh.SetVertexBufferParams(vertices.Count, Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count);
            mesh.SetTriangles(waterIndices, 0);
            mesh.RecalculateBounds();
            renderer.GetComponent<MeshFilter>().sharedMesh = mesh;
            renderer.sharedMaterial = waterMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void AddWater(Vector3Int c, List<Vector3> falls)
        {
            bool covered = Level(c + Vector3Int.up) != 0, falling = Level(c) == Falling;
            // Corners in the same order as the block faces: 00, 10, 11, 01.
            var height = new float[4];
            for (int i = 0; i < 4; i++) height[i] = CornerHeight(c.x + (i == 1 || i == 2 ? 1 : 0), c.y, c.z + (i >= 2 ? 1 : 0));

            if (falling && Holds(c + Vector3Int.down)) falls.Add(c + new Vector3(0.5f, 0.1f, 0.5f));
            else if (falling && Level(c + Vector3Int.down) == Source) falls.Add(c + new Vector3(0.5f, 0f, 0.5f));

            if (!covered)
            {
                int start = vertices.Count;
                Vector3 flow = Flow(c);
                var shore = new Vector4(Foamy(c + Sides[1]), Foamy(c + Sides[0]), Foamy(c + Sides[3]), Foamy(c + Sides[2]));
                for (int i = 0; i < 4; i++)
                {
                    int cu = i == 1 || i == 2 ? 1 : 0, cv = i >= 2 ? 1 : 0;
                    // Average the four columns that meet here so depth changes smoothly.
                    float depth = 0f;
                    for (int k = 0; k < 4; k++) depth += ColumnDepth(c.x + cu - (k & 1), c.y, c.z + cv - (k >> 1)) / 4f;
                    AddVertex(new Vector3(c.x + cu, c.y + height[i], c.z + cv), Vector3.up, Color.white,
                        new Vector4(cu, cv, IdPlain, Mathf.Clamp01(depth / 5f)), shore, flow);
                }
                waterIndices.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }

            for (int i = 0; i < 4; i++)
            {
                Vector3Int d = Sides[i], n = c + d;
                if (Solid(n) || Level(n) != 0) continue;
                int a = i == 0 ? 1 : i == 1 ? 3 : i == 2 ? 2 : 0, b = (a + 1) % 4;
                int start = vertices.Count;
                Vector3 pa = Corner(c, a), pb = Corner(c, b);
                AddVertex(pa, d, Color.white, new Vector4(0f, 0f, IdPlain, 0.3f), Vector4.zero, Vector3.down);
                AddVertex(pb, d, Color.white, new Vector4(1f, 0f, IdPlain, 0.3f), Vector4.zero, Vector3.down);
                AddVertex(pb + Vector3.up * height[b], d, Color.white, new Vector4(1f, 1f, IdPlain, 0.3f), Vector4.zero, Vector3.down);
                AddVertex(pa + Vector3.up * height[a], d, Color.white, new Vector4(0f, 1f, IdPlain, 0.3f), Vector4.zero, Vector3.down);
                waterIndices.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }
        }

        static Vector3 Corner(Vector3Int c, int i) => c + new Vector3(i == 1 || i == 2 ? 1 : 0, 0f, i >= 2 ? 1 : 0);

        /// <summary>Foam gathers against land and where a waterfall comes down.</summary>
        float Foamy(Vector3Int c) => Solid(c) || (Level(c) == Falling && Level(c + Vector3Int.up) != 0) ? 1f : 0f;

        int ColumnDepth(int x, int y, int z)
        {
            int depth = 0;
            while (Level(x, y - depth, z) != 0) depth++;
            return depth;
        }

        /// <summary>The surface is shared between the cells around a corner, so running water slopes without gaps.</summary>
        float CornerHeight(int x, int y, int z)
        {
            float sum = 0f, weight = 0f;
            for (int i = 0; i < 4; i++)
            {
                var c = new Vector3Int(x - (i & 1), y, z - (i >> 1));
                if (Level(c + Vector3Int.up) != 0) return 1f;
                if (Solid(c)) continue;
                float fill = Fill(c), w = Level(c) == Source ? 10f : 1f; // still water stays level
                sum += fill * w;
                weight += w;
            }
            return weight > 0f ? Mathf.Max(0.04f, sum / weight) : WaterFill;
        }
    }
}
