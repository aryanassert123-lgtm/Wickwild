using System;
using UnityEngine;

namespace Wickwild
{
    /// <summary>The lantern glider: press jump again in the air and hold it.</summary>
    public partial class WickController
    {
        [Header("Lantern Glider (hold Space in the air)")]
        [SerializeField] Glider glider;
        [SerializeField] float glideSpeed = 7.5f;
        [Tooltip("Blocks lost per second while gliding.")]
        [SerializeField] float glideFall = 1.7f;
        [Tooltip("How quickly the glider turns, in degrees per second.")]
        [SerializeField] float glideTurn = 130f;

        const float GlideHover = 3.5f;     // forward speed with no keys held
        const float LandingSoon = 0.15f;   // this close to touching down, a second press means "jump again on landing"
        const float SailHeight = 2.4f;

        public event Action Glided, GlideEnded;
        public bool IsGliding => mode == Mode.Glide;
        /// <summary>0 folded, 1 fully open. The camera backs off with it.</summary>
        public float GlidePose => glidePose;
        public Vector3 LanternPosition => lantern.position;
        /// <summary>Blocks one can glide forward for every block of height.</summary>
        public float GlideRatio => glideSpeed / glideFall;

        float glidePose, glideSpeedNow, glideBank;
        bool jumpHeld, jumpPressed, jumpBlocked, glideWanted;

        /// <summary>Watches the jump button for a second press in the air, and starts or stops the glide.</summary>
        void UpdateGlideInput(ref bool jump, bool grounded)
        {
            jumpPressed = jump && !jumpHeld;
            jumpHeld = jump;
            if (!jump) jumpBlocked = glideWanted = false;

            bool airborne = !grounded && (jumping || Time.time - lastGroundedTime > ForgiveTime);
            if (jumpPressed && airborne && mode == Mode.Free) glideWanted = true;

            if (mode == Mode.Glide)
            {
                bool wet = world.BlockAt(transform.position + Vector3.up * 0.3f) == Block.Water;
                if (!jump || crouchHeld || grounded || wet) EndGlide();
            }
            else if (glideWanted && airborne && mode == Mode.Free && verticalSpeed < 2f && !crouchHeld && !AboutToLand())
                StartGlide();

            // The button that held the glider open must be let go before it can jump again.
            if (jumpBlocked || mode == Mode.Glide) jump = false;
        }

        bool AboutToLand()
        {
            float room = Mathf.Min(0.5f + Mathf.Max(0f, -verticalSpeed) * LandingSoon, 1.4f);
            return Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, room + 0.1f, SolidMask, QueryTriggerInteraction.Ignore);
        }

        void StartGlide()
        {
            SetMode(Mode.Glide);
            glideWanted = false;
            jumping = false;
            jumpPressedTime = -1f;
            moveDirection = planarVelocity.sqrMagnitude > 0.5f ? planarVelocity.normalized : transform.forward;
            glideSpeedNow = Mathf.Max(planarVelocity.magnitude, 2f);
            inAirPose = true;
            animator.CrossFadeInFixedTime(AirState, 0.12f);
            Glided?.Invoke();
        }

        void EndGlide()
        {
            if (mode == Mode.Glide) SetMode(Mode.Free);
            jumpBlocked = jumpHeld;
            GlideEnded?.Invoke();
        }

        /// <summary>Turns smoothly toward the pressed direction; pulling back brakes.</summary>
        void SteerGlide(ref Vector3 target, float dt)
        {
            if (modeTime > 0.1f && actualSpeed < glideSpeedNow * 0.3f) glideSpeedNow = 0.5f; // flew into a wall

            float wanted = GlideHover, turned = 0f;
            Updraft air = target.sqrMagnitude > 0.01f ? null : Updraft.At(transform.position);
            if (air != null)
            {
                // Hands off inside an updraft: settle in the middle and ride it up.
                Vector3 centre = Vector3.ProjectOnPlane(air.transform.position - transform.position, Vector3.up);
                planarVelocity = Vector3.MoveTowards(planarVelocity, Vector3.ClampMagnitude(centre * 2f, 3f), 16f * dt);
                target = planarVelocity;
                glideSpeedNow = planarVelocity.magnitude;
                if (glideSpeedNow > 0.5f) moveDirection = planarVelocity / glideSpeedNow; else target = Vector3.zero;
                glideBank = Mathf.Lerp(glideBank, 0f, 1f - Mathf.Exp(-6f * dt));
                return;
            }
            if (target.sqrMagnitude > 0.01f)
            {
                Vector3 heading = target.normalized;
                wanted = Mathf.Lerp(1.5f, glideSpeed, Vector3.Dot(heading, moveDirection) * 0.5f + 0.5f);
                Vector3 next = Vector3.RotateTowards(moveDirection, heading, glideTurn * Mathf.Deg2Rad * dt, 0f);
                turned = Vector3.SignedAngle(moveDirection, next, Vector3.up) / (glideTurn * dt);
                moveDirection = next.normalized;
            }
            glideBank = Mathf.Lerp(glideBank, turned, 1f - Mathf.Exp(-6f * dt));
            glideSpeedNow = Mathf.MoveTowards(glideSpeedNow, wanted, 9f * dt);
            planarVelocity = target = moveDirection * glideSpeedNow;
        }

        /// <summary>Settles to a gentle sink, or rises inside an updraft.</summary>
        float GlideVertical(float dt)
        {
            float wanted = Updraft.LiftAt(transform.position, -glideFall);
            return Mathf.MoveTowards(verticalSpeed, wanted, (wanted > verticalSpeed ? 34f : 16f) * dt);
        }

        /// <summary>Both hands hold the sail's cords, legs trail behind, and the lantern hangs under the sail as its flame.</summary>
        void PoseGlide(float dt)
        {
            glidePose = Mathf.MoveTowards(glidePose, mode == Mode.Glide ? 1f : 0f, dt * (mode == Mode.Glide ? 5f : 7f));
            if (mode != Mode.Glide) glideBank = Mathf.Lerp(glideBank, 0f, 1f - Mathf.Exp(-8f * dt));

            float weight = Mathf.SmoothStep(0f, 1f, glidePose);
            Transform hand = lantern.parent;
            if (glidePose > 0f)
            {
                Vector3 f = visual.forward, u = visual.up, r = visual.right;
                Vector3 sail = visual.position + u * SailHeight;
                Reach(upperArmL, lowerArmL, sail - r * 0.75f, weight);
                Reach(upperArmR, lowerArmR, sail + r * 0.75f, weight);

                float sway = Mathf.Sin(Time.time * 3.1f) * 0.12f, sway2 = Mathf.Sin(Time.time * 2.6f + 1f) * 0.12f;
                float trail = 0.25f + 0.35f * Mathf.InverseLerp(0f, glideSpeed, glideSpeedNow);
                Aim(upperLegL, -u - f * (trail + sway) - r * 0.12f, weight); Aim(upperLegR, -u - f * (trail - sway2) + r * 0.12f, weight);
                Aim(lowerLegL, -u - f * (trail * 2f + sway2), weight); Aim(lowerLegR, -u - f * (trail * 1.6f + sway), weight);
                lantern.position = Vector3.Lerp(hand.position, sail - u * 0.08f, weight);
            }
            else if (lantern.localPosition != Vector3.zero) lantern.localPosition = Vector3.zero;

            if (glider != null) glider.Show(glidePose, lowerArmL, lowerArmR);
        }
    }
}
