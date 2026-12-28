using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>The books of the city hall, and the small window at a house that is for sale or belongs to Wick.</summary>
    public class CityPanel : MonoBehaviour
    {
        public static bool Open { get; private set; }
        /// <summary>The key that closed the window does not also open the menu.</summary>
        public static bool Busy => Open || Time.frameCount - closedAt < 2;
        static int closedAt = -9;
        static CityPanel only;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Open = false; closedAt = -9; only = null; }

        const float Wide = 900f, Tall = 560f, Small = 540f, Low = 330f;
        const int Rows = 7, Doors = 3;
        static readonly string[] Pages = { "The city", "Money", "Warehouse", "Guards", "Houses" };

        WickController wick;
        OrbitCamera orbit;
        CanvasGroup all;
        PanelGraphic hall, door;
        Text title, left, right, note, doorTitle, doorWords;
        readonly Text[] tabs = new Text[Pages.Length], rows = new Text[Rows], choices = new Text[Doors];
        readonly Rect[] tabAreas = new Rect[Pages.Length], rowAreas = new Rect[Rows], doorAreas = new Rect[Doors];
        readonly int[] homes = new int[Rows];
        TownLife life;
        Person clerk;
        int page, home = -1, first, listed; // home: the small window is open for this house
        float shown, noteUntil, nextText;

        public static CityPanel Make(Transform parent, BlockTool tool)
        {
            only = new GameObject("City Panel").AddComponent<CityPanel>();
            only.transform.SetParent(parent, false);
            only.wick = tool.GetComponent<WickController>();
            only.Build();
            return only;
        }

        void Build()
        {
            Open = false;
            Canvas canvas = UiKit.Canvas("City Canvas", transform, 5);
            all = canvas.gameObject.AddComponent<CanvasGroup>();
            all.alpha = 0f;
            var middle = new Vector2(0.5f, 0.5f);
            hall = UiKit.Child<PanelGraphic>("Hall", canvas.transform, middle, Vector2.zero, new Vector2(Wide, Tall));
            Transform t = hall.transform;
            title = UiKit.Label("Title", t, true, 32, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(Wide * 0.5f + 6f, -42f), new Vector2(Wide - 60f, 40f));
            for (int i = 0; i < Pages.Length; i++)
            {
                float y = Tall * 0.5f - 90f - i * 62f;
                tabAreas[i] = new Rect(-Wide * 0.5f + 28f, y - 52f, 180f, 52f);
                tabs[i] = UiKit.Label("Tab " + i, t, true, 21, TextAnchor.MiddleCenter, middle, new Vector2(tabAreas[i].center.x, tabAreas[i].center.y), new Vector2(176f, 48f));
                tabs[i].text = Pages[i];
            }
            left = UiKit.Label("Left", t, false, 20, TextAnchor.UpperLeft, middle, new Vector2(20f, -26f), new Vector2(430f, 420f));
            right = UiKit.Label("Right", t, false, 20, TextAnchor.UpperRight, middle, new Vector2(205f, -26f), new Vector2(420f, 420f));
            left.lineSpacing = right.lineSpacing = 1.18f;
            for (int i = 0; i < Rows; i++)
            {
                float y = Tall * 0.5f - 90f - i * 54f;
                rowAreas[i] = new Rect(-200f, y - 46f, 620f, 46f);
                rows[i] = UiKit.Label("Row " + i, t, false, 19, TextAnchor.MiddleLeft, middle, new Vector2(rowAreas[i].center.x, rowAreas[i].center.y), new Vector2(590f, 44f));
            }
            note = UiKit.Label("Note", t, false, 18, TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(Wide, 30f));

            door = UiKit.Child<PanelGraphic>("Door", canvas.transform, middle, new Vector2(0f, -40f), new Vector2(Small, Low));
            t = door.transform;
            doorTitle = UiKit.Label("Title", t, true, 30, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(Small, 40f));
            doorWords = UiKit.Label("Words", t, false, 18, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -86f), new Vector2(Small - 40f, 52f));
            for (int i = 0; i < Doors; i++)
            {
                float y = Low * 0.5f - 126f - i * 58f;
                doorAreas[i] = new Rect(-Small * 0.5f + 30f, y - 48f, Small - 60f, 48f);
                choices[i] = UiKit.Label("Choice " + i, t, false, 21, TextAnchor.MiddleCenter, middle, new Vector2(0f, y - 24f), new Vector2(Small - 80f, 46f));
            }
        }

        // ---------------------------------------------------------------- opening

        /// <summary>The steward and the clerks open the books, as long as they are awake.</summary>
        public static bool Speaks(Person p) => p.Job is Job.Steward or Job.Clerk && p.Life.Council != null && p.Life.HasHall && !p.Angry && p.Opinion > -0.35f && p.Now is Person.State.Act or Person.State.Idle or Person.State.Walk;

        public static bool Visit(Person p)
        {
            if (only == null || !(p.Job is Job.Steward or Job.Clerk) || !Speaks(p)) return false;
            if (p.Life.Law != null && p.Life.Law.Wanted) { p.Life.Say(p, "First you make peace with the guards!", 3f); return true; }
            only.life = p.Life;
            only.clerk = p;
            only.home = -1;
            only.page = 0;
            only.Show(true);
            p.Halt("The books are open to everybody. What do you want to know?", 4f);
            return true;
        }

        public static bool AtHouse(TownLife town, int home)
        {
            if (only == null || town?.Council == null) return false;
            only.life = town;
            only.clerk = null;
            only.home = home;
            only.Show(true);
            return true;
        }
        public static void Close() { if (only != null) only.Show(false); }

        void Show(bool open)
        {
            nextText = 0f;
            noteUntil = 0f;
            first = 0;
            if (Open == open) return;
            Open = open;
            if (!open) closedAt = Time.frameCount;
            if (orbit == null) orbit = Camera.main.GetComponent<OrbitCamera>();
            orbit.SetCursor(!open);
        }
        void OnDisable() => Open = false;

        void Note(string words) { note.text = words; noteUntil = Time.unscaledTime + 2.4f; nextText = 0f; }

        // ---------------------------------------------------------------- what a click does

        public void Tab(int i) { page = i; first = 0; nextText = 0f; }

        public void Row(int i)
        {
            if (page != 4 || homes[i] < 0) return;
            if (life.Council.Mine.ContainsKey(homes[i])) Note("Go to the house: there you sleep, let it, or sell it.");
            else Note(life.Council.Buy(homes[i], out string why) ? "The house is yours! Your sign stands at its door." : why);
        }

        public void Choose(int i)
        {
            TownCouncil c = life.Council;
            nextText = 0f;
            if (!c.Mine.TryGetValue(home, out bool let))
            {
                if (i == 0) { if (c.Buy(home, out string why)) LawPanel.Tell("The house is yours!", 3f); else LawPanel.Tell(why, 2.5f); }
                else if (i == 1) Show(false);
                return;
            }
            if (i == 0)
            {
                if (let) { if (!c.Unlet(home)) LawPanel.Tell("There is no other house for the family", 3f); return; }
                Show(false);
                life.SleepHere(home);
            }
            else if (i == 1) { if (let) return; LawPanel.Tell(c.Let(home) ? "A family moves in and pays rent" : "Nobody can pay the rent now", 3f); }
            else { if (let) { LawPanel.Tell("First the family has to move out", 3f); return; } c.Sell(home); Show(false); }
        }

        // ---------------------------------------------------------------- every frame

        void Update()
        {
            if (Open)
            {
                Keyboard k = Keyboard.current;
                Vector3 at = clerk != null ? clerk.Place : life.SignAt(home);
                bool away = clerk != null && (clerk.Gone || clerk.Now is Person.State.Flee or Person.State.Down or Person.State.Sleep) || (at - wick.transform.position).sqrMagnitude > 6f * 6f || !TownLife.Active.Contains(life);
                if (GameMenu.Open || LawPanel.Open || wick.Vitals.Dead || Journey.Travelling || away || k != null && (k.escapeKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame)) Show(false);
                else clerk?.Listen();
            }
            shown = Mathf.MoveTowards(shown, Open ? 1f : 0f, Time.unscaledDeltaTime * 8f);
            all.alpha = shown;
            if (!Open) return;
            bool big = home < 0;
            if (hall.gameObject.activeSelf != big) hall.gameObject.SetActive(big);
            if (door.gameObject.activeSelf == big) door.gameObject.SetActive(!big);
            if (Time.unscaledTime >= nextText) { nextText = Time.unscaledTime + 0.5f; if (big) Write(); else WriteDoor(); }
            Mouse mouse = Mouse.current;
            bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
            PanelGraphic back = big ? hall : door;
            Vector2 point = new Vector2(9999f, 9999f);
            if (mouse != null) RectTransformUtility.ScreenPointToLocalPointInRectangle(back.rectTransform, mouse.position.ReadValue(), null, out point);
            if (!big)
            {
                for (int i = 0; i < Doors; i++) back.Set(i, choices[i].text != "" ? doorAreas[i] : default, false, choices[i].text != "" && doorAreas[i].Contains(point));
                if (click) for (int i = 0; i < Doors; i++) if (choices[i].text != "" && doorAreas[i].Contains(point)) { Choose(i); return; }
                return;
            }
            float wheel = mouse != null ? mouse.scroll.ReadValue().y : 0f;
            if (wheel != 0f && page == 4) { first = Mathf.Clamp(first + (wheel < 0f ? 1 : -1), 0, Mathf.Max(0, listed - Rows)); nextText = 0f; }
            for (int i = 0; i < tabs.Length; i++) back.Set(i, tabAreas[i], i == page, tabAreas[i].Contains(point));
            for (int i = 0; i < Rows; i++) back.Set(tabs.Length + i, page == 4 && homes[i] >= 0 ? rowAreas[i] : default, false, page == 4 && homes[i] >= 0 && rowAreas[i].Contains(point));
            if (!click) return;
            for (int i = 0; i < tabs.Length; i++) if (tabAreas[i].Contains(point)) { Tab(i); return; }
            for (int i = 0; i < Rows; i++) if (rowAreas[i].Contains(point)) { Row(i); return; }
        }

        void WriteDoor()
        {
            TownCouncil c = life.Council;
            bool mine = c.Mine.TryGetValue(home, out bool let);
            doorTitle.text = mine ? "Your house" : "House for sale";
            doorWords.text = mine ? let ? $"Rent: {c.RentOf(home)} coins a day\nHouse tax: {c.TaxOf(home)} coins a day" : $"House tax: {c.TaxOf(home)} coins a day"
                : $"{c.Price(home)} coins  (you have {Purse.Coins})\nHouse tax: {c.TaxOf(home)} coins a day";
            choices[0].text = !mine ? $"Buy it for {c.Price(home)} coins" : let ? "Ask the family to move out" : "Sleep until the morning";
            choices[1].text = !mine ? "Leave" : let ? "" : $"Let it to a family ({c.RentOf(home)} coins a day)";
            choices[2].text = !mine || let ? "" : $"Sell it for {c.Price(home) * 7 / 10} coins";
            choices[0].color = mine || Purse.Coins >= c.Price(home) ? UiKit.Cream : new Color(0.66f, 0.60f, 0.74f);
        }

        void Write()
        {
            title.text = $"City hall of {life.Name}";
            var a = new List<string>();
            var b = new List<string>();
            void Line(string name, object value) { a.Add(name); b.Add(value?.ToString() ?? ""); }
            TownWork work = life.Work;
            TownCouncil c = life.Council;
            List<Person> people = life.All.FindAll(p => !p.Raider && !p.Gone);
            int Of(params Job[] jobs) => people.FindAll(p => Array.IndexOf(jobs, p.Job) >= 0).Count;
            string Who(Job job) => people.Find(p => p.Job == job)?.Name ?? "nobody";
            string more = "Esc: close";
            switch (page)
            {
                case 0:
                    if (life.Town.Kind == 4) Line("Rulers", $"{Who(Job.King)}, {Who(Job.Queen)}");
                    Line("Steward", Who(Job.Steward));
                    Line("People", people.Count);
                    Line("Children  ·  elders", $"{Of(Job.Child)}  ·  {people.FindAll(p => p.Age >= 60).Count}");
                    Line("Farmers  ·  cooks  ·  hunters", $"{Of(Job.Farmer)}  ·  {Of(Job.Cook)}  ·  {Of(Job.Hunter)}");
                    Line("Woodcutters  ·  miners  ·  builders", $"{Of(Job.Woodcutter)}  ·  {Of(Job.Miner)}  ·  {Of(Job.Builder)}");
                    Line("Sellers  ·  smiths  ·  carters", $"{Of(Job.Merchant)}  ·  {Of(Job.Smith)}  ·  {Of(Job.Carter)}");
                    Line("No trade", Of(Job.Citizen));
                    Line("Houses  ·  empty  ·  being built", $"{life.Homes.Count}  ·  {c.ForSale().Count}  ·  {work.Plots.FindAll(p => p.Is == Plot.Sort.Site && p.Step < TownWork.Parts).Count}");
                    Line("Graves", life.Book.Graves.Count);
                    break;
                case 1:
                    Line("In the chest", $"{work.Treasury} coins");
                    Line($"House tax: {TownCouncil.Levels[c.Level]}", $"{c.Unpaid} houses could not pay");
                    Line("", "today   (yesterday)");
                    for (int i = 0; i < TownCouncil.Lines; i++) Line(TownCouncil.Names[i], $"{c.Today[i]:+0;-0;0}   ({c.Before[i]:+0;-0;0})");
                    break;
                case 2:
                    Line("", "there   (wanted)");
                    for (int g = 1; g < TownWork.Goods; g++) Line(char.ToUpper(TownWork.Word((Good)g)[0]) + TownWork.Word((Good)g).Substring(1), $"{work.Have[g]:F0}   ({work.Want[g]:F0})" + (work.Low((Good)g) ? "   low!" : ""));
                    if (work.HasDepot) Line("Waiting outside for the carts", $"{work.Waiting:F0}");
                    break;
                case 3:
                    List<Person> guards = people.FindAll(p => p.Job == Job.Guard);
                    Line("Guards", guards.Count);
                    Line("By day  ·  by night", $"{guards.FindAll(p => !p.NightShift).Count}  ·  {guards.FindAll(p => p.NightShift).Count}");
                    Line("At gates and doors now", guards.FindAll(p => p.Post != null && p.Now == Person.State.Act && p.Doing == What.Watch).Count);
                    Line("Along the wall now", guards.FindAll(p => p.Chore != null && p.Chore.Do == Task.Patrol && p.Chore.Slot < 100).Count);
                    Line("Outside at the fields now", life.Outriders);
                    Line("Training  ·  asleep", $"{guards.FindAll(p => p.Chore != null && p.Chore.Do == Task.Drill).Count}  ·  {guards.FindAll(p => p.Now == Person.State.Sleep).Count}");
                    Line("Hurt", guards.FindAll(p => p.Health < p.MostHealth * 0.6f).Count);
                    Line("Looked at in the gates today", c.Inspected);
                    Line("Pay for all guards, each day", $"{guards.Count * 3} coins");
                    Line("Hired by the council", c.Hired);
                    break;
                default:
                    var list = new List<int>(c.Mine.Keys);
                    foreach (int h in c.ForSale()) list.Add(h);
                    listed = list.Count;
                    for (int i = 0; i < Rows; i++)
                    {
                        homes[i] = i + first < list.Count ? list[i + first] : -1;
                        if (homes[i] < 0) { rows[i].text = i == 0 ? "No house is empty now." : ""; rows[i].color = UiKit.Cream; continue; }
                        int h = homes[i];
                        Vector3 d = life.Homes[h].Out - life.Square;
                        string where = $"{d.magnitude:F0} steps {(Mathf.Abs(d.x) > Mathf.Abs(d.z) ? d.x > 0f ? "east" : "west" : d.z > 0f ? "north" : "south")} of the square";
                        rows[i].text = c.Mine.TryGetValue(h, out bool let) ? $"Yours{(let ? ", let" : "")}   ·   {where}   ·   tax {c.TaxOf(h)}" : $"{c.Price(h)} coins   ·   {where}   ·   tax {c.TaxOf(h)}";
                        rows[i].color = c.Mine.ContainsKey(h) ? UiKit.Gold : Purse.Coins >= c.Price(h) ? UiKit.Cream : new Color(0.66f, 0.60f, 0.74f);
                    }
                    more = $"You have {Purse.Coins} coins   ·   Click: buy   ·   " + (listed > Rows ? "Wheel: more   ·   " : "") + "Esc: close";
                    break;
            }
            if (page != 4) for (int i = 0; i < Rows; i++) { rows[i].text = ""; homes[i] = -1; }
            left.text = string.Join("\n", a);
            right.text = string.Join("\n", b);
            if (Time.unscaledTime > noteUntil) { note.text = more; note.color = new Color(0.80f, 0.74f, 0.88f); } else note.color = UiKit.Gold;
        }
    }
}
