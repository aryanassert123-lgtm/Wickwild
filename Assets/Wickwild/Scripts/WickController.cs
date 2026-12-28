using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Wickwild
{
    /// <summary>Walks, runs and jumps Wick relative to the camera, and drives the animator.</summary>
    [RequireComponent(typeof(CharacterController))]
    public partial class WickController : MonoBehaviour
    {
        public const float DefaultHeight = 1.65f;

        [Header("Size (1 unit = 1 block)")]
        [SerializeField, Range(1f, 1.9f)] float playerHeight = DefaultHeight;
        [SerializeField, Range(0.2f, 0.45f)] float playerRadius = 0.34f;

        [Header("Steps and Jump (in blocks)")]
        [Tooltip("Walked up without jumping. Keep below 1 so a full block needs a jump.")]
        [SerializeField, Range(0.1f, 0.6f)] float stepHeight = 0.55f;
        [Tooltip("Highest point of the feet. 1.3 clears one block with a little to spare, never two.")]
        [SerializeField, Range(0.5f, 3f)] float jumpHeight = 1.3f;
        [Tooltip("Seconds from take-off to the highest point. Gravity is worked out from this.")]
        [SerializeField, Range(0.2f, 0.7f)] float riseTime = 0.34f;
        [Tooltip("Falling is this much stronger than rising, so jumps feel weighty and not floaty.")]
        [SerializeField, Range(1f, 2f)] float fallMultiplier = 1.25f;
        [Tooltip("Hop up single blocks automatically while walking into them.")]
        [SerializeField] bool autoHop = false;

        [Header("Movement (blocks per second)")]
        [SerializeField] float walkSpeed = 4f;
        [SerializeField] float runSpeed = 6f;
        [SerializeField] float groundAcceleration = 36f;
        [SerializeField] float airAcceleration = 14f;
        [SerializeField] float maxFallSpeed = 30f;
        [SerializeField] float turnSpeed = 14f;
        [SerializeField] float fallLimit = -14f;

        const float ForgiveTime = 0.12f; // late or early jump presses that still count

        [Header("Body")]
        [SerializeField] Transform visual;
        [SerializeField] Animator animator;
        [SerializeField] Transform cape;
        [SerializeField] Transform lantern;

        [Header("Lamp Light")]
        [SerializeField] Transform lampPoint;
        [SerializeField] Color lampColor = new Color(1f, 0.72f, 0.36f);
        [SerializeField] float lampRange = 5.5f;

        static readonly int LampId = Shader.PropertyToID("_WickLamp");
        static readonly int LampColorId = Shader.PropertyToID("_WickLampColor");

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int MoveState = Animator.StringToHash("Move");
        static readonly int JumpState = Animator.StringToHash("Jump Start");
        static readonly int AirState = Animator.StringToHash("Air");
        static readonly int LandState = Animator.StringToHash("Land");

        float RiseGravity => 2f * jumpHeight / (riseTime * riseTime);
        float FallGravity => RiseGravity * fallMultiplier;

        /// <summary>Seconds in the air for a jump on flat ground.</summary>
        public float JumpTime => riseTime + Mathf.Sqrt(2f * jumpHeight / FallGravity);
        /// <summary>How far a flat jump carries, in blocks.</summary>
        public float WalkJumpDistance => JumpTime * walkSpeed;
        public float RunJumpDistance => JumpTime * runSpeed;

        /// <summary>Raised at take-off, and on touchdown with the falling speed. Effects listen to these.</summary>
        public event Action Jumped;
        /// <summary>Wick appeared somewhere: at the start, after falling off, or behind a portal.</summary>
        public event Action Spawned;
        public Transform Cape => cape;
        public event Action<float> Landed;
        /// <summary>Fell out of the world and was brought back.</summary>
        public event Action Rescued;
        /// <summary>The run key is held while walking, whether or not there is breath for it.</summary>
        public bool WantsToRun { get; private set; }
        public WickVitals Vitals => vitals;
        /// <summary>How many blocks a fall with this speed at the end was.</summary>
        public float BlocksFallen(float speed) => speed * speed / (2f * FallGravity);
        /// <summary>Appears at a place, woven together from light.</summary>
        public void Return(Vector3 place) => PutAt(place);
        WickVitals vitals;

        /// <summary>Real horizontal velocity; zero when pushing against a wall.</summary>
        public Vector3 Velocity { get; private set; }
        public bool IsGrounded => !OnLedge && mode != Mode.Swim && body.isGrounded && !jumping;
        public float WalkSpeed => walkSpeed;
        public float RunSpeed => runSpeed;
        public float Radius => playerRadius;

        CharacterController body;
        BlockWorld world;
        Transform view;
        Vector3 planarVelocity, lastLanternPosition;
        Quaternion capeRest;
        Vector2 lanternSwing, lanternSwingSpeed;
        float verticalSpeed, lastGroundedTime = -1f, jumpPressedTime = -1f, visualY, actualSpeed, airTime, animatedSpeed, capeLift;
        bool inAirPose, jumping;

        /// <summary>Feet height with one-block steps smoothed out; the camera follows this.</summary>
        public float SmoothedHeight => visualY;

        void Awake()
        {
            body = GetComponent<CharacterController>();
            ApplySize();
            FindBones();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // coming back on screen would reset the posed bones for a frame
            world = FindAnyObjectByType<BlockWorld>();
            view = Camera.main.transform;
            capeRest = cape.localRotation;
            lastLanternPosition = lantern.position;
            FindGear();
            vitals = WickVitals.Of(this);
        }

        void OnValidate()
        {
            body = GetComponent<CharacterController>();
            ApplySize();
        }

        void ApplySize()
        {
            // The controller floats its skin width above the ground, so take that off the capsule.
            body.skinWidth = 0.03f;
            body.radius = playerRadius;
            body.minMoveDistance = 0f; // otherwise tiny moves at high frame rates lose ground contact
            SetCapsule(playerHeight);
        }

        void SetCapsule(float height)
        {
            body.height = height - body.skinWidth * 2f;
            body.center = new Vector3(0f, height * 0.5f, 0f);
            body.stepOffset = Mathf.Min(stepHeight, body.height);
        }

        void Start()
        {
            Vector3 place = world.StartPoint;
            PutAt(place);
            world.LastGround = place;
        }

        void OnDisable() => Shader.SetGlobalVector(LampId, Vector4.zero);

        void Respawn() => PutAt(world.SpawnPoint);

        void PutAt(Vector3 place)
        {
            // A CharacterController overwrites direct position changes while it is enabled.
            body.enabled = false;
            transform.position = place;
            body.enabled = true;
            ResetMoves();
            planarVelocity = Vector3.zero;
            verticalSpeed = 0f;
            jumping = false;
            visualY = transform.position.y;
            lanternGear.Gone = capeGear.Gone = 1f; // the lantern and cape form again
            Spawned?.Invoke();
        }

        void Update()
        {
            if (!world.ReadyAt(transform.position)) return; // the ground is still being made: wait instead of falling through
            ReadInput(out Vector2 move, out bool run, out bool jump, out bool crouch);
            WantsToRun = run && move.sqrMagnitude > 0.01f;
            if (vitals.Dead || GameMenu.Open) { move = Vector2.zero; run = jump = crouch = false; }
            else if (!vitals.MayRun) run = false; // out of breath: Wick walks until there is enough again
            if (crouch && !crouchHeld) crouchPressedTime = Time.time;
            crouchHeld = crouch;
            if (Flying) Fly(move, run, jump, crouch, Time.deltaTime);
            else Move(move, run, jump);
            ReadLanternKey();
            Animate();
            bool goBack = !vitals.Dead && !GameMenu.Open && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
            if (goBack) Respawn();
            else if (transform.position.y < fallLimit)
            {
                PutAt(world.RescuePoint);
                Rescued?.Invoke();
            }
            else if (IsGrounded && actualSpeed < 8f) RememberGround();
        }

        /// <summary>Only the middle of a firm block counts, so a rescue never puts Wick on a crumbling edge.</summary>
        void RememberGround()
        {
            if (!world.Endless) return;
            Vector3 p = transform.position;
            if (world.SolidAt(world.CellAt(p + Vector3.down * 0.3f))) world.LastGround = p;
        }

        static void ReadInput(out Vector2 move, out bool run, out bool jump, out bool crouch)
        {
            move = Vector2.zero;
            run = jump = crouch = false;

            Keyboard k = Keyboard.current;
            if (k != null)
            {
                if (k.wKey.isPressed || k.upArrowKey.isPressed) move.y += 1;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) move.y -= 1;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) move.x += 1;
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) move.x -= 1;
                run = k.leftShiftKey.isPressed;
                crouch = k.cKey.isPressed;
                jump = k.spaceKey.isPressed; // holding keeps jumping, handy on hills
            }
            Gamepad g = Gamepad.current;
            if (g != null)
            {
                move += g.leftStick.ReadValue();
                run |= g.leftTrigger.isPressed;
                jump |= g.buttonSouth.isPressed;
                crouch |= g.buttonEast.isPressed;
            }
            move = Vector2.ClampMagnitude(move, 1f);
        }

        void Move(Vector2 input, bool run, bool jump)
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(view.right, Vector3.up).normalized;
            Vector3 target = (forward * input.y + right * input.x) * (run ? runSpeed : walkSpeed);
            wantedStep = target;

            if (OnLedge)
            {
                MoveOnLedge(target, jump);
                return;
            }

            bool grounded = body.isGrounded && !jumping && mode != Mode.Swim;
            UpdateGlideInput(ref jump, grounded);
            if (UpdateSwim(ref target, ref jump, dt)) return;
            if (mode == Mode.Swim) grounded = false;
            SteerMoves(ref target, ref jump, grounded, dt);
            planarVelocity = Vector3.MoveTowards(planarVelocity, target, (grounded ? groundAcceleration : Time.time < tossedUntil ? 5f : airAcceleration) * dt);

            if (target.sqrMagnitude > 0.01f)
            {
                Quaternion facing = Quaternion.LookRotation(target);
                transform.rotation = Quaternion.Slerp(transform.rotation, facing, 1f - Mathf.Exp(-turnSpeed * dt));
            }

            if (grounded)
            {
                lastGroundedTime = Time.time;
                verticalSpeed = 0f;
            }
            if (jump || (autoHop && grounded && BlockAhead(target))) jumpPressedTime = Time.time;

            if (Time.time - jumpPressedTime < ForgiveTime && Time.time - lastGroundedTime < ForgiveTime)
            {
                verticalSpeed = RiseGravity * riseTime;
                jumpPressedTime = lastGroundedTime = -1f;
                jumping = true;
                grounded = false;
                inAirPose = true;
                animator.CrossFadeInFixedTime(JumpState, 0.05f, 0, 0.2f); // skip the wind-up: the jump is instant
                Jumped?.Invoke();
            }

            // Average speed over the frame gives the same jump height at 20 FPS and 200 FPS.
            float gravity = verticalSpeed > 0f ? RiseGravity : FallGravity;
            float nextSpeed = Mathf.Max(verticalSpeed - gravity * dt, -maxFallSpeed);
            if (mode == Mode.Glide) nextSpeed = GlideVertical(dt);
            if (mode == Mode.Swim) nextSpeed = SwimVertical(dt);
            float rise = (verticalSpeed + nextSpeed) * 0.5f * dt;
            // A steady push keeps contact with the ground without speeding up the next fall.
            if (grounded) rise = -Mathf.Max(0.02f, planarVelocity.magnitude * dt * 0.5f);

            // Stepping up lifts the capsule, which would bump a sliding Wick into a low ceiling.
            body.stepOffset = (grounded && mode == Mode.Free) || mode == Mode.Swim ? stepHeight : 0.05f;
            Vector3 before = transform.position;
            Vector3 carried = Drift(dt) * dt;
            // Animals are solid. This is zero when none is near, so it changes nothing about walking.
            Vector3 kept = Creatures.Around != null ? Creatures.Around.KeepOut(transform.position, planarVelocity * dt + carried, playerRadius, playerHeight, dt) : Vector3.zero;
            kept += Travellers.KeepOut(transform.position, planarVelocity * dt + carried + kept, playerRadius, dt);
            if (TownLife.Active.Count > 0) kept += TownLife.KeepOut(transform.position, planarVelocity * dt + carried + kept, playerRadius, dt);
            CollisionFlags hit = body.Move(planarVelocity * dt + carried + kept + Vector3.up * rise);
            verticalSpeed = grounded ? 0f : nextSpeed;
            if ((hit & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f;
            if (verticalSpeed <= 0f) jumping = false;
            if (!grounded && !jumping && body.isGrounded && mode != Mode.Swim)
            {
                if (mode == Mode.Glide) EndGlide();
                Landed?.Invoke(-nextSpeed);
                TouchDown(-nextSpeed, target);
            }

            Vector3 moved = transform.position - before - carried; // being swept along is not walking
            moved.y = 0f;
            Velocity = moved / dt;
            actualSpeed = Velocity.magnitude; // slower than planarVelocity when pushing a wall

            if (!body.isGrounded && verticalSpeed < 1.5f && Time.time - lastGroundedTime > ForgiveTime) TryGrab(target);
        }

        /// <summary>True when a single block is right in front and there is room to stand on it.</summary>
        bool BlockAhead(Vector3 direction)
        {
            if (direction.sqrMagnitude < 0.01f) return false;
            direction.Normalize();
            int mask = ~(1 << gameObject.layer);
            float reach = playerRadius + 0.3f;
            Vector3 feet = transform.position;
            if (!Physics.Raycast(feet + Vector3.up * (stepHeight + 0.1f), direction, reach, mask, QueryTriggerInteraction.Ignore)) return false;

            Vector3 landing = feet + direction * (reach + 0.1f) + Vector3.up * 1.05f;
            Vector3 top = landing + Vector3.up * (playerHeight - playerRadius);
            return !Physics.CheckCapsule(landing + Vector3.up * playerRadius, top, playerRadius * 0.8f, mask, QueryTriggerInteraction.Ignore);
        }

        void Animate()
        {
            float dt = Time.deltaTime;
            float y = transform.position.y;
            bool onGround = IsGrounded;
            visualY = onGround ? Mathf.Lerp(visualY, y, 1f - Mathf.Exp(-16f * dt)) : Mathf.MoveTowards(visualY, y, 30f * dt);
            visual.position = new Vector3(transform.position.x, visualY, transform.position.z);

            float speed = Mathf.Min(actualSpeed, runSpeed);
            animatedSpeed = Mathf.Lerp(animatedSpeed, speed, 1f - Mathf.Exp(-12f * dt));
            animator.SetFloat(SpeedId, animatedSpeed);

            airTime = onGround ? 0f : airTime + dt;
            EndMoves(dt);
            if (mode != Mode.Free) return; // special moves hold their own pose
            if (InMove) { inAirPose = !onGround; return; }
            if (!inAirPose && airTime > 0.3f)
            {
                // Fell off a ledge. Stepping down a single block is too short to count.
                inAirPose = true;
                animator.CrossFadeInFixedTime(AirState, 0.15f);
            }
            else if (inAirPose && onGround)
            {
                // Land properly when standing; keep the legs moving when running.
                inAirPose = false;
                animator.CrossFadeInFixedTime(speed > 1.5f ? MoveState : LandState, speed > 1.5f ? 0.12f : 0.05f);
            }
        }

        // After the animator has posed the skeleton.
        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            PoseMoves(dt);
            PoseGlide(dt);
            PoseSwim(dt);
            PoseReach(dt);
            PoseFight(dt);
            UpdateGear(dt);

            float lift = Mathf.Clamp(animatedSpeed * 5f - verticalSpeed * (IsGrounded ? 0f : 2.5f), 0f, 55f);
            capeLift = Mathf.Lerp(capeLift, lift, 1f - Mathf.Exp(-7f * dt));
            float flutter = Mathf.Sin(Time.time * (3f + animatedSpeed)) * (1f + animatedSpeed * 0.5f);
            cape.localRotation = Quaternion.Euler(capeLift + flutter + Mathf.Abs(capeSwirl) * 0.7f, 0f, capeSwirl) * capeRest;

            // The lantern hangs from the hand and swings like a small damped pendulum.
            Vector3 velocity = Vector3.ClampMagnitude((lantern.position - lastLanternPosition) / dt, 12f);
            lastLanternPosition = lantern.position;
            Vector3 local = transform.InverseTransformDirection(velocity);
            var target = new Vector2(Mathf.Clamp(local.z * 4f, -35f, 35f), Mathf.Clamp(-local.x * 4f, -25f, 25f));
            target *= 1f - 0.6f * lowPose; // the arm already swings it in a slide
            lanternSwingSpeed += ((target - lanternSwing) * 70f - lanternSwingSpeed * 7f) * dt;
            lanternSwing += lanternSwingSpeed * dt;
            lantern.rotation = transform.rotation * Quaternion.Euler(lanternSwing.x, 0f, lanternSwing.y);

            Vector4 lamp = FlameAt ?? lampPoint.position; // a thrown flame takes the light with it
            lit = Mathf.MoveTowards(lit, Time.time < dousedUntil ? 0.12f : 1f, dt * (Time.time < dousedUntil ? 6f : 1.2f));
            lamp.w = lampLevel <= 0f ? 0f : 1f / (lampRange * Mathf.Lerp(0.6f, 1f, lit * lampLevel) * Mathf.Lerp(1f, 1.5f, DayNight.Night)); // it reaches further at night
            Shader.SetGlobalVector(LampId, lamp);
            Shader.SetGlobalColor(LampColorId, lampColor * (lit * lampLevel * Mathf.Lerp(1f, 0.5f, capeGear.Gone))); // a soft glow stays, for tunnels
        }
    }
}
