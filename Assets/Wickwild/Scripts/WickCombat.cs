using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

namespace Wickwild
{
    /// <summary>
    /// Wick has no sword. The lantern itself is the weapon: its flame grows into a blade of light, two slashes and a full
    /// turn. And the flame inside remembers the animals of this world: it leaps out as a fox and jumps from foe to foe, or
    /// spreads the wings of a hawk round Wick and dives out of the air. What is beaten leaves sparks that feed the flame.
    /// </summary>
    [DefaultExecutionOrder(15)]
    public class WickCombat : MonoBehaviour
    {
        const float FoxCost = 16f, DiveCost = 14f, BlowCost = 4f;

        /// <summary>One blow. Times are parts of the animation: where it starts, where the lantern flies, where the next may follow.</summary>
        class Move { public string State; public float Length, Rate, Start, From, Hit, To, Next, End, Chain, Harm, Push, Wide, Freeze; public bool Whole; public WickController.Body Coil, Whip, Rest; }
        static readonly Move[] Blows =
        {
            new Move { State = "Blow 1", Length = 1.00f, Rate = 1.45f, Start = 0.16f, From = 0.26f, Hit = 0.40f, To = 0.50f, Next = 0.60f, End = 0.86f, Chain = 1.35f, Harm = 2f, Push = 5f, Wide = 85f, Freeze = 0.05f,
                // twist, bend, side, crouch, stance (left foot forward is above zero), free arm, hop
                Coil = new WickController.Body(-46f, -13f, 9f, 0.05f, -0.06f, 25f), Whip = new WickController.Body(52f, 27f, -12f, 0.13f, 0.21f, 78f), Rest = new WickController.Body(24f, 13f, -5f, 0.08f, 0.17f, 34f) },
            new Move { State = "Blow 2", Length = 1.10f, Rate = 1.45f, Start = 0.16f, From = 0.25f, Hit = 0.36f, To = 0.47f, Next = 0.62f, End = 0.88f, Chain = 1.35f, Harm = 2f, Push = 5f, Wide = 85f, Freeze = 0.05f,
                Coil = new WickController.Body(50f, -9f, -10f, 0.08f, 0.10f, 42f), Whip = new WickController.Body(-50f, 25f, 13f, 0.13f, -0.21f, 74f), Rest = new WickController.Body(-22f, 13f, 5f, 0.08f, -0.17f, 32f) },
            new Move { State = "Blow 3", Length = 2.40f, Rate = 1.90f, Start = 0.13f, From = 0.24f, Hit = 0.34f, To = 0.56f, Next = 0.62f, End = 0.78f, Chain = 1.75f, Harm = 4f, Push = 10f, Wide = 180f, Freeze = 0.09f, Whole = true,
                Coil = new WickController.Body(-58f, 17f, 10f, 0.15f, -0.12f, 20f), Whip = new WickController.Body(12f, -7f, -13f, 0f, 0.03f, 88f, 0.17f), Rest = new WickController.Body(16f, 27f, -4f, 0.15f, 0.20f, 52f) },
        };
        static readonly Move Cast = new Move { State = "Cast", Length = 1.37f, Rate = 1.5f, Start = 0.34f, From = 0.45f, Hit = 0.52f, To = 0.62f, End = 0.80f,
            Coil = new WickController.Body(-40f, -17f, 7f, 0.07f, -0.10f, 30f), Whip = new WickController.Body(38f, 30f, -8f, 0.13f, 0.21f, 80f), Rest = new WickController.Body(16f, 13f, 0f, 0.07f, 0.15f, 36f) };

        WickController wick;
        WickVitals vitals;
        WickFeel feel;
        BlockTool tool;
        BlockEffects effects;
        BlockWorld world;
        OrbitCamera orbit;
        Transform eye, hand;
        WickBlaze blaze;

        Move move; // the one that is going on
        int blow = -1;
        float clock, guardUntil, lastBlow = -9f, frozenUntil, chainOut;
        bool landed, again, frozen;
        Vector3 facing = Vector3.forward;
        readonly HashSet<Creature> struck = new HashSet<Creature>();
        readonly List<(Vector3 at, float time)> path = new List<(Vector3, float)>();
        readonly List<(Vector3, float)> line = new List<(Vector3, float)>();
        float trailSeed;

        // the fox
        enum Run : byte { None, Waiting, Leap, Chase, Pounce, Home }
        Run run;
        FlameSpirit fox, hawk;
        Creature prey;
        Vector3 flame, flameSpeed, hopFrom, hopTo, way;
        float runSince, freed, nextThrow, hopLong, hopHigh, foxYaw, gone;
        int bites;
        readonly List<Vector3> tail = new List<Vector3>();
        readonly HashSet<Creature> bitten = new HashSet<Creature>();

        // the hawk
        bool falling, plunged;
        float fellFrom, fellAt, starAt = -9f, landedAt = -9f;

        public bool Falling => falling;
        public event Action<Creature, float> Hit;

        public static WickCombat Of(Component on) => on.TryGetComponent(out WickCombat c) ? c : on.gameObject.AddComponent<WickCombat>();

