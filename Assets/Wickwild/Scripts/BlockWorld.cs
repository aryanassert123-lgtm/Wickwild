using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using System.Runtime.InteropServices;

namespace Wickwild
{
    /// <summary>
    /// Generates a small group of floating islands and builds them as chunks, so the camera can skip what it cannot see.
    /// Meshes are rebuilt from the seed whenever the object is enabled, so they are never saved in the scene.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-50)] // the world is there before anyone asks for it
    public partial class BlockWorld : MonoBehaviour
    {
        const int SizeX = 72, SizeY = 36, SizeZ = 72;
        const int WaterLevel = 15;
        const int ChunkSize = 12;

        // Must match the ids in ToonCommon.hlsl.
        const float IdPlain = 0, IdMoss = 1, IdStone = 2, IdPuff = 3, IdCrystal = 4, IdSprig = 5;

        [SerializeField] Material blockMaterial;
        [SerializeField] Material waterMaterial;
        [SerializeField] int seed = 7;
        [SerializeField, Range(0f, 1f)] float sprigDensity = 0.22f;

        [Header("Palette")]
        [SerializeField] Color moss = new Color(0.24f, 0.70f, 0.76f);
        [SerializeField] Color soil = new Color(0.46f, 0.38f, 0.72f);
        [SerializeField] Color stone = new Color(0.62f, 0.60f, 0.78f);
        [SerializeField] Color sand = new Color(0.98f, 0.80f, 0.68f);
        [SerializeField] Color trunk = new Color(0.42f, 0.27f, 0.45f);
        [SerializeField] Color coralPuff = new Color(0.98f, 0.50f, 0.47f);
        [SerializeField] Color goldPuff = new Color(1.00f, 0.74f, 0.36f);
        [SerializeField] Color crystal = new Color(0.35f, 0.90f, 0.95f);

        struct Island
        {
            public Vector2 Center;
            public float Radius, Top, Depth, Hills;
        }

        static readonly Island[] Islands =
        {
            new Island { Center = new Vector2(34, 34), Radius = 25, Top = 17, Depth = 13, Hills = 5 },
            new Island { Center = new Vector2(63, 58), Radius = 7,  Top = 21, Depth = 7,  Hills = 1 },
            new Island { Center = new Vector2(8, 62),  Radius = 6,  Top = 13, Depth = 6,  Hills = 1 },
            new Island { Center = new Vector2(64, 14), Radius = 6,  Top = 11, Depth = 6,  Hills = 1 },
        };

        static readonly Vector2 LakeCenter = new Vector2(41, 28);
        static readonly Vector2 SpawnColumn = new Vector2(28, 26);
        const float LakeRadius = 8f;

