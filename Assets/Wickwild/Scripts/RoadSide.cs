using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>What stands along the roads between towns: lanterns, signposts, the towers of bridges and places to rest.</summary>
    public class RoadSide : MonoBehaviour
    {
        const float From = 150f, To = 190f, Fine = 62f, Touch = 36f;

        class Thing
        {
            public string Design;
            public Vector3 At;
            public bool OnGround;      // its height is found when the ground is there
            public float Yaw;
            public string Words;       // a signpost
            public GameObject Object;
            public TownDesign Made;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public MeshCollider Collider;
            public bool Detailed;
            public readonly List<Vector3Int> Cells = new List<Vector3Int>(), Ground = new List<Vector3Int>();
        }

        BlockWorld world;
        Material near, far, fire;
        Mesh flames;
        readonly Dictionary<Road, List<Thing>> roads = new Dictionary<Road, List<Thing>>();
        readonly Dictionary<string, TownDesign> designs = new Dictionary<string, TownDesign>();
        readonly TownForge forge = new TownForge();
        readonly List<Road> close = new List<Road>(), gone = new List<Road>();
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        float nextLook, nextPrepare;
        Thing sign;

        public static RoadSide Make(BlockWorld blockWorld, Transform parent, Material fine, Material plain, Material burning, Mesh flame)
        {
            var side = new GameObject("Road Sides") { hideFlags = HideFlags.DontSave }.AddComponent<RoadSide>();
            side.transform.SetParent(parent, false);
            side.world = blockWorld;
            side.near = fine;
            side.far = plain;
            side.fire = burning;
            side.flames = flame;
            return side;
        }

        void OnDestroy()
        {
            foreach (TownDesign d in designs.Values) d.Release();
        }

        public int Standing { get { int n = 0; foreach (var r in roads.Values) foreach (Thing t in r) if (t.Object != null) n++; return n; } }

        /// <summary>Called by Towns every frame.</summary>
        public void Step(Vector3 place)
        {
            var p = new float2(place.x, place.z);
            if (Time.time >= nextPrepare) { nextPrepare = Time.time + 2f; RoadMap.Prepare(p, world.Seed); }
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + 0.7f;
                RoadMap.Around(p, From + 30f, world.Seed, close);
                foreach (Road r in close) if (!roads.ContainsKey(r)) { roads[r] = Plan(r); break; }
                gone.Clear();
                foreach (Road r in roads.Keys) if (!close.Contains(r)) gone.Add(r);
                foreach (Road r in gone) { foreach (Thing t in roads[r]) Remove(t); roads.Remove(r); }
                Read(place);
            }
            clock.Restart();
            foreach (List<Thing> things in roads.Values)
                foreach (Thing t in things)
                {
                    float away = new Vector2(t.At.x - place.x, t.At.z - place.z).magnitude;
                    if (t.Object == null)
                    {
                        if (away < From && clock.Elapsed.TotalMilliseconds < 1.2 && world.KnownAt(t.At)) Put(t);
                        continue;
                    }
                    if (away > To) { Remove(t); continue; }
                    bool fine = away < (t.Detailed ? Fine + 8f : Fine) + t.Made.Reach;
                    if (fine != t.Detailed)
                    {
                        if (fine && t.Made.Near == null)
                        {
                            if (clock.Elapsed.TotalMilliseconds > 1.2) continue;
                            forge.Second = false;
                            t.Made.Draw(forge);
                            t.Made.Near = forge.Finish(t.Design);
                        }
                        t.Detailed = fine;
                        t.Filter.sharedMesh = fine ? t.Made.Near : t.Made.Far;
                        t.Renderer.sharedMaterial = fine ? near : far;
                    }
                    ShadowCastingMode shade = fine && away < 38f ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    if (t.Renderer.shadowCastingMode != shade) t.Renderer.shadowCastingMode = shade;
                    if (t.Collider == null && away < Touch && t.Made.Solid != null) { t.Collider = t.Object.AddComponent<MeshCollider>(); t.Collider.sharedMesh = t.Made.Solid; }
                }
        }

        void Read(Vector3 place)
        {
            Thing best = null;
            float least = 5.5f;
            foreach (List<Thing> things in roads.Values)
                foreach (Thing t in things)
                    if (t.Words != null && t.Object != null && Vector3.Distance(t.At, place) < least) { least = Vector3.Distance(t.At, place); best = t; }
            if (best != sign && sign != null) TownLife.Quiet(sign.At + Vector3.up * 2.2f);
            sign = best;
            if (sign != null) TownLife.Show(sign.Words, sign.At + Vector3.up * 2.2f, 1.2f);
        }

        void Remove(Thing t)
        {
            if (t.Object == null) return;
            world.RemoveBuilt(t.Cells, t.Ground);
            t.Cells.Clear();
            t.Ground.Clear();
            Destroy(t.Object);
            t.Object = null;
            t.Collider = null;
            t.Detailed = false;
        }

        void Put(Thing t)
        {
            if (t.OnGround)
            {
                int top = world.TopOf(Mathf.FloorToInt(t.At.x), Mathf.FloorToInt(t.At.z));
                if (top <= 0) return;
                t.At.y = top;
            }
            if (!designs.TryGetValue(t.Design, out t.Made)) designs[t.Design] = t.Made = Draft(t.Design);
            t.Object = new GameObject(t.Design, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            t.Object.transform.SetParent(transform, false);
            t.Object.transform.SetPositionAndRotation(t.At, Quaternion.Euler(0f, t.Yaw, 0f));
            t.Filter = t.Object.GetComponent<MeshFilter>();
            t.Renderer = t.Object.GetComponent<MeshRenderer>();
            t.Filter.sharedMesh = t.Made.Far;
            t.Renderer.sharedMaterial = far;
            t.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            foreach (Bounds b in t.Made.Walls)
            {
                Vector3 low = t.At + b.min, high = t.At + b.max;
                for (int x = Mathf.FloorToInt(low.x + 0.1f); x <= Mathf.FloorToInt(high.x - 0.1f); x++)
                for (int y = Mathf.FloorToInt(low.y + 0.1f); y <= Mathf.FloorToInt(high.y - 0.1f); y++)
                for (int z = Mathf.FloorToInt(low.z + 0.1f); z <= Mathf.FloorToInt(high.z - 0.1f); z++) t.Cells.Add(new Vector3Int(x, y, z));
            }
            t.Ground.Add(world.CellAt(t.At + Vector3.down * 0.5f));
            world.AddBuilt(t.Cells, 0, t.Ground, 0);
            if (!t.Made.Burns) return;
            var burning = new GameObject("Flames", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            burning.transform.SetParent(t.Object.transform, false);
            burning.GetComponent<MeshFilter>().sharedMesh = flames;
            var renderer = burning.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = fire;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------------------------------------------------------------- what stands where

        List<Thing> Plan(Road r)
        {
            var things = new List<Thing>();
            var luck = new System.Random((int)((r.From.Seed ^ r.To.Seed * 7u) & 0x7fffffff));
            float walked = 0f, lamp = 26f, rest = 150f + luck.Next(120);
            int side = 1;
            void Add(string design, float2 p, float high, bool ground, float yaw, string words = null) =>
                things.Add(new Thing { Design = design, At = new Vector3(p.x, high, p.y), OnGround = ground, Yaw = yaw, Words = words });

            for (int i = 0; i < r.Way.Length; i++)
            {
                RoadSeg s = r.Way[i];
                float2 way = math.normalizesafe(s.B - s.A), across = new float2(-way.y, way.x);
                float yaw = -math.degrees(math.atan2(way.y, way.x)); // +x of a design looks along the road
                float far = math.distance(s.A, s.B);
                bool calm = walked > 22f && walked < r.Long - 22f;
                if (s.Kind == 0)
                {
                    if (i == 2) Add("sign", s.A + across * 3.4f, 0f, true, yaw + 90f, Sign(r.To, r.Long));
                    if (i == r.Way.Length - 3) Add("sign", s.B - across * 3.4f, 0f, true, yaw + 90f, Sign(r.From, r.Long));
                    if (calm && walked > lamp) { lamp = walked + 46f; side = -side; Add("lamp", s.A + across * (3.5f * side), 0f, true, 0f); }
                    if (calm && walked > rest && Quiet(r, i))
                    {
                        // A fire that somebody keeps going, with a log to sit on.
                        rest = walked + 330f + luck.Next(160);
                        float2 middle = s.A + across * (8.5f * -side);
                        Add("fire", middle, 0f, true, 0f);
                        Add("crates", middle + way * 4.2f, 0f, true, 0f);
                        Add("wood", middle - way * 4.2f, 0f, true, 0f);
                    }
                }
                else
                {
                    if (s.Sa <= 0.01f) End(-way);
                    if (s.Sb >= s.Long - 0.01f) End(way);
                    if (s.Kind == 2 && walked > lamp) { lamp = walked + 26f; side = -side; Add("lamp", s.A + across * (3.05f * side), math.ceil(s.Ha) + 1f, false, 0f); }

                    void End(float2 outward)
                    {
                        float2 at = (outward.x == way.x && outward.y == way.y ? s.B : s.A) + outward * 3.5f;
                        if (s.Kind == 2) foreach (int k in new[] { -1, 1 }) Add("tower", math.floor(at + across * (6.2f * k)) + 0.5f, 0f, true, 0f);
                        else foreach (int k in new[] { -1, 1 }) Add("lamp", at + across * (3f * k), 0f, true, 0f);
                    }
                }
                walked += far;
            }
            return things;
        }

        static string Sign(in Town to, float far) => $"{Towns.NameOf(to)}\n{Mathf.RoundToInt(far / 10f) * 10} blocks";

        static bool Quiet(Road r, int i)
        {
            for (int k = Mathf.Max(0, i - 8); k < Mathf.Min(r.Way.Length, i + 8); k++) if (r.Way[k].Kind != 0) return false;
            return true;
        }

        static TownDesign Draft(string name)
        {
            var look = new TownLook { RoofA = new Color(0.36f, 0.47f, 0.88f), RoofB = new Color(0.90f, 0.33f, 0.37f), Stone = new Color(0.77f, 0.80f, 0.97f), Castle = new Color(0.80f, 0.78f, 0.92f), CastleShare = 0.75f };
            Color32 wood = new Color32(160, 98, 70, 255), dark = new Color32(80, 84, 104, 255);
            switch (name)
            {
                case "tower": return TownDesigns.Tower(look, 1, 4f, false);
                case "fire": return TownDesigns.Campfire(look);
                case "sign": return TownDesigns.Thing(look, false, new Vector3(0.4f, 1.9f, 0.4f), wood, true, ("s/signpost", Vector3.zero, 0f, 4.6f));
                case "crates": return TownDesigns.Thing(look, false, new Vector3(1.8f, 1f, 1.8f), wood, true, ("s/box-large", new Vector3(-0.4f, 0f, 0f), 8f, 3.6f), ("s/barrel", new Vector3(0.6f, 0f, -0.4f), 0f, 3.4f), ("s/bucket", new Vector3(0.6f, 0f, 0.6f), 0f, 3f));
                case "wood": return TownDesigns.Thing(look, false, new Vector3(1.8f, 0.8f, 1.6f), wood, true, ("s/tree-log", new Vector3(-0.35f, 0.3f, 0f), 0f, 2.6f), ("s/tree-log", new Vector3(0.35f, 0.3f, 0.1f), 4f, 2.6f), ("s/tree-log", new Vector3(0f, 0.85f, 0f), -3f, 2.6f));
                default: return TownDesigns.Thing(look, false, new Vector3(0.5f, 3.2f, 0.5f), dark, true, ("f/lantern", Vector3.zero, 0f, 2.2f));
            }
        }
    }
}