        /// <summary>How far the animation of the present move is, 0 to 1.</summary>
        float At => move == null ? 1f : clock;
        /// <summary>For tests and the lantern in first person: 0 to 1 through the blow; 1 when there is none.</summary>
        public float Swing => move == null || move == Cast ? 1f : Mathf.InverseLerp(move.Start, move.End, At);
        public int Blow => Mathf.Max(0, blow);
        public bool Sweeping => move != null && move != Cast && At > move.From && At < move.To;
        /// <summary>The blade is out, or the fox, or the hawk. People do not like that.</summary>
        public bool Fighting => move != null || falling || FlameAway;
        public bool FlameAway => run != Run.None && run != Run.Waiting;
        public Vector3 FlamePlace => flame;
        public string FoxNow => run.ToString();
        public float Wait => run != Run.None ? 1f : Mathf.Clamp01((nextThrow - Time.time) / 0.9f);
        public bool InAir => !WickController.Flying && !wick.IsGrounded && !wick.IsSwimming && wick.AirTime > 0.18f;
        public bool JustFell => Time.time - starAt < 0.1f;

        void Awake()
        {
            wick = GetComponent<WickController>();
            feel = GetComponent<WickFeel>();
            tool = GetComponent<BlockTool>();
            effects = GetComponent<BlockEffects>();
            world = FindAnyObjectByType<BlockWorld>();
            foreach (Transform t in GetComponentsInChildren<Transform>()) if (t.name == "handslot.r") hand = t;
            blaze = new WickBlaze();
        }

        void OnEnable() { wick.Landed += OnLanded; wick.Spawned += Settle; }

        void OnDisable()
        {
            wick.Landed -= OnLanded;
            wick.Spawned -= Settle;
            Thaw();
        }

        void OnDestroy()
        {
            blaze?.Release();
            fox?.Release();
            hawk?.Release();
        }

        /// <summary>Everything back in its place, after appearing somewhere else.</summary>
        void Settle()
        {
            run = Run.None;
            falling = false;
            move = null;
            wick.FlameAt = null;
            wick.LanternBurns = false;
            if (fox != null && fox.Shown) fox.Show(false);
            if (hawk != null && hawk.Shown) hawk.Show(false);
        }

        Vector3 Chest => transform.position + Vector3.up * 1.0f;
        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        bool Ready => !vitals.Dead && !GameMenu.Open && !BlockTool.BagOpen && !CheatPanel.Open && !Journey.Travelling;
        bool FirstPerson => orbit != null && orbit.FirstPerson;

        // ---------------------------------------------------------------- whom it can reach

        bool Counts(Creature c) => c != null && !c.Dead && !c.Soul.Tame && c.Carrier == null && !(c.Kind.Sand && !c.Surfaced);

        /// <summary>Distance from Wick to the skin of an animal.</summary>
        float Gap(Creature c) => Mathf.Max(0f, Vector3.Distance(c.Centre, Chest) - (c.Kind.Wings == Wings.Dragon ? 3.2f : Mathf.Max(c.Body.Radius, c.HitRadius * 0.7f)));

        /// <summary>With a block in view it must be aimed at the animal, and the animal must be in front of it.</summary>
        bool FoeNear(Vector3 block)
        {
            Creatures all = Creatures.Around;
            if (all == null) return false;
            foreach (Creature c in all.Everyone)
            {
                if (!Counts(c) || Gap(c) > 3.2f) continue;
                Vector3 to = c.Centre - eye.position;
                if (Vector3.Angle(eye.forward, to) < 7f + Mathf.Atan2(c.HitRadius, to.magnitude) * Mathf.Rad2Deg && to.magnitude - c.HitRadius < Vector3.Distance(block, eye.position) + 0.4f) return true;
            }
            return false;
        }

        Creature Nearest(Vector3 from, float far, HashSet<Creature> without, float angle)
        {
            Creature best = null;
            float least = float.MaxValue;
            if (Creatures.Around == null) return null;
            foreach (Creature c in Creatures.Around.Everyone)
            {
                if (!Counts(c) || without != null && without.Contains(c)) continue;
                Vector3 to = c.Centre - from;
                float off = Vector3.Angle(Flat(eye.forward), Flat(to)), away = to.magnitude - c.HitRadius;
                if (away > far || off > angle || c.Kind.Flies && c.Centre.y - from.y > 5f) continue;
                float score = away + off * 0.12f;
                if (score >= least || !world.Free(from + Vector3.up * 0.4f, c.Centre + Vector3.up * 0.3f)) continue;
                least = score;
                best = c;
            }
            return best;
        }

        // ---------------------------------------------------------------- the comet

        /// <summary>The break button was pressed. True when it was meant as a blow and not for a block.</summary>
        public bool Click(bool blockInView)
        {
            if (!Ready || !wick.HandsFree) return false;
            if (blockInView && move == null && !FoeNear(tool.Target.Point)) return false;
            if (move != null && At < (move == Cast ? move.End : move.Next)) { again = true; return true; }
            Strike();
            return true;
        }

        void Strike()
        {
            blow = Time.time - lastBlow < 0.55f ? (blow + 1) % 3 : 0;
            bool weak = !vitals.Spend(BlowCost);
            Begin(Blows[blow]);
            stepIn = 3.6f;
            feel.Bounce(blow == 2 ? -2.4f : -1.5f);
            again = false;
            // A short step towards whoever is meant, so that a blow has weight.
            Creature near = Nearest(Chest, 4.2f, null, 60f);
            if (near != null)
            {
                Vector3 to = Flat(near.Centre - Chest);
                if (Gap(near) < 4f) facing = to.normalized;
                stepIn = Gap(near) > 1.3f ? 7f : Gap(near) < 0.5f ? 0.5f : 3f;
            }
            feel.PlaySound(feel.Sounds.Swing, blow == 2 ? 0.9f : 0.65f);
            if (blow == 2) feel.PlaySound(feel.Sounds.Sail, 0.5f);
            weakBlow = weak;
        }
        bool weakBlow, whipped, whirls;
        float stepIn;

