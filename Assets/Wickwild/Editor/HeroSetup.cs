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
        // The last four are for upcoming gameplay: gathering, using, cheering and swinging a tool.
        static readonly string[] Single = { "Jump_Start", "Jump_Land", "PickUp", "Interact", "Cheer", "1H_Melee_Attack_Chop" };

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
            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            AnimatorState move = controller.CreateBlendTreeInController("Move", out BlendTree tree);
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

            EditorUtility.SetDirty(controller);
            return controller;
        }

        static AnimationClip SlideClip(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>($"{Folder}/Slide/{name}.anim");

        static AnimatorState AddState(AnimatorStateMachine machine, string name, AnimationClip clip, float speed)
        {
            AnimatorState state = machine.AddState(name);
            state.motion = clip;
            state.speed = speed;
            return state;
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
