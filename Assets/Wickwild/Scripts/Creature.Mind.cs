using UnityEngine;

namespace Wickwild
{
    /// <summary>What an animal can be busy with.</summary>
    public enum Deed : byte { Rest, Wander, Graze, Drink, Sleep, Flee, Hide, Defend, Hunt, Feast, Follow, Rejoin, Play, Look, Greet, Stalk, Snuff }

    /// <summary>
    /// How an animal decides. A few times a second it looks, listens and smells, gives every deed it could do a score from
    /// its needs, its nature and what is around it, and does the best one. Nothing is scripted: a hungry, bold animal
    /// takes risks that a shy one in the same place does not.
    /// </summary>
    public partial class Creature
    {
        public const int Deeds = 17;
        const float Steady = 0.1f; // what it is doing already gets a little extra, so it does not dither

        public Deed Doing { get; private set; }
        public readonly float[] Scores = new float[Deeds];
        float doingSince, nextThink, thoughtAt;

        // What it noticed the last time it thought.
        Creature threat, quarry, leader, playmate, carcass, child;
        Vector3 danger;
        float fear, wickFear, lonely, kinNear;
        bool seesWick, wickIsDanger;
        Vector3 curiousAbout;
        float curiosity, breath = 1f;
        float huntAgain, playAgain, sawWick;

        /// <summary>How easily others notice it: creeping and lying low helps, running does not.</summary>
        public float Stands => Dead ? 0.3f : Kind.Sand && !Surfaced ? 0f : (Doing == Deed.Hide || Doing == Deed.Sleep ? 0.45f : pace < 0.3f ? 0.8f : pace > Kind.Walk * 1.7f ? 1.35f : creeping ? 0.5f : 1f) * (Soul.Young ? 0.85f : 1f);
        public Creature Quarry => Doing == Deed.Hunt || Doing == Deed.Defend ? quarry : null;

        /// <summary>How awake its kind is at this hour, 0 to 1.</summary>
        float Awake
        {
            get
            {
                float night = DayNight.Night;
                return Kind.DayLife > 0.5f ? 1f - night : Kind.DayLife < -0.5f ? night : 0.68f + 0.32f * (1f - Mathf.Abs(night - 0.5f) * 2f);
            }
        }

        void WakeMind()
        {
            breath = Kind.Stamina;
            thoughtAt = Time.time;
            nextThink = Time.time + Random.value * 0.4f;
            Doing = Awake < 0.3f && !Kind.Flies ? Deed.Sleep : Deed.Rest;
            huntAgain = Time.time + Random.Range(5f, 20f);
            playAgain = Time.time + Random.Range(8f, 40f);
        }

        void Live(float dt)
        {
            if (Time.time >= nextThink)
            {
                nextThink = Time.time + (fear > 0.3f ? 0.2f : Doing == Deed.Sleep ? 0.8f : 0.42f) * Random.Range(0.85f, 1.15f);
                Think(Time.time - thoughtAt);
                thoughtAt = Time.time;
            }
            if (Raging(dt)) return;
            bool runs = pace > Kind.Walk * 1.6f;
            breath = Mathf.Clamp(breath + dt * (runs ? -1f : 0.55f), 0f, Kind.Stamina);
            Act(dt);
        }

        // ---------------------------------------------------------------- senses

        Vector3 Eye => transform.position + Vector3.up * (Height * 0.8f);

