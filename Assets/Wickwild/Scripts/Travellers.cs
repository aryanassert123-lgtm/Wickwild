using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>Whoever can be hurt and shows it with a bar over the head.</summary>
    public interface IHurt
    {
        Vector3 Place { get; }
        float Tall { get; }
        float Health { get; }
        float MostHealth { get; }
        float HitAt { get; }
        bool Gone { get; }
        bool Fallen { get; }
        bool Fighting { get; }
    }

    /// <summary>A body on the road. Simpler than a Person: it follows the road, or runs at somebody.</summary>
    public class Walker : IHurt
    {
        public string Name = "", Bare = "", Tooled = "";
        public readonly Vector4[] Colours = new Vector4[7];
        public float Size = 1f, Yaw;
        public float Health { get; set; } = 30f;
        public float MostHealth { get; set; } = 30f;
        public float HitAt { get; private set; } = -99f;
        public Vector3 Place;
        Vector3 IHurt.Place => Place;
        public float Tall => Size;
        public bool Fallen => Down;
        public bool Fighting => Time.time < FightUntil;
        public float FightUntil;
        public static event Action<IHurt, float> Hit;
        Action blow;
        float blowAt;
        bool moving;
        public bool Armed, Down;
        public bool Gone { get; set; }
        public float DownAt, NextBlow, ActUntil;
        Transform body;
        MeshFilter filter;
        MeshRenderer renderer;
        string clip = "", worn = "";
        float rate, flashUntil;
        bool fine, dirty = true;
        Vector4 clipA, clipB, change;
        static readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int ColoursId = Shader.PropertyToID("_Colours"), ClipAId = Shader.PropertyToID("_ClipA"), ClipBId = Shader.PropertyToID("_ClipB"), ChangeId = Shader.PropertyToID("_Change"), ShapeId = Shader.PropertyToID("_Shape");

        public void Begin(Transform parent)
        {
            body = new GameObject(Name, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave }.transform;
            body.SetParent(parent, false);
            body.localScale = Vector3.one * (PeopleForge.Scale * Size);
            filter = body.GetComponent<MeshFilter>();
            renderer = body.GetComponent<MeshRenderer>();
            renderer.enabled = false;
            Play("Idle", 1f);
        }
        public void End() { if (body != null) UnityEngine.Object.Destroy(body.gameObject); }

        public void Play(string name, float speed, bool once = false)
        {
            if (name == clip && Mathf.Abs(speed - rate) < 0.1f && !once) return;
            PeopleForge.Clip c = PeopleForge.ClipOf(name);
            float now = Time.timeSinceLevelLoad;
            clipA = clipB;
            clipB = new Vector4(c.First, c.Count, once ? -30f * speed : 30f * speed, now);
            change = new Vector4(now, clip == "" ? 0f : 0.2f, 0f, 0f);
            clip = name;
            rate = speed;
            dirty = true;
        }

        public void Harm(float amount)
        {
            if (Down || Gone) return;
            Health -= amount;
            HitAt = Time.time;
            Hit?.Invoke(this, amount);
            flashUntil = Time.timeSinceLevelLoad + 0.08f;
            dirty = true;
            Creatures.Around?.Dust(Place + Vector3.up, new Color(1f, 0.62f, 0.5f), 0.3f);
            if (Health > 0f) return;
            Down = true;
            DownAt = Time.time;
            Play("Death_A", 1f, true);
        }
        public void GetUp() { Down = false; Health = 12f; Play("Idle", 1f); }

        /// <summary>A blow that lands when the arm is down, not when it is lifted.</summary>
        public void Swing(Action hit)
        {
            NextBlow = Time.time + 1.5f + 0.5f * UnityEngine.Random.value;
            ActUntil = Time.time + 0.86f;
            blowAt = Time.time + 0.45f;
            blow = hit;
            Play("1H_Melee_Attack_Chop", 1.3f, true);
        }
        public void Finish() { if (blow != null && Time.time >= blowAt) { Action b = blow; blow = null; if (!Down) b(); } }

        /// <summary>Keeps behind somebody without starting and stopping all the time.</summary>
        public void Follow(Vector3 to, float dt, BlockWorld world, float height, float face)
        {
            Vector3 d = to - Place;
            d.y = 0f;
            float far = d.magnitude;
            if (far > 0.7f) moving = true; else if (far < 0.15f) moving = false;
            if (!moving) { Play("Idle", 1f); Yaw = Mathf.LerpAngle(Yaw, face, 1f - Mathf.Exp(-4f * dt)); Stand(dt, world, height); return; }
            Go(to, Mathf.Clamp(0.9f + far * 0.9f, 1f, 4.2f), dt, world, height);
        }

        /// <summary>One step towards a place. Walks or runs with the right legs.</summary>
        public bool Go(Vector3 to, float pace, float dt, BlockWorld world, float height)
        {
            Vector3 way = to - Place;
            way.y = 0f;
            float far = way.magnitude;
            if (far > 0.05f)
            {
                Vector3 next = Place + way / far * Mathf.Min(far, pace * dt);
                Place = new Vector3(next.x, Place.y, next.z);
                Yaw = Mathf.LerpAngle(Yaw, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-8f * dt));
                bool run = pace > 2.6f;
                Play(run ? "Running_A" : "Walking_A", Mathf.Clamp(pace / ((run ? 2.6f : 0.90f) * Size * PeopleForge.Scale), 0.7f, 2.4f));
            }
            Stand(dt, world, height);
            return far < 0.4f;
        }
        public void Stand(float dt, BlockWorld world, float height)
        {
            float ground = world.KnownAt(Place) ? world.GroundHeight(Place.x, Place.z) : height;
            if (Mathf.Abs(ground - height) > 5f) ground = height; // under or over a bridge
            Place.y = Mathf.Abs(Place.y - ground) > 6f ? ground : Mathf.MoveTowards(Place.y, ground, dt * 5f);
        }

        public void Draw(float far, Material near, Material plain)
        {
            bool show = far < 95f;
            if (renderer.enabled != show) renderer.enabled = show;
            if (!show) return;
            bool close = far < (fine ? 24f : 21f);
            string wears = Armed ? Tooled : Bare;
            if (filter.sharedMesh == null || close != fine || worn != wears)
            {
                fine = close;
                worn = wears;
                PeopleForge.Body shape = PeopleForge.Make(worn);
                filter.sharedMesh = fine ? shape.Fine : shape.Plain;
                renderer.sharedMaterial = fine ? near : plain;
                renderer.shadowCastingMode = fine ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            body.SetPositionAndRotation(Place, Quaternion.Euler(0f, Yaw, 0f));
            if (!dirty) return;
            dirty = false;
            block.SetVectorArray(ColoursId, Colours);
            block.SetVector(ClipAId, clipA);
            block.SetVector(ClipBId, clipB);
            block.SetVector(ChangeId, change);
            block.SetVector(ShapeId, new Vector4(1f, 0f, 0f, flashUntil));
            renderer.SetPropertyBlock(block);
        }
    }

    /// <summary>
    /// Who is on the roads near Wick: traders with carts who carry goods from where there is plenty to where they are
    /// missing, their guards, and bandits who wait for them.
    /// </summary>
    public class Travellers
    {
        public static Travellers Around { get; private set; }
        /// <summary>Other carts that are solid: those of the towns.</summary>
        public static readonly List<Transform> Carts = new List<Transform>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Around = null; Carts.Clear(); }

        class Party
        {
            public Road Way;
            public Vector3[] Points;
            public float[] Along;
            public float Long, At, WaitUntil;
            public int Dir = 1;
            public bool Bandits, Fighting;
            public readonly List<Walker> Members = new List<Walker>();
            public GameObject Cart;
            public Vector3 CartAt;
            public bool Angry;       // Wick has attacked them
            public float AngryUntil;
            public Good Cargo;
            public int Amount, Coins;
            public Vector3 Camp;
            public float ShoutAt = -99f;

            public Vector3 Spot(float s, out Vector3 way)
            {
                s = Mathf.Clamp(s, 0f, Long - 0.01f);
                int lo = 0, hi = Along.Length - 1;
                while (hi - lo > 1) { int m = (lo + hi) / 2; if (Along[m] <= s) lo = m; else hi = m; }
                way = (Points[hi] - Points[lo]).normalized;
                return Vector3.Lerp(Points[lo], Points[hi], (s - Along[lo]) / Mathf.Max(0.001f, Along[hi] - Along[lo]));
            }
        }

        readonly BlockWorld world;
        readonly Transform root;
        readonly Material near, plain, walls;
        readonly Dictionary<Road, List<Party>> parties = new Dictionary<Road, List<Party>>();
        readonly HashSet<Road> robbed = new HashSet<Road>(); // no new bandits there while Wick is around
        readonly List<Road> close = new List<Road>(), gone = new List<Road>();
        readonly TownForge forge = new TownForge();
        Mesh cart;
        float nextLook;
        Vector3 wick;
        WickController hero;
        DayNight day;
        public int Trades, Robberies, Fallen;

        public Travellers(BlockWorld blocks, Transform parent, Material person, Material personFar, Material town)
        {
            world = blocks;
            near = person;
            plain = personFar;
            walls = town;
            root = new GameObject("Travellers") { hideFlags = HideFlags.DontSave }.transform;
            root.SetParent(parent, false);
            Around = this;
        }

        public (int traders, int bandits) Count()
        {
            int a = 0, b = 0;
            foreach (var l in parties.Values) foreach (Party p in l) if (p.Bandits) b += p.Members.Count; else a++;
            return (a, b);
        }
        /// <summary>For tests: where a trader or a band is.</summary>
        public Vector3? Find(bool bandits) { foreach (var l in parties.Values) foreach (Party p in l) if (p.Bandits == bandits && p.Members.Count > 0) return p.Members[0].Place; return null; }

        // ---------------------------------------------------------------- who is there

        Walker Make(string kind, System.Random chance, Vector3 at)
        {
            var w = new Walker { Place = at, Size = 0.95f + (float)chance.NextDouble() * 0.1f };
            TownLife.Dress(kind, chance, w);
            w.Begin(root);
            return w;
        }

        void Fill(Road road)
        {
            var list = parties[road] = new List<Party>();
            if (road.Way.Length < 12) return;
            var points = new Vector3[road.Way.Length + 1];
            points[0] = new Vector3(road.Way[0].A.x, road.Way[0].Ha, road.Way[0].A.y);
            for (int i = 0; i < road.Way.Length; i++) points[i + 1] = new Vector3(road.Way[i].B.x, road.Way[i].Hb, road.Way[i].B.y);
            var along = new float[points.Length];
            for (int i = 1; i < points.Length; i++) along[i] = along[i - 1] + new Vector2(points[i].x - points[i - 1].x, points[i].z - points[i - 1].z).magnitude;
            float length = along[along.Length - 1];
            int today = (int)DayNight.Days;
            var chance = new System.Random((int)(math.hash(new int3((int)(road.From.Seed & 0xffffff), (int)(road.To.Seed & 0xffffff), today)) & 0x7fffffff));

            var trader = new Party { Way = road, Points = points, Along = along, Long = length, At = (0.15f + 0.7f * (float)chance.NextDouble()) * length, Dir = chance.Next(2) == 0 ? 1 : -1, Cargo = (Good)(1 + chance.Next(5)), Amount = 6 + chance.Next(6), Coins = 40 + chance.Next(40) };
            Vector3 at = trader.Spot(trader.At, out Vector3 way);
            trader.Members.Add(Make("trader", chance, at));
            trader.Members.Add(Make("guard", chance, at - way * trader.Dir * 5.2f));
            if (cart == null)
            {
                forge.Look = new TownLook { RoofA = Color.white, RoofB = Color.white, Stone = Color.white, Castle = Color.white };
                forge.Add("f/cart-high", Vector3.zero, 0, 2.2f);
                forge.Add("s/box", new Vector3(0.2f, 0.75f, -0.3f), 0, 2.2f);
                forge.Add("s/barrel", new Vector3(-0.25f, 0.75f, 0.3f), 0, 2.2f);
                cart = forge.Finish("Trader's cart");
            }
            trader.CartAt = at - way * trader.Dir * Rope;
            trader.Cart = new GameObject("Cart", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            trader.Cart.transform.SetParent(root, false);
            trader.Cart.GetComponent<MeshFilter>().sharedMesh = cart;
            trader.Cart.GetComponent<MeshRenderer>().sharedMaterial = walls;
            list.Add(trader);

            if (length < 260f || chance.Next(100) >= 45 || robbed.Contains(road)) return;
            // Bandits choose a lonely place: far from both towns, and not on a bridge.
            for (int i = 0; i < 12; i++)
            {
                float s = (0.28f + 0.44f * (float)chance.NextDouble()) * length;
                int seg = Array.FindIndex(along, a => a > s) - 1;
                if (seg < 4 || seg > road.Way.Length - 5) continue;
                bool ground = true;
                for (int k = -4; k <= 4; k++) if (road.Way[seg + k].Kind != 0) ground = false;
                if (!ground) continue;
                var band = new Party { Way = road, Points = points, Along = along, Long = length, At = s, Bandits = true };
                Vector3 spot = band.Spot(s, out way);
                Vector3 side = new Vector3(-way.z, 0f, way.x);
                band.Camp = spot + side * 5f;
                for (int m = 0; m < 3; m++) band.Members.Add(Make("bandit", chance, spot + side * (4.5f + m) + way * (m * 1.6f - 1.6f)));
                list.Add(band);
                break;
            }
        }

        void Release(Party p) { foreach (Walker w in p.Members) w.End(); if (p.Cart != null) UnityEngine.Object.Destroy(p.Cart); }

        // ---------------------------------------------------------------- every frame

        public void Step(Vector3 place, WickController body, float dt)
        {
            wick = place;
            hero = body;
            if (day == null) day = UnityEngine.Object.FindAnyObjectByType<DayNight>();
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + 1f;
                RoadMap.Around(new float2(place.x, place.z), 170f, world.Seed, close);
                foreach (Road r in close) if (!parties.ContainsKey(r)) { Fill(r); break; }
                gone.Clear();
                foreach (Road r in parties.Keys) if (!close.Contains(r)) gone.Add(r);
                foreach (Road r in gone) { foreach (Party p in parties[r]) Release(p); parties.Remove(r); }
            }
            foreach (List<Party> list in parties.Values)
            {
                Party trader = list.Find(p => !p.Bandits), band = list.Find(p => p.Bandits);
                if (band != null) Ambush(band, trader, dt);
                if (trader != null) Travel(trader, band, dt);
                foreach (Party p in list)
                {
                    for (int i = p.Members.Count - 1; i >= 0; i--)
                    {
                        Walker w = p.Members[i];
                        if (w.Gone) { w.End(); p.Members.RemoveAt(i); continue; }
                        w.Draw(Vector3.Distance(w.Place, place), near, plain);
                    }
                }
                if (band != null && band.Members.Count == 0) { list.Remove(band); robbed.Add(band.Way); break; }
            }
        }

        const float Rope = 2.55f; // from the trader to the middle of the cart

        void Travel(Party p, Party band, float dt)
        {
            if (p.Members.Count == 0) return;
            Walker lead = p.Members[0], guard = p.Members.Count > 1 ? p.Members[1] : null;
            Vector3 middle = p.Spot(p.At, out Vector3 way);
            way *= p.Dir;
            way.y = 0f;
            way = way.sqrMagnitude < 0.01f ? Vector3.forward : way.normalized;
            // They keep to the right side of the road, so turning round is a small bow and not a jump.
            Vector3 at = middle + new Vector3(way.z, 0f, -way.x) * 1.15f;
            float hour = day != null ? day.Hour : 12f;
            if (p.Angry && (Time.time > p.AngryUntil || (wick - lead.Place).sqrMagnitude > 32f * 32f || hero.Vitals.Dead)) p.Angry = false;
            bool robbers = band != null && band.Fighting && band.Members.Exists(b => !b.Down && (b.Place - lead.Place).sqrMagnitude < 18f * 18f), danger = robbers || p.Angry;
            Vector3 toWick = wick - lead.Place;
            bool rests = hour > 21f || hour < 5.5f, front = toWick.sqrMagnitude < 2.6f * 2.6f && Vector3.Dot(toWick, way) > -0.6f;
            if (lead.Down)
            {
                lead.Stand(dt, world, at.y);
                if (Time.time > lead.DownAt + 16f) { lead.GetUp(); if (p.Amount > 0) { p.Amount = 0; Robberies++; } Words(lead, "They took everything ...", 5f); }
            }
            else if (danger)
            {
                lead.Play("Blocking", 1f);
                lead.Stand(dt, world, at.y);
                if (p.Angry) lead.Yaw = Mathf.LerpAngle(lead.Yaw, Mathf.Atan2(toWick.x, toWick.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-6f * dt));
                if (Time.time > p.ShoutAt + 9f) { p.ShoutAt = Time.time; Words(lead, p.Angry ? "Robber! Help!" : "Bandits! Help!", 3f); }
            }
            else if (rests) { lead.Play("Sit_Floor_Idle", 1f); lead.Stand(dt, world, at.y); }
            else if (Time.time < p.WaitUntil || front)
            {
                lead.Play("Idle", 1f);
                lead.Stand(dt, world, at.y);
                if (toWick.sqrMagnitude < 9f) lead.Yaw = Mathf.LerpAngle(lead.Yaw, Mathf.Atan2(toWick.x, toWick.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-6f * dt));
            }
            else
            {
                Vector3 gap = at - lead.Place;
                gap.y = 0f;
                if (gap.sqrMagnitude < 1.2f * 1.2f) p.At += p.Dir * 1.55f * dt;
                if (p.At <= 9f && p.Dir < 0 || p.At >= p.Long - 9f && p.Dir > 0) { p.At = Mathf.Clamp(p.At, 9f, p.Long - 9f); Exchange(p, p.Dir > 0 ? p.Way.To : p.Way.From); p.Dir = -p.Dir; p.WaitUntil = Time.time + 25f; }
                lead.Go(at, gap.magnitude > 0.8f ? 1.9f : 1.6f, dt, world, at.y);
            }

            // The cart hangs on the trader's hands and is pulled after them, also round a bend.
            Vector3 pull = lead.Place - p.CartAt;
            pull.y = 0f;
            if (pull.sqrMagnitude > 100f || pull.sqrMagnitude < 0.01f) { p.CartAt = lead.Place - way * Rope; pull = way * Rope; }
            Vector3 ahead = pull.normalized;
            Vector3 mid = lead.Place - ahead * Rope;
            float ground = world.KnownAt(mid) ? world.GroundHeight(mid.x, mid.z) : middle.y;
            if (Mathf.Abs(ground - middle.y) > 5f) ground = middle.y;
            mid.y = Mathf.Abs(p.CartAt.y - ground) > 4f ? ground : Mathf.MoveTowards(p.CartAt.y, ground, dt * 3f);
            p.CartAt = mid;
            if (p.Cart != null)
            {
                bool show = (mid - wick).sqrMagnitude < 95f * 95f;
                if (p.Cart.activeSelf != show) p.Cart.SetActive(show);
                if (show) p.Cart.transform.SetPositionAndRotation(mid, Quaternion.LookRotation(ahead));
            }

            if (guard == null) return;
            guard.Finish();
            Walker foe = robbers && !p.Angry ? Closest(band.Members, guard.Place, 18f) : null;
            if (guard.Down) { guard.Stand(dt, world, middle.y); if (Time.time > guard.DownAt + 14f) { guard.Gone = true; Fallen++; } return; }
            if (p.Angry && (wick - guard.Place).sqrMagnitude < 26f * 26f && Mathf.Abs(wick.y - guard.Place.y) < 4f)
            {
                guard.FightUntil = Time.time + 2f;
                Strike(guard, wick, dt, () => { if ((wick - guard.Place).sqrMagnitude < 2.6f * 2.6f) hero.Vitals.Harm(10f, guard.Place + Vector3.up, "a guard"); });
            }
            else if (foe != null) { guard.FightUntil = Time.time + 2f; Strike(guard, foe.Place, dt, () => { if ((foe.Place - guard.Place).sqrMagnitude < 2.8f * 2.8f) foe.Harm(11f); }); }
            else guard.Follow(mid - ahead * 2.7f, dt, world, middle.y, Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg);
            Apart(guard, mid, 1.55f);
            Apart(guard, lead.Place, 0.85f);
            Apart(guard, wick, 0.7f);
        }

        /// <summary>Nobody stands inside something else.</summary>
        static void Apart(Walker w, Vector3 from, float room)
        {
            Vector3 d = w.Place - from;
            if (Mathf.Abs(d.y) > 1.8f) return;
            d.y = 0f;
            float far = d.magnitude;
            if (far >= room) return;
            // Slightly to one side, so that they walk round it instead of standing against it.
            Vector3 out_ = far > 0.01f ? d / far : Vector3.right;
            w.Place += (out_ + new Vector3(-out_.z, 0f, out_.x) * 0.35f).normalized * Mathf.Min(room - far, 0.12f);
        }

        /// <summary>Carts and people on the road are solid for Wick. Zero when none is near, so walking stays as it is.</summary>
        public static Vector3 KeepOut(Vector3 feet, Vector3 step, float radius, float dt)
        {
            Vector3 fix = Vector3.zero;
            foreach (Transform t in Carts) if (t != null && (t.position - feet).sqrMagnitude < 16f) for (int i = -1; i <= 1; i++) Push(t.position + t.forward * (i * 0.65f), 0.7f, 1.7f);
            if (Around == null) return fix;
            foreach (List<Party> list in Around.parties.Values)
                foreach (Party p in list)
                {
                    foreach (Walker w in p.Members) if (!w.Down) Push(w.Place, 0.28f, 1.5f);
                    if (p.Cart == null || (p.CartAt - feet).sqrMagnitude > 25f) continue;
                    // The cart: three circles along its length.
                    Vector3 along = p.Cart.transform.forward;
                    for (int i = -1; i <= 1; i++) Push(p.CartAt + along * (i * 0.85f), 0.92f, 2.1f);
                }
            return fix == Vector3.zero ? fix : Vector3.ClampMagnitude(fix, new Vector2(step.x, step.z).magnitude + 5f * dt);

            void Push(Vector3 at, float thick, float high)
            {
                Vector3 gap = feet + step + fix - at;
                if (gap.y > high || gap.y < -1.6f) return;
                gap.y = 0f;
                float room = radius + thick, far = gap.magnitude;
                if (far < room) fix += (far > 0.01f ? gap / far : Vector3.forward) * (room - far);
            }
        }

        void Ambush(Party p, Party trader, float dt)
        {
            Vector3 centre = p.Camp;
            bool awake = hero != null && !hero.Vitals.Dead && !WickController.Flying;
            p.Fighting = false;
            for (int i = 0; i < p.Members.Count; i++)
            {
                Walker w = p.Members[i];
                w.Finish();
                if (w.Down)
                {
                    if (Time.time > w.DownAt + 12f) { w.Gone = true; Fallen++; }
                    continue;
                }
                w.Armed = true;
                float toWick = awake ? Vector3.Distance(w.Place, wick) : 999f;
                Walker prey = trader != null && trader.Amount > 0 ? Closest(trader.Members, w.Place, 17f) : null;
                if (toWick < 15f && (wick - centre).sqrMagnitude < 38f * 38f)
                {
                    p.Fighting = true;
                    w.FightUntil = Time.time + 2f;
                    if (Time.time > p.ShoutAt + 14f) { p.ShoutAt = Time.time; Words(w, "Your coins or your life!", 3.4f); }
                    Strike(w, wick, dt, () => { if (Vector3.Distance(w.Place, wick) < 2.6f) hero.Vitals.Harm(7f, w.Place + Vector3.up, "a bandit"); });
                }
                else if (prey != null)
                {
                    p.Fighting = true;
                    w.FightUntil = Time.time + 2f;
                    Strike(w, prey.Place, dt, () => { if ((prey.Place - w.Place).sqrMagnitude < 2.8f * 2.8f) prey.Harm(6f); });
                }
                else
                {
                    Vector3 home = centre + Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * 1.3f;
                    if ((w.Place - home).sqrMagnitude > 1.2f) w.Go(home, 1.8f, dt, world, centre.y);
                    else { w.Play("Idle", 1f); w.Stand(dt, world, centre.y); w.Yaw = Mathf.LerpAngle(w.Yaw, i * 120f + 180f, 0.05f); }
                }
                for (int k = 0; k < i; k++) if (!p.Members[k].Down) Apart(w, p.Members[k].Place, 0.9f);
                Apart(w, wick, 0.75f);
            }
        }

        static Walker Closest(List<Walker> all, Vector3 from, float far)
        {
            Walker best = null;
            foreach (Walker w in all) { if (w.Down || w.Gone) continue; float d = Vector3.Distance(w.Place, from); if (d < far) { far = d; best = w; } }
            return best;
        }

        /// <summary>Runs at somebody and hits when close enough.</summary>
        void Strike(Walker w, Vector3 at, float dt, Action hit)
        {
            Vector3 to = at - w.Place;
            to.y = 0f;
            if (Time.time < w.ActUntil) { w.Stand(dt, world, w.Place.y); return; }
            if (to.magnitude > 1.8f) { w.Go(at, 3.7f, dt, world, w.Place.y); return; }
            w.Yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            if (Time.time < w.NextBlow) { w.Play("Blocking", 1f); w.Stand(dt, world, w.Place.y); return; }
            w.Swing(hit);
        }

        static void Words(Walker w, string text, float seconds) => TownLife.Show(text, w.Place + Vector3.up * 1.9f, seconds);

        // ---------------------------------------------------------------- trade between towns

        /// <summary>Sells what is on the cart to the town, and takes on what the town has too much of.</summary>
        void Exchange(Party p, Town town)
        {
            TownLife life = TownLife.Active.Find(l => l.Town.Seed == town.Seed);
            float[] have = life?.Work != null ? life.Work.Have : null, kept = have == null ? TownMemory.WorkOf(town.Seed) : null;
            float Has(int g) => have != null ? have[g] : kept != null ? kept[1 + g] : 20f;
            void Change(int g, int n) { if (have != null) have[g] = Mathf.Max(0f, have[g] + n); else if (kept != null) kept[1 + g] = Mathf.Max(0f, kept[1 + g] + n); }
            if (p.Amount > 0) { Change((int)p.Cargo, p.Amount); int price = p.Amount * 3; if (life?.Work != null) price = life.Work.Robbed(price, Entry.Goods); p.Coins += price;
                if (life?.Council != null)
                {
                    int toll = Mathf.Min(p.Coins, life.Toll(price));
                    p.Coins -= toll;
                    Person guard = life.Sentry(p.Members[0].Place, 45f);
                    if (guard != null) { life.Say(guard, $"{p.Amount} pieces of {TownWork.Word(p.Cargo)}? {toll} coins toll, then go on.", 4f); Words(p.Members[0], "Here. Everything is in order.", 4f); }
                }
            }
            Trades++;
            life?.Work?.Imported(5);
            int best = 1;
            for (int g = 1; g <= 5; g++) if (Has(g) > Has(best)) best = g;
            int take = Mathf.Min(10, (int)(Has(best) / 3f));
            Change(best, -take);
            p.Cargo = (Good)best;
            p.Amount = take;
            int cost = Mathf.Min(p.Coins, take * 2);
            p.Coins -= cost;
            life?.Work?.Receive(cost, Entry.Sales);
            TownMemory.Changed();
        }

        // ---------------------------------------------------------------- Wick on the road

        Party Looked(Vector3 eye, Vector3 look)
        {
            foreach (List<Party> list in parties.Values)
                foreach (Party p in list)
                {
                    if (p.Bandits || p.Members.Count == 0 || p.Members[0].Down) continue;
                    Vector3 to = p.Members[0].Place + Vector3.up * 0.95f - eye;
                    float far = Vector3.Dot(to, look);
                    if (far < 0.2f || (p.Members[0].Place - wick).sqrMagnitude > 4.2f * 4.2f || (to - look * far).sqrMagnitude > 0.5f) continue;
                    return p;
                }
            return null;
        }

        static readonly int[] Price = { 0, 4, 8, 5, 5, 9 };
        static Block AsBlock(Good g) => g == Good.Wood ? Block.Trunk : g == Good.Planks ? Block.Planks : g == Good.Stone ? Block.Cobble : Block.GlowButton;

        public string Prompt(Vector3 eye, Vector3 look)
        {
            Party p = Looked(eye, look);
            if (p == null) return null;
            Walker w = p.Members[0];
            return p.Amount > 0 ? $"{w.Name}, trader  ·  buy {TownWork.Word(p.Cargo)}: {Price[(int)p.Cargo]} coins ({p.Amount} left)" : $"{w.Name}, trader";
        }

        public bool Touch(Vector3 eye, Vector3 look, BlockTool tool)
        {
            Party p = Looked(eye, look);
            if (p == null) return false;
            Walker w = p.Members[0];
            Town to = p.Dir > 0 ? p.Way.To : p.Way.From;
            if (p.Amount <= 0) Words(w, $"My cart is empty. I am on the way to {Towns.NameOf(to)}.", 4f);
            else if (!Purse.Pay(Price[(int)p.Cargo])) Words(w, $"{Price[(int)p.Cargo]} coins, not less. The road is dangerous.", 4f);
            else { p.Amount--; p.Coins += Price[(int)p.Cargo]; tool.Collect(AsBlock(p.Cargo), 1); if (p.Amount % 4 == 0) Words(w, $"Safe roads! I go to {Towns.NameOf(to)}.", 3.4f); }
            return true;
        }

        /// <summary>A blow of Wick on the road.</summary>
        public static bool Blow(Vector3 chest, Vector3 facing, float reach, float angle, int most, HashSet<Walker> already, Func<Vector3, bool> open)
        {
            if (Around == null) return false;
            bool any = false;
            // The nearest first, and only a few: one swing does not beat a whole group.
            while (already.Count < most)
            {
                Walker next = null;
                float least = reach * reach;
                foreach (List<Party> list in Around.parties.Values)
                    foreach (Party p in list)
                        foreach (Walker w in p.Members)
                        {
                            Vector3 to = w.Place + Vector3.up * 0.9f - chest;
                            float far = to.sqrMagnitude;
                            if (w.Down || w.Gone || far > least || already.Contains(w) || Vector3.Angle(facing, new Vector3(to.x, 0f, to.z)) > angle || !open(w.Place + Vector3.up)) continue;
                            least = far;
                            next = w;
                        }
                if (next == null) break;
                already.Add(next);
                Around.Hit(next);
                any = true;
            }
            return any;
        }

        /// <summary>One of the road is hit by Wick: what it does to them, and what others make of it.</summary>
        void Hit(Walker w)
        {
            foreach (List<Party> list in parties.Values)
                foreach (Party p in list)
                    if (p.Members.Contains(w))
                    {
                        w.Harm(13f * Gear.Power);
                        if (!p.Bandits)
                        {
                            // An attack on the road: the guard fights, and word of it reaches the town they are going to.
                            uint town = (p.Dir > 0 ? p.Way.To : p.Way.From).Seed;
                            if (!p.Angry) { TownMemory.KeepDebt(town, Mathf.Min(300, TownMemory.DebtOf(town) + 20)); Words(w, w == p.Members[0] ? "Robber! Help!" : "You will regret this!", 3f); p.ShoutAt = Time.time; }
                            p.Angry = true;
                            p.AngryUntil = Time.time + 30f;
                            if (!w.Down) return;
                            TownMemory.KeepDebt(town, Mathf.Min(300, TownMemory.DebtOf(town) + 50));
                            if (w != p.Members[0]) return;
                            if (p.Amount > 0) hero.GetComponent<BlockTool>().Collect(AsBlock(p.Cargo), p.Amount);
                            if (p.Coins > 0) Purse.Add(p.Coins);
                            p.Amount = p.Coins = 0;
                            return;
                        }
                        if (!w.Down) return;
                        Purse.Add(4 + (int)(w.Size * 100f) % 6);
                        Party trader = list.Find(q => !q.Bandits);
                        if (trader != null && !p.Members.Exists(b => !b.Down) && trader.Members.Count > 0 && (trader.Members[0].Place - w.Place).sqrMagnitude < 30f * 30f && trader.Coins >= 12)
                        {
                            trader.Coins -= 12;
                            Purse.Add(12);
                            Words(trader.Members[0], "You saved us! Take this!", 5f);
                        }
                    }
        }
    }
}
