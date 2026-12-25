using System;
using System.Collections.Generic;

namespace Wickwild
{
    /// <summary>Names, and what people say. {town}, {name} and {other} are filled in.</summary>
    public static class TownTalk
    {
        static readonly string[] First =
        {
            "Mira", "Tobin", "Elsa", "Corin", "Hale", "Junia", "Bram", "Wren", "Osric", "Tilda", "Perrin", "Yara", "Edda", "Rowan", "Finn", "Greta", "Alder", "Nessa", "Hugo", "Isolde",
            "Jory", "Linnet", "Marek", "Odette", "Quill", "Sable", "Thorn", "Una", "Viggo", "Willa", "Anselm", "Briar", "Cedric", "Dalia", "Emmet", "Fern", "Garrick", "Hester", "Ivo", "Kestrel",
        };
        static readonly string[] Family =
        {
            "Ashdown", "Birch", "Copperpot", "Dunn", "Embers", "Fairweather", "Goodbarrel", "Hollis", "Ironwood", "Kettle", "Lark", "Millstone", "Nettle", "Oakes", "Pike", "Reed", "Stone", "Thatcher", "Underhill", "Vale", "Whitlock", "Yarrow",
        };
        static readonly string[] Bandits = { "One-Eye", "Scar", "the Rat", "Quickhand", "the Crow", "Blackboot", "Half-Ear", "the Fox", "Grim", "Splinter" };

        public static string FirstName(Random luck) => First[luck.Next(First.Length)];
        public static string FamilyName(Random luck) => Family[luck.Next(Family.Length)];
        public static string BanditName(Random luck) => First[luck.Next(First.Length)] + " " + Bandits[luck.Next(Bandits.Length)];

        static readonly string[] Morning = { "Good morning!", "Up early, traveller?", "Morning! The bread is still warm.", "A fine morning in {town}." };
        static readonly string[] Day = { "Good day to you.", "Welcome to {town}!", "Hello there.", "That lantern of yours is beautiful.", "You are not from here, are you?", "Mind the carts.", "Safe roads, traveller.", "Lovely cape." };
        static readonly string[] Evening = { "Good evening.", "The lanterns are lit already.", "Long day, was it not?", "Come and rest your feet." };
        static readonly string[] Night = { "You should be in bed.", "Stay near the light.", "Quiet, people are sleeping." };
        static readonly string[] Child = { "Catch me!", "Is that a real lantern?", "I am the fastest in {town}!", "Can you fly with that cape?", "Hihi!", "My name is {name}!" };
        static readonly string[] Guard = { "Keep the peace.", "All quiet at the gate.", "Move along.", "Bandits on the road again. Be careful.", "I have my eye on you." };
        static readonly string[] King = { "Speak, traveller. I am listening.", "{town} stands because its people do.", "The crown is heavier than it looks.", "Bring me news of the roads." };
        static readonly string[] Merchant = { "Fresh today! Come and look!", "Best price in {town}!", "Everything must go!", "Looking is free.", "For you? Almost a gift." };
        static readonly string[] Smith = { "Careful, that is hot.", "Good iron, honest work.", "Every blade in {town} comes from here." };
        static readonly string[] Bandit = { "What are you staring at?", "Wrong camp, lantern bearer.", "Nice cape. Shame if somebody took it.", "Keep walking.", "The chief does not like guests." };
        static readonly string[] Traveller = { "Sit down, the fire is for everybody.", "Long way to the next town.", "Have you seen the city walls at night?", "We leave at first light." };
        static readonly string[] Farmer = { "The ground is good this year.", "Rain would be nice.", "Mossbacks ate my beans again.", "Early to bed, early to rise." };

        static readonly string[] Scared = { "Help!", "Run!", "Guards! Guards!", "Not me, please!", "Get away!" };
        static readonly string[] Beast = { "A beast! Inside, quickly!", "It is coming here!", "Ring the bell!", "Run home!" };
        static readonly string[] Ouch = { "Ouch! Are you mad?", "Why would you do that?", "Stop it!", "That hurt!" };
        static readonly string[] Warned = { "Put that fire away!", "Not in {town}!", "Lower your blade. Now." };
        static readonly string[] Remembers = { "You again. Leave me alone.", "I have not forgotten what you did.", "Stay away from me." };
        static readonly string[] Pushed = { "Excuse me.", "Oh, sorry!", "After you.", "Careful!" };

        // Two people who meet: the first says one, the other answers.
        static readonly (string, string)[] Chats =
        {
            ("Have you heard about the camp in the woods?", "Bandits, they say."), ("Did you see the dragon last night?", "You drink too much, {other}."), ("My roof is leaking again.", "I know somebody who can help."),
            ("The market was full today.", "And everything is dearer than last week."), ("You look tired.", "The child did not sleep."), ("Come for supper tonight?", "Gladly!"),
            ("They want to build a bridge over the sky.", "I will believe it when I see it."), ("I found glowcaps by the road.", "Do not eat the blue ones."), ("How is the old mill?", "It turns, it turns."),
            ("The king rides out tomorrow.", "Then the streets must be clean."), ("I miss the summer.", "It is warm by the fire."), ("Did you feed the hoplets?", "Twice! They always look hungry."),
            ("What a sunset yesterday.", "Like the whole sky was on fire."), ("You owe me a drink.", "Do I? I forgot."), ("Somebody walks around with a burning blade.", "Lock your door tonight."),
        };
        static readonly (string, string)[] BanditChats =
        {
            ("The cart comes at dawn.", "Then we sleep now."), ("Who ate my bread?", "Not me."), ("The chief wants more.", "The chief always wants more."), ("I heard guards last night.", "You heard an owl."), ("One day I will have a house.", "One day we will take one."),
        };

        static string Pick(string[] from, Random luck) => from[luck.Next(from.Length)];
        static string Fill(string words, Person who, Person other = null) => words.Replace("{town}", who.Life.Name).Replace("{name}", who.Name).Replace("{other}", other != null ? other.Name : "");

        public static string Greeting(Person who, float hour, Random luck)
        {
            if (who.Angry) return Fill(Pick(Remembers, luck), who);
            string[] own = who.Job switch
            {
                Job.Child => Child, Job.Guard => Guard, Job.King => King, Job.Queen => King, Job.Merchant => Merchant, Job.Smith => Smith,
                Job.Bandit => Bandit, Job.Chief => Bandit, Job.Traveller => Traveller, Job.Farmer => Farmer, _ => null,
            };
            string[] usual = hour < 5f || hour > 22f ? Night : hour < 10f ? Morning : hour < 17.5f ? Day : Evening;
            return Fill(Pick(own != null && (luck.NextDouble() < 0.6 || who.Job == Job.Bandit || who.Job == Job.Chief || who.Job == Job.Child) ? own : usual, luck), who);
        }

        public static string Of(string kind, Person who, Random luck) => Fill(Pick(kind switch { "scared" => Scared, "beast" => Beast, "ouch" => Ouch, "warn" => Warned, _ => Pushed }, luck), who);

        public static (string, string) Chat(Person a, Person b, Random luck)
        {
            var from = a.Job == Job.Bandit || a.Job == Job.Chief ? BanditChats : Chats;
            var (one, two) = from[luck.Next(from.Length)];
            return (Fill(one, a, b), Fill(two, b, a));
        }

        public static string JobName(Job job) => job switch { Job.Child => "child", Job.King => "king", Job.Queen => "queen", Job.Chief => "chief of the bandits", Job.Woodcutter => "woodcutter", _ => job.ToString().ToLowerInvariant() };
    }
}
