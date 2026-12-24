using UnityEngine;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>What everything on the screen shares: colours, letters, and shapes with cut corners like the panes of a lantern.</summary>
    public static class UiKit
    {
        public static readonly Color Ink = new Color(0.13f, 0.09f, 0.23f, 1f), Cream = new Color(1f, 0.97f, 0.88f, 1f), Gold = new Color(1f, 0.76f, 0.34f, 1f),
            Flame = new Color(1f, 0.45f, 0.30f, 1f), Ember = new Color(0.86f, 0.22f, 0.32f, 1f), Breath = new Color(0.36f, 0.86f, 0.78f, 1f), Leaf = new Color(0.62f, 0.90f, 0.46f, 1f), Mist = new Color(0.72f, 0.66f, 0.86f, 1f);

        // ---- the picture sheet: one cell for every item in the order of BlockTool.Items, then the signs; the corner is white
        public const int BreathIcon = 40, FlameIcon = 41, SwingIcon = 42, ThrowIcon = 43, SlamIcon = 44;
        static Texture2D icons;
        public static Texture Icons
        {
            get
            {
                if (icons != null) return icons;
                icons = Resources.Load<Texture2D>("Wick Icons");
                if (icons == null) return Texture2D.whiteTexture;
                icons.wrapMode = TextureWrapMode.Clamp; // plain shapes take their white from the very corner
                return icons;
            }
        }

        public static void Icon(VertexHelper vh, Vector2 c, float size, int index, Color color)
        {
            const float Cell = 1f / 8f, In = 0.5f / 1024f;
            float u = index % 8 * Cell, v = 1f - (index / 8 + 1) * Cell, h = size * 0.5f;
            int s = vh.currentVertCount;
            vh.AddVert(c + new Vector2(-h, -h), color, new Vector2(u + In, v + In));
            vh.AddVert(c + new Vector2(-h, h), color, new Vector2(u + In, v + Cell - In));
            vh.AddVert(c + new Vector2(h, h), color, new Vector2(u + Cell - In, v + Cell - In));
            vh.AddVert(c + new Vector2(h, -h), color, new Vector2(u + Cell - In, v + In));
            vh.AddTriangle(s, s + 1, s + 2);
            vh.AddTriangle(s, s + 2, s + 3);
        }

        static Font title, text;
        public static Font TitleFont => title != null ? title : title = Resources.Load<Font>("Wick Title") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        public static Font TextFont => text != null ? text : text = Resources.Load<Font>("Wick Text") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static Color Clear(Color c, float alpha)
        {
            c.a *= alpha;
            return c;
        }

        public static Canvas Canvas(string label, Transform parent, int order)
        {
            var canvas = new GameObject(label, typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
            canvas.transform.SetParent(parent, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.matchWidthOrHeight = 0.5f;
            Fit(canvas);
            return canvas;
        }

        public static void Fit(Canvas canvas) => canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920f, 1080f) / GameOptions.Part(GameOptions.Kind.HudSize);

        public static T Child<T>(string label, Transform parent, Vector2 anchor, Vector2 position, Vector2 area) where T : Graphic
        {
            var graphic = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<T>();
            graphic.transform.SetParent(parent, false);
            graphic.raycastTarget = false;
            Place(graphic.rectTransform, anchor, position, area);
            return graphic;
        }

        public static RectTransform Group(string label, Transform parent, Vector2 anchor, Vector2 position, Vector2 area)
        {
            var t = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent, false);
            Place(t, anchor, position, area);
            return t;
        }

        public static void Place(RectTransform t, Vector2 anchor, Vector2 position, Vector2 area)
        {
            t.anchorMin = t.anchorMax = anchor;
            t.pivot = new Vector2(0.5f, 0.5f);
            t.anchoredPosition = position;
            t.sizeDelta = area;
        }

        /// <summary>Covers its parent, whatever its size.</summary>
        public static void Fill(RectTransform t)
        {
            t.anchorMin = Vector2.zero;
            t.anchorMax = Vector2.one;
            t.offsetMin = t.offsetMax = Vector2.zero;
        }

        public static Text Label(string label, Transform parent, bool big, int size, TextAnchor anchor, Vector2 at, Vector2 position, Vector2 area)
        {
            var words = Child<Text>(label, parent, at, position, area);
            words.font = big ? TitleFont : TextFont;
            words.fontSize = size;
            words.alignment = anchor;
            words.color = Cream;
            words.horizontalOverflow = HorizontalWrapMode.Overflow;
            words.verticalOverflow = VerticalWrapMode.Overflow;
            var edge = words.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(0.13f, 0.09f, 0.23f, 0.92f);
            edge.effectDistance = new Vector2(1.7f, -1.7f);
            return words;
        }

        // ---------------------------------------------------------------- shapes

        public static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
        {
            int s = vh.currentVertCount;
            vh.AddVert(a, ca, Vector2.zero);
            vh.AddVert(b, cb, Vector2.zero);
            vh.AddVert(c, cc, Vector2.zero);
            vh.AddVert(d, cd, Vector2.zero);
            vh.AddTriangle(s, s + 1, s + 2);
            vh.AddTriangle(s, s + 2, s + 3);
        }
        public static void Box(VertexHelper vh, Rect r, Color c) => Quad(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin), c, c, c, c);

        /// <summary>A box with cut corners, darker or lighter at the bottom.</summary>
        public static void Pane(VertexHelper vh, Rect r, float cut, Color top, Color bottom)
        {
            cut = Mathf.Min(cut, Mathf.Min(r.width, r.height) * 0.5f);
            int s = vh.currentVertCount;
            void P(float x, float y) => vh.AddVert(new Vector2(x, y), Color.Lerp(bottom, top, Mathf.InverseLerp(r.yMin, r.yMax, y)), Vector2.zero);
            P(r.xMin + cut, r.yMin); P(r.xMin, r.yMin + cut); P(r.xMin, r.yMax - cut); P(r.xMin + cut, r.yMax);
            P(r.xMax - cut, r.yMax); P(r.xMax, r.yMax - cut); P(r.xMax, r.yMin + cut); P(r.xMax - cut, r.yMin);
            for (int i = 1; i < 7; i++) vh.AddTriangle(s, s + i, s + i + 1);
        }
        public static void Pane(VertexHelper vh, Rect r, float cut, Color c) => Pane(vh, r, cut, c, c);

        public static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

        public static void Disc(VertexHelper vh, Vector2 c, float r, Color middle, Color edge, int sides = 20)
        {
            int s = vh.currentVertCount;
            vh.AddVert(c, middle, Vector2.zero);
            for (int i = 0; i <= sides; i++) { float a = i * Mathf.PI * 2f / sides; vh.AddVert(c + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r, edge, Vector2.zero); }
            for (int i = 1; i <= sides; i++) vh.AddTriangle(s, s + i, s + i + 1);
        }

        /// <summary>Part of a ring, from one angle to another, clockwise from the top.</summary>
        public static void Arc(VertexHelper vh, Vector2 c, float inner, float outer, float from, float to, Color inside, Color outside, int steps = 28)
        {
            int s = vh.currentVertCount;
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(from, to, (float)i / steps) * Mathf.Deg2Rad;
                var d = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                vh.AddVert(c + d * inner, inside, Vector2.zero);
                vh.AddVert(c + d * outer, outside, Vector2.zero);
            }
            for (int i = 0; i < steps; i++) { int k = s + i * 2; vh.AddTriangle(k, k + 1, k + 3); vh.AddTriangle(k, k + 3, k + 2); }
        }

        static readonly Vector2[] flame = { new Vector2(0f, -0.5f), new Vector2(-0.26f, -0.44f), new Vector2(-0.38f, -0.22f), new Vector2(-0.33f, 0.02f), new Vector2(-0.17f, 0.20f), new Vector2(-0.10f, 0.40f), new Vector2(0.03f, 0.62f), new Vector2(0.10f, 0.36f), new Vector2(0.27f, 0.16f), new Vector2(0.37f, -0.08f), new Vector2(0.36f, -0.28f), new Vector2(0.24f, -0.45f) };

        /// <summary>A flame that licks and leans with time.</summary>
        public static void Fire(VertexHelper vh, Vector2 c, float size, Color outer, Color inner, float clock)
        {
            for (int layer = 0; layer < 2; layer++)
            {
                float k = size * (layer == 0 ? 1f : 0.55f);
                Vector2 at = c + (layer == 0 ? Vector2.zero : new Vector2(0f, -size * 0.17f));
                Color tone = layer == 0 ? outer : inner;
                int s = vh.currentVertCount;
                vh.AddVert(at + Vector2.down * (0.1f * k), tone, Vector2.zero);
                foreach (Vector2 p in flame)
                {
                    float high = Mathf.Max(0f, p.y + 0.2f);
                    var q = new Vector2(p.x + high * (0.12f * Mathf.Sin(clock * 5.1f + p.y * 4f + layer) + 0.05f * Mathf.Sin(clock * 11.3f)), p.y * (p.y > 0.3f ? 1f + 0.10f * Mathf.Sin(clock * 7.7f + layer * 2f) : 1f));
                    vh.AddVert(at + q * k, tone, Vector2.zero);
                }
                for (int i = 1; i <= flame.Length; i++) vh.AddTriangle(s, s + i, s + i % flame.Length + 1);
            }
        }
    }
}
