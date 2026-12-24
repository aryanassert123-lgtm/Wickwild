using UnityEngine;
using UnityEngine.InputSystem;

namespace Wickwild
{
    /// <summary>Wick's part in breaking and placing: holding the lantern out toward the block. Never changes how Wick moves.</summary>
    public partial class WickController
    {
        /// <summary>False while climbing, sliding, rolling or gliding: both hands are busy.</summary>
        public bool HandsFree => (mode == Mode.Free || mode == Mode.Swim) && body.enabled;
        /// <summary>Where the player sees the lamp: in Wick's hand, or in first person the one in front of the view.</summary>
        public Vector3 LampPosition => FlameAt ?? HandLamp;
        /// <summary>The lamp in the lantern, also while its flame is somewhere else.</summary>
        public Vector3 HandLamp => SeenLamp != null ? SeenLamp.position : lampPoint.position;
        /// <summary>Where the thrown flame is; null while it burns in the lantern.</summary>
        public Vector3? FlameAt { get; set; }
        public float AirTime => airTime;
        public Transform SeenLamp { get; set; }
        public Transform Lantern => lantern;
        /// <summary>Seen through Wick's own eyes, so what is ahead is where the player looks.</summary>
        public bool FirstPerson { get; set; }
        public bool IsWorking => Time.time < reachUntil;
        public float Thrust => thrust;
        public float Height => playerHeight;

        float lit = 1f, dousedUntil;

        /// <summary>The player has put the lantern away. Stays that way through the portal.</summary>
        public static bool LanternAway { get; private set; }
        /// <summary>There is no light to see or to follow.</summary>
        public bool IsDark => IsDoused || lampLevel < 0.5f || FlameAt.HasValue && (FlameAt.Value - transform.position).sqrMagnitude > 49f;
        /// <summary>False while the lantern has dissolved completely.</summary>
        public bool LanternShown => lanternGear == null || lanternGear.Gone < 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void TakeLanternOut() => LanternAway = false;

        /// <summary>L, or down on the gamepad's cross, puts the lantern away and takes it out again.</summary>
        void ReadLanternKey()
        {
            bool pressed = Keyboard.current != null && Keyboard.current.lKey.wasPressedThisFrame || Gamepad.current != null && Gamepad.current.dpad.down.wasPressedThisFrame;
            if (!pressed || BlockTool.BagOpen || GameMenu.Open || vitals.Dead) return;
            LanternAway = !LanternAway;
            var feel = GetComponent<WickFeel>();
            if (feel == null) return;
            if (LanternAway) feel.PlaySound(feel.Sounds.Douse, 0.35f); else feel.PlaySound(feel.Sounds.Chime, 0.5f);
        }

        /// <summary>True while a Snuffer has put the lantern out.</summary>
        public bool IsDoused => Time.time < dousedUntil;
        /// <summary>Puts the lantern out for a while. It lights itself again.</summary>
        public void Douse(float seconds) => dousedUntil = Time.time + seconds;

        int upperLayer = -1;
        float upperUntil = -1f, wholeUntil = -1f, upperWeight;

        bool stepping, canStep;
        float knockedAt = -9f;
        Vector3 wantedStep; // where the keys want to go

        /// <summary>True when the legs have to walk, because Wick is going somewhere.</summary>
        public bool Walking => mode == Mode.Swim || !IsGrounded ? actualSpeed > 1.2f
            : wantedStep.sqrMagnitude > 0.01f || actualSpeed > (Time.time - knockedAt < 0.3f ? 4.2f : 1.2f);

        /// <summary>
        /// Plays a fighting animation: with the whole body when standing, and only from the hips up while walking, so that the
        /// legs keep going. When steps is true Wick may start to walk in the middle of it. offset is where it starts, in
        /// seconds of that animation at its own rate.
        /// </summary>
        public void PlayMove(string state, bool steps, float offset, float seconds)
        {
            if (upperLayer < 0) upperLayer = animator.GetLayerIndex("Upper Body");
            bool wasWhole = wholeUntil > 0f;
            canStep = steps && upperLayer >= 0;
            stepping = canStep && Walking;
            upperUntil = canStep ? Time.time + seconds : -1f;
            // The upper body always plays along unseen, so that it can take over at any moment.
            if (canStep) animator.CrossFadeInFixedTime(state, 0.05f, upperLayer, offset);
            if (!stepping)
            {
                wholeUntil = Time.time + seconds;
                animator.CrossFadeInFixedTime(state, 0.05f, 0, offset);
            }
            else
            {
                wholeUntil = -1f;
                if (wasWhole) LegsWalk(0.1f);
            }
        }

        void LegsWalk(float blend)
        {
            inAirPose = mode == Mode.Free && !IsGrounded;
            if (mode == Mode.Free) animator.CrossFadeInFixedTime(inAirPose ? AirState : MoveState, blend, 0);
        }

