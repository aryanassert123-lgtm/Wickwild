using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// What all creatures share: walking over blocks, wandering about, noticing Wick. They read the blocks directly
    /// and have no colliders, so they never push Wick or get in the way of building.
    /// </summary>
    public abstract class Creature : MonoBehaviour
    {
        const float Pull = 18f;

        protected Creatures herd;
        protected BlockWorld world;
        protected WickController wick;
        protected Transform[] bones;
        protected float clock, yaw, rise, pace, scared, leftGround;
        protected bool grounded, blocked;
        Vector3 wander;
        float nextWander, nextSound, size, born;

        /// <summary>Middle of the body and how close a click must come.</summary>
        public virtual Vector3 Centre => transform.position + Vector3.up * Tall * 0.5f;
        public abstract float HitRadius { get; }
        protected abstract float Tall { get; }
        protected virtual float Wide => 0.3f;

        public void Begin(Creatures owner, BlockWorld blockWorld, WickController hero, Transform[] joints)
        {
            herd = owner;
            world = blockWorld;
            wick = hero;
            bones = joints;
            yaw = Random.value * 360f;
            clock = Random.value * 10f;
            nextSound = Time.time + Random.Range(3f, 12f);
            born = Time.time;
            size = Random.Range(0.88f, 1.12f);
            transform.localScale = Vector3.zero;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f || !world.ReadyAt(transform.position)) return; // the ground is not there yet
            clock += dt;
            scared = Mathf.Max(0f, scared - dt);
            transform.localScale = Vector3.one * size * Mathf.SmoothStep(0f, 1f, (Time.time - born) * 2f);
            Live(dt);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        protected abstract void Live(float dt);

        /// <summary>The player clicked on it. Returns false when it is gone.</summary>
        public virtual bool Struck()
        {
            scared = 4f;
            Voice(1f);
            return true;
        }

        // ---------------------------------------------------------------- noticing Wick

        protected Vector3 ToWick => wick.transform.position - transform.position;
        protected float WickAway => ToWick.magnitude;
        protected bool WickRuns => wick.Velocity.magnitude > wick.WalkSpeed * 1.2f;

        protected static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        protected abstract AudioClip Sound { get; }

        protected void Voice(float level)
        {
            float near = Mathf.InverseLerp(20f, 3f, WickAway);
            if (near > 0f) herd.Feel.PlaySound(Sound, 0.45f * level * near);
        }

        protected void Chat(float every)
        {
            if (Time.time < nextSound) return;
            nextSound = Time.time + every * Random.Range(0.6f, 1.5f);
            Voice(0.6f);
        }

        // ---------------------------------------------------------------- moving over blocks

        /// <summary>Where one can stand in this column, at most one block up and two down; -1 when there is no way.</summary>
        protected int GroundAt(Vector3 p, int down = 2)
        {
            Vector3Int c = world.CellAt(p + Vector3.up * 0.1f);
            int tall = Mathf.Max(1, Mathf.CeilToInt(Tall));
            for (int y = c.y + 1; y >= c.y - down; y--)
            {
                var below = new Vector3Int(c.x, y - 1, c.z);
                if (!world.SolidAt(below)) continue;
                for (int i = 0; i < tall; i++) if (world.SolidAt(new Vector3Int(c.x, y + i, c.z))) return -1;
                return world.BlockIn(below + Vector3Int.up) == Block.Water ? -1 : y;
            }
            return -1;
        }

        protected virtual bool Likes(Vector3 place) => true;

        /// <summary>One step of walking. Climbs single blocks with a hop and stays away from edges and water.</summary>
        protected void Walk(Vector3 wish, float dt, float turnSpeed = 6f)
        {
            Vector3 p = transform.position;
            blocked = false;
            float speed = wish.magnitude;
            pace = Mathf.Lerp(pace, speed, 1f - Mathf.Exp(-8f * dt));
            if (speed > 0.05f)
            {
                Vector3 way = wish / speed;
                Face(way, dt, turnSpeed);
                Vector3 ahead = p + way * (Wide + speed * dt);
                int ground = GroundAt(ahead);
                if (ground < 0 || !Likes(ahead)) blocked = true;
                else
                {
                    if (ground > p.y + 0.1f && grounded)
                    {
                        rise = 6.7f; // just over one block
                        grounded = false;
                    }
                    if (ground <= p.y + 0.1f) p += way * speed * dt;
                }
            }
            Fall(ref p, dt);
            transform.position = p;
        }

        protected void Fall(ref Vector3 p, float dt)
        {
            int floor = GroundAt(p, 6);
            rise -= Pull * dt;
            p.y += rise * dt;
            bool was = grounded;
            grounded = floor >= 0 && p.y <= floor && rise <= 0f;
            if (!grounded) return;
            p.y = floor;
            rise = 0f;
            if (!was) leftGround = Time.time;
        }

        protected void Face(Vector3 way, float dt, float speed)
        {
            way.y = 0f;
            if (way.sqrMagnitude < 0.0001f) return;
            yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-speed * dt));
        }

        /// <summary>Strolls about with pauses. Turns round where it cannot go on.</summary>
        protected Vector3 Wander(float speed, float rest = 0.45f)
        {
            if (Time.time >= nextWander || (blocked && wander != Vector3.zero))
            {
                nextWander = Time.time + Random.Range(1.5f, 4.5f);
                float angle = blocked ? yaw + Random.Range(120f, 240f) : Random.value * 360f;
                wander = !blocked && Random.value < rest ? Vector3.zero : Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            }
            return wander * speed;
        }

        /// <summary>Away from Wick, or past an obstacle when that way is closed.</summary>
        protected Vector3 Flee(float speed)
        {
            Vector3 away = -Flat(ToWick).normalized;
            if (blocked) nextWander = Time.time + 0.6f;
            if (Time.time < nextWander && blocked) wander = Quaternion.Euler(0f, Random.Range(60f, 120f) * (Random.value < 0.5f ? 1f : -1f), 0f) * away;
            return (Time.time < nextWander && wander != Vector3.zero ? wander : away) * speed;
        }
    }
}
