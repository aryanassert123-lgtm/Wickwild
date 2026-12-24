using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>
    /// A round gate of half-size blocks. It sleeps while nobody is near, opens as Wick comes closer, and walking
    /// through it leads to another scene.
    /// </summary>
    [ExecuteAlways]
    public class Portal : MonoBehaviour
    {
        [SerializeField, Tooltip("The scene behind the gate, as a path in the project.")] string scenePath;
        [SerializeField] BlockWorld world;
        [SerializeField] WickController wick;
        [SerializeField] Material blockMaterial, swirlMaterial, coverMaterial;
        [SerializeField, Tooltip("The gate opens when Wick is this close, in blocks.")] float wakeDistance = 13f;

        const float Voxel = 0.5f, MiddleY = 4.6f; // blocks per small block; middle of the ring in small blocks
        const float Inner = 3.6f, Outer = 5.2f, SwirlRadius = 1.95f;
        const int Sunk = 3;
        const float ArmDistance = 3f;
        static readonly int OpenId = Shader.PropertyToID("_Open"), ViewId = Shader.PropertyToID("_View"), HasViewId = Shader.PropertyToID("_HasView");

        Mesh gateMesh, hardMesh, swirlMesh;
        GameObject gate, swirl;
        Material swirlCopy;
        AudioSource hum;
        AudioClip humClip;
        float open = 0.3f;
        bool armed;

        public string ScenePath => scenePath;
        public Vector3 Middle => transform.TransformPoint(Vector3.up * (MiddleY * Voxel));

        void OnEnable()
        {
            if (world == null) return; // still being set up by the scene builder
            Build();
        }

        void OnDisable()
        {
            Remove(gate); Remove(swirl); Remove(gateMesh); Remove(hardMesh); Remove(swirlMesh); Remove(swirlCopy); Remove(humClip);
        }

        static void Remove(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void Update()
        {
            if (!Application.isPlaying || swirlCopy == null) return;
            Vector3 body = wick.transform.position + Vector3.up * 0.9f;
            float away = Vector3.Distance(body, Middle);
            open = Mathf.MoveTowards(open, away < wakeDistance ? 1f : 0.3f, Time.deltaTime * 0.9f);
            swirlCopy.SetFloat(OpenId, Mathf.SmoothStep(0f, 1f, open));
            hum.volume = 0.3f * Mathf.Clamp01(1f - away / wakeDistance) * open;

            // Whoever arrives standing in the gate has to step out of it first.
            if (away > ArmDistance) armed = true;
            if (!armed || Journey.Travelling) return;
            Vector3 p = transform.InverseTransformPoint(body) - Vector3.up * (MiddleY * Voxel);
            if (Mathf.Abs(p.z) > 0.45f || new Vector2(p.x, p.y).magnitude > SwirlRadius) return;
            armed = false;
            Journey.Begin(scenePath, coverMaterial, wick);
        }

        // ---------------------------------------------------------------- shape

        /// <summary>What the gate is made of, in small blocks; x and z run from the middle.</summary>
        static Block Design(int x, int y, int z)
        {
            float fx = x + 0.5f, fy = y + 0.5f, fz = z + 0.5f, ax = Mathf.Abs(fx), az = Mathf.Abs(fz);
            if (y < 0) return ax < 6f && az < 3f ? Block.Stone : Block.Air; // sunk into the ground, so uneven land shows no gap
            if (y == 0) return ax < 7f && az < 4f && ax + az < 10f ? Block.Stone : Block.Air; // the floor it stands on
            if (ax > 5.6f && ax < 6.6f && az > 2f && az < 3f) return y < 3 ? Block.Stone : y == 3 ? Block.Crystal : Block.Air; // small lights
            float r = new Vector2(fx, fy - MiddleY).magnitude;
            if (az > 1f || r < Inner) return Block.Air;
            // Six crystals sit in the ring and stand out of it.
            float angle = Mathf.Repeat(Mathf.Atan2(fy - MiddleY, ax) * Mathf.Rad2Deg, 360f);
            bool crystal = Mathf.Abs(Mathf.DeltaAngle(angle, 90f)) < 13f || Mathf.Abs(Mathf.DeltaAngle(angle, 45f)) < 9f || Mathf.Abs(Mathf.DeltaAngle(angle, 0f)) < 8f;
            if (crystal && r < Outer + 0.9f) return Block.Crystal;
            return r < Outer ? Block.Stone : Block.Air;
        }

        void Build()
        {
            ToonNoise.Ensure();
            const int Half = LandShape.Size / 2;
            var cells = new NativeArray<byte>(SectionMesher.CellCount, Allocator.TempJob);
            var light = new NativeArray<float2>(SectionMesher.P * SectionMesher.P, Allocator.TempJob);
            var crystals = new NativeList<float3>(Allocator.TempJob);
            var info = new NativeArray<int>(SectionMesher.InfoSize, Allocator.TempJob);
            var vertices = new NativeList<SectionMesher.Vertex>(Allocator.TempJob);
            var indices = new NativeList<int>(Allocator.TempJob);
            var hard = new NativeList<float3>(Allocator.TempJob);
            NativeArray<float4> looks = world.Looks(Allocator.TempJob);
            for (int i = 0; i < light.Length; i++) light[i] = new float2(-9999f, 9999f); // daylight everywhere
            for (int x = -8; x < 8; x++)
            for (int z = -8; z < 8; z++)
            for (int y = -Sunk; y < 14; y++) cells[SectionMesher.Index(x + Half + 1, y + Sunk + 1, z + Half + 1)] = (byte)Design(x, y, z);
            new SectionMesher.Build
            {
                Cells = cells, Light = light, Crystals = crystals, Look = looks, Vertices = vertices, Indices = indices, Hard = hard, Info = info,
            }.Run();

            gateMesh = new Mesh { name = "Gate", hideFlags = HideFlags.DontSave };
            gateMesh.SetVertexBufferParams(vertices.Length, BlockWorld.Layout);
            gateMesh.SetVertexBufferData(vertices.AsArray(), 0, 0, vertices.Length);
            gateMesh.SetIndices(indices.AsArray(), MeshTopology.Triangles, 0);
            gateMesh.RecalculateBounds();
            hardMesh = new Mesh { name = "Gate Collision", hideFlags = HideFlags.DontSave };
            hardMesh.SetVertices(hard.AsArray());
            hardMesh.SetIndices(indices.AsArray(), MeshTopology.Triangles, 0);
            cells.Dispose(); light.Dispose(); crystals.Dispose(); info.Dispose(); vertices.Dispose(); indices.Dispose(); hard.Dispose(); looks.Dispose();

            gate = Child("Gate", gateMesh, blockMaterial, ShadowCastingMode.On);
            gate.transform.localPosition = new Vector3(-Half, -Sunk, -Half) * Voxel;
            gate.transform.localScale = Vector3.one * Voxel;
            gate.AddComponent<MeshCollider>().sharedMesh = hardMesh;

            swirlMesh = Swirl();
            swirlCopy = new Material(swirlMaterial) { hideFlags = HideFlags.DontSave };
            swirlCopy.SetFloat(OpenId, Application.isPlaying ? 0.3f : 1f);
            // A look all around the world behind the gate, taken where one arrives.
            var view = Resources.Load<Texture2D>("View " + System.IO.Path.GetFileNameWithoutExtension(scenePath));
            if (view != null) swirlCopy.SetTexture(ViewId, view);
            swirlCopy.SetFloat(HasViewId, view != null ? 1f : 0f);
            swirl = Child("Swirl", swirlMesh, swirlCopy, ShadowCastingMode.Off);
            swirl.transform.localPosition = Vector3.up * (MiddleY * Voxel);

            if (!Application.isPlaying) return;
            humClip = FeelSounds.Loop("Portal Hum", 3f, 0.035f);
            hum = swirl.AddComponent<AudioSource>();
            hum.clip = humClip;
            hum.loop = true;
            hum.volume = 0f;
            hum.spatialBlend = 0.6f;
            hum.Play();
        }

        GameObject Child(string label, Mesh mesh, Material material, ShadowCastingMode shadows)
        {
            var o = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            o.transform.SetParent(transform, false);
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = o.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = shadows;
            return o;
        }

        /// <summary>The opening itself, and sparks that circle inwards. The shader moves the sparks.</summary>
        static Mesh Swirl()
        {
            var points = new List<Vector3>();
            var data = new List<Vector4>(); // spark: 1, start, turn, speed; opening: all zero
            var indices = new List<int>();
            void Quad(float size, Vector4 d)
            {
                int s = points.Count;
                foreach (var (x, y) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                {
                    points.Add(new Vector3(x, y, 0f) * size);
                    data.Add(d);
                }
                indices.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            Quad(SwirlRadius, Vector4.zero);
            var random = new System.Random(3);
            for (int i = 0; i < 44; i++)
                Quad(0.035f + 0.04f * (float)random.NextDouble(), new Vector4(1f, (float)random.NextDouble(), i * 2.39996f, 0.7f + 0.6f * (float)random.NextDouble()));
            var mesh = new Mesh { name = "Swirl", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(points);
            mesh.SetUVs(0, data);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(7f, 7f, 3f));
            return mesh;
        }
    }
}
