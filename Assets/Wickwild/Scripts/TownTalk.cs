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
        static readonly string[] Thanks = { "For me? Thank you!", "How kind of you!", "That makes my day.", "Oh, I love these!", "Nobody ever gives me anything. Thank you." };
        static readonly string[] Bribe = { "Hm. You may stay a little longer.", "Smart. Very smart.", "I did not see you here." };
        static readonly string[] Back = { "You are always so good to me. Take this!", "I kept something for you, friend.", "Here, from my house to yours." };
        static readonly string[] Friend = { "There you are! I hoped to see you.", "My favourite lantern bearer!", "Always good to see you.", "Come by the house some time, friend." };
        static readonly string[] Alone = { "I live by myself. It is quiet, but I like it.", "The {family} house is big for one person.", "No family here. Maybe one day." };
        static readonly string[] Pairs = { "{partner} and I share the house. Best thing I ever did.", "Have you met {partner}? We belong together.", "{partner} cooks, I complain. It works." };
        static readonly string[] Parents = { "{child} keeps us awake at night.", "If you see {child}, send that one home for supper.", "{child} wants a lantern like yours now." };
        static readonly string[] Kids = { "{parent} says I must be home before dark.", "{parent} can lift a whole cart!", "I am a {family}, we are the best." };
        static readonly string[] Happy = { "Life is good, do you not think so?", "I could sing today!", "Look at that sky!" };
        static readonly string[] Sad = { "Do not mind me. It is a heavy day.", "I would rather be alone.", "Something bad happened, and I keep thinking of it." };
        static readonly string[] Tired = { "I could fall asleep standing.", "Is it evening yet?", "My feet hurt." };
        static readonly string[] Hungry = { "I have not eaten yet. My belly growls.", "Do you smell bread too?", "Lunch. I need lunch." };
        static readonly string[] Bored = { "Nothing ever happens here.", "The same every day.", "Tell me something new!" };
        static readonly string[] Lonely = { "It is nice that somebody talks to me.", "I miss company.", "Everybody is so busy." };
        static readonly string[] Content = { "I cannot complain.", "A day like others. That is fine.", "Work, bread, bed. What more do I need?" };
        static readonly string[] MarketDay = { "Market day! Everybody is on the square.", "Tonight we dance on the square. Will you come?", "I saved my coins for today." };
        static readonly string[] Around = { "The road leads over the great bridge. Do not look down.", "The signposts by the gate show the way.", "In the evening we sit at the long tables.", "They say {town} was only three tents once." };
        static readonly string[] InStreets = { "The elder teaches the children in the morning.", "Past the walls it gets dark quickly.", "Three long tables, and still never a free seat at noon." };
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

        static readonly (string, string)[] Love =
        {
            ("Do you remember our first dance?", "You stepped on my foot."), ("You look lovely today, {other}.", "Only today?"), ("Let us walk a little further.", "As far as you like."),
            ("I am glad I have you.", "And I you."), ("Shall we eat at the tables tonight?", "If you pay!"), ("What are you thinking of?", "Of you. And supper."),
        };
        public static (string, string) Lovers(Person a, Person b, Random luck)
        {
            var (one, two) = Love[luck.Next(Love.Length)];
            return (Fill(one, a, b), Fill(two, b, a));
        }

        public static string AboutFamily(Person who, Random luck)
        {
            Person child = who.Family.Find(p => p.Job == Job.Child), parent = who.Family.Find(p => p.Job != Job.Child);
            string[] from = who.Job == Job.Child ? (parent != null ? Kids : Child) : who.Partner == null ? Alone : child != null && luck.Next(2) == 0 ? Parents : Pairs;
            string text = Pick(from, luck).Replace("{family}", who.FamilyName).Replace("{partner}", who.Partner != null ? who.Partner.Called : "").Replace("{child}", child != null ? child.Called : "").Replace("{parent}", parent != null ? parent.Called : "");
            return Fill(text, who);
        }

        public static string AboutFeeling(Person who, Random luck) => Fill(Pick(who.Feels switch
        {
            Feeling.Happy => Happy, Feeling.Thankful => Thanks, Feeling.Sad => Sad, Feeling.Tired => Tired, Feeling.Hungry => Hungry, Feeling.Bored => Bored, Feeling.Lonely => Lonely, Feeling.Angry => Remembers, _ => Content,
        }, luck), who);

        /// <summary>What they do now and why, or what the town lacks.</summary>
        public static string AboutWork(Person who, Random luck)
        {
            if (who.Chore != null) return who.Chore.Why;
            TownWork work = who.Life.Work;
            if (work == null) return AboutTown(who, luck);
            foreach (Good g in new[] { Good.Meals, Good.Crops, Good.Wood, Good.Planks, Good.Stone, Good.Tools }) if (work.Low(g)) return luck.Next(2) == 0 ? $"We are short of {TownWork.Word(g)}. Everybody has to help." : $"{work.Asks(g)} coins for {TownWork.Word(g)}! It was never this dear.";
            return Fill("The store of {town} is well filled. That is how it should be.", who);
        }

        public static string AboutTown(Person who, Random luck) => Fill(Pick(who.Life.MarketDay ? MarketDay : who.Life.Town.Kind > 2 && luck.Next(3) == 0 ? InStreets : Around, luck), who);

        static string Pick(string[] from, Random luck) => from[luck.Next(from.Length)];
        static string Fill(string words, Person who, Person other = null) => words.Replace("{town}", who.Life.Name).Replace("{name}", who.Name).Replace("{other}", other != null ? other.Name : "");

        public static string Greeting(Person who, float hour, Random luck)
        {
            if (who.Angry || who.Opinion < -0.35f) return Fill(Pick(Remembers, luck), who);
            if (who.Opinion > 0.45f && luck.NextDouble() < 0.7) return Fill(Pick(Friend, luck), who);
            string[] own = who.Job switch
            {
                Job.Child => Child, Job.Guard => Guard, Job.King => King, Job.Queen => King, Job.Merchant => Merchant, Job.Smith => Smith,
                Job.Bandit => Bandit, Job.Chief => Bandit, Job.Traveller => Traveller, Job.Farmer => Farmer, _ => null,
            };
            string[] usual = hour < 5f || hour > 22f ? Night : hour < 10f ? Morning : hour < 17.5f ? Day : Evening;
            return Fill(Pick(own != null && (luck.NextDouble() < 0.6 || who.Job == Job.Bandit || who.Job == Job.Chief || who.Job == Job.Child) ? own : usual, luck), who);
        }

        public static string Of(string kind, Person who, Random luck) => Fill(Pick(kind switch { "scared" => Scared, "beast" => Beast, "ouch" => Ouch, "warn" => Warned, "thanks" => Thanks, "bribe" => Bribe, "back" => Back, _ => Pushed }, luck), who);

        public static (string, string) Chat(Person a, Person b, Random luck)
        {
            var from = a.Job == Job.Bandit || a.Job == Job.Chief ? BanditChats : Chats;
            var (one, two) = from[luck.Next(from.Length)];
            return (Fill(one, a, b), Fill(two, b, a));
        }

        public static string FeelingName(Feeling f) => f == Feeling.Content ? "" : f.ToString().ToLowerInvariant();
        /// <summary>Sellers are called after their trade.</summary>
        public static string Title(Person p) => p.Stall != null && p.Stall.Seller == p ? Shops.JobOf(p.Stall.Trade) : JobName(p.Job);
        public static string JobName(Job job) => job switch { Job.Child => "child", Job.King => "king", Job.Queen => "queen", Job.Chief => "chief of the bandits", Job.Woodcutter => "woodcutter", _ => job.ToString().ToLowerInvariant() };
    }
}