        bool Faces(Vector3 place)
        {
            Vector3 to = place - transform.position;
            return Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg)) < 115f;
        }

        /// <summary>How sure it is of something at a distance: 0 not noticed, 1 right in front of its nose.</summary>
        float Aware(Vector3 place, float far, float easy)
        {
            float range = Kind.Notice * easy * (Doing == Deed.Sleep ? 0.4f : Faces(place) ? 1f : 0.55f);
            float away = Vector3.Distance(place, transform.position);
            if (away >= range || away > far) return 0f;
            if (away > 3f && !herd.Paths.Clear(Eye, place + Vector3.up * 0.8f)) return 0f;
            return 1f - away / range;
        }

        /// <summary>Extra cost of a place where something bad happened.</summary>
        public float Dread(Vector3 place)
        {
            float sum = 0f;
            foreach (Memory m in Soul.Memories)
                if (m.About == Memory.What.Danger && m.Until > Time.time) sum += m.Strength * Mathf.Clamp01(1f - Vector3.Distance(m.Place, place) / 12f);
            return sum;
        }

        void Sense(float passed)
        {
            threat = carcass = playmate = child = null;
            Creature food = null, head = null;
            fear = kinNear = lonely = 0f;
            float bestFood = 0f, bestBody = 0f, nearKin = float.MaxValue, nearHead = 0f, nearMate = 9f;
            Vector3 here = transform.position;
            bool hunter = Kind.Hunts.Length > 0;

            foreach (Creature c in herd.Everyone)
            {
                if (c == this || c == null) continue;
                Vector3 there = c.transform.position;
                float away = Vector3.Distance(there, here);
                if (away > 36f) continue;
                if (c.Dead)
                {
                    // Meat is smelled from far away, and through walls.
                    if (c.Meat > 0f && Kind.Bite > 0f && (hunter || Kind.Scavenges) && away < (Kind.Scavenges ? 34f : 18f) && AtHome(there))
                    {
                        float good = 1.2f - away / 34f;
                        if (good > bestBody) { bestBody = good; carcass = c; }
                    }
                    else if (away < 7f && Species.Between(Kind, c.Kind) != Relation.Food && Kind.Plants) Soul.Remember(Memory.What.Danger, there, 60f, 0.6f);
                    continue;
                }
                switch (Species.Between(Kind, c.Kind))
                {
                    case Relation.Kin:
                        if (c.Soul.Family == Soul.Family)
                        {
                            if (away < 12f) kinNear += c.Soul.Young ? 0.3f : 1f;
                            if (!c.Soul.Young && (head == null || c.Soul.Id < head.Soul.Id)) { head = c; nearHead = away; }
                            if (c.Soul.Young && !Soul.Young && away < 14f) child = c;
                            nearKin = Mathf.Min(nearKin, away);
                        }
                        if (away < nearMate && c.Doing != Deed.Sleep && !c.Afraid) { nearMate = away; playmate = c; }
                        if (c.Doing == Deed.Flee && c.firsthand && away < 11f && !hunter) { fear = Mathf.Max(fear, 0.6f); danger = c.danger; } // it runs, and it knows why
                        break;
                    case Relation.Threat:
                    {
                        float sure = Aware(there, 30f, c.Stands);
                        if (sure <= 0f) break;
                        bool after = c.Doing == Deed.Hunt;
                        float bad = 0.38f + 0.62f * sure + (after ? 0.25f : 0f) - (c.Doing == Deed.Sleep || c.Doing == Deed.Feast ? 0.3f : 0f);
                        // Big animals do not fear a lone hunter.
                        if (System.Array.IndexOf(c.Kind.HuntsTogether, Kind.Kind) >= 0 && !Soul.Young) bad *= Soul.Health > Kind.Health * 0.5f ? 0.55f : 1f;
                        if (bad > fear) { fear = bad; threat = c; danger = there; }
                        break;
                    }
                    case Relation.Food:
                    {
                        if (away > 28f || !AtHome(there)) break;
                        bool big = System.Array.IndexOf(Kind.HuntsTogether, c.Kind.Kind) >= 0, weak = c.Soul.Young || c.Soul.Health < c.Kind.Health * 0.5f;
                        if (big && !weak && kinNear < 2f) break;
                        // What it cannot see it still smells, when it is near or when hunger sharpens the nose.
                        bool hidden = away > 9f && !herd.Paths.Clear(Eye, c.Centre);
                        if (hidden && Soul.Hunger < 0.5f) break;
                        float good = (hidden ? 0.7f : 1f) * (1.1f - away / 28f) * (weak ? 1.35f : 1f) * (c.kinNear > 3f ? 0.8f : 1f) * (c.Doing == Deed.Sleep ? 1.2f : 1f);
                        if (c == quarry) good *= 1.4f;
                        if (good > bestFood) { bestFood = good; food = c; }
                        break;
                    }
                }
            }
            // The oldest leads; whoever leads follows nobody.
            leader = head != null && !Soul.Tame && (Soul.Young || head.Soul.Id < Soul.Id) ? head : null;
            if (leader != null) lonely = Mathf.InverseLerp(6f, 17f, nearHead);
            else if (head != null && nearKin > 17f) lonely = 0.6f;
            if (Doing != Deed.Hunt && Doing != Deed.Defend || food != null) quarry = food;
            foodScore = bestFood;
            firsthand = threat != null;

            if (Time.time < alarmed) fear = Mathf.Max(fear, 0.72f - 0.2f * Soul.Bold);
            SenseWick(passed);

            // Sounds that are worth a look, or a fright.
            curiosity = 0f;
            if (herd.Heard(here, Kind.Notice * 1.6f, out Creatures.Noise noise))
            {
                curiousAbout = noise.Place;
                curiosity = noise.Loud * Mathf.Clamp01((noise.Until - Time.time) / 4f);
                if (noise.Scary && !hunter && Vector3.Distance(noise.Place, here) < 10f) { fear = Mathf.Max(fear, 0.6f * (1.3f - Soul.Bold)); danger = noise.Place; }
            }
            if (Soul.Thirst > 0.25f) LookForWater();
        }
        float foodScore;
        bool firsthand; // saw the danger itself, instead of only running with the others

        void SenseWick(float passed)
        {
            float away = WickAway;
            bool runs = wick.Velocity.magnitude > wick.WalkSpeed * 1.2f;
            seesWick = away < 26f && Aware(wick.transform.position, 26f, runs ? 1.6f : 1.1f) > 0f;
            wickFear = 0f;
            wickIsDanger = false;
            if (!seesWick) return;
            sawWick = Time.time;

            float shy = Kind.ShyOfWick * (1.3f - 0.6f * Soul.Bold) * Mathf.Clamp(1f - Soul.Trust, 0f, 1.8f) * (runs ? 1.6f : 1f);
            if (Kind.DayLife < -0.5f && Kind.Hunts.Length > 0)
            {
                // Night hunters hate the light. Without it, Wick is just someone small in the dark.
                shy = wick.IsDark ? 2.2f : 9f * (1.2f - 0.4f * Soul.Bold);
            }
            if (herd.WickHolds(Kind) && !runs) shy *= 0.3f; // food in the hand makes brave
            if (Soul.Tame || Kind.Warns) shy = 0f; // a Stingtail gives way to nobody
            if (away < shy) wickFear = 0.45f + 0.55f * (1f - away / shy);
            if (wickFear > fear) { fear = wickFear; danger = wick.transform.position; wickIsDanger = true; firsthand = true; }

            // Quiet company makes it used to Wick; being chased does the opposite.
            if (away > 11f) return;
            if (runs && away < shy) Soul.Trust = Mathf.Max(-0.8f, Soul.Trust - 0.02f * passed);
            else if (!runs && fear < 0.4f && Soul.Trust < 0.45f) Soul.Trust += 0.006f * (0.5f + Soul.Curious) * passed;
        }

        void LookForWater()
        {
            if (Soul.Recall(Memory.What.Water, transform.position, out _)) return;
            for (int i = 0; i < 5; i++)
            {
                Vector2 off = Random.insideUnitCircle * 22f;
                Vector3Int c = world.CellAt(transform.position + new Vector3(off.x, 0f, off.y));
                for (int y = 2; y >= -4; y--)
                    if (world.BlockIn(new Vector3Int(c.x, c.y + y, c.z)) == Block.Water && world.BlockIn(new Vector3Int(c.x, c.y + y + 1, c.z)) != Block.Water)
                    {
                        Soul.Remember(Memory.What.Water, world.CellCenter(new Vector3Int(c.x, c.y + y, c.z)), 600f, 1f);
                        return;
                    }
            }
        }

        // ---------------------------------------------------------------- choosing

        void Think(float passed)
        {
            Soul.Pass(Kind, passed, Doing == Deed.Sleep, pace > Kind.Walk * 1.6f);
            Sense(passed);
            Score();

            int best = 0;
            float most = float.MinValue;
            for (int i = 0; i < Deeds; i++)
            {
                float s = Scores[i] + (i == (int)Doing && Scores[i] > 0.02f ? Steady : 0f);
                if (s > most) { most = s; best = i; }
            }
            if (best == (int)Doing) return;
            if (Time.time - doingSince < 1.2f && most < 0.85f) return; // finish the thought first
            Change((Deed)best);
        }

        static float Rise(float x, float from, float to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, x));

        void Score()
        {
            Soul s = Soul;
            float awake = Awake, calm = 1f - Mathf.Clamp01(fear * 1.6f), content = calm * (1f - Rise(Mathf.Max(s.Hunger, s.Thirst), 0.45f, 0.8f));
            System.Array.Clear(Scores, 0, Deeds);
            void Give(Deed d, float score) => Scores[(int)d] = score;

            float idle = Doing == Deed.Rest ? Time.time - doingSince : 0f; // resting gets boring
            Give(Deed.Rest, (0.14f + 0.14f * s.Lazy) * (1f - Rise(idle, 4f, 9f + 12f * s.Lazy)) + (seesWick && !s.Tame && WickAway < Kind.ShyOfWick * 1.7f && Time.time - watching < 5f ? 0.4f : 0f)); // stands and watches
            float starving = Rise(s.Hunger, 0.45f, 0.95f);
            Give(Deed.Wander, 0.2f * awake + 0.1f * Mathf.PerlinNoise(s.Id * 3.7f, Time.time * 0.06f) + (Kind.Hunts.Length > 0 && quarry == null ? 0.4f * starving : 0f)); // hungry hunters go looking

            // ---- staying alive
            float brave = Mathf.Lerp(1.25f, 0.75f, s.Bold);
            float hold = Mathf.Lerp(0.42f, 0.62f, s.Bold); // fear below this only makes it careful
            if (Doing == Deed.Flee) hold *= 0.55f;
            Give(Deed.Flee, fear > hold ? 0.6f + fear * brave : 0f);
            if (Kind.Burrows && fear > 0.2f && threat != null && Vector3.Distance(danger, transform.position) > 8f && threat.Quarry != this && FoodAt(Cell) > 0.8f) Give(Deed.Hide, 0.75f + fear * 0.6f);
            if (Kind.Bite > 0f && threat != null && !s.Young)
            {
                // Protects itself, and even more the young.
                float close = Rise(9f - Vector3.Distance(threat.transform.position, transform.position), 0f, 6f), child01 = child != null ? 0.55f : 0f;
                float strong = Mathf.Clamp01(Kind.Health * (1f + 0.35f * kinNear) / (threat.Kind.Health * (1f + 0.35f * threat.kinNear) + 0.1f));
                float fight = close * (s.Fierce * strong * 1.35f + child01 * strong);
                Give(Deed.Defend, fight > 0.35f ? 0.75f + fight * 0.8f : 0f);
            }

            // ---- needs
            float nerve = fear > hold ? 0f : 1f - 0.25f * fear; // a hungry hunter is careful, but does not change its mind all the time
            bool eatsMeat = Kind.Bite > 0f && (Kind.Hunts.Length > 0 || Kind.Scavenges);
            if (Kind.Plants) Give(Deed.Graze, Mathf.Pow(s.Hunger, 1.2f) * (eatsMeat ? 0.6f : 0.95f) * calm * Mathf.Max(0.25f, awake));
            if (carcass != null && eatsMeat) Give(Deed.Feast, (0.25f + 0.95f * s.Hunger) * nerve);
            if (quarry != null && Kind.Hunts.Length > 0 && !s.Young && !s.Tame && (Time.time > huntAgain || Doing == Deed.Hunt))
                Give(Deed.Hunt, Rise(s.Hunger, 0.28f, 0.8f) * (0.4f + 0.65f * Mathf.Clamp01(foodScore)) * Mathf.Lerp(0.45f, 1.15f, awake) * nerve * (Doing == Deed.Hunt ? 1.25f : 1f));
            if (Soul.Recall(Memory.What.Water, transform.position, out Memory water) && Vector3.Distance(water.Place, transform.position) < 60f) Give(Deed.Drink, Mathf.Pow(s.Thirst, 1.5f) * 0.95f * calm);
            float sleepy = (1f - awake) * (0.45f + 0.25f * s.Lazy) + s.Tired * s.Tired * 0.75f;
            Give(Deed.Sleep, sleepy * calm * (1f - 0.75f * starving) * (1f - Rise(curiosity, 0.4f, 0.9f)) * (seesWick && WickAway < 4f && !s.Tame ? 0.3f : 1f));

            // ---- company
            if (leader != null) { Give(Deed.Follow, lonely * (0.3f + 0.5f * s.Social) * Mathf.Max(0.5f, awake)); if (lonely >= 1f) Give(Deed.Rejoin, 0.62f + 0.25f * s.Social); }
            else if (lonely > 0f) Give(Deed.Rejoin, 0.2f + 0.3f * s.Social);
            if (playmate != null && Time.time > playAgain) Give(Deed.Play, content * awake * ((s.Young ? 0.55f : 0.22f) + 0.18f * s.Curious));
            if (Doing == Deed.Play && playmate != null && Time.time - doingSince < 9f) Give(Deed.Play, 0.55f * calm);

            // ---- the world, and Wick
            Give(Deed.Look, curiosity * (0.25f + 0.65f * s.Curious) * content * awake * (eatsMeat ? 1.1f : 1f));
            bool quiet = seesWick && wick.Velocity.magnitude < 0.6f;
            if (quiet) stillFor += 0.4f; else stillFor = 0f;
            if (!s.Tame && quiet && stillFor > 2f && WickAway < 13f && Kind.ShyOfWick < 5f && s.Trust > -0.2f && Kind.Bite <= 1f && Time.time > greetAgain) Give(Deed.Greet, s.Curious * 0.55f * content * awake);
            if (seesWick && Kind.Plants && herd.WickHolds(Kind) && WickAway < 12f && s.Trust > -0.3f) Give(Deed.Greet, Mathf.Max(Scores[(int)Deed.Greet], (0.3f + 0.6f * s.Hunger) * calm * (0.5f + s.Curious * 0.5f)));
            if (s.Tame && Vector3.Distance(wick.transform.position, transform.position) > 5f) Give(Deed.Greet, 0.45f + 0.3f * Rise(WickAway, 6f, 18f));

            bool darkOut = DayNight.Night > 0.5f || InCave;
            if (Kind.Snuffs && !wick.IsDark && darkOut && Time.time > snuffAgain && WickAway < 16f && Mathf.Abs(ToWick.y) < 6f) Give(Deed.Snuff, 0.8f);
            if (Kind.DayLife < -0.5f && Kind.Hunts.Length > 0 && !s.Tame && seesWick && wick.IsDark && DayNight.Night > 0.5f && quarry == null) Give(Deed.Stalk, 0.35f + 0.25f * s.Hunger);
        }
        float stillFor, greetAgain, snuffAgain, watching;

        bool InCave
        {
            get
            {
                Vector3Int c = Cell;
                return world.TopOf(c.x, c.z) > c.y + 4;
            }
        }
        Vector3Int Cell => world.CellAt(transform.position + Vector3.up * 0.3f);

        void Change(Deed next)
        {
            Deed was = Doing;
            Doing = next;
            doingSince = Time.time;
            phase = 0;
            phaseAt = Time.time;
            eating = 0f;
            creeping = false;
            arrived = false;
            nextAsk = Mathf.Min(nextAsk, Time.time);
            // From one walk to another it keeps going; the new way takes over when it is found.
            bool walks = next == Deed.Wander || next == Deed.Graze || next == Deed.Follow || next == Deed.Rejoin || next == Deed.Flee || next == Deed.Hunt || next == Deed.Play || next == Deed.Look || next == Deed.Greet || next == Deed.Drink || next == Deed.Feast;
            if (walks && Travelling) { herd.Paths.Forget(this); asked = extending = false; if (next != Deed.Wander && next != Deed.Graze && way.Count > at + 2) way.RemoveRange(at + 2, way.Count - at - 2); }
            else Stop();
            stretches = 0;
            restUntil = 0f;
            if (was == Deed.Hunt) LeaveHunt();
            if (next == Deed.Rest && seesWick) watching = Time.time;
            if (next == Deed.Flee)
            {
                scared = 1.5f;
                Soul.Remember(Memory.What.Danger, danger, wickIsDanger ? 20f : 150f, wickIsDanger ? 0.4f : 1f);
                if (was != Deed.Flee) { Voice(0.9f); if (firsthand) herd.Alarm(this, 13f, danger); }
            }
        }

        /// <summary>A friend raised the alarm.</summary>
        public void Hear(Vector3 about)
        {
            if (Dead || Kind.Hunts.Length > 0 && Kind.Bite > 1.8f) return;
            fear = Mathf.Max(fear, 0.6f);
            danger = about;
            nextThink = Mathf.Min(nextThink, Time.time + Random.Range(0.05f, 0.35f)); // not all at the same moment
            alarmed = Time.time + 2f;
        }
        float alarmed;
    }
}
