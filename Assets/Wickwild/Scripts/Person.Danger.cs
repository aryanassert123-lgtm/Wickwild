using UnityEngine;

namespace Wickwild
{
    /// <summary>Wounds, fights between people, being carried off the ground again, and dying. Children are never hurt.</summary>
    public partial class Person
    {
        public float Health { get; set; } = 30f;
        public float MostHealth => Job switch { Job.Guard => 120f, Job.Chief => 85f, Job.King => 80f, Job.Bandit => 48f, _ => 40f };
        /// <summary>One of the bandits who come to rob the town.</summary>
        public bool Raider;
        /// <summary>Dead, or gone away. The town forgets the body.</summary>
        public bool Gone { get; private set; }
        public bool Hostile => Raider || Life.Bandits;
        public Person Helper;
        public bool ByWick { get; private set; }
        float nextBlow;

        /// <summary>Stands up against bandits. Others run home.</summary>
        public bool Fights => Hostile || Job == Job.Guard || Job == Job.King || Brave > 0.72f && Health > 14f && Job is Job.Smith or Job.Woodcutter or Job.Miner or Job.Hunter or Job.Builder;

        public void Harm(float amount, Vector3 from, bool wick = false)
        {
            if (Gone || Now == State.Down || Job == Job.Child) return;
            // Whoever has a shield up takes a part of the blows on it.
            if (Now == State.Fight && Job == Job.Guard && Time.time > actUntil && luck.NextDouble() < 0.3) amount *= 0.35f;
            Health -= amount;
            ByWick = wick;
            Feel(amount, from);
            if (Health <= 0f) { Fall(); return; }
            if (!Fights && Now != State.Flee && Now != State.Hurt) Flee(from, wick ? "Help! Guards!" : "Help! Bandits!");
        }

        /// <summary>Lies on the ground. Whoever is helped in time gets up again.</summary>
        void Fall()
        {
            SetDown();
            Free();
            for (int i = 0; i < 3 && chore != null; i++) EndChore();
            if (partner != null) { partner.partner = null; partner = null; }
            onChore = false;
            swing = null;
            hands = "";
            holding = false;
            rise = 0f;
            Health = 0f;
            Wish++;
            way = null;
            Helper = null;
            Now = State.Down;
            until = Time.time + (Hostile ? 12f : 50f);
            Play("Death_A", 1f, true);
            Life.Fell(this);
        }

        /// <summary>Somebody helped them up.</summary>
        public void Recover(string words)
        {
            if (Now != State.Down) return;
            Health = 9f;
            Helper = null;
            shock = -0.4f;
            Rest(1.2f);
            Life.Say(this, words, 3.4f);
        }

        void LieThere()
        {
            if (Helper != null && (Helper.Gone || Helper.chore == null || Helper.chore.Do != Task.Rescue)) Helper = null;
            if (Helper != null) { until = Mathf.Max(until, Time.time + 3f); return; }
            if (Time.time < until) return;
            if (!Hostile) Life.Dies(this, "was killed");
            Gone = true;
        }
        /// <summary>Leaves the world, without a word.</summary>
        public void Vanish() => Gone = true;

        // ---------------------------------------------------------------- helping

        void Rescue(Person patient)
        {
            SetDown();
            Free();
            if (partner != null) { partner.partner = null; partner = null; }
            Pause(new Chore { Do = Task.Rescue, Suspect = patient, Why = $"{patient.Called} is hurt!" });
            patient.Helper = this;
            Vector3 d = Place - patient.Place;
            d.y = 0f;
            d = d.sqrMagnitude < 0.01f ? Vector3.forward : d.normalized;
            walk = 3.6f;
            Set(patient.Place + d * 0.75f, Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg, "PickUp", 3f, "");
            Life.Say(this, $"{patient.Called}! Hold on!", 2.6f);
        }

        // ---------------------------------------------------------------- fighting people

        void Brawl(Person foe)
        {
            if (Load != Good.None) SetDown();
            Free();
            if (partner != null) { partner.partner = null; partner = null; }
            Pause(new Chore { Do = Task.Brawl, Suspect = foe, Why = Hostile ? "Your coins or your life!" : "Out of our town!" });
            if (!EnterFight()) { EndChore(); Rest(0.4f); }
        }

        // ---------------------------------------------------------------- the robbers

