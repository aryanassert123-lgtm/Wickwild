using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>How the things in a town are put together. The front of everything faces +x.</summary>
    public static class TownDesigns
    {
        public const float M = 3f; // one piece of a house is three blocks wide and high
        static readonly Color32 White = new Color32(255, 255, 255, 255), StoneFar = new Color32(176, 184, 222, 255), TimberFar = new Color32(150, 88, 64, 255), CastleFar = new Color32(240, 200, 164, 255);

        /// <summary>Collects the simple shapes of a design while it is made.</summary>
        class Plan
        {
            public readonly TownDesign Design = new TownDesign();
            public readonly List<(Vector3 at, Vector3 size, Color32 tint)> Far = new List<(Vector3, Vector3, Color32)>();
            public readonly List<(Vector3 foot, float wide, float deep, float high, Color32 tint, bool point)> Roofs = new List<(Vector3, float, float, float, Color32, bool)>();
            public readonly List<(Vector3 at, Vector3 size)> Solid = new List<(Vector3, Vector3)>();

            /// <summary>Something to bump into. grid: the blocks and animals know about it too.</summary>
            public void Wall(Vector3 at, Vector3 size, bool grid = true)
            {
                Solid.Add((at, size));
                if (grid) Design.Walls.Add(new Bounds(at, size));
            }
            public void Block(Vector3 at, Vector3 size, Color32 tint) { Wall(at, size); Far.Add((at, size, tint)); }

            public TownDesign Finish(TownLook look, bool roofSolid = true)
            {
                var forge = new TownForge { Look = look };
                var all = new Bounds();
                foreach (var (at, size, tint) in Far) { forge.Box(at, size, tint, false); all.Encapsulate(new Bounds(at, size)); }
                foreach (var r in Roofs) forge.Roof(r.foot, r.wide, r.deep, r.high, r.tint, r.point, false);
                Design.Far = forge.Finish("Far");
                foreach (var (at, size) in Solid) { forge.Box(at, size, White); all.Encapsulate(new Bounds(at, size)); }
                if (roofSolid) foreach (var r in Roofs) forge.Roof(r.foot, r.wide, r.deep, r.high, White, r.point, true);
                if (Solid.Count > 0 || Roofs.Count > 0 && roofSolid) Design.Solid = forge.FinishSolid("Solid");
                Design.Base = all;
                Design.Reach = new Vector2(Mathf.Max(-all.min.x, all.max.x), Mathf.Max(-all.min.z, all.max.z)).magnitude + 1f;
                return Design;
            }
        }

        static Color32 Tone(Color c, float by) { c *= by; c.a = 1f; return c; }

        // ---------------------------------------------------------------- houses

        /// <summary>Two rooms deep and two to four long. No two seeds give the same house.</summary>
        public static TownDesign House(uint seed, TownLook look, int length, int floors, string use = "")
        {
            var luck = new System.Random((int)(seed & 0x7fffffff));
            bool R(double chance) => luck.NextDouble() < chance;
            bool second = R(0.35), high = R(floors > 1 ? 0.6 : 0.35), timberUp = R(0.65), timberDown = R(0.3);
            int door = luck.Next(length), dormer = R(0.6) ? luck.Next(length) : -1, chimney = luck.Next(length), look2 = luck.Next();
            bool stairs = floors > 1 && length > 2;
            var plan = new Plan();
            float half = length * M * 0.5f, roof = floors * M;
            Color32 roofTint = Tone(second ? look.RoofB : look.RoofA, 0.92f);
            float Z(int z) => (z - (length - 1) * 0.5f) * M;
            plan.Design.Door = new Vector3(M, 0f, Z(door));

            for (int s = 0; s < floors; s++)
            {
                bool timber = s == 0 ? timberDown : timberUp;
                plan.Far.Add((new Vector3(0f, (s + 0.5f) * M, 0f), new Vector3(M * 2f, M, length * M), timber ? TimberFar : Tone(look.Stone, 0.86f)));
                float y = (s + 0.5f) * M;
                plan.Wall(new Vector3(-M + 0.15f, y, 0f), new Vector3(0.3f, M, length * M));
                foreach (int side in new[] { -1, 1 }) plan.Wall(new Vector3(0f, y, side * (half - 0.15f)), new Vector3(M * 2f, M, 0.3f));
                if (s > 0) plan.Wall(new Vector3(M - 0.15f, y, 0f), new Vector3(0.3f, M, length * M));
                else
                {
                    float gap = Z(door), open = 0.75f; // half of the doorway
                    float left = gap - open + half, right = half - gap - open;
                    plan.Wall(new Vector3(M - 0.15f, y, -half + left * 0.5f), new Vector3(0.3f, M, left));
                    plan.Wall(new Vector3(M - 0.15f, y, half - right * 0.5f), new Vector3(0.3f, M, right));
                    plan.Wall(new Vector3(M - 0.15f, 2.6f, gap), new Vector3(0.3f, 0.8f, open * 2f), false);
                }
                for (int x = 0; x < 2; x++)
                for (int z = 0; z < length; z++)
                {
                    if (s == 0) plan.Wall(new Vector3((x - 0.5f) * M, 0.04f, Z(z)), new Vector3(M, 0.1f, M), false);
                    else if (!(stairs && x == 0 && z == 1)) plan.Wall(new Vector3((x - 0.5f) * M, s * M + 0.05f, Z(z)), new Vector3(M, 0.16f, M), false);
                }
                if (stairs && s + 1 < floors)
                    for (int i = 0; i < 6; i++) plan.Wall(new Vector3(-0.5f * M, s * M + 0.25f + i * 0.25f, Z(1) + (i - 2.5f) * 0.5f), new Vector3(1.9f, 0.5f + i * 0.5f, 0.5f), false);
            }
            // Windows can be seen from far away, and at night they are lit.
            for (int s = 0; s < floors; s++)
            for (int z = 0; z < length; z++)
            foreach (int side in new[] { -1, 1 })
                if (!(s == 0 && side > 0 && z == door) && ((seed >> (s * 5 + z * 2 + side + 1)) & 3) != 0)
                    plan.Far.Add((new Vector3(side * (M + 0.02f), (s + 0.55f) * M, Z(z)), new Vector3(0.12f, 1.1f, 1.0f), new Color32(92, 104, 158, TownForge.Window)));
            plan.Far.Add((new Vector3(M + 0.02f, 1.1f, Z(door)), new Vector3(0.12f, 2.2f, 1.3f), new Color32(92, 56, 48, 255)));
            float up = high ? 3.3f : 1.85f;
            plan.Roofs.Add((new Vector3(0f, roof, 0f), M * 2f + 0.3f, length * M + 0.2f, up, roofTint, false));

            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Second = second;
                var r = new System.Random(look2);
                string Window(bool timber)
                {
                    double d = r.NextDouble();
                    string kind = d < 0.36 ? "window-shutters" : d < 0.62 ? "window-glass" : d < 0.74 ? "window-round" : d < 0.88 ? "detail-cross" : "detail-diagonal";
                    return (timber ? "f/wall-wood-" : "f/wall-") + kind;
                }
                void Side(int s, float x, float z, int turn, bool timber, double windows)
                {
                    bool seen = r.NextDouble() < windows;
                    string piece = seen ? Window(timber) : timber ? "f/wall-wood" : "f/wall";
                    var at = new Vector3(x, s * M, z);
                    f.Add(piece, at, turn, M);
                    if (!piece.Contains("window")) return;
                    // A pane behind the opening: sky by day, candle light at night.
                    Vector3 pane = at + Quaternion.Euler(0f, 90f * turn, 0f) * new Vector3(0.43f * M, 0.5f * M, 0f);
                    bool along = (turn & 1) == 0;
                    f.Box(pane, new Vector3(along ? 0.05f : 1.35f, 1.35f, along ? 1.35f : 0.05f), new Color32(112, 138, 190, TownForge.Window));
                }
                for (int s = 0; s < floors; s++)
                {
                    bool timber = s == 0 ? timberDown : timberUp;
                    for (int z = 0; z < length; z++)
                    {
                        Side(s, -0.5f * M, Z(z), 2, timber, 0.6);
                        if (s == 0 && z == door) f.Add(timber ? "f/wall-wood-doorway-square" : "f/wall-doorway-square", new Vector3(0.5f * M, 0f, Z(z)), 0, M);
                        else Side(s, 0.5f * M, Z(z), 0, timber, 0.75);
                    }
                    for (int x = 0; x < 2; x++)
                    {
                        Side(s, (x - 0.5f) * M, Z(length - 1), 3, timber, 0.4);
                        Side(s, (x - 0.5f) * M, Z(0), 1, timber, 0.4);
                    }
                    for (int x = 0; x < 2; x++)
                    for (int z = 0; z < length; z++)
                        if (s == 0 || !(stairs && x == 0 && z == 1)) f.Add("f/planks", new Vector3((x - 0.5f) * M, s * M - 0.06f, Z(z)), 0, M);
                    if (stairs && s + 1 < floors) f.Add("f/stairs-wide-wood", new Vector3(-0.5f * M, s * M, Z(1)), 3, M);
                }
                string kind2 = high ? "f/roof-high" : "f/roof";
                for (int z = 0; z < length; z++)
                {
                    bool last = z == length - 1, first = z == 0;
                    f.Add(first ? kind2 + "-right" : last ? kind2 + "-left" : kind2, new Vector3(-0.5f * M, roof, Z(z)), 0, M);
                    f.Add(first ? kind2 + "-left" : last ? kind2 + "-right" : z == dormer ? kind2 + "-window" : kind2, new Vector3(0.5f * M, roof, Z(z)), 2, M);
                }
                f.Add("f/chimney", new Vector3(-0.55f * M, roof + (high ? 0.6f : 0f), Z(chimney)), 2, M);
                f.Add("f/overhang", new Vector3(M * 0.5f + M * 0.36f, -0.1f, Z(door)), 0, M);
                // ---- inside
                float end = Z(door == 0 ? length - 1 : 0) * 0.85f, way = door == 0 ? -1f : 1f;
                if (use != "")
                {
                    // Houses for everybody have a banner on both sides of the door.
                    foreach (int side in new[] { -1, 1 }) f.Add(use is "hall" or "barracks" ? "f/banner-red" : "f/banner-green", new Vector3(M + 0.05f, 0.4f, Z(door) + side * 1.35f), 0, 2.4f);
                    f.Add("f/lantern", new Vector3(-2.2f, 0.1f, end), 0, 0.8f);
                }
                if (use == "hall")
                {
                    f.Add("s/workbench", new Vector3(0.6f, 0.1f, end), 1, 3f);
                    f.Add("t/blueprint_stacked", new Vector3(0.6f, 1.02f, end), 0, 1f);
                    foreach (float x in new[] { -0.9f, 0.2f, 1.3f }) f.Add("s/chest", new Vector3(x, 0.1f, -way * -0.1f + (door == 0 ? half - 0.7f : -half + 0.7f)), door == 0 ? 2 : 0, 2.6f);
                    return;
                }
                if (use == "inn" || use == "chapel")
                {
                    if (use == "inn") foreach (float x in new[] { -0.6f, 0.4f, 1.4f }) f.Add("s/barrel", new Vector3(x, 0.1f, door == 0 ? half - 0.7f : -half + 0.7f), 0, 3f);
                    else foreach (float x in new[] { -0.2f, 1.2f }) f.Add("f/stall-bench", new Vector3(x, 0.1f, end), 1, 2.2f);
                    return;
                }
                if (use == "barracks")
                {
                    foreach (float x in new[] { -2.1f, -1.0f, 0.1f }) f.Add("s/bedroll", new Vector3(x, 0.12f, end), 0, 3.4f);
                    f.Add("s/chest", new Vector3(1.4f, 0.1f, door == 0 ? half - 0.7f : -half + 0.7f), door == 0 ? 2 : 0, 2.8f);
                    // Two posts to strike at stand in the yard.
                    foreach (int side in new[] { -1, 1 })
                    {
                        f.Box(new Vector3(6.1f, 0.85f, side * 1.4f), new Vector3(0.18f, 1.7f, 0.18f), Posts);
                        f.Box(new Vector3(6.1f, 1.15f, side * 1.4f), new Vector3(0.42f, 0.75f, 0.42f), new Color32(222, 178, 110, 255));
                        f.Box(new Vector3(6.1f, 1.3f, side * 1.4f), new Vector3(0.14f, 0.14f, 1.1f), Posts);
                    }
                    return;
                }
                f.Add("f/stall", new Vector3(0.7f, 0.1f, Z(door == 0 ? length - 1 : 0) * 0.85f), 1, 1.9f);
                f.Add("f/stall-stool", new Vector3(0.9f, 0.1f, Z(door == 0 ? length - 1 : 0) * 0.85f + (door == 0 ? -1.1f : 1.1f)), r.Next(4), 1.7f);
                f.Add("s/chest", new Vector3(-2.2f, 0.1f, Z(length - 1) + 0.6f), 0, 3f);
                f.Add("s/barrel", new Vector3(2.1f, 0.1f, half - 0.8f), 0, 3f);
                foreach (float x in new[] { -1.9f, -0.7f }) f.Add("s/bedroll", new Vector3(x, 0.22f, Z(0) + 0.1f), 0, 3.4f);
            };
            return plan.Finish(look);
        }

        public static TownDesign Windmill(TownLook look)
        {
            var plan = new Plan();
            plan.Block(new Vector3(0f, 4.5f, 0f), new Vector3(6f, 9f, 6f), TimberFar);
            plan.Roofs.Add((new Vector3(0f, 9f, 0f), 6.3f, 6.3f, 3.3f, Tone(look.RoofA, 0.92f), true));
            plan.Design.Wheel = new Vector3(3.75f, 8.2f, 0f);
            plan.Design.Draw = f =>
            {
                f.Look = look;
                for (int s = 0; s < 3; s++)
                for (int i = 0; i < 2; i++)
                {
                    float a = (i - 0.5f) * M;
                    string wall = s == 0 ? "f/wall" : i == 0 ? "f/wall-wood-detail-diagonal" : "f/wall-wood";
                    f.Add(s == 0 && i == 0 ? "f/wall-doorway-round" : wall, new Vector3(0.5f * M, s * M, a), 0, M);
                    f.Add(wall, new Vector3(-0.5f * M, s * M, a), 2, M);
                    f.Add(wall, new Vector3(a, s * M, 0.5f * M), 3, M);
                    f.Add(wall, new Vector3(a, s * M, -0.5f * M), 1, M);
                }
                f.Add("f/roof-high-corner", new Vector3(-0.5f * M, 9f, -0.5f * M), 0, M);
                f.Add("f/roof-high-corner", new Vector3(-0.5f * M, 9f, 0.5f * M), 1, M);
                f.Add("f/roof-high-corner", new Vector3(0.5f * M, 9f, 0.5f * M), 2, M);
                f.Add("f/roof-high-corner", new Vector3(0.5f * M, 9f, -0.5f * M), 3, M);
                f.Box(new Vector3(3.3f, 8.2f, 0f), new Vector3(1.0f, 0.5f, 0.5f), TimberFar);
            };
            return plan.Finish(look);
        }

        public static Mesh Sails(TownLook look)
        {
            var f = new TownForge { Look = look };
            f.Add("f/windmill", Vector3.zero, 0, 3.1f);
            return f.Finish("Sails");
        }

        // ---------------------------------------------------------------- walls and castles

        /// <summary>Twelve blocks of city wall. It runs along z, and one can walk on top.</summary>
        public static TownDesign WallRun(TownLook look, bool stairs, bool banner)
        {
            var plan = new Plan();
            Color32 tint = Tone(look.Castle, 0.95f);
            plan.Block(new Vector3(0f, 2.44f, 0f), new Vector3(3.9f, 4.88f, 12f), tint);
            foreach (int side in new[] { -1, 1 }) plan.Wall(new Vector3(side * 1.75f, 5.05f, 0f), new Vector3(0.45f, 0.4f, 12f), false);
            if (stairs) for (int i = 0; i < 10; i++) plan.Wall(new Vector3(-3.7f, 0.25f + i * 0.25f, -2.25f + i * 0.5f), new Vector3(3.5f, 0.5f + i * 0.5f, 0.5f), false); // as wide as they look
            plan.Design.Draw = f =>
            {
                f.Look = look;
                for (int i = -1; i <= 1; i++) f.Add("c/wall", new Vector3(0f, 0f, i * 4f), 0, 4f);
                if (stairs) f.Add("f/stairs-wide-stone", new Vector3(-2.9f, 0f, 0f), 3, 5f);
                if (banner) f.Add("c/flag-banner-long", new Vector3(2.02f, 0.4f, 0f), 0, 4f);
            };
            return plan.Finish(look);
        }

        /// <summary>Four blocks of wall, where twelve are too many.</summary>
        public static TownDesign WallPiece(TownLook look)
        {
            var plan = new Plan();
            plan.Block(new Vector3(0f, 2.44f, 0f), new Vector3(3.9f, 4.88f, 4f), Tone(look.Castle, 0.95f));
            foreach (int side in new[] { -1, 1 }) plan.Wall(new Vector3(side * 1.75f, 5.05f, 0f), new Vector3(0.45f, 0.4f, 4f), false);
            plan.Design.Draw = f => { f.Look = look; f.Add("c/wall", Vector3.zero, 0, 4f); };
            return plan.Finish(look);
        }

        /// <summary>Three rows of earth with plants on them. Farmers stand between the rows.</summary>
        public static TownDesign Field(TownLook look, bool second)
        {
            var plan = new Plan();
            Color32 earth = new Color32(122, 78, 66, 255), path = new Color32(94, 60, 58, 255);
            plan.Far.Add((new Vector3(0f, 0.03f, 0f), new Vector3(5.6f, 0.06f, 5.8f), path));
            for (int i = -1; i <= 1; i++)
            {
                plan.Far.Add((new Vector3(i * 1.9f, 0.12f, 0f), new Vector3(0.8f, 0.24f, 5.2f), earth));
            }
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Second = second;
                f.Box(new Vector3(0f, 0.03f, 0f), new Vector3(5.6f, 0.06f, 5.8f), path);
                for (int i = -1; i <= 1; i++)
                {
                    f.Box(new Vector3(i * 1.9f, 0.12f, 0f), new Vector3(0.8f, 0.24f, 5.2f), earth);
                }
            };
            return plan.Finish(look);
        }

        public static TownDesign Tower(TownLook look, int floors, float size, bool second)
        {
            var plan = new Plan();
            float high = (floors + 1) * 1.01f * size;
            plan.Block(new Vector3(0f, high * 0.5f, 0f), new Vector3(size * 0.97f, high, size * 0.97f), Tone(look.Castle, 0.95f));
            plan.Roofs.Add((new Vector3(0f, high + 0.3f * size, 0f), size, size, size * 1.05f, Tone(second ? look.RoofB : look.RoofA, 0.92f), true));
            plan.Far.Add((new Vector3(0f, high + 0.15f * size, 0f), new Vector3(size, 0.3f * size, size), Tone(look.Castle, 0.9f)));
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Second = second;
                f.Add("c/tower-square-base", Vector3.zero, 0, size);
                for (int i = 1; i <= floors; i++) f.Add(i == floors ? "c/tower-square-mid-windows" : "c/tower-square-mid", new Vector3(0f, i * 1.01f * size, 0f), 0, size);
                f.Add("c/tower-square-top-roof-high", new Vector3(0f, high, 0f), 0, size);
                f.Add("c/flag-pennant", new Vector3(0f, high + 1.3f * size, 0f), 0, size * 0.55f);
            };
            return plan.Finish(look);
        }

        /// <summary>A gate between two towers, as long as one run of wall.</summary>
        public static TownDesign Gate(TownLook look)
        {
            var plan = new Plan();
            Color32 stone = Tone(look.Castle, 0.95f);
            foreach (int side in new[] { -1, 1 })
            {
                plan.Block(new Vector3(0f, 5.5f, side * 4.3f), new Vector3(3.9f, 11f, 3.6f), stone);
                plan.Wall(new Vector3(0f, 2.3f, side * 2.1f), new Vector3(2.9f, 4.6f, 0.8f));
                plan.Roofs.Add((new Vector3(0f, 11f, side * 4.3f), 4.2f, 4.2f, 4.2f, Tone(look.RoofA, 0.92f), true));
            }
            plan.Block(new Vector3(0f, 5.5f, 0f), new Vector3(2.9f, 2.0f, 5f), stone);
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Add("c/wall-narrow-gate", new Vector3(-0.9f, 0f, 0f), 0, 5f);
                foreach (int side in new[] { -1, 1 })
                {
                    var at = new Vector3(0f, 0f, side * 4.4f);
                    f.Add("c/tower-square-base", at, 0, 3.9f);
                    f.Add("c/tower-square-mid-windows", at + Vector3.up * 3.94f, 0, 3.9f);
                    f.Add("c/tower-square-top-roof-high", at + Vector3.up * 7.88f, 0, 3.9f);
                    f.Add("c/flag-banner-long", at + new Vector3(1.98f, 3.6f, 0f), 0, 3.4f);
                    f.Add("f/lantern", new Vector3(3f, 0f, side * 3.2f), 0, 2.2f, 1.22f);
                }
            };
            return plan.Finish(look);
        }

        /// <summary>The great house of a castle: four towers of different height grown together.</summary>
        public static TownDesign Keep(TownLook look, uint seed)
        {
            const float S = 6f;
            var plan = new Plan();
            var cells = new List<(Vector3 at, int floors)>();
            for (int i = 0; i < 4; i++)
            {
                int floors = 2 + (int)((seed >> (i * 3)) % 3);
                cells.Add((new Vector3((i % 2 - 0.5f) * S * 0.96f, 0f, (i / 2 - 0.5f) * S * 0.96f), i == (int)(seed % 4) ? 4 : Mathf.Min(floors, 3)));
            }
            foreach (var (at, floors) in cells)
            {
                float high = floors * 1.01f * S;
                plan.Block(at + Vector3.up * high * 0.5f, new Vector3(S * 0.96f, high, S * 0.96f), Tone(look.Castle, 0.95f));
                plan.Roofs.Add((at + Vector3.up * (high + 0.28f * S), S, S, S * 0.95f, Tone(floors == 4 ? look.RoofB : look.RoofA, 0.92f), true));
                plan.Far.Add((at + Vector3.up * (high + 0.14f * S), new Vector3(S, 0.28f * S, S), Tone(look.Castle, 0.9f)));
            }
            plan.Design.Draw = f =>
            {
                f.Look = look;
                foreach (var (at, floors) in cells)
                {
                    f.Second = floors == 4;
                    for (int i = 0; i < floors; i++) f.Add(i == 0 && at.x > 0f ? "c/tower-square-mid-door" : i % 2 == 0 ? "c/tower-square-mid" : "c/tower-square-mid-windows", at + Vector3.up * i * 1.01f * S, 0, S);
                    f.Add("c/tower-square-top-roof-high-windows", at + Vector3.up * floors * 1.01f * S, 0, S);
                    f.Add("c/flag", at + Vector3.up * (floors * 1.01f + 1.3f) * S, 0, S * 0.5f);
                    if (at.x > 0f) f.Add("c/flag-banner-long", at + new Vector3(S * 0.49f, S * 1.1f, 0f), 0, S * 0.8f);
                }
            };
            return plan.Finish(look);
        }

        // ---------------------------------------------------------------- small things

        /// <summary>One or a few ready pieces with a plain box to bump into.</summary>
        public static TownDesign Thing(TownLook look, bool second, Vector3 box, Color32 far, bool grid, params (string piece, Vector3 at, float turn, float size)[] parts)
        {
            var plan = new Plan();
            if (box.y > 0f)
            {
                plan.Wall(Vector3.up * box.y * 0.5f, box, grid);
                plan.Far.Add((Vector3.up * box.y * 0.5f, box, far));
            }
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Second = second;
                foreach (var (piece, at, turn, size) in parts) f.Add(piece, Matrix4x4.TRS(at, Quaternion.Euler(0f, turn, 0f), Vector3.one * size), piece == "f/lantern" ? 1.22f : 99f);
            };
            return plan.Finish(look);
        }

        public static TownDesign Tent(TownLook look, bool second, bool open)
        {
            const float S = 7f;
            var plan = new Plan();
            foreach (int side in new[] { -1, 1 })
            for (int i = 0; i < 3; i++) plan.Wall(new Vector3((i - 1) * 1.2f, 0.45f, side * 1.75f), new Vector3(1.2f, 0.9f, 0.4f), i != 2);
            plan.Wall(new Vector3(-1.8f, 1.2f, 0f), new Vector3(0.3f, 2.4f, 2.4f));
            plan.Roofs.Add((Vector3.zero, 3.9f, 3.9f, 3.3f, Tone(second ? look.RoofB : look.RoofA, 0.9f), false));
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Second = second;
                f.Add(open ? "s/tent-canvas" : "s/tent", Vector3.zero, 3, S);
                f.Add("s/bedroll", new Vector3(-0.2f, 0.15f, 0.1f), 1, 3.4f);
            };
            return plan.Finish(look, false);
        }

        /// <summary>The flame, its light on the ground, and sparks. The shader does the rest.</summary>
        public static Mesh Flames()
        {
            var places = new List<Vector3>();
            var uv = new List<Vector4>();
            var more = new List<Vector4>();
            var order = new List<int>();
            void Quad(Vector3 middle, float size, float kind, float seed, bool flat, float low)
            {
                int s = places.Count;
                foreach (var (x, y) in new[] { (-1f, low), (-1f, 1f), (1f, 1f), (1f, low) })
                {
                    places.Add(flat ? middle + new Vector3(x, 0f, y) * size : middle);
                    uv.Add(new Vector4(x, y, kind, seed));
                    more.Add(new Vector4(middle.x, middle.y, middle.z, size));
                }
                order.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            Quad(new Vector3(0f, 0.04f, 0f), 5.5f, 1f, 0f, true, -1f);
            Quad(new Vector3(0f, 0.22f, 0f), 0.72f, 0f, 0f, false, 0f);
            for (int i = 0; i < 12; i++) Quad(Vector3.zero, 1f, 2f, (i + 0.5f) / 12f, false, -1f);
            var mesh = new Mesh { name = "Flames", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(places);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, more);
            mesh.SetTriangles(order, 0);
            mesh.bounds = new Bounds(Vector3.up * 1.5f, new Vector3(11f, 5f, 11f));
            return mesh;
        }

        static readonly Color32 Boards = new Color32(196, 132, 84, 255), Posts = new Color32(120, 76, 62, 255), Earth = new Color32(122, 90, 84, 255);

        /// <summary>A floor of boards on which the piles of the store stand. TownWork puts the goods there.</summary>
        public static TownDesign Store(TownLook look)
        {
            var plan = new Plan();
            plan.Far.Add((new Vector3(1f, 0.05f, 0f), new Vector3(9.2f, 0.1f, 5f), Boards));
            plan.Far.Add((new Vector3(1f, 3.6f, 0f), new Vector3(9.8f, 1.1f, 5.6f), Tone(look.RoofA, 0.9f)));
            foreach (float x in new[] { -3.4f, 5.4f }) foreach (int z in new[] { -1, 1 }) plan.Wall(new Vector3(x, 1.5f, z * 2.5f), new Vector3(0.24f, 3f, 0.24f), false);
            plan.Design.Draw = f =>
            {
                f.Look = look;
                for (int i = 0; i < 8; i++) f.Box(new Vector3(1f, 0.05f, -2.19f + i * 0.625f), new Vector3(9.2f, 0.1f, 0.58f), i % 2 == 0 ? Boards : new Color32(182, 120, 78, 255));
                foreach (float x in new[] { -3.4f, 1.1f, 5.4f }) foreach (int z in new[] { -1, 1 }) f.Box(new Vector3(x, 1.5f, z * 2.5f), new Vector3(0.22f, 3f, 0.22f), Posts);
                foreach (int z in new[] { -1, 1 }) f.Box(new Vector3(1f, 3f, z * 2.5f), new Vector3(9.2f, 0.2f, 0.24f), Posts);
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < 6; i++) f.Box(new Vector3(1f, 3.2f + i * 0.22f, side * (2.85f - i * 0.5f)), new Vector3(9.8f, 0.3f, 0.66f), Tone(look.RoofA, i % 2 == 0 ? 0.95f : 0.85f));
                f.Add("s/signpost", new Vector3(6.2f, 0f, 3.2f), 1, 3.2f);
            };
            return plan.Finish(look);
        }

        /// <summary>A pot over a fire, and a table to cut on.</summary>
        public static TownDesign KitchenPlace(TownLook look)
        {
            var plan = new Plan();
            plan.Wall(new Vector3(0f, 0.2f, 0f), new Vector3(1.1f, 0.4f, 1.1f));
            plan.Wall(new Vector3(0f, 0.29f, 2.2f), new Vector3(1.5f, 0.58f, 0.9f), false);
            plan.Far.Add((new Vector3(0f, 0.2f, 0f), new Vector3(1.4f, 0.4f, 1.4f), new Color32(132, 136, 160, 255)));
            plan.Far.Add((new Vector3(0f, 0.5f, 2.2f), new Vector3(1.5f, 0.14f, 1f), Boards));
            plan.Design.Burns = true;
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Stones = true;
                f.Add("s/campfire-pit", Vector3.zero, 0, 5.5f);
                f.Stones = false;
                f.Add("s/campfire-stand", Vector3.zero, 0, 5.2f);
                f.Add("t/bucket_metal", new Vector3(0f, 0.75f, 0f), 0, 0.75f);
                f.Add("f/stall", new Vector3(0f, 0f, 2.2f), 1, 1.55f);
                f.Add("s/barrel", new Vector3(2.1f, 0f, 1f), 0, 3.2f);
            };
            return plan.Finish(look);
        }

        /// <summary>Boards beside the road, on which the goods of farms and mine wait for the cart.</summary>
        public static TownDesign Depot(TownLook look)
        {
            var plan = new Plan();
            plan.Far.Add((new Vector3(0f, 0.06f, 0f), new Vector3(3f, 0.12f, 3f), Boards));
            plan.Design.Draw = f =>
            {
                f.Look = look;
                for (int i = 0; i < 5; i++) f.Box(new Vector3(0f, 0.06f, -1.2f + i * 0.6f), new Vector3(3f, 0.12f, 0.56f), i % 2 == 0 ? Boards : new Color32(182, 120, 78, 255));
                f.Add("s/box-large", new Vector3(-0.7f, 0.12f, -0.6f), 0, 3.2f);
                f.Add("s/barrel", new Vector3(0.8f, 0.12f, -0.8f), 0, 3f);
                f.Add("s/box", new Vector3(-0.8f, 0.12f, 0.7f), 1, 3f);
                f.Add("s/signpost", new Vector3(1.9f, 0f, 1.6f), 0, 3f);
            };
            return plan.Finish(look);
        }

        /// <summary>A hill of rock with a way in, held up by beams.</summary>
        public static TownDesign Mine(TownLook look)
        {
            var plan = new Plan();
            Color32 rock = new Color32(128, 126, 150, 255), dark = new Color32(34, 28, 46, 255);
            plan.Block(new Vector3(-3.2f, 1.8f, 0f), new Vector3(5f, 3.6f, 8f), rock);
            plan.Far.Add((new Vector3(-3.6f, 4.1f, 0.4f), new Vector3(3.2f, 1.6f, 5f), rock));
            plan.Design.Draw = f =>
            {
                f.Look = look;
                foreach (var (x, y, z, s, r) in new[] { (-3.4f, 0f, -2.6f, 9f, 0), (-3.2f, 0f, 2.7f, 9.5f, 1), (-4.6f, 0f, 0f, 11f, 2), (-3.6f, 2.6f, 0.3f, 8f, 3), (-1.6f, 0f, 3.6f, 5f, 1), (-1.5f, 0f, -3.6f, 5.5f, 2), (0.6f, 0f, -3.2f, 2.4f, 0) }) f.Add(r % 2 == 0 ? "s/rock-a" : "s/rock-b", new Vector3(x, y, z), r, s);
                f.Box(new Vector3(-0.9f, 1.25f, 0f), new Vector3(0.3f, 2.5f, 2.2f), dark);
                foreach (int z in new[] { -1, 1 }) f.Box(new Vector3(-0.6f, 1.3f, z * 1.2f), new Vector3(0.34f, 2.6f, 0.34f), Posts);
                f.Box(new Vector3(-0.6f, 2.7f, 0f), new Vector3(0.4f, 0.36f, 3.1f), Posts);
                f.Add("f/lantern", new Vector3(0f, 0f, 1.9f), 0, 1.1f);
                f.Add("t/pickaxe", Matrix4x4.TRS(new Vector3(-0.25f, 0.2f, -1.7f), Quaternion.Euler(0f, 0f, -18f), Vector3.one * 0.8f));
                f.Add("s/resource-stone-large", new Vector3(1f, 0f, 2.6f), 1, 3.4f);
            };
            return plan.Finish(look);
        }

        /// <summary>A beam to balance on, stumps to jump from, and a sand corner.</summary>
        public static TownDesign Playground(TownLook look)
        {
            var plan = new Plan();
            plan.Far.Add((new Vector3(0f, 0.03f, 0f), new Vector3(3f, 0.06f, 2.6f), new Color32(236, 206, 150, 255)));
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Box(new Vector3(0f, 0.03f, 0f), new Vector3(3f, 0.06f, 2.6f), new Color32(236, 206, 150, 255));
                f.Box(new Vector3(0f, 0.34f, 1.0f), new Vector3(2.6f, 0.14f, 0.2f), Boards);
                foreach (int x in new[] { -1, 1 }) f.Box(new Vector3(x * 1.1f, 0.15f, 1.0f), new Vector3(0.16f, 0.3f, 0.16f), Posts);
                for (int i = 0; i < 3; i++) f.Box(new Vector3(-1f + i, 0.12f + i * 0.07f, -0.8f), new Vector3(0.36f, 0.24f + i * 0.14f, 0.36f), Posts);
                f.Add("s/bucket", new Vector3(0.6f, 0.06f, 0.1f), 0, 1.8f);
            };
            return plan.Finish(look);
        }

        /// <summary>A cage of iron bars under a small roof.</summary>
        public static TownDesign Jail(TownLook look)
        {
            var plan = new Plan();
            Color32 iron = new Color32(84, 88, 112, 255);
            foreach (int side in new[] { -1, 1 })
            {
                plan.Wall(new Vector3(side * 1.45f, 1.3f, 0f), new Vector3(0.14f, 2.6f, 3f));
                plan.Wall(new Vector3(0f, 1.3f, side * 1.45f), new Vector3(3f, 2.6f, 0.14f));
                plan.Far.Add((new Vector3(side * 1.45f, 1.3f, 0f), new Vector3(0.1f, 2.6f, 3f), iron));
            }
            plan.Wall(new Vector3(0f, 2.7f, 0f), new Vector3(3.1f, 0.2f, 3.1f));
            plan.Far.Add((new Vector3(0f, 2.75f, 0f), new Vector3(3.3f, 0.3f, 3.3f), Posts));
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Box(new Vector3(0f, 0.04f, 0f), new Vector3(3.1f, 0.08f, 3.1f), new Color32(150, 146, 168, 255));
                f.Box(new Vector3(0f, 2.75f, 0f), new Vector3(3.3f, 0.24f, 3.3f), Posts);
                foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) f.Box(new Vector3(a * 1.42f, 1.32f, b * 1.42f), new Vector3(0.24f, 2.64f, 0.24f), Posts);
                foreach (int side in new[] { -1, 1 })
                {
                    for (int i = -3; i <= 3; i++) { f.Box(new Vector3(side * 1.45f, 1.32f, i * 0.36f), new Vector3(0.07f, 2.6f, 0.07f), iron); f.Box(new Vector3(i * 0.36f, 1.32f, side * 1.45f), new Vector3(0.07f, 2.6f, 0.07f), iron); }
                    f.Box(new Vector3(side * 1.45f, 1.3f, 0f), new Vector3(0.09f, 0.12f, 2.8f), iron);
                    f.Box(new Vector3(0f, 1.3f, side * 1.45f), new Vector3(2.8f, 0.12f, 0.09f), iron);
                }
                f.Add("s/bedroll", new Vector3(-0.8f, 0.08f, 0f), 0, 3.0f);
                f.Add("s/bucket", new Vector3(1.0f, 0.08f, 0.9f), 0, 2.2f);
            };
            return plan.Finish(look);
        }

        /// <summary>The ground on which a house is built.</summary>
        public static TownDesign Site(TownLook look)
        {
            var plan = new Plan();
            plan.Far.Add((new Vector3(0f, 0.02f, 0f), new Vector3(6.8f, 0.04f, 6.8f), Earth));
            plan.Design.Draw = f => { f.Look = look; f.Box(new Vector3(0f, 0.02f, 0f), new Vector3(6.8f, 0.04f, 6.8f), Earth); };
            return plan.Finish(look);
        }

        /// <summary>Under a tree that is cut and grows again: its stump. Under a rock: gravel.</summary>
        public static TownDesign PlotGround(TownLook look, bool tree)
        {
            var plan = new Plan();
            plan.Wall(new Vector3(0f, 0.25f, 0f), tree ? new Vector3(0.9f, 0.5f, 0.9f) : new Vector3(1.3f, 0.5f, 1.3f));
            if (tree) plan.Far.Add((new Vector3(0f, 0.2f, 0f), new Vector3(0.4f, 0.4f, 0.4f), Posts)); else plan.Far.Add((new Vector3(0f, 0.02f, 0f), new Vector3(2.2f, 0.04f, 2.2f), Earth));
            plan.Design.Draw = f => { f.Look = look; if (tree) f.Box(new Vector3(0f, 0.17f, 0f), new Vector3(0.32f, 0.34f, 0.32f), new Color32(206, 146, 98, 255)); else f.Box(new Vector3(0f, 0.02f, 0f), new Vector3(2.2f, 0.04f, 2.2f), Earth); };
            return plan.Finish(look);
        }

        public static TownDesign Smithy(TownLook look)
        {
            var plan = new Plan();
            plan.Wall(new Vector3(0f, 0.26f, 0f), new Vector3(0.6f, 0.52f, 1f));
            plan.Far.Add((new Vector3(0f, 0.26f, 0f), new Vector3(0.6f, 0.52f, 1f), new Color32(92, 98, 122, 255)));
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Add("t/anvil", new Vector3(0f, 0f, 0f), 1, 0.65f);
                f.Add("s/barrel-open", new Vector3(-0.9f, 0f, 1.4f), 0, 3.2f);
                f.Add("t/grindstone", new Vector3(-1.9f, 0f, -0.6f), 0, 0.8f);
                f.Add("t/grindstone_wheel", new Vector3(-1.9f, 0f, -0.6f), 0, 0.8f);
            };
            return plan.Finish(look);
        }

        /// <summary>Two trestles where logs become planks. TownWork lays the log on them.</summary>
        public static TownDesign Sawplace(TownLook look)
        {
            var plan = new Plan();
            plan.Wall(new Vector3(0.7f, 0.4f, 0f), new Vector3(1.4f, 0.8f, 2f));
            plan.Wall(new Vector3(-1.7f, 0.21f, 0f), new Vector3(1.0f, 0.42f, 0.4f), false);
            plan.Far.Add((new Vector3(0.7f, 0.4f, 0f), new Vector3(1.2f, 0.8f, 2.2f), Posts));
            plan.Design.Draw = f =>
            {
                f.Look = look;
                foreach (var (x, y) in new[] { (0.35f, 0.3f), (1.05f, 0.3f), (0.7f, 0.85f) }) f.Add("s/tree-log", new Vector3(x, y, 0f), 0, 2.4f);
                foreach (float x in new[] { -2.05f, -1.35f })
                {
                    f.Box(new Vector3(x, 0.37f, 0f), new Vector3(0.12f, 0.1f, 0.6f), Boards);
                    foreach (float z in new[] { -0.2f, 0.2f }) f.Box(new Vector3(x, 0.17f, z), new Vector3(0.1f, 0.34f, 0.1f), Posts);
                }
            };
            return plan.Finish(look);
        }

        public static TownDesign Campfire(TownLook look)
        {
            var plan = new Plan();
            plan.Wall(new Vector3(0f, 0.2f, 0f), new Vector3(1.1f, 0.4f, 1.1f));
            plan.Far.Add((new Vector3(0f, 0.2f, 0f), new Vector3(1.4f, 0.4f, 1.4f), new Color32(132, 136, 160, 255)));
            plan.Design.Burns = true;
            plan.Design.Draw = f =>
            {
                f.Look = look;
                f.Stones = true; // grey stones round the wood
                f.Add("s/campfire-pit", Vector3.zero, 0, 5.5f);
                f.Stones = false;
                for (int i = 0; i < 3; i++) f.Add("s/tree-log", Matrix4x4.TRS(Quaternion.Euler(0f, 50f + 120f * i, 0f) * new Vector3(2.7f, 0.3f, 0f), Quaternion.Euler(0f, 50f + 120f * i, 0f), Vector3.one * 2.4f));
            };
            return plan.Finish(look);
        }
    }
}
