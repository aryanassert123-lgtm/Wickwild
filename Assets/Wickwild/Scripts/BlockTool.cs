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
            Block.Planks, Block.Cobble,
        };
        public static readonly string[] ItemNames =
        {
            "Moss", "Violet Soil", "Stone", "Sand", "Trunk", "Coral Puff", "Gold Puff", "Crystal", "Sprig",
            "Ember Moss", "Snow Moss", "Gloom Moss", "Frost Stone", "Gloom Stone", "Sun Stone", "Red Stone",
            "Pine Trunk", "Ember Trunk", "Glowcap Stem", "Palm Trunk",
            "Pine Needles", "Amber Leaves", "Glowcap", "Palm Leaves", "Lilac Puff",
            "Tall Grass", "Wildflower", "Ember Fern", "Frost Reed", "Glow Button", "Dry Brush",
            "Ash", "Cinder Stone", "Magma Stone", "Charred Trunk",
            "Planks", "Cobble",
        };
        public const int BarSize = 9;
        /// <summary>Slots in the bag, after the nine of the hotbar: 0 to 8 are the hotbar, 9 to 35 the bag.</summary>
        public const int BagSize = 27, Slots = BarSize + BagSize;
        /// <summary>The most that fits into one slot.</summary>
        public const int StackMost = 99;
        const int PocketMark = 7001; // tells the slots of today from older bags

        [Tooltip("How far Wick can break and place, in blocks.")]
        [SerializeField, Range(3f, 10f)] float reach = 5.5f;
        [Tooltip("2 breaks everything twice as fast.")]
        [SerializeField, Range(0.25f, 5f)] float breakSpeed = 1f;
        [SerializeField] float placeInterval = 0.2f;
        /// <summary>What Wick starts with.</summary>
        static readonly (Block block, int count)[] Starter = { (Block.Moss, 20), (Block.Trunk, 10), (Block.Flower, 5) };

        // The mark, then item and count of every slot; item -1 is an empty one. One list, because it is saved as one.
        readonly int[] pockets = new int[1 + Slots * 2];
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
        /// <summary>The item in a slot; -1 for an empty one.</summary>
        public int ItemIn(int slot) => pockets[1 + slot * 2];
        public int CountIn(int slot) => pockets[2 + slot * 2];
        /// <summary>How many of an item there are in all slots together.</summary>
        public int Count(int item)
        {
            int sum = 0;
            for (int i = 0; i < Slots; i++) if (ItemIn(i) == item && item >= 0) sum += CountIn(i);
            return sum;
        }
        /// <summary>How many more of an item would fit.</summary>
        public int Room(int item)
        {
            int sum = 0;
            for (int i = 0; i < Slots; i++) sum += ItemIn(i) < 0 ? StackMost : ItemIn(i) == item ? StackMost - CountIn(i) : 0;
            return sum;
        }
        void Set(int slot, int item, int count)
        {
            pockets[1 + slot * 2] = count > 0 ? item : -1;
            pockets[2 + slot * 2] = Mathf.Max(0, count);
        }
        public Block Held => ItemIn(Selected) < 0 ? Block.Air : Items[ItemIn(Selected)];
        /// <summary>While the bag is open the mouse belongs to it.</summary>
        public static bool BagOpen { get; private set; }
        bool Planting => Held.IsPlant();
        int HeldCount => CountIn(Selected);
        public int HeldLeft => HeldCount;
        /// <summary>Uses up one of what is in hand.</summary>
        public bool TakeHeld()
        {
            if (HeldCount <= 0) return false;
            Set(Selected, ItemIn(Selected), HeldCount - 1);
            Changed?.Invoke();
            return true;
        }
        /// <summary>One of an item leaves the bag, wherever it lies.</summary>
        public bool Give(int item)
        {
            for (int i = Slots - 1; i >= 0; i--)
            {
                if (ItemIn(i) != item || CountIn(i) < 1) continue;
                Set(i, item, CountIn(i) - 1);
                Changed?.Invoke();
                return true;
            }
            return false;
        }
        /// <summary>Which item was picked up, and how many.</summary>
        public event Action<int, int> Collected;
        /// <summary>A plant is in hand, which some animals like very much.</summary>
        public bool HoldsPlant => Planting && HeldCount > 0;
        /// <summary>Only in build mode can blocks and plants be broken and placed. B turns it on and off.</summary>
        public bool Building { get; private set; }
        /// <summary>Building is lantern work: not while it is put away, and not while its flame is out fighting.</summary>
        bool CanWork => Building && !WickController.LanternAway && !wick.LanternBurns;
        /// <summary>A few words for the player.</summary>
        public event Action<string> Told;
        bool sees; // a block or plant is aimed at, in build mode or not

        /// <summary>What the crosshair is on, in build mode or not.</summary>
        public bool Aimed(out BlockHit hit)
        {
            hit = Target;
            return sees;
        }

        /// <summary>Turns build mode on or off. It does not go on without the lantern in hand.</summary>
        public void Build(bool on)
        {
            if (on && WickController.LanternAway)
            {
                effects.OnRefused();
                Told?.Invoke("Take the lantern out first  (L)");
                return;
            }
            if (Building == on) return;
            Building = on;
            progress = 0f;
            effects.OnSelected();
            Told?.Invoke(on ? "Build mode" : "Build mode off");
            Changed?.Invoke();
        }

        /// <summary>Attacks wait until build mode is off, and this says so.</summary>
        public void RefuseAttack()
        {
            effects.OnRefused();
            Told?.Invoke("Press B to leave build mode first");
        }

        /// <summary>The blade hit a block and nothing broke: says once how to build.</summary>
        public void HintBuild()
        {
            if (hinted || HasBroken || Building) return;
            hinted = true;
            Told?.Invoke("Press B to break and build");
        }
        bool hinted;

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
            bool known = saved != null && saved.Length == pockets.Length && saved[0] == PocketMark;
            pockets[0] = PocketMark;
            for (int i = 0; i < Slots; i++)
            {
                int item = known ? saved[1 + i * 2] : -1;
                Set(i, item, item >= 0 && item < Items.Length ? Mathf.Min(saved[2 + i * 2], StackMost) : 0);
            }
            if (!known) for (int i = 0; i < Starter.Length; i++) Set(i, ItemOf(Starter[i].block), Starter[i].count);
            BagOpen = false;
            world.Pockets = pockets; // saved together with the world
            dropped = DroppedItems.Make(world, this);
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
            if (item < 0 || amount <= 0) return;
            int left = amount;
            // Onto stacks that are there already, then into free slots; the hotbar goes first.
            for (int i = 0; i < Slots && left > 0; i++) if (ItemIn(i) == item) left -= Fill(i, item, left);
            for (int i = 0; i < Slots && left > 0; i++) if (ItemIn(i) < 0) left -= Fill(i, item, left);
            if (left < amount) Collected?.Invoke(item, amount - left);
            if (left > 0)
            {
                dropped.Throw(item, left, view.forward); // what does not fit lies in front of Wick
                Told?.Invoke("The bag is full");
            }
            Changed?.Invoke();
        }

        int Fill(int slot, int item, int amount)
        {
            int fits = Mathf.Min(amount, StackMost - CountIn(slot));
            Set(slot, item, CountIn(slot) + fits);
            return fits;
        }

        public void Select(int slot)
        {
            slot = (slot + BarSize) % BarSize;
            if (slot == Selected) return;
            Selected = slot;
            effects.OnSelected();
            Changed?.Invoke();
        }

        int SlotWith(int item, int first, int end)
        {
            for (int i = first; i < end; i++) if (ItemIn(i) == item) return i;
            return -1;
        }

        /// <summary>
        /// Moves some of a stack to another slot. Onto the same item it adds up, into a free slot it makes a new stack,
        /// and a whole stack changes places with something else. Returns how many moved.
        /// </summary>
        public int Move(int from, int to, int amount)
        {
            int item = ItemIn(from), there = ItemIn(to);
            amount = Mathf.Min(amount, CountIn(from));
            if (from == to || item < 0 || amount <= 0) return 0;
            if (there >= 0 && there != item)
            {
                if (amount < CountIn(from)) return 0;
                int count = CountIn(to);
                Set(to, item, amount);
                Set(from, there, count);
            }
            else
            {
                amount = Fill(to, item, amount);
                Set(from, item, CountIn(from) - amount);
            }
            effects.OnSelected();
            Changed?.Invoke();
            return amount;
        }

        /// <summary>Half of a stack goes into the next free slot, in the bag if there is one.</summary>
        public void Split(int slot)
        {
            if (CountIn(slot) < 2) return;
            int free = SlotWith(-1, BarSize, Slots);
            if (free < 0) free = SlotWith(-1, 0, BarSize);
            if (free < 0) effects.OnRefused();
            else Move(slot, free, CountIn(slot) / 2);
        }

        DroppedItems dropped;
        /// <summary>Throws things out of a slot into the world, in front of Wick. Returns how many.</summary>
        public int Drop(int slot, int amount)
        {
            amount = Mathf.Min(amount, CountIn(slot));
            if (amount <= 0 || wick.Vitals.Dead) { effects.OnRefused(); return 0; }
            if (!dropped.Throw(ItemIn(slot), amount, view.forward))
            {
                effects.OnRefused();
                Told?.Invoke("Too many things are lying around");
                return 0;
            }
            Set(slot, ItemIn(slot), CountIn(slot) - amount);
            Changed?.Invoke();
            return amount;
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
            if (Building && WickController.LanternAway)
            {
                Build(false);
                Told?.Invoke("Build mode off: the lantern is away");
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
            if (ShopPanel.Busy)
            {
                ignoreMouse = true;
                placePressed = false;
                return;
            }
            if (Keyboard.current != null && (Keyboard.current.tabKey.wasPressedThisFrame || BagOpen && Keyboard.current.escapeKey.wasPressedThisFrame)) OpenBag(!BagOpen);
            if (Gamepad.current != null && Gamepad.current.dpad.up.wasPressedThisFrame) OpenBag(!BagOpen);
            if (BagOpen)
            {
                placePressed = false;
                return;
            }
            if (Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame || Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame) Build(!Building);
            if (CheatPanel.Open) ignoreMouse = true;
            else if (mouse != null)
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
                    if (mouse.leftButton.wasPressedThisFrame && Strike()) { breakAfter = Time.time + 0.25f; breakHeld = false; }
                }
            }
            Keyboard k = Keyboard.current;
            if (k != null)
            {
                for (int i = 0; i < BarSize; i++) if (k[Key.Digit1 + i].wasPressedThisFrame) Select(i);
                if (k.qKey.wasPressedThisFrame) Select(Selected - 1);
                if (k.eKey.wasPressedThisFrame) Select(Selected + 1);
                if (k.gKey.wasPressedThisFrame) Drop(Selected, 1);
            }
            Gamepad g = Gamepad.current;
            if (g != null)
            {
                breakHeld |= g.rightTrigger.isPressed && Time.time >= breakAfter;
                if (g.rightTrigger.wasPressedThisFrame && Strike()) { breakAfter = Time.time + 0.25f; breakHeld = false; }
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
            int slot = SlotWith(item, 0, BarSize);
            if (slot >= 0) { Select(slot); return; }
            slot = SlotWith(item, BarSize, Slots);
            if (slot >= 0) Move(slot, Selected, CountIn(slot));
        }

        /// <summary>
        /// Outside build mode every click is a blow. In build mode there are none.
        /// </summary>
        bool Strike()
        {
            if (Building || !wick.HandsFree) return false;
            if (combat == null) combat = WickCombat.Of(this);
            return combat.Click(HasTarget);
        }

        /// <summary>The place button on an animal: gives it the plant in hand, or pets it.</summary>
        bool TouchAnimal()
        {
            Person person = wick.HandsFree ? TownLife.Aimed(view.position, view.forward, sees ? Vector3.Distance(view.position, Target.Point) : 14f) : null;
            if (person != null)
            {
                if (ShopPanel.Visit(person) || CityPanel.Visit(person)) return true;
                if (HoldsPlant && person.Accept(Held, out Block back, out int count))
                {
                    TakeHeld();
                    if (count > 0) Collect(back, count);
                }
                else person.Spoken();
                return true;
            }
            if (wick.HandsFree && Travellers.Around != null && Travellers.Around.Touch(view.position, view.forward, this)) return true;
            if (wick.HandsFree && TownLife.SignSeen(view.position, view.forward, transform.position, out int house) is TownLife town && CityPanel.AtHouse(town, house)) return true;
            if (!Building && wick.HandsFree)
            {
                TownLaw law = TownLaw.Loot(view.position, view.forward, transform.position, out Good good, out Plot stall);
                if (law != null) { law.Take(this, good, stall); return true; }
            }
            if (creatures == null) creatures = FindAnyObjectByType<Creatures>();
            if (creatures == null || !wick.HandsFree) return false;
            float far = sees ? Vector3.Distance(view.position, Target.Point) : Vector3.Distance(view.position, transform.position + Vector3.up) + reach;
            if (!creatures.Touch(view.position, view.forward, far, reach, HoldsPlant, out bool eaten)) return false;
            if (eaten) TakeHeld();
            return true;
        }

        // ---------------------------------------------------------------- aiming

        void FindTarget()
        {
            sees = HasTarget = CanPlace = false;
            if (!wick.HandsFree) return;

            // Looks from the camera, but ignores whatever stands between the camera and Wick.
            Vector3 chest = transform.position + Vector3.up * 1.1f, direction = view.forward;
            float past = orbit.FirstPerson ? 0f : Mathf.Max(0f, Vector3.Dot(chest - view.position, direction));
            Vector3 start = view.position + direction * past;
            // From behind, looking straight down means the block under Wick, not the one beside.
            if (!orbit.FirstPerson && direction.y < -0.9f) start = chest;
            if (world.Look(start, direction, reach + 1f, out BlockHit hit) && Vector3.Distance(hit.Point, chest) <= reach)
            {
                sees = true;
                Target = hit;
            }
            if (!CanWork) return;
            HasTarget = sees;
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
            if (world.Carries(Target.Cell))
            {
                progress = 0f;
                nextBreakTime = Time.time + 0.6f;
                effects.OnRefused();
                Told?.Invoke("This ground carries a house");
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
                if (pressed && CanWork && HeldCount == 0) effects.OnRefused();
                return;
            }
            Block replaced = world.PlantOf(PlaceCell), held = Held;
            bool done = Planting ? world.PlacePlant(PlaceCell, held) : world.Place(PlaceCell, held);
            if (!done) return;
            TakeHeld();
            if (replaced != Block.Air) Collect(replaced);
            HasPlaced = true;
            Changed?.Invoke();
            wick.HoldLanternTo(world.CellCenter(PlaceCell), true);
            effects.OnPlaced(PlaceCell, held);
        }
    }
}
