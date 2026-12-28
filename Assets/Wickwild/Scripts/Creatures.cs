using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// All animals of a world. Shows those near Wick, and lets the rest go on living as simple records (see Wildlife). Also
    /// what they share: noises, alarms, hunts, grazed places, and their solid bodies.
    /// </summary>
    public partial class Creatures : MonoBehaviour
    {
        public enum Kind { Hoplet, Mossback, Glimbat, Frosthorn, Dunewool, Snuffer, Emberfox, Duskwolf, Flutterby, Chirrup, Driftgull, Skyhawk, Dunestrider, Stingtail, Dunemaw, Cindrake }

        [SerializeField] BlockWorld world;
        [SerializeField] WickController wick;
        [SerializeField] AnimalBook book;
        [SerializeField] Material look;
        [SerializeField] Material glow;
        [Tooltip("Animals shown around Wick at the same time. 0 turns them off.")]
        [SerializeField, Range(0, 60)] int most = 24;

        const float Nearest = 12f, Furthest = 48f, Forget = 72f;

        readonly List<(Kind kind, Creature creature)> alive = new List<(Kind, Creature)>();
        readonly List<Creature> everyone = new List<Creature>();
        readonly Dictionary<int, AnimalSkin> skins = new Dictionary<int, AnimalSkin>();
        Material ownLook, ownGlow;
        BlockEffects effects;
        BlockTool tool;
        float nextTry;

        public WickFeel Feel { get; private set; }
        public int Alive => alive.Count;
        /// <summary>Cracks and loose ground.</summary>
        public GroundMarks Marks { get; private set; }
        public IReadOnlyList<Creature> Everyone => everyone;
        /// <summary>The animals of the world Wick is in; null when there are none.</summary>
        public static Creatures Around { get; private set; }
        CreaturePaths paths;
        /// <summary>Finds the ways for everyone.</summary>
        public CreaturePaths Paths => paths ??= new CreaturePaths(world, this);

        void Start()
        {
            Feel = wick.GetComponent<WickFeel>();
            effects = wick.GetComponent<BlockEffects>();
            tool = wick.GetComponent<BlockTool>();
            ownLook = new Material(look) { hideFlags = HideFlags.HideAndDontSave };
            ownGlow = new Material(glow) { hideFlags = HideFlags.HideAndDontSave };
            Marks = new GameObject("Ground Marks") { hideFlags = HideFlags.DontSave }.AddComponent<GroundMarks>();
            Marks.Setup(world, ownLook);
            StartWildlife();
        }

        void OnEnable() => Around = this;

        void OnDisable()
        {
            if (Around == this) Around = null;
            foreach (var one in alive) if (one.creature != null) { one.creature.Soul.Shown = null; Destroy(one.creature.gameObject); }
            alive.Clear();
            everyone.Clear();
        }

        void OnDestroy()
        {
            foreach (AnimalSkin s in skins.Values) s.Release();
            if (ownLook != null) Destroy(ownLook);
            if (ownGlow != null) Destroy(ownGlow);
        }

        void Update()
        {
            everyone.Clear();
            for (int i = alive.Count - 1; i >= 0; i--) if (alive[i].creature == null) alive.RemoveAt(i); else everyone.Add(alive[i].creature);
            Paths.Work();
            WatchWick();
            if (Time.time < nextTry) return;
            nextTry = Time.time + 0.3f;
            LiveOn();
        }

        // ---------------------------------------------------------------- showing animals

        /// <summary>Open, dry and level enough for its size.</summary>
        bool Room(Vector3Int c, Kind kind)
        {
            Species s = Species.Of(kind);
            int wide = s.Body.Reach;
            for (int x = -wide; x <= wide; x++)
            for (int z = -wide; z <= wide; z++)
            {
                var foot = new Vector3Int(c.x + x, c.y, c.z + z);
                if (!Kinds.IsGround((byte)world.BlockIn(foot + Vector3Int.down)) || world.BlockIn(foot) == Block.Water) return false;
                for (int y = 0; y < 3; y++) if (world.SolidAt(foot + Vector3Int.up * y)) return false;
            }
            return true;
        }

        /// <summary>A blow of Wick. True when the animal is beaten.</summary>
        public bool WickHits(Creature c, float harm, Vector3 from, float push)
        {
            if (c.Kind.Snuffs)
            {
                c.Struck();
                souls.Remove(c.Soul);
                alive.RemoveAll(a => a.creature == c);
                everyone.Remove(c);
                Destroy(c.gameObject);
                return true;
            }
            bool beaten = c.TakeBlow(harm, from, push);
            if (beaten && c.Kind.Sand) Swallowed(c, true);
            return beaten;
        }

        /// <summary>Wick starts again: nobody is after Wick any more.</summary>
        public void Calm()
        {
            foreach (Creature c in everyone) if (c != null && !c.Dead) c.Calm();
        }

        /// <summary>The animal Wick is looking at within reach, or null.</summary>
        public Creature LookedAt(Vector3 from, Vector3 direction, float far, float reach)
        {
            int i = Aimed(from, direction, far, reach);
            return i < 0 ? null : alive[i].creature;
        }

        public AnimalBook Book => book;
        Material flash;
        /// <summary>All white, for the instant of a blow.</summary>
        public Material Flash
        {
            get
            {
                if (flash != null) return flash;
                flash = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? look.shader) { hideFlags = HideFlags.HideAndDontSave, color = new Color(1f, 0.95f, 0.82f) };
                return flash;
            }
        }

        public bool HasRoom(Vector3Int cell, Kind kind) => Room(cell, kind);

        /// <summary>Makes a new animal that belongs to nobody. Used for those of the caves, and by tests.</summary>
        public Creature Spawn(Kind kind, Vector3 place)
        {
            Soul soul = Soul.Make(Species.Of(kind), Paths.RegionAt(place), place, dice, -kind.GetHashCode() - 1);
            return Show(soul, place);
        }

        Creature Show(Soul soul, Vector3 place)
        {
            Species kind = Species.Of(soul.Kind);
            soul.Place = place;
            AnimalSkin skin = SkinOf(kind, soul);
            ownLook.SetTexture("_BaseMap", AnimalSkin.Palette());
            ownGlow.SetTexture("_BaseMap", AnimalSkin.Palette());
            var body = new GameObject(kind.Name) { hideFlags = HideFlags.DontSave };
            body.transform.SetParent(transform, false);
            body.transform.position = place;
            Creature c = body.AddComponent<Creature>();
            soul.Shown = c;
            c.Begin(this, world, wick, kind, soul, skin, ownLook, ownGlow);
            alive.Add((soul.Kind, c));
            everyone.Add(c);
            return c;
        }

        AnimalSkin SkinOf(Species kind, Soul soul)
        {
            string name = soul.Male && !soul.Young ? kind.Male : kind.Female;
            int key = ((((int)soul.Kind * 8 + (int)soul.Home) * 2 + soul.Variety) * 2) + (name == kind.Male ? 1 : 0);
            if (skins.TryGetValue(key, out AnimalSkin skin)) return skin;
            Dictionary<string, Color> coat = kind.Coat(name, soul.Home, soul.Variety, out string[] glowing);
            return skins[key] = new AnimalSkin(book.Find(name), coat, glowing);
        }

        void Hide(int i)
        {
            Creature c = alive[i].creature;
            c.Soul.Place = c.transform.position;
            c.Soul.Shown = null;
            Destroy(c.gameObject);
            alive.RemoveAt(i);
        }

        // ---------------------------------------------------------------- solid bodies

        /// <summary>
        /// What to add to a step of Wick so that it ends outside every animal. Wick slides round them, and light ones are
        /// pushed along. They are not in the physics world, so nobody can grab them as a ledge and the camera ignores them.
        /// </summary>
        public Vector3 KeepOut(Vector3 feet, Vector3 step, float radius, float height, float dt)
        {
            Vector3 fix = Vector3.zero;
            for (int go = 0; go < 2; go++) // twice, for standing between two of them
                foreach (var one in alive)
                {
                    Creature c = one.creature;
                    if (c == null || (c.transform.position - feet).sqrMagnitude > (c.Kind.Flies ? 64f : 16f)) continue;
                    Vector3 ahead = c.transform.forward;
                    ahead.y = 0f;
                    ahead.Normalize();
                    foreach (Vector3 part in c.Solid)
                    {
                        Vector3 middle = c.Ground + ahead * (part.x * c.Size), gap = feet + step + fix - middle;
                        if (gap.y > part.z * c.Size || gap.y < -height) continue; // over or under it
                        gap.y = 0f;
                        float room = radius + part.y * c.Size, away = gap.magnitude;
                        if (away >= room) continue;
                        Vector3 aside = away > 0.01f ? gap / away : -ahead;
                        float deep = room - away;
                        if (c.Light && c.Nudge(aside * (-0.6f * deep))) deep *= 0.4f;
                        fix += aside * deep;
                    }
                }
            // Never faster than it takes to stop the step, plus a gentle push for someone who is already inside or lands on top.
            return Vector3.ClampMagnitude(fix, new Vector2(step.x, step.z).magnitude + 5f * dt);
        }

        /// <summary>Animals do not stand inside each other either.</summary>
        void KeepApart()
        {
            for (int i = 0; i < alive.Count; i++)
            for (int k = i + 1; k < alive.Count; k++)
            {
                Creature a = alive[i].creature, b = alive[k].creature;
                if (a == null || b == null || a.Solid.Length == 0 || b.Solid.Length == 0) continue;
                Vector3 gap = a.transform.position - b.transform.position;
                if (Mathf.Abs(gap.y) > 1.3f) continue;
                gap.y = 0f;
                float room = a.Solid[0].y * a.Size + b.Solid[0].y * b.Size, away = gap.magnitude;
                if (away >= room) continue;
                Vector3 aside = (away > 0.01f ? gap / away : Vector3.right) * Mathf.Min(room - away, 3f * Time.deltaTime);
                if (!a.Light || b.Light) b.Nudge(-aside);
                if (!b.Light || a.Light) a.Nudge(aside);
            }
        }

        // ---------------------------------------------------------------- living together

        /// <summary>Extra cost of walking where someone stands.</summary>
        public float Crowd(Vector3 place, Creature who)
        {
            float cost = 0f, wide = who.Body.Radius + 0.75f;
            if ((wick.transform.position - place).sqrMagnitude < wide * wide) cost += 4f;
            cost += who.Dread(place) * 2.5f;
            foreach (var one in alive)
            {
                Creature c = one.creature;
                if (c == who || c == null || c == who.Quarry || c.Dead) continue;
                float room = c.Body.Radius + who.Body.Radius + 0.3f;
                if ((c.transform.position - place).sqrMagnitude < room * room) cost += 8f;
            }
            return cost;
        }

        /// <summary>Someone stands there already or is on the way to it.</summary>
        public bool Taken(Vector3 place, Creature who)
        {
            foreach (var one in alive)
            {
                Creature c = one.creature;
                if (c == who || c == null || c.Dead) continue;
                float room = c.Body.Radius + who.Body.Radius + 0.6f;
                if ((c.transform.position - place).sqrMagnitude < room * room || (c.Goal - place).sqrMagnitude < room * room) return true;
            }
            return false;
        }

        /// <summary>Someone, or Wick, is right in front.</summary>
        public bool InTheWay(Creature who, Vector3 p, Vector3 way)
        {
            float own = who.Body.Radius;
            if (who.Doing != Deed.Snuff && Blocks(wick.transform.position - p, own + 0.45f, way)) return true;
            foreach (var one in alive)
            {
                Creature c = one.creature;
                if (c == who || c == null || c.Dead || c.Kind.Flies || c == who.Quarry || c.Quarry == who) continue;
                if (Blocks(c.transform.position - p, own + c.Body.Radius, way)) return true;
            }
            return false;
        }

        static bool Blocks(Vector3 gap, float room, Vector3 way)
        {
            if (Mathf.Abs(gap.y) > 1.5f) return false;
            gap.y = 0f;
            return gap.sqrMagnitude < room * room && Vector3.Dot(gap.normalized, way) > 0.35f;
        }

        /// <summary>Fright spreads among those of the same kind.</summary>
        public void Alarm(Creature from, float far, Vector3 about)
        {
            foreach (Creature c in everyone)
                if (c != null && c != from && c.Kind == from.Kind && Vector3.Distance(c.transform.position, from.transform.position) < far) c.Hear(about);
        }

        public struct Noise { public Vector3 Place; public float Loud, Until; public bool Scary; }
        readonly List<Noise> noises = new List<Noise>();

        public void MakeNoise(Vector3 place, float loud, float seconds, bool scary)
        {
            for (int i = noises.Count - 1; i >= 0; i--) if (noises[i].Until < Time.time || (noises[i].Place - place).sqrMagnitude < 9f) noises.RemoveAt(i);
            noises.Add(new Noise { Place = place, Loud = loud, Until = Time.time + seconds, Scary = scary });
        }

        /// <summary>The loudest thing it can hear.</summary>
        public bool Heard(Vector3 place, float range, out Noise loudest)
        {
            loudest = default;
            float best = 0f;
            foreach (Noise n in noises)
            {
                if (n.Until < Time.time) continue;
                float d = Vector3.Distance(n.Place, place), level = n.Loud * (1f - d / (range * (0.5f + n.Loud)));
                if (level <= best || d < 0.5f) continue;
                best = level;
                loudest = n;
                loudest.Loud = level;
            }
            return best > 0.05f;
        }

        float nextNoise;
        void WatchWick()
        {
            if (Time.time < nextNoise) return;
            nextNoise = Time.time + 0.5f;
            if (wick.IsWorking) MakeNoise(wick.transform.position + wick.transform.forward * 1.5f, 0.75f, 2.5f, false);
        }

        // ---- hunts
        readonly List<Hunt> hunts = new List<Hunt>();

        public Hunt Join(Creature who, Creature prey)
        {
            foreach (Hunt h in hunts) h.Hunters.RemoveAll(c => c == null || c.Dead); // nobody waits for one who is no longer there
            hunts.RemoveAll(h => h.Prey == null || h.Prey.Dead || h.Hunters.Count == 0);
            Hunt hunt = hunts.Find(h => h.Prey == prey && h.Hunters[0] != null && h.Hunters[0].Kind == who.Kind);
            if (hunt == null)
            {
                Vector3 from = who.transform.position - prey.transform.position;
                hunts.Add(hunt = new Hunt { Prey = prey, Since = Time.time, Bearing = Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg });
            }
            if (!hunt.Hunters.Contains(who)) hunt.Hunters.Add(who);
            return hunt;
        }

        // ---- food that grows back
        readonly Dictionary<Vector3Int, float> grazed = new Dictionary<Vector3Int, float>();

        public bool IsGrazed(Vector3Int cell) => grazed.TryGetValue(cell, out float until) && until > Time.time;

        public void Graze(Vector3Int cell)
        {
            if (grazed.Count > 600) grazed.Clear();
            grazed[cell] = Time.time + 150f;
        }

        // ---------------------------------------------------------------- Wick and the animals

        /// <summary>Wick holds something this kind likes to eat.</summary>
        public bool WickHolds(Species kind) => kind.Plants && tool != null && tool.HoldsPlant;

        int Aimed(Vector3 from, Vector3 direction, float far, float reach)
        {
            int best = -1;
            for (int i = 0; i < alive.Count; i++)
            {
                Creature c = alive[i].creature;
                if (c == null) continue;
                Vector3 to = c.Centre - from;
                float along = Vector3.Dot(to, direction), radius = c.HitRadius;
                if (along < 0f || along - radius > far || (to - direction * along).sqrMagnitude > radius * radius) continue;
                if (Vector3.Distance(c.Centre, wick.transform.position + Vector3.up) > reach + radius) continue;
                far = along - radius;
                best = i;
            }
            return best;
        }

        /// <summary>The player clicked. True when an animal within reach was in front of everything else.</summary>
        public bool Strike(Vector3 from, Vector3 direction, float far, float reach)
        {
            int i = Aimed(from, direction, far, reach);
            if (i < 0) return false;
            Creature c = alive[i].creature;
            wick.HoldLanternTo(c.Centre, true);
            if (c.Struck()) return true;
            souls.Remove(c.Soul);
            alive.RemoveAt(i);
            Destroy(c.gameObject);
            return true;
        }

        /// <summary>The player reaches out: feeds it with the plant in hand, or pets it. True when it was meant for an animal.</summary>
        public bool Touch(Vector3 from, Vector3 direction, float far, float reach, bool food, out bool eaten)
        {
            eaten = false;
            int i = Aimed(from, direction, far, reach);
            if (i < 0 || !alive[i].creature.Touch(food, out eaten)) return false;
            world.KeepAnimals(SaveFriends(), true);
            return true;
        }

        public void Burst(Creature c, Color color) => effects.Scatter(c.Centre, color, 1.1f);
        /// <summary>Loose sand, sparks and feathers, without a sound.</summary>
        public void Dust(Vector3 place, Color color, float size)
        {
            if ((place - wick.transform.position).sqrMagnitude < 90f * 90f) effects.Scatter(place, color, size, true);
        }
        public void Ring(Vector3 place, float radius, Color color) => effects.Pulse(place, radius, 0.8f, color, 2.2f);

        OrbitCamera orbit;
        /// <summary>The ground shakes, less far away.</summary>
        public void Quake(Vector3 place, float strength)
        {
            if (orbit == null && Camera.main != null) orbit = Camera.main.GetComponent<OrbitCamera>();
            float near = Mathf.InverseLerp(34f, 5f, Vector3.Distance(place, wick.transform.position));
            if (orbit != null && near > 0f) orbit.Shake(strength * near);
        }
        public Vector3 Eye => Camera.main != null ? Camera.main.transform.position : wick.transform.position;

        /// <summary>Eaten whole, or up in the air: nothing is left of it.</summary>
        public void Swallowed(Creature c, bool wasDead)
        {
            if (!wasDead && !c.Dead) Fell(c);
            int i = alive.FindIndex(a => a.creature == c);
            if (i >= 0) alive.RemoveAt(i);
            everyone.Remove(c);
            Dust(c.Centre, new Color(0.86f, 0.80f, 0.92f), 0.35f + 0.2f * c.HitRadius);
            Destroy(c.gameObject);
        }
        public void Give(Block block) => tool.Collect(block);
        public void Hearts(Vector3 place, bool friend)
        {
            effects.Scatter(place, friend ? new Color(1f, 0.80f, 0.36f) : new Color(1f, 0.52f, 0.66f), 0.45f);
            Feel.PlaySound(Feel.Sounds.Chime, 0.35f);
        }

        // ---------------------------------------------------------------- looking into their heads

        bool showMinds;
        GUIStyle small;

        void LateUpdate()
        {
            KeepApart();
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f3Key.wasPressedThisFrame) showMinds = !showMinds;
        }

        /// <summary>F3 shows what every animal is doing and why.</summary>
        void OnGUI()
        {
            if (!showMinds || Event.current.type != EventType.Repaint) return;
            small ??= new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.UpperCenter, richText = true };
            Camera eye = Camera.main;
            foreach (Creature c in everyone)
            {
                if (c == null) continue;
                Vector3 p = eye.WorldToScreenPoint(c.Centre + Vector3.up * (0.4f + c.HitRadius));
                if (p.z < 0.5f || p.z > 40f) continue;
                Soul s = c.Soul;
                int one = 0, two = 0;
                for (int i = 1; i < Creature.Deeds; i++) if (c.Scores[i] > c.Scores[one]) { two = one; one = i; } else if (c.Scores[i] > c.Scores[two] || two == one) two = i;
                string text = c.Dead ? $"<b>{c.Kind.Name}</b>\nmeat {c.Meat:F1}" : $"<b>{c.Kind.Name}{(s.Young ? " (young)" : "")}  {c.Doing}</b>\n{(Deed)one} {c.Scores[one]:F2}   {(Deed)two} {c.Scores[two]:F2}\nhungry {s.Hunger:F1}  tired {s.Tired:F1}  health {s.Health:F0}\nbold {s.Bold:F1}  curious {s.Curious:F1}  trust {s.Trust:F2}";
                var box = new Rect(p.x - 110f, Screen.height - p.y - 66f, 220f, 72f);
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(box, text, small);
            }
            GUI.Label(new Rect(12f, 12f, 500f, 24f), $"animals near {everyone.Count}, living further away {souls.Count - everyone.Count}");
        }
    }
}
