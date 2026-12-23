using UnityEngine;

namespace Wickwild
{
    /// <summary>A bouncing ball of fluff. Comes to look when Wick stands still, and hops off when someone runs at it.</summary>
    public class Puffling : Creature
    {
        public override float HitRadius => 0.55f;
        protected override float Tall => 0.8f;
        protected override AudioClip Sound => herd.Feel.Sounds.Squeak;
        float calm, nextHop;
        Vector3 way;

        public static CreatureModel Model(Color fluff, Color belly, Color ear)
        {
            var m = new CreatureModel();
            var dark = new Color(0.16f, 0.11f, 0.27f);
            int body = m.Bone("Body", -1, 0f, 0.08f, 0f);
            m.Ball(body, new Vector3(0f, 0.42f, 0f), new Vector3(0.74f, 0.68f, 0.72f), fluff);
            m.Ball(body, new Vector3(0f, 0.33f, 0.12f), new Vector3(0.54f, 0.46f, 0.54f), belly);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ball(body, new Vector3(0.16f * s, 0.5f, 0.31f), new Vector3(0.11f, 0.15f, 0.08f), dark);
                m.Ball(body, new Vector3(0.14f * s, 0.54f, 0.345f), new Vector3(0.045f, 0.05f, 0.03f), Color.white);
                m.Ball(body, new Vector3(0.25f * s, 0.41f, 0.29f), new Vector3(0.1f, 0.06f, 0.05f), new Color(1f, 0.62f, 0.62f));
                m.Ball(body, new Vector3(0.17f * s, 0.1f, 0.08f), new Vector3(0.2f, 0.13f, 0.28f), ear);
            }
            m.Ball(body, new Vector3(0f, 0.44f, 0.365f), new Vector3(0.07f, 0.05f, 0.05f), dark);
            m.Ball(body, new Vector3(0f, 0.38f, -0.36f), new Vector3(0.24f, 0.24f, 0.24f), belly);
            for (int s = -1; s <= 1; s += 2)
            {
                int e = m.Bone(s < 0 ? "Ear L" : "Ear R", body, 0.17f * s, 0.7f, 0f);
                m.Ball(e, new Vector3(0.2f * s, 0.9f, -0.02f), new Vector3(0.17f, 0.5f, 0.09f), ear, false, new Vector3(0f, 0f, -16f * s));
                m.Ball(e, new Vector3(0.2f * s, 0.9f, 0.015f), new Vector3(0.09f, 0.34f, 0.07f), fluff, false, new Vector3(0f, 0f, -16f * s));
            }
            return m;
        }

