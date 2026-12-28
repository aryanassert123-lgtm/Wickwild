using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>What a town has in its store.</summary>
    public enum Good : byte { None, Wood, Planks, Stone, Crops, Meat, Meals, Tools, Ore, Herbs }

    /// <summary>Kinds of work. Each one needs something, takes place somewhere, and leaves something behind.</summary>
    public enum Task : byte { Fell, Haul, Saw, Mine, Plant, Water, Harvest, Cook, Build, Forge, Hunt, Fetch, Help, Stock, Rule, Patrol, Defend, Return, Arrest, Steal, Brawl, Loot, Rescue, Cart, Gather, Drill }

    /// <summary>Something in a town that work changes: a tree, a rock, a field, a building site, goods on the ground.</summary>
    public class Plot
    {
        public enum Sort : byte { Tree, Rock, Bed, Site, Drop, Trestle, Anvil, Kitchen, Stall, Herb }
        public Sort Is;
        public Vector3 At;
        public int Turn;
        public float Grown;      // tree, rock and field: 0 gone, 1 ready
        public float Wet;        // field: hours until it is dry
        public int Step;         // field: rows done; site: parts that stand
        public int Hits;         // blows so far
        public bool Down;        // a tree that lies on the ground
        public Good Good;        // on the ground
        public int Amount;
        public readonly Person[] By = new Person[3]; // who works here
        public float Held;       // goods somebody put down and will come back for, until then
        public Person Seller;
        public Trade Trade;
        public readonly int[] Stock = new int[4]; // of a shop, for each of its wares
        public int Shelf { get { int n = 0; foreach (int i in Stock) n += i; return n; } }
        /// <summary>Somebody stands behind the counter, and there is something on it.</summary>
        public bool Selling => Shelf > 0 && Seller != null && Seller.Now == Person.State.Act && Seller.Doing == What.Work && (Seller.Place - P(-1.2f, 0f)).sqrMagnitude < 1f;
        public Transform Body, Extra;
        public readonly List<GameObject> Parts = new List<GameObject>();
        public float ShookAt = -9f, FellAt = -9f, FallYaw;
        public Quaternion Facing => Quaternion.Euler(0f, 90f * Turn, 0f);
        public Vector3 P(float x, float z) => At + Facing * new Vector3(x, 0f, z);
        public int Hands { get { int n = 0; foreach (Person p in By) if (p != null) n++; return n; } }
        public bool Open(Person who, int most)
        {
            int n = 0;
            foreach (Person p in By) if (p == who) return true; else if (p != null) n++;
            return n < most;
        }
        public int Take(Person who)
        {
            for (int i = 0; i < By.Length; i++) if (By[i] == who) return i;
            for (int i = 0; i < By.Length; i++) if (By[i] == null) { By[i] = who; return i; }
            return 0;
        }
        public void Leave(Person who) { for (int i = 0; i < By.Length; i++) if (By[i] == who) By[i] = null; }
    }

    /// <summary>One piece of work somebody has taken on, and how far they are.</summary>
    public class Chore
    {
        public Task Do;
        public Plot On;
        public int Phase, Slot, Tries;
        public Good Needs;       // what a builder brings
        public Creature Prey;
        public Person Suspect;
        public string Why;       // in their own words
        public bool Gear;        // getting the right tool first
        public Plot Left;        // what was put down when something came up
        public Call Call;
    }

    /// <summary>Somebody needs a second pair of hands.</summary>
    public class Call { public Plot On; public Person Who, Helper; public int Slot; public float Until; public bool There, Over; }

    /// <summary>
    /// The work of a town. It knows what is in the store, what is missing, and which trees, rocks, fields and building sites
    /// there are. People ask it what needs to be done. Everything they do changes these numbers, and the numbers are saved.
    /// </summary>
    public partial class TownWork : IDisposable
    {
        public const int Goods = 10, Basic = 8, Parts = 16, Pot = 24; // meals from one pot
        const float SeenTo = 95f, Counter = 0.92f;

        public readonly float[] Have = new float[Goods], Want = new float[Goods];
        public readonly List<Plot> Plots = new List<Plot>();
        public readonly List<Plot> Drops = new List<Plot>();
        public readonly List<Plot> Stalls = new List<Plot>();
        public readonly List<Plot> Wild = new List<Plot>(); // herbs outside
        public readonly List<Call> Calls = new List<Call>();
        /// <summary>What the king or the queen has asked for. It comes first for some hours.</summary>
        public Good Decree { get; private set; }
        float decreeUntil;
        public int Sold, Helped;
        public int[] Pantry;
        /// <summary>For tests and for talk: how much was made since the town woke up.</summary>
        public readonly float[] Made = new float[Goods];
        public int Felled, Built;

        readonly TownLife life;
        readonly TownLook look;
        readonly Material near;
        readonly Transform root;
        readonly System.Random luck;
        readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static readonly TownForge forge = new TownForge();
        readonly List<GameObject>[] piles = new List<GameObject>[Goods];
        readonly int[] shown = new int[Goods];
        Vector3 store, kitchen;
        Quaternion storeTurn = Quaternion.identity, kitchenTurn = Quaternion.identity;
        public bool HasStore { get; private set; }
        public bool HasKitchen { get; private set; }
        public Plot Kitchen { get; private set; }
        float nextLook, nextKeep;
        bool signed;

        // Where the piles stand in the store, and how big one piece of each is.
        static readonly Vector3[] Piles = { default, new Vector3(-2.1f, 0f, 1.3f), new Vector3(0f, 0f, 1.3f), new Vector3(2.1f, 0f, 1.3f), new Vector3(-2.1f, 0f, -1.3f), new Vector3(0f, 0f, -1.3f), new Vector3(0f, 0.7f, 2.2f), new Vector3(2.1f, 0f, -1.3f), new Vector3(4.1f, 0f, 1.3f), new Vector3(4.1f, 0f, -1.3f) };
        static readonly Vector3[] Pieces = { default, new Vector3(0.72f, 0.21f, 0.30f), new Vector3(0.58f, 0.135f, 0.92f), new Vector3(0.46f, 0.28f, 0.40f), new Vector3(0.44f, 0.42f, 0.44f), new Vector3(0.44f, 0.34f, 0.44f), new Vector3(0.30f, 0.2f, 0.26f), new Vector3(0.42f, 0.2f, 0.6f), new Vector3(0.46f, 0.28f, 0.40f), new Vector3(0.44f, 0.42f, 0.44f) };

        public TownWork(TownLife town, TownLook colours, Transform parent, Material fine, System.Random chance)
        {
            life = town;
            look = colours;
            near = fine;
            root = parent;
            luck = chance;
            float size = town.Town.Kind == 2 ? 1f : town.Town.Kind == 3 ? 1.7f : 2.6f;
            float[] base_ = { 0f, 16f, 12f, 12f, 24f, 6f, 44f, 14f, 14f, 10f };
            for (int i = 0; i < Goods; i++) Want[i] = Mathf.Round(base_[i] * size);
        }

        // ---------------------------------------------------------------- places

        public void Furnish(TownLife.Built b)
        {
            Plot Make(Plot.Sort s, Vector3 at) { var p = new Plot { Is = s, At = at, Turn = b.Turn }; Plots.Add(p); return p; }
            switch (b.Design.Split(' ')[0])
            {
                case "plot":
                    if (b.Design == "plot tree") Make(Plot.Sort.Tree, b.At).Grown = luck.NextDouble() < 0.75 ? 1f : (float)luck.NextDouble();
                    else Make(Plot.Sort.Rock, b.At).Grown = 0.6f + 0.4f * (float)luck.NextDouble();
                    break;
                case "field":
                    Plot bed = Make(Plot.Sort.Bed, b.At);
                    double d = luck.NextDouble();
                    bed.Step = d < 0.25 ? luck.Next(3) : 3;
                    bed.Grown = d < 0.25 ? 0f : d < 0.55 ? 1f : 0.15f + 0.7f * (float)luck.NextDouble();
                    bed.Wet = luck.Next(3) * 2f;
                    break;
                case "site": Make(Plot.Sort.Site, b.At).Step = 2 + luck.Next(6); break;
                case "wood": Make(Plot.Sort.Trestle, b.At); break;
                case "bench": Make(Plot.Sort.Anvil, b.At); break;
                case "stall": 
                    var shop = new Plot { Is = Plot.Sort.Stall, At = b.At, Turn = b.Turn, Trade = Shops.For(life.Town.Kind, Stalls.Count) };
                    for (int i = 0; i < WaresOf(shop).Length; i++) shop.Stock[i] = Mathf.Max(1, WaresOf(shop)[i].Most * (2 + luck.Next(5)) / 10);
                    Stalls.Add(shop);
                    break;
                case "depot": Depot = b.At; HasDepot = true; break;
                case "trough": Trough = b.At; break;
                case "herbs": Wild.Add(new Plot { Is = Plot.Sort.Herb, At = b.At, Turn = b.Turn, Grown = 0.5f + 0.5f * (float)luck.NextDouble() }); break;
                case "store": store = b.At; storeTurn = Quaternion.Euler(0f, 90f * b.Turn, 0f); HasStore = true; break;
                case "kitchen": Kitchen = Make(Plot.Sort.Kitchen, b.At); kitchen = b.At; kitchenTurn = Kitchen.Facing; HasKitchen = true; break;
            }
        }

        /// <summary>All places are known. What was saved comes back, and the time that went by is worked off.</summary>
        public void Open(int homes)
        {
            Pantry = new int[homes + 8];
            OpenPurses();
            for (int i = 0; i < Pantry.Length; i++) Pantry[i] = 2 + luck.Next(5);
            for (int i = 1; i < Goods; i++) Have[i] = Mathf.Round(Want[i] * (i == (int)Good.Tools ? 0.95f : 0.35f + 0.5f * (float)luck.NextDouble()));
            float[] kept = TownMemory.WorkOf(life.Town.Seed);
            if (kept != null && kept.Length >= 1 + Basic + Plots.Count * 4)
            {
                float days = Mathf.Clamp((float)(DayNight.Days - kept[0]), 0f, 12f);
                for (int i = 1; i < Basic; i++) Have[i] = kept[1 + i];
                for (int i = 0; i < Plots.Count; i++)
                {
                    Plot p = Plots[i];
                    int k = 1 + Basic + i * 4;
                    p.Grown = kept[k]; p.Wet = kept[k + 1]; p.Step = (int)kept[k + 2]; p.Hits = (int)kept[k + 3];
                }
                // Older saves end after the stalls. Since shops have their own wares, those come after a mark.
                int more = 1 + Basic + Plots.Count * 4 + Stalls.Count;
                if (kept.Length >= more + 1 + 2 + Goods + Stalls.Count * 4 && kept[more] == 77f)
                {
                    int k = more + 1;
                    Have[8] = kept[k++]; Have[9] = kept[k++];
                    for (int g = 0; g < Goods; g++) Outside[g] = kept[k++];
                    foreach (Plot s in Stalls) for (int i = 0; i < 4; i++) s.Stock[i] = (int)kept[k++];
                }
                if (days > 0.05f) Alone(days);
            }
            foreach (Plot p in Plots)
                if (p.Is == Plot.Sort.Site)
                {
                    // Nobody walks through a house. While it is built, all of it is closed.
                    for (int x = -3; x < 3; x++)
                    for (int z = -3; z < 3; z++)
                    {
                        bool wall = x == -3 || x == 2 || z == -3 || z == 2, door = x == 2 && (z == -2 || z == -1);
                        if (p.Step < Parts || wall && !door) life.Ways.Block(p.P(x + 0.5f, z + 0.5f));
                    }
                }
                else if (p.Is == Plot.Sort.Kitchen) foreach (float x in new[] { -0.5f, 0.5f }) life.Ways.Block(p.P(x, 2.2f));
        }

        /// <summary>What the town did while nobody was looking.</summary>
        void Alone(float days)
        {
            float part = 1f - Mathf.Exp(-1.1f * days);
            for (int i = 1; i < Goods; i++) Have[i] = Mathf.Round(Mathf.Lerp(Have[i], Want[i] * (0.55f + 0.35f * (float)luck.NextDouble()), part));
            foreach (Plot p in Plots)
                switch (p.Is)
                {
                    case Plot.Sort.Tree: p.Grown = Mathf.Min(1f, p.Grown + days / 1.6f); break;
                    case Plot.Sort.Rock: p.Grown = Mathf.Min(1f, p.Grown + days / 2f); break;
                    case Plot.Sort.Site: p.Step = Mathf.Min(Parts, p.Step + Mathf.FloorToInt(days * 5f)); break;
                    case Plot.Sort.Bed: if (days > 0.4f) { double d = luck.NextDouble(); p.Step = d < 0.2 ? 0 : 3; p.Grown = d < 0.2 ? 0f : (float)luck.NextDouble(); } break;
                }
        }

        public float[] Pack()
        {
            int more = 1 + Basic + Plots.Count * 4 + Stalls.Count;
            var kept = new float[more + 1 + 2 + Goods + Stalls.Count * 4];
            void Bring(Good g, float n) { if ((int)g < Basic) kept[1 + (int)g] += n; else kept[more + 1 + (int)g - Basic] += n; }
            for (int i = 0; i < Stalls.Count; i++) kept[1 + Basic + Plots.Count * 4 + i] = Stalls[i].Shelf;
            kept[more] = 77f;
            kept[more + 1] = Have[8];
            kept[more + 2] = Have[9];
            for (int g = 0; g < Goods; g++) kept[more + 3 + g] = Outside[g];
            for (int i = 0; i < Stalls.Count; i++) for (int j = 0; j < 4; j++) kept[more + 3 + Goods + i * 4 + j] = Stalls[i].Stock[j];
            kept[0] = (float)DayNight.Days;
            for (int i = 1; i < Basic; i++) kept[1 + i] = Have[i];
            foreach (Plot d in Drops) Bring(d.Good, d.Amount); // what lies around is brought in
            foreach (Person p in life.All)
            {
                if (p.Raider) continue;
                if (p.OnCart != null) foreach (var f in p.OnCart) Bring(f.Key, f.Value);
                if (p.Load != Good.None) Bring(p.Load, p.LoadOf); // and what is in somebody's arms
                if (p.Tool != "" && !p.OldTool) kept[1 + (int)Good.Tools]++;
            }
            for (int i = 0; i < Plots.Count; i++)
            {
                Plot p = Plots[i];
                int k = 1 + Basic + i * 4;
                kept[k] = p.Down ? 0f : p.Grown; kept[k + 1] = p.Wet; kept[k + 2] = p.Step; kept[k + 3] = p.Down ? 0 : p.Hits;
            }
            return kept;
        }

        public void Dispose()
        {
            if (Pantry != null) { TownMemory.KeepWork(life.Town.Seed, Pack()); TownMemory.KeepCoins(life.Town.Seed, PackCoins()); }
            foreach (Mesh m in meshes.Values) UnityEngine.Object.Destroy(m);
            foreach (GameObject o in made) if (o != null) UnityEngine.Object.Destroy(o);
            if (signed) TownLife.Quiet(store + Vector3.up * 2.4f);
        }
        readonly List<GameObject> made = new List<GameObject>();

        // ---------------------------------------------------------------- where people stand

        /// <summary>In front of a pile in the store.</summary>
        public Vector3 PileAt(Good g, int who, out float yaw, bool outside = false)
        {
            if (outside && HasDepot) { float a = (who % 8) * 45f; yaw = a + 180f; return Depot + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 2.1f; }
            if (g == Good.Meals) { yaw = kitchenTurn.eulerAngles.y + ((who & 1) == 0 ? -90f : 90f); return kitchen + kitchenTurn * new Vector3((who & 1) == 0 ? 1.2f : -1.2f, 0f, 2.2f); }
            Vector3 p = Piles[(int)g];
            bool front = p.z > 0f;
            yaw = storeTurn.eulerAngles.y + (front ? 180f : 0f);
            return store + storeTurn * new Vector3(p.x + ((who % 3) - 1) * 0.55f, 0f, p.z + (front ? 1.15f : -1.15f));
        }

        public Vector3 PileMiddle(Good g) => store + storeTurn * (Piles[(int)g] + Vector3.up * 0.35f);

        /// <summary>Beside the water of the town.</summary>
        public Vector3 WaterAt(Vector3 from, out float yaw)
        {
            if (Trough.HasValue && Far(from)) { Vector3 t = from - Trough.Value; t.y = 0f; t = t.sqrMagnitude < 0.1f ? Vector3.forward : t.normalized; yaw = Mathf.Atan2(-t.x, -t.z) * Mathf.Rad2Deg; return Trough.Value + t * 1.3f; }
            Vector3 d = from - life.Square;
            d.y = 0f;
            d = d.sqrMagnitude < 0.1f ? Vector3.forward : d.normalized;
            yaw = Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;
            return life.Square + d * ((life.Town.Kind > 2 ? 3.5f : 2.5f) + 0.6f);
        }

        // ---------------------------------------------------------------- what needs to be done

        /// <summary>Is a bowl left for one more, besides those who are on their way?</summary>
        public bool Bowl()
        {
            int coming = 0;
            foreach (Person p in life.All) if (p.Chore != null && p.Chore.Do == Task.Fetch) coming++;
            return Have[(int)Good.Meals] >= coming + 1;
        }

        public bool Low(Good g) => Have[(int)g] < Want[(int)g] * 0.3f;
        float Need(Good g, float coming = 0f) => Mathf.Clamp01((g == Decree && Time.time < decreeUntil ? 1.4f : 1.1f) - (Have[(int)g] + coming) / Mathf.Max(1f, Want[(int)g]));

        static bool Own(Job j, Task t) => j switch
        {
            Job.Woodcutter => t == Task.Fell || t == Task.Saw, Job.Farmer => t == Task.Plant || t == Task.Water || t == Task.Harvest, Job.Miner => t == Task.Mine,
            Job.Builder => t == Task.Build, Job.Cook => t == Task.Cook, Job.Hunter => t == Task.Hunt, Job.Smith => t == Task.Forge, _ => false,
        };
        // Not everybody can do everything.
        static bool Can(Job j, Task t) => Own(j, t) || t == Task.Haul || j != Job.Smith && t is Task.Build or Task.Harvest or Task.Water && j != Job.Hunter || (j == Job.Citizen || j == Job.Farmer) && t == Task.Gather || j == Job.Citizen && t is Task.Cook or Task.Plant or Task.Mine;

        /// <summary>The good the town lacks most. food: only what can be eaten.</summary>
        public Good Scarce(bool food)
        {
            Good best = Good.None;
            float least = 0.75f;
            for (int i = 1; i < Goods; i++)
            {
                if (food && i != (int)Good.Crops && i != (int)Good.Meat && i != (int)Good.Meals) continue;
                float part = Have[i] / Mathf.Max(1f, Want[i]);
                if (part < least) { least = part; best = (Good)i; }
            }
            return best;
        }
        public void Order(Good g) { Decree = g; decreeUntil = Time.time + 420f; }
        public bool Ordered(Good g) => g != Good.None && g == Decree && Time.time < decreeUntil;

        /// <summary>A tool from the store. False when there is none left.</summary>
        public bool TakeTool() => Spend(Good.Tools, 1f);
        public void GiveTool() { Have[(int)Good.Tools]++; TownMemory.Changed(); }

        static readonly List<(float worth, Chore chore)> found = new List<(float, Chore)>();

        /// <summary>The work that is worth most for this person now: what the town lacks, their trade, the way there, and who else is there.</summary>
        public Chore Choose(Person who, System.Random chance)
        {
            if (!HasStore) return null;
            found.Clear();
            void Offer(Task t, Plot on, Vector3 at, float need, int most, string why, Good needs = Good.None, Creature prey = null)
            {
                if (need <= 0.02f || !Can(who.Job, t) || on != null && !on.Open(who, most)) return;
                bool own = Own(who.Job, t);
                if (!own && need < 0.12f) return;
                float worth = need * 0.9f + (own ? 0.75f : who.Job == Job.Citizen ? 0.25f : 0f) - Vector3.Distance(at, who.Place) / (own ? 700f : 260f) + (float)chance.NextDouble() * 0.15f;
                if (on != null)
                {
                    if (on.Hands > 0) worth += (who.Warm - 0.5f) * 0.4f; // some like to work together, others do not
                    if (on == who.LastPlot) worth += 0.4f;              // what one has begun, one wants to finish
                }
                found.Add((worth, new Chore { Do = t, On = on, Why = why, Needs = needs, Prey = prey }));
            }
            // What others are making already counts as if it were there, so not everybody does the same.
            float coming = 0f, stones = 0f, planks = 0f, meals = 0f, tools = 0f, meat = 0f, herbs = Outside[9];
            coming += Outside[1]; stones += Outside[3]; planks += Outside[2];
            foreach (Person p in life.All)
                switch (p.Chore?.Do)
                {
                    case Task.Fell: coming += 6f; break;
                    case Task.Mine: stones += 2f; break;
                    case Task.Gather: herbs += 4f; break;
                    case Task.Saw: planks += 5f; break;
                    case Task.Cook: meals += Pot; break;
                    case Task.Forge: tools += 3f; break;
                    case Task.Hunt: meat += 4f; break;
                }
            foreach (Plot d in Drops) if (d.Good == Good.Wood) coming += d.Amount; else if (d.Good == Good.Stone) stones += d.Amount;
            foreach (Plot d in Drops)
            {
                if (d.By[0] != null && d.Held > 0f && Time.time > d.Held) { d.By[0] = null; d.Held = 0f; } // nobody came back for it
                Offer(Task.Haul, d, d.At, 0.55f, 1, $"This {Word(d.Good)} belongs in the store.");
            }
            // Somebody calls. Friends and kind people come first.
            foreach (Call call in Calls)
                if (call.Helper == null && !call.Over && call.Who != who && who.Job != Job.Smith && Vector3.Distance(call.On.At, who.Place) < 70f)
                    found.Add((1.0f + 0.5f * who.Kind + 0.4f * who.Fond(call.Who) - Vector3.Distance(call.On.At, who.Place) / 120f, new Chore { Do = Task.Help, Call = call, Why = $"{call.Who.Called} needs a second pair of hands." }));
            foreach (Plot p in Plots)
                switch (p.Is)
                {
                    case Plot.Sort.Tree:
                        if (p.Grown >= 1f || p.Down) Offer(Task.Fell, p, p.At, p.Down ? 1f : Need(Good.Wood, coming), 1, Low(Good.Wood) ? "We are nearly out of wood." : "The store needs more wood.");
                        break;
                    case Plot.Sort.Rock: if (p.Grown > 0.3f) Offer(Task.Mine, p, p.At, Mathf.Max(Need(Good.Stone, stones), Need(Good.Ore, Outside[8])), 2, Low(Good.Stone) ? "There is hardly any stone left." : "Stone for the builders."); break;
                    case Plot.Sort.Bed:
                        if (p.Step < 3) Offer(Task.Plant, p, p.At, 0.6f, 1, "The field is empty. It has to be planted.");
                        else if (p.Grown >= 1f) Offer(Task.Harvest, p, p.At, 0.35f + 0.65f * Need(Good.Crops), 1, "The harvest is ripe!");
                        else if (p.Wet <= 0f) Offer(Task.Water, p, p.At, 0.55f, 1, "The ground is dry. Nothing grows without water.");
                        break;
                    case Plot.Sort.Trestle: if (TrunksFor(p) >= 1f) Offer(Task.Saw, p, p.At, Need(Good.Planks, planks) * 0.9f, 1, "The builders wait for planks."); break;
                    case Plot.Sort.Anvil: if (Have[1] >= 1f && Have[3] >= 1f) Offer(Task.Forge, p, p.At, Need(Good.Tools, tools), 1, "Tools wear out. Somebody has to make new ones."); break;
                    case Plot.Sort.Kitchen:
                        if (Have[4] >= 4f || Have[5] >= 2f) Offer(Task.Cook, p, p.At, Need(Good.Meals, meals), 2, Low(Good.Meals) ? "People are hungry and the pot is empty!" : "I cook for everybody.");
                        break;
                    case Plot.Sort.Site:
                        if (p.Step >= Parts) break;
                        Good g = p.Step + p.Hands < 2 ? Good.Stone : Good.Planks;
                        if (Have[(int)g] >= 1f) Offer(Task.Build, p, p.At, who.Job == Job.Builder ? 0.62f : 0.4f, 3, "A family will live in this house.", g);
                        break;
                }
            if (herbs < Want[9]) foreach (Plot h in Wild) if (h.Grown >= 0.8f) Offer(Task.Gather, h, h.At, Need(Good.Herbs, herbs), 1, "The herbalist needs fresh herbs.");
            if (who.Job == Job.Hunter && Need(Good.Meat, meat) > 0f && Prey(who) is Creature c) Offer(Task.Hunt, null, c.Centre, Need(Good.Meat, meat), 1, "Meat for the kitchen.", Good.None, c);
            if (found.Count == 0) return null;
            int best = 0;
            for (int i = 1; i < found.Count; i++) if (found[i].worth > found[best].worth) best = i;
            Chore chosen = found[best].chore;
            if (chosen.Call != null) chosen.Call.Helper = who;
            if (chosen.On != null) chosen.Slot = chosen.On.Take(who);
            return chosen;
        }

        /// <summary>An animal that can be hunted: small or shy, wild, and on ground people can reach.</summary>
        Creature Prey(Person who)
        {
            if (Creatures.Around == null) return null;
            Creature best = null;
            float least = 210f; // the hunting grounds are outside
            foreach (Creature c in Creatures.Around.Everyone)
            {
                if (!Fair(c) || !life.Ways.Open(c.Centre)) continue;
                float d = Vector3.Distance(c.Centre, who.Place);
                if (d < least) { least = d; best = c; }
            }
            return best;
        }
        public static bool Fair(Creature c) => c != null && !c.Dead && !c.Soul.Tame && !c.Kind.Flies && !c.Kind.Sand && c.Kind.Hunts.Length == 0 && c.Kind.Bite < 1.2f;

        // ---------------------------------------------------------------- what work does

        public void Add(Good g, float amount) { Have[(int)g] = Mathf.Max(0f, Have[(int)g] + amount); if (amount > 0f) Made[(int)g] += amount; TownMemory.Changed(); }
        /// <summary>Trunks a saw can use. The one outside the wall takes them from the depot beside it, not from the warehouse far away.</summary>
        public float TrunksFor(Plot saw) => Far(saw.At) ? Outside[(int)Good.Wood] : Have[(int)Good.Wood];
        public bool TakeTrunk(Plot saw)
        {
            if (!Far(saw.At)) return Spend(Good.Wood, 1f);
            if (Outside[(int)Good.Wood] < 1f) return false;
            Outside[(int)Good.Wood]--;
            TownMemory.Changed();
            return true;
        }
        public bool Spend(Good g, float amount)
        {
            if (Have[(int)g] < amount) return false;
            Have[(int)g] -= amount;
            TownMemory.Changed();
            return true;
        }

        /// <summary>Puts goods on the ground, where somebody will pick them up.</summary>
        public Plot Drop(Good g, int amount, Vector3 at, float yaw)
        {
            if (!life.Ways.Open(at)) for (int i = 0; i < 8; i++) { Vector3 q = at + Quaternion.Euler(0f, 45f * i, 0f) * Vector3.forward * 1.2f; if (life.Ways.Open(q)) { at = q; break; } }
            at.y = life.Town.Level;
            var d = new Plot { Is = Plot.Sort.Drop, At = at, Good = g, Amount = amount };
            d.Body = Show(Load(g), at, yaw).transform;
            Drops.Add(d);
            return d;
        }
        public void Lift(Plot d) { Drops.Remove(d); if (d.Body != null) UnityEngine.Object.Destroy(d.Body.gameObject); }

        /// <summary>A blow on a tree. True when it falls, or when the trunk is in pieces.</summary>
        public bool Chop(Plot p, Person who, float yaw)
        {
            p.Hits++;
            p.ShookAt = Time.time;
            int need = (p.Down ? 3 : 5) + (who.OldTool ? 2 : 0); // with worn tools it takes longer
            if (p.Hits < need) return false;
            p.Hits = 0;
            if (!p.Down)
            {
                p.Down = true;
                p.FellAt = Time.time;
                p.FallYaw = yaw;
                Felled++;
                return true;
            }
            Vector3 along = Quaternion.Euler(0f, p.FallYaw, 0f) * Vector3.forward;
            for (int i = 0; i < 3; i++) Drop(Good.Wood, 2, p.At + along * (1.3f + i * 1.0f), p.FallYaw + 90f);
            p.Down = false;
            p.Grown = 0f;
            return true;
        }

        public Vector3 TrunkOf(Plot p) => p.At + Quaternion.Euler(0f, p.FallYaw, 0f) * Vector3.forward * 1.05f;

        public void Dig(Plot rock, Vector3 from)
        {
            rock.Grown = Mathf.Max(0f, rock.Grown - 0.22f);
            Vector3 to = from - rock.At;
            to.y = 0f;
            Drop(luck.NextDouble() < 0.55 ? Good.Ore : Good.Stone, 2, rock.At + Quaternion.Euler(0f, 60f, 0f) * to.normalized * 1.5f, luck.Next(360));
        }

        public void AddPart(Plot site)
        {
            if (site.Step >= Parts) return;
            site.Step++;
            Built++;
            TownMemory.Changed();
        }

        public bool HasPantry(int home) => Pantry != null && Pantry[home] > 0;
        public bool FromPantry(int home) { if (!HasPantry(home)) return false; Pantry[home]--; return true; }

        public static string Word(Good g) => g switch { Good.Crops => "harvest", Good.None => "", _ => g.ToString().ToLowerInvariant() };

        // ---------------------------------------------------------------- what one sees

        static string Load(Good g) => g switch { Good.Wood => "wood", Good.Planks => "planks", Good.Stone => "stone", Good.Crops => "crops", Good.Meat => "meat", Good.Meals => "bowl", Good.Ore => "ore", Good.Herbs => "herbs", _ => "tools" };

        Mesh Look(string name)
        {
            if (meshes.TryGetValue(name, out Mesh m)) return m;
            forge.Look = look;
            forge.Second = false;
            const float M = 3f;
            void One(string piece, float size, float turn = 0f, float up = 0f) => forge.Add(piece, Matrix4x4.TRS(Vector3.up * up, Quaternion.Euler(0f, turn, 0f), Vector3.one * size));
            switch (name)
            {
                case "tree": One("f/tree", 2.6f); break;
                case "rock": One("s/rock-a", 2.5f); break;
                case "wood": One("s/resource-wood", 3.45f); break;
                case "planks": One("s/resource-planks", 1.43f); break;
                case "stone": One("s/resource-stone", 2.7f); break;
                case "crops":
                    // A crate full of green heads.
                    forge.Box(new Vector3(0f, 0.15f, 0f), new Vector3(0.44f, 0.30f, 0.38f), new Color32(186, 122, 78, 255));
                    foreach (var (x, z, h) in new[] { (-0.12f, 0.08f, 0.33f), (0.11f, 0.07f, 0.35f), (-0.02f, -0.09f, 0.34f), (0.14f, -0.09f, 0.32f), (-0.14f, -0.08f, 0.32f) }) forge.Box(new Vector3(x, h, z), new Vector3(0.15f, 0.13f, 0.14f), new Color32(104, 182, 92, 255));
                    break;
                case "ore": One("s/resource-stone", 2.7f); forge.Box(new Vector3(0.08f, 0.2f, 0.12f), new Vector3(0.14f, 0.12f, 0.12f), new Color32(226, 140, 74, 255)); forge.Box(new Vector3(-0.1f, 0.12f, 0.14f), new Vector3(0.1f, 0.1f, 0.1f), new Color32(226, 140, 74, 255)); break;
                case "herbs": One("s/box", 1.3f); foreach (var (x, z) in new[] { (-0.1f, 0.05f), (0.1f, -0.04f), (0f, 0.1f) }) { forge.Box(new Vector3(x, 0.38f, z), new Vector3(0.05f, 0.2f, 0.05f), new Color32(92, 170, 92, 255)); forge.Box(new Vector3(x, 0.5f, z), new Vector3(0.12f, 0.1f, 0.12f), new Color32(236, 130, 190, 255)); } break;
                case "herb bed": for (int i = 0; i < 9; i++) { var at = new Vector3((i % 3 - 1) * 0.85f, 0f, (i / 3 - 1) * 0.85f); forge.Add("s/grass", Matrix4x4.TRS(at, Quaternion.Euler(0f, i * 70f, 0f), Vector3.one * 2f)); forge.Box(at + new Vector3(0.05f, 0.42f, 0f), new Vector3(0.16f, 0.14f, 0.16f), i % 2 == 0 ? new Color32(236, 130, 190, 255) : new Color32(250, 214, 120, 255)); } break;
                case "cart": forge.Add("f/cart-high", Vector3.zero, 0, 1.7f); break;
                case "meat": One("s/box", 1.65f); break;
                case "bowl": One("t/bucket_metal", 0.24f); break;
                case "tools": forge.Add("t/pickaxe", Matrix4x4.TRS(new Vector3(0f, 0.08f, -0.2f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.6f)); break;
                case "crop rows":
                    for (int i = -1; i <= 1; i++)
                        for (int k = 0; k < 6; k++)
                            forge.Add((i + k & 1) == 0 ? "s/grass" : "s/grass-large", Matrix4x4.TRS(new Vector3(i * 1.9f, 0f, -2.1f + k * 0.84f), Quaternion.Euler(0f, k * 77f + i * 40f, 0f), Vector3.one * 2.3f));
                    break;
                case "wet rows": for (int i = -1; i <= 1; i++) forge.Box(new Vector3(i * 1.9f, 0.125f, 0f), new Vector3(0.84f, 0.25f, 5.24f), new Color32(78, 46, 50, 255)); break;
                case "house sign":
                    forge.Box(new Vector3(0f, 0.75f, 0f), new Vector3(0.12f, 1.5f, 0.12f), new Color32(142, 88, 66, 255));
                    forge.Box(new Vector3(0f, 1.35f, 0.07f), new Vector3(0.95f, 0.55f, 0.08f), new Color32(214, 156, 98, 255));
                    forge.Box(new Vector3(0f, 1.35f, 0.12f), new Vector3(0.78f, 0.38f, 0.04f), new Color32(250, 232, 196, 255));
                    break;
                case "grave":
                    forge.Box(new Vector3(0f, 0.05f, 0.42f), new Vector3(0.75f, 0.1f, 1.5f), new Color32(122, 90, 84, 255));
                    forge.Box(new Vector3(0f, 0.42f, -0.32f), new Vector3(0.66f, 0.84f, 0.16f), new Color32(170, 174, 204, 255));
                    forge.Box(new Vector3(0f, 0.90f, -0.32f), new Vector3(0.44f, 0.14f, 0.16f), new Color32(170, 174, 204, 255));
                    forge.Add("s/grass", Matrix4x4.TRS(new Vector3(0.12f, 0.1f, 0.6f), Quaternion.identity, Vector3.one * 1.6f));
                    break;
                case "beams":
                    foreach (Vector3 b in Beams)
                    {
                        bool side = Mathf.Abs(b.z) > 3f;
                        forge.Box(b + Vector3.up * 0.43f, side ? new Vector3(1.7f, 0.16f, 0.30f) : new Vector3(0.30f, 0.16f, 1.7f), new Color32(196, 132, 84, 255));
                        foreach (int e in new[] { -1, 1 }) forge.Box(b + new Vector3(side ? e * 0.6f : 0f, 0.18f, side ? 0f : e * 0.6f), new Vector3(0.16f, 0.36f, 0.16f), new Color32(120, 76, 62, 255));
                    }
                    break;
                default:
                    // part 0 to 15 of a house
                    int n = int.Parse(name.Substring(5));
                    float Z(int z) => (z - 0.5f) * M;
                    if (n < 2) { foreach (float x in new[] { -0.5f, 0.5f }) forge.Add("f/planks", new Vector3(x * M, -0.12f, Z(n)), 0, M); }
                    else if (n < 10)
                    {
                        var (piece, x, z, turn) = (n - 2) switch
                        {
                            0 => ("f/wall-wood", -0.5f, Z(0), 2), 1 => ("f/wall-wood-window-glass", -0.5f, Z(1), 2), 2 => ("f/wall-wood-doorway-square", 0.5f, Z(0), 0), 3 => ("f/wall-wood-window-shutters", 0.5f, Z(1), 0),
                            4 => ("f/wall-wood-detail-cross", -0.5f, Z(1), 3), 5 => ("f/wall-wood-window-glass", 0.5f, Z(1), 3), 6 => ("f/wall-wood-detail-cross", -0.5f, Z(0), 1), _ => ("f/wall-wood", 0.5f, Z(0), 1),
                        };
                        forge.Add(piece, new Vector3(x * M, 0f, z), turn, M);
                    }
                    else if (n < 14)
                    {
                        int z = (n - 10) & 1;
                        bool back = n < 12;
                        forge.Add(z == 0 == back ? "f/roof-right" : "f/roof-left", new Vector3((back ? -0.5f : 0.5f) * M, M, Z(z)), back ? 0 : 2, M);
                    }
                    else if (n == 14) { forge.Add("f/chimney", new Vector3(-0.55f * M, M, Z(1)), 2, M); forge.Add("f/overhang", new Vector3(M * 0.86f, -0.1f, Z(0)), 0, M); }
                    else { forge.Add("f/stall", new Vector3(0.4f, 0.05f, 1.6f), 1, 1.9f); forge.Add("s/chest", new Vector3(-2.2f, 0.05f, 2.1f), 0, 3f); foreach (float x in new[] { -1.9f, -0.7f }) forge.Add("s/bedroll", new Vector3(x, 0.12f, -1.4f), 0, 3.4f); }
                    break;
            }
            return meshes[name] = forge.Finish(name);
        }
        /// <summary>The beams at a building site on which the builders hammer.</summary>
        public static readonly Vector3[] Beams = { new Vector3(4.1f, 0f, -1.6f), new Vector3(4.1f, 0f, 1.6f), new Vector3(0f, 0f, 4.1f) };

        public GameObject Show(string name, Vector3 at, float yaw)
        {
            var o = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            o.transform.SetParent(root, false);
            o.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            o.GetComponent<MeshFilter>().sharedMesh = Look(name);
            o.GetComponent<MeshRenderer>().sharedMaterial = near;
            made.Add(o);
            return o;
        }

        public void Step(float dt)
        {
            if (Pantry == null) return;
            float hours = dt * life.Pace;
            float time = Time.time;
            foreach (Plot p in Plots)
            {
                switch (p.Is)
                {
                    case Plot.Sort.Tree:
                        if (!p.Down) p.Grown = Mathf.Min(1f, p.Grown + hours / 38f);
                        p.Body ??= Show("tree", p.At, (p.At.x * 37f + p.At.z * 71f) % 360f).transform;
                        float shake = Mathf.Max(0f, 1f - (time - p.ShookAt) * 2.4f);
                        Quaternion turn = Quaternion.Euler(0f, (p.At.x * 37f + p.At.z * 71f) % 360f, 0f);
                        if (p.Down)
                        {
                            float fall = Mathf.Clamp01((time - p.FellAt) / 1.25f);
                            fall *= fall;
                            turn = Quaternion.AngleAxis(86f * fall, Quaternion.Euler(0f, p.FallYaw, 0f) * Vector3.right) * turn;
                            p.Body.position = p.At + Vector3.up * (0.24f * fall);
                            if (fall >= 1f && p.ShookAt < p.FellAt + 1f) { p.ShookAt = p.FellAt + 1.3f; Creatures.Around?.Dust(TrunkOf(p), new Color(0.62f, 0.72f, 0.5f), 0.9f); }
                        }
                        else { p.Body.position = p.At; if (shake > 0f) turn = Quaternion.AngleAxis(Mathf.Sin((time - p.ShookAt) * 38f) * 2.2f * shake, Vector3.right) * turn; }
                        p.Body.rotation = turn;
                        p.Body.localScale = Vector3.one * (p.Grown <= 0.02f ? 0.001f : Mathf.Lerp(0.12f, 1f, p.Grown));
                        break;
                    case Plot.Sort.Rock:
                        p.Grown = Mathf.Min(1f, p.Grown + hours / 48f);
                        p.Body ??= Show("rock", p.At, (p.At.x * 53f) % 360f).transform;
                        float jolt = Mathf.Max(0f, 1f - (time - p.ShookAt) * 4f);
                        p.Body.localScale = Vector3.one * (Mathf.Lerp(0.5f, 1f, p.Grown) * (1f - 0.04f * jolt));
                        break;
                    case Plot.Sort.Bed:
                        if (p.Step >= 3 && p.Wet > 0f) p.Grown = Mathf.Min(1f, p.Grown + hours / 15f); // only wet ground lets things grow
                        p.Wet = Mathf.Max(0f, p.Wet - hours);
                        p.Body ??= Show("crop rows", p.At + Vector3.up * 0.23f, 90f * p.Turn).transform;
                        p.Extra ??= Show("wet rows", p.At, 90f * p.Turn).transform;
                        bool grows = p.Step >= 3;
                        if (p.Body.gameObject.activeSelf != grows) p.Body.gameObject.SetActive(grows);
                        if (p.Extra.gameObject.activeSelf != p.Wet > 0f) p.Extra.gameObject.SetActive(p.Wet > 0f);
                        if (grows) p.Body.localScale = new Vector3(1f, Mathf.Lerp(0.16f, 1.05f, p.Grown), 1f);
                        break;
                    case Plot.Sort.Site:
                        if (p.Extra == null) p.Extra = Show("beams", p.At, 90f * p.Turn).transform;
                        if (p.Extra.gameObject.activeSelf != p.Step < Parts) p.Extra.gameObject.SetActive(p.Step < Parts);
                        while (p.Parts.Count < p.Step)
                        {
                            int n = p.Parts.Count;
                            GameObject o = Show("part " + n, p.At, 90f * p.Turn);
                            if (n >= 2 && n < 10)
                            {
                                // One can bump into a wall as soon as it stands. The doorway stays open.
                                Vector3[] at = { new Vector3(-2.85f, 1.5f, -1.5f), new Vector3(-2.85f, 1.5f, 1.5f), new Vector3(2.85f, 2.7f, -1.5f), new Vector3(2.85f, 1.5f, 1.5f), new Vector3(-1.5f, 1.5f, 2.85f), new Vector3(1.5f, 1.5f, 2.85f), new Vector3(-1.5f, 1.5f, -2.85f), new Vector3(1.5f, 1.5f, -2.85f) };
                                var box = o.AddComponent<BoxCollider>();
                                box.center = at[n - 2];
                                box.size = n == 4 ? new Vector3(0.3f, 0.6f, 3f) : n < 6 ? new Vector3(0.3f, 3f, 3f) : new Vector3(3f, 3f, 0.3f);
                                if (n == 4) foreach (float z in new[] { -2.63f, -0.37f }) { var post = o.AddComponent<BoxCollider>(); post.center = new Vector3(2.85f, 1.2f, z); post.size = new Vector3(0.3f, 2.4f, 0.74f); }
                            }
                            p.Parts.Add(o);
                            o.transform.localScale = Vector3.one * (time - bornAt < 3f ? 1f : 0.9f);
                        }
                        if (p.Parts.Count > 0) { Transform last = p.Parts[p.Parts.Count - 1].transform; if (last.localScale.x < 1f) last.localScale = Vector3.one * Mathf.MoveTowards(last.localScale.x, 1f, dt * 0.4f); }
                        break;
                    case Plot.Sort.Trestle:
                        if (p.Extra == null) { p.Extra = Show("wood", p.P(-1.7f, 0f) + Vector3.up * 0.42f, 90f * p.Turn).transform; p.Extra.localScale = new Vector3(1.5f, 0.8f, 0.8f); }
                        if (p.Extra.gameObject.activeSelf != p.Step > 0) p.Extra.gameObject.SetActive(p.Step > 0);
                        break;
                }
            }
            foreach (Plot h in Wild)
            {
                h.Grown = Mathf.Min(1f, h.Grown + hours / 20f);
                h.Body ??= Show("herb bed", h.At, 90f * h.Turn).transform;
                h.Body.localScale = new Vector3(1f, Mathf.Lerp(0.15f, 1f, h.Grown), 1f);
            }
            foreach (Plot s in Stalls)
            {
                // As much lies on the counter as there is to sell.
                int n = Mathf.Min(4, (s.Shelf + 2) / 4);
                while (s.Parts.Count < n) { GameObject o = Show(Sample(s.Trade, s.Parts.Count), s.P(s.Parts.Count % 2 == 0 ? 0.12f : -0.22f, -0.75f + s.Parts.Count * 0.5f) + Vector3.up * Counter, s.Parts.Count * 25f); o.transform.localScale = Vector3.one * 0.62f; s.Parts.Add(o); }
                for (int i = 0; i < s.Parts.Count; i++) if (s.Parts[i].activeSelf != i < n) s.Parts[i].SetActive(i < n);
            }
            Calls.RemoveAll(c => c.Over);
            if (bolt != null)
            {
                boltAt += dt / 0.16f;
                bolt.position = Vector3.Lerp(boltFrom, boltTo, boltAt);
                if (boltAt >= 1f) bolt.gameObject.SetActive(false);
            }
            if (time < nextLook) return;
            nextLook = time + 0.4f;
            Stock();
            foreach (GameObject o in made)
            {
                if (o == null) continue;
                float far = (o.transform.position - life.Wick).sqrMagnitude;
                var r = o.GetComponent<MeshRenderer>();
                if (r.enabled != far < SeenTo * SeenTo) r.enabled = !r.enabled;
                ShadowCastingMode shade = far < 34f * 34f ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (r.shadowCastingMode != shade) r.shadowCastingMode = shade;
            }
            made.RemoveAll(o => o == null);
            if (!HasStore) return;
            bool read = (store - life.Wick).sqrMagnitude < 5.5f * 5.5f;
            if (read) TownLife.Show(Tally(), store + Vector3.up * 2.4f, 0.8f);
            signed |= read;
        }
        readonly float bornAt = Time.time;

        static string Sample(Trade t, int i) => t switch { Trade.Smith => "ore", Trade.Baker => "planks", Trade.Butcher => "meat", Trade.Herbalist or Trade.Alchemist => i % 2 == 0 ? "herbs" : "bowl", Trade.Carpenter => i % 2 == 0 ? "planks" : "wood", Trade.Tailor => "meat", Trade.General => i % 2 == 0 ? "stone" : "crops", Trade.Trader => i % 2 == 0 ? "stone" : "bowl", _ => "crops" };

        public string Tally() => $"Warehouse of {life.Name}, {Treasury} coins\nwood {Have[1]:0}   planks {Have[2]:0}   stone {Have[3]:0}\nharvest {Have[4]:0}   meat {Have[5]:0}   meals {Have[6]:0}   tools {Have[7]:0}" + (Have[8] + Have[9] > 0f ? $"\nore {Have[8]:0}   herbs {Have[9]:0}" + (HasDepot ? $"   waiting outside {Waiting:0}" : "") : "");

        /// <summary>The piles are as high as there is something in the store.</summary>
        void Stock()
        {
            for (int g = 1; g < Goods; g++)
            {
                bool meals = g == (int)Good.Meals;
                if (meals ? !HasKitchen : !HasStore) continue;
                int most = meals ? 6 : g == 2 ? 10 : 12, n = Have[g] <= 0f ? 0 : Mathf.Clamp(Mathf.CeilToInt(Have[g] / Want[g] * most), 1, most);
                if (n == shown[g] && piles[g] != null) continue;
                shown[g] = n;
                piles[g] ??= new List<GameObject>();
                Vector3 one = Pieces[g];
                while (piles[g].Count < n)
                {
                    int i = piles[g].Count, rows = g == 2 ? 1 : 3, layer = i / (2 * rows);
                    Vector3 at = Piles[g] + new Vector3(((i & 1) - 0.5f) * one.x * 1.04f, layer * one.y, ((i / 2) % rows - (rows - 1) * 0.5f) * one.z * 1.04f);
                    if (meals) at = new Vector3((i % 3 - 1) * 0.42f, 0.58f, 2.2f + (i / 3 - 0.5f) * 0.35f);
                    piles[g].Add(Show(Load((Good)g), meals ? kitchen + kitchenTurn * at : store + storeTurn * (at + Vector3.up * 0.1f), (meals ? kitchenTurn : storeTurn).eulerAngles.y + (i * 37 % 9 - 4)));
                }
                for (int i = 0; i < piles[g].Count; i++) if (piles[g][i].activeSelf != i < n) piles[g][i].SetActive(i < n);
            }
        }

        Transform bolt;
        Vector3 boltFrom, boltTo;
        float boltAt;
        public void Shoot(Vector3 from, Vector3 to)
        {
            if (bolt == null) { forge.Look = look; forge.Box(Vector3.zero, new Vector3(0.05f, 0.05f, 0.6f), new Color32(120, 76, 62, 255)); meshes["bolt"] = forge.Finish("bolt"); bolt = Show("bolt", from, 0f).transform; }
            bolt.gameObject.SetActive(true);
            bolt.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
            boltFrom = from;
            boltTo = to;
            boltAt = 0f;
        }
    }
}
