using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>A hunt that several animals take part in. Each comes from its own side, and they strike together.</summary>
    public class Hunt
    {
        public Creature Prey;
        public readonly List<Creature> Hunters = new List<Creature>();
        public float Since, Bearing;
        public bool Strike;
        public int Ready;
    }

    /// <summary>How an animal does what it has decided to do. Every deed is a small routine of a few steps.</summary>
    public partial class Creature
    {
        int phase, hopsLeft = 4;
        float phaseAt, eating, nextBite, nextHop;
        bool creeping;
        Hunt hunt;

        /// <summary>Young, hurt and breathless animals are slower.</summary>
        float RunSpeed => Kind.Run * Mathf.Lerp(0.7f, 1f, Soul.Health / Kind.Health) * (Soul.Young ? 0.92f : 1f) * (breath > 0.05f ? 1f : 0.68f);

        void Act(float dt)
        {
            lying = Mathf.MoveTowards(lying, Doing == Deed.Sleep ? 1f : Doing == Deed.Hide ? 0.7f : 0f, dt * (fear > 0.3f ? 5f : 1.1f));
            if (lying > 0.35f && Doing != Deed.Sleep && Doing != Deed.Hide) { Go(0f, dt); return; } // gets up first
            switch (Doing)
            {
                case Deed.Rest: Go(0f, dt); if (seesWick) FaceSlowly(wick.transform.position, dt); Chat(Kind.ChatEvery * 1.3f); break;
                case Deed.Wander: Stroll(); Go(Kind.Walk, dt); Chat(Kind.ChatEvery); break;
                case Deed.Graze: Graze(dt); break;
                case Deed.Drink: Drink(dt); break;
                case Deed.Sleep: Go(0f, dt); break;
                case Deed.Hide: Go(0f, dt); break;
                case Deed.Flee: scared = Mathf.Max(scared, 0.5f); RunFrom(danger); Go(RunSpeed, dt, Kind.Turn * 1.8f); break;
                case Deed.Defend: Defend(dt); break;
                case Deed.Hunt: HuntDown(dt); break;
                case Deed.Feast: Feast(dt); break;
                case Deed.Follow: FollowLeader(dt); break;
                case Deed.Rejoin: Rejoin(dt); break;
                case Deed.Play: Play(dt); break;
                case Deed.Look: Look(dt); break;
                case Deed.Greet: Greet(dt); break;
                case Deed.Stalk: Stalk(dt); break;
                case Deed.Snuff: Snuff(dt); break;
            }
        }

        /// <summary>Walks along with the leader, at the leader's pace, a little faster when it has fallen behind.</summary>
        void FollowLeader(float dt)
        {
            if (leader == null) { Go(0f, dt); return; }
            Vector3 beside = leader.transform.position + Quaternion.Euler(0f, leader.yaw, 0f) * new Vector3(Soul.Id % 2 == 0 ? 2.2f : -2.2f, 0f, -1.5f - Soul.Id % 3);
            float away = Flat(beside - transform.position).magnitude;
            Seek(beside, 1.5f);
            Go(Mathf.Clamp(leader.pace * 0.9f + (away - 1.5f) * 0.45f, Kind.Walk * 0.8f, Kind.Run * 0.7f), dt);
        }

        /// <summary>Moves along its way, in hops or on its feet.</summary>
        void Go(float speed, float dt, float turn = 0f)
        {
            if (turn <= 0f) turn = Kind.Turn;
            if (!Hops) { Travel(speed, dt, turn); return; }
            if (Hopping) { Hop(dt); if (Hopping || speed <= 0f || Time.time < nextHop) return; }
            bool hurry = speed > Kind.Walk * 1.4f;
            if (speed > 0f && Time.time >= nextHop)
            {
                // A few hops flow into each other, then it sits up and looks round.
                HopOn(hurry);
                if (!Hopping) nextHop = Time.time + 0.06f;
                else if (hurry || --hopsLeft > 0) nextHop = Time.time;
                else
                {
                    hopsLeft = Random.Range(3, 8);
                    nextHop = Time.time + hopLong + Random.Range(0.5f, 1.3f) * (0.6f + Soul.Lazy);
                }
            }
            if (!Hopping) Travel(0f, dt, turn);
        }

        void FaceSlowly(Vector3 place, float dt)
        {
            if (!Hopping && pace < 0.2f && Vector3.Distance(place, transform.position) < 9f) Face(place - transform.position, dt, Kind.Turn * 0.4f);
        }

        void Next(int step)
        {
            phase = step;
            phaseAt = Time.time;
        }

        // ---------------------------------------------------------------- eating and drinking

        /// <summary>How good the food is that grows in a cell, 0 to 1.</summary>
        float FoodAt(Vector3Int cell)
        {
            if (!Kind.Plants || herd.IsGrazed(cell)) return 0f;
            if (world.PlantAt(cell)) return Kind.Scavenges ? 0.6f : 1f;
            Block ground = world.BlockIn(cell + Vector3Int.down);
            return Kind.Scavenges ? 0f : ground == Block.Frost ? 0.25f : ground.IsMossy() ? 0.45f : 0f;
        }

        void Graze(float dt)
        {
            if (eating > 0f)
            {
                eating -= dt;
                Go(0f, dt);
                Soul.Hunger = Mathf.Max(0f, Soul.Hunger - dt * 0.05f * (0.4f + eatingGood));
                Soul.Thirst = Mathf.Max(0f, Soul.Thirst - dt * 0.012f); // leaves are juicy
                if (eating <= 0f) herd.Graze(eatingAt);
                return;
            }
            if (Free || arrived)
            {
                // The best bite within reach: here, or right in front.
                Vector3Int here = Cell;
                float best = 0f;
                for (int i = 0; i < 2; i++)
                {
                    Vector3Int c = i == 0 ? here : world.CellAt(transform.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (0.6f + Height * 0.4f) + Vector3.up * 0.3f);
                    float good = FoodAt(c);
                    if (good > best) { best = good; eatingAt = c; }
                }
                if (best > 0f)
                {
                    arrived = false;
                    eatingGood = best;
                    eating = Random.Range(3f, 6.5f);
                    Stop();
                    return;
                }
                arrived = false;
                restUntil = 0f;
            }
            Stroll();
            Go(Kind.Walk, dt);
            Chat(Kind.ChatEvery * 1.4f);
        }
        Vector3Int eatingAt;
        float eatingGood;

        void Drink(float dt)
        {
            if (eating > 0f)
            {
                eating -= dt;
                Go(0f, dt);
                Soul.Thirst = Mathf.Max(0f, Soul.Thirst - dt * 0.22f);
                return;
            }
            if (!Soul.Recall(Memory.What.Water, transform.position, out Memory water)) return;
            if (Flat(water.Place - transform.position).magnitude < 2.4f) { Stop(); eating = 4f; return; }
            Seek(water.Place, 1.6f);
            Go(Kind.Walk * 1.15f, dt);
            if (Time.time - doingSince > 30f) { Soul.Memories.RemoveAll(m => m.About == Memory.What.Water); Soul.Thirst *= 0.6f; } // it cannot get there
        }

        void Feast(float dt)
        {
            if (carcass == null) { Go(0f, dt); return; }
            // Someone stronger is eating: wait nearby until there is room.
            Creature boss = null;
            foreach (Creature c in herd.Everyone)
                if (c != this && c != null && !c.Dead && c.Doing == Deed.Feast && c.Kind != Kind && c.Kind.Health > Kind.Health && Vector3.Distance(c.transform.position, carcass.transform.position) < 5f) boss = c;
            float away = Flat(carcass.transform.position - transform.position).magnitude;
            if (boss != null && away < 9f) { creeping = true; Stop(); Go(0f, dt); Face(carcass.transform.position - transform.position, dt, Kind.Turn); return; }
            creeping = false;
            if (away < carcass.Body.Radius + Body.Radius + 0.55f)
            {
                Stop();
                Go(0f, dt);
                Face(carcass.transform.position - transform.position, dt, Kind.Turn);
                if (pace > 0.3f) return;
                eating = 0.3f;
                float bite = Mathf.Min(carcass.Meat, dt * 0.35f * (0.5f + 0.1f * Kind.Health));
                carcass.Meat -= bite;
                Soul.Hunger = Mathf.Max(0f, Soul.Hunger - bite * 0.42f / Mathf.Max(1f, Kind.Health * 0.25f));
                if (Soul.Hunger < 0.02f) nextThink = 0f;
                return;
            }
            eating = 0f;
            Seek(carcass.transform.position, carcass.Body.Radius + 0.4f);
            Go(Mathf.Lerp(Kind.Walk * 1.2f, Kind.Run * 0.7f, Soul.Hunger), dt);
        }

        // ---------------------------------------------------------------- fighting and hunting

        bool Bite(Creature other)
        {
            Vector3 to = other.transform.position - transform.position;
            if (Mathf.Abs(to.y) > 1.4f || Flat(to).magnitude > Kind.Reach * Size + other.Body.Radius) return false;
            Face(to, 0.05f, 20f);
            if (Time.time < nextBite) return true;
            nextBite = Time.time + Random.Range(0.9f, 1.4f);
            Do("Attack", 0.55f);
            if (Random.value < 0.78f) other.Hurt(Kind.Bite * Random.Range(0.7f, 1.3f) * (Soul.Young ? 0.4f : 1f), this);
            return true;
        }

        void Defend(float dt)
        {
            quarry = threat != null ? threat : quarry;
            if (quarry == null || quarry.Dead) { Go(0f, dt); return; }
            float away = Vector3.Distance(quarry.transform.position, transform.position);
            if (phase == 0) { Voice(1f); Next(1); }
            if (Bite(quarry)) { Go(0f, dt); return; }
            // Stands between the danger and the young, and charges when it comes too close.
            if (away < 6f || child == null) { Seek(quarry.transform.position, 0.8f); Go(RunSpeed * 0.85f, dt, Kind.Turn * 1.5f); }
            else { Stop(); Go(0f, dt); Face(quarry.transform.position - transform.position, dt, Kind.Turn); }
        }

        void HuntDown(float dt)
        {
            if (quarry == null || quarry.Dead) { nextThink = 0f; Go(0f, dt); return; }
            if (hunt == null || hunt.Prey != quarry)
            {
                LeaveHunt();
                hunt = herd.Join(this, quarry);
            }
            Vector3 there = quarry.transform.position;
            float away = Flat(there - transform.position).magnitude;
            bool noticed = quarry.Doing == Deed.Flee || quarry.Doing == Deed.Defend || quarry.Doing == Deed.Hide && away < 3f;
            if (phase == 0)
            {
                // Creeps up, each from another side, and waits for the others.
                creeping = true;
                int n = hunt.Hunters.Count, mine = hunt.Hunters.IndexOf(this);
                float ring = Mathf.Lerp(5f, 8.5f, Mathf.Clamp01(quarry.Kind.Tall / 1.8f));
                Vector3 post = there + Quaternion.Euler(0f, hunt.Bearing + (mine - (n - 1) * 0.5f) * Mathf.Min(110f, 300f / n), 0f) * Vector3.forward * ring;
                bool inPlace = n == 1 ? away < ring : Flat(post - transform.position).magnitude < 3f || away < ring * 0.8f;
                if (inPlace) hunt.Ready |= 1 << mine;
                if (noticed || hunt.Strike || away < 3.5f || Time.time - hunt.Since > 16f && away < 12f || inPlace && Count(hunt.Ready) >= Mathf.Max(1, n - 1)) { hunt.Strike = true; Next(1); return; }
                if (Time.time - doingSince > 34f) { GiveUp(12f); return; }
                Seek(n == 1 ? there : post, n == 1 ? ring * 0.8f : 1f);
                Go(away > ring * 2.2f ? Kind.Walk * 1.7f : Kind.Walk * 0.9f, dt);
                return;
            }
            creeping = false;
            if (phase == 1) { Voice(0.8f); Next(2); }
            if (Bite(quarry)) { Go(RunSpeed * 0.4f, dt); return; }
            // Runs to where the prey is going to be.
            Vector3 lead = there + Flat(quarry.Drive) * Mathf.Clamp(away / Kind.Run, 0f, 0.8f);
            Seek(away < 4f ? there : lead, 0.5f);
            // Hunters win or lose in the first moments: a short burst, then the prey has the longer breath.
            float burst = Mathf.Lerp(1.32f, 1f, Mathf.InverseLerp(1.8f, 4f, Time.time - phaseAt));
            Go(RunSpeed * burst, dt, Kind.Turn * 1.8f);
            if (breath <= 0.05f || Time.time - phaseAt > 20f || away > 30f) GiveUp(Random.Range(22f, 40f));
        }

        static int Count(int bits)
        {
            int n = 0;
            for (; bits != 0; bits &= bits - 1) n++;
            return n;
        }

        void GiveUp(float rest)
        {
            huntAgain = Time.time + rest;
            quarry = null;
            LeaveHunt();
            Change(Deed.Rest);
        }

        void LeaveHunt()
        {
            if (hunt == null) return;
            hunt.Hunters.Remove(this);
            hunt = null;
        }

        // ---------------------------------------------------------------- company

        void Rejoin(float dt)
        {
            if (leader == null)
            {
                // The leader waits and calls for the ones that are missing.
                Stop();
                Go(0f, dt);
                if (Time.time - phaseAt > 3.5f) { Voice(1f); phaseAt = Time.time; }
                return;
            }
            if (phase == 0 && Time.time - phaseAt > 0.6f) { Voice(0.9f); Next(1); }
            Seek(leader.transform.position, 3f);
            Go(Kind.Run * 0.7f, dt);
        }

        /// <summary>Tag: one runs, the other chases, and whoever is caught chases next.</summary>
        void Play(float dt)
        {
            playAgain = Time.time + 25f + 40f * Soul.Lazy;
            if (playmate == null) { Go(0f, dt); return; }
            if (phase == 0)
            {
                bool chase = Soul.Id > playmate.Soul.Id || playmate.Doing != Deed.Play;
                if (playmate.Doing != Deed.Play && playmate.fear < 0.2f && playmate.Doing != Deed.Hunt && playmate.Doing != Deed.Feast) playmate.Invite(this);
                Next(chase ? 1 : 2);
            }
            float away = Vector3.Distance(playmate.transform.position, transform.position);
            if (phase == 1)
            {
                Seek(playmate.transform.position, 0.8f);
                if (away < Body.Radius + playmate.Body.Radius + 0.6f && Time.time - phaseAt > 0.8f) { Voice(0.6f); Next(2); if (playmate.Doing == Deed.Play) playmate.Next(1); }
            }
            else RunFrom(playmate.transform.position);
            Go(Kind.Run * 0.62f, dt, Kind.Turn * 1.4f);
        }

        void Invite(Creature by)
        {
            playmate = by;
            playAgain = 0f;
            Change(Deed.Play);
            Next(2);
        }

        void Look(float dt)
        {
            float away = Flat(curiousAbout - transform.position).magnitude;
            if (away > 3.5f) { Seek(curiousAbout, 3f); Go(Kind.Walk * 1.2f, dt); }
            else { Stop(); Go(0f, dt); Face(curiousAbout - transform.position, dt, Kind.Turn); }
        }

        // ---------------------------------------------------------------- Wick

        void Greet(float dt)
        {
            float near = Soul.Tame ? 2.6f : Mathf.Lerp(3.2f, 1.9f, Mathf.Clamp01(Soul.Trust * 1.5f + (herd.WickHolds(Kind) ? 0.5f : 0f)));
            if (WickAway > near + 0.6f)
            {
                Seek(wick.transform.position, near);
                Go(WickAway > 9f ? Kind.Run * 0.75f : Kind.Walk * 1.2f, dt);
                return;
            }
            Stop();
            Go(0f, dt);
            Face(ToWick, dt, Kind.Turn);
            Chat(6f);
            if (!Soul.Tame && Time.time - doingSince > 14f) greetAgain = Time.time + Random.Range(15f, 40f);
        }

        float rageUntil, nextRage, tooClose, struckAt = -99f;

        /// <summary>Someone who was hit may hit back. Runs at Wick, strikes once, and lets it be. True while it lasts.</summary>
        bool Raging(float dt)
        {
            if (Kind.Warns && !Soul.Tame && !Soul.Young && WickAway < 2f && !wick.Vitals.Dead)
            {
                // A Stingtail warns first; whoever stays is stung.
                tooClose += dt;
                if (tooClose > 0.9f && Time.time > nextRage) { tooClose = 0f; rageUntil = Time.time + 2f; }
            }
            else tooClose = Mathf.Max(0f, tooClose - dt);
            if (Time.time >= rageUntil || wick.Vitals.Dead || GameOptions.Harm <= 0f) return false;
            if (Kind.DayLife < -0.5f && !wick.IsDark && Time.time - struckAt > 7f) { rageUntil = 0f; return false; } // the light is too much for it
            float room = Body.Radius + Kind.Reach * 0.55f + 0.35f;
            if (Flat(ToWick).magnitude < room && Mathf.Abs(ToWick.y) < 1.5f)
            {
                rageUntil = 0f;
                nextRage = Time.time + 3.5f;
                Do("Attack", 0.55f);
                Voice(1f);
                bool big = Kind.Tall > 1.4f;
                if (wick.Vitals.Harm(Kind.Warns ? 9f : big ? 16f : 12f, transform.position, $"{(Kind.Warns ? "Stung" : big ? "Rammed" : "Bitten")} by a {Kind.Name}"))
                {
                    if (Kind.Warns) wick.Vitals.Poison(4.5f);
                    if (big) wick.Toss(Flat(ToWick).normalized * 8f + Vector3.up * 7f); else wick.Knock(Flat(ToWick).normalized * 7f);
                }
                Change(Deed.Rest);
                Stop();
                return true;
            }
            nextAsk = Mathf.Min(nextAsk, Time.time + 0.25f);
            Seek(wick.transform.position, 0.4f);
            Go(RunSpeed, dt, Kind.Turn * 2f);
            if (!Travelling || Flat(ToWick).magnitude < 1.8f) Face(ToWick, dt, Kind.Turn);
            return true;
        }

        /// <summary>Forgets its anger, when Wick starts again.</summary>
        public void Calm()
        {
            rageUntil = 0f;
            nextRage = Time.time + 12f;
            if (Doing == Deed.Stalk) Change(Deed.Rest);
            if (Kind.Sand) { wickAgain = Time.time + 25f; if (afterWick) { afterWick = false; if (below < Below.Burst) Now(Below.Roam); } }
            if (Kind.Wings == Wings.Dragon) { passAgain = Time.time + 40f; if (air == Air.Pass) Now(Air.Climb); }
        }

        /// <summary>A hunter in the dark circles someone without a light, with shining eyes. One look at the lantern and it is gone.</summary>
        void Stalk(float dt)
        {
            // It gathers courage, faster with friends beside it, and then it springs.
            if (Time.time - phaseAt > 9f - 1.5f * Mathf.Min(kinNear, 3f) - 2f * Soul.Bold && Time.time > nextRage && wick.IsDark) { phaseAt = Time.time; rageUntil = Time.time + 4f; Voice(1f); }
            creeping = true;
            float bearing = Mathf.Atan2(-ToWick.x, -ToWick.z) * Mathf.Rad2Deg + (Soul.Id % 2 == 0 ? 28f : -28f);
            Seek(wick.transform.position + Quaternion.Euler(0f, bearing, 0f) * Vector3.forward * 6.5f, 1f);
            Go(Kind.Walk, dt);
            if (pace < 0.2f) Face(ToWick, dt, Kind.Turn);
            Chat(7f);
        }

        void Snuff(float dt)
        {
            float away = Flat(ToWick).magnitude;
            creeping = away > 5f;
            if (away < 1.15f && Mathf.Abs(ToWick.y) < 1.6f)
            {
                wick.Douse(5f);
                herd.Feel.PlaySound(herd.Feel.Sounds.Douse, 0.8f);
                snuffAgain = Time.time + 12f;
                danger = wick.transform.position;
                Change(Deed.Flee);
                fear = 0.9f;
                nextThink = Time.time + 3f;
                return;
            }
            Seek(wick.transform.position, 0.6f);
            Go(away < 4f ? Kind.Run : Kind.Walk * 1.8f, dt);
            Chat(3.5f);
        }

        /// <summary>When Wick hit it last, for the bar over its head.</summary>
        public float HitAt { get; private set; } = -99f;
        public float HealthLeft => Mathf.Clamp01(Soul.Health / Kind.Health);
        Vector3 shove;

        /// <summary>The lantern hits it. True when that was too much.</summary>
        public bool TakeBlow(float harm, Vector3 from, float push)
        {
            HitAt = Time.time;
            Soul.Health -= harm;
            herd.MakeNoise(transform.position, 0.8f, 3f, true);
            if (Soul.Health <= 0f)
            {
                if (asleep) asleep = false;
                Die();
                return true;
            }
            if (!Kind.Flies) shove = Flat(transform.position - from).normalized * push / Mathf.Max(0.8f, Kind.Tall * 0.75f);
            else if (Kind.Wings > Wings.Bat && Kind.Wings != Wings.Dragon) speed += Flat(transform.position - from).normalized * push;
            if (Kind.Wings == Wings.Dragon) passAgain = Mathf.Min(passAgain, Time.time + 5f);
            Struck();
            return false;
        }

        /// <summary>Slides back from a blow, but never through a wall or over an edge.</summary>
        void Slide(float dt)
        {
            if (shove.sqrMagnitude < 0.05f) return;
            Nudge(shove * dt);
            shove *= Mathf.Exp(-7f * dt);
        }

        /// <summary>The player clicked on it. Returns false when it is gone.</summary>
        public bool Struck()
        {
            if (Kind.Snuffs)
            {
                herd.Burst(this, new Color(0.4f, 0.3f, 0.7f));
                herd.Give(Block.Crystal);
                return false;
            }
            if (Dead) return true;
            if (Kind.Sand) return true; // it does not even notice
            if (Kind.Wings > Wings.Bat)
            {
                danger = wick.transform.position;
                scared = 3f;
                Now(Air.Climb);
                Voice(1f);
                if (Kind.Wings != Wings.Dragon) Do("Hit", 0.3f);
                return true;
            }
            Soul.Trust = Mathf.Max(-1f, Soul.Trust - 0.45f); // it remembers
            danger = wick.transform.position;
            fear = 1f;
            wickIsDanger = true;
            Do("Hit", 0.4f);
            Voice(1f);
            if (!Soul.Young && !Soul.Tame && Kind.Bite >= 1.4f && Soul.Fierce * 0.7f + Soul.Bold * 0.4f > 0.62f && Time.time > nextRage)
            {
                fear = 0f;
                wickIsDanger = false;
                struckAt = Time.time;
                rageUntil = Time.time + 6f; // this one does not run
                Stop();
                return true;
            }
            Change(Deed.Flee);
            scared = 3f;
            nextThink = Time.time + 2.2f;
            return true;
        }

        /// <summary>The player reaches out to it, with food or an empty hand. False when it does not let itself be touched.</summary>
        public bool Touch(bool food, out bool eaten)
        {
            eaten = false;
            if (Dead || Kind.Flies || Kind.Snuffs || fear > 0.6f || WickAway > 4f) return false;
            if (Doing == Deed.Sleep) { Change(Deed.Rest); doingSince = Time.time; }
            if (food && Kind.Plants)
            {
                eaten = true;
                Soul.Hunger = Mathf.Max(0f, Soul.Hunger - 0.3f);
                Soul.Trust = Mathf.Min(1f, Mathf.Max(Soul.Trust, 0f) + 0.22f);
                Do("Eat", 1.6f);
            }
            else
            {
                if (Time.time < pettedAt + 1.2f) return true;
                pettedAt = Time.time;
                if (Soul.Trust > -0.2f) Soul.Trust = Mathf.Min(1f, Soul.Trust + 0.06f * (0.6f + Soul.Social));
            }
            Voice(0.7f);
            herd.Hearts(Centre + Vector3.up * Height * 0.4f, Soul.Tame);
            return true;
        }
        float pettedAt = -9f;

        // ---------------------------------------------------------------- being hurt, and dying

        public bool Dead { get; private set; }
        /// <summary>What is left to eat of it.</summary>
        public float Meat;
        float diedAt;
        /// <summary>Which way it is going, and how fast.</summary>
        public Vector3 Drive => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * pace;

        public void Hurt(float amount, Creature by)
        {
            if (Dead) return;
            Soul.Health -= amount;
            if (by != null)
            {
                danger = by.transform.position;
                threat = by;
                fear = Mathf.Max(fear, 0.85f);
                Soul.Remember(Memory.What.Danger, danger, 240f, 1f);
            }
            herd.MakeNoise(transform.position, 0.7f, 3f, true);
            if (Soul.Health <= 0f) { Die(); return; }
            Do("Hit", 0.3f);
            Voice(0.8f);
            nextThink = 0f;
        }

        void Die()
        {
            Dead = true;
            diedAt = Time.time;
            Meat = Kind.Health * Mathf.Lerp(0.4f, 1f, Soul.Age);
            Soul.Health = 0f;
            Stop();
            hopLong = 0f;
            LeaveHunt();
            pace = 0f;
            Voice(0.9f);
            herd.Fell(this);
        }

        /// <summary>Lies where it fell until it is eaten, or until the wild takes it back.</summary>
        void LieDead(float dt)
        {
            Vector3 p = transform.position;
            if (Carrier != null)
            {
                // Hangs in the claws of what caught it.
                transform.position = Vector3.Lerp(p, Carrier.transform.position + Vector3.down * (0.1f * Carrier.Height + 0.55f * Height), 1f - Mathf.Exp(-14f * dt));
                grounded = false;
                rise = 0f;
                return;
            }
            Settle(ref p, Vector3.zero, dt);
            transform.position = p;
            bool over = Meat <= 0f || Time.time - diedAt > 150f;
            if (over) fading += dt;
            transform.localScale = Vector3.one * size * (1f - Mathf.Clamp01(fading / 1.2f));
            if (fading >= 1.2f) herd.Bury(this);
        }
        float fading;

        // ---------------------------------------------------------------- flying

        Vector3 speed, aim;
        float nextAim, side = 1f;
        static readonly Vector3[] Turns = { new Vector3(0f, 40f), new Vector3(0f, -40f), new Vector3(-45f, 0f), new Vector3(0f, 80f), new Vector3(0f, -80f), new Vector3(45f, 0f), new Vector3(-80f, 0f), new Vector3(0f, 130f), new Vector3(0f, -130f), new Vector3(0f, 180f) };

        bool Open(Vector3 from, Vector3 to, float far)
        {
            for (float d = 0.5f; d <= far; d += 0.5f) if (world.SolidAt(world.CellAt(from + to * d))) return false;
            return AtHome(from + to * far) || Astray;
        }

        /// <summary>Bats: they chase the insects that come to the lantern, and dart about in the night.</summary>
        void Fly(float dt)
        {
            if (Time.time - thoughtAt > 1f) { Soul.Pass(Kind, Time.time - thoughtAt, false, false); thoughtAt = Time.time; }
            if (HangThere(dt)) return;
            Vector3 p = transform.position, lamp = wick.LampPosition;
            float away = Vector3.Distance(p, lamp);
            bool drawn = away < 17f && scared <= 0f && !wick.IsDark && AtHome(lamp) && herd.Paths.Clear(p, lamp);
            if (drawn)
            {
                // Wide, uneven rounds, with sudden dives through the light.
                float angle = Mathf.Atan2(p.x - lamp.x, p.z - lamp.z) + 0.8f * side;
                float ring = 3.6f + 1.4f * Mathf.Sin(clock * 0.6f + Soul.Id) - 1.8f * Mathf.Max(0f, Mathf.Sin(clock * 0.37f + Soul.Id * 2f) - 0.6f);
                aim = lamp + new Vector3(Mathf.Sin(angle) * ring, 1.5f + 0.8f * Mathf.Sin(clock * 0.9f + Soul.Id), Mathf.Cos(angle) * ring);
            }
            else if (Time.time >= nextAim || (aim - p).sqrMagnitude < 0.6f)
            {
                nextAim = Time.time + Random.Range(1.2f, 3f);
                side = Random.value < 0.5f ? -1f : 1f;
                Vector2 around = Random.insideUnitCircle * 9f;
                aim = p + new Vector3(around.x, 0f, around.y) - (scared > 0f ? Flat(ToWick).normalized * 8f : Vector3.zero);
                if (!AtHome(aim) || Vector3.Distance(aim, Spot) > Kind.Roam) aim = Vector3.Lerp(p, Spot, 0.5f) + new Vector3(around.x, 0f, around.y) * 0.3f;
                float floor = Floor(aim, Mathf.FloorToInt(p.y));
                for (int y = Mathf.FloorToInt(p.y); float.IsNaN(floor) && y > p.y - 9f; y -= 3) floor = Floor(aim, y);
                aim.y = (float.IsNaN(floor) ? p.y - 1.8f : floor) + Random.Range(2.2f, 5.5f);
            }
            Vector3 wanted = Vector3.ClampMagnitude((aim - p) * 2f, scared > 0f ? Kind.Run : drawn ? 4.2f : Kind.Walk * 1.4f);
            Dart(wanted, drawn, dt);
            Chat(Kind.ChatEvery);
        }

        /// <summary>Bats rest upside down, under branches and the roofs of caves. True while it does, or is on its way.</summary>
        bool HangThere(float dt)
        {
            Vector3 p = transform.position;
            roll = Mathf.Lerp(roll, air == Air.Sit ? 180f : 0f, 1f - Mathf.Exp(-7f * dt));
            if (air == Air.Soar)
            {
                if (Time.time < restless || scared > 0f) return false;
                restless = Time.time + 1f;
                for (int go = 0; go < 8; go++)
                {
                    Vector2 off = Random.insideUnitCircle * 7f;
                    Vector3Int c = world.CellAt(p + new Vector3(off.x, -1f, off.y));
                    for (int up = 0; up < 9 && !world.SolidAt(c); up++, c.y++)
                    {
                        if (!world.SolidAt(c + Vector3Int.up) || world.SolidAt(c + Vector3Int.down) || world.SolidAt(c + Vector3Int.down * 2)) continue;
                        seat = world.CellCenter(c) + Vector3.up * 0.24f;
                        if (!AtHome(seat) || herd.Taken(seat, this) || Vector3.Distance(seat, wick.transform.position) < 4f || !herd.Paths.Clear(p, seat + Vector3.down * 0.7f)) break;
                        Now(Air.Land);
                        return true;
                    }
                }
                return false;
            }
            float away = Vector3.Distance(p, seat);
            if (air == Air.Land)
            {
                if (away < 0.05f) { Now(Air.Sit); stay = Random.Range(9f, 24f); return true; }
                if (Time.time - airSince > 7f || scared > 0f) { Leave(); return false; }
                if (away > 1.7f) Dart(Vector3.ClampMagnitude((seat + Vector3.down * 0.9f - p) * 2f, Kind.Walk * 1.4f), false, dt);
                else { speed = Vector3.zero; transform.position = Vector3.MoveTowards(p, seat, 2.4f * dt); }
                return true;
            }
            speed = Vector3.zero;
            pitch = pace = 0f;
            transform.position = Vector3.Lerp(p, seat, 1f - Mathf.Exp(-8f * dt));
            if (Time.time - airSince < stay && scared <= 0f && WickAway > 2.6f && world.SolidAt(world.CellAt(seat + Vector3.up * 0.6f))) return true;
            Leave();
            return false;

            void Leave()
            {
                Now(Air.Soar);
                restless = Time.time + Random.Range(15f, 40f);
                nextAim = 0f;
            }
        }

        /// <summary>Flies in small, quick turns, between trees and through caves, without touching anything.</summary>
        void Dart(Vector3 wanted, bool drawn, float dt)
        {
            Vector3 p = transform.position;
            // Looks ahead and turns to the best open side before it meets a wall.
            if (wanted.sqrMagnitude > 0.01f && !Open(p, wanted.normalized, 2f))
            {
                Quaternion ahead = Quaternion.LookRotation(wanted);
                Vector3 turned = Vector3.up;
                foreach (Vector3 turn in Turns)
                {
                    Vector3 to = ahead * Quaternion.Euler(turn) * Vector3.forward;
                    if (!Open(p, to, 2f)) continue;
                    turned = to;
                    break;
                }
                wanted = turned * Mathf.Max(1.6f, wanted.magnitude);
                if (!drawn) nextAim = Mathf.Min(nextAim, Time.time + 0.8f);
                else if (Random.value < 0.02f) side = -side;
            }
            for (int i = 0; i < 6; i++) // keeps its wings off the walls
            {
                Vector3 beside = i < 2 ? Vector3.right : i < 4 ? Vector3.forward : Vector3.up;
                if (i % 2 == 1) beside = -beside;
                if (world.SolidAt(world.CellAt(p + beside * 0.8f))) wanted -= beside * 3f;
            }
            speed = Vector3.Lerp(speed, wanted, 1f - Mathf.Exp(-4.5f * dt));
            Vector3 next = p + speed * dt;
            if (world.SolidAt(world.CellAt(p))) next = p + Vector3.up * 2f * dt; // someone built around it
            else if (world.SolidAt(world.CellAt(next)) || world.SolidAt(world.CellAt(next + speed.normalized * 0.55f)) || !AtHome(next) && AtHome(p))
            {
                speed = -speed * 0.4f;
                next = p;
                nextAim = 0f;
            }
            transform.position = next;
            Face(speed, dt, 6f);
            pitch = Mathf.Lerp(pitch, Mathf.Clamp(speed.y * 9f, -32f, 32f), 1f - Mathf.Exp(-6f * dt));
        }
    }
}
