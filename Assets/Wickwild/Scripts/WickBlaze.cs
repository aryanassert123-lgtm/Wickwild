using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>Draws all light of a fight in one mesh: trails, block fire, the chain, flashes of impact and flying embers.</summary>
    public class WickBlaze
    {
        readonly Mesh mesh;
        readonly MeshRenderer drawn;
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<Color> tones = new List<Color>();
        readonly List<Vector4> uvs = new List<Vector4>();
        readonly List<int> usual = new List<int>(), front = new List<int>();
        List<int> order; // where the next shapes go

        /// <summary>What is held in front of the eyes is drawn over everything, so that no animal or block cuts it.</summary>
        public bool InFront { set => order = value ? front : usual; }
        Vector3 right, up, eye;

        struct Ember { public Vector3 Place, Speed, Axis; public float Born, Life, Size, Spin; public Color Tone; public bool Home, Smoke; }
        struct Star { public Vector3 Place; public float Born, Life, Size, Turn; }
        struct Wall { public Vector3 Place; public float Born, Life, From, To, High, Seed; }
        readonly List<Ember> embers = new List<Ember>();
        readonly List<Star> stars = new List<Star>();
        readonly List<Wall> walls = new List<Wall>();

        public static readonly Color Cream = new Color(1f, 0.95f, 0.74f), Gold = new Color(1f, 0.74f, 0.26f), Orange = new Color(1f, 0.46f, 0.16f), Red = new Color(0.80f, 0.16f, 0.16f), Ink = new Color(0.16f, 0.09f, 0.24f), Smoke = new Color(0.34f, 0.25f, 0.42f);

        public WickBlaze()
        {
            mesh = new Mesh { name = "Blaze", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            var o = new GameObject("Blaze", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            drawn = o.GetComponent<MeshRenderer>();
            var shader = Resources.Load<Shader>("ToonBlaze");
            var over = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3050 };
            over.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            drawn.sharedMaterials = new[] { new Material(shader) { hideFlags = HideFlags.HideAndDontSave }, over };
            order = usual;
            drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            drawn.receiveShadows = false;
        }

        public void Release()
        {
            Object.Destroy(mesh);
            if (drawn == null) return;
            foreach (Material m in drawn.sharedMaterials) Object.Destroy(m);
            Object.Destroy(drawn.gameObject);
        }

        // ---------------------------------------------------------------- things that live on by themselves

        public void Sparkle(Vector3 at, Vector3 speed, float life, float size, Color tone, bool home = false, bool smoke = false)
        {
            if (embers.Count < 220) embers.Add(new Ember { Place = at, Speed = speed, Axis = Random.onUnitSphere, Spin = Random.Range(200f, 700f), Born = Time.time, Life = life, Size = size, Tone = tone, Home = home, Smoke = smoke });
        }

        /// <summary>Little burning blocks in all directions, more of them along one way.</summary>
        public void Burst(Vector3 at, Vector3 way, int count, float force)
        {
            for (int i = 0; i < count; i++)
            {
                Color tone = Random.value < 0.35f ? Cream : Random.value < 0.6f ? Gold : Orange;
                Sparkle(at, (Random.onUnitSphere + way * 0.9f + Vector3.up * 0.5f) * (force * Random.Range(0.4f, 1.1f)), Random.Range(0.35f, 0.7f), Random.Range(0.06f, 0.15f), tone);
            }
            for (int i = 0; i < count / 4; i++) Sparkle(at, Random.insideUnitSphere * 1.6f + Vector3.up * 1.6f, Random.Range(0.6f, 1f), Random.Range(0.14f, 0.26f), Smoke, false, true);
        }

        public void Impact(Vector3 at, float size) => stars.Add(new Star { Place = at, Born = Time.unscaledTime, Life = 0.17f, Size = size, Turn = Random.value * 90f });

        public void Ring(Vector3 at, float from, float to, float high, float life) => walls.Add(new Wall { Place = at, From = from, To = to, High = high, Life = life, Born = Time.time, Seed = Random.value });

        /// <summary>Moves the embers. Those that belong to Wick fly to a place; tells how many arrived.</summary>
        public int Step(float dt, Vector3 home)
        {
            int came = 0;
            for (int i = embers.Count - 1; i >= 0; i--)
            {
                Ember e = embers[i];
                float age = Time.time - e.Born;
                if (age > e.Life) { embers.RemoveAt(i); continue; }
                if (e.Home && age > 0.5f)
                {
                    Vector3 gap = home - e.Place;
                    e.Speed = Vector3.MoveTowards(e.Speed, gap.normalized * (7f + age * 9f), 60f * dt);
                    if (gap.magnitude < 0.6f) { embers.RemoveAt(i); came++; continue; }
                }
                else if (e.Smoke) e.Speed *= Mathf.Exp(-2f * dt);
                else e.Speed += Vector3.down * ((e.Home ? 5f : 15f) * dt);
                e.Place += e.Speed * dt;
                embers[i] = e;
            }
            stars.RemoveAll(s => Time.unscaledTime - s.Born > s.Life);
            walls.RemoveAll(w => Time.time - w.Born > w.Life);
            return came;
        }

        // ---------------------------------------------------------------- drawing

        public void Begin(Transform view)
        {
            points.Clear(); tones.Clear(); uvs.Clear(); usual.Clear(); front.Clear();
            order = usual;
            right = view.right;
            up = view.up;
            eye = view.position;
        }

        float Near(Vector3 p) => Mathf.Clamp(Vector3.Distance(p, eye) / 5.5f, 0.3f, 1f);

        void Add(Vector3 p, Color c, Vector4 uv) { points.Add(p); tones.Add(c); uvs.Add(uv); }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tone, float kind)
        {
            int s = points.Count;
            var uv = new Vector4(0f, 0f, kind, 0f);
            Add(a, tone, uv); Add(b, tone, uv); Add(c, tone, uv); Add(d, tone, uv);
            order.Add(s); order.Add(s + 1); order.Add(s + 2); order.Add(s); order.Add(s + 2); order.Add(s + 3);
        }

        public void Fireball(Vector3 at, float size, float seed)
        {
            Glow(at, size * 2.1f, new Color(1f, 0.42f, 0.12f, 0.5f));
            int s = points.Count;
            foreach (var (x, y) in new[] { (-1f, -1f), (-1f, 1.35f), (1f, 1.35f), (1f, -1f) }) Add(at + (right * x + up * y) * size, Color.white, new Vector4(x, y, 2f, seed));
            order.Add(s); order.Add(s + 1); order.Add(s + 2); order.Add(s); order.Add(s + 2); order.Add(s + 3);
        }

        public void Glow(Vector3 at, float size, Color tone)
        {
            const int Sides = 14;
            int s = points.Count;
            Color none = tone;
            none.a = 0f;
            Add(at, tone, new Vector4(0f, 0f, 4f, 0f));
            for (int i = 0; i <= Sides; i++) { float a = i * Mathf.PI * 2f / Sides; Add(at + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * size, none, new Vector4(0f, 0f, 4f, 0f)); }
            for (int i = 1; i <= Sides; i++) { order.Add(s); order.Add(s + i); order.Add(s + i + 1); }
        }

        /// <summary>
        /// A thin line of light along a way, oldest point first, with ages from 1 to 0: a bright thread in a soft glow that
        /// gets thinner and goes out behind.
        /// </summary>
        public void Thread(List<(Vector3 at, float age)> line, float wide, float strength)
        {
            // Points on the same spot have no direction.
            for (int i = line.Count - 1; i > 0; i--) if ((line[i].at - line[i - 1].at).sqrMagnitude < 0.0009f) line.RemoveAt(i - 1);
            if (line.Count < 2) return;
            for (int layer = 0; layer < 2; layer++)
            for (int half = -1; half <= 1; half += 2)
            {
                int s = points.Count;
                for (int i = 0; i < line.Count; i++)
                {
                    var (at, age) = line[i];
                    Vector3 along = line[Mathf.Min(i + 1, line.Count - 1)].at - line[Mathf.Max(i - 1, 0)].at, side = Vector3.Cross(along, at - eye).normalized;
                    float live = Mathf.Clamp01(1f - age), w = wide * Near(at) * (layer == 0 ? 3.4f : 1f) * (0.25f + 0.75f * live);
                    Color middle = layer == 0 ? new Color(1f, 0.46f, 0.12f, 0.55f * live * strength) : new Color(1f, 0.88f, 0.56f, live * strength), edge = middle;
                    edge.a = layer == 0 ? 0f : middle.a * 0.15f;
                    var uv = new Vector4(0f, 0f, 4f, 0f);
                    Add(at + side * (half * w), edge, uv);
                    Add(at, middle, uv);
                }
                for (int i = 0; i < line.Count - 1; i++) { int q = s + i * 2; order.Add(q); order.Add(q + 1); order.Add(q + 3); order.Add(q); order.Add(q + 3); order.Add(q + 2); }
            }
        }

        static readonly (float at, float wide)[] Edge = { (0f, 0.45f), (0.07f, 0.8f), (0.16f, 1f), (0.55f, 0.9f), (0.80f, 0.66f), (0.93f, 0.32f), (1f, 0f) };

        /// <summary>A blade of light from the hand to its point: smooth, slim, brightest in the middle.</summary>
        public void Blade(Vector3 from, Vector3 to, float wide, float strength)
        {
            Vector3 along = to - from;
            if (along.sqrMagnitude < 0.0004f) return;
            for (int layer = 0; layer < 4; layer++)
            {
                // Glow, orange edge, gold, and a cream core.
                float w = wide * (layer == 0 ? 2.9f : layer == 1 ? 1f : layer == 2 ? 0.68f : 0.34f), end = layer == 0 ? 1.05f : layer == 3 ? 0.94f : 1f;
                Color middle = layer == 0 ? new Color(1f, 0.44f, 0.12f, 0.55f * strength) : UiKit.Clear(layer == 1 ? Orange : layer == 2 ? Gold : Cream, strength), rim = middle;
                if (layer == 0) rim.a = 0f;
                var uv = new Vector4(0f, 0f, layer == 0 ? 4f : 1f, 0f);
                int s = points.Count;
                foreach (var (at, broad) in Edge)
                {
                    Vector3 p = from + along * (at * end), side = Vector3.Cross(along, p - eye).normalized * (w * Mathf.Max(broad, layer == 0 ? 0.25f : 0f) * Mathf.Clamp(Vector3.Distance(p, eye) / 2.2f, 0.4f, 1f));
                    Add(p - side, rim, uv); Add(p, middle, uv); Add(p + side, rim, uv);
                }
                for (int i = 0; i < Edge.Length - 1; i++)
                for (int k = 0; k < 2; k++) { int q = s + i * 3 + k; order.Add(q); order.Add(q + 1); order.Add(q + 4); order.Add(q); order.Add(q + 4); order.Add(q + 3); }
            }
        }

        public void End()
        {
            order = usual;
            foreach (Wall w in walls)
            {
                float t = (Time.time - w.Born) / w.Life, r = Mathf.Lerp(w.From, w.To, 1f - (1f - t) * (1f - t) * (1f - t)), high = w.High * Mathf.Sin(Mathf.Clamp01(t * 1.25f + 0.2f) * Mathf.PI * 0.8f);
                const int Sides = 40;
                int s = points.Count;
                var tone = new Color(1f, 1f, 1f, 1f - t * t);
                for (int i = 0; i <= Sides; i++)
                {
                    float a = i * Mathf.PI * 2f / Sides;
                    var way = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    Add(w.Place + way * r, tone, new Vector4((float)i / Sides, 0f, 3f, w.Seed));
                    Add(w.Place + way * (r + high * 0.35f) + Vector3.up * high, tone, new Vector4((float)i / Sides, 1f, 3f, w.Seed));
                }
                for (int i = 0; i < Sides; i++) { int q = s + i * 2; order.Add(q); order.Add(q + 1); order.Add(q + 3); order.Add(q); order.Add(q + 3); order.Add(q + 2); }
            }
            foreach (Ember e in embers) Cube(e);
            foreach (Star x in stars) Flash(x);
            drawn.enabled = usual.Count + front.Count > 0;
            if (!drawn.enabled) return;
            for (int i = 0; i < tones.Count; i++) { Color c = tones[i].linear; c.a = tones[i].a; tones[i] = c; }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetColors(tones);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(usual, 0);
            mesh.SetTriangles(front, 1);
            mesh.RecalculateBounds();
        }

        /// <summary>A tiny block with a lit and a shaded side; only the faces that can be seen.</summary>
        void Cube(Ember e)
        {
            float t = (Time.time - e.Born) / e.Life, k = e.Size * 0.5f * (e.Smoke ? Near(e.Place) : Mathf.Max(0.6f, Near(e.Place))) * (e.Home ? 1.15f + 0.2f * Mathf.Sin(Time.time * 17f + e.Born * 50f) : e.Smoke ? Mathf.Sin(Mathf.Clamp01(t + 0.15f) * Mathf.PI) : 1f - t * t);
            if (k <= 0.004f) return;
            if (!e.Smoke) Glow(e.Place, k * 4.5f, new Color(e.Tone.r, e.Tone.g * 0.7f, e.Tone.b * 0.5f, 0.35f));
            Quaternion q = Quaternion.AngleAxis(e.Spin * (Time.time - e.Born), e.Axis);
            Vector3 look = (eye - e.Place).normalized;
            for (int axis = 0; axis < 3; axis++)
            {
                Vector3 n = q * (axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward);
                if (Vector3.Dot(n, look) < 0f) n = -n;
                Vector3 u = q * (axis == 0 ? Vector3.up : axis == 1 ? Vector3.forward : Vector3.right) * k, v = Vector3.Cross(n, u);
                Vector3 c = e.Place + n * k;
                float lit = 0.72f + 0.38f * Mathf.Clamp01(n.y * 0.6f + 0.4f);
                Quad(c - u - v, c - u + v, c + u + v, c + u - v, new Color(e.Tone.r * lit, e.Tone.g * lit, e.Tone.b * lit, 1f), 1f);
            }
        }

        /// <summary>A short flash of light where a blow lands.</summary>
        void Flash(Star x)
        {
            float t = (Time.unscaledTime - x.Born) / x.Life, a = (1f - t) * (1f - t), size = x.Size * Near(x.Place) * (0.7f + 0.5f * t);
            Glow(x.Place, size * 0.62f, new Color(1f, 0.52f, 0.16f, 0.6f * a));
            Glow(x.Place, size * 0.2f, new Color(1f, 0.94f, 0.72f, a));
        }
    }
}
