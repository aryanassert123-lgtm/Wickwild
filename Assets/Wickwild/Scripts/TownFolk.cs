using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Wickwild
{
    /// <summary>What happened to one person since the town was first seen.</summary>
    public class Fate
    {
        public int Index, Partner = -1, Home = -1, Mother = -1, Father = -1;
        public bool Dead, Born, Grown;
        public double BornDay;
        public string First = "", Family = "";
        public byte Job;
    }

    /// <summary>The book of a town: who was born, who married, who died. One day is one year of a life.</summary>
    public class Folk
    {
        public double Began;
        public int Day, Next = 1000;
        public readonly Dictionary<int, Fate> Fates = new Dictionary<int, Fate>();
        public readonly List<string> Graves = new List<string>();
        public Fate Of(int index) => Fates.TryGetValue(index, out Fate f) ? f : Fates[index] = new Fate { Index = index };

        public void Write(BinaryWriter b)
        {
            b.Write(Began); b.Write(Day); b.Write(Next); b.Write(Graves.Count);
            foreach (string g in Graves) b.Write(g);
            b.Write(Fates.Count);
            foreach (Fate f in Fates.Values) { b.Write(f.Index); b.Write(f.Partner); b.Write(f.Home); b.Write(f.Mother); b.Write(f.Father); b.Write(f.Dead); b.Write(f.Born); b.Write(f.Grown); b.Write(f.BornDay); b.Write(f.First); b.Write(f.Family); b.Write(f.Job); }
        }
        public static Folk Read(BinaryReader b)
        {
            var folk = new Folk { Began = b.ReadDouble(), Day = b.ReadInt32(), Next = b.ReadInt32() };
            for (int n = b.ReadInt32(); n > 0; n--) folk.Graves.Add(b.ReadString());
            for (int n = b.ReadInt32(); n > 0; n--)
            {
                var f = new Fate { Index = b.ReadInt32(), Partner = b.ReadInt32(), Home = b.ReadInt32(), Mother = b.ReadInt32(), Father = b.ReadInt32(), Dead = b.ReadBoolean(), Born = b.ReadBoolean(), Grown = b.ReadBoolean(), BornDay = b.ReadDouble(), First = b.ReadString(), Family = b.ReadString(), Job = b.ReadByte() };
                folk.Fates[f.Index] = f;
            }
            return folk;
        }
    }

    public partial class TownLife
    {
        public Folk Book { get; private set; }
        public (Person a, Person b) Wedding;
        int wedStage;
        float wedUntil;
        public int Weddings, Births, Deaths;

        float Chance(int index, int day, int what) => (math.hash(new int4(index, day, what, (int)(Town.Seed & 0xffffff))) & 0xffff) / 65536f;

        // ---------------------------------------------------------------- when the town wakes up

        /// <summary>Gives everybody their age, puts the changes of the past in place, and lives the days nobody saw.</summary>
        void Remember()
        {
            Book = TownMemory.BookOf(Town.Seed);
            if (Book == null) TownMemory.KeepBook(Town.Seed, Book = new Folk { Began = DayNight.Days, Day = (int)DayNight.Days });
            Council = new TownCouncil(this);
            var by = new Dictionary<int, Person>();
            foreach (Person p in coming)
            {
                float r = Chance(p.Index, 0, 1);
                p.BornDay = Book.Began - (p.Job == Job.Child ? 3f + r * 11f : p.Job == Job.Elder ? 60f + r * 9f : 18f + r * 36f);
                by[p.Index] = p;
            }
            foreach (Fate f in Book.Fates.Values) if (f.Born && !f.Dead) { Person p = Child(f); coming.Add(p); by[p.Index] = p; }
            foreach (Fate f in Book.Fates.Values)
            {
                if (!by.TryGetValue(f.Index, out Person p)) continue;
                if (f.Dead) { Unlink(p); coming.Remove(p); continue; }
                if (f.Home >= 0 && f.Home < Homes.Count) p.Home = f.Home;
                if (f.Partner >= 0 && by.TryGetValue(f.Partner, out Person q) && !(Book.Fates.TryGetValue(q.Index, out Fate g) && g.Dead)) { p.Partner = q; if (!p.Family.Contains(q)) p.Family.Add(q); }
                foreach (int parent in new[] { f.Mother, f.Father })
                    if (parent >= 0 && by.TryGetValue(parent, out Person m) && coming.Contains(m) && !m.Family.Contains(p)) { m.Family.Add(p); p.Family.Add(m); }
                if (f.Grown) p.GrowUp((Job)f.Job);
            }
            int today = (int)DayNight.Days;
            for (int d = Mathf.Max(Book.Day + 1, today - 60); d <= today; d++) { NewDay(d, coming, false); Council.Daily(coming, false); }
            Book.Day = today;
            foreach (Person p in coming) { p.Look(); SetBed(p, coming); }
            Appoint(coming);
            GivePosts(coming);
        }

        Person Child(Fate f)
        {
            System.Random own = luck;
            luck = new System.Random(f.Index * 7919 ^ (int)(Town.Seed & 0xffffff));
            Person p = Born(Job.Child, Mathf.Clamp(f.Home, 0, Homes.Count - 1), f.Family, 2);
            luck = own;
            p.Index = f.Index;
            p.Name = f.First + " " + f.Family;
            p.BornDay = f.BornDay;
            return p;
        }

        void SetBed(Person p, List<Person> all)
        {
            int n = 0;
            foreach (Person q in all) { if (q == p) break; if (q.Home == p.Home) n++; }
            beds[p] = Mathf.Min(n, 4);
        }

        static void Unlink(Person p)
        {
            foreach (Person q in p.Family) { q.Family.Remove(p); if (q.Partner == p) q.Partner = null; }
            if (p.Partner != null && p.Partner.Partner == p) p.Partner.Partner = null;
        }

        // ---------------------------------------------------------------- one day, one year

        void NewDay(int day, List<Person> all, bool live)
        {
            if (Bandits || Work == null) return;
            int most = Town.Kind == 2 ? 38 : Town.Kind == 3 ? 76 : 138, gone = 0, born = 0;
            foreach (Person p in all.ToArray())
            {
                if (p.Raider || p.Gone) continue;
                double age = day - p.BornDay;
                if (p.Job == Job.Child && age >= 16) { Job job = Missing(all); Fate f = Book.Of(p.Index); f.Grown = true; f.Job = (byte)job; p.GrowUp(job); if (live) Say(p, "I am grown up now!", 4f); }
                else if (age > p.Span && gone < 2 && p.Now != Person.State.Down) { gone++; Dies(p, "died of old age"); if (live) p.Vanish(); else all.Remove(p); }
                else if (live) p.Look();
            }
            if (live) { Appoint(all); GivePosts(all); }
            // Children come to couples who have a bed left.
            foreach (Person p in all.ToArray())
            {
                if (all.Count + born >= most || born >= 3) break;
                if (p.Partner == null || p.Partner.Index < p.Index || p.Raider || day - p.BornDay > 45 || day - p.Partner.BornDay > 45) continue;
                int small = 0, house = 0;
                foreach (Person q in all) if (q.Home == p.Home) { house++; if (q.Job == Job.Child) small++; }
                if (small >= 3 || house >= 5 || Chance(p.Index, day, 2) > 0.16f) continue;
                born++;
                Fate f = Book.Of(Book.Next++);
                f.Born = true;
                f.BornDay = day;
                f.Home = p.Home;
                f.Mother = p.Index;
                f.Father = p.Partner.Index;
                f.Family = p.FamilyName;
                var name = new System.Random(f.Index * 31 ^ (int)(Town.Seed & 0xffff));
                do f.First = TownTalk.FirstName(name); while (p.Family.Exists(q => q.Called == f.First) || p.Called == f.First);
                Person c = Child(f);
                foreach (Person m in new[] { p, p.Partner })
                {
                    foreach (Person s in m.Family) if (s != p && s != p.Partner && s.Job == Job.Child && !c.Family.Contains(s)) { c.Family.Add(s); s.Family.Add(c); }
                    m.Family.Add(c);
                    c.Family.Add(m);
                }
                Births++;
                c.Look();
                all.Add(c);
                if (!live) continue;
                SetBed(c, all);
                c.Begin(this, f.Index, root, fine);
                c.Wakeful(Hour);
                c.Place = Homes[c.Home].In;
                c.Choose(true);
                p.Joy();
                p.Partner.Joy();
                Say(p, $"We have a child! {f.First} is the name!", 4.5f);
            }
            // Love: two who are alone and like each other.
            if (Wedding.a != null || Chance(3, day, 4) > (Town.Kind == 2 ? 0.4f : 0.75f)) return;
            Person one = null, two = null;
            float worth = 0.22f;
            foreach (Person p in all)
            {
                if (!Alone(p, day)) continue;
                foreach (Person q in all)
                {
                    if (q.Index <= p.Index || !Alone(q, day) || q.FamilyName == p.FamilyName || Math.Abs(q.BornDay - p.BornDay) > 14) continue;
                    float w = p.Fond(q) + q.Fond(p) + 0.3f * Chance(p.Index * 3001 + q.Index, day, 5);
                    if (w > worth) { worth = w; one = p; two = q; }
                }
            }
            if (one == null) return;
            if (!live) { Marry(one, two, all); return; }
            Wedding = (one, two);
            wedStage = 0;
            Say(one, $"Today I marry {two.Called}!", 4f);
        }

        static bool Alone(Person p, int day) => p.Partner == null && !p.Raider && !p.Gone && p.Job != Job.Child && p.Job != Job.King && p.Job != Job.Queen && day - p.BornDay < 52;

        void Marry(Person a, Person b, List<Person> all)
        {
            a.Partner = b;
            b.Partner = a;
            if (!a.Family.Contains(b)) a.Family.Add(b);
            if (!b.Family.Contains(a)) b.Family.Add(a);
            // They move together, where there is more room.
            int atA = 0, atB = 0;
            foreach (Person p in all) { if (p.Home == a.Home) atA++; if (p.Home == b.Home) atB++; }
            int home = atA <= atB ? a.Home : b.Home;
            // When both live with others, an empty house is better, as long as one stays free.
            List<int> free = Council != null && atA > 1 && atB > 1 ? Council.ForSale(all) : null;
            if (free != null && free.Count > 1)
            {
                home = free[free.Count - 1];
                int pay = Mathf.Min(a.Coins + b.Coins, Council.Price(home) / 3), fromA = Mathf.Min(a.Coins, pay);
                a.Coins -= fromA;
                b.Coins -= pay - fromA;
                Work.Receive(pay, Entry.Houses);
            }
            a.Home = b.Home = home;
            foreach (var (p, q) in new[] { (a, b), (b, a) }) { Fate f = Book.Of(p.Index); f.Partner = q.Index; f.Home = home; SetBed(p, all); }
            Weddings++;
            TownMemory.Changed();
        }

        /// <summary>The trade in which most hands are missing.</summary>
        Job Missing(List<Person> all)
        {
            Job best = Job.Citizen;
            float least = 1f;
            foreach (var (job, want) in new[] { (Job.Guard, Town.Kind == 4 ? 20f : Town.Kind == 3 ? 6f : 2f), (Job.Farmer, 2f + Town.Kind), (Job.Woodcutter, Town.Kind), (Job.Builder, Town.Kind), (Job.Cook, Town.Kind), (Job.Miner, Town.Kind - 1f), (Job.Hunter, Town.Kind - 1f), (Job.Merchant, Work.Stalls.Count), (Job.Elder, 2f) })
            {
                if (job == Job.Elder) continue;
                int have = 0;
                foreach (Person p in all) if (p.Job == job && !p.Gone) have++;
                if (have / want < least) { least = have / want; best = job; }
            }
            return best;
        }

        /// <summary>Somebody is dead. The family mourns, and there is a new stone among the graves.</summary>
        public void Dies(Person p, string how)
        {
            if (Work == null) return;
            Deaths++;
            Book.Of(p.Index).Dead = true;
            Book.Graves.Add($"{p.Name}\n{TownTalk.JobName(p.Job)}, {how} at {p.Age}");
            if (Wedding.a == p || Wedding.b == p) Wedding = default;
            foreach (Person q in p.Family) q.Mourn(p);
            Unlink(p);
            if (p.Stall != null && p.Stall.Seller == p) p.Stall.Seller = null;
            if (p.ByWick) Law?.Murder(p);
            // The crown goes on: to the partner's or their own grown child, or else to somebody the town trusts.
            if (p.Job == Job.King || p.Job == Job.Queen)
            {
                List<Person> all = All.Count > 0 ? All : coming;
                Person heir = p.Family.Find(q => q.Job != Job.Child && q.Job != Job.King && q.Job != Job.Queen && !q.Gone) ?? all.Find(q => q != p && !q.Raider && !q.Gone && q.Job == Job.Citizen);
                if (heir != null) { Fate f = Book.Of(heir.Index); f.Grown = true; f.Job = (byte)p.Job; heir.GrowUp(p.Job); }
            }
            TownMemory.Changed();
        }

        // ---------------------------------------------------------------- every frame

        void Chronicle()
        {
            if (Work == null || Book == null) return;
            int today = (int)DayNight.Days;
            if (today > Book.Day && Hour > 6.5f) { for (int d = Mathf.Max(Book.Day + 1, today - 20); d <= today; d++) { NewDay(d, All, true); Council.Daily(All, true); } Book.Day = today; }
            Celebrate();
            if (Time.time < nextGrave) return;
            nextGrave = Time.time + 1f;
            int from = Mathf.Max(0, Book.Graves.Count - 16);
            while (stones < Book.Graves.Count - from) { Work.Show("grave", GraveAt(stones), 180f + (stones * 37 % 9 - 4)); stones++; }
            if (reading >= 0) Quiet(GraveAt(reading) + Vector3.up * 1.7f);
            reading = -1;
            for (int i = 0; i < stones; i++) if ((GraveAt(i) - Wick).sqrMagnitude < 2.6f * 2.6f) reading = i;
            if (reading >= 0 && from + reading < Book.Graves.Count) Show(Book.Graves[from + reading], GraveAt(reading) + Vector3.up * 1.7f, 1.5f);
        }
        float nextGrave;
        int stones, reading = -1;

        public Vector3 GraveAt(int i)
        {
            var at = new Vector3(Town.Middle.x + 0.5f, Town.Level, Town.Middle.y + 0.5f);
            return Town.Kind == 2 ? at + new Vector3(19f + i % 4 * 1.9f, 0f, 35f + i / 4 * 2.1f) : at + new Vector3(10f + i * 1.6f, 0f, Town.Kind == 3 ? 55.5f : 86f);
        }

        /// <summary>In the afternoon the two stand on the square, and everybody who has time comes.</summary>
        void Celebrate()
        {
            var (a, b) = Wedding;
            if (a == null) return;
            if (a.Gone || b.Gone || a.Now == Person.State.Down || b.Now == Person.State.Down) { Wedding = default; return; }
            if (wedStage == 0)
            {
                if (Hour > 18f) { Marry(a, b, All); Wedding = default; return; }
                if (Hour < 14.5f || RaidOn || Alarmed || a.Now == Person.State.Sleep || b.Now == Person.State.Sleep) return;
                Vector3 spot = Square + new Vector3(0f, 0f, Town.Kind > 2 ? 6.2f : 4.6f);
                a.GoTo(spot + Vector3.left * 0.45f, 90f, "Idle", 90f, What.Dance);
                b.GoTo(spot + Vector3.right * 0.45f, -90f, "Idle", 90f, What.Dance);
                int n = 0;
                guests.Clear();
                foreach (Person p in All)
                {
                    if (p == a || p == b || p.Raider || p.Now == Person.State.Sleep || p.Job == Job.Guard || n >= 16 && !a.Family.Contains(p) && !b.Family.Contains(p) || (p.Place - spot).sqrMagnitude > 55f * 55f) continue;
                    float turn = (n - 8) * 17f * Mathf.Deg2Rad;
                    Vector3 at = spot + new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn)) * (2.8f + n % 2 * 1.1f);
                    if (!Ways.Open(at)) continue;
                    p.GoTo(at, Mathf.Atan2(spot.x - at.x, spot.z - at.z) * Mathf.Rad2Deg, "Idle", 80f, What.Dance);
                    guests.Add(p);
                    n++;
                }
                wedStage = 1;
                vowed = false; // the last wedding may have been broken off
                wedUntil = Time.time + 75f;
                if ((Wick - Square).sqrMagnitude < 60f * 60f) LawPanel.Tell($"{a.Called} and {b.Called} marry on the square", 4.5f);
                return;
            }
            bool there = a.Now == Person.State.Act && b.Now == Person.State.Act && (a.Place - b.Place).sqrMagnitude < 3f;
            if (wedStage == 1 && (there || Time.time > wedUntil))
            {
                wedStage = 2;
                wedUntil = Time.time + 6f;
                Say(a, $"{b.Called}, with you for all my years.", 5f);
            }
            else if (wedStage == 2 && Time.time > wedUntil - 3f && !vowed) { vowed = true; Say(b, "And I with you!", 4f); }
            else if (wedStage == 2 && Time.time > wedUntil)
            {
                Marry(a, b, All);
                a.Joy();
                b.Joy();
                Creatures.Around?.Hearts((a.Place + b.Place) * 0.5f + Vector3.up * 1.6f, false);
                foreach (Person p in guests) if (p.Now == Person.State.Act && p.Doing == What.Dance) p.GoTo(p.Place, p.Yaw, "Cheer", 9f, What.Dance);
                if (guests.Count > 0) Say(guests[0], $"Long live {a.Called} and {b.Called}!", 4f);
                guests.Clear();
                vowed = false;
                Wedding = default;
            }
        }
        readonly List<Person> guests = new List<Person>();
        bool vowed;
    }

    public partial class Person
    {
        /// <summary>The day of birth. One day is one year.</summary>
        public double BornDay;
        public int Age => Mathf.Max(0, (int)(DayNight.Days - BornDay));
        /// <summary>How old they can get.</summary>
        public float Span => 64f + (float)((uint)Index * 2654435761u >> 12 & 1023u) / 1023f * 20f;
        Color hair;
        bool known;

        /// <summary>Children grow, and hair turns grey.</summary>
        public void Look()
        {
            if (!known) { known = true; hair = Colours[2]; }
            if (Job == Job.Child) { Size = Mathf.Lerp(0.40f, 0.82f, Age / 16f); HeadSize = Mathf.Lerp(1.34f, 1.08f, Age / 16f); }
            else if (Job != Job.Elder)
            {
                Color grey = new Color(0.86f, 0.86f, 0.89f);
                Colours[2] = Color.Lerp(hair, grey, Mathf.InverseLerp(48f, 64f, Age) * 0.9f);
                if (Age > 60) Pace = Mathf.Min(Pace, 1.05f);
            }
            form.x = HeadSize;
            dirty = true;
            if (body != null) body.localScale = new Vector3(Wide.x, Wide.y, Wide.x) * (PeopleForge.Scale * Size);
        }

        /// <summary>A child is grown and takes up a trade. Also when somebody is crowned.</summary>
        public void GrowUp(Job job)
        {
            bool small = Job == Job.Child;
            Job = job;
            string[] w = Bare.Split('/');
            if (small)
            {
                float r = ((uint)Index * 40503u >> 4 & 255u) / 255f;
                Size = 0.94f + r * 0.12f;
                HeadSize = 1f;
                Pace = 1.35f + r * 0.35f;
                ToBed = 21f + r * 1.8f;
            }
            if (job == Job.King || job == Job.Queen) { Bare = $"{w[0]}/{w[1]}/Crown/Knight Cape"; Colours[5] = job == Job.King ? new Color(0.70f, 0.14f, 0.24f) : new Color(0.42f, 0.23f, 0.61f); Name = $"{Called} of {Life?.Name ?? FamilyName}"; }
            Tooled = job == Job.Guard ? "Knight/Knight Head/Knight Helmet/Knight Cape/1H_Sword/Rectangle_Shield" : Bare;
            if (job == Job.Guard) { Bare = "Knight/Knight Head//"; NightShift = (Index & 1) == 1; }
            Health = MostHealth;
            wasHands = null; // new clothes
            shape = null;
            Look();
        }

        public void Joy() { shock = 0.6f; nextFeel = 0f; if (Life != null) Emote(); }
        public void Mourn(Person p)
        {
            shock = -0.9f;
            nextFeel = 0f;
            if (Life != null && (Now == State.Idle || Now == State.Act && !onChore)) Life.Say(this, $"{p.Called} ... I cannot believe it.", 4f);
        }

        /// <summary>The town asks somebody to be somewhere.</summary>
        public void GoTo(Vector3 at, float yaw, string act, float seconds, What why)
        {
            if (Now == State.Down || Now == State.Flee || Gone) return;
            Free();
            next = why;
            walk = Pace * 1.3f;
            float keep = walk;
            Go(at, yaw, act, 1f, seconds);
            walk = keep;
        }
    }
}
