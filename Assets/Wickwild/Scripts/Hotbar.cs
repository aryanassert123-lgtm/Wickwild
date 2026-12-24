using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>Crosshair, the nine slots at the bottom of the screen, and the bag. Makes its own canvas.</summary>
    public class Hotbar : MonoBehaviour
    {
        [SerializeField] BlockTool tool;

        const float Slot = 66f, Gap = 7f, Bottom = 26f;

        HotbarGraphic bar;
        CrosshairGraphic cross;
        Text[] counts;
        Text label;
        int shown = -1;
        float labelUntil;
        BlockWorld world;
        GameMenu menu;
        SignGraphic arrow;
        WickVitals vitals;
        BagGraphic bag;
        float bagSeen;
        public GameMenu Menu => menu;
        Text[] bagCounts;
        Text bagTitle, sign;
        Region region;
        bool regionKnown;
        float regionSince, signStart = -99f, nextRegionLook;
        static readonly string[] RegionNames = { "Puffwood", "Emberwood", "Frostfell", "Glowmere", "Sunflats", "Cinderpeaks" };

        void Start()
        {
            Canvas canvas = UiKit.Canvas("Hotbar Canvas", transform, 0);

            int n = BlockTool.BarSize;
            float width = n * Slot + (n - 1) * Gap;
            var world = FindAnyObjectByType<BlockWorld>();
            bar = Child<HotbarGraphic>("Slots", canvas.transform, new Vector2(0.5f, 0f), new Vector2(0f, Bottom + Slot * 0.5f), new Vector2(width, Slot));
            bar.Setup(world, Slot, Gap);
            cross = Child<CrosshairGraphic>("Crosshair", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));

            Font font = UiKit.TitleFont, words = UiKit.TextFont;
            counts = new Text[n];
            for (int i = 0; i < n; i++)
            {
                counts[i] = Label($"Count {i + 1}", bar.transform, font, 19, TextAnchor.LowerRight);
                Rect(counts[i], new Vector2(0.5f, 0.5f), new Vector2((i - (n - 1) * 0.5f) * (Slot + Gap) - 5f, 3f), new Vector2(Slot, Slot));
            }
            label = Label("Name", canvas.transform, font, 26, TextAnchor.MiddleCenter);
            Rect(label, new Vector2(0.5f, 0f), new Vector2(0f, Bottom + Slot + 68f), new Vector2(500f, 36f));
            sign = Label("Region", canvas.transform, font, 58, TextAnchor.MiddleCenter);
            Rect(sign, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(900f, 80f));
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
            bagTitle = Label("Bag Title", bag.transform, font, 36, TextAnchor.MiddleCenter);
            bagTitle.text = "Bag";
            Rect(bagTitle, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(700f, 40f));
            Text help = Label("Bag Help", bag.transform, words, 19, TextAnchor.MiddleCenter);
            Rect(help, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(760f, 30f));
            help.text = "Click: put it in the chosen slot   ·   1 to 9: put it in that slot   ·   Tab: close";
            bag.gameObject.SetActive(false);
            this.world = world;
            GameHud.Make(transform, canvas, tool, world);
            menu = GameMenu.Make(transform, tool, world);
            arrow = Child<SignGraphic>("Region Line", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -205f), new Vector2(420f, 12f));
            arrow.canvasRenderer.SetAlpha(0f);
            vitals = WickVitals.Of(tool);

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
            text.alignment = anchor;
            text.verticalOverflow = VerticalWrapMode.Overflow;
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
            float seen = Mathf.Clamp01(Mathf.Min(age * 1.5f, (4f - age) * 1.2f));
            sign.canvasRenderer.SetAlpha(seen);
            arrow.canvasRenderer.SetAlpha(seen);
            arrow.rectTransform.localScale = new Vector3(Mathf.SmoothStep(0.2f, 1f, age * 1.4f), 1f, 1f);
            sign.rectTransform.anchoredPosition = new Vector2(0f, -160f + 14f * (1f - Mathf.SmoothStep(0f, 1f, age * 1.6f)));
        }

        void Update()
        {
            label.canvasRenderer.SetAlpha(Mathf.Clamp01((labelUntil - Time.time) * 3f));
            cross.Show(tool.HasTarget, tool.CanPlace, tool.Progress);
            NameRegion();
            if (!BlockTool.BagOpen) { bagSeen = 0f; return; }
            bagSeen = Mathf.MoveTowards(bagSeen, 1f, Time.unscaledDeltaTime * 6f);
            bag.rectTransform.localScale = Vector3.one * (0.92f + 0.08f * Mathf.Sin(bagSeen * Mathf.PI * 0.5f) + 0.025f * Mathf.Sin(bagSeen * Mathf.PI));
            UseBag();
        }
    }

    /// <summary>A thin golden line with a small pane in the middle, under the name of a region.</summary>
    public class SignGraphic : Graphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            Vector2 c = r.center;
            for (int side = -1; side <= 1; side += 2)
                UiKit.Quad(vh, c + new Vector2(side * 12f, -1.5f), c + new Vector2(side * 12f, 1.5f), new Vector2(c.x + side * r.width * 0.5f, c.y + 1.5f), new Vector2(c.x + side * r.width * 0.5f, c.y - 1.5f), UiKit.Gold, UiKit.Gold, UiKit.Clear(UiKit.Gold, 0f), UiKit.Clear(UiKit.Gold, 0f));
            UiKit.Quad(vh, c + Vector2.left * 7f, c + Vector2.up * 7f, c + Vector2.right * 7f, c + Vector2.down * 7f, UiKit.Gold, UiKit.Gold, UiKit.Gold, UiKit.Gold);
        }
    }

    /// <summary>All slots and their little blocks in one mesh, so the whole bar is a single draw call.</summary>
    public class HotbarGraphic : ItemGraphic
    {
        BlockTool tool;
        float lift = 1f, frame, frameSpeed;
        int selected = -1;
        readonly int[] had = new int[BlockTool.BarSize], held = new int[BlockTool.BarSize];
        readonly float[] jump = new float[BlockTool.BarSize];
        bool known;

        public void Show(BlockTool blockTool)
        {
            tool = blockTool;
            if (selected < 0) frame = tool.Selected;
            if (selected != tool.Selected) lift = 0f;
            selected = tool.Selected;
            for (int i = 0; i < had.Length; i++)
            {
                int item = tool.ItemIn(i), count = tool.Count(item);
                if (known && (item != held[i] || count > had[i])) jump[i] = 1f;
                held[i] = item;
                had[i] = count;
            }
            known = true;
            SetVerticesDirty();
        }

        void Update()
        {
            if (tool == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            bool busy = lift < 1f || Mathf.Abs(frame - selected) > 0.001f || Mathf.Abs(frameSpeed) > 0.01f;
            lift = Mathf.Min(1f, lift + dt * 6f);
            // A quick spring that goes a little too far.
            for (float left = dt; left > 0f; left -= 0.008f)
            {
                float d = Mathf.Min(left, 0.008f);
                frameSpeed += ((selected - frame) * 620f - frameSpeed * 36f) * d;
                frame += frameSpeed * d;
            }
            for (int i = 0; i < jump.Length; i++) { busy |= jump[i] > 0f; jump[i] = Mathf.MoveTowards(jump[i], 0f, dt * 4f); }
            if (busy) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (tool == null) return;
            int n = BlockTool.BarSize;
            float width = n * slot + (n - 1) * gap;
            var tray = new Rect(-width * 0.5f - 9f, -slot * 0.5f - 9f, width + 18f, slot + 18f);
            UiKit.Pane(vh, tray, 20f, new Color(0.13f, 0.09f, 0.23f, 0.50f), new Color(0.13f, 0.09f, 0.23f, 0.72f));
            for (int i = 0; i < n; i++) Pane(vh, new Vector2((i - (n - 1) * 0.5f) * (slot + gap), 0f), slot * 0.5f, new Color(0.24f, 0.17f, 0.35f, 0.78f));
            var f = new Vector2((frame - (n - 1) * 0.5f) * (slot + gap), 5f * Mathf.Sin(lift * Mathf.PI * 0.5f));
            UiKit.Disc(vh, f, slot * 0.95f, new Color(1f, 0.70f, 0.30f, 0.34f), new Color(1f, 0.70f, 0.30f, 0f), 24);
            Pane(vh, f, slot * 0.5f + 5f, new Color(1f, 0.76f, 0.34f, 1f));
            Pane(vh, f, slot * 0.5f + 1f, new Color(0.20f, 0.13f, 0.31f, 1f));
            Pane(vh, f, slot * 0.5f - 3f, new Color(0.42f, 0.28f, 0.46f, 1f));
            for (int i = 0; i < n; i++)
            {
                int item = tool.ItemIn(i);
                bool chosen = i == selected;
                float hop = Mathf.Sin(jump[i] * Mathf.PI);
                var centre = new Vector2((i - (n - 1) * 0.5f) * (slot + gap), (chosen ? 5f * Mathf.Sin(lift * Mathf.PI * 0.5f) + 5f * Mathf.Sin(lift * Mathf.PI) : 0f) + hop * 7f);
                Item(vh, centre, (chosen ? 1.12f : 1f) * (1f + 0.22f * hop), BlockTool.Items[item], tool.Count(item) == 0 ? 0.25f : 1f);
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
            var wide = new Rect(-4000f, -3000f, 8000f, 6000f);
            UiKit.Box(vh, wide, new Color(0.10f, 0.06f, 0.20f, 0.45f));
            UiKit.Pane(vh, UiKit.Grow(area, 4f), 26f, new Color(0.42f, 0.30f, 0.50f, 0.95f));
            UiKit.Pane(vh, area, 24f, new Color(0.18f, 0.13f, 0.30f, 0.97f), new Color(0.11f, 0.07f, 0.20f, 0.97f));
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

        public override Texture mainTexture => UiKit.Icons;

        protected void Item(VertexHelper vh, Vector2 centre, float scale, Block block, float fade)
        {
            int i = System.Array.IndexOf(BlockTool.Items, block);
            if (i >= 0) UiKit.Icon(vh, centre, slot * 0.86f * scale, i, new Color(1f, 1f, 1f, fade));
        }

        protected static void Pane(VertexHelper vh, Vector2 c, float r, Color color)
        {
            float cut = r * 0.32f;
            int s = vh.currentVertCount;
            foreach (var (x, y) in new[] { (-r + cut, -r), (r - cut, -r), (r, -r + cut), (r, r - cut), (r - cut, r), (-r + cut, r), (-r, r - cut), (-r, -r + cut) })
                vh.AddVert(c + new Vector2(x, y), color, Vector2.zero);
            for (int i = 1; i < 7; i++) vh.AddTriangle(s, s + i, s + i + 1);
        }
    }

    /// <summary>A plain dot that lights up when something is in reach.</summary>
    public class CrosshairGraphic : Graphic
    {
        bool aimed, open;
        float done;

        public void Show(bool hasTarget, bool canPlace, float progress)
        {
            if (hasTarget == aimed && canPlace == open && Mathf.Abs(progress - done) < 0.004f) return;
            aimed = hasTarget;
            open = canPlace;
            done = progress;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Dot(vh, 5.4f, new Color(0.16f, 0.11f, 0.27f, 0.8f));
            Dot(vh, 3.6f, aimed || open ? new Color(1f, 0.8f, 0.38f) : new Color(1f, 1f, 1f, 0.6f));
            if (done <= 0.02f) return;
            // How far a block is broken.
            var ink = new Color(0.16f, 0.11f, 0.27f, 0.75f);
            UiKit.Arc(vh, Vector2.zero, 12f, 18.5f, 0f, 360f, ink, ink);
            UiKit.Arc(vh, Vector2.zero, 13.5f, 17f, 0f, 360f * Mathf.Clamp01(done), new Color(1f, 0.62f, 0.32f), new Color(1f, 0.82f, 0.42f));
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
