using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// Life in the air. Butterflies go from flower to flower, birds fly in flocks and scatter, hawks circle and dive, and
    /// dragons rule their burnt mountains: they soar, carry off their prey, and sweep low over anyone who comes too near.
    /// </summary>
    public partial class Creature
    {
        enum Air : byte { Soar, Dive, Carry, Climb, Land, Sit, Pass, Rise }

        Air air;
        float airSince, turning, low, nextLow, nextLook, round, strike, passAgain;
        bool flaps;
        Vector3 middle, seat;
        /// <summary>Who holds it in the claws, when it has been caught from the air.</summary>
        public Creature Carrier { get; private set; }

        void Now(Air next)
        {
            air = next;
            airSince = Time.time;
        }

        void WakeWings()
        {
            middle = transform.position;
            round = Random.value * 360f;
            huntAgain = Time.time + Random.Range(6f, 25f);
            passAgain = Time.time + Random.Range(12f, 30f);
            strike = Time.time + Random.Range(10f, 40f);
            restless = Time.time + Random.Range(8f, 30f);
            speed = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * Kind.Walk;
            pace = Kind.Walk;
        }

        /// <summary>Height of the ground, also where the land is only known from far away. Very low over open sky.</summary>
        float Under(Vector3 p) => world.GroundHeight(p.x, p.z);

        void LiveInTheAir(float dt)
        {
            if (Time.time - thoughtAt > 1f) { Soul.Pass(Kind, Time.time - thoughtAt, false, false); thoughtAt = Time.time; Soul.Thirst = 0f; }
            switch (Kind.Wings)
            {
                case Wings.Flutter: Flutter(dt); break;
                case Wings.Flock: Flock(dt); break;
                case Wings.Hawk: Hawk(dt); break;
                case Wings.Dragon: Dragon(dt); break;
                default: Fly(dt); break;
            }
        }

        // ---------------------------------------------------------------- how wings move

        /// <summary>Flies in wide, leaning curves towards a place, and never lower over the land ahead than it should.</summary>
        void Wing(Vector3 goal, float cruise, float turnRate, float clear, float dt)
        {
            Vector3 p = transform.position, ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            if (Time.time >= nextLow)
            {
                nextLow = Time.time + 0.15f;
                low = Under(p);
                for (int i = 1; i <= 3; i++) low = Mathf.Max(low, Under(p + ahead * (cruise * 0.45f * i)));
            }
            goal.y = Mathf.Max(goal.y, low + clear);
            Vector3 to = goal - p;
            float want = Mathf.Clamp(Mathf.DeltaAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg) * 2.2f, -turnRate, turnRate);
            turning = Mathf.Lerp(turning, want, 1f - Mathf.Exp(-3.5f * dt));
            yaw += turning * dt;
            rise = Mathf.Lerp(rise, Mathf.Clamp(to.y * 1.1f, -cruise * 0.7f, cruise * 0.55f), 1f - Mathf.Exp(-2.6f * dt));
            pace = Mathf.Lerp(pace, cruise, 1f - Mathf.Exp(-1.6f * dt));
            speed = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * pace + Vector3.up * rise;
            p += speed * dt;
            p.y = Mathf.Max(p.y, Mathf.Min(low + clear * 0.5f, p.y + cruise * 0.6f * dt));
            transform.position = p;
            Lean(dt);
        }

        /// <summary>Straight at something, faster than anything can run.</summary>
        void Swoop(Vector3 goal, float fast, float bend, float dt)
        {
            Vector3 p = transform.position, to = goal - p;
            float was = yaw;
            speed = Vector3.RotateTowards(speed, to.normalized * fast, bend * Mathf.Deg2Rad * dt, fast * 1.2f * dt);
            p += speed * dt;
            p.y = Mathf.Max(p.y, Under(p) + 0.12f * Height);
            transform.position = p;
            if (Flat(speed).sqrMagnitude > 0.2f) yaw = Mathf.Atan2(speed.x, speed.z) * Mathf.Rad2Deg;
            turning = Mathf.Lerp(turning, Mathf.DeltaAngle(was, yaw) / Mathf.Max(dt, 0.001f), 1f - Mathf.Exp(-6f * dt));
            pace = Flat(speed).magnitude;
            rise = speed.y;
            Lean(dt);
        }

        void Lean(float dt)
        {
            float ease = 1f - Mathf.Exp(-5f * dt);
            roll = Mathf.Lerp(roll, Mathf.Clamp(-turning * (Kind.Wings == Wings.Dragon ? 1.1f : 0.5f), -52f, 52f), ease);
            pitch = Mathf.Lerp(pitch, Mathf.Clamp(Mathf.Atan2(rise, Mathf.Max(pace, 1f)) * Mathf.Rad2Deg, -65f, 45f), ease);
        }

        /// <summary>Round and round over a place that wanders about slowly.</summary>
        void Circle(float wide, float high, float cruise, float turnRate, float clear, float dt)
        {
            if (Time.time >= nextAim)
            {
                nextAim = Time.time + Random.Range(14f, 26f);
                side = Random.value < 0.3f ? -side : side;
                for (int go = 0; go < 8; go++)
                {
                    Vector2 off = Random.insideUnitCircle * Kind.Roam;
                    Vector3 spot = Spot + new Vector3(off.x, 0f, off.y);
                    if (!world.LandAt(spot.x, spot.z) || herd.Paths.RegionAt(spot) != Home) continue;
                    middle = spot;
                    break;
                }
            }
            Vector3 p = transform.position;
            float angle = Mathf.Atan2(p.x - middle.x, p.z - middle.z) + 0.9f * side;
            Vector3 goal = middle + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * wide;
            goal.y = Mathf.Max(Under(goal), Under(middle)) + high + high * 0.25f * Mathf.Sin(clock * 0.23f + Soul.Id);
            Wing(goal, cruise, turnRate, clear, dt);
        }

        // ---------------------------------------------------------------- butterflies

        void Flutter(float dt)
        {
            Vector3 p = transform.position;
            bool bothered = WickAway < 1.7f && wick.Velocity.magnitude > 1f || Time.time < alarmed;
            if (air == Air.Sit)
            {
                pace = 0f;
                speed = Vector3.zero;
                pitch = roll = 0f;
                Soul.Hunger = Mathf.Max(0f, Soul.Hunger - dt * 0.06f);
                transform.position = Vector3.Lerp(p, seat, 1f - Mathf.Exp(-6f * dt));
                if (bothered || Time.time - airSince > 3f + 5f * Soul.Lazy || !world.PlantAt(world.CellAt(seat))) { Now(Air.Soar); nextAim = 0f; scared = bothered ? 1f : 0f; }
                return;
            }
            if (air == Air.Land && (seat - p).magnitude < 0.35f) { Now(Air.Sit); return; }
            if (air == Air.Land && Time.time - airSince > 7f) { Now(Air.Soar); nextAim = 0f; }
            if (air == Air.Land) aim = seat;
            else if (Time.time >= nextAim || (aim - p).sqrMagnitude < 0.4f)
            {
                nextAim = Time.time + Random.Range(1f, 2.6f);
                // To a flower it sees, or just a little further.
                for (int i = 0; i < 7 && air == Air.Soar && !bothered; i++)
                {
                    Vector2 off = Random.insideUnitCircle * 9f;
                    Vector3Int c = world.CellAt(p + new Vector3(off.x, 0f, off.y));
                    c.y = world.TopOf(c.x, c.z);
                    if (c.y <= 0 || Mathf.Abs(c.y - p.y) > 7f || !world.PlantAt(c)) continue;
                    seat = world.CellCenter(c) + Vector3.up * 0.32f;
                    if (herd.Taken(seat, this) || !AtHome(seat)) continue;
                    Now(Air.Land);
                }
                if (air == Air.Soar)
                {
                    Vector2 off = Random.insideUnitCircle * 6f;
                    aim = p + new Vector3(off.x, 0f, off.y);
                    if (!AtHome(aim) || Vector3.Distance(Flat(aim), Flat(Spot)) > Kind.Roam) aim = Vector3.Lerp(p, Spot, 0.4f);
                    aim.y = Mathf.Max(Under(aim), p.y - 3f) + Random.Range(0.9f, 2.8f);
                }
            }
            // Up and down with every beat, never quite straight.
            Vector3 wobble = new Vector3(Mathf.Sin(clock * 3.1f + Soul.Id), Mathf.Sin(clock * 6.3f + Soul.Id * 2f) * 1.6f, Mathf.Cos(clock * 2.7f + Soul.Id * 3f)) * 0.7f;
            Dart(Vector3.ClampMagnitude((aim - p) * 1.6f, scared > 0f ? Kind.Run : Kind.Walk) + wobble, false, dt);
            pitch = Mathf.Lerp(pitch, 0f, dt * 4f);
        }

        // ---------------------------------------------------------------- flocks

        Creature first;
        float nextSeek;

        void Flock(float dt)
        {
            Vector3 p = transform.position;
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + Random.Range(0.4f, 0.7f);
                first = this;
                Creature prey = null;
                float nearest = 15f;
                foreach (Creature c in herd.Everyone)
                {
                    if (c == null || c.Dead || c == this) continue;
                    float d = Vector3.Distance(c.transform.position, p);
                    Relation other = Species.Between(Kind, c.Kind);
                    if (c.Soul.Family == Soul.Family && c.Kind == Kind) { if (c.Soul.Id < first.Soul.Id) first = c; }
                    else if (other == Relation.Threat && d < (c.air == Air.Dive ? 17f : 9f)) { danger = c.transform.position; scared = 3.5f; if (air != Air.Soar) Now(Air.Soar); }
                    else if (other == Relation.Food && d < nearest && Soul.Hunger > 0.4f && Time.time > huntAgain && c.air != Air.Sit) { nearest = d; prey = c; }
                }
                if (air == Air.Soar && prey != null && scared <= 0f && herd.Paths.Clear(p, prey.Centre)) { quarry = prey; Now(Air.Dive); }
                if (WickAway < Kind.ShyOfWick * (wick.Velocity.magnitude > wick.WalkSpeed ? 1.6f : 1f) && air >= Air.Land)
                {
                    // One is startled and the whole flock goes up.
                    foreach (Creature c in herd.Everyone) if (c != null && !c.Dead && c.Kind == Kind && c.Soul.Family == Soul.Family && c.air >= Air.Land) { c.Now(Air.Climb); c.danger = wick.transform.position; c.strike = Time.time + Random.Range(25f, 50f); }
                    Voice(1f);
                }
            }
            Chat(Kind.ChatEvery);
            float clear = 5f + 0.4f * Height;
            switch (air)
            {
                case Air.Sit:
                    pace = turning = rise = 0f;
                    speed = Vector3.zero;
                    pitch = roll = 0f;
                    Soul.Hunger = Mathf.Max(0f, Soul.Hunger - dt * 0.03f);
                    transform.position = Vector3.Lerp(p, seat, 1f - Mathf.Exp(-8f * dt));
                    if (Time.time - airSince > 14f + 18f * Soul.Lazy) { strike = Time.time + Random.Range(25f, 60f); Now(Air.Climb); }
                    return;
                case Air.Land:
                {
                    float away = (seat - p).magnitude;
                    if (away < 0.4f) { Now(Air.Sit); return; }
                    if (Time.time - airSince > 14f) { strike = Time.time + 20f; Now(Air.Soar); return; }
                    if (away > 7f) Wing(seat + Vector3.up * 3f, Kind.Walk, 150f, 2f, dt);
                    else Swoop(seat, Mathf.Max(1.6f, away * 1.3f), 400f, dt);
                    return;
                }
                case Air.Climb:
                    Wing(p + (Flat(p - danger).normalized * 9f + Vector3.up * 9f), Kind.Run, 160f, clear, dt);
                    if (Time.time - airSince > 3f) Now(Air.Soar);
                    return;
                case Air.Dive:
                    if (quarry == null || quarry.Dead || Time.time - airSince > 5f) { huntAgain = Time.time + 8f; Now(Air.Climb); danger = p + Vector3.down; return; }
                    Swoop(quarry.Centre, Kind.Run, 260f, dt);
                    if (Vector3.Distance(quarry.Centre, p) < 0.75f)
                    {
                        herd.Swallowed(quarry, false);
                        Soul.Hunger = Mathf.Max(0f, Soul.Hunger - 0.3f);
                        huntAgain = Time.time + 25f;
                        Voice(0.8f);
                        Now(Air.Climb);
                    }
                    return;
            }
            if (scared > 0f)
            {
                // Everyone in another direction.
                Vector3 off = Quaternion.Euler(0f, (Soul.Id % 7 - 3) * 32f, 0f) * Flat(p - danger).normalized * 14f;
                Wing(p + off + Vector3.up * (Soul.Id % 2 == 0 ? 5f : -3f), Kind.Run, 220f, clear * 0.5f, dt);
                return;
            }
            bool trees = Kind.Kind == Creatures.Kind.Chirrup;
            if (Time.time > strike && Time.time > nextSeek && (first == this || first != null && first.air >= Air.Land && first.air <= Air.Sit))
            {
                nextSeek = Time.time + 0.4f;
                Vector3 near = first == this ? Vector3.Lerp(p, middle, 0.4f) : first.seat;
                float wide = first == this ? 13f : trees ? 5f : 3.5f;
                if (trees && FindPerch(near, wide, true) || (!trees || Random.value < 0.15f) && FindSeat(near, wide)) { Now(Air.Land); return; }
            }
            if (first == null || first == this) Circle(13f, clear + 5f, Kind.Walk, 75f, clear, dt);
            else
            {
                // Its own place behind the first one, a little restless.
                int n = Soul.Id % 6 + 1;
                Vector3 place = first.transform.position + Quaternion.Euler(0f, first.yaw, 0f) * new Vector3((n % 2 * 2 - 1) * (1f + n * 0.55f), Mathf.Sin(clock * 0.9f + n) * 0.7f, -0.9f * n) * Mathf.Max(1f, Height);
                Vector3 gap = place - p;
                Wing(place + first.speed * 0.7f, Mathf.Clamp(first.pace + Vector3.Dot(gap, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward) * 0.8f, Kind.Walk * 0.75f, Kind.Run), 150f, clear * 0.8f, dt);
            }
        }

        /// <summary>Where nothing but its feet touches: the top of a tree, or level ground with room for all of it.</summary>
        bool FindPerch(Vector3 near, float wide, bool trees)
        {
            bool dragon = Kind.Wings == Wings.Dragon;
            for (int go = 0; go < (dragon ? 14 : 8); go++)
            {
                Vector2 off = Random.insideUnitCircle * wide;
                Vector3Int c = world.CellAt(near + new Vector3(off.x, 0f, off.y));
                c.y = world.TopOf(c.x, c.z);
                if (c.y <= 0) continue;
                Vector3 at = world.CellCenter(c) + Vector3.down * 0.5f;
                if (Vector3.Distance(at, wick.transform.position) < Kind.ShyOfWick * 1.6f || !AtHome(at) || world.BlockIn(c) == Block.Water) continue;
                if (dragon)
                {
                    // All of it has to lie on level ground.
                    bool level = true;
                    for (int i = 0; i < 12 && level; i++)
                    {
                        Vector3 p = at + Quaternion.Euler(0f, i * 60f + (i / 6) * 30f, 0f) * Vector3.forward * (Height * (i < 6 ? 0.13f : 0.27f));
                        float gap = Under(p) - at.y;
                        level = gap <= (i < 6 ? 0.1f : 1.1f) && gap > (i < 6 ? -1.1f : -3.1f);
                    }
                    if (!level) continue;
                }
                else
                {
                    if (trees)
                    {
                        int top = 0;
                        for (int y = c.y + 17; y >= c.y; y--) if (world.SolidAt(new Vector3Int(c.x, y, c.z))) { top = y; break; }
                        if (top <= c.y || !world.BlockIn(new Vector3Int(c.x, top, c.z)).IsLeaf()) continue;
                        at.y += top + 1 - c.y;
                    }
                    else if (!herd.HasRoom(c, Kind.Kind)) continue;
                }
                seat = at + Vector3.up * (model.Stand * Height);
                if (herd.Taken(seat, this) || !herd.Paths.Clear(transform.position, seat + Vector3.up * (dragon ? 4f : 1f))) continue;
                return true;
            }
            return false;
        }

        /// <summary>What it sits on is still there.</summary>
        bool Held()
        {
            Vector3 feet = seat + Vector3.down * (model.Stand * Height);
            return world.SolidAt(world.CellAt(feet + Vector3.down * 0.4f)) && !world.SolidAt(world.CellAt(feet + Vector3.up * 0.4f));
        }

        /// <summary>Comes down in a curve, brakes with wide wings, and touches the ground softly. True while it is busy.</summary>
        bool ComeDown(float dt)
        {
            if (air != Air.Land) return false;
            Vector3 p = transform.position, gap = seat - p;
            float flat = Flat(gap).magnitude, near = 2.6f + Height * 0.8f;
            if (Time.time - airSince > 26f) { restless = Time.time + 15f; Now(Air.Climb); return true; }
            if (!braking && (flat > near || p.y > seat.y + Height * 0.7f + 3f)) { Wing(seat + Vector3.up * (Height * 0.35f + 1.5f), Mathf.Lerp(Kind.Walk * 0.6f, Kind.Walk, flat / 40f), Kind.Wings == Wings.Dragon ? 48f : 110f, 1f + Height * 0.22f, dt); return true; }
            braking = true;
            // Over the place it sinks, slower and slower.
            pace = Mathf.MoveTowards(pace, 0f, Kind.Walk * 0.9f * dt);
            Vector3 along = Flat(gap) * Mathf.Min(1f, 1.7f * dt);
            p += along;
            float drop = Mathf.Clamp((p.y - seat.y) * 1.3f, 0.5f, Kind.Walk * 0.6f);
            p.y = Mathf.MoveTowards(p.y, seat.y, drop * (flat < 1.2f + Height * 0.08f ? 1f : 0.35f) * dt);
            rise = -drop;
            speed = along / Mathf.Max(dt, 0.001f) + Vector3.down * drop;
            turning = Mathf.Lerp(turning, 0f, 4f * dt);
            pitch = Mathf.Lerp(pitch, 0f, 4f * dt);
            roll = Mathf.Lerp(roll, 0f, 4f * dt);
            transform.position = p;
            if (Kind.Wings == Wings.Dragon && p.y - seat.y < 6f && Time.time > nextFlame) { nextFlame = Time.time + 0.3f; Vector2 o = Random.insideUnitCircle * 4f; herd.Dust(new Vector3(p.x + o.x, Under(p) + 0.3f, p.z + o.y), AshColor, 1f); }
            if ((p - seat).sqrMagnitude > 0.05f) return true;
            Now(Air.Sit);
            braking = false;
            stay = Kind.Wings == Wings.Dragon ? Random.Range(26f, 55f) : Random.Range(10f, 26f) * (0.7f + Soul.Lazy);
            if (Kind.Wings == Wings.Dragon)
            {
                herd.Marks.Break(seat, 4.5f, AshColor, 16f, false);
                herd.Quake(seat, 0.6f);
                herd.Feel.PlaySound(herd.Feel.Sounds.Thud, 0.9f * Mathf.InverseLerp(70f, 8f, WickAway));
                herd.Ring(seat, 9f, AshColor);
            }
            return true;
        }
        static readonly Color AshColor = new Color(0.52f, 0.44f, 0.52f);
        bool braking;
        float stay, restless;

        /// <summary>Sits, looks about, and leaves when it has rested, when it is disturbed, or when it is hungry.</summary>
        bool SitThere(float dt)
        {
            if (air == Air.Rise)
            {
                // A crouch, a leap, and the first hard beats.
                float t = Time.time - airSince, wait = Kind.Wings == Wings.Dragon ? 0.38f : 0.05f, last = Kind.Wings == Wings.Dragon ? 2.1f : 0.6f;
                Vector3 p = transform.position;
                rise = t < wait ? 0f : Mathf.Lerp(rise, Kind.Walk * (Kind.Wings == Wings.Dragon ? 0.62f : 0.9f), 1f - Mathf.Exp(-5f * dt));
                pace = Mathf.MoveTowards(pace, t < wait ? 0f : Kind.Walk * 0.7f, Kind.Walk * 0.55f * dt);
                speed = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * pace + Vector3.up * rise;
                transform.position = p + speed * dt;
                if (t >= wait && t - dt < wait && Kind.Wings == Wings.Dragon) { herd.Dust(seat, AshColor, 2f); herd.Ring(seat, 10f, AshColor); herd.Quake(seat, 0.35f); herd.Feel.PlaySound(herd.Feel.Sounds.Sail, Mathf.InverseLerp(60f, 8f, WickAway)); }
                pitch = Mathf.Lerp(pitch, 0f, 3f * dt);
                if (t > last) { restless = Time.time + Random.Range(30f, 60f) * (1.3f - 0.6f * Soul.Lazy); Now(Air.Climb); }
                return true;
            }
            if (air != Air.Sit) return false;
            pace = rise = turning = 0f;
            speed = Vector3.zero;
            pitch = roll = 0f;
            transform.position = Vector3.Lerp(transform.position, seat, 1f - Mathf.Exp(-8f * dt));
            float since = Time.time - airSince;
            bool dragon = Kind.Wings == Wings.Dragon, runs = wick.Velocity.magnitude > wick.WalkSpeed * 1.1f;
            Soul.Tired = Mathf.Max(0f, Soul.Tired - dt * 0.02f);
            asleep = dragon && since > 7f && WickAway > (runs ? 26f : 13f) && Time.time > alarmed;
            if (!Held() || Time.time < alarmed || scared > 0f || since > stay * (DayNight.Night > 0.6f && dragon ? 3f : 1f)) { TakeOff(); return true; }
            float shy = Kind.ShyOfWick * (runs ? 1.5f : 1f);
            if (dragon && WickAway < 24f && !asleep && since > 1f)
            {
                // It turns towards the visitor and roars, before it has had enough.
                Vector3 to = ToWick;
                yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 26f * dt);
                if (WickAway < 17f && Time.time > nextRoar) { nextRoar = Time.time + 9f; Do("Roar", 2.3f); Roar(1f); herd.Quake(transform.position, 0.45f); }
            }
            if (WickAway < shy) { danger = wick.transform.position; passAgain = Mathf.Min(passAgain, Time.time + 6f); TakeOff(); } // and a dragon will not leave it at that
            return true;
        }
        bool asleep;
        float nextRoar;

        void TakeOff()
        {
            asleep = false;
            Now(Air.Rise);
            if (Kind.Wings != Wings.Dragon) Voice(0.8f);
        }

        /// <summary>For tests: what it is doing in the air or on its perch.</summary>
        public string AirNow => asleep ? "Sleep" : air.ToString();

        bool FindSeat(Vector3 near, float wide)
        {
            for (int go = 0; go < 5; go++)
            {
                Vector2 off = Random.insideUnitCircle * wide;
                Vector3Int c = world.CellAt(near + new Vector3(off.x, 0f, off.y));
                c.y = world.TopOf(c.x, c.z);
                if (c.y <= 0 || !herd.HasRoom(c, Kind.Kind)) continue;
                seat = world.CellCenter(c) + Vector3.down * 0.5f + Vector3.up * (model.Stand * Height);
                if (herd.Taken(seat, this) || Vector3.Distance(seat, wick.transform.position) < Kind.ShyOfWick * 1.5f || !herd.Paths.Clear(transform.position, seat + Vector3.up)) continue;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- hunters of the air

        /// <summary>The best thing to eat that can be seen from up here.</summary>
        Creature PreyBelow(float far)
        {
            Creature best = null;
            float most = 0f;
            foreach (Creature c in herd.Everyone)
            {
                if (c == null || c.Dead || c.Carrier != null || Species.Between(Kind, c.Kind) != Relation.Food || c.Doing == Deed.Hide || c.InCave && !c.Kind.Flies) continue;
                float away = Flat(c.transform.position - transform.position).magnitude;
                if (away > far || Vector3.Distance(Flat(c.transform.position), Flat(Spot)) > Kind.Roam * 1.5f || (c.transform.position - wick.transform.position).sqrMagnitude < 9f) continue;
                float good = (1.2f - away / far) * (c.Soul.Young ? 1.3f : 1f) * (c.Kind.Flies ? 0.6f : 1f);
                if (good <= most || !herd.Paths.Clear(transform.position + Vector3.down, c.Centre + Vector3.up * 0.4f)) continue;
                most = good;
                best = c;
            }
            return best;
        }

        /// <summary>Dives, grabs and carries off. True while it is busy with that.</summary>
        bool HuntFromAbove(float fast, float bend, float far, float dt)
        {
            Vector3 p = transform.position;
            if (air == Air.Soar && Soul.Hunger > 0.35f && Time.time > huntAgain && Time.time >= nextLook)
            {
                nextLook = Time.time + 0.6f;
                quarry = PreyBelow(far);
                if (quarry != null) { Now(Air.Dive); Doing = Deed.Hunt; Voice(1f); }
            }
            if (air == Air.Dive)
            {
                float away = quarry == null ? 0f : Vector3.Distance(quarry.Centre, p);
                if (quarry == null || quarry.Dead || quarry.Doing == Deed.Hide && away > 4f || Time.time - airSince > 9f) { Miss(); return true; }
                Vector3 lead = quarry.Centre + quarry.Drive * Mathf.Clamp(away / fast, 0f, 1f) + Vector3.up * (0.1f * Height);
                Swoop(lead, fast, bend * (away < 6f ? 1.8f : 1f), dt);
                if (away > Kind.Reach + quarry.Body.Radius) return true;
                Do("Attack", 0.6f);
                if (Random.value > (quarry.Doing == Deed.Flee ? 0.62f : 0.9f)) { quarry.Hurt(0.6f, this); Miss(); return true; }
                quarry.Snatch(this);
                herd.Dust(quarry.transform.position, new Color(0.8f, 0.72f, 0.62f), 0.5f + Height * 0.05f);
                Now(Air.Carry);
                Doing = Deed.Feast;
                return true;
            }
            if (air == Air.Carry)
            {
                Vector3 home = Spot;
                home.y = Under(p) + Height * 1.5f + 16f;
                if (Flat(home - p).magnitude < 14f) home = p + Quaternion.Euler(0f, yaw + 50f, 0f) * Vector3.forward * 20f + Vector3.up * 4f;
                Wing(home, Kind.Walk * 1.15f, 45f, 8f, dt);
                if (Time.time - airSince < 11f && quarry != null) return true;
                if (quarry != null) herd.Swallowed(quarry, true);
                quarry = null;
                Soul.Hunger = 0f;
                huntAgain = Time.time + 60f;
                Doing = Deed.Wander;
                Now(Air.Soar);
                return true;
            }
            if (air != Air.Climb) return false;
            Wing(p + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 16f + Vector3.up * 14f, Kind.Walk * 1.3f, 60f, 6f, dt);
            if (Time.time - airSince > 3.5f) { Now(Air.Soar); Doing = Deed.Wander; }
            return true;
        }

        void Miss()
        {
            huntAgain = Time.time + Random.Range(12f, 22f);
            quarry = null;
            Doing = Deed.Wander;
            Now(Air.Climb);
        }

        void Snatch(Creature by)
        {
            Carrier = by;
            if (!Dead) Die();
        }

        void Hawk(float dt)
        {
            Vector3 p0 = transform.position;
            if (Doing != Deed.Hunt && Doing != Deed.Feast) Doing = air == Air.Sit ? Deed.Rest : Deed.Wander;
            Chat(Kind.ChatEvery);
            if (SitThere(dt) || ComeDown(dt)) return;
            if (air == Air.Soar && Time.time > restless && Time.time > nextSeek)
            {
                nextSeek = Time.time + 0.5f;
                if ((Soul.Hunger < 0.35f || Time.time < huntAgain) && FindPerch(Vector3.Lerp(p0, middle, 0.5f), 16f, Random.value < 0.75f)) { Now(Air.Land); return; }
            }
            if (!HuntFromAbove(17f, 150f, 42f, dt)) Circle(15f, 17f, Kind.Walk, 48f, 11f, dt);
        }

        // ---------------------------------------------------------------- dragons

        static readonly Color Fire = new Color(1f, 0.48f, 0.16f);

        void Roar(float level)
        {
            gapeUntil = Time.time + 1.7f;
            herd.Feel.PlaySound(herd.Feel.Sounds.Roar, level * Mathf.InverseLerp(130f, 12f, WickAway));
        }

        void Dragon(float dt)
        {
            Vector3 p = transform.position, to = ToWick;
            float away = Flat(to).magnitude;
            if (Doing != Deed.Hunt && Doing != Deed.Feast && Doing != Deed.Stalk) Doing = asleep ? Deed.Sleep : air == Air.Sit ? Deed.Rest : Deed.Wander;
            if (Time.time > nextSound) { nextSound = Time.time + Random.Range(18f, 34f); if (!asleep) Roar(0.55f); }
            if (SitThere(dt) || ComeDown(dt)) return;

            // Whoever walks through its land is shown who rules here.
            if (air == Air.Soar && Time.time > passAgain && away < 60f && Vector3.Distance(Flat(wick.transform.position), Flat(Spot)) < Kind.Roam * 1.4f && wick.transform.position.y > Under(wick.transform.position) - 3f && herd.Paths.Clear(p + Vector3.down * 2f, wick.transform.position + Vector3.up * 2.4f))
            {
                Now(Air.Pass);
                Doing = Deed.Stalk;
                strike = 0f;
                Roar(1f);
            }
            if (air == Air.Pass)
            {
                Swoop(wick.transform.position + Vector3.up * (2.6f + 0.17f * Height), 20f, 62f, dt);
                if (away < 24f && strike == 0f) { strike = Time.time; Do("Attack", 1.5f); }
                if (strike > 0f && Time.time > nextFlame)
                {
                    // Sparks fly ahead of it.
                    nextFlame = Time.time + 0.11f;
                    Vector3 mouth = p + transform.forward * (0.3f * Height) + transform.up * (0.1f * Height);
                    herd.Dust(mouth + transform.forward * Random.Range(1f, 5f) + Random.insideUnitSphere, Fire, Random.Range(0.6f, 1.2f));
                }
                if (Vector3.Distance(p, wick.transform.position) < 5f + 0.2f * Height)
                {
                    wick.Douse(6f); // the wind of its wings blows the light out
                    herd.Feel.PlaySound(herd.Feel.Sounds.Douse, 0.7f);
                    herd.Feel.PlaySound(herd.Feel.Sounds.Sail, 1f);
                    herd.Quake(wick.transform.position, 0.55f);
                    if (wick.Vitals.Harm(20f, p, "Struck by a Cindrake")) wick.Knock(Flat(speed).normalized * 9f);
                    WicksPassed++;
                    passAgain = Time.time + Random.Range(45f, 85f);
                    Doing = Deed.Wander;
                    Now(Air.Climb);
                }
                else if (Time.time - airSince > 11f) { passAgain = Time.time + 25f; Doing = Deed.Wander; Now(Air.Climb); }
                return;
            }
            if (air == Air.Soar && Time.time > restless && Time.time > nextSeek)
            {
                nextSeek = Time.time + 0.5f;
                if ((Soul.Hunger < 0.5f || Time.time < huntAgain) && FindPerch(Vector3.Lerp(p, middle, 0.6f), 34f, false)) { Now(Air.Land); braking = false; return; }
            }
            if (!HuntFromAbove(21f, 75f, 75f, dt)) Circle(30f, 27f, Kind.Walk, 26f, 15f, dt);
        }
        float nextFlame;
        /// <summary>For tests: how often it swept over Wick.</summary>
        public int WicksPassed { get; private set; }

        /// <summary>Which motion fits: gliding, beating its wings, diving, or sitting.</summary>
        void ShowWings()
        {
            if (Time.time < doneAt) return;
            if (air == Air.Sit) { Show(asleep && model.Has("Rest") ? "Rest" : "Sit", asleep ? 1.4f : Kind.Wings == Wings.Dragon ? 0.55f : 0.25f, 1f); return; }
            if (air == Air.Rise && model.Has("Rise") && Time.time - airSince < 0.55f) { Show("Rise", 0.15f, 1.4f); return; }
            if (air == Air.Rise) { Show("Fly", 0.2f, 1.45f); return; }
            if (air == Air.Land && braking) { Show(model.Has("Land") ? "Land" : "Fly", 0.35f, model.Has("Land") ? 1f : 1.5f); return; }
            if ((air == Air.Dive || air == Air.Pass) && model.Has("Dive") && speed.y < -2f) { Show("Dive", 0.25f, 1f); return; }
            // Long glides, and a few beats when it climbs or feels like it.
            float beat = rise * 0.35f + (Mathf.PerlinNoise(clock * 0.35f, Soul.Id * 7.1f) - 0.5f) * 3f + (Kind.Wings == Wings.Flock ? 0.9f : Kind.Wings == Wings.Dragon ? 1.15f : 0f) + (scared > 0f || air == Air.Climb || air == Air.Carry ? 2f : 0f);
            if (Kind.Wings == Wings.Flutter) beat = 1f;
            flaps = beat > (flaps ? -0.2f : 0.45f);
            if (flaps) Show("Fly", 0.3f, 1f + Mathf.Clamp(rise * 0.06f, -0.2f, 0.4f) + (scared > 0f ? 0.5f : 0f)); else Show("Glide", 0.35f, 1f);
        }

        Transform jaw;
        Quaternion jawShut;
        float gape, gapeUntil;

        /// <summary>The mouth is shut, except to roar, to screech and to bite.</summary>
        void Jaw()
        {
            if (jaw == null) return;
            bool wide = Time.time < doneAt && (playing == "Roar" || playing == "Attack");
            float want = wide ? 34f : Time.time < gapeUntil ? 25f : 0f;
            gape = Mathf.Lerp(gape, want, 1f - Mathf.Exp(-(want > gape ? 14f : 8f) * Mathf.Min(Time.deltaTime, 0.05f)));
            float shiver = wide || Time.time < gapeUntil ? 2.5f * Mathf.Sin(Time.time * 31f) : 0f;
            jaw.localRotation = jawShut * Quaternion.Euler(gape + shiver, 0f, 0f);
        }
        /// <summary>For tests, in degrees.</summary>
        public float MouthOpen => gape;

        Transform[] neckBones, tailBones;
        Quaternion[] posed, bent;
        float swing, swingFast, nod;

        /// <summary>A long body is never stiff: the neck leads into a turn, the tail follows late, and on the ground the head watches.</summary>
        void Bend()
        {
            if (Kind.Wings != Wings.Dragon || !skin.isVisible && !AlwaysPose) return;
            if (neckBones == null)
            {
                var n = new System.Collections.Generic.List<Transform>();
                var t = new System.Collections.Generic.List<Transform>();
                foreach (Transform b in body.GetComponentsInChildren<Transform>())
                {
                    if (b.name.StartsWith("Tail.")) t.Add(b);
                    if (b.name == "Spine.006" || b.name == "Spine.007" || b.name == "Spine.008" || b.name == "Spine.009" || b.name == "SkullControl") n.Add(b);
                }
                neckBones = n.ToArray();
                tailBones = t.ToArray();
                posed = new Quaternion[n.Count + t.Count];
                bent = new Quaternion[posed.Length];
            }
            // Where the animator has not moved a bone since the last frame, the bend of that frame is taken back first.
            for (int i = 0; i < posed.Length; i++)
            {
                Transform b = i < neckBones.Length ? neckBones[i] : tailBones[i - neckBones.Length];
                if (b.localRotation == bent[i]) b.localRotation = posed[i];
                posed[i] = b.localRotation;
            }
            float dt = Mathf.Min(Time.deltaTime, 0.05f), want = Mathf.Clamp(turning * 1.5f, -48f, 48f), wantNod = 0f;
            Vector3 to = ToWick;
            float aside = Mathf.DeltaAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
            if (!asleep && WickAway < 34f && (air == Air.Sit || air == Air.Pass) && Mathf.Abs(aside) < 110f)
            {
                want = Mathf.Clamp(aside, -70f, 70f);
                wantNod = air == Air.Sit ? Mathf.Clamp((transform.position.y + 0.3f * Height - wick.transform.position.y) / Mathf.Max(3f, Flat(to).magnitude) * 40f, -10f, 34f) : 16f;
            }
            nod = Mathf.Lerp(nod, asleep ? 0f : wantNod, 1f - Mathf.Exp(-3f * dt));
            // The tail is a slow spring behind the turn.
            swingFast += ((-turning * 1.7f - swing) * 9f - swingFast * 2.6f) * dt;
            swing = Mathf.Clamp(swing + swingFast * dt, -75f, 75f);
            headYaw = Mathf.Lerp(headYaw, asleep ? 0f : want, 1f - Mathf.Exp(-3.5f * dt));
            Vector3 up = transform.up, right = transform.right;
            foreach (Transform b in neckBones) b.rotation = Quaternion.AngleAxis(headYaw / neckBones.Length, up) * Quaternion.AngleAxis(nod / neckBones.Length, right) * b.rotation;
            float climb = air == Air.Sit ? 0f : Mathf.Clamp(rise * 1.6f, -22f, 22f);
            for (int i = 0; i < tailBones.Length; i++) tailBones[i].rotation = Quaternion.AngleAxis(swing * -0.16f, up) * Quaternion.AngleAxis(climb * 0.12f, right) * tailBones[i].rotation;
            for (int i = 0; i < bent.Length; i++) bent[i] = (i < neckBones.Length ? neckBones[i] : tailBones[i - neckBones.Length]).localRotation;
        }
    }
}
