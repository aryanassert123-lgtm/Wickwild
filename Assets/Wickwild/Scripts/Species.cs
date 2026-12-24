using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>What one kind of animal is to another.</summary>
    public enum Relation : byte { None, Kin, Food, Threat, Rival }

    /// <summary>How it gets about in the air.</summary>
    public enum Wings : byte { None, Bat, Flutter, Flock, Hawk, Dragon }

    /// <summary>
    /// Everything that makes a kind of animal what it is: its body, what it eats, when it is awake, how it lives together
    /// and what it is like. The behaviour itself is the same for all of them, so a new kind is mostly a new entry here.
    /// </summary>
    public class Species
    {
        public Creatures.Kind Kind;
        public string Name;
        public string Male, Female;          // models; the young are small females
        public float Tall = 1f;              // height of a grown female in blocks
        public float MaleTall = 1f;
        public CreatureBody Body;
        public Vector3[] Solid = { };        // how far in front of the middle, radius, height
        public Vector2[] Feet;               // front left, front right, back left, back right
        public float HitRadius = 0.6f;
        public bool Light, Hops, Flies, Burrows;
        public Wings Wings;
        public bool Sand;                    // swims under the dunes
        /// <summary>The great ones: this chance for one of them in a territory, instead of a share.</summary>
        public float Rare;
        /// <summary>Raises its sting or horns when Wick comes too near.</summary>
        public bool Warns;

        public float Walk = 1.4f, Run = 6f, Turn = 4f;
        public float Stamina = 8f;           // seconds of running
        public float Health = 5f, Bite;
        public float Reach = 1.2f;           // how close it must be to bite

        public bool Plants, Scavenges, Snuffs;
        public Creatures.Kind[] Hunts = { };
        /// <summary>Kinds it only dares to hunt when they are young, hurt, or when friends help.</summary>
        public Creatures.Kind[] HuntsTogether = { };

        /// <summary>1 awake by day, -1 awake at night, 0 around dawn and dusk and a bit of both.</summary>
        public float DayLife = 1f;
        public int GroupLeast = 1, GroupMost = 1;
        public float Roam = 18f;
        public int Litter = 1;               // how many young at a time
        public float Notice = 14f;           // how far it looks for danger
        public float ShyOfWick = 5f;         // how close Wick may come before it trusts

        // What it is usually like, 0 to 1. Every animal differs a little.
        public float Bold = 0.5f, Curious = 0.5f, Social = 0.5f, Lazy = 0.4f, Fierce;

        public (Region region, float share)[] Lives;
        public Func<FeelSounds, AudioClip> Voice;
        public float ChatEvery = 14f;

        // ---------------------------------------------------------------- the list

        static Species[] all;
        public static Species Of(Creatures.Kind kind) => (all ??= Make())[(int)kind];
        public static Species[] All => all ??= Make();

        /// <summary>What b is to a.</summary>
        public static Relation Between(Species a, Species b)
        {
            if (a == b) return Relation.Kin;
            if (Array.IndexOf(a.Hunts, b.Kind) >= 0 || Array.IndexOf(a.HuntsTogether, b.Kind) >= 0) return Relation.Food;
            if (Array.IndexOf(b.Hunts, a.Kind) >= 0 || Array.IndexOf(b.HuntsTogether, a.Kind) >= 0) return Relation.Threat;
            if (a.Bite > 0f && b.Bite > 0f && (a.Hunts.Length > 0 || a.Scavenges) && (b.Hunts.Length > 0 || b.Scavenges)) return Relation.Rival;
            return Relation.None;
        }

        static Vector2[] FourFeet(float side, float front, float back) => new[] { new Vector2(-side, front), new Vector2(side, front), new Vector2(-side, -back), new Vector2(side, -back) };

        static Species[] Make()
        {
            var list = new[]
            {
                new Species
                {
                    Kind = Creatures.Kind.Hoplet, Name = "Hoplet", Male = "Rabbit", Female = "Rabbit", Tall = 0.72f, MaleTall = 0.76f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 0.36f }, Solid = new[] { new Vector3(0f, 0.3f, 0.6f) }, HitRadius = 0.5f, Light = true, Hops = true,
                    Walk = 2.4f, Run = 5.6f, Turn = 10f, Stamina = 11f, Health = 2f, Plants = true, Burrows = true,
                    GroupLeast = 3, GroupMost = 6, Litter = 3, Roam = 14f, Notice = 13f, ShyOfWick = 3.5f, Bold = 0.3f, Curious = 0.8f, Social = 0.6f, Lazy = 0.3f,
                    Lives = new[] { (Region.Puffwood, 1f), (Region.Emberwood, 0.7f), (Region.Frostfell, 0.6f), (Region.Glowmere, 0.5f), (Region.Sunflats, 0.6f), (Region.Cinderpeaks, 0.6f) },
                    Voice = s => s.Squeak, ChatEvery = 16f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Mossback, Name = "Mossback", Male = "Bull", Female = "Cow", Tall = 1.6f, MaleTall = 1.8f,
                    Body = new CreatureBody { Reach = 1, High = 2, Drop = 1, Radius = 0.85f }, Solid = new[] { new Vector3(-0.35f, 0.5f, 1.55f), new Vector3(0.45f, 0.5f, 1.55f) },
                    Feet = FourFeet(0.26f, 0.45f, 0.62f), HitRadius = 1f,
                    Walk = 1.15f, Run = 4.6f, Turn = 2.6f, Stamina = 7f, Health = 14f, Bite = 2.5f, Reach = 1.9f, Plants = true,
                    GroupLeast = 2, GroupMost = 4, Roam = 16f, Notice = 12f, ShyOfWick = 1.6f, Bold = 0.75f, Curious = 0.3f, Social = 0.7f, Lazy = 0.7f, Fierce = 0.8f,
                    Lives = new[] { (Region.Puffwood, 0.55f), (Region.Emberwood, 0.9f), (Region.Cinderpeaks, 1f) },
                    Voice = s => s.Low, ChatEvery = 20f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Glimbat, Name = "Glimbat", Male = "Bat", Female = "Bat", Tall = 0.5f, MaleTall = 0.54f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 0.5f }, HitRadius = 0.26f, Flies = true, Wings = Wings.Bat, Hunts = new[] { Creatures.Kind.Flutterby },
                    Walk = 2.4f, Run = 5.8f, Turn = 6f, Stamina = 20f, Health = 1f, DayLife = -1f,
                    GroupLeast = 2, GroupMost = 4, Roam = 20f, Notice = 8f, ShyOfWick = 1f, Bold = 0.5f, Curious = 0.8f, Social = 0.5f,
                    Lives = new[] { (Region.Puffwood, 0.6f), (Region.Emberwood, 0.5f), (Region.Glowmere, 1f), (Region.Sunflats, 0.3f), (Region.Cinderpeaks, 0.6f) },
                    Voice = s => s.Flutter, ChatEvery = 9f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Frosthorn, Name = "Frosthorn", Male = "Stag", Female = "Deer", Tall = 1.55f, MaleTall = 2.15f,
                    Body = new CreatureBody { Reach = 1, High = 2, Drop = 1, Radius = 0.7f }, Solid = new[] { new Vector3(0.35f, 0.32f, 1.6f), new Vector3(-0.3f, 0.34f, 1.25f) },
                    Feet = FourFeet(0.17f, 0.36f, 0.5f), HitRadius = 0.9f,
                    Walk = 1.35f, Run = 7f, Turn = 4f, Stamina = 13f, Health = 6f, Bite = 1.2f, Reach = 1.5f, Plants = true,
                    GroupLeast = 3, GroupMost = 6, Litter = 2, Roam = 24f, Notice = 17f, ShyOfWick = 8f, Bold = 0.2f, Curious = 0.4f, Social = 0.85f, Lazy = 0.3f, Fierce = 0.2f,
                    Lives = new[] { (Region.Frostfell, 1f), (Region.Puffwood, 0.4f) },
                    Voice = s => s.Call, ChatEvery = 22f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Dunewool, Name = "Dunewool", Male = "Alpaca", Female = "Alpaca", Tall = 1.75f, MaleTall = 1.9f,
                    Body = new CreatureBody { Reach = 1, High = 2, Drop = 1, Radius = 0.7f }, Solid = new[] { new Vector3(0.2f, 0.36f, 1.7f), new Vector3(-0.35f, 0.38f, 1.2f) },
                    Feet = FourFeet(0.18f, 0.3f, 0.42f), HitRadius = 0.9f,
                    Walk = 1.2f, Run = 5.6f, Turn = 3.4f, Stamina = 10f, Health = 6f, Bite = 0.8f, Reach = 1.5f, Plants = true,
                    GroupLeast = 3, GroupMost = 5, Roam = 26f, Notice = 15f, ShyOfWick = 3.5f, Bold = 0.45f, Curious = 0.65f, Social = 0.8f, Lazy = 0.5f, Fierce = 0.3f,
                    Lives = new[] { (Region.Sunflats, 1f) },
                    Voice = s => s.Bleat, ChatEvery = 18f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Snuffer, Name = "Snuffer", Male = "Cat", Female = "Cat", Tall = 0.85f, MaleTall = 0.9f,
                    Body = new CreatureBody { High = 1, Drop = 3, Radius = 0.38f }, Solid = new[] { new Vector3(0f, 0.3f, 0.7f) }, HitRadius = 0.6f,
                    Feet = null, Walk = 1.5f, Run = 3.6f, Turn = 6f, Stamina = 30f, Health = 2f, Snuffs = true, DayLife = -1f,
                    GroupLeast = 1, GroupMost = 2, Roam = 20f, Notice = 16f, ShyOfWick = 0f, Bold = 0.7f, Curious = 0.6f, Social = 0.1f,
                    Lives = new[] { (Region.Glowmere, 0.8f), (Region.Puffwood, 0.2f), (Region.Emberwood, 0.2f) },
                    Voice = s => s.Hiss, ChatEvery = 12f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Emberfox, Name = "Emberfox", Male = "Fox", Female = "Fox", Tall = 0.8f, MaleTall = 0.86f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 0.42f }, Solid = new[] { new Vector3(0f, 0.32f, 0.7f) },
                    Feet = FourFeet(0.12f, 0.28f, 0.34f), HitRadius = 0.6f,
                    Walk = 1.7f, Run = 6.3f, Turn = 6f, Stamina = 6f, Health = 4f, Bite = 1.4f, Reach = 1.1f, Plants = true, Scavenges = true,
                    Hunts = new[] { Creatures.Kind.Hoplet }, DayLife = 0f,
                    GroupLeast = 1, GroupMost = 2, Roam = 28f, Notice = 15f, ShyOfWick = 6f, Bold = 0.45f, Curious = 0.75f, Social = 0.3f, Lazy = 0.3f, Fierce = 0.3f,
                    Lives = new[] { (Region.Emberwood, 1f), (Region.Puffwood, 0.6f), (Region.Frostfell, 0.5f), (Region.Sunflats, 0.6f), (Region.Cinderpeaks, 0.5f) },
                    Voice = s => s.Yip, ChatEvery = 20f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Duskwolf, Name = "Duskwolf", Male = "Wolf", Female = "Wolf", Tall = 1.12f, MaleTall = 1.25f,
                    Body = new CreatureBody { High = 2, Drop = 2, Radius = 0.45f }, Solid = new[] { new Vector3(0.1f, 0.36f, 1f) },
                    Feet = FourFeet(0.17f, 0.4f, 0.48f), HitRadius = 0.8f,
                    Walk = 1.8f, Run = 7.2f, Turn = 6f, Stamina = 7f, Health = 9f, Bite = 2f, Reach = 1.35f, Scavenges = true,
                    Hunts = new[] { Creatures.Kind.Hoplet, Creatures.Kind.Frosthorn, Creatures.Kind.Dunewool }, HuntsTogether = new[] { Creatures.Kind.Mossback, Creatures.Kind.Dunestrider }, DayLife = -1f,
                    GroupLeast = 2, GroupMost = 4, Roam = 34f, Notice = 20f, ShyOfWick = 7f, Bold = 0.7f, Curious = 0.4f, Social = 0.85f, Lazy = 0.4f, Fierce = 0.9f,
                    Lives = new[] { (Region.Frostfell, 0.45f), (Region.Emberwood, 0.35f), (Region.Puffwood, 0.25f), (Region.Sunflats, 0.3f), (Region.Glowmere, 0.25f) },
                    Voice = s => s.Growl, ChatEvery = 26f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Flutterby, Name = "Flutterby", Male = "Butterfly", Female = "Butterfly", Tall = 0.52f, MaleTall = 0.6f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 0.25f }, HitRadius = 0.3f, Flies = true, Wings = Wings.Flutter,
                    Walk = 1.7f, Run = 3.2f, Turn = 6f, Health = 0.5f, Plants = true,
                    GroupLeast = 3, GroupMost = 6, Litter = 3, Roam = 16f, ShyOfWick = 1.5f, Social = 0.2f,
                    Lives = new[] { (Region.Puffwood, 1.2f), (Region.Emberwood, 0.7f), (Region.Glowmere, 1f), (Region.Frostfell, 0.3f) },
                    Voice = s => s.Flutter, ChatEvery = 60f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Chirrup, Name = "Chirrup", Male = "Parrot", Female = "Parrot", Tall = 1.15f, MaleTall = 1.3f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 0.4f }, HitRadius = 0.45f, Flies = true, Wings = Wings.Flock,
                    Walk = 5.2f, Run = 9f, Turn = 6f, Health = 1f, Plants = true, Hunts = new[] { Creatures.Kind.Flutterby },
                    GroupLeast = 4, GroupMost = 7, Litter = 2, Roam = 32f, ShyOfWick = 6f, Social = 0.9f,
                    Lives = new[] { (Region.Puffwood, 0.9f), (Region.Emberwood, 0.8f), (Region.Glowmere, 0.5f) },
                    Voice = s => s.Chirp, ChatEvery = 7f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Driftgull, Name = "Driftgull", Male = "Gull", Female = "Gull", Tall = 1.5f, MaleTall = 1.65f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 0.45f }, HitRadius = 0.55f, Flies = true, Wings = Wings.Flock,
                    Walk = 5f, Run = 9.5f, Turn = 6f, Health = 1.5f, Plants = true,
                    GroupLeast = 3, GroupMost = 6, Litter = 2, Roam = 36f, ShyOfWick = 7f, Social = 0.8f, Lazy = 0.6f,
                    Lives = new[] { (Region.Frostfell, 1f), (Region.Sunflats, 0.6f), (Region.Puffwood, 0.25f) },
                    Voice = s => s.Mew, ChatEvery = 12f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Skyhawk, Name = "Skyhawk", Male = "Hawk", Female = "Hawk", Tall = 3f, MaleTall = 2.6f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 0.6f }, HitRadius = 0.9f, Flies = true, Wings = Wings.Hawk,
                    Walk = 7f, Run = 17f, Turn = 6f, Health = 6f, Bite = 2f, Reach = 0.9f, Scavenges = true,
                    Hunts = new[] { Creatures.Kind.Hoplet, Creatures.Kind.Chirrup, Creatures.Kind.Driftgull, Creatures.Kind.Stingtail },
                    GroupLeast = 1, GroupMost = 2, Roam = 40f, ShyOfWick = 8f, Social = 0.2f,
                    Lives = new[] { (Region.Puffwood, 0.35f), (Region.Sunflats, 0.7f), (Region.Frostfell, 0.4f), (Region.Emberwood, 0.35f), (Region.Cinderpeaks, 0.5f) },
                    Voice = s => s.Screech, ChatEvery = 22f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Dunestrider, Name = "Dunestrider", Male = "Camel", Female = "Camel", Tall = 2.5f, MaleTall = 2.75f,
                    Body = new CreatureBody { Reach = 1, High = 3, Drop = 1, Radius = 0.9f }, Solid = new[] { new Vector3(0.4f, 0.42f, 1.9f), new Vector3(-0.45f, 0.46f, 2.3f) },
                    Feet = FourFeet(0.19f, 0.48f, 0.5f), HitRadius = 1.3f,
                    Walk = 1.25f, Run = 6.4f, Turn = 2.6f, Stamina = 16f, Health = 13f, Bite = 1.5f, Reach = 2f, Plants = true,
                    GroupLeast = 3, GroupMost = 6, Roam = 34f, Notice = 16f, ShyOfWick = 2.2f, Bold = 0.6f, Curious = 0.5f, Social = 0.8f, Lazy = 0.65f, Fierce = 0.4f,
                    Lives = new[] { (Region.Sunflats, 1.1f) },
                    Voice = s => s.Grumble, ChatEvery = 18f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Stingtail, Name = "Stingtail", Male = "Scorpion", Female = "Scorpion", Tall = 0.72f, MaleTall = 0.85f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 0.5f }, Solid = new[] { new Vector3(0f, 0.42f, 0.5f) }, HitRadius = 0.8f,
                    Walk = 1.3f, Run = 5.4f, Turn = 7f, Stamina = 5f, Health = 5f, Bite = 1.6f, Reach = 1.2f, Scavenges = true, Warns = true,
                    Hunts = new[] { Creatures.Kind.Hoplet }, DayLife = 0f,
                    GroupLeast = 1, GroupMost = 3, Litter = 2, Roam = 18f, Notice = 12f, ShyOfWick = 1.3f, Bold = 0.85f, Curious = 0.2f, Social = 0.1f, Lazy = 0.5f, Fierce = 0.9f,
                    Lives = new[] { (Region.Sunflats, 0.9f), (Region.Cinderpeaks, 0.6f) },
                    Voice = s => s.Click, ChatEvery = 6f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Dunemaw, Name = "Dunemaw", Male = "Worm", Female = "Worm", Tall = 16f, MaleTall = 18f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 1f }, HitRadius = 1.8f, Flies = true, Sand = true,
                    Walk = 3.4f, Run = 7.6f, Health = 45f, Bite = 50f, Rare = 0.55f,
                    Hunts = new[] { Creatures.Kind.Dunestrider, Creatures.Kind.Dunewool, Creatures.Kind.Hoplet, Creatures.Kind.Stingtail, Creatures.Kind.Emberfox, Creatures.Kind.Duskwolf },
                    Roam = 44f, Notice = 30f, DayLife = 0f, Lives = new[] { (Region.Sunflats, 0f) },
                    Voice = s => s.Maw, ChatEvery = 60f,
                },
                new Species
                {
                    Kind = Creatures.Kind.Cindrake, Name = "Cindrake", Male = "Dragon", Female = "Dragon", Tall = 17f, MaleTall = 20f,
                    Body = new CreatureBody { High = 1, Drop = 2, Radius = 1.5f }, HitRadius = 3f, Flies = true, Wings = Wings.Dragon, ShyOfWick = 7.5f,
                    Solid = new[] { new Vector3(-0.3f, 1.7f, 2f), new Vector3(1.9f, 1.5f, 2f), new Vector3(-2.6f, 1f, 1.5f), new Vector3(4.3f, 0.8f, 3f) },
                    Walk = 11f, Run = 21f, Health = 60f, Bite = 50f, Reach = 2.2f, Rare = 0.6f,
                    Hunts = new[] { Creatures.Kind.Mossback, Creatures.Kind.Frosthorn, Creatures.Kind.Dunewool, Creatures.Kind.Dunestrider, Creatures.Kind.Duskwolf },
                    Roam = 60f, Notice = 60f, DayLife = 0f, Lives = new[] { (Region.Cinderpeaks, 0f) },
                    Voice = s => s.Roar, ChatEvery = 26f,
                },
            };
            return list;
        }

        // ---------------------------------------------------------------- colours

        static Color C(float r, float g, float b) => new Color(r, g, b, 1f);
        static readonly Color Ink = new Color(0.13f, 0.09f, 0.22f, 1f), White = new Color(0.97f, 0.97f, 1f, 1f);

        /// <summary>The coat of this kind in a region. Two different ones where nature likes variety.</summary>
        public Dictionary<string, Color> Coat(string model, Region region, int variety, out string[] glowing)
        {
            glowing = new string[0];
            switch (Kind)
            {
                case Creatures.Kind.Hoplet:
                {
                    Color fur = region switch
                    {
                        Region.Cinderpeaks => C(0.62f, 0.44f, 0.50f), Region.Emberwood => C(0.90f, 0.52f, 0.30f), Region.Frostfell => C(0.93f, 0.95f, 1f), Region.Glowmere => C(0.62f, 0.52f, 0.92f), Region.Sunflats => C(0.94f, 0.78f, 0.52f),
                        _ => variety == 0 ? C(0.96f, 0.66f, 0.56f) : C(0.98f, 0.83f, 0.58f),
                    };
                    return new Dictionary<string, Color> { ["Fur 0"] = Ink, ["Fur 1"] = fur * C(0.74f, 0.68f, 0.80f), ["Fur 2"] = fur * C(0.90f, 0.86f, 0.92f), ["Fur 3"] = fur, ["Fur 4"] = Color.Lerp(fur, White, 0.55f) };
                }
                case Creatures.Kind.Mossback:
                {
                    bool ember = region == Region.Emberwood || region == Region.Cinderpeaks, bull = model == "Bull";
                    Color coat = ember ? (bull ? C(0.58f, 0.26f, 0.26f) : C(0.84f, 0.45f, 0.29f)) : bull ? C(0.24f, 0.44f, 0.52f) : C(0.36f, 0.68f, 0.64f);
                    Color pale = ember ? C(1f, 0.85f, 0.64f) : C(0.94f, 0.93f, 0.80f);
                    return new Dictionary<string, Color> { ["Main"] = coat, ["Main_Light"] = bull ? Color.Lerp(coat, pale, 0.45f) : pale, ["Muzzle"] = C(0.88f, 0.60f, 0.62f), ["Hooves"] = C(0.32f, 0.24f, 0.40f), ["Horns"] = C(1f, 0.88f, 0.60f), ["Eye_Black"] = Ink, ["Eye_White"] = White };
                }
                case Creatures.Kind.Frosthorn:
                {
                    bool snow = region == Region.Frostfell;
                    Color coat = snow ? C(0.64f, 0.75f, 0.95f) : C(0.90f, 0.56f, 0.44f), pale = snow ? White : C(1f, 0.90f, 0.78f), dark = snow ? C(0.40f, 0.47f, 0.76f) : C(0.60f, 0.31f, 0.40f);
                    if (snow) glowing = new[] { "Horns" };
                    return new Dictionary<string, Color>
                    {
                        ["Main"] = coat, ["Main_Light"] = pale, ["Main_Dark"] = dark, ["Hooves"] = Ink, ["Muzzle"] = Ink, ["Eye_Lighter"] = C(0.30f, 0.20f, 0.36f), ["Eye_Black"] = Ink, ["Eye_White"] = White,
                        ["Material"] = coat, ["Material.003"] = pale, ["Material.010"] = dark, ["Material.001"] = Ink, ["Material.011"] = Ink, ["Horns"] = snow ? C(0.46f, 0.90f, 1f) : C(1f, 0.86f, 0.62f),
                    };
                }
                case Creatures.Kind.Dunewool:
                {
                    Color wool = variety == 0 ? C(0.99f, 0.90f, 0.76f) : C(0.86f, 0.62f, 0.50f);
                    return new Dictionary<string, Color> { ["Main"] = wool, ["Main_Light"] = Color.Lerp(wool, White, 0.5f), ["Main_Dark"] = C(0.52f, 0.34f, 0.44f), ["Muzzle"] = C(0.52f, 0.34f, 0.44f), ["Hooves"] = C(0.32f, 0.22f, 0.34f), ["Eyes_Black"] = Ink, ["Eyes_White"] = White };
                }
                case Creatures.Kind.Emberfox:
                {
                    Color coat = region switch { Region.Frostfell => C(0.90f, 0.94f, 1f), Region.Sunflats => C(0.96f, 0.76f, 0.48f), Region.Glowmere => C(0.60f, 0.46f, 0.86f), _ => C(0.98f, 0.52f, 0.24f) };
                    Color sock = region == Region.Frostfell ? C(0.48f, 0.56f, 0.82f) : C(0.34f, 0.19f, 0.33f);
                    return new Dictionary<string, Color> { ["Main"] = coat, ["Main_Light"] = C(1f, 0.95f, 0.87f), ["Grey"] = sock, ["Black"] = sock, ["Eyes"] = Ink };
                }
                case Creatures.Kind.Duskwolf:
                {
                    Color coat = region switch { Region.Frostfell => C(0.60f, 0.66f, 0.86f), Region.Sunflats => C(0.62f, 0.46f, 0.46f), Region.Emberwood => C(0.42f, 0.25f, 0.34f), _ => C(0.33f, 0.31f, 0.54f) };
                    glowing = new[] { "Eyes_Black" };
                    return new Dictionary<string, Color> { ["Main"] = coat, ["Main_Light"] = Color.Lerp(coat, White, 0.5f), ["Nose"] = Ink, ["Eyes_Black"] = C(1f, 0.82f, 0.36f) };
                }
                case Creatures.Kind.Glimbat:
                {
                    Color skin = region switch { Region.Emberwood => C(0.62f, 0.28f, 0.34f), Region.Sunflats => C(0.66f, 0.46f, 0.44f), Region.Glowmere => C(0.27f, 0.36f, 0.66f), _ => C(0.42f, 0.32f, 0.70f) };
                    glowing = new[] { "Belly", "Eyes" };
                    return new Dictionary<string, Color> { ["Main"] = skin, ["Black"] = Color.Lerp(skin, Ink, 0.55f), ["Nose"] = C(0.95f, 0.60f, 0.66f), ["Belly"] = region == Region.Glowmere ? C(0.40f, 0.95f, 0.88f) : C(1f, 0.80f, 0.44f), ["Eyes"] = C(0.98f, 0.95f, 0.72f) };
                }
                case Creatures.Kind.Flutterby:
                {
                    Color main = region switch { Region.Glowmere => C(0.36f, 0.92f, 0.86f), Region.Emberwood => variety == 0 ? C(1f, 0.56f, 0.24f) : C(1f, 0.80f, 0.34f), Region.Frostfell => C(0.72f, 0.86f, 1f), _ => variety == 0 ? C(1f, 0.55f, 0.62f) : C(0.66f, 0.56f, 1f) };
                    if (region == Region.Glowmere) glowing = new[] { "Tone 1", "Tone 2" };
                    return new Dictionary<string, Color> { ["Tone 0"] = C(0.26f, 0.17f, 0.36f), ["Tone 1"] = main, ["Tone 2"] = Color.Lerp(main, White, 0.55f) };
                }
                case Creatures.Kind.Chirrup:
                {
                    Color breast = region switch { Region.Glowmere => C(0.50f, 0.42f, 0.86f), Region.Emberwood => C(0.98f, 0.70f, 0.30f), _ => variety == 0 ? C(1f, 0.56f, 0.50f) : C(1f, 0.82f, 0.42f) };
                    Color wing = region switch { Region.Glowmere => C(0.26f, 0.72f, 0.80f), Region.Emberwood => C(0.72f, 0.26f, 0.32f), _ => C(0.20f, 0.56f, 0.62f) };
                    return new Dictionary<string, Color> { ["Tone 0"] = Ink, ["Tone 1"] = wing, ["Tone 2"] = breast, ["Tone 3"] = Color.Lerp(wing, White, 0.45f), ["Tone 4"] = White };
                }
                case Creatures.Kind.Driftgull:
                {
                    Color wing = region == Region.Sunflats ? C(0.82f, 0.58f, 0.50f) : C(0.52f, 0.62f, 0.86f);
                    return new Dictionary<string, Color> { ["Tone 0"] = wing * C(0.62f, 0.58f, 0.70f), ["Tone 1"] = wing, ["Tone 2"] = C(1f, 0.66f, 0.28f), ["Tone 3"] = Color.Lerp(wing, White, 0.6f), ["Tone 4"] = White };
                }
                case Creatures.Kind.Skyhawk:
                {
                    Color back = region switch { Region.Sunflats => C(0.74f, 0.44f, 0.32f), Region.Frostfell => C(0.80f, 0.86f, 0.98f), Region.Cinderpeaks => C(0.34f, 0.24f, 0.36f), _ => C(0.50f, 0.32f, 0.44f) };
                    return new Dictionary<string, Color> { ["Back"] = back, ["Tips"] = back * C(0.58f, 0.52f, 0.66f), ["Head"] = Color.Lerp(back, White, 0.7f), ["Beak"] = C(1f, 0.72f, 0.30f) };
                }
                case Creatures.Kind.Dunestrider:
                {
                    Color coat = variety == 0 ? C(0.93f, 0.70f, 0.46f) : C(0.80f, 0.52f, 0.44f);
                    return new Dictionary<string, Color> { ["Tone 0"] = Ink, ["Tone 1"] = C(0.46f, 0.28f, 0.40f), ["Tone 2"] = C(0.62f, 0.36f, 0.38f), ["Tone 3"] = coat };
                }
                case Creatures.Kind.Stingtail:
                {
                    bool ember = region == Region.Cinderpeaks;
                    Color shell = ember ? C(0.30f, 0.20f, 0.32f) : variety == 0 ? C(0.72f, 0.32f, 0.30f) : C(0.50f, 0.30f, 0.50f);
                    glowing = new[] { "Tone 0" }; // the sting and the tips of the claws
                    return new Dictionary<string, Color> { ["Tone 0"] = ember ? C(1f, 0.55f, 0.20f) : C(0.60f, 0.98f, 0.66f), ["Tone 1"] = Color.Lerp(shell, White, 0.22f), ["Tone 2"] = shell, ["Tone 3"] = C(0.95f, 0.66f, 0.42f) };
                }
                case Creatures.Kind.Dunemaw:
                    glowing = new[] { "Eyes" };
                    return new Dictionary<string, Color> { ["Eyes"] = C(1f, 0.72f, 0.24f), ["Tail"] = C(0.62f, 0.34f, 0.42f), ["Skin"] = C(0.90f, 0.62f, 0.50f), ["Mouth"] = C(0.36f, 0.08f, 0.20f) };
                case Creatures.Kind.Cindrake:
                {
                    glowing = new[] { "Tone 4" };
                    bool red = variety == 0;
                    return new Dictionary<string, Color> { ["Tone 0"] = Ink, ["Tone 1"] = C(0.60f, 0.16f, 0.24f), ["Tone 2"] = red ? C(0.56f, 0.17f, 0.24f) : C(0.25f, 0.20f, 0.36f), ["Tone 3"] = red ? C(0.98f, 0.56f, 0.30f) : C(0.86f, 0.34f, 0.40f), ["Tone 4"] = C(1f, 0.86f, 0.46f) };
                }
                default:
                    glowing = new[] { "Pink" };
                    return new Dictionary<string, Color> { ["Grey"] = C(0.17f, 0.13f, 0.29f), ["White"] = C(0.27f, 0.21f, 0.43f), ["Pink"] = C(0.52f, 1f, 0.92f) };
            }
        }
    }
}
