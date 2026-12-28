using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    public enum Job : byte { Citizen, Farmer, Merchant, Smith, Woodcutter, Guard, Elder, Child, King, Queen, Bandit, Chief, Traveller, Miner, Builder, Cook, Hunter, Carter, Steward, Clerk }

    /// <summary>A place where one person can do something: sit, work, sell, stand guard.</summary>
    public class Spot
    {
        public Vector3 At;       // where the feet are
        public float Yaw, Rise;
        public string Clip = "Idle";
        public float Rate = 1f;
        public bool Tool;        // done with the tool in the hand
        public Plot Stall;       // the counter it belongs to
        public Job? For;         // only this job
        public What Use;
        public Person By;
    }

    /// <summary>Somebody who lives in a town.</summary>
    public partial class Person : IHurt
    {
        public enum State : byte { Idle, Walk, Act, Chat, Flee, Sleep, Hurt, Down, Fight }

        public TownLife Life;
        public string Name, FamilyName;
        /// <summary>Only the first name.</summary>
        public string Called => Name.Split(' ')[0];
        public Job Job;
        public int Home;
        public float Size = 1f, HeadSize = 1f, Pace = 1.45f, WakeUp = 6f, ToBed = 21.5f;
        public bool NightShift;
        public Spot Post;          // where a guard stands; none for those who patrol
        public int Coins;
        /// <summary>Stays behind the counter while Wick is trading.</summary>
        public void Stay() { if (Now == State.Act) { until = Mathf.Max(until, Time.time + 2f); turning = null; } }
        public string Bare, Tooled; // the parts of the body, without and with what the hands hold
        public readonly Vector4[] Colours = new Vector4[7];
        public Vector2 Wide = Vector2.one;

        public Vector3 Place;
        Vector3 IHurt.Place => Place;
        public float Tall => Size;
        public bool Fallen => Now == State.Down;
        public float Yaw;
        public State Now;
        public int Wish;           // counts up with every new goal, so that late answers are not used
        public bool Angry => Time.time < angryUntil;

        Transform body;
        MeshFilter filter;
        MeshRenderer renderer;
        PeopleForge.Body shape;
        bool fine, shown;
        bool wasHolding;
        string wasHands, wasTool, wears = "", worn;
        static readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int ColoursId = Shader.PropertyToID("_Colours"), ClipAId = Shader.PropertyToID("_ClipA"), ClipBId = Shader.PropertyToID("_ClipB"), ChangeId = Shader.PropertyToID("_Change"), ShapeId = Shader.PropertyToID("_Shape");
        Vector4 clipA, clipB, change, form;
        string clip = "";
        float rate;
        bool dirty = true;

        List<Vector3> way;
        int step;
        Spot spot;
        Vector3 goal;
        float goalYaw, goalRise, actFor, until, angryUntil, nextThink, nextGreet, nextPush, asked, stuck, rise, look, nod;
        string goalClip;
        float goalRate, walk;
        bool goalTool, goalSleep, instant;
        Person partner;
        int turnToTalk;
        float nextWords;
        string answer;
        int fails;
        System.Random luck;

        static float Clock => Time.timeSinceLevelLoad; // the time of the shader

        public void Begin(TownLife life, int seed, Transform parent, Material near)
        {
            Life = life;
            luck = new System.Random(seed);
            body = new GameObject($"{Name} ({Job})", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave }.transform;
            body.SetParent(parent, false);
            body.localScale = new Vector3(Wide.x, Wide.y, Wide.x) * (PeopleForge.Scale * Size);
            filter = body.GetComponent<MeshFilter>();
            renderer = body.GetComponent<MeshRenderer>();
            renderer.enabled = false;
            form = new Vector4(HeadSize, 0f, 0f, -1f);
            Play("Idle", 1f, false);
        }

        public void End() { LoseCart(); if (body != null) Object.Destroy(body.gameObject); Free(); }

        void Free() { if (spot != null && spot.By == this) spot.By = null; spot = null; }

        // ---------------------------------------------------------------- the body

        /// <summary>Shows an animation. The shader changes over from the last one by itself.</summary>
        void Play(string name, float speed, bool once)
        {
            if (name == clip && Mathf.Abs(speed - rate) < 0.08f && !once) return;
            PeopleForge.Clip c = PeopleForge.ClipOf(name);
            float start = Clock;
            if (name == clip && !once)
            {
                // The same steps, only faster or slower: stay in the same frame.
                float frame = (Clock - clipB.w) * clipB.z % clipB.y;
                start = Clock - frame / (30f * speed);
                clipB = new Vector4(c.First, c.Count, 30f * speed, start);
            }
            else
            {
                clipA = clipB;
                clipB = new Vector4(c.First, c.Count, once ? -30f * speed : 30f * speed, once ? start : start - (float)luck.NextDouble() * c.Count / 30f);
                change = new Vector4(Clock, clip == "" ? 0f : 0.22f, 0f, 0f);
            }
            clip = name;
            rate = speed;
            dirty = true;
        }

        /// <summary>Puts the body where the person is. close: every detail, ink lines and a shadow.</summary>
        public void Draw(float far, Material near, Material plain)
        {
            bool show = far < TownLife.SeenTo;
            if (show != shown) { shown = show; renderer.enabled = show; }
            if (!show) return;
            bool close = far < (fine ? 24f : 21f);
            string full = Load == Good.None ? hands : chore != null && chore.Do == Task.Water ? "Load Bucket" : LoadPart(Load);
            if (shape == null || wasHolding != holding || wasHands != full || wasTool != Tool)
            {
                wasTool = Tool;
                wasHolding = holding;
                wasHands = full;
                wears = full != "" ? Bare + "/" + full : holding ? Tooled : Bare;
                if (Tool != "" && full != Tool) wears += "/Back " + Tool;
            }
            if (shape == null || close != fine || worn != wears)
            {
                fine = close;
                worn = wears;
                shape = PeopleForge.Make(worn);
                filter.sharedMesh = fine ? shape.Fine : shape.Plain;
                renderer.sharedMaterial = fine ? near : plain;
                renderer.shadowCastingMode = fine ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            body.SetPositionAndRotation(Place + Vector3.up * rise, Quaternion.Euler(0f, Yaw, 0f));
            if (!dirty) return;
            dirty = false;
            block.SetVectorArray(ColoursId, Colours);
            block.SetVector(ClipAId, clipA);
            block.SetVector(ClipBId, clipB);
            block.SetVector(ChangeId, change);
            block.SetVector(ShapeId, form);
            renderer.SetPropertyBlock(block);
        }
        bool holding;
        static string LoadPart(Good g) => g switch { Good.Wood => "Load Wood", Good.Planks => "Load Planks", Good.Stone => "Load Stone", Good.Crops => "Load Crops", Good.Meat => "Load Meat", Good.Tools => "Hammer", Good.Ore => "Load Stone", Good.Herbs => "Load Crops", _ => "" };
        bool Carries => Load != Good.None && Load != Good.Tools;

        void LookAt(Vector3? at, float dt)
        {
            float turn = 0f, down = 0f;
            if (at.HasValue)
            {
                Vector3 to = at.Value - (Place + Vector3.up * (1.45f * Size + rise));
                turn = Mathf.DeltaAngle(Yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                turn = Mathf.Abs(turn) > 105f ? 0f : Mathf.Clamp(turn, -65f, 65f);
                down = Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -30f, 35f);
            }
            float was = look, wasNod = nod;
            look = Mathf.Lerp(look, turn, 1f - Mathf.Exp(-7f * dt));
            nod = Mathf.Lerp(nod, down, 1f - Mathf.Exp(-7f * dt));
            if (Mathf.Abs(was - look) < 0.05f && Mathf.Abs(wasNod - nod) < 0.05f) return;
            form.y = look * Mathf.Deg2Rad;
            form.z = nod * Mathf.Deg2Rad;
            dirty = true;
        }

        // ---------------------------------------------------------------- goals

        void Go(Vector3 to, float yaw, string act, float actRate, float seconds, float high = 0f, bool tool = false, bool sleep = false)
        {
            onChore = forChore;
            forChore = false;
            swing = swingNext;
            swingNext = null;
            hands = onChore ? handsNext : "";
            if (!onChore && Load != Good.None) SetDown();
            goal = to;
            goalYaw = yaw;
            goalClip = act;
            goalRate = actRate;
            goalRise = high;
            goalTool = tool || (Job == Job.Guard || Raider || Job is Job.Bandit or Job.Chief && forChore) && !sleep;
            goalSleep = sleep;
            actFor = seconds;
            Wish++;
            way = null;
            rise = 0f;
            stuck = 0f;
            partner = null;
            if (instant) { Place = to; Yaw = yaw; Arrive(); return; }
            Now = State.Walk;
            asked = Time.time;
            Life.Ways.Ask(this, to);
        }

        bool Take(Spot s, float seconds)
        {
            if (s == null || s.By != null && s.By != this) return false;
            Free();
            spot = s;
            s.By = this;
            Go(s.At, s.Yaw, s.Clip, s.Rate, seconds, s.Rise, s.Tool);
            return true;
        }

        /// <summary>The answer of TownWays.</summary>
        public void Follow(List<Vector3> found)
        {
            way = found;
            step = 0;
            if (found != null) { fails = 0; return; }
            if (Now == State.Fight) { way = null; return; }
            fails++;
            Free();
            Rest(2f + (float)luck.NextDouble() * 4f);
            // Shut in somewhere: home is always a way out, as long as nobody watches.
            if (fails > 4 && !shown) { instant = true; Homewards(false); instant = false; fails = 0; }
        }

        void Rest(float seconds)
        {
            Now = State.Idle;
            until = Time.time + seconds;
            holding = Job == Job.Guard || Raider;
            hands = "";
            Play(Carries ? "Holding_A" : "Idle", 1f, false);
        }

        void Arrive()
        {
            way = null;
            if (goalSleep) GiveBack(); // whoever was late brings it back from home
            Now = goalSleep ? State.Sleep : partner != null ? State.Chat : State.Act;
            until = Time.time + actFor;
            Doing = next;
            if (next == What.Eat) { fed = hasMeal || Life.Work == null || Life.Work.FromPantry(Home); hasMeal = false; }
            rise = goalRise;
            holding = goalTool;
            if (onChore) { BeginAct(); return; }
            Play(goalClip, goalRate, false);
        }

        void Homewards(bool sleep)
        {
            Free();
            TownLife.House h = Life.Homes[Home];
            int bed = Life.BedOf(this);
            next = sleep ? What.Sleep : What.Home;
            if (sleep) walk = Pace * 1.25f;
            if (sleep) Go(h.Bed + h.Aside * (bed & 1) + h.Along * (bed >> 1), h.BedYaw, "Lie_Idle", 0.8f, 60f, h.BedRise, false, true);
            else Go(h.In - h.Aside * ((bed & 1) * 0.6f), h.InYaw, "Idle", 1f, 15f + (float)luck.NextDouble() * 25f, h.FloorRise);
        }

        bool Asleep(float hour)
        {
            if (NightShift) return hour > 8f && hour < 15f;
            // Whoever lives far away leaves earlier, to be home in time.
            float way = Now == State.Sleep || Life.Feast ? 0f : /* nobody leaves a feast early */ Mathf.Min(3f, Vector3.Distance(Place, Life.Homes[Home].In) * 1.3f / Pace * Life.Pace);
            float ToBed = this.ToBed + (Life.Feast ? 1.2f : 0f) - way;
            return ToBed < 24f ? hour >= ToBed || hour < WakeUp : hour >= ToBed - 24f && hour < WakeUp;
        }

        /// <summary>What to do next. The hour, the job and a little luck decide.</summary>
        public void Choose(bool atOnce = false)
        {
            instant = atOnce;
            if (Raider) { Plunder(); instant = false; return; }
            float hour = Life.Hour;
            double d = luck.NextDouble();
            float some = 12f + (float)luck.NextDouble() * 26f;
            bool bandit = Job == Job.Bandit || Job == Job.Chief || Job == Job.Traveller;
            if (chore != null && !onChore && (chore.Do is Task.Drill or Task.Brawl or Task.Rescue or Task.Arrest or Task.Steal or Task.Defend or Task.Return or Task.Fetch or Task.Help or Task.Rule)) EndChore(); // these do not wait
            bool sleepy = Asleep(hour);
            if (Tool != "" && !sleepy && (hour > 17.5f || hour < 5f) && Return()) { }
            else if (sleepy) Homewards(true);
            else if (bandit)
            {
                if (d < 0.62 && Use(What.Sit, s => s.Use == What.Sit, some * 2f)) { }
                else if (d < 0.75 && Meet()) { }
                else Stroll(9f);
            }
            else if (Job == Job.Guard)
            {
                if (Health < MostHealth * 0.35f) AtHome(What.Home, "Sit_Floor_Idle", 1f, 30f);
                else if (Post is Spot post)
                {
                    // Their gate is theirs until the night guard comes.
                    EndChore();
                    Free();
                    next = What.Watch;
                    Go(post.At, post.Yaw, post.Clip, post.Rate, 900f, 0f, true);
                }
                else if (luck.Next(4) == 0 && Drill()) { }
                else if (!Patrol()) { EndChore(); Stroll(40f); }
            }
            else if (Job == Job.King || Job == Job.Queen)
            {
                if (d < 0.4 && !instant && hour > 8f && hour < 18f && Rule()) { }
                else if (d < 0.85 && Use(What.Work, s => s.For == Job, some * 3f)) { }
                else Stroll(12f);
            }
            else Weigh(hour, some);
            instant = false;
        }

        void Stroll(float far)
        {
            Free();
            next = What.Stroll;
            walk = Pace;
            if (Life.Ways.Somewhere(luck, Place, far, out Vector3 to)) Go(to, (float)luck.NextDouble() * 360f, "Idle", 1f, 2f + (float)luck.NextDouble() * 6f, 0f, Job == Job.Guard);
            else Rest(4f);
        }

        /// <summary>Children run from place to place, and after each other.</summary>
        bool Frolic()
        {
            Free();
            walk = 3.1f;
            Person other = luck.NextDouble() < 0.5 ? Life.Close(this, 22f, p => p.Job == Job.Child && p.Now != State.Sleep) : null;
            Vector3 to = other != null ? other.Place : Place;
            // Now and then they all run to where one can play.
            if (other == null && Life.Playgrounds.Count > 0 && luck.Next(4) == 0) { Vector3 play = Life.Playgrounds[Index % Life.Playgrounds.Count]; if ((play - Place).sqrMagnitude < 70f * 70f) to = play; }
            if (Life.Ways.Somewhere(luck, to, other != null ? 3f : 15f, out Vector3 spotNow)) Go(spotNow, (float)luck.NextDouble() * 360f, luck.NextDouble() < 0.45 ? "Cheer" : "Idle", 1f, 1.2f + (float)luck.NextDouble() * 3f);
            else return false;
            return true;
        }

        /// <summary>Two people who are near each other walk together and talk.</summary>
        bool Meet()
        {
            if (instant) return false;
            // Rather somebody they like than just the nearest one.
            Person other = Life.Dearest(this, 18f, Likes, p => p != this && p.Job != Job.Child && p.partner == null && !p.Asleep(Life.Hour) && (p.Now == State.Idle || p.Now == State.Act && p.Doing != What.Work && p.Doing != What.Watch && p.Doing != What.Eat));
            if (other == null) return false;
            Vector3 middle = Vector3.Lerp(Place, other.Place, 0.5f);
            if (Life.Ways.At(middle) != TownWays.Road && !Life.Ways.Somewhere(luck, middle, 4f, out middle)) return false;
            Vector3 way = (other.Place - Place);
            way.y = 0f;
            way = way.sqrMagnitude < 0.01f ? Vector3.forward : way.normalized;
            float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, seconds = 14f + (float)luck.NextDouble() * 14f;
            Free();
            other.Free();
            next = other.next = What.Chat;
            Go(middle - way * 0.62f, yaw, "Idle", 1f, seconds);
            other.Go(middle + way * 0.62f, yaw + 180f, "Idle", 1f, seconds);
            partner = other;
            other.partner = this;
            var (one, two) = TownTalk.Chat(this, other, luck);
            answer = one;
            other.answer = two;
            nextWords = 0f;
            other.nextWords = float.MaxValue;
            return true;
        }

        void Talk()
        {
            if (partner == null || partner.partner != this || partner.Now != State.Chat && partner.Now != State.Walk) { partner = null; Rest(1f); return; }
            if (partner.Now != State.Chat) { until = Mathf.Max(until, Time.time + 1f); return; }
            if (Time.time < nextWords) return;
            if (answer != null) { Life.Say(this, answer, 3.6f); answer = null; }
            if (luck.NextDouble() < 0.12) Play("Cheer", 0.9f, true); // most of the time words are enough
            nextWords = float.MaxValue;
            partner.nextWords = Time.time + 2.2f + (float)luck.NextDouble() * 1.6f; // and now the other one
        }

        // ---------------------------------------------------------------- reactions

        /// <summary>Runs from something. home: into the house, if it is not on the other side of the danger.</summary>
        public void Flee(Vector3 from, string words)
        {
            if (Now == State.Flee) return;
            Free();
            if (partner != null) { partner.partner = null; partner = null; }
            if (words != null && luck.NextDouble() < 0.6) Life.Say(this, words, 2.2f);
            Vector3 away = Place - from;
            away.y = 0f;
            away = away.sqrMagnitude < 0.01f ? Vector3.forward : away.normalized;
            Vector3 home = Life.Homes[Home].In;
            bool safe = Vector3.Dot((home - Place).normalized, away) > -0.2f && Vector3.Distance(home, Place) < 60f;
            walk = 4.6f;
            next = What.Home; // not what they were on the way to: nobody eats from the pantry because they ran away
            Vector3 to = home;
            if (!safe && !Life.Ways.Somewhere(luck, Place + away * 20f, 8f, out to)) to = home;
            Go(to, Yaw, "Idle", 1f, 5f + (float)luck.NextDouble() * 5f);
            Now = State.Flee;
        }

        /// <summary>Hit by the blade of light.</summary>
        public void Struck(Vector3 from)
        {
            if (Gone || Job == Job.Child && Now == State.Hurt) return;
            if (Now == State.Down) { if (!Hostile && Time.time > HitAt + 0.8f) { HitAt = Time.time; ByWick = true; Helper = null; until = 0f; } return; } // no mercy
            if (Hostile)
            {
                Harm(13f * Gear.Power, from, true);
                if (Now != State.Down && Now != State.Fight && Load == Good.None) Brawl(null);
                return;
            }
            if (Job == Job.Guard || Job == Job.King)
            {
                // A guard does not run and is not stunned: they fight back at once.
                Harm(13f * Gear.Power, from, true);
                Life.Law?.Blow(this);
                Think(Opinion - 0.45f, true);
                if (Now != State.Down && Now != State.Fight) { if (Job == Job.Guard && Life.Law != null) Arrest(); else Brawl(null); }
                return;
            }
            angryUntil = Time.time + 240f;
            shock = -0.7f;
            nextFeel = 0f;
            Think(Opinion - 0.45f, true);
            foreach (Person p in Family) p.Think(p.Opinion - 0.25f, true); // who hits one of them has all of them against them
            form.w = Clock + 0.06f;
            dirty = true;
            Harm(13f * Gear.Power, from, true);
            if (Now == State.Down) { Life.Law?.Blow(this); return; }
            Free();
            SetDown();
            onChore = false;
            swing = null;
            if (partner != null) { partner.partner = null; partner = null; }
            Now = State.Hurt;
            until = Time.time + 0.55f;
            rise = 0f;
            Wish++;
            way = null;
            Yaw = Mathf.Atan2(from.x - Place.x, from.z - Place.z) * Mathf.Rad2Deg;
            Play("Hit_A", 1.1f, true);
            Life.Say(this, TownTalk.Of("ouch", this, luck), 2.4f);
            Life.Law?.Blow(this);
        }

        /// <summary>Wick talks to somebody.</summary>
        public void Spoken()
        {
            if (Now == State.Sleep) { Life.Say(this, "Zzz ...", 2f); return; }
            if (Now == State.Down && !Hostile) { Recover("You saved my life!"); Think(Opinion + 0.5f, true); return; }
            if (Now == State.Down) return;
            if (Now == State.Flee || Now == State.Hurt) return;
            Life.Say(this, Answer(), 3.8f);
            nextGreet = Time.time + 60f;
            if (Now == State.Walk && partner == null) { Free(); Wish++; way = null; Rest(4f); }
            if (Now == State.Idle) { until = Mathf.Max(until, Time.time + 4f); turning = Life.Wick; }
        }
        Vector3? turning;

        void Think(float far)
        {
            if (Alert(far)) return;
            float hour = Life.Hour;
            bool brave = Job == Job.Guard || Job == Job.Bandit || Job == Job.Chief || Job == Job.King;
            if (Now != State.Sleep)
            {
                // Guards come from far away when somebody calls the alarm.
                if (Job == Job.Guard && Life.Alarmed && Life.Beast != null && Life.Defenders < 5 && (chore == null || chore.Do != Task.Defend) && (Life.Beast.Centre - Place).sqrMagnitude < 75f * 75f) { Defend(Life.Beast); return; }
                if (Life.Danger.HasValue && (Life.Danger.Value - Place).sqrMagnitude < 15f * 15f)
                {
                    if (Job == Job.Guard && Life.Beast != null) { if (chore == null || chore.Do != Task.Defend) Defend(Life.Beast); return; }
                    if (!brave) { Flee(Life.Danger.Value, TownTalk.Of("beast", this, luck)); return; }
                    Guarding(Life.Danger.Value, null);
                    return;
                }
                if (Job == Job.Guard && Life.Law?.Suspect != null && !Life.Law.Wanted && !Life.Alarmed && Life.Law.Officers < 1 && (Life.Law.Suspect.Place - Place).sqrMagnitude < 130f * 130f) { Arrest(); return; }
                if (Life.WickArmed && !Life.Alarmed && (chore == null || chore.Do != Task.Arrest) && far < (brave ? 5f : 7.5f))
                {
                    if (!brave) { Flee(Life.Wick, TownTalk.Of("scared", this, luck)); return; }
                    Guarding(Life.Wick, "warn");
                    return;
                }
                if (Now != State.Flee && far < 3.4f && Time.time > nextGreet && !Life.WickFlies && Life.MayGreet())
                {
                    nextGreet = Time.time + 50f + (float)luck.NextDouble() * 80f;
                    Life.Say(this, TownTalk.Greeting(this, hour, luck), 3f);
                }
            }
            else if (!Asleep(hour)) { Rest(0.5f); return; }
            else if (Job == Job.Guard && Life.Alarmed && Life.Defenders < 4 && (Life.Beast.Centre - Place).sqrMagnitude < 60f * 60f) { Rest(0.2f); return; } // the alarm wakes the guards
            // Bedtime comes before a walk or a round, as long as nothing is carried and nobody is in danger.
            if (!goalSleep && Load == Good.None && partner == null && (Now == State.Walk || Now == State.Act && onChore && chore != null && chore.Do is Task.Patrol or Task.Rule or Task.Drill) && chore?.Do != Task.Defend && chore?.Do != Task.Arrest && chore?.Do != Task.Rescue && Asleep(hour))
            {
                if (chore != null && chore.Do is Task.Patrol or Task.Rule or Task.Drill) EndChore();
                onChore = false;
                swing = null;
                Free();
                Choose();
                return;
            }
            if (Now == State.Act && Asleep(hour) && !goalSleep && !onChore) until = Mathf.Min(until, Time.time + 1f);
        }

        /// <summary>Guards and bandits do not run. They stand and look at it, ready.</summary>
        void Guarding(Vector3 at, string words)
        {
            SetDown();
            onChore = false;
            swing = null;
            hands = "";
            Free();
            Wish++;
            way = null;
            partner = null;
            rise = 0f;
            if (Now != State.Act || goalClip != "Blocking")
            {
                if (words != null) Life.Say(this, TownTalk.Of(words, this, luck), 2.6f);
                goalClip = "Blocking";
            }
            Now = State.Act;
            holding = true;
            Play("Blocking", 1f, false);
            turning = at;
            until = Time.time + 2.5f;
        }

        // ---------------------------------------------------------------- every frame

        public void Step(float dt, float far)
        {
            Live(dt * Life.Pace, far);
            if (Time.time >= nextThink)
            {
                nextThink = Time.time + 0.25f + (float)luck.NextDouble() * 0.15f;
                Think(far);
            }
            if (onChore) Blows(far);
            Pull(dt);
            switch (Now)
            {
                case State.Walk: case State.Flee: Walk(dt); break;
                case State.Chat: Talk(); if (Time.time > until) { if (partner != null) { Befriend(partner); partner.Befriend(this); partner.partner = null; } partner = null; Rest(1f + (float)luck.NextDouble() * 2f); } break;
                case State.Hurt: if (Time.time > until) { if (Fights && Life.Law != null && Life.Law.Resisting && Health > MostHealth * 0.4f) Brawl(null); else Flee(Life.Wick, null); } break;
                case State.Sleep: until = Time.time + 1f; break;
                case State.Down: LieThere(); break;
                case State.Fight: Battle(dt); break;
                default:
                    if (Time.time <= until) break;
                    turning = null;
                    walk = Pace;
                    if (Now == State.Act && onChore) { onChore = false; swing = null; if (Acted()) break; }
                    else if (Now == State.Act && Doing == What.Shop) Bought();
                    Free();
                    Choose();
                    break;
            }
            if (turning.HasValue && (Now == State.Idle || Now == State.Act && goalClip == "Blocking")) Turn(turning.Value - Place, dt, 7f);
            if (far < 9f || Mathf.Abs(look) > 0.3f) LookAt(Now == State.Chat && partner != null ? partner.Place + Vector3.up * 1.4f * partner.Size : far < 6.5f && Now != State.Sleep && Now != State.Flee && Now != State.Down ? Life.Wick + Vector3.up * 1.4f : (Vector3?)null, dt);
        }

        void Turn(Vector3 way, float dt, float speed)
        {
            if (way.x * way.x + way.z * way.z < 0.0001f) return;
            Yaw = Mathf.LerpAngle(Yaw, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-speed * dt));
        }

        void Walk(float dt)
        {
            if (way == null)
            {
                Play(Carries ? "Holding_A" : "Idle", 1f, false); // waits for the way
                if (Time.time - asked > 45f) Follow(null); // many may be asking at once, in the evening for example
                return;
            }
            holding = goalTool && Now != State.Flee;
            float pace = Now == State.Flee ? 4.6f : walk > 0f ? walk * Mood : Pace * Mood;
            Vector3 to = way[step] - Place;
            to.y = 0f;
            float far = to.magnitude, move = pace * dt;
            bool last = step == way.Count - 1;
            if (last && far < Mathf.Max(0.12f, move)) { Place = new Vector3(goal.x, Place.y, goal.z); Yaw = goalYaw; walk = Pace; Arrive(); return; }
            if (!last && far < Mathf.Max(0.35f, move)) { step++; return; }
            Vector3 way1 = to / Mathf.Max(far, 0.001f);

            // Round Wick, and not through them.
            Vector3 wick = Life.Wick - Place;
            bool level = Mathf.Abs(wick.y) < 1.6f;
            wick.y = 0f;
            if (level && wick.sqrMagnitude < 1.4f * 1.4f && Vector3.Dot(wick, way1) > 0f)
            {
                Vector3 aside = new Vector3(-way1.z, 0f, way1.x);
                if (Vector3.Dot(aside, wick) > 0f) aside = -aside;
                way1 = (way1 + aside * 1.5f).normalized;
                if (Time.time > nextPush && wick.sqrMagnitude < 0.7f) { nextPush = Time.time + 20f; Life.Say(this, TownTalk.Of("pushed", this, luck), 1.8f); }
            }
            Vector3 next = Place + way1 * move;
            // A seat is often inside something solid: the last step onto it is always allowed.
            if (!(last && (spot != null || onChore) && far < 1.8f) && !Life.CanStand(next, Place))
            {
                // Something new is in the way, a block of the player for example.
                stuck += dt;
                if (stuck > 0.6f) { Life.Ways.Block(next + way1 * 0.3f); stuck = 0f; Wish++; way = null; asked = Time.time; Life.Ways.Ask(this, goal); if (++fails > 5) Follow(null); }
                Play("Idle", 1f, false);
                return;
            }
            next.y = Mathf.MoveTowards(Place.y, Life.FloorAt(next), dt * 1.5f);
            Place = next;
            Turn(way1, dt, 9f);
            bool run = pace > 2.6f;
            float legs = Size * PeopleForge.Scale;
            Play(Carries ? "Carry" : run ? "Running_A" : "Walking_A", Mathf.Clamp(pace / ((run ? 2.6f : 0.90f) * legs), 0.7f, 2.4f), false);
        }

        /// <summary>Makes room for somebody else.</summary>
        public void Shove(Vector3 by)
        {
            if (Now == State.Sleep || Now == State.Down || Now == State.Act && (spot != null || onChore)) return;
            Vector3 next = Place + by;
            if (Life.CanStand(next, Place)) Place = next;
        }
        public bool Steady => Now == State.Sleep || Now == State.Down || Now == State.Act && (spot != null || onChore);
        public float Rise => rise;
    }
}
