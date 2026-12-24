using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Wickwild.EditorTools
{
    /// <summary>
    /// The downloaded animals that came without bones or motions. Both were added outside Unity and written to small text
    /// files; here they become the same kind of game animal as all others.
    /// </summary>
    public static class AnimalRigs
    {
        public static readonly string[] Names = { "Camel", "Scorpion", "Butterfly", "Parrot", "Gull", "Hawk", "Worm", "Dragon" };

        [Serializable] class Joint { public string Name; public int Parent; public float[] Place; }
        [Serializable] class Key { public string Bone; public float[] Turn, Move; }
        [Serializable] class Motion { public string Name; public float Length; public bool Loop; public int Frames; public Key[] Keys; }
        [Serializable]
        class Rig
        {
            public string Name;
            public string[] Slots;
            public float[] Colors, Points, Normals, Weight;
            public int[] Tone, Triangles, Bone;
            public Joint[] Bones;
            public Motion[] Clips;
            public float Walk, Run, Stand;
        }

        static Vector3 V(float[] a, int i) => new Vector3(a[i * 3], a[i * 3 + 1], a[i * 3 + 2]);

        public static AnimalBook.Model Prepare(string name, string folder)
        {
            string ready = $"{folder}/Ready/{name}";
            Rig rig = JsonUtility.FromJson<Rig>(File.ReadAllText($"{folder}/{name}.json"));

            var root = new GameObject(name);
            var body = new GameObject("Rig");
            body.transform.SetParent(root.transform, false);
            var bones = new Transform[rig.Bones.Length];
            var paths = new Dictionary<string, (string path, Vector3 rest)>();
            for (int i = 0; i < bones.Length; i++)
            {
                Joint j = rig.Bones[i];
                bones[i] = new GameObject(j.Name).transform;
                bones[i].SetParent(j.Parent < 0 ? body.transform : bones[j.Parent], false);
                bones[i].localPosition = V(j.Place, 0) - (j.Parent < 0 ? Vector3.zero : V(rig.Bones[j.Parent].Place, 0));
                paths[j.Name] = (AnimationUtility.CalculateTransformPath(bones[i], body.transform), bones[i].localPosition);
            }

            int count = rig.Tone.Length;
            var mesh = new Mesh { name = name };
            mesh.SetVertices(Enumerable.Range(0, count).Select(i => V(rig.Points, i)).ToList());
            mesh.SetNormals(Enumerable.Range(0, count).Select(i => V(rig.Normals, i)).ToList());
            mesh.SetUVs(0, rig.Tone.Select(t => new Vector2(t, 0f)).ToList());
            mesh.boneWeights = Enumerable.Range(0, count).Select(i => new BoneWeight { boneIndex0 = rig.Bone[i * 2], boneIndex1 = rig.Bone[i * 2 + 1], weight0 = rig.Weight[i * 2], weight1 = rig.Weight[i * 2 + 1] }).ToArray();
            mesh.bindposes = rig.Bones.Select(j => Matrix4x4.Translate(-V(j.Place, 0))).ToArray();
            mesh.SetTriangles(rig.Triangles, 0);
            mesh.RecalculateBounds();

            AssetDatabase.DeleteAsset(ready + ".asset");
            AssetDatabase.CreateAsset(mesh, ready + ".asset");
            AssetDatabase.DeleteAsset(ready + ".controller");
            var controller = AnimatorController.CreateAnimatorControllerAtPath(ready + ".controller");
            foreach (Motion m in rig.Clips)
            {
                AnimationClip clip = Clip(m, paths);
                AssetDatabase.AddObjectToAsset(clip, ready + ".asset");
                AnimatorState state = controller.layers[0].stateMachine.AddState(m.Name);
                state.motion = clip;
                state.writeDefaultValues = true;
                if (m == rig.Clips[0] || m.Name == "Idle") controller.layers[0].stateMachine.defaultState = state;
            }

            var skin = new GameObject("Skin").AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(body.transform, false);
            skin.sharedMesh = mesh;
            skin.bones = bones;
            skin.rootBone = skin.transform;
            skin.quality = SkinQuality.Bone2;
            skin.updateWhenOffscreen = false;
            skin.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            skin.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            Bounds wide = mesh.bounds;
            wide.Expand(Mathf.Max(wide.size.x, wide.size.y, wide.size.z) * (name == "Worm" ? 2.2f : 0.6f));
            skin.localBounds = wide;
            var animator = body.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ready + ".prefab");
            Object.DestroyImmediate(root);
            Vector3 size = mesh.bounds.size;
            Debug.Log($"ANIMAL {name}: {count} points {rig.Triangles.Length / 3} triangles, {bones.Length} bones, size {size}");
            return new AnimalBook.Model
            {
                Name = name, Prefab = prefab, Mesh = mesh, Slots = rig.Slots, Unit = 1f, States = rig.Clips.Select(c => c.Name).ToArray(),
                Colors = Enumerable.Range(0, rig.Slots.Length).Select(i => { Vector3 c = V(rig.Colors, i); return new Color(c.x, c.y, c.z); }).ToArray(),
                Length = size.z, Width = size.x, Walk = rig.Walk, Run = rig.Run, Stand = rig.Stand,
            };
        }

        static AnimationClip Clip(Motion m, Dictionary<string, (string path, Vector3 rest)> paths)
        {
            var clip = new AnimationClip { name = m.Name, frameRate = Mathf.Max(10f, m.Frames / m.Length) };
            foreach (Key k in m.Keys)
            {
                (string path, Vector3 rest) = paths[k.Bone];
                for (int axis = 0; axis < 4; axis++) clip.SetCurve(path, typeof(Transform), "localRotation." + "xyzw"[axis], Line(m, k.Turn, 4, axis, 0f));
                if (k.Move != null && k.Move.Length > 0) for (int axis = 0; axis < 3; axis++) clip.SetCurve(path, typeof(Transform), "localPosition." + "xyz"[axis], Line(m, k.Move, 3, axis, rest[axis]));
            }
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = m.Loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        /// <summary>A smooth line through the numbers; the end of a loop runs into its start.</summary>
        static AnimationCurve Line(Motion m, float[] all, int wide, int axis, float add)
        {
            float step = m.Length / m.Frames;
            float At(int i) => all[(m.Loop ? (i + m.Frames) % m.Frames : Mathf.Clamp(i, 0, m.Frames)) * wide + axis] + add;
            bool still = true;
            for (int i = 1; i <= m.Frames; i++) still &= Mathf.Abs(At(i) - At(0)) < 0.0002f;
            if (still) return AnimationCurve.Constant(0f, m.Length, At(0));
            var keys = new Keyframe[m.Frames + 1];
            for (int i = 0; i <= m.Frames; i++) { float slope = (At(i + 1) - At(i - 1)) / (2f * step); keys[i] = new Keyframe(i * step, At(i), slope, slope); }
            return new AnimationCurve(keys);
        }
    }
}
