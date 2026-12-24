using System;
using UnityEngine;

namespace Wickwild
{
    /// <summary>What the player chose in the settings. Kept on this computer, not in the world.</summary>
    public static class GameOptions
    {
        public enum Kind { Volume, Mouse, View, HudSize, Shake, Flashes, Danger, Compass }

        /// <summary>One line in the settings: from, to, step, and what a new player starts with.</summary>
        public struct Option
        {
            public Kind Kind;
            public string Name, Help;
            public float Least, Most, Step, Usual;
            public string[] Words; // for choices instead of numbers
        }

        public static readonly Option[] All =
        {
            new Option { Kind = Kind.Volume, Name = "Sound", Help = "How loud everything is", Least = 0f, Most = 100f, Step = 5f, Usual = 100f },
            new Option { Kind = Kind.Mouse, Name = "Mouse speed", Help = "How fast the view turns", Least = 20f, Most = 300f, Step = 10f, Usual = 100f },
            new Option { Kind = Kind.View, Name = "Field of view", Help = "How wide you see in first person", Least = 55f, Most = 100f, Step = 5f, Usual = 70f },
            new Option { Kind = Kind.HudSize, Name = "Interface size", Help = "Makes the bars, slots and text bigger or smaller", Least = 70f, Most = 140f, Step = 5f, Usual = 100f },
            new Option { Kind = Kind.Shake, Name = "Camera shake", Help = "0 keeps the picture still", Least = 0f, Most = 100f, Step = 10f, Usual = 100f },
            new Option { Kind = Kind.Flashes, Name = "Screen flashes", Help = "Coloured edges when you are hurt or healed", Least = 0f, Most = 100f, Step = 10f, Usual = 100f },
            new Option { Kind = Kind.Danger, Name = "Danger", Help = "How much animals, falls and fire hurt", Least = 0f, Most = 2f, Step = 1f, Usual = 1f, Words = new[] { "Peaceful", "Normal", "Wild" } },
            new Option { Kind = Kind.Compass, Name = "Compass", Help = "Directions and places at the top", Least = 0f, Most = 1f, Step = 1f, Usual = 1f, Words = new[] { "Hidden", "Shown" } },
        };

        static readonly float[] values = new float[All.Length];
        static bool known;
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            known = false;
            Changed = null;
        }

        static void Read()
        {
            known = true;
            // Automatic tests always run with the usual settings.
            for (int i = 0; i < All.Length; i++) values[i] = Application.isBatchMode ? All[i].Usual : Mathf.Clamp(PlayerPrefs.GetFloat("Wickwild " + All[i].Kind, All[i].Usual), All[i].Least, All[i].Most);
            AudioListener.volume = values[(int)Kind.Volume] * 0.01f;
        }

        public static float Get(Kind kind)
        {
            if (!known) Read();
            return values[(int)kind];
        }

        public static void Set(Kind kind, float value)
        {
            if (!known) Read();
            Option o = All[(int)kind];
            value = Mathf.Clamp(Mathf.Round((value - o.Least) / o.Step) * o.Step + o.Least, o.Least, o.Most);
            if (Mathf.Approximately(value, values[(int)kind])) return;
            values[(int)kind] = value;
            if (!Application.isBatchMode) PlayerPrefs.SetFloat("Wickwild " + kind, value);
            if (kind == Kind.Volume) AudioListener.volume = value * 0.01f;
            Changed?.Invoke();
        }

        public static string Say(Kind kind)
        {
            Option o = All[(int)kind];
            float v = Get(kind);
            return o.Words != null ? o.Words[Mathf.RoundToInt(v - o.Least)] : kind == Kind.View ? $"{v:F0}°" : $"{v:F0}%";
        }

        /// <summary>Settings that are parts of a hundred, as 0 to 1 or more.</summary>
        public static float Part(Kind kind) => Get(kind) * 0.01f;
        public static float Harm => Get(Kind.Danger) < 0.5f ? 0f : Get(Kind.Danger) < 1.5f ? 1f : 1.6f;
    }
}
