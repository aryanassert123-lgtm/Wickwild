using System;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// The law of one town. A deed only counts when somebody saw it. What Wick owes is remembered by the town until it is
    /// paid, or until the time in jail is over.
    /// </summary>
    public class TownLaw
    {
        readonly TownLife life;
        readonly BlockWorld world;
        DayNight day;
        WickController wick;

        public TownLaw(TownLife town, BlockWorld blocks) { life = town; world = blocks; }

        /// <summary>What Wick owes this town, in coins.</summary>
        public int Debt { get => TownMemory.DebtOf(life.Town.Seed); private set => TownMemory.KeepDebt(life.Town.Seed, value); }
        public bool Wanted => Debt > 0 && !Jailing;
        public bool Resisting => Time.time < resistUntil;
        /// <summary>How many guards are after Wick or a thief, and how many others help them.</summary>
        public int Officers => Count(Task.Arrest);
        public int Helpers => Count(Task.Brawl);
        int Count(Task what) { int n = 0; foreach (Person p in life.All) if (p.Chore != null && p.Chore.Do == what && p.Now == Person.State.Fight) n++; return n; }
        public int Thefts, Blows, Unseen;
        public Vector3? Cell;
        /// <summary>One of their own who was seen stealing.</summary>
        public Person Suspect;
        float shoutAgain, cryUntil, resistUntil, jailed = -1f, askAgain;
        int fled;
        public bool Jailing => jailed >= 0f;
        public int Hours => Mathf.Clamp(Debt / 3, 4, 20);

        // ---------------------------------------------------------------- who saw it

        /// <summary>Somebody who is awake, looks that way, and has nothing in between.</summary>
        public Person See(Vector3 at, Person but = null)
        {
            Person best = null;
            float least = 17f;
            foreach (Person p in life.All)
            {
                if (p == but || p.Raider || p.Now == Person.State.Sleep || p.Now == Person.State.Down) continue;
                Vector3 to = at - p.Place;
                float far = to.magnitude;
                if (far >= least || Mathf.Abs(to.y) > 6f) continue;
                if (far > 3.5f && Vector3.Angle(Quaternion.Euler(0f, p.Yaw, 0f) * Vector3.forward, new Vector3(to.x, 0f, to.z)) > 85f) continue;
                if (!world.Free(p.Place + Vector3.up * 1.3f, at + Vector3.up * 1.2f)) continue;
                least = far;
                best = p;
            }
            return best;
        }

        /// <summary>Wick hit somebody. In the middle of a fight with a beast it was an accident.</summary>
        public void Blow(Person victim)
        {
            if (life.Alarmed || life.RaidOn || Jailing) return;
            Blows++;
            // In the middle of a fight every further blow counts less.
            Owe(Debt > 0 && (Officers > 0 || Resisting) ? 4 : victim.Job == Job.Child ? 30 : victim.Job == Job.Guard ? 18 : 12, victim, victim.Job == Job.Guard ? "You dare!" : "Guards! Help!");
            // As long as Wick goes on hitting they fight back. A few quiet seconds, and they talk again.
            if (victim.Job == Job.Guard || Officers > 0) resistUntil = Mathf.Max(resistUntil, Time.time + 2.2f);
        }

        /// <summary>Somebody died by the hand of Wick.</summary>
        public void Murder(Person victim)
        {
            Blows++;
            Debt = Mathf.Min(300, Debt + 90);
            cryUntil = Time.time + 60f;
            resistUntil = Mathf.Max(resistUntil, Time.time + 2.2f);
            foreach (Person p in life.All) if (!p.Raider) p.Think(p.Opinion - 0.35f, true);
        }

        /// <summary>A guard in the gate finds what was taken in secret.</summary>
        public void Found(Person guard) { int n = Unseen; Unseen = 0; Owe(n * 8, guard, "These goods carry our mark. Thief!"); }

        void Owe(int coins, Person seenBy, string shout)
        {
            Debt = Mathf.Min(300, Debt + coins);
            cryUntil = Time.time + 40f;
            if (seenBy == null) return;
            if (Time.time > shoutAgain) { shoutAgain = Time.time + 3f; life.Say(seenBy, shout, 3f); }
            seenBy.Think(seenBy.Opinion - 0.2f, true);
        }

        /// <summary>Does this guard have to do something about Wick?</summary>
        public bool Calls(Person guard, float far) => Wanted && Officers < 8 && (far < 130f && Time.time < cryUntil || far < 20f && See(life.Wick) != null);

        // ---------------------------------------------------------------- stealing

        /// <summary>The goods Wick looks at and could take, from the store or from a counter.</summary>
        public static TownLaw Loot(Vector3 eye, Vector3 look, Vector3 feet, out Good good, out Plot stall)
        {
            good = Good.None;
            stall = null;
            foreach (TownLife life in TownLife.Active)
            {
                if (life.Law == null || life.Work == null) continue;
                float best = 0.5f;
                for (int g = 1; g <= 4; g++)
                    if (life.Work.Have[g] >= 1f && Near(life.Work.PileMiddle((Good)g), ref best)) good = (Good)g;
                foreach (Plot s in life.Work.Stalls)
                    if (s.Shelf > 0 && Near(s.At + Vector3.up * 1.05f, ref best)) { good = Good.Crops; stall = s; }
                if (good != Good.None) return life.Law;
            }
            return null;

            bool Near(Vector3 at, ref float best)
            {
                if ((at - feet).sqrMagnitude > 3.4f * 3.4f) return false;
                float along = Vector3.Dot(at - eye, look);
                if (along < 0.3f) return false;
                float off = (at - eye - look * along).magnitude;
                if (off >= best) return false;
                best = off;
                return true;
            }
        }

        public void Take(BlockTool tool, Good good, Plot stall)
        {
            Block block = Array.Find(TownWork.Shelf, s => s.good == good).block;
            if (stall != null)
            {
                int i = Array.FindIndex(stall.Stock, n => n > 0);
                stall.Stock[i]--;
                Ware w = life.Work.WaresOf(stall)[i];
                if (w.Block != Block.Air) block = w.Block; else { block = Block.Air; w.Use?.Invoke(life.Body.Vitals); }
            }
            else if (!life.Work.Spend(good, 1f)) return;
            if (block != Block.Air) tool.Collect(block, 1);
            Thefts++;
            Person witness = stall != null && stall.Selling ? stall.Seller : See(life.Wick);
            if (witness == null) { Unseen++; return; }
            Owe(life.Work.Asks(good) * 3, witness, witness.Job == Job.Guard ? "Stop, thief!" : "Thief! Guards!");
        }

        /// <summary>One of the town took something. If it was seen, the guards want a word.</summary>
        public void Accuse(Person thief)
        {
            Person witness = See(thief.Place, thief);
            if (witness == null) return;
            life.Say(witness, $"{thief.Called}! That is not yours!", 3f);
            Suspect = thief;
        }

        // ---------------------------------------------------------------- paying for it

        public void Ask(Person guard)
        {
            if (Time.time < askAgain || Resisting || Jailing || LawPanel.Open) return;
            LawPanel.Ask(this, life, guard);
        }
        public void PayFine()
        {
            int due = Debt;
            if (!Purse.Pay(due)) return;
            life.Work.Receive(due);
            Clear();
        }
        public void Resist() { resistUntil = Time.time + 60f; cryUntil = Time.time + 60f; }
        /// <summary>Wick walked away from the guards. Twice is once too often.</summary>
        public void Fled() { askAgain = Time.time + 3f; cryUntil = Time.time + 40f; if (++fled >= 2) Resist(); }
        void Clear() { Debt = 0; cryUntil = resistUntil = 0f; fled = 0; }

        int hours;
        public void Jail()
        {
            if (Jailing || Cell == null || wick == null) return;
            hours = Hours;
            jailed = 0f;
            resistUntil = 0f;
            LawPanel.Close();
            ShopPanel.Close();
            WickController.Flying = false;
            wick.JumpTo(Cell.Value + Vector3.up * 0.15f);
            LawPanel.Tell($"{hours} hours in the jail of {life.Name}", Sentence);
        }
        const float Sentence = 7f; // seconds in which the hours go by

        public void Step(float dt, WickController hero)
        {
            wick = hero;
            // Whoever lies wounded or is dead cannot be arrested: that would make them stand up again.
            if (Suspect != null && (Suspect.Gone || Suspect.Now is Person.State.Sleep or Person.State.Down || Suspect.Life != life)) Suspect = null;
            if (!Jailing) return;
            if (day == null) day = UnityEngine.Object.FindAnyObjectByType<DayNight>();
            float part = Mathf.Min(dt, Sentence - jailed);
            jailed += dt;
            if (day != null) day.Pass(hours * part / Sentence);
            if (jailed < Sentence) return;
            jailed = -1f;
            life.Later();
            Clear();
            wick.JumpTo(Cell.Value + new Vector3(0f, 0.1f, -2.7f));
            LawPanel.Tell("You are free. Stay out of trouble!", 3.5f);
        }
    }

    public partial class Person
    {
        // ---------------------------------------------------------------- guards and the law

        void Arrest()
        {
            TownLaw law = Life.Law;
            SetDown();
            Free();
            if (partner != null) { partner.partner = null; partner = null; }
            Person suspect = law.Wanted ? null : law.Suspect;
            Pause(new Chore { Do = Task.Arrest, Suspect = suspect, Why = "Nobody steals or fights in my town." });
            Life.Say(this, suspect != null ? $"{suspect.Called}! Stop!" : "Halt! In the name of the law!", 2.6f);
            if (!EnterFight()) { EndChore(); Rest(1f); }
        }

        /// <summary>Pays, is ashamed, and sits down for a moment.</summary>
        public void Caught(Person guard)
        {
            SetDown();
            Free();
            int fine = Mathf.Min(Coins, 8);
            Coins -= fine;
            Life.Work.Receive(fine);
            shock = -0.5f;
            Life.Say(this, luck.Next(2) == 0 ? "I was hungry ... I am sorry." : "It will not happen again!", 3.4f);
            Life.Say(guard, fine > 0 ? $"{fine} coins. And no more of that!" : "Go and work for your bread!", 3.4f);
            EndChore();
            next = What.Home;
            Go(Place, Yaw, "Sit_Floor_Idle", 1f, 9f);
        }

        /// <summary>Hungry, poor and not very honest: takes something where no seller stands.</summary>
        bool Steal()
        {
            Plot stall = Life.Work.Stalls.Find(s => s.Shelf > 0 && !s.Selling && (s.At - Place).sqrMagnitude < 60f * 60f);
            if (stall == null) return false;
            Pause(new Chore { Do = Task.Steal, On = stall, Why = "What are you looking at?" });
            Set(stall.P(1.5f, 0f), 90f * stall.Turn - 90f, "PickUp", 1.2f, "");
            return true;
        }
        void Stolen()
        {
            Plot stall = chore.On;
            int i = Array.FindIndex(stall.Stock, n => n > 0);
            if (i < 0) return;
            stall.Stock[i]--;
            Life.Work.Pantry[Home] += 4;
            Life.Law.Accuse(this);
        }
    }
}
