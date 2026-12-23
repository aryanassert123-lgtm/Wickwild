using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// The paper sail that unfolds from Wick's lantern: a stepped arch of glowing panels, built from boxes to suit
    /// the block world. It only draws itself; WickController decides when it is open.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class Glider : MonoBehaviour
    {
        const int Side = 3; // panels on each side of the middle one
        const float PanelWidth = 0.36f;

        static readonly int DissolveId = Shader.PropertyToID("_Dissolve");

        [SerializeField] Transform cordLeft, cordRight;

        MeshRenderer sail;
        Mesh mesh;
        Material[] materials;
        float shown = -1f;

        void Awake()
        {
            sail = GetComponent<MeshRenderer>();
            materials = sail.materials; // own copies, so folding up affects nothing else
            foreach (Material m in materials) m.EnableKeyword("_DISSOLVE");
            mesh = Build();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            Show(0f, null, null);
        }

        void OnDestroy()
        {
            Destroy(mesh);
            foreach (Material m in materials) Destroy(m);
        }

        public void Show(float open, Transform handLeft, Transform handRight)
        {
            if (open != shown)
            {
                bool wasSolid = shown >= 1f, solid = open >= 1f;
                shown = open;
                sail.enabled = open > 0f;
                cordLeft.gameObject.SetActive(open > 0.5f);
                cordRight.gameObject.SetActive(open > 0.5f);
                // Springs out sideways with a little overshoot.
                float grow = open + Mathf.Sin(open * Mathf.PI) * 0.22f;
                transform.localScale = new Vector3(Mathf.Lerp(0.15f, 1f, grow), Mathf.Lerp(0.5f, 1f, grow), Mathf.Lerp(0.3f, 1f, grow));
                foreach (Material m in materials)
                {
                    m.SetFloat(DissolveId, 1f - open);
                    if (solid) m.DisableKeyword("_DISSOLVE"); else if (wasSolid) m.EnableKeyword("_DISSOLVE");
                }
            }
            if (open <= 0.5f || handLeft == null) return;
            Stretch(cordLeft, handLeft, -1f);
            Stretch(cordRight, handRight, 1f);
        }

        /// <summary>Runs a cord from the end of a forearm to the underside of the sail.</summary>
        void Stretch(Transform cord, Transform forearm, float side)
        {
            Vector3 from = forearm.position + forearm.up * 0.2f;
            Vector3 to = transform.TransformPoint(new Vector3(side * PanelWidth * 2f, PanelHeight(2) - 0.03f, 0f));
            cord.position = (from + to) * 0.5f;
            cord.rotation = Quaternion.FromToRotation(Vector3.up, to - from);
            cord.localScale = new Vector3(0.025f, Vector3.Distance(from, to), 0.025f);
        }

        static float PanelHeight(int i) => -0.045f * i * i;

        static Mesh Build()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var paper = new List<int>();
            var trim = new List<int>();
            for (int i = -Side; i <= Side; i++)
            {
                int n = Mathf.Abs(i);
                float depth = 1.2f - n * 0.13f;
                Quaternion tilt = Quaternion.Euler(0f, 0f, -i * 11f);
                var centre = new Vector3(i * PanelWidth * 0.97f, PanelHeight(n), -n * 0.05f);
                // Two shades of panel, a coral band along the front, and a stepped tail.
                Box(vertices, normals, n % 2 == 0 ? paper : trim, centre, new Vector3(PanelWidth, 0.05f, depth), tilt);
                Box(vertices, normals, trim, centre + new Vector3(0f, 0.01f, depth * 0.5f), new Vector3(PanelWidth, 0.09f, 0.1f), tilt);
                if (n < Side)
                    Box(vertices, normals, n % 2 == 0 ? trim : paper, centre + new Vector3(0f, -0.03f, -depth * 0.5f - 0.1f), new Vector3(PanelWidth * 0.55f, 0.05f, 0.22f), tilt);
            }
            var mesh = new Mesh { name = "Glider Sail", subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, new Vector4[vertices.Count]);
            mesh.SetTriangles(paper, 0);
            mesh.SetTriangles(trim, 1);
            return mesh;
        }

        static void Box(List<Vector3> vertices, List<Vector3> normals, List<int> indices, Vector3 centre, Vector3 size, Quaternion rotation)
        {
            for (int axis = 0; axis < 3; axis++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector3 n = Vector3.zero, a = Vector3.zero;
                n[axis] = sign;
                a[(axis + 1) % 3] = 1f;
                Vector3 b = Vector3.Cross(n, a);
                int first = vertices.Count;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 corner = n + a * (c == 0 || c == 3 ? -1f : 1f) + b * (c < 2 ? -1f : 1f);
                    vertices.Add(centre + rotation * Vector3.Scale(corner, size * 0.5f));
                    normals.Add(rotation * n);
                }
                indices.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
        }
    }
}