        void Begin(Move next)
        {
            move = next;
            clock = next.Start;
            whipped = whirls = false;
            landed = false;
            struck.Clear();
            people.Clear();
            walkers.Clear();
            path.Clear();
            touched.Clear();
            swinging = stopped = false;
            trailSeed = Random.value;
            facing = Flat(eye.forward).normalized;
            wick.PlayMove(next.State, true, next.Start * next.Length / next.Rate, 9f); // ended by EndMove, because the pace changes
            wick.MoveRate(0.82f);
        }

        void Blowing()
        {
            if (move == null)
            {
                // Stays on guard for a moment before standing up straight.
                if (Time.time < guardUntil) wick.Lean(new WickController.Body(6f, 7f, 0f, 0.05f, 0.09f, 16f), 70f);
                return;
            }
            wick.FaceTo(facing);
            // Drawn back calmly, through like a whip, and out slowly.
            float pace = clock < move.From ? 0.82f : clock < move.Hit ? 1.9f : clock < move.To ? (move.Whole ? 1.15f : 1.5f) : clock < move.To + 0.09f ? 0.55f : 1.05f;
            wick.MoveRate(pace);
            clock += Time.deltaTime * move.Rate * pace / move.Length;
            float t = At;
            if (t < move.From) wick.Lean(move.Coil, 420f);
            else if (t < move.To) wick.Lean(move.Whip, move.Whole ? 420f : 760f);
            else wick.Lean(move.Rest, 110f);
            if (stopped && t < move.To) wick.Lean(move.Rest, 320f); // thrown back by what it hit
            if (!whipped && t >= move.From)
            {
                whipped = true;
                feel.Bounce(move.Whole ? 2.6f : 1.7f);
                // Never slows down a run, and never pulls Wick off the way they are walking.
                bool walks = wick.Walking;
                float push = walks ? Mathf.Min(stepIn, wick.RunSpeed) : stepIn;
                if (wick.IsGrounded && wick.Velocity.magnitude < push && (!walks || Vector3.Dot(wick.Velocity.normalized, facing) > 0.7f)) wick.Knock(facing * push);
                whirls = move.Whole && walks;
            }
            // Standing, the animation itself spins; walking, the body does it over running legs.
            if (move.Whole && whirls && t >= move.From) wick.Whirl(360f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(move.From, move.To + 0.04f, t)));
            if (move != Cast)
            {
                lastBlow = Time.time;
                if (t >= move.Hit && t < move.To) Reap();
                if (!landed && t >= move.Hit)
                {
                    landed = true;
                    Mow(Chest, move.Whole ? 2.7f : 2.4f, Mathf.Min(move.Wide, 80f) + (move.Whole ? 100f : 0f));
                    Probe();
                    if (move.Whole)
                    {
                        blaze.Ring(transform.position + Vector3.up * 0.1f, 0.7f, 1.9f, 0.3f, 0.3f);
                        feel.PlaySound(feel.Sounds.Burst, 0.5f);
                        Shake(0.25f);
                    }
                }
                if (again && t >= move.Next && Ready && !tool.Building && wick.HandsFree) { Strike(); return; }
            }
            else if (!landed && t >= Cast.Hit)
            {
                landed = true;
                Release();
            }
            if (t >= move.End) { wick.EndMove(); move = null; guardUntil = Time.time + 0.4f; }
        }

        /// <summary>Everyone the comet passes.</summary>
        readonly HashSet<Person> people = new HashSet<Person>();
        readonly HashSet<Walker> walkers = new HashSet<Walker>();

        void Reap()
        {
            int most = move.Whole ? 3 : 2; // of a group, not all of it
            if (Travellers.Blow(Chest, facing, move.Whole ? 2.9f : 2.5f, move.Wide, most, walkers, p => world.Free(Chest, p)) | TownLife.Strike(Chest, facing, move.Whole ? 2.9f : 2.5f, move.Wide, most, people, p => world.Free(Chest, p)))
            {
                feel.PlaySound(feel.Sounds.Hurt, 0.5f);
                Freeze(move.Freeze * 0.6f);
                Shake(0.2f);
            }
            Creatures all = Creatures.Around;
            if (all == null) return;
            bool any = false;
            for (int i = all.Everyone.Count - 1; i >= 0; i--)
            {
                Creature c = all.Everyone[i];
                if (!Counts(c) || struck.Contains(c) || Gap(c) > (move.Whole ? 3f : 2.7f) || !Open(c, Chest) || Vector3.Angle(facing, Flat(c.Centre - Chest)) > move.Wide && Gap(c) > 0.4f) continue;
                struck.Add(c);
                Land(c, move.Harm * Gear.Power * (weakBlow ? 0.5f : 1f), Chest, move.Push, move.Whole ? 1.5f : 1.05f);
                any = true;
                if (struck.Count >= 6) break;
            }
            if (!any) return;
            Freeze(move.Freeze);
            Shake(move.Whole ? 0.45f : 0.27f);
        }

        // ---------------------------------------------------------------- the blade and the world

        const float Clear = 0.14f; // how far the blade stays above the ground
        readonly HashSet<Vector3Int> touched = new HashSet<Vector3Int>();
        readonly List<Vector3Int> cut = new List<Vector3Int>();
        Vector3 lastGrip, lastTip;
        bool swinging, stopped;

