using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>
    /// A creature's body: soft balls and rounded boxes on a small skeleton, joined into one skinned mesh so that every
    /// creature costs a single draw. Bones only turn and stretch; the poses come from the creature itself.
    /// </summary>
    public class CreatureModel
    {
        const int Grid = 4, Colors = 8; // squares along the side of a part; the palette is 8 x 8 colours

        struct BoneSpot { public string Name; public int Parent; public Vector3 At; }

        static readonly List<Color> palette = new List<Color>();
        static Texture2D paint;

        readonly List<BoneSpot> bones = new List<BoneSpot>();
        readonly List<Vector3> positions = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<BoneWeight> weights = new List<BoneWeight>();
        readonly List<int> plain = new List<int>(), glowing = new List<int>();
        Mesh mesh;

        /// <summary>Adds a joint. The place is in the space of the whole creature, feet at zero, looking along +z.</summary>
        public int Bone(string name, int parent, float x, float y, float z)
        {
            bones.Add(new BoneSpot { Name = name, Parent = parent, At = new Vector3(x, y, z) });
            return bones.Count - 1;
        }

        public void Ball(int bone, Vector3 at, Vector3 size, Color color, bool glow = false, Vector3 turn = default) => Add(bone, at, size, 2f, color, glow, turn);
        /// <summary>Round is 0 for a hard box and 1 for a pill.</summary>
        public void Box(int bone, Vector3 at, Vector3 size, float round, Color color, bool glow = false, Vector3 turn = default) => Add(bone, at, size, Mathf.Clamp(round, 0.05f, 1f), color, glow, turn);

        void Add(int bone, Vector3 at, Vector3 size, float round, Color color, bool glow, Vector3 turn)
        {
            Vector3 half = size * 0.5f;
            Quaternion rotation = Quaternion.Euler(turn);
            Vector2 uv = Paint(color);
            float r = Mathf.Min(round, 1f) * Mathf.Min(half.x, half.y, half.z);
            var weight = new BoneWeight { boneIndex0 = bone, weight0 = 1f };
            List<int> list = glow ? glowing : plain;
            for (int f = 0; f < 6; f++)
            {
                int axis = f / 2, start = positions.Count;
                float sign = f % 2 == 0 ? 1f : -1f;
                for (int i = 0; i <= Grid; i++)
                for (int k = 0; k <= Grid; k++)
                {
                    Vector3 p = default;
                    p[axis] = sign;
                    p[(axis + 1) % 3] = 2f * i / Grid - 1f;
                    p[(axis + 2) % 3] = 2f * k / Grid - 1f;
                    Vector3 place, normal;
                    if (round > 1.5f)
                    {
                        Vector3 s = p.normalized;
                        place = Vector3.Scale(s, half);
                        normal = new Vector3(s.x / half.x, s.y / half.y, s.z / half.z).normalized;
                    }
                    else
                    {
                        Vector3 full = Vector3.Scale(p, half), inner = default;
                        for (int a = 0; a < 3; a++) inner[a] = Mathf.Clamp(full[a], -(half[a] - r), half[a] - r);
                        normal = (full - inner).normalized;
                        place = inner + normal * r;
                    }
                    positions.Add(at + rotation * place);
                    normals.Add(rotation * normal);
                    uvs.Add(uv);
                    weights.Add(weight);
                }
                for (int i = 0; i < Grid; i++)
                for (int k = 0; k < Grid; k++)
                {
                    int a = start + i * (Grid + 1) + k, b = a + Grid + 1;
                    if (sign > 0f) { list.Add(a); list.Add(b); list.Add(b + 1); list.Add(a); list.Add(b + 1); list.Add(a + 1); }
                    else { list.Add(a); list.Add(b + 1); list.Add(b); list.Add(a); list.Add(a + 1); list.Add(b + 1); }
                }
            }
        }

        static Vector2 Paint(Color color)
        {
            int i = palette.IndexOf(color);
            if (i < 0) { i = Mathf.Min(palette.Count, Colors * Colors - 1); if (i == palette.Count) palette.Add(color); paintOld = true; }
            return new Vector2((i % Colors + 0.5f) / Colors, (i / Colors + 0.5f) / Colors);
        }

        static bool paintOld;

        /// <summary>All colours that creatures use, in one tiny picture.</summary>
        public static Texture2D Palette()
        {
            if (paint == null) paint = new Texture2D(Colors, Colors, TextureFormat.RGBA32, false) { name = "Creature Colours", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            else if (!paintOld) return paint;
            for (int i = 0; i < Colors * Colors; i++) paint.SetPixel(i % Colors, i / Colors, i < palette.Count ? palette[i] : Color.white);
            paint.Apply(false);
            paintOld = false;
            return paint;
        }

        /// <summary>Makes the joints and the skin under this object. Returns the joints in the order they were added.</summary>
        public Transform[] Dress(GameObject root, Material look, Material glow)
        {
            var joints = new Transform[bones.Count];
            for (int i = 0; i < joints.Length; i++)
            {
                BoneSpot b = bones[i];
                joints[i] = new GameObject(b.Name).transform;
                joints[i].SetParent(b.Parent < 0 ? root.transform : joints[b.Parent], false);
                joints[i].localPosition = b.Parent < 0 ? b.At : b.At - bones[b.Parent].At;
            }
            Prepare();
            var skin = new GameObject("Skin").AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(root.transform, false);
            skin.sharedMesh = mesh;
            skin.bones = joints;
            skin.rootBone = root.transform;
            Bounds bounds = mesh.bounds;
            bounds.Expand(bounds.size * 0.6f); // wings and hops reach further than the resting pose
            skin.localBounds = bounds;
            skin.quality = SkinQuality.Bone1;
            skin.sharedMaterials = glowing.Count > 0 ? new[] { look, glow } : new[] { look };
            skin.lightProbeUsage = LightProbeUsage.Off;
            skin.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return joints;
        }

        /// <summary>Joins the parts now, so the first creature of its kind appears without a hitch.</summary>
        public void Prepare()
        {
            if (mesh == null) mesh = Join();
        }

        Mesh Join()
        {
            var made = new Mesh { name = "Creature", hideFlags = HideFlags.HideAndDontSave };
            made.SetVertices(positions);
            made.SetNormals(normals);
            made.SetUVs(0, uvs);
            made.boneWeights = weights.ToArray();
            var poses = new Matrix4x4[bones.Count];
            for (int i = 0; i < poses.Length; i++) poses[i] = Matrix4x4.Translate(-bones[i].At);
            made.bindposes = poses;
            made.subMeshCount = glowing.Count > 0 ? 2 : 1;
            made.SetTriangles(plain, 0);
            if (glowing.Count > 0) made.SetTriangles(glowing, 1);
            made.RecalculateBounds();
            return made;
        }

        public void Release()
        {
            if (mesh != null) Object.Destroy(mesh);
            mesh = null;
        }
    }
}
