using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>Keeps a few creatures around Wick, each in the region it belongs to, and forgets those left behind.</summary>
    public class Creatures : MonoBehaviour
    {
        public enum Kind { Puffling, Mossback, Glimmoth, Frosthorn, Sandray, Snuffer }

        [SerializeField] BlockWorld world;
        [SerializeField] WickController wick;
        [SerializeField] Material look;
        [SerializeField] Material glow;
        [Tooltip("Creatures around Wick at the same time. 0 turns them off.")]
        [SerializeField, Range(0, 30)] int most = 10;

        const float Nearest = 14f, Furthest = 44f, Forget = 72f;
        static readonly int[] MostOfKind = { 5, 2, 4, 4, 3, 2 };

        readonly List<(Kind kind, Creature creature)> alive = new List<(Kind, Creature)>();
        readonly Dictionary<int, CreatureModel> models = new Dictionary<int, CreatureModel>();
        Material ownLook, ownGlow;
        BlockEffects effects;
        BlockTool tool;
        float nextTry;

        public WickFeel Feel { get; private set; }
        public int Alive => alive.Count;

        void Start()
        {
            Feel = wick.GetComponent<WickFeel>();
            effects = wick.GetComponent<BlockEffects>();
            tool = wick.GetComponent<BlockTool>();
            ownLook = new Material(look) { hideFlags = HideFlags.HideAndDontSave };
            ownGlow = new Material(glow) { hideFlags = HideFlags.HideAndDontSave };
            if (most == 0) return;
            foreach (Kind kind in System.Enum.GetValues(typeof(Kind)))
                foreach (Region region in System.Enum.GetValues(typeof(Region)))
                    for (int variety = 0; variety < Varieties(kind, region); variety++) ModelOf(kind, region, variety);
            ownLook.SetTexture("_BaseMap", CreatureModel.Palette());
            ownGlow.SetTexture("_BaseMap", CreatureModel.Palette());
        }

        void OnDisable()
        {
            foreach (var one in alive) if (one.creature != null) Destroy(one.creature.gameObject);
            alive.Clear();
        }

        void OnDestroy()
        {
            foreach (CreatureModel m in models.Values) m.Release();
            if (ownLook != null) Destroy(ownLook);
            if (ownGlow != null) Destroy(ownGlow);
        }

        void Update()
        {
            if (Time.time < nextTry) return;
            nextTry = Time.time + 0.35f;
            Vector3 here = wick.transform.position;
            for (int i = alive.Count - 1; i >= 0; i--)
            {
                Creature c = alive[i].creature;
                if (Vector3.Distance(c.transform.position, here) < Forget && c.transform.position.y > here.y - 60f) continue;
                Destroy(c.gameObject);
                alive.RemoveAt(i);
            }
            if (alive.Count >= most) return;
            if (FindPlace(here, out Vector3 place, out Kind kind)) Spawn(kind, place);
        }

        bool FindPlace(Vector3 here, out Vector3 place, out Kind kind)
        {
            place = default;
            kind = default;
            for (int go = 0; go < 6; go++)
            {
                bool cave = world.Endless && go >= 4;
                float angle = Random.value * Mathf.PI * 2f, away = cave ? Random.Range(9f, 24f) : Random.Range(Nearest, Furthest);
                var at = new Vector3(here.x + Mathf.Sin(angle) * away, here.y, here.z + Mathf.Cos(angle) * away);
                if (!world.ReadyAt(at)) continue;
                Vector3Int c = world.CellAt(at);
                int top = world.TopOf(c.x, c.z);
                if (top <= 0) continue;
                if (cave)
                {
                    // Under a roof, on a floor.
                    for (c.y += Random.Range(-9, 9); c.y > 1 && !world.SolidAt(c + Vector3Int.down); c.y--) { }
                    if (c.y > top - 6 || c.y < 2) continue;
                    kind = Kind.Snuffer;
                }
                else
                {
                    c.y = top;
                    kind = Pick(world.RegionAt(at));
                }
                if (Many(kind) || !Room(c, kind)) continue;
                place = world.CellCenter(c) + Vector3.down * 0.5f;
                if (kind == Kind.Glimmoth) place.y += 2f;
                return true;
            }
            return false;
        }

        static Kind Pick(Region region)
        {
            float luck = Random.value;
            switch (region)
            {
                case Region.Emberwood: return luck < 0.45f ? Kind.Mossback : Kind.Puffling;
                case Region.Frostfell: return luck < 0.65f ? Kind.Frosthorn : Kind.Puffling;
                case Region.Glowmere: return luck < 0.7f ? Kind.Glimmoth : luck < 0.85f ? Kind.Puffling : Kind.Snuffer;
                case Region.Sunflats: return Kind.Sandray;
                default: return luck < 0.7f ? Kind.Puffling : luck < 0.88f ? Kind.Mossback : Kind.Glimmoth;
            }
        }

        bool Many(Kind kind)
        {
            int n = 0;
            foreach (var one in alive) if (one.kind == kind) n++;
            return n >= MostOfKind[(int)kind];
        }

        /// <summary>Open, dry and level enough for its size.</summary>
        bool Room(Vector3Int c, Kind kind)
        {
            int wide = kind == Kind.Mossback || kind == Kind.Sandray ? 1 : 0;
            for (int x = -wide; x <= wide; x++)
            for (int z = -wide; z <= wide; z++)
            {
                var foot = new Vector3Int(c.x + x, c.y, c.z + z);
                if (!world.SolidAt(foot + Vector3Int.down) || world.BlockIn(foot) == Block.Water) return false;
                if (kind == Kind.Sandray && world.BlockIn(foot + Vector3Int.down) != Block.Sand) return false;
                for (int y = 0; y < 3; y++) if (world.SolidAt(foot + Vector3Int.up * y)) return false;
            }
            return true;
        }

        public Creature Spawn(Kind kind, Vector3 place)
        {
            Region region = world.RegionAt(place);
            CreatureModel model = ModelOf(kind, region, Random.Range(0, Varieties(kind, region)));
            ownLook.SetTexture("_BaseMap", CreatureModel.Palette());
            ownGlow.SetTexture("_BaseMap", CreatureModel.Palette());

            var body = new GameObject(kind.ToString()) { hideFlags = HideFlags.DontSave };
            body.transform.SetParent(transform, false);
            body.transform.position = place;
            Transform[] bones = model.Dress(body, ownLook, ownGlow);
            Creature c = kind switch
            {
                Kind.Puffling => body.AddComponent<Puffling>(),
                Kind.Mossback => body.AddComponent<Mossback>(),
                Kind.Glimmoth => body.AddComponent<Glimmoth>(),
                Kind.Frosthorn => body.AddComponent<Frosthorn>(),
                Kind.Sandray => body.AddComponent<Sandray>(),
                _ => body.AddComponent<Snuffer>(),
            };
            c.Begin(this, world, wick, bones);
            alive.Add((kind, c));
            return c;
        }

        static int Varieties(Kind kind, Region region) => kind == Kind.Puffling && region == Region.Puffwood ? 2 : 1;

        CreatureModel ModelOf(Kind kind, Region region, int variety)
        {
            int dress = kind == Kind.Puffling ? (int)region : kind == Kind.Mossback && region == Region.Emberwood ? 1 : 0;
            int key = (int)kind * 16 + variety * 8 + dress;
            if (models.TryGetValue(key, out CreatureModel model)) return model;
            models[key] = model = Shape(kind, region, variety);
            model.Prepare();
            return model;
        }

        static CreatureModel Shape(Kind kind, Region region, int variety)
        {
            Color cream = new Color(1f, 0.92f, 0.82f), leaf = new Color(0.30f, 0.74f, 0.70f);
            switch (kind)
            {
                case Kind.Mossback:
                    return region == Region.Emberwood ? Mossback.Model(new Color(0.93f, 0.50f, 0.31f), new Color(0.97f, 0.62f, 0.24f)) : Mossback.Model(new Color(0.27f, 0.70f, 0.70f), new Color(0.98f, 0.52f, 0.50f));
                case Kind.Glimmoth: return Glimmoth.Model(new Color(0.40f, 0.92f, 0.95f));
                case Kind.Frosthorn: return Frosthorn.Model();
                case Kind.Sandray: return Sandray.Model();
                case Kind.Snuffer: return Snuffer.Model();
            }
            switch (region)
            {
                case Region.Emberwood: return Puffling.Model(new Color(0.96f, 0.60f, 0.28f), cream, new Color(0.62f, 0.24f, 0.28f));
                case Region.Frostfell: return Puffling.Model(new Color(0.93f, 0.96f, 1f), new Color(0.76f, 0.86f, 1f), new Color(0.50f, 0.66f, 0.92f));
                case Region.Glowmere: return Puffling.Model(new Color(0.60f, 0.48f, 0.90f), new Color(0.86f, 0.80f, 1f), new Color(0.26f, 0.80f, 0.80f));
                default: return variety == 0 ? Puffling.Model(new Color(0.98f, 0.52f, 0.49f), cream, leaf) : Puffling.Model(new Color(1f, 0.78f, 0.40f), cream, new Color(0.96f, 0.50f, 0.42f));
            }
        }

        /// <summary>The player clicked. True when a creature within reach was in front of everything else.</summary>
        public bool Strike(Vector3 from, Vector3 direction, float far, float reach)
        {
            int best = -1;
            for (int i = 0; i < alive.Count; i++)
            {
                Vector3 to = alive[i].creature.Centre - from;
                float along = Vector3.Dot(to, direction), radius = alive[i].creature.HitRadius;
                if (along < 0f || along - radius > far || (to - direction * along).sqrMagnitude > radius * radius) continue;
                if (Vector3.Distance(alive[i].creature.Centre, wick.transform.position + Vector3.up) > reach + radius) continue;
                far = along - radius;
                best = i;
            }
            if (best < 0) return false;
            Creature c = alive[best].creature;
            wick.HoldLanternTo(c.Centre, true);
            if (c.Struck()) return true;
            alive.RemoveAt(best);
            Destroy(c.gameObject);
            return true;
        }

        public void Burst(Creature c, Color color) => effects.Scatter(c.Centre, color, 1.1f);
        public void Give(Block block) => tool.Collect(block);
    }
}
