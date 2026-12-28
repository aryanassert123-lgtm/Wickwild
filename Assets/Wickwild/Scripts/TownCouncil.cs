using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>What the coins of a town came in for, or went out for.</summary>
    public enum Entry : byte { Sales, Tax, Toll, Fines, Houses, Work, Guards, Goods, Lost }

    /// <summary>
    /// Those who run a town: they take taxes, pay the guards, buy what is missing, hire, and keep the list of the houses.
    /// Everything they show is counted from the real people, stores and coins of the town.
    /// </summary>
    public class TownCouncil
    {
        public static readonly string[] Names = { "Sold goods", "Taxes", "Gate toll", "Fines", "Houses sold", "Wages", "Guards", "Goods bought", "Stolen or lost" };
        public static readonly string[] Levels = { "low", "normal", "high" };
        public const int Lines = 9;

        readonly TownLife life;
        public readonly int[] Today = new int[Lines], Before = new int[Lines];
        /// <summary>0 low, 1 normal, 2 high.</summary>
        public int Level = 1;
        /// <summary>The houses of Wick, and whether each of them is let to a family.</summary>
        public readonly Dictionary<int, bool> Mine = new Dictionary<int, bool>();
        /// <summary>Rent that waits for Wick, and tax Wick owes for the houses.</summary>
        public int Rent, Due;
        public int Checked = -1; // the day on which Wick was last looked at in the gate
        public int Unpaid, Hired, Inspected, Moved;

        public TownCouncil(TownLife town)
        {
            life = town;
            int[] kept = TownMemory.CouncilOf(town.Town.Seed);
            if (kept == null || kept.Length < 7 + Lines * 2) return;
            Level = Mathf.Clamp(kept[1], 0, 2); Rent = kept[2]; Due = kept[3]; Checked = kept[4]; Hired = kept[5];
            for (int i = 0; i < Lines; i++) { Today[i] = kept[6 + i]; Before[i] = kept[6 + Lines + i]; }
            for (int i = 6 + Lines * 2 + 1; i + 1 < kept.Length; i += 2) if (kept[i] < town.Homes.Count) Mine[kept[i]] = kept[i + 1] == 1;
        }

        public int[] Pack()
        {
            var kept = new List<int> { 1, Level, Rent, Due, Checked, Hired };
            kept.AddRange(Today);
            kept.AddRange(Before);
            kept.Add(Mine.Count);
            foreach (var m in Mine) { kept.Add(m.Key); kept.Add(m.Value ? 1 : 0); }
            return kept.ToArray();
        }

        // ---------------------------------------------------------------- houses

        /// <summary>Close to the square is dear, close to the wall is cheap.</summary>
        public int Price(int home)
        {
            float far = (life.Homes[home].In - life.Square).magnitude, wide = life.Town.Kind == 4 ? 80f : life.Town.Kind == 3 ? 50f : 32f;
            int most = life.Town.Kind == 4 ? 130 : life.Town.Kind == 3 ? 90 : 55;
            return Mathf.RoundToInt(most * Mathf.Lerp(1.4f, 0.7f, far / wide) / 5f) * 5;
        }
        public int TaxOf(int home) => Mathf.Max(1, Mathf.RoundToInt(Price(home) * (Level == 0 ? 0.01f : Level == 1 ? 0.02f : 0.035f)));
        public int RentOf(int home) => Mathf.Max(3, Price(home) / 15);

        public List<Person> Living(int home, List<Person> all = null) => (all ?? life.All).FindAll(p => p.Home == home && !p.Gone && !p.Raider);
        public bool Empty(int home, List<Person> all = null) => !Mine.ContainsKey(home) && !(all ?? life.All).Exists(p => p.Home == home && !p.Gone && !p.Raider);
        public List<int> ForSale(List<Person> all = null)
        {
            var free = new List<int>();
            for (int i = 0; i < life.Homes.Count; i++) if (Empty(i, all)) free.Add(i);
            return free;
        }

        public bool Buy(int home, out string why)
        {
            int price = Price(home);
            why = !Empty(home) ? "Somebody lives there" : life.Law != null && life.Law.Wanted ? "Not while the guards look for you" : Purse.Coins < price ? "Not enough coins" : "";
            if (why != "" || !Purse.Pay(price)) return false;
            life.Work.Receive(price, Entry.Houses);
            Mine[home] = false;
            TownMemory.Changed();
            return true;
        }

        /// <summary>The town takes a house back for less than it cost.</summary>
        public void Sell(int home)
        {
            if (!Mine.ContainsKey(home)) return;
            Purse.Add(life.Work.Robbed(Price(home) * 7 / 10, Entry.Houses));
            Mine.Remove(home);
            TownMemory.Changed();
        }

        /// <summary>The family with the least room moves in and pays rent. False when nobody wants to move.</summary>
        public bool Let(int home)
        {
            if (!Mine.ContainsKey(home)) return false;
            int from = -1, most = 0;
            for (int i = 0; i < life.Homes.Count; i++)
            {
                if (Mine.ContainsKey(i)) continue;
                List<Person> there = Living(i);
                if (there.Count <= most || there.Exists(p => p.Job is Job.King or Job.Queen) || !there.Exists(p => p.Job != Job.Child && p.Coins >= RentOf(home))) continue;
                most = there.Count;
                from = i;
            }
            if (from < 0) return false;
            foreach (Person p in Living(from)) life.MoveTo(p, home, life.All);
            Mine[home] = true;
            Moved++;
            TownMemory.Changed();
            return true;
        }

        /// <summary>The family finds something else, if there is an empty house.</summary>
        public bool Unlet(int home)
        {
            List<int> free = ForSale();
            if (free.Count == 0) return false;
            foreach (Person p in Living(home)) life.MoveTo(p, free[0], life.All);
            Mine[home] = false;
            TownMemory.Changed();
            return true;
        }

        /// <summary>When Wick comes: rent is handed over, tax is taken from it.</summary>
        public void Settle()
        {
            if (Rent == 0 && Due == 0) return;
            int paid = Mathf.Min(Due, Rent);
            Rent -= paid;
            Due -= paid;
            int more = Mathf.Min(Due, Purse.Coins);
            if (more > 0) { Purse.Pay(more); Due -= more; }
            life.Work.Receive(paid + more, Entry.Tax);
            if (Rent > 0) Purse.Add(Rent);
            LawPanel.Tell(Rent > 0 ? $"Rent from {life.Name}: {Rent} coins" : $"House tax in {life.Name}: {paid + more} coins", 3.5f);
            Rent = 0;
            TownMemory.Changed();
        }

        // ---------------------------------------------------------------- one day

        /// <summary>The accounts of a day. For days nobody saw, only the chest of the town is counted.</summary>
        public void Daily(List<Person> all, bool live)
        {
            TownWork work = life.Work;
            Array.Copy(Today, Before, Lines);
            Array.Clear(Today, 0, Lines);
            Inspected = 0;
            Unpaid = 0;
            // The house tax. The one with the fullest purse pays for all who live there.
            for (int h = 0; h < life.Homes.Count; h++)
            {
                bool mine = Mine.TryGetValue(h, out bool let);
                int tax = TaxOf(h);
                List<Person> there = Living(h, all);
                Person pays = null;
                foreach (Person p in there) if (p.Job != Job.Child && (pays == null || p.Coins > pays.Coins)) pays = p;
                if (mine)
                {
                    Due += tax;
                    if (!let || pays == null) { Mine[h] = false; continue; }
                    int rent = live ? Mathf.Min(RentOf(h), pays.Coins) : RentOf(h);
                    if (live) pays.Coins -= rent;
                    Rent += rent;
                    continue;
                }
                if (pays == null) continue;
                if (!live) work.Receive(tax, Entry.Tax);
                else if (pays.Coins < tax + 2) Unpaid++;
                else { pays.Coins -= tax; work.Receive(tax, Entry.Tax); }
            }
            // Whoever sells pays a part of what they earned.
            foreach (Plot s in work.Stalls)
            {
                int part = !live ? 1 + Level : s.Seller == null ? 0 : Mathf.Max(0, s.Seller.Coins - 10) * (1 + Level) / 14;
                if (live && s.Seller != null) s.Seller.Coins -= part;
                work.Receive(part, Entry.Tax);
            }
            // The guards.
            foreach (Person p in all)
            {
                if (p.Job != Job.Guard || p.Gone) continue;
                if (live && work.Treasury < 3) { p.Stir(-0.5f); continue; }
                if (live) work.Pay(p, 3); else work.Robbed(3, Entry.Guards);
            }
            // Houses of Wick for which nobody pays go back to the town.
            if (Due > 60 && Mine.Count > 0)
            {
                int lost = -1;
                foreach (int h in Mine.Keys) lost = h;
                Mine.Remove(lost);
                Due = 0;
                if (live) LawPanel.Tell($"{life.Name} took a house back: the tax was not paid", 4.5f);
            }
            Decide(all, live);
            TownMemory.Changed();
        }

        void Decide(List<Person> all, bool live)
        {
            TownWork work = life.Work;
            float full = work.Treasury / (160f * life.Town.Kind * life.Town.Kind);
            int was = Level;
            Level = full < 0.45f ? 2 : full > 1.25f ? 0 : 1;
            if (live && Level != 1) foreach (Person p in all) if (p.Job != Job.Child) p.Stir(Level == 2 ? -0.12f : 0.08f);
            Person speaker = all.Find(p => p.Job == Job.Steward && !p.Gone) ?? all.Find(p => p.Job == Job.Elder);
            if (live && Level != was && speaker != null) life.Say(speaker, Level == 2 ? "The chest is almost empty. The tax must go up!" : Level == 0 ? "The chest is full. The tax goes down!" : "The tax is as it always was.", 4f);
            // A guard who died or grew old is replaced.
            int guards = 0, want = life.Town.Kind == 4 ? 20 : life.Town.Kind == 3 ? 6 : 2;
            foreach (Person p in all) if (p.Job == Job.Guard && !p.Gone) guards++;
            Person recruit = guards < want && full > 0.3f ? all.Find(p => p.Job == Job.Citizen && !p.Gone && p.Age < 45 && (p.Now is Person.State.Idle or Person.State.Act or Person.State.Walk or Person.State.Sleep)) : null;
            if (recruit != null) { life.Enlist(recruit); Hired++; if (live) life.Say(recruit, "I will guard this town.", 4f); }
            // What is badly missing is bought from other towns. It arrives outside, and the carts bring it in.
            for (int g = 1; g <= 5; g++)
            {
                if (g == (int)Good.Meals || work.Have[g] > work.Want[g] * 0.3f || full < 0.4f) continue;
                int price = 60;
                if (work.Treasury < price + 100) break;
                work.Robbed(price, Entry.Goods);
                if (work.HasDepot) work.Outside[g] += 10f; else work.Have[g] += 10f;
                break;
            }
        }

        public string Gossip() => Level == 2 ? "The tax is high now. I turn every coin twice." : Unpaid > 6 ? $"{Unpaid} houses could not pay the tax today." : Level == 0 ? "Low taxes! The council does well." : Hired > 0 ? "The council took on new guards. I sleep better." : $"There are {ForSale().Count} empty houses here, if you look for one.";
    }

    public partial class TownWork
    {
        void Note(Entry e, int coins) { if (life.Council != null) life.Council.Today[(int)e] += coins; }
    }

    public partial class TownLife
    {
        /// <summary>Who runs the town. Camps have none.</summary>
        public TownCouncil Council { get; private set; }
        public Vector3 Desk { get; private set; }

        /// <summary>Many hours went by in a few seconds. Everybody is where they would be now.</summary>
        public void Later() { foreach (Person p in All) p.Skip(); }

        public void MoveTo(Person p, int home, List<Person> all)
        {
            p.Home = home;
            Book.Of(p.Index).Home = home;
            SetBed(p, all);
        }

        /// <summary>Two places in front of the barracks where guards train.</summary>
        public Vector3 Yard(int i, out float yaw) { yaw = yardYaw; return Barracks + yardSide * (i == 0 ? -1.4f : 1.4f); }
        float yardYaw;
        Vector3 yardSide;

        public void Enlist(Person p)
        {
            Fate f = Book.Of(p.Index);
            f.Grown = true;
            f.Job = (byte)Job.Guard;
            p.GrowUp(Job.Guard);
            GivePosts(All.Count > 0 ? All : coming);
        }

        // ---------------------------------------------------------------- the gate

        Person checker;
        int checkStage;
        float checkAt, nextCheck, checkRest;
        readonly Dictionary<Person, float> passed = new Dictionary<Person, float>();

        /// <summary>The guards in the gates look at who comes in. Once a day is enough for Wick.</summary>
        void Gates()
        {
            if (Council == null || Law == null || Time.time < nextCheck) return;
            nextCheck = Time.time + 0.3f;
            foreach (Person p in All)
            {
                // Those who bring goods are looked at too.
                if (p.Freight == 0 || p.Now != Person.State.Walk || passed.TryGetValue(p, out float t) && Time.time < t) continue;
                Person at = Sentry(p.Place, 6f);
                if (at == null) continue;
                passed[p] = Time.time + 60f;
                Council.Inspected++;
                Say(at, $"{p.Freight} pieces for the warehouse. Go on, {p.Called}.", 3f);
            }
            bool quiet = !Law.Wanted && !Law.Jailing && !RaidOn && !Alarmed && !WickFlies && !Body.Vitals.Dead;
            if (checker == null)
            {
                if (!quiet || Council.Checked == (int)DayNight.Days || Time.time < checkRest) return;
                checker = Sentry(Wick, 6.5f);
                if (checker == null) return;
                checkStage = 0;
                checkAt = Time.time + 2.6f;
                checker.Halt(Mood(WickArmed), 7f);
                return;
            }
            float far = (checker.Place - Wick).magnitude;
            if (!quiet || checker.Now != Person.State.Idle) { checker = null; checkRest = Time.time + 6f; return; }
            if (far > 10f)
            {
                Say(checker, "Hey! I was not done with you!", 3f);
                checker.Think(checker.Opinion - 0.06f, true);
                checker = null;
                checkRest = Time.time + 20f;
                return;
            }
            if (Time.time < checkAt) return;
            if (checkStage++ == 0)
            {
                Council.Checked = (int)DayNight.Days;
                Council.Inspected++;
                if (Law.Unseen > 0) { Law.Found(checker); checker = null; return; }
                Say(checker, $"All in order. Welcome to {Name}.", 2.8f);
                checkAt = Time.time + 2.9f;
                return;
            }
            Good g = Work.Scarce(false);
            Say(checker, HasHall && !Seen(Council) ? "The city hall can sell you a house." : g != Good.None ? $"We need {TownWork.Word(g)}. The market pays well." : "Keep your blade down, and we will be friends.", 3.4f);
            checker = null;

            static string Mood(bool armed) => armed ? "Halt! Put that weapon away first!" : "Halt! Let me see your bag.";
            static bool Seen(TownCouncil c) => c.Mine.Count > 0;
        }

        /// <summary>An awake guard at a post close to a place.</summary>
        public Person Sentry(Vector3 at, float far)
        {
            Person best = null;
            foreach (Person p in All)
            {
                if (p.Job != Job.Guard || p.Post == null || p.Now != Person.State.Act || p.Doing != What.Watch) continue;
                float d = (p.Place - at).magnitude;
                if (d < far) { far = d; best = p; }
            }
            return best;
        }

        /// <summary>A trader pays before the cart goes in.</summary>
        public int Toll(int worth)
        {
            int toll = Mathf.Max(1, worth / 10);
            Work.Receive(toll, Entry.Toll);
            Council.Inspected++;
            return toll;
        }

        // ---------------------------------------------------------------- outside the walls

        public int Outriders { get { int n = 0; foreach (Person p in All) if (p.Chore != null && p.Chore.Do == Task.Patrol && p.Chore.Slot >= 100) n++; return n; } }

        /// <summary>By the fields, the depot, the mine and the forest.</summary>
        public bool RoundOut(int i, System.Random chance, out Vector3 at, out float outward)
        {
            var (o, a) = (i % 4) switch { 0 => (18, 6), 1 => (44, 8), 2 => (50, -11), _ => (20, -8) };
            Unity.Mathematics.int2 d = Town.Turn(Town.Radius + o, a), ahead = Town.Turn(1, 0);
            at = new Vector3(Town.Middle.x + d.x + 0.5f, Town.Level, Town.Middle.y + d.y + 0.5f);
            outward = Mathf.Atan2(ahead.x, ahead.y) * Mathf.Rad2Deg;
            return Ways.Open(at) || Ways.Somewhere(chance, at, 7f, out at);
        }

        // ---------------------------------------------------------------- signs at the houses

        readonly Dictionary<int, GameObject> signs = new Dictionary<int, GameObject>();
        float nextSigns;
        float sleeping = -1f, sleepHours;
        const float Night = 4f;
        public bool WickSleeps => sleeping >= 0f;

        public Vector3 SignAt(int home)
        {
            House h = Homes[home];
            Vector3 side = Vector3.Cross(Vector3.up, (h.Out - h.In).normalized);
            foreach (float s in new[] { 1.5f, -1.5f }) if (Ways.Open(h.Out + side * s)) return h.Out + side * s;
            return h.Out + side * 1.5f;
        }

        void Signs()
        {
            if (Council == null) return;
            if (sleeping >= 0f)
            {
                float part = Mathf.Min(Time.deltaTime, Night - sleeping);
                sleeping += Time.deltaTime;
                if (day != null) day.Pass(sleepHours * part / Night);
                if (sleeping >= Night) { sleeping = -1f; Later(); Body.Vitals.Heal(100f); LawPanel.Tell("Good morning!", 2.5f); }
            }
            if (Time.time < nextSigns) return;
            nextSigns = Time.time + 0.5f;
            if (Town.Outside(new Unity.Mathematics.float2(Wick.x, Wick.z)) < 4f) Council.Settle();
            for (int i = 0; i < Homes.Count; i++)
            {
                bool mine = Council.Mine.TryGetValue(i, out bool let), show = mine || Council.Empty(i);
                if (show != signs.ContainsKey(i))
                {
                    if (show) { Vector3 to = Homes[i].Out - Homes[i].In; signs[i] = Work.Show("house sign", SignAt(i), Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg); }
                    else { UnityEngine.Object.Destroy(signs[i]); signs.Remove(i); }
                }
                if (!show) continue;
                Vector3 at = SignAt(i);
                if ((at - Wick).sqrMagnitude < 6f * 6f) Show(mine ? let ? "Your house\nlet to a family" : "Your house" : $"For sale\n{Council.Price(i)} coins", at + Vector3.up * 2.1f, 0.7f);
            }
        }

        /// <summary>The house sign Wick looks at.</summary>
        public static TownLife SignSeen(Vector3 eye, Vector3 look, Vector3 feet, out int home)
        {
            home = -1;
            TownLife found = null;
            float best = 0.7f;
            foreach (TownLife life in Active)
                foreach (int i in life.signs.Keys)
                {
                    Vector3 at = life.SignAt(i) + Vector3.up * 1.0f;
                    if ((at - feet).sqrMagnitude > 3.6f * 3.6f) continue;
                    float along = Vector3.Dot(at - eye, look), off = (at - eye - look * along).magnitude;
                    if (along < 0.3f || off >= best) continue;
                    best = off;
                    home = i;
                    found = life;
                }
            return found;
        }

        public void SleepHere(int home)
        {
            if (WickSleeps || !Council.Mine.ContainsKey(home)) return;
            sleepHours = Mathf.Repeat(7f - Hour, 24f);
            sleeping = 0f;
            Body.JumpTo(Homes[home].In + Vector3.up * 0.15f);
            LawPanel.Tell("You sleep until the morning ...", Night);
        }
    }

    public partial class Person
    {
        public void Skip()
        {
            if (Now is State.Down or State.Fight or State.Flee or State.Hurt || Gone || Raider) return;
            SetDown();
            Free();
            if (partner != null) { partner.partner = null; partner = null; }
            EndChore();
            Choose(true);
            Place.y = Life.FloorAt(Place);
        }

        /// <summary>News that make glad or sad.</summary>
        public void Stir(float by) => shock = Mathf.Clamp(shock + by, -0.9f, 0.6f);

        /// <summary>Stops, turns to Wick and says something. Afterwards back to the post.</summary>
        public void Halt(string words, float seconds)
        {
            Free();
            Rest(seconds);
            until = Time.time + seconds;
            turning = Life.Wick;
            Life.Say(this, words, 3f);
        }

        // ---------------------------------------------------------------- the city hall

        /// <summary>The steward and the clerks sit in the hall. The steward also goes and counts what they write down.</summary>
        bool Office(float seconds)
        {
            if (!Life.HasHall) return StartWork();
            EndChore();
            Free();
            next = What.Work;
            if (Job == Job.Steward && luck.Next(3) == 0)
            {
                Vector3 pile = Life.Work.PileAt((Good)(1 + luck.Next(5)), Index, out float yaw);
                Good low = Life.Work.Scarce(false);
                Go(pile, yaw, "Interact", 0.7f, 9f);
                if (low != Good.None) { Life.Work.Order(low); Life.Say(this, $"Only a little {TownWork.Word(low)} left. I write it down.", 3.4f); }
                return true;
            }
            Vector3 at = Life.Desk + (Job == Job.Steward ? Vector3.zero : Quaternion.Euler(0f, 90f * (Index % 4), 0f) * Vector3.right * 0.9f);
            if (!Life.Ways.Open(at)) at = Life.Hall;
            Vector3 door = Life.Hall - at;
            Go(at, Mathf.Atan2(door.x, door.z) * Mathf.Rad2Deg, luck.Next(3) == 0 ? "Interact" : "Idle", 0.7f, seconds * 2f);
            return true;
        }

        /// <summary>Waits as long as Wick reads.</summary>
        public void Listen() { if (Now is State.Idle or State.Act) { until = Mathf.Max(until, Time.time + 1f); if (Now == State.Idle) turning = Life.Wick; } }

        // ---------------------------------------------------------------- the yard of the barracks

        bool Drill()
        {
            if (Life.Barracks == Vector3.zero) return false;
            Pause(new Chore { Do = Task.Drill, Slot = Index % 2, Why = "A blade that rests gets rusty." });
            paused = null;
            if (Drilling()) return true;
            EndChore();
            return false;
        }

        bool Drilling()
        {
            if (chore.Phase >= 4) return false;
            Set(Life.Yard(chore.Slot, out float yaw), yaw, chore.Phase % 2 == 0 ? "1H_Melee_Attack_Chop" : "Blocking", 5f, "");
            return true;
        }
    }
}
