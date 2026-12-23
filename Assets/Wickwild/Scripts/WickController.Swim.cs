using System;
using UnityEngine;

namespace Wickwild
{
    /// <summary>Swimming: starts by itself where the water is too deep to stand in.</summary>
    public partial class WickController
    {
        [Header("Swimming (C dives, Space leaps out)")]
        [Tooltip("Normal swimming speed. Holding Shift swims faster, by as much as running beats walking.")]
        [SerializeField] float swimSpeed = 3.2f;
        [SerializeField] float diveSpeed = 2.6f;

        const float FloatDepth = 1f; // feet this far under the surface keeps head and shoulders out
        const float SwimFrom = 1.05f, WadeFrom = 0.9f; // apart, so Wick never flickers between the two

        /// <summary>Raised as each hand enters the water, with its position.</summary>
        public event Action<Vector3> Stroked;
        public bool IsSwimming => mode == Mode.Swim;
        /// <summary>How far the feet are below the surface; 0 when dry.</summary>
        public float WaterDepth { get; private set; }

        bool inFalls;
        float swimPose, swimLie, swimPitch, strokePhase, treadPhase;

        /// <summary>Starts, steers and ends swimming. Returns true when Wick grabbed the bank and the frame is done.</summary>
        bool UpdateSwim(ref Vector3 target, ref bool jump, float dt)
        {
            WaterDepth = world.WaterDepthAt(transform.position);
            inFalls = WaterDepth > 0f && world.FallingAt(transform.position + Vector3.up * 0.3f);
            if (mode == Mode.Free && WaterDepth > 0.4f && body.isGrounded) target *= Mathf.Lerp(1f, wadeSpeed, (WaterDepth - 0.4f) / 0.35f);
            if (mode != Mode.Swim)
            {
                if (WaterDepth < (inFalls ? 2.2f : SwimFrom) || verticalSpeed > 0f) return false; // small steps in a stream are waded
                StartSwim();
            }
            else if (WaterDepth < 0.5f || (body.isGrounded && WaterDepth < WadeFrom))
            {
                SetMode(Mode.Free);
                return false;
            }

            bool atSurface = WaterDepth < FloatDepth + 0.3f && !inFalls;
            if (atSurface && jumpPressed)
            {
                SetMode(Mode.Free);
                lastGroundedTime = Time.time; // lets the normal jump push off from the water
                return false;
            }
            jump = false;
            // The bank is a little higher than Wick can reach from the feet up, but floating helps.
            if (atSurface && !crouchHeld && modeTime > 0.25f && TryGrab(target, FloatDepth - 0.8f)) return true;

            Vector3 wanted = target * (swimSpeed / walkSpeed);
            planarVelocity = Vector3.MoveTowards(planarVelocity, wanted, (wanted.sqrMagnitude > 0.01f ? 9f : 4f) * dt);
            target = planarVelocity;
            return false;
        }

        void StartSwim()
        {
            if (mode == Mode.Glide) EndGlide();
            SetMode(Mode.Swim);
            SetCapsule(playerHeight);
            stumbleUntil = 0f;
            planarVelocity = Vector3.ClampMagnitude(planarVelocity, swimSpeed * 1.5f);
            inAirPose = true;
            animator.CrossFadeInFixedTime(AirState, 0.15f);
        }

        /// <summary>Water slows any fall, then lifts Wick back to floating height; holding C swims down.</summary>
        float SwimVertical(float dt)
        {
            // Holding Space at the top of a waterfall rides high enough to get over the lip.
            float depth = jumpHeld && world.FallingAt(transform.position + Vector3.down * 0.5f) ? 0.65f : FloatDepth;
            float wanted = inFalls ? (jumpHeld ? fallsSpeed : -fallsSpeed) : crouchHeld ? -diveSpeed : Mathf.Clamp((WaterDepth - depth) * 5f, -diveSpeed, diveSpeed);
            return Mathf.Lerp(verticalSpeed, wanted, 1f - Mathf.Exp(-7f * dt));
        }

