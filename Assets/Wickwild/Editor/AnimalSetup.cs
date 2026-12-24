using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Wickwild.EditorTools
{
    /// <summary>
    /// Turns the downloaded animals into game animals: only the clips we use, one mesh with soft normals and numbered
    /// colours, no spare bones, and an animator with the same state names for all of them.
    /// </summary>
    public static class AnimalSetup
    {
        const string Folder = "Assets/Wickwild/Animals";
        public const string BookPath = Folder + "/Animal Book.asset";

        class Source
        {
            public string Name, Texture;
            public string[] Skip = { };
            public (string state, string clip, bool loop)[] Clips;
        }

        static (string, string, bool)[] Hoofed(bool rightHit) => new[]
        {
            ("Idle", "Idle", true), ("Idle2", "Idle_2", true), ("Low", "Idle_Headlow", true), ("Walk", "Walk", true), ("Run", "Gallop", true), ("Jump", "Gallop_Jump", false),
            ("Eat", "Eating", true), ("Attack", "Attack_Headbutt", false), ("Kick", "Attack_Kick", false), ("Hit", "Idle_HitReact_Left", false), ("Death", "Death", false),
        };
        static readonly (string, string, bool)[] Pawed =
        {
            ("Idle", "Idle", true), ("Idle2", "Idle_2", true), ("Low", "Idle_2_HeadLow", true), ("Walk", "Walk", true), ("Run", "Gallop", true), ("Jump", "Gallop_Jump", false),
            ("Eat", "Eating", true), ("Attack", "Attack", false), ("Hit", "Idle_HitReact_Left", false), ("Death", "Death", false),
        };

        static readonly Source[] Sources =
        {
            new Source { Name = "Deer", Clips = Hoofed(true) }, new Source { Name = "Stag", Clips = Hoofed(true) },
            new Source { Name = "Cow", Clips = Hoofed(false) }, new Source { Name = "Bull", Clips = Hoofed(false) },
            new Source { Name = "Alpaca", Clips = Hoofed(true) }, new Source { Name = "Fox", Clips = Pawed }, new Source { Name = "Wolf", Clips = Pawed },
            new Source { Name = "Bat", Clips = new[] { ("Fly", "Bat_Flying", true), ("Attack", "Bat_Attack", false), ("Hit", "Bat_Hit", false), ("Death", "Bat_Death", false) } },
            new Source { Name = "Cat", Clips = new[] { ("Idle", "Idle", true), ("Walk", "Walking", true) } },
            new Source { Name = "Rabbit", Texture = "Rabbit.png", Skip = new[] { "Fur" }, Clips = new[] { ("Idle", "Basic", true), ("Idle2", "Guarding", true), ("Low", "Guard", true), ("Hop", "Jump", false), ("Run", "Running", true), ("Sit", "Sitting.001", true), ("Death", "Dying.001", false) } },
        };

        [MenuItem("Wickwild/Prepare Animals")]
        public static AnimalBook Build()
        {
            Directory.CreateDirectory(Folder + "/Ready");
            var book = AssetDatabase.LoadAssetAtPath<AnimalBook>(BookPath);
            if (book == null) AssetDatabase.CreateAsset(book = ScriptableObject.CreateInstance<AnimalBook>(), BookPath);
            book.Models = Sources.Select(Prepare).Concat(AnimalRigs.Names.Select(n => AnimalRigs.Prepare(n, Folder))).ToArray();
            EditorUtility.SetDirty(book);
            AssetDatabase.SaveAssets();
            return book;
        }

        public static AnimalBook Book() => AssetDatabase.LoadAssetAtPath<AnimalBook>(BookPath) is AnimalBook b && b.Models != null && b.Models.Length == Sources.Length + AnimalRigs.Names.Length && b.Models.All(m => m.Prefab != null && m.Mesh != null) ? b : Build();

        static string Short(string clip) => clip.Substring(clip.LastIndexOf('|') + 1);

        static AnimalBook.Model Prepare(Source source)
        {
            string path = $"{Folder}/{source.Name}.fbx", ready = $"{Folder}/Ready/{source.Name}";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; // only to read the colours
            importer.importCameras = importer.importLights = false;
            importer.isReadable = true;
            importer.animationCompression = ModelImporterAnimationCompression.Optimal;
            var clips = new List<ModelImporterClipAnimation>();
            foreach (var (state, clip, loop) in source.Clips)
            {
                ModelImporterClipAnimation found = importer.defaultClipAnimations.FirstOrDefault(c => Short(c.takeName) == clip && !c.takeName.StartsWith("Fur"));
                if (found == null) { Debug.LogWarning($"{source.Name} has no clip {clip}: {string.Join(", ", importer.defaultClipAnimations.Select(c => c.takeName))}"); continue; }
                found.name = state;
                found.loopTime = loop;
                clips.Add(found);
            }
            importer.clipAnimations = clips.ToArray();
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Dictionary<string, AnimationClip> made = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).ToDictionary(c => c.name);
            string rest = made.ContainsKey("Idle") ? "Idle" : "Fly";

            // ---- the animator
            AssetDatabase.DeleteAsset(ready + ".controller");
            var controller = AnimatorController.CreateAnimatorControllerAtPath(ready + ".controller");
            foreach (AnimationClip clip in made.Values)
            {
                AnimatorState state = controller.layers[0].stateMachine.AddState(clip.name);
                state.motion = clip;
                state.writeDefaultValues = true;
                if (clip.name == rest) controller.layers[0].stateMachine.defaultState = state;
            }

            // ---- one mesh
            GameObject body = Object.Instantiate(model);
            body.name = source.Name;
            made[rest].SampleAnimation(body, 0f);
            Mesh mesh = Join(source, body, out List<Transform> bones, out string[] slots, out Color[] colors);

            var skin = new GameObject("Skin").AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(body.transform, false);
            skin.sharedMesh = mesh;
            skin.bones = bones.ToArray();
            skin.quality = SkinQuality.Bone2;
            skin.updateWhenOffscreen = false;
            skin.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            skin.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            foreach (Renderer old in body.GetComponentsInChildren<Renderer>().Where(r => r != skin).ToArray()) { if (old.TryGetComponent(out MeshFilter f)) Object.DestroyImmediate(f); Object.DestroyImmediate(old); }

            // Size and direction, measured in the resting pose.
            Bounds bounds = Measure(skin);
            Transform head = Bone(body, "Head", "Bone.003", "Nose"), hips = Bone(body, "Body", "Hips", "Bone");
            Vector3 ahead = head != null && hips != null ? head.position - hips.position : Vector3.forward;
            float turn = source.Name == "Bat" ? 0f : Mathf.Round(-Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg / 90f) * 90f;
            float walk = made.ContainsKey("Walk") ? GroundSpeed(model, made["Walk"]) : 0f, run = made.ContainsKey("Run") ? GroundSpeed(model, made["Run"]) : 0f;

            Prune(body.transform, new HashSet<Transform>(bones) { skin.transform });

            var root = new GameObject(source.Name);
            var turned = new GameObject("Turn").transform;
            turned.SetParent(root.transform, false);
            turned.localRotation = Quaternion.Euler(0f, turn, 0f);
            body.transform.SetParent(turned, false);
            float unit = 1f / bounds.size.y;
            turned.localScale = Vector3.one * unit;
            Vector3 centre = turned.localRotation * new Vector3(bounds.center.x, 0f, bounds.center.z) * unit;
            turned.localPosition = new Vector3(-centre.x, source.Name == "Bat" ? -bounds.center.y * unit : -bounds.min.y * unit, -centre.z);

            var animator = body.GetComponent<Animator>();
            if (animator == null) animator = body.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            skin.rootBone = skin.transform;
            Bounds wide = bounds;
            wide.Expand(bounds.size * 0.7f);
            skin.localBounds = wide;

            AssetDatabase.DeleteAsset(ready + ".asset");
            AssetDatabase.CreateAsset(mesh, ready + ".asset");
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ready + ".prefab");
            Object.DestroyImmediate(root);

            Vector3 size = bounds.size;
            bool sideways = Mathf.Abs(Mathf.DeltaAngle(turn, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(turn, -90f)) < 1f;
            Debug.Log($"ANIMAL {source.Name}: {mesh.vertexCount} points {mesh.triangles.Length / 3} triangles, {bones.Count} bones, height {bounds.size.y:F2} turn {turn:F0} walk {walk * unit:F2} run {run * unit:F2} colours {string.Join(" ", slots.Select((s, i) => s + "=" + ColorUtility.ToHtmlStringRGB(colors[i])))}");
            return new AnimalBook.Model
            {
                Name = source.Name, Prefab = prefab, Mesh = mesh, Slots = slots, Colors = colors, Unit = 1f, States = made.Keys.ToArray(),
                Length = (sideways ? size.x : size.z) * unit, Width = (sideways ? size.z : size.x) * unit, Walk = walk * unit, Run = run * unit,
            };
        }

        static Transform Bone(GameObject body, params string[] names)
        {
            Transform[] all = body.GetComponentsInChildren<Transform>();
            foreach (string n in names) if (all.FirstOrDefault(t => t.name == n) is Transform found) return found;
            return null;
        }

        static Bounds Measure(SkinnedMeshRenderer skin)
        {
            Matrix4x4[] poses = skin.sharedMesh.bindposes;
            Vector3[] points = skin.sharedMesh.vertices;
            BoneWeight[] weights = skin.sharedMesh.boneWeights;
            Transform[] bones = skin.bones;
            var bounds = new Bounds();
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 p = bones[weights[i].boneIndex0].localToWorldMatrix.MultiplyPoint3x4(poses[weights[i].boneIndex0].MultiplyPoint3x4(points[i]));
                if (i == 0) bounds = new Bounds(p, Vector3.zero); else bounds.Encapsulate(p);
            }
            return bounds;
        }

        /// <summary>Joins all parts. Points that only differed in their hard normals become one, which gives soft toon light and closed ink lines.</summary>
        static Mesh Join(Source source, GameObject body, out List<Transform> bones, out string[] slots, out Color[] colors)
        {
            bones = new List<Transform>();
            var poses = new List<Matrix4x4>();
            var names = new List<string>();
            var tones = new List<Color>();
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var triangles = new List<int>();

            foreach (Renderer part in body.GetComponentsInChildren<Renderer>())
            {
                if (source.Skip.Contains(part.name)) continue;
                var skinned = part as SkinnedMeshRenderer;
                Mesh mesh = skinned != null ? skinned.sharedMesh : part.GetComponent<MeshFilter>().sharedMesh;
                int firstBone = bones.Count;
                if (skinned != null) { bones.AddRange(skinned.bones); poses.AddRange(mesh.bindposes); }
                else { bones.Add(part.transform); poses.Add(Matrix4x4.identity); }

                Vector3[] v = mesh.vertices, n = mesh.normals;
                Vector2[] uv = mesh.uv;
                BoneWeight[] w = mesh.boneWeights;
                // Soft normals: the sum of all faces that meet in a place.
                var meeting = new Dictionary<Vector3Int, Vector3>();
                float grain = 20000f / Mathf.Max(0.0001f, mesh.bounds.size.magnitude);
                Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * grain);
                int[] all = mesh.triangles;
                for (int i = 0; i < all.Length; i += 3)
                {
                    Vector3 face = Vector3.Cross((v[all[i + 1]] - v[all[i]]) * grain, (v[all[i + 2]] - v[all[i]]) * grain); // small numbers would be rounded away
                    if (Vector3.Dot(face, n[all[i]] + n[all[i + 1]] + n[all[i + 2]]) < 0f) face = -face;
                    for (int k = 0; k < 3; k++) { Vector3Int key = Key(v[all[i + k]]); meeting[key] = (meeting.TryGetValue(key, out Vector3 sum) ? sum : Vector3.zero) + face; }
                }

                Color[] picture = null;
                int across = 0;
                if (source.Texture != null)
                {
                    var file = new Texture2D(2, 2);
                    file.LoadImage(File.ReadAllBytes($"{Folder}/{source.Texture}"));
                    picture = file.GetPixels();
                    across = file.width;
                    Object.DestroyImmediate(file);
                }

                var same = new Dictionary<(Vector3Int, int), int>();
                List<Color> clusters = picture != null ? Clusters(all, uv, picture, across) : null;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    int slot = 0;
                    if (picture == null)
                    {
                        Material m = part.sharedMaterials[Mathf.Min(sub, part.sharedMaterials.Length - 1)];
                        slot = Slot(names, tones, part.name.Contains("Horns") ? "Horns" : m.name, (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color).gamma);
                    }
                    int[] tri = mesh.GetTriangles(sub);
                    for (int i = 0; i < tri.Length; i += 3)
                    {
                        if (Whisker(v[tri[i]], v[tri[i + 1]], v[tri[i + 2]])) continue;
                        if (picture != null)
                        {
                            Color c = Average(tri, i, uv, picture, across);
                            int near = Nearest(clusters, c);
                            slot = Slot(names, tones, "Fur " + near, clusters[near]);
                        }
                        for (int k = 0; k < 3; k++)
                        {
                            int from = tri[i + k];
                            Vector3Int key = Key(v[from]);
                            if (!same.TryGetValue((key, slot), out int to))
                            {
                                same[(key, slot)] = to = points.Count;
                                points.Add(v[from]);
                                normals.Add(meeting[key].normalized);
                                uvs.Add(new Vector2(slot, 0f));
                                BoneWeight b = skinned != null ? w[from] : new BoneWeight { weight0 = 1f };
                                b.boneIndex0 += firstBone; b.boneIndex1 += firstBone; b.boneIndex2 += firstBone; b.boneIndex3 += firstBone;
                                weights.Add(b);
                            }
                            triangles.Add(to);
                        }
                    }
                }
            }

            var joined = new Mesh { name = source.Name };
            joined.SetVertices(points);
            joined.SetNormals(normals);
            joined.SetUVs(0, uvs);
            joined.boneWeights = weights.ToArray();
            joined.bindposes = poses.ToArray();
            joined.SetTriangles(triangles, 0);
            joined.RecalculateBounds();
            slots = names.ToArray();
            colors = tones.ToArray();
            return joined;
        }

        /// <summary>Hair-thin strips, which only make a mess with ink lines round them.</summary>
        static bool Whisker(Vector3 a, Vector3 b, Vector3 c)
        {
            float longest = Mathf.Max((a - b).magnitude, (b - c).magnitude, (c - a).magnitude);
            return Vector3.Cross(b - a, c - a).magnitude < longest * longest * 0.035f;
        }

        static int Slot(List<string> names, List<Color> tones, string name, Color color)
        {
            int i = names.IndexOf(name);
            if (i >= 0) return i;
            names.Add(name);
            color.a = 1f;
            tones.Add(color);
            return names.Count - 1;
        }

        static Color Average(int[] tri, int i, Vector2[] uv, Color[] picture, int across)
        {
            int high = picture.Length / across;
            Vector2 a = uv[tri[i]], b = uv[tri[i + 1]], c = uv[tri[i + 2]], m = (a + b + c) / 3f;
            Color sum = Color.clear;
            foreach (Vector2 p in new[] { m, (a + m) / 2f, (b + m) / 2f, (c + m) / 2f })
                sum += picture[Mathf.Clamp((int)(Mathf.Repeat(p.y, 1f) * high), 0, high - 1) * across + Mathf.Clamp((int)(Mathf.Repeat(p.x, 1f) * across), 0, across - 1)];
            return sum / 4f;
        }

        static int Nearest(List<Color> list, Color c)
        {
            int best = 0;
            float least = float.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                float d = (list[i].r - c.r) * (list[i].r - c.r) + (list[i].g - c.g) * (list[i].g - c.g) + (list[i].b - c.b) * (list[i].b - c.b);
                if (d < least) { least = d; best = i; }
            }
            return best;
        }

        /// <summary>The five colours that describe a painted texture best, from dark to light.</summary>
        static List<Color> Clusters(int[] tri, Vector2[] uv, Color[] picture, int across)
        {
            var seen = new List<Color>();
            for (int i = 0; i < tri.Length; i += 3) seen.Add(Average(tri, i, uv, picture, across));
            seen = seen.OrderBy(c => c.grayscale).ToList();
            var centres = Enumerable.Range(0, 5).Select(i => seen[(int)((seen.Count - 1) * (i / 4f))]).ToList();
            for (int go = 0; go < 12; go++)
            {
                var groups = seen.GroupBy(c => Nearest(centres, c)).ToDictionary(g => g.Key, g => g.Aggregate(Color.clear, (a, b) => a + b) / g.Count());
                centres = centres.Select((c, i) => groups.TryGetValue(i, out Color mean) ? mean : c).ToList();
            }
            return centres.OrderBy(c => c.grayscale).ToList();
        }

        static bool Prune(Transform t, HashSet<Transform> used)
        {
            bool needed = used.Contains(t);
            for (int i = t.childCount - 1; i >= 0; i--) needed |= Prune(t.GetChild(i), used);
            if (!needed && t.parent != null) Object.DestroyImmediate(t.gameObject);
            return needed;
        }

        /// <summary>How fast the ground passes under a foot while it stands. The foot is the end of a chain that moves most along the way.</summary>
        static float GroundSpeed(GameObject model, AnimationClip clip)
        {
            GameObject probe = Object.Instantiate(model);
            const int Steps = 48;
            Transform[] ends = probe.GetComponentsInChildren<Transform>().Where(t => t.childCount == 0).ToArray();
            var track = new Vector3[ends.Length, Steps + 1];
            for (int i = 0; i <= Steps; i++)
            {
                clip.SampleAnimation(probe, clip.length * i / Steps);
                for (int e = 0; e < ends.Length; e++) track[e, i] = ends[e].position;
            }
            Object.DestroyImmediate(probe);
            float lowest = float.MaxValue;
            for (int e = 0; e < ends.Length; e++) for (int i = 0; i <= Steps; i++) lowest = Mathf.Min(lowest, track[e, i].y);
            float best = 0f;
            for (int e = 0; e < ends.Length; e++)
            {
                float low = float.MaxValue, high = float.MinValue;
                for (int i = 0; i <= Steps; i++) { low = Mathf.Min(low, track[e, i].y); high = Mathf.Max(high, track[e, i].y); }
                if (low > lowest + (high - low) * 1.5f || high - low < 0.0001f) continue;
                var planted = new List<float>();
                for (int i = 0; i < Steps; i++)
                    if (track[e, i].y < low + (high - low) * 0.25f) planted.Add(new Vector2(track[e, i + 1].x - track[e, i].x, track[e, i + 1].z - track[e, i].z).magnitude * Steps / clip.length);
                if (planted.Count < 3) continue;
                planted.Sort();
                best = Mathf.Max(best, planted[planted.Count / 2]);
            }
            return best;
        }
    }
}
