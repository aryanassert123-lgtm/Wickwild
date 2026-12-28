using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// Everybody who lives in one town. Who they are follows from the seed, so the same people live in the same houses every
    /// time. They only exist while Wick is near; then each one is where they would be at this hour.
    /// </summary>
    public partial class TownLife : IDisposable
    {
        public const float SeenTo = 105f;

        public struct House { public Vector3 Out, In, Bed, Aside, Along; public float InYaw, BedYaw, BedRise, FloorRise; }
        public struct Built { public string Design; public Vector3 At; public int Turn; public TownDesign Made; }

        /// <summary>The towns that are awake now.</summary>
        public static readonly List<TownLife> Active = new List<TownLife>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Active.Clear(); Words.Clear(); }

        public readonly Town Town;
        public readonly string Name;
        public readonly TownWays Ways;
        /// <summary>The store and the work of the town. Camps have none.</summary>
        public TownWork Work { get; private set; }
        public TownLaw Law { get; private set; }
        public WickController Body { get; private set; }
        public readonly List<House> Homes = new List<House>();
        public readonly List<Person> All = new List<Person>();
        public bool Bandits { get; private set; }

        public float Hour { get; private set; }
        public Vector3 Wick { get; private set; }
        public bool WickArmed { get; private set; }
        /// <summary>Hours that pass in one second.</summary>
        public float Pace { get; private set; }
        /// <summary>The middle of the town.</summary>
        public Vector3 Square { get; private set; }
        /// <summary>Every fourth day everybody goes to the market, and in the evening there is a feast.</summary>
        public bool MarketDay => Town.Kind > 1 && ((int)DayNight.Days + (int)(Town.Seed % 4)) % 4 == 0;
        public bool Feast => MarketDay && Hour > 17f;
        public bool WickFlies => WickController.Flying;
        public Vector3? Danger { get; private set; }
        /// <summary>The beast that is in the town or just outside, once somebody has seen it.</summary>
        public Creature Beast { get; private set; }
        public bool Alarmed => Beast != null && !Beast.Dead && Time.time < alarmUntil;
        public int Defenders { get { int n = 0; foreach (Person p in All) if (p.Chore != null && p.Chore.Do == Task.Defend) n++; return n; } }
        /// <summary>The next moment at which somebody may strike, so that blows come one after the other.</summary>
        public float NextStrike;
        float alarmUntil;
        public void Calm() { alarmUntil = 0f; Danger = null; }

        /// <summary>Nobody knows of a beast before somebody has seen it. Guards see further than others.</summary>
        void Watch()
        {
            if (Beast == null || Beast.Dead) return;
            Person first = null;
            float least = float.MaxValue;
            foreach (Person p in All)
            {
                if (p.Now == Person.State.Sleep) continue;
                float far = Vector3.Distance(p.Place, Beast.Centre), sight = p.Job == Job.Guard ? 30f : 17f;
                if (far < sight && far < least) { least = far; first = p; }
            }
            if (first == null) return;
            if (!Alarmed) Say(first, first.Job == Job.Guard ? "A beast! Guards, to me!" : "Help! A beast! Guards!", 3.4f);
            alarmUntil = Time.time + 12f;
        }

        /// <summary>The way of the guards: eight places along the wall, by the gates and the corners.</summary>
        public bool Round(int i, System.Random chance, out Vector3 at, out float outward)
        {
            i = ((i % 8) + 8) % 8;
            float far = Town.Kind == 4 ? 82f : Town.Kind == 3 ? 52f : 26f;
            var d = new Vector3(i is 7 or 0 or 1 ? 1f : i is 3 or 4 or 5 ? -1f : 0f, 0f, i is 1 or 2 or 3 ? 1f : i is 5 or 6 or 7 ? -1f : 0f);
            at = new Vector3(Town.Middle.x + 0.5f, Town.Level, Town.Middle.y + 0.5f) + d * (Town.Kind == 2 && (i & 1) == 1 ? far * 0.7f : far);
            outward = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            return Ways.Open(at) || Ways.Somewhere(chance, at, 7f, out at);
        }
        public int RoundNear(Vector3 p) => Mathf.RoundToInt(Mathf.Atan2(p.z - Town.Middle.y, p.x - Town.Middle.x) * Mathf.Rad2Deg / 45f);

        readonly BlockWorld world;
        readonly TownLook look;
        readonly List<Spot> spots = new List<Spot>();
        readonly List<Person> coming = new List<Person>(), near = new List<Person>();
        readonly Dictionary<Person, int> beds = new Dictionary<Person, int>();
        readonly Transform root;
        readonly Material fine, plain;
        System.Random luck;
        List<Built> things; // until the places are known
        int furnished;
        DayNight day;
        float nextHello;
        /// <summary>Not everybody greets at once.</summary>
        public bool MayGreet()
        {
            if (Time.time < nextHello) return false;
            nextHello = Time.time + 3.5f;
            return true;
        }
        float nextDanger, armedUntil;
        int turn;
        public readonly List<Vector3> Playgrounds = new List<Vector3>();
        /// <summary>Buildings with a name. It can be read at the door.</summary>
        public readonly List<(string name, Vector3 at)> Landmarks = new List<(string, Vector3)>();
        public Vector3 Hall { get; private set; }
        public Vector3 Barracks { get; private set; }
        public Vector3 Inn { get; private set; }
        public bool HasHall { get; private set; }
        void Landmark(string name, Built b) => Landmarks.Add((name, b.At + Quaternion.Euler(0f, 90f * b.Turn, 0f) * new Vector3(3.6f, 0f, b.Made.Door.z)));

        /// <summary>Who does the work that came to the town later. Always the same people, as long as they live.</summary>
        void Appoint(List<Person> all)
        {
            if (Work == null) return;
            void Name(Job job, int want)
            {
                foreach (Person p in all) if (p.Job == job && !p.Gone) want--;
                foreach (Person p in all)
                {
                    if (want <= 0) return;
                    if (p.Job != Job.Citizen || p.Gone || p.Raider) continue;
                    p.Job = job;
                    want--;
                }
            }
            if (Work.HasDepot) Name(Job.Carter, Town.Kind == 4 ? 3 : 2);
            if (HasHall) { Name(Job.Steward, 1); Name(Job.Clerk, Town.Kind == 4 ? 2 : 1); }
        }

        void Read()
        {
            foreach (var (name, at) in Landmarks) if ((at - Wick).sqrMagnitude < 4.2f * 4.2f) Show(name, at + Vector3.up * 2.9f, 0.6f);
        }

        /// <summary>Everybody close to Wick.</summary>
        public List<Person> Close2 => near;

        public TownLife(Town town, string name, TownLook colours, List<Built> built, BlockWorld blocks, Transform parent, Material near, Material simple, Material walls)
        {
            Town = town;
            Name = name;
            look = colours;
            world = blocks;
            fine = near;
            plain = simple;
            root = parent;
            luck = new System.Random((int)(town.Seed & 0x7fffffff) ^ 5519);
            Bandits = town.Is == TownKind.Camp && town.Seed % 3 != 0; // two camps of three
            Ways = new TownWays(town, blocks);
            things = built;
            Square = new Vector3(town.Middle.x, town.Level, town.Middle.y);
            if (town.Kind > 1) Law = new TownLaw(this, blocks);
            if (town.Kind > 1) Work = new TownWork(this, colours, parent, walls, new System.Random((int)(town.Seed & 0x7fffffff) ^ 6101)); // its own luck: who lives here must never depend on the work
        }

        public void Dispose()
        {
            Active.Remove(this);
            Words.RemoveAll(w => w.Who != null && w.Who.Life == this);
            if (Wedding.a != null) { Marry(Wedding.a, Wedding.b, All); Wedding = default; }
            Work?.Dispose(); // first, while it is known who carries what
            foreach (Person p in All) p.End();
            All.Clear();
            coming.Clear();
            Ways.Dispose();
        }

        // ---------------------------------------------------------------- the places

        void Furnish(Built b)
        {
            Quaternion q = Quaternion.Euler(0f, 90f * b.Turn, 0f);
            Vector3 P(float x, float z) => b.At + q * new Vector3(x, 0f, z);
            float Y(float yaw) => 90f * b.Turn + yaw; // 90 looks to the front, +x
            void Put(float x, float z, float yaw, string clip, float rate, Job? job, bool tool = false, What use = What.Work, float rise = 0f)
            {
                Vector3 at = P(x, z);
                if (use != What.Sit && use != What.Tavern && !Ways.Open(at) && !Ways.Open(P(x * 1.6f, z * 1.6f))) return;
                spots.Add(new Spot { At = at, Yaw = Y(yaw), Clip = clip, Rate = rate, For = job, Tool = tool, Use = use, Rise = rise, Stall = b.Design.StartsWith("stall") ? Work?.Stalls.Find(s => s.At == b.At) : null });
            }
            switch (b.Design.Split(' ')[0])
            {
                case "house":
                    float z = b.Made.Door.z, side = z > 0f ? -1f : 1f, back = b.Made.Base.max.z - 1.1f;
                    Homes.Add(new House { Out = P(4.2f, z), In = P(1.2f, z), InYaw = Y(-90f), Bed = P(-1.9f, -back + 0.4f), BedYaw = Y(180f), Aside = q * new Vector3(1.2f, 0f, 0f), Along = q * new Vector3(0f, 0f, 2.1f), BedRise = 0.30f, FloorRise = 0f });
                    break;
                case "tent":
                    Homes.Add(new House { Out = P(3.2f, 0f), In = P(2.2f, 0f), InYaw = Y(90f), Bed = P(-0.2f, 0.1f), BedYaw = Y(90f), Aside = q * new Vector3(0f, 0f, 0.6f), BedRise = 0.22f });
                    break;
                case "stall":
                    Put(-1.2f, 0f, 90f, "Idle", 1f, Job.Merchant);
                    Put(1.5f, 0f, -90f, "Interact", 0.7f, null, false, What.Shop);
                    break;
                case "jail": if (Law != null) Law.Cell = b.At; break;
                case "seat": foreach (float at in new[] { -0.45f, 0.45f }) Put(0f, at, 90f, "Sit_Chair_Idle", 1f, null, false, What.Sit, 0.13f); break;
                case "playground": Playgrounds.Add(b.At); break;
                case "hall": Landmark("City hall", b); Hall = P(1.2f, b.Made.Door.z); Desk = P(1.0f, b.Made.Door.z < -4f ? 2f : -2f); HasHall = true; break;
                case "barracks": Landmark("Barracks", b); Barracks = P(5.0f, 0f); yardYaw = Y(90f); yardSide = q * Vector3.forward; break;
                case "inn": Landmark("Inn", b); Inn = P(1.4f, b.Made.Door.z); foreach (float at in new[] { -1f, 1f }) { Put(0.2f, b.Made.Door.z + at, 90f, "Idle", 1f, null, false, What.Tavern); Put(-1.6f, b.Made.Door.z + at, 90f, "Sit_Floor_Idle", 1f, null, false, What.Tavern); } break;
                case "chapel": Landmark("Chapel", b); for (int i = 0; i < 4; i++) Put(i % 2 * 1.4f - 1.6f, -1f + i / 2 * 2f, 270f, "Sit_Floor_Idle", 1f, null, false, What.Sit); break;
                case "fountain": case "great":
                    Square = b.At;
                    float half = b.Design[0] == 'g' ? 3.5f : 2.5f;
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * 45f + 22.5f;
                        Vector3 d = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                        if (i % 2 == 0) Put(d.x * (half + 0.75f), d.z * (half + 0.75f), a, "Sit_Floor_Idle", 1f, null, false, What.Sit);
                        else Put(d.x * (half + 0.8f), d.z * (half + 0.8f), a + 180f, "Idle", 1f, null, false, What.Sit);
                    }
                    break;
                case "gate": foreach (float s in new[] { -2.7f, 2.7f }) Put(2.7f, s, 90f, "2H_Melee_Idle", 0.7f, Job.Guard, true); break;
                case "keep":
                    foreach (float s in new[] { -2.6f, 2.6f }) Put(7.2f, s, 90f, "2H_Melee_Idle", 0.7f, Job.Guard, true);
                    Put(8.6f, -0.8f, 90f, "Idle", 0.8f, Job.King);
                    Put(8.6f, 0.9f, 90f, "Idle", 0.8f, Job.Queen);
                    break;
                case "fire":
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 d = Quaternion.Euler(0f, 50f + 120f * i, 0f) * Vector3.right;
                        for (int k = -1; k <= 1; k += 2)
                        {
                            Vector3 at = d * 2.72f + Quaternion.Euler(0f, 90f, 0f) * d * (0.55f * k);
                            Put(at.x, at.z, Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg, "Sit_Chair_Idle", 1f, null, false, What.Sit, 0.22f);
                        }
                        Vector3 e = Quaternion.Euler(0f, 60f, 0f) * d * 3.1f;
                        Put(e.x, e.z, Mathf.Atan2(-e.x, -e.z) * Mathf.Rad2Deg, "Sit_Floor_Idle", 1f, null, false, What.Sit);
                    }
                    break;
                case "tables":
                    // Two long tables with benches: lunch, and the tavern in the evening.
                    foreach (float table in new[] { -1.75f, 1.75f })
                        foreach (float side2 in new[] { -1f, 1f })
                            foreach (float seat in new[] { -0.55f, 0.55f }) Put(side2 * 1.05f, table + seat, side2 > 0f ? -90f : 90f, "Sit_Chair_Idle", 1f, null, false, What.Tavern, 0.13f);
                    break;
                case "school":
                    // The elder stands before the board, the children sit round in two rows and look at it.
                    Put(1.3f, 0f, 90f, "Interact", 0.55f, Job.Elder, false, What.Learn);
                    for (int i = 0; i < 13; i++)
                    {
                        float a = i < 5 ? Mathf.Lerp(-52f, 52f, i / 4f) : Mathf.Lerp(-55f, 55f, (i - 5) / 7f), far = i < 5 ? 2.7f : 3.9f;
                        Put(1.3f + Mathf.Cos(a * Mathf.Deg2Rad) * far, Mathf.Sin(a * Mathf.Deg2Rad) * far, -90f - a, "Sit_Floor_Idle", 1f, Job.Child, false, What.Learn);
                    }
                    break;
            }
        }

        // ---------------------------------------------------------------- the people

        static Color C(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        static readonly Color[] Skins = { C(0xf7c9a4), C(0xeab58a), C(0xd99c6c), C(0xb97a50), C(0x96603c), C(0x6f452c), C(0xf3bfa6), C(0xc88c5e) };
        static readonly Color[] Hairs = { C(0x3a2a26), C(0x5c3b28), C(0x8a5632), C(0xb87a3e), C(0xdcb060), C(0x24222a), C(0xb0502e), C(0x8c8a90), C(0x4a3440), C(0xe6d2a0) };
        static readonly Color[] Cloths = { C(0x4f8f86), C(0x6b7fb8), C(0xb8604e), C(0xc89a4a), C(0x7c6a9e), C(0x6f9a5a), C(0xa86a80), C(0xd8c8a8), C(0x5a6a8c), C(0x96704e), C(0xc27a48), C(0x50808c) };
        static readonly Color[] Legs = { C(0x5a4a44), C(0x6e5a48), C(0x4a4c62), C(0x7a6248), C(0x3e4650) };

        /// <summary>Houses that were built by the people themselves are homes too.</summary>
        void MoveIn()
        {
            Work.Open(Homes.Count);
            old = Homes.Count;
            foreach (Plot p in Work.Plots)
                if (p.Is == Plot.Sort.Site && p.Step >= TownWork.Parts)
                    Homes.Add(new House { Out = p.P(4.2f, -1.5f), In = p.P(1.2f, -1.5f), InYaw = 90f * p.Turn - 90f, Bed = p.P(-1.9f, -1.3f), BedYaw = 90f * p.Turn + 180f, Aside = p.Facing * new Vector3(1.2f, 0f, 0f), Along = p.Facing * new Vector3(0f, 0f, 2.1f), BedRise = 0.2f, FloorRise = 0.06f });
        }

        int old, guards;

        void Settle()
        {
            if (Work == null) old = Homes.Count;
            int most = Town.Is switch { TownKind.Camp => 0, TownKind.Village => 34, TownKind.Town => 68, _ => 128 };
            var jobs = new Queue<Job>();
            int Of(Job j) => spots.FindAll(s => s.For == j).Count;
            if (Town.Is == TownKind.Camp)
            {
                jobs.Enqueue(Bandits ? Job.Chief : Job.Traveller);
                for (int i = 5 + luck.Next(5); i > 0; i--) jobs.Enqueue(Bandits ? Job.Bandit : Job.Traveller);
                most = jobs.Count;
            }
            else
            {
                if (Town.Is == TownKind.City) { jobs.Enqueue(Job.King); jobs.Enqueue(Job.Queen); }
                for (int i = Town.Is == TownKind.City ? 20 : Town.Is == TownKind.Town ? 6 : 2; i > 0; i--) jobs.Enqueue(Job.Guard);
                for (int i = Of(Job.Merchant); i > 0; i--) jobs.Enqueue(Job.Merchant);
                // The trades come one after the other, so that a village has a little of each.
                int size = Town.Kind - 1;
                int anvils = Work.Plots.FindAll(p => p.Is == Plot.Sort.Anvil).Count, beds = Work.Plots.FindAll(p => p.Is == Plot.Sort.Bed).Count;
                for (int i = 0; i < size + 1; i++)
                {
                    jobs.Enqueue(Job.Woodcutter);
                    jobs.Enqueue(Job.Cook);
                    if (i < Mathf.Max(2, beds)) jobs.Enqueue(Job.Farmer);
                    if (i < size) { jobs.Enqueue(Job.Miner); jobs.Enqueue(Job.Hunter); }
                    jobs.Enqueue(Job.Builder);
                    if (i < Mathf.Min(anvils, size)) jobs.Enqueue(Job.Smith);
                }
                jobs.Enqueue(Job.Elder);
                jobs.Enqueue(Job.Elder);
                for (int i = Mathf.Min(beds, 5); i > 0; i--) jobs.Enqueue(Job.Farmer);
            }
            // Families: one or two grown people in a house, often with a child or two.
            var order = new List<int>();
            for (int i = 0; i < old; i++) order.Add(i);
            for (int i = order.Count - 1; i > 0; i--) { int k = luck.Next(i + 1); (order[i], order[k]) = (order[k], order[i]); }
            bool camp = Town.Is == TownKind.Camp;
            for (int h = 0; coming.Count < most && h < (camp ? 40 : old); h++) Family(order[h % order.Count]);
            // Families that moved into the houses the town has built. They come last, so nobody else changes.
            most += 8;
            for (int h = old; h < Homes.Count; h++) Family(h);

            void Family(int home)
            {
                string family = TownTalk.FamilyName(luck);
                int grown = camp || home >= old ? 2 : 1 + luck.Next(2), small = camp || grown < 2 ? 0 : luck.Next(10) < 6 ? 1 + luck.Next(2) : 0;
                int firstOf = coming.Count;
                for (int i = 0; i < grown + small && coming.Count < most; i++)
                {
                    if (camp && jobs.Count == 0) break;
                    Job job = i >= grown ? Job.Child : jobs.Count > 0 ? jobs.Dequeue() : Job.Citizen;
                    Person p = Born(job, home, family, i);
                    p.Index = coming.Count;
                    coming.Add(p);
                }
                if (camp) return;
                for (int i = firstOf; i < coming.Count; i++)
                    for (int k = firstOf; k < coming.Count; k++) if (i != k) coming[i].Family.Add(coming[k]);
                if (grown == 2 && coming.Count >= firstOf + 2) { coming[firstOf].Partner = coming[firstOf + 1]; coming[firstOf + 1].Partner = coming[firstOf]; }
            }
        }

        Person Born(Job job, int home, string family, int bed)
        {
            var p = new Person { Job = job, Home = home, FamilyName = family };
            string first = TownTalk.FirstName(luck);
            p.Name = job == Job.Bandit || job == Job.Chief ? TownTalk.BanditName(luck) : job == Job.King || job == Job.Queen ? first + " of " + Name : first + " " + family;
            Color T(Color c, float by) { c = Color.Lerp(c, Color.white * c.grayscale, 0.1f) * (1f + ((float)luck.NextDouble() - 0.5f) * by); return c; }
            Color[] tones = { Color.white, Skins[luck.Next(Skins.Length)], Hairs[luck.Next(Hairs.Length)], T(Cloths[luck.Next(Cloths.Length)], 0.25f), T(Cloths[luck.Next(Cloths.Length)], 0.25f), T(Cloths[luck.Next(Cloths.Length)], 0.2f), Legs[luck.Next(Legs.Length)] };

            string[] trunks = { "Rogue", "Mage", "Barbarian" }, heads = { "Rogue Head", "Mage Head", "Knight Head", "Barbarian Head" };
            string trunk = trunks[luck.Next(trunks.Length)], head = heads[luck.Next(heads.Length)], hat = "", cape = "", tool = "", second = "";
            p.Size = 0.94f + (float)luck.NextDouble() * 0.12f;
            p.Wide = new Vector2(0.94f + (float)luck.NextDouble() * 0.16f, 1f);
            p.Pace = 1.3f + (float)luck.NextDouble() * 0.45f;
            p.WakeUp = 5.6f + (float)luck.NextDouble() * 1.8f;
            p.ToBed = 20.6f + (float)luck.NextDouble() * 2.4f;
            switch (job)
            {
                case Job.Child:
                    trunk = luck.Next(2) == 0 ? "Rogue" : "Mage";
                    if (head == "Barbarian Head") head = "Rogue Head"; // no beards yet
                    p.Size = 0.56f + (float)luck.NextDouble() * 0.16f;
                    p.HeadSize = 1.22f;
                    p.Pace = 1.9f;
                    p.ToBed = 19.6f + (float)luck.NextDouble();
                    break;
                case Job.Farmer: tool = "Shovel"; if (luck.Next(3) == 0) { hat = "Mage Hat"; head = "Mage Head"; } break;
                case Job.Smith: trunk = "Barbarian"; tool = "Hammer"; p.Wide.x *= 1.1f; break;
                case Job.Woodcutter: trunk = "Barbarian"; tool = "Axe"; break;
                case Job.Miner: trunk = "Barbarian"; tool = "Pickaxe"; tones[6] = Legs[4]; break;
                case Job.Builder: tool = "Hammer"; break;
                case Job.Cook: trunk = "Mage"; tones[3] = C(0xe8e2d4); tones[4] = C(0xd8d0c0); break;
                case Job.Hunter: trunk = "Rogue"; tool = "2H_Crossbow"; cape = "Rogue Cape"; tones[3] = C(0x5a7048); tones[5] = C(0x4c5e3c); if (luck.Next(2) == 0) head = "Rogue Head_Hooded"; break;
                case Job.Merchant: if (luck.Next(2) == 0) cape = "Rogue Cape"; break;
                case Job.Elder: tones[2] = Color.Lerp(tones[2], C(0xdcdce4), 0.85f); p.Pace = 0.95f; p.Size *= 0.95f; tool = "2H_Staff"; break;
                case Job.Guard:
                    trunk = "Knight"; head = "Knight Head"; hat = "Knight Helmet"; tool = "1H_Sword"; second = "Rectangle_Shield"; cape = "Knight Cape";
                    tones[5] = look.RoofA; // the colour of the town
                    if (bed % 2 == 0) luck.Next(3); // kept, so that nobody gets another name
                    p.NightShift = guards++ % 2 == 1; // half of them by day, half of them by night
                    p.Size = 1.02f;
                    break;
                case Job.King: case Job.Queen:
                    trunk = job == Job.King ? "Knight" : "Mage"; head = job == Job.King ? "Barbarian Head" : "Mage Head"; hat = "Crown"; cape = "Knight Cape";
                    tones[5] = job == Job.King ? C(0xb3243c) : C(0x6a3a9c);
                    tones[3] = C(0x7a3a8c); tones[4] = C(0xe0b050);
                    p.Size = 1.05f; p.Pace = 1.15f;
                    break;
                case Job.Bandit: case Job.Chief:
                    trunk = luck.Next(2) == 0 ? "Rogue" : "Barbarian"; head = luck.Next(5) < 3 ? "Rogue Head_Hooded" : "Barbarian Head";
                    tones[3] = T(C(0x5a4a48), 0.3f); tones[4] = T(C(0x46505a), 0.3f); tones[6] = Legs[luck.Next(2)];
                    tool = luck.Next(3) switch { 0 => "1H_Axe", 1 => "Knife", _ => "2H_Crossbow" };
                    if (job == Job.Chief) { trunk = "Barbarian"; head = "Barbarian Head"; hat = "Barbarian Hat"; cape = "Barbarian Cape"; tool = "1H_Axe"; second = "Barbarian Round_Shield"; tones[5] = C(0x8c2c34); p.Size = 1.12f; p.Wide.x = 1.12f; }
                    p.ToBed = 23.5f + (float)luck.NextDouble() * 2f; p.WakeUp = 7f + (float)luck.NextDouble() * 2f;
                    break;
                case Job.Traveller: cape = "Rogue Cape"; if (luck.Next(2) == 0) head = "Rogue Head_Hooded"; break;
                default: if (luck.Next(4) == 0) cape = "Mage Cape"; if (luck.Next(9) == 0 && head == "Mage Head") hat = "Mage Hat"; break;
            }
            p.Bare = string.Join("/", trunk, head, hat, cape);
            if (job == Job.Guard) p.Bare = string.Join("/", trunk, head, "", ""); // for the bed
            p.Tooled = tool == "" ? p.Bare : string.Join("/", trunk, head, hat, cape, tool, second);
            for (int i = 0; i < tones.Length; i++) p.Colours[i] = tones[i];
            beds[p] = bed;
            return p;
        }

        /// <summary>Clothes for those who live on the road.</summary>
        public static void Dress(string kind, System.Random chance, Walker w)
        {
            Color[] tones = { Color.white, Skins[chance.Next(Skins.Length)], Hairs[chance.Next(Hairs.Length)], Cloths[chance.Next(Cloths.Length)], Cloths[chance.Next(Cloths.Length)], Cloths[chance.Next(Cloths.Length)], Legs[chance.Next(Legs.Length)] };
            switch (kind)
            {
                case "trader": w.Name = TownTalk.FirstName(chance) + " " + TownTalk.FamilyName(chance); w.Bare = w.Tooled = "Mage/Barbarian Head//Rogue Cape"; w.Health = w.MostHealth = 40f; break;
                case "guard": w.Name = "Guard"; w.Bare = "Knight/Knight Head/Knight Helmet/Knight Cape/1H_Sword/Rectangle_Shield"; w.Tooled = w.Bare; w.Health = w.MostHealth = 100f; break;
                default:
                    w.Name = TownTalk.BanditName(chance);
                    tones[3] = C(0x5a4a48); tones[4] = C(0x46505a); tones[6] = Legs[0];
                    w.Bare = chance.Next(2) == 0 ? "Rogue/Rogue Head_Hooded" : "Barbarian/Barbarian Head";
                    w.Tooled = w.Bare + "///" + (chance.Next(2) == 0 ? "1H_Axe" : "Knife");
                    w.Health = w.MostHealth = 48f;
                    break;
            }
            for (int i = 0; i < tones.Length; i++) w.Colours[i] = tones[i];
        }

        /// <summary>Two of three guards have a fixed post, one by day and one by night at each. The others patrol.</summary>
        void GivePosts(List<Person> all)
        {
            var places = new List<Spot>();
            foreach (Spot s in spots) if (s.For == Job.Guard) places.Add(s);
            // The posts that are furthest from each other come first, so that every gate has somebody.
            var order = new List<Spot>();
            while (places.Count > 0)
            {
                Spot best = places[0];
                float most = -1f;
                foreach (Spot s in places)
                {
                    float near = float.MaxValue;
                    foreach (Spot o in order) near = Mathf.Min(near, (o.At - s.At).sqrMagnitude);
                    if (near > most) { most = near; best = s; }
                }
                order.Add(best);
                places.Remove(best);
            }
            foreach (bool night in new[] { false, true })
            {
                int n = 0, given = 0;
                foreach (Person p in all)
                {
                    if (p.Job != Job.Guard || p.Gone || p.NightShift != night) continue;
                    p.Post = n++ % 3 == 2 || given >= order.Count ? null : order[given++];
                }
            }
        }

        public int BedOf(Person p) => beds.TryGetValue(p, out int b) ? b : 0;

        /// <summary>A free place of a kind, not always the nearest.</summary>
        /// <summary>A place nobody uses, rather one close by, with a little luck.</summary>
        public Spot Free(Predicate<Spot> fits, System.Random chance, Vector3 near)
        {
            Spot found = null;
            float least = float.MaxValue;
            foreach (Spot s in spots)
            {
                if (s.By != null || !fits(s)) continue;
                float far = ((s.At - near).magnitude + 8f) * (0.4f + (float)chance.NextDouble());
                if (far < least) { least = far; found = s; }
            }
            return found;
        }

        public Person Close(Person who, float far, Predicate<Person> fits)
        {
            Person best = null;
            float least = far * far;
            foreach (Person p in All)
            {
                if (p == who) continue;
                float d = (p.Place - who.Place).sqrMagnitude;
                if (d < least && fits(p)) { least = d; best = p; }
            }
            return best;
        }

        /// <summary>Who is liked most among those close by.</summary>
        public Person Dearest(Person who, float far, Func<Person, float> likes, Predicate<Person> fits)
        {
            Person best = null;
            float most = 0f;
            foreach (Person p in All)
            {
                float d = (p.Place - who.Place).magnitude;
                if (d > far || p == who) continue;
                float worth = 0.25f + likes(p) - d / far * 0.5f;
                if (worth > most && fits(p)) { most = worth; best = p; }
            }
            return best;
        }

        // ---------------------------------------------------------------- the ground

        public float FloorAt(Vector3 p) => Town.Level + (Ways.At(p) == TownWays.House ? 0.09f : 0f);

        public bool CanStand(Vector3 next, Vector3 from)
        {
            if (!Ways.Open(next) && Ways.Open(from)) return false;
            Vector3Int c = world.CellAt(new Vector3(next.x, Town.Level + 0.5f, next.z));
            if (!world.KnownAt(next)) return true;
            return !world.SolidAt(c) && !world.SolidAt(c + Vector3Int.up) && world.SolidAt(c + Vector3Int.down) || !Ways.Open(from);
        }

        // ---------------------------------------------------------------- every frame

        public void Step(float dt, WickController wick, WickCombat combat)
        {
            if (day == null) day = UnityEngine.Object.FindAnyObjectByType<DayNight>();
            float was = Hour;
            Hour = day != null ? day.Hour : 12f;
            float went = Mathf.Repeat(Hour - was, 24f);
            if (dt > 0f && went < 1f) Pace = Mathf.Lerp(Pace, Mathf.Min(went / dt, 0.4f), 0.1f);
            Wick = wick.transform.position;
            Body = wick;
            Law?.Step(dt, wick);
            if (combat != null && combat.Fighting) armedUntil = Time.time + 1.5f;
            WickArmed = Time.time < armedUntil;
            if (Time.time >= nextDanger) { nextDanger = Time.time + 0.4f; Danger = LookOut(); Watch(); }

            // One step after the other: the map, the places, the people.
            if (things != null)
            {
                if (!Ways.Ready) { Ways.Draw(); return; }
                for (int i = 0; i < 40 && furnished < things.Count; i++) { Work?.Furnish(things[furnished]); Furnish(things[furnished++]); }
                if (furnished < things.Count) return;
                things = null;
                if (Work != null) MoveIn();
                if (Homes.Count > 0) Settle();
                if (Work != null) Remember();
                Active.Add(this);
                return;
            }
            if (coming.Count > 0)
            {
                Person p = coming[coming.Count - 1];
                coming.RemoveAt(coming.Count - 1);
                p.Begin(this, (int)((Town.Seed + (uint)p.Index * 7919u) & 0x7fffffff), root, fine);
                p.Wakeful(Hour);
                if (Work != null) p.Coins = Work.CoinsOf(p);
                p.Place = Homes[p.Home].In;
                All.Add(p);
                p.Choose(true);
                p.Place.y = FloorAt(p.Place);
            }
            Ways.Step();
            Work?.Step(dt);

            near.Clear();
            turn++;
            for (int i = 0; i < All.Count; i++)
            {
                Person p = All[i];
                float far = Vector3.Distance(p.Place, Wick);
                int every = far < 40f ? 1 : far < SeenTo ? 3 : 10;
                if ((turn + i) % every != 0) continue;
                p.Step(dt * every, far);
                p.Draw(far, fine, plain);
                if (far < 26f) near.Add(p);
            }
            for (int i = All.Count - 1; i >= 0; i--) if (All[i].Gone) { All[i].End(); All.RemoveAt(i); }
            Dangers();
            Read();
            Gates();
            Signs();
            Bites();
            Chronicle();
            // Nobody stands inside somebody else.
            for (int i = 0; i < near.Count; i++)
            for (int k = i + 1; k < near.Count; k++)
            {
                Vector3 d = near[i].Place - near[k].Place;
                d.y = 0f;
                float far = d.sqrMagnitude;
                if (far > 0.36f || far < 1e-5f) continue;
                far = Mathf.Sqrt(far);
                Vector3 push = d / far * ((0.6f - far) * Mathf.Min(1f, 6f * dt));
                near[i].Shove(push * 0.5f);
                near[k].Shove(push * -0.5f);
            }
        }

        /// <summary>A beast near the town that people should fear.</summary>
        Vector3? LookOut()
        {
            if (Creatures.Around == null) return null;
            float least = 90f * 90f;
            Vector3? found = null;
            Beast = null;
            foreach (Creature c in Creatures.Around.Everyone)
            {
                if (c == null || c.Dead || c.Soul.Tame || c.Kind.Bite < 1.5f || c.Kind.Flies && c.Kind.Wings != Wings.Dragon && !c.Kind.Sand || c.Kind.Hunts.Length == 0 && c.Kind.Wings != Wings.Dragon && !c.Kind.Burrows) continue;
                if (c.Kind.Sand && !c.Surfaced || c.Centre.y > Town.Level + 14f || Town.Outside(new Unity.Mathematics.float2(c.Centre.x, c.Centre.z)) > 12f) continue;
                float d = (c.Centre - Wick).sqrMagnitude;
                if (d < least) { least = d; found = c.Centre; Beast = c; }
            }
            return found;
        }

        // ---------------------------------------------------------------- words, seen by GameHud

        public class Said
        {
            public Person Who; // null for a sign
            public string Text;
            public float From, Until;
            public Vector3 Place;
            public Vector3 Head => Who != null ? Who.Place + Vector3.up * (1.95f * Who.Size + Who.Rise) : Place;
        }

        /// <summary>Words that hang in one place, such as on a signpost.</summary>
        public static void Show(string text, Vector3 place, float seconds)
        {
            Said w = Words.Find(x => x.Who == null && x.Place == place);
            if (w == null) Words.Add(w = new Said { Text = text, Place = place, From = Time.time });
            w.Until = Time.time + seconds;
        }
        public static void Quiet(Vector3 place) => Words.RemoveAll(x => x.Who == null && x.Place == place);
        public static readonly List<Said> Words = new List<Said>();

        public void Say(Person who, string text, float seconds)
        {
            if ((who.Place - Wick).sqrMagnitude > 16f * 16f) return;
            Words.RemoveAll(w => w.Who == who);
            Words.Add(new Said { Who = who, Text = text, From = Time.time, Until = Time.time + seconds });
        }

        // ---------------------------------------------------------------- Wick

        /// <summary>Who is looked at.</summary>
        public static Person Aimed(Vector3 from, Vector3 direction, float far)
        {
            Person best = null;
            foreach (TownLife life in Active)
                foreach (Person p in life.All)
                {
                    Vector3 to = p.Place + Vector3.up * (0.95f * p.Size + p.Rise) - from;
                    float along = Vector3.Dot(to, direction);
                    if (along < 0.2f || along > far || Vector3.Distance(p.Place, life.Wick) > 4.2f) continue;
                    if ((to - direction * along).sqrMagnitude > 0.42f * p.Size) continue;
                    far = along;
                    best = p;
                }
            return best;
        }

        /// <summary>A blow of Wick: the nearest ones it reaches are hit once, but never more than a few. A group stays dangerous.</summary>
        public static bool Strike(Vector3 chest, Vector3 facing, float reach, float angle, int most, HashSet<Person> already, Func<Vector3, bool> open)
        {
            bool any = false;
            while (already.Count < most)
            {
                Person next = null;
                float least = reach * reach;
                foreach (TownLife life in Active)
                    foreach (Person p in life.All)
                    {
                        Vector3 to = p.Place + Vector3.up * 0.9f - chest;
                        float far = to.sqrMagnitude;
                        // A beaten bandit on the ground does not catch the blow meant for the one behind.
                        if (far > least || already.Contains(p) || p.Gone || p.Now == Person.State.Down && p.Hostile) continue;
                        if (Vector3.Angle(facing, new Vector3(to.x, 0f, to.z)) > angle || !open(p.Place + Vector3.up)) continue;
                        least = far;
                        next = p;
                    }
                if (next == null) break;
                already.Add(next);
                next.Struck(chest);
                any = true;
            }
            return any;
        }

        /// <summary>People are solid. Zero when nobody is near, so walking stays as it is.</summary>
        public static Vector3 KeepOut(Vector3 feet, Vector3 step, float radius, float dt)
        {
            Vector3 fix = Vector3.zero;
            foreach (TownLife life in Active)
                foreach (Person p in life.near)
                {
                    Vector3 gap = feet + step + fix - p.Place;
                    if (gap.y > 1.5f * p.Size || gap.y < -1.6f) continue;
                    gap.y = 0f;
                    float room = radius + 0.26f, away = gap.magnitude;
                    if (away >= room) continue;
                    Vector3 aside = away > 0.01f ? gap / away : Vector3.forward;
                    float deep = room - away;
                    if (!p.Steady) { p.Shove(aside * (-0.7f * deep)); deep *= 0.3f; }
                    fix += aside * deep;
                }
            return fix == Vector3.zero ? fix : Vector3.ClampMagnitude(fix, new Vector2(step.x, step.z).magnitude + 5f * dt);
        }

        public string Count()
        {
            var how = new Dictionary<Person.State, int>();
            foreach (Person p in All) how[p.Now] = how.TryGetValue(p.Now, out int n) ? n + 1 : 1;
            var words = new List<string>();
            foreach (var h in how) words.Add($"{h.Key} {h.Value}");
            return $"{Name}: {All.Count} people, {Homes.Count} homes, {spots.Count} places ({string.Join(", ", words)})";
        }
    }
}
