using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wickwild.EditorTools
{
    /// <summary>Builds the starter scene and its materials. Existing materials are reused, so tweaks survive.</summary>
    public static class WickwildSceneBuilder
    {
        const string Root = "Assets/Wickwild";
        public const string ScenePath = Root + "/Scenes/FirstIsland.unity";
        public const string WorldPath = Root + "/Scenes/EndlessWorld.unity";
        const int PlayerLayer = 2; // Ignore Raycast: keeps the camera from colliding with Wick

        [MenuItem("Wickwild/Rebuild Starter Scene")]
        static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Rebuild starter scene",
                    "This replaces FirstIsland.unity and any changes you made in it.", "Rebuild", "Cancel")) return;
            Build();
        }

        [MenuItem("Wickwild/Rebuild Endless World Scene")]
        static void BuildWorldFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(WorldPath) && !EditorUtility.DisplayDialog("Rebuild endless world scene",
                    "This replaces EndlessWorld.unity and any changes you made in it. What you built while playing stays.", "Rebuild", "Cancel")) return;
            BuildWorld();
        }

        public static void Build() => Build(false);
        public static void BuildWorld() => Build(true);

        static void Build(bool endless)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.85f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Hard;
            sun.transform.rotation = Quaternion.Euler(48f, 205f, 0f);

            RenderSettings.skybox = Mat("Sky", "Wickwild/Toon Sky");
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.68f, 0.66f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.8f, 0.7f, 0.8f);
            RenderSettings.ambientGroundColor = new Color(0.45f, 0.4f, 0.6f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.84f, 0.76f, 0.9f);
            RenderSettings.fogStartDistance = endless ? 130f : 28f;
            RenderSettings.fogEndDistance = endless ? 620f : 120f;

            var world = new GameObject("Block World").AddComponent<BlockWorld>();
            Assign(world,
                ("blockMaterial", Mat("Blocks", "Wickwild/Toon World", m => m.SetFloat("_BlockMode", 1f))),
                ("waterMaterial", Mat("Water", "Wickwild/Toon Water")));
            if (endless)
            {
                Assign(world, ("farMaterial", Mat("Far Land", "Wickwild/Toon Far")), ("updraftMaterial", Mat("Updraft", "Wickwild/Toon Updraft")));
                Set(world, "endless", p => p.boolValue = true);
            }
            world.Rebuild();

            // Ways back up: from the low islands to the main one, and from the main one to the high island.
            if (!endless)
            {
                AddUpdraft(world, 62, 16, 13f, true);
                AddUpdraft(world, 11, 59, 12f, true);
                AddUpdraft(world, 55, 51, 17f, false);
            }

            Assign(new GameObject("Day and Night").AddComponent<DayNight>(), ("sun", sun));

            WickController wick = BuildWick();
            wick.transform.position = world.SpawnPoint;
            if (endless) Set(wick, "lampRange", p => p.floatValue = 9f); // caves are dark
            AddPortal(world, wick, endless ? ScenePath : WorldPath);
            var creatures = new GameObject("Creatures").AddComponent<Creatures>();
            Assign(creatures, ("world", world), ("wick", wick), ("book", AnimalSetup.Book()),
                ("look", Mat("Creature", "Wickwild/Toon World", m => m.SetFloat("_OutlineWidth", 0.016f))),
                ("glow", Mat("Creature Glow", "Wickwild/Toon World", m =>
                {
                    m.SetFloat("_OutlineWidth", 0.01f);
                    m.SetColor("_EmissionColor", new Color(0.28f, 0.46f, 0.44f));
                })));
            if (!endless) Set(creatures, "most", p => p.intValue = 14);

            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            var camera = cameraObject.GetComponent<Camera>();
            camera.fieldOfView = 55f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = endless ? 700f : 300f;
            var data = camera.GetUniversalAdditionalCameraData();
            // Off for speed on built-in graphics; tick both on the camera on a stronger PC.
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            var orbit = cameraObject.AddComponent<OrbitCamera>();
            Assign(orbit, ("target", wick));
            Assign(cameraObject.AddComponent<HandView>(), ("wick", wick));
            var waterView = cameraObject.AddComponent<WaterView>();
            Assign(waterView, ("spray", Particles("Spray", world.transform, Mat("Puff", "Wickwild/Toon Puff"), 0.25f, 80)));
            Quaternion look = Quaternion.Euler(20f, 40f, 0f);
            camera.transform.SetPositionAndRotation(wick.transform.position + Vector3.up * 1.3f + look * Vector3.back * 7.5f, look);

            var volume = new GameObject("Post Processing").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = PostProfile();

            EditorSceneManager.SaveScene(scene, endless ? WorldPath : ScenePath);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Wick, the lantern bearer. Rig and animations: KayKit Adventurers by Kay Lousberg (CC0).</summary>
        static WickController BuildWick()
        {
            const float ModelHeight = 2.26f; // feet to hood tip in the source file
            const float Scale = WickController.DefaultHeight / ModelHeight;
            GameObject modelAsset = HeroSetup.ImportModel();
            Material cloth = Mat("Wick Hero", "Wickwild/Toon World", m =>
            {
                m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(HeroSetup.TexturePath));
                m.SetFloat("_OutlineWidth", 0.022f);
            });
            Material ink = Skin("Wick Ink", new Color(0.16f, 0.11f, 0.27f));
            Material glow = Mat("Wick Glow", "Wickwild/Toon World", m =>
            {
                m.SetColor("_BaseColor", new Color(1f, 0.62f, 0.2f));
                m.SetColor("_EmissionColor", new Color(2.2f, 0.85f, 0.12f));
                m.SetFloat("_OutlineWidth", 0.016f);
            });

            var root = new GameObject("Wick") { layer = PlayerLayer };
            var body = root.AddComponent<CharacterController>();
            body.slopeLimit = 50f; // WickController sets the capsule size

            Transform visual = Pivot("Visual", root.transform, Vector3.zero);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visual);
            model.name = "Hero";
            model.transform.localScale = Vector3.one * Scale;

            Transform cape = null, hand = null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = PlayerLayer;
                if (t.name == "Rogue_Cape") cape = t;
                if (t.name == "handslot.r") hand = t;
                if (t.parent != null && t.parent.name.StartsWith("handslot")) t.gameObject.SetActive(false); // pack weapons
                if (t.TryGetComponent(out Renderer r)) r.sharedMaterial = cloth;
            }

            var animator = model.GetComponent<Animator>();
            animator.runtimeAnimatorController = HeroSetup.BuildController(model, Scale);
            animator.applyRootMotion = false;

            Transform lantern = Pivot("Lantern", hand, Vector3.zero);
            lantern.localScale = Vector3.one / Scale;
            const PrimitiveType Can = PrimitiveType.Cylinder, Box = PrimitiveType.Cube;
            Part("Hook", Box, lantern, new Vector3(0f, -0.06f, 0f), new Vector3(0.03f, 0.14f, 0.03f), ink);
            Part("Lid", Can, lantern, new Vector3(0f, -0.14f, 0f), new Vector3(0.20f, 0.025f, 0.20f), ink);
            Part("Flame Glass", PrimitiveType.Sphere, lantern, new Vector3(0f, -0.26f, 0f), new Vector3(0.19f, 0.23f, 0.19f), glow);
            Part("Base", Can, lantern, new Vector3(0f, -0.38f, 0f), new Vector3(0.20f, 0.025f, 0.20f), ink);
            for (int i = 0; i < 4; i++)
            {
                Vector3 side = Quaternion.Euler(0f, 45f + i * 90f, 0f) * Vector3.forward * 0.09f;
                Part("Bar", Box, lantern, side + Vector3.down * 0.26f, new Vector3(0.02f, 0.24f, 0.02f), ink);
            }
            Transform lamp = Pivot("Lamp Light", lantern, new Vector3(0f, -0.2f, 0f));

            var controller = root.AddComponent<WickController>();
            Assign(controller, ("visual", visual), ("animator", animator), ("cape", cape), ("lantern", lantern), ("lampPoint", lamp), ("glider", BuildGlider(visual, ink)));

            var voice = root.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            Material puff = Mat("Puff", "Wickwild/Toon Puff");
            var feel = root.AddComponent<WickFeel>();
            Assign(feel, ("visual", visual), ("animator", animator), ("voice", voice),
                ("dust", Particles("Dust", root.transform, puff, -0.04f, 60)),
                ("drops", Particles("Drops", root.transform, puff, 1.6f, 60)),
                ("ripples", Ripples(root.transform)),
                ("bubbles", Particles("Bubbles", root.transform, puff, 0f, 40)));
            var effects = root.AddComponent<BlockEffects>();
            Assign(effects, ("unravel", Mat("Unravel", "Wickwild/Toon Unravel")), ("shards", Mat("Shards", "Wickwild/Toon Shards")), ("thread", Mat("Light Thread", "Wickwild/Toon Thread")));
            Assign(root.AddComponent<SpawnEffect>(), ("light", Mat("Arrival", "Wickwild/Toon Arrival")));
            var tool = root.AddComponent<BlockTool>();
            Assign(new GameObject("Hotbar").AddComponent<Hotbar>(), ("tool", tool));
            return controller;
        }

        static Glider BuildGlider(Transform visual, Material ink)
        {
            Transform pivot = Pivot("Glider", visual, new Vector3(0f, 2.4f, 0f));
            var glider = pivot.gameObject.AddComponent<Glider>();
            var renderer = pivot.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[]
            {
                Paper("Glider Paper", new Color(1f, 0.86f, 0.55f), new Color(0.38f, 0.24f, 0.06f)),
                Paper("Glider Trim", new Color(0.98f, 0.45f, 0.38f), new Color(0.26f, 0.07f, 0.03f)),
            };
            renderer.enabled = false; // opens in play
            Part("Cord Left", PrimitiveType.Cube, visual, Vector3.zero, Vector3.one, ink);
            Part("Cord Right", PrimitiveType.Cube, visual, Vector3.zero, Vector3.one, ink);
            Transform left = visual.Find("Cord Left"), right = visual.Find("Cord Right");
            left.gameObject.SetActive(false);
            right.gameObject.SetActive(false);
            Assign(glider, ("cordLeft", left), ("cordRight", right));
            return glider;
        }

        /// <summary>Paper with the lantern's light shining through it.</summary>
        static Material Paper(string name, Color color, Color glow) => Mat(name, "Wickwild/Toon World", m =>
        {
            m.SetColor("_BaseColor", color);
            m.SetColor("_EmissionColor", glow);
            m.SetFloat("_OutlineWidth", 0.022f);
        });

        /// <summary>Puts a gate on the nearest open, level ground, facing the place where Wick starts.</summary>
        static void AddPortal(BlockWorld world, WickController wick, string leadsTo)
        {
            Vector3Int start = world.CellAt(world.SpawnPoint);
            Vector3Int best = start;
            bool turned = false;
            float least = float.MaxValue;
            for (int x = -22; x <= 22; x++)
            for (int z = -22; z <= 22; z++)
            for (int y = -3; y <= 3; y++)
            for (int side = 0; side < 2; side++)
            {
                var c = start + new Vector3Int(x, y, z);
                int along = side == 0 ? z : x, across = side == 0 ? x : z;
                float away = new Vector2(x, z).magnitude;
                if (away < 7f || Mathf.Abs(along) < 6) continue; // not so close that Wick starts in it
                // Straight ahead of the first look is best.
                float score = away + Mathf.Abs(across) * 0.5f + Mathf.Abs(y) * 2f + Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(x, z) * Mathf.Rad2Deg, 40f)) * 0.1f;
                if (score >= least) continue;
                score += Roughness(world, c, side == 1, along > 0 ? -1 : 1);
                if (score >= least) continue;
                least = score;
                best = c;
                turned = side == 1;
            }
            if (least == float.MaxValue) { Debug.LogWarning("No level ground for the portal near the start."); return; }
            var portal = new GameObject("Portal");
            portal.transform.SetPositionAndRotation(best + new Vector3(0.5f, 0f, 0.5f), Quaternion.Euler(0f, turned ? 90f : 0f, 0f));
            portal.SetActive(false);
            var gate = portal.AddComponent<Portal>();
            Assign(gate, ("world", world), ("wick", wick), ("blockMaterial", Mat("Blocks", "Wickwild/Toon World")),
                ("swirlMaterial", Mat("Portal", "Wickwild/Toon Portal")), ("coverMaterial", Mat("Portal Cover", "Wickwild/Portal Cover")));
            Set(gate, "scenePath", p => p.stringValue = leadsTo);
            portal.SetActive(true);
        }

        /// <summary>How badly a gate would fit here: 0 on flat open ground, more for holes and bumps under it, infinite when blocked.</summary>
        static float Roughness(BlockWorld world, Vector3Int c, bool turned, int front)
        {
            float rough = 0f;
            // The way in must be walkable: level up to the floor of the gate, then never more than one block at a time.
            for (int a = -1; a <= 1; a++)
            {
                int ground = 0;
                for (int b = 3; b <= 7; b++)
                {
                    Vector3Int at = c + (turned ? new Vector3Int(b * front, 0, a) : new Vector3Int(a, 0, b * front));
                    int here = ground + 1;
                    while (here > ground - 2 && !world.SolidAt(at + Vector3Int.up * (here - 1))) here--;
                    if (here > ground + 1 || here < ground - 1 || (b == 3 && here != 0) || world.SolidAt(at + Vector3Int.up * here)) return float.MaxValue;
                    if (world.BlockIn(at + Vector3Int.up * here) == Block.Water) return float.MaxValue;
                    ground = here;
                }
            }
            for (int a = -4; a <= 4; a++)
            for (int b = -5; b <= 5; b++)
            {
                bool floor = Mathf.Abs(a) <= 3 && Mathf.Abs(b) <= 2, path = Mathf.Abs(a) <= 1;
                if (!floor && !path) continue;
                Vector3Int at = c + (turned ? new Vector3Int(b, 0, a) : new Vector3Int(a, 0, b));
                for (int up = 1; up < 7; up++) if (world.SolidAt(at + Vector3Int.up * up)) return float.MaxValue;
                if (world.BlockIn(at) == Block.Water) return float.MaxValue;
                if (world.SolidAt(at)) rough += floor ? 5f : 1f;
                if (world.PlantAt(at)) rough += 0.3f;
                if (world.SolidAt(at + Vector3Int.down)) continue;
                rough += floor ? 2f : 1f;
            }
            return rough;
        }

        /// <summary>Places rising air on open ground near a column, or floating at y 12 between islands.</summary>
        static void AddUpdraft(BlockWorld world, int x, int z, float height, bool onGround)
        {
            var spot = new Vector3(x + 0.5f, 12f, z + 0.5f);
            if (onGround)
            {
                float best = float.MaxValue;
                for (int dx = -4; dx <= 4; dx++)
                for (int dz = -4; dz <= 4; dz++)
                {
                    int ground = OpenGround(world, x + dx, z + dz);
                    if (ground < 0 || dx * dx + dz * dz >= best) continue;
                    best = dx * dx + dz * dz;
                    spot = new Vector3(x + dx + 0.5f, ground, z + dz + 0.5f);
                }
            }
            var updraft = new GameObject("Updraft", typeof(MeshFilter), typeof(MeshRenderer)).AddComponent<Updraft>();
            updraft.transform.position = world.transform.TransformPoint(spot);
            updraft.Setup(2.4f, height);
            var renderer = updraft.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Mat("Updraft", "Wickwild/Toon Updraft");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>Height of the ground in this column when nothing hangs over it or right beside it; -1 otherwise.</summary>
        static int OpenGround(BlockWorld world, int x, int z)
        {
            int ground = -1;
            for (int y = 0; y < 36; y++) if (world.Get(x, y, z) != Block.Air) ground = y + 1;
            if (ground < 0 || !world.Get(x, ground - 1, z).IsMossy()) return -1;
            for (int dx = -2; dx <= 2; dx++)
            for (int dz = -2; dz <= 2; dz++)
            for (int y = ground + 2; y < 36; y++)
                if (world.Get(x + dx, y, z + dz) != Block.Air) return -1;
            return ground;
        }

        /// <summary>An idle particle system; WickFeel emits from it by script.</summary>
        static ParticleSystem Particles(string name, Transform parent, Material material, float gravity, int max)
        {
            var system = Pivot(name, parent, Vector3.zero).gameObject.AddComponent<ParticleSystem>();
            system.gameObject.layer = 0; // still seen in first person, where Wick is not
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = true;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0f)));
            ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
            drag.enabled = gravity < 0f;
            drag.drag = 3f;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }

        /// <summary>Rings that lie flat on the water, growing and thinning until they are gone.</summary>
        static ParticleSystem Ripples(Transform parent)
        {
            ParticleSystem system = Particles("Ripples", parent, Mat("Ripple", "Wickwild/Toon Ripple"), 0f, 24);
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f, 0f, 1.6f), new Keyframe(1f, 1f, 0.3f, 0f)));
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f) }, new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            system.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            return system;
        }

        static Transform Pivot(string name, Transform parent, Vector3 position)
        {
            Transform t = new GameObject(name) { layer = PlayerLayer }.transform;
            t.SetParent(parent, false);
            t.localPosition = position;
            return t;
        }

        static void Part(string name, PrimitiveType shape, Transform parent, Vector3 position, Vector3 scale, Material material, Vector3 euler = default)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.name = name;
            part.layer = PlayerLayer;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(euler);
            part.transform.localScale = scale;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        static void Assign(Component component, params (string field, Object value)[] values)
        {
            var so = new SerializedObject(component);
            foreach (var (field, value) in values) so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Set(Component component, string field, System.Action<SerializedProperty> change)
        {
            var so = new SerializedObject(component);
            change(so.FindProperty(field));
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Material Skin(string name, Color color, float outline = 0.022f) => Mat(name, "Wickwild/Toon World", m =>
        {
            m.SetColor("_BaseColor", color);
            m.SetFloat("_OutlineWidth", outline);
        });

        static Material Mat(string name, string shader, System.Action<Material> setup = null)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find(shader));
            setup?.Invoke(material);
            Directory.CreateDirectory(Root + "/Materials");
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static VolumeProfile PostProfile()
        {
            string path = Root + "/Materials/Wickwild Post.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.6f);
            bloom.downscale.Override(BloomDownscaleMode.Quarter); // looks the same here and costs far less
            bloom.maxIterations.Override(4);
            var grade = profile.Add<ColorAdjustments>();
            grade.saturation.Override(8f);
            grade.contrast.Override(6f);
            var vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0.18f);
            vignette.color.Override(new Color(0.2f, 0.12f, 0.35f));
            foreach (VolumeComponent c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }
    }
}
