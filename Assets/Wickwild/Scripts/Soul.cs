using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>Something an animal remembers about a place.</summary>
    public struct Memory
    {
        public enum What : byte { Danger, Water }
        public What About;
        public Vector3 Place;
        public float Until, Strength;
    }

    /// <summary>
    /// Who an animal is: its nature, its needs, its family and what it remembers. It lives on when the animal is too far
    /// away to be shown, so the same animals are met again.
    /// </summary>
    public class Soul
    {
        static int count;
        public readonly int Id = ++count;

        public Creatures.Kind Kind;
        public bool Male;
        public int Variety, Family;
        public float Grown = 1f;            // how big it becomes
        public float Age = 1f;              // 0 just born, 1 grown up
        public float Bold, Curious, Social, Lazy, Fierce;

        public float Hunger, Thirst, Tired; // 0 fine, 1 desperate
        public float Health = 1f;
        public float Trust;                 // in Wick: below zero it is afraid, above 0.8 it is a friend

        public Region Home;
        public Vector3 Place, Spot;
        public readonly List<Memory> Memories = new List<Memory>();
        public Creature Shown;              // the animal in the world, if it is there

        public bool Tame => Trust >= 0.8f;
        public float Size => Grown * Mathf.Lerp(0.5f, 1f, Age);
        public bool Young => Age < 0.85f;

        public static Soul Make(Species s, Region home, Vector3 place, System.Random random, int family)
        {
            float Vary(float middle) => Mathf.Clamp01(middle + ((float)random.NextDouble() + (float)random.NextDouble() - 1f) * 0.32f);
            return new Soul
            {
                Kind = s.Kind, Male = random.NextDouble() < 0.4, Variety = random.Next(2), Family = family, Grown = 0.92f + 0.16f * (float)random.NextDouble(),
                Bold = Vary(s.Bold), Curious = Vary(s.Curious), Social = Vary(s.Social), Lazy = Vary(s.Lazy), Fierce = Vary(s.Fierce),
                Hunger = 0.15f + 0.45f * (float)random.NextDouble(), Thirst = 0.3f * (float)random.NextDouble(), Tired = 0.3f * (float)random.NextDouble(),
                Health = s.Health, Home = home, Place = place, Spot = place,
            };
        }

        public void Remember(Memory.What about, Vector3 place, float seconds, float strength)
        {
            for (int i = 0; i < Memories.Count; i++)
                if (Memories[i].About == about && (Memories[i].Place - place).sqrMagnitude < 36f) { Memories.RemoveAt(i); break; }
            if (Memories.Count >= 8) Memories.RemoveAt(0);
            Memories.Add(new Memory { About = about, Place = place, Until = Time.time + seconds, Strength = strength });
        }

        public bool Recall(Memory.What about, Vector3 near, out Memory found)
        {
            found = default;
            float least = float.MaxValue;
            for (int i = Memories.Count - 1; i >= 0; i--)
            {
                if (Memories[i].Until < Time.time) { Memories.RemoveAt(i); continue; }
                float d = (Memories[i].Place - near).sqrMagnitude;
                if (Memories[i].About != about || d >= least) continue;
                least = d;
                found = Memories[i];
            }
            return least < float.MaxValue;
        }

        /// <summary>Time passes for the body, wherever it is.</summary>
        public void Pass(Species s, float seconds, bool asleep, bool working)
        {
            float slow = asleep ? 0.35f : working ? 1.8f : 1f;
            Hunger = Mathf.Clamp01(Hunger + seconds * slow / 260f);
            Thirst = Mathf.Clamp01(Thirst + seconds * slow / 340f);
            Tired = Mathf.Clamp01(Tired + seconds * (asleep ? -1f / 70f : (working ? 1.8f : 1f) / 420f));
            if (Age < 1f) Age = Mathf.Min(1f, Age + seconds / 900f); // grown up after fifteen minutes
            if (Hunger < 0.6f && Health < s.Health) Health = Mathf.Min(s.Health, Health + seconds * s.Health / 90f);
        }
    }
}