        /// <summary>Where the blade ends, for tests.</summary>
        public Vector3 BladeTip { get; private set; }
        /// <summary>The blade hit a block.</summary>
        public event Action<Vector3Int> Struck;

        /// <summary>No wall stands between a blow and an animal.</summary>
        bool Open(Creature c, Vector3 from) => Gap(c) < 0.3f || world.Free(from, c.Centre) || world.Free(from + Vector3.up * 0.5f, c.Centre + Vector3.up * 0.4f);

        /// <summary>A low swing skims over the ground instead of going into it.</summary>
        void AboveGround(ref Vector3 grip, ref Vector3 tip)
        {
            if (!wick.IsGrounded) return;
            float floor = transform.position.y + Clear, length = Vector3.Distance(grip, tip);
            grip.y = Mathf.Max(grip.y, floor);
            if (tip.y >= floor) return;
            Vector3 flat = Flat(tip - grip);
            float down = grip.y - floor, full = Mathf.Sqrt(Mathf.Max(0f, length * length - down * down));
            Vector3 way = flat.sqrMagnitude > 0.0004f ? flat.normalized : facing;
            tip = grip + way * Mathf.Lerp(flat.magnitude, full, 0.75f) + Vector3.down * down;
        }

        /// <summary>The first block on the way from one place to another.</summary>
        bool Wall(Vector3 from, Vector3 to, out Vector3Int cell, out Vector3 point)
        {
            float far = Vector3.Distance(from, to);
            int steps = Mathf.CeilToInt(far / 0.06f);
            for (int i = 0; i <= steps; i++)
            {
                point = Vector3.Lerp(from, to, steps == 0 ? 0f : (float)i / steps);
                cell = world.CellAt(point);
                if (world.SolidAt(cell)) return true;
            }
            cell = default;
            point = to;
            return false;
        }

        /// <summary>The blade as far as the first block, but never shorter than a share of itself.</summary>
        Vector3 Cut(Vector3 grip, Vector3 tip, float least)
        {
            if (!Wall(grip, tip, out _, out Vector3 point)) return tip;
            float length = Vector3.Distance(grip, tip);
            return Vector3.MoveTowards(grip, tip, Mathf.Max(Vector3.Distance(grip, point) - 0.08f, length * least));
        }

        /// <summary>Everything the blade passed since the last frame, also when it moved far in between.</summary>
        void Sweep(Vector3 grip, Vector3 tip, float t)
        {
            if (Time.deltaTime <= 0f) return;
            bool sharp = t > move.From && t < move.To;
            if (sharp)
            {
                Vector3 a = swinging ? lastTip - lastGrip : tip - grip, b = tip - grip;
                int parts = Mathf.Clamp(Mathf.CeilToInt(Vector3.Angle(a, b) / 9f), 1, 16);
                for (int i = 1; i <= parts; i++)
                {
                    float f = (float)i / parts;
                    Vector3 from = Vector3.Lerp(swinging ? lastGrip : grip, grip, f), to = from + Vector3.Slerp(a, b, f);
                    if (wick.IsGrounded) to.y = Mathf.Max(to.y, transform.position.y + Clear);
                    if (Wall(from, to, out Vector3Int cell, out Vector3 point)) Clash(cell, point);
                }
            }
            swinging = sharp;
            lastGrip = grip;
            lastTip = tip;
        }

        /// <summary>A block that is aimed at from close by is hit, even where the swing itself goes past it.</summary>
        void Probe()
        {
            if (touched.Count > 0 || !tool.Aimed(out BlockHit hit) || hit.IsPlant || !world.SolidAt(hit.Cell) || Vector3.Distance(hit.Point, Chest) > 2.6f) return;
            if (FirstPerson || hit.Normal.y == 0) Clash(hit.Cell, hit.Point);
        }

        /// <summary>The blade meets a block: it rings, chips fly, and nothing behind it is hit.</summary>
        void Clash(Vector3Int cell, Vector3 point)
        {
            if (touched.Count >= 4 || !touched.Add(cell)) return;
            Block block = world.IsBuilt(cell) ? Block.Stone : world.BlockIn(cell); // the wall of a house rings like stone
            Vector3 back = (Chest - point).normalized;
            bool first = touched.Count == 1;
            blaze.Burst(point + back * 0.05f, back + Vector3.up * 0.6f, first ? 7 : 3, FirstPerson ? 2.2f : 3.4f);
            effects.Scatter(point + back * 0.12f, world.Palette(block), (first ? 0.30f : 0.20f) * (FirstPerson ? 0.6f : 1f), true);
            Struck?.Invoke(cell);
            if (!first) return;
            stopped = !move.Whole;
            blaze.Impact(point + back * 0.08f, 0.6f);
            feel.PlayBlock(block, 1f);
            feel.PlaySound(feel.Sounds.Land, 0.6f);
            Freeze(0.04f);
            Shake(move.Whole ? 0.3f : 0.18f);
            if (wick.IsGrounded && !wick.Walking) wick.Knock(back * 1.6f);
            if (block.IsWood()) Rustle(cell);
            tool.HintBuild();
        }

