using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// Life under the sand. The great worm sees nothing, but it feels every step on the dunes. It comes nearer below the
    /// ground, the sand trembles, and then it bursts out. Standing still, or stepping onto rock, shakes it off.
    /// </summary>
    public partial class Creature
    {
        enum Below : byte { Roam, Follow, Tremble, Burst, Sink }

        Below below;
        float belowSince, nextFeel, stillSince, nextDust, wickAgain, showAgain;
        Vector3 hole, prowl, leap;
        bool afterWick, bit;
        readonly List<Vector3> trail = new List<Vector3>(); // where the head has been, newest at the end
        Transform[] rings;
        const float Deep = 4.5f, LeapTime = 2.5f;

        /// <summary>Part of it is above the ground.</summary>
        public bool Surfaced => below == Below.Burst || below == Below.Sink;
        /// <summary>For tests: how often it threw Wick, and swallowed something.</summary>
        public int WicksThrown { get; private set; }
        public int Swallows { get; private set; }

        void Now(Below next)
        {
            below = next;
            belowSince = Time.time;
        }

        void WakeWorm()
        {
            prowl = transform.position;
            wickAgain = Time.time + 10f;
            showAgain = Time.time + Random.Range(8f, 20f);
            Doing = Deed.Wander;
        }

        /// <summary>Sand to the surface, the only thing it can swim through.</summary>
        bool Dune(Vector3 p)
        {
            Vector3Int c = world.CellAt(p);
            int top = world.TopOf(c.x, c.z);
            return top > 0 && world.BlockIn(new Vector3Int(c.x, top - 1, c.z)) == Block.Sand;
        }

        /// <summary>It stands right on the sand, not on a floor or a rock.</summary>
        bool OnSand(Vector3 feet) => world.BlockIn(world.CellAt(feet + Vector3.down * 0.3f)) == Block.Sand;

        void LiveBelow(float dt)
        {
            if (Time.time - thoughtAt > 1f) { Soul.Pass(Kind, Time.time - thoughtAt, false, false); thoughtAt = Time.time; Soul.Thirst = 0f; }
            Vector3 p = transform.position;
            float since = Time.time - belowSince;
            switch (below)
            {
                case Below.Roam:
                    Feel();
                    if (below != Below.Roam) return;
                    if (Flat(prowl - p).magnitude < 2f || since > 12f)
                    {
                        Now(Below.Roam);
                        for (int go = 0; go < 10; go++)
                        {
                            Vector2 off = Random.insideUnitCircle * Kind.Roam;
                            Vector3 to = Spot + new Vector3(off.x, 0f, off.y);
                            if (!Dune(to) || !AtHome(to)) continue;
                            prowl = to;
                            break;
                        }
                    }
                    Dig(prowl, Kind.Walk, dt);
                    if (WickAway < 40f) Furrow(transform.position);
                    // Sometimes it just leaps out of the dunes like a whale.
                    if (Time.time > showAgain && WickAway > 13f && Dune(p) && Dune(p + Flat(prowl - p).normalized * 9f)) { afterWick = false; quarry = null; hole = p; Leap(prowl - p); }
                    return;

                case Below.Follow:
                {
                    Feel();
                    Vector3 target = afterWick ? wick.transform.position : quarry != null ? quarry.transform.position : p;
                    bool gone = !afterWick && (quarry == null || quarry.Dead) || since > 22f || Time.time - stillSince > 2.4f || Flat(target - p).magnitude > 46f;
                    if (gone) { quarry = null; afterWick = false; Doing = Deed.Wander; Now(Below.Roam); return; }
                    Dig(target, Kind.Run, dt);
                    if (Time.time > nextDust)
                    {
                        // A wave of sand gives it away.
                        nextDust = Time.time + 0.22f;
                        Furrow(p);
                        if (Dune(p)) herd.Dust(new Vector3(p.x, Under(p) + 0.2f, p.z), DuneColor, 0.75f);
                        herd.Feel.PlaySound(herd.Feel.Sounds.Sand, 0.5f * Mathf.InverseLerp(30f, 3f, WickAway));
                    }
                    if (Flat(target - p).magnitude > 2.2f || !Dune(p)) return;
                    hole = target + Vector3.ClampMagnitude(Flat(afterWick ? wick.Velocity : quarry.Drive) * 1.7f, 9f); // where it is going to be; a turn saves it
                    if (!Dune(hole)) hole = p;
                    hole.y = Under(hole);
                    herd.Feel.PlaySound(herd.Feel.Sounds.Rumble, Mathf.InverseLerp(45f, 6f, WickAway));
                    herd.MakeNoise(hole, 1f, 3f, true);
                    Now(Below.Tremble);
                    herd.Marks.Break(hole, 3.2f, DuneColor, 7f, false); // the first cracks are the warning
                    return;
                }

                case Below.Tremble:
                    // Time enough to run, for those who notice.
                    transform.position = Vector3.Lerp(p, hole + Vector3.down * Deep, 1f - Mathf.Exp(-4f * dt));
                    if (Time.time > nextDust)
                    {
                        nextDust = Time.time + Mathf.Lerp(0.24f, 0.07f, since / 1.4f);
                        Vector2 off = Random.insideUnitCircle * 2.2f;
                        Vector3 at = hole + new Vector3(off.x, 0f, off.y);
                        herd.Dust(new Vector3(at.x, Under(at) + 0.3f, at.z), DuneColor, 0.6f + since * 0.6f);
                        herd.Quake(hole, 0.18f + 0.16f * since);
                    }
                    if (since > 1.4f) Leap(afterWick ? Flat(wick.Velocity) : quarry != null ? Flat(quarry.Drive) : Vector3.zero);
                    return;

                case Below.Burst:
                {
                    float t = since / LeapTime, was = Mathf.Max(0f, t - dt / LeapTime);
                    Vector3 now = Arc(t), step = now - Arc(was);
                    if (step.sqrMagnitude > 1e-6f) speed = step / Mathf.Max(dt, 0.001f);
                    transform.position = now;
                    if (t < 0.42f) Swallow(now);
                    if (was < 0.7f && t >= 0.7f) { herd.Marks.Break(now, Length * 0.3f, DuneColor, 22f, true); herd.Dust(new Vector3(now.x, Under(now), now.z), DuneColor, 1.6f); herd.Quake(now, 0.5f); herd.Feel.PlaySound(herd.Feel.Sounds.Thud, 0.8f * Mathf.InverseLerp(50f, 6f, WickAway)); }
                    if (t >= 1f) { Now(Below.Sink); Doing = Deed.Wander; }
                    return;
                }

                case Below.Sink:
                    // The rest of it follows the head back into the ground.
                    Dig(p + Flat(leap) * 9f, 8f, dt);
                    if (since > 0.35f) Furrow(transform.position);
                    if (since < Length / 8f) return;
                    prowl = p;
                    showAgain = Time.time + Random.Range(20f, 45f);
                    Now(Below.Roam);
                    return;
            }
        }

        static readonly Color DuneColor = new Color(0.93f, 0.76f, 0.52f);
        float Length => Kind.Tall * size;

        /// <summary>Steps, felt through the sand. Running is loud, standing still is silent.</summary>
        void Feel()
        {
            if (Time.time < nextFeel) return;
            nextFeel = Time.time + 0.35f;
            float loudest = 0f;
            Creature food = null;
            bool isWick = false;
            Vector3 p = transform.position;
            float step = Flat(wick.Velocity).magnitude;
            if (step > 0.8f && wick.IsGrounded && Time.time > wickAgain && OnSand(wick.transform.position))
            {
                float level = Mathf.Lerp(0.7f, 1.5f, Mathf.InverseLerp(wick.WalkSpeed * 0.6f, wick.RunSpeed, step)) - Flat(ToWick).magnitude / 34f;
                if (level > 0.15f) { loudest = level; isWick = true; }
            }
            if (Soul.Hunger > 0.3f)
                foreach (Creature c in herd.Everyone)
                {
                    if (c == null || c.Dead || c.Kind.Flies || c.pace < 0.35f && !c.Hopping || Species.Between(Kind, c.Kind) != Relation.Food || !OnSand(c.transform.position)) continue;
                    float level = 0.55f + c.pace * 0.09f + (c == quarry ? 0.25f : 0f) - Flat(c.transform.position - p).magnitude / 36f;
                    if (level <= loudest) continue;
                    loudest = level;
                    food = c;
                    isWick = false;
                }
            if (loudest <= 0.1f) return;
            if (below == Below.Follow && (isWick != afterWick || food != quarry) && Time.time - stillSince < 1.2f) return; // stays with the one it follows
            afterWick = isWick;
            quarry = food;
            stillSince = Time.time;
            if (below != Below.Follow) { Now(Below.Follow); Doing = Deed.Hunt; }
        }

        /// <summary>Swims through the ground, well below the surface.</summary>
        void Dig(Vector3 to, float fast, float dt)
        {
            Vector3 p = transform.position;
            Face(to - p, dt, 3.5f);
            pace = Mathf.Lerp(pace, fast, 1f - Mathf.Exp(-2f * dt));
            Vector3 ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, next = p + ahead * (pace * dt);
            float ground = Under(next), deep = (ground < -100f ? p.y + Deep : ground) - Deep + 0.8f * Mathf.Sin(clock * 1.3f);
            if (AtHome(next) || Astray) { p.x = next.x; p.z = next.z; } else yaw += 120f * dt;
            p.y = Mathf.MoveTowards(p.y, deep, 7f * dt);
            speed = ahead * pace;
            transform.position = p;
        }

        /// <summary>The ground bulges and splits along the way it digs.</summary>
        void Furrow(Vector3 p)
        {
            if (Flat(p - lastFurrow).sqrMagnitude < 0.8f || !Dune(p)) return;
            lastFurrow = p;
            herd.Marks.Ridge(p, Flat(speed), 1.5f, DuneColor, 9f);
        }
        Vector3 lastFurrow;

        void Leap(Vector3 toward)
        {
            leap = Flat(toward).sqrMagnitude > 0.2f ? Flat(toward).normalized : Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward;
            hole.y = Under(hole);
            bit = false;
            yaw = Mathf.Atan2(leap.x, leap.z) * Mathf.Rad2Deg;
            Now(Below.Burst);
            herd.Marks.Break(hole, Length * 0.36f, DuneColor, 24f, true);
            herd.Dust(hole + Vector3.up * 0.5f, DuneColor, 2.4f);
            herd.Dust(hole + leap + Vector3.up, DuneColor, 1.8f);
            herd.Quake(hole, 0.95f);
            herd.Ring(hole, 11f, DuneColor);
            float near = Mathf.InverseLerp(60f, 6f, WickAway);
            herd.Feel.PlaySound(herd.Feel.Sounds.Thud, near);
            herd.Feel.PlaySound(herd.Feel.Sounds.Maw, near);
            herd.MakeNoise(hole, 1.2f, 5f, true);
        }

        /// <summary>The way of the head: straight up out of the sand, over, and down into it again.</summary>
        Vector3 Arc(float t)
        {
            t = Mathf.Clamp01(t);
            float tall = Length * 0.62f;
            Vector3 a = hole + Vector3.down * (Deep + 1f), b = hole + Vector3.up * (tall * 1.35f) - leap, c = hole + leap * (Length * 0.6f) + Vector3.up * (tall * 1.15f), d = hole + leap * (Length * 0.62f) + Vector3.down * (Deep + 2f);
            float u = 1f - t;
            return a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t);
        }

        void Swallow(Vector3 mouth)
        {
            float wide = Length * 0.075f + 1.1f;
            Vector3 gap = wick.transform.position + Vector3.up * 0.8f - mouth;
            if (!bit && Flat(gap).magnitude < wide && Mathf.Abs(gap.y) < 2.6f)
            {
                // Wick is not to its taste: up in the air, and the lantern goes out.
                bit = true;
                Vector3 aside = Flat(gap).magnitude > 0.3f ? Flat(gap).normalized : -leap;
                wick.Toss(aside * 11f + Vector3.up * 17f);
                wick.Vitals.Harm(32f, hole, "Thrown by a Dunemaw");
                wick.Douse(6f);
                WicksThrown++;
                herd.Feel.PlaySound(herd.Feel.Sounds.Douse, 0.8f);
                wickAgain = Time.time + Random.Range(28f, 45f);
            }
            for (int i = herd.Everyone.Count - 1; i >= 0; i--)
            {
                Creature c = herd.Everyone[i];
                if (c == null || c == this || c.Kind.Flies || c.Soul.Tame || c.Carrier != null || Species.Between(Kind, c.Kind) != Relation.Food) continue;
                Vector3 off = c.Centre - mouth;
                if (Flat(off).magnitude > wide + c.Body.Radius * 0.6f || Mathf.Abs(off.y) > 2.6f) continue;
                herd.Swallowed(c, false);
                Swallows++;
                Soul.Hunger = Mathf.Max(0f, Soul.Hunger - 0.55f);
            }
            if (Time.time > wickAgain) wickAgain = Time.time + 14f; // a moment to get away, also when it missed
        }

        /// <summary>Every ring of its body goes exactly where the head has been.</summary>
        void PoseRings()
        {
            Vector3 p = transform.position;
            if (rings == null)
            {
                rings = new Transform[18];
                foreach (Transform t in body.GetComponentsInChildren<Transform>()) if (t.name.StartsWith("Ring") && int.TryParse(t.name.Substring(4), out int i)) rings[i] = t;
                body.enabled = false;
                for (int i = 40; i > 0; i--) trail.Add(p + Vector3.down * (i * 0.4f));
            }
            if ((trail[trail.Count - 1] - p).sqrMagnitude > 0.09f) trail.Add(p);
            if (trail.Count > 160) trail.RemoveRange(0, 40);
            // Only drawn while some of it can be seen.
            skin.enabled = Surfaced || herd.Eye.y < Under(p) - 2f && WickAway < 40f;
            if (!skin.enabled) return;
            float step = Length / rings.Length, need = 0f, walked = 0f;
            int at = trail.Count - 1;
            Vector3 last = p, before = p + (speed.sqrMagnitude > 0.01f ? speed.normalized : Vector3.up);
            for (int i = 0; i < rings.Length; i++, need += step)
            {
                while (at > 0 && walked + (trail[at] - last).magnitude < need) { walked += (trail[at] - last).magnitude; last = trail[at--]; }
                Vector3 to = trail[at] - last, place = to.sqrMagnitude > 1e-6f ? last + to.normalized * Mathf.Min(need - walked, to.magnitude) : last;
                Vector3 ahead = before - place;
                if (ahead.sqrMagnitude < 1e-5f) ahead = transform.forward;
                Vector3 up = Vector3.Cross(ahead, Quaternion.Euler(0f, yaw, 0f) * Vector3.right);
                rings[i].SetPositionAndRotation(place, Quaternion.LookRotation(ahead, up.sqrMagnitude > 0.001f ? up : Vector3.up));
                before = place;
            }
        }
    }
}
