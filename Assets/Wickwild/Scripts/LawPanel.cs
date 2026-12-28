using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>What the guards say: pay, go to jail, or resist. And a line at the purse as long as a town is after Wick.</summary>
    public class LawPanel : MonoBehaviour
    {
        public static bool Open { get; private set; }
        static LawPanel only;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Open = false; only = null; }

        const float Wide = 560f, Tall = 320f, High = 50f;
        WickController wick;
        OrbitCamera orbit;
        CanvasGroup all;
        PanelGraphic back;
        Text title, words, wanted, news;
        readonly Text[] lines = new Text[3];
        readonly Rect[] areas = new Rect[3];
        TownLaw law;
        TownLife life;
        Person guard;
        float shown, newsUntil, nextLook;

        public static LawPanel Make(Transform parent, BlockTool tool)
        {
            only = new GameObject("Law Panel").AddComponent<LawPanel>();
            only.transform.SetParent(parent, false);
            only.wick = tool.GetComponent<WickController>();
            only.Build();
            return only;
        }

        void Build()
        {
            Open = false;
            Canvas small = UiKit.Canvas("Law Canvas", transform, 1);
            wanted = UiKit.Label("Wanted", small.transform, true, 22, TextAnchor.MiddleRight, new Vector2(1f, 0f), new Vector2(-222f, 172f), new Vector2(400f, 30f));
            wanted.color = new Color(1f, 0.52f, 0.46f);
            news = UiKit.Label("News", small.transform, true, 34, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(900f, 50f));
            Canvas canvas = UiKit.Canvas("Law Window", transform, 6);
            all = canvas.gameObject.AddComponent<CanvasGroup>();
            all.alpha = 0f;
            back = UiKit.Child<PanelGraphic>("Law", canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(Wide, Tall));
            title = UiKit.Label("Title", back.transform, true, 30, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(Wide, 40f));
            words = UiKit.Label("Words", back.transform, false, 19, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(Wide - 40f, 40f));
            for (int i = 0; i < 3; i++)
            {
                float y = Tall * 0.5f - 116f - i * (High + 10f);
                areas[i] = new Rect(-Wide * 0.5f + 30f, y - High, Wide - 60f, High);
                lines[i] = UiKit.Label("Line " + i, back.transform, false, 21, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, y - High * 0.5f), new Vector2(Wide - 80f, High));
            }
        }

        public static void Ask(TownLaw town, TownLife people, Person by)
        {
            if (only == null || Open || GameMenu.Open || BlockTool.BagOpen || Journey.Travelling) return;
            ShopPanel.Close();
            CityPanel.Close();
            only.law = town;
            only.life = people;
            only.guard = by;
            only.title.text = $"The law of {people.Name}";
            only.words.text = $"\"{(town.Thefts > 0 && town.Blows > 0 ? "Stealing and fighting" : town.Thefts > 0 ? "Stealing" : "Fighting")}! You owe this town {town.Debt} coins.\"";
            only.Show(true);
        }
        public static void Close() { if (only != null) only.Show(false); }
        public static void Tell(string text, float seconds) { if (only == null) return; only.news.text = text; only.newsUntil = Time.unscaledTime + seconds; }

        void Show(bool open)
        {
            if (Open == open) return;
            Open = open;
            if (orbit == null) orbit = Camera.main.GetComponent<OrbitCamera>();
            orbit.SetCursor(!open);
        }
        void OnDisable() => Open = false;

        public void Choose(int i)
        {
            if (!Open) return;
            if (i == 0)
            {
                if (Purse.Coins < law.Debt) { words.text = "\"You do not have enough. Then it is the jail.\""; return; }
                law.PayFine();
                Show(false);
                if (guard != null) life.Say(guard, "Good. Do not do it again.", 3f);
            }
            else if (i == 1) { Show(false); law.Jail(); }
            else { Show(false); law.Resist(); if (guard != null) life.Say(guard, "Seize them!", 3f); }
        }

        void Update()
        {
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + 0.3f;
                string text = "";
                foreach (TownLife t in TownLife.Active) if (t.Law != null && t.Law.Wanted && t.Town.Outside(new Unity.Mathematics.float2(t.Wick.x, t.Wick.z)) < 20f) text = $"Wanted in {t.Name}: {t.Law.Debt}";
                wanted.text = text;
            }
            news.color = UiKit.Clear(UiKit.Cream, Mathf.Clamp01((newsUntil - Time.unscaledTime) * 2f));
            if (Open)
            {
                if (GameMenu.Open || wick.Vitals.Dead || Journey.Travelling || !law.Wanted) Show(false);
                else if (guard == null || (guard.Place - wick.transform.position).sqrMagnitude > 5f * 5f) { Show(false); law.Fled(); }
            }
            shown = Mathf.MoveTowards(shown, Open ? 1f : 0f, Time.unscaledDeltaTime * 8f);
            all.alpha = shown;
            if (!Open) return;
            bool can = Purse.Coins >= law.Debt;
            lines[0].text = $"Pay the fine: {law.Debt} coins  (you have {Purse.Coins})";
            lines[0].color = can ? UiKit.Cream : new Color(0.66f, 0.60f, 0.74f);
            lines[1].text = $"Go to jail for {law.Hours} hours";
            lines[2].text = "Resist";
            Mouse mouse = Mouse.current;
            int over = -1;
            if (mouse != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(back.rectTransform, mouse.position.ReadValue(), null, out Vector2 at))
                for (int i = 0; i < 3; i++) if (areas[i].Contains(at)) over = i;
            for (int i = 0; i < 3; i++) back.Set(i, areas[i], false, i == over);
            if (over >= 0 && mouse.leftButton.wasPressedThisFrame) Choose(over);
        }
    }
}
