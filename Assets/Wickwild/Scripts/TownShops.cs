using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    public enum Trade : byte { General, Smith, Baker, Butcher, Greengrocer, Herbalist, Tailor, Carpenter, Alchemist, Trader }

    /// <summary>What Wick owns that is not a block: a blade, armour, warm clothes, potions.</summary>
    public static class Gear
    {
        public static int Blade, Armour, Cloak, Boots, Potions;
        public static float StrongUntil;
        public static float Power => (1f + 0.3f * Blade) * (Time.time < StrongUntil ? 1.5f : 1f);
        public static float Ward => 1f - 0.18f * Armour;
        public static void Clear() { Blade = Armour = Cloak = Boots = Potions = 0; StrongUntil = 0f; }
    }

    /// <summary>One thing a shop makes and sells: what goes in, what comes out, what it does for Wick.</summary>
    public class Ware
    {
        public string Name, Does = "";
        public Good Needs, Also;
        public int Amount = 1, More = 1, Yields = 1, Price = 5, Icon = -1, Most = 12;
        public Block Block = Block.Air;       // goes into the bag
        public Func<WickVitals, string> Use;  // or does something; words when it cannot be used
        public bool Food;                     // people take it home to eat
    }

    /// <summary>
    /// Shops. Every seller has one trade and makes their own wares from what is in the warehouse. When the mine or the fields
    /// bring nothing, the counter stays empty and what is left becomes dear.
    /// </summary>
    public static class Shops
    {
        static string Better(ref int now, int to, string what) { if (now >= to) return $"You have a better {what}"; now = to; return ""; }
        static string Eat(WickVitals v, float flame, float breath) { if (v.Health > 99f) return "You are not hungry"; v.Feed(flame, breath); return ""; }

        public static readonly Dictionary<Trade, Ware[]> Of = new Dictionary<Trade, Ware[]>
        {
            [Trade.Smith] = new[]
            {
                new Ware { Name = "Iron blade", Does = "hits harder", Needs = Good.Ore, Amount = 3, Also = Good.Wood, Price = 70, Icon = 32, Most = 3, Use = v => Better(ref Gear.Blade, 1, "blade") },
                new Ware { Name = "Steel blade", Does = "hits much harder", Needs = Good.Ore, Amount = 6, Also = Good.Wood, Price = 160, Icon = 33, Most = 2, Use = v => Better(ref Gear.Blade, 2, "blade") },
                new Ware { Name = "Chain shirt", Does = "a part of every blow is lost", Needs = Good.Ore, Amount = 4, Price = 85, Icon = 32, Most = 3, Use = v => Better(ref Gear.Armour, 1, "armour") },
                new Ware { Name = "Plate armour", Does = "a third of every blow is lost", Needs = Good.Ore, Amount = 8, Price = 190, Icon = 33, Most = 2, Use = v => Better(ref Gear.Armour, 2, "armour") },
            },
            [Trade.Baker] = new[]
            {
                new Ware { Name = "Bread", Does = "eat now", Needs = Good.Crops, Amount = 2, Yields = 6, Price = 3, Icon = 41, Food = true, Use = v => Eat(v, 20f, 10f) },
                new Ware { Name = "Honey cake", Does = "eat now, gives breath", Needs = Good.Crops, Amount = 3, Yields = 3, Price = 7, Icon = 41, Food = true, Use = v => Eat(v, 30f, 100f) },
            },
            [Trade.Butcher] = new[]
            {
                new Ware { Name = "Sausage", Does = "eat now", Needs = Good.Meat, Yields = 4, Price = 5, Icon = 41, Food = true, Use = v => Eat(v, 28f, 10f) },
                new Ware { Name = "Roast", Does = "eat now, very filling", Needs = Good.Meat, Amount = 2, Yields = 3, Price = 10, Icon = 41, Food = true, Use = v => Eat(v, 60f, 30f) },
            },
            [Trade.Greengrocer] = new[]
            {
                new Ware { Name = "Glow Button", Does = "food for the bag", Needs = Good.Crops, Yields = 2, Price = 4, Block = Block.GlowButton, Food = true },
                new Ware { Name = "Vegetables", Does = "eat now", Needs = Good.Crops, Yields = 3, Price = 3, Icon = 29, Food = true, Use = v => Eat(v, 16f, 10f) },
            },
            [Trade.Herbalist] = new[]
            {
                new Ware { Name = "Remedy", Does = "heals now, stops poison", Needs = Good.Herbs, Amount = 2, Price = 9, Icon = 26, Use = v => { if (v.Health > 99f && !v.Poisoned) return "You are well"; v.Poison(0f); v.Heal(45f); return ""; } },
                new Ware { Name = "Wildflower", Does = "people love them", Needs = Good.Herbs, Yields = 3, Price = 3, Block = Block.Flower },
                new Ware { Name = "Ember Fern", Does = "food for the bag", Needs = Good.Herbs, Yields = 2, Price = 4, Block = Block.EmberFern },
            },
            [Trade.Tailor] = new[]
            {
                new Ware { Name = "Traveller's cloak", Does = "running costs less breath", Needs = Good.Crops, Amount = 4, Price = 55, Icon = 40, Most = 3, Use = v => Better(ref Gear.Cloak, 1, "cloak") },
                new Ware { Name = "Soft boots", Does = "falls hurt half as much", Needs = Good.Meat, Amount = 2, Price = 48, Icon = 40, Most = 3, Use = v => Better(ref Gear.Boots, 1, "pair of boots") },
            },
            [Trade.Carpenter] = new[]
            {
                new Ware { Name = "Planks", Does = "for building", Needs = Good.Planks, Price = 8, Block = Block.Planks },
                new Ware { Name = "Trunk", Does = "for building", Needs = Good.Wood, Price = 5, Block = Block.Trunk },
            },
            [Trade.Alchemist] = new[]
            {
                new Ware { Name = "Healing potion", Does = "carry it, drink with H", Needs = Good.Herbs, Amount = 3, Price = 20, Icon = 22, Most = 5, Use = v => { if (Gear.Potions >= 9) return "You cannot carry more"; Gear.Potions++; return ""; } },
                new Ware { Name = "Draught of strength", Does = "hits harder for 2 minutes", Needs = Good.Herbs, Amount = 3, Also = Good.Ore, Price = 26, Icon = 33, Most = 4, Use = v => { Gear.StrongUntil = Time.time + 120f; return ""; } },
            },
            [Trade.General] = new[]
            {
                new Ware { Name = "Cobble", Does = "for building", Needs = Good.Stone, Price = 6, Block = Block.Cobble },
                new Ware { Name = "Trunk", Does = "for building", Needs = Good.Wood, Price = 5, Block = Block.Trunk },
                new Ware { Name = "Glow Button", Does = "food for the bag", Needs = Good.Crops, Yields = 2, Price = 4, Block = Block.GlowButton, Food = true },
            },
            // From far away. Only the carts on the roads bring these.
            [Trade.Trader] = new[]
            {
                new Ware { Name = "Sun Stone", Does = "from the desert", Price = 12, Block = Block.SunStone }, new Ware { Name = "Frost Stone", Does = "from the snow", Price = 12, Block = Block.FrostStone },
                new Ware { Name = "Glowcap", Does = "from the glowing woods", Price = 14, Block = Block.GlowCap }, new Ware { Name = "Crystal", Does = "it shines", Price = 30, Block = Block.Crystal, Most = 4 },
            },
        };

        static readonly Trade[] City = { Trade.Smith, Trade.Baker, Trade.Butcher, Trade.Greengrocer, Trade.Tailor, Trade.Herbalist, Trade.Carpenter, Trade.General, Trade.Trader, Trade.Alchemist, Trade.Baker, Trade.Greengrocer };
        static readonly Trade[] Small = { Trade.Smith, Trade.Baker, Trade.Butcher, Trade.Greengrocer, Trade.General, Trade.Herbalist, Trade.Trader, Trade.Tailor };
        public static Trade For(int kind, int index) => kind == 4 ? City[index % City.Length] : kind == 3 ? Small[index % Small.Length] : Trade.General;

        public static string Title(Trade t) => t switch { Trade.Smith => "Blacksmith", Trade.Baker => "Bakery", Trade.General => "General store", Trade.Trader => "Goods from far away", Trade.Alchemist => "Potions", _ => t.ToString() };
        public static string JobOf(Trade t) => t switch { Trade.Smith => "blacksmith", Trade.General => "shopkeeper", _ => t.ToString().ToLowerInvariant() };

        /// <summary>Which goods a shop buys from Wick.</summary>
        public static bool Takes(Trade t, Good g) => t switch
        {
            Trade.Smith => g == Good.Stone || g == Good.Ore, Trade.Carpenter => g == Good.Wood || g == Good.Planks, Trade.Baker or Trade.Greengrocer or Trade.Herbalist or Trade.Alchemist => g == Good.Crops,
            Trade.Butcher or Trade.Tailor => false, _ => g != Good.None,
        };
    }

    public partial class TownWork
    {
        public Ware[] WaresOf(Plot stall) => Shops.Of[stall.Trade];

        /// <summary>What Wick or anybody pays: the worth of the ware, dearer when its material or its stock runs out, cheaper for friends.</summary>
        public int PriceOf(Plot stall, int i, float friend = 0f)
        {
            Ware w = WaresOf(stall)[i];
            float dear = w.Needs == Good.None ? 1f : Dear(w.Needs), left = Mathf.Lerp(1.25f, 0.95f, stall.Stock[i] / (float)Mathf.Max(1, w.Most));
            return Mathf.Max(1, Mathf.RoundToInt(w.Price * dear * left * (1f - 0.12f * friend)));
        }

        /// <summary>The ware that is most needed on the counter and for which there is material. missing: what stands in the way.</summary>
        public int ToMake(Plot stall, out Good missing)
        {
            missing = Good.None;
            int best = -1;
            float least = 0.45f;
            Ware[] wares = WaresOf(stall);
            for (int i = 0; i < wares.Length; i++)
            {
                Ware w = wares[i];
                if (w.Needs == Good.None) continue;
                float part = stall.Stock[i] / (float)w.Most;
                if (part >= least) continue;
                if (Have[(int)w.Needs] < w.Amount) { missing = w.Needs; continue; }
                if (w.Also != Good.None && Have[(int)w.Also] < w.More) { missing = w.Also; continue; }
                least = part;
                best = i;
            }
            return best;
        }

        public void Restock(Plot stall, int i, int batches)
        {
            Ware w = WaresOf(stall)[i];
            stall.Stock[i] = Mathf.Min(15, stall.Stock[i] + w.Yields * batches);
            TownMemory.Changed();
        }

        /// <summary>A cart from far away has come in.</summary>
        public void Imported(int n)
        {
            foreach (Plot s in Stalls)
                if (s.Trade == Trade.Trader) for (; n > 0; n--) { int i = luck.Next(WaresOf(s).Length); if (s.Stock[i] < WaresOf(s)[i].Most) s.Stock[i]++; }
        }

        public bool SellWare(Plot stall, int i, BlockTool tool, WickVitals vitals, out string why)
        {
            Ware w = WaresOf(stall)[i];
            int price = PriceOf(stall, i, stall.Seller != null ? stall.Seller.Opinion : 0f);
            why = stall.Stock[i] < 1 ? "Sold out" : Purse.Coins < price ? "Not enough coins" : w.Block != Block.Air && tool.Room(Array.IndexOf(BlockTool.Items, w.Block)) < 1 ? "Your bag is full" : "";
            if (why != "") return false;
            if (w.Use != null) { why = w.Use(vitals); if (why != "") return false; }
            Purse.Pay(price);
            Share(stall.Seller, price);
            stall.Stock[i]--;
            if (w.Block != Block.Air) tool.Collect(w.Block, 1);
            Sold++;
            return true;
        }

        // ---------------------------------------------------------------- what lies outside the walls

        /// <summary>Goods that wait outside for the cart.</summary>
        public readonly float[] Outside = new float[Goods];
        public Vector3 Depot { get; private set; }
        public bool HasDepot { get; private set; }
        public Vector3? Trough { get; private set; }
        public float Waiting { get { float n = 0f; foreach (float f in Outside) n += f; return n; } }
        public int Carted;

        public bool Far(Vector3 p) => HasDepot && life.Town.Before(new Unity.Mathematics.float2(p.x, p.z)) < 2f && (p - life.Square).sqrMagnitude > (life.Town.Radius - 6f) * (life.Town.Radius - 6f);

        /// <summary>Loads a cart with what there is most of.</summary>
        public Dictionary<Good, int> LoadCart(int room)
        {
            var load = new Dictionary<Good, int>();
            while (room > 0)
            {
                int best = 0;
                for (int g = 1; g < Goods; g++) if (Outside[g] >= 1f && (best == 0 || Outside[g] > Outside[best])) best = g;
                if (best == 0) break;
                int n = Mathf.Min(room, Mathf.Min(8, (int)Outside[best]));
                Outside[best] -= n;
                load[(Good)best] = (load.TryGetValue((Good)best, out int had) ? had : 0) + n;
                room -= n;
            }
            return load;
        }

        public Transform NewCart()
        {
            GameObject o = Show("cart", Depot, 0f);
            Travellers.Carts.Add(o.transform);
            return o.transform;
        }
    }

    public partial class Person
    {
        // ---------------------------------------------------------------- the cart between the farms and the warehouse

        Transform cart;
        Dictionary<Good, int> freight;
        public Dictionary<Good, int> OnCart => freight;
        public int Freight { get { int n = 0; if (freight != null) foreach (int i in freight.Values) n += i; return n; } }

        /// <summary>Out through the gate, fill the cart, and back to the warehouse. As long as something waits outside.</summary>
        bool Haul()
        {
            if (Life.Work == null || !Life.Work.HasDepot || Life.Work.Waiting < 8f && Freight == 0) return false;
            Pause(new Chore { Do = Task.Cart, Phase = Freight > 0 ? 1 : 0, Why = "The farms are outside, the hungry people inside. Somebody has to bring it." });
            if (Do()) return true;
            EndChore();
            return false;
        }

        bool Carting()
        {
            TownWork work = Life.Work;
            if (cart == null) { cart = work.NewCart(); cart.position = Place - Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward * 2f; }
            if (chore.Phase == 0) Set(work.Depot + new Vector3(0f, 0f, 1.9f), 180f, "PickUp", 3f, "");
            else
            {
                Vector3 to = work.PileAt(Good.Crops, 1, out float yaw);
                Set(to, yaw, "PickUp", 3f, "");
            }
            // The next one waits until there is enough for another cart.
            walk = chore.Phase == 0 ? 2.5f : 2.0f;
            return true;
        }

        bool Carted()
        {
            TownWork work = Life.Work;
            if (chore.Phase == 0)
            {
                freight = work.LoadCart(40);
                if (Freight == 0) return false;
                chore.Phase = 1;
                return Carting();
            }
            int n = Freight;
            if (freight != null) foreach (var f in freight) { work.Add(f.Key, f.Value); work.Made[(int)f.Key] -= f.Value; } // it was counted as made when it came to the depot
            freight = null;
            work.Carted += n;
            Earn(2 + n / 6);
            return false;
        }

        /// <summary>The cart is pulled along behind.</summary>
        void Pull(float dt)
        {
            if (cart == null) return;
            bool mine = chore != null && chore.Do == Task.Cart && Now != State.Sleep && Now != State.Down;
            if (!mine) return; // it stands where it was left
            Vector3 d = Place - cart.position;
            d.y = 0f;
            if (d.sqrMagnitude > 64f) { cart.position = Place - Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward * 2f; d = Place - cart.position; }
            if (d.sqrMagnitude < 0.01f) return;
            Vector3 way1 = d.normalized;
            Vector3 at = d.magnitude > 1.95f ? Place - way1 * 1.95f : cart.position;
            at.y = Life.FloorAt(at);
            cart.SetPositionAndRotation(at, Quaternion.Slerp(cart.rotation, Quaternion.LookRotation(way1), 1f - Mathf.Exp(-9f * dt)));
        }
        void LoseCart() { if (cart != null) { Travellers.Carts.Remove(cart); UnityEngine.Object.Destroy(cart.gameObject); cart = null; } }
    }
}
