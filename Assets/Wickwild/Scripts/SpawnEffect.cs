using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>Whenever Wick appears somewhere, little pieces of light fly in, weave Wick together and send out a ring of light.</summary>
    [RequireComponent(typeof(WickController))]
    public class SpawnEffect : MonoBehaviour
    {
        [SerializeField] Material light;

        const float Life = 1.35f, WovenAt = 0.8f;
        const int Pieces = 110;
        static readonly int AgeId = Shader.PropertyToID("_Age"), DissolveId = Shader.PropertyToID("_Dissolve");

        WickController wick;
        Mesh mesh;
        MeshRenderer pieces;
        Material lightCopy;
        readonly Dictionary<Material, Material> woven = new Dictionary<Material, Material>();
        readonly List<(Renderer part, Material usual)> body = new List<(Renderer, Material)>();
        float age = Life;
        bool sounded, rang;

        public bool Playing => age < Life;

        void Awake()
        {
            wick = GetComponent<WickController>();
            mesh = Cloud();
            lightCopy = new Material(light);
            pieces = new GameObject("Arrival Light", typeof(MeshFilter), typeof(MeshRenderer)).GetComponent<MeshRenderer>();
            pieces.GetComponent<MeshFilter>().sharedMesh = mesh;
            pieces.sharedMaterial = lightCopy;
            pieces.shadowCastingMode = ShadowCastingMode.Off;
            pieces.receiveShadows = false;
            pieces.enabled = false;
            // The lantern and cape take care of themselves, see WickController.
            foreach (SkinnedMeshRenderer part in GetComponentsInChildren<SkinnedMeshRenderer>())
                if (part.transform != wick.Cape && !part.transform.IsChildOf(wick.Cape) && part.sharedMaterial != null) body.Add((part, part.sharedMaterial));
        }

        void OnEnable() => wick.Spawned += Play;

        void OnDisable()
        {
            wick.Spawned -= Play;
            Finish();
        }

        void OnDestroy()
        {
            foreach (Material copy in woven.Values) Destroy(copy);
            Destroy(mesh);
            Destroy(lightCopy);
            if (pieces != null) Destroy(pieces.gameObject);
        }

        void Play()
        {
            age = 0f;
            sounded = rang = false;
            foreach (var (part, usual) in body)
            {
                if (!woven.TryGetValue(usual, out Material copy))
                {
                    woven[usual] = copy = new Material(usual);
                    copy.EnableKeyword("_DISSOLVE");
                }
                copy.SetFloat(DissolveId, 1f);
                part.sharedMaterial = copy;
            }
            pieces.enabled = true;
            Show();
        }

        void Finish()
        {
            age = Life;
            if (pieces != null) pieces.enabled = false;
            foreach (var (part, usual) in body) if (part != null) part.sharedMaterial = usual;
        }

        void LateUpdate()
        {
            if (!Playing || Journey.Covered) return; // starts when it can be seen
            if (!sounded)
            {
                sounded = true;
                GetComponent<WickFeel>().PlayArrive();
            }
            age += Mathf.Min(Time.deltaTime, 0.05f);
            if (!rang && age > WovenAt)
            {
                rang = true;
                GetComponent<BlockEffects>().Pulse(transform.position + Vector3.up * 0.1f, 9f, 1.1f, new Color(0.35f, 1f, 0.85f), 2.2f);
            }
            if (!Playing)
            {
                Finish();
                return;
            }
            Show();
        }

        void Show()
        {
            pieces.transform.position = transform.position;
            lightCopy.SetFloat(AgeId, age / Life);
            foreach (Material copy in woven.Values) copy.SetFloat(DissolveId, 1f - Mathf.Clamp01((age - 0.2f) / (WovenAt - 0.2f)));
        }

        /// <summary>Loose little cubes; the shader flies them in.</summary>
        static Mesh Cloud()
        {
            var corners = new List<Vector3>();
            var normals = new List<Vector3>();
            var paths = new List<Vector4>(); // angle, height, delay, distance
            var indices = new List<int>();
            var random = new System.Random(9);
            float Next() => (float)random.NextDouble();
            for (int i = 0; i < Pieces; i++)
            {
                var path = new Vector4(i * 2.39996f, 0.05f + 1.75f * Next(), 0.35f * Next(), 2.2f + 2.2f * Next());
                float size = 0.05f + 0.07f * Next();
                for (int f = 0; f < 6; f++)
                {
                    Vector3 n = Vector3.zero;
                    n[f / 2] = f % 2 == 0 ? 1f : -1f;
                    Vector3 u = new Vector3(n.y, n.z, n.x), v = Vector3.Cross(n, u);
                    int s = corners.Count;
                    foreach (Vector3 c in new[] { n - u - v, n + u - v, n + u + v, n - u + v })
                    {
                        corners.Add(c * (size * 0.5f));
                        normals.Add(n);
                        paths.Add(path);
                    }
                    indices.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
                }
            }
            var mesh = new Mesh { name = "Arrival Light" };
            mesh.SetVertices(corners);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, paths);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(Vector3.up, Vector3.one * 10f);
            return mesh;
        }
    }
}
