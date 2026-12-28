using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>
    /// The menu behind Esc, the settings, and what is shown when the flame goes out. Works with the mouse, the keyboard and
    /// a gamepad alike.
    /// </summary>
    [DefaultExecutionOrder(5)]
    public class GameMenu : MonoBehaviour
    {
        enum Page { None, Pause, Settings, Controls, Lost }

        /// <summary>A menu has the player's attention, so the world leaves the mouse and keys alone.</summary>
        public static bool Open { get; private set; }

        class Line
        {
            public string Name, Help;
            public Action Do;
            public int Option = -1;
            public Rect Area;
            public float Lit;
        }

        static readonly (string keys, string what)[] Keys =
        {
            ("W A S D", "Walk. With Shift: run, uses breath"), ("Space", "Jump. Again in the air: glide"), ("C", "Slide while running, roll when landing"),
            ("Left mouse", "Blade of light, 3 blows"), ("Right mouse", "Feed or pet"), ("B", "Build mode: left breaks, right places"), ("Scroll, 1 to 9", "Choose a slot"), ("Middle mouse", "Pick the block you look at"),
            ("Tab", "Bag. Drag things out of it to drop them"), ("G", "Drop one of what is in hand"), ("X", "Flame fox. In the air: hawk dive"), ("F", "Eat the plant in hand"), ("L", "Lantern away or out"), ("V", "Change the view. Alt + scroll: zoom"), ("R", "Back to the start"),
        };

        Page page;
        readonly List<Line> lines = new List<Line>();
        int chosen;
        float shown, lostAt, held;
        bool dragging;
        Vector2 lastMouse;
        Canvas canvas;
        MenuGraphic back;
        Text title, below, help;
        readonly List<Text> names = new List<Text>(), amounts = new List<Text>(), keyTexts = new List<Text>();
        WickVitals vitals;
        WickFeel feel;
        OrbitCamera orbit;
        BlockWorld world;

        const float Wide = 560f, High = 58f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => Open = false;

        public static GameMenu Make(Transform parent, BlockTool tool, BlockWorld blockWorld)
        {
            var menu = new GameObject("Game Menu").AddComponent<GameMenu>();
            menu.transform.SetParent(parent, false);
            menu.vitals = WickVitals.Of(tool);
            menu.feel = tool.GetComponent<WickFeel>();
            menu.orbit = Camera.main.GetComponent<OrbitCamera>();
            menu.world = blockWorld;
            menu.Build();
            return menu;
        }

        void Build()
        {
            canvas = UiKit.Canvas("Menu Canvas", transform, 20);
            back = UiKit.Child<MenuGraphic>("Back", canvas.transform, Vector2.zero, Vector2.zero, Vector2.zero);
            UiKit.Fill(back.rectTransform);
            title = UiKit.Label("Title", canvas.transform, true, 74, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, 300f), new Vector2(1200f, 100f));
            below = UiKit.Label("Below Title", canvas.transform, false, 26, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, 240f), new Vector2(1200f, 40f));
            help = UiKit.Label("Help", canvas.transform, false, 22, TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(1300f, 40f));
            canvas.gameObject.SetActive(false);
            vitals.Died += OnDied;
            GameOptions.Changed += Fit;
        }

        void Fit()
        {
            // Not while the slider itself is being pulled, or it would run away from the mouse.
            if (!dragging) UiKit.Fit(canvas);
        }

        void OnDestroy()
        {
            if (vitals != null) vitals.Died -= OnDied;
            GameOptions.Changed -= Fit;
            if (page != Page.None) Time.timeScale = 1f;
            Open = false;
        }

        void OnDied()
        {
            lostAt = Time.unscaledTime;
            Show(Page.Lost);
        }

        // ---------------------------------------------------------------- pages

        /// <summary>Opens or closes the pause menu, as Esc does.</summary>
        public void Toggle() => Show(page == Page.None ? Page.Pause : page == Page.Settings || page == Page.Controls ? Page.Pause : Page.None);

        void Show(Page next)
        {
            if (page == Page.Lost && next == Page.Pause) next = Page.Lost;
            page = next;
            Open = page != Page.None;
            Time.timeScale = Open && page != Page.Lost ? 0f : 1f;
            orbit.SetCursor(!Open);
            dragging = false;
            if (!Open) return;
            UiKit.Fit(canvas);
            canvas.gameObject.SetActive(true);
            lines.Clear();
            void Add(string name, string words, Action act, int option = -1) => lines.Add(new Line { Name = name, Help = words, Do = act, Option = option });
            below.text = "";
            switch (page)
            {
                case Page.Pause:
                    title.text = "Wickwild";
                    below.text = "The world waits for you";
                    Add("Continue", "Back into the world", () => Show(Page.None));
                    Add("Settings", "Sound, view, interface and danger", () => Show(Page.Settings));
                    Add("Controls", "What every key does", () => Show(Page.Controls));
                    Add("Save and leave", "Your world is saved, then the game ends", Leave);
                    break;
                case Page.Settings:
                    title.text = "Settings";
                    for (int i = 0; i < GameOptions.All.Length; i++) Add(GameOptions.All[i].Name, GameOptions.All[i].Help, null, i);
                    Add("Back", "", () => Show(Page.Pause));
                    break;
                case Page.Controls:
                    title.text = "Controls";
                    Add("Back", "", () => Show(Page.Pause));
                    break;
                case Page.Lost:
                    title.text = "Your flame went out";
                    below.text = vitals.Cause;
                    Add("Light it again", "A little way back, where it was safe. You keep everything you carry", () => Rise(false));
                    Add("Return to the start", "Where your story began. You keep everything you carry", () => Rise(true));
                    break;
            }
            chosen = 0;
            shown = 0f;
            Lay();
        }

        void Rise(bool atStart)
        {
            Show(Page.None);
            vitals.Revive(atStart);
        }

        void Leave()
        {
            world.Save();
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Lay()
        {
            bool settings = page == Page.Settings, controls = page == Page.Controls;
            float top = settings ? 190f : controls ? -330f : 130f, step = settings ? 62f : 76f;
            title.rectTransform.anchoredPosition = new Vector2(0f, settings || controls ? 370f : 290f);
            below.rectTransform.anchoredPosition = new Vector2(0f, 222f);
            if (settings) top = 270f;
            for (int i = 0; i < lines.Count; i++) lines[i].Area = new Rect(-Wide * (settings ? 0.68f : 0.5f), top - i * step - High * 0.5f, Wide * (settings ? 1.36f : 1f), settings ? 52f : High);

            while (names.Count < lines.Count) names.Add(UiKit.Label("Line", canvas.transform, true, 28, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(500f, 50f)));
            while (amounts.Count < lines.Count) amounts.Add(UiKit.Label("Amount", canvas.transform, true, 24, TextAnchor.MiddleRight, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130f, 50f)));
            for (int i = 0; i < names.Count; i++)
            {
                bool used = i < lines.Count, option = used && lines[i].Option >= 0;
                names[i].enabled = used;
                amounts[i].enabled = option;
                if (!used) continue;
                Rect a = lines[i].Area;
                names[i].text = lines[i].Name;
                names[i].alignment = option ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
                names[i].fontSize = option ? 24 : 28;
                names[i].rectTransform.anchoredPosition = option ? new Vector2(a.xMin + 270f, a.center.y) : a.center;
                amounts[i].rectTransform.anchoredPosition = new Vector2(a.xMax - 82f, a.center.y);
            }
            int rows = controls ? Keys.Length : 0;
            while (keyTexts.Count < rows * 2)
            {
                bool key = keyTexts.Count % 2 == 0;
                keyTexts.Add(UiKit.Label("Key", canvas.transform, key, key ? 21 : 22, key ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 34f)));
            }
            for (int i = 0; i < keyTexts.Count; i++)
            {
                keyTexts[i].enabled = i < rows * 2;
                if (i >= rows * 2) continue;
                int row = i / 2;
                float y = 282f - row * 38f;
                keyTexts[i].text = i % 2 == 0 ? Keys[row].keys : Keys[row].what;
                keyTexts[i].color = i % 2 == 0 ? UiKit.Gold : UiKit.Cream;
                keyTexts[i].rectTransform.anchoredPosition = new Vector2(i % 2 == 0 ? -240f : 100f, y);
            }
        }

        // ---------------------------------------------------------------- every frame

        void Update()
        {
            Keyboard k = Keyboard.current;
            Gamepad g = Gamepad.current;
            bool esc = k != null && k.escapeKey.wasPressedThisFrame && !BlockTool.BagOpen && !ShopPanel.Busy || g != null && g.startButton.wasPressedThisFrame;
            if (page == Page.None)
            {
                if (esc && !vitals.Dead && !Journey.Travelling) { Show(Page.Pause); Sound(true); }
                else { FadeOut(); return; }
            }
            else if (esc || g != null && g.buttonEast.wasPressedThisFrame) { if (page != Page.Lost) { Toggle(); Sound(false); } }
            if (page == Page.None) return;

            float dt = Time.unscaledDeltaTime;
            // The picture closes round the place where the flame went out, and only then come the words.
            float wait = page == Page.Lost ? 1.5f : 0f;
            if (page != Page.Lost || Time.unscaledTime - lostAt > wait) shown = Mathf.MoveTowards(shown, 1f, dt * (page == Page.Lost ? 1.6f : 6f));
            if (shown > 0.6f) Steer(k, g, dt);
            if (page == Page.None) return;
            Draw(dt);
        }

        void Sound(bool accept) => feel.PlaySound(accept ? feel.Sounds.Accept : feel.Sounds.Select, accept ? 0.55f : 0.4f);

        void Choose(int i)
        {
            if (i == chosen) return;
            chosen = i;
            Sound(false);
        }

        void Steer(Keyboard k, Gamepad g, float dt)
        {
            bool P(Key key) => k != null && k[key].wasPressedThisFrame;
            if (P(Key.DownArrow) || P(Key.S) || g != null && g.dpad.down.wasPressedThisFrame) Choose((chosen + 1) % lines.Count);
            if (P(Key.UpArrow) || P(Key.W) || g != null && g.dpad.up.wasPressedThisFrame) Choose((chosen + lines.Count - 1) % lines.Count);

            Mouse m = Mouse.current;
            bool click = false;
            if (m != null)
            {
                Vector2 screen = m.position.ReadValue();
                RectTransformUtility.ScreenPointToLocalPointInRectangle(back.rectTransform, screen, null, out Vector2 at);
                click = m.leftButton.wasPressedThisFrame;
                if (!m.leftButton.isPressed && dragging) { dragging = false; Fit(); }
                if ((screen - lastMouse).sqrMagnitude > 1f || click)
                    for (int i = 0; i < lines.Count && !dragging; i++)
                        if (lines[i].Area.Contains(at)) { Choose(i); if (click && lines[i].Option >= 0) dragging = true; }
                if (click && !lines[chosen].Area.Contains(at)) click = false;
                lastMouse = screen;
                if (dragging && lines[chosen].Option >= 0)
                {
                    Rect s = Slider(lines[chosen].Area);
                    GameOptions.Option o = GameOptions.All[lines[chosen].Option];
                    float before = GameOptions.Get(o.Kind);
                    GameOptions.Set(o.Kind, Mathf.Lerp(o.Least, o.Most, Mathf.InverseLerp(s.xMin, s.xMax, at.x)));
                    if (!Mathf.Approximately(before, GameOptions.Get(o.Kind))) Sound(false);
                }
            }
            Line line = lines[chosen];
            if (line.Option >= 0)
            {
                bool left = k != null && (k.leftArrowKey.isPressed || k.aKey.isPressed) || g != null && g.dpad.left.isPressed, right = k != null && (k.rightArrowKey.isPressed || k.dKey.isPressed) || g != null && g.dpad.right.isPressed;
                if (!left && !right) held = 0f;
                else
                {
                    // Once at first, then faster while it is held.
                    if (held == 0f || held > 0.4f)
                    {
                        GameOptions.Option o = GameOptions.All[line.Option];
                        GameOptions.Set(o.Kind, GameOptions.Get(o.Kind) + (right ? o.Step : -o.Step));
                        Sound(false);
                        if (held > 0.4f) held = 0.33f;
                    }
                    held += dt;
                }
                return;
            }
            if (click || P(Key.Enter) || P(Key.NumpadEnter) || P(Key.Space) || g != null && g.buttonSouth.wasPressedThisFrame)
            {
                Sound(true);
                line.Do?.Invoke();
            }
        }

        public static Rect Slider(Rect area) => new Rect(area.center.x - 30f, area.center.y - 6f, 240f, 12f);

        void Draw(float dt)
        {
            float ease = Mathf.SmoothStep(0f, 1f, shown);
            title.color = UiKit.Clear(page == Page.Lost ? new Color(1f, 0.72f, 0.58f) : UiKit.Gold, ease);
            title.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, ease);
            below.color = UiKit.Clear(UiKit.Cream, ease * 0.9f);
            help.text = lines[chosen].Help;
            help.color = UiKit.Clear(UiKit.Mist, ease);
            back.Rows.Clear();
            for (int i = 0; i < lines.Count; i++)
            {
                Line l = lines[i];
                l.Lit = Mathf.MoveTowards(l.Lit, i == chosen ? 1f : 0f, dt * 9f);
                float come = Mathf.Clamp01(ease * 1.6f - i * 0.05f);
                float share = -1f;
                if (l.Option >= 0)
                {
                    GameOptions.Option o = GameOptions.All[l.Option];
                    share = Mathf.InverseLerp(o.Least, o.Most, GameOptions.Get(o.Kind));
                    amounts[i].text = GameOptions.Say(o.Kind);
                    amounts[i].color = UiKit.Clear(Color.Lerp(UiKit.Cream, UiKit.Gold, l.Lit), come);
                }
                names[i].color = UiKit.Clear(Color.Lerp(UiKit.Cream, l.Option >= 0 ? UiKit.Gold : UiKit.Ink, l.Lit), come);
                names[i].GetComponent<Outline>().effectColor = new Color(0.13f, 0.09f, 0.23f, l.Option >= 0 ? 0.9f : 0.9f * (1f - l.Lit));
                back.Rows.Add((l.Area, l.Lit, share, come));
            }
            for (int i = 0; i < keyTexts.Count; i++) if (keyTexts[i].enabled) keyTexts[i].canvasRenderer.SetAlpha(ease);
            float gone = page == Page.Lost ? Mathf.Clamp01((Time.unscaledTime - lostAt) / 1.6f) : 0f;
            back.Set(page == Page.Lost ? Mathf.SmoothStep(0f, 1f, gone) : 0f, page == Page.Lost ? 0f : ease, page == Page.Controls || page == Page.Settings ? ease : 0f, page == Page.Settings ? -270f : -385f, Eye());
        }

        /// <summary>Where Wick is in the picture, from -0.5 to 0.5.</summary>
        Vector2 Eye()
        {
            Camera c = Camera.main;
            if (c == null || orbit.FirstPerson) return Vector2.zero;
            Vector3 p = c.WorldToViewportPoint(vitals.transform.position + Vector3.up * 0.9f);
            return p.z < 0f ? Vector2.zero : new Vector2(Mathf.Clamp01(p.x) - 0.5f, Mathf.Clamp01(p.y) - 0.5f);
        }

        void FadeOut()
        {
            if (!canvas.gameObject.activeSelf) return;
            shown = Mathf.MoveTowards(shown, 0f, Time.unscaledDeltaTime * 8f);
            if (shown > 0f && lines.Count > 0) Draw(Time.unscaledDeltaTime); else canvas.gameObject.SetActive(false);
        }

        /// <summary>For tests: which page is open, and pressing a line by its name.</summary>
        public string PageNow => page.ToString();
        public bool Press(string name)
        {
            Line l = lines.Find(x => x.Name == name);
            l?.Do?.Invoke();
            return l != null;
        }
    }

    /// <summary>Dims the world, draws the lines of a menu, and closes like an eye when the flame goes out.</summary>
    public class MenuGraphic : Graphic
    {
        public readonly List<(Rect area, float lit, float share, float come)> Rows = new List<(Rect, float, float, float)>();
        float closed, dim, board, floor = -385f;
        Vector2 eye;

        public void Set(float close, float dark, float panel, float bottom, Vector2 wick)
        {
            floor = bottom;
            eye = wick;
            closed = close;
            dim = dark;
            board = panel;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (dim > 0f)
            {
                Color a = new Color(0.10f, 0.06f, 0.20f, 0.62f * dim), b = new Color(0.10f, 0.06f, 0.20f, 0.88f * dim);
                UiKit.Quad(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin), b, a, a, b);
            }
            if (closed > 0f)
            {
                if (closed > 0.985f) UiKit.Box(vh, UiKit.Grow(r, 50f), new Color(0.07f, 0.04f, 0.14f, 1f));
                Vector2 at0 = r.center + new Vector2(eye.x * r.width, eye.y * r.height);
                float far = r.size.magnitude * 1.05f, hole = Mathf.Lerp(far, -90f, Mathf.Pow(closed, 0.6f));
                var night = new Color(0.07f, 0.04f, 0.14f, Mathf.Clamp01(closed * 3f));
                UiKit.Arc(vh, at0, hole, hole + 90f, 0f, 360f, UiKit.Clear(night, 0f), night, 64);
                UiKit.Arc(vh, at0, hole + 90f, far * 2f + 90f, 0f, 360f, night, night, 64);
                // One last spark in the dark.
                float spark = Mathf.InverseLerp(0.55f, 1f, closed);
                if (spark > 0f)
                {
                    var at = new Vector2(r.center.x, r.center.y + 390f);
                    UiKit.Disc(vh, at, 90f, new Color(1f, 0.5f, 0.3f, 0.22f * spark), new Color(1f, 0.5f, 0.3f, 0f), 32);
                    UiKit.Fire(vh, at, 54f * (0.8f + 0.2f * spark), UiKit.Clear(UiKit.Flame, spark), UiKit.Clear(new Color(1f, 0.90f, 0.55f), spark), Time.unscaledTime * 0.6f);
                }
            }
            if (board > 0f)
            {
                var plate = new Rect(-440f, floor, 880f, 445f - floor);
                UiKit.Pane(vh, UiKit.Grow(plate, 3f), 26f, new Color(0.42f, 0.30f, 0.50f, 0.9f * board));
                UiKit.Pane(vh, plate, 24f, new Color(0.17f, 0.12f, 0.29f, 0.94f * board), new Color(0.11f, 0.07f, 0.20f, 0.94f * board));
            }
            foreach (var (area, lit, share, come) in Rows)
            {
                if (come <= 0f) continue;
                Rect a = area;
                a.x += (1f - come) * -40f;
                bool option = share >= 0f;
                if (option)
                {
                    if (lit > 0f) UiKit.Pane(vh, a, 10f, new Color(0.42f, 0.30f, 0.50f, 0.55f * lit * come));
                    Rect s = GameMenu.Slider(a);
                    UiKit.Pane(vh, s, 5f, new Color(0.30f, 0.21f, 0.40f, come));
                    if (share > 0.01f) UiKit.Pane(vh, new Rect(s.x, s.y, s.width * share, s.height), 5f, UiKit.Clear(Color.Lerp(new Color(1f, 0.62f, 0.36f), UiKit.Gold, lit), come));
                    var knob = new Vector2(s.x + s.width * share, s.center.y);
                    float k = 11f + 3f * lit;
                    UiKit.Pane(vh, new Rect(knob.x - k, knob.y - k, k * 2f, k * 2f), k * 0.6f, UiKit.Clear(UiKit.Ink, come));
                    k -= 3f;
                    UiKit.Pane(vh, new Rect(knob.x - k, knob.y - k, k * 2f, k * 2f), k * 0.6f, UiKit.Clear(UiKit.Cream, come));
                    continue;
                }
                a = UiKit.Grow(a, 5f * lit);
                UiKit.Pane(vh, UiKit.Grow(a, 3f), 16f, UiKit.Clear(Color.Lerp(new Color(0.42f, 0.30f, 0.50f), new Color(1f, 0.90f, 0.62f), lit), come));
                UiKit.Pane(vh, a, 14f, UiKit.Clear(Color.Lerp(new Color(0.25f, 0.18f, 0.37f), new Color(1f, 0.80f, 0.42f), lit), come), UiKit.Clear(Color.Lerp(new Color(0.17f, 0.12f, 0.28f), new Color(0.98f, 0.58f, 0.32f), lit), come));
            }
        }
    }
}
