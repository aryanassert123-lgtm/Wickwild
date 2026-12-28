using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Wickwild
{
    /// <summary>What somebody is busy with.</summary>
    public enum What : byte { Stroll, Work, Sit, Shop, Eat, Learn, Tavern, Dance, Home, Visit, Chat, Sleep, Watch }

    public enum Feeling : byte { Content, Happy, Thankful, Sad, Angry, Afraid, Tired, Hungry, Bored, Lonely }

    /// <summary>The inside of a person: needs, character, feelings, family and what they think of Wick.</summary>
    public partial class Person
    {
        public int Index;                       // the same in every game of the same world
        public Person Partner;
        public readonly List<Person> Family = new List<Person>(); // everybody in the house, without themselves

        // From 0 to 1. They fall while time goes on; what a person does fills them again.
        public float Food, Rested, Company, Fun;
        public float Brave, Warm, Busy, Kind;   // character, for life

        public Feeling Feels { get; private set; }
        public float EmoteFrom { get; private set; } = -9f;
        public What Doing { get; private set; }
        /// <summary>What they do or are on the way to.</summary>
        public What Plans => Now == State.Walk ? next : Doing;
        /// <summary>What they think of Wick: -1 hate, 0 a stranger, 1 a dear friend.</summary>
        public float Opinion { get; private set; }

        What next;
        float shock, nextFeel, nextEmote, thanksUntil, lastTalk = -99f, gaveDay = -9f;
        int asked2;
        readonly Dictionary<Person, float> friends = new Dictionary<Person, float>();

        public void Wakeful(float hour)
        {
            double R() => luck.NextDouble();
            Brave = (float)R(); Warm = (float)R(); Busy = (float)R(); Kind = (float)R();
            Health = MostHealth;
            Food = 0.45f + 0.5f * (float)R();
            Rested = Mathf.Clamp01(1f - Mathf.Max(0f, hour - WakeUp) / 20f);
            Company = 0.3f + 0.6f * (float)R();
            Fun = 0.3f + 0.6f * (float)R();
            Opinion = TownMemory.Of(Life.Town.Seed, Index);
        }

        /// <summary>Hours go by.</summary>
        void Live(float hours, float far)
        {
            if (hours > 0f)
            {
                What now = Now == State.Chat ? What.Chat : Now == State.Sleep ? What.Sleep : Now == State.Act ? Doing : What.Stroll;
                Food = Mathf.Clamp01(Food + hours * (now == What.Eat ? fed ? 2.6f : 0f : now == What.Tavern ? 0.9f : now == What.Sleep ? -0.03f : -0.12f));
                Rested = Mathf.Clamp01(Rested + hours * (now == What.Sleep ? 0.14f : now == What.Sit || now == What.Home ? 0.12f : now == What.Work ? -0.075f : -0.055f));
                Company = Mathf.Clamp01(Company + hours * (now == What.Chat ? 1.6f : now == What.Tavern || now == What.Dance || now == What.Learn || now == What.Eat ? 0.5f : now == What.Sleep ? 0f : -(0.08f + 0.10f * Warm)));
                Fun = Mathf.Clamp01(Fun + hours * (now == What.Dance ? 1.4f : now == What.Tavern ? 0.9f : now == What.Chat ? 0.5f : now == What.Shop ? 0.4f : Job == Job.Child && now == What.Stroll ? 0.5f : now == What.Sleep ? 0f : now == What.Work ? -0.12f : -0.07f));
                shock = Mathf.MoveTowards(shock, 0f, hours * 0.35f);
                if (Now != State.Down) Health = Mathf.Min(MostHealth, Health + hours * (now == What.Sleep || now == What.Home ? 5f : 2f));
                Wounds = Mathf.Max(0f, Wounds - hours * (now == What.Home || now == What.Sleep ? 0.6f : 0.15f));
            }
            if (Time.time < nextFeel) return;
            nextFeel = Time.time + 1.5f + (float)luck.NextDouble();
            float mood = 0.1f + 0.7f * ((Food + Rested + Company + Fun) * 0.25f - 0.45f) * 2f + shock;
            Feeling was = Feels;
            Feels = Now == State.Flee ? Feeling.Afraid
                : Time.time < thanksUntil ? Feeling.Thankful
                : Angry || Opinion < -0.35f && far < 9f ? Feeling.Angry
                : Now == State.Sleep ? Feeling.Tired
                : Food < 0.18f ? Feeling.Hungry : Rested < 0.15f ? Feeling.Tired
                : shock < -0.25f ? Feeling.Sad : Company < 0.14f ? Feeling.Lonely : Fun < 0.14f ? Feeling.Bored
                : mood > 0.42f ? Feeling.Happy : Feeling.Content;
            if (far > 16f || Feels == Feeling.Content) return;
            if (Feels != was || Time.time > nextEmote) Emote();
        }

        void Emote()
        {
            EmoteFrom = Time.time;
            nextEmote = Time.time + 14f + (float)luck.NextDouble() * 20f;
        }

        float Mood => Feels switch { Feeling.Happy => 1.1f, Feeling.Thankful => 1.1f, Feeling.Sad => 0.78f, Feeling.Lonely => 0.86f, Feeling.Tired => 0.82f, _ => 1f };

        float Likes(Person p) => Family.Contains(p) ? 0.9f : friends.TryGetValue(p, out float f) ? f : 0.1f;

        // ---------------------------------------------------------------- choosing

        static readonly List<(float worth, Func<bool> act)> ideas = new List<(float, Func<bool>)>();

        void Idea(float worth, Func<bool> act) { if (worth > 0f) ideas.Add((worth + (float)luck.NextDouble() * 0.28f, act)); }

        /// <summary>Weighs everything they could do now. The best idea that works out is done.</summary>
        void Weigh(float hour, float some)
        {
            ideas.Clear();
            bool child = Job == Job.Child, trade = Job == Job.Merchant;
            bool lunch = hour > 11.7f && hour < 13.8f, dinner = hour > 17.8f && hour < 20f, early = hour < WakeUp + 1.6f;
            // Everybody has their own hours, and a day off now and then. Whoever has enough does not work for nothing.
            float own = ((uint)Index * 2654435761u >> 9 & 1023u) / 1023f, begins = Mathf.Max(WakeUp + 0.8f, 7f + own * 2f + (Late(own) ? 4.5f : 0f)), ends = begins + (Job is Job.Merchant or Job.Carter or Job.Steward or Job.Clerk ? 9f : 4.5f + 4f * Busy);
            bool free = ((int)DayNight.Days + Index) % (Job is Job.Merchant or Job.Carter or Job.Cook or Job.Steward or Job.Clerk ? 7 : 3) == 0;
            // Half of them work in the morning, the others in the afternoon.
            bool Late(float o) => o > 0.5f && !(Job is Job.Merchant or Job.Carter or Job.Farmer or Job.Cook or Job.Steward or Job.Clerk);
            bool needed = Life.Work.Low(Good.Crops) || Life.Work.Low(Good.Wood);
            bool idle = Job == Job.Citizen && Coins > 6 && !(needed && own < 0.25f) && chore == null;
            bool workTime = hour > begins && hour < ends && (!lunch || Job is Job.Merchant or Job.Clerk) && !idle && (!free || needed && own < 0.15f);
            float hungry = 1f - Food;

            Idea(early || dinner ? 0.45f + hungry * 1.2f : lunch ? 0.38f + hungry * 0.9f : hungry * hungry * 1.1f, () => Life.Work.HasPantry(Home) && AtHome(What.Eat, "Sit_Floor_Idle", 1f, some * 0.8f));
            if (lunch) Idea((Life.Work.HasPantry(Home) ? 0.36f : 0.6f) + hungry * 1.2f, Meal);
            else Idea(hungry > 0.6f ? hungry : 0f, Meal);
            if (child)
            {
                if (hour > 8f && hour < 12f) Idea(0.95f, () => Use(What.Learn, s => s.Use == What.Learn, Mathf.Clamp((12f - hour) / Mathf.Max(Life.Pace, 0.005f), 5f, some * 4f)));
                Idea(0.75f, Frolic);
                Idea((1f - Rested) * 0.6f, () => Use(What.Sit, s => s.Use == What.Sit, some));
                if (Life.Feast && hour > 17.5f) Idea(1f, () => Dance(some));
            }
            else
            {
                // Nobody works without a pause. The lazy take more of them.
                if (workTime && chore == null && !(Job is Job.Merchant or Job.Carter or Job.Steward or Job.Clerk) && Coins > 5 && luck.NextDouble() < 0.44 - 0.30 * Busy) workTime = false;
                if (workTime)
                {
                    float duty = 0.62f + 0.38f * Busy + (Coins < 6 ? 0.25f : Coins > 45 ? -0.12f : 0f); // an empty purse makes diligent
                    if (Job is Job.Steward or Job.Clerk) Idea(1.2f, () => Office(some));
                    else if (Job == Job.Carter) { Idea(1.2f, Haul); Idea(0.35f, StartWork); }
                    else if (Job == Job.Elder) Idea(0.8f, () => Use(What.Learn, s => s.For == Job.Elder, some * 4f));
                    else if (trade) Idea(duty + 0.15f, () => KeepShop(some * 2f));
                    else Idea(duty + 0.12f + (chore != null ? 0.45f : 0f), StartWork); // what was begun is finished first
                }
                if (Job == Job.Citizen && Coins < 6 && Kind < 0.3f && Food < 0.6f && Life.Law != null && !instant) Idea(0.75f, Steal); // need makes thieves
                Idea((1f - Company) * (0.5f + 0.7f * Warm), Meet);
                if (hour > (free ? 11f : 16.8f) || hour < 1f) Idea(0.25f + (1f - Fun) * 0.75f, () => Use(What.Tavern, s => s.Use == What.Tavern, some * 2f));
                if (Life.Feast && hour > 17.5f) Idea(0.95f, () => Dance(some));
                Idea(0.22f + (1f - Rested) * 0.6f, () => Use(What.Sit, s => s.Use == What.Sit, some * 1.6f));
                Idea((Life.Work.HasPantry(Home) ? 0.36f : 0.75f) + (Life.MarketDay ? 0.4f : 0f) + (1f - Fun) * 0.2f, () => Coins >= 5 && Use(What.Shop, s => s.Stall != null && s.Stall.Selling && (Life.Work.Pantry[Home] > 2 || s.Stall.Trade is Trade.Baker or Trade.Butcher or Trade.Greengrocer or Trade.General), 5f + some * 0.3f));
                if (Partner != null) Idea(0.20f + 0.35f * Warm * (hour > 16.5f ? 1.4f : 0.6f), Together);
                Idea(0.12f + 0.3f * (1f - Warm) * (1f - Company), Visit);
                Idea(0.42f + 0.15f * own, Gaze);
                Idea(0.30f + (Job == Job.Elder ? 0.35f : 0f), () => Use(What.Sit, s => s.Use == What.Sit && s.Clip == "Sit_Chair_Idle", some * 2f));
                Idea(0.10f + (shock < -0.2f ? 0.5f : 0f), () => AtHome(What.Home, "Idle", 1f, some));
            }
            Idea(0.24f, () => { Stroll(hour > 17f ? 24f : 38f); return true; });
            while (ideas.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < ideas.Count; i++) if (ideas[i].worth > ideas[best].worth) best = i;
                Func<bool> act = ideas[best].act;
                ideas.RemoveAt(best);
                next = What.Stroll;
                if (act()) return;
            }
            Rest(3f);
        }

        /// <summary>First a bowl from the kitchen, then a seat.</summary>
        bool Meal()
        {
            if (Life.Work == null || !Life.Work.Bowl()) return false;
            SetDown();
            Pause(new Chore { Do = Task.Fetch, Why = "I am hungry." });
            if (Do()) return true;
            EndChore();
            return false;
        }

        /// <summary>What is bought at the market comes out of the store of the town and into the pantry at home.</summary>
        void Bought()
        {
            Plot stall = spot?.Stall;
            if (Life.Work == null || stall == null) return;
            int buy = -1;
            Ware[] wares = Life.Work.WaresOf(stall);
            for (int i = 0; i < wares.Length; i++) if (stall.Stock[i] > 0 && (buy < 0 || luck.Next(2) == 0)) buy = i;
            if (buy < 0) { Life.Say(this, "Nothing left to buy? What shall we eat?", 3f); return; }
            int price = Life.Work.PriceOf(stall, buy);
            if (!Life.Work.Charge(this, stall.Seller, price)) { Life.Say(this, luck.Next(2) == 0 ? $"{price} coins? I have to work first." : "I cannot pay that ...", 3f); return; }
            stall.Stock[buy]--;
            Life.Work.Sold++;
            if (wares[buy].Food) Life.Work.Pantry[Home] += 3; else { shock = Mathf.Min(0.5f, shock + 0.25f); Fun = Mathf.Min(1f, Fun + 0.3f); }
            if (stall.Selling && luck.Next(3) == 0) Life.Say(stall.Seller, luck.Next(2) == 0 ? $"The best {wares[buy].Name.ToLowerInvariant()} in {Life.Name}!" : "Come again!", 2.6f);
        }

        bool Use(What why, Predicate<Spot> fits, float seconds)
        {
            Spot s = Life.Free(fits, luck, Place);
            if (s == null) return false;
            next = why;
            return Take(s, seconds);
        }

        bool AtHome(What why, string act, float actRate, float seconds)
        {
            next = why;
            Free();
            TownLife.House h = Life.Homes[Home];
            int bed = Life.BedOf(this);
            // Everybody has their own place round the table.
            Go(h.In - h.Aside * ((bed & 1) * 0.65f) + h.Along * ((bed >> 1) * 0.3f), h.InYaw + (bed & 1) * 150f, act, actRate, seconds, h.FloorRise);
            return true;
        }

        /// <summary>Stands somewhere and watches: the builders, a shop, the children, the fountain.</summary>
        bool Gaze()
        {
            Vector3 at = Life.Square;
            int what = luck.Next(5);
            if (what == 0) { Plot site = Life.Work.Plots.Find(p => p.Is == Plot.Sort.Site && p.Step < TownWork.Parts); if (site != null) at = site.At; }
            else if (what <= 2 && Life.Work.Stalls.Count > 0) at = Life.Work.Stalls[luck.Next(Life.Work.Stalls.Count)].P(3f, 0f);
            else if (what == 3 && Life.Playgrounds.Count > 0) at = Life.Playgrounds[luck.Next(Life.Playgrounds.Count)];
            if ((at - Place).sqrMagnitude > 75f * 75f || !Life.Ways.Somewhere(luck, at, 7f, out Vector3 to)) return false;
            Free();
            next = What.Stroll;
            Vector3 d = at - to;
            Go(to, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, "Idle", 1f, 9f + (float)luck.NextDouble() * 14f);
            return true;
        }

        bool Dance(float seconds)
        {
            if (!Life.Ways.Somewhere(luck, Life.Square, 9f, out Vector3 to)) return false;
            next = What.Dance;
            Free();
            Vector3 d = Life.Square - to;
            Go(to, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, "Cheer", 0.85f + (float)luck.NextDouble() * 0.3f, seconds);
            return true;
        }

        /// <summary>A walk side by side.</summary>
        bool Together()
        {
            Person p = Partner;
            if (instant || p == null || p.partner != null || p.Now != State.Idle && p.Now != State.Act || p.Doing == What.Work || p.Asleep(Life.Hour) || Vector3.Distance(p.Place, Place) > 30f) return false;
            if (!Life.Ways.Somewhere(luck, Place, 30f, out Vector3 to)) return false;
            Free();
            p.Free();
            float yaw = (float)luck.NextDouble() * 360f, seconds = 12f + (float)luck.NextDouble() * 14f;
            Vector3 aside = Quaternion.Euler(0f, yaw, 0f) * Vector3.right * 0.42f;
            next = p.next = What.Chat;
            Go(to - aside, yaw + 90f, "Idle", 1f, seconds);
            p.Go(to + aside, yaw - 90f, "Idle", 1f, seconds);
            partner = p;
            p.partner = this;
            walk = p.walk = Mathf.Min(Pace, p.Pace) * 0.9f;
            var (one, two) = TownTalk.Lovers(this, p, luck);
            answer = one;
            p.answer = two;
            nextWords = 0f;
            p.nextWords = float.MaxValue;
            return true;
        }

        /// <summary>Stands before the door of a friend for a while.</summary>
        bool Visit()
        {
            Person best = null;
            float most = 0.3f;
            foreach (var f in friends) if (f.Value > most) { most = f.Value; best = f.Key; }
            if (best == null || best.Home == Home) return false;
            TownLife.House h = Life.Homes[best.Home];
            next = What.Visit;
            Free();
            Go(h.Out, h.InYaw + 180f, "Idle", 1f, 8f + (float)luck.NextDouble() * 8f);
            return true;
        }

        /// <summary>A talk ended well.</summary>
        void Befriend(Person p)
        {
            if (p == null) return;
            float now = friends.TryGetValue(p, out float f) ? f : 0.1f;
            friends[p] = Mathf.Min(1f, now + 0.12f + 0.1f * Warm);
            // Words about Wick go from one to the other.
            if (Mathf.Abs(p.Opinion) > 0.2f && Mathf.Abs(p.Opinion) > Mathf.Abs(Opinion)) Think(Mathf.Lerp(Opinion, p.Opinion, 0.3f), false);
        }

        // ---------------------------------------------------------------- Wick

        public void Think(float opinion, bool own)
        {
            Opinion = Mathf.Clamp(opinion, -1f, 1f);
            if (own || Mathf.Abs(Opinion) > 0.15f) TownMemory.Keep(Life.Town.Seed, Index, Opinion);
        }

        /// <summary>Wick holds out a plant. Returns false when it is not wanted.</summary>
        public bool Accept(Block gift, out Block back, out int count)
        {
            back = Block.Air;
            count = 0;
            if (Now == State.Sleep || Now == State.Flee || Now == State.Hurt || Now == State.Down) return false;
            float good = WickVitals.Food(gift) > 0f ? 0.22f : 0.12f;
            if (gift == Block.Flower) good += 0.08f;
            Food = Mathf.Min(1f, Food + WickVitals.Food(gift) * 0.015f);
            shock = Mathf.Min(0.5f, shock + 0.3f);
            angryUntil = Opinion > -0.6f ? 0f : angryUntil;
            Think(Opinion + good, true);
            thanksUntil = Time.time + 40f;
            nextFeel = 0f;
            Emote();
            if (Now == State.Walk && partner == null) { Free(); Wish++; way = null; Rest(4f); }
            if (Now == State.Idle) { until = Mathf.Max(until, Time.time + 4f); turning = Life.Wick; }
            // Good friends give something back, once a day.
            float day = (float)DayNight.Days;
            if (Opinion > 0.55f && Job != Job.Child && day - gaveDay > 1f)
            {
                gaveDay = day;
                (back, count) = luck.Next(4) switch { 0 => (Block.Planks, 6), 1 => (Block.Cobble, 6), 2 => (Block.GlowButton, 2), _ => (Block.Flower, 3) };
                Life.Say(this, TownTalk.Of("back", this, luck), 3.6f);
            }
            else Life.Say(this, TownTalk.Of(Job == Job.Bandit || Job == Job.Chief ? "bribe" : "thanks", this, luck), 3.4f);
            return true;
        }

        /// <summary>What they say to Wick: first a greeting, then more and more about themselves.</summary>
        string Answer()
        {
            if (Time.time - lastTalk > 40f) asked2 = 0;
            lastTalk = Time.time;
            bool stranger = Job == Job.Bandit || Job == Job.Chief;
            if (Angry || Opinion < -0.35f || stranger || asked2 == 0) { asked2++; return TownTalk.Greeting(this, Life.Hour, luck); }
            switch (asked2++ % 5)
            {
                case 4: return TownTalk.AboutWork(this, luck);
                case 1: return TownTalk.AboutFamily(this, luck);
                case 2: return TownTalk.AboutFeeling(this, luck);
                case 3: return Life.Council != null && luck.Next(2) == 0 ? Life.Council.Gossip() : TownTalk.AboutTown(this, luck);
                default: return TownTalk.Greeting(this, Life.Hour, luck);
            }
        }
    }

    /// <summary>What people think of Wick, saved with the world. It fades slowly, good and bad.</summary>
    public static class TownMemory
    {
        struct Note { public float Opinion; public double Day; }
        static readonly Dictionary<uint, Dictionary<int, Note>> towns = new Dictionary<uint, Dictionary<int, Note>>();
        static BlockWorld world;

        public static void Begin(BlockWorld blockWorld)
        {
            towns.Clear();
            if (world != null) world.Saving -= Write;
            world = blockWorld;
            world.Saving += Write;
            works.Clear();
            coins.Clear();
            debts.Clear();
            books.Clear();
            Gear.Clear();
            councils.Clear();
            Purse.Set(Purse.Start);
            byte[] data = world.SavedPeople;
            if (data == null) return;
            using var file = new BinaryReader(new MemoryStream(data));
            for (int t = file.ReadInt32(); t > 0; t--)
            {
                var notes = towns[file.ReadUInt32()] = new Dictionary<int, Note>();
                for (int n = file.ReadInt32(); n > 0; n--) notes[file.ReadInt32()] = new Note { Opinion = file.ReadSingle(), Day = file.ReadDouble() };
            }
            // Since towns work: what is in their stores, and how far fields and houses are.
            if (file.BaseStream.Length - file.BaseStream.Position < 4) return;
            for (int t = file.ReadInt32(); t > 0; t--)
            {
                uint town = file.ReadUInt32();
                var kept = new float[file.ReadInt32()];
                for (int i = 0; i < kept.Length; i++) kept[i] = file.ReadSingle();
                works[town] = kept;
            }
            // Since there is money.
            if (file.BaseStream.Length - file.BaseStream.Position < 8) return;
            Purse.Set(file.ReadInt32());
            for (int t = file.ReadInt32(); t > 0; t--)
            {
                uint town = file.ReadUInt32();
                var kept = new int[file.ReadInt32()];
                for (int i = 0; i < kept.Length; i++) kept[i] = file.ReadInt32();
                coins[town] = kept;
            }
            if (file.BaseStream.Length - file.BaseStream.Position < 4) return;
            for (int t = file.ReadInt32(); t > 0; t--) { uint town = file.ReadUInt32(); debts[town] = file.ReadInt32(); }
            if (file.BaseStream.Length - file.BaseStream.Position < 4) return;
            for (int t = file.ReadInt32(); t > 0; t--) { uint town = file.ReadUInt32(); books[town] = Folk.Read(file); }
            if (file.BaseStream.Length - file.BaseStream.Position < 20) return;
            Gear.Blade = file.ReadInt32(); Gear.Armour = file.ReadInt32(); Gear.Cloak = file.ReadInt32(); Gear.Boots = file.ReadInt32(); Gear.Potions = file.ReadInt32();
            // Since there are city halls.
            if (file.BaseStream.Length - file.BaseStream.Position < 4) return;
            for (int t = file.ReadInt32(); t > 0; t--)
            {
                uint town = file.ReadUInt32();
                var kept = new int[file.ReadInt32()];
                for (int i = 0; i < kept.Length; i++) kept[i] = file.ReadInt32();
                councils[town] = kept;
            }
        }

        static readonly Dictionary<uint, int[]> councils = new Dictionary<uint, int[]>();
        public static int[] CouncilOf(uint town) => councils.TryGetValue(town, out int[] c) ? c : null;
        static readonly Dictionary<uint, Folk> books = new Dictionary<uint, Folk>();
        public static Folk BookOf(uint town) => books.TryGetValue(town, out Folk f) ? f : null;
        public static void KeepBook(uint town, Folk book) => books[town] = book;

        static readonly Dictionary<uint, int> debts = new Dictionary<uint, int>();
        /// <summary>What Wick owes a town for breaking its law.</summary>
        public static int DebtOf(uint town) => debts.TryGetValue(town, out int d) ? d : 0;
        public static void KeepDebt(uint town, int debt) { if (debt > 0) debts[town] = debt; else debts.Remove(town); if (world != null) world.Touch(); }

        static readonly Dictionary<uint, int[]> coins = new Dictionary<uint, int[]>();
        public static int[] CoinsOf(uint town) => coins.TryGetValue(town, out int[] c) ? c : null;
        public static void KeepCoins(uint town, int[] c) => coins[town] = c;

        public static float Of(uint town, int person)
        {
            if (!towns.TryGetValue(town, out var notes) || !notes.TryGetValue(person, out Note n)) return 0f;
            float days = (float)Math.Max(0.0, DayNight.Days - n.Day);
            return Mathf.MoveTowards(n.Opinion, 0f, days * 0.03f);
        }

        public static void Keep(uint town, int person, float opinion)
        {
            if (!towns.TryGetValue(town, out var notes)) towns[town] = notes = new Dictionary<int, Note>();
            notes[person] = new Note { Opinion = opinion, Day = DayNight.Days };
            if (world != null) world.Touch();
        }

        static readonly Dictionary<uint, float[]> works = new Dictionary<uint, float[]>();
        public static float[] WorkOf(uint town) => works.TryGetValue(town, out float[] w) ? w : null;
        public static void KeepWork(uint town, float[] w) { works[town] = w; if (world != null) world.Touch(); }
        static float nextTouch;
        /// <summary>Something in a store changed. Saving it now and then is enough.</summary>
        public static void Changed() { if (world == null || Time.time < nextTouch && nextTouch - Time.time < 30f) return; nextTouch = Time.time + 20f; world.Touch(); }

        static void Write()
        {
            foreach (TownLife life in TownLife.Active) if (life.Work != null) { works[life.Town.Seed] = life.Work.Pack(); coins[life.Town.Seed] = life.Work.PackCoins(); if (life.Council != null) councils[life.Town.Seed] = life.Council.Pack(); }
            if (towns.Count == 0 && works.Count == 0 && Purse.Coins == Purse.Start) return;
            using var memory = new MemoryStream();
            using (var file = new BinaryWriter(memory))
            {
                file.Write(towns.Count);
                foreach (var t in towns)
                {
                    file.Write(t.Key);
                    file.Write(t.Value.Count);
                    foreach (var n in t.Value) { file.Write(n.Key); file.Write(n.Value.Opinion); file.Write(n.Value.Day); }
                }
                file.Write(works.Count);
                foreach (var w in works)
                {
                    file.Write(w.Key);
                    file.Write(w.Value.Length);
                    foreach (float f in w.Value) file.Write(f);
                }
                file.Write(Purse.Coins);
                file.Write(coins.Count);
                foreach (var c in coins)
                {
                    file.Write(c.Key);
                    file.Write(c.Value.Length);
                    foreach (int n in c.Value) file.Write(n);
                }
                file.Write(debts.Count);
                foreach (var d in debts) { file.Write(d.Key); file.Write(d.Value); }
                file.Write(books.Count);
                foreach (var k in books) { file.Write(k.Key); k.Value.Write(file); }
                file.Write(Gear.Blade); file.Write(Gear.Armour); file.Write(Gear.Cloak); file.Write(Gear.Boots); file.Write(Gear.Potions);
                file.Write(councils.Count);
                foreach (var c in councils)
                {
                    file.Write(c.Key);
                    file.Write(c.Value.Length);
                    foreach (int n in c.Value) file.Write(n);
                }
            }
            world.SavedPeople = memory.ToArray();
        }
    }
}
