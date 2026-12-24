using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// What big animals leave behind in the ground: cracks that run out from a hole, broken slabs round it, and the ridge
    /// of loose ground above something that digs. Everything closes again after a while; no block is changed.
    /// </summary>
    public class GroundMarks : MonoBehaviour
    {
        const int Most = 46;

        class Mark
        {
            public GameObject Object;
            public Mesh Mesh;
            public float Born, Life, Grow, Radius;
            public bool Ridge;
            public Vector3 Place;
            public readonly List<(Vector3 a, Vector3 b, float wa, float wb, float far)> Cracks = new List<(Vector3, Vector3, float, float, float)>();
            public readonly List<(Vector3 at, Quaternion turn, Vector3 size, float late)> Slabs = new List<(Vector3, Quaternion, Vector3, float)>();
            public Vector2 Dark, Light, Shade;
            public bool Settled;
        }

        readonly List<Mark> marks = new List<Mark>();
        readonly Stack<Mark> spare = new Stack<Mark>();
        readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Vector2> spots = new List<Vector2>();
        readonly List<int> order = new List<int>();
        BlockWorld world;
        Material look;

        /// <summary>For tests.</summary>
        public int Alive => marks.Count;

        public void Setup(BlockWorld blocks, Material material)
        {
            world = blocks;
            look = material;
        }

        void OnDestroy()
        {
            foreach (Mark m in marks) Destroy(m.Mesh);
            foreach (Mark m in spare) Destroy(m.Mesh);
        }

        Mark Take(Vector3 place, float life, float grow, float radius, bool ridge, Color ground)
        {
            Mark m;
            if (marks.Count >= Most) { m = marks[0]; marks.RemoveAt(0); }
            else if (spare.Count > 0) m = spare.Pop();
            else
            {
                m = new Mark { Object = new GameObject("Ground Mark") { hideFlags = HideFlags.DontSave }, Mesh = new Mesh { name = "Ground Mark", hideFlags = HideFlags.HideAndDontSave } };
                m.Mesh.MarkDynamic();
                m.Object.transform.SetParent(transform, false);
                m.Object.AddComponent<MeshFilter>().sharedMesh = m.Mesh;
                m.Object.AddComponent<MeshRenderer>().sharedMaterial = look;
            }
            m.Cracks.Clear();
            m.Slabs.Clear();
            m.Object.SetActive(true);
            m.Object.transform.SetPositionAndRotation(place, Quaternion.identity);
            m.Place = place;
            m.Born = Time.time;
            m.Life = life;
            m.Grow = grow;
            m.Radius = radius;
            m.Ridge = ridge;
            m.Settled = false;
            m.Dark = AnimalSkin.Paint(new Color(ground.r * 0.27f, ground.g * 0.20f, ground.b * 0.30f, 1f));
            m.Light = AnimalSkin.Paint(new Color(ground.r, ground.g, ground.b, 1f));
            m.Shade = AnimalSkin.Paint(new Color(ground.r * 0.80f, ground.g * 0.72f, ground.b * 0.74f, 1f));
            look.SetTexture("_BaseMap", AnimalSkin.Palette());
            marks.Add(m);
            return m;
        }

        float Top(Vector3 p) => world.GroundHeight(p.x, p.z);

        /// <summary>A crack that wanders, thinner and thinner, in short pieces that lie on the blocks under them.</summary>
        void Crack(Mark m, Vector3 from, float angle, float length, float width, float started)
        {
            Vector3 at = from;
            const float Piece = 0.34f;
            float bend = 0f;
            for (float gone = 0f; gone < length; gone += Piece)
            {
                if (Random.value < 0.4f) bend = Random.Range(-46f, 46f);
                Vector3 next = at + Quaternion.Euler(0f, angle + bend, 0f) * Vector3.forward * Piece;
                float high = Top(at), there = Top(next);
                if (there < -100f || Mathf.Abs(there - m.Place.y) > 4f) return;
                if (Mathf.Abs(high - there) < 0.1f)
                    m.Cracks.Add((new Vector3(at.x, high, at.z) - m.Place, new Vector3(next.x, high, next.z) - m.Place, width * (1f - gone / length), width * Mathf.Max(0f, 1f - (gone + Piece) / length), started + gone));
                // Now and then it splits.
                if (length > 1.4f && gone > 0.5f && Random.value < 0.13f) Crack(m, at, angle + bend + (Random.value < 0.5f ? -52f : 52f), (length - gone) * 0.55f, width * (1f - gone / length) * 0.7f, started + gone);
                at = next;
            }
        }

        /// <summary>The ground breaks open here.</summary>
        public void Break(Vector3 place, float radius, Color ground, float life, bool hole)
        {
            place.y = Top(place);
            if (place.y < -100f) return;
            Mark m = Take(place, life, 0.45f, radius, false, ground);
            int rays = Mathf.RoundToInt(7 + radius);
            float turn = Random.value * 360f;
            for (int i = 0; i < rays; i++)
            {
                float angle = turn + (i + Random.Range(-0.3f, 0.3f)) * 360f / rays;
                Vector3 from = place + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * (hole ? radius * 0.26f : 0.1f);
                Crack(m, from, angle, radius * Random.Range(0.6f, 1.15f), 0.14f + 0.035f * radius, 0f);
            }
            if (hole)
                for (int i = 0; i < rays * 2; i++)
                {
                    // Slabs that were pushed up and out, leaning away from the middle.
                    float angle = turn + (i + Random.Range(-0.35f, 0.35f)) * 180f / rays, far = radius * Random.Range(0.27f, 0.5f);
                    Quaternion way = Quaternion.Euler(0f, angle, 0f);
                    Vector3 at = place + way * Vector3.forward * far;
                    at.y = Top(at);
                    if (Mathf.Abs(at.y - place.y) > 2.1f) continue;
                    float size = Random.Range(0.35f, 0.75f) * (0.7f + radius * 0.09f);
                    m.Slabs.Add((at - place, way * Quaternion.Euler(-Random.Range(22f, 62f), Random.Range(-18f, 18f), 0f), new Vector3(size, 0.16f + size * 0.2f, size * 1.15f), far * 0.1f));
                }
            Draw(m, 0f, 0f);
        }

        /// <summary>One step of the ridge above something that digs along.</summary>
        public void Ridge(Vector3 place, Vector3 along, float wide, Color ground, float life)
        {
            place.y = Top(place);
            if (place.y < -100f) return;
            Mark m = Take(place, life, 0.3f, wide, true, ground);
            Quaternion way = Quaternion.LookRotation(along.sqrMagnitude > 0.001f ? along : Vector3.forward);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 at = place + way * new Vector3(side * wide * Random.Range(0.3f, 0.42f), 0f, Random.Range(-0.25f, 0.25f));
                at.y = Top(at);
                if (Mathf.Abs(at.y - place.y) < 1.1f)
                    m.Slabs.Add((at - place, way * Quaternion.Euler(Random.Range(-9f, 9f), Random.Range(-16f, 16f), side * Random.Range(-38f, -24f)), new Vector3(wide * 0.62f, 0.2f, Random.Range(0.75f, 1.05f)), 0f));
            }
            Crack(m, place - way * Vector3.forward * 0.55f, way.eulerAngles.y, 1.25f, 0.30f * wide, 0f);
            if (Random.value < 0.5f) Crack(m, place, way.eulerAngles.y + (Random.value < 0.5f ? 70f : -70f), wide * 1.1f, 0.2f, 0f);
            Draw(m, 0f, 0f);
        }

        void LateUpdate()
        {
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                Mark m = marks[i];
                float age = Time.time - m.Born;
                if (age >= m.Life)
                {
                    m.Object.SetActive(false);
                    marks.RemoveAt(i);
                    spare.Push(m);
                    continue;
                }
                float open = Mathf.Clamp01(age / m.Grow), shut = Mathf.Clamp01((m.Life - age) / (m.Life * 0.35f));
                bool still = open >= 1f && shut >= 1f;
                if (still && m.Settled) continue;
                m.Settled = still;
                Draw(m, open, Mathf.SmoothStep(0f, 1f, shut));
            }
        }

        void Draw(Mark m, float open, float shut)
        {
            points.Clear(); normals.Clear(); spots.Clear(); order.Clear();
            float reached = open * m.Radius * 1.4f;
            Vector3 up = Vector3.up;
            int n = 0;
            foreach (var (a, b, wa, wb, far) in m.Cracks)
            {
                n++;
                if (far > reached || shut <= 0.01f) continue;
                Vector3 side = Vector3.Cross(up, b - a).normalized;
                float lift = 0.024f + (n % 5) * 0.0016f;
                int s = points.Count;
                points.Add(a + side * (wa * shut) + up * lift); points.Add(a - side * (wa * shut) + up * lift);
                points.Add(b + side * (wb * shut) + up * lift); points.Add(b - side * (wb * shut) + up * lift);
                for (int i = 0; i < 4; i++) { normals.Add(up); spots.Add(m.Dark); }
                order.Add(s); order.Add(s + 1); order.Add(s + 2); order.Add(s + 2); order.Add(s + 1); order.Add(s + 3);
            }
            foreach (var (at, turn, size, late) in m.Slabs)
            {
                float rise = Mathf.Clamp01((open - late) * 1.6f);
                rise = rise * (1f + 0.35f * Mathf.Sin(rise * Mathf.PI)) * shut; // jumps up a little too far
                if (rise <= 0.02f) continue;
                Vector3 middle = at + up * ((size.z * 0.2f + 0.05f) * rise - (1f - rise) * 0.35f);
                Quaternion q = Quaternion.Slerp(Quaternion.Euler(0f, turn.eulerAngles.y, 0f), turn, rise);
                for (int axis = 0; axis < 3; axis++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 face = Vector3.zero, u = Vector3.zero, v = Vector3.zero;
                    face[axis] = sign; u[(axis + 1) % 3] = 1f; v[(axis + 2) % 3] = sign;
                    int s = points.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 corner = face + u * (k == 0 || k == 3 ? -1f : 1f) + v * (k < 2 ? -1f : 1f);
                        points.Add(middle + q * Vector3.Scale(corner, size * 0.5f));
                        normals.Add(q * corner.normalized); // soft, for closed ink lines
                        spots.Add(axis == 1 ? m.Light : m.Shade);
                    }
                    order.Add(s); order.Add(s + 1); order.Add(s + 2); order.Add(s); order.Add(s + 2); order.Add(s + 3);
                }
            }
            m.Mesh.Clear();
            m.Mesh.SetVertices(points);
            m.Mesh.SetNormals(normals);
            m.Mesh.SetUVs(0, spots);
            m.Mesh.SetTriangles(order, 0);
            m.Mesh.RecalculateBounds();
        }
    }
}
