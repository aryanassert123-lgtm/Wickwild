using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// The model: which animation plays and how fast, so that feet do not slide, and small touches on top of it. The head
    /// follows what the animal is interested in, legs reach for steps, and it lies down to sleep.
    /// </summary>
    public partial class Creature
    {
        AnimalBook.Model model;
        Animator body;
        Transform frame;
        SkinnedMeshRenderer skin;
        Transform neck, head;
        readonly Transform[] upper = new Transform[4], lower = new Transform[4], foot = new Transform[4];
        readonly Vector3[] paw = new Vector3[4];
        readonly Quaternion[] flat = new Quaternion[4], footTurn = new Quaternion[4];
        readonly Vector3[] footPlace = new Vector3[4];
        readonly float[] pawRest = new float[4];
        bool legs;
        string playing;
        float doneAt, lying, headYaw, headPitch, idleUntil;
        bool idleOther;
        float hoppedAt;
        Vector3 framePlace;

        void Dress(AnimalSkin dress, Material look, Material glow)
        {
            model = dress.Model;
            var holder = new GameObject("Model").transform;
            holder.SetParent(transform, false);
            holder.localScale = Vector3.one * (Soul.Male ? Kind.MaleTall : Kind.Tall);
            body = dress.Dress(holder, look, glow);
            frame = holder;
            framePlace = holder.localPosition;
            skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
            var bones = new Dictionary<string, Transform>();
            foreach (Transform t in body.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            Transform Get(string name) => bones.TryGetValue(name, out Transform t) ? t : null;
            neck = Get("Neck2") ?? Get("Neck");
            head = Get("Head");
            jaw = Get("Jaw.001") ?? Get("Jaw");
            if (jaw != null) jawShut = jaw.localRotation;
            string[] tops = { "FrontUpperLeg.L", "FrontUpperLeg.R", "BackUpperLeg.L", "BackUpperLeg.R" }, ends = { "FrontLowerLeg.L", "FrontLowerLeg.R", "BackLowerLeg.L", "BackLowerLeg.R" };
            string[] hooves = { "FF.L", "FF.R", "FFB.L", "FFB.R" };
            legs = Feet != null;
            for (int i = 0; i < 4; i++) { upper[i] = Get(tops[i]); lower[i] = Get(ends[i]); foot[i] = Get(hooves[i]); legs &= upper[i] != null && lower[i] != null && foot[i] != null; if (foot[i] != null) { footPlace[i] = foot[i].localPosition; footTurn[i] = foot[i].localRotation; } }
            if (Soul.Young && head != null) head.localScale = Vector3.one * Mathf.Lerp(1.35f, 1f, Soul.Age); // big heads are for babies
            Show(model.Has("Fly") ? "Fly" : "Idle", 0f, 1f);
            body.Update(0f);
            if (legs) for (int i = 0; i < 4; i++) pawRest[i] = transform.InverseTransformPoint(foot[i].position).y;
            body.Update(Random.value * 2f);
        }

        void Show(string state, float fade, float rate)
        {
            body.speed = rate;
            if (state == playing || !model.Has(state)) return;
            playing = state;
            if (fade <= 0f) body.Play(state, 0, 0f); else body.CrossFadeInFixedTime(state, fade, 0, 0f);
        }

        /// <summary>Plays something once, over whatever it is doing.</summary>
        void Do(string state, float seconds)
        {
            if (!model.Has(state)) return;
            playing = null;
            Show(state, 0.08f, state == "Attack" ? 1.35f : 1f);
            doneAt = Time.time + seconds;
        }

        float flashUntil;
        Material[] usual, white;
        /// <summary>Turns white for an instant.</summary>
        public void Flash()
        {
            if (skin == null) return;
            usual ??= skin.sharedMaterials;
            if (white == null) { white = new Material[usual.Length]; for (int i = 0; i < white.Length; i++) white[i] = herd.Flash; }
            skin.sharedMaterials = white;
            flashUntil = Time.unscaledTime + 0.045f;
        }

        /// <summary>For pictures in tests.</summary>
        public static bool AlwaysPose;

        void LateUpdate()
        {
            if (body == null || Time.deltaTime <= 0f) return;
            if (flashUntil > 0f && Time.unscaledTime > flashUntil) { flashUntil = 0f; skin.sharedMaterials = usual; }
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (Dead) { Show("Death", 0.1f, 1f); if (!model.Has("Death")) frame.localRotation = Quaternion.Slerp(frame.localRotation, Quaternion.Euler(0f, 0f, 90f), dt * 6f); return; }
            if (Kind.Sand) { PoseRings(); return; }
            if (Kind.Wings > Wings.Bat) { ShowWings(); Bend(); Jaw(); return; }
            if (Kind.Flies && air == Air.Sit) { playing = null; body.speed = 0f; body.Play("Fly", 0, 0.55f); return; }
            if (Kind.Flies) { if (Time.time >= doneAt) Show("Fly", 0.1f, Mathf.Lerp(1f, 1.9f, speed.magnitude / Kind.Run) + (speed.y > 0.5f ? 0.3f : 0f)); return; }
            if (Time.time >= doneAt) Choose();
            if (!skin.isVisible && !AlwaysPose) return;
            Pose(dt);
        }

        void Choose()
        {
            float tall = Mathf.Max(0.1f, frame.lossyScale.y);
            if (Hops)
            {
                if (Hopping)
                {
                    playing = "Hop";
                    hoppedAt = Time.time;
                    body.speed = 0f;
                    body.Play("Hop", 0, Mathf.Lerp(0.12f, 0.88f, hopTime));
                }
                else if (Time.time - hoppedAt < 0.07f) { } // the next hop comes at once
                else if (lying > 0.3f || Doing == Deed.Sleep) Show("Sit", 0.3f, 0.5f);
                else if (eating > 0f) Show("Low", 0.2f, 1.6f);
                else Idle("Idle", "Idle2");
                return;
            }
            if (Hopping) { Show(model.Has("Jump") ? "Jump" : "Walk", 0.08f, model.Has("Jump") ? 1.5f : 2f); return; }
            if (pace > 0.12f)
            {
                float walk = Mathf.Max(0.2f, model.Walk * tall), run = Mathf.Max(0.5f, model.Run * tall);
                if (pace < walk * 2.3f || !model.Has("Run")) Show("Walk", 0.22f, Mathf.Clamp(pace / walk, 0.55f, 2.4f));
                else Show("Run", 0.16f, Mathf.Clamp(pace / run, 0.65f, 1.9f));
            }
            else if (lying > 0.2f) Show("Idle", 0.3f, 0.45f);
            else if (eating > 0f) Show("Eat", 0.3f, 1f);
            else if (creeping || Doing == Deed.Stalk || Kind.Warns && seesWick && WickAway < 4.5f) Show("Low", 0.3f, 1f);
            else Idle("Idle", "Idle2");
        }

        /// <summary>
        /// Every foot stands on the ground right under it. In a walk the feet swing one after the other, so a step is taken by
        /// one front leg, then the other, and then the hind legs, and the body follows them.
        /// </summary>
        void PlaceFeet(float dt, float down)
        {
            int level = Level(transform.position);
            float scale = transform.localScale.y;
            Quaternion turned = Quaternion.Euler(0f, yaw, 0f), upright = turned * Quaternion.Inverse(transform.rotation);
            Vector3 origin = transform.position, ahead = turned * Vector3.forward;
            feetSeen = Time.time;
            for (int i = 0; i < 4; i++)
            {
                Vector3 local = paw[i];
                if (down > 0f) { local.x *= 1f - 0.25f * down; local.z *= 1f - 0.35f * down; }
                float swing = Mathf.Max(0f, local.y - pawRest[i]) * scale; // how high the animation lifts it
                Vector3 place = origin + turned * new Vector3(local.x, 0f, local.z) * scale;
                bool swings = swing > 0.035f * Kind.Tall && pace > 0.1f;
                float ground = Floor(place + (swings ? ahead * (0.22f * Kind.Tall) : Vector3.zero), level);
                if (float.IsNaN(ground)) ground = footY[i];
                ground = Mathf.Clamp(ground, level - 1f, level + 1f);
                float gap = ground - footY[i];
                // A foot changes its ground only while it is in the air, or when it has none.
                if (swings || Mathf.Abs(gap) > 0.02f && (pace < 0.1f || gap < 0f || !Blocked(place, footY[i])))
                    footY[i] = Mathf.MoveTowards(footY[i], ground, dt * (3.2f + pace * 2.4f));
                else if (gap > 0f) footY[i] = Mathf.MoveTowards(footY[i], ground, dt * 9f);
                float over = Mathf.Abs(gap) > 0.05f && swings ? 0.1f * Kind.Tall : 0f; // lifts higher over an edge
                hoof[i] = Mathf.Lerp(hoof[i], over, 1f - Mathf.Exp(-14f * dt));
                place.y = footY[i] + (pawRest[i] * scale) + swing + hoof[i];
                place = Bend(i, place);
                foot[i].SetPositionAndRotation(place, upright * flat[i]);
            }
        }
        readonly float[] hoof = new float[4];

        bool Blocked(Vector3 place, float at)
        {
            place.y = at + 0.2f;
            return world.SolidAt(world.CellAt(place));
        }

        /// <summary>Bends the two bones of a leg so that its end reaches a place, or as near as it can. Returns where it ends.</summary>
        Vector3 Bend(int i, Vector3 target)
        {
            Vector3 a = upper[i].position, b = lower[i].position, c = foot[i].position;
            float one = (b - a).magnitude, two = (c - b).magnitude;
            if (one < 0.001f || two < 0.001f) return target;
            Vector3 to = target - a;
            float reach = Mathf.Clamp(to.magnitude, Mathf.Abs(one - two) + 0.01f, (one + two) * 0.998f);
            // The knee keeps bending the way the animation bends it.
            Vector3 axis = Vector3.Cross(b - a, c - b);
            Vector3 side = transform.right;
            if (axis.sqrMagnitude < 1e-7f) axis = i < 2 ? side : -side;
            axis.Normalize();
            float now = Vector3.Angle(b - a, c - b), want = 180f - Mathf.Acos(Mathf.Clamp((one * one + two * two - reach * reach) / (2f * one * two), -1f, 1f)) * Mathf.Rad2Deg;
            Quaternion knee = Quaternion.AngleAxis(want - now, axis);
            lower[i].rotation = knee * lower[i].rotation;
            Vector3 end = b + knee * (c - b);
            Quaternion hip = Quaternion.FromToRotation(end - a, to);
            upper[i].rotation = hip * upper[i].rotation;
            return a + to.normalized * reach; // a leg is never longer than it is
        }

        void Idle(string one, string two)
        {
            if (Time.time > idleUntil)
            {
                idleUntil = Time.time + Random.Range(3f, 9f);
                idleOther = Random.value < 0.4f;
            }
            Show(idleOther && model.Has(two) ? two : one, 0.35f, 1f);
        }

        void Pose(float dt)
        {
            Vector3 right = transform.right;
            float down = Mathf.SmoothStep(0f, 1f, lying);
            frame.localPosition = framePlace;
            if (legs) for (int i = 0; i < 4; i++) { foot[i].localPosition = footPlace[i]; foot[i].localRotation = footTurn[i]; paw[i] = transform.InverseTransformPoint(foot[i].position); flat[i] = foot[i].rotation; } // the clips move only what the hooves hang on
            // Lying down: the body sinks and the legs fold under it.
            frame.localPosition = framePlace + Vector3.down * (down * (Hops ? 0.03f : legs ? 0.4f : 0.2f) * frame.localScale.y) + Vector3.up * (down * 0.008f * Mathf.Sin(clock * 1.7f));
            if (legs && !Hopping) PlaceFeet(dt, down);

            // The head turns to whatever matters most right now.
            if (head == null) return;
            Vector3? about = Doing == Deed.Sleep || eating > 0f ? null : threat != null && fear > 0.2f ? threat.Centre : Doing == Deed.Hunt && quarry != null ? quarry.Centre : Doing == Deed.Play && playmate != null ? playmate.Centre : seesWick && WickAway < 9f ? wick.transform.position + Vector3.up * 1.2f : curiosity > 0.3f ? curiousAbout : (Vector3?)null;
            float wantYaw = 0f, wantPitch = Doing == Deed.Sleep ? 38f * down : 0f;
            if (about.HasValue && pace < Kind.Run * 0.6f)
            {
                Vector3 to = about.Value - head.position;
                wantYaw = Mathf.DeltaAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                wantYaw = Mathf.Abs(wantYaw) > 125f ? 0f : Mathf.Clamp(wantYaw, -65f, 65f);
                wantPitch = Mathf.Clamp(-Mathf.Atan2(to.y, Flat(to).magnitude) * Mathf.Rad2Deg, -30f, 35f);
            }
            float ease = 1f - Mathf.Exp(-5f * dt);
            headYaw = Mathf.Lerp(headYaw, wantYaw, ease);
            headPitch = Mathf.Lerp(headPitch, wantPitch, ease);
            Quaternion half = Quaternion.AngleAxis(headYaw * 0.5f, Vector3.up) * Quaternion.AngleAxis(headPitch * 0.5f, right);
            if (neck != null) neck.rotation = half * neck.rotation;
            head.rotation = half * head.rotation;
        }
    }
}
