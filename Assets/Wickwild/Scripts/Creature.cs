using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// One animal. This part is its body in the world: finding a way, walking it, hopping, and climbing steps foot by foot.
    /// Creature.Mind decides what to do, Creature.Acts does it, and Creature.Look moves the model.
    /// Animals read the blocks directly and have no colliders, so they never push Wick or get in the way of building.
    /// </summary>
    public partial class Creature : MonoBehaviour
    {
        const float Pull = 18f;

        Creatures herd;
        BlockWorld world;
        WickController wick;
        float clock, yaw, rise, pace, scared, leftGround;
        bool grounded = true;
        readonly List<Vector3> way = new List<Vector3>();
        int at;
        bool asked, extending; // extending: the next stretch is planned while it still walks this one
        int stretches;
        float blockedFor;
        float nextSound, size, born, restUntil, nextAsk, slowFor, waitUntil, nextNudge;
        Vector3 slowPlace, askedAbout;
        int slowTimes;
        bool going;

        // Hopping from one place to another.
        Vector3 hopFrom, hopTo;
        float hopTime, hopLong, hopHigh;

        // Feet of the animals that have them.
        readonly float[] footY = new float[4];
        float pitch, roll;

        /// <summary>Middle of the body and how close a click must come.</summary>
        public Vector3 Centre => Kind.Flies ? transform.position : transform.position + Vector3.up * (Height * 0.5f);
        public float HitRadius => Kind.HitRadius * Size;
        public CreatureBody Body => Kind.Body;
        Vector2[] Feet => Kind.Feet;
        /// <summary>The solid parts of its body, seen from above: how far in front of its middle, radius, and height.</summary>
        public Vector3[] Solid => Dead || Kind.Flies && air != Air.Sit ? Nothing : Kind.Solid;
        static readonly Vector3[] Nothing = { };
        /// <summary>The place under it that it stands on.</summary>
        public Vector3 Ground => Kind.Flies ? transform.position + Vector3.down * (model.Stand * Height) : transform.position;
        /// <summary>Light animals give way when Wick walks into them.</summary>
        public bool Light => Kind.Light || Soul.Age < 0.6f;
        public float Size => transform.localScale.x;
        float Height => (Soul.Male ? Kind.MaleTall : Kind.Tall) * size;

        /// <summary>Moves it aside a little, but never into a wall, over an edge or out of its home. False when it cannot go there.</summary>
        public bool Nudge(Vector3 push)
        {
            float far = push.magnitude;
            if (Kind.Flies || Hopping || !grounded || far < 0.0001f) return false;
            Vector3 p = transform.position, next = p + push;
            Vector3Int from = world.CellAt(p + Vector3.up * 0.3f), to = world.CellAt(next + Vector3.up * 0.3f), edge = world.CellAt(next + push * (Body.Radius / far) + Vector3.up * 0.3f);
            if ((from.x != to.x || from.z != to.z) && (!herd.Paths.Enter(to.x, to.z, Level(p), Body, out _) || !AtHome(next))) return false;
            if (Body.Reach == 0 && world.SolidAt(edge)) return false;
            transform.position = next;
            if (Travelling && !herd.Paths.Straight(next, way[at], this)) Stop();
            return true;
        }

        /// <summary>Hoppers go from cell to cell; the others walk straight lines.</summary>
        bool Hops => Kind.Hops;

        public Species Kind { get; private set; }
        /// <summary>Who it is. This stays when the animal is out of sight.</summary>
        public Soul Soul { get; private set; }
        public Region Home => Soul.Home;
        Vector3 Spot => Soul.Spot;
        public Vector3 Goal => way.Count > 0 ? way[way.Count - 1] : transform.position;
        /// <summary>Where its next way begins: where it stands, or where it will land.</summary>
        public Vector3 Start => extending && way.Count > 0 ? way[way.Count - 1] : Hopping ? hopTo : transform.position;
        public bool Afraid => scared > 0f || Doing == Deed.Flee;
        /// <summary>Animals stay in their own land. Those of the dark belong to every cave as well.</summary>
        public bool AtHome(Vector3 place)
        {
            // A beast that is after something does not stop at a gate. That is what guards are for.
            if (!Soul.Tame && Doing != Deed.Hunt && Doing != Deed.Defend && Towns.Barred(world, Kind, place)) return false;
            if (Soul.Tame || herd.Paths.RegionAt(place) == Home) return true; // a friend goes where Wick goes
            if (!Kind.Snuffs) return false;
            Vector3Int c = world.CellAt(place);
            return world.TopOf(c.x, c.z) > c.y + 4;
        }
        public bool Astray => !AtHome(transform.position);
        bool Travelling => at < way.Count;
        bool Hopping => hopLong > 0f;
        bool Free => !Travelling && !asked && !Hopping;

        public void Begin(Creatures owner, BlockWorld blockWorld, WickController hero, Species kind, Soul soul, AnimalSkin skin, Material look, Material glow)
        {
            herd = owner;
            world = blockWorld;
            wick = hero;
            Kind = kind;
            Soul = soul;
            slowPlace = transform.position;
            for (int i = 0; i < 4; i++) footY[i] = slowPlace.y;
            yaw = Random.value * 360f;
            clock = Random.value * 10f;
            nextSound = Time.time + Random.Range(3f, 15f);
            restUntil = Time.time + Random.Range(0f, 1.5f);
            born = Time.time;
            size = soul.Size;
            transform.localScale = Vector3.zero;
            Dress(skin, look, glow);
            WakeMind();
            if (Kind.Sand) WakeWorm(); else if (Kind.Wings > Wings.Bat) WakeWings(); else restless = Time.time + Random.Range(6f, 30f);
        }

        void OnDestroy() { LeaveHunt(); herd?.Paths?.Forget(this); }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f || Kind.Wings != Wings.Dragon && !world.KnownAt(transform.position)) return; // there is no land here (any more)
            clock += dt;
            scared = Mathf.Max(0f, scared - dt);
            size = Soul.Size;
            transform.localScale = Vector3.one * size * Mathf.SmoothStep(0f, 1f, (Time.time - born) * 2f);
            if (Dead) LieDead(dt);
            else if (Puppet) Go(Kind.Walk, dt);
            else if (Kind.Sand) LiveBelow(dt);
            else if (Kind.Flies) LiveInTheAir(dt);
            else { Live(dt); Slide(dt); }
            Soul.Place = transform.position;
            if (!Dead) transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-pitch, 0f, roll);
        }

        /// <summary>Tests move it by hand.</summary>
        public bool Puppet;

        Vector3 ToWick => wick.transform.position - transform.position;
        float WickAway => ToWick.magnitude;
        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Voice(float level)
        {
            gapeUntil = Time.time + 0.6f;
            Say(Kind.Voice(herd.Feel.Sounds), level);
        }

        void Say(AudioClip clip, float level)
        {
            float near = Mathf.InverseLerp(26f, 3f, WickAway);
            if (near > 0f) herd.Feel.PlaySound(clip, 0.4f * level * near);
        }

        void Chat(float every)
        {
            if (Time.time < nextSound) return;
            nextSound = Time.time + every * Random.Range(0.6f, 1.6f);
            if (Kind.Kind == Creatures.Kind.Duskwolf && DayNight.Night > 0.5f && pace < 0.3f && Doing != Deed.Stalk && Random.value < 0.5f)
            {
                // A howl carries far over the land.
                herd.Feel.PlaySound(herd.Feel.Sounds.Howl, 0.4f * Mathf.InverseLerp(75f, 5f, WickAway));
                return;
            }
            Voice(0.5f);
        }

        // ---------------------------------------------------------------- deciding where to go

        void Stop()
        {
            way.Clear();
            at = 0;
            asked = extending = false;
            herd.Paths.Forget(this);
        }

        void Rest(float seconds) => restUntil = Time.time + seconds;

        /// <summary>
        /// Picks a nice place and goes there. The next stretch is planned before this one ends, so a walk goes on without a
        /// stop, until the animal feels like standing for a while.
        /// </summary>
        void Stroll()
        {
            if (asked || Hopping && !Travelling) return;
            if (Travelling)
            {
                if (stretches <= 0 || at < way.Count - 1 || Flat(way[at] - transform.position).magnitude > 1.2f + pace * 1.2f) return;
                stretches--;
                extending = true;
                Ask(CreaturePaths.Aim.Stroll, transform.position, 0f);
                return;
            }
            if (Time.time < restUntil) return;
            stretches = Random.Range(2, 6);
            Ask(CreaturePaths.Aim.Stroll, transform.position, 0f);
        }

        /// <summary>Goes after something that moves, as close as it wants to be.</summary>
        void Seek(Vector3 target, float near)
        {
            if (asked || Time.time < nextAsk || Travelling && (target - askedAbout).sqrMagnitude < 2f) return;
            if (!Travelling && Flat(target - transform.position).magnitude < near + 0.3f) return;
            nextAsk = Time.time + (Doing == Deed.Hunt ? 0.3f : 0.6f);
            Ask(CreaturePaths.Aim.Reach, target, near);
        }

        /// <summary>Runs where it gets furthest from the danger, looking ahead for a way out instead of into a corner.</summary>
        void RunFrom(Vector3 danger)
        {
            if (asked || Time.time < nextAsk || Travelling && Flat(Goal - transform.position).magnitude > 4f && Vector3.Distance(danger, askedAbout) < 5f) return;
            nextAsk = Time.time + 0.35f;
            Ask(CreaturePaths.Aim.Flee, danger, 0f);
        }

        void Ask(CreaturePaths.Aim aim, Vector3 about, float near)
        {
            if (aim != CreaturePaths.Aim.Stroll) extending = false;
            asked = true;
            askedAbout = about;
            herd.Paths.Ask(this, aim, about, near);
        }

        /// <summary>How much it would like to stroll to a place it can reach. More is better.</summary>
        public float Rate(Vector3Int cell, Vector3 place, float cost)
        {
            float far = Vector3.Distance(place, transform.position);
            float score = Random.value * 7f + Mathf.Min(far, 9f) * 0.6f - cost * 0.12f;
            score -= Mathf.Max(0f, Vector3.Distance(place, Centre0) - Kind.Roam) * 1.5f;
            if (herd.Taken(place, this)) score -= 8f;
            // Going on ahead is more natural than turning round.
            Vector3 on = Flat(place - Start);
            if (on.sqrMagnitude > 1f) score += 2.6f * Vector3.Dot(on.normalized, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            if (leader != null) score -= Mathf.Max(0f, Vector3.Distance(place, leader.Goal) - 5f) * 0.9f * Soul.Social;
            if (Doing == Deed.Graze) score += FoodAt(cell) * 6f;
            score -= Dread(place) * 6f;
            return score;
        }

        /// <summary>The middle of its life: its own spot, or its friend Wick.</summary>
        Vector3 Centre0 => Soul.Tame ? wick.transform.position : Spot;

        /// <summary>A way was found.</summary>
        public void TakeWay(List<Vector3> found, CreaturePaths.Aim aim)
        {
            asked = false;
            if (extending)
            {
                extending = false;
                if (found.Count > 0 && way.Count > 0) { AddStretch(way[way.Count - 1], found, 0); return; }
                stretches = 0;
                return;
            }
            if (found.Count == 0)
            {
                way.Clear();
                at = 0;
                Rest(Random.Range(0.8f, 2f));
                return;
            }
            // It walked on while the way was being looked for, so it joins as far along as it can reach straight.
            Vector3 from = Start;
            int first = -1;
            for (int i = Mathf.Min(found.Count, 9) - 1; i >= 0 && first < 0; i--)
                if (Hops ? Flat(found[i] - from).sqrMagnitude < 2.2f && Flat(found[i] - from).sqrMagnitude > 0.1f && herd.Paths.Straight(from, found[i], this) : herd.Paths.Straight(from, found[i], this)) first = i;
            Vector3 middle = world.CellCenter(world.CellAt(from + Vector3.up * 0.3f)) + Vector3.down * 0.5f;
            if (first < 0 && Flat(found[0] - from).sqrMagnitude > 4.5f)
            {
                nextAsk = 0f; // it has gone too far meanwhile, so it asks again
                return;
            }
            way.Clear();
            at = 0;
            if (first < 0)
            {
                first = 0;
                if (!Hops) way.Add(from = middle); // out of a corner, over the middle of its own cell
                else if (Flat(found[0] - from).sqrMagnitude <= 0.1f && found.Count > 1) first = 1;
            }
            AddStretch(from, found, first);
        }

        void AddStretch(Vector3 from, List<Vector3> found, int first)
        {
            if (Hops)
            {
                for (int i = first; i < found.Count; i++) if (Flat(found[i] - from).sqrMagnitude > 0.05f || way.Count > 0) way.Add(found[i]);
                if (way.Count == 0) Rest(0.5f);
                return;
            }
            for (int i = first; i < found.Count;)
            {
                // Skip every corner that is not needed.
                int far = i;
                while (far + 1 < found.Count && far - i < 7 && herd.Paths.Straight(from, found[far + 1], this)) far++;
                way.Add(from = found[far]);
                i = far + 1;
            }
        }

        /// <summary>Called when it gets where it wanted to be.</summary>
        void Arrived()
        {
            arrived = true;
            Rest(scared > 0f ? 0f : Random.Range(2f, 4f + 6f * Soul.Lazy)); // when it stands, it stands for a while
        }
        bool arrived;

        // ---------------------------------------------------------------- walking

        /// <summary>Goes along the way it has chosen, or stands still. Climbs steps with its feet.</summary>
        void Travel(float speed, float dt, float turn)
        {
            if (Hopping) { Hop(dt); return; }
            going = speed > 0f || Hops;
            Vector3 p = transform.position;
            Vector3 ahead = Vector3.zero;
            float want = 0f;
            if (Travelling)
            {
                Vector3 gap = Flat(way[at] - p);
                bool last = at == way.Count - 1;
                if (gap.magnitude < 0.12f || !last && !Hops && gap.magnitude < 0.8f && herd.Paths.Straight(p, way[at + 1], this))
                {
                    at++;
                    if (last) Arrived();
                    gap = Travelling ? Flat(way[at] - p) : Vector3.zero;
                }
                if (Travelling && gap.sqrMagnitude > 0.0001f)
                {
                    ahead = gap.normalized;
                    Face(ahead, dt, turn);
                    float off = Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg));
                    want = speed * Mathf.Clamp(1.25f - off / 90f, 0.12f, 1f);
                    if (last && scared <= 0f && Doing != Deed.Hunt && Doing != Deed.Defend && Doing != Deed.Play) want = Mathf.Min(want, 0.3f + gap.magnitude * 2f);
                    // Uneven ground is climbed with care.
                    want *= 1f - 0.5f * Mathf.Clamp01(uneven);
                    if (Time.time < waitUntil) want = 0f;
                    else if (herd.InTheWay(this, p, ahead))
                    {
                        // Slows down behind the other one, and looks for a way round when that takes too long.
                        want *= 0.3f;
                        blockedFor += dt;
                        if (blockedFor > 0.9f)
                        {
                            blockedFor = 0f;
                            waitUntil = Time.time + Random.Range(0.1f, 0.5f);
                            Stop();
                            want = 0f;
                        }
                    }
                    else blockedFor = Mathf.Max(0f, blockedFor - dt);
                }
            }
            // Heavy animals take longer to get going and to stop.
            float weight = Mathf.InverseLerp(0.7f, 1.8f, Kind.Tall);
            pace = Mathf.Lerp(pace, want, 1f - Mathf.Exp(-(want > pace ? Mathf.Lerp(7f, 3f, weight) : Mathf.Lerp(9f, 5f, weight)) * dt));
            if (Travelling && pace > 0.01f && want > 0f)
            {
                Vector3 next = p + ahead * Mathf.Min(pace * dt, Flat(way[at] - p).magnitude);
                // Small ones look a little ahead, because they jump before their nose touches the step.
                Vector3Int from = world.CellAt(p + Vector3.up * 0.3f), to = world.CellAt(next);
                if (Kind.Tall < 1.3f && from.x == to.x && from.z == to.z)
                {
                    Vector3Int soon = world.CellAt(next + ahead * Mathf.Min(Body.Radius + 0.05f, Flat(way[at] - p).magnitude));
                    if ((soon.x == from.x || soon.z == from.z) && (soon.x != from.x || soon.z != from.z) && herd.Paths.Enter(soon.x, soon.z, Level(p), Body, out Vector3Int step) && step.y > Level(p)) to = soon;
                }
                Vector3Int into = to;
                int level = Level(p);
                bool crosses = from.x != to.x || from.z != to.z;
                if (crosses && !herd.Paths.Enter(to.x, to.z, level, Body, out into)) Stop(); // someone built here
                else if (crosses && into.y != level && Kind.Tall < 1.3f)
                {
                    // Too small to walk up a block: it leaps.
                    HopTo(world.CellCenter(into) + Vector3.down * 0.5f, 0.32f, Mathf.Clamp(1.1f / Mathf.Max(pace, 1f), 0.3f, 0.5f));
                    leaps = true;
                    return;
                }
                else { p.x = next.x; p.z = next.z; }
            }
            Settle(ref p, ahead, dt);
            transform.position = p;
            Watch(p);
        }

        /// <summary>Height of the ground in a column, seen from about this height.</summary>
        float Floor(Vector3 p, int level)
        {
            Vector3Int c = world.CellAt(p);
            for (int y = level + 1; y >= level - 2; y--)
                if (world.SolidAt(new Vector3Int(c.x, y - 1, c.z)) && !world.SolidAt(new Vector3Int(c.x, y, c.z))) return y;
            return float.NaN;
        }

        /// <summary>The height it stands at, counted in blocks. While it climbs, its body is between two of them.</summary>
        int Level(Vector3 p)
        {
            Vector3Int c = world.CellAt(p);
            int near = Mathf.RoundToInt(p.y);
            for (int away = 0; away <= 2; away++)
            for (int s = 1; s >= -1; s -= 2)
            {
                int y = near + away * s;
                if (world.SolidAt(new Vector3Int(c.x, y - 1, c.z)) && !world.SolidAt(new Vector3Int(c.x, y, c.z))) return y;
            }
            return near;
        }

        void Settle(ref Vector3 p, Vector3 ahead, float dt)
        {
            int level = Level(p);
            float floor = Floor(p, level), wantPitch = 0f, wantRoll = 0f;
            if (float.IsNaN(floor) || p.y > floor + 1.6f)
            {
                // The ground was dug away.
                grounded = false;
                rise -= Pull * dt;
                p.y += rise * dt;
                if (!float.IsNaN(floor) && p.y < floor) p.y = floor;
                for (int i = 0; i < 4; i++) footY[i] = p.y;
                return;
            }
            if (!grounded) leftGround = Time.time;
            grounded = true;
            rise = 0f;
            float stand = floor;
            Vector2[] feet = Feet;
            Quaternion turned = Quaternion.Euler(0f, yaw, 0f);
            if (feet != null)
            {
                // Each foot has its own ground. While the model is seen, Creature.Look reports where the feet really are.
                bool seen = Time.time - feetSeen < 0.2f;
                for (int i = 0; i < 4 && !seen; i++)
                {
                    float ground = Floor(p + turned * new Vector3(feet[i].x, 0f, feet[i].y) * size, level);
                    ground = float.IsNaN(ground) ? floor : Mathf.Clamp(ground, floor - 1f, floor + 1f);
                    footY[i] = Mathf.Lerp(footY[i], ground, 1f - Mathf.Exp(-(7f + pace * 3f) * dt));
                }
                float front = (footY[0] + footY[1]) * 0.5f, back = (footY[2] + footY[3]) * 0.5f, side = (footY[1] + footY[3] - footY[0] - footY[2]) * 0.5f;
                float length = (feet[0].y - feet[2].y) * size;
                wantPitch = Mathf.Clamp(Mathf.Atan2(front - back, length) * Mathf.Rad2Deg, -26f, 26f);
                wantRoll = Mathf.Clamp(Mathf.Atan2(side, (feet[1].x - feet[0].x) * size) * Mathf.Rad2Deg * 0.25f, -7f, 7f);
                // Legs can fold but not grow, so the lowest foot decides how high the body can be.
                float slope = Mathf.Tan(wantPitch * Mathf.Deg2Rad);
                stand = float.MaxValue;
                for (int i = 0; i < 4; i++) stand = Mathf.Min(stand, footY[i] - slope * feet[i].y * size);
                float mean = (front + back) * 0.5f;
                stand = Mathf.Clamp(stand + 0.05f * Kind.Tall, mean - 0.6f, mean + 0.1f);
                // The belly never touches the edge it climbs over.
                for (int i = 0; i <= 4; i++)
                {
                    float z = Mathf.Lerp(feet[2].y, feet[0].y, i * 0.25f) * size, ground = Floor(p + turned * new Vector3(0f, 0f, z), level);
                    if (ground <= floor + 1f) stand = Mathf.Max(stand, ground - slope * z - 0.36f * Kind.Tall * size);
                }
                uneven = Mathf.Max(Mathf.Abs(front - back), Mathf.Abs(side) * 0.5f);
            }
            else
            {
                // Rises before the edge and sinks behind it, so that it never cuts through a corner.
                float reach = Body.Radius;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 to = Body.Reach > 0 ? turned * (i < 2 ? Vector3.right * (i * 2 - 1) : Vector3.forward * (i * 2 - 5)) : i < 2 ? ahead * (i * 2 - 1) : Vector3.zero;
                    float ground = Floor(p + to * reach, level);
                    if (ground <= floor + 1f) stand = Mathf.Max(stand, ground);
                }
            }
            float ease = 1f - Mathf.Exp(-(feet != null ? 6.5f + pace * 1.6f : 8f + pace * 2.5f) * dt);
            p.y = Mathf.Lerp(p.y, stand, ease);
            pitch = Mathf.Lerp(pitch, wantPitch, ease);
            roll = Mathf.Lerp(roll, wantRoll, ease);
        }
        float uneven, feetSeen = -9f;

        /// <summary>Notices when it gets nowhere and tries something else. Frees itself when someone builds on top of it.</summary>
        void Watch(Vector3 p)
        {
            if (Time.time < nextNudge) return;
            nextNudge = Time.time + 0.3f;
            if (!grounded && world.SolidAt(world.CellAt(p + Vector3.up * 0.5f)) && float.IsNaN(Floor(p, Level(p)))) { Escape(p); return; }
            // Counts only the time it wants to go somewhere. A new way does not start the count again; getting somewhere does.
            if ((p - slowPlace).sqrMagnitude > 0.1f)
            {
                slowPlace = p;
                slowFor = 0f;
                slowTimes = 0;
                return;
            }
            if (!Travelling || !going || Time.time < waitUntil) return;
            slowFor += 0.3f;
            if (slowFor < 1.4f) return;
            slowFor = 0f;
            Stop();
            if (++slowTimes >= 2) Escape(p);
        }

        /// <summary>Hops to the nearest place where it fits.</summary>
        void Escape(Vector3 p)
        {
            slowTimes = 0;
            Vector3Int c = world.CellAt(p + Vector3.up * 0.3f), to = default;
            float nearest = float.MaxValue;
            for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
            for (int y = -2; y <= 3; y++)
            {
                var spot = new Vector3Int(c.x + x, c.y + y, c.z + z);
                float d = x * x + z * z + y * y * 1.5f;
                if (d < 0.5f || d >= nearest || herd.Paths.Stand(spot, Body) < 0f) continue;
                nearest = d;
                to = spot;
            }
            if (nearest == float.MaxValue) return;
            Stop();
            HopTo(world.CellCenter(to) + Vector3.down * 0.5f, 0.5f, 0.5f);
        }

        // ---------------------------------------------------------------- hopping

        bool leaps; // a walker in the air

        void HopTo(Vector3 to, float high, float seconds)
        {
            hopFrom = transform.position;
            hopTo = to;
            hopHigh = high;
            hopLong = seconds;
            hopTime = 0f;
            grounded = false;
        }

        /// <summary>Hops to the next place on the way, further when it is in a hurry. False when that is not possible.</summary>
        bool HopOn(bool hurry)
        {
            if (!Travelling || Hopping) return false;
            Vector3 p = transform.position;
            if (herd.InTheWay(this, p, Flat(way[at] - p).normalized))
            {
                Stop();
                Rest(Random.Range(0.2f, 0.7f));
                return false;
            }
            int to = at;
            if (at + 1 < way.Count && Mathf.Abs(way[at].y - p.y) < 0.1f && Mathf.Abs(way[at + 1].y - p.y) < 0.1f && (hurry || Random.value < 0.4f) && herd.Paths.Straight(p, way[at + 1], this)) to++;
            if (herd.Paths.Stand(world.CellAt(way[to] + Vector3.up * 0.3f), Body) < 0f) { Stop(); return false; }
            float far = Flat(way[to] - p).magnitude, step = way[to].y - p.y;
            HopTo(way[to], hurry ? 0.42f : 0.32f, Mathf.Max(hurry ? 0.24f : 0.36f, far / (hurry ? 5.6f : 3.6f)) + (step > 0.1f ? 0.12f : step < -0.1f ? 0.08f * -step : 0f));
            at = to + 1;
            if (!Travelling) Arrived();
            return true;
        }

        void Hop(float dt)
        {
            Vector3 p = transform.position;
            hopTime = Mathf.Min(1f, hopTime + dt / hopLong);
            float t = hopTime, along = t, up = t, step = hopTo.y - hopFrom.y;
            if (step > 0.1f) // first up, then over the edge
            {
                along = Mathf.SmoothStep(0f, 1f, (t - 0.22f) / 0.78f);
                up = Mathf.SmoothStep(0f, 1f, t * 1.8f);
            }
            else if (step < -0.1f) // first out, then down
            {
                along = Mathf.SmoothStep(0f, 1f, t / 0.62f);
                up = Mathf.SmoothStep(0f, 1f, (t - 0.4f) / 0.6f);
            }
            Vector3 next = Vector3.Lerp(hopFrom, hopTo, along);
            next.y = Mathf.Lerp(hopFrom.y, hopTo.y, up) + hopHigh * 4f * t * (1f - t);
            rise = (next.y - p.y) / dt;
            Face(hopTo - hopFrom, dt, 11f);
            pace = Flat(hopTo - hopFrom).magnitude / hopLong;
            pitch = roll = 0f;
            transform.position = next;
            if (t < 1f) return;
            hopLong = 0f;
            rise = 0f;
            if (!leaps) pace = 0f;
            leaps = false;
            grounded = true;
            leftGround = Time.time;
            for (int i = 0; i < 4; i++) footY[i] = next.y;
        }

        void Face(Vector3 toward, float dt, float speed)
        {
            toward.y = 0f;
            if (toward.sqrMagnitude < 0.0001f) return;
            yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-speed * dt));
        }

        /// <summary>Turning the head towards Wick, in degrees from straight ahead.</summary>
        float LookAtWick(float most) => Mathf.Clamp(Mathf.DeltaAngle(yaw, Mathf.Atan2(ToWick.x, ToWick.z) * Mathf.Rad2Deg), -most, most);
    }
}
