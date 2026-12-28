using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// How a person works. A chore is a chain of steps: go where the thing is, use the right tool on it until something has
    /// really changed, carry the result to where it is needed. Every blow is timed to the moment the tool arrives.
    /// </summary>
    public partial class Person
    {
        /// <summary>One way to use a tool. Measured from the animation: when it hits, and where from the feet.</summary>
        class Swing
        {
            public string Clip, Tool;
            public float Frames, From, Rate = 1f;
            public float[] Hits;
            public Vector2 Reach;   // to the right and forward, in the size of the model
            public int Blows;       // 0: until the thing gives way
            public float When(int blow, float rate) => (Hits[blow % Hits.Length] + Frames * (blow / Hits.Length) - From) / (30f * rate);
        }
        static readonly Swing
            Felling = new Swing { Clip = "Fell", Tool = "Axe", Frames = 36, From = 10, Hits = new[] { 29.5f }, Reach = new Vector2(0.26f, 1.30f) },
            Splitting = new Swing { Clip = "Chopping", Tool = "Axe", Frames = 40, Hits = new[] { 12.5f }, Reach = new Vector2(0.20f, 1.18f) },
            Picking = new Swing { Clip = "Pickaxing", Tool = "Pickaxe", Frames = 112, Rate = 1.15f, Hits = new[] { 7.5f, 63.5f }, Reach = new Vector2(0.08f, 1.52f), Blows = 4 },
            Forging = new Swing { Clip = "Hammering", Tool = "Hammer", Frames = 80, Rate = 1.2f, Hits = new[] { 7.5f, 46.5f }, Reach = new Vector2(0.30f, 0.88f), Blows = 6 },
            Nailing = new Swing { Clip = "Hammering", Tool = "Hammer", Frames = 80, Rate = 1.3f, Hits = new[] { 7.5f, 46.5f }, Reach = new Vector2(0.30f, 0.88f), Blows = 4 },
            Digging = new Swing { Clip = "Digging", Tool = "Shovel", Frames = 42, Hits = new[] { 10f }, Reach = new Vector2(0.07f, 0.67f), Blows = 4 },
            Sawing = new Swing { Clip = "Sawing", Tool = "Saw", Frames = 20, Rate = 0.8f, Hits = new[] { 10f }, Reach = new Vector2(0.42f, 0.90f), Blows = 9 },
            Cutting = new Swing { Clip = "Working_B", Tool = "Knife2", Frames = 76, Hits = new[] { 24f, 48f }, Reach = new Vector2(0f, 0.97f), Blows = 5 };

        Chore chore;
        public Plot LastPlot { get; private set; }
        public Good Load { get; private set; }
        int loadOf;
        bool atDepot;
        bool onChore;               // this walk or act belongs to the chore
        Swing swing;
        string hands = "", handsNext = "";
        Swing swingNext;
        bool forChore;
        int blow, blows;
        float blowFrom, blowRate;
        public string Hands => hands;
        public bool AtWork => onChore;
        public Chore Chore => chore;
        /// <summary>For tests: where the tool should meet its target, and how far it is from there.</summary>
        public Vector3 Contact { get; private set; }

        /// <summary>What they are doing, in a few words.</summary>
        public string Busying
        {
            get
            {
                if (chore == null || !onChore) return Now == State.Act && Doing == What.Eat ? "eating" : "";
                if (Load != Good.None) return chore.Do == Task.Water ? "bringing water" : $"carrying {TownWork.Word(Load)}";
                if (chore.Left != null) return "going on with the work";
                if (chore.Gear) return "getting a tool";
                return chore.Do switch
                {
                    Task.Help => "helping", Task.Stock => "making wares", Task.Cart => Freight > 0 ? $"bringing {Freight} goods to the warehouse" : "going for goods", Task.Gather => "picking herbs", Task.Rule => "looking after the town", Task.Patrol => "on patrol", Task.Defend => "defending the town", Task.Arrest => "after a lawbreaker", Task.Steal => "up to no good", Task.Brawl => "fighting", Task.Loot => "robbing the store", Task.Rescue => "helping the wounded", Task.Return => "bringing the tool back",
                    Task.Fell => chore.On.Down ? "cutting up a tree" : "felling a tree", Task.Haul => "clearing up", Task.Saw => "sawing planks", Task.Mine => "breaking stone", Task.Plant => "planting",
                    Task.Water => "fetching water", Task.Harvest => "bringing in the harvest", Task.Cook => "cooking", Task.Build => "building a house", Task.Forge => "making tools", Task.Hunt => "hunting", _ => "getting a meal",
                };
            }
        }

        // ---------------------------------------------------------------- beginning, ending

        /// <summary>Goes on with what was begun, or asks the town what is needed most.</summary>
        bool StartWork()
        {
            if (Life.Work == null) return false;
            for (int i = 0; i < 3 && chore != null && !Holds(); i++) EndChore(); // what waited behind it comes back
            chore ??= Life.Work.Choose(this, luck);
            if (chore == null) return false;
            if (chore.On != null) chore.Slot = chore.On.Take(this);
            if (Do()) return true;
            EndChore();
            return false;
        }

        /// <summary>Is there still something to do?</summary>
        bool Holds() => chore.Left != null ? Life.Work.Drops.Contains(chore.Left) : chore.Do switch
        {
            Task.Help => chore.Call != null && !chore.Call.Over, Task.Stock => true, Task.Cart => Freight > 0 || Life.Work.Waiting >= 1f, Task.Gather => Load != Good.None || chore.On.Grown >= 0.8f,
            Task.Defend or Task.Return or Task.Fetch or Task.Patrol or Task.Arrest or Task.Steal or Task.Brawl or Task.Rescue => false, Task.Loot => true,
            Task.Haul => Load != Good.None || Life.Work.Drops.Contains(chore.On), Task.Fell => chore.On.Down || chore.On.Grown >= 1f, Task.Hunt => Load != Good.None || chore.Prey != null && chore.Prey.Meat >= 0f,
            Task.Build => chore.On.Step < TownWork.Parts, Task.Harvest => Load != Good.None || chore.On.Grown >= 1f, _ => true,
        };

        void EndChore()
        {
            if (chore == null) return;
            chore.On?.Leave(this);
            if (chore.Left != null) { chore.Left.Leave(this); chore.Left.Held = 0f; }
            if (chore.Call != null)
            {
                if (chore.Call.Who == this) chore.Call.Over = true;
                else if (chore.Call.Helper == this) { chore.Call.Helper = null; chore.Call.There = false; }
            }
            if (chore.On != null && chore.On.Is != Plot.Sort.Drop) LastPlot = chore.On;
            chore = paused;
            paused = null;
        }

        /// <summary>Something more urgent came up: what is carried is put on the ground, where it can be found again.</summary>
        void SetDown()
        {
            if (Load == Good.None) return;
            Good g = Load;
            Load = Good.None;
            if (chore == null) return;
            if (chore.Do == Task.Water) { chore.Phase = 0; return; } // the bucket is filled again
            if (loadOf <= 0 || Life.Work == null) return;
            // It stays theirs for a while. After that anybody may take it.
            Plot left = Life.Work.Drop(g, loadOf, Place + Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward * 0.5f, Yaw);
            left.By[0] = this;
            left.Held = Time.time + 150f;
            chore.Left = left;
        }

        // ---------------------------------------------------------------- moving

        void Set(Vector3 at, float yaw, string clip, float seconds, string tool)
        {
            forChore = true;
            handsNext = tool;
            next = What.Work;
            if (walk <= Pace && (at - Place).sqrMagnitude > 45f * 45f) walk = Mathf.Max(walk, Pace * 1.45f); // a long way is walked briskly
            Go(at, yaw, clip, 1f, seconds);
        }

        /// <summary>Stands so that the tool arrives exactly at the contact.</summary>
        void SetSwing(Swing s, Vector3 contact, float yaw)
        {
            swingNext = s;
            Contact = contact;
            Vector3 stand = contact - Quaternion.Euler(0f, yaw, 0f) * new Vector3(s.Reach.x, 0f, s.Reach.y) * (PeopleForge.Scale * Size);
            stand.y = Life.Town.Level;
            Set(stand, yaw, s.Clip, 600f, s.Tool);
        }

        /// <summary>Round something solid: the free side that is nearest, and not where somebody else stands.</summary>
        bool SetRound(Swing s, Plot p, float radius)
        {
            float best = float.MaxValue, yaw = 0f;
            float away = radius + s.Reach.y * PeopleForge.Scale * Size;
            for (int i = 0; i < 12; i++)
            {
                float y = i * 30f;
                Vector3 stand = p.At - Quaternion.Euler(0f, y, 0f) * Vector3.forward * away;
                if (!Life.Ways.Open(stand)) continue;
                float far = Vector3.Distance(stand, Place);
                foreach (Person o in p.By) if (o != null && o != this && Vector3.Distance(o.onChore ? o.goal : o.Place, stand) < 1.3f) far += 100f;
                if (far < best) { best = far; yaw = y; }
            }
            if (best > 1000f) return false;
            SetSwing(s, p.At - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * radius, yaw);
            return true;
        }

        bool ToPile(Good g, float seconds = 1.15f)
        {
            // Whoever works outside leaves the goods there for the cart.
            // Those who work outside also find their tools there.
            bool outside = Load != Good.None ? Load != Good.Tools && Life.Work.Far(Place) : g == Good.Tools && (chore != null && (chore.On != null ? Life.Work.Far(chore.On.At) : chore.Do == Task.Hunt) || chore != null && chore.Do == Task.Return && Life.Work.Far(Place)) || g == Good.Wood && chore != null && chore.Do == Task.Saw && Life.Work.Far(chore.On.At);
            Vector3 at = Life.Work.PileAt(g, Index, out float yaw, outside);
            atDepot = outside;
            Set(at, yaw, "PickUp", seconds, "");
            return true;
        }

        void Take(Good g, int amount) { Load = g; loadOf = amount; }

        // ---------------------------------------------------------------- the steps of each chore

        /// <summary>False when there is nothing left to do.</summary>
        bool Steps()
        {
            TownWork work = Life.Work;
            Plot on = chore.On;
            switch (chore.Do)
            {
                case Task.Fell:
                    if (!on.Down) return SetRound(Felling, on, 0.24f);
                    // Beside the trunk, on the nearer side.
                    Vector3 trunk = work.TrunkOf(on);
                    float a = on.FallYaw + 90f, b = on.FallYaw - 90f;
                    Vector3 side = Quaternion.Euler(0f, on.FallYaw, 0f) * Vector3.right;
                    SetSwing(Splitting, trunk, Vector3.Dot(Place - trunk, side) > 0f ? b : a);
                    return true;
                case Task.Haul:
                    if (chore.Phase > 0) return ToPile(Load, 0.95f);
                    Vector3 to = Place - on.At;
                    to.y = 0f;
                    to = to.sqrMagnitude < 0.01f ? Vector3.forward : to.normalized;
                    Set(on.At + to * 0.5f, Mathf.Atan2(-to.x, -to.z) * Mathf.Rad2Deg, "PickUp", 1.0f, "");
                    return true;
                case Task.Saw:
                    switch (chore.Phase)
                    {
                        case 0: return work.TrunksFor(on) >= 1f && ToPile(Good.Wood);
                        case 1: Set(on.P(-1.7f, -0.75f), 90f * on.Turn, "PickUp", 0.9f, ""); return true;
                        case 2: SetSwing(Sawing, on.P(-1.7f, 0f), 90f * on.Turn); return true;
                        case 3: return ToPile(Good.Planks, 0.95f);
                        default: return false;
                    }
                case Task.Mine: return chore.Phase == 0 && SetRound(Picking, on, 0.62f * Mathf.Lerp(0.5f, 1f, on.Grown));
                case Task.Plant:
                    if (on.Step >= 3) return false;
                    SetSwing(Digging, on.P((on.Step - 1) * 1.9f, ((Index & 1) == 0 ? 1f : -1f) * 0.9f), 90f * on.Turn + 90f);
                    return true;
                case Task.Water:
                    if (chore.Phase == 0) { Set(work.WaterAt(Place, out float yaw), yaw, "PickUp", 1.2f, ""); return true; }
                    if (chore.Phase > 1) return false;
                    int edge = Vector3.Distance(on.P(0f, 3.5f), Place) < Vector3.Distance(on.P(0f, -3.5f), Place) ? 1 : -1;
                    Set(on.P(0.95f, edge * 3.05f), 90f * on.Turn + (edge > 0 ? 180f : 0f), "Pour", 1.6f, "");
                    return true;
                case Task.Harvest:
                    if (chore.Phase == 3) return ToPile(Good.Crops, 0.95f);
                    if (chore.Phase > 3) return false;
                    Set(on.P((chore.Phase - 1) * 1.9f - 0.42f, (chore.Phase - 1) * 0.9f), 90f * on.Turn + 90f, "PickUp", 2.5f, "");
                    return true;
                case Task.Cook:
                    float place = chore.Slot == 0 ? 0.42f : -0.42f;
                    switch (chore.Phase)
                    {
                        case 0: chore.Needs = work.Have[5] >= 2f && work.Have[5] / work.Want[5] > work.Have[4] / work.Want[4] ? Good.Meat : Good.Crops; return work.Have[(int)chore.Needs] >= (chore.Needs == Good.Meat ? 2f : 4f) && ToPile(chore.Needs);
                        case 1: Set(on.P(place, 2.98f), 90f * on.Turn + 180f, "PickUp", 0.9f, ""); return true;
                        case 2: SetSwing(Cutting, on.P(place, 2.24f), 90f * on.Turn + 180f); return true;
                        default: return false;
                    }
                case Task.Build:
                    Vector3 beam = TownWork.Beams[chore.Slot % 3];
                    bool end = chore.Slot % 3 == 2;
                    float face = 90f * on.Turn + (end ? 180f : -90f);
                    switch (chore.Phase)
                    {
                        case 0: return work.Have[(int)chore.Needs] >= 1f && ToPile(chore.Needs);
                        case 1: Set(on.P(beam.x + (end ? 0f : 0.62f), beam.z + (end ? 0.62f : 0f)), face, "PickUp", 0.9f, ""); return true;
                        case 2:
                            if (Heavy(on) && (chore.Call == null || !chore.Call.There && !chore.Call.Over) && CallHelp(on, face)) return true;
                            SetSwing(Nailing, on.P(beam.x, beam.z), face);
                            return true;
                        default: return false;
                    }
                case Task.Help: return Assist();
                case Task.Patrol: return Walked();
                case Task.Drill: return Drilling();
                case Task.Loot: return Looting();
                case Task.Rule: return Reign();
                case Task.Return: return false;
                case Task.Stock:
                    // Fetch the material, bring it to the shop, and make the ware there.
                    Ware ware = work.WaresOf(on)[chore.Slot];
                    if (chore.Phase == 0) return work.Have[(int)ware.Needs] >= ware.Amount && ToPile(ware.Needs);
                    if (chore.Phase == 1) { Set(on.P(-1.2f, 0f), 90f * on.Turn + 90f, "PickUp", 0.9f, ""); return true; }
                    if (chore.Phase > 2) return false;
                    Set(on.P(-1.2f, 0f), 90f * on.Turn + 90f, on.Trade == Trade.Smith ? "Hammering" : "Working_B", 6f, on.Trade == Trade.Smith ? "Hammer" : on.Trade is Trade.Butcher or Trade.Baker ? "Knife2" : "");
                    return true;
                case Task.Cart: return Carting();
                case Task.Gather:
                    if (chore.Phase == 1) return ToPile(Good.Herbs, 0.95f);
                    if (chore.Phase > 1) return false;
                    Set(on.At + Quaternion.Euler(0f, Index * 47f, 0f) * Vector3.forward * 1.5f, Index * 47f + 180f, "PickUp", 3.6f, "");
                    return true;
                case Task.Forge:
                    switch (chore.Phase)
                    {
                        case 0: return work.Have[1] >= 1f && work.Have[3] >= 1f && ToPile(Good.Stone);
                        case 1: SetSwing(Forging, on.At, 90f * on.Turn - 90f); return true;
                        case 2: return ToPile(Good.Tools, 0.95f);
                        default: return false;
                    }
                case Task.Hunt: return Stalk();
                case Task.Fetch:
                    if (chore.Phase > 0) return false;
                    walk = Mathf.Max(walk, Pace * 1.35f); // hungry people hurry: noon lasts only two minutes
                    Set(work.PileAt(Good.Meals, Index, out float from), from, "Interact", 1.1f, "");
                    return true;
            }
            return false;
        }

        /// <summary>The act is over: what came of it, and the next step.</summary>
        bool Acted()
        {
            TownWork work = Life.Work;
            if (chore == null || work == null) return false;
            Plot on = chore.On;
            bool more = true;
            if (chore.Left != null)
            {
                Plot left = chore.Left;
                chore.Left = null;
                if (work.Drops.Contains(left))
                {
                    work.Lift(left);
                    Take(left.Good, left.Amount);
                    if (Do()) return true;
                    SetDown();
                }
                EndChore();
                return false;
            }
            if (chore.Gear)
            {
                chore.Gear = false;
                SwapTool(ToolFor(chore.Do));
                if (Do()) return true;
                EndChore();
                return false;
            }
            switch (chore.Do)
            {
                case Task.Return: GiveBack(); returns = 0; more = false; break;
                case Task.Help:
                    if (chore.Phase == 0) work.Helped++;
                    chore.Phase = 1;
                    chore.Call.There = true;
                    if (!chore.Call.Over) { Stay("Holding_A"); return true; } // as long as it takes
                    more = false;
                    break;
                case Task.Steal: Stolen(); more = false; break;
                case Task.Loot: if (Looted()) return true; more = false; break;
                case Task.Rescue: if (chore.Suspect.Now == State.Down) { chore.Suspect.Recover("Thank you ... I thought it was the end."); Befriend(chore.Suspect); } more = false; break;
                case Task.Drill: chore.Phase++; more = chore.Phase < 4; break;
                case Task.Patrol: chore.Phase++; if (chore.Phase >= 4) Earn(4); if (Walked()) return true; more = false; break;
                case Task.Rule: if (chore.Phase == 2) { Proclaim(); more = false; } break;
                case Task.Stock:
                    Ware made = work.WaresOf(on)[chore.Slot];
                    if (chore.Phase == 0)
                    {
                        // Small wares are made in larger batches.
                        int batches = Mathf.Clamp(Mathf.Min((made.Most - on.Stock[chore.Slot]) / made.Yields, (int)work.Have[(int)made.Needs] / made.Amount), 1, made.Most > 5 ? 3 : 1);
                        if (!work.Spend(made.Needs, made.Amount * batches) || made.Also != Good.None && !work.Spend(made.Also, made.More)) { more = false; break; }
                        Take(made.Needs, made.Amount * batches);
                        chore.Tries = batches;
                    }
                    else if (chore.Phase == 1) Load = Good.None;
                    else { work.Restock(on, chore.Slot, chore.Tries); more = false; }
                    break;
                case Task.Cart: if (Carted()) return true; more = false; break;
                case Task.Gather:
                    if (chore.Phase == 0) { on.Grown = 0f; Take(Good.Herbs, 4); } else { Deliver(); more = false; }
                    break;
                case Task.Haul:
                    if (chore.Phase == 0)
                    {
                        if (!work.Drops.Contains(on)) { more = false; break; }
                        work.Lift(on);
                        Take(on.Good, on.Amount);
                    }
                    else { Deliver(); more = false; }
                    break;
                case Task.Fell: more = on.Down; break;
                case Task.Saw:
                    if (chore.Phase == 0) { if (!work.TakeTrunk(on)) { more = false; break; } Take(Good.Wood, 1); }
                    else if (chore.Phase == 1) { Load = Good.None; on.Step = 1; }
                    else if (chore.Phase == 2) { on.Step = 0; Take(Good.Planks, 2); Wear(0.10f); }
                    else { Deliver(); more = false; }
                    break;
                case Task.Mine: work.Dig(on, Place); Earn(4); Wear(0.14f); more = false; break;
                case Task.Plant: on.Step++; on.Grown = 0f; more = on.Step < 3; if (!more) { on.Wet = 0f; Earn(3); Wear(0.12f); } break;
                case Task.Water:
                    if (chore.Phase == 0) { Load = Good.Meals; loadOf = 0; } // a bucket, not goods
                    else { Load = Good.None; on.Wet = 8f; Earn(2); more = false; Creatures.Around?.Dust(on.P(0.95f, 0f) + Vector3.up * 0.3f, new Color(0.5f, 0.8f, 1f), 0.7f); }
                    break;
                case Task.Harvest:
                    if (chore.Phase == 2)
                    {
                        on.Step = 0;
                        on.Grown = 0f;
                        Take(Good.Crops, 12);
                        work.Drop(Good.Crops, 12, on.P(0f, 3.6f), 90f * on.Turn); // too much for one pair of arms
                    }
                    else if (chore.Phase == 3) { Deliver(); more = false; }
                    break;
                case Task.Cook:
                    if (chore.Phase == 0) { int n = chore.Needs == Good.Meat ? 2 : 4; if (!work.Spend(chore.Needs, n)) { more = false; break; } Take(chore.Needs, n); }
                    else if (chore.Phase == 1) Load = Good.None;
                    else { work.Spend(Good.Wood, 1f); work.Add(Good.Meals, TownWork.Pot); Earn(7); more = false; }
                    break;
                case Task.Build:
                    if (chore.Phase == 0) { if (!work.Spend(chore.Needs, 1f)) { more = false; break; } Take(chore.Needs, 1); }
                    else if (chore.Phase == 1) Load = Good.None;
                    else if (goalClip != Nailing.Clip) { if (Waiting() || Do()) return true; more = false; }
                    else { if (chore.Call != null) chore.Call.Over = true; Wear(0.08f); Earn(5); work.AddPart(on); if (on.Step >= TownWork.Parts) Life.Say(this, "The house is finished! Who moves in?", 4f); more = false; }
                    break;
                case Task.Forge:
                    if (chore.Phase == 0) { if (!work.Spend(Good.Stone, 1f)) { more = false; break; } work.Spend(Good.Wood, 1f); Take(Good.Stone, 1); }
                    else if (chore.Phase == 1) Take(Good.Tools, 2);
                    else { Deliver(); more = false; }
                    break;
                case Task.Hunt: more = Stalked(); break;
                case Task.Fetch:
                    EndChore();
                    if (!work.Spend(Good.Meals, 1f)) return false;
                    work.Charge(this, null, work.Asks(Good.Meals)); // whoever has nothing eats for free
                    hasMeal = true;
                    if (Use(What.Eat, s => s.Use == What.Tavern, 34f + (float)luck.NextDouble() * 16f)) return true;
                    // No seat is free: then on the ground beside the fire.
                    if (Life.Ways.Somewhere(luck, Place, 5f, out Vector3 spotNow)) { next = What.Eat; Go(spotNow, (float)luck.NextDouble() * 360f, "Sit_Floor_Idle", 1f, 18f); return true; }
                    return false;
            }
            if (more && chore.Do != Task.Fell && chore.Do != Task.Hunt && chore.Do != Task.Plant) chore.Phase++;
            if (more && Do()) return true;
            EndChore();
            return false;
        }
        bool hasMeal, fed;
        void Earn(int coins) => Life.Work?.Pay(this, coins);

        void Deliver()
        {
            if (Load != Good.None && loadOf > 0)
            {
                if (atDepot) { Life.Work.Outside[(int)Load] += loadOf; Life.Work.Made[(int)Load] += loadOf; TownMemory.Changed(); }
                else Life.Work.Add(Load, loadOf);
                // Bringing something in is worth a coin; making it is worth more.
                Earn(chore != null && chore.Do == Task.Haul ? 1 : Load switch { Good.Planks => 4, Good.Tools => 9, Good.Meat => 9, Good.Crops => 6, Good.Herbs => 5, _ => 2 });
            }
            Load = Good.None;
        }

        // ---------------------------------------------------------------- hunting

        // Steps: 0 come closer, 1 aim, 2 shoot, 3 to what was shot, 4 to the store.
        bool Stalk()
        {
            Creature c = chore.Prey;
            if (chore.Phase == 4) return ToPile(Good.Meat, 0.95f);
            if (c == null) return false;
            Vector3 way = c.Centre - Place;
            way.y = 0f;
            float far = way.magnitude, yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            switch (chore.Phase)
            {
                case 0:
                    if (c.Dead || chore.Tries++ > 7 || far > 220f) return false;
                    if (far < 10f) { chore.Phase = 1; return Stalk(); }
                    Vector3 to = Place + way * ((far - 7.5f) / far);
                    if (!Life.Ways.Open(to) && !Life.Ways.Somewhere(luck, to, 3f, out to)) return false;
                    walk = far > 20f ? 2.4f : 1.15f; // the last part slowly, so as not to be heard
                    float keep = walk;
                    Set(to, yaw, "Ranged_2H_Aiming", 0.2f, "2H_Crossbow");
                    walk = keep;
                    return true;
                case 1: Set(Place, yaw, "Ranged_2H_Aiming", 1.2f, "2H_Crossbow"); return true;
                case 2: Set(Place, yaw, "Ranged_2H_Shoot", 1.0f, "2H_Crossbow"); return true;
                case 3:
                    to = c.Ground - way.normalized * 0.6f;
                    if (!Life.Ways.Open(c.Ground)) return false;
                    Set(to, yaw, "PickUp", 1.1f, "2H_Crossbow");
                    return true;
            }
            return false;
        }

        bool Stalked()
        {
            Creature c = chore.Prey;
            if (chore.Phase == 4) { Deliver(); return false; }
            if (c == null) return false;
            float far = Vector3.Distance(c.Centre, Place);
            switch (chore.Phase)
            {
                case 0: chore.Phase = c.Dead ? 3 : far < 12f ? 1 : 0; return true;
                case 1: if (far > 14f) { chore.Phase = 0; return true; } chore.Phase = 2; return true;
                case 2: chore.Phase = c.Dead ? 3 : 0; return true;
                default:
                    if (!c.Dead || c.Meat <= 0f || far > 3f) return false;
                    c.Meat = 0f; // nothing is left lying there
                    Wear(0.12f);
                    Take(Good.Meat, 4);
                    chore.Phase = 4;
                    return true;
            }
        }

        // ---------------------------------------------------------------- blows

        /// <summary>Called when somebody arrives to work.</summary>
        void BeginAct()
        {
            holding = Job == Job.Guard || Hostile;
            if (swing == null)
            {
                if (chore != null && chore.Do is Task.Rule or Task.Help or Task.Patrol or Task.Arrest or Task.Brawl) { Play(goalClip, 1f, false); return; }
                if (chore != null && chore.Do == Task.Stock && chore.Phase == 2) { Play(goalClip, 1f, false); return; }
                if (goalClip == "Waving" || goalClip == "Idle" || goalClip == "Blocking") { Play(goalClip, 1f, false); return; }
                Play(goalClip, 1f, goalClip != "Ranged_2H_Aiming");
                if (chore != null && chore.Do == Task.Hunt && chore.Phase == 2 && chore.Prey != null)
                {
                    Life.Work.Shoot(Place + Vector3.up * 0.95f + Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward * 0.6f, chore.Prey.Centre);
                    chore.Prey.Hurt(Mathf.Max(4f, chore.Prey.Kind.Health * 0.6f), null);
                }
                return;
            }
            // Everybody has their own pace.
            blowRate = swing.Rate * (0.88f + 0.24f * Busy);
            blowFrom = Time.time;
            blow = 0;
            PlayFrom(swing.Clip, blowRate, swing.From);
            blows = OldTool && swing.Tool != "" ? Mathf.CeilToInt(swing.Blows * 1.5f) : swing.Blows;
            if (chore != null && chore.Do == Task.Build && Heavy(chore.On) && (chore.Call == null || !chore.Call.There)) blows *= 2; // alone it takes twice as long
            until = blows > 0 ? blowFrom + swing.When(blows - 1, blowRate) + 0.5f : float.MaxValue;
        }

        void Blows(float far)
        {
            while (onChore && swing != null && Now == State.Act && Time.time >= blowFrom + swing.When(blow, blowRate))
            {
                if (blows > 0 && blow >= blows) return;
                blow++;
                Plot on = chore?.On;
                if (on == null) return;
                on.ShookAt = Time.time;
                bool wood = swing.Tool == "Axe" || swing.Tool == "Saw" || swing == Nailing;
                float high = swing == Felling ? 0.75f : swing == Splitting ? 0.35f : swing == Picking ? 0.45f : swing == Digging ? 0.2f : 0.55f;
                if (far < 40f && swing != Cutting)
                    Creatures.Around?.Dust(Contact + Vector3.up * high, wood ? new Color(0.86f, 0.62f, 0.40f) : swing == Digging ? new Color(0.50f, 0.34f, 0.30f) : swing == Forging ? new Color(1f, 0.72f, 0.30f) : new Color(0.74f, 0.74f, 0.84f), swing == Sawing ? 0.12f : 0.24f);
                if (far < 22f && swing != Cutting && Creatures.Around != null)
                {
                    FeelSounds s = Creatures.Around.Feel.Sounds;
                    Creatures.Around.Feel.PlaySound(swing == Forging ? s.Stone : wood ? s.Wood : swing == Digging ? s.Sand : s.Stone, (swing == Sawing ? 0.12f : 0.35f) * Mathf.Pow(1f - far / 22f, 1.6f));
                }
                if (chore.Do == Task.Fell && Life.Work.Chop(on, this, Yaw)) { swing = null; if (on.Down) { Wear(0.12f); Earn(4); } until = Time.time + (on.Down ? 1.7f : 0.5f); }
            }
        }

        void PlayFrom(string name, float speed, float frame)
        {
            PeopleForge.Clip c = PeopleForge.ClipOf(name);
            clipA = clipB;
            clipB = new Vector4(c.First, c.Count, 30f * speed, Clock - frame / (30f * speed));
            change = new Vector4(Clock, 0.18f, 0f, 0f);
            clip = name;
            rate = speed;
            dirty = true;
        }
    }
}
