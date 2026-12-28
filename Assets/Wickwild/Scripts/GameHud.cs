using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>
    /// Everything on the screen that tells how Wick is doing: flame and breath over the slots, coloured edges when something
    /// happens, a compass, notes about what was picked up, and what can be done with the thing in view.
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        WickVitals vitals;
        WickController wick;
        BlockTool tool;
        BlockWorld world;
        DayNight day;
        Canvas canvas, edgeCanvas;
        CanvasGroup all;
        VitalsGraphic bars;
        EdgeGraphic edges;
        CompassGraphic compass;
        PickupGraphic notes;
        Text healthNumber, prompt, promptKey;
        PromptGraphic promptBack;
        Text[] letters, placeNames, noteTexts;
        float nextLook, nextBeat, promptShown;
        string promptWords = "", promptButton = "";
        Creatures creatures;

        public static GameHud Make(Transform parent, Canvas on, BlockTool blockTool, BlockWorld blockWorld)
        {
            var hud = new GameObject("Game Hud").AddComponent<GameHud>();
            hud.transform.SetParent(parent, false);
            hud.Setup(on, blockTool, blockWorld);
            return hud;
        }

        void Setup(Canvas on, BlockTool blockTool, BlockWorld blockWorld)
        {
            canvas = on;
            tool = blockTool;
            world = blockWorld;
            wick = tool.GetComponent<WickController>();
            vitals = WickVitals.Of(wick);
            day = FindAnyObjectByType<DayNight>();
            all = canvas.gameObject.AddComponent<CanvasGroup>();

            edgeCanvas = UiKit.Canvas("Edges Canvas", transform, -5);
            edges = UiKit.Child<EdgeGraphic>("Edges", edgeCanvas.transform, Vector2.zero, Vector2.zero, Vector2.zero);
            UiKit.Fill(edges.rectTransform);
            edges.Setup(vitals);

            bars = UiKit.Child<VitalsGraphic>("Flame and Breath", canvas.transform, new Vector2(0.5f, 0f), new Vector2(0f, 130f), new Vector2(650f, 34f));
            bars.Setup(vitals, wick);
            healthNumber = UiKit.Label("Flame Number", bars.transform, true, 19, TextAnchor.MiddleRight, new Vector2(0.5f, 0.5f), new Vector2(-44f, 0f), new Vector2(60f, 30f));

            compass = UiKit.Child<CompassGraphic>("Compass", canvas.transform, new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(540f, 34f));
            compass.Setup(vitals, day);
            letters = new Text[8];
            string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            for (int i = 0; i < 8; i++) { letters[i] = UiKit.Label("Way " + names[i], compass.transform, true, i % 2 == 0 ? 23 : 15, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(50f, 30f)); letters[i].text = names[i]; }
            placeNames = new Text[3];
            for (int i = 0; i < 3; i++) placeNames[i] = UiKit.Label("Place " + i, compass.transform, false, 16, TextAnchor.UpperCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, -38f), new Vector2(260f, 24f));

            notes = UiKit.Child<PickupGraphic>("Picked Up", canvas.transform, new Vector2(1f, 0f), new Vector2(-170f, 250f), new Vector2(280f, 330f));
            notes.Setup(world, 44f, 0f);
            noteTexts = new Text[PickupGraphic.Most];
            for (int i = 0; i < noteTexts.Length; i++) noteTexts[i] = UiKit.Label("Note " + i, notes.transform, false, 20, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, 40f));
            tool.Collected += notes.Add;

            promptBack = UiKit.Child<PromptGraphic>("Prompt", canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -92f), new Vector2(200f, 40f));
            promptKey = UiKit.Label("Prompt Key", promptBack.transform, true, 18, TextAnchor.MiddleCenter, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(60f, 30f));
            prompt = UiKit.Label("Prompt Words", promptBack.transform, false, 20, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(300f, 30f));

            combat = WickCombat.Of(wick);
            foes = UiKit.Child<FoeGraphic>("Foes", edgeCanvas.transform, Vector2.zero, Vector2.zero, Vector2.zero);
            UiKit.Fill(foes.rectTransform);
            foes.Setup(combat);
            UiKit.Fill(UiKit.Child<SpeechGraphic>("Speech", edgeCanvas.transform, Vector2.zero, Vector2.zero, Vector2.zero).rectTransform);
            power = UiKit.Child<PowerGraphic>("Power", canvas.transform, new Vector2(0.5f, 0f), new Vector2(386f, 59f), new Vector2(64f, 64f));
            power.Setup(combat);
            UiKit.Label("Power Key", power.transform, true, 17, TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(-7f, 9f), new Vector2(26f, 24f)).text = "X";
            var build = UiKit.Child<BuildGraphic>("Build Mode", canvas.transform, new Vector2(0.5f, 0f), new Vector2(-386f, 59f), new Vector2(64f, 64f));
            build.Setup(tool);
            UiKit.Label("Build Key", build.transform, true, 17, TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(-7f, 9f), new Vector2(26f, 24f)).text = "B";

            GameOptions.Changed += Fit;
            Fit();
        }
        WickCombat combat;
        FoeGraphic foes;
        PowerGraphic power;

        void OnDestroy()
        {
            GameOptions.Changed -= Fit;
            if (tool != null && notes != null) tool.Collected -= notes.Add;
        }

        void Fit()
        {
            UiKit.Fit(canvas);
            UiKit.Fit(edgeCanvas);
            compass.gameObject.SetActive(GameOptions.Get(GameOptions.Kind.Compass) > 0.5f);
        }

        void LateUpdate()
        {
            if (Camera.main == null) return;
            float dt = Time.unscaledDeltaTime;
            // The game steps back behind menus.
            all.alpha = Mathf.MoveTowards(all.alpha, GameMenu.Open || vitals.Dead ? 0f : 1f, dt * 5f);

            int now = Mathf.CeilToInt(vitals.Health);
            if (now != written) { written = now; healthNumber.text = now.ToString(); }
            healthNumber.color = vitals.Health < 30f ? Color.Lerp(UiKit.Cream, UiKit.Flame, 0.5f + 0.5f * Mathf.Sin(Time.time * 7f)) : UiKit.Cream;
            if (!vitals.Dead && vitals.Health < 28f && Time.time > nextBeat && Time.deltaTime > 0f)
            {
                nextBeat = Time.time + Mathf.Lerp(0.55f, 1.15f, vitals.Health / 28f);
                WickFeel feel = wick.GetComponent<WickFeel>();
                feel.PlaySound(feel.Sounds.Beat, Mathf.Lerp(0.9f, 0.4f, vitals.Health / 28f));
                edges.Beat();
            }

            if (compass.isActiveAndEnabled) TurnCompass();
            notes.Write(noteTexts);
            Prompt(dt);
        }

        Town town;
        bool townKnown;
        string townName = "";
        float nextTown;

        void TurnCompass()
        {
            float yaw = Camera.main.transform.eulerAngles.y;
            if (Time.time >= nextTown)
            {
                nextTown = Time.time + 1f;
                townKnown = Towns.Nearest(world, wick.transform.position, out town);
                if (townKnown) townName = Towns.NameOf(town);
            }
            compass.Town(townKnown, new Vector2(town.Middle.x - wick.transform.position.x, town.Middle.y - wick.transform.position.z), town.Radius);
            compass.Turn(yaw, wick.transform.position, world.StartColumn);
            for (int i = 0; i < 8; i++)
            {
                float off = Mathf.DeltaAngle(yaw, i * 45f);
                letters[i].rectTransform.anchoredPosition = new Vector2(CompassGraphic.X(off), 1f);
                Color c = i == 0 ? UiKit.Gold : UiKit.Cream;
                c.a = CompassGraphic.Seen(off) * (i % 2 == 0 ? 1f : 0.6f);
                letters[i].color = c;
            }
            for (int i = 0; i < 3; i++)
            {
                bool shown = compass.PlaceAt(i, out float off, out float far);
                placeNames[i].enabled = shown && Mathf.Abs(off) < 16f;
                if (!placeNames[i].enabled) continue;
                placeNames[i].text = (i == 0 ? "Start  " : i == 2 ? townName + "  " : "Your flame went out here  ") + Mathf.RoundToInt(far);
                placeNames[i].rectTransform.anchoredPosition = new Vector2(CompassGraphic.X(off), -36f);
                placeNames[i].color = UiKit.Clear(i == 0 ? UiKit.Gold : i == 2 ? UiKit.Cream : UiKit.Mist, Mathf.InverseLerp(16f, 9f, Mathf.Abs(off)));
            }
        }

        /// <summary>One short line under the crosshair: which button does something useful right now.</summary>
        void Prompt(float dt)
        {
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + 0.12f;
                string words = "", button = "";
                if (creatures == null) creatures = Creatures.Around;
                Transform eye = Camera.main.transform;
                Creature seen = creatures != null && !BlockTool.BagOpen && wick.HandsFree ? creatures.LookedAt(eye.position, eye.forward, 12f, 5.5f) : null;
                Person person = !BlockTool.BagOpen && !ShopPanel.Busy && wick.HandsFree ? TownLife.Aimed(eye.position, eye.forward, 14f) : null;
                if (person != null) { button = "RMB"; string mood = TownTalk.FeelingName(person.Feels); words = person.Now == Person.State.Down && !person.Hostile ? $"Help {person.Called} up" : person.Stall != null && person.Stall.Selling ? $"{Shops.Title(person.Stall.Trade)}: trade with {person.Called}" : person.Job is Job.Steward or Job.Clerk && CityPanel.Speaks(person) ? $"City hall: speak with {person.Called}" : tool.HoldsPlant ? $"Give the {BlockTool.ItemNames[tool.ItemIn(tool.Selected)]} to {person.Called}" : $"{person.Name}, {TownTalk.Title(person)}, {person.Age}" + (person.Busying != "" ? "  ·  " + person.Busying : mood == "" ? "" : "  ·  " + mood); }
                else if (seen != null && !seen.Dead && Time.time - seen.HitAt > 6f && !seen.Kind.Flies && !seen.Kind.Snuffs)
                {
                    button = "RMB";
                    words = tool.HoldsPlant && seen.Kind.Plants ? $"Feed the {seen.Kind.Name}" : $"Pet the {seen.Kind.Name}";
                }
                else if (!BlockTool.BagOpen && !ShopPanel.Busy && wick.HandsFree && Travellers.Around?.Prompt(eye.position, eye.forward) is string road) { button = "RMB"; words = road; }
                else if (!BlockTool.BagOpen && !ShopPanel.Busy && wick.HandsFree && TownLife.SignSeen(eye.position, eye.forward, wick.transform.position, out int house) is TownLife town) { button = "RMB"; words = town.Council.Mine.ContainsKey(house) ? "Your house" : $"House for sale: {town.Council.Price(house)} coins"; }
                else if (!tool.Building && !BlockTool.BagOpen && !ShopPanel.Busy && wick.HandsFree && TownLaw.Loot(eye.position, eye.forward, wick.transform.position, out Good loot, out _) != null) { button = "RMB"; words = $"Steal {TownWork.Word(loot)}"; }
                else if (vitals.Eating) { button = "F"; words = "Eating ..."; }
                else if (vitals.CanEat && vitals.Health < 85f) { button = "F"; words = $"Eat the {BlockTool.ItemNames[tool.ItemIn(tool.Selected)]}  +{WickVitals.Food(tool.Held):F0}"; }
                if (words.Length > 0 && (words != promptWords || button != promptButton))
                {
                    promptWords = words;
                    promptButton = button;
                    prompt.text = words;
                    promptKey.text = button;
                    float key = button.Length > 1 ? 58f : 32f, wide = prompt.preferredWidth + key + 40f;
                    promptBack.rectTransform.sizeDelta = new Vector2(wide, 40f);
                    promptBack.Key = key;
                    promptKey.rectTransform.anchoredPosition = new Vector2(10f + key * 0.5f, 0f);
                    prompt.rectTransform.anchoredPosition = new Vector2(22f + key + 150f, 0f);
                }
                promptWanted = words.Length > 0;
            }
            promptShown = Mathf.MoveTowards(promptShown, promptWanted ? 1f : 0f, dt * 7f);
            float ease = Mathf.SmoothStep(0f, 1f, promptShown);
            promptBack.Fraction = vitals.Bite;
            promptBack.canvasRenderer.SetAlpha(ease);
            prompt.canvasRenderer.SetAlpha(ease);
            promptKey.canvasRenderer.SetAlpha(ease);
            promptBack.rectTransform.anchoredPosition = new Vector2(0f, -92f - 10f * (1f - ease));
        }
        bool promptWanted;
        int written = -1;
    }

    /// <summary>Bright while build mode is on, dim while it is off, and nearly gone while the lantern is away.</summary>
    public class BuildGraphic : Graphic
    {
        public override Texture mainTexture => UiKit.Icons;
        BlockTool tool;
        float lit, pop = 1f;
        bool on, away;

        public void Setup(BlockTool of) => tool = of;

        void Update()
        {
            if (tool == null) return;
            bool busy = away != WickController.LanternAway || pop < 1f || lit != (on ? 1f : 0f);
            away = WickController.LanternAway;
            if (on != tool.Building) { on = tool.Building; pop = 0f; busy = true; }
            lit = Mathf.MoveTowards(lit, on ? 1f : 0f, Time.deltaTime * 6f);
            pop = Mathf.MoveTowards(pop, 1f, Time.deltaTime * 3.5f);
            if (busy) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Vector2 c = rectTransform.rect.center;
            float jump = Mathf.Sin(pop * Mathf.PI);
            Color rim = Color.Lerp(new Color(0.42f, 0.30f, 0.50f, 0.95f), UiKit.Gold, lit);
            if (lit > 0f) UiKit.Disc(vh, c, 52f, new Color(1f, 0.70f, 0.30f, 0.40f * lit), new Color(1f, 0.70f, 0.30f, 0f), 28);
            UiKit.Disc(vh, c, 36f + jump * 6f, rim, rim, 28);
            UiKit.Disc(vh, c, 32f, new Color(0.24f, 0.17f, 0.35f, 0.96f), new Color(0.13f, 0.09f, 0.23f, 0.96f), 28);
            UiKit.Icon(vh, c, 42f * (1f + 0.25f * jump), 0, new Color(1f, 1f, 1f, away ? 0.15f : Mathf.Lerp(0.4f, 1f, lit)));
        }
    }

    /// <summary>What X does right now, and how long until it is ready again.</summary>
    public class PowerGraphic : Graphic
    {
        public override Texture mainTexture => UiKit.Icons;
        WickCombat combat;
        float ready = 1f, wait;
        bool air;

        public void Setup(WickCombat of) => combat = of;

        void Update()
        {
            if (combat == null) return;
            bool wasAir = air;
            air = combat.InAir;
            float was = wait;
            wait = combat.Wait;
            if (was > 0f && wait <= 0f) ready = 0f;
            bool busy = ready < 1f || !Mathf.Approximately(was, wait) || air != wasAir;
            ready = Mathf.MoveTowards(ready, 1f, Time.deltaTime * 3.5f);
            if (busy) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (combat == null) return;
            Rect r = rectTransform.rect;
            float pop = Mathf.Sin(ready * Mathf.PI);
            UiKit.Disc(vh, r.center, 36f + pop * 6f, new Color(0.42f, 0.30f, 0.50f, 0.95f), new Color(0.42f, 0.30f, 0.50f, 0.95f), 28);
            UiKit.Disc(vh, r.center, 32f, new Color(0.24f, 0.17f, 0.35f, 0.96f), new Color(0.13f, 0.09f, 0.23f, 0.96f), 28);
            UiKit.Arc(vh, r.center, 32f, 36f, 0f, 360f * (1f - wait), UiKit.Gold, UiKit.Gold);
            UiKit.Icon(vh, r.center, 46f * (1f + 0.25f * pop), air ? UiKit.SlamIcon : UiKit.ThrowIcon, new Color(1f, 1f, 1f, wait > 0f ? 0.4f : 1f));
        }
    }

    /// <summary>What people say, over their heads. The nearest ones are heard best.</summary>
    public class SpeechGraphic : Graphic
    {
        const int Most = 6;
        readonly List<Text> texts = new List<Text>();
        readonly List<(Vector2 at, Feeling feels, float alpha, float size)> signs = new List<(Vector2, Feeling, float, float)>();

        /// <summary>A small picture of a feeling.</summary>
        static void Sign(VertexHelper vh, Vector2 c, Feeling f, float a, float k)
        {
            Color C(float r, float g, float b) => new Color(r, g, b, a);
            void Box(float x, float y, float w, float h, Color t) => UiKit.Box(vh, new Rect(c.x + x * k, c.y + y * k, w * k, h * k), t);
            void Tri(Vector2 p, Vector2 q, Vector2 r, Color t) => UiKit.Quad(vh, c + p * k, c + q * k, c + r * k, c + r * k, t, t, t, t);
            UiKit.Disc(vh, c, 19f * k, C(0.42f, 0.30f, 0.50f), C(0.42f, 0.30f, 0.50f), 20);
            UiKit.Disc(vh, c, 16.5f * k, C(1f, 0.97f, 0.88f), C(1f, 0.97f, 0.88f), 20);
            Color ink = C(0.24f, 0.17f, 0.35f);
            switch (f)
            {
                case Feeling.Thankful:
                    Color red = C(0.92f, 0.28f, 0.40f);
                    UiKit.Disc(vh, c + new Vector2(-4.2f, 3f) * k, 5.2f * k, red, red, 14);
                    UiKit.Disc(vh, c + new Vector2(4.2f, 3f) * k, 5.2f * k, red, red, 14);
                    Tri(new Vector2(-9f, 1.2f), new Vector2(9f, 1.2f), new Vector2(0f, -10f), red);
                    break;
                case Feeling.Happy: case Feeling.Sad: case Feeling.Lonely: case Feeling.Bored: case Feeling.Angry:
                    Color skin = f == Feeling.Happy ? C(1f, 0.80f, 0.32f) : f == Feeling.Angry ? C(0.95f, 0.42f, 0.32f) : f == Feeling.Bored ? C(0.76f, 0.74f, 0.84f) : C(0.52f, 0.68f, 0.95f);
                    UiKit.Disc(vh, c, 12f * k, skin, skin, 20);
                    Box(-6f, 1.5f, 3f, 4.5f, ink);
                    Box(3f, 1.5f, 3f, 4.5f, ink);
                    if (f == Feeling.Happy) { Box(-5f, -5.5f, 10f, 2.4f, ink); Box(-7f, -3.6f, 2.6f, 2.4f, ink); Box(4.4f, -3.6f, 2.6f, 2.4f, ink); }
                    else if (f == Feeling.Bored) Box(-5f, -5f, 10f, 2.2f, ink);
                    else { Box(-4.5f, -4.4f, 9f, 2.3f, ink); Box(-6.8f, -6.6f, 2.6f, 2.6f, ink); Box(4.2f, -6.6f, 2.6f, 2.6f, ink); }
                    if (f == Feeling.Angry) { Tri(new Vector2(-9f, 9f), new Vector2(-1f, 5.6f), new Vector2(-8f, 6.4f), ink); Tri(new Vector2(9f, 9f), new Vector2(1f, 5.6f), new Vector2(8f, 6.4f), ink); }
                    if (f == Feeling.Sad) UiKit.Disc(vh, c + new Vector2(8f, -2f) * k, 3f * k, C(0.24f, 0.45f, 0.95f), C(0.24f, 0.45f, 0.95f), 10);
                    break;
                case Feeling.Afraid:
                    Box(-2.2f, -3f, 4.4f, 13f, C(0.95f, 0.42f, 0.32f));
                    Box(-2.2f, -9.5f, 4.4f, 4.4f, C(0.95f, 0.42f, 0.32f));
                    break;
                case Feeling.Tired:
                    foreach (var (x, y, s) in new[] { (-5f, -4f, 9f), (4f, 4.5f, 6.5f) })
                    {
                        Box(x - s * 0.5f, y + s * 0.32f, s, s * 0.22f, ink);
                        Box(x - s * 0.5f, y - s * 0.54f, s, s * 0.22f, ink);
                        UiKit.Quad(vh, c + new Vector2(x + s * 0.18f, y + s * 0.4f) * k, c + new Vector2(x + s * 0.5f, y + s * 0.4f) * k, c + new Vector2(x - s * 0.18f, y - s * 0.4f) * k, c + new Vector2(x - s * 0.5f, y - s * 0.4f) * k, ink, ink, ink, ink);
                    }
                    break;
                case Feeling.Hungry:
                    Color crust = C(0.80f, 0.50f, 0.26f), crumb = C(0.96f, 0.78f, 0.48f);
                    UiKit.Pane(vh, new Rect(c.x - 10f * k, c.y - 6f * k, 20f * k, 12f * k), 5f * k, crust);
                    for (int i = -1; i <= 1; i++) Box(i * 5.4f - 1.2f, 0f, 2.4f, 4.6f, crumb);
                    break;
            }
        }

        readonly List<(Rect area, float alpha, Vector2 foot)> panes = new List<(Rect, float, Vector2)>();
        bool drawn;

        protected override void Start()
        {
            base.Start();
            if (!Application.isPlaying) return;
            for (int i = 0; i < Most; i++)
            {
                Text t = UiKit.Label("Words " + i, transform, false, 19, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 60f));
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.color = UiKit.Ink;
                UnityEngine.Object.Destroy(t.GetComponent<Outline>());
                t.enabled = false;
                texts.Add(t);
            }
        }

        void LateUpdate()
        {
            Camera c = Camera.main;
            if (c == null || texts.Count == 0) return;
            panes.Clear();
            TownLife.Words.RemoveAll(w => Time.time > w.Until);
            int used = 0;
            Rect r = rectTransform.rect;
            foreach (TownLife.Said w in TownLife.Words)
            {
                if (used >= Most) break;
                Vector3 v = c.WorldToViewportPoint(w.Head);
                if (v.z < 0.4f || v.z > 20f || v.x < -0.05f || v.x > 1.05f || v.y < -0.05f || v.y > 1.1f) continue;
                Text t = texts[used++];
                t.enabled = true;
                if (t.text != w.Text) t.text = w.Text;
                float wide = Mathf.Min(300f, t.preferredWidth + 4f), high = t.preferredHeight;
                float pop = Mathf.Clamp01((Time.time - w.From) * 7f), a = Mathf.Min(pop, Mathf.Clamp01((w.Until - Time.time) * 4f));
                var foot = new Vector2(Mathf.Lerp(r.xMin, r.xMax, v.x), Mathf.Lerp(r.yMin, r.yMax, v.y));
                var area = new Rect(foot.x - wide * 0.5f - 14f, foot.y + 14f + 8f * pop, wide + 28f, high + 16f);
                t.rectTransform.sizeDelta = new Vector2(wide + 2f, high + 4f);
                t.rectTransform.anchoredPosition = area.center - r.center;
                t.canvasRenderer.SetAlpha(a);
                panes.Add((area, a, foot));
            }
            for (int i = used; i < texts.Count; i++) texts[i].enabled = false;
            signs.Clear();
            foreach (TownLife life in TownLife.Active)
                foreach (Person p in life.Close2)
                {
                    float age = Time.time - p.EmoteFrom;
                    if (age > 2.8f || p.Feels == Feeling.Content || TownLife.Words.Exists(w => w.Who == p)) continue;
                    Vector3 v = c.WorldToViewportPoint(p.Place + Vector3.up * (2.0f * p.Size + p.Rise));
                    if (v.z < 0.4f || v.z > 16f) continue;
                    signs.Add((new Vector2(Mathf.Lerp(r.xMin, r.xMax, v.x), Mathf.Lerp(r.yMin, r.yMax, v.y) + 22f + 8f * Mathf.Clamp01(age * 5f)), p.Feels, Mathf.Min(Mathf.Clamp01(age * 6f), Mathf.Clamp01((2.8f - age) * 3f)), Mathf.Clamp(9f / v.z, 0.55f, 1.15f)));
                }
            if (panes.Count > 0 || signs.Count > 0 || drawn) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            drawn = panes.Count > 0 || signs.Count > 0;
            foreach (var (at, feels, a, size) in signs) Sign(vh, at, feels, a, size);
            foreach (var (area, a, foot) in panes)
            {
                Color rim = UiKit.Clear(new Color(0.42f, 0.30f, 0.50f), 0.95f * a), paper = UiKit.Clear(UiKit.Cream, 0.96f * a);
                UiKit.Pane(vh, UiKit.Grow(area, 3f), 11f, rim);
                UiKit.Quad(vh, new Vector2(foot.x - 9f, area.yMin), new Vector2(foot.x + 9f, area.yMin), new Vector2(foot.x, area.yMin - 13f), new Vector2(foot.x, area.yMin - 13f), rim, rim, rim, rim);
                UiKit.Pane(vh, area, 9f, paper);
            }
        }
    }

    /// <summary>How much an animal has left, over its head for a while after a blow, and little numbers that jump off it.</summary>
    public class FoeGraphic : Graphic
    {
        WickCombat combat;
        class Number { public Text Words; public Vector3 At; public float Born = -9f, Side; }
        readonly List<Number> numbers = new List<Number>();
        readonly Dictionary<Creature, float> shown = new Dictionary<Creature, float>();
        int next;
        bool drawn;

        public void Setup(WickCombat of)
        {
            combat = of;
            combat.Hit += OnHit; Person.Hit += OnPerson; Walker.Hit += OnPerson;
            for (int i = 0; i < 8; i++) numbers.Add(new Number { Words = UiKit.Label("Blow " + i, transform, true, 30, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(90f, 40f)) });
            foreach (Number n in numbers) n.Words.enabled = false;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (combat != null) combat.Hit -= OnHit;
            Person.Hit -= OnPerson;
            Walker.Hit -= OnPerson;
        }

        readonly Dictionary<IHurt, float> people = new Dictionary<IHurt, float>();
        void OnPerson(IHurt p, float harm)
        {
            if (!people.ContainsKey(p)) people[p] = Mathf.Clamp01((p.Health + harm) / p.MostHealth);
            Number n = numbers[next++ % numbers.Count];
            n.At = p.Place + Vector3.up * 1.5f * p.Tall;
            n.Born = Time.time;
            n.Side = UnityEngine.Random.Range(-1f, 1f);
            n.Words.text = Mathf.RoundToInt(harm).ToString();
            n.Words.fontSize = 30;
        }

        void OnHit(Creature c, float harm)
        {
            if (!shown.ContainsKey(c)) shown[c] = c.HealthLeft;
            Number n = numbers[next++ % numbers.Count];
            n.At = c.Centre + Vector3.up * (0.3f + c.HitRadius * 0.6f);
            n.Born = Time.time;
            n.Side = UnityEngine.Random.Range(-1f, 1f);
            n.Words.text = Mathf.RoundToInt(harm * 10f).ToString();
            n.Words.fontSize = harm > 3f ? 38 : 28;
        }

        bool On(Vector3 place, out Vector2 at)
        {
            Camera c = Camera.main;
            at = default;
            if (c == null) return false;
            Vector3 v = c.WorldToViewportPoint(place);
            Rect r = rectTransform.rect;
            at = new Vector2(Mathf.Lerp(r.xMin, r.xMax, v.x), Mathf.Lerp(r.yMin, r.yMax, v.y));
            return v.z > 0.3f && v.z < 45f;
        }

        void LateUpdate()
        {
            if (combat == null) return;
            foreach (Number n in numbers)
            {
                float t = (Time.time - n.Born) / 0.8f;
                bool on = On(n.At, out Vector2 at) && t < 1f;
                n.Words.enabled = on;
                if (!on) continue;
                float leap = Mathf.Sin(Mathf.Clamp01(t * 1.4f) * Mathf.PI * 0.62f);
                n.Words.rectTransform.anchoredPosition = at - rectTransform.rect.center + new Vector2(n.Side * 46f * t, 30f + 52f * leap);
                n.Words.rectTransform.localScale = Vector3.one * (1f + 0.6f * Mathf.Exp(-t * 11f));
                n.Words.color = UiKit.Clear(Color.Lerp(UiKit.Cream, UiKit.Gold, t * 2f), Mathf.Clamp01((1f - t) * 3f));
            }
            if (shown.Count > 0 || people.Count > 0 || drawn) SetVerticesDirty();
        }

        static readonly List<Creature> gone = new List<Creature>();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            drawn = false;
            gone.Clear();
            foreach (Creature c in new List<Creature>(shown.Keys))
            {
                float age = c == null ? 99f : Time.time - c.HitAt;
                if (age > 4f || c.Dead && age > 0.7f) { gone.Add(c); continue; }
                shown[c] = Mathf.MoveTowards(shown[c], c.HealthLeft, Time.deltaTime * (age > 0.35f ? 0.9f : 0f));
                if (!On(c.Centre + Vector3.up * (0.55f + c.HitRadius * 0.8f), out Vector2 at)) continue;
                drawn = true;
                float a = Mathf.Clamp01((4f - age) * 2f), wide = Mathf.Clamp(40f + c.Kind.Health * 4f, 48f, 170f);
                var r = new Rect(at.x - wide * 0.5f, at.y - 5f, wide, 10f);
                UiKit.Pane(vh, UiKit.Grow(r, 3f), 5f, new Color(0.13f, 0.09f, 0.23f, 0.88f * a));
                UiKit.Pane(vh, new Rect(r.x, r.y, r.width * shown[c], r.height), 3f, new Color(1f, 0.92f, 0.80f, a));
                if (c.HealthLeft > 0.01f) UiKit.Pane(vh, new Rect(r.x, r.y, r.width * c.HealthLeft, r.height), 3f, new Color(1f, 0.60f, 0.32f, a), new Color(0.90f, 0.28f, 0.32f, a));
            }
            foreach (Creature c in gone) shown.Remove(c);
            foreach (IHurt p in new List<IHurt>(people.Keys))
            {
                float age = Time.time - p.HitAt, left = Mathf.Clamp01(p.Health / p.MostHealth);
                if (p.Gone || age > 6f && !p.Fighting || p.Fallen && age > 1f) { people.Remove(p); continue; }
                people[p] = Mathf.MoveTowards(people[p], left, Time.deltaTime * (age > 0.35f ? 0.9f : 0f));
                if (!On(p.Place + Vector3.up * (2.05f * p.Tall), out Vector2 at)) continue;
                drawn = true;
                float wide = Mathf.Clamp(p.MostHealth * 1.1f, 48f, 104f);
                var r = new Rect(at.x - wide * 0.5f, at.y - 4f, wide, 9f);
                UiKit.Pane(vh, UiKit.Grow(r, 3f), 5f, new Color(0.13f, 0.09f, 0.23f, 0.88f));
                UiKit.Pane(vh, new Rect(r.x, r.y, r.width * people[p], r.height), 3f, new Color(1f, 0.92f, 0.80f));
                if (left > 0.01f) UiKit.Pane(vh, new Rect(r.x, r.y, r.width * left, r.height), 3f, new Color(1f, 0.60f, 0.32f), new Color(0.90f, 0.28f, 0.32f));
            }
        }
    }

    /// <summary>
    /// Flame on the left, breath on the right. The flame is ten panes of a lantern. What was just lost stays pale for a
    /// moment, so a hit can be read. Breath only shows while it is not full.
    /// </summary>
    public class VitalsGraphic : Graphic
    {
        public override Texture mainTexture => UiKit.Icons;

        const int Panes = 10;
        WickVitals vitals;
        WickController wick;
        float health = 100f, trail = 100f, trailWaits, breath = 100f, shake, grow, breathSeen, shine = 1f, redFlash;

        public void Setup(WickVitals of, WickController body)
        {
            vitals = of;
            wick = body;
            health = trail = vitals.Health;
            vitals.Hurt += OnHurt;
            vitals.Healed += OnHealed;
            vitals.Tired += OnTired;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (vitals == null) return;
            vitals.Hurt -= OnHurt;
            vitals.Healed -= OnHealed;
            vitals.Tired -= OnTired;
        }

        void OnHurt(float amount, Vector3? from)
        {
            trailWaits = 0.55f; // starts again with every hit, so a flurry adds up
            shake = Mathf.Clamp(0.4f + amount * 0.03f, 0.4f, 1.3f);
            redFlash = 1f;
        }
        void OnHealed(float amount) { shine = 0f; grow = 1f; }
        void OnTired() => breathShake = 1f;
        float breathShake;

        void Update()
        {
            if (vitals == null) return;
            float dt = Time.deltaTime;
            health = Mathf.Lerp(health, vitals.Health, 1f - Mathf.Exp(-22f * dt));
            trailWaits -= dt;
            if (trail < health) trail = health;
            else if (trailWaits <= 0f) trail = Mathf.MoveTowards(trail, health, dt * Mathf.Max(18f, (trail - health) * 2.5f));
            breath = Mathf.Lerp(breath, vitals.Stamina, 1f - Mathf.Exp(-18f * dt));
            bool wanted = vitals.Stamina < 99.5f || vitals.Exhausted;
            breathSeen = Mathf.MoveTowards(breathSeen, wanted ? 1f : 0f, dt * (wanted ? 7f : 1.6f));
            shake = Mathf.MoveTowards(shake, 0f, dt * 2.6f);
            breathShake = Mathf.MoveTowards(breathShake, 0f, dt * 2f);
            redFlash = Mathf.MoveTowards(redFlash, 0f, dt * 3.2f);
            grow = Mathf.MoveTowards(grow, 0f, dt * 2.4f);
            shine = Mathf.MoveTowards(shine, 1f, dt * 1.5f);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (vitals == null) return;
            Rect r = rectTransform.rect;
            float clock = Time.time, low = Mathf.InverseLerp(30f, 12f, vitals.Health), beat = low > 0f ? 0.5f + 0.5f * Mathf.Sin(clock * 7f) : 0f;
            float tremble = (shake * Mathf.Sin(clock * 61f) + low * 0.35f * Mathf.Sin(clock * 47f)) * 6f;

            // ---- the flame
            float half = r.width * 0.5f - 9f, left = r.xMin + tremble;
            var board = new Rect(left, r.center.y - 14f, half, 28f);
            UiKit.Pane(vh, UiKit.Grow(board, 3f), 10f, Color.Lerp(new Color(0.42f, 0.30f, 0.50f, 0.95f), UiKit.Flame, Mathf.Max(redFlash, beat * low)));
            UiKit.Pane(vh, board, 8f, new Color(0.13f, 0.09f, 0.23f, 0.94f));
            float start = board.xMin + 36f, wide = board.width - 36f - 44f, step = wide / Panes;
            bool poison = vitals.Poisoned;
            Color hot = poison ? new Color(0.70f, 0.88f, 0.36f) : Color.Lerp(new Color(1f, 0.68f, 0.32f), UiKit.Ember, low * 0.7f), deep = poison ? new Color(0.36f, 0.62f, 0.32f) : Color.Lerp(new Color(0.96f, 0.36f, 0.30f), new Color(0.70f, 0.10f, 0.26f), low * 0.7f);
            for (int i = 0; i < Panes; i++)
            {
                float jump = low * 2f * Mathf.Sin(clock * 19f + i * 1.7f) + (vitals.Eating ? 0f : grow * 5f * Mathf.Max(0f, Mathf.Sin((1f - grow) * 7f - i * 0.45f)));
                var pane = new Rect(start + i * step + 1.5f, board.yMin + 5f + jump, step - 3f, board.height - 10f);
                UiKit.Pane(vh, pane, 4f, new Color(0.30f, 0.21f, 0.40f, 1f));
                Part(vh, pane, Mathf.Clamp01((trail - i * 10f) / 10f), new Color(1f, 0.93f, 0.80f, 1f), new Color(1f, 0.82f, 0.72f, 1f));
                float lit = Mathf.Clamp01((health - i * 10f) / 10f), glint = Mathf.Clamp01(1f - Mathf.Abs(shine * 13f - 1.5f - i) * 0.7f) * (shine < 1f ? 1f : 0f), flick = 0.05f * Mathf.Sin(clock * 6f + i * 2.1f);
                Part(vh, pane, lit, Color.Lerp(hot, Color.white, glint + flick), Color.Lerp(deep, Color.white, glint * 0.7f));
                if (lit > 0.3f) UiKit.Box(vh, new Rect(pane.xMin + 4f, pane.yMax - 5f, Mathf.Max(0f, pane.width * lit - 8f), 2f), new Color(1f, 1f, 1f, 0.38f));
            }
            // The flame itself burns lower with less health.
            float size = Mathf.Lerp(17f, 33f, health * 0.01f) * (1f + 0.25f * grow);
            var hearth = new Vector2(board.xMin + 16f, board.center.y + 1f);
            UiKit.Disc(vh, hearth, 21f, UiKit.Clear(hot, 0.45f), UiKit.Clear(hot, 0f));
            UiKit.Fire(vh, hearth, size, poison ? deep : UiKit.Flame, poison ? hot : new Color(1f, 0.90f, 0.55f), clock);

            // ---- breath
            if (breathSeen <= 0f) return;
            float a = Mathf.SmoothStep(0f, 1f, breathSeen);
            bool tired = vitals.Exhausted;
            float wobble = breathShake * Mathf.Sin(clock * 55f) * 6f;
            var trough = new Rect(r.xMax - half + wobble, r.center.y - 9f, half, 18f);
            Color rim = tired ? Color.Lerp(new Color(0.42f, 0.30f, 0.50f), UiKit.Ember, 0.5f + 0.5f * Mathf.Sin(clock * 9f)) : new Color(0.42f, 0.30f, 0.50f);
            UiKit.Pane(vh, UiKit.Grow(trough, 3f), 8f, UiKit.Clear(rim, 0.95f * a));
            UiKit.Pane(vh, trough, 6f, new Color(0.13f, 0.09f, 0.23f, 0.94f * a));
            var full = new Rect(trough.xMin + 34f, trough.yMin + 4f, trough.width - 40f, trough.height - 8f);
            UiKit.Pane(vh, full, 4f, new Color(0.30f, 0.21f, 0.40f, a));
            float share = Mathf.Clamp01(breath * 0.01f);
            Color bright = tired ? new Color(0.94f, 0.52f, 0.48f) : Color.Lerp(new Color(1f, 0.80f, 0.42f), new Color(0.62f, 0.97f, 0.86f), Mathf.InverseLerp(0.15f, 0.45f, share)), dim = Color.Lerp(bright, UiKit.Ink, 0.32f);
            Part(vh, full, share, UiKit.Clear(bright, a), UiKit.Clear(dim, a));
            // From this mark on Wick can run again.
            if (tired) UiKit.Box(vh, new Rect(full.xMin + full.width * 0.3f - 1.5f, full.yMin - 2f, 3f, full.height + 4f), UiKit.Clear(UiKit.Cream, a));
float blow = wick.WantsToRun && !tired ? Mathf.Sin(clock * 13f) : 0f;
            UiKit.Icon(vh, new Vector2(trough.xMin + 17f + blow * 1.5f, trough.center.y), 34f + blow * 1.5f, UiKit.BreathIcon, tired ? new Color(1f, 0.62f, 0.58f, a) : new Color(1f, 1f, 1f, a));
        }

        /// <summary>A pane that is filled from the left.</summary>
        static void Part(VertexHelper vh, Rect r, float share, Color top, Color bottom)
        {
            if (share <= 0.01f) return;
            r.width *= share;
            UiKit.Pane(vh, r, Mathf.Min(4f, r.width * 0.4f), top, bottom);
        }
    }

    /// <summary>Colour at the edges of the picture: red when hurt, with an arc towards whoever did it, gold when healed, dark when the flame is low.</summary>
    public class EdgeGraphic : Graphic
    {
        WickVitals vitals;
        float hurt, healed, tired, beat, low, poison;
        readonly List<(Vector3 from, float born)> blows = new List<(Vector3, float)>();

        public void Setup(WickVitals of)
        {
            vitals = of;
            vitals.Hurt += OnHurt;
            vitals.Healed += OnHealed;
            vitals.Tired += OnTired;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (vitals == null) return;
            vitals.Hurt -= OnHurt;
            vitals.Healed -= OnHealed;
            vitals.Tired -= OnTired;
        }

        void OnHurt(float amount, Vector3? from)
        {
            hurt = Mathf.Max(hurt, Mathf.Lerp(0.45f, 1f, amount / 30f));
            if (!from.HasValue) return;
            if (blows.Count > 3) blows.RemoveAt(0);
            blows.Add((from.Value, Time.time));
        }
        void OnHealed(float amount) => healed = 1f;
        void OnTired() => tired = 1f;
        public void Beat() => beat = 1f;

        /// <summary>For tests: whether anything is drawn.</summary>
        public float Strength => Mathf.Max(hurt, healed, low);

        void Update()
        {
            if (vitals == null) return;
            float dt = Time.deltaTime;
            bool before = Busy;
            hurt = Mathf.MoveTowards(hurt, 0f, dt * 1.5f);
            healed = Mathf.MoveTowards(healed, 0f, dt * 1.1f);
            tired = Mathf.MoveTowards(tired, 0f, dt * 0.8f);
            beat = Mathf.MoveTowards(beat, 0f, dt * 2.4f);
            low = Mathf.MoveTowards(low, vitals.Dead ? 0f : Mathf.InverseLerp(38f, 14f, vitals.Health), dt * 1.5f);
            poison = Mathf.MoveTowards(poison, vitals.Poisoned ? 1f : 0f, dt * 2f);
            blows.RemoveAll(b => Time.time - b.born > 1.1f);
            if (before || Busy) SetVerticesDirty();
        }
        bool Busy => hurt > 0f || healed > 0f || tired > 0f || low > 0f || poison > 0f || blows.Count > 0;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (vitals == null || !Busy) return;
            float strong = GameOptions.Part(GameOptions.Kind.Flashes);
            Rect r = rectTransform.rect;
            Frame(vh, r, Mathf.Lerp(0.55f, 0.18f, low), new Color(0.62f, 0.02f, 0.16f, low * (0.80f + 0.20f * beat) * Mathf.Lerp(0.5f, 1f, strong)));
            Frame(vh, r, 0.72f, new Color(0.44f, 0.70f, 0.26f, poison * 0.26f * strong));
            Frame(vh, r, 0.70f, new Color(0.50f, 0.56f, 0.86f, tired * 0.36f * strong));
            Frame(vh, r, 0.66f, new Color(1f, 0.78f, 0.36f, healed * 0.40f * strong));
            Frame(vh, r, Mathf.Lerp(0.78f, 0.46f, hurt), new Color(0.94f, 0.20f, 0.26f, hurt * 0.72f * strong));
            if (Camera.main == null) return;
            Transform eye = Camera.main.transform;
            foreach (var (from, born) in blows)
            {
                Vector3 to = from - eye.position;
                float angle = Mathf.DeltaAngle(eye.eulerAngles.y, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg), age = (Time.time - born) / 1.1f, a = (1f - age) * (1f - age);
                float radius = 168f + 26f * Mathf.Exp(-age * 9f);
                var tone = new Color(1f, 0.32f, 0.30f, a);
                UiKit.Arc(vh, r.center, radius, radius + 9f, angle - 24f, angle + 24f, tone, tone, 16);
                UiKit.Arc(vh, r.center, radius + 9f, radius + 44f, angle - 24f, angle + 24f, UiKit.Clear(tone, 0.45f), UiKit.Clear(tone, 0f), 16);
            }
        }

        /// <summary>Clear in the middle, coloured towards the corners.</summary>
        static void Frame(VertexHelper vh, Rect r, float clear, Color color)
        {
            if (color.a <= 0.004f) return;
            const int Steps = 48, Rings = 4;
            int s = vh.currentVertCount;
            for (int i = 0; i <= Steps; i++)
            {
                float a = i * Mathf.PI * 2f / Steps;
                var way = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                for (int k = 0; k < Rings; k++)
                {
                    float t = k / (Rings - 1f), far = Mathf.Lerp(clear, 1.45f, t);
                    vh.AddVert(r.center + new Vector2(way.x * r.width, way.y * r.height) * (0.5f * far), UiKit.Clear(color, t * t * 1.6f > 1f ? 1f : t * t * 1.6f), Vector2.zero);
                }
            }
            for (int i = 0; i < Steps; i++)
            for (int k = 0; k < Rings - 1; k++)
            {
                int a = s + i * Rings + k;
                vh.AddTriangle(a, a + 1, a + Rings + 1);
                vh.AddTriangle(a, a + Rings + 1, a + Rings);
            }
        }
    }

    /// <summary>A strip of directions at the top, with the hour of the day beside it.</summary>
    public class CompassGraphic : Graphic
    {
        const float Half = 235f, View = 78f;
        WickVitals vitals;
        DayNight day;
        float yaw;
        readonly float[] turned = new float[3], away = new float[3]; // the start, where the flame went out, the nearest town
        readonly bool[] known = new bool[3];

        public void Setup(WickVitals of, DayNight sky)
        {
            vitals = of;
            day = sky;
        }

        public static float X(float off) => Mathf.Clamp(off / View, -1.2f, 1.2f) * Half;
        public static float Seen(float off) => Mathf.InverseLerp(1f, 0.72f, Mathf.Abs(off) / View);

        public bool PlaceAt(int i, out float off, out float far)
        {
            off = turned[i];
            far = away[i];
            return known[i];
        }

        public void Turn(float viewYaw, Vector3 wick, Vector2 start)
        {
            yaw = viewYaw;
            Mark(0, new Vector2(start.x - wick.x, start.y - wick.z), 12f);
            known[1] = vitals.LostAt.HasValue;
            if (known[1]) Mark(1, new Vector2(vitals.LostAt.Value.x - wick.x, vitals.LostAt.Value.z - wick.z), 6f);
            SetVerticesDirty();
        }

        public void Town(bool there, Vector2 to, float radius)
        {
            known[2] = there;
            if (there) Mark(2, to, radius);
        }

        void Mark(int i, Vector2 to, float near)
        {
            away[i] = to.magnitude;
            known[i] = away[i] > near;
            turned[i] = Mathf.DeltaAngle(yaw, Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (vitals == null) return;
            Vector2 c = rectTransform.rect.center;
            // Fades out to both sides.
            Color ink = new Color(0.13f, 0.09f, 0.23f, 0.82f), none = UiKit.Clear(ink, 0f);
            for (int side = -1; side <= 1; side += 2)
                UiKit.Quad(vh, new Vector2(c.x, c.y - 16f), new Vector2(c.x, c.y + 16f), new Vector2(c.x + side * 262f, c.y + 16f), new Vector2(c.x + side * 262f, c.y - 16f), ink, ink, none, none);
            for (int a = 0; a < 360; a += 15)
            {
                if (a % 45 == 0) continue;
                float off = Mathf.DeltaAngle(yaw, a), seen = Seen(off);
                if (seen > 0f) UiKit.Box(vh, new Rect(c.x + X(off) - 1f, c.y - 5f, 2f, 10f), UiKit.Clear(UiKit.Mist, 0.75f * seen));
            }
            UiKit.Quad(vh, c + new Vector2(-6f, 21f), c + new Vector2(6f, 21f), c + new Vector2(0f, 13f), c + new Vector2(0f, 13f), UiKit.Gold, UiKit.Gold, UiKit.Gold, UiKit.Gold);
            for (int i = 0; i < 3; i++)
            {
                if (!known[i]) continue;
                // Places behind Wick wait at the end of the strip.
                float off = Mathf.Clamp(turned[i], -View * 0.96f, View * 0.96f), seen = Mathf.Abs(turned[i]) > View * 0.96f ? 0.5f : 1f;
                Vector2 at = c + new Vector2(X(off), -17f);
                if (i == 2)
                {
                    // Two roofs.
                    Color roof = UiKit.Clear(UiKit.Cream, seen);
                    foreach (float x in new[] { -5f, 5f })
                    {
                        float up = x > 0f ? 3f : 0f;
                        UiKit.Box(vh, new Rect(at.x + x - 4f, at.y - 5f, 8f, 7f + up), roof);
                        UiKit.Quad(vh, at + new Vector2(x - 6f, 1f + up), at + new Vector2(x, 9f + up), at + new Vector2(x + 6f, 1f + up), at + new Vector2(x, 1f + up), roof, roof, roof, roof);
                    }
                }
                else if (i == 0)
                {
                    UiKit.Pane(vh, new Rect(at.x - 6f, at.y - 5f, 12f, 10f), 1f, UiKit.Clear(UiKit.Gold, seen));
                    UiKit.Quad(vh, at + new Vector2(-9f, 4f), at + new Vector2(0f, 13f), at + new Vector2(9f, 4f), at + new Vector2(0f, 4f), UiKit.Clear(UiKit.Gold, seen), UiKit.Clear(UiKit.Gold, seen), UiKit.Clear(UiKit.Gold, seen), UiKit.Clear(UiKit.Gold, seen));
                }
                else UiKit.Fire(vh, at + Vector2.up * 2f, 20f, UiKit.Clear(UiKit.Mist, seen), UiKit.Clear(UiKit.Ink, seen), Time.time);
            }
            if (day == null) return;
            // Sun by day, moon by night, and a ring that shows how far the day has gone.
            Vector2 d = c + new Vector2(292f, 0f);
            float hour = day.Hour, night = DayNight.Night;
            UiKit.Disc(vh, d, 19f, new Color(0.13f, 0.09f, 0.23f, 0.85f), new Color(0.13f, 0.09f, 0.23f, 0.85f), 28);
            UiKit.Arc(vh, d, 15.5f, 18f, 0f, 360f, new Color(0.42f, 0.30f, 0.50f, 0.9f), new Color(0.42f, 0.30f, 0.50f, 0.9f));
            UiKit.Arc(vh, d, 15.5f, 18f, 180f, 180f + hour * 15f, UiKit.Gold, UiKit.Gold);
            Color ball = Color.Lerp(new Color(1f, 0.82f, 0.38f), new Color(0.86f, 0.90f, 1f), night);
            UiKit.Disc(vh, d, 8.5f, ball, ball, 18);
            if (night > 0.5f) UiKit.Disc(vh, d + new Vector2(4.5f, 3f), 7f, new Color(0.13f, 0.09f, 0.23f), new Color(0.13f, 0.09f, 0.23f), 16);
            else for (int i = 0; i < 8; i++) { float a = i * 45f + Time.time * 8f; UiKit.Arc(vh, d, 10.5f, 13f, a - 7f, a + 7f, ball, ball, 2); }
        }
    }

    /// <summary>What Wick just picked up, at the side of the screen. More of the same is counted together.</summary>
    public class PickupGraphic : ItemGraphic
    {
        public const int Most = 6;
        const float Stays = 3.2f, Row = 48f;

        class Note { public int Item, Count; public float Until, Born, Jump, Y; }
        readonly List<Note> notes = new List<Note>();

        public int Shown => notes.Count;

        public void Add(int item, int amount)
        {
            Note n = notes.Find(x => x.Item == item);
            if (n == null)
            {
                if (notes.Count >= Most) notes.RemoveAt(0);
                notes.Add(n = new Note { Item = item, Born = Time.time, Y = notes.Count * Row });
            }
            n.Count += amount;
            n.Until = Time.time + Stays;
            n.Jump = 1f;
        }

        public void Write(Text[] texts)
        {
            notes.RemoveAll(n => Time.time > n.Until);
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i].enabled = i < notes.Count;
                if (i >= notes.Count) continue;
                Note n = notes[i];
                n.Jump = Mathf.MoveTowards(n.Jump, 0f, Time.deltaTime * 5f);
                n.Y = Mathf.Lerp(n.Y, (notes.Count - 1 - i) * Row, 1f - Mathf.Exp(-14f * Time.deltaTime));
                texts[i].text = $"+{n.Count}  {BlockTool.ItemNames[n.Item]}";
                texts[i].color = UiKit.Clear(Color.Lerp(UiKit.Cream, UiKit.Gold, n.Jump), Alpha(n));
                texts[i].rectTransform.anchoredPosition = Middle(n) + new Vector2(34f, 0f);
            }
            SetVerticesDirty();
        }

        static float Alpha(Note n) => Mathf.Clamp01((n.Until - Time.time) * 2.5f) * Mathf.Clamp01((Time.time - n.Born) * 8f);
        Vector2 Middle(Note n) => new Vector2(60f * Mathf.Pow(1f - Mathf.Clamp01((Time.time - n.Born) * 5f), 2f), rectTransform.rect.yMin + 22f + n.Y);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach (Note n in notes)
            {
                Vector2 at = Middle(n);
                float a = Alpha(n);
                Color ink = new Color(0.13f, 0.09f, 0.23f, 0.72f * a);
                UiKit.Quad(vh, at + new Vector2(-122f, -20f), at + new Vector2(-122f, 20f), at + new Vector2(130f, 20f), at + new Vector2(130f, -20f), ink, ink, UiKit.Clear(ink, 0f), UiKit.Clear(ink, 0f));
                UiKit.Box(vh, new Rect(at.x - 126f, at.y - 20f, 4f, 40f), UiKit.Clear(UiKit.Gold, a));
                Item(vh, at + new Vector2(-94f, 0f), 1f + 0.35f * n.Jump, BlockTool.Items[n.Item], a);
            }
        }
    }

    /// <summary>The dark strip behind a hint, with a key cap that fills up while something is going on.</summary>
    public class PromptGraphic : Graphic
    {
        public float Key = 32f;
        float fraction;
        public float Fraction { set { if (Mathf.Approximately(value, fraction)) return; fraction = value; SetVerticesDirty(); } }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            UiKit.Pane(vh, r, 9f, new Color(0.13f, 0.09f, 0.23f, 0.80f));
            var cap = new Rect(r.xMin + 10f, r.center.y - 13f, Key, 26f);
            UiKit.Pane(vh, new Rect(cap.x, cap.y - 3f, cap.width, cap.height), 6f, new Color(0.62f, 0.42f, 0.26f));
            UiKit.Pane(vh, cap, 6f, new Color(0.40f, 0.28f, 0.50f));
            if (fraction > 0f) UiKit.Pane(vh, new Rect(cap.x, cap.y, cap.width * fraction, cap.height), 6f, UiKit.Gold);
        }
    }
}
