using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>Wick's flame remembers the animals it has seen, and can take their shape: a real animal model, painted with fire.</summary>
    public class FlameSpirit
    {
        static readonly int FadeId = Shader.PropertyToID("_Fade");
        readonly GameObject root;
        readonly Animator body;
        readonly Material fire;
        readonly AnimalSkin skin;
        string playing;
        float gone = 1f;

        public Transform Place => root.transform;
        public bool Shown => root.activeSelf;

        public FlameSpirit(AnimalBook book, string model)
        {
            AnimalBook.Model m = book.Find(model);
            var coat = new Dictionary<string, Color>();
            foreach (string slot in m.Slots) coat[slot] = slot.StartsWith("Eye") || slot == "Beak" ? new Color(0.05f, 0.02f, 0.04f) : Color.white;
            skin = new AnimalSkin(m, coat);
            fire = new Material(Resources.Load<Shader>("ToonSpirit")) { hideFlags = HideFlags.HideAndDontSave };
            fire.SetTexture("_BaseMap", AnimalSkin.Palette());
            root = new GameObject("Flame " + model) { hideFlags = HideFlags.DontSave };
            body = skin.Dress(root.transform, fire, fire);
            body.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            root.SetActive(false);
        }

        public void Show(bool on)
        {
            root.SetActive(on);
            playing = null;
            gone = 0f;
            fire.SetTexture("_BaseMap", AnimalSkin.Palette());
            fire.SetFloat(FadeId, 0f);
        }

        public void Play(string state, float rate, float fade = 0.06f)
        {
            body.speed = rate;
            if (playing == state) return;
            playing = state;
            body.CrossFadeInFixedTime(state, fade, 0, 0f);
        }

        /// <summary>Burns away. True when nothing is left.</summary>
        public bool Fade(float step)
        {
            gone = Mathf.Min(1f, gone + step);
            fire.SetFloat(FadeId, gone);
            if (gone < 1f) return false;
            root.SetActive(false);
            return true;
        }

        public void Release()
        {
            if (root != null) Object.Destroy(root);
            Object.Destroy(fire);
            skin.Release();
        }
    }
}
