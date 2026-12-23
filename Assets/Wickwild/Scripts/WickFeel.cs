using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// Everything that makes moving feel good but never changes where Wick goes:
    /// lean, squash, skids, standing properly on edges, dust, splashes and sounds.
    /// </summary>
    [DefaultExecutionOrder(10)] // after WickController has placed the visual
    [RequireComponent(typeof(WickController))]
    public class WickFeel : MonoBehaviour
    {
        [SerializeField] Transform visual;
        [SerializeField] Animator animator;
        [SerializeField] AudioSource voice;
        [SerializeField] ParticleSystem dust;
        [SerializeField] ParticleSystem drops;
        [SerializeField] ParticleSystem ripples;
        [SerializeField] ParticleSystem bubbles;

        [Header("Strength")]
        [SerializeField, Range(0f, 2f)] float lean = 1f;
        [SerializeField, Range(0f, 2f)] float squash = 1f;
        [SerializeField, Range(0f, 1f)] float volume = 0.5f;

        static readonly int MoveState = Animator.StringToHash("Move");
        const float LeftPlant = 0.19f, RightPlant = 0.69f; // when each foot touches down in the run cycle

        WickController wick;
        BlockWorld world;
        FeelSounds sounds;
        Spring stretch, roll, pitch;
        Vector3 lastVelocity, push, edgeOffset, edgeTarget, edgeCheckedAt;
        float lastPhase, lastSkidTime, lastSplashTime, nextTrailTime, nextRippleTime, nextBubbleTime;
        bool wasWet;

        void Awake()
        {
            wick = GetComponent<WickController>();
            world = FindAnyObjectByType<BlockWorld>();
            sounds = new FeelSounds();
        }

        void OnEnable()
        {
            wick.Jumped += OnJumped;
            wick.Landed += OnLanded;
            wick.Grabbed += OnGrabbed;
            wick.Climbed += OnClimbed;
            wick.Slid += OnSlid;
            wick.Rolled += OnRolled;
            wick.Glided += OnGlided;
            wick.GlideEnded += OnGlideEnded;
            wick.Stroked += OnStroked;
            wick.Poured += OnPoured;
        }

        void OnDisable()
        {
            wick.Jumped -= OnJumped;
            wick.Landed -= OnLanded;
            wick.Grabbed -= OnGrabbed;
            wick.Climbed -= OnClimbed;
            wick.Slid -= OnSlid;
            wick.Rolled -= OnRolled;
            wick.Glided -= OnGlided;
            wick.GlideEnded -= OnGlideEnded;
            wick.Stroked -= OnStroked;
            wick.Poured -= OnPoured;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 velocity = wick.Velocity;
            bool grounded = wick.IsGrounded;
            Vector3 change = Vector3.ClampMagnitude((velocity - lastVelocity) / dt, 40f);
            push = Vector3.Lerp(push, change, 1f - Mathf.Exp(-18f * dt));

            CheckWaterEntry(grounded);
            if (grounded) CheckSkid(velocity, change);
            CheckFootsteps(velocity.magnitude, grounded);
            SlideTrail();
            GlideTrail();
            SwimTrail();
            Bubbles();
            PoseBody(dt, grounded);
            StandOnEdge(dt, velocity, grounded);
            lastVelocity = velocity;
        }

        // ---------------------------------------------------------------- body

        void PoseBody(float dt, bool grounded)
        {
            Vector3 local = transform.InverseTransformDirection(push) * (grounded ? lean : lean * 0.4f);
            float r = roll.Step(dt, 160f, 18f, Mathf.Clamp(-local.x * 0.7f, -13f, 13f));
            float p = pitch.Step(dt, 160f, 18f, Mathf.Clamp(local.z * 0.45f, -14f, 10f));
            Quaternion pose = Quaternion.Euler(p + wick.BodyPitch, wick.BodyYaw, r + wick.BodyRoll);
            visual.localRotation = pose;
            // Rolls turn around the middle of the body instead of the feet.
            Vector3 pivot = Vector3.up * wick.BodyPivot;
            visual.position += Vector3.up * wick.BodyLift + transform.forward * wick.BodyForward + transform.rotation * (pivot - pose * pivot);

            float s = Mathf.Clamp(stretch.Step(dt, 260f, 20f), -0.28f, 0.2f) * squash;
            visual.localScale = new Vector3(1f - s * 0.5f, 1f + s, 1f - s * 0.5f);
        }

        void OnGrabbed()
        {
            stretch.Kick(1.6f);
            Play(sounds.Wood, 0.5f);
        }

        void OnClimbed() => Play(sounds.Moss, 0.6f);

        void OnSlid()
        {
            stretch.Kick(-1.5f);
            Play(sounds.Skid, 0.7f);
        }

        void OnRolled()
        {
            Play(sounds.Jump, 0.6f);
            Play(sounds.Moss, 0.7f);
        }

        void OnGlided()
        {
            stretch.Kick(2.2f);
            Play(sounds.Sail, 0.9f);
        }

        void OnGlideEnded() => Play(sounds.Sail, 0.35f);

        void OnStroked(Vector3 hand)
        {
            float effort = Mathf.InverseLerp(1f, 5f, wick.Velocity.magnitude);
            hand.y = SurfaceY + 0.03f;
            Emit(drops, hand, wick.Velocity * 0.3f + Vector3.up * 1.1f, 2 + Mathf.RoundToInt(effort * 3f), 0.6f + effort * 0.5f, 0.07f, Foam);
            Ripple(hand, 0.7f);
            Play(sounds.Stroke, Mathf.Lerp(0.3f, 0.6f, effort));
        }

        /// <summary>Rings spread from Wick at the surface: slowly while floating, often while swimming.</summary>
        void SwimTrail()
        {
            if (!wick.IsSwimming || wick.WaterDepth > 1.6f || Time.time < nextRippleTime) return;
            float speed = wick.Velocity.magnitude;
            nextRippleTime = Time.time + Mathf.Lerp(0.75f, 0.28f, speed / 4f);
            Vector3 p = transform.position - wick.Velocity * 0.12f;
            p.y = SurfaceY;
            Ripple(p, 1.5f);
            if (speed > 2f) Emit(drops, p - transform.forward * 0.55f, Vector3.up * 0.9f, 3, 0.5f, 0.08f, Foam); // kicking feet
        }

        void OnPoured(Vector3 position, bool poured)
        {
            Emit(drops, position, Vector3.up * (poured ? 1f : 2.2f), 12, 1.3f, 0.09f, Foam);
            Play(poured ? sounds.Pour : sounds.Scoop, 0.8f);
        }

        /// <summary>Breath rises from Wick's mouth in little groups and pops at the surface.</summary>
        void Bubbles()
        {
            if (!wick.IsSubmerged || Time.time < nextBubbleTime) return;
            nextBubbleTime = Time.time + Random.Range(0.12f, 0.55f);
            Vector3 mouth = wick.HeadPosition + transform.forward * 0.3f;
            float toSurface = SurfaceY - mouth.y;
            if (toSurface < 0.1f) return;
            for (int i = Random.Range(1, 4); i > 0; i--)
            {
                float speed = Random.Range(1f, 1.5f);
                bubbles.Emit(new ParticleSystem.EmitParams
                {
                    position = mouth + Random.insideUnitSphere * 0.12f,
                    velocity = new Vector3(Random.Range(-0.15f, 0.15f), speed, Random.Range(-0.15f, 0.15f)) + wick.Velocity * 0.2f,
                    startSize = Random.Range(0.05f, 0.13f), startLifetime = toSurface / speed, startColor = Foam,
                }, 1);
            }
        }

        static readonly Color Foam = new Color(0.9f, 1f, 0.98f);
        float SurfaceY => transform.position.y + wick.WaterDepth;

        void Ripple(Vector3 position, float size) => ripples.Emit(new ParticleSystem.EmitParams
        {
            position = new Vector3(position.x, SurfaceY + 0.05f, position.z), // just clear of the moving surface
            velocity = Vector3.zero, startSize = size, startLifetime = 1.1f, startColor = Foam,
        }, 1);

        /// <summary>Embers drift off the lantern while it holds the sail up.</summary>
        void GlideTrail()
        {
            if (!wick.IsGliding || Time.time < nextTrailTime) return;
            nextTrailTime = Time.time + 0.09f;
            Emit(dust, wick.LanternPosition, wick.Velocity * 0.3f, 1, 0.5f, 0.09f, new Color(1f, 0.78f, 0.32f));
        }

        void SlideTrail()
        {
            if (!wick.IsSliding || !wick.IsGrounded || wick.Velocity.sqrMagnitude < 9f || Time.time < nextTrailTime) return;
            nextTrailTime = Time.time + 0.05f;
            Surface(out Block block, out bool wet);
            if (wet) Splash(2, 2f);
            else Emit(dust, transform.position, wick.Velocity * 0.15f, 2, 0.6f, 0.15f, DustColor(block));
        }

        void OnJumped()
        {
            stretch.Kick(2.6f);
            Surface(out Block block, out bool wet);
            if (wet) Splash(6, 2.2f); else Puff(block, 5, 1.1f, 0.15f);
            Play(sounds.Jump, 0.45f);
        }

        void OnLanded(float fallSpeed)
        {
            float force = Mathf.InverseLerp(3f, 18f, fallSpeed);
            if (force <= 0f) return;
            stretch.Speed = Mathf.Min(stretch.Speed, 0f);
            stretch.Kick(-Mathf.Lerp(1.5f, 7f, force));

            Surface(out Block block, out bool wet);
            if (wet)
            {
                if (Time.time - lastSplashTime < 0.6f) return;
                Splash(Mathf.RoundToInt(Mathf.Lerp(8, 22, force)), Mathf.Lerp(2f, 4.5f, force));
                Play(sounds.Splash, Mathf.Lerp(0.5f, 1f, force));
                return;
            }
            Puff(block, Mathf.RoundToInt(Mathf.Lerp(5, 18, force)), Mathf.Lerp(1.2f, 3.2f, force), 0.2f);
            Play(sounds.Land, Mathf.Lerp(0.35f, 1f, force));
            Play(StepSound(block), 0.5f);
        }

        /// <summary>Splash when breaking the surface, not when touching the lake bed.</summary>
        void CheckWaterEntry(bool grounded)
        {
            Surface(out _, out bool wet);
            if (wet && !wasWet && !grounded)
            {
                lastSplashTime = Time.time;
                Splash(20, 4f);
                Play(sounds.Splash, 0.9f);
            }
            wasWet = wet;
        }

        void CheckSkid(Vector3 velocity, Vector3 change)
        {
            float speed = lastVelocity.magnitude;
            // Braking hard from a run, by letting go or by turning back.
            if (speed < wick.WalkSpeed + 0.6f || Time.time - lastSkidTime < 0.45f) return;
            if (Vector3.Dot(change, lastVelocity / speed) > -22f || velocity.sqrMagnitude < 0.01f) return;

            lastSkidTime = Time.time;
            Surface(out Block block, out bool wet);
            if (wet) { Splash(8, 2.5f); Play(sounds.Splash, 0.5f); return; }
            Emit(dust, transform.position + lastVelocity / speed * 0.25f, lastVelocity * 0.35f, 7, 0.9f, 0.18f, DustColor(block));
            Play(sounds.Skid, 0.55f);
        }

        /// <summary>
        /// The capsule can rest with most of Wick past a block's edge. While standing still,
        /// slide only the visible body back until both feet are on something.
        /// </summary>
        void StandOnEdge(float dt, Vector3 velocity, bool grounded)
        {
            if (!grounded || velocity.sqrMagnitude > 0.05f)
            {
                edgeTarget = Vector3.zero;
                edgeCheckedAt = Vector3.positiveInfinity;
            }
            else if ((transform.position - edgeCheckedAt).sqrMagnitude > 0.0004f)
            {
                edgeCheckedAt = transform.position;
                edgeTarget = FindFooting();
            }
            edgeOffset = Vector3.Lerp(edgeOffset, edgeTarget, 1f - Mathf.Exp(-10f * dt));
            visual.position += edgeOffset;
        }

        Vector3 FindFooting()
        {
            Vector3 feet = transform.position;
            if (FeetSupported(feet)) return Vector3.zero;

            Vector3 inward = Vector3.zero;
            for (int i = 0; i < 8; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                if (Ground(feet + d * wick.Radius)) inward += d;
            }
            if (inward.sqrMagnitude < 0.01f) return Vector3.zero;
            inward.Normalize();
            for (float reach = 0.08f; reach <= 0.57f; reach += 0.08f)
                if (FeetSupported(feet + inward * reach)) return inward * reach;
            return Vector3.zero;
        }

        bool FeetSupported(Vector3 centre)
        {
            Vector3 side = transform.right * 0.14f, front = transform.forward * 0.12f;
            return Ground(centre + side + front) && Ground(centre + side - front)
                && Ground(centre - side + front) && Ground(centre - side - front);
        }

        bool Ground(Vector3 point) =>
            Physics.Raycast(point + Vector3.up * 0.3f, Vector3.down, 0.45f, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore);

        // ---------------------------------------------------------------- steps, dust and sound

        void CheckFootsteps(float speed, bool grounded)
        {
            AnimatorStateInfo state = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != MoveState) return;
            float phase = Mathf.Repeat(state.normalizedTime, 1f);
            bool step = Crossed(lastPhase, phase, LeftPlant) || Crossed(lastPhase, phase, RightPlant);
            lastPhase = phase;
            if (!step || !grounded || speed < 1f) return;

            bool running = speed > wick.WalkSpeed + 0.6f;
            Surface(out Block block, out bool wet);
            if (wet)
            {
                Splash(running ? 6 : 3, running ? 2.4f : 1.5f);
                Play(sounds.Splash, running ? 0.4f : 0.25f);
                return;
            }
            if (running) Emit(dust, transform.position - transform.forward * 0.15f, -transform.forward * 0.6f, 2, 0.5f, 0.13f, DustColor(block));
            Play(StepSound(block), running ? 0.55f : 0.35f);
        }

        static bool Crossed(float from, float to, float mark) =>
            from <= to ? from < mark && to >= mark : from < mark || to >= mark;

        void Surface(out Block block, out bool wet)
        {
            Vector3 feet = transform.position;
            wet = world.BlockAt(feet + Vector3.up * 0.1f) == Block.Water;
            block = world.BlockAt(feet + Vector3.down * 0.2f);
        }

        public FeelSounds Sounds => sounds;
        public void PlayWarp() => Play(sounds.Warp, 0.8f);
        public void PlayArrive() => Play(sounds.Arrive, 0.6f);
        public void PlaySound(AudioClip clip, float level) => Play(clip, level);
        public void PlayBlock(Block block, float level) => Play(StepSound(block), level);

        AudioClip StepSound(Block block)
        {
            switch (block)
            {
                case Block.Sand: return sounds.Sand;
                case Block.Frost: return sounds.Snow;
                case Block.Crystal: return sounds.Chime;
                default: return block.IsRock() ? sounds.Stone : block.IsWood() ? sounds.Wood : sounds.Moss;
            }
        }

        void Play(AudioClip clip, float level)
        {
            // Small changes in pitch keep repeated steps from sounding like a machine.
            voice.pitch = Random.Range(0.92f, 1.08f);
            voice.PlayOneShot(clip, level * volume * Random.Range(0.85f, 1f));
        }

        Color DustColor(Block block) => Color.Lerp(world.Palette(block), Color.white, 0.45f);

        void Puff(Block block, int count, float speed, float size) =>
            Emit(dust, transform.position, Vector3.zero, count, speed, size, DustColor(block));

        void Splash(int count, float speed)
        {
            // Drops start at the lake's surface, not at the feet on the bottom.
            Vector3 p = transform.position;
            for (int i = 0; i < 4 && world.BlockAt(p + Vector3.up) == Block.Water; i++) p += Vector3.up;
            p.y = wick.WaterDepth > 0f ? SurfaceY : Mathf.Floor(p.y + 0.1f) + 0.8f;
            for (int i = 0; i < count; i++)
            {
                Vector2 around = Random.insideUnitCircle.normalized;
                var out3 = new Vector3(around.x, 0f, around.y);
                Emit(drops, p + out3 * 0.25f, out3 * speed * 0.4f + Vector3.up * speed * Random.Range(0.7f, 1.2f), 1, 0f, 0.09f, new Color(0.85f, 1f, 0.98f));
            }
        }

        static void Emit(ParticleSystem system, Vector3 position, Vector3 drift, int count, float spread, float size, Color color)
        {
            var p = new ParticleSystem.EmitParams { startColor = color };
            for (int i = 0; i < count; i++)
            {
                float angle = (i + Random.value) / count * Mathf.PI * 2f;
                var around = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                p.position = position + around * 0.16f + Vector3.up * 0.06f;
                p.velocity = drift + (around + Vector3.up * Random.Range(0.15f, 0.5f)) * spread;
                p.startSize = size * Random.Range(0.75f, 1.35f);
                p.startLifetime = Random.Range(0.3f, 0.55f);
                system.Emit(p, 1);
            }
        }
    }
}
