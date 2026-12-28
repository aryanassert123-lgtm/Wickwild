using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// Wick's flame and breath. The flame is health: teeth, falls and fire make it smaller, and it grows back when Wick is
    /// left in peace or eats. Breath is stamina: running, sliding and climbing use it. It never stops a jump or a climb,
    /// Wick only has to walk until there is breath again.
    /// </summary>
    [DefaultExecutionOrder(-5)]
    public class WickVitals : MonoBehaviour
    {
        public const float Full = 100f;

        [Header("Flame (health)")]
        [Tooltip("Seconds without harm before the flame grows back.")]
        [SerializeField] float healAfter = 6f;
        [SerializeField] float healSpeed = 3.5f;
        [Tooltip("Falls from more blocks than this hurt.")]
        [SerializeField] float safeFall = 5f;
        [SerializeField] float fallHarm = 6f;

        [Header("Breath (stamina)")]
        [SerializeField] float runCost = 7.5f;
        [SerializeField] float slideCost = 7f, rollCost = 7f, climbCost = 8f, jumpCost = 2.5f;
        [SerializeField] float breatheAfter = 0.7f, breatheSpeed = 24f;
        [Tooltip("Once it is used up, Wick can run again from here on.")]
        [SerializeField, Range(5f, 100f)] float enoughToRun = 30f;

        public float Health { get; private set; } = Full;
        public float Stamina { get; private set; } = Full;
        public bool Exhausted { get; private set; }
        public bool Dead { get; private set; }
        public bool Poisoned => Time.time < poisonUntil;
        public bool Eating => Time.time < eatUntil;
        /// <summary>0 to 1 while eating.</summary>
        public float Bite => Eating ? 1f - (eatUntil - Time.time) / EatTime : 0f;
        public string Cause { get; private set; } = "";
        /// <summary>Where the flame went out last, for the compass.</summary>
        public Vector3? LostAt { get; private set; }

        /// <summary>How much, and where it came from if it came from somewhere.</summary>
        public event Action<float, Vector3?> Hurt;
        public event Action<float> Healed;
        public event Action Tired, Died, Revived;

        /// <summary>For tests of movement: breath is never used up and nothing hurts.</summary>
        public static bool Tireless;

        const float EatTime = 1.1f, Mercy = 0.55f;

        WickController wick;
        WickFeel feel;
        BlockTool tool;
        BlockWorld world;
        SpawnEffect arrival;
        WickCombat combat;
        OrbitCamera orbit;
        float hurtAt = -99f, usedAt = -99f, poisonUntil, nextPoison, eatUntil, nextCrunch, onFire, nextSafe, fallen, sparedUntil;
        int eating = -1;
        bool wasPlaced;
        readonly List<Vector3> safe = new List<Vector3>(); // the way behind, newest last

        /// <summary>Finds it on Wick, or adds it.</summary>
        public static WickVitals Of(Component wick) => wick.TryGetComponent(out WickVitals v) ? v : wick.gameObject.AddComponent<WickVitals>();

        void Awake()
        {
            wick = GetComponent<WickController>();
            feel = GetComponent<WickFeel>();
            tool = GetComponent<BlockTool>();
            arrival = GetComponent<SpawnEffect>();
            world = FindAnyObjectByType<BlockWorld>();
        }

        void OnEnable()
        {
            wick.Landed += OnLanded;
            wick.Slid += OnSlid;
            wick.Rolled += OnRolled;
            wick.Climbed += OnClimbed;
            wick.Jumped += OnJumped;
            wick.Rescued += OnRescued;
        }

        void OnDisable()
        {
            wick.Landed -= OnLanded;
            wick.Slid -= OnSlid;
            wick.Rolled -= OnRolled;
            wick.Climbed -= OnClimbed;
            wick.Jumped -= OnJumped;
            wick.Rescued -= OnRescued;
        }

        void OnSlid() => Use(slideCost);
        void OnClimbed() => Use(climbCost);
        void OnJumped() => Use(jumpCost);
        void OnRolled()
        {
            Use(rollCost);
            fallen *= 0.3f; // a good roll takes most of the blow
        }
        void OnLanded(float speed) => fallen = wick.BlocksFallen(speed);
        void OnRescued() => Harm(12f, null, "Fell into the open sky");

        // ---------------------------------------------------------------- the flame

        /// <summary>Something hurts Wick. Returns false when it did not count.</summary>
        public bool Harm(float amount, Vector3? from, string cause, bool always = false)
        {
            amount *= GameOptions.Harm * (from.HasValue ? Gear.Ward : cause.StartsWith("Fell too") && Gear.Boots > 0 ? 0.5f : 1f);
            if (Dead || Tireless || CheatPanel.God || amount <= 0f || Time.time < sparedUntil || arrival != null && arrival.Playing || Journey.Travelling) return false;
            if (!always && Time.time - hurtAt < Mercy) return false;
            hurtAt = Time.time;
            eatUntil = 0f;
            Health = Mathf.Max(0f, Health - amount);
            Cause = cause;
            float force = Mathf.InverseLerp(2f, 35f, amount);
            feel.PlaySound(feel.Sounds.Hurt, Mathf.Lerp(0.5f, 1f, force));
            if (orbit == null && Camera.main != null) orbit = Camera.main.GetComponent<OrbitCamera>();
            if (orbit != null) orbit.Shake(Mathf.Lerp(0.22f, 0.75f, force));
            Hurt?.Invoke(amount, from);
            if (Health > 0f) return true;
            Dead = true;
            LostAt = transform.position;
            wick.Douse(9999f);
            feel.PlaySound(feel.Sounds.Fade, 1f);
            Died?.Invoke();
            return true;
        }

        public void Poison(float seconds)
        {
            if (GameOptions.Harm <= 0f || Dead) return;
            poisonUntil = Mathf.Max(poisonUntil, Time.time + seconds);
            nextPoison = Time.time + 1f;
        }

        public void Heal(float amount)
        {
            if (Dead || Health >= Full) return;
            Health = Mathf.Min(Full, Health + amount);
            Healed?.Invoke(amount);
        }

        /// <summary>The flame is lit again: a little way back where it was safe, or where the story began. Nothing is lost.</summary>
        public void Revive(bool atStart)
        {
            if (!Dead) return;
            Vector3 place = atStart ? world.SpawnPoint : BehindUs();
            Dead = false;
            Health = Stamina = Full;
            Exhausted = false;
            poisonUntil = onFire = 0f;
            sparedUntil = Time.time + 5f;
            wick.Douse(0f);
            if (Creatures.Around != null) Creatures.Around.Calm();
            wick.Return(place);
            Revived?.Invoke();
        }

        Vector3 BehindUs()
        {
            for (int i = safe.Count - 1; i >= 0; i--)
                if (Vector3.Distance(safe[i], transform.position) > 14f && world.SolidAt(world.CellAt(safe[i] + Vector3.down * 0.4f)) && !world.SolidAt(world.CellAt(safe[i] + Vector3.up * 0.5f))) return safe[i];
            return safe.Count > 0 && world.SolidAt(world.CellAt(safe[0] + Vector3.down * 0.4f)) ? safe[0] : world.RescuePoint;
        }

        // ---------------------------------------------------------------- breath

        void Use(float amount)
        {
            if (Tireless || CheatPanel.God || Dead) return;
            Stamina = Mathf.Max(0f, Stamina - amount);
            usedAt = Time.time;
            if (Stamina > 0f || Exhausted) return;
            Exhausted = true;
            feel.PlaySound(feel.Sounds.Pant, 0.8f);
            Tired?.Invoke();
        }

        /// <summary>For a blow. False when Wick is out of breath; then it still counts as used.</summary>
        public bool Spend(float amount)
        {
            if (Exhausted) return false;
            Use(amount);
            return true;
        }

        /// <summary>Sparks of a beaten animal.</summary>
        public void Feed(float flame, float breath)
        {
            if (Dead) return;
            Health = Mathf.Min(Full, Health + flame);
            Stamina = Mathf.Min(Full, Stamina + breath);
        }

        /// <summary>Whether Wick can run now. WickController asks before every step.</summary>
        public bool MayRun => !Exhausted;

        // ---------------------------------------------------------------- food

        /// <summary>How much a plant gives back; 0 when it cannot be eaten.</summary>
        public static float Food(Block plant) => plant switch
        {
            Block.GlowButton => 22f, Block.Flower => 18f, Block.EmberFern => 15f, Block.FrostReed => 12f, Block.Sprig => 5f, Block.TallGrass => 5f, _ => 0f,
        };
        public bool CanEat => !Dead && !Eating && Health < Full - 0.5f && tool.HeldLeft > 0 && Food(tool.Held) > 0f;

        public void Eat()
        {
            if (!CanEat) return;
            eating = tool.ItemIn(tool.Selected);
            eatUntil = Time.time + EatTime;
            nextCrunch = 0f;
        }

        // ---------------------------------------------------------------- every frame

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || Dead) return;

            if (combat == null) combat = WickCombat.Of(this);
            if (combat.JustFell) fallen = 0f; // a star is not hurt by its own fall
            if (fallen > safeFall) Harm((fallen - safeFall) * fallHarm, null, "Fell too far");
            fallen = 0f;

            // ---- breath
            Vector3 v = wick.Velocity;
            bool runs = wick.WantsToRun && !Exhausted && v.magnitude > wick.WalkSpeed * 0.8f && !wick.IsGliding && !wick.IsSliding;
            if (runs) Use(runCost * (Gear.Cloak > 0 ? 0.65f : 1f) * dt);
            else if (Time.time - usedAt > breatheAfter) Stamina = Mathf.Min(Full, Stamina + breatheSpeed * (Exhausted ? 0.8f : 1f) * dt);
            if (Exhausted && Stamina >= enoughToRun) Exhausted = false;

            // ---- flame
            if (Poisoned)
            {
                if (Time.time >= nextPoison) { nextPoison = Time.time + 1f; if (Health > 6f) Harm(2.5f, null, "Stung by a Stingtail", true); }
            }
            else if (Time.time - hurtAt > healAfter && Health < Full) Health = Mathf.Min(Full, Health + healSpeed * dt);

            bool hot = wick.IsGrounded && world.BlockIn(world.CellAt(transform.position + Vector3.down * 0.3f)) == Block.MagmaStone;
            onFire = hot ? onFire + dt : Mathf.Max(0f, onFire - dt * 2f);
            if (hot && onFire > 0.45f && Harm(7f, null, "Burnt on magma")) onFire = 0f;

            if (eating >= 0) Chew();
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.fKey.wasPressedThisFrame && !BlockTool.BagOpen
                || UnityEngine.InputSystem.Gamepad.current != null && UnityEngine.InputSystem.Gamepad.current.buttonWest.wasPressedThisFrame) Eat();

            if (Time.time < nextSafe) return;
            nextSafe = Time.time + 2.5f;
            if (!wick.IsGrounded || hot || Time.time - hurtAt < 6f || safe.Count > 0 && Vector3.Distance(safe[safe.Count - 1], transform.position) < 6f) return;
            safe.Add(transform.position);
            if (safe.Count > 14) safe.RemoveAt(0);
        }

        void Chew()
        {
            if (tool.ItemIn(tool.Selected) != eating || eatUntil <= 0f) { eating = -1; eatUntil = 0f; return; } // changed its mind, or was hurt
            if (Time.time >= nextCrunch) { nextCrunch = Time.time + 0.3f; feel.PlaySound(feel.Sounds.Snip, 0.55f); }
            if (Eating) return;
            float good = Food(tool.Held);
            eating = -1;
            eatUntil = 0f;
            if (!tool.TakeHeld()) return;
            Heal(good);
            feel.PlaySound(feel.Sounds.Heal, 0.7f);
        }

        /// <summary>For tests.</summary>
        public void Set(float health, float stamina)
        {
            Health = Mathf.Clamp(health, 1f, Full);
            Stamina = Mathf.Clamp(stamina, 0f, Full);
            Exhausted = Stamina <= 0f;
            hurtAt = -99f;
        }
    }
}
