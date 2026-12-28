using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Wickwild
{
    /// <summary>Raids of bandits, and what happens to those who fall.</summary>
    public partial class TownLife
    {
        public Vector3 RaidFrom { get; private set; }
        public int Escaped, Beaten, WickHelped;
        float raidUntil;
        bool raided;
        int raidDay = -1;
        public bool RaidOver => Time.time > raidUntil;
        public bool RaidOn { get; private set; }

        /// <summary>The nearest one to fight. Those who fight back come first.</summary>
        public Person FoeOf(Person who, float far)
        {
            Person best = null;
            float least = far;
            bool hostile = who.Hostile;
            foreach (Person p in All)
            {
                if (p == who || p.Gone || p.Now == Person.State.Down || p.Hostile == hostile || p.Job == Job.Child || p.Now == Person.State.Sleep) continue;
                float d = Vector3.Distance(p.Place, who.Place) + (hostile && !p.Fights ? 3f : 0f);
                if (d < least) { least = d; best = p; }
            }
            return best;
        }

        /// <summary>Somebody who lies on the ground and whom nobody helps yet.</summary>
        public Person Patient(Person who)
        {
            if (fallen == 0) return null;
            foreach (Person p in All)
            {
                if (p == who || p.Now != Person.State.Down || p.Gone || p.Hostile || p.Helper != null || (p.Place - who.Place).sqrMagnitude > 45f * 45f) continue;
                Person foe = RaidOn ? FoeOf(p, 8f) : null;
                if (foe == null) return p;
            }
            return null;
        }
        int fallen;

        public void Fell(Person p)
        {
            if (p.Raider) { Beaten++; if (p.ByWick) { WickHelped++; Purse.Add(3 + p.Coins / 2); } return; }
            if (Bandits) { if (p.ByWick) Purse.Add(4 + (p.Index * 7 % 6)); return; }
            foreach (Person q in p.Family) if (!q.Gone) Say(q, $"{p.Called}! No!", 3f);
        }

        /// <summary>Is there a camp of bandits near enough to come from?</summary>
        bool CampNear()
        {
            int2 home = (int2)math.floor((float2)Town.Middle / LandShape.TownCell);
            for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++) { Town t = LandProbe.TownIn(home + new int2(x, z), world.Seed); if (t.Kind == 1 && t.Seed % 3 != 0) return true; }
            return false;
        }

        public bool StartRaid(int count = 0)
        {
            if (Work == null || RaidOn || All.Count == 0) return false;
            if (count == 0) count = Town.Kind == 2 ? 3 : Town.Kind == 3 ? 5 : 7;
            var chance = new System.Random((int)(Town.Seed & 0xffffff) ^ (int)(DayNight.Days * 97));
            Vector3 middle = new Vector3(Town.Middle.x + 0.5f, Town.Level, Town.Middle.y + 0.5f);
            bool found = false;
            for (int i = 0, side = chance.Next(4); i < 4 && !found; i++, side++)
            {
                Vector3 d = Quaternion.Euler(0f, 90f * side, 0f) * Vector3.forward;
                RaidFrom = middle + d * (Town.Radius - 2f);
                found = Ways.Open(RaidFrom) || Ways.Somewhere(chance, RaidFrom, 5f, out _);
                if (!Ways.Open(RaidFrom) && Ways.Somewhere(chance, RaidFrom, 5f, out Vector3 other)) RaidFrom = other;
            }
            if (!found) return false;
            System.Random own = luck;
            luck = chance; // strangers do not change who lives here
            for (int i = 0; i < count; i++)
            {
                Person p = Born(i == 0 && count > 4 ? Job.Chief : Job.Bandit, 0, "", 0);
                p.Index = 5000 + i;
                p.Raider = true;
                p.Begin(this, chance.Next(), root, fine);
                p.Wakeful(Hour);
                p.Health = p.MostHealth;
                p.Coins = 2 + chance.Next(5);
                p.Place = RaidFrom + Quaternion.Euler(0f, i * 73f, 0f) * Vector3.forward * (0.5f + 0.25f * i);
                if (!Ways.Open(p.Place)) p.Place = RaidFrom;
                All.Add(p);
            }
            luck = own;
            RaidOn = true;
            raidUntil = Time.time + 150f;
            Escaped = Beaten = WickHelped = 0;
            LawPanel.Tell($"Bandits attack {Name}!", 4f);
            return true;
        }

        void Dangers()
        {
            fallen = 0;
            int robbers = 0;
            foreach (Person p in All)
            {
                if (p.Now == Person.State.Down && !p.Hostile) fallen++;
                if (p.Raider && !p.Gone && p.Now != Person.State.Down) robbers++;
            }
            if (RaidOn && robbers == 0)
            {
                RaidOn = false;
                LawPanel.Tell(Escaped == 0 ? $"{Name} has beaten the bandits!" : $"The bandits are gone. {Escaped} got away with goods.", 4.5f);
                if (WickHelped > 0)
                {
                    int thanks = Work.Robbed(8 * WickHelped, Entry.Guards);
                    if (thanks > 0) Purse.Add(thanks);
                    foreach (Person p in All) if (!p.Raider) p.Think(p.Opinion + 0.08f * Mathf.Min(4, WickHelped), true);
                }
            }
            // Now and then they come: in the evening or in the middle of the day. Small places are easier.
            int today = (int)DayNight.Days;
            if (RaidOn || raidDay == today || Work == null || Town.Kind < 2) return;
            uint roll = math.hash(new int3(today, (int)(Town.Seed & 0xfffff), 77));
            float when = (roll & 1) == 0 ? 20.5f : 14f;
            if (Hour < when || Hour > when + 1.5f) return;
            raidDay = today;
            if ((roll >> 8) % 100 < (Town.Kind == 2 ? 35 : Town.Kind == 3 ? 22 : 12) && CampNear()) StartRaid();
        }

        /// <summary>Beasts bite whoever is too slow.</summary>
        void Bites()
        {
            if (Beast == null || Beast.Dead || Beast.Kind.Flies && Beast.Centre.y > Town.Level + 2.5f || Time.time < nextBite) return;
            foreach (Person p in All)
            {
                if (p.Job == Job.Child || p.Now == Person.State.Sleep || p.Now == Person.State.Down) continue;
                if ((p.Place - Beast.Ground).sqrMagnitude > (1.6f + Beast.HitRadius) * (1.6f + Beast.HitRadius)) continue;
                nextBite = Time.time + 1.7f;
                p.Harm(5f, Beast.Centre);
                return;
            }
        }
        float nextBite;
    }
}
