using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// The animal models, prepared by AnimalSetup: one skinned mesh each, with numbered colours that can be repainted for
    /// every region, and an animator whose states have the same names for every animal.
    /// </summary>
    public class AnimalBook : ScriptableObject
    {
        [Serializable]
        public class Model
        {
            public string Name;
            public GameObject Prefab;
            public Mesh Mesh;
            public string[] Slots;       // names of the colours
            public Color[] Colors;
            public float Unit = 1f;      // scale that makes it one block tall
            public float Length, Width;  // in blocks, when it is one block tall
            public float Stand;          // how high the middle of a flier is above the ground when it sits
            public float Walk, Run;      // how fast the ground passes under the feet in the clips, at that size
            public string[] States;

            HashSet<string> known;
            public bool Has(string state) => (known ??= new HashSet<string>(States)).Contains(state);
        }

        public Model[] Models;

        public Model Find(string name)
        {
            foreach (Model m in Models) if (m.Name == name) return m;
            return null;
        }
    }

    /// <summary>One look of a model: the same shape with its own colours. All looks share one small palette, so they share a material.</summary>
    public class AnimalSkin
    {
        const int Across = 16;
        static readonly List<Color> palette = new List<Color>();
        static Texture2D paint;
        static bool paintOld;

        public readonly AnimalBook.Model Model;
        readonly Mesh mesh;
        readonly bool glows;

        /// <summary>Colours by the name of the slot; everything else keeps the colour it was made with. Glowing slots shine at night.</summary>
        public AnimalSkin(AnimalBook.Model model, Dictionary<string, Color> tints = null, params string[] glowing)
        {
            Model = model;
            mesh = UnityEngine.Object.Instantiate(model.Mesh);
            mesh.hideFlags = HideFlags.HideAndDontSave;
            var spots = new Vector2[model.Slots.Length];
            var shines = new bool[spots.Length];
            for (int i = 0; i < spots.Length; i++)
            {
                Color c = model.Colors[i];
                if (tints != null && tints.TryGetValue(model.Slots[i], out Color tint)) c = tint;
                spots[i] = Paint(c);
                shines[i] = Array.IndexOf(glowing, model.Slots[i]) >= 0;
                glows |= shines[i];
            }
            Vector2[] uv = mesh.uv;
            var slot = new int[uv.Length];
            for (int i = 0; i < uv.Length; i++) uv[i] = spots[slot[i] = Mathf.RoundToInt(uv[i].x)];
            mesh.uv = uv;
            if (!glows) return;
            int[] all = mesh.triangles;
            var plain = new List<int>();
            var bright = new List<int>();
            for (int i = 0; i < all.Length; i += 3)
            {
                List<int> list = shines[slot[all[i]]] ? bright : plain;
                for (int k = 0; k < 3; k++) list.Add(all[i + k]);
            }
            mesh.subMeshCount = 2;
            mesh.SetTriangles(plain, 0);
            mesh.SetTriangles(bright, 1);
        }

        public static Vector2 Paint(Color c)
        {
            int i = palette.IndexOf(c);
            if (i < 0)
            {
                i = Mathf.Min(palette.Count, Across * Across - 1);
                if (i == palette.Count) palette.Add(c);
                paintOld = true;
            }
            return new Vector2((i % Across + 0.5f) / Across, (i / Across + 0.5f) / Across);
        }

        public static Texture2D Palette()
        {
            if (paint == null) paint = new Texture2D(Across, Across, TextureFormat.RGBA32, false) { name = "Animal Colours", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            else if (!paintOld) return paint;
            for (int i = 0; i < Across * Across; i++) paint.SetPixel(i % Across, i / Across, i < palette.Count ? palette[i] : Color.white);
            paint.Apply(false);
            paintOld = false;
            return paint;
        }

        /// <summary>Puts this animal under an object, looking along +z.</summary>
        public Animator Dress(Transform root, Material look, Material glow)
        {
            GameObject body = UnityEngine.Object.Instantiate(Model.Prefab, root, false);
            body.name = "Body";
            var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            skin.sharedMaterials = glows ? new[] { look, glow } : new[] { look };
            return body.GetComponentInChildren<Animator>();
        }

        public void Release() => UnityEngine.Object.Destroy(mesh);
    }
}