        static readonly Vector3Int[] FaceNormals =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0),
            new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0),
            new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };

        Block[,,] blocks;

        /// <summary>What a chunk shows and what Wick bumps into. Kept apart, because plants have no collision.</summary>
        class Land { public Mesh Drawn, Solid; }
        readonly Dictionary<Vector2Int, Land> land = new Dictionary<Vector2Int, Land>();

        /// <summary>Where the player starts, seen from above. Costs nothing, unlike SpawnPoint.</summary>
        public Vector2 StartColumn
        {
            get
            {
                if (endless) return new Vector2(Home.x, Home.y);
                Vector3 p = transform.TransformPoint(new Vector3(SpawnColumn.x, 0f, SpawnColumn.y));
                return new Vector2(p.x, p.z);
            }
        }

        /// <summary>World-space point on the ground where the player starts. Makes the land there if it is far away, so ask rarely.</summary>
        public Vector3 SpawnPoint
        {
            get
            {
                if (endless)
                {
                    EnsureAround(new Vector3(Home.x, 0f, Home.y), 1);
                    return SafeSpawnCell(Home.x, Home.y, -1) + new Vector3(0.5f, 0.1f, 0.5f);
                }
                if (blocks == null) Rebuild();
                Vector3Int c = SafeSpawnCell((int)SpawnColumn.x, (int)SpawnColumn.y);
                return transform.TransformPoint(c + new Vector3(0.5f, 0.1f, 0.5f));
            }
        }

        void OnEnable() => Rebuild();

        void OnDisable()
        {
            if (endless)
            {
                Save();
                StopEndless();
                return;
            }
            ReleaseChunks();
            ReleaseWater();
        }

        void ReleaseChunks()
        {
            foreach (Land chunk in land.Values)
            {
                Release(ref chunk.Drawn);
                Release(ref chunk.Solid);
            }
            land.Clear();
        }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            if (endless)
            {
                StartEndless();
                return;
            }
            ToonNoise.Ensure();
            Generate();
            BuildMeshes();
        }

        static void Release(ref Mesh mesh)
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
            mesh = null;
        }

        public Block Get(int x, int y, int z)
        {
            if (endless) return EndlessGet(x, y, z);
            bool inside = x >= 0 && y >= 0 && z >= 0 && x < SizeX && y < SizeY && z < SizeZ;
            return inside ? blocks[x, y, z] : Block.Air;
        }

        bool Solid(Vector3Int c)
        {
            if (only != null) return only.Contains(c); // drawing a loose piece, such as a falling tree
            Block b = Get(c.x, c.y, c.z);
            return b != Block.Air && b != Block.Water;
        }

        void SetIfAir(int x, int y, int z, Block b)
        {
            if (x < 0 || y < 0 || z < 0 || x >= SizeX || y >= SizeY || z >= SizeZ) return;
            if (blocks[x, y, z] == Block.Air) blocks[x, y, z] = b;
        }

        /// <summary>First empty y above the highest ground block, ignoring trees; 0 when there is no ground.</summary>
        int SurfaceHeight(int x, int z)
        {
            for (int y = SizeY - 1; y >= 0; y--)
            {
                Block b = blocks[x, y, z];
                if (Kinds.IsGround((byte)b) && b != Block.Crystal) return y + 1;
            }
            return 0;
        }

        // ---------------------------------------------------------------- generation

        float Noise(float x, float z, float scale) =>
            Mathf.PerlinNoise(x * scale + seed * 13.7f + 100f, z * scale + seed * 7.3f + 100f);

        void Generate()
        {
            blocks = new Block[SizeX, SizeY, SizeZ];
            water = new byte[SizeX, SizeY, SizeZ];
            pending.Clear();
            queued.Clear();
            poured.Clear();
            placed.Clear();
            waitingChunks.Clear();
            var random = new System.Random(seed);

            for (int x = 0; x < SizeX; x++)
            for (int z = 0; z < SizeZ; z++)
                foreach (Island island in Islands)
                    FillColumn(island, x, z);
            CarveRivers();

            for (int i = 0; i < 70; i++)
            {
                int x = random.Next(3, SizeX - 3), z = random.Next(3, SizeZ - 3);
                TryPlaceTree(x, z, random);
            }
            for (int i = 0; i < 26; i++)
            {
                int x = random.Next(1, SizeX - 1), z = random.Next(1, SizeZ - 1);
                TryPlaceCrystal(x, z, random);
            }
            DressIslands();
            SettleWater();
            GrowPlants();
        }

        void FillColumn(Island island, int x, int z)
        {
            var p = new Vector2(x, z);
            float wobble = (Noise(x, z, 0.13f) - 0.5f) * island.Radius * 0.5f;
            float d = Vector2.Distance(p, island.Center) / (island.Radius + wobble);
            if (d >= 1f) return;

            bool main = island.Radius > 20f;
            float height = island.Top + (Noise(x, z, 0.07f) - 0.35f) * island.Hills * 2f * Mathf.Clamp01((1f - d) * 2.5f);

            bool lakeBed = false;
            if (main)
            {
                // Flatten the start area, then press a bowl into the ground for the lake.
                height = Mathf.Lerp(island.Top, height, Mathf.Clamp01((Vector2.Distance(p, SpawnColumn) - 3f) / 6f));
                float lake = Vector2.Distance(p, LakeCenter) / (LakeRadius + (Noise(x, z, 0.2f) - 0.5f) * 4f);
                if (lake < 1.35f)
                {
                    float bowl = Mathf.Lerp(WaterLevel - 6f, height, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 1.35f, lake)));
                    height = Mathf.Min(height, bowl);
                    lakeBed = true;
                }
            }

            int top = Mathf.Clamp(Mathf.RoundToInt(height), 2, SizeY - 10);
            float taper = Mathf.Pow(1f - d, 0.6f) * island.Depth + Noise(x, z, 0.25f) * 3f;
            int bottom = Mathf.Clamp(Mathf.RoundToInt(island.Top - 1f - taper), 0, top - 1);

            for (int y = bottom; y < top; y++)
            {
                Block b = y < top - 3 ? Block.Stone : Block.Soil;
                if (y == top - 1) b = Block.Moss;
                if (lakeBed && y >= top - 2 && top <= WaterLevel + 1) b = Block.Sand;
                blocks[x, y, z] = b;
            }
            if (lakeBed)
                for (int y = top; y < WaterLevel; y++) SetWater(new Vector3Int(x, y, z), Source);
        }

        void TryPlaceTree(int x, int z, System.Random random)
        {
            int y = SurfaceHeight(x, z);
            if (y == 0 || blocks[x, y - 1, z] != Block.Moss || blocks[x, y, z] != Block.Air) return;
            if (Vector2.Distance(new Vector2(x, z), SpawnColumn) < 6f) return;

            for (int dx = -4; dx <= 4; dx++)
            for (int dz = -4; dz <= 4; dz++)
            for (int dy = 0; dy < 4; dy++)
                if (Get(x + dx, y + dy, z + dz) == Block.Trunk) return;

            int trunkHeight = random.Next(4, 7);
            double pick = random.NextDouble();
            Block puff = pick < 0.45 ? Block.CoralPuff : pick < 0.72 ? Block.LilacPuff : Block.GoldPuff;
            for (int i = 0; i < trunkHeight; i++) blocks[x, y + i, z] = Block.Trunk;

            // A wide lower puff with a smaller one sitting on it, slightly off-centre.
            AddPuff(new Vector3(x, y + trunkHeight, z), 2.7f, 1.7f, puff);
            AddPuff(new Vector3(x + random.Next(-1, 2), y + trunkHeight + 2, z + random.Next(-1, 2)), 1.7f, 1.4f, puff);
        }

        void AddPuff(Vector3 c, float radius, float halfHeight, Block b)
        {
            for (int x = -3; x <= 3; x++)
            for (int y = -2; y <= 2; y++)
            for (int z = -3; z <= 3; z++)
                if ((x * x + z * z) / (radius * radius) + y * y / (halfHeight * halfHeight) <= 1f)
                    SetIfAir((int)c.x + x, (int)c.y + y, (int)c.z + z, b);
        }

        /// <summary>The small islands belong to other regions, as a first taste of the endless world.</summary>
        void DressIslands()
        {
            for (int x = 0; x < SizeX; x++)
            for (int z = 0; z < SizeZ; z++)
            {
                Region region = IslandRegion(x, z);
                if (region == Region.Puffwood) continue;
                Unity.Mathematics.int4 made = LandShape.Ground(region);
                for (int y = 0; y < SizeY; y++)
                {
                    Block b = blocks[x, y, z];
                    if (b == Block.Moss) b = (Block)made.x;
                    else if (b == Block.Stone) b = (Block)made.z;
                    else if (b == Block.Trunk) b = (Block)made.w;
                    else if (b.IsLeaf()) b = region == Region.Frostfell ? Block.PineLeaf : region == Region.Emberwood ? Block.AmberLeaf : Block.GlowCap;
                    blocks[x, y, z] = b;
                }
            }
        }

        static Region IslandRegion(int x, int z)
        {
            var p = new Vector2(x, z);
            for (int i = 1; i < Islands.Length; i++)
                if (Vector2.Distance(p, Islands[i].Center) < Islands[i].Radius * 1.3f + 2f) return i == 1 ? Region.Frostfell : i == 2 ? Region.Emberwood : Region.Glowmere;
            return Region.Puffwood;
        }

        /// <summary>First empty cell above the highest ground of a column, trees left out; 0 when there is none.</summary>
        public int TopOf(int x, int z)
        {
            if (!endless) return x < 0 || z < 0 || x >= SizeX || z >= SizeZ ? 0 : SurfaceHeight(x, z);
            Piece p = PieceAt(x, z);
            return p == null ? 0 : p.Top[(x & 31) * PieceSize + (z & 31)];
        }

        /// <summary>The region at a world position.</summary>
        public Region RegionAt(Vector3 position)
        {
            Vector3 p = transform.InverseTransformPoint(position);
            if (!endless) return IslandRegion(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));
            return LandProbe.RegionAt(new Unity.Mathematics.float2(p.x, p.z), seed, new Unity.Mathematics.int2(Home.x, Home.y));
        }

        void TryPlaceCrystal(int x, int z, System.Random random)
        {
            int y = SurfaceHeight(x, z);
            if (y == 0 || blocks[x, y, z] != Block.Air || riverColumns.Contains(new Vector2Int(x, z))) return;
            if (Vector2.Distance(new Vector2(x, z), SpawnColumn) < 5f) return;
            int height = random.Next(1, 4);
            for (int i = 0; i < height; i++) SetIfAir(x, y + i, z, Block.Crystal);
            if (SurfaceHeight(x + 1, z) == y) SetIfAir(x + 1, y, z, Block.Crystal);
        }

        // ---------------------------------------------------------------- meshing

        /// <summary>36 bytes instead of 84: old graphics chips spend much of their time just reading vertices.</summary>
        [StructLayout(LayoutKind.Sequential)]
        struct Vertex
        {
            public Vector3 Position;
            public Color32 Normal;       // signed bytes
            public Color32 Color;
            public ushort U, V, Id, Ao;  // half floats: face uv, material id, ambient occlusion or water depth
            public Color32 Edges;        // rounded edges on blocks, shore sides on water
            public Color32 Corner;       // signed bytes: averaged corner direction for the outline
        }

        internal static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.SNorm8, 4),
        };

        readonly List<Vertex> vertices = new List<Vertex>();
        readonly List<int> solidIndices = new List<int>();
        readonly List<int> waterIndices = new List<int>();
        readonly List<Vector3> collisionPositions = new List<Vector3>();
        readonly int[] shade = new int[4];
        static readonly int[] SplitA = { 0, 1, 2, 0, 2, 3 }, SplitB = { 1, 2, 3, 1, 3, 0 };

        void BuildMeshes()
        {
            ReleaseChunks();
            for (int cx = 0; cx < SizeX; cx += ChunkSize)
            for (int cz = 0; cz < SizeZ; cz += ChunkSize)
                BuildChunk(new Vector2Int(cx / ChunkSize, cz / ChunkSize));
            BuildWater();
        }

        void BuildChunk(Vector2Int id)
        {
            int cx = id.x * ChunkSize, cz = id.y * ChunkSize;
            vertices.Clear(); solidIndices.Clear(); cubeCorners.Clear();
            LookAround(new Vector3Int(cx - NearRim, -NearRim, cz - NearRim));

            for (int x = cx; x < cx + ChunkSize; x++)
            for (int y = 0; y < SizeY; y++)
            for (int z = cz; z < cz + ChunkSize; z++)
            {
                if (near[NearIndex(x, y, z)] != 0) AddFaces(new Vector3Int(x, y, z));
            }

            if (!land.TryGetValue(id, out Land chunk)) land[id] = chunk = new Land();
            MeshRenderer renderer = ChunkRenderer($"Chunk {id.x},{id.y}");
            BuildCollision(renderer, chunk); // the blocks only; plants come after this point
            BeginGreens();
            for (int x = cx; x < cx + ChunkSize; x++)
            for (int y = 1; y < SizeY; y++)
            for (int z = cz; z < cz + ChunkSize; z++)
            {
                if (near[NearIndex(x, y, z)] == 2) AddLeaves(new Vector3Int(x, y, z));
                byte plant = plants[x, y, z];
                if (plant == NoPlant) continue;
                // Each plant has its own random shape, so editing one block never reshuffles the others.
                if (plant == Weed) AddWeed(new Vector3(x, y, z), ColumnTop(x, y, z) - y, new System.Random(CellSeed(x, y, z)));
                else AddPlant(new Vector3Int(x, y, z), plant);
            }
            EndGreens();

            renderer.enabled = vertices.Count > 0;
            if (vertices.Count == 0) return;

            if (chunk.Drawn == null) chunk.Drawn = NewMesh(renderer.name);
            FillMesh(chunk.Drawn);
            renderer.GetComponent<MeshFilter>().sharedMesh = chunk.Drawn;
            renderer.sharedMaterial = blockMaterial;
        }

        void BuildCollision(MeshRenderer renderer, Land chunk)
        {
            // One collider per chunk: breaking a block then only touches a small mesh, not the whole island.
            if (!renderer.TryGetComponent(out MeshCollider collider)) collider = renderer.gameObject.AddComponent<MeshCollider>();
            if (vertices.Count == 0)
            {
                collider.sharedMesh = null;
                return;
            }
            collisionPositions.Clear();
            collisionPositions.AddRange(cubeCorners); // plain blocks under the rounded leaves
            if (chunk.Solid == null) chunk.Solid = NewMesh(renderer.name + " Collision");
            chunk.Solid.Clear();
            chunk.Solid.SetVertices(collisionPositions);
            chunk.Solid.SetTriangles(solidIndices, 0);
            collider.sharedMesh = chunk.Solid; // assigning it again makes physics read the new shape
        }

        void FillMesh(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertexBufferParams(vertices.Count, Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count);
            mesh.subMeshCount = 1;
            mesh.SetTriangles(solidIndices, 0);
            mesh.RecalculateBounds();
        }

        MeshRenderer ChunkRenderer(string chunkName)
        {
            Transform child = transform.Find(chunkName);
            if (child == null)
            {
                child = new GameObject(chunkName, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                child.SetParent(transform, false);
            }
            return child.GetComponent<MeshRenderer>();
        }

        void AddVertex(Vector3 position, Vector3 normal, Color color, Vector4 data, Vector4 edges, Vector3 corner)
        {
            vertices.Add(new Vertex
            {
                Position = position,
                Normal = Signed(normal),
                Color = color,
                U = Mathf.FloatToHalf(data.x), V = Mathf.FloatToHalf(data.y),
                Id = Mathf.FloatToHalf(data.z), Ao = Mathf.FloatToHalf(data.w),
                Edges = new Color(edges.x, edges.y, edges.z, edges.w),
                Corner = Signed(corner),
            });
        }

        static Color32 Signed(Vector3 v) => new Color32(Signed(v.x), Signed(v.y), Signed(v.z), 0);
        static byte Signed(float f) => unchecked((byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(f, -1f, 1f) * 127f));

        static Mesh NewMesh(string meshName) => new Mesh
        {
            name = meshName,
            indexFormat = IndexFormat.UInt32,
            hideFlags = HideFlags.HideAndDontSave,
        };

        // Drawing a chunk asks "is this solid?" tens of thousands of times, so the answers for the chunk and a rim
        // around it are copied into one flat list first. Neighbours are then a fixed number of places away.
        const int NearRim = 2, NearX = ChunkSize + NearRim * 2, NearY = SizeY + NearRim * 2, NearZ = NearX;
        readonly byte[] near = new byte[NearX * NearY * NearZ]; // see Kinds.Family
        Vector3Int nearOrigin;

        int NearIndex(int x, int y, int z) => ((x - nearOrigin.x) * NearY + y - nearOrigin.y) * NearZ + z - nearOrigin.z;
        static int NearStep(Vector3Int d) => (d.x * NearY + d.y) * NearZ + d.z;

        void LookAround(Vector3Int origin)
        {
            nearOrigin = origin;
            int i = 0;
            for (int x = 0; x < NearX; x++)
            for (int y = 0; y < NearY; y++)
            for (int z = 0; z < NearZ; z++)
                {
                    var c = new Vector3Int(origin.x + x, origin.y + y, origin.z + z);
                    near[i++] = Solid(c) ? Kinds.Family((byte)BlockIn(c)) : (byte)0;
                }
        }

        /// <summary>Everything about a face direction that is the same for every block.</summary>
        class Side
        {
            public Vector3 Origin, U, V;
            public Color32 Normal;
            public int N, StepU, StepV;
            public bool Flip;
        }

        static readonly Side[] FaceSides = MakeSides();
        static readonly Color32[] CornerNormals = MakeCornerNormals();
        static readonly int[] CornerSteps = MakeCornerSteps();
        static readonly ushort HalfZero = Mathf.FloatToHalf(0f), HalfOne = Mathf.FloatToHalf(1f);
        static readonly ushort[] HalfAo = { Mathf.FloatToHalf(1f), Mathf.FloatToHalf(1f - 1 / 3f), Mathf.FloatToHalf(1f - 2 / 3f), Mathf.FloatToHalf(0f) };

        static Side[] MakeSides()
        {
            var sides = new Side[FaceNormals.Length];
            for (int i = 0; i < sides.Length; i++)
            {
                Vector3Int n = FaceNormals[i];
                // The shader derives the same axes from the normal, so keep these in step with ToonWorld.
                Vector3Int u = n.x != 0 ? new Vector3Int(0, 0, 1) : new Vector3Int(1, 0, 0);
                Vector3Int v = n.y != 0 ? new Vector3Int(0, 0, 1) : new Vector3Int(0, 1, 0);
                sides[i] = new Side
                {
                    Origin = Vector3.Max(n, Vector3.zero), U = u, V = v, Normal = Signed(n),
                    N = NearStep(n), StepU = NearStep(u), StepV = NearStep(v),
                    Flip = Vector3.Dot(Vector3.Cross(u, v), n) < 0f,
                };
            }
            return sides;
        }

        static int[] MakeCornerSteps()
        {
            var steps = new int[8];
            for (int i = 0; i < 8; i++) steps[i] = NearStep(new Vector3Int(i & 1, (i >> 1) & 1, (i >> 2) & 1));
            return steps;
        }

        /// <summary>
        /// Points away from the solid cells around a lattice corner; used to push the outline out evenly.
        /// There are only 256 ways to fill the 8 cells, so all answers are worked out once.
        /// </summary>
        static Color32[] MakeCornerNormals()
        {
            var normals = new Color32[256];
            for (int mask = 0; mask < 256; mask++)
            {
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < 8; i++)
                    if ((mask & (1 << i)) == 0) sum += Vector3.one * 0.5f - new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1);
                normals[mask] = Signed(sum.sqrMagnitude < 0.001f ? Vector3.zero : sum.normalized);
            }
            return normals;
        }

        /// <summary>Adds every open face of a block. The surroundings must be in the list already.</summary>
        void AddFaces(Vector3Int cell)
        {
            int here = NearIndex(cell.x, cell.y, cell.z);
            bool any = false;
            Color32 color = default;
            ushort id = 0;
            foreach (Side side in FaceSides)
            {
                int front = here + side.N;
                if (near[front] != 0) continue;
                if (!any)
                {
                    Block block = BlockIn(cell);
                    color = Tinted(block, cell);
                    id = Mathf.FloatToHalf(MaterialId(block));
                    any = true;
                }
                AddFace(cell, side, here, front, color, id);
            }
        }

        void AddFace(Vector3Int cell, Side side, int here, int front, Color32 color, ushort id)
        {
            int u = side.StepU, v = side.StepV;
            var edges = new Color32(Open(here - u, side.N), Open(here + u, side.N), Open(here - v, side.N), Open(here + v, side.N));
            Vector3 origin = cell + side.Origin;
            byte family = near[here];
            // The corner of the grid at this face's origin belongs to the cell it starts.
            int originIndex = here + (side.N > 0 ? side.N : 0);

            int start = vertices.Count;
            for (int i = 0; i < 4; i++)
            {
                int cu = i == 1 || i == 2 ? 1 : 0, cv = i >= 2 ? 1 : 0;
                int a = cu == 1 ? u : -u, b = cv == 1 ? v : -v;
                bool sideA = near[front + a] != 0, sideB = near[front + b] != 0;
                int dark = sideA && sideB ? 3 : (sideA ? 1 : 0) + (sideB ? 1 : 0) + (near[front + a + b] != 0 ? 1 : 0);
                shade[i] = dark;

                int corner = originIndex + cu * u + cv * v, mask = 0;
                bool same = family > 1;
                for (int k = 0; k < 8; k++)
                {
                    byte there = near[corner - CornerSteps[k]];
                    if (there == 0) continue;
                    mask |= 1 << k;
                    same &= there == family;
                }
                Vector3 place = origin + side.U * cu + side.V * cv;
                cubeCorners.Add(place);
                if (same) place += Rounded(mask, Vector3Int.RoundToInt(place), family);

                vertices.Add(new Vertex
                {
                    Position = place,
                    Normal = side.Normal,
                    Color = color,
                    U = cu == 1 ? HalfOne : HalfZero, V = cv == 1 ? HalfOne : HalfZero,
                    Id = id, Ao = HalfAo[dark],
                    Edges = edges,
                    Corner = CornerNormals[mask],
                });
            }

            // Split along the brighter diagonal so corner shading interpolates evenly.
            int[] order = shade[0] + shade[2] <= shade[1] + shade[3] ? SplitA : SplitB;
            for (int i = 0; i < 6; i += 3)
            {
                solidIndices.Add(start + order[i]);
                solidIndices.Add(start + order[side.Flip ? i + 2 : i + 1]);
                solidIndices.Add(start + order[side.Flip ? i + 1 : i + 2]);
            }
        }

        static Vector3 Rounded(int mask, Vector3Int corner, byte family)
        {
            int solids = 0;
            Vector3 open = Vector3.zero;
            for (int i = 0; i < 8; i++)
                if ((mask & (1 << i)) != 0) solids++;
                else open += Vector3.one * 0.5f - new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1);
            return Greenery.Shift(solids, open, new Unity.Mathematics.int3(corner.x, corner.y, corner.z), family);
        }

        // Leaves and plants come from Greenery, which writes into lists that also work in jobs.
        readonly List<Vector3> cubeCorners = new List<Vector3>();
        NativeList<SectionMesher.Vertex> greens;
        NativeList<int> greenIndices;

        void BeginGreens()
        {
            greens = new NativeList<SectionMesher.Vertex>(4096, Allocator.TempJob);
            greenIndices = new NativeList<int>(8192, Allocator.TempJob);
        }

        void EndGreens()
        {
            int first = vertices.Count;
            NativeArray<Vertex> made = greens.AsArray().Reinterpret<Vertex>();
            for (int i = 0; i < made.Length; i++) vertices.Add(made[i]);
            for (int i = 0; i < greenIndices.Length; i++) solidIndices.Add(first + greenIndices[i]);
            greens.Dispose();
            greenIndices.Dispose();
        }

        void AddPlant(Vector3Int c, byte plant)
        {
            Block ground = Get(c.x, c.y - 1, c.z);
            Greenery.Grow(ref greens, ref greenIndices, (Vector3)c, new Unity.Mathematics.int3(c.x, c.y, c.z), plant, Linear(ground.IsMossy() ? ground : Block.Moss));
        }

        void AddLeaves(Vector3Int c)
        {
            int here = NearIndex(c.x, c.y, c.z);
            Block kind = BlockIn(c);
            for (int f = 0; f < FaceSides.Length; f++)
            {
                if (f == 3 || near[here + FaceSides[f].N] != 0) continue;
                Vector3 n = FaceNormals[f];
                Greenery.Leaves(ref greens, ref greenIndices, c + Vector3.one * 0.5f + n * 0.45f, n, new Unity.Mathematics.int3(c.x, c.y, c.z), f, (byte)kind, Linear(kind), 1f);
            }
        }

        /// <summary>255 where the face ends in the open, so the shader can round that edge.</summary>
        byte Open(int beside, int front) => near[beside] != 0 || near[beside + front] != 0 ? (byte)0 : (byte)255;

        int ColumnTop(int x, int y, int z)
        {
            while (Get(x, y, z) == Block.Water) y++;
            return y;
        }

        /// <summary>Tall ribbons that sway on the lake bed and stop short of the surface.</summary>
        void AddWeed(Vector3 cell, int depth, System.Random random)
        {
            if (depth < 2) return;
            float R(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
            Color foot = Color.Lerp(moss, soil, 0.45f) * 0.75f, tip = Color.Lerp(moss, goldPuff, R(0.1f, 0.5f));
            for (int i = random.Next(2, 5); i > 0; i--)
            {
                Vector3 p = cell + new Vector3(R(0.15f, 0.85f), 0f, R(0.15f, 0.85f));
                float angle = R(0f, Mathf.PI), tall = Mathf.Min(R(0.7f, 2.4f), depth - 0.7f);
                Vector3 side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.09f;
                int s = vertices.Count;
                foreach (var (up, width) in new[] { (0f, -0.6f), (0f, 0.6f), (0.6f, -1f), (0.6f, 1f), (1f, 0f) })
                    AddVertex(p + side * width + Vector3.up * tall * up, Vector3.up, Color.Lerp(foot, tip, up).linear, new Vector4(0.5f, up * 1.6f, IdSprig, 1f), Vector4.zero, Vector3.zero);
                solidIndices.AddRange(new[] { s, s + 2, s + 1, s + 1, s + 2, s + 3, s + 2, s + 4, s + 3, s, s + 1, s + 2, s + 1, s + 3, s + 2, s + 2, s + 3, s + 4 });
            }
        }

        /// <summary>Whole number: the family. Behind the point: which pattern of that family. See ToonWorld.</summary>
        static float MaterialId(Block b)
        {
            switch (b)
            {
                case Block.Frost: return IdMoss + 0.1f;
                case Block.FrostStone: return IdStone + 0.1f;
                case Block.GloomStone: return IdStone + 0.2f;
                case Block.SunStone: return IdStone + 0.3f;
                case Block.RedStone: return IdStone + 0.4f;
                case Block.CinderStone: return IdStone + 0.1f;
                case Block.MagmaStone: return IdStone + 0.46f;
                case Block.PineWood: return 0.2f;
                case Block.GlowStem: return 0.3f;
                case Block.PalmWood: return 0.4f;
                case Block.PineLeaf: return IdPuff + 0.1f;
                case Block.GlowCap: return IdPuff + 0.2f;
                case Block.PalmLeaf: return IdPuff + 0.3f;
                case Block.Crystal: return IdCrystal;
                case Block.Planks: return 3.5f; // between the leaves and the crystals
                case Block.Cobble: return IdStone + 0.2f;
            }
            if (b.IsMossy()) return IdMoss;
            return b.IsRock() ? IdStone : b.IsLeaf() ? IdPuff : b.IsWood() ? 0.1f : IdPlain;
        }

        /// <summary>The block at a world position.</summary>
        public Block BlockAt(Vector3 worldPosition)
        {
            Vector3Int c = Vector3Int.FloorToInt(transform.InverseTransformPoint(worldPosition));
            return Get(c.x, c.y, c.z);
        }

        public Color Palette(Block b)
        {
            Color c = Color.white;
            switch (b)
            {
                case Block.Moss: c = moss; break;
                case Block.Soil: c = soil; break;
                case Block.Stone: c = stone; break;
                case Block.Sand: c = sand; break;
                case Block.Trunk: c = trunk; break;
                case Block.CoralPuff: c = coralPuff; break;
                case Block.GoldPuff: c = goldPuff; break;
                case Block.Crystal: c = crystal; break;
                case Block.EmberMoss: c = new Color(0.93f, 0.50f, 0.31f); break;
                case Block.Frost: c = new Color(0.88f, 0.94f, 1.00f); break;
                case Block.GloomMoss: c = new Color(0.36f, 0.33f, 0.66f); break;
                case Block.FrostStone: c = new Color(0.55f, 0.72f, 0.90f); break;
                case Block.GloomStone: c = new Color(0.33f, 0.31f, 0.50f); break;
                case Block.SunStone: c = new Color(0.95f, 0.64f, 0.46f); break;
                case Block.RedStone: c = new Color(0.70f, 0.38f, 0.42f); break;
                case Block.PineWood: c = new Color(0.60f, 0.55f, 0.66f); break;
                case Block.EmberWood: c = new Color(0.33f, 0.20f, 0.28f); break;
                case Block.GlowStem: c = new Color(0.84f, 0.76f, 0.92f); break;
                case Block.PalmWood: c = new Color(0.72f, 0.50f, 0.42f); break;
                case Block.PineLeaf: c = new Color(0.20f, 0.50f, 0.62f); break;
                case Block.AmberLeaf: c = new Color(0.97f, 0.56f, 0.22f); break;
                case Block.GlowCap: c = new Color(0.22f, 0.82f, 0.80f); break;
                case Block.PalmLeaf: c = new Color(0.44f, 0.76f, 0.44f); break;
                case Block.Ash: c = new Color(0.36f, 0.30f, 0.38f); break;
                case Block.CinderStone: c = new Color(0.25f, 0.21f, 0.30f); break;
                case Block.MagmaStone: c = new Color(1.00f, 0.45f, 0.20f); break;
                case Block.CharWood: c = new Color(0.20f, 0.16f, 0.22f); break;
                case Block.Planks: c = new Color(0.80f, 0.52f, 0.36f); break;
                case Block.Cobble: c = new Color(0.66f, 0.63f, 0.74f); break;
                case Block.LilacPuff: c = new Color(0.74f, 0.58f, 0.96f); break;
                case Block.Sprig: case Block.TallGrass: c = moss * 1.15f; break;
                case Block.Flower: c = new Color(1f, 0.62f, 0.62f); break;
                case Block.EmberFern: c = new Color(0.95f, 0.46f, 0.26f); break;
                case Block.FrostReed: c = new Color(0.78f, 0.90f, 1f); break;
                case Block.GlowButton: c = new Color(0.30f, 0.92f, 0.85f); break;
                case Block.DryBrush: c = new Color(0.86f, 0.62f, 0.46f); break;
            }
            return c;
        }

        Color Tinted(Block b, Vector3Int cell)
        {
            Color c = Palette(b);
            float shade = 0.97f + 0.06f * Mathf.Repeat(Mathf.Sin(cell.x * 12.99f + cell.y * 37.7f + cell.z * 78.23f) * 437.58f, 1f);
            // Vertex colours reach the shader untouched, so convert to linear here.
            return (c * shade).linear;
        }
    }
}
