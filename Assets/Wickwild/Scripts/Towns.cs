using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>
    /// Camps, villages, towns and walled cities of the endless world. Where they are and how their streets run is part of
    /// the land (LandTowns); this puts the houses there. Far ones are a few boxes, near ones have every plank.
    /// </summary>
    public class Towns : MonoBehaviour
    {
        const float SeenFrom = 540f, GoneFrom = 640f; // a whole town
        const float DetailMore = 10f, TouchFrom = 34f, TouchTo = 46f; // one building
        const double Budget = 0.0022; // seconds for new things in one frame

        class Placed
        {
            public string Design;
            public Vector3 At;
            public int Turn;
            public TownDesign Made;
            public GameObject Object;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public MeshCollider Touch;
            public Transform Wheel;
            public bool Detailed;
        }

        class Site
        {
            public Town Town;
            public string Name;
            public TownLook Look;
            public Transform Root;
            public Mesh Sails;
            public readonly List<Placed> All = new List<Placed>();
            public readonly Dictionary<string, TownDesign> Designs = new Dictionary<string, TownDesign>();
            public readonly List<Vector3Int> Cells = new List<Vector3Int>(), Ground = new List<Vector3Int>();
            public int Done, Turn;
            public TownLife Life;
        }

        BlockWorld world;
        Transform walker;
        const float LivesFrom = 100f, LivesTo = 135f; // from here people are there
        Material near, far, fire, person, personFar;
        WickController wick;
        Mesh flames;
        readonly TownForge forge = new TownForge();
        RoadSide roadSide;
        Travellers travellers;
        readonly Dictionary<int2, Site> sites = new Dictionary<int2, Site>();
        readonly List<int2> gone = new List<int2>();
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        float nextLook;

        public static Towns Make(BlockWorld blockWorld, Transform parent)
        {
            var towns = new GameObject("Towns") { hideFlags = HideFlags.DontSave }.AddComponent<Towns>();
            towns.transform.SetParent(parent, false);
            towns.world = blockWorld;
            var shader = Resources.Load<Shader>("ToonTown");
            towns.near = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            towns.far = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            towns.fire = new Material(Resources.Load<Shader>("ToonFire")) { hideFlags = HideFlags.HideAndDontSave };
            towns.flames = TownDesigns.Flames();
            var people = Resources.Load<Shader>("ToonPeople");
            towns.person = new Material(people) { hideFlags = HideFlags.HideAndDontSave };
            towns.personFar = new Material(people) { hideFlags = HideFlags.HideAndDontSave };
            towns.personFar.SetShaderPassEnabled("SRPDefaultUnlit", false);
            TownMemory.Begin(blockWorld);
            Shader.SetGlobalTexture("_WickPoses", PeopleForge.Poses);
            towns.roadSide = RoadSide.Make(blockWorld, towns.transform, towns.near, towns.far, towns.fire, towns.flames);
            towns.travellers = new Travellers(blockWorld, towns.transform, towns.person, towns.personFar, towns.near);
            towns.far.SetShaderPassEnabled("SRPDefaultUnlit", false); // no ink lines from far away
            return towns;
        }

        void OnDestroy()
        {
            foreach (Site s in sites.Values) Release(s);
            sites.Clear();
            Destroy(near);
            Destroy(far);
            Destroy(fire);
            Destroy(person);
            Destroy(personFar);
            Destroy(flames);
        }

        // ---------------------------------------------------------------- for the screen

        static readonly string[] First = { "Wick", "Ember", "Moss", "Lantern", "Amber", "Hollow", "Thistle", "Copper", "Bram", "Fern", "Glim", "Harrow", "Kettle", "Marrow", "Pebble", "Rook", "Tallow", "Willow", "Cinder", "Dusk" };
        static readonly string[] Last = { "ford", "stead", "wick", "haven", "field", "gate", "brook", "holt", "mere", "bury", "rest", "watch", "well", "moor", "fold", "hearth" };

        public static string NameOf(in Town t)
        {
            string name = First[t.Seed % First.Length] + Last[t.Seed / 97 % Last.Length];
            return t.Is == TownKind.Camp ? name + " Camp" : name;
        }

        /// <summary>The town Wick is in, or null.</summary>
        public static string Here(BlockWorld world, Vector3 place)
        {
            if (!world.Endless) return null;
            var p = new float2(place.x, place.z);
            Town t = LandProbe.TownIn((int2)math.floor(p / LandShape.TownCell), world.Seed);
            return t.Kind > 0 && t.Outside(p) < 4f && Mathf.Abs(place.y - t.Level) < 24f ? NameOf(t) : null;
        }

        /// <summary>Wild hunters stay out of places where people live. Camps have no such luck.</summary>
        public static bool Barred(BlockWorld world, Species kind, Vector3 place)
        {
            if (!world.Endless || kind.Flies || kind.Bite < 1f || kind.Hunts.Length == 0 && !kind.Burrows) return false;
            var p = new float2(place.x, place.z);
            Town t = LandProbe.TownIn((int2)math.floor(p / LandShape.TownCell), world.Seed);
            return t.Kind > (int)TownKind.Camp && t.Outside(p) < 5f;
        }

        /// <summary>The nearest place where people live.</summary>
        public static bool Nearest(BlockWorld world, Vector3 place, out Town best)
        {
            best = default;
            if (!world.Endless) return false;
            var p = new float2(place.x, place.z);
            int2 home = (int2)math.floor(p / LandShape.TownCell);
            float least = float.MaxValue;
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                Town t = LandProbe.TownIn(home + new int2(x, z), world.Seed);
                float far = t.Kind == 0 ? float.MaxValue : math.distance(p, t.Middle);
                if (far >= least) continue;
                least = far;
                best = t;
            }
            return best.Kind > 0;
        }

        /// <summary>For tests: how much stands there and how much of it in detail.</summary>
        public string Count()
        {
            int all = 0, made = 0, fine = 0, designs = 0;
            foreach (Site s in sites.Values) { all += s.All.Count; made += s.Done; designs += s.Designs.Count; foreach (Placed p in s.All) if (p.Detailed) fine++; }
            return $"{sites.Count} towns, {made} of {all} things, {fine} detailed, {designs} designs";
        }

        // ---------------------------------------------------------------- every frame

        void Update()
        {
            if (walker == null)
            {
                var wick = FindAnyObjectByType<WickController>();
                if (wick == null) return;
                walker = wick.transform;
                this.wick = wick;
            }
            Vector3 place = walker.position;
            roadSide.Step(place);
            if (Time.deltaTime > 0f) travellers.Step(place, wick, Mathf.Min(Time.deltaTime, 0.1f));
            clock.Restart();
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + 0.5f;
                Look(new float2(place.x, place.z));
            }
            foreach (Site s in sites.Values)
            {
                while (s.Done < s.All.Count && clock.Elapsed.TotalSeconds < Budget) Put(s, s.All[s.Done++]);
                Tend(s, place);
                float away = s.Town.Outside(new float2(place.x, place.z));
                if (s.Life == null && s.Done == s.All.Count && away < LivesFrom) s.Life = Wake(s);
                else if (s.Life != null && away > LivesTo) { s.Life.Dispose(); s.Life = null; }
                if (s.Life != null && Time.deltaTime > 0f) s.Life.Step(Mathf.Min(Time.deltaTime, 0.1f), wick, WickCombat.Of(wick));
            }
        }

        TownLife Wake(Site s)
        {
            var built = new List<TownLife.Built>();
            foreach (Placed p in s.All) built.Add(new TownLife.Built { Design = p.Design, At = p.At, Turn = p.Turn, Made = p.Made });
            return new TownLife(s.Town, s.Name, s.Look, built, world, s.Root, person, personFar, near);
        }

        void Look(float2 p)
        {
            int2 home = (int2)math.floor(p / LandShape.TownCell);
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                int2 cell = home + new int2(x, z);
                if (sites.ContainsKey(cell)) continue;
                Town t = LandProbe.TownIn(cell, world.Seed);
                if (t.Kind == 0 || t.Outside(p) > SeenFrom) continue;
                sites[cell] = Begin(t);
                return; // one at a time
            }
            gone.Clear();
            foreach (KeyValuePair<int2, Site> s in sites) if (s.Value.Town.Outside(p) > GoneFrom) gone.Add(s.Key);
            foreach (int2 cell in gone) { Release(sites[cell]); sites.Remove(cell); }
        }

        void Release(Site s)
        {
            s.Life?.Dispose();
            s.Life = null;
            world.RemoveBuilt(s.Cells, s.Ground);
            if (s.Root != null) Destroy(s.Root.gameObject);
            foreach (TownDesign d in s.Designs.Values) d.Release();
            if (s.Sails != null) Destroy(s.Sails);
        }

        /// <summary>A few things of each town every frame: more detail when Wick comes closer, less when they leave.</summary>
        void Tend(Site s, Vector3 place)
        {
            int looks = Mathf.Min(s.Done, 40);
            for (int i = 0; i < looks; i++)
            {
                if (++s.Turn >= s.Done) s.Turn = 0;
                Placed p = s.All[s.Turn];
                float away = Mathf.Max(0f, Vector3.Distance(p.At, place) - p.Made.Reach);
                bool detail = away < p.Made.Sharp + (p.Detailed ? DetailMore : 0f);
                if (detail != p.Detailed)
                {
                    if (detail && p.Made.Near == null)
                    {
                        if (clock.Elapsed.TotalSeconds > Budget) { s.Turn--; return; } // next frame
                        forge.Second = false;
                        p.Made.Draw(forge);
                        p.Made.Near = forge.Finish(p.Design);
                    }
                    p.Detailed = detail;
                    p.Filter.sharedMesh = detail ? p.Made.Near : p.Made.Far;
                    p.Renderer.sharedMaterial = detail ? near : far;
                    p.Renderer.enabled = p.Filter.sharedMesh.vertexCount > 0;
                }
                ShadowCastingMode shade = detail && away < 38f ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (p.Renderer.shadowCastingMode != shade) p.Renderer.shadowCastingMode = shade;
                if (p.Made.Solid != null && away < TouchFrom && p.Touch == null)
                {
                    p.Touch = p.Object.AddComponent<MeshCollider>();
                    p.Touch.sharedMesh = p.Made.Solid;
                }
                if (p.Touch != null && p.Touch.enabled != away < TouchTo) p.Touch.enabled = away < TouchTo;
            }
            if (s.Sails == null) return;
            foreach (Placed p in s.All) if (p.Wheel != null) p.Wheel.localRotation = Quaternion.Euler(Time.time * 22f, 0f, 0f);
        }

        void Put(Site s, Placed p)
        {
            if (!s.Designs.TryGetValue(p.Design, out p.Made))
            {
                s.Designs[p.Design] = p.Made = Draft(s, p.Design);
                if (p.Design == "keep" || p.Design == "gate" || p.Design == "corner" || p.Design == "piece" || p.Design.StartsWith("wall") || p.Design.EndsWith("tower")) p.Made.Sharp = 92f; // big and plain, so it may be seen well
            }
            p.Object = new GameObject(p.Design, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            p.Object.transform.SetParent(s.Root, false);
            p.Object.transform.SetPositionAndRotation(p.At, Quaternion.Euler(0f, 90f * p.Turn, 0f));
            p.Filter = p.Object.GetComponent<MeshFilter>();
            p.Renderer = p.Object.GetComponent<MeshRenderer>();
            p.Filter.sharedMesh = p.Made.Far;
            p.Renderer.sharedMaterial = far;
            p.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            p.Renderer.enabled = p.Made.Far.vertexCount > 0;
            if (p.Made.Wheel.HasValue)
            {
                if (s.Sails == null) s.Sails = TownDesigns.Sails(s.Look);
                var wheel = new GameObject("Sails", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                p.Wheel = wheel.transform;
                p.Wheel.SetParent(p.Object.transform, false);
                p.Wheel.localPosition = p.Made.Wheel.Value;
                wheel.GetComponent<MeshFilter>().sharedMesh = s.Sails;
                wheel.GetComponent<MeshRenderer>().sharedMaterial = near;
            }
            if (p.Made.Burns)
            {
                var burning = new GameObject("Flames", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                burning.transform.SetParent(p.Object.transform, false);
                burning.GetComponent<MeshFilter>().sharedMesh = flames;
                var renderer = burning.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = fire;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            Register(s, p);
        }

        /// <summary>Tells the grid of the world where walls are, so that animals, blocks and the sword know about them.</summary>
        void Register(Site s, Placed p)
        {
            int first = s.Cells.Count, ground = s.Ground.Count;
            foreach (Bounds b in p.Made.Walls) Cells(Turned(b, p), s.Cells);
            if (p.Made.Solid != null)
            {
                Bounds foot = Turned(p.Made.Base, p);
                foot.SetMinMax(new Vector3(foot.min.x, s.Town.Level - 1.9f, foot.min.z), new Vector3(foot.max.x, s.Town.Level - 0.1f, foot.max.z));
                Cells(foot, s.Ground);
            }
            world.AddBuilt(s.Cells, first, s.Ground, ground);
        }

        static Bounds Turned(Bounds b, Placed p)
        {
            Vector3 size = (p.Turn & 1) == 0 ? b.size : new Vector3(b.size.z, b.size.y, b.size.x);
            return new Bounds(p.At + Quaternion.Euler(0f, 90f * p.Turn, 0f) * b.center, size);
        }

        static void Cells(Bounds b, List<Vector3Int> to)
        {
            const float In = 0.08f;
            Vector3Int low = Vector3Int.FloorToInt(b.min + Vector3.one * In), high = Vector3Int.FloorToInt(b.max - Vector3.one * In);
            for (int x = low.x; x <= high.x; x++)
            for (int y = low.y; y <= high.y; y++)
            for (int z = low.z; z <= high.z; z++) to.Add(new Vector3Int(x, y, z));
        }

        // ---------------------------------------------------------------- what stands where

        static readonly Color Red = new Color(0.90f, 0.33f, 0.37f), Teal = new Color(0.27f, 0.70f, 0.62f), Blue = new Color(0.36f, 0.47f, 0.88f), Gold = new Color(0.95f, 0.68f, 0.28f), Plum = new Color(0.58f, 0.38f, 0.80f);

        static TownLook LookOf(in Town t)
        {
            var luck = new System.Random((int)(t.Seed & 0x7fffffff));
            Color[] roofs = t.Region switch
            {
                Region.Frostfell => new[] { Blue, Red, Plum },
                Region.Glowmere => new[] { Plum, Teal, Blue },
                Region.Sunflats => new[] { Teal, Blue, Red },
                Region.Emberwood => new[] { Teal, Gold, Plum },
                _ => new[] { Red, Blue, Gold },
            };
            int a = luck.Next(roofs.Length), b = (a + 1 + luck.Next(roofs.Length - 1)) % roofs.Length;
            var look = new TownLook { RoofA = roofs[a], RoofB = roofs[b], Stone = new Color(0.77f, 0.80f, 0.97f), Castle = new Color(0.95f, 0.80f, 0.66f), StoneShare = 0f, CastleShare = 0f };
            switch (t.Region)
            {
                case Region.Sunflats: look.Stone = new Color(0.98f, 0.86f, 0.66f); look.StoneShare = 0.85f; break;
                case Region.Emberwood: look.Stone = new Color(0.96f, 0.84f, 0.74f); look.StoneShare = 0.7f; break;
                case Region.Frostfell: look.Castle = new Color(0.78f, 0.85f, 1f); look.CastleShare = 0.8f; break;
                case Region.Glowmere: look.Castle = new Color(0.74f, 0.70f, 0.95f); look.CastleShare = 0.8f; break;
            }
            return look;
        }

        Site Begin(Town t)
        {
            var s = new Site { Town = t, Name = NameOf(t), Look = LookOf(t) };
            s.Root = new GameObject($"{s.Name} ({t.Is})") { hideFlags = HideFlags.DontSave }.transform;
            s.Root.SetParent(transform, false);
            var luck = new System.Random((int)(t.Seed & 0x7fffffff) ^ 9173);
            if (t.Is == TownKind.Camp) Camp(s, luck);
            else if (t.Is == TownKind.Village) Village(s, luck);
            else Streets(s, luck);
            return s;
        }

        static void Add(Site s, string design, float x, float z, int turn) =>
            s.All.Add(new Placed { Design = design, At = new Vector3(s.Town.Middle.x + x, s.Town.Level, s.Town.Middle.y + z), Turn = ((turn % 4) + 4) % 4 });

        /// <summary>One of the house shapes of this town. Lengths and floors differ, and every shape has its own look.</summary>
        static string House(System.Random luck, int most, int floors) => $"house {2 + luck.Next(most - 1)} {1 + luck.Next(floors)} {luck.Next(5)}";
        static float Half(string house) => (house[6] - '0') % 2 == 0 ? 0f : 0.5f;

        static void Camp(Site s, System.Random luck)
        {
            Add(s, "fire", 0.5f, 0.5f, 0);
            int tents = 4 + luck.Next(3);
            // Around the fire, on the eight ways of the wind, all looking at it.
            int[] sides = { 0, 1, 2, 3 };
            for (int i = 0; i < tents; i++)
            {
                int side = sides[i % 4];
                float along = i < 4 ? (tents > i + 4 ? -3 : 0) : 3;
                var (x, z) = side switch { 0 => (8f, along), 1 => (along, -8f), 2 => (-8f, along), _ => (along, 8f) };
                Add(s, "tent " + luck.Next(4), x, z, side + 2);
            }
            Add(s, "crates", 5.5f, 5.5f, luck.Next(4));
            Add(s, "bench", -5.5f, 5.5f, luck.Next(4));
            Add(s, "wood", -5.5f, -5.5f, luck.Next(4));
            Add(s, "flag", 5.5f, -5.5f, 0);
        }

        static void Village(Site s, System.Random luck)
        {
            Town t = s.Town;
            Add(s, luck.Next(2) == 0 ? "fountain round" : "fountain square", 0f, 0f, 0);
            Add(s, "stall 0", 6f, 6f, luck.Next(4));
            Add(s, "store", -7f, -7f, 0);
            Add(s, "kitchen", -7f, 7f, 0);
            Add(s, "jail", 11f, 5f, 0);
            foreach (int a in new[] { -1, 1 })
            {
                foreach (int b in new[] { -1, 1 }) Add(s, "plot tree", 27f + a * 2.5f, 27f + b * 2.5f, 0);
                Add(s, "plot rock", -27f + a * 2f, 27f + a, 0);
            }
            Add(s, "site", 27f, -27f, 1);
            Add(s, "wood", -24f, -26f, 0);
            Add(s, "bench", -28f, -27f, 0);
            Add(s, "tables", 7f, -7f, 0);
            foreach (int a in new[] { -1, 1 }) Add(s, "lamp", 9 * a + 0.5f, -3 * a + 0.5f, 0);
            bool mill = false;
            for (int road = 0; road < 2; road++)
            foreach (int way in new[] { -1, 1 })
            foreach (int side in new[] { -1, 1 })
            {
                // Houses stand along the road, a little garden between them.
                int along = 17 + luck.Next(3);
                while (along < t.Radius - 5)
                {
                    int at = way * along, bend = LandShape.Wander(t, at, road);
                    int next = along + 11 + luck.Next(4);
                    double what = luck.NextDouble();
                    float off = bend + side * 7f;
                    // The front looks at the road.
                    int turn = road == 0 ? side > 0 ? 1 : 3 : side > 0 ? 2 : 0;
                    void Set(string design, float a, float o, int r) { if (road == 0) Add(s, design, a, o, r); else Add(s, design, o, a, r); }
                    if (!mill && what < 0.16 && along > 24) { mill = true; Set("mill", at, bend + side * 9f, turn); next += 2; }
                    else if (what < 0.84)
                    {
                        string house = House(luck, 3, 2);
                        Set(house, at + Half(house), off, turn);
                        if (along >= 24 && along < 39) Set("field " + (along & 1), at, bend + side * 15f, 0); // behind the house
                    }
                    else
                    {
                        Set("crates", at, bend + side * 5f, luck.Next(4));
                        Set("cart", at + 3f, bend + side * 6f, luck.Next(4));
                        Set("hedge", at + 0.5f, bend + side * 10f, road == 0 ? 1 : 0);
                    }
                    if (luck.NextDouble() < 0.4) Set("lamp", way * (along + 6) + 0.5f, LandShape.Wander(t, way * (along + 6), road) + side * 3f + 0.5f, 0);
                    along = next;
                }
            }
        }

        /// <summary>Towns and cities: houses on both sides of every street, a market in the middle.</summary>
        static void Streets(Site s, System.Random luck)
        {
            Town t = s.Town;
            bool city = t.Is == TownKind.City;
            int square = city ? 16 : 13, blocks = city ? 3 : 2;
            int2 castle = LandShape.CastleIn(t);

            Add(s, "great fountain", 0f, 0f, 0);
            foreach (int a in new[] { -1, 1 })
            foreach (int b in new[] { -1, 1 })
            {
                Add(s, "stall " + luck.Next(2), a * 9f, b * 5f, a > 0 ? 2 : 0);
                Add(s, "stall " + luck.Next(2), a * 5f, b * 9f, b > 0 ? 1 : 3);
                if (city) Add(s, "stall " + luck.Next(2), a * 9f, b * 9f, luck.Next(4));
                Add(s, "lamp", a * (square - 1) + 0.5f, b * (square - 1) + 0.5f, 0);
                Add(s, luck.Next(2) == 0 ? "crates" : "cart", a * (square - 3), b * 11f, luck.Next(4));
            }

            // Fields, forest and mine lie before one of the gates. They are named in the same order as ever, so what was saved
            // about them still belongs to them.
            bool outside = t.Side > 0;
            int fields = 0, trees = 0, rocks = 0, far = t.Radius;
            void Out(string design, int outward, int along, int turn = 0) { int2 o = t.Turn(outward, along); Add(s, design, o.x, o.y, turn); }
            void Field(float x, float z) { string name = "field " + luck.Next(2); if (outside) Out(name, far + 14 + fields % 4 * 8, 13 + fields / 4 * 9); else Add(s, name, x, z, 0); fields++; }
            void Tree(float x, float z) { if (outside) Out("plot tree", far + 13 + trees % 4 * 6, -12 - trees / 4 * 7); else Add(s, "plot tree", x, z, 0); trees++; }
            void Rock(float x, float z) { if (outside) Out("plot rock", far + 47 + rocks * 5, -15 - (rocks == 1 ? 4 : 0)); else Add(s, "plot rock", x, z, 0); rocks++; }

            for (int i = -blocks; i < blocks; i++)
            for (int j = -blocks; j < blocks; j++)
            for (int q = 0; q < 4; q++)
            {
                int qx = q & 1, qz = q >> 1;
                float cx = i * LandShape.Pitch + (qx == 0 ? 6f : 20f), cz = j * LandShape.Pitch + (qz == 0 ? 7f : 19f);
                if (city && Mathf.Abs(cx - castle.x) < 28f && Mathf.Abs(cz - castle.y) < 28f) continue;
                // Where the town works: store and kitchen near the square, trees, stone, building sites and fields further out.
                if (i == 0 && j == 0 && q == 3) { Add(s, "kitchen", cx, cz - 1f, 0); Add(s, "jail", cx + 4f, cz + 5f, 0); continue; }
                if (i == 1 && j == 0 && q == 0) { Add(s, "store", cx, cz, 0); continue; }
                if (i == 1 && j == -1 && q == 2 || i == -2 && j == -1 && q == 3) { Add(s, "site", cx, cz, i > 0 ? 2 : 0); continue; }
                if (i == -2 && j == 0 && (q == 1 || q == 3)) { foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) Tree(cx + a * 2.5f, cz + b * 2.5f); if (outside && q == 1) Add(s, "hall", cx, cz + 6f, 0); continue; }
                if (i == -2 && j == -1 && q == 1) { foreach (int a in new[] { -1, 0, 1 }) Rock(cx + a * 2.6f, cz + (a == 0 ? 1.6f : -1f)); if (outside) Add(s, "barracks", cx, cz, 0); continue; }
                if (i == 1 && j == -1 && q == 0) { Add(s, "wood", cx + 1f, cz, 0); Add(s, "bench", cx - 3f, cz + 3f, 0); continue; }
                if (i == 0 && j == -1 && q == 1 || i == -1 && j == -1 && q == 0)
                {
                    // The long tables under the trees, and across the street the school.
                    Add(s, "tables", cx, cz, 0);
                    Add(s, "tree 0", cx + 3.5f, cz + 4f, 0);
                    continue;
                }
                if (i == 0 && j == 1 && q == 3 || i == -1 && j == -2 && q == 0 || i == 0 && j == -2 && q == 1 || i == -1 && j == 1 && q == 2)
                {
                    // Fields, so that the farmers have something to do inside the walls too.
                    Field(cx, cz - 3f);
                    Field(cx, cz + 3f);
                    if (outside)
                    {
                        // Inside the walls there is room now for an inn, a chapel, and two places to sit and play.
                        if (i == 0 && j == 1) { Add(s, "inn", cx, cz, 0); }
                        else if (i == -1 && j == 1) Add(s, "chapel", cx, cz, 2);
                        else
                        {
                            Add(s, "tree 1", cx, cz, 0);
                            foreach (int a in new[] { -1, 1 }) { Add(s, "seat", cx + a * 3.5f, cz, a > 0 ? 2 : 0); Add(s, "seat", cx, cz + a * 3.5f, a > 0 ? 1 : 3); }
                            Add(s, "playground", cx + 4f, cz + 4.4f, 0);
                        }
                    }
                    continue;
                }
                if (i == -1 && j == 0 && q == 2) { Add(s, "school", cx, cz, 0); Add(s, "tree 1", cx - 2.5f, cz + 4f, 0); continue; }
                if (Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz)) < square + 5f) continue;
                if (!city && Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz)) > 38f && luck.NextDouble() < 0.3) { if (luck.NextDouble() < 0.5) Add(s, "tree " + luck.Next(2), cx, cz, luck.Next(4)); continue; } // a town frays at its border
                double what = luck.NextDouble();
                if (what < 0.86)
                {
                    string house = House(luck, 3, city ? 3 : 2);
                    // Fronts look at the nearest street, on one side or the other.
                    if (luck.Next(2) == 0) Add(s, house, cx, (qz == 0 ? 7f : 19f) + j * LandShape.Pitch + (qz == 0 ? 0.5f : -0.5f) * (Half(house) * 2f), qx == 0 ? 2 : 0);
                    else Add(s, house, i * LandShape.Pitch + (qx == 0 ? 7f : 19f) + (qx == 0 ? 0.5f : -0.5f) * (Half(house) * 2f), j * LandShape.Pitch + (qz == 0 ? 6f : 20f), qz == 0 ? 1 : 3);
                }
                else if (what < 0.93)
                {
                    Add(s, "tree " + luck.Next(2), cx, cz, luck.Next(4));
                    Add(s, "hedge", cx + 0.5f, cz + 3f, 1);
                    Add(s, "hedge", cx + 0.5f, cz - 3f, 1);
                }
                else
                {
                    Add(s, "crates", cx, cz, luck.Next(4));
                    Add(s, "wood", cx + 2f, cz + 2f, luck.Next(4));
                    Add(s, "bench", cx - 2f, cz + 1f, luck.Next(4));
                }
                if (q == 0) Add(s, "lamp", i * LandShape.Pitch + 2.5f, j * LandShape.Pitch + 2.5f, 0); // at the corner of two streets, never before a door
            }
            foreach (int a in new[] { -1, 1 })
                foreach (int b in new[] { -1, 1 }) { Add(s, "seat", a * (square - 1.5f), b * 6.5f, a > 0 ? 2 : 0); Add(s, "seat", a * 6.5f, b * (square - 1.5f), b > 0 ? 1 : 3); }
            if (outside)
            {
                Out("depot", far + 40, -9);
                Out("trough", far + 27, 7);
                Out("mine", far + 58, -25, t.Side);
                for (int i = 0; i < 3; i++) Out("herbs", far + 50 + i * 6, 14);
                Out("wood", far + 38, -21);
                for (int i = 0; i < 5; i++) Out("lamp", far + 8 + i * 15, i % 2 == 0 ? 5 : -5);
            }
            if (!city)
            {
                // ---- a town has a smaller wall, with a gate for each main road too
                const int V = LandShape.TownWallAt;
                for (int side = 0; side < 4; side++)
                {
                    for (int k = -4; k <= 4; k++) Edge(s, side, k == 0 ? "gate" : k == 2 ? "wall stairs" : k == -2 ? "wall banner" : "wall", k * 12f, V, side);
                    Edge(s, side, "piece", 56f, V, side);
                    Edge(s, side, "piece", -56f, V, side);
                    Edge(s, side, "corner", V, V, side);
                }
                return;
            }

            // ---- the wall: a tower at every corner, a gate where each main road leaves
            const int W = LandShape.WallAt;
            for (int side = 0; side < 4; side++)
            {
                for (int k = -7; k <= 7; k++)
                {
                    string part = k == 0 ? "gate" : Mathf.Abs(k) == 4 ? "tower" : k == 2 || k == -6 ? "wall stairs" : (k & 1) == 0 ? "wall banner" : "wall";
                    float along = k * 12f;
                    if (part == "tower") { Edge(s, side, "wall", along, W, side); Edge(s, side, part, along, W, side); }
                    else Edge(s, side, part, along, W, side);
                }
                Edge(s, side, "corner", W, W, side);
            }

            // ---- the castle, with its gate to the middle of the city
            int front = castle.x < 0 ? 0 : 2;
            for (int side = 0; side < 4; side++)
            {
                for (int k = -1; k <= 1; k++) CastleEdge(s, castle, side, side == front && k == 0 ? "gate" : k == 0 ? "wall banner" : "wall", k * 12f);
                Vector2 c = Quarter(18f, 18f, side);
                Add(s, "castle tower", castle.x + c.x, castle.y + c.y, side);
            }
            Add(s, "keep", castle.x, castle.y, front);
            foreach (int a in new[] { -1, 1 }) { Add(s, "lamp", castle.x + (front == 0 ? 11f : -11f) + 0.5f, castle.y + a * 5 + 0.5f, 0); Add(s, "engine " + (a > 0 ? 1 : 0), castle.x + (front == 0 ? 9f : -9f), castle.y + a * 11f, front); }
        }

        /// <summary>From out and along, seen from the +x side, to the side that quarter turns lead to.</summary>
        static Vector2 Quarter(float outward, float along, int side) => side switch { 0 => new Vector2(outward, along), 1 => new Vector2(along, -outward), 2 => new Vector2(-outward, -along), _ => new Vector2(-along, outward) };
        static void Edge(Site s, int side, string part, float along, float outward, int turn) { Vector2 p = Quarter(outward, along, side); Add(s, part, p.x, p.y, turn); }
        static void CastleEdge(Site s, int2 castle, int side, string part, float along) { Vector2 p = Quarter(18f, along, side); Add(s, part, castle.x + p.x, castle.y + p.y, side); }

        TownDesign Draft(Site s, string name)
        {
            TownLook l = s.Look;
            Color32 wood = new Color32(160, 98, 70, 255), stone = new Color32(170, 178, 215, 255), leaf = new Color32(70, 165, 120, 255), dark = new Color32(80, 84, 104, 255);
            string[] w = name.Split(' ');
            bool second = w.Length > 1 && w[1] == "1";
            Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
            switch (w[0])
            {
                case "house": return TownDesigns.House(s.Town.Seed * 31u + (uint)(name.GetHashCodeStable() & 0xffffff), l, int.Parse(w[1]), int.Parse(w[2]));
                case "mill": return TownDesigns.Windmill(l);
                case "tent": return TownDesigns.Tent(l, second || w[1] == "3", w[1] == "2" || w[1] == "3");
                case "fire": return TownDesigns.Campfire(l);
                case "gate": return TownDesigns.Gate(l);
                case "wall": return TownDesigns.WallRun(l, w.Length > 1 && w[1] == "stairs", w.Length > 1 && w[1] == "banner");
                case "tower": return TownDesigns.Tower(l, 1, 5.4f, false);
                case "piece": return TownDesigns.WallPiece(l);
                case "field": return TownDesigns.Field(l, second);
                case "store": return TownDesigns.Store(l);
                case "jail": return TownDesigns.Jail(l);
                case "hall": return TownDesigns.House(s.Town.Seed * 31u + 5u, l, 4, 3, "hall");
                case "barracks": return TownDesigns.House(s.Town.Seed * 37u + 7u, l, 3, 2, "barracks");
                case "inn": return TownDesigns.House(s.Town.Seed * 41u + 11u, l, 3, 2, "inn");
                case "chapel": return TownDesigns.House(s.Town.Seed * 43u + 13u, l, 3, 1, "chapel");
                case "seat": return TownDesigns.Thing(l, false, V(0.55f, 0.32f, 1.9f), wood, false, ("f/stall-bench", V(0f, 0f, 0f), 0f, 2.3f));
                case "playground": return TownDesigns.Playground(l);
                case "depot": return TownDesigns.Depot(l);
                case "trough": return TownDesigns.Thing(l, false, V(0.9f, 0.6f, 0.9f), wood, true, ("s/barrel-open", V(0f, 0f, 0f), 0f, 4.2f), ("s/bucket", V(0.75f, 0f, 0.3f), 0f, 2.8f));
                case "herbs": return TownDesigns.Thing(l, false, V(0f, 0f, 0f), wood, false, ("s/signpost", V(1.6f, 0f, 1.6f), 40f, 2f));
                case "mine": return TownDesigns.Mine(l);
                case "kitchen": return TownDesigns.KitchenPlace(l);
                case "site": return TownDesigns.Site(l);
                case "plot": return TownDesigns.PlotGround(l, w[1] == "tree");
                case "corner": return TownDesigns.Tower(l, 2, 6f, false);
                case "castle": return TownDesigns.Tower(l, 2, 5.4f, true);
                case "keep": return TownDesigns.Keep(l, s.Town.Seed);
                case "stall": return TownDesigns.Thing(l, second, V(1.7f, 0.85f, 2.4f), wood, true, (second ? "f/stall-red" : "f/stall-green", Vector3.zero, 0f, 2.5f), ("s/box", V(1.35f, 0f, 1.0f), 20f, 2.8f), ("s/bucket", V(1.35f, 0f, -0.9f), 0f, 2.8f));
                case "fountain": return w[1] == "round"
                    ? TownDesigns.Thing(l, false, V(5f, 0.8f, 5f), stone, true, ("f/fountain-round-detail", Vector3.zero, 0f, 2.7f))
                    : TownDesigns.Thing(l, false, V(5f, 0.8f, 5f), stone, true, ("f/fountain-square-detail", Vector3.zero, 0f, 2.7f));
                case "great": return TownDesigns.Thing(l, false, V(7f, 1.1f, 7f), stone, true, ("f/fountain-round-detail", Vector3.zero, 0f, 3.8f));
                case "lamp": return TownDesigns.Thing(l, false, V(0.5f, 3.4f, 0.5f), dark, true, ("f/lantern", Vector3.zero, 0f, 2.4f));
                case "cart": return TownDesigns.Thing(l, false, V(1.9f, 1.2f, 2.9f), wood, true, ("f/cart-high", Vector3.zero, 0f, 2.6f));
                case "crates": return TownDesigns.Thing(l, false, V(1.8f, 1f, 1.8f), wood, true, ("s/box-large", V(-0.4f, 0f, 0f), 8f, 3.6f), ("s/box", V(0.55f, 0f, 0.4f), 30f, 3.6f), ("s/barrel", V(0.6f, 0f, -0.55f), 0f, 3.4f), ("s/box", V(-0.4f, 0.9f, 0.3f), 40f, 2.8f));
                case "bench": return TownDesigns.Smithy(l);
                case "wood": return TownDesigns.Sawplace(l);
                case "flag": return TownDesigns.Thing(l, true, V(0.4f, 3.4f, 0.4f), wood, true, ("c/flag-wide", Vector3.zero, 90f, 4.5f));
                case "tree": return second
                    ? TownDesigns.Thing(l, false, V(0.8f, 4.6f, 0.8f), leaf, true, ("f/tree-high-round", Vector3.zero, 0f, 2.6f))
                    : TownDesigns.Thing(l, false, V(0.8f, 4.6f, 0.8f), leaf, true, ("f/tree", Vector3.zero, 0f, 2.6f));
                case "hedge": return TownDesigns.Thing(l, false, V(0.8f, 1.1f, 6f), leaf, true, ("f/hedge-large", V(-1.1f, 0f, -1.5f), 0f, 3f), ("f/hedge-large", V(-1.1f, 0f, 1.5f), 0f, 3f));
                case "tables":
                    var set = new List<(string, Vector3, float, float)>();
                    foreach (float z in new[] { -1.75f, 1.75f })
                    {
                        set.Add(("f/stall", V(0f, 0f, z), 0f, 2.2f));
                        foreach (float x in new[] { -1.36f, 1.36f }) set.Add(("f/stall-bench", V(x, 0f, z), 0f, 2.3f));
                    }
                    set.Add(("s/barrel", V(0.1f, 0f, 3.6f), 0f, 3.2f));
                    set.Add(("f/lantern", V(0f, 0f, 0f), 0f, 1.5f));
                    return TownDesigns.Thing(l, false, V(1.9f, 0.8f, 6f), wood, true, set.ToArray());
                case "school": return TownDesigns.Thing(l, true, V(0.4f, 2.6f, 2.6f), wood, true, ("c/flag-wide", V(0f, 0f, 0f), 0f, 3.6f), ("s/box", V(0f, 0f, 1.7f), 10f, 2.6f));
                case "engine": return TownDesigns.Thing(l, false, V(2f, 1.6f, 2.4f), wood, true, (second ? "c/siege-ballista" : "c/siege-catapult", Vector3.zero, 90f, 4f));
            }
            Debug.LogWarning("No design for " + name);
            return TownDesigns.Thing(l, false, Vector3.zero, wood, false);
        }
    }

    static class StableText
    {
        /// <summary>The same number for the same text in every run, unlike GetHashCode.</summary>
        public static int GetHashCodeStable(this string text)
        {
            int h = 23;
            foreach (char c in text) h = unchecked(h * 31 + c);
            return h;
        }
    }
}