        /// <summary>Front crawl while moving, treading water while still. Stroke speed follows the real speed.</summary>
        void PoseSwim(float dt)
        {
            bool swimming = mode == Mode.Swim;
            bool under = swimming && WaterDepth > FloatDepth + 0.35f;
            float smooth = 1f - Mathf.Exp(-7f * dt);
            swimPose = Mathf.MoveTowards(swimPose, swimming ? 1f : 0f, dt * (swimming ? 5f : 6f));
            float lie = swimming ? Mathf.InverseLerp(0.4f, swimSpeed * 0.7f, actualSpeed) : 0f;
            if (swimming && crouchHeld && !body.isGrounded) lie = 1f;
            swimLie = Mathf.Lerp(swimLie, lie, smooth);
            swimPitch = Mathf.Lerp(swimPitch, swimming ? Mathf.Clamp(-verticalSpeed * 14f, -35f, 45f) : 0f, smooth);
            if (swimPose <= 0f) return;

            float before = strokePhase;
            strokePhase += dt * Mathf.PI * 2f * (0.3f + 0.21f * actualSpeed) * Mathf.Max(swimLie, 0.2f);
            treadPhase += dt * 5.2f;

            Vector3 f = visual.forward, u = visual.up, r = visual.right;
            float w = Mathf.SmoothStep(0f, 1f, swimPose), crawl = Mathf.SmoothStep(0f, 1f, swimLie);

            // The body rolls toward the arm that reaches forward, the head stays level and turns out to breathe.
            float roll = Mathf.Cos(strokePhase) * 34f * crawl * w;
            Turn(spineBone, u, roll);
            Turn(headBone, u, -roll + Mathf.Max(0f, Mathf.Sin(strokePhase * 0.5f)) * Mathf.Max(0f, Mathf.Sin(strokePhase)) * 38f * crawl * w);
            Turn(headBone, r, -42f * crawl * w);

            Arm(upperArmL, lowerArmL, -r, strokePhase, treadPhase, crawl, w);
            Arm(upperArmR, lowerArmR, r, strokePhase + Mathf.PI, treadPhase + 0.4f, crawl, w);
            Leg(upperLegL, lowerLegL, -r, strokePhase * 3f, treadPhase, crawl, w);
            Leg(upperLegR, lowerLegR, r, strokePhase * 3f + Mathf.PI, treadPhase + Mathf.PI, crawl, w);

            if (!swimming || under || swimLie < 0.6f) return;
            if (Passed(before, strokePhase, 0f)) Stroked?.Invoke(lowerArmL.position + lowerArmL.up * 0.2f);
            if (Passed(before, strokePhase, Mathf.PI)) Stroked?.Invoke(lowerArmR.position + lowerArmR.up * 0.2f);

            void Arm(Transform upper, Transform lower, Vector3 side, float stroke, float tread, float lying, float weight)
            {
                // Crawl: reach ahead, pull down past the hip, then swing back over the water with a high elbow.
                float over = Mathf.Max(0f, -Mathf.Sin(stroke));
                float bend = Mathf.Sin(stroke) > 0f ? 0.6f * Mathf.Sin(stroke) : -0.6f * over;
                Vector3 crawlUpper = u * Mathf.Cos(stroke) + f * Mathf.Sin(stroke) + side * (0.55f + 0.5f * over) - f * (0.35f * over);
                Vector3 crawlLower = u * Mathf.Cos(stroke + bend) + f * Mathf.Sin(stroke + bend) + side * (0.3f + 0.45f * over);
                // Treading: both arms sweep in and out just under the surface.
                float sweep = Mathf.Sin(tread * 0.8f);
                Vector3 treadUpper = side * (0.9f + 0.15f * sweep) + f * (0.45f - 0.4f * sweep) - u * 0.3f;
                Vector3 treadLower = side * (0.55f + 0.5f * sweep) + f * (0.8f - 0.35f * sweep) + u * (0.12f * Mathf.Cos(tread * 0.8f));
                Aim(upper, Vector3.Slerp(treadUpper.normalized, crawlUpper.normalized, lying), weight);
                Aim(lower, Vector3.Slerp(treadLower.normalized, crawlLower.normalized, lying), weight);
            }

            void Leg(Transform upper, Transform lower, Vector3 side, float kick, float tread, float lying, float weight)
            {
                Vector3 kickUpper = -u + f * (Mathf.Sin(kick) * 0.34f) + side * 0.05f;
                Vector3 kickLower = -u + f * (Mathf.Sin(kick - 0.9f) * 0.42f - 0.16f) + side * 0.05f;
                Vector3 treadUpper = -u + f * (0.45f + 0.45f * Mathf.Sin(tread)) + side * 0.3f;
                Vector3 treadLower = -u - f * (0.25f + 0.55f * Mathf.Cos(tread)) + side * 0.1f;
                Aim(upper, Vector3.Slerp(treadUpper.normalized, kickUpper.normalized, lying), weight);
                Aim(lower, Vector3.Slerp(treadLower.normalized, kickLower.normalized, lying), weight);
            }
        }

        static bool Passed(float from, float to, float mark) =>
            Mathf.Floor((from - mark) / (Mathf.PI * 2f)) < Mathf.Floor((to - mark) / (Mathf.PI * 2f));

        float SwimBodyPitch => swimPose * swimLie * Mathf.Clamp(70f + swimPitch, 35f, 125f);
        /// <summary>Bobs gently, and rides higher while swimming so the arms and back show above the water.</summary>
        float SwimBob => swimPose * (Mathf.Sin(Time.time * 2.3f) * 0.035f + 0.15f * swimLie);
    }
}