        /// <summary>A blow against a trunk shakes a few leaves loose.</summary>
        void Rustle(Vector3Int trunk)
        {
            int left = 3;
            for (int i = 0; i < 60 && left > 0; i++)
            {
                Vector3Int c = trunk + new Vector3Int(Random.Range(-3, 4), Random.Range(1, 10), Random.Range(-3, 4));
                Block leaf = world.BlockIn(c);
                if (!leaf.IsLeaf() || world.SolidAt(c + Vector3Int.down)) continue;
                effects.Scatter(world.CellCenter(c) + Vector3.down * 0.6f, world.Palette(leaf), 0.5f, true);
                left--;
            }
            feel.PlayBlock(Block.CoralPuff, 0.6f);
        }

        /// <summary>Cuts grass, flowers and mushrooms in front, and Wick keeps them.</summary>
        void Mow(Vector3 from, float far, float angle)
        {
            cut.Clear();
            Vector3Int middle = world.CellAt(transform.position + Vector3.up * 0.3f);
            int around = Mathf.CeilToInt(far);
            for (int x = -around; x <= around; x++)
            for (int z = -around; z <= around; z++)
            for (int y = -1; y <= 1; y++)
            {
                Vector3Int c = middle + new Vector3Int(x, y, z);
                if (!world.PlantAt(c)) continue;
                Vector3 to = world.CellCenter(c) - from, flat = Flat(to);
                if (flat.magnitude > far || flat.magnitude > 0.7f && Vector3.Angle(facing, flat) > angle || !world.Free(from, from + to)) continue;
                cut.Add(c);
            }
            if (cut.Count == 0) return;
            for (int i = 0; i < cut.Count; i++)
            {
                Block plant = world.PlantOf(cut[i]);
                if (i < 5) effects.BurstPlant(cut[i], plant, i > 1);
                tool.Collect(plant);
            }
            world.PickPlants(cut);
        }

        void Shake(float amount) { if (orbit != null) orbit.Shake(amount); }

        /// <summary>The world holds its breath for an instant when something heavy hits.</summary>
        void Freeze(float seconds)
        {
            if (seconds <= 0f || GameMenu.Open) return;
            frozen = true;
            frozenUntil = Time.unscaledTime + seconds;
            Time.timeScale = 0.06f;
        }

        void Thaw()
        {
            if (!frozen) return;
            frozen = false;
            if (!GameMenu.Open) Time.timeScale = 1f;
        }

        /// <summary>One hit reaches one animal.</summary>
        void Land(Creature c, float harm, Vector3 from, float push, float star)
        {
            Vector3 at = Vector3.MoveTowards(c.Centre, from, c.HitRadius * 0.6f), away = (c.Centre - from).normalized;
            blaze.Impact(at, star);
            blaze.Burst(at, away, 12 + Mathf.RoundToInt(harm * 3f), 5.5f);
            feel.PlaySound(feel.Sounds.Hurt, 0.6f);
            feel.PlaySound(feel.Sounds.Land, 0.7f);
            c.Flash();
            Hit?.Invoke(c, harm);
            Vector3 middle = c.Centre;
            float health = c.Kind.Health;
            if (!Creatures.Around.WickHits(c, harm, from, push)) return;
            // Beaten: its light comes to Wick.
            int count = Mathf.Clamp(2 + Mathf.RoundToInt(health * 0.45f), 2, 12);
            for (int i = 0; i < count; i++) blaze.Sparkle(middle, Random.onUnitSphere * 3f + Vector3.up * 3.5f, 9f, 0.17f, WickBlaze.Gold, true);
        }

        // ---------------------------------------------------------------- the fox

        /// <summary>X, or the left shoulder button: sends out the fox, or dives with the hawk when in the air.</summary>
        public void Special()
        {
            if (!Ready || run != Run.None || falling || Time.time < nextThrow || move == Cast) return;
            if (tool.Building) { tool.RefuseAttack(); return; }
            Spirits();
            if (InAir || wick.IsGliding)
            {
                if (!vitals.Spend(DiveCost)) { feel.PlaySound(feel.Sounds.Refuse, 0.4f); return; }
                falling = true;
                plunged = false;
                fellAt = Time.time;
                fellFrom = transform.position.y;
                tail.Clear();
                move = null;
                wick.MoveRate(1f);
                hawk.Show(true);
                hawk.Play("Fly", 2.2f, 0f);
                wick.PlayMove("Dive", false, 0f, 9f);
                feel.PlaySound(feel.Sounds.Screech, 0.6f);
                feel.PlaySound(feel.Sounds.Sail, 0.7f);
                return;
            }
            if (!wick.HandsFree) return;
            if (WickController.LanternAway || wick.IsDoused || !vitals.Spend(FoxCost)) { feel.PlaySound(feel.Sounds.Refuse, 0.4f); return; }
            Begin(Cast);
            stepIn = 2.5f;
            feel.Bounce(-1.5f);
            run = Run.Waiting;
            feel.PlaySound(feel.Sounds.Swing, 0.5f);
        }

        void Spirits()
        {
            if (fox != null || Creatures.Around == null) return;
            fox = new FlameSpirit(Creatures.Around.Book, "Fox");
            hawk = new FlameSpirit(Creatures.Around.Book, "Hawk");
        }

        void Release()
        {
            if (run != Run.Waiting) return;
            flame = wick.HandLamp;
            bitten.Clear();
            tail.Clear();
            bites = 0;
            freed = Time.time;
            way = facing;
            foxYaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            prey = Nearest(Chest, 17f, null, 38f);
            fox.Show(true);
            fox.Place.position = flame;
            feel.PlaySound(feel.Sounds.Yip, 0.8f);
            feel.PlaySound(feel.Sounds.Burst, 0.6f);
            blaze.Burst(flame, facing, 16, 5f);
            blaze.Impact(flame, 0.7f);
            Vector3 to = flame + way * 2.8f;
            Hop(new Vector3(to.x, FloorBelow(to), to.z), 0.28f, 0.7f, Run.Leap);
        }

