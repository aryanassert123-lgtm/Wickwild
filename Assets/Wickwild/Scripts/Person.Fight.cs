using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// Real fighting, moved every frame: run at the enemy, close the distance as they move, strike, and strike again. A blow
    /// never stops somebody who fights. The same for guards, brave people, bandits, and whoever stands against a beast.
    /// </summary>
    public partial class Person
    {
        float hitAt, actUntil, nextStrike, nextLine, nextRoute, shotAt, lostSince, nextPick;
        bool landed, clear;
        Vector3 routeTo;
        /// <summary>For the bar over the head.</summary>
        public float HitAt { get; private set; } = -99f;
        public static event System.Action<Person, float> Hit;
        public bool Fighting => Now == State.Fight;

        /// <summary>Begins to fight for the chore that is set. False when there is nobody to fight.</summary>
        bool EnterFight()
        {
            if (chore == null || !Foe(out _, out _)) return false;
            Free();
            Wish++;
            way = null;
            swing = null;
            rise = 0f;
            turning = null;
            onChore = true;
            goalSleep = false;
            goalClip = "";
            hands = Armed ? "" : Tool != "" ? Tool : "Axe";
            holding = Armed;
            Now = State.Fight;
            until = float.MaxValue;
            actUntil = 0f;
            landed = true;
            lostSince = Time.time;
            nextStrike = Time.time + 0.2f + 0.4f * (float)luck.NextDouble();
            return true;
        }
        bool Armed => Job == Job.Guard || Hostile || Job == Job.King;

        void LeaveFight()
        {
            onChore = false;
            hands = "";
            EndChore();
            Rest(0.3f);
        }

        /// <summary>Where the enemy is, and how thick. False when it is over.</summary>
        bool Foe(out Vector3 at, out float thick)
        {
            at = default;
            thick = 0.3f;
            if (chore == null) return false;
            if (chore.Do == Task.Defend)
            {
                Creature c = chore.Prey;
                if (c == null || c.Dead) return false;
                at = c.Ground;
                thick = Mathf.Max(c.HitRadius, 0.4f);
                return true;
            }
            if (chore.Suspect != null)
            {
                Person p = chore.Suspect;
                if (chore.Do == Task.Arrest ? Life.Law.Suspect != p : p.Gone || p.Now == State.Down)
                {
                    if (chore.Do == Task.Arrest) return false;
                    p = chore.Suspect = Life.FoeOf(this, 30f);
                    if (p == null) return false;
                }
                // Robbers came for goods. They turn on whoever fights them, and do not run after those who flee.
                if (Hostile && Time.time > nextPick)
                {
                    nextPick = Time.time + 0.8f;
                    Person nearer = Life.FoeOf(this, 7f);
                    if (nearer != null && nearer.Fights) p = chore.Suspect = nearer;
                    else if (p.Now == State.Flee || !p.Fights && (p.Place - Place).sqrMagnitude > 9f) return false;
                }
                at = p.Place;
                return true;
            }
            if (Life.Body == null || Life.Body.Vitals.Dead || Life.Law != null && Life.Law.Jailing || Hostile && WickController.Flying) return false;
            if (!Hostile && (Life.Law == null || !Life.Law.Wanted || chore.Do == Task.Brawl && !Life.Law.Resisting)) return false;
            at = Life.Wick;
            return true;
        }

        void Battle(float dt)
        {
            if (!Foe(out Vector3 foe, out float thick)) { Victory(); return; }
            if (!Armed && Health < MostHealth * 0.3f) { Vector3 from = foe; LeaveFight(); Flee(from, "I am hurt!"); return; }
            Vector3 to = foe - Place;
            float high = to.y;
            to.y = 0f;
            float far = to.magnitude;
            bool wick = chore.Suspect == null && chore.Prey == null, talk = chore.Do == Task.Arrest && (chore.Suspect != null || !Life.Law.Resisting);
            float reach = 1.55f + thick;

            // In the middle of a blow.
            if (Time.time < actUntil)
            {
                Turn(to, dt, landed ? 3f : 9f);
                if (!landed && talk) { landed = true; actUntil = Time.time + 0.15f; return; } // Wick has stopped: so do they
                if (!landed)
                {
                    if (far > reach * 0.8f) Tread(to / Mathf.Max(far, 0.01f), 1.7f, dt); // steps into it
                    if (Time.time >= hitAt) { landed = true; Land(foe, far, high, reach); }
                }
                return;
            }
            if (far > 130f || (Life.Town.Outside(new Unity.Mathematics.float2(foe.x, foe.z)) > 26f && far > 9f)) { if (Time.time > lostSince + 6f) { LeaveFight(); return; } }
            else lostSince = Time.time;

            // Not everybody strikes at the same moment: the others press in from the sides and wait for their turn.
            bool may = Time.time >= nextStrike && Time.time >= Life.NextStrike;
            float want = talk ? 1.9f : may || far < 2.6f ? reach * 0.85f : 2.5f;
            if (far <= want + 0.15f && Mathf.Abs(high) < 2f)
            {
                Turn(to, dt, 10f);
                if (talk)
                {
                    if (chore.Suspect != null) { Person thief = chore.Suspect; LeaveFight(); thief.Caught(this); Life.Law.Suspect = null; return; }
                    Life.Law.Ask(this);
                    Play("2H_Melee_Idle", 1f, false);
                }
                else if (may) Strike(false);
                else Play("Blocking", 1f, false);
                return;
            }
            // On a roof, in the air or over a gap: with the crossbow.
            if (!talk && Armed && Mathf.Abs(high) > 2.2f && far < 22f && Time.time > shotAt) { Turn(to, dt, 30f); Strike(true); return; }
            if (Mathf.Abs(high) > 2.2f && far < 3f) { Turn(to, dt, 8f); Play("Blocking", 1f, false); return; }

            // Straight at them when nothing is in between, round the houses when there is.
            if (Time.time >= nextLine) { nextLine = Time.time + 0.22f; clear = far < 22f && Free(Place, foe); }
            float pace = far > want + 1.1f ? 5f : far > want + 0.4f ? 3.6f : 2.3f;
            if (Hostile) pace *= 0.86f;
            if (clear) { way = null; Tread(to / Mathf.Max(far, 0.01f), Mathf.Min(pace, (far - want + 0.2f) / Mathf.Max(dt, 0.001f)), dt); return; }
            if (way == null || (routeTo - foe).sqrMagnitude > 9f)
            {
                if (Time.time >= nextRoute) { nextRoute = Time.time + 0.7f; routeTo = foe; Wish++; asked = Time.time; Life.Ways.Ask(this, foe); }
                if (way == null) { Turn(to, dt, 6f); Play(far > 4f ? "Running_A" : "Blocking", 1f, false); if (far > 4f) Tread(to / far, 2f, dt); return; }
            }
            if (step >= way.Count) { way = null; return; }
            Vector3 next = way[step] - Place;
            next.y = 0f;
            if (next.magnitude < 0.45f) { step++; return; }
            Tread(next.normalized, pace, dt);
        }

        bool Free(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            d.y = 0f;
            float far = d.magnitude;
            for (float t = 0.6f; t < far - 0.5f; t += 0.6f) if (!Life.Ways.Open(a + d * (t / far))) return false;
            return true;
        }

        /// <summary>One step. Slides along what is in the way, and keeps a little room to the others.</summary>
        void Tread(Vector3 way1, float pace, float dt)
        {
            if (pace <= 0.05f) { Play("Blocking", 1f, false); return; }
            Vector3 apart = Vector3.zero;
            foreach (Person p in Life.Close2)
            {
                if (p == this || p.Now == State.Down) continue;
                Vector3 d = Place - p.Place;
                d.y = 0f;
                float near = d.magnitude;
                if (near < 1.15f && near > 0.01f) apart += d / near * (1.15f - near);
            }
            Vector3 go = (way1 + apart * 1.3f).normalized, side = new Vector3(-way1.z, 0f, way1.x) * ((Index & 1) == 0 ? 1f : -1f);
            for (int i = 0; i < 3; i++) // no list: this runs every frame for everybody who fights
            {
                Vector3 d = i == 0 ? go : (go + side * (i == 1 ? 1.2f : -1.2f)).normalized;
                Vector3 next = Place + d * pace * dt;
                if (!Life.CanStand(next + d * 0.2f, Place)) continue;
                next.y = Mathf.MoveTowards(Place.y, Life.FloorAt(next), dt * 2.5f);
                Place = next;
                break;
            }
            Turn(way1, dt, 10f);
            bool run = pace > 2.6f;
            Play(run ? "Running_A" : "Walking_A", Mathf.Clamp(pace / ((run ? 2.6f : 0.90f) * Size * PeopleForge.Scale), 0.7f, 2.2f), false);
        }

        void Strike(bool shot)
        {
            landed = false;
            if (shot)
            {
                hands = "2H_Crossbow";
                hitAt = Time.time + 0.45f;
                actUntil = Time.time + 1.1f;
                shotAt = Time.time + 3f + (float)luck.NextDouble();
                Play("Ranged_2H_Shoot", 1f, true);
                return;
            }
            if (Armed) hands = "";
            const float Speed = 1.3f;
            hitAt = Time.time + 17.5f / 30f / Speed;
            actUntil = Time.time + 0.86f;
            nextStrike = Time.time + 1.25f + 0.8f * (float)luck.NextDouble();
            Life.NextStrike = Time.time + 0.38f;
            Play("1H_Melee_Attack_Chop", Speed, true);
        }

        float Power => Job switch { Job.Guard => 11f, Job.Chief => 12f, Job.King => 12f, Job.Bandit => 8f, _ => 6f };

        void Land(Vector3 foe, float far, float high, float reach)
        {
            bool shot = clip == "Ranged_2H_Shoot";
            if (shot)
            {
                Life.Work?.Shoot(Place + Vector3.up * 0.95f, foe + Vector3.up * 0.8f);
                if (luck.NextDouble() < 0.3) return; // not every shot hits
            }
            else if (far > reach + 0.75f || Mathf.Abs(high) > 2.1f) return; // stepped back in time
            if (chore.Prey != null) { chore.Prey.Hurt(Power * 0.32f, null); if (!shot) Creatures.Around?.Dust(chore.Prey.Centre, new Color(1f, 0.85f, 0.6f), 0.4f); }
            else if (chore.Suspect != null) chore.Suspect.Harm(Power, Place);
            else
            {
                Life.Body.Vitals.Harm(Power, Place + Vector3.up, Job == Job.Guard ? "the guards" : Hostile ? "a bandit" : "angry people");
                // Guards want Wick in jail, not dead.
                if (!Hostile && Life.Law != null && Life.Body.Vitals.Health <= 24f) Life.Law.Jail();
            }
        }

        void Victory()
        {
            Task what = chore?.Do ?? Task.Haul;
            bool beast = what == Task.Defend && chore.Prey != null && chore.Prey.Dead;
            LeaveFight();
            if (beast) { Life.Calm(); Earn(8); Life.Say(this, "It is over. You are safe!", 3.2f); }
        }

        /// <summary>Hit, by whomever. Shows it, and pushes them back a little. Nobody who fights is stopped by it.</summary>
        void Feel(float amount, Vector3 from)
        {
            HitAt = Time.time;
            form.w = Clock + 0.08f;
            dirty = true;
            Hit?.Invoke(this, amount);
            Creatures.Around?.Dust(Place + Vector3.up, new Color(1f, 0.62f, 0.5f), 0.3f);
            Vector3 back = Place - from;
            back.y = 0f;
            back = back.normalized * 0.22f;
            if (Now != State.Sleep && Now != State.Down && Life.CanStand(Place + back, Place)) Place += back;
        }
    }
}
