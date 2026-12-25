using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>The colours of one town.</summary>
    public struct TownLook
    {
        public Color RoofA, RoofB, Stone, Castle;
        public float StoneShare, CastleShare; // how much of the own colour of the pieces is replaced
    }

    /// <summary>
    /// Something that stands in a town, made of ready pieces: a detailed mesh for close by, a very simple one for far away,
    /// and a simple one to bump into.
    /// </summary>
    public class TownDesign
    {
        public Mesh Near, Far, Solid;
        public readonly List<Bounds> Walls = new List<Bounds>(); // for the grid of the world
        public float Reach;     // from its middle to its furthest corner
        public Bounds Base;     // the ground it covers
        public Action<TownForge> Draw; // makes the detailed mesh when somebody comes close
        public float Sharp = 50f; // details are drawn from here
        public Vector3 Door;     // the middle of the doorway of a house
        public bool Burns;      // a fire is lit here
        public Vector3? Wheel;  // where the sails of a windmill turn

        public void Release()
        {
            foreach (Mesh m in new[] { Near, Far, Solid }) if (m != null) UnityEngine.Object.Destroy(m);
        }
    }

    /// <summary>
    /// Puts pieces together to meshes. The pieces come from Kenney's Fantasy Town, Castle and Survival kits (CC0), packed
    /// into one file.
    /// </summary>
    public class TownForge
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Raw { public Vector3 Place; public sbyte Nx, Ny, Nz, Nw, Cx, Cy, Cz, Cw; public Color32 Tint; } // Tint.a: what it is made of

        [StructLayout(LayoutKind.Sequential)]
        struct Vertex { public Vector3 Place; public sbyte Nx, Ny, Nz, Nw; public Color32 Tint; public sbyte Cx, Cy, Cz, Cw; }

        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.SNorm8, 4),
        };

        class Piece { public Raw[] Corners; public ushort[] Order; }
        static Dictionary<string, Piece> pieces;

        public const byte Plain = 255, Window = 191, Lantern = 128, Fire = 64;

        readonly List<Vertex> vertices = new List<Vertex>();
        readonly List<int> order = new List<int>();
        public TownLook Look;
        public bool Stones; // the ring round a fire becomes grey stone
        public bool Second; // uses the second roof colour

        static void Load()
        {
            pieces = new Dictionary<string, Piece>();
            using var file = new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("Town Pieces").bytes));
            if (file.ReadInt32() != 7311) throw new IOException("Town Pieces: unknown format");
            for (int n = file.ReadInt32(); n > 0; n--)
            {
                string name = new string(file.ReadChars(file.ReadByte()));
                int corners = file.ReadInt32(), indices = file.ReadInt32();
                pieces[name] = new Piece
                {
                    Corners = MemoryMarshal.Cast<byte, Raw>(file.ReadBytes(corners * Marshal.SizeOf<Raw>())).ToArray(),
                    Order = MemoryMarshal.Cast<byte, ushort>(file.ReadBytes(indices * 2)).ToArray(),
                };
            }
        }

        static float Bright(Color c) => c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
        static Color32 Paint(Color32 own, Color with, float middle, float share)
        {
            Color c = own, to = with * (Bright(c) / middle);
            c = Color.Lerp(c, to, share);
            c.a = 1f;
            return c;
        }

        Color32 Tint(Color32 c)
        {
            byte kind = c.a;
            c.a = Plain;
            switch (kind)
            {
                case 1: case 2: case 3: return Paint(c, Second ? Look.RoofB : Look.RoofA, kind == 1 ? 0.48f : kind == 2 ? 0.60f : 0.52f, 1f);
                case 4: return Paint(c, Look.Stone, 0.68f, Look.StoneShare);
                case 5: case 6 when castle: return Paint(c, Look.Castle, 0.78f, Look.CastleShare);
                default: return c;
            }
        }
        bool castle;

        static sbyte Byte(float f) => (sbyte)Mathf.RoundToInt(Mathf.Clamp(f, -1f, 1f) * 127f);

        /// <summary>Adds a piece. turn counts quarters: the side that faces +x then faces +x, -z, -x or +z.</summary>
        public void Add(string name, Vector3 at, int turn, float size, float shineAbove = 99f) => Add(name, Matrix4x4.TRS(at, Quaternion.Euler(0f, 90f * turn, 0f), Vector3.one * size), shineAbove);

        public void Add(string name, Matrix4x4 m, float shineAbove = 99f)
        {
            if (pieces == null) Load();
            if (!pieces.TryGetValue(name, out Piece piece)) { Debug.LogWarning("No town piece " + name); return; }
            castle = name[0] == 'c';
            int first = vertices.Count;
            Quaternion turn = m.rotation;
            foreach (Raw r in piece.Corners)
            {
                Vector3 n = turn * new Vector3(r.Nx, r.Ny, r.Nz) / 127f, c = turn * new Vector3(r.Cx, r.Cy, r.Cz) / 127f;
                Color32 tint = Tint(r.Tint);
                if (Stones && new Vector2(r.Place.x, r.Place.z).magnitude > 0.088f && r.Place.y < 0.085f) tint = Paint(new Color32(r.Tint.r, r.Tint.g, r.Tint.b, 255), new Color(0.62f, 0.64f, 0.78f), 0.72f, 1f);
                if (r.Place.y > shineAbove && r.Tint.r > 225 && r.Tint.b > 225) tint.a = Lantern; // the glass
                vertices.Add(new Vertex { Place = m.MultiplyPoint3x4(r.Place), Nx = Byte(n.x), Ny = Byte(n.y), Nz = Byte(n.z), Cx = Byte(c.x), Cy = Byte(c.y), Cz = Byte(c.z), Tint = tint });
            }
            foreach (ushort i in piece.Order) order.Add(first + i);
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 tint, Vector3 middle)
        {
            Vector3 n = Vector3.Cross(c - a, d - b).normalized; // also right where two corners are the same
            int first = vertices.Count;
            foreach (Vector3 p in new[] { a, b, c, d })
            {
                Vector3 away = (p - middle).normalized;
                vertices.Add(new Vertex { Place = p, Nx = Byte(n.x), Ny = Byte(n.y), Nz = Byte(n.z), Cx = Byte(away.x), Cy = Byte(away.y), Cz = Byte(away.z), Tint = tint });
            }
            order.Add(first); order.Add(first + 1); order.Add(first + 2);
            order.Add(first); order.Add(first + 2); order.Add(first + 3);
        }

        public void Box(Vector3 middle, Vector3 size, Color32 tint, bool ends = true)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => middle + new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), tint, middle);
            Quad(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), tint, middle);
            Quad(P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1), tint, middle);
            Quad(P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), tint, middle);
            Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), tint, middle);
            if (ends) Quad(P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), tint, middle);
        }

        /// <summary>A simple roof over a rectangle. The ridge runs along z; with point it ends in one point instead.</summary>
        public void Roof(Vector3 foot, float wide, float deep, float high, Color32 tint, bool point, bool inside)
        {
            Vector3 m = foot + Vector3.up * high * 0.4f;
            float x = wide * 0.5f, z = deep * 0.5f, r = point ? 0f : z;
            Vector3 a = foot + new Vector3(-x, 0, -z), b = foot + new Vector3(-x, 0, z), c = foot + new Vector3(x, 0, z), d = foot + new Vector3(x, 0, -z), e = foot + new Vector3(0, high, -r), f = foot + new Vector3(0, high, r);
            Quad(b, f, e, a, tint, m);
            Quad(d, e, f, c, tint, m);
            Quad(a, e, e, d, tint, m);
            Quad(c, f, f, b, tint, m);
            if (!inside) return;
            Quad(a, e, f, b, tint, m);
            Quad(c, f, e, d, tint, m);
        }

        public Mesh Finish(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave, indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertexBufferParams(vertices.Count, Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count);
            mesh.SetTriangles(order, 0);
            mesh.RecalculateBounds();
            vertices.Clear();
            order.Clear();
            return mesh;
        }

        /// <summary>Only the shape, for bumping into.</summary>
        public Mesh FinishSolid(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            var places = new List<Vector3>(vertices.Count);
            foreach (Vertex v in vertices) places.Add(v.Place);
            mesh.SetVertices(places);
            mesh.SetTriangles(order, 0);
            vertices.Clear();
            order.Clear();
            return mesh;
        }
    }
}