        /// <summary>The ground a fox would stand on here, or the height it has when there is none.</summary>
        float FloorBelow(Vector3 p)
        {
            Vector3Int c = world.CellAt(p + Vector3.up * 1.2f);
            for (int i = 0; i < 9; i++, c.y--) if (world.SolidAt(c + Vector3Int.down) && !world.SolidAt(c)) return c.y;
            return p.y - 2f;
        }

        void Hop(Vector3 to, float seconds, float high, Run as_)
        {
            hopFrom = flame;
            hopTo = to;
            hopLong = seconds;
            hopHigh = high;
            runSince = Time.time;
            run = as_;
        }

        void Running(float dt)
        {
            if (run == Run.None || run == Run.Waiting) return;
            float since = Time.time - runSince;
            Vector3 was = flame;
            switch (run)
            {
                case Run.Leap:
                case Run.Pounce:
                {
                    if (run == Run.Pounce && Counts(prey)) hopTo = prey.Centre;
                    float t = Mathf.Clamp01(since / hopLong);
                    flame = Vector3.Lerp(hopFrom, hopTo, t) + Vector3.up * (hopHigh * 4f * t * (1f - t));
                    fox.Play(run == Run.Pounce ? "Attack" : "Jump", run == Run.Pounce ? 2.2f : 1.7f);
                    if (t < 1f) break;
                    if (run == Run.Pounce && prey != null)
                    {
                        if (Counts(prey))
                        {
                            Land(prey, 3f, hopFrom, 6f, 1.15f);
                            Freeze(0.045f);
                            Shake(0.26f);
                        }
                        bites++;
                        // On to the next one, up to four.
                        prey = bites < 4 ? Nearest(flame, 8.5f, bitten, 180f) : null;
                        if (prey == null) { Homeward(); return; }
                        bitten.Add(prey);
                        Hop(prey.Centre, Mathf.Clamp(Vector3.Distance(flame, prey.Centre) / 17f, 0.18f, 0.45f), 0.8f, Run.Pounce);
                        return;
                    }
                    run = Run.Chase;
                    runSince = Time.time;
                    break;
                }
                case Run.Chase:
                {
                    if (prey != null && !Counts(prey)) prey = null;
                    if (prey == null && since > 0.15f) prey = Nearest(flame, 9f, bitten, 180f);
                    if (prey != null)
                    {
                        Vector3 to = Flat(prey.Centre - flame);
                        way = Vector3.RotateTowards(way, to.normalized, 9f * dt, 0f);
                        if (to.magnitude < 3.6f + prey.HitRadius)
                        {
                            bitten.Add(prey);
                            Hop(prey.Centre, 0.22f, 0.7f, Run.Pounce);
                            return;
                        }
                    }
                    Vector3 next = flame + way * (15.5f * dt);
                    float floor = FloorBelow(next);
                    bool wall = world.SolidAt(world.CellAt(next + Vector3.up * 1.3f)) || floor > flame.y + 1.6f;
                    if (wall || floor < flame.y - 5f || since > (prey != null ? 2.2f : 0.75f)) { Homeward(); return; }
                    next.y = Mathf.Lerp(flame.y, floor, 1f - Mathf.Exp(-16f * dt));
                    flame = next;
                    fox.Play("Run", 2.1f);
                    if (Random.value < dt * 26f) blaze.Sparkle(flame + Vector3.up * 0.3f, -way * 2f + Random.insideUnitSphere + Vector3.up * 1.6f, 0.5f, Random.Range(0.06f, 0.12f), Random.value < 0.5f ? WickBlaze.Gold : WickBlaze.Orange);
                    break;
                }
                case Run.Home:
                {
                    if (fox.Shown) fox.Fade(dt * 6f);
                    Vector3 gap = wick.HandLamp - flame;
                    flameSpeed = Vector3.MoveTowards(flameSpeed, gap.normalized * (16f + since * 22f), 130f * dt);
                    flame += Vector3.ClampMagnitude(flameSpeed * dt, gap.magnitude);
                    if (gap.magnitude < 0.7f || since > 3f)
                    {
                        run = Run.None;
                        wick.FlameAt = null;
                        nextThrow = Time.time + 0.9f;
                        fox.Show(false);
                        feel.PlaySound(feel.Sounds.Chime, 0.45f);
                        blaze.Burst(wick.HandLamp, Vector3.up, 6, 2.5f);
                        return;
                    }
                    break;
                }
            }
            if (run != Run.Home)
            {
                Vector3 moved = flame - was;
                if (Flat(moved).sqrMagnitude > 1e-6f) foxYaw = Mathf.MoveTowardsAngle(foxYaw, Mathf.Atan2(moved.x, moved.z) * Mathf.Rad2Deg, 900f * dt);
                float lean = Mathf.Clamp(Mathf.Atan2(moved.y, Mathf.Max(0.001f, Flat(moved).magnitude)) * Mathf.Rad2Deg, -50f, 50f);
                fox.Place.SetPositionAndRotation(flame, Quaternion.Euler(-lean * 0.7f, foxYaw, 0f));
                fox.Place.localScale = Vector3.one * (1.15f * Mathf.SmoothStep(0.25f, 1f, (Time.time - freed) * 5f));
            }
            wick.FlameAt = flame + Vector3.up * 0.5f; // its light runs along
            tail.Add(flame + Vector3.up * (run == Run.Home ? 0f : 0.45f));
            if (tail.Count > 15) tail.RemoveAt(0);
        }