        /// <summary>The upper body goes back to walking, and the legs too when Wick starts to walk in the middle of a move.</summary>
        void EndMoves(float dt)
        {
            if (upperLayer < 0) return;
            bool going = Time.time < upperUntil;
            if (going && !stepping && Walking)
            {
                stepping = true;
                if (wholeUntil > 0f)
                {
                    wholeUntil = -1f;
                    upperWeight = 1f; // the same pose as the whole body has now
                    LegsWalk(0.12f);
                }
            }
            bool shown = going && stepping;
            upperWeight = Mathf.MoveTowards(upperWeight, shown ? 1f : 0f, dt * (shown ? 16f : 7f));
            animator.SetLayerWeight(upperLayer, upperWeight);
            if (wholeUntil > 0f && Time.time > wholeUntil)
            {
                wholeUntil = -1f;
                if (mode == Mode.Free && IsGrounded) animator.CrossFadeInFixedTime(MoveState, 0.24f, 0);
                else if (mode == Mode.Free) animator.CrossFadeInFixedTime(AirState, 0.16f, 0);
            }
        }
        bool InMove => Time.time < wholeUntil;

        /// <summary>The move is over: back to walking or standing.</summary>
        public void EndMove()
        {
            if (wholeUntil > Time.time) wholeUntil = Time.time;
            if (upperUntil > Time.time) upperUntil = Time.time;
        }

        /// <summary>In a fight the lantern turns into its flame.</summary>
        public bool LanternBurns { get; set; }

        /// <summary>Straight down, out of a jump or a glide.</summary>
        public void Plunge(float speed)
        {
            if (mode == Mode.Glide) EndGlide();
            if (mode != Mode.Free) return;
            jumping = false;
            planarVelocity *= 0.35f;
            verticalSpeed = -speed;
        }

        /// <summary>Turns the body at once, for a blow.</summary>
        public void FaceTo(Vector3 way)
        {
            if (mode == Mode.Free && way.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(way), 1f - Mathf.Exp(-28f * Time.deltaTime));
        }

        /// <summary>A push from a hit. Wick keeps control.</summary>
        public void Knock(Vector3 push)
        {
            if (mode != Mode.Free) return;
            planarVelocity = new Vector3(push.x, 0f, push.z);
            knockedAt = Time.time;
        }

        float tossedUntil = -1f;
        /// <summary>Something big throws Wick into the air. The glider still opens up there.</summary>
        public void Toss(Vector3 push)
        {
            if (mode == Mode.Swim) return;
            if (mode != Mode.Free) ResetMoves();
            planarVelocity = new Vector3(push.x, 0f, push.z);
            verticalSpeed = push.y;
            jumping = inAirPose = true;
            jumpPressedTime = lastGroundedTime = -1f;
            tossedUntil = Time.time + 0.9f;
            animator.CrossFadeInFixedTime(JumpState, 0.05f, 0, 0.2f);
        }

        Vector3 reachPoint;
        float reachUntil, reachPose, thrust;

        /// <summary>Points the lantern at something for a moment. Call it every frame to keep it there.</summary>
        public void HoldLanternTo(Vector3 point, bool push = false)
        {
            reachPoint = point;
            reachUntil = Time.time + 0.18f;
            if (push) thrust = 1f;
        }

        void PoseReach(float dt)
        {
            bool reaching = Time.time < reachUntil && mode == Mode.Free;
            reachPose = Mathf.MoveTowards(reachPose, reaching ? 1f : 0f, dt * (reaching ? 9f : 5f));
            thrust = Mathf.MoveTowards(thrust, 0f, dt * 5f);
            if (reachPose <= 0f) return;

            Vector3 toward = reachPoint - transform.position;
            toward.y = 0f;
            // Only turns while standing still. While walking, the feet decide where Wick faces.
            if (reaching && planarVelocity.sqrMagnitude < 0.04f && toward.sqrMagnitude > 0.1f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toward), 1f - Mathf.Exp(-turnSpeed * dt));

            float weight = Mathf.SmoothStep(0f, 1f, reachPose);
            Vector3 aim = (reachPoint - upperArmR.position).normalized;
            aim = (aim + transform.right * 0.18f + Vector3.up * (0.22f + 0.05f * Mathf.Sin(Time.time * 23f))).normalized;
            Turn(spineBone, transform.right, (4f + 12f * thrust) * weight);
            Aim(upperArmR, aim, weight);
            Aim(lowerArmR, (aim + Vector3.up * (0.25f - 0.4f * thrust)).normalized, weight);
            Turn(headBone, transform.right, Mathf.Clamp(-aim.y * 22f, -14f, 18f) * weight);
        }
    }
}
