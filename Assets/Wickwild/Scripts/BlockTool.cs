using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Wickwild
{
    /// <summary>
    /// Breaking and placing. Wick has no pickaxe: the lantern's light unravels a block, and the pieces fly into the
    /// lantern to be woven into the world again somewhere else.
    /// </summary>
    [DefaultExecutionOrder(20)]
    [RequireComponent(typeof(WickController), typeof(BlockEffects))]
    public class BlockTool : MonoBehaviour
    {
        /// <summary>Everything Wick can carry. Saved worlds count on this order, so only add at the end.</summary>
        public static readonly Block[] Items =
        {
            Block.Moss, Block.Soil, Block.Stone, Block.Sand, Block.Trunk, Block.CoralPuff, Block.GoldPuff, Block.Crystal, Block.Sprig,
            Block.EmberMoss, Block.Frost, Block.GloomMoss, Block.FrostStone, Block.GloomStone, Block.SunStone, Block.RedStone,
            Block.PineWood, Block.EmberWood, Block.GlowStem, Block.PalmWood,
            Block.PineLeaf, Block.AmberLeaf, Block.GlowCap, Block.PalmLeaf, Block.LilacPuff,
            Block.TallGrass, Block.Flower, Block.EmberFern, Block.FrostReed, Block.GlowButton, Block.DryBrush,
            Block.Ash, Block.CinderStone, Block.MagmaStone, Block.CharWood,
        };
        public static readonly string[] ItemNames =
        {
            "Moss", "Violet Soil", "Stone", "Sand", "Trunk", "Coral Puff", "Gold Puff", "Crystal", "Sprig",
            "Ember Moss", "Snow Moss", "Gloom Moss", "Frost Stone", "Gloom Stone", "Sun Stone", "Red Stone",
            "Pine Trunk", "Ember Trunk", "Glowcap Stem", "Palm Trunk",
            "Pine Needles", "Amber Leaves", "Glowcap", "Palm Leaves", "Lilac Puff",
            "Tall Grass", "Wildflower", "Ember Fern", "Frost Reed", "Glow Button", "Dry Brush",
            "Ash", "Cinder Stone", "Magma Stone", "Charred Trunk",
        };
        public const int BarSize = 9;
        const int Most = 999;

        [Tooltip("How far Wick can break and place, in blocks.")]
        [SerializeField, Range(3f, 10f)] float reach = 5.5f;
        [Tooltip("2 breaks everything twice as fast.")]
        [SerializeField, Range(0.25f, 5f)] float breakSpeed = 1f;
        [SerializeField] float placeInterval = 0.2f;
        [Tooltip("Blocks of every kind Wick starts with.")]
        [SerializeField, Range(0, 200)] int startingBlocks = 20;

        // First how many of every item, then which item each hotbar slot shows. One list, because it is saved as one.
        readonly int[] counts = new int[Items.Length + BarSize];
        WickController wick;
        BlockWorld world;
        BlockEffects effects;
        Creatures creatures;
        OrbitCamera orbit;
        WickCombat combat;
        Transform view;
        float progress, nextBreakTime, nextPlaceTime;
        Vector3Int breaking;
        bool breakHeld, placeHeld, ignoreMouse;
        float breakAfter; // a click was for a creature; holding on goes through to the block

        public int Selected { get; private set; }
        public int Count(int item) => counts[item];
        /// <summary>The item a hotbar slot shows.</summary>
        public int ItemIn(int slot) => counts[Items.Length + slot];
        public Block Held => Items[ItemIn(Selected)];
        /// <summary>While the bag is open the mouse belongs to it.</summary>
        public static bool BagOpen { get; private set; }
        bool Planting => Held.IsPlant();
        int HeldCount => counts[ItemIn(Selected)];
        public int HeldLeft => HeldCount;
        /// <summary>Uses up one of what is in hand.</summary>
        public bool TakeHeld()
        {
            if (HeldCount <= 0) return false;
            counts[ItemIn(Selected)]--;
            Changed?.Invoke();
            return true;
        }
        /// <summary>Which item was picked up, and how many.</summary>
        public event Action<int, int> Collected;
        /// <summary>A plant is in hand, which some animals like very much.</summary>
        public bool HoldsPlant => Planting && HeldCount > 0;
        public bool HasTarget { get; private set; }
        public BlockHit Target { get; private set; }
        /// <summary>The cell the next block would go into.</summary>
        public Vector3Int PlaceCell { get; private set; }
        public bool CanPlace { get; private set; }
        public float Progress => progress;
        /// <summary>True once the player has broken and placed something, so the hint can go away.</summary>
        public bool HasBroken { get; private set; }
        public bool HasPlaced { get; private set; }
        public event Action Changed;

        void Awake()
        {
            wick = GetComponent<WickController>();
            effects = GetComponent<BlockEffects>();
            world = FindAnyObjectByType<BlockWorld>();
            view = Camera.main.transform;
            orbit = view.GetComponent<OrbitCamera>();
            int[] saved = world.Pockets;
            // Worlds from before there was a bag saved nine numbers and no hotbar.
            int known = saved == null ? 0 : saved.Length <= BarSize ? saved.Length : Mathf.Min(saved.Length - BarSize, Items.Length);
            for (int i = 0; i < Items.Length; i++) counts[i] = i < known ? saved[i] : startingBlocks;
            for (int i = 0; i < BarSize; i++)
            {
                int item = saved != null && saved.Length > BarSize ? saved[saved.Length - BarSize + i] : i;
                counts[Items.Length + i] = item >= 0 && item < Items.Length ? item : i;
            }
            BagOpen = false;
            world.Pockets = counts; // saved together with the world
        }

        static float Hardness(Block block)
        {
            if (block.IsLeaf()) return 0.22f;
            if (block.IsWood()) return block == Block.GlowStem ? 0.5f : 0.95f;
            if (block.IsRock()) return block == Block.GloomStone ? 1.25f : 1f;
            return block == Block.Crystal ? 1.3f : block == Block.Sand || block == Block.Frost || block == Block.Ash ? 0.4f : 0.5f;
        }

        static int ItemOf(Block block) => Array.IndexOf(Items, block);

        public void Collect(Block block, int amount = 1) => Collect(ItemOf(block), amount);

        void Collect(int item, int amount)
        {
            if (item < 0) return;
            counts[item] = Mathf.Min(counts[item] + amount, Most);
            Collected?.Invoke(item, amount);
            // Something new goes into a hotbar slot that has run out.
            if (SlotWith(item) < 0)
                for (int i = 0; i < BarSize; i++)
                    if (counts[ItemIn(i)] == 0) { counts[Items.Length + i] = item; break; }
            Changed?.Invoke();
        }

        public void Select(int slot)
        {
            slot = (slot + BarSize) % BarSize;
            if (slot == Selected) return;
            Selected = slot;
            effects.OnSelected();
            Changed?.Invoke();
        }

        int SlotWith(int item)
        {
            for (int i = 0; i < BarSize; i++) if (ItemIn(i) == item) return i;
            return -1;
        }

        /// <summary>Puts an item into a hotbar slot. If it was in another slot already, the two change places.</summary>
        public void PutInBar(int item, int slot)
        {
            int other = SlotWith(item);
            if (other >= 0) counts[Items.Length + other] = ItemIn(slot);
            counts[Items.Length + slot] = item;
            effects.OnSelected();
            Changed?.Invoke();
        }

        public void OpenBag(bool open)
        {
            if (BagOpen == open) return;
            BagOpen = open;
            orbit.SetCursor(!open);
            ignoreMouse = true;
            effects.OnSelected();
            Changed?.Invoke();
        }

        void OnDisable() => BagOpen = false;

        void Update()
        {
            if (Time.deltaTime <= 0f) return;
            if (GameMenu.Open || wick.Vitals.Dead)
            {
                if (BagOpen) OpenBag(false);
                ignoreMouse = true;
                progress = 0f;
                effects.ShowTarget(false, default, false, 0f, default);
                effects.ShowNext(false, default, false);
                HasTarget = CanPlace = false;
                return;
            }
            ReadInput(out bool placePressed);
            FindTarget();
            Break(Time.deltaTime);
            if (placePressed && TouchAnimal()) nextPlaceTime = Time.time + 0.5f;
            else if (placeHeld && (placePressed || Time.time >= nextPlaceTime)) Place(placePressed);
            effects.ShowTarget(HasTarget, Target.Cell, HasTarget && Target.IsPlant, progress, Target.Point);
            effects.ShowNext(CanPlace && HeldCount > 0 && !breakHeld, PlaceCell, Planting);
        }

        void ReadInput(out bool placePressed)
        {
            bool wasPlacing = placeHeld;
            breakHeld = placeHeld = false;
            Mouse mouse = Mouse.current;
            if (Keyboard.current != null && (Keyboard.current.tabKey.wasPressedThisFrame || BagOpen && Keyboard.current.escapeKey.wasPressedThisFrame)) OpenBag(!BagOpen);
            if (Gamepad.current != null && Gamepad.current.dpad.up.wasPressedThisFrame) OpenBag(!BagOpen);
            if (BagOpen)
            {
                placePressed = false;
                return;
            }
            if (mouse != null)
            {
                // The click that catches the cursor again is not meant for the world.
                if (Cursor.lockState != CursorLockMode.Locked && !Application.isBatchMode) ignoreMouse = true;
                else if (!mouse.leftButton.isPressed && !mouse.rightButton.isPressed) ignoreMouse = false;
                if (!ignoreMouse)
                {
                    breakHeld = mouse.leftButton.isPressed && Time.time >= breakAfter;
                    placeHeld = mouse.rightButton.isPressed;
                    float scroll = mouse.scroll.ReadValue().y;
                    if (scroll != 0f && !OrbitCamera.ZoomKeyHeld) Select(Selected - Math.Sign(scroll));
                    if (mouse.middleButton.wasPressedThisFrame) PickSlot();
                    if (mouse.leftButton.wasPressedThisFrame && StrikeCreature()) { breakAfter = Time.time + 0.25f; breakHeld = false; }
                }
            }
            Keyboard k = Keyboard.current;
            if (k != null)
            {
                for (int i = 0; i < BarSize; i++) if (k[Key.Digit1 + i].wasPressedThisFrame) Select(i);
                if (k.qKey.wasPressedThisFrame) Select(Selected - 1);
                if (k.eKey.wasPressedThisFrame) Select(Selected + 1);
            }
            Gamepad g = Gamepad.current;
            if (g != null)
            {
                breakHeld |= g.rightTrigger.isPressed;
                placeHeld |= g.rightShoulder.isPressed;
                if (g.dpad.left.wasPressedThisFrame) Select(Selected - 1);
                if (g.dpad.right.wasPressedThisFrame) Select(Selected + 1);
            }
            placePressed = placeHeld && !wasPlacing;
        }

        void PickSlot()
        {
            if (!HasTarget) return;
            int item = ItemOf(Target.IsPlant ? world.PlantOf(Target.Cell) : Target.Block);
            if (item < 0) return;
            int slot = SlotWith(item);
            if (slot >= 0) Select(slot);
            else if (counts[item] > 0) PutInBar(item, Selected);
        }

        /// <summary>A click on a creature in front of everything else is for the creature, not for the block behind it.</summary>
        bool StrikeCreature()
        {
            if (creatures == null) creatures = FindAnyObjectByType<Creatures>();
            if (creatures == null || !wick.HandsFree) return false;
            if (combat == null) combat = WickCombat.Of(this);
            return combat.Click(HasTarget);
        }

        /// <summary>The place button on an animal: gives it the plant in hand, or pets it.</summary>
        bool TouchAnimal()
        {
            if (creatures == null) creatures = FindAnyObjectByType<Creatures>();
            if (creatures == null || !wick.HandsFree) return false;
            float far = HasTarget ? Vector3.Distance(view.position, Target.Point) : Vector3.Distance(view.position, transform.position + Vector3.up) + reach;
            if (!creatures.Touch(view.position, view.forward, far, reach, HoldsPlant, out bool eaten)) return false;
            if (eaten) { counts[ItemIn(Selected)]--; Changed?.Invoke(); }
            return true;
        }

        // ---------------------------------------------------------------- aiming

        void FindTarget()
        {
            HasTarget = CanPlace = false;
            if (!wick.HandsFree) return;

            // Looks from the camera, but ignores whatever stands between the camera and Wick.
            Vector3 chest = transform.position + Vector3.up * 1.1f, direction = view.forward;
            float past = orbit.FirstPerson ? 0f : Mathf.Max(0f, Vector3.Dot(chest - view.position, direction));
            Vector3 start = view.position + direction * past;
            // From behind, looking straight down means the block under Wick, not the one beside.
            if (!orbit.FirstPerson && direction.y < -0.9f) start = chest;
            if (world.Look(start, direction, reach + 1f, out BlockHit hit) && Vector3.Distance(hit.Point, chest) <= reach)
            {
                HasTarget = true;
                Target = hit;
            }
            CanPlace = FindPlace(start, direction);
        }

        bool FindPlace(Vector3 start, Vector3 direction)
        {
            Vector3 feet = transform.position;
            bool down = direction.y < -0.35f;

            // Jumping while looking down builds a tower under the feet.
            if (!wick.IsGrounded && !wick.IsSwimming && !Planting && direction.y < -0.7f)
            {
                Vector3Int under = world.CellAt(feet + Vector3.up * 0.05f);
                for (int i = 0; i < 2; i++)
                {
                    under.y--;
                    if (world.SolidAt(under)) return false; // still too low: wait for the top of the jump
                    if (!world.SolidAt(under + Vector3Int.down)) continue;
                    PlaceCell = under;
                    return Fits(under);
                }
            }
            if (!Planting && FindTop(start, direction, out Vector3Int top))
            {
                PlaceCell = top;
                return true;
            }
            if (HasTarget)
            {
                bool replace = Target.IsPlant && !Planting;
                PlaceCell = replace ? Target.Cell : Target.Cell + Target.Normal;
                if (!replace && Target.Normal == Vector3Int.zero) return false;
                return Fits(PlaceCell);
            }
            // Looking past an edge builds a bridge: the first gap in front of the block Wick stands on.
            if (!wick.IsGrounded || Planting || direction.y > 0.1f) return false;
            Vector3Int step = Mathf.Abs(direction.x) > Mathf.Abs(direction.z)
                ? new Vector3Int(Math.Sign(direction.x), 0, 0) : new Vector3Int(0, 0, Math.Sign(direction.z));
            Vector3Int c = FootCell(feet);
            if (!world.SolidAt(c)) return false;
            for (int i = 0; i < (down ? 3 : 4); i++)
            {
                c += step;
                if (world.SolidAt(c)) continue;
                PlaceCell = c;
                return Fits(c);
            }
            return false;
        }

        /// <summary>
        /// Looking a little over the top of a block builds on top of it, so a wall can grow from the ground without
        /// seeing its upper side. Whatever is aimed at in reach goes first, unless the wall was built by hand.
        /// </summary>
        bool FindTop(Vector3 start, Vector3 direction, out Vector3Int cell)
        {
            cell = default;
            if (direction.y < -0.5f) return false;
            Vector3 chest = transform.position + Vector3.up * 1.1f;
            float end = HasTarget ? Vector3.Distance(start, Target.Point) - 0.7f : reach + 1f;
            var last = new Vector3Int(int.MinValue, 0, 0);
            for (float t = 0.1f; t < end; t += 0.08f)
            {
                Vector3 point = start + direction * t;
                if (Vector3.Distance(point, chest) > reach) return false;
                Vector3Int c = world.CellAt(point);
                if (world.SolidAt(c)) return false;
                if (c == last) continue;
                last = c;
                Vector3Int below = c + Vector3Int.down;
                if (!world.SolidAt(below) || HasTarget && !world.BuiltByHand(below)) continue;
                // Only what rises above the ground Wick stands on, not the ground itself.
                if (world.CellCenter(below).y < transform.position.y + 0.3f || !Fits(c)) continue;
                cell = c;
                return true;
            }
            return false;
        }

        /// <summary>The block that carries Wick, also when only the edge of the feet is on it.</summary>
        Vector3Int FootCell(Vector3 feet)
        {
            Vector3Int c = world.CellAt(feet + Vector3.down * 0.3f);
            if (world.SolidAt(c)) return c;
            for (int i = 0; i < 8; i++)
            {
                Vector3Int near = world.CellAt(feet + Vector3.down * 0.3f + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * wick.Radius);
                if (world.SolidAt(near)) return near;
            }
            return c;
        }

        bool Fits(Vector3Int cell)
        {
            if (Planting) return world.CanPlant(cell, Held);
            if (!world.InBounds(cell) || world.SolidAt(cell)) return false;
            // Never inside Wick.
            Vector3 low = world.CellCenter(cell) - Vector3.one * 0.5f, feet = transform.position;
            if (feet.y >= low.y + 0.98f || feet.y + wick.Height <= low.y) return true;
            float dx = feet.x - Mathf.Clamp(feet.x, low.x, low.x + 1f), dz = feet.z - Mathf.Clamp(feet.z, low.z, low.z + 1f);
            float room = wick.Radius + 0.02f;
            return dx * dx + dz * dz >= room * room;
        }

        // ---------------------------------------------------------------- breaking

        void Break(float dt)
        {
            if (HasTarget && Target.Cell != breaking)
            {
                progress = 0f;
                breaking = Target.Cell;
            }
            if (!breakHeld || !HasTarget)
            {
                progress = Mathf.Max(0f, progress - dt * 3f); // the cracks close again
                return;
            }
            wick.HoldLanternTo(Target.Point);
            if (Time.time < nextBreakTime) return;

            if (Target.IsPlant)
            {
                Block plant = world.PlantOf(Target.Cell);
                world.PickPlant(Target.Cell);
                effects.BurstPlant(Target.Cell, plant);
                Collect(plant);
                nextBreakTime = Time.time + 0.16f;
                HasBroken = true;
                return;
            }
            progress += dt * breakSpeed / Hardness(Target.Block);
            if (progress < 1f) return;

            List<Vector3Int> tree = Target.Block.IsWood() ? world.TreeAbove(Target.Cell) : null;
            Block above = world.PlantOf(Target.Cell + Vector3Int.up);
            if (!world.Break(Target.Cell, out Block was, out bool lostPlant)) return;
            Collect(was, 1);
            effects.Burst(Target.Cell, was, Target.Point);
            if (lostPlant)
            {
                Collect(above);
                effects.BurstPlant(Target.Cell + Vector3Int.up, above);
            }
            if (tree != null && tree.Count > 0) Fell(tree, Target.Cell);
            progress = 0f;
            HasBroken = true;
            nextBreakTime = Time.time + 0.07f;
        }

        void Fell(List<Vector3Int> cells, Vector3Int cut)
        {
            // Falls away from Wick, never onto Wick.
            Vector3 away = world.CellCenter(cut) - transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = transform.forward;
            var tree = new GameObject("Falling Tree").AddComponent<FallingTree>();
            tree.Setup(world, this, effects, cells, cut, away.normalized);
            effects.OnTreeCut(world.CellCenter(cut));
        }

        // ---------------------------------------------------------------- placing

        void Place(bool pressed)
        {
            nextPlaceTime = Time.time + placeInterval;
            if (!CanPlace || HeldCount == 0)
            {
                if (pressed && HeldCount == 0) effects.OnRefused();
                return;
            }
            Block replaced = world.PlantOf(PlaceCell), held = Held;
            bool done = Planting ? world.PlacePlant(PlaceCell, held) : world.Place(PlaceCell, held);
            if (!done) return;
            counts[ItemIn(Selected)]--;
            if (replaced != Block.Air) Collect(replaced);
            HasPlaced = true;
            Changed?.Invoke();
            wick.HoldLanternTo(world.CellCenter(PlaceCell), true);
            effects.OnPlaced(PlaceCell, held);
        }
    }
}