        void Homeward()
        {
            run = Run.Home;
            runSince = Time.time;
            flame += Vector3.up * 0.45f;
            flameSpeed = Vector3.up * 5f + way * 3f;
            blaze.Burst(flame, Vector3.up, 9, 3f);
        }

        // ---------------------------------------------------------------- the hawk

        void Diving(float dt)
        {
            if (!falling && Time.time - landedAt < 0.5f) wick.Lean(Time.time - landedAt < 0.2f ? new WickController.Body(18f, 42f, 0f, 0.20f, 0.24f, 95f) : new WickController.Body(8f, 20f, 0f, 0.12f, 0.17f, 50f), Time.time - landedAt < 0.2f ? 700f : 90f);
            if (hawk == null || !hawk.Shown) return;
            if (!falling)
            {
                // The wings open once more and burn away.
                hawk.Place.position += Vector3.up * (3.5f * dt);
                hawk.Fade(dt * 2.6f);
                return;
            }
            float t = Time.time - fellAt;
            wick.Lean(t < 0.2f ? new WickController.Body(0f, -20f, 0f, 0f, 0f, 70f) : new WickController.Body(0f, 34f, 0f, 0f, 0f, 120f), 300f);
            if (t < 0.2f) wick.Plunge(-3.2f * (1f - t * 5f)); // hangs in the air while the wings unfold
            else
            {
                if (!plunged)
                {
                    plunged = true;
                    feel.PlaySound(feel.Sounds.Warp, 0.4f);
                    blaze.Ring(Chest, 0.3f, 1.0f, 0.2f, 0.22f);
                }
                wick.Plunge(29f);
                hawk.Play("Dive", 1.4f, 0.1f);
            }
            float down = Mathf.SmoothStep(0f, 1f, (t - 0.1f) * 7f);
            hawk.Place.SetPositionAndRotation(Chest + Vector3.up * Mathf.Lerp(0.45f, 0.75f, down) - transform.forward * 0.15f, Quaternion.LookRotation(Vector3.Slerp(transform.forward + Vector3.up * 0.25f, Vector3.down + transform.forward * 0.42f, down), transform.forward + Vector3.up));
            hawk.Place.localScale = Vector3.one * (3.5f * Mathf.SmoothStep(0.2f, 1f, t * 7f));
            tail.Add(Chest + Vector3.up * 0.3f);
            if (tail.Count > 13) tail.RemoveAt(0);
            if (t > 6f || wick.IsSwimming || plunged && t > 0.4f && wick.IsGrounded) OnLanded(0f);
        }

        void OnLanded(float speed)
        {
            if (!falling) return;
            falling = false;
            starAt = Time.time;
            nextThrow = Time.time + 0.7f;
            wick.PlayMove("Dive End", true, 0f, 0.55f);
            wick.MoveRate(1f);
            landedAt = Time.time;
            float high = Mathf.Clamp(fellFrom - transform.position.y, 0f, 14f), wide = 3.4f + high * 0.16f;
            Vector3 feet = transform.position;
            if (hawk != null)
            {
                hawk.Play("Glide", 1f, 0.05f);
                hawk.Place.rotation = Quaternion.LookRotation(transform.forward + Vector3.up * 0.3f);
            }
            blaze.Ring(feet + Vector3.up * 0.05f, 0.4f, wide * 0.62f, 0.6f, 0.42f);
            blaze.Impact(feet + Vector3.up * 0.5f, 1.4f);
            blaze.Burst(feet + Vector3.up * 0.3f, Vector3.up, 46, 8f);
            effects.Pulse(feet, wide * 1.35f, 0.5f, new Color(1f, 0.70f, 0.32f), 2.2f);
            feel.PlaySound(feel.Sounds.Thud, 1f);
            feel.PlaySound(feel.Sounds.Burst, 0.7f);
            Shake(0.7f);
            Freeze(0.08f);
            Mow(feet + Vector3.up, wide * 0.7f, 180f);
            Creatures all = Creatures.Around;
            if (all == null) return;
            if (all.Marks != null) all.Marks.Break(feet, 1.8f + high * 0.09f, new Color(0.55f, 0.42f, 0.50f), 10f, high > 3f);
            for (int i = all.Everyone.Count - 1; i >= 0; i--)
            {
                Creature c = all.Everyone[i];
                if (Counts(c) && Gap(c) < wide && Mathf.Abs(c.Centre.y - feet.y) < 3.2f && Open(c, feet + Vector3.up * 1.2f)) Land(c, 3f + high * 0.35f, feet, 11f, 1.1f);
            }
        }

        // ---------------------------------------------------------------- every frame

