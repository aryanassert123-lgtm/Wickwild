using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>The window of a seller: what can be bought at the left, what Wick can sell at the right. And the purse in the corner.</summary>
    public class ShopPanel : MonoBehaviour
    {
        public static bool Open { get; private set; }
        /// <summary>The key that closed the window does not also open the menu.</summary>
        public static bool Busy => Open || LawPanel.Open || CityPanel.Busy || Time.frameCount - closedAt < 2;
        static int closedAt = -9;
        static ShopPanel only;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Open = false; closedAt = -9; only = null; }

        const float Wide = 940f, Tall = 560f, High = 58f, Gap = 8f;
        const int Rows = 6;

        BlockTool tool;
        WickController wick;
        OrbitCamera orbit;
        BlockWorld world;
        CanvasGroup all;
        ShopGraphic back;
        PurseGraphic purse;
        Text title, coins, note, held, gain, potions;
        readonly Text[] names = new Text[Rows * 2], sides = new Text[Rows * 2], under = new Text[Rows * 2];
        readonly Rect[] areas = new Rect[Rows * 2];
        readonly int[] what = new int[Rows * 2]; // shelf or item, -1 empty
        Person seller;
        float shown, noteUntil;
        int first, kinds; // the first line of the bag that is shown, and how many there are

        public static ShopPanel Make(Transform parent, BlockTool blockTool, BlockWorld blockWorld)
        {
            only = new GameObject("Shop Panel").AddComponent<ShopPanel>();
            only.transform.SetParent(parent, false);
            only.tool = blockTool;
            only.world = blockWorld;
            only.wick = blockTool.GetComponent<WickController>();
            only.Build();
            return only;
        }

        void Build()
        {
            Open = false;
            Canvas small = UiKit.Canvas("Purse Canvas", transform, 1);
            purse = UiKit.Child<PurseGraphic>("Purse", small.transform, new Vector2(1f, 0f), new Vector2(-96f, 54f), new Vector2(150f, 50f));
            held = UiKit.Label("Coins", purse.transform, true, 26, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(104f, 0f), new Vector2(100f, 40f));
            gain = UiKit.Label("Gain", purse.transform, true, 22, TextAnchor.MiddleRight, new Vector2(1f, 1f), new Vector2(-60f, 18f), new Vector2(120f, 30f));
            potions = UiKit.Label("Potions", purse.transform, true, 19, TextAnchor.MiddleRight, new Vector2(1f, 1f), new Vector2(-76f, 46f), new Vector2(180f, 26f));
            purse.gameObject.SetActive(world.Endless);

            Canvas canvas = UiKit.Canvas("Shop Canvas", transform, 5);
            all = canvas.gameObject.AddComponent<CanvasGroup>();
            all.alpha = 0f;
            back = UiKit.Child<ShopGraphic>("Shop", canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Wide, Tall));
            Transform t = back.transform;
            title = UiKit.Label("Title", t, true, 32, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(Wide * 0.5f + 6f, -42f), new Vector2(Wide - 60f, 40f));
            coins = UiKit.Label("Coins", t, true, 28, TextAnchor.MiddleRight, new Vector2(1f, 1f), new Vector2(-150f, -42f), new Vector2(220f, 40f));
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -Wide * 0.25f + 5f : Wide * 0.25f - 5f;
                UiKit.Label(side == 0 ? "Buy" : "Sell", t, true, 24, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(x, -88f), new Vector2(300f, 30f)).text = side == 0 ? "Buy" : "Sell";
                for (int i = 0; i < Rows; i++)
                {
                    int k = side * Rows + i;
                    float y = Tall * 0.5f - 112f - i * (High + Gap);
                    areas[k] = new Rect(x - 215f, y - High, 430f, High);
                    names[k] = UiKit.Label("Name " + k, t, false, 21, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(x + 25f, y - High * 0.5f + 10f), new Vector2(340f, 28f));
                    under[k] = UiKit.Label("Under " + k, t, false, 15, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(x + 25f, y - High * 0.5f - 14f), new Vector2(340f, 22f));
                    under[k].color = new Color(0.80f, 0.74f, 0.88f);
                    sides[k] = UiKit.Label("Price " + k, t, true, 24, TextAnchor.MiddleRight, new Vector2(0.5f, 0.5f), new Vector2(x + 84f, y - High * 0.5f), new Vector2(170f, 40f));
                }
            }
            note = UiKit.Label("Note", t, false, 18, TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(Wide, 30f));
        }

        /// <summary>Opens the window of a seller. False when nothing is sold there now.</summary>
        public static bool Visit(Person who)
        {
            if (only == null || who.Stall == null || !who.Stall.Selling || who.Angry || who.Opinion < -0.35f) return false;
            if (who.Life.Law != null && who.Life.Law.Wanted) { who.Life.Say(who, "I do not trade with somebody the guards look for!", 3f); return true; }
            only.seller = who;
            only.Show(true);
            return true;
        }

        public static void Close() { if (only != null) only.Show(false); }

        void Show(bool open)
        {
            if (Open == open) return;
            Open = open;
            if (!open) closedAt = Time.frameCount;
            if (orbit == null) orbit = Camera.main.GetComponent<OrbitCamera>();
            orbit.SetCursor(!open);
            noteUntil = 0f;
            first = 0;
        }
        void OnDisable() => Open = false;

        void Note(string words) { note.text = words; note.color = UiKit.Gold; noteUntil = Time.unscaledTime + 1.8f; }

        /// <summary>One click on a line; ten at once with Shift.</summary>
        public void Click(int k, int times)
        {
            TownWork work = seller.Life.Work;
            string why = "";
            int done = 0;
            for (int i = 0; i < times; i++)
            {
                bool fine = k < Rows ? work.SellWare(seller.Stall, what[k], tool, wick.Vitals, out why) : work.BuyFrom(tool, what[k], seller, out why);
                if (!fine) break;
                done++;
            }
            if (done == 0) Note(why); else noteUntil = 0f;
        }

        void Update()
        {
            if (purse.gameObject.activeSelf)
            {
                string now = Purse.Coins.ToString();
                if (held.text != now) held.text = now;
                float age = Time.unscaledTime - Purse.ChangedAt;
                Keyboard keys = Keyboard.current;
                if (keys != null && keys.hKey.wasPressedThisFrame && Gear.Potions > 0 && wick.Vitals.Health < 99f && !wick.Vitals.Dead) { Gear.Potions--; wick.Vitals.Heal(60f); TownMemory.Changed(); }
                string flask = Gear.Potions > 0 ? $"H: potion x{Gear.Potions}" : "";
                if (potions.text != flask) potions.text = flask;
                gain.text = age < 1.6f && Purse.Last != 0 ? (Purse.Last > 0 ? "+" : "") + Purse.Last : "";
                gain.color = UiKit.Clear(Purse.Last > 0 ? UiKit.Gold : new Color(1f, 0.6f, 0.55f), Mathf.Clamp01((1.6f - age) * 2f));
            }
            if (Open)
            {
                Keyboard k = Keyboard.current;
                bool away = seller == null || seller.Life.Work == null || seller.Now != Person.State.Act || (seller.Place - wick.transform.position).sqrMagnitude > 5.5f * 5.5f;
                if (GameMenu.Open || wick.Vitals.Dead || Journey.Travelling || away || k != null && (k.escapeKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame)) Show(false);
                else seller.Stay();
            }
            shown = Mathf.MoveTowards(shown, Open ? 1f : 0f, Time.unscaledDeltaTime * 8f);
            all.alpha = Mathf.SmoothStep(0f, 1f, shown);
            back.transform.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, all.alpha);
            if (!Open) return;
            Refresh();
            Mouse mouse = Mouse.current;
            float wheel = mouse != null ? mouse.scroll.ReadValue().y : 0f;
            if (wheel != 0f) first = Mathf.Clamp(first + (wheel < 0f ? 1 : -1), 0, Mathf.Max(0, kinds - Rows));
            int over = -1;
            if (mouse != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(back.rectTransform, mouse.position.ReadValue(), null, out Vector2 at))
                for (int i = 0; i < areas.Length; i++) if (what[i] >= 0 && areas[i].Contains(at)) over = i;
            if (over >= 0 && mouse.leftButton.wasPressedThisFrame) Click(over, Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed ? 10 : 1);
            back.Hover(over);
        }

        public void Refresh()
        {
            TownWork work = seller.Life.Work;
            title.text = $"{Shops.Title(seller.Stall.Trade)}  ·  {seller.Name}";
            coins.text = Purse.Coins + " coins";
            if (Time.unscaledTime > noteUntil) { note.text = "Click: one   ·   Shift + click: ten   ·   " + (kinds > Rows ? "Wheel: more to sell   ·   " : "") + "Esc: close"; note.color = new Color(0.80f, 0.74f, 0.88f); }
            for (int i = 0; i < Rows; i++)
            {
                Ware[] wares = work.WaresOf(seller.Stall);
                bool there = i < wares.Length;
                what[i] = there ? i : -1;
                if (!there) { Line(i, "", "", "", -1, false); continue; }
                Ware w = wares[i];
                int price = work.PriceOf(seller.Stall, i, seller.Opinion), left = seller.Stall.Stock[i];
                Line(i, w.Name, (left > 0 ? $"{left} left" : "sold out") + (w.Does != "" ? "  ·  " + w.Does : ""), price.ToString(), w.Block != Block.Air ? System.Array.IndexOf(BlockTool.Items, w.Block) : w.Icon, left > 0 && Purse.Coins >= price);
            }
            int row = Rows, seen = 0;
            for (int item = 0; item < BlockTool.Items.Length; item++)
            {
                if (tool.Count(item) < 1) continue;
                Good good = TownWork.GoodOf(BlockTool.Items[item]);
                if (good == Good.None || !Shops.Takes(seller.Stall.Trade, good)) continue;
                if (seen++ < first || row >= Rows * 2) continue;
                int price = work.Offers(good, seller.Opinion);
                what[row] = item;
                Line(row, BlockTool.ItemNames[item], $"you have {tool.Count(item)}" + Trend(work.Dear(good)), price.ToString(), item, work.Treasury >= price);
                row++;
            }
            kinds = seen;
            first = Mathf.Clamp(first, 0, Mathf.Max(0, kinds - Rows));
            if (row == Rows) { what[row] = -1; Line(row, "Nothing they need", "every shop buys only what it works with", "", -1, false); row++; }
            for (; row < Rows * 2; row++) { what[row] = -1; Line(row, "", "", "", -1, false); }
        }

        static string Trend(float dear) => dear > 1.25f ? "  ·  scarce, dear" : dear < 0.8f ? "  ·  plenty, cheap" : "";

        void Line(int k, string name, string small, string price, int icon, bool can)
        {
            if (names[k].text != name) names[k].text = name;
            if (under[k].text != small) under[k].text = small;
            if (sides[k].text != price) sides[k].text = price;
            names[k].color = sides[k].color = can ? UiKit.Cream : new Color(0.66f, 0.60f, 0.74f);
            back.Set(k, areas[k], icon, name != "", price != "");
        }
    }

    public static class CoinShape
    {
        public static void Draw(VertexHelper vh, Vector2 c, float r)
        {
            UiKit.Disc(vh, c, r + 2f, UiKit.Ink, UiKit.Ink);
            UiKit.Disc(vh, c, r, new Color(0.93f, 0.62f, 0.20f), new Color(0.93f, 0.62f, 0.20f));
            UiKit.Disc(vh, c + new Vector2(-0.06f, 0.08f) * r, r * 0.76f, new Color(1f, 0.86f, 0.42f), new Color(1f, 0.78f, 0.32f));
            UiKit.Box(vh, new Rect(c.x - r * 0.14f, c.y - r * 0.42f, r * 0.28f, r * 0.84f), new Color(0.86f, 0.54f, 0.18f));
        }
    }

    public class PurseGraphic : Graphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            UiKit.Pane(vh, UiKit.Grow(r, 3f), 14f, new Color(0.42f, 0.30f, 0.50f, 0.9f));
            UiKit.Pane(vh, r, 12f, new Color(0.18f, 0.13f, 0.30f, 0.9f));
            CoinShape.Draw(vh, new Vector2(r.xMin + 28f, r.center.y), 15f);
        }
    }

    public class ShopGraphic : Graphic
    {
        readonly (Rect area, int icon, bool there, bool priced)[] rows = new (Rect, int, bool, bool)[12];
        int over = -1;
        public override Texture mainTexture => UiKit.Icons;

        public void Set(int i, Rect area, int icon, bool there, bool priced)
        {
            if (rows[i] == (area, icon, there, priced)) return;
            rows[i] = (area, icon, there, priced);
            SetVerticesDirty();
        }
        public void Hover(int i) { if (over == i) return; over = i; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            UiKit.Pane(vh, UiKit.Grow(r, 5f), 28f, new Color(0.42f, 0.30f, 0.50f, 0.97f));
            UiKit.Pane(vh, r, 26f, new Color(0.18f, 0.13f, 0.30f, 0.97f), new Color(0.11f, 0.07f, 0.20f, 0.97f));
            for (int i = 0; i < rows.Length; i++)
            {
                var (area, icon, there, priced) = rows[i];
                if (!there) continue;
                bool lit = over == i;
                if (lit) UiKit.Pane(vh, UiKit.Grow(area, 2.5f), 12f, UiKit.Gold);
                UiKit.Pane(vh, area, 11f, lit ? new Color(0.36f, 0.26f, 0.46f) : new Color(0.27f, 0.20f, 0.40f));
                if (icon >= 0) UiKit.Icon(vh, new Vector2(area.xMin + 34f, area.center.y), 46f, icon, Color.white);
                if (priced) CoinShape.Draw(vh, new Vector2(area.xMax - 24f, area.center.y), 12f);
            }
        }
    }
}
