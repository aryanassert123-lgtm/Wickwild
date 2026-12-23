using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>Crosshair, the nine slots at the bottom of the screen, and a short hint for new players. Makes its own canvas.</summary>
    public class Hotbar : MonoBehaviour
    {
        [SerializeField] BlockTool tool;
        [SerializeField, Range(0.5f, 2f)] float size = 1f;
        [SerializeField] bool showHint = true;
        [Tooltip("Shows the key that changes the view beside the slots.")]
        [SerializeField] bool showKeys = true;

        const float Slot = 66f, Gap = 7f, Bottom = 26f;

        HotbarGraphic bar;
        CrosshairGraphic cross;
        Text[] counts;
        Text label, hint;
        int shown = -1;
        float labelUntil;
        BlockWorld world;
        BagGraphic bag;
        Text[] bagCounts;
        Text bagTitle, sign;
        Region region;
        bool regionKnown;
        float regionSince, signStart = -99f, nextRegionLook;
        static readonly string[] RegionNames = { "Puffwood", "Emberwood", "Frostfell", "Glowmere", "Sunflats" };

        void Start()
        {
            var canvas = new GameObject("Hotbar Canvas", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
            canvas.transform.SetParent(transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f) / size;
            scaler.matchWidthOrHeight = 0.5f;

            int n = BlockTool.BarSize;
            float width = n * Slot + (n - 1) * Gap;
            var world = FindAnyObjectByType<BlockWorld>();
            bar = Child<HotbarGraphic>("Slots", canvas.transform, new Vector2(0.5f, 0f), new Vector2(0f, Bottom + Slot * 0.5f), new Vector2(width, Slot));
            bar.Setup(world, Slot, Gap);
            cross = Child<CrosshairGraphic>("Crosshair", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            counts = new Text[n];
            for (int i = 0; i < n; i++)
            {
                counts[i] = Label($"Count {i + 1}", bar.transform, font, 19, TextAnchor.LowerRight);
                Rect(counts[i], new Vector2(0.5f, 0.5f), new Vector2((i - (n - 1) * 0.5f) * (Slot + Gap) - 5f, 3f), new Vector2(Slot, Slot));
            }
            label = Label("Name", canvas.transform, font, 25, TextAnchor.MiddleCenter);
            Rect(label, new Vector2(0.5f, 0f), new Vector2(0f, Bottom + Slot + 24f), new Vector2(500f, 36f));
            hint = Label("Hint", canvas.transform, font, 21, TextAnchor.MiddleCenter);
            Rect(hint, new Vector2(0.5f, 0f), new Vector2(0f, Bottom + Slot + 74f), new Vector2(760f, 64f));
            hint.text = "Hold left mouse to break   ·   Right mouse to place\nLook just above a block to build up   ·   Scroll to choose";
            hint.enabled = showHint;
            if (showKeys)
            {
                Text keys = Label("Keys", canvas.transform, font, 20, TextAnchor.MiddleLeft);
                Rect(keys, new Vector2(0.5f, 0f), new Vector2(width * 0.5f + 135f, Bottom + Slot * 0.5f), new Vector2(230f, 60f));
                keys.text = "Tab   open bag\nV   change view";
            }

            sign = Label("Region", canvas.transform, font, 44, TextAnchor.MiddleCenter);
            Rect(sign, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(900f, 80f));
            sign.canvasRenderer.SetAlpha(0f);

            const int Across = BagGraphic.Across;
            int rows = (BlockTool.Items.Length + Across - 1) / Across;
            var area = new Vector2(Across * (Slot + Gap) + 40f, rows * (Slot + Gap) + 130f);
            bag = Child<BagGraphic>("Bag", canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), area);
            bag.Setup(world, Slot, Gap);
            bagCounts = new Text[BlockTool.Items.Length];
            for (int i = 0; i < bagCounts.Length; i++)
            {
                bagCounts[i] = Label($"Bag Count {i + 1}", bag.transform, font, 19, TextAnchor.LowerRight);
                Rect(bagCounts[i], new Vector2(0.5f, 0.5f), bag.Place(i) + new Vector2(-5f, 3f), new Vector2(Slot, Slot));
            }
            bagTitle = Label("Bag Title", bag.transform, font, 28, TextAnchor.MiddleCenter);
            Rect(bagTitle, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(700f, 40f));
            Text help = Label("Bag Help", bag.transform, font, 19, TextAnchor.MiddleCenter);
            Rect(help, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(760f, 30f));
            help.text = "Click: put it in the chosen slot   ·   1 to 9: put it in that slot   ·   Tab: close";
            bag.gameObject.SetActive(false);
            this.world = world;

            tool.Changed += Refresh;
            Refresh();
        }

        void OnDestroy()
        {
            if (tool != null) tool.Changed -= Refresh;
        }

        static T Child<T>(string label, Transform parent, Vector2 anchor, Vector2 position, Vector2 area) where T : Graphic
        {
            var graphic = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<T>();
            graphic.transform.SetParent(parent, false);
            graphic.raycastTarget = false;
            Rect(graphic, anchor, position, area);
            return graphic;
        }

        static void Rect(Graphic graphic, Vector2 anchor, Vector2 position, Vector2 area)
        {
            RectTransform t = graphic.rectTransform;
            t.anchorMin = t.anchorMax = anchor;
            t.pivot = new Vector2(0.5f, 0.5f);
            t.anchoredPosition = position;
            t.sizeDelta = area;
        }

        static Text Label(string label, Transform parent, Font font, int fontSize, TextAnchor anchor)
        {
            var text = Child<Text>(label, parent, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one);
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = anchor;
            text.color = new Color(1f, 0.97f, 0.88f);
            var edge = text.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(0.16f, 0.11f, 0.27f, 0.9f);
            edge.effectDistance = new Vector2(1.6f, -1.6f);
            return text;
        }

        void Refresh()
        {
            for (int i = 0; i < counts.Length; i++)
            {
                int count = tool.Count(tool.ItemIn(i));
                string amount = count > 0 ? count.ToString() : "";
                if (counts[i].text != amount) counts[i].text = amount;
            }
            if (shown != tool.ItemIn(tool.Selected))
            {
                shown = tool.ItemIn(tool.Selected);
                label.text = BlockTool.ItemNames[shown];
                labelUntil = Time.time + 1.6f;
            }
            bar.Show(tool);
            if (bag.gameObject.activeSelf != BlockTool.BagOpen) bag.gameObject.SetActive(BlockTool.BagOpen);
            if (!BlockTool.BagOpen) return;
            for (int i = 0; i < bagCounts.Length; i++) bagCounts[i].text = tool.Count(i) > 0 ? tool.Count(i).ToString() : "";
            bag.Show(tool);
        }

        void UseBag()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(bag.rectTransform, mouse.position.ReadValue(), null, out Vector2 point);
            int item = bag.At(point);
            bag.Hover(item);
            bagTitle.text = item >= 0 ? BlockTool.ItemNames[item] : "Bag";
            if (item < 0) return;
            if (mouse.leftButton.wasPressedThisFrame) tool.PutInBar(item, tool.Selected);
            if (Keyboard.current == null) return;
            for (int i = 0; i < BlockTool.BarSize; i++) if (Keyboard.current[Key.Digit1 + i].wasPressedThisFrame) tool.PutInBar(item, i);
        }

        /// <summary>Shows the name of a region when Wick has really arrived in it, not while walking along its border.</summary>
        void NameRegion()
        {
            if (Time.time >= nextRegionLook)
            {
                nextRegionLook = Time.time + 0.4f;
                Region now = world.RegionAt(tool.transform.position);
                if (regionKnown && now == region) regionSince = Time.time;
                else if (!regionKnown || Time.time - regionSince > 1.5f)
                {
                    region = now;
                    regionKnown = true;
                    signStart = regionSince = Time.time;
                    sign.text = RegionNames[(int)region];
                }
            }
            float age = Time.time - signStart;
            sign.canvasRenderer.SetAlpha(Mathf.Clamp01(Mathf.Min(age * 1.5f, (4f - age) * 1.2f)));
        }

        void Update()
        {
            label.canvasRenderer.SetAlpha(Mathf.Clamp01((labelUntil - Time.time) * 3f));
            if (hint.enabled && tool.HasBroken && tool.HasPlaced) hint.enabled = false;
            cross.Show(tool.HasTarget, tool.CanPlace);
            NameRegion();
            if (BlockTool.BagOpen) UseBag();
        }
    }

    /// <summary>All slots and their little blocks in one mesh, so the whole bar is a single draw call.</summary>
    public class HotbarGraphic : ItemGraphic
    {
        BlockTool tool;
        float lift;
        int selected = -1;

        public void Show(BlockTool blockTool)
        {
            tool = blockTool;
            if (selected != tool.Selected) lift = 0f;
            selected = tool.Selected;
            SetVerticesDirty();
        }

        void Update()
        {
            if (lift >= 1f || tool == null) return;
            lift = Mathf.Min(1f, lift + Time.deltaTime * 7f);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (tool == null) return;
            int n = BlockTool.BarSize;
            for (int i = 0; i < n; i++)
            {
                int item = tool.ItemIn(i);
                bool chosen = i == selected, empty = tool.Count(item) == 0;
                float up = chosen ? 7f * Mathf.Sin(lift * Mathf.PI * 0.5f) + 5f * Mathf.Sin(lift * Mathf.PI) : 0f;
                var centre = new Vector2((i - (n - 1) * 0.5f) * (slot + gap), up);
                // Cut corners, like the panes of a lantern.
                if (chosen) Pane(vh, centre, slot * 0.5f + 4f, new Color(1f, 0.76f, 0.34f, 1f));
                Pane(vh, centre, slot * 0.5f, new Color(0.16f, 0.11f, 0.27f, chosen ? 0.92f : 0.62f));
                if (chosen) Pane(vh, centre, slot * 0.5f - 4f, new Color(0.36f, 0.24f, 0.42f, 0.9f));
                float fade = empty ? 0.25f : 1f;
                Item(vh, centre, chosen ? 1.12f : 1f, BlockTool.Items[item], fade);
            }
        }
    }

    /// <summary>All items in rows. Hotbar asks it what the mouse is on.</summary>
    public class BagGraphic : ItemGraphic
    {
        public const int Across = 9;
        BlockTool tool;
        int hover = -1;

        public Vector2 Place(int i)
        {
            int rows = (BlockTool.Items.Length + Across - 1) / Across;
            return new Vector2((i % Across - (Across - 1) * 0.5f) * (slot + gap), ((rows - 1) * 0.5f - i / Across) * (slot + gap));
        }

        /// <summary>The item at this place, or -1.</summary>
        public int At(Vector2 point)
        {
            for (int i = 0; i < BlockTool.Items.Length; i++)
            {
                Vector2 d = point - Place(i);
                if (Mathf.Abs(d.x) < slot * 0.5f && Mathf.Abs(d.y) < slot * 0.5f) return i;
            }
            return -1;
        }

        public void Hover(int item)
        {
            if (item == hover) return;
            hover = item;
            SetVerticesDirty();
        }

        public void Show(BlockTool blockTool)
        {
            tool = blockTool;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (tool == null) return;
            Rect area = rectTransform.rect;
            Quad(vh, new Vector2(area.xMin, area.yMin), new Vector2(area.xMin, area.yMax), new Vector2(area.xMax, area.yMax), new Vector2(area.xMax, area.yMin), new Color(0.13f, 0.09f, 0.23f, 0.93f));
            for (int i = 0; i < BlockTool.Items.Length; i++)
            {
                Vector2 centre = Place(i);
                if (i == hover) Pane(vh, centre, slot * 0.5f + 3f, new Color(1f, 0.76f, 0.34f, 1f));
                Pane(vh, centre, slot * 0.5f, new Color(0.27f, 0.2f, 0.4f, 1f));
                Item(vh, centre, i == hover ? 1.12f : 1f, BlockTool.Items[i], tool.Count(i) == 0 ? 0.25f : 1f);
            }
        }
    }

    /// <summary>Knows how to draw little blocks and plants.</summary>
    public abstract class ItemGraphic : Graphic
    {
        protected BlockWorld world;
        protected float slot, gap;

        public void Setup(BlockWorld blockWorld, float slotSize, float slotGap)
        {
            world = blockWorld;
            slot = slotSize;
            gap = slotGap;
        }

        protected void Item(VertexHelper vh, Vector2 centre, float scale, Block block, float fade)
        {
            if (block.IsPlant()) Sprig(vh, centre, block, fade);
            else Cube(vh, centre + Vector2.up * 2f, slot * 0.27f * scale, block, fade);
        }

        protected static void Pane(VertexHelper vh, Vector2 c, float r, Color color)
        {
            float cut = r * 0.32f;
            int s = vh.currentVertCount;
            foreach (var (x, y) in new[] { (-r + cut, -r), (r - cut, -r), (r, -r + cut), (r, r - cut), (r - cut, r), (-r + cut, r), (-r, r - cut), (-r, -r + cut) })
                vh.AddVert(c + new Vector2(x, y), color, Vector2.zero);
            for (int i = 1; i < 7; i++) vh.AddTriangle(s, s + i, s + i + 1);
        }

        protected static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            int s = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero);
            vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero);
            vh.AddVert(d, color, Vector2.zero);
            vh.AddTriangle(s, s + 1, s + 2);
            vh.AddTriangle(s, s + 2, s + 3);
        }

        void Cube(VertexHelper vh, Vector2 c, float r, Block block, float alpha)
        {
            Color top = world.Palette(block), side = block.IsMossy() ? world.Palette(Block.Soil) : top;
            Color Shade(Color x, float k) => new Color(Mathf.Min(1f, x.r * k), Mathf.Min(1f, x.g * k), Mathf.Min(1f, x.b * k), alpha);
            Vector2 right = new Vector2(r * 0.95f, r * 0.5f), left = new Vector2(-r * 0.95f, r * 0.5f), down = Vector2.down * r * 1.05f;
            Vector2 near = c, back = c + right + left;
            Quad(vh, near, near + left, back, near + right, Shade(top, 1.12f));
            Quad(vh, near + down, near + left + down, near + left, near, Shade(side, 0.82f));
            Quad(vh, near + down, near, near + right, near + right + down, Shade(side, 0.6f));
            if (block.IsMossy())
            {
                // Moss hangs a little over the soil.
                Quad(vh, near + down * 0.35f, near + left + down * 0.35f, near + left, near, Shade(top, 0.85f));
                Quad(vh, near + down * 0.35f, near, near + right, near + right + down * 0.35f, Shade(top, 0.66f));
            }
            if (block == Block.Crystal) Quad(vh, c + left * 0.55f + down * 0.7f, c + left * 0.35f + down * 0.75f, c + left * 0.35f + down * 0.05f, c + left * 0.55f, new Color(1f, 1f, 1f, alpha * 0.7f));
        }

        void Sprig(VertexHelper vh, Vector2 c, Block block, float alpha)
        {
            bool grass = block == Block.Sprig || block == Block.TallGrass || block == Block.Flower;
            Color green = grass ? world.Palette(Block.Moss) * 1.15f : world.Palette(block) * 0.85f, gold = grass ? world.Palette(Block.GoldPuff) : Color.Lerp(world.Palette(block), Color.white, 0.4f);
            float tall = block == Block.Sprig || block == Block.GlowButton ? 0.52f : 0.66f;
            green.a = gold.a = alpha;
            Vector2 root = c + Vector2.down * slot * 0.24f;
            for (int i = -2; i <= 2; i++)
            {
                int s = vh.currentVertCount;
                Vector2 foot = root + Vector2.right * i * slot * 0.05f;
                vh.AddVert(foot + Vector2.left * slot * 0.045f, green, Vector2.zero);
                vh.AddVert(foot + new Vector2(i * slot * 0.075f, slot * (tall - Mathf.Abs(i) * 0.08f)), i == 0 ? gold : green, Vector2.zero);
                vh.AddVert(foot + Vector2.right * slot * 0.045f, green, Vector2.zero);
                vh.AddTriangle(s, s + 1, s + 2);
            }
            if (block != Block.Flower && block != Block.GlowButton) return;
            // A round head for the flower and the mushroom.
            Color head = world.Palette(block);
            head.a = alpha;
            Pane(vh, root + Vector2.up * slot * tall, slot * 0.15f, head);
        }
    }

    /// <summary>A plain dot that lights up when something is in reach.</summary>
    public class CrosshairGraphic : Graphic
    {
        bool aimed, open;

        public void Show(bool hasTarget, bool canPlace)
        {
            if (hasTarget == aimed && canPlace == open) return;
            aimed = hasTarget;
            open = canPlace;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Dot(vh, 5.4f, new Color(0.16f, 0.11f, 0.27f, 0.8f));
            Dot(vh, 3.6f, aimed || open ? new Color(1f, 0.8f, 0.38f) : new Color(1f, 1f, 1f, 0.6f));
        }

        static void Dot(VertexHelper vh, float radius, Color color)
        {
            const int Sides = 14;
            int s = vh.currentVertCount;
            for (int i = 0; i < Sides; i++)
            {
                float angle = i * Mathf.PI * 2f / Sides;
                vh.AddVert(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, color, Vector2.zero);
            }
            for (int i = 1; i < Sides - 1; i++) vh.AddTriangle(s, s + i, s + i + 1);
        }
    }
}