        protected override void Live(float dt)
        {
            float away = WickAway;
            bool afraid = scared > 0f || away < 5.5f && WickRuns;
            if (afraid && scared <= 0f) scared = 1.5f;
            calm = wick.Velocity.magnitude < 0.5f ? calm + dt : 0f;
            bool curious = !afraid && calm > 1.5f && away < 13f;

            if (grounded && Time.time >= nextHop)
            {
                way = afraid ? Flee(5.2f) : curious ? (away > 2.6f ? Flat(ToWick).normalized * 2.6f : Vector3.zero) : Wander(2f);
                nextHop = Time.time + (afraid ? 0.02f : Random.Range(0.12f, 0.4f));
                if (way != Vector3.zero) { rise = afraid ? 5f : 3.9f; grounded = false; }
                else if (curious && Random.value < 0.12f) { rise = 3.2f; grounded = false; } // a little jump for joy
            }
            if (curious && away <= 3.2f) Face(ToWick, dt, 7f);
            Walk(grounded ? Vector3.zero : way, dt, 9f);
            Chat(curious ? 4f : 11f);

            float land = Mathf.Exp(-(Time.time - leftGround) * 11f) * (grounded ? 1f : 0f);
            float tall = 1f + Mathf.Clamp(rise * 0.045f, -0.12f, 0.2f) * (grounded ? 0f : 1f) - 0.28f * land + 0.025f * Mathf.Sin(clock * 3.2f);
            bones[0].localScale = new Vector3(1f / Mathf.Sqrt(tall), tall, 1f / Mathf.Sqrt(tall));
            float flop = Mathf.Clamp(-rise * 9f, -38f, 55f) * (grounded ? 0f : 1f) + 8f * Mathf.Sin(clock * 2.1f);
            bones[1].localRotation = Quaternion.Euler(-flop * 0.5f, 0f, -flop * 0.5f);
            bones[2].localRotation = Quaternion.Euler(-flop * 0.5f, 0f, flop * 0.5f);
        }
    }

    /// <summary>A walking hill with a garden on its back. In no hurry. Pulls everything in when it is bothered.</summary>
    public class Mossback : Creature
    {
        public override float HitRadius => 1.2f;
        protected override float Tall => 1.9f;
        protected override float Wide => 1.05f;
        protected override AudioClip Sound => herd.Feel.Sounds.Low;
        float hide, step;

        public static CreatureModel Model(Color moss, Color leaf)
        {
            var m = new CreatureModel();
            Color skin = new Color(0.66f, 0.62f, 0.80f), pale = new Color(0.86f, 0.80f, 0.88f), shell = new Color(0.45f, 0.38f, 0.62f), dark = new Color(0.16f, 0.11f, 0.27f);
            int body = m.Bone("Body", -1, 0f, 0.55f, 0f);
            m.Ball(body, new Vector3(0f, 0.68f, 0f), new Vector3(1.6f, 0.62f, 2f), pale);
            m.Ball(body, new Vector3(0f, 0.92f, -0.05f), new Vector3(1.9f, 1.15f, 2.2f), shell);
            m.Ball(body, new Vector3(0f, 1.16f, -0.08f), new Vector3(1.72f, 0.86f, 1.96f), moss);
            m.Ball(body, new Vector3(-0.42f, 1.5f, 0.42f), new Vector3(0.36f, 0.26f, 0.36f), skin);
            m.Ball(body, new Vector3(0.52f, 1.42f, 0.25f), new Vector3(0.26f, 0.2f, 0.26f), skin);
            int tree = m.Bone("Tree", body, 0.1f, 1.5f, -0.3f);
            m.Box(tree, new Vector3(0.1f, 1.78f, -0.3f), new Vector3(0.15f, 0.7f, 0.15f), 1f, new Color(0.42f, 0.27f, 0.45f));
            m.Ball(tree, new Vector3(0.1f, 2.2f, -0.3f), new Vector3(0.86f, 0.62f, 0.86f), leaf);
            m.Ball(tree, new Vector3(0.2f, 2.5f, -0.22f), new Vector3(0.52f, 0.44f, 0.52f), leaf);
            int head = m.Bone("Head", body, 0f, 0.8f, 0.85f);
            m.Box(head, new Vector3(0f, 0.8f, 1.02f), new Vector3(0.4f, 0.4f, 0.6f), 1f, skin);
            m.Ball(head, new Vector3(0f, 0.92f, 1.36f), new Vector3(0.62f, 0.56f, 0.62f), skin);
            m.Ball(head, new Vector3(0f, 0.82f, 1.58f), new Vector3(0.44f, 0.32f, 0.36f), pale);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ball(head, new Vector3(0.24f * s, 1.0f, 1.56f), new Vector3(0.1f, 0.12f, 0.08f), dark);
                m.Ball(head, new Vector3(0.24f * s, 1.07f, 1.55f), new Vector3(0.16f, 0.08f, 0.13f), skin); // sleepy lids
                m.Ball(head, new Vector3(0.09f * s, 0.88f, 1.755f), new Vector3(0.045f, 0.045f, 0.03f), dark);
            }
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -0.58f : 0.58f, z = i < 2 ? 0.62f : -0.68f;
                int leg = m.Bone("Leg " + i, body, x, 0.62f, z);
                m.Box(leg, new Vector3(x, 0.32f, z), new Vector3(0.44f, 0.64f, 0.46f), 0.7f, skin);
                m.Ball(leg, new Vector3(x, 0.1f, z + 0.16f), new Vector3(0.36f, 0.18f, 0.24f), pale);
            }
            int tail = m.Bone("Tail", body, 0f, 0.62f, -0.95f);
            m.Ball(tail, new Vector3(0f, 0.56f, -1.18f), new Vector3(0.24f, 0.2f, 0.6f), skin, false, new Vector3(-12f, 0f, 0f));
            return m;
        }

        protected override void Live(float dt)
        {
            bool hiding = scared > 0f;
            hide = Mathf.MoveTowards(hide, hiding ? 1f : 0f, dt * (hiding ? 6f : 0.9f));
            float away = WickAway;
            Vector3 wish = hide > 0.05f || away < 3.2f ? Vector3.zero : Wander(0.85f, 0.35f);
            Walk(wish, dt, 1.4f);
            step += pace * dt * 3.4f;
            if (!hiding) Chat(14f);

            bones[0].localPosition = new Vector3(0f, 0.55f - 0.42f * hide + 0.025f * Mathf.Sin(step * 2f) * pace, 0f);
            bones[0].localRotation = Quaternion.Euler(0f, 0f, 2.2f * Mathf.Sin(step) * pace);
            bones[1].localRotation = Quaternion.Euler(3f * Mathf.Sin(clock * 1.3f), 0f, 3f * Mathf.Sin(clock * 0.9f) - 5f * Mathf.Sin(step) * pace);
            float look = away < 7f && !hiding ? Mathf.Clamp(Mathf.DeltaAngle(yaw, Mathf.Atan2(ToWick.x, ToWick.z) * Mathf.Rad2Deg), -55f, 55f) : 14f * Mathf.Sin(clock * 0.4f);
            bones[2].localRotation = Quaternion.Slerp(bones[2].localRotation, Quaternion.Euler(4f * Mathf.Sin(clock * 0.8f), look, 0f), 1f - Mathf.Exp(-3f * dt));
            bones[2].localPosition = new Vector3(0f, 0.25f, Mathf.Lerp(0.85f, 0.05f, hide));
            for (int i = 0; i < 4; i++)
            {
                Transform leg = bones[3 + i];
                leg.localRotation = Quaternion.Euler(24f * Mathf.Sin(step + (i == 0 || i == 3 ? 0f : Mathf.PI)) * Mathf.Clamp01(pace * 1.5f), 0f, 0f);
                leg.localScale = Vector3.one * Mathf.Lerp(1f, 0.25f, hide);
            }
            bones[7].localRotation = Quaternion.Euler(0f, 18f * Mathf.Sin(clock * 1.7f), 0f);
        }
    }

    /// <summary>A moth that shines by itself and cannot leave the lantern alone.</summary>
    public class Glimmoth : Creature
    {
        public override Vector3 Centre => transform.position;
        public override float HitRadius => 0.6f;
        protected override float Tall => 0.6f;
        protected override AudioClip Sound => herd.Feel.Sounds.Flutter;
        Vector3 speed, goal;
        float nextGoal, side = 1f;

        public static CreatureModel Model(Color wing)
        {
            var m = new CreatureModel();
            Color fur = new Color(0.44f, 0.36f, 0.68f), pale = new Color(0.86f, 0.80f, 0.96f), dark = new Color(0.16f, 0.11f, 0.27f);
            int body = m.Bone("Body", -1, 0f, 0f, 0f);
            m.Ball(body, new Vector3(0f, 0f, 0.02f), new Vector3(0.24f, 0.22f, 0.3f), pale);
            m.Ball(body, new Vector3(0f, -0.04f, -0.22f), new Vector3(0.17f, 0.17f, 0.38f), fur, false, new Vector3(-14f, 0f, 0f));
            m.Ball(body, new Vector3(0f, 0.06f, 0.2f), new Vector3(0.2f, 0.19f, 0.18f), fur);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ball(body, new Vector3(0.075f * s, 0.08f, 0.26f), new Vector3(0.075f, 0.09f, 0.06f), dark);
                m.Box(body, new Vector3(0.09f * s, 0.24f, 0.27f), new Vector3(0.025f, 0.24f, 0.025f), 1f, fur, false, new Vector3(28f, 0f, -24f * s));
                m.Ball(body, new Vector3(0.145f * s, 0.35f, 0.33f), new Vector3(0.07f, 0.07f, 0.07f), wing, true);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                int w = m.Bone(s < 0 ? "Wing L" : "Wing R", body, 0.08f * s, 0.05f, 0f);
                m.Ball(w, new Vector3(0.42f * s, 0.06f, 0.12f), new Vector3(0.66f, 0.035f, 0.46f), wing, true, new Vector3(0f, -18f * s, 0f));
                m.Ball(w, new Vector3(0.33f * s, 0.05f, -0.24f), new Vector3(0.46f, 0.035f, 0.38f), wing, true, new Vector3(0f, 28f * s, 0f));
                m.Ball(w, new Vector3(0.48f * s, 0.075f, 0.13f), new Vector3(0.2f, 0.035f, 0.17f), pale, false);
            }
            return m;
        }

        protected override void Live(float dt)
        {
            Vector3 p = transform.position, lamp = wick.LampPosition;
            float away = Vector3.Distance(p, lamp);
            bool drawn = away < 15f && scared <= 0f && !wick.IsDoused;
            if (drawn)
            {
                // Round and round the light, each at its own distance.
                float angle = Mathf.Atan2(p.x - lamp.x, p.z - lamp.z) + 0.9f * side;
                float ring = 1.7f + 0.5f * Mathf.Sin(clock * 0.7f);
                goal = lamp + new Vector3(Mathf.Sin(angle) * ring, 0.75f + 0.55f * Mathf.Sin(clock * 1.1f), Mathf.Cos(angle) * ring);
            }
            else if (Time.time >= nextGoal || (goal - p).sqrMagnitude < 0.5f)
            {
                nextGoal = Time.time + Random.Range(2f, 5f);
                side = Random.value < 0.5f ? -1f : 1f;
                Vector2 around = Random.insideUnitCircle * 6f;
                goal = p + new Vector3(around.x, 0f, around.y) - (scared > 0f ? Flat(ToWick).normalized * 8f : Vector3.zero);
                int floor = GroundAt(goal, 9);
                goal.y = (floor >= 0 ? floor : p.y) + Random.Range(1.4f, 3.4f);
            }
            Vector3 wanted = Vector3.ClampMagnitude((goal - p) * 1.6f, scared > 0f ? 5.5f : drawn ? 3.6f : 1.8f);
            speed = Vector3.Lerp(speed, wanted, 1f - Mathf.Exp(-2.6f * dt));
            Vector3 next = p + speed * dt + Vector3.up * Mathf.Sin(clock * 9f) * 0.25f * dt;
            if (world.SolidAt(world.CellAt(next)))
            {
                speed = Vector3.up * 1.6f; // over it
                next = p + (world.SolidAt(world.CellAt(p + Vector3.up * 0.4f)) ? Vector3.zero : speed * dt);
                nextGoal = 0f;
                side = -side;
            }
            transform.position = next;
            Face(speed, dt, 5f);
            Chat(9f);

            float flap = Mathf.Sin(clock * (scared > 0f ? 38f : 24f)) * 48f + 14f;
            bones[0].localRotation = Quaternion.Euler(Mathf.Clamp(-speed.y * 14f, -30f, 30f) + 6f, 0f, 0f);
            bones[1].localRotation = Quaternion.Euler(0f, 0f, -flap);
            bones[2].localRotation = Quaternion.Euler(0f, 0f, flap);
        }
    }

    /// <summary>A shy runner with antlers of crystal.</summary>
    public class Frosthorn : Creature
    {
        public override float HitRadius => 0.95f;
        protected override float Tall => 1.9f;
        protected override float Wide => 0.6f;
        protected override AudioClip Sound => herd.Feel.Sounds.Call;
        float step, graze, alert;

        public static CreatureModel Model()
        {
            var m = new CreatureModel();
            Color coat = new Color(0.60f, 0.70f, 0.90f), white = new Color(0.95f, 0.97f, 1f), dark = new Color(0.22f, 0.20f, 0.40f), ice = new Color(0.45f, 0.92f, 1f);
            int body = m.Bone("Body", -1, 0f, 1f, 0f);
            m.Ball(body, new Vector3(0f, 1.05f, 0f), new Vector3(0.58f, 0.6f, 1.24f), coat);
            m.Ball(body, new Vector3(0f, 0.95f, 0.3f), new Vector3(0.5f, 0.58f, 0.62f), white);
            m.Ball(body, new Vector3(0f, 1.18f, -0.6f), new Vector3(0.18f, 0.3f, 0.2f), white, false, new Vector3(30f, 0f, 0f));
            int neck = m.Bone("Neck", body, 0f, 1.15f, 0.45f);
            m.Box(neck, new Vector3(0f, 1.42f, 0.58f), new Vector3(0.25f, 0.72f, 0.28f), 1f, coat, false, new Vector3(20f, 0f, 0f));
            m.Ball(neck, new Vector3(0f, 1.24f, 0.64f), new Vector3(0.36f, 0.5f, 0.32f), white);
            int head = m.Bone("Head", neck, 0f, 1.7f, 0.68f);
            m.Ball(head, new Vector3(0f, 1.76f, 0.76f), new Vector3(0.32f, 0.32f, 0.4f), coat);
            m.Box(head, new Vector3(0f, 1.68f, 0.98f), new Vector3(0.18f, 0.17f, 0.32f), 1f, white);
            m.Ball(head, new Vector3(0f, 1.71f, 1.13f), new Vector3(0.09f, 0.07f, 0.06f), dark);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ball(head, new Vector3(0.14f * s, 1.8f, 0.86f), new Vector3(0.07f, 0.1f, 0.08f), dark);
                m.Ball(head, new Vector3(0.25f * s, 1.86f, 0.66f), new Vector3(0.24f, 0.09f, 0.12f), coat, false, new Vector3(0f, 20f * s, 14f * s));
                m.Box(head, new Vector3(0.16f * s, 2.1f, 0.68f), new Vector3(0.07f, 0.5f, 0.07f), 0.3f, ice, true, new Vector3(-10f, 0f, -26f * s));
                m.Box(head, new Vector3(0.34f * s, 2.38f, 0.66f), new Vector3(0.06f, 0.34f, 0.06f), 0.3f, ice, true, new Vector3(8f, 0f, -8f * s));
                m.Box(head, new Vector3(0.2f * s, 2.34f, 0.78f), new Vector3(0.05f, 0.26f, 0.05f), 0.3f, ice, true, new Vector3(34f, 0f, 14f * s));
            }
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -0.18f : 0.18f, z = i < 2 ? 0.4f : -0.42f;
                int leg = m.Bone("Leg " + i, body, x, 0.95f, z);
                m.Box(leg, new Vector3(x, 0.72f, z), new Vector3(0.18f, 0.6f, 0.22f), 1f, coat);
                int shin = m.Bone("Shin " + i, leg, x, 0.5f, z);
                m.Box(shin, new Vector3(x, 0.3f, z), new Vector3(0.12f, 0.52f, 0.13f), 1f, white);
                m.Ball(shin, new Vector3(x, 0.06f, z + 0.02f), new Vector3(0.15f, 0.13f, 0.18f), dark);
            }
            return m;
        }

        protected override void Live(float dt)
        {
            float away = WickAway;
            if (away < (WickRuns ? 10f : 5f) && scared <= 0f) { scared = 2.2f; Voice(0.8f); }
            bool flee = scared > 0f;
            Vector3 wish = flee ? Flee(6.6f) : Wander(1.4f, 0.4f);
            Walk(wish, dt, flee ? 7f : 2.5f);
            if (!flee) Chat(16f);
            step += pace * dt * (pace > 3f ? 2.1f : 3.6f);

            alert = Mathf.MoveTowards(alert, away < 15f || flee ? 1f : 0f, dt * 2f);
            graze = Mathf.Lerp(graze, pace < 0.2f && alert < 0.5f && Mathf.Sin(clock * 0.35f) > -0.2f ? 1f : 0f, 1f - Mathf.Exp(-2f * dt));
            float run = Mathf.Clamp01(pace / 6f), swing = Mathf.Lerp(24f, 46f, run) * Mathf.Clamp01(pace);
            bones[0].localPosition = new Vector3(0f, 1f + 0.12f * run * Mathf.Abs(Mathf.Sin(step)), 0f);
            bones[0].localRotation = Quaternion.Euler(6f * run * Mathf.Sin(step * 2f), 0f, 0f);
            bones[1].localRotation = Quaternion.Euler(105f * graze + 14f * run - 4f * alert, 0f, 0f);
            float look = alert * Mathf.Clamp(Mathf.DeltaAngle(yaw, Mathf.Atan2(ToWick.x, ToWick.z) * Mathf.Rad2Deg), -70f, 70f) * (1f - run);
            bones[2].localRotation = Quaternion.Slerp(bones[2].localRotation, Quaternion.Euler(-45f * graze + 3f * Mathf.Sin(clock * 5f) * graze, look, 0f), 1f - Mathf.Exp(-6f * dt));
            for (int i = 0; i < 4; i++)
            {
                // Walking: opposite legs together. Running: front and back pairs.
                float phase = step + (run > 0.5f ? (i < 2 ? 0f : 2.2f) + (i % 2) * 0.4f : i == 0 || i == 3 ? 0f : Mathf.PI);
                bones[3 + i * 2].localRotation = Quaternion.Euler(-swing * Mathf.Sin(phase), 0f, 0f);
                bones[4 + i * 2].localRotation = Quaternion.Euler(Mathf.Max(0f, Mathf.Cos(phase)) * swing * 1.1f, 0f, 0f);
            }
        }
    }

    /// <summary>Glides over the sand on two soft wings and leaps out of pure joy.</summary>
    public class Sandray : Creature
    {
        public override Vector3 Centre => transform.position + Vector3.up * 0.6f;
        public override float HitRadius => 0.95f;
        protected override float Tall => 1.2f;
        protected override float Wide => 0.8f;
        protected override AudioClip Sound => herd.Feel.Sounds.Sail;
        float nextLeap = -1f, roll, bank, lastYaw;

        public static CreatureModel Model()
        {
            var m = new CreatureModel();
            Color back = new Color(0.90f, 0.50f, 0.42f), belly = new Color(1f, 0.88f, 0.74f), mark = new Color(1f, 0.76f, 0.40f), dark = new Color(0.16f, 0.11f, 0.27f);
            int body = m.Bone("Body", -1, 0f, 0.55f, 0f);
            m.Ball(body, new Vector3(0f, 0.57f, 0f), new Vector3(0.8f, 0.3f, 1.3f), back);
            m.Ball(body, new Vector3(0f, 0.52f, 0.04f), new Vector3(0.74f, 0.26f, 1.2f), belly);
            for (int i = 0; i < 3; i++) m.Ball(body, new Vector3(0f, 0.71f - i * 0.012f, 0.24f - i * 0.28f), new Vector3(0.2f - i * 0.04f, 0.06f, 0.16f), mark);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ball(body, new Vector3(0.24f * s, 0.66f, 0.46f), new Vector3(0.13f, 0.14f, 0.14f), back);
                m.Ball(body, new Vector3(0.28f * s, 0.67f, 0.51f), new Vector3(0.08f, 0.09f, 0.07f), dark);
                m.Box(body, new Vector3(0.16f * s, 0.54f, 0.7f), new Vector3(0.09f, 0.07f, 0.26f), 1f, back, false, new Vector3(0f, -14f * s, 0f));
            }
            for (int s = -1; s <= 1; s += 2)
            {
                int inner = m.Bone(s < 0 ? "Wing L" : "Wing R", body, 0.3f * s, 0.56f, 0f);
                m.Ball(inner, new Vector3(0.58f * s, 0.56f, 0.02f), new Vector3(0.84f, 0.13f, 0.96f), back, false, new Vector3(0f, 10f * s, 0f));
                m.Ball(inner, new Vector3(0.58f * s, 0.53f, 0.02f), new Vector3(0.78f, 0.12f, 0.9f), belly, false, new Vector3(0f, 10f * s, 0f));
                int outer = m.Bone(s < 0 ? "Tip L" : "Tip R", inner, 0.9f * s, 0.56f, -0.05f);
                m.Ball(outer, new Vector3(1.16f * s, 0.555f, -0.12f), new Vector3(0.72f, 0.08f, 0.5f), mark, false, new Vector3(0f, 26f * s, 0f));
            }
            int tail = m.Bone("Tail", body, 0f, 0.56f, -0.55f), end = m.Bone("Tail End", tail, 0f, 0.56f, -1.05f);
            m.Box(tail, new Vector3(0f, 0.56f, -0.8f), new Vector3(0.1f, 0.09f, 0.62f), 1f, back);
            m.Box(end, new Vector3(0f, 0.56f, -1.3f), new Vector3(0.06f, 0.06f, 0.58f), 1f, mark);
            return m;
        }

        protected override bool Likes(Vector3 place)
        {
            Vector3Int c = world.CellAt(place + Vector3.up * 0.1f);
            for (int y = 1; y >= -2; y--) if (world.SolidAt(new Vector3Int(c.x, c.y + y, c.z))) return world.BlockIn(new Vector3Int(c.x, c.y + y, c.z)) == Block.Sand;
            return false;
        }

        protected override void Live(float dt)
        {
            if (nextLeap < 0f) nextLeap = Time.time + Random.Range(3f, 9f);
            Vector3 wish = scared > 0f ? Flee(6f) : Wander(3f, 0.05f);
            if (grounded && Time.time > nextLeap && !blocked)
            {
                nextLeap = Time.time + Random.Range(5f, 12f);
                rise = 7.5f;
                grounded = false;
                roll = 360f * (Random.value < 0.5f ? 1f : -1f);
                Voice(0.8f);
            }
            Walk(wish, dt, 2.2f);
            roll = Mathf.MoveTowards(roll, 0f, 480f * dt);
            bank = Mathf.Lerp(bank, Mathf.Clamp(Mathf.DeltaAngle(lastYaw, yaw) / dt * -0.25f, -28f, 28f), 1f - Mathf.Exp(-4f * dt));
            lastYaw = yaw;

            float wave = clock * (3.2f + pace * 0.7f);
            bones[0].localPosition = new Vector3(0f, 0.55f + 0.08f * Mathf.Sin(wave), 0f);
            bones[0].localRotation = Quaternion.Euler(grounded ? 4f * Mathf.Sin(wave + 0.6f) : Mathf.Clamp(-rise * 6f, -35f, 35f), 0f, bank + roll);
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                bones[1 + s * 2].localRotation = Quaternion.Euler(0f, 0f, side * 20f * Mathf.Sin(wave));
                bones[2 + s * 2].localRotation = Quaternion.Euler(0f, 0f, side * 34f * Mathf.Sin(wave - 0.9f));
            }
            bones[5].localRotation = Quaternion.Euler(8f * Mathf.Sin(wave - 1.4f), 10f * Mathf.Sin(clock * 1.7f), 0f);
            bones[6].localRotation = Quaternion.Euler(12f * Mathf.Sin(wave - 2.2f), 16f * Mathf.Sin(clock * 1.7f - 0.8f), 0f);
        }
    }

    /// <summary>
    /// A bit of living darkness from the caves that hates light. It never hurts Wick, but it blows the lantern out.
    /// One click bursts it, and it leaves the crystal it was hiding.
    /// </summary>
    public class Snuffer : Creature
    {
        public override float HitRadius => 0.75f;
        protected override float Tall => 1.4f;
        protected override AudioClip Sound => herd.Feel.Sounds.Hiss;
        float lunge, fed;

        public static CreatureModel Model()
        {
            var m = new CreatureModel();
            Color smoke = new Color(0.23f, 0.18f, 0.38f), deep = new Color(0.15f, 0.11f, 0.27f), eye = new Color(0.55f, 1f, 0.92f);
            int body = m.Bone("Body", -1, 0f, 0.1f, 0f);
            m.Ball(body, new Vector3(0f, 0.42f, 0f), new Vector3(0.82f, 0.74f, 0.78f), smoke);
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 1.047f;
                m.Ball(body, new Vector3(Mathf.Sin(angle) * 0.29f, 0.17f, Mathf.Cos(angle) * 0.29f), new Vector3(0.26f, 0.3f, 0.26f), deep);
            }
            int neck = m.Bone("Neck", body, 0f, 0.65f, 0f);
            m.Ball(neck, new Vector3(0f, 0.84f, 0f), new Vector3(0.6f, 0.56f, 0.58f), smoke);
            for (int s = -1; s <= 1; s += 2) m.Ball(neck, new Vector3(0.14f * s, 0.88f, 0.25f), new Vector3(0.14f, 0.19f, 0.09f), eye, true, new Vector3(0f, 14f * s, 18f * s));
            m.Ball(neck, new Vector3(0f, 0.72f, 0.265f), new Vector3(0.16f, 0.09f, 0.06f), deep);
            int wisp = m.Bone("Wisp", neck, 0f, 1.02f, -0.02f);
            m.Ball(wisp, new Vector3(0f, 1.16f, -0.05f), new Vector3(0.32f, 0.36f, 0.32f), smoke);
            m.Ball(wisp, new Vector3(0.04f, 1.36f, -0.13f), new Vector3(0.17f, 0.26f, 0.17f), deep, false, new Vector3(-30f, 0f, 0f));
            for (int s = -1; s <= 1; s += 2)
            {
                int arm = m.Bone(s < 0 ? "Arm L" : "Arm R", body, 0.34f * s, 0.56f, 0.05f);
                m.Ball(arm, new Vector3(0.46f * s, 0.44f, 0.14f), new Vector3(0.17f, 0.36f, 0.17f), deep, false, new Vector3(-24f, 0f, 24f * s));
            }
            return m;
        }

        protected override void Live(float dt)
        {
            float away = WickAway;
            fed = Mathf.Max(0f, fed - dt);
            bool hunting = away < 15f && fed <= 0f && !wick.IsDoused && Mathf.Abs(ToWick.y) < 6f;
            Vector3 wish = fed > 0f ? Flee(3.4f) : hunting ? Flat(ToWick).normalized * (away < 4f ? 3.6f : 2.7f) : Wander(1.2f);
            if (hunting && Flat(ToWick).magnitude < 0.9f)
            {
                wish = Vector3.zero;
                if (Mathf.Abs(ToWick.y) < 1.6f)
                {
                    wick.Douse(5f);
                    herd.Feel.PlaySound(herd.Feel.Sounds.Douse, 0.8f);
                    fed = 9f;
                }
            }
            Walk(wish, dt, 4f);
            if (hunting) Chat(3.5f);

            lunge = Mathf.Lerp(lunge, hunting && away < 4f ? 1f : 0f, 1f - Mathf.Exp(-5f * dt));
            float beat = clock * (3f + pace);
            float tall = 1f + 0.07f * Mathf.Sin(beat);
            bones[0].localScale = new Vector3(1f / Mathf.Sqrt(tall), tall, 1f / Mathf.Sqrt(tall)) * (fed > 0f ? 1.12f : 1f);
            bones[0].localRotation = Quaternion.Euler(8f * lunge, 0f, 5f * Mathf.Sin(beat * 0.5f));
            bones[1].localRotation = Quaternion.Euler(10f * lunge, 0f, 7f * Mathf.Sin(beat * 0.5f - 0.7f));
            bones[2].localRotation = Quaternion.Euler(-10f - pace * 9f, 0f, 14f * Mathf.Sin(beat * 0.5f - 1.5f));
            bones[3].localRotation = Quaternion.Euler(-70f * lunge - 10f * Mathf.Sin(beat), 0f, 0f);
            bones[4].localRotation = Quaternion.Euler(-70f * lunge + 10f * Mathf.Sin(beat), 0f, 0f);
        }

        public override bool Struck()
        {
            herd.Burst(this, new Color(0.4f, 0.3f, 0.7f));
            herd.Give(Block.Crystal);
            return false;
        }
    }
}
