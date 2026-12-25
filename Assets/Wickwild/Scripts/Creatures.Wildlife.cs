using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// The animals nobody sees. The land is divided into territories where families live. Far from Wick they are only
    /// records that get hungry, hunt, are hunted, have young and grow up, which costs almost nothing. When Wick comes near,
    /// the same animals step out from behind the trees.
    /// </summary>
    public partial class Creatures
    {
        const int Wide = 64;          // blocks along a territory
        const int Crowded = 26;       // no more young are born above this
        const float Slow = 3f;        // seconds between two moments in the life of a record

        class Territory { public Vector2Int Id; public float NextBirth; }

        readonly Dictionary<Vector2Int, Territory> land = new Dictionary<Vector2Int, Territory>();
        readonly List<Soul> souls = new List<Soul>();
        System.Random dice;
        int families, turn;
        float nextLand, nextKeep;

        /// <summary>For tests and curiosity: everyone alive, shown or not.</summary>
        public IReadOnlyList<Soul> Souls => souls;
        public int BornSoFar { get; private set; }
        public int EatenSoFar { get; private set; }
        public int StarvedSoFar { get; private set; }

        void StartWildlife()
        {
            dice = new System.Random(world.Endless ? world.GetHashCode() ^ System.Environment.TickCount : 7);
            if (most == 0) return;
            LoadFriends(world.SavedAnimals);
            // Every look that lives around here is made now, so nothing stutters later.
            foreach (Species s in Species.All) foreach (var (region, _) in s.Lives) if (region == Paths.RegionAt(wick.transform.position)) for (int v = 0; v < 2; v++) for (int m = 0; m < 2; m++) SkinOf(s, new Soul { Kind = s.Kind, Home = region, Variety = v, Male = m == 0 });
        }

        static Vector2Int TerritoryOf(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / Wide), Mathf.FloorToInt(p.z / Wide));

        /// <summary>One round: new land is settled, the hidden live on, and animals appear and leave.</summary>
        void LiveOn()
        {
            if (most == 0) return;
            Vector3 here = wick.transform.position;
            Vector2Int at = TerritoryOf(here);
            if (Time.time >= nextLand)
            {
                nextLand = Time.time + 1f;
                int reach = world.Endless ? 2 : 1;
                for (int x = -reach; x <= reach; x++)
                for (int z = -reach; z <= reach; z++)
                    if (!land.ContainsKey(at + new Vector2Int(x, z))) { SettleLand(at + new Vector2Int(x, z), here); x = z = 9; break; } // one a second
                Forgotten(at);
                if (Time.time >= nextKeep) { nextKeep = Time.time + 6f; world.KeepAnimals(SaveFriends(), false); }
            }
            for (int n = Mathf.Min(souls.Count, 12); n > 0; n--)
            {
                turn = (turn + 1) % souls.Count;
                Soul s = souls[turn];
                if (s.Shown == null) LiveHidden(s, Slow * Mathf.Max(1f, souls.Count / 120f));
                if (souls.Count == 0) break;
            }
            Births();
            Leave(here);
            int walking = 0;
            foreach (var one in alive) if (one.creature != null && !one.creature.Kind.Flies) walking++;
            // Those of the air need no ways and no legs, so they have their own number.
            if (walking < most || alive.Count - walking < most / 2) Appear(here, walking < most, alive.Count - walking < most / 2);
        }

        // ---------------------------------------------------------------- settling

        void SettleLand(Vector2Int id, Vector3 here)
        {
            var random = new System.Random(id.x * 73856093 ^ id.y * 19349663 ^ world.Seed);
            land[id] = new Territory { Id = id, NextBirth = Time.time + 120f + 200f * (float)random.NextDouble() };
            int groups = world.Endless ? 9 : 7;
            bool hunters = false;
            for (int g = 0, tries = 0; g < groups && tries < 90; tries++)
            {
                var spot = new Vector3((id.x + (float)random.NextDouble()) * Wide, here.y, (id.y + (float)random.NextDouble()) * Wide);
                if (!world.LandAt(spot.x, spot.z)) continue;
                Region region = Paths.RegionAt(spot);
                Species s = Pick(region, random, false);
                if (s == null) continue;
                bool hunts = s.Bite > 1f && s.Hunts.Length > 0;
                // One family of hunters to a territory, and none where every story begins.
                if (hunts && (hunters && s.Kind == Kind.Duskwolf || (new Vector2(spot.x, spot.z) - world.StartColumn).magnitude < (s.Kind == Kind.Duskwolf ? 45f : 18f))) continue;
                hunters |= s.Kind == Kind.Duskwolf;
                Family(s, region, spot, random);
                g++;
            }
            for (int g = 0, tries = 0; g < 4 && tries < 40; tries++)
            {
                var spot = new Vector3((id.x + (float)random.NextDouble()) * Wide, here.y, (id.y + (float)random.NextDouble()) * Wide);
                if (!world.LandAt(spot.x, spot.z) || !(Pick(Paths.RegionAt(spot), random, true) is Species s) || Towns.Barred(world, s, spot)) continue;
                Family(s, Paths.RegionAt(spot), spot, random);
                g++;
            }
            foreach (Species s in Species.All)
            {
                if (s.Rare <= 0f || random.NextDouble() > s.Rare) continue;
                for (int tries = 0; tries < 12; tries++)
                {
                    var spot = new Vector3((id.x + (float)random.NextDouble()) * Wide, here.y, (id.y + (float)random.NextDouble()) * Wide);
                    if (!world.LandAt(spot.x, spot.z) || Paths.RegionAt(spot) != s.Lives[0].region || souls.Exists(o => o.Kind == s.Kind && (new Vector2(o.Spot.x, o.Spot.z) - new Vector2(spot.x, spot.z)).magnitude < 80f)) continue;
                    Family(s, s.Lives[0].region, spot, random);
                    break;
                }
            }
        }

        static Species Pick(Region region, System.Random random, bool air)
        {
            float sum = 0f;
            foreach (Species s in Species.All) if (s.Flies == air) foreach (var (r, share) in s.Lives) if (r == region) sum += share;
            float luck = (float)random.NextDouble() * sum;
            foreach (Species s in Species.All) if (s.Flies == air) foreach (var (r, share) in s.Lives) if (r == region && share > 0f && (luck -= share) <= 0f) return s;
            return null;
        }

        void Family(Species s, Region region, Vector3 spot, System.Random random)
        {
            int id = ++families, size = random.Next(s.GroupLeast, s.GroupMost + 1);
            for (int i = 0; i < size; i++)
            {
                var place = spot + new Vector3((float)random.NextDouble() * 6f - 3f, 0f, (float)random.NextDouble() * 6f - 3f);
                Soul soul = Soul.Make(s, region, place, random, id);
                soul.Spot = spot;
                if (i == 0) soul.Male = true;
                else if (i == 1) soul.Male = false;
                if (i > 1 && random.NextDouble() < 0.4) { soul.Age = 0.15f + 0.5f * (float)random.NextDouble(); soul.Health *= 0.6f; }
                souls.Add(soul);
            }
        }

        /// <summary>Land far behind is forgotten; only friends are kept.</summary>
        void Forgotten(Vector2Int at)
        {
            Vector2Int? gone = null;
            foreach (Vector2Int id in land.Keys) if (Mathf.Max(Mathf.Abs(id.x - at.x), Mathf.Abs(id.y - at.y)) > 4) { gone = id; break; }
            if (gone == null) return;
            land.Remove(gone.Value);
            souls.RemoveAll(s => s.Shown == null && s.Trust < 0.3f && TerritoryOf(s.Place) == gone.Value);
        }

        // ---------------------------------------------------------------- living as a record

        void LiveHidden(Soul s, float seconds)
        {
            Species kind = Species.Of(s.Kind);
            bool night = DayNight.Night > 0.5f, asleep = kind.DayLife > 0.5f ? night : kind.DayLife < -0.5f && !night;
            s.Pass(kind, seconds, asleep, false);
            if (s.Thirst > 0.6f) s.Thirst = 0.1f;
            if (kind.Rare > 0f && s.Hunger > 0.75f) s.Hunger = 0.4f; // the great ones always find something
            if (asleep) return;
            // Goes about near its spot.
            Vector3 step = new Vector3((float)dice.NextDouble() - 0.5f, 0f, (float)dice.NextDouble() - 0.5f) * 5f + (s.Spot - s.Place) * 0.08f;
            step.y = 0f;
            if (Paths.RegionAt(s.Place + step) == s.Home && !Towns.Barred(world, Species.Of(s.Kind), s.Place + step) && world.LandAt(s.Place.x + step.x, s.Place.z + step.z)) s.Place += step;
            if (s.Hunger < 0.55f) return;
            if (kind.Rare > 0f) return;
            if (kind.Plants && (kind.Hunts.Length == 0 || kind.Flies || dice.NextDouble() < 0.5)) { s.Hunger = 0.12f; return; }
            if (kind.Hunts.Length == 0 || s.Young || kind.Wings == Wings.Bat) { if (kind.Flies || kind.Snuffs || s.Young) s.Hunger = 0.1f; return; }

            // A hunt, decided by luck: the weak are caught more often.
            Soul prey = null;
            float easiest = 0f;
            int around = 0;
            System.Array.Clear(common, 0, common.Length);
            foreach (Soul other in souls) if (other.Shown == null && new Vector2(other.Place.x - s.Place.x, other.Place.z - s.Place.z).sqrMagnitude < 3600f) common[(int)other.Kind]++;
            foreach (Soul other in souls)
            {
                if (other.Shown != null || other.Tame || System.Array.IndexOf(kind.Hunts, other.Kind) < 0) continue;
                float d = new Vector2(other.Place.x - s.Place.x, other.Place.z - s.Place.z).magnitude;
                if (d > 60f) continue;
                around++;
                float easy = (other.Young ? 1.6f : 1f) * (1.2f - d / 60f) * (0.5f + (float)dice.NextDouble()) * Mathf.Clamp01(common[(int)other.Kind] / 14f); // what is rare is hard to find
                if (easy > easiest) { easiest = easy; prey = other; }
            }
            // Where prey is rare it is hard to find, and hunters go hungry.
            if (prey == null || dice.NextDouble() > 0.3 * Mathf.Clamp01(around / 14f) * Mathf.Clamp01(common[(int)prey.Kind] / 14f))
            {
                if (s.Hunger < 0.98f) return;
                if (kind.Scavenges && dice.NextDouble() < 0.12) { s.Hunger = 0.6f; return; } // finds something small
                s.Health -= kind.Health * 0.03f;
                if (s.Health <= 0f && !s.Tame) { souls.Remove(s); StarvedSoFar++; }
                return;
            }
            souls.Remove(prey);
            EatenSoFar++;
            foreach (Soul friend in souls) if (friend.Family == s.Family) friend.Hunger = 0.05f;
        }

        void Births()
        {
            foreach (Territory t in land.Values)
            {
                if (Time.time < t.NextBirth) continue;
                t.NextBirth = Time.time + 70f + 70f * (float)dice.NextDouble(); // about a third of them are for the air
                int here = 0;
                System.Array.Clear(kin, 0, kin.Length);
                int flying = 0;
                foreach (Soul s in souls) if (TerritoryOf(s.Place) == t.Id) { if (Species.Of(s.Kind).Flies) flying++; else here++; kin[(int)s.Kind]++; }
                bool air = dice.NextDouble() < 0.35;
                if (air) here = flying + 6; // the air fills up on its own
                if (here < 5)
                {
                    // Too empty: others move in.
                    var spot = new Vector3((t.Id.x + 0.2f + 0.6f * (float)dice.NextDouble()) * Wide, 0f, (t.Id.y + 0.2f + 0.6f * (float)dice.NextDouble()) * Wide);
                    if (world.LandAt(spot.x, spot.z) && Pick(Paths.RegionAt(spot), dice, false) is Species s && s.Hunts.Length == 0) Family(s, Paths.RegionAt(spot), spot, dice);
                    return;
                }
                if (here >= Crowded) return;
                // Those with the most room to grow have young first.
                Soul mother = null;
                float most = 0f;
                foreach (Soul s in souls)
                {
                    if (s.Male || s.Young || s.Hunger > 0.7f || TerritoryOf(s.Place) != t.Id) continue;
                    Species own = Species.Of(s.Kind);
                    if (own.Flies != air) continue;
                    // Hunters stay few, or they would eat the land empty.
                    float room = (1f - kin[(int)s.Kind] / (own.GroupMost * (own.Hunts.Length > 0 && own.Bite > 1f ? 0.8f : 2f))) * own.Litter * (0.6f + 0.8f * (float)dice.NextDouble());
                    if (room <= most) continue;
                    bool father = false;
                    foreach (Soul o in souls) if (o.Kind == s.Kind && o.Male && !o.Young && TerritoryOf(o.Place) == t.Id) { father = true; break; }
                    if (!father) continue;
                    most = room;
                    mother = s;
                }
                if (mother == null) return;
                Species kind = Species.Of(mother.Kind);
                for (int n = dice.Next(1, kind.Litter + 1); n > 0; n--)
                {
                    Soul child = Soul.Make(kind, mother.Home, mother.Place, dice, mother.Family);
                    child.Age = 0f;
                    child.Health *= 0.5f;
                    child.Spot = mother.Spot;
                    child.Trust = Mathf.Max(0f, mother.Trust * 0.5f);
                    souls.Add(child);
                    BornSoFar++;
                }
                return;
            }
        }
        readonly int[] common = new int[System.Enum.GetValues(typeof(Kind)).Length];
        readonly int[] kin = new int[System.Enum.GetValues(typeof(Kind)).Length];

        /// <summary>An animal died where Wick can see it.</summary>
        public void Fell(Creature c)
        {
            souls.Remove(c.Soul);
            EatenSoFar++;
            MakeNoise(c.transform.position, 0.8f, 4f, true);
        }

        /// <summary>What was left of it is gone.</summary>
        public void Bury(Creature c)
        {
            int i = alive.FindIndex(a => a.creature == c);
            if (i >= 0) alive.RemoveAt(i);
            effects.Scatter(c.transform.position + Vector3.up * 0.3f, new Color(0.72f, 0.64f, 0.86f), 0.6f);
            Destroy(c.gameObject);
        }

        // ---------------------------------------------------------------- coming and going

        bool InView(Vector3 p)
        {
            Camera eye = Camera.main;
            if (eye == null) return false;
            Vector3 v = eye.WorldToViewportPoint(p + Vector3.up * 0.6f);
            return v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
        }

        void Leave(Vector3 here)
        {
            for (int i = alive.Count - 1; i >= 0; i--)
            {
                Creature c = alive[i].creature;
                if (c == null) { alive.RemoveAt(i); continue; }
                float away = Vector3.Distance(c.transform.position, here);
                bool sunUp = c.Kind.DayLife > 0.5f && c.Kind.Flies ? DayNight.Night > 0.7f : DayNight.Night < 0.25f && (c.Kind.Wings == Wings.Bat || c.Kind.Snuffs && world.TopOf(world.CellAt(c.transform.position).x, world.CellAt(c.transform.position).z) <= c.transform.position.y + 4f);
                if (sunUp && (away > 14f || !InView(c.transform.position))) { Hide(i); if (!souls.Contains(c.Soul)) continue; continue; }
                if (away < (c.Kind.Wings == Wings.Dragon ? 170f : Forget) && c.transform.position.y > here.y - 60f) continue;
                if (c.Dead) { Destroy(c.gameObject); alive.RemoveAt(i); }
                else Hide(i);
            }
        }

        void Appear(Vector3 here, bool ground, bool air)
        {
            if (world.Endless && dice.NextDouble() < 0.12) CaveSnuffer(here);
            int start = souls.Count == 0 ? 0 : dice.Next(souls.Count);
            for (int n = 0; n < souls.Count; n++)
            {
                Soul s = souls[(start + n) % souls.Count];
                if (s.Shown != null) continue;
                float away = new Vector2(s.Place.x - here.x, s.Place.z - here.z).magnitude;
                Species kind = Species.Of(s.Kind);
                if (!(kind.Flies ? air || kind.Rare > 0f : ground)) continue;
                bool dragon = kind.Wings == Wings.Dragon;
                if (away > (dragon ? 125f : Furthest) || away < Nearest) continue;
                if ((kind.Wings == Wings.Bat || kind.Snuffs) && DayNight.Night < 0.45f || kind.Flies && kind.DayLife > 0.5f && DayNight.Night > 0.5f) continue;
                if (dragon)
                {
                    var sky = new Vector3(s.Place.x, world.GroundHeight(s.Place.x, s.Place.z) + 34f, s.Place.z);
                    if (sky.y < 0f || away < 90f && InView(sky)) continue;
                    Show(s, sky);
                    return;
                }
                if (!FindRoom(s, kind, out Vector3 place)) continue;
                if (Vector3.Distance(place, here) < Nearest * 0.8f || Vector3.Distance(place, here) < 34f && InView(place) && Time.time > 4f && Paths.Clear(Camera.main.transform.position, place + Vector3.up)) continue;
                Show(s, place);
                return;
            }
        }

        bool FindRoom(Soul s, Species kind, out Vector3 place)
        {
            place = default;
            for (int go = 0; go < 14; go++)
            {
                float far = go * 0.7f;
                var at = s.Place + new Vector3(((float)dice.NextDouble() - 0.5f) * 2f * far, 0f, ((float)dice.NextDouble() - 0.5f) * 2f * far);
                if (!world.KnownAt(at) || Paths.RegionAt(at) != s.Home || Towns.Barred(world, Species.Of(s.Kind), at)) continue;
                Vector3Int c = world.CellAt(at);
                c.y = world.TopOf(c.x, c.z);
                if (c.y <= 0 || !Room(c, s.Kind)) continue;
                place = world.CellCenter(c) + Vector3.down * 0.5f + (kind.Sand ? Vector3.down * 5f : kind.Wings == Wings.Flutter ? Vector3.up : kind.Wings > Wings.Bat ? Vector3.up * 13f : kind.Flies ? Vector3.up * 3f : Vector3.zero);
                s.Spot = new Vector3(s.Spot.x, place.y, s.Spot.z);
                return true;
            }
            return false;
        }

        /// <summary>The dark of the caves always has eyes.</summary>
        void CaveSnuffer(Vector3 here)
        {
            int there = 0;
            foreach (var one in alive) if (one.kind == Kind.Snuffer) there++;
            if (there >= 2) return;
            float angle = (float)dice.NextDouble() * Mathf.PI * 2f, away = 9f + 15f * (float)dice.NextDouble();
            var at = new Vector3(here.x + Mathf.Sin(angle) * away, here.y, here.z + Mathf.Cos(angle) * away);
            if (!world.ReadyAt(at)) return;
            Vector3Int c = world.CellAt(at);
            int top = world.TopOf(c.x, c.z);
            for (c.y += dice.Next(-9, 9); c.y > 1 && !world.SolidAt(c + Vector3Int.down); c.y--) { }
            if (c.y > top - 6 || c.y < 2 || !Room(c, Kind.Snuffer)) return;
            Vector3 place = world.CellCenter(c) + Vector3.down * 0.5f;
            if (!InView(place)) Spawn(Kind.Snuffer, place);
        }

        // ---------------------------------------------------------------- friends are saved with the world

        public byte[] SaveFriends()
        {
            using var memory = new MemoryStream();
            using var file = new BinaryWriter(memory);
            List<Soul> known = souls.FindAll(s => s.Trust >= 0.3f);
            file.Write((byte)1);
            file.Write(known.Count);
            foreach (Soul s in known)
            {
                file.Write((byte)s.Kind); file.Write(s.Male); file.Write((byte)s.Variety); file.Write(s.Family); file.Write((byte)s.Home);
                foreach (float f in new[] { s.Grown, s.Age, s.Bold, s.Curious, s.Social, s.Lazy, s.Fierce, s.Hunger, s.Thirst, s.Tired, s.Health, s.Trust, s.Place.x, s.Place.y, s.Place.z, s.Spot.x, s.Spot.y, s.Spot.z }) file.Write(f);
            }
            file.Flush();
            return memory.ToArray();
        }

        void LoadFriends(byte[] data)
        {
            if (data == null || data.Length < 5) return;
            try
            {
                using var file = new BinaryReader(new MemoryStream(data));
                if (file.ReadByte() != 1) return;
                for (int n = file.ReadInt32(); n > 0; n--)
                {
                    var s = new Soul { Kind = (Kind)file.ReadByte(), Male = file.ReadBoolean(), Variety = file.ReadByte(), Family = -1000 - file.ReadInt32(), Home = (Region)file.ReadByte() };
                    float F() => file.ReadSingle();
                    s.Grown = F(); s.Age = F(); s.Bold = F(); s.Curious = F(); s.Social = F(); s.Lazy = F(); s.Fierce = F(); s.Hunger = F(); s.Thirst = F(); s.Tired = F(); s.Health = F(); s.Trust = F();
                    s.Place = new Vector3(F(), F(), F());
                    s.Spot = new Vector3(F(), F(), F());
                    souls.Add(s);
                }
            }
            catch (IOException e) { Debug.LogWarning("Animal friends could not be read: " + e.Message); }
        }
    }
}
