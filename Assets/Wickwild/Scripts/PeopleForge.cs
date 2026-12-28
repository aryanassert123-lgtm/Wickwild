using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>
    /// Bodies for people, put together from the parts of the KayKit Adventurers (CC0): any body, head, hat, cape and tool.
    /// Everybody with the same parts shares one mesh; colours come on top for each person.
    /// </summary>
    public static class PeopleForge
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Raw { public Vector3 Place; public int Normal, Corner; public Color32 Tint; public Color32 Bones; } // Tint.a: the kind of colour

        [StructLayout(LayoutKind.Sequential)]
        struct Vertex { public Vector3 Place; public int Normal; public Color32 Tint; public int Corner; public Color32 Bones; }

        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4),
        };

        class Part { public Raw[] Fine, Plain; public ushort[] FineOrder, PlainOrder; }
        public struct Clip { public int First, Count; }
        /// <summary>Both meshes are only made when somebody is really seen like that.</summary>
        public class Body
        {
            internal List<string> Names;
            internal bool Crown;
            internal string Label;
            Mesh fine, plain;
            public Mesh Fine => fine != null ? fine : fine = Join(Names, true, Crown, Label);
            public Mesh Plain => plain != null ? plain : plain = Join(Names, false, Crown, Label);
        }

        static Dictionary<string, Part> parts;
        static readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();
        static readonly Dictionary<string, Body> bodies = new Dictionary<string, Body>();
        static Texture2D poses;

        public const float Scale = 0.75f; // from the size of the models to blocks

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { parts = null; clips.Clear(); bodies.Clear(); poses = null; }

        static T[] Take<T>(BinaryReader file, int count) where T : struct => MemoryMarshal.Cast<byte, T>(file.ReadBytes(count * Marshal.SizeOf<T>())).ToArray();

        public static void Load()
        {
            if (parts != null) return;
            parts = new Dictionary<string, Part>();
            using var file = new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("Town People").bytes));
            if (file.ReadInt32() != 7422) throw new IOException("Town People: unknown format");
            int count = file.ReadInt32(), bones = file.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                string name = new string(file.ReadChars(file.ReadByte()));
                var part = new Part();
                for (int fine = 0; fine < 2; fine++)
                {
                    int corners = file.ReadInt32(), order = file.ReadInt32();
                    Raw[] raw = Take<Raw>(file, corners);
                    ushort[] indices = Take<ushort>(file, order);
                    if (fine == 0) { part.Fine = raw; part.FineOrder = indices; } else { part.Plain = raw; part.PlainOrder = indices; }
                }
                parts[name] = part;
            }
            int all = file.ReadInt32(), frames = file.ReadInt32();
            for (int i = 0; i < all; i++)
            {
                string name = new string(file.ReadChars(file.ReadByte()));
                clips[name] = new Clip { First = file.ReadInt32(), Count = file.ReadInt32() };
            }
            poses = new Texture2D(bones * 3, frames, TextureFormat.RGBAHalf, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            poses.LoadRawTextureData(file.ReadBytes(frames * bones * 3 * 8));
            poses.Apply(false, true);
        }

        public static Texture2D Poses { get { Load(); return poses; } }
        public static Clip ClipOf(string name)
        {
            Load();
            if (clips.TryGetValue(name, out Clip c)) return c;
            Debug.LogWarning("No animation " + name);
            return clips["Idle"];
        }

        /// <summary>A body made of parts, for example "Rogue/Mage Head/Mage Hat/Rogue Cape/Hoe". The first word gives arms, legs and trunk.</summary>
        public static Body Make(string recipe)
        {
            Load();
            if (bodies.TryGetValue(recipe, out Body body)) return body;
            string[] words = recipe.Split('/');
            var names = new List<string>();
            foreach (string p in new[] { "Body", "ArmLeft", "ArmRight", "LegLeft", "LegRight" }) names.Add(words[0] + " " + p);
            bool crown = false;
            for (int i = 1; i < words.Length; i++) if (words[i] == "Crown") crown = true; else if (words[i].Length > 0) names.Add(words[i]);
            return bodies[recipe] = new Body { Names = names, Crown = crown, Label = recipe };
        }

        static int Pack(Vector3 v) => ((sbyte)Mathf.RoundToInt(v.x * 127f) & 255) | ((sbyte)Mathf.RoundToInt(v.y * 127f) & 255) << 8 | ((sbyte)Mathf.RoundToInt(v.z * 127f) & 255) << 16;

        static readonly List<Vertex> vertices = new List<Vertex>(12000); // kept, so that no memory is thrown away
        static readonly List<int> order = new List<int>(24000);

        static Mesh Join(List<string> names, bool fine, bool crown, string label)
        {
            vertices.Clear();
            order.Clear();
            foreach (string name in names)
            {
                if (!parts.TryGetValue(name, out Part part)) { Debug.LogWarning("No body part " + name); continue; }
                int first = vertices.Count;
                foreach (Raw r in fine ? part.Fine : part.Plain)
                {
                    Color32 tint = r.Tint;
                    tint.a = (byte)(tint.a * 32);
                    vertices.Add(new Vertex { Place = r.Place, Normal = r.Normal, Corner = r.Corner, Tint = tint, Bones = r.Bones });
                }
                foreach (ushort i in fine ? part.FineOrder : part.PlainOrder) order.Add(first + i);
            }
            if (crown) Crown(vertices, order);
            var mesh = new Mesh { name = label, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertexBufferParams(vertices.Count, Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count);
            mesh.SetTriangles(order, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 1.1f, 0f), new Vector3(3f, 3.4f, 3f)); // whatever the pose
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>The one piece the kit does not have: a ring of gold with points.</summary>
        static void Crown(List<Vertex> vertices, List<int> order)
        {
            const int Sides = 10;
            for (int i = 0; i < Sides; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / Sides;
                var outward = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 along = Vector3.Cross(Vector3.up, outward), middle = new Vector3(0f, 1.97f, 0f) + outward * 0.445f;
                float high = (i & 1) == 0 ? 0.34f : 0.20f;
                Block(middle + Vector3.up * high * 0.5f, along * 0.15f, Vector3.up * high * 0.5f, outward * 0.035f, new Color32(246, 190, 62, 0));
                if ((i & 1) == 0) Block(middle + Vector3.up * 0.12f + outward * 0.04f, along * 0.045f, Vector3.up * 0.045f, outward * 0.03f, new Color32(214, 56, 88, 0));
            }
            void Block(Vector3 m, Vector3 x, Vector3 y, Vector3 z, Color32 tint)
            {
                foreach (var (n, u, v) in new[] { (x, y, z), (-x, z, y), (y, z, x), (-y, x, z), (z, x, y), (-z, y, x) })
                {
                    int s = vertices.Count;
                    foreach (var (p, q) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                    {
                        Vector3 at = n + u * p + v * q;
                        vertices.Add(new Vertex { Place = m + at, Normal = Pack(n.normalized), Corner = Pack(at.normalized), Tint = tint, Bones = new Color32(14, 14, 255, 0) });
                    }
                    order.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
                }
            }
        }
    }
}
