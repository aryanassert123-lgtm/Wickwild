using UnityEngine;

namespace Wickwild
{
    /// <summary>Synthesises Wick's movement sounds at start-up, so the game ships no audio files yet.</summary>
    public class FeelSounds
    {
        const int Rate = 22050;
        readonly System.Random random = new System.Random(11);

        public readonly AudioClip Moss, Sand, Stone, Wood, Chime, Splash, Jump, Land, Skid, Sail, Stroke,
            Tick, Burst, Place, Snip, Refuse, Creak, Thud, Warp, Arrive, Snow, Squeak, Low, Flutter, Call, Hiss, Douse, Bleat, Yip, Growl, Howl, Roar, Rumble, Maw, Chirp, Mew, Screech, Click, Grumble, Hurt, Fade, Heal, Pant, Beat, Select, Accept, Swing;

        public FeelSounds()
        {
            // length, noise brightness 0..1, noise level, tone start Hz, tone end Hz, tone level, attack, decay speed
            Moss = Make("Moss Step", 0.13f, 0.16f, 0.9f, 130, 80, 0.25f, 0.012f, 30);
            Sand = Make("Sand Step", 0.17f, 0.42f, 0.7f, 90, 70, 0.10f, 0.025f, 22);
            Stone = Make("Stone Step", 0.09f, 0.55f, 0.6f, 320, 190, 0.45f, 0.002f, 55);
            Wood = Make("Wood Step", 0.12f, 0.22f, 0.5f, 210, 130, 0.60f, 0.003f, 38);
            Chime = Make("Crystal Step", 0.45f, 0.70f, 0.10f, 1320, 1310, 0.50f, 0.002f, 11, 2.76f);
            Splash = Make("Splash", 0.32f, 0.38f, 0.9f, 420, 160, 0.18f, 0.015f, 13);
            Jump = Make("Jump", 0.18f, 0.20f, 0.5f, 170, 330, 0.25f, 0.030f, 17);
            Land = Make("Land", 0.22f, 0.12f, 0.8f, 110, 48, 0.80f, 0.003f, 21);
            Sail = Make("Sail", 0.42f, 0.12f, 0.8f, 95, 210, 0.35f, 0.050f, 9);
            Stroke = Make("Swim Stroke", 0.34f, 0.24f, 0.8f, 260, 130, 0.14f, 0.070f, 11);
            Skid = Make("Skid", 0.30f, 0.34f, 0.8f, 100, 90, 0.05f, 0.040f, 11);
            Tick = Make("Unravel Tick", 0.07f, 0.55f, 0.25f, 880, 1040, 0.60f, 0.002f, 60, 2.76f);
            Burst = Make("Burst", 0.38f, 0.40f, 0.6f, 260, 780, 0.40f, 0.004f, 12, 1.5f);
            Place = Make("Weave", 0.30f, 0.25f, 0.4f, 660, 330, 0.60f, 0.004f, 15, 1.5f);
            Snip = Make("Snip", 0.14f, 0.60f, 0.8f, 500, 900, 0.15f, 0.004f, 34);
            Refuse = Make("Refuse", 0.16f, 0.15f, 0.3f, 150, 110, 0.80f, 0.006f, 24);
            Creak = Make("Tree Creak", 1.10f, 0.10f, 0.5f, 140, 62, 0.50f, 0.180f, 2.4f, 3.7f);
            Thud = Make("Tree Crash", 0.85f, 0.18f, 0.9f, 80, 32, 0.90f, 0.004f, 6.5f);
            Warp = Make("Portal", 1.30f, 0.14f, 0.6f, 180, 720, 0.55f, 0.350f, 2.2f, 1.5f);
            Arrive = Make("Arrive", 1.20f, 0.45f, 0.12f, 440, 880, 0.55f, 0.120f, 3.4f, 1.5f);
            Snow = Make("Snow Step", 0.16f, 0.62f, 0.8f, 120, 80, 0.08f, 0.020f, 26);
            Squeak = Make("Hoplet", 0.20f, 0.30f, 0.05f, 620, 1080, 0.70f, 0.012f, 14, 1.5f);
            Low = Make("Mossback", 1.10f, 0.08f, 0.25f, 92, 64, 0.80f, 0.160f, 2.6f, 2.02f);
            Flutter = Make("Glimbat", 0.35f, 0.50f, 0.20f, 1480, 1960, 0.35f, 0.030f, 10, 2.76f);
            Call = Make("Frosthorn", 0.70f, 0.12f, 0.08f, 520, 390, 0.60f, 0.060f, 5, 3f);
            Hiss = Make("Snuffer", 0.60f, 0.45f, 0.9f, 210, 120, 0.25f, 0.080f, 6);
            Bleat = Make("Dunewool", 0.62f, 0.16f, 0.12f, 300, 235, 0.65f, 0.050f, 4.5f, 2.02f);
            Yip = Make("Emberfox", 0.24f, 0.30f, 0.18f, 720, 430, 0.65f, 0.008f, 13, 1.5f);
            Growl = Make("Duskwolf", 0.85f, 0.14f, 0.9f, 96, 70, 0.55f, 0.090f, 3.2f, 3.1f);
            Howl = Make("Howl", 2.30f, 0.10f, 0.10f, 300, 415, 0.75f, 0.500f, 1.1f, 2.01f);
            Swing = Make("Lantern Swing", 0.24f, 0.34f, 0.9f, 420, 190, 0.22f, 0.050f, 13);
            Hurt = Make("Hurt", 0.26f, 0.20f, 0.8f, 240, 95, 0.90f, 0.004f, 14, 1.5f);
            Fade = Make("Flame Out", 2.20f, 0.10f, 0.35f, 330, 62, 0.75f, 0.020f, 1.8f, 1.5f);
            Heal = Make("Flame Grows", 0.75f, 0.40f, 0.06f, 520, 1040, 0.55f, 0.060f, 5, 1.5f);
            Pant = Make("Out Of Breath", 0.55f, 0.16f, 1.0f, 210, 130, 0.08f, 0.140f, 6);
            Beat = Make("Heartbeat", 0.22f, 0.05f, 0.4f, 74, 46, 1.00f, 0.008f, 17);
            Select = Make("Menu Move", 0.06f, 0.40f, 0.15f, 740, 820, 0.55f, 0.002f, 60, 1.5f);
            Accept = Make("Menu Choose", 0.28f, 0.40f, 0.08f, 660, 990, 0.60f, 0.003f, 14, 1.5f);
            Roar = Make("Cindrake", 2.10f, 0.16f, 1.0f, 118, 52, 0.70f, 0.160f, 1.5f, 1.52f);
            Rumble = Make("Dunes Tremble", 1.70f, 0.05f, 1.0f, 46, 38, 0.60f, 0.300f, 0.9f, 1.5f);
            Maw = Make("Dunemaw", 1.40f, 0.22f, 1.0f, 74, 150, 0.60f, 0.060f, 2.4f, 1.41f);
            Chirp = Make("Chirrup", 0.16f, 0.30f, 0.04f, 1650, 2250, 0.60f, 0.010f, 16, 1.5f);
            Mew = Make("Driftgull", 0.46f, 0.18f, 0.08f, 1180, 760, 0.60f, 0.040f, 6, 2.02f);
            Screech = Make("Skyhawk", 0.80f, 0.36f, 0.22f, 1900, 1120, 0.55f, 0.030f, 4, 1.5f);
            Click = Make("Stingtail", 0.09f, 0.70f, 0.7f, 620, 480, 0.35f, 0.002f, 48, 2.76f);
            Grumble = Make("Dunestrider", 0.95f, 0.10f, 0.35f, 128, 84, 0.70f, 0.120f, 3f, 2.6f);
            Douse = Make("Lantern Out", 0.70f, 0.30f, 0.8f, 520, 90, 0.45f, 0.010f, 6, 1.5f);
        }

