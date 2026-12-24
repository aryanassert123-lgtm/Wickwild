using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wickwild
{
    /// <summary>Wick's special moves: ledge climbing, sliding and the landing roll.</summary>
    public partial class WickController
    {
        enum Mode { Free, Hang, Climb, Slide, Roll, Glide, Swim }

        [Header("Ledge Climbing (in blocks)")]
        [Tooltip("How far above the feet Wick can grab. With a 1.3 jump, 1.2 reaches 2 blocks but not 3.")]
        [SerializeField, Range(0.9f, 1.6f)] float grabReach = 1.2f;
        [SerializeField] float climbTime = 0.42f;

        [Header("Slide (C while running)")]
        [SerializeField] float slideSpeed = 8.5f;
        [SerializeField] float slideFriction = 7f;
        [Tooltip("Body height while sliding. Below 1 fits through one-block gaps.")]
        [SerializeField, Range(0.75f, 1.2f)] float slideHeight = 0.9f;
        [SerializeField] float crawlSpeed = 2.2f;
        [Tooltip("How far the body turns sideways across the slide, in degrees.")]
        [SerializeField, Range(0f, 80f)] float slideAngle = 52f;

        [Header("Landing (hold C to roll)")]
        [Tooltip("Falls from this many blocks or more can be rolled.")]
        [SerializeField] float rollFall = 2.4f;
        [Tooltip("Falls from this many blocks or more make Wick stumble unless rolled.")]
        [SerializeField] float hardFall = 3.8f;
        [SerializeField] float rollSpeed = 7f;
        [SerializeField] float rollTime = 0.5f;
        [SerializeField] float stumbleTime = 0.4f;

        const float SlideEndSpeed = 3f, GrabFloor = 0.75f;

        static readonly int SlideStartState = Animator.StringToHash("Slide Start");
        static readonly int SlideState = Animator.StringToHash("Slide");
        static readonly int SlideExitState = Animator.StringToHash("Slide Exit");

        public event Action Grabbed, Climbed, Slid, Rolled;

        Mode mode;
        float modeTime, crouchPressedTime = -1f, nextGrabTime, nextSlideTime, stumbleUntil, currentSlide, lowPose, armPose, tuckPose;
        float slideClock, scootPhase, scootPose, flatPose, slideTurn;
        bool crouchHeld;
        Vector3 moveDirection, ledgeNormal, ledgeEdge, hangPoint, standPoint, climbStart, lastSlideDirection;
        Transform upperArmL, upperArmR, lowerArmL, lowerArmR, upperLegL, upperLegR, lowerLegL, lowerLegR, spineBone, headBone;

        public bool IsSliding => mode == Mode.Slide;
        bool OnLedge => mode == Mode.Hang || mode == Mode.Climb;
        int SolidMask => ~(1 << gameObject.layer);

        /// <summary>0 standing, 1 fully down in a slide. The camera lowers with it.</summary>
        public float LowPose => lowPose;

        /// <summary>Extra body rotation for WickFeel to apply: leaning back in a slide, spinning in a roll.</summary>
        public float BodyPitch => mode == Mode.Roll
            ? Mathf.SmoothStep(0f, 360f, modeTime / rollTime)
            : 14f * glidePose * Mathf.InverseLerp(0f, glideSpeed, glideSpeedNow) + SwimBodyPitch;
        /// <summary>Turns the body across the direction of travel in a slide: feet to one side, face still ahead.</summary>
        public float BodyYaw => mode == Mode.Roll ? 0f : (slideAngle + slideTurn * 12f) * Mathf.SmoothStep(0f, 1f, lowPose);
        /// <summary>Banks into turns while sliding and rocks from side to side while scooting.</summary>
        public float BodyRoll => mode == Mode.Roll ? 0f : -20f * glideBank * glidePose + lowPose * Mathf.Lerp(Mathf.Sin(slideClock * 7.5f) * 3.5f - slideTurn * 14f, Mathf.Sin(scootPhase) * 8f, scootPose);
        public float BodyLift => mode == Mode.Roll ? 0f : 0.07f * flatPose * lowPose + 0.24f * armPose + SwimBob;
        /// <summary>Wick has short arms, so the body hugs the wall to get both hands on the edge.</summary>
        public float BodyForward => 0.12f * armPose;
        public float BodyPivot => mode == Mode.Roll ? 0.55f : SailHeight * glidePose + 0.95f * swimPose; // hangs from the sail, or lies level with the surface

        void FindBones()
        {
            Transform[] all = animator.GetComponentsInChildren<Transform>(true);
            Transform Bone(string boneName) => all.First(t => t.name == boneName);
            upperArmL = Bone("upperarm.l"); upperArmR = Bone("upperarm.r");
            lowerArmL = Bone("lowerarm.l"); lowerArmR = Bone("lowerarm.r");
            upperLegL = Bone("upperleg.l"); upperLegR = Bone("upperleg.r");
            lowerLegL = Bone("lowerleg.l"); lowerLegR = Bone("lowerleg.r");
            headBone = Bone("head");
            spineBone = Bone("spine");
        }

        // ---------------------------------------------------------------- lantern and cape

        const float VanishTime = 0.16f, ReturnTime = 0.4f;
        static readonly int DissolveId = Shader.PropertyToID("_Dissolve");

        /// <summary>Things that dissolve together. They get their own materials, so the rest of Wick is left alone.</summary>
        class Gear
        {
            readonly Renderer[] parts;
            readonly Dictionary<Material, Material> materials = new Dictionary<Material, Material>();
            public float Gone = 1f; // forms once at the start, which also prepares the effect before it is needed

            public Gear(Transform root)
            {
                parts = root.GetComponentsInChildren<Renderer>();
                foreach (Renderer part in parts) part.sharedMaterials = part.sharedMaterials.Select(original =>
                {
                    if (!materials.TryGetValue(original, out Material copy)) materials[original] = copy = new Material(original);
                    return copy;
                }).ToArray();
            }

            public void Fade(bool hide, float dt)
            {
                float next = Mathf.MoveTowards(Gone, hide ? 1f : 0f, dt / (hide ? VanishTime : ReturnTime));
                if (next == Gone) return;
                Gone = next;
                foreach (Material material in materials.Values)
                {
                    material.SetFloat(DissolveId, Gone);
                    // The effect is only compiled in while it is playing.
                    if (Gone > 0f) material.EnableKeyword("_DISSOLVE"); else material.DisableKeyword("_DISSOLVE");
                }
                foreach (Renderer part in parts) part.enabled = Gone < 1f;
            }

            public void Release()
            {
                foreach (Material copy in materials.Values) Destroy(copy);
            }
        }

        Gear lanternGear, capeGear;
        float lampLevel = 1f;

        void FindGear()
        {
            lanternGear = new Gear(lantern);
            capeGear = new Gear(cape);
        }

        void OnDestroy()
        {
            lanternGear?.Release();
            capeGear?.Release();
        }

        /// <summary>Dissolves the lantern and cape during climbs, slides and rolls, and rebuilds them once Wick is upright.</summary>
        void UpdateGear(float dt)
        {
            bool busy = (mode != Mode.Free && mode != Mode.Glide) || lowPose > 0.3f || armPose > 0.3f || tuckPose > 0.3f;
            capeGear.Fade(busy, dt);
            // Under the glider the lantern is the flame that carries Wick, so it always comes along there.
            lanternGear.Fade(busy || LanternBurns || LanternAway && mode != Mode.Glide, LanternBurns ? dt * 3f : dt);
            lampLevel = Mathf.MoveTowards(lampLevel, LanternAway && mode != Mode.Glide ? 0f : 1f, dt * 3f);
        }

        void SetMode(Mode next)
        {
            mode = next;
            modeTime = 0f;
        }

        void ResetMoves()
        {
            SetMode(Mode.Free);
            SetCapsule(playerHeight);
            stumbleUntil = 0f;
        }

        bool CanStand()
        {
            float r = playerRadius * 0.9f;
            Vector3 feet = transform.position;
            return !Physics.CheckCapsule(feet + Vector3.up * (r + 0.08f), feet + Vector3.up * (playerHeight - r), r, SolidMask, QueryTriggerInteraction.Ignore);
        }

        // ---------------------------------------------------------------- slide and roll

        /// <summary>Lets a slide, roll or stumble replace the walking velocity. Does nothing during normal movement.</summary>
        void SteerMoves(ref Vector3 target, ref bool jump, bool grounded, float dt)
        {
            modeTime += dt;
            if (mode == Mode.Swim) return; // UpdateSwim has steered already

            if (mode == Mode.Glide)
            {
                SteerGlide(ref target, dt);
                return;
            }

            if (mode == Mode.Free)
            {
                if (Time.time < stumbleUntil) target *= 0.3f;
                bool wantsSlide = Time.time - crouchPressedTime < 0.2f && Time.time >= nextSlideTime;
                if (wantsSlide && grounded && actualSpeed > walkSpeed + 0.6f) StartSlide();
                else return;
            }

            if (mode == Mode.Roll)
            {
                jump = false;
                planarVelocity = target = moveDirection * rollSpeed;
                if (modeTime >= rollTime) EndLowMove(rollSpeed);
                return;
            }

            // Slide: strong at first, then friction wins. Steering is gentle.
            bool roof = !CanStand();
            if (roof) jump = false;
            currentSlide -= slideFriction * dt;
            if (modeTime > 0.1f && actualSpeed < currentSlide * 0.3f) currentSlide = 0f; // ran into something
            if (target.sqrMagnitude > 0.01f)
                moveDirection = Vector3.RotateTowards(moveDirection, target.normalized, (currentSlide > SlideEndSpeed ? 1.6f : 12f) * dt, 0f);

            bool finished = currentSlide < SlideEndSpeed || (!crouchHeld && modeTime > 0.3f) || Time.time - lastGroundedTime > 0.35f;
            if (jump || (finished && !roof))
            {
                EndLowMove(Mathf.Max(currentSlide, 0f));
                return;
            }
            // No room to stand up: crawl until there is.
            float speed = currentSlide >= SlideEndSpeed ? currentSlide : target.sqrMagnitude > 0.01f ? crawlSpeed : 0f;
            planarVelocity = target = moveDirection * speed;
        }

        void StartSlide()
        {
            SetMode(Mode.Slide);
            moveDirection = planarVelocity.normalized;
            currentSlide = slideSpeed;
            lastSlideDirection = moveDirection;
            slideClock = scootPhase = scootPose = slideTurn = 0f;
            crouchPressedTime = -1f;
            SetCapsule(slideHeight);
            inAirPose = true;
            animator.CrossFadeInFixedTime(SlideStartState, 0.06f);
            Slid?.Invoke();
        }

        void EndLowMove(float speed)
        {
            if (!CanStand())
            {
                // A roll that ends under a low ceiling carries on as a crawl.
                if (mode != Mode.Slide) animator.CrossFadeInFixedTime(SlideState, 0.1f);
                SetMode(Mode.Slide);
                currentSlide = 0f;
                lastSlideDirection = moveDirection;
                return;
            }
            if (mode == Mode.Slide && body.isGrounded)
            {
                inAirPose = false;
                animator.CrossFadeInFixedTime(SlideExitState, 0.08f);
            }
            SetMode(Mode.Free);
            SetCapsule(playerHeight);
            planarVelocity = moveDirection * speed;
            nextSlideTime = Time.time + 0.3f;
        }

        void TouchDown(float fallSpeed, Vector3 target)
        {
            if (crouchHeld) crouchPressedTime = Time.time; // holding C while running lands straight into a slide
            float blocks = fallSpeed * fallSpeed / (2f * FallGravity);
            bool asked = Time.time - crouchPressedTime < 0.3f;
            bool moving = target.sqrMagnitude > 0.01f || planarVelocity.sqrMagnitude > 1f;

            if (asked && moving && blocks >= rollFall)
            {
                SetMode(Mode.Roll);
                moveDirection = (target.sqrMagnitude > 0.01f ? target : planarVelocity).normalized;
                transform.rotation = Quaternion.LookRotation(moveDirection);
                crouchPressedTime = -1f;
                SetCapsule(slideHeight);
                inAirPose = true;
                animator.CrossFadeInFixedTime(AirState, 0.06f);
                Rolled?.Invoke();
            }
            else if (blocks >= hardFall)
            {
                stumbleUntil = Time.time + stumbleTime;
                planarVelocity *= 0.3f;
            }
        }

        // ---------------------------------------------------------------- ledges

        /// <param name="lift">Extra reach, for a swimmer who floats lower than someone jumping.</param>
        bool TryGrab(Vector3 target, float lift = 0f)
        {
            if (target.sqrMagnitude < 0.01f || Time.time < nextGrabTime) return false;
            if (mode != Mode.Free && mode != Mode.Glide && (mode != Mode.Swim || lift <= 0f)) return false;
            Vector3 direction = target.normalized, feet = transform.position + Vector3.up * lift;

            if (!Physics.Raycast(feet + Vector3.up * GrabFloor, direction, out RaycastHit wall, playerRadius + 0.3f, SolidMask, QueryTriggerInteraction.Ignore)) return false;
            Vector3 normal = wall.normal;
            if (Mathf.Abs(normal.y) > 0.3f || Vector3.Dot(direction, -normal) < 0.5f) return false;
            normal = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;

            // Look down onto the top of the wall. A taller wall gives no hit, because the ray starts inside it.
            Vector3 above = wall.point - normal * 0.12f;
            above.y = feet.y + grabReach;
            if (!Physics.Raycast(above, Vector3.down, out RaycastHit top, grabReach - GrabFloor + 0.02f, SolidMask, QueryTriggerInteraction.Ignore) || top.normal.y < 0.9f) return false;

            Vector3 edge = new Vector3(wall.point.x, top.point.y, wall.point.z);
            Vector3 stand = edge - normal * (playerRadius + 0.06f) + Vector3.up * 0.04f;
            Vector3 hang = edge + normal * (playerRadius + 0.04f) + Vector3.down * grabReach;
            Vector3 over = new Vector3(hang.x, stand.y, hang.z);
            if (!RoomAt(stand) || !RoomAt(over)) return false;

            if (mode == Mode.Glide) EndGlide();
            ledgeNormal = normal;
            ledgeEdge = edge;
            hangPoint = hang;
            standPoint = stand;
            planarVelocity = Velocity = Vector3.zero;
            verticalSpeed = actualSpeed = 0f;
            jumping = false;
            body.enabled = false; // the climb follows its own checked path
            SetMode(Mode.Hang);
            inAirPose = true;
            animator.CrossFadeInFixedTime(AirState, 0.08f);
            Grabbed?.Invoke();
            return true;
        }

        bool RoomAt(Vector3 feet)
        {
            float r = playerRadius * 0.9f;
            return !Physics.CheckCapsule(feet + Vector3.up * (r + 0.04f), feet + Vector3.up * (playerHeight - r), r, SolidMask, QueryTriggerInteraction.Ignore);
        }

        void MoveOnLedge(Vector3 target, bool jump)
        {
            float dt = Time.deltaTime;
            modeTime += dt;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(-ledgeNormal), 1f - Mathf.Exp(-20f * dt));

            if (mode == Mode.Hang)
            {
                transform.position = Vector3.Lerp(transform.position, hangPoint, 1f - Mathf.Exp(-25f * dt));
                if (modeTime < 0.12f) return;

                float toward = target.sqrMagnitude > 0.01f ? Vector3.Dot(target.normalized, -ledgeNormal) : 0f;
                if (crouchHeld || toward < -0.4f)
                {
                    body.enabled = true;
                    SetMode(Mode.Free);
                    nextGrabTime = Time.time + 0.4f;
                }
                else if (jump || toward > 0.4f)
                {
                    climbStart = transform.position;
                    SetMode(Mode.Climb);
                    Climbed?.Invoke();
                }
                return;
            }

            // Pull straight up first, then step in over the edge.
            float k = Mathf.Clamp01(modeTime / climbTime);
            float rise = Mathf.SmoothStep(0f, 1f, k / 0.65f), inward = Mathf.SmoothStep(0f, 1f, (k - 0.5f) / 0.5f);
            Vector3 p = Vector3.Lerp(climbStart, standPoint, inward);
            p.y = Mathf.Lerp(climbStart.y, standPoint.y, rise);
            transform.position = p;
            if (k < 1f) return;

            body.enabled = true;
            SetMode(Mode.Free);
            jumpPressedTime = -1f;
            planarVelocity = Vector3.Dot(target, -ledgeNormal) > 0f ? -ledgeNormal * walkSpeed * 0.8f : Vector3.zero;
        }

        // ---------------------------------------------------------------- body poses

        /// <summary>Bends arms and legs on top of the animation, because the character pack has no climb or slide.</summary>
        void PoseMoves(float dt)
        {
            bool pulling = mode == Mode.Hang || (mode == Mode.Climb && modeTime < climbTime * 0.7f);
            lowPose = Mathf.MoveTowards(lowPose, mode == Mode.Slide ? 1f : 0f, dt * (mode == Mode.Slide ? 7f : 4.5f)); // quicker down than up
            armPose = Mathf.MoveTowards(armPose, pulling ? 1f : 0f, dt * 12f);
            tuckPose = Mathf.MoveTowards(tuckPose, mode == Mode.Roll && modeTime < rollTime * 0.75f ? 1f : mode == Mode.Climb ? 0.6f : 0f, dt * 10f);

            Vector3 f = visual.forward, u = visual.up, r = visual.right;
            if (armPose > 0f)
            {
                Reach(upperArmL, lowerArmL, ledgeEdge - transform.right * 0.27f, armPose);
                Reach(upperArmR, lowerArmR, ledgeEdge + transform.right * 0.27f, armPose);
            }
            if (tuckPose > 0f)
            {
                Aim(upperLegL, f + u * 0.35f, tuckPose); Aim(upperLegR, f + u * 0.35f, tuckPose);
                Aim(lowerLegL, -u - f * 0.5f, tuckPose); Aim(lowerLegR, -u - f * 0.5f, tuckPose);
                if (mode == Mode.Roll)
                {
                    Aim(upperArmL, f - u * 0.4f, tuckPose); Aim(upperArmR, f - u * 0.4f, tuckPose);
                }
            }
            if (mode == Mode.Slide) UpdateSlideMotion(dt);
            if (lowPose > 0f && mode != Mode.Roll) PoseSlide(Mathf.SmoothStep(0f, 1f, lowPose));
        }

        void UpdateSlideMotion(float dt)
        {
            slideClock += dt;
            scootPhase += actualSpeed * dt * 4.5f;
            scootPose = Mathf.MoveTowards(scootPose, currentSlide < SlideEndSpeed ? 1f : 0f, dt * 6f);

            // Lie flatter when there is a low ceiling here or just ahead.
            Vector3 chest = transform.position + Vector3.up * 0.4f;
            bool low = Physics.Raycast(chest, Vector3.up, 1.1f, SolidMask, QueryTriggerInteraction.Ignore)
                || Physics.Raycast(chest + moveDirection * 1.1f, Vector3.up, 1.1f, SolidMask, QueryTriggerInteraction.Ignore);
            flatPose = Mathf.MoveTowards(flatPose, low ? 1f : 0f, dt * 9f);

            float turn = Vector3.SignedAngle(lastSlideDirection, moveDirection, Vector3.up) / Mathf.Max(dt, 0.001f);
            lastSlideDirection = moveDirection;
            slideTurn = Mathf.Lerp(slideTurn, Mathf.Clamp(turn / 90f, -1f, 1f), 1f - Mathf.Exp(-10f * dt));
        }

        /// <summary>
        /// Adds life on top of the sideways slide animation. The left arm is the support and bounces along the
        /// ground, the lantern arm swings for balance. In a tunnel, arm and legs push in turn.
        /// </summary>
        void PoseSlide(float weight)
        {
            Vector3 f = visual.forward, r = visual.right;
            float fast = Mathf.Sin(slideClock * 19f), slow = Mathf.Sin(slideClock * 8f), slow2 = Mathf.Sin(slideClock * 6.3f + 1.2f);
            float toss = 1f - Mathf.SmoothStep(0f, 1f, slideClock / 0.35f);
            float push = Mathf.Sin(scootPhase) * scootPose, glide = 1f - scootPose;

            // Lie flatter under a low ceiling; the support arm folds with it.
            Turn(spineBone, r, -24f * flatPose * weight);
            Turn(upperArmL, r, 24f * flatPose * weight);
            Turn(upperArmR, f, (22f * slow * glide + 45f * toss + 14f * slideTurn) * weight);
            Turn(upperArmR, r, (20f * slow2 * glide - 28f * push) * weight);
            Turn(upperArmR, r, 62f * flatPose * weight); // lantern forward and down under a low ceiling
            Turn(lowerArmR, r, 18f * slow * weight);
            Turn(upperArmL, r, (4f * fast * glide + 30f * push) * weight);
            Turn(lowerArmL, r, 5f * fast * glide * weight);

            Turn(upperLegL, r, (2.5f * fast * glide - 24f * push) * weight);
            Turn(upperLegR, r, (3f * slow * glide + 24f * push) * weight);
            Turn(lowerLegL, r, (3f * slow2 * glide + 20f * push) * weight);
            Turn(lowerLegR, r, (2f * fast * glide - 20f * push) * weight);
            Turn(headBone, f, (3f * slow - 8f * slideTurn) * weight);
            Turn(headBone, Vector3.up, -0.6f * BodyYaw);
        }

        static void Turn(Transform bone, Vector3 axis, float degrees) =>
            bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;

        static void Reach(Transform upper, Transform lower, Vector3 hand, float weight)
        {
            Aim(upper, hand - upper.position, weight);
            Aim(lower, hand - lower.position, weight);
        }

        // This rig's bones point along their own up axis.
        static void Aim(Transform bone, Vector3 direction, float weight) =>
            bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(bone.up, direction), weight) * bone.rotation;
    }
}
