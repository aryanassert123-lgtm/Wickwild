using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>A column of warm rising air. It only carries Wick while the glider is open.</summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class Updraft : MonoBehaviour
    {
        static readonly List<Updraft> Active = new List<Updraft>();
        const float Ease = 3f; // slows down over the last blocks and hovers at the top

        [SerializeField] float radius = 2.4f;
        [SerializeField] float height = 12f;
        [SerializeField] float riseSpeed = 6f;

        Mesh mesh;

        public float Top => transform.position.y + height;

        public void Setup(float newRadius, float newHeight)
        {
            radius = newRadius;
            height = newHeight;
            Rebuild();
        }

        /// <summary>Vertical speed the air gives a glider here, or the given sink speed outside any updraft.</summary>
        public static float LiftAt(Vector3 point, float sink)
        {
            Updraft u = At(point);
            return u == null ? sink : Mathf.Lerp(sink, u.riseSpeed, (u.transform.position.y + u.height - point.y) / Ease);
        }

        /// <summary>The updraft around this point, or null.</summary>
        public static Updraft At(Vector3 point)
        {
            foreach (Updraft u in Active)
            {
                Vector3 d = point - u.transform.position;
                if (d.y >= -1f && d.y <= u.height && d.x * d.x + d.z * d.z <= u.radius * u.radius) return u;
            }
            return null;
        }

        void OnEnable()
        {
            Active.Add(this);
            Rebuild();
        }

        void OnDisable()
        {
            Active.Remove(this);
            Release();
        }

        void Release()
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        }

        /// <summary>
        /// One small kite shape per streak, on two rings. The shader moves them up, so only the streaks
        /// themselves are drawn and standing inside the column stays cheap.
        /// </summary>
        void Rebuild()
        {
            Release();
            const float Length = 2.1f, HalfWidth = 0.13f;
            var random = new System.Random(5);
            var vertices = new List<Vector3>();
            var sides = new List<Vector3>();
            var uvs = new List<Vector4>(); // start 0..1, blocks along the streak, speed, column height
            var indices = new List<int>();
            int count = Mathf.CeilToInt(height * 4f);
            for (int i = 0; i < count; i++)
            {
                float a = (i + (float)random.NextDouble() * 0.6f) * 2.39996f; // golden angle: even without looking regular
                float r = radius * (i % 3 == 0 ? 0.5f : 0.95f);
                var centre = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                Vector3 side = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * HalfWidth;
                float start = (float)random.NextDouble(), speed = 0.7f + 0.6f * (float)random.NextDouble();
                int first = vertices.Count;
                // Thin tail, wide shoulders, short pointed head.
                foreach (var (along, width) in new[] { (0f, 0f), (0.8f, -1f), (0.8f, 1f), (1f, 0f) })
                {
                    vertices.Add(centre);
                    sides.Add(side * width);
                    uvs.Add(new Vector4(start, along * Length, speed, height));
                }
                indices.AddRange(new[] { first, first + 1, first + 2, first + 2, first + 1, first + 3 });
            }
            mesh = new Mesh { name = "Updraft", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(sides);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(Vector3.up * (height * 0.5f), new Vector3(radius * 2.2f, height + Length, radius * 2.2f));
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }
    }
}
