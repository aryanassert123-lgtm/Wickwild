using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// Tools that belong to the town, work that waits while something else happens, help for others, and the duties of those
    /// who do not make things: guards, sellers, the king and the queen.
    /// </summary>
    public partial class Person
    {
        /// <summary>The tool they have with them, or nothing. It is in the hand, or on the back while the hands are full.</summary>
        public string Tool { get; private set; } = "";
        /// <summary>Only a worn one was left: everything takes longer.</summary>
        public bool OldTool { get; private set; }
        public int LoadOf => loadOf;
        float toolLeft;
        Chore paused;
        public Chore Paused => paused;
        /// <summary>Wounds of a guard. With three they go home and rest.</summary>
        public float Wounds { get; private set; }
        public Plot Stall { get; private set; }
        public float Fond(Person p) => Likes(p);

        static string ToolFor(Task t) => t switch
        {
            Task.Fell => "Axe", Task.Saw => "Saw", Task.Mine => "Pickaxe", Task.Plant => "Shovel", Task.Build => "Hammer", Task.Hunt => "2H_Crossbow", _ => "", // smith and cook have theirs where they work
        };

        // ---------------------------------------------------------------- one step

        /// <summary>Begins the present step. What was put down is picked up first, and nobody starts without the right tool.</summary>
        bool Do()
        {
            if (chore.Left != null)
            {
                if (!Life.Work.Drops.Contains(chore.Left)) return false;
                Vector3 to = Place - chore.Left.At;
                to.y = 0f;
                to = to.sqrMagnitude < 0.01f ? Vector3.forward : to.normalized;
                Set(chore.Left.At + to * 0.5f, Mathf.Atan2(-to.x, -to.z) * Mathf.Rad2Deg, "PickUp", 1.0f, "");
                return true;
            }
            string need = ToolFor(chore.Do);
            if (need != "" && Tool != need && Load == Good.None)
            {
                if (instant) SwapTool(need);
                else { chore.Gear = true; return ToPile(Good.Tools, 1.0f); }
            }
            return Steps();
        }

        void SwapTool(string tool)
        {
            GiveBack();
            OldTool = !Life.Work.TakeTool();
            if (OldTool && !instant) Life.Say(this, "Only this old one is left ...", 3f);
            Tool = tool;
            toolLeft = 1f;
        }

        void GiveBack()
        {
            if (Tool != "" && !OldTool) Life.Work?.GiveTool();
            Tool = "";
            OldTool = false;
        }

        /// <summary>Work wears a tool out. When it breaks, the smith has to make a new one.</summary>
        void Wear(float part)
        {
            if (Tool == "" || OldTool) return;
            toolLeft -= part;
            if (toolLeft > 0f) return;
            Tool = "";
            Life.Say(this, "It broke! The smith has to make a new one.", 3.4f);
        }

        /// <summary>In the evening the tool goes back to the store.</summary>
        bool Return()
        {
            if (Tool == "" || Life.Work == null) return false;
            if (instant || OldTool || ++returns > 2) { GiveBack(); returns = 0; return false; }
            if (chore != null) { if (paused == null) paused = chore; else EndChore(); }
            chore = new Chore { Do = Task.Return, Why = "The tools go back to the store, so that everybody finds them." };
            return ToPile(Good.Tools, 1.0f);
        }
        int returns;
        float nextGrumble;

        /// <summary>Something else comes first. The work is not forgotten.</summary>
        void Pause(Chore first)
        {
            if (chore != null && paused == null && chore.Do is not (Task.Brawl or Task.Rescue or Task.Loot or Task.Arrest or Task.Steal or Task.Fetch or Task.Return or Task.Defend or Task.Help)) paused = chore;
            else if (chore != null) EndChore();
            chore = first;
        }

        // ---------------------------------------------------------------- help

        /// <summary>The roof is too heavy for one. Calls, waits, and only when nobody comes does it alone.</summary>
        bool CallHelp(Plot site, float face)
        {
            if (chore.Call == null)
            {
                chore.Call = new Call { On = site, Who = this, Slot = chore.Slot % 3, Until = Time.time + 40f };
                Life.Work.Calls.Add(chore.Call);
                Life.Say(this, "The roof is heavy! Who can help me?", 4f);
            }
            Set(Place, face, "Waving", 1.5f, "");
            return true;
        }

        /// <summary>Still waiting for the second pair of hands?</summary>
        bool Waiting()
        {
            Call c = chore.Call;
            if (c == null || c.There || c.Over) return false;
            if (Time.time > c.Until && c.Helper == null) { c.Over = true; Life.Say(this, "Then I will do it alone.", 3f); return false; }
            if (Time.time > c.Until + 40f) { c.Over = true; return false; }
            Stay(c.Helper == null ? "Waving" : "Idle");
            return true;
        }

        /// <summary>Goes on standing here, without a new way.</summary>
        void Stay(string clip)
        {
            onChore = true;
            until = Time.time + 0.6f;
            goalClip = clip;
            Play(clip, 1f, false);
        }

        bool Heavy(Plot site) => site.Step >= 10 && site.Step < 14;

        /// <summary>Holds the other end of the beam until the work is done.</summary>
        bool Assist()
        {
            Call c = chore.Call;
            if (c == null || c.Over) return false;
            Vector3 beam = TownWork.Beams[c.Slot];
            bool end = c.Slot == 2;
            Vector3 at = c.On.P(beam.x + (end ? -0.95f : 0.60f), beam.z + (end ? 0.60f : 0.95f));
            float face = 90f * c.On.Turn + (end ? 180f : -90f);
            if (chore.Phase == 0) Life.Say(this, "I am coming!", 2.4f);
            Set(at, face, "Holding_A", 1.0f, "");
            return true;
        }

        // ---------------------------------------------------------------- guards

        /// <summary>Along the wall and past the gates, looking out at every stop.</summary>
        bool Patrol()
        {
            if (chore == null || chore.Do != Task.Patrol)
            {
                Pause(new Chore { Do = Task.Patrol, Slot = Life.RoundNear(Place), Tries = luck.Next(2) == 0 ? 1 : -1, Why = "I walk along the wall. Nobody gets in unseen." });
                // By day two of them look after those who work outside.
                if (Life.Town.Side > 0 && Life.Hour > 6f && Life.Hour < 18f && Life.Outriders < 2) { chore.Slot = 100 + luck.Next(4); chore.Why = "Farmers and miners work outside. Somebody has to look after them."; }
                paused = null;
            }
            return Walked();
        }

        bool Walked()
        {
            if (chore.Phase >= 4) return false;
            Vector3 at;
            float outward;
            if (chore.Slot >= 100 ? !Life.RoundOut(chore.Slot + chore.Phase, luck, out at, out outward) : !Life.Round(chore.Slot + chore.Phase * chore.Tries, luck, out at, out outward)) return false;
            Set(at, outward, "2H_Melee_Idle", 3.5f, "");
            return true;
        }

        /// <summary>Goes at the beast that is in the town.</summary>
        void Defend(Creature beast)
        {
            SetDown();
            Free();
            if (partner != null) { partner.partner = null; partner = null; }
            Pause(new Chore { Do = Task.Defend, Prey = beast, Why = "Something is in the town!" });
            if (!EnterFight()) { EndChore(); Rest(1f); }
        }

        // ---------------------------------------------------------------- sellers

        /// <summary>Sells while there is something on the counter, and brings more when there is not.</summary>
        bool KeepShop(float seconds)
        {
            if (Life.Work == null) return false;
            if (Stall == null || Stall.Seller != this) foreach (Plot s in Life.Work.Stalls) if (s.Seller == null) { Stall = s; s.Seller = this; break; }
            if (Stall == null) return StartWork(); // no stall is free: other work
            int make = Life.Work.ToMake(Stall, out Good missing);
            if (make >= 0)
            {
                Pause(new Chore { Do = Task.Stock, On = Stall, Slot = make, Why = $"I make {Life.Work.WaresOf(Stall)[make].Name.ToLowerInvariant()} for my shop." });
                if (Do()) return true;
                EndChore();
            }
            else if (missing != Good.None && Time.time > nextGrumble) { nextGrumble = Time.time + 60f; Life.Say(this, $"No {TownWork.Word(missing)} in the warehouse! How shall I work?", 3.4f); }
            if (Stall.Shelf <= 0) { Life.Say(this, "Sold out! I have nothing to make more from.", 3f); return StartWork(); }
            Free();
            next = What.Work;
            Go(Stall.P(-1.2f, 0f), 90f * Stall.Turn + 90f, "Idle", 1f, seconds);
            return true;
        }

        // ---------------------------------------------------------------- king and queen

        /// <summary>Looks at the store and at the work of the people, and then says what the town needs most.</summary>
        bool Rule()
        {
            if (Life.Work == null || !Life.Work.HasStore) return false;
            Pause(new Chore { Do = Task.Rule, Why = "A crown is worth nothing if the store is empty." });
            if (Do()) return true;
            EndChore();
            return false;
        }

        bool Reign()
        {
            TownWork work = Life.Work;
            walk = 1.7f; // there is a lot to see
            switch (chore.Phase)
            {
                case 0:
                    Vector3 at = work.PileAt(Job == Job.Queen ? Good.Meals : Good.Planks, Index, out float yaw);
                    Set(at, yaw, "Idle", 4.5f, "");
                    return true;
                case 1:
                    Plot see = work.Plots.Find(p => Job == Job.Queen ? p.Is == Plot.Sort.Bed : p.Is == Plot.Sort.Site && p.Step < TownWork.Parts) ?? work.Plots.Find(p => p.Is == Plot.Sort.Bed);
                    if (see == null || !Life.Ways.Somewhere(luck, see.At, 7f, out at)) { chore.Phase = 2; return Reign(); }
                    Set(at, Mathf.Atan2(see.At.x - at.x, see.At.z - at.z) * Mathf.Rad2Deg, "Idle", 4.5f, "");
                    return true;
                case 2:
                    if (!Life.Ways.Somewhere(luck, Life.Square, 7f, out at)) return false;
                    Set(at, Mathf.Atan2(Place.x - at.x, Place.z - at.z) * Mathf.Rad2Deg, "Waving", 3.5f, "");
                    return true;
                default: return false;
            }
        }

        void Proclaim()
        {
            Good g = Life.Work.Scarce(Job == Job.Queen);
            if (g == Good.None) { Life.Say(this, "The store is full. Well done, all of you!", 4f); return; }
            Life.Work.Order(g);
            Life.Say(this, $"People of {Life.Name}! We need more {TownWork.Word(g)}!", 4.5f);
        }
    }
}