        void Update()
        {
            if (frozen && (Time.unscaledTime >= frozenUntil || GameMenu.Open)) Thaw();
            if (Time.deltaTime <= 0f) return;
            if (vitals == null) { vitals = wick.Vitals; eye = Camera.main.transform; orbit = eye.GetComponent<OrbitCamera>(); }
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (Keyboard.current != null && Keyboard.current.xKey.wasPressedThisFrame || Gamepad.current != null && Gamepad.current.leftShoulder.wasPressedThisFrame) Special();
            if (vitals.Dead)
            {
                if (run == Run.Waiting) run = Run.None;
                else if (run != Run.None && run != Run.Home) Homeward();
            }
            if (move == null && run == Run.Waiting) run = Run.None; // was interrupted
            wick.LanternBurns = move != null || falling || FlameAway; // the lantern is all flame now, see UpdateGear
            Blowing();
            Running(dt);
            Diving(dt);
            int came = blaze.Step(dt, Chest);
            if (came > 0) { vitals.Feed(2.5f * came, 6f * came); feel.PlaySound(feel.Sounds.Tick, 0.3f); }
        }

        /// <summary>From the body to the view: in first person the same movement happens in front of the eyes.</summary>
        Vector3 Seen(Vector3 p)
        {
            if (!FirstPerson) return p;
            Vector3 local = Quaternion.Inverse(Quaternion.LookRotation(facing)) * (p - Chest);
            return eye.position + eye.rotation * (new Vector3(local.x * 0.95f, local.y * 0.8f - 0.18f, local.z * 0.85f + 0.95f));
        }

        /// <summary>Where the hand holds the blade. In first person that is just below the picture, so the blade always comes up from there.</summary>
        Vector3 SeenGrip(Vector3 grip)
        {
            if (!FirstPerson) return grip;
            Vector3 local = Quaternion.Inverse(Quaternion.LookRotation(facing)) * (grip - Chest);
            return eye.position + eye.rotation * new Vector3(Mathf.Clamp(local.x * 0.7f + 0.08f, -0.4f, 0.4f), -0.56f, 0.55f);
        }

        void LateUpdate()
        {
            if (eye == null) return;
            // ---- the lantern flies out on its chain, exactly where the animation would hold a blade
            bool blowing = move != null && move != Cast;
            float t = At, want = !blowing ? 0f : t < move.From ? Mathf.InverseLerp(move.Start, move.From, t) * 0.55f : t < move.To ? 1f : 1f - Mathf.InverseLerp(move.To, Mathf.Lerp(move.To, move.End, 0.7f), t);
            if (!blowing && move != Cast) want = 0f;
            chainOut = Mathf.Lerp(chainOut, want, 1f - Mathf.Exp(-(want > chainOut ? 26f : 14f) * Time.deltaTime));
            blaze.Begin(eye);
            blaze.InFront = FirstPerson;
            if (blowing && hand != null && chainOut > 0.03f)
            {
                Vector3 grip = hand.position, tip = grip + hand.up * (0.28f + move.Chain * chainOut);
                AboveGround(ref grip, ref tip);
                Sweep(grip, tip, t);
                Vector3 seenGrip = SeenGrip(grip), seenTip;
                // What it cannot pass, it does not reach into. In first person that counts for the blade before the eyes.
                if (FirstPerson) seenTip = Cut(seenGrip, Seen(tip), 0.6f);
                else seenTip = Cut(grip, tip, 0f);
                tip = Cut(grip, tip, 0f);
                BladeTip = tip;
                if (Time.deltaTime > 0f && t > move.From - 0.02f && t < move.To + 0.06f) path.Add((tip, Time.time)); // the swing itself, not the drawing back
                blaze.Blade(seenGrip, seenTip, move.Whole ? 0.1f : 0.085f, Mathf.Clamp01(chainOut * 3f) * (weakBlow ? 0.6f : 1f));
            }
            Trace();
            blaze.InFront = false;
            if (FlameAway || falling) Follow();
            if (run == Run.Home) blaze.Fireball(flame, 0.2f, 0.4f);
            else if (FlameAway) blaze.Glow(flame + Vector3.up * 0.45f, 1.7f, new Color(1f, 0.45f, 0.14f, 0.45f));
            if (falling) blaze.Glow(Chest, 2.6f, new Color(1f, 0.45f, 0.14f, 0.5f));
            blaze.End();
        }

        /// <summary>The thread of light behind the flame, filled in between the frames and round the body.</summary>
        void Trace()
        {
            float lasts = move != null && move.Whole ? 0.24f : 0.17f;
            path.RemoveAll(p => Time.time - p.time > lasts);
            if (path.Count < 2) return;
            line.Clear();
            Vector3 pivot = Chest;
            for (int i = 0; i < path.Count - 1; i++)
            {
                var (a, ta) = path[i];
                var (b, tb) = path[i + 1];
                int parts = Mathf.Clamp(Mathf.CeilToInt(Vector3.Angle(a - pivot, b - pivot) / 7f), 1, 14);
                for (int k = 0; k < parts; k++)
                {
                    float f = (float)k / parts;
                    Vector3 at = pivot + Vector3.Slerp(a - pivot, b - pivot, f);
                    at.y = Mathf.Max(at.y, Mathf.Min(a.y, b.y)); // the arc does not dip into the ground
                    line.Add((Seen(at), Mathf.Clamp01((Time.time - Mathf.Lerp(ta, tb, f)) / lasts)));
                }
            }
            line.Add((Seen(path[path.Count - 1].at), 0f));
            blaze.Thread(line, 0.05f, weakBlow ? 0.5f : 1f);
        }

        /// <summary>The same behind the fox, the hawk, and the flame on its way home.</summary>
        void Follow()
        {
            line.Clear();
            for (int i = 0; i < tail.Count; i++) line.Add((tail[i], 1f - (i + 1f) / tail.Count));
            blaze.Thread(line, 0.045f, 0.9f);
        }
    }
}