        /// <summary>Endless rushing noise whose end blends into its start.</summary>
        public static AudioClip Loop(string name, float length, float brightness)
        {
            int count = (int)(length * Rate), blend = Rate / 2;
            var random = new System.Random(23);
            var raw = new float[count + blend];
            float low = 0f, lower = 0f, peak = 0.0001f;
            for (int i = 0; i < raw.Length; i++)
            {
                low += ((float)random.NextDouble() * 2f - 1f - low) * brightness;
                lower += (low - lower) * 0.02f;
                raw[i] = low * 0.6f + lower * 2f;
            }
            var data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float k = Mathf.Clamp01((float)i / blend);
                data[i] = i < blend ? raw[i] * Mathf.Sqrt(k) + raw[count + i] * Mathf.Sqrt(1f - k) : raw[i];
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (int i = 0; i < count; i++) data[i] *= 0.7f / peak;
            AudioClip clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        AudioClip Make(string name, float length, float brightness, float noiseLevel, float fromHz, float toHz, float toneLevel, float attack, float decay, float overtone = 2f)
        {
            int count = (int)(length * Rate);
            var data = new float[count];
            float low = 0f, phase = 0f, peak = 0.0001f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / Rate, k = (float)i / count;
                low += ((float)random.NextDouble() * 2f - 1f - low) * brightness;
                phase += Mathf.Lerp(fromHz, toHz, k) / Rate * Mathf.PI * 2f;
                float tone = Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * overtone);
                float envelope = Mathf.Clamp01(t / attack) * Mathf.Exp(-t * decay) * Mathf.Clamp01((1f - k) * 8f);
                // Darker noise is quieter, so bring every brightness to a similar level.
                data[i] = (low * noiseLevel / Mathf.Sqrt(brightness) + tone * toneLevel) * envelope;
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (int i = 0; i < count; i++) data[i] *= 0.8f / peak;

            AudioClip clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
