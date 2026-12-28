using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>What Wick has in the purse. It is saved with the world.</summary>
    public static class Purse
    {
        public const int Start = 25;
        public static int Coins { get; private set; } = Start;
        public static float ChangedAt { get; private set; } = -9f;
        public static int Last { get; private set; }
        public static void Set(int coins) { Coins = Mathf.Max(0, coins); Last = 0; }
        public static void Add(int coins) { Coins += coins; Last = coins; ChangedAt = Time.unscaledTime; TownMemory.Changed(); }
        public static bool Pay(int coins) { if (Coins < coins) return false; Add(-coins); return true; }
    }

    /// <summary>
    /// The money of a town. It is never made and never lost: the town pays for work, people pay for food, sellers keep a
    /// share, and the rich pay a tax. What is scarce costs more.
    /// </summary>
    public partial class TownWork
    {
        static readonly int[] Worth = { 0, 3, 6, 4, 4, 7, 3, 14, 6, 5 };
        public int Treasury { get; private set; }
        /// <summary>For tests: coins paid for work and for food.</summary>
        public int Wages, Spent;
        int[] keptCoins;

        /// <summary>1 when there is just enough. In every land something else is dear.</summary>
        public float Dear(Good g)
        {
            float land = life.Town.Region switch
            {
                Region.Frostfell => g == Good.Crops ? 1.3f : g == Good.Stone ? 0.85f : 1f, Region.Sunflats => g == Good.Wood || g == Good.Planks ? 1.35f : g == Good.Stone ? 0.8f : 1f,
                Region.Emberwood => g == Good.Wood ? 0.8f : g == Good.Stone ? 1.2f : 1f, Region.Glowmere => g == Good.Meat ? 1.3f : g == Good.Crops ? 0.85f : 1f, _ => 1f,
            };
            return Mathf.Clamp(1.7f - 0.9f * Have[(int)g] / Mathf.Max(1f, Want[(int)g]), 0.65f, 1.7f) * land;
        }
        /// <summary>What a buyer pays for one, and what the town pays for one.</summary>
        public int Asks(Good g, float friend = 0f) => Mathf.Max(1, Mathf.CeilToInt(Worth[(int)g] * Dear(g) * (1.12f - 0.12f * friend)));
        public int Offers(Good g, float friend = 0f) => Mathf.Max(1, Mathf.FloorToInt(Worth[(int)g] * Dear(g) * (0.62f + 0.1f * friend)));

        public void OpenPurses()
        {
            keptCoins = TownMemory.CoinsOf(life.Town.Seed);
            Treasury = keptCoins != null && keptCoins.Length > 0 ? keptCoins[0] : 160 * life.Town.Kind * life.Town.Kind;
        }
        public int CoinsOf(Person p) => keptCoins != null && p.Index + 1 < keptCoins.Length ? keptCoins[p.Index + 1] : p.Job switch
        {
            Job.Child => 0, Job.King or Job.Queen => 80, Job.Merchant => 22, _ => 6 + (int)((life.Town.Seed + (uint)p.Index * 2654435761u >> 7) % 14u),
        };
        public int[] PackCoins()
        {
            int most = 0;
            foreach (Person p in life.All) if (!p.Raider) most = Mathf.Max(most, p.Index);
            if (keptCoins != null) most = Mathf.Max(most, keptCoins.Length - 2);
            var kept = new int[most + 2];
            for (int i = 1; i < kept.Length; i++) kept[i] = keptCoins != null && i < keptCoins.Length ? keptCoins[i] : 0;
            kept[0] = Treasury;
            foreach (Person p in life.All) if (!p.Raider) kept[p.Index + 1] = p.Coins;
            return kept;
        }

        /// <summary>The town pays for work, as long as it has something to pay with.</summary>
        public void Pay(Person who, int coins)
        {
            coins = Mathf.Min(coins, Treasury);
            if (coins <= 0) return;
            Treasury -= coins;
            Note(who.Job == Job.Guard ? Entry.Guards : Entry.Work, -coins);
            who.Coins += coins;
            Wages += coins;
            if (who.Coins <= 60) return;
            int tax = (who.Coins - 60) / 3;
            who.Coins -= tax;
            Treasury += tax;
            Note(Entry.Tax, tax);
        }

        /// <summary>Somebody buys. The seller keeps a quarter, the rest goes to the town that filled the store.</summary>
        public bool Charge(Person who, Person seller, int coins)
        {
            if (who.Coins < coins) return false;
            who.Coins -= coins;
            Share(seller, coins);
            Spent += coins;
            return true;
        }
        /// <summary>Coins taken out of the chest of the town, as far as there are any.</summary>
        public int Robbed(int coins, Entry why = Entry.Lost) { coins = Mathf.Min(coins, Treasury); Treasury -= coins; Note(why, -coins); return coins; }
        public void Receive(int coins, Entry why = Entry.Fines) { Treasury += coins; Note(why, coins); }
        void Share(Person seller, int coins)
        {
            int part = seller != null ? Mathf.Max(1, coins / 4) : 0;
            if (seller != null) seller.Coins += part;
            Treasury += coins - part;
            Note(Entry.Sales, coins - part);
        }

        // ---------------------------------------------------------------- Wick at the counter

        /// <summary>What Wick can buy, and as which block it goes into the bag. Air: it is eaten at once.</summary>
        public static readonly (Good good, Block block, string name)[] Shelf = { (Good.Wood, Block.Trunk, "Trunk"), (Good.Planks, Block.Planks, "Planks"), (Good.Stone, Block.Cobble, "Cobble"), (Good.Crops, Block.GlowButton, "Glow Button"), (Good.Meals, Block.Air, "Warm meal (eat now)") };

        /// <summary>What a block is worth here: which good it becomes, or None when nobody wants it.</summary>
        public static Good GoodOf(Block b) => b == Block.Planks ? Good.Planks : b.IsWood() ? Good.Wood : b == Block.Cobble || b.IsRock() ? Good.Stone : WickVitals.Food(b) >= 12f ? Good.Crops : Good.None;

        public bool SellTo(BlockTool tool, WickVitals vitals, int shelf, Person seller, out string why)
        {
            var (good, block, _) = Shelf[shelf];
            int price = Asks(good, seller.Opinion);
            why = Have[(int)good] < 1f ? "Sold out" : Purse.Coins < price ? "Not enough coins" : block != Block.Air && tool.Room(Array.IndexOf(BlockTool.Items, block)) < 1 ? "Your bag is full" : block == Block.Air && vitals.Health >= 99.5f ? "You are not hungry" : "";
            if (why != "") return false;
            Purse.Pay(price);
            Share(seller, price);
            Spend(good, 1f);
            if (block == Block.Air) vitals.Feed(40f, 40f); else tool.Collect(block, 1);
            return true;
        }

        public bool BuyFrom(BlockTool tool, int item, Person seller, out string why)
        {
            Good good = GoodOf(BlockTool.Items[item]);
            int price = Offers(good, seller.Opinion);
            why = good == Good.None ? "Nobody needs that" : tool.Count(item) < 1 ? "You have none left" : Treasury < price ? "The town has no coins left" : Have[(int)good] >= Want[(int)good] * 1.6f ? "The store is full of it" : "";
            if (why != "") return false;
            if (!tool.Give(item)) return false;
            Treasury -= price;
            Note(Entry.Goods, -price);
            Purse.Add(price);
            Add(good, 1f);
            return true;
        }
    }
}