        /// <summary>To the store, as much as two arms can carry, and out again. Whoever is in the way is attacked.</summary>
        void Plunder()
        {
            walk = 2.6f;
            Person foe = Load == Good.None ? Life.FoeOf(this, 8f) : null;
            if (foe != null && foe.Fights) { Brawl(foe); return; }
            if (Load == Good.None && (Life.Wick - Place).sqrMagnitude < 49f && !WickController.Flying && Life.Body != null && !Life.Body.Vitals.Dead) { Brawl(null); return; }
            if (chore == null || chore.Do != Task.Loot) Pause(new Chore { Do = Task.Loot, Why = "Take what you can carry!" });
            if (!Do()) { EndChore(); if (Life.RaidOver) Gone = true; else Rest(1f); }
        }

        bool Looting()
        {
            TownWork work = Life.Work;
            walk = 2.7f;
            if (chore.Phase == 0 && !Life.RaidOver)
            {
                Good best = Good.None;
                for (int g = 1; g <= 5; g++) if (work.Have[g] >= 3f && (best == Good.None || work.Have[g] > work.Have[(int)best])) best = (Good)g;
                if (best == Good.None) chore.Phase = 1;
                else { chore.Needs = best; float keep = walk; ToPile(best, 1.8f); walk = keep; return true; }
            }
            float run = walk;
            Set(Life.RaidFrom, Yaw, "Idle", 0.1f, "");
            walk = run;
            return true;
        }

        bool Looted()
        {
            TownWork work = Life.Work;
            if (chore.Phase > 0) { Load = Good.None; Gone = true; Life.Escaped++; return false; }
            int n = Mathf.Min(6, (int)work.Have[(int)chore.Needs]);
            if (n > 0 && work.Spend(chore.Needs, n)) Take(chore.Needs, n);
            Coins += work.Robbed(12);
            chore.Phase = 1;
            return Looting();
        }

        /// <summary>What danger makes them do. True when nothing else matters now.</summary>
        bool Alert(float far)
        {
            if (Now == State.Down || Gone || Now == State.Fight) return true;
            bool busy = chore != null && chore.Do == Task.Brawl;
            if (Hostile)
            {
                if (busy) return true;
                if (Raider)
                {
                    if (Now == State.Hurt) return true;
                    Person foe = Load == Good.None ? Life.FoeOf(this, 5f) : null;
                    if (foe != null) Brawl(foe);
                    else if (Load == Good.None && far < 6f && !WickController.Flying && !Life.Body.Vitals.Dead) Brawl(null);
                    return true;
                }
                // In their own camp they do not like visitors.
                if (Now != State.Sleep && far < 10f && Opinion < 0.3f && !WickController.Flying && Life.Body != null && !Life.Body.Vitals.Dead && Now != State.Hurt)
                {
                    Life.Say(this, "Your coins or your life!", 2.6f);
                    Brawl(null);
                    return true;
                }
                return false;
            }
            if (Life.RaidOn)
            {
                Person foe = Life.FoeOf(this, Job == Job.Guard ? 130f : 30f);
                if (Fights && Health > MostHealth * 0.3f && foe != null)
                {
                    if (!busy && Now != State.Hurt) Brawl(foe);
                    return true;
                }
                if (foe != null && (foe.Place - Place).sqrMagnitude < 14f * 14f && Now != State.Sleep)
                {
                    if (Now != State.Flee) Flee(foe.Place, "Bandits!");
                    return true;
                }
            }
            if (busy) return true;
            // Wick against the law: every guard who hears of it comes, and brave people nearby help them.
            TownLaw law = Life.Law;
            if (law != null && law.Wanted && !Life.Alarmed && Now != State.Hurt && Now != State.Flee)
            {
                bool after = chore != null && chore.Do == Task.Arrest;
                if (Job == Job.Guard) { if (!after && law.Calls(this, far)) { Arrest(); return true; } }
                else if (Fights && law.Resisting && Now != State.Sleep && far < 32f && law.Helpers < 4 && Health > MostHealth * 0.6f) { Life.Say(this, "Leave our guards alone!", 2.6f); Brawl(null); return true; }
                else if (!Fights && law.Debt >= 30 && far < 9f && Now != State.Sleep) { Flee(Life.Wick, law.Resisting ? "Run!" : "It is the one they look for!"); return true; }
            }
            if (Job != Job.Child && Now != State.Sleep && Now != State.Flee && Now != State.Hurt && (chore == null || chore.Do != Task.Rescue) && Life.Patient(this) is Person patient) { Rescue(patient); return true; }
            return false;
        }
    }
}
