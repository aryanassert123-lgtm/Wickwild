using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>
    /// Powers for trying things out: P opens it at the right side of the screen, O flies. The game goes on behind it, and
    /// the walking keys keep working.
    /// </summary>
    public class CheatPanel : MonoBehaviour
    {
        /// <summary>The mouse belongs to the panel.</summary>
        public static bool Open { get; private set; }
        /// <summary>Nothing hurts Wick, and they are never out of breath.</summary>
        public static bool God { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Open = God = false; }

        const float Wide = 330f, High = 42f, Gap = 6f;

        class Row
        {
            public Func<string> Words, Right;
            public Func<bool> On;
            public Action<float> Do; // where it was clicked, 0 left to 1 right
            public Rect Area;
            public Text Text, Side;
        }

        readonly List<Row> rows = new List<Row>();
        readonly HashSet<int2> seen = new HashSet<int2>(); // towns Wick has jumped to already
        readonly Dictionary<TownKind, (Town town, bool there)> next = new Dictionary<TownKind, (Town, bool)>();
        BlockWorld world;
        WickController wick;
        OrbitCamera orbit;
        PanelGraphic back;
        CanvasGroup all;
        RectTransform panel;
        float shown, nextLook;

        public static CheatPanel Make(Transform parent, BlockTool tool, BlockWorld blockWorld)
        {
            var made = new GameObject("Cheat Panel").AddComponent<CheatPanel>();
            made.transform.SetParent(parent, false);
            made.world = blockWorld;
            made.wick = tool.GetComponent<WickController>();
            made.Build();
            return made;
        }

        void Build()
        {
            Open = false;
            Canvas canvas = UiKit.Canvas("Cheat Canvas", transform, 4);
            all = canvas.gameObject.AddComponent<CanvasGroup>();
            all.alpha = 0f;

            Add(() => "God mode", () => God ? "on" : "off", () => God, _ => SetGod(!God));
            Add(() => "Fly  (O)", () => WickController.Flying ? "on" : "off", () => WickController.Flying, _ => SetFly(!WickController.Flying));
            Add(() => "Fly speed", () => $"-   {WickController.FlySpeed:F0}   +", null, x => WickController.FlySpeed = Mathf.Clamp(WickController.FlySpeed * (x < 0.75f ? 1f / 1.5f : 1.5f), 5f, 80f));
            Travel("Camp", TownKind.Camp);
            Travel("Village", TownKind.Village);
            Travel("Town", TownKind.Town);
            Travel("City", TownKind.City);
            Add(() => "Back to the start", () => "", null, _ => wick.JumpHome());
            Add(() => "Bandits attack this town", () => "", null, _ => { TownLife t = TownLife.Active.Find(l => l.Work != null); if (t != null) t.StartRaid(); });
            Add(() => "One year later (a day)", () => "", null, _ => { var d = FindAnyObjectByType<DayNight>(); if (d != null) d.Pass(24f); });
            Add(() => "Make it day", () => "", null, _ => Hour(10f));
            Add(() => "Make it night", () => "", null, _ => Hour(23f));

            float tall = rows.Count * (High + Gap) + 118f;
            back = UiKit.Child<PanelGraphic>("Panel", canvas.transform, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(Wide, tall));
            panel = back.rectTransform;
            UiKit.Label("Title", panel, true, 32, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(Wide, 40f)).text = "Cheats";
            UiKit.Label("Help", panel, false, 16, TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(Wide, 40f)).text = "P: close   ·   Flying: Space up, C down\nShift: three times as fast";
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                float y = tall * 0.5f - 64f - i * (High + Gap);
                r.Area = new Rect(-Wide * 0.5f + 16f, y - High, Wide - 32f, High);
                r.Text = UiKit.Label("Row " + i, panel, false, 20, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0f, r.Area.center.y), new Vector2(Wide - 60f, High));
                r.Side = UiKit.Label("Side " + i, panel, true, 18, TextAnchor.MiddleRight, new Vector2(0.5f, 0.5f), new Vector2(0f, r.Area.center.y), new Vector2(Wide - 60f, High));
                r.Text.text = r.Words();
            }
        }

        void Add(Func<string> words, Func<string> right, Func<bool> on, Action<float> act) => rows.Add(new Row { Words = words, Right = right, On = on, Do = act });

        void Travel(string name, TownKind kind) => Add(() => "Go to: " + name, () => next.TryGetValue(kind, out var n) && n.there ? $"{Away(n.town):F0}" : world.Endless ? "none near" : "after the portal", null, _ => Go(kind));

        float Away(in Town t) => math.distance(new float2(wick.transform.position.x, wick.transform.position.z), t.Middle);

        // ---------------------------------------------------------------- the powers

        public void SetGod(bool on)
        {
            God = on;
            if (on) wick.Vitals.Set(100f, 100f);
        }

        public void SetFly(bool on) => WickController.Flying = on;

        void Hour(float hour)
        {
            var day = FindAnyObjectByType<DayNight>();
            if (day != null) day.SetHour(hour);
        }

        static int2 CellOf(in Town t) => (int2)math.floor((float2)t.Middle / LandShape.TownCell);

        /// <summary>The nearest one of a kind where Wick has not jumped to yet.</summary>
        bool Find(TownKind kind, out Town best)
        {
            best = default;
            if (!world.Endless) return false;
            var p = new float2(wick.transform.position.x, wick.transform.position.z);
            int2 home = (int2)math.floor(p / LandShape.TownCell);
            float least = float.MaxValue;
            for (int ring = 0; ring <= 9; ring++)
            {
                // Nothing further out can be nearer than this.
                if (least < (ring - 1) * LandShape.TownCell) break;
                for (int x = -ring; x <= ring; x++)
                for (int z = -ring; z <= ring; z++)
                {
                    if (math.max(math.abs(x), math.abs(z)) != ring) continue;
                    Town t = LandProbe.TownIn(home + new int2(x, z), world.Seed);
                    if (t.Is != kind || seen.Contains(CellOf(t)) || t.Outside(p) < 6f) continue;
                    float far = math.distance(p, t.Middle);
                    if (far >= least) continue;
                    least = far;
                    best = t;
                }
            }
            return best.Kind > 0;
        }

        /// <summary>Jumps to the next one. Clicking again goes on to one that was not visited yet.</summary>
        public bool Go(TownKind kind)
        {
            if (!Find(kind, out Town t)) return false;
            seen.Add(CellOf(t));
            // An open spot near the middle: beside the fire, or on the square.
            Vector2 spot = kind == TownKind.Camp ? new Vector2(3.9f, -3.9f) : kind == TownKind.Village ? new Vector2(0.5f, 6.5f) : new Vector2(0.5f, 11.5f);
            wick.JumpTo(new Vector3(t.Middle.x + spot.x, t.Level + 0.1f, t.Middle.y + spot.y));
            nextLook = 0f;
            return true;
        }

        // ---------------------------------------------------------------- every frame

        void Show(bool open)
        {
            if (Open == open) return;
            Open = open;
            if (orbit == null) orbit = Camera.main.GetComponent<OrbitCamera>();
            orbit.SetCursor(!open);
            nextLook = 0f;
        }

        void OnDisable() => Open = false;

        void Update()
        {
            if (GameMenu.Open || BlockTool.BagOpen || ShopPanel.Busy || wick.Vitals.Dead || Journey.Travelling)
            {
                if (Open) { Open = false; if (!GameMenu.Open && !BlockTool.BagOpen && !ShopPanel.Open && !LawPanel.Open && !CityPanel.Open && orbit != null) orbit.SetCursor(true); }
            }
            else if (Keyboard.current != null)
            {
                if (Keyboard.current.pKey.wasPressedThisFrame) Show(!Open);
                if (Keyboard.current.oKey.wasPressedThisFrame) SetFly(!WickController.Flying);
            }

            shown = Mathf.MoveTowards(shown, Open ? 1f : 0f, Time.unscaledDeltaTime * 7f);
            float ease = Mathf.SmoothStep(0f, 1f, shown);
            all.alpha = ease;
            panel.anchoredPosition = new Vector2(Mathf.Lerp(Wide * 0.5f, -Wide * 0.5f - 22f, ease), 0f);
            if (shown <= 0f) return;

            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + 1.5f;
                foreach (TownKind kind in new[] { TownKind.Camp, TownKind.Village, TownKind.Town, TownKind.City }) next[kind] = (Find(kind, out Town t) ? t : default, t.Kind > 0);
            }

            int over = -1;
            float across = 0f;
            Mouse mouse = Mouse.current;
            if (Open && mouse != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, mouse.position.ReadValue(), null, out Vector2 at))
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Area.Contains(at)) { over = i; across = Mathf.InverseLerp(rows[i].Area.xMin, rows[i].Area.xMax, at.x); }
            if (over >= 0 && mouse.leftButton.wasPressedThisFrame) rows[over].Do(across);

            for (int i = 0; i < rows.Count; i++)
            {
                string side = rows[i].Right();
                if (rows[i].Side.text != side) rows[i].Side.text = side;
                bool lit = rows[i].On != null && rows[i].On();
                rows[i].Side.color = lit ? UiKit.Gold : UiKit.Cream;
                back.Set(i, rows[i].Area, lit, i == over);
            }
        }
    }

    /// <summary>The panes behind the words of the cheat panel.</summary>
    public class PanelGraphic : Graphic
    {
        readonly List<(Rect area, bool on, bool over)> rows = new List<(Rect, bool, bool)>();

        public void Set(int i, Rect area, bool on, bool over)
        {
            while (rows.Count <= i) rows.Add(default);
            if (rows[i].area == area && rows[i].on == on && rows[i].over == over) return;
            rows[i] = (area, on, over);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            UiKit.Pane(vh, UiKit.Grow(r, 4f), 24f, new Color(0.42f, 0.30f, 0.50f, 0.95f));
            UiKit.Pane(vh, r, 22f, new Color(0.18f, 0.13f, 0.30f, 0.95f), new Color(0.11f, 0.07f, 0.20f, 0.95f));
            foreach (var (area, on, over) in rows)
            {
                if (over || on) UiKit.Pane(vh, UiKit.Grow(area, 2f), 10f, over ? UiKit.Gold : new Color(0.80f, 0.56f, 0.30f, 1f));
                UiKit.Pane(vh, area, 9f, on ? new Color(0.45f, 0.29f, 0.30f, 1f) : over ? new Color(0.36f, 0.26f, 0.46f, 1f) : new Color(0.27f, 0.20f, 0.40f, 1f));
            }
        }
    }
}
