using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Wickwild.EditorTools
{
    /// <summary>Imports the hero model with only the clips we use, and builds the animator controller for it.</summary>
    public static class HeroSetup
    {
        const string Folder = "Assets/Wickwild/Characters/Wayfarer";
        const string ModelPath = Folder + "/Wayfarer.fbx";
        const string ControllerPath = Folder + "/Wick.controller";
        public const string TexturePath = Folder + "/Wayfarer.png";

        const float StrollSpeed = 1.2f;              // only passed through when starting and stopping
        const float WalkSpeed = 4f, RunSpeed = 6f; // match WickController

        static readonly string[] Looping = { "Idle", "Walking_A", "Running_A", "Jump_Idle" };
        static readonly string[] Single = { "Jump_Start", "Jump_Land", "PickUp", "Interact", "Cheer", "1H_Melee_Attack_Chop", "1H_Melee_Attack_Slice_Diagonal", "1H_Melee_Attack_Slice_Horizontal", "2H_Melee_Attack_Spin", "2H_Melee_Attack_Chop", "2H_Melee_Attack_Slice", "Spellcast_Shoot", "Spellcast_Raise", "Throw", "Hit_A", "Death_A" };

        public static GameObject ImportModel()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer.clipAnimations.Length != Looping.Length + Single.Length)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importCameras = importer.importLights = false;
                importer.animationCompression = ModelImporterAnimationCompression.Optimal;
                var clips = importer.defaultClipAnimations.Where(c => Looping.Contains(c.name) || Single.Contains(c.name)).ToArray();
                foreach (ModelImporterClipAnimation c in clips) c.loopTime = Looping.Contains(c.name);
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        }

        public static AnimatorController BuildController(GameObject model, float scale)
        {
            Dictionary<string, AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__")).ToDictionary(c => c.name);

            AssetDatabase.DeleteAsset(ControllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter { name = "Blow Rate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            controller.AddParameter(new AnimatorControllerParameter { name = "Stride", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            AnimatorState move = controller.CreateBlendTreeInController("Move", out BlendTree tree);
            move.speedParameter = "Stride"; // below zero to walk backwards
            move.speedParameterActive = true;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(clips["Idle"], 0f);
            tree.AddChild(clips["Walking_A"], StrollSpeed);
            tree.AddChild(clips["Running_A"], WalkSpeed);
            tree.AddChild(clips["Running_A"], RunSpeed);
            // Play each cycle at the rate that keeps the feet from sliding.
            ChildMotion[] children = tree.children;
            float runGround = GroundSpeed(model, clips["Running_A"], scale);
            children[1].timeScale = Mathf.Clamp(StrollSpeed / GroundSpeed(model, clips["Walking_A"], scale), 0.7f, 2.4f);
            children[2].timeScale = Mathf.Clamp(WalkSpeed / runGround, 0.7f, 2.4f);
            children[3].timeScale = Mathf.Clamp(RunSpeed / runGround, 0.7f, 2.4f);
            tree.children = children;
            Debug.Log($"Wick animation rates: stroll {children[1].timeScale:F2}, jog {children[2].timeScale:F2}, run {children[3].timeScale:F2}");
            machine.defaultState = move;

            AnimatorState jump = AddState(machine, "Jump Start", clips["Jump_Start"], 1.4f);
            AnimatorState air = AddState(machine, "Air", clips["Jump_Idle"], 1f);
            AnimatorState land = AddState(machine, "Land", clips["Jump_Land"], 1.6f);
            // Sideways slide: Universal Animation Library 2 by Quaternius (CC0), refitted to this skeleton.
            AnimatorState slideStart = AddState(machine, "Slide Start", SlideClip("Slide Start"), 2.3f);
            AnimatorState slide = AddState(machine, "Slide", SlideClip("Slide"), 1f);
            AnimatorState slideExit = AddState(machine, "Slide Exit", SlideClip("Slide Exit"), 1.5f);
            Then(slideStart, slide, 0.85f, 0.1f);
            Then(slideExit, move, 0.6f, 0.14f);
            AnimatorState pour = AddState(machine, "Pour", clips["Interact"], 1.5f);
            Then(pour, move, 0.75f, 0.15f);
            Then(jump, air, 0.85f, 0.12f);
            Then(land, move, 0.6f, 0.15f);

            // ---- fighting: the lantern on its chain, the fox, the hawk
            foreach (var (name, clip, rate) in new[] { ("Blow 1", "1H_Melee_Attack_Slice_Diagonal", 1.45f), ("Blow 2", "2H_Melee_Attack_Slice", 1.45f), ("Blow 3", "2H_Melee_Attack_Spin", 1.9f), ("Cast", "Throw", 1.5f) })
                Paced(AddState(machine, name, clips[clip], rate));
            AnimatorState dive = AddState(machine, "Dive", clips["Spellcast_Raise"], 0.6f), diveEnd = AddState(machine, "Dive End", Part(clips["2H_Melee_Attack_Chop"], "Dive End", 0.48f, 1f), 1.25f);

            // The same blows from the hips up, for walking and running.
            var mask = new AvatarMask { name = "Upper Body" };
            GameObject probe = Object.Instantiate(model);
            Transform[] bones = probe.GetComponentsInChildren<Transform>();
            mask.transformCount = bones.Length;
            Transform spine = bones.First(b => b.name == "spine");
            for (int i = 0; i < bones.Length; i++)
            {
                mask.SetTransformPath(i, AnimationUtility.CalculateTransformPath(bones[i], probe.transform));
                mask.SetTransformActive(i, bones[i].IsChildOf(spine));
            }
            Object.DestroyImmediate(probe);
            AssetDatabase.AddObjectToAsset(mask, controller);
            controller.AddLayer("Upper Body");
            AnimatorControllerLayer[] layers = controller.layers;
            layers[1].avatarMask = mask;
            layers[1].defaultWeight = 0f;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            controller.layers = layers;
            AnimatorStateMachine upper = controller.layers[1].stateMachine;
            upper.defaultState = AddState(upper, "Nothing", clips["Idle"], 1f);
            foreach (var (name, clip, rate) in new[] { ("Blow 1", "1H_Melee_Attack_Slice_Diagonal", 1.45f), ("Blow 2", "2H_Melee_Attack_Slice", 1.45f), ("Blow 3", "2H_Melee_Attack_Spin", 1.9f), ("Cast", "Throw", 1.5f) }) Paced(AddState(upper, name, clips[clip], rate));
            AddState(upper, "Dive End", (AnimationClip)diveEnd.motion, 1.25f);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        /// <summary>A piece of a clip as a clip of its own.</summary>
        static AnimationClip Part(AnimationClip whole, string name, float from, float to)
        {
            string path = $"{Folder}/Slide/{name}.anim";
            var piece = new AnimationClip { name = name, frameRate = 30f };
            float a = whole.length * from, b = whole.length * to;
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(whole))
            {
                AnimationCurve curve = AnimationUtility.GetEditorCurve(whole, binding);
                var keys = new List<Keyframe>();
                for (float t = a; t <= b + 0.001f; t += 1f / 30f) keys.Add(new Keyframe(t - a, curve.Evaluate(t)));
                if (keys.All(k => Mathf.Abs(k.value - keys[0].value) < 0.0004f)) keys = new List<Keyframe> { keys[0], keys[keys.Count - 1] }; // does not move
                var line = new AnimationCurve(keys.ToArray());
                for (int i = 0; i < line.length; i++) line.SmoothTangents(i, 0f);
                AnimationUtility.SetEditorCurve(piece, binding, line);
            }
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(piece, path);
            return piece;
        }

        static AnimationClip SlideClip(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>($"{Folder}/Slide/{name}.anim");

        static AnimatorState AddState(AnimatorStateMachine machine, string name, AnimationClip clip, float speed)
        {
            AnimatorState state = machine.AddState(name);
            state.motion = clip;
            state.speed = speed;
            return state;
        }

        /// <summary>WickCombat speeds it up and slows it down.</summary>
        static void Paced(AnimatorState state)
        {
            state.speedParameter = "Blow Rate";
            state.speedParameterActive = true;
        }

        static void Then(AnimatorState from, AnimatorState to, float exitTime, float blend)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.hasFixedDuration = true;
            t.duration = blend;
        }

        /// <summary>How fast a planted foot moves back under the body, in world units per second.</summary>
        static float GroundSpeed(GameObject model, AnimationClip clip, float scale)
        {
            GameObject probe = Object.Instantiate(model);
            probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            probe.transform.localScale = Vector3.one;
            Transform foot = probe.GetComponentsInChildren<Transform>().First(t => t.name == "toes.l");
            const int Steps = 60;
            var points = new Vector3[Steps + 1];
            for (int i = 0; i <= Steps; i++)
            {
                clip.SampleAnimation(probe, clip.length * i / Steps);
                points[i] = foot.position;
            }
            Object.DestroyImmediate(probe);

            float low = points.Min(p => p.y), high = points.Max(p => p.y);
            var planted = new List<float>();
            for (int i = 0; i < Steps; i++)
                if (points[i].y < low + (high - low) * 0.25f && points[i + 1].z < points[i].z)
                    planted.Add((points[i].z - points[i + 1].z) * Steps / clip.length);
            if (planted.Count == 0) return 1f;
            planted.Sort();
            return Mathf.Max(0.5f, planted[planted.Count / 2] * scale);
        }
    }
}
