using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>
    /// The endless world: 32 x 32 pieces are made around Wick on other processor cores and dropped again behind.
    /// Only what the player changed is remembered, and written to disk.
    /// </summary>
    public partial class BlockWorld
    {
        [Header("Endless World")]
        [Tooltip("Off: the small hand-made island. On: endless floating lands.")]
        [SerializeField] bool endless = false;
        [SerializeField] Material farMaterial;
        [SerializeField] Material updraftMaterial;
        [Tooltip("Real blocks up to this many pieces of 32 blocks away.")]
        [SerializeField, Range(2, 8)] int nearPieces = 3;
        [Tooltip("Simple distant land up to this many tiles of 128 blocks away.")]
        [SerializeField, Range(0, 7)] int farTiles = 5;

        const int PieceSize = LandShape.Size, Tall = LandShape.Height, Layers = Tall / PieceSize;
        const int MostFills = 2, MostBuilds = 6, MaskSize = 64, AirCell = 140;
        const float InkReach = 72f; // ink lines get thinner and end here
        const float GreenReach = 48f; // plants and loose leaves are only drawn up to here
        const MeshUpdateFlags Quick = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
        const float FrameBudget = 2f; // milliseconds a frame may spend on bringing in new land

        class Piece
        {
            public Vector2Int Id;
            public NativeArray<byte> Blocks;
            public NativeArray<short> Top, Bottom;
            public JobHandle Filling;
            public bool Ready, Started, Shown;
            public bool TooFar; // kept in memory, but the simple distant land is drawn instead
            public int Waiting; // sections still being built for the first time
            public byte[] Water;
            public readonly HashSet<Vector3Int> Wet = new HashSet<Vector3Int>();
            public readonly Section[] Sections = new Section[Layers];
            public GameObject WaterObject;
            public bool Solid
            {
                get
                {
                    if (!Shown) return false;
                    foreach (Section s in Sections) if (!s.HasCollision) return false;
                    return true;
                }
            }
        }

        class Section
        {
            public Vector3Int Id;
            public GameObject Object;
            public MeshRenderer Renderer;
            public MeshCollider Collider;
            public Mesh Drawn, Hard;
            public int Version;
            public bool HasCollision, Busy;
            public int AllIndices, BareIndices; // with and without plants and loose leaves
            public bool Bare; // far away: only the blocks are drawn
            public ulong Through = AllOpen; // see SectionMesher.FindOpenings
        }

        /// <summary>One section being turned into a mesh on another core.</summary>
        class Work
        {
            public NativeArray<byte> Cells;
            public NativeArray<float2> Light;
            public NativeArray<int> Info;
            public NativeList<float3> Crystals;
            public NativeList<SectionMesher.Vertex> Vertices;
            public NativeList<int> Indices;
            public NativeList<float3> Hard;
            public JobHandle Handle;
            public Piece Piece;
            public Section Section;
            public int Version;
            public bool First, Collision;
        }

        struct Baking { public JobHandle Handle; public Section Section; public int Version; }
        struct Bake : IJob { public int Mesh; public void Execute() => Physics.BakeMesh(Mesh, false); }

        class Tile
        {
            public NativeList<LandShape.FarVertex> Vertices;
            public NativeList<int> Indices;
            public JobHandle Handle;
            public bool Done;
            public GameObject Object;
            public Mesh Mesh;
            public int Step;
            public Tile Better; // the same place in the other size of steps, while it is being made
        }

        static readonly VertexAttributeDescriptor[] FarLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
        };
        static readonly int NearMaskId = Shader.PropertyToID("_WickNear");

        readonly Dictionary<Vector2Int, Piece> pieces = new Dictionary<Vector2Int, Piece>();
        readonly Dictionary<Vector2Int, Tile> tiles = new Dictionary<Vector2Int, Tile>();
        readonly Dictionary<Vector2Int, Updraft> airs = new Dictionary<Vector2Int, Updraft>();
        readonly List<Work> building = new List<Work>();
        readonly Stack<Work> spareWork = new Stack<Work>();
        readonly List<Baking> baking = new List<Baking>();
        readonly List<Vector3Int> urgentSections = new List<Vector3Int>(), waitingSections = new List<Vector3Int>();
        readonly List<Vector2Int> dropped = new List<Vector2Int>();
        readonly Stopwatch clock = new Stopwatch();
        Vector2Int[] ring; // offsets, nearest first
        Piece lastPiece;
        NativeArray<float4> looks;
        Texture2D nearMask;
        Material inkedLook, plainLook; // with and without ink lines, which nobody can see from far away
        GameObject holder;
        Transform walker;
        Vector2Int home;
        bool homeKnown;
        float nextLook;

        public bool Endless => endless;
        public int Seed => seed;

        /// <summary>True when there is ground in this column, even where nothing has been made yet.</summary>
        public bool LandAt(float x, float z) => endless ? LandProbe.At(new Unity.Mathematics.float2(x, z), seed).Land > 0.8f : TopOf(Mathf.FloorToInt(x), Mathf.FloorToInt(z)) > 0;

        /// <summary>Height of the open ground, also far away where no blocks exist yet. Very low over open sky.</summary>
        public float GroundHeight(float x, float z)
        {
            int top = TopOf(Mathf.FloorToInt(x), Mathf.FloorToInt(z));
            if (top > 0) return top;
            if (!endless || PieceAt(Mathf.FloorToInt(x), Mathf.FloorToInt(z)) != null) return -999f;
            LandShape.Column c = LandProbe.At(new Unity.Mathematics.float2(x, z), seed);
            return c.Land < 0.02f ? -999f : c.Top;
        }

        /// <summary>The animals that are friends of Wick, as Creatures wrote them down.</summary>
        public byte[] SavedAnimals { get; private set; }
        /// <summary>What lies around in the world, as DroppedItems wrote it.</summary>
        public byte[] SavedDrops { get; set; }
        /// <summary>What people think of Wick, as TownMemory wrote it.</summary>
        public byte[] SavedPeople { get; set; }
        /// <summary>Raised right before the world is written to its file.</summary>
        public event System.Action Saving;
        /// <summary>Something changed that is worth saving.</summary>
        public void Touch() => changed = true;
        public void KeepAnimals(byte[] data, bool saveSoon)
        {
            SavedAnimals = data;
            changed |= saveSoon;
        }
        /// <summary>How many pieces of land are there in full detail, for tests and tuning.</summary>
        public int ShownPieces { get { int n = 0; foreach (Piece p in pieces.Values) if (p.Shown) n++; return n; } }
        public int FarTilesShown { get { int n = 0; foreach (Tile t in tiles.Values) if (t.Done) n++; return n; } }

        static Vector2Int PieceOf(int x, int z) => new Vector2Int(x >> 5, z >> 5);
        static int PieceIndex(int x, int y, int z) => ((x & 31) * PieceSize + (z & 31)) * Tall + y;
        static float Distance(Vector2Int a, Vector2Int b) => Mathf.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

        Piece PieceAt(int x, int z)
        {
            Vector2Int id = PieceOf(x, z);
            if (lastPiece != null && lastPiece.Id == id) return lastPiece;
            if (!pieces.TryGetValue(id, out Piece p) || !p.Ready) return null;
            return lastPiece = p;
        }

        // ---------------------------------------------------------------- blocks

        Block EndlessGet(int x, int y, int z)
        {
            if (y < 0 || y >= Tall) return Block.Air;
            Piece p = PieceAt(x, z);
            if (p == null) return Block.Air;
            byte b = p.Blocks[PieceIndex(x, y, z)];
            return Kinds.IsPlant(b) ? Block.Air : (Block)b;
        }

        void SetBlock(Vector3Int c, Block b)
        {
            if (!endless) { blocks[c.x, c.y, c.z] = b; return; }
            SetCode(c, (byte)b);
        }

        void SetCode(Vector3Int c, byte code)
        {
            Piece p = PieceAt(c.x, c.z);
            int at = PieceIndex(c.x, c.y, c.z);
            if (p.Shown && (code == (byte)Block.Crystal) != (p.Blocks[at] == (byte)Block.Crystal)) MarkGlow(c);
            p.Blocks[at] = code;
            int column = (c.x & 31) * PieceSize + (c.z & 31);
            if (Kinds.IsGround(code))
            {
                if (c.y + 1 > p.Top[column]) p.Top[column] = (short)(c.y + 1);
                if (c.y < p.Bottom[column]) p.Bottom[column] = (short)c.y;
                return;
            }
            // A new hole lets daylight in.
            int first = column * Tall;
            if (c.y + 1 == p.Top[column])
            {
                int y = c.y;
                while (y >= 0 && !Kinds.IsGround(p.Blocks[first + y])) y--;
                p.Top[column] = (short)(y + 1);
            }
            if (c.y == p.Bottom[column])
            {
                int y = c.y;
                while (y < Tall && !Kinds.IsGround(p.Blocks[first + y])) y++;
                p.Bottom[column] = (short)y;
            }
        }

        byte PlantIn(Vector3Int c)
        {
            if (!endless) return plants[c.x, c.y, c.z];
            Piece p = PieceAt(c.x, c.z);
            if (p == null) return NoPlant;
            byte b = p.Blocks[PieceIndex(c.x, c.y, c.z)];
            return Kinds.IsPlant(b) ? b : NoPlant;
        }

        void SetPlant(Vector3Int c, byte plant)
        {
            if (!endless) plants[c.x, c.y, c.z] = plant;
            else if (plant != NoPlant) SetCode(c, plant);
            else if (PlantIn(c) != NoPlant) SetCode(c, 0);
        }

        byte WaterIn(int x, int y, int z)
        {
            if (!endless) return water[x, y, z];
            Piece p = PieceAt(x, z);
            return p?.Water == null ? (byte)0 : p.Water[PieceIndex(x, y, z)];
        }

        void SetWaterIn(Vector3Int c, byte level)
        {
            if (!endless) { water[c.x, c.y, c.z] = level; return; }
            Piece p = PieceAt(c.x, c.z);
            if (p.Water == null) p.Water = new byte[PieceSize * PieceSize * Tall];
            p.Water[PieceIndex(c.x, c.y, c.z)] = level;
            if (level == 0) p.Wet.Remove(c); else p.Wet.Add(c);
        }

        // ---------------------------------------------------------------- remembering changes

        readonly Dictionary<Vector2Int, Dictionary<int, byte>> changes = new Dictionary<Vector2Int, Dictionary<int, byte>>();
        const int SaveMark = 0x4B434957, SaveVersion = 1;
        const float SaveEvery = 20f;
        bool changed;
        float nextSave;
        Vector3? savedPlace;
        /// <summary>The time in the saved world, in days; below zero when it is not known.</summary>
        public double SavedDays { get; private set; } = -1.0;

        /// <summary>What Wick carries, one number per hotbar slot; null when nothing was saved. BlockTool shares its own list here.</summary>
        public int[] Pockets { get; set; }

        string SavePath
        {
            get
            {
                // Automatic tests must never touch the player's own world.
                string folder = Application.isBatchMode ? Path.Combine(Application.dataPath, "..", "Temp") : Application.persistentDataPath;
                return Path.Combine(folder, $"Wickwild World {seed}{MapName}.save");
            }
        }
        /// <summary>The land was drawn anew once. Worlds from before keep their own file, because what was built there would not fit.</summary>
        const string MapName = " Wide";
        string OlderPath => SavePath.Replace(MapName + ".save", ".save");

        /// <summary>Notes what a cell holds now, so it comes back after the land was dropped or the game was closed.</summary>
        void Remember(Vector3Int c)
        {
            if (!endless) return;
            Vector2Int id = PieceOf(c.x, c.z);
            if (!changes.TryGetValue(id, out Dictionary<int, byte> list)) changes[id] = list = new Dictionary<int, byte>();
            byte code = PieceAt(c.x, c.z).Blocks[PieceIndex(c.x, c.y, c.z)];
            if (code == (byte)Block.Water && Level(c) != Source) code = 0; // running water finds its own way again
            list[PieceIndex(c.x, c.y, c.z)] = code;
            changed = true;
        }

        void Recall(Piece p)
        {
            if (!changes.TryGetValue(p.Id, out Dictionary<int, byte> list)) return;
            foreach (KeyValuePair<int, byte> change in list)
            {
                int i = change.Key, column = i / Tall;
                var c = new Vector3Int(p.Id.x * PieceSize + column / PieceSize, i % Tall, p.Id.y * PieceSize + column % PieceSize);
                SetCode(c, change.Value);
                if (Kinds.IsSolid(change.Value)) placed.Add(c);
                if (change.Value != (byte)Block.Water) continue;
                SetWaterIn(c, Source);
                dirtyChunks.Add(p.Id);
                foreach (Vector3Int n in FaceNormals) Wake(c + n);
            }
        }

        public void Save()
        {
            if (!endless || !Application.isPlaying || LastGround == Vector3.zero) return; // nothing was played yet
            changed = false;
            Saving?.Invoke();
            string path = SavePath, fresh = path + ".new";
            try
            {
                using (var file = new BinaryWriter(File.Create(fresh)))
                {
                    file.Write(SaveMark);
                    file.Write(SaveVersion);
                    Vector3 at = LastGround;
                    file.Write(at.x); file.Write(at.y); file.Write(at.z);
                    int slots = Pockets?.Length ?? 0;
                    file.Write(slots);
                    for (int i = 0; i < slots; i++) file.Write(Pockets[i]);
                    file.Write(changes.Count);
                    foreach (KeyValuePair<Vector2Int, Dictionary<int, byte>> piece in changes)
                    {
                        file.Write(piece.Key.x); file.Write(piece.Key.y); file.Write(piece.Value.Count);
                        foreach (KeyValuePair<int, byte> change in piece.Value) { file.Write(change.Key); file.Write(change.Value); }
                    }
                    file.Write(DayNight.Days);
                    file.Write(SavedAnimals?.Length ?? 0);
                    if (SavedAnimals != null) file.Write(SavedAnimals); // new things go at the end, so older worlds can still be read
                    file.Write(SavedDrops?.Length ?? 0);
                    if (SavedDrops != null) file.Write(SavedDrops);
                    file.Write(SavedPeople?.Length ?? 0);
                    if (SavedPeople != null) file.Write(SavedPeople);
                }
                // The old file stays until the new one is complete.
                if (File.Exists(path)) File.Replace(fresh, path, path + ".old"); else File.Move(fresh, path);
            }
            catch (IOException e) { UnityEngine.Debug.LogWarning("The world could not be saved: " + e.Message); }
        }

        void LoadSave()
        {
            changes.Clear();
            savedPlace = null;
            SavedDays = -1.0;
            SavedAnimals = null;
            SavedDrops = null;
            SavedPeople = null;
            Pockets = null;
            if (!Application.isPlaying) return;
            bool older = !File.Exists(SavePath) && File.Exists(OlderPath);
            if (!older && !File.Exists(SavePath)) return;
            try
            {
                using var file = new BinaryReader(File.OpenRead(older ? OlderPath : SavePath));
                if (file.ReadInt32() != SaveMark || file.ReadInt32() != SaveVersion) throw new IOException("unknown format");
                var at = new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
                int[] pockets = new int[file.ReadInt32()];
                for (int i = 0; i < pockets.Length; i++) pockets[i] = file.ReadInt32();
                for (int n = file.ReadInt32(); n > 0; n--)
                {
                    var id = new Vector2Int(file.ReadInt32(), file.ReadInt32());
                    var list = new Dictionary<int, byte>();
                    for (int k = file.ReadInt32(); k > 0; k--) { int i = file.ReadInt32(); list[i] = file.ReadByte(); }
                    changes[id] = list;
                }
                if (file.BaseStream.Length - file.BaseStream.Position >= sizeof(double)) SavedDays = file.ReadDouble();
                if (file.BaseStream.Length - file.BaseStream.Position >= sizeof(int)) { int size = file.ReadInt32(); if (size > 0 && size <= file.BaseStream.Length - file.BaseStream.Position) SavedAnimals = file.ReadBytes(size); }
                if (file.BaseStream.Length - file.BaseStream.Position >= sizeof(int)) { int size = file.ReadInt32(); if (size > 0 && size <= file.BaseStream.Length - file.BaseStream.Position) SavedDrops = file.ReadBytes(size); }
                if (file.BaseStream.Length - file.BaseStream.Position >= sizeof(int)) { int size = file.ReadInt32(); if (size > 0 && size <= file.BaseStream.Length - file.BaseStream.Position) SavedPeople = file.ReadBytes(size); }
                Pockets = pockets;
                if (older)
                {
                    // Only the bag comes along into the new land.
                    changes.Clear();
                    SavedAnimals = null;
                    SavedDrops = null;
                    SavedPeople = null;
                    SavedDays = -1.0;
                    return;
                }
                savedPlace = at;
            }
            catch (IOException e)
            {
                // Keep the damaged file: starting fresh must not write over it.
                changes.Clear();
                if (older) return; // that file is left alone
                string aside = SavePath + ".damaged";
                if (!File.Exists(aside)) File.Move(SavePath, aside);
                UnityEngine.Debug.LogWarning($"The saved world could not be read ({e.Message}). It was kept as {aside}.");
            }
        }

        // ---------------------------------------------------------------- where Wick is

        /// <summary>The last firm ground Wick stood on.</summary>
        public Vector3 LastGround { get; set; }

        /// <summary>Where a new game starts: open, level ground with mountains in view.</summary>
        Vector2Int Home
        {
            get
            {
                if (homeKnown) return home;
                homeKnown = true;
                var best = Vector2Int.zero;
                float most = float.MinValue;
                for (int ringNow = 0; ringNow < 60 && most < 1.5f; ringNow++)
                for (int x = -ringNow; x <= ringNow; x++)
                for (int z = -ringNow; z <= ringNow; z++)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) != ringNow) continue;
                    var p = new float2(x, z) * 24f;
                    LandShape.Column c = LandProbe.At(p, seed);
                    if (c.Land < 0.99f || c.Mount > 0.02f || c.Hills > 0.15f || c.Town > 0f || LandProbe.RegionAt(p, seed, 0) != Region.Puffwood) continue;
                    bool deep = true;
                    for (int i = 0; i < 8 && deep; i++) deep = LandProbe.RegionAt(p + 90f * new float2(math.cos(i * 0.785f), math.sin(i * 0.785f)), seed, 0) == Region.Puffwood;
                    for (int i = 0; i < 12 && deep; i++) deep = LandProbe.RegionAt(p + 280f * new float2(math.cos(i * 0.524f), math.sin(i * 0.524f)), seed, 0) != Region.Cinderpeaks; // no dragons at the door
                    if (!deep) continue;
                    float score = 0f;
                    for (int i = 0; i < 8; i++)
                    {
                        float2 d = new float2(math.cos(i * 0.785f), math.sin(i * 0.785f));
                        score = math.max(score, LandProbe.At(p + d * 210f, seed).Mount * 1.6f);
                        score -= math.abs(LandProbe.At(p + d * 10f, seed).Top - c.Top) * 0.03f;
                    }
                    if (score > most) { most = score; best = new Vector2Int(x * 24, z * 24); }
                }
                return home = best;
            }
        }

        /// <summary>Where this game goes on: the saved place, or the start.</summary>
        public Vector3 StartPoint
        {
            get
            {
                if (!endless || savedPlace == null) return SpawnPoint;
                Vector3 p = savedPlace.Value;
                EnsureAround(p, 1);
                Vector3Int c = SafeSpawnCell(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z), Mathf.FloorToInt(p.y + 0.3f));
                return c + new Vector3(0.5f, 0.1f, 0.5f);
            }
        }

        /// <summary>Back to firm ground after falling off the world.</summary>
        public Vector3 RescuePoint
        {
            get
            {
                if (!endless || LastGround == Vector3.zero) return SpawnPoint;
                EnsureAround(LastGround, 1);
                Vector3Int c = SafeSpawnCell(Mathf.FloorToInt(LastGround.x), Mathf.FloorToInt(LastGround.z), Mathf.FloorToInt(LastGround.y + 0.3f));
                return c + new Vector3(0.5f, 0.1f, 0.5f);
            }
        }

        /// <summary>True when the blocks here are known, even far away where nothing needs collision.</summary>
        public bool KnownAt(Vector3 p) => !endless || PieceAt(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z)) != null;

        /// <summary>False while the ground here is still being made. Wick waits then instead of falling through.</summary>
        public bool ReadyAt(Vector3 p)
        {
            if (!endless) return true;
            return pieces.TryGetValue(PieceOf(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z)), out Piece piece) && piece.Solid;
        }

        /// <summary>A free cell at or near this height, or on top of the ground when height is below zero.</summary>
        Vector3Int SafeSpawnCell(int x, int z, int height)
        {
            for (int away = 0; away < 24; away++)
            for (int dx = -away; dx <= away; dx++)
            for (int dz = -away; dz <= away; dz++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != away) continue;
                Piece p = PieceAt(x + dx, z + dz);
                if (p == null) continue;
                int top = p.Top[((x + dx) & 31) * PieceSize + ((z + dz) & 31)];
                if (top == 0) continue;
                if (height >= 0 && away < 6)
                {
                    // The same cave or room first, before going up to the surface.
                    for (int up = 0; up < 4; up++)
                    {
                        var c = new Vector3Int(x + dx, height + up, z + dz);
                        if (Solid(c + Vector3Int.down) && !Solid(c) && !Solid(c + Vector3Int.up)) return c;
                    }
                    continue;
                }
                var open = new Vector3Int(x + dx, top, z + dz);
                while (open.y < Tall && (Solid(open) || Solid(open + Vector3Int.up))) open.y++;
                return open;
            }
            return new Vector3Int(x, Tall, z);
        }

        // ---------------------------------------------------------------- starting and stopping

        void StartEndless()
        {
            StopEndless();
            ToonNoise.Ensure();
            pending.Clear(); queued.Clear(); poured.Clear(); placed.Clear(); dirtyChunks.Clear(); fallsByChunk.Clear();
            homeKnown = false;
            LastGround = Vector3.zero;
            holder = new GameObject("Endless World (made while playing)") { hideFlags = HideFlags.DontSave };
            holder.AddComponent<ViewKeeper>().World = this;
            built.Clear();
            under.Clear();
            if (Application.isPlaying) Towns.Make(this, holder.transform);

            looks = Looks(Allocator.Persistent);
            nearMask = new Texture2D(MaskSize, MaskSize, TextureFormat.R8, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
            nearMask.SetPixelData(new byte[MaskSize * MaskSize], 0);
            nearMask.Apply();
            Shader.SetGlobalTexture(NearMaskId, nearMask);

            inkedLook = new Material(blockMaterial) { hideFlags = HideFlags.HideAndDontSave };
            inkedLook.SetFloat("_OutlineReach", InkReach);
            plainLook = new Material(blockMaterial) { hideFlags = HideFlags.HideAndDontSave };
            plainLook.SetShaderPassEnabled("SRPDefaultUnlit", false);

            var offsets = new List<Vector2Int>();
            for (int x = -nearPieces - 1; x <= nearPieces + 1; x++)
            for (int z = -nearPieces - 1; z <= nearPieces + 1; z++) offsets.Add(new Vector2Int(x, z));
            offsets.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            ring = offsets.ToArray();
            LoadSave();
        }

        /// <summary>Colour and material number of every kind of block, for SectionMesher.</summary>
        internal NativeArray<float4> Looks(Allocator allocator)
        {
            var list = new NativeArray<float4>(Kinds.Count, allocator);
            for (Block b = Block.Moss; (int)b < Kinds.Count; b++) if (b.IsSolid()) list[(int)b] = new float4(Linear(b), MaterialId(b));
            return list;
        }

        float3 Linear(Block b) { Color c = Palette(b).linear; return new float3(c.r, c.g, c.b); }

        void StopEndless()
        {
            foreach (Work w in building) { w.Handle.Complete(); Release(w); }
            building.Clear();
            foreach (Work w in spareWork) Release(w);
            spareWork.Clear();
            foreach (Baking b in baking) b.Handle.Complete();
            baking.Clear();
            foreach (Piece p in pieces.Values) Release(p);
            pieces.Clear();
            foreach (Tile t in tiles.Values) Release(t);
            tiles.Clear();
            airs.Clear();
            lastPiece = null;
            urgentSections.Clear(); waitingSections.Clear();
            if (looks.IsCreated) looks.Dispose();
            if (nearMask != null) DestroyImmediate(nearMask);
            if (inkedLook != null) DestroyImmediate(inkedLook);
            if (plainLook != null) DestroyImmediate(plainLook);
            if (holder != null) { if (Application.isPlaying) Destroy(holder); else DestroyImmediate(holder); }
            holder = null;
        }

        static void Release(Work w)
        {
            w.Cells.Dispose(); w.Light.Dispose(); w.Info.Dispose(); w.Crystals.Dispose(); w.Vertices.Dispose(); w.Indices.Dispose(); w.Hard.Dispose();
        }

        void Release(Piece p)
        {
            p.Filling.Complete();
            p.Blocks.Dispose(); p.Top.Dispose(); p.Bottom.Dispose();
            foreach (Section s in p.Sections)
            {
                if (s == null) continue;
                s.Version++; // whatever is still being built for it is thrown away
                Release(ref s.Drawn);
                Release(ref s.Hard);
                Remove(s.Object);
            }
            Remove(p.WaterObject);
            if (waterMeshes.TryGetValue(p.Id, out Mesh mesh)) { Release(ref mesh); waterMeshes.Remove(p.Id); }
            fallsByChunk.Remove(p.Id);
            dirtyChunks.Remove(p.Id);
        }

        void Release(Tile t)
        {
            t.Handle.Complete();
            if (t.Vertices.IsCreated) { t.Vertices.Dispose(); t.Indices.Dispose(); }
            Release(ref t.Mesh);
            Remove(t.Object);
            if (t.Better != null) Release(t.Better);
        }

        static void Remove(GameObject o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ---------------------------------------------------------------- pieces of land

        Piece Begin(Vector2Int id)
        {
            var p = new Piece
            {
                Id = id,
                Blocks = new NativeArray<byte>(PieceSize * PieceSize * Tall, Allocator.Persistent),
                Top = new NativeArray<short>(PieceSize * PieceSize, Allocator.Persistent),
                Bottom = new NativeArray<short>(PieceSize * PieceSize, Allocator.Persistent),
            };
            for (int i = 0; i < Layers; i++) p.Sections[i] = new Section { Id = new Vector3Int(id.x, i, id.y) };
            p.Filling = new LandShape.Fill
            {
                Origin = new int2(id.x, id.y) * PieceSize, Clear = new int2(Home.x, Home.y), Seed = seed,
                Towns = LandProbe.Towns(new float2(id.x + 0.5f, id.y + 0.5f) * PieceSize, PieceSize * 0.5f + 8f, seed),
                Roads = RoadMap.Pieces(new float2(id.x + 0.5f, id.y + 0.5f) * PieceSize, PieceSize * 0.5f + 8f, seed, out int roads), RoadCount = roads,
                Blocks = p.Blocks, Top = p.Top, Bottom = p.Bottom,
            }.Schedule();
            return pieces[id] = p;
        }

        void Finish(Piece p)
        {
            p.Filling.Complete();
            p.Ready = true;
            Recall(p);
        }

        bool Surrounded(Vector2Int id)
        {
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                if (!pieces.TryGetValue(id + new Vector2Int(x, z), out Piece p) || !p.Ready) return false;
            return true;
        }

        Work Prepare(Piece p, int layer)
        {
            Work w = spareWork.Count > 0 ? spareWork.Pop() : new Work
            {
                Cells = new NativeArray<byte>(SectionMesher.CellCount, Allocator.Persistent),
                Light = new NativeArray<float2>(SectionMesher.P * SectionMesher.P, Allocator.Persistent),
                Info = new NativeArray<int>(SectionMesher.InfoSize, Allocator.Persistent),
                Crystals = new NativeList<float3>(64, Allocator.Persistent),
                Vertices = new NativeList<SectionMesher.Vertex>(8192, Allocator.Persistent),
                Indices = new NativeList<int>(12288, Allocator.Persistent),
                Hard = new NativeList<float3>(8192, Allocator.Persistent),
            };
            w.Piece = p;
            w.Section = p.Sections[layer];
            w.Version = w.Section.Version;
            Piece At(int x, int z) => pieces[p.Id + new Vector2Int(x, z)];
            Piece a = At(-1, -1), b = At(-1, 0), c = At(-1, 1), d = At(0, -1), f = At(0, 1), g = At(1, -1), h = At(1, 0), i = At(1, 1);
            new SectionMesher.Gather
            {
                B0 = a.Blocks, B1 = b.Blocks, B2 = c.Blocks, B3 = d.Blocks, B4 = p.Blocks, B5 = f.Blocks, B6 = g.Blocks, B7 = h.Blocks, B8 = i.Blocks,
                T0 = a.Top, T1 = b.Top, T2 = c.Top, T3 = d.Top, T4 = p.Top, T5 = f.Top, T6 = g.Top, T7 = h.Top, T8 = i.Top,
                U0 = a.Bottom, U1 = b.Bottom, U2 = c.Bottom, U3 = d.Bottom, U4 = p.Bottom, U5 = f.Bottom, U6 = g.Bottom, U7 = h.Bottom, U8 = i.Bottom,
                Low = layer * PieceSize, Cells = w.Cells, Light = w.Light, Crystals = w.Crystals,
            }.Run();
            return w;
        }

        SectionMesher.Build BuildJob(Work w) => new SectionMesher.Build
        {
            Cells = w.Cells, Light = w.Light, Crystals = w.Crystals, Look = looks, Origin = new int3(w.Section.Id.x, w.Section.Id.y, w.Section.Id.z) * PieceSize,
            Vertices = w.Vertices, Indices = w.Indices, Hard = w.Hard, Info = w.Info,
        };

        void StartSection(Piece p, int layer, bool first, bool collision)
        {
            Work w = Prepare(p, layer);
            w.First = first;
            w.Collision = collision;
            w.Section.Busy = true;
            w.Handle = BuildJob(w).Schedule();
            building.Add(w);
        }

        /// <summary>Redraws at once, for changes right in front of the player.</summary>
        void BuildSectionNow(Piece p, int layer)
        {
            Work w = Prepare(p, layer);
            BuildJob(w).Run();
            Draw(w);
            Harden(w);
            w.Section.HasCollision = true;
            Mesh hard = w.Section.Hard;
            if (w.Section.Collider != null) w.Section.Collider.sharedMesh = hard != null && hard.vertexCount > 0 ? hard : null;
            spareWork.Push(w);
        }

        void Draw(Work w)
        {
            Section s = w.Section;
            bool any = w.Vertices.Length > 0;
            s.Through = (ulong)(uint)w.Info[SectionMesher.SeeThrough] | (ulong)(uint)w.Info[SectionMesher.SeeThrough + 1] << 18;
            viewChanged = true;
            if (s.Object == null)
            {
                if (!any) return;
                s.Object = new GameObject($"Land {s.Id.x},{s.Id.y},{s.Id.z}", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider)) { hideFlags = HideFlags.DontSave };
                s.Object.transform.SetParent(holder.transform, false);
                s.Object.transform.position = (Vector3)s.Id * PieceSize;
                s.Renderer = s.Object.GetComponent<MeshRenderer>();
                s.Renderer.sharedMaterial = inkedLook;
                s.Collider = s.Object.GetComponent<MeshCollider>();
                s.Drawn = NewMesh(s.Object.name);
                s.Object.GetComponent<MeshFilter>().sharedMesh = s.Drawn;
            }
            s.Drawn.Clear();
            if (!any) s.Renderer.enabled = false;
            if (!any) return;
            s.Drawn.SetVertexBufferParams(w.Vertices.Length, Layout);
            s.Drawn.SetVertexBufferData(w.Vertices.AsArray(), 0, 0, w.Vertices.Length, 0, Quick);
            s.Drawn.SetIndexBufferParams(w.Indices.Length, IndexFormat.UInt32);
            s.Drawn.SetIndexBufferData(w.Indices.AsArray(), 0, 0, w.Indices.Length, Quick);
            s.AllIndices = w.Indices.Length;
            s.BareIndices = w.Info[SectionMesher.HardIndices];
            s.Drawn.SetSubMesh(0, new SubMeshDescriptor(0, s.Bare ? s.BareIndices : s.AllIndices), Quick);
            s.Drawn.bounds = new Bounds(Vector3.one * (PieceSize * 0.5f), Vector3.one * (PieceSize + 1f));
        }

        void Harden(Work w)
        {
            Section s = w.Section;
            // The mesh may not change while physics is still preparing the last one.
            foreach (Baking b in baking) if (b.Section == s) b.Handle.Complete();
            int count = w.Info[SectionMesher.HardVertices], indices = w.Info[SectionMesher.HardIndices];
            if (s.Hard == null)
            {
                if (count == 0) return;
                s.Hard = NewMesh("Collision");
            }
            s.Hard.Clear();
            if (count == 0) return;
            s.Hard.SetVertices(w.Hard.AsArray());
            s.Hard.SetIndices(w.Indices.AsArray(), 0, indices, MeshTopology.Triangles, 0, false);
            s.Hard.bounds = new Bounds(Vector3.one * (PieceSize * 0.5f), Vector3.one * PieceSize);
        }

        /// <summary>Makes the land around a place right away: at the start, and after a jump to somewhere else.</summary>
        void EnsureAround(Vector3 place, int radius)
        {
            Vector2Int centre = PieceOf(Mathf.FloorToInt(place.x), Mathf.FloorToInt(place.z));
            for (int x = -radius - 1; x <= radius + 1; x++)
            for (int z = -radius - 1; z <= radius + 1; z++)
                if (!pieces.ContainsKey(centre + new Vector2Int(x, z))) Begin(centre + new Vector2Int(x, z));
            JobHandle.ScheduleBatchedJobs();
            for (int x = -radius - 1; x <= radius + 1; x++)
            for (int z = -radius - 1; z <= radius + 1; z++)
            {
                Piece p = pieces[centre + new Vector2Int(x, z)];
                if (!p.Ready) Finish(p);
            }
            for (int x = -radius; x <= radius; x++)
            for (int z = -radius; z <= radius; z++)
            {
                Piece p = pieces[centre + new Vector2Int(x, z)];
                if (p.Solid) continue;
                for (int i = 0; i < Layers; i++)
                {
                    if (p.Shown && p.Sections[i].HasCollision) continue;
                    p.Sections[i].Version++;
                    BuildSectionNow(p, i);
                }
                p.Started = true;
                Show(p, true);
            }
            nearMask.Apply();
        }

        void Show(Piece p, bool shown)
        {
            p.Shown = shown;
            viewChanged = maskChanged = true;
            nearMask.SetPixel(p.Id.x & (MaskSize - 1), p.Id.y & (MaskSize - 1), shown && !p.TooFar ? Color.white : Color.clear);
        }
        bool maskChanged;

        // ---------------------------------------------------------------- every frame

        void Stream()
        {
            if (walker == null)
            {
                var wick = FindAnyObjectByType<WickController>();
                if (wick == null) return;
                walker = wick.transform;
            }
            clock.Restart();
            Vector3 place = walker.position;
            Vector2Int centre = PieceOf(Mathf.FloorToInt(place.x), Mathf.FloorToInt(place.z));

            FinishWork();
            StartWork(centre);
            DropFarAway(centre);
            StreamTiles(place);
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + 0.15f;
                ChooseLooks(centre);
                PlaceAirs(place);
            }
            if (maskChanged) { nearMask.Apply(); maskChanged = false; }
            JobHandle.ScheduleBatchedJobs();
            if (changed && Time.time >= nextSave)
            {
                nextSave = Time.time + SaveEvery;
                Save();
            }
        }

        bool TimeLeft => clock.Elapsed.TotalMilliseconds < FrameBudget;

        void FinishWork()
        {
            for (int i = baking.Count - 1; i >= 0; i--)
            {
                Baking b = baking[i];
                if (!b.Handle.IsCompleted) continue;
                b.Handle.Complete();
                baking.RemoveAt(i);
                b.Section.Busy = false;
                if (b.Version != b.Section.Version) continue;
                b.Section.Collider.sharedMesh = b.Section.Hard; // already cooked, so this is quick
                b.Section.HasCollision = true;
            }
            for (int i = 0; i < building.Count && TimeLeft; i++)
            {
                Work w = building[i];
                if (!w.Handle.IsCompleted) continue;
                w.Handle.Complete();
                building.RemoveAt(i--);
                Section s = w.Section;
                s.Busy = false;
                if (w.Version == s.Version)
                {
                    Draw(w);
                    if (w.Vertices.Length == 0 || w.Info[SectionMesher.HardVertices] == 0)
                    {
                        if (s.Collider != null) s.Collider.sharedMesh = null;
                        s.HasCollision = true;
                    }
                    else if (w.Collision)
                    {
                        Harden(w);
                        s.Busy = true;
                        baking.Add(new Baking { Section = s, Version = s.Version, Handle = new Bake { Mesh = s.Hard.GetInstanceID() }.Schedule() });
                    }
                    else s.HasCollision = false;
                }
                if (w.First && --w.Piece.Waiting == 0 && pieces.TryGetValue(w.Piece.Id, out Piece still) && still == w.Piece) Show(w.Piece, true);
                spareWork.Push(w);
            }
        }

        void StartWork(Vector2Int centre)
        {
            // Corners next to a change are redrawn when there is time.
            if (waitingSections.Count > 0 && building.Count < MostBuilds)
            {
                Vector3Int id = waitingSections[0];
                waitingSections.RemoveAt(0);
                if (Surrounded(new Vector2Int(id.x, id.z)) && pieces[new Vector2Int(id.x, id.z)].Shown)
                {
                    Section s = pieces[new Vector2Int(id.x, id.z)].Sections[id.y];
                    s.Version++;
                    StartSection(pieces[new Vector2Int(id.x, id.z)], id.y, false, s.HasCollision);
                }
            }

            int filling = 0;
            foreach (Piece p in pieces.Values) if (!p.Ready && !p.Filling.IsCompleted) filling++;
            foreach (Vector2Int offset in ring)
            {
                Vector2Int id = centre + offset;
                if (!pieces.TryGetValue(id, out Piece p))
                {
                    if (filling >= MostFills) continue;
                    Begin(id);
                    filling++;
                    continue;
                }
                if (!p.Ready)
                {
                    if (p.Filling.IsCompleted && TimeLeft) Finish(p);
                    continue;
                }
                float away = offset.magnitude;
                if (!p.Started)
                {
                    if (away > nearPieces + 0.5f || building.Count >= MostBuilds || !TimeLeft || !Surrounded(id)) continue;
                    p.Started = true;
                    p.Waiting = Layers;
                    for (int i = 0; i < Layers; i++) StartSection(p, i, true, away < 1.5f);
                }
                else if (p.Shown && away < 1.5f && Surrounded(id))
                {
                    // Close enough to touch: now it needs collision too.
                    for (int i = 0; i < Layers && building.Count < MostBuilds; i++)
                        if (!p.Sections[i].HasCollision && !p.Sections[i].Busy) StartSection(p, i, false, true);
                }
            }
        }

        void DropFarAway(Vector2Int centre)
        {
            dropped.Clear();
            foreach (Vector2Int id in pieces.Keys)
                if (Mathf.Max(Mathf.Abs(id.x - centre.x), Mathf.Abs(id.y - centre.y)) > nearPieces + 2) dropped.Add(id);
            int left = 2; // giving memory back takes time as well
            foreach (Vector2Int id in dropped)
            {
                Piece p = pieces[id];
                if (left-- == 0) break;
                bool busy = false;
                foreach (Section s in p.Sections) busy |= s.Busy;
                if (busy || !p.Filling.IsCompleted) continue;
                if (p.Shown) Show(p, false);
                Release(p);
                pieces.Remove(id);
                lastPiece = null;
            }
        }

        const ulong AllOpen = (1ul << 36) - 1;
        bool viewChanged, farHidden;
        Matrix4x4 viewedWith;
        readonly Plane[] viewSides = new Plane[6];
        Section[] viewSections = new Section[0];
        bool[] viewSeen = new bool[0];
        byte[] viewEntered = new byte[0];

        /// <summary>Ink lines only close by, and beyond the edge the simple land takes over.</summary>
        void ChooseLooks(Vector2Int centre)
        {
            Vector3 eye = Camera.main.transform.position;
            foreach (Piece p in pieces.Values)
            {
                if (!p.Shown) continue;
                float away = Distance(p.Id, centre);
                bool tooFar = away > nearPieces + (p.TooFar ? 0.6f : 1.2f);
                if (tooFar != p.TooFar)
                {
                    p.TooFar = tooFar;
                    Show(p, true);
                }
                foreach (Section s in p.Sections)
                {
                    if (s.Renderer == null) continue;
                    Vector3 off = (Vector3)s.Id * PieceSize + Vector3.one * (PieceSize * 0.5f) - eye;
                    Vector3 gap = Vector3.Max(new Vector3(Mathf.Abs(off.x), Mathf.Abs(off.y), Mathf.Abs(off.z)) - Vector3.one * (PieceSize * 0.5f), Vector3.zero);
                    Material look = gap.sqrMagnitude > InkReach * InkReach ? plainLook : inkedLook;
                    if (s.Renderer.sharedMaterial != look) s.Renderer.sharedMaterial = look;
                    bool bare = gap.sqrMagnitude > GreenReach * GreenReach;
                    if (bare == s.Bare) continue;
                    s.Bare = bare;
                    if (s.AllIndices == s.BareIndices || s.Drawn == null || s.Drawn.vertexCount == 0) continue;
                    Bounds bounds = s.Drawn.bounds;
                    s.Drawn.SetSubMesh(0, new SubMeshDescriptor(0, bare ? s.BareIndices : s.AllIndices), Quick);
                    s.Drawn.bounds = bounds;
                }
            }
        }

        /// <summary>False when a section is wholly outside the picture. A little slack hides that the camera moves on after this.</summary>
        bool InView(Vector3 section)
        {
            const float Half = PieceSize * 0.5f;
            Vector3 middle = section * PieceSize + Vector3.one * Half;
            for (int i = 0; i < 5; i++)
            {
                Vector3 n = viewSides[i].normal;
                if (viewSides[i].GetDistanceToPoint(middle) < -(Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z)) * Half - 6f) return false;
            }
            return true;
        }

        /// <summary>
        /// Leaves out every section that hills or cave walls hide. A straight look only ever goes one way along each
        /// axis, so the world is walked eight times, outward from the eye, passing only through open space.
        /// </summary>
        public void ChooseVisible()
        {
            Camera camera = Camera.main;
            Vector3 eye = camera.transform.position;
            Matrix4x4 view = camera.projectionMatrix * camera.worldToCameraMatrix;
            if (!viewChanged && view == viewedWith) return;
            viewChanged = false;
            viewedWith = view;
            GeometryUtility.CalculateFrustumPlanes(view, viewSides);
            Vector3Int from = Vector3Int.FloorToInt(eye / PieceSize);
            from.y = Mathf.Clamp(from.y, -1, Layers);

            // A box of sections around the eye, with one open layer above and below the world.
            int reach = nearPieces + 2, w = reach * 2 + 1, h = Layers + 2;
            if (viewSeen.Length != w * w * h)
            {
                viewSections = new Section[w * w * h];
                viewSeen = new bool[w * w * h];
                viewEntered = new byte[w * w * h];
            }
            System.Array.Clear(viewSeen, 0, viewSeen.Length);
            for (int x = 0; x < w; x++)
            for (int z = 0; z < w; z++)
            {
                bool there = pieces.TryGetValue(new Vector2Int(from.x + x - reach, from.z + z - reach), out Piece p) && p.Shown && !p.TooFar;
                for (int y = 0; y < h; y++) viewSections[(x * w + z) * h + y] = there && y > 0 && y <= Layers ? p.Sections[y - 1] : null;
            }

            bool sky = false;
            for (int octant = 0; octant < 8; octant++)
            {
                int dx = (octant & 1) == 0 ? 1 : -1, dy = (octant & 2) == 0 ? 1 : -1, dz = (octant & 4) == 0 ? 1 : -1;
                int outX = dx > 0 ? 0 : 1, outY = dy > 0 ? 2 : 3, outZ = dz > 0 ? 4 : 5;
                System.Array.Clear(viewEntered, 0, viewEntered.Length);
                for (int x = reach; x >= 0 && x < w; x += dx)
                for (int z = reach; z >= 0 && z < w; z += dz)
                for (int y = from.y + 1; y >= 0 && y < h; y += dy)
                {
                    int i = (x * w + z) * h + y;
                    bool start = x == reach && z == reach && y == from.y + 1;
                    int entered = viewEntered[i];
                    if (entered == 0 && !start) continue;
                    if (!start && !viewSeen[i] && !InView(new Vector3(from.x + x - reach, y - 1, from.z + z - reach))) continue;
                    viewSeen[i] = true;
                    Section s = viewSections[i];
                    sky |= s == null;
                    ulong through = s == null || start ? AllOpen : s.Through;
                    int leave = start ? 63 : 0;
                    for (int side = 0; side < 6; side++) if ((entered >> side & 1) != 0) leave |= (int)(through >> (side * 6)) & 63;
                    // Going out on one side is coming in on the opposite side of the next section.
                    if ((leave >> outX & 1) != 0 && x + dx >= 0 && x + dx < w) viewEntered[i + dx * w * h] |= (byte)(1 << (outX ^ 1));
                    if ((leave >> outY & 1) != 0 && y + dy >= 0 && y + dy < h) viewEntered[i + dy] |= (byte)(1 << (outY ^ 1));
                    if ((leave >> outZ & 1) != 0 && z + dz >= 0 && z + dz < w) viewEntered[i + dz * h] |= (byte)(1 << (outZ ^ 1));
                }
            }

            foreach (Piece p in pieces.Values)
            {
                int x = p.Id.x - from.x + reach, z = p.Id.y - from.z + reach;
                bool there = p.Shown && !p.TooFar && x >= 0 && z >= 0 && x < w && z < w;
                for (int y = 0; y < Layers; y++)
                {
                    Section s = p.Sections[y];
                    if (s.Renderer == null) continue;
                    bool seen = there && viewSeen[(x * w + z) * h + y + 1];
                    // Out of sight, but its shadow may still fall on something in view.
                    bool shades = there && Mathf.Abs(x - reach) <= 2 && Mathf.Abs(z - reach) <= 2 && y >= from.y - 1;
                    bool on = (seen || shades) && s.Drawn.vertexCount > 0;
                    if (s.Renderer.enabled != on) s.Renderer.enabled = on;
                    ShadowCastingMode mode = seen ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
                    if (on && s.Renderer.shadowCastingMode != mode) s.Renderer.shadowCastingMode = mode;
                }
                if (p.WaterObject != null) p.WaterObject.SetActive(there);
            }
            if (farHidden != sky) return;
            farHidden = !sky;
            foreach (Tile t in tiles.Values) if (t.Object != null) t.Object.SetActive(sky);
        }

        // ---------------------------------------------------------------- far land and rising air

        void StreamTiles(Vector3 place)
        {
            const int Size = LandShape.Far.Tile;
            var centre = new Vector2Int(Mathf.FloorToInt(place.x / Size), Mathf.FloorToInt(place.z / Size));
            int working = 0;
            Vector2Int? replaced = null;
            foreach (KeyValuePair<Vector2Int, Tile> pair in tiles)
            {
                Tile t = pair.Value.Better ?? pair.Value;
                if (t.Done) continue;
                if (!t.Handle.IsCompleted) { working++; continue; }
                if (!TimeLeft) continue;
                t.Handle.Complete();
                t.Done = true;
                if (t.Vertices.Length > 0) DrawTile(pair.Key, t);
                t.Vertices.Dispose();
                t.Indices.Dispose();
                if (t != pair.Value) replaced = pair.Key;
            }
            if (replaced != null)
            {
                Tile old = tiles[replaced.Value];
                tiles[replaced.Value] = old.Better;
                old.Better = null;
                Release(old);
            }

            Vector2Int nearest = default;
            float best = farTiles + 0.5f;
            bool wanted = false;
            for (int x = -farTiles; x <= farTiles && farTiles > 0 && working < 1; x++)
            for (int z = -farTiles; z <= farTiles; z++)
            {
                float away = Mathf.Sqrt(x * x + z * z);
                Vector2Int id = centre + new Vector2Int(x, z);
                // Holes first, then tiles that came closer or went further away.
                if (tiles.TryGetValue(id, out Tile there))
                {
                    if (!there.Done || there.Better != null || there.Step == StepFor(away, there.Step)) continue;
                    away += farTiles;
                    if (!wanted && best <= farTiles + 0.5f) best = farTiles * 3f;
                }
                if (away >= best) continue;
                best = away;
                nearest = id;
                wanted = true;
            }
            if (wanted) BeginTile(nearest, StepFor(Distance(nearest, centre), tiles.TryGetValue(nearest, out Tile now) ? now.Step : 0));

            dropped.Clear();
            foreach (KeyValuePair<Vector2Int, Tile> pair in tiles) if (pair.Value.Done && Distance(pair.Key, centre) > farTiles + 1.6f) dropped.Add(pair.Key);
            foreach (Vector2Int id in dropped) { Release(tiles[id]); tiles.Remove(id); }
        }

        /// <summary>Finer steps for tiles close by. A tile on the border keeps what it has.</summary>
        static int StepFor(float away, int step) => away < (step == 4 ? 3f : 2.3f) ? 4 : 8;

        void BeginTile(Vector2Int id, int step)
        {
            var t = new Tile { Step = step, Vertices = new NativeList<LandShape.FarVertex>(4096, Allocator.Persistent), Indices = new NativeList<int>(8192, Allocator.Persistent) };
            t.Handle = new LandShape.Far
            {
                Step = step, Origin = new int2(id.x, id.y) * LandShape.Far.Tile, Clear = new int2(Home.x, Home.y), Seed = seed,
                Towns = LandProbe.Towns(new float2(id.x + 0.5f, id.y + 0.5f) * LandShape.Far.Tile, LandShape.Far.Tile * 0.5f + 12f, seed),
                Roads = RoadMap.Pieces(new float2(id.x + 0.5f, id.y + 0.5f) * LandShape.Far.Tile, LandShape.Far.Tile * 0.5f + 12f, seed, out int roads), RoadCount = roads,
                Look = looks, Vertices = t.Vertices, Indices = t.Indices,
            }.Schedule();
            if (tiles.TryGetValue(id, out Tile old)) old.Better = t; else tiles[id] = t;
        }

        void DrawTile(Vector2Int id, Tile t)
        {
            t.Object = new GameObject($"Far {id.x},{id.y}", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            t.Object.transform.SetParent(holder.transform, false);
            t.Object.SetActive(!farHidden);
            t.Object.transform.position = new Vector3(id.x, 0f, id.y) * LandShape.Far.Tile;
            var renderer = t.Object.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = farMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            t.Mesh = NewMesh(t.Object.name);
            t.Mesh.SetVertexBufferParams(t.Vertices.Length, FarLayout);
            t.Mesh.SetVertexBufferData(t.Vertices.AsArray(), 0, 0, t.Vertices.Length);
            t.Mesh.SetIndexBufferParams(t.Indices.Length, IndexFormat.UInt32);
            t.Mesh.SetIndexBufferData(t.Indices.AsArray(), 0, 0, t.Indices.Length);
            t.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, t.Indices.Length));
            t.Mesh.RecalculateBounds();
            t.Object.GetComponent<MeshFilter>().sharedMesh = t.Mesh;
        }

        /// <summary>Tall columns of rising air stand in the open sky between the lands, to climb back up with the glider.</summary>
        void PlaceAirs(Vector3 place)
        {
            const int Around = 3;
            var centre = new Vector2Int(Mathf.FloorToInt(place.x / AirCell), Mathf.FloorToInt(place.z / AirCell));
            for (int x = -Around; x <= Around; x++)
            for (int z = -Around; z <= Around; z++)
            {
                Vector2Int cell = centre + new Vector2Int(x, z);
                if (airs.ContainsKey(cell)) continue;
                airs[cell] = null;
                if (!AirIn(cell, out Vector2 spot)) continue;
                var air = new GameObject("Rising Air", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave }.AddComponent<Updraft>();
                air.transform.SetParent(holder.transform, false);
                air.transform.position = new Vector3(spot.x, 6f, spot.y);
                air.Setup(5f, 120f);
                var renderer = air.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = updraftMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                airs[cell] = air;
                break; // one per look is plenty
            }
            dropped.Clear();
            foreach (Vector2Int cell in airs.Keys) if (Mathf.Max(Mathf.Abs(cell.x - centre.x), Mathf.Abs(cell.y - centre.y)) > Around + 1) dropped.Add(cell);
            foreach (Vector2Int cell in dropped)
            {
                if (airs[cell] != null) Remove(airs[cell].gameObject);
                airs.Remove(cell);
            }
        }

        /// <summary>The place in this cell that is furthest from any land, if it is open sky.</summary>
        public bool AirIn(Vector2Int cell, out Vector2 spot)
        {
            spot = Vector2.zero;
            float best = 16f; // blocks to the middle of the channel
            for (int x = 0; x < 5; x++)
            for (int z = 0; z < 5; z++)
            {
                var p = new float2((cell.x + (x + 0.5f) / 5f) * AirCell, (cell.y + (z + 0.5f) / 5f) * AirCell);
                LandShape.Column c = LandProbe.At(p, seed);
                if (c.Land > 0f || c.Edge >= best) continue;
                best = c.Edge;
                spot = new Vector2(p.x, p.y);
            }
            return best < 16f;
        }

        // ---------------------------------------------------------------- redrawing after a change

        void MarkSections(Vector3Int c)
        {
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
            {
                int y = c.y + dy;
                if (y < 0 || y >= Tall) continue;
                var id = new Vector3Int((c.x + dx) >> 5, y >> 5, (c.z + dz) >> 5);
                List<Vector3Int> list = Mathf.Abs(dx) + Mathf.Abs(dy) + Mathf.Abs(dz) <= 1 ? urgentSections : waitingSections;
                if (!list.Contains(id)) list.Add(id);
            }
        }

        /// <summary>A crystal came or went: its light reaches further than the block itself.</summary>
        void MarkGlow(Vector3Int c)
        {
            const int Far = SectionMesher.Glow;
            for (int x = (c.x - Far) >> 5; x <= (c.x + Far) >> 5; x++)
            for (int y = Mathf.Max(0, (c.y - Far) >> 5); y <= Mathf.Min(Layers - 1, (c.y + Far) >> 5); y++)
            for (int z = (c.z - Far) >> 5; z <= (c.z + Far) >> 5; z++)
            {
                var id = new Vector3Int(x, y, z);
                if (!waitingSections.Contains(id)) waitingSections.Add(id);
            }
        }

        void FlushSections()
        {
            foreach (Vector3Int id in urgentSections)
            {
                waitingSections.Remove(id);
                var column = new Vector2Int(id.x, id.z);
                if (!pieces.TryGetValue(column, out Piece p)) continue;
                p.Sections[id.y].Version++;
                if (p.Shown && Surrounded(column)) BuildSectionNow(p, id.y);
            }
            urgentSections.Clear();
        }

        void EndlessWater(Vector2Int id)
        {
            if (!pieces.TryGetValue(id, out Piece p) || !p.Ready) return;
            vertices.Clear();
            waterIndices.Clear();
            if (!fallsByChunk.TryGetValue(id, out List<Vector3> falls)) fallsByChunk[id] = falls = new List<Vector3>();
            falls.Clear();
            foreach (Vector3Int c in p.Wet) AddWater(c, falls);
            if (p.WaterObject == null)
            {
                if (vertices.Count == 0) return;
                p.WaterObject = new GameObject($"Water {id.x},{id.y}", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                p.WaterObject.transform.SetParent(holder.transform, false);
            }
            FillWaterMesh(id, p.WaterObject.GetComponent<MeshRenderer>());
        }
    }
}
