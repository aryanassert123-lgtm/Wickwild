using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>
    /// Things that lie in the world after they were dropped. Each one is the real block, small, turning over a bed of light.
    /// They fall, float on water, keep apart from each other, and come back into the bag when Wick walks up to them.
    /// </summary>
    public class DroppedItems : MonoBehaviour
    {
        const float Radius = 0.2f;      // for hitting walls and the ground
        const float Apart = 1f;         // two of them never lie closer than this
        const float Near = 1.5f;        // from here they fly to Wick
        const float Seen = 55f, Awake_ = 70f;
        const int Most = 120;

        class Drop
        {
            public int Item, Count, Copies;
            public Vector3 Place, Speed;
            public float Age, Seed, Bed, NextCheck, Taken = -1f;
            public bool Rests, Armed;
            public Transform Root, Body;
            public MeshRenderer Halo;
            public readonly List<MeshRenderer> Parts = new List<MeshRenderer>();
            public Vector3 From;
        }

        readonly List<Drop> all = new List<Drop>();
        readonly Dictionary<Block, Mesh> meshes = new Dictionary<Block, Mesh>();
        static readonly float[] Fan = { 0f, 30f, -30f, 58f, -58f, 15f, -15f, 44f, -44f };
        static readonly int TintId = Shader.PropertyToID("_DropTint"), LifeId = Shader.PropertyToID("_DropLife");
        BlockWorld world;
        BlockTool tool;
        WickController wick;
        WickFeel feel;
        Material look, glow;
        Mesh bed;
        MaterialPropertyBlock block;
        float lastThrow = -9f;
        int thrown;

        public int Lying => all.Count;

        public static DroppedItems Make(BlockWorld blockWorld, BlockTool owner)
        {
            var items = new GameObject("Dropped Items").AddComponent<DroppedItems>();
            items.world = blockWorld;
            items.tool = owner;
            items.wick = owner.GetComponent<WickController>();
            items.feel = owner.GetComponent<WickFeel>();
            items.Prepare();
            return items;
        }

        void Prepare()
        {
            block = new MaterialPropertyBlock();
            look = new Material(Resources.Load<Shader>("ToonDrop")) { hideFlags = HideFlags.HideAndDontSave };
            look.CopyMatchingPropertiesFromMaterial(world.BlockMaterial); // soil, light and rounded edges just like the real ones
            look.renderQueue = -1;
            glow = new Material(Resources.Load<Shader>("ToonDropGlow")) { hideFlags = HideFlags.HideAndDontSave };
            bed = Bed();
            Read(world.SavedDrops);
            world.Saving += Write;
        }

        void OnDestroy()
        {
            foreach (Mesh m in meshes.Values) Destroy(m);
            Destroy(look);
            Destroy(glow);
            Destroy(bed);
        }

        // ---------------------------------------------------------------- dropping

        /// <summary>Throws something a little way in front of Wick. False when too much is lying around already.</summary>
        public bool Throw(int item, int count, Vector3 forward)
        {
            if (all.Count >= Most) return false;
            // One after another they go to different sides, so they do not land on one heap.
            thrown = Time.time - lastThrow < 2.5f ? thrown + 1 : 0;
            lastThrow = Time.time;
            var flat = new Vector3(forward.x, 0f, forward.z);
            flat = flat.sqrMagnitude < 0.001f ? wick.transform.forward : flat.normalized;
            flat = Quaternion.Euler(0f, Fan[thrown % Fan.Length], 0f) * flat;
            Vector3 chest = wick.transform.position + Vector3.up * 1.1f, from = chest + flat * 0.45f;
            if (world.SolidAt(world.CellAt(from + flat * Radius))) from = chest;
            Drop d = Add(item, count, from);
            d.Speed = flat * (4.6f + 0.5f * (thrown % 3)) + Vector3.up * (2.6f + Mathf.Clamp(forward.y, -0.5f, 0.8f) * 2.5f) + wick.Velocity * 0.5f;
            feel.PlaySound(feel.Sounds.Swing, 0.45f);
            world.Touch();
            return true;
        }

        Drop Add(int item, int count, Vector3 place)
        {
            var d = new Drop { Item = item, Count = count, Place = place, Seed = UnityEngine.Random.value };
            Block kind = BlockTool.Items[item];
            d.Root = new GameObject(BlockTool.ItemNames[item]).transform;
            d.Root.SetParent(transform, false);
            d.Body = new GameObject("Body").transform;
            d.Body.SetParent(d.Root, false);
            d.Halo = Part("Light", d.Root, bed, glow);
            d.Halo.shadowCastingMode = ShadowCastingMode.Off;
            Stack(d, kind);
            d.Root.position = place;
            Tint(d);
            all.Add(d);
            return d;
        }

        /// <summary>One block, two for more than one, three for many.</summary>
        void Stack(Drop d, Block kind)
        {
            int copies = d.Count > 16 ? 3 : d.Count > 1 ? 2 : 1;
            if (copies == d.Copies) return;
            foreach (MeshRenderer old in d.Parts) Destroy(old.gameObject);
            d.Parts.Clear();
            d.Copies = copies;
            if (!meshes.TryGetValue(kind, out Mesh mesh)) meshes[kind] = mesh = world.ItemMesh(kind);
            float size = kind.IsPlant() ? 0.62f : 0.36f;
            for (int i = 0; i < copies; i++)
            {
                MeshRenderer part = Part("Block", d.Body, mesh, look);
                part.transform.localScale = Vector3.one * size * (1f - 0.12f * i);
                part.transform.localPosition = i == 0 ? Vector3.zero : new Vector3(i == 1 ? 0.17f : -0.15f, i == 1 ? 0.13f : 0.20f, i == 1 ? 0.12f : -0.13f);
                part.transform.localRotation = Quaternion.Euler(0f, i * 31f, 0f);
                d.Parts.Add(part);
            }
        }

        static MeshRenderer Part(string label, Transform parent, Mesh mesh, Material material)
        {
            var part = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.receiveShadows = true;
            return renderer;
        }

        /// <summary>Lantern gold with a breath of the block's own colour.</summary>
        void Tint(Drop d)
        {
            Color own = world.Palette(BlockTool.Items[d.Item]);
            float brightest = Mathf.Max(own.r, own.g, own.b, 0.01f);
            Color tint = Color.Lerp(new Color(1f, 0.74f, 0.32f), own / brightest, 0.35f).linear;
            block.SetVector(LifeId, new Vector4(Mathf.Clamp01(d.Age / 0.35f), d.Seed, 0f, 0f));
            block.SetVector(TintId, new Vector4(tint.r, tint.g, tint.b, 1f));
            foreach (MeshRenderer part in d.Parts) part.SetPropertyBlock(block);
            block.SetVector(TintId, new Vector4(tint.r, tint.g, tint.b, d.Bed));
            d.Halo.SetPropertyBlock(block);
        }

        // ---------------------------------------------------------------- every frame

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            Vector3 middle = wick.transform.position + Vector3.up * 0.7f;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                Drop d = all[i];
                float far = Vector3.Distance(d.Place, middle);
                bool seen = far < Seen;
                if (d.Root.gameObject.activeSelf != seen) d.Root.gameObject.SetActive(seen);
                if (far > Awake_) continue;
                if (d.Taken >= 0f)
                {
                    if (Fly(d, middle, dt)) { Forget(i); world.Touch(); }
                    continue;
                }
                bool young = d.Age < 0.5f;
                d.Age += dt;
                if (!world.InBounds(world.CellAt(d.Place)))
                {
                    // Over the edge of the island it comes back. In the endless land the ground is only not there yet.
                    if (!world.Endless || d.Place.y < 0f) { d.Armed = true; if (Room(d) > 0) Take(d); }
                    continue;
                }
                Fall(d, dt);
                KeepApart(i, dt);
                Reach(d, far);
                float was = d.Bed;
                d.Bed = Mathf.MoveTowards(d.Bed, d.Rests ? 1f : 0f, dt * 4f);
                if (young || was != d.Bed) Tint(d);
                Show(d);
            }
        }

        void Show(Drop d)
        {
            float t = Time.time * 2.1f + d.Seed * 6.3f;
            d.Root.position = d.Place;
            d.Body.localPosition = Vector3.up * (0.20f * d.Bed + 0.05f * Mathf.Sin(t));
            d.Body.localRotation = Quaternion.Euler(0f, Time.time * 48f + d.Seed * 360f, 0f);
            d.Halo.enabled = d.Bed > 0f;
            d.Halo.transform.localPosition = Vector3.down * (Radius - 0.02f);
        }

        void Fall(Drop d, float dt)
        {
            if (d.Rests)
            {
                if (Time.time < d.NextCheck) return;
                d.NextCheck = Time.time + 0.2f;
                bool buried = world.SolidAt(world.CellAt(d.Place)), held = world.SolidAt(world.CellAt(d.Place + Vector3.down * (Radius + 0.08f)));
                if (!buried && held && !Wet(d.Place)) return;
                d.Rests = false;
            }
            // Somebody built on it: up and out.
            for (int i = 0; i < 12 && world.SolidAt(world.CellAt(d.Place)); i++) d.Place.y = Mathf.Floor(d.Place.y) + 1f + Radius;

            if (Wet(d.Place))
            {
                bool top = !Wet(d.Place + Vector3.up * 0.3f);
                d.Speed.y = Mathf.Lerp(d.Speed.y, top ? 0f : 1.8f, 1f - Mathf.Exp(-5f * dt));
                float slow = Mathf.Exp(-2.5f * dt);
                d.Speed.x *= slow;
                d.Speed.z *= slow;
            }
            else d.Speed.y = Mathf.Max(d.Speed.y - 17f * dt, -18f);

            Slide(d, new Vector3(d.Speed.x * dt, 0f, d.Speed.z * dt), true);
            float down = d.Speed.y * dt;
            Vector3 next = d.Place + Vector3.up * down;
            Vector3Int cell = world.CellAt(next + Vector3.up * Mathf.Sign(down) * Radius);
            if (!world.SolidAt(cell)) { d.Place = next; return; }
            if (down > 0f) { d.Speed.y = 0f; return; }
            d.Place.y = world.CellCenter(cell).y + 0.5f + Radius;
            if (d.Speed.y < -3.5f)
            {
                d.Speed = new Vector3(d.Speed.x * 0.55f, d.Speed.y * -0.32f, d.Speed.z * 0.55f);
                feel.PlayBlock(BlockTool.Items[d.Item], 0.3f);
                return;
            }
            float grip = Mathf.Exp(-9f * dt);
            d.Speed = new Vector3(d.Speed.x * grip, 0f, d.Speed.z * grip);
            if (d.Speed.sqrMagnitude > 0.02f) return;
            d.Speed = Vector3.zero;
            d.Rests = true;
            world.Touch();
        }

        bool Wet(Vector3 p) => world.BlockIn(world.CellAt(p)) == Block.Water;

        /// <summary>Moves sideways as far as the walls let it.</summary>
        void Slide(Drop d, Vector3 by, bool bounce)
        {
            for (int axis = 0; axis < 3; axis += 2)
            {
                if (by[axis] == 0f) continue;
                Vector3 step = Vector3.zero, edge = Vector3.zero;
                step[axis] = by[axis];
                edge[axis] = Mathf.Sign(by[axis]) * Radius;
                if (!world.SolidAt(world.CellAt(d.Place + step + edge))) d.Place += step;
                else if (bounce) d.Speed[axis] *= -0.35f;
            }
        }

        /// <summary>Two that come too close glide away from each other.</summary>
        void KeepApart(int index, float dt)
        {
            Drop a = all[index];
            for (int j = 0; j < index; j++)
            {
                Drop b = all[j];
                if (b.Taken >= 0f) continue;
                Vector3 between = a.Place - b.Place;
                if (Mathf.Abs(between.y) > 0.8f) continue;
                between.y = 0f;
                float far = between.magnitude;
                if (far >= Apart) continue;
                Vector3 way = far > 0.02f ? between / far : Quaternion.Euler(0f, a.Seed * 360f, 0f) * Vector3.forward;
                Vector3 push = way * ((Apart - far) * 0.5f * (1f - Mathf.Exp(-9f * dt)) + 0.001f);
                Slide(a, push, false);
                Slide(b, -push, false);
            }
        }

        // ---------------------------------------------------------------- picking up

        int Room(Drop d) => tool.Room(d.Item);

        void Reach(Drop d, float far)
        {
            // What was just dropped is only picked up again after Wick has been away from it.
            if (!d.Armed) d.Armed = d.Age > 0.7f && far > 2f || d.Age > 12f;
            if (!d.Armed || far > Near || wick.Vitals.Dead) return;
            int room = Room(d);
            if (room <= 0) return;
            if (room < d.Count)
            {
                tool.Collect(BlockTool.Items[d.Item], room);
                d.Count -= room;
                Stack(d, BlockTool.Items[d.Item]);
                Tint(d);
                world.Touch();
                return;
            }
            Take(d);
        }

        void Take(Drop d)
        {
            d.Taken = 0f;
            d.From = d.Place;
            d.Halo.enabled = false;
        }

        bool Fly(Drop d, Vector3 to, float dt)
        {
            d.Taken += dt / 0.24f;
            float t = Mathf.Clamp01(d.Taken);
            d.Place = Vector3.Lerp(d.From, to, t * t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.35f;
            d.Root.position = d.Place;
            d.Body.localScale = Vector3.one * (1f - 0.75f * t);
            if (t < 1f) return false;
            tool.Collect(BlockTool.Items[d.Item], d.Count);
            feel.PlaySound(feel.Sounds.Chime, 0.35f);
            return true;
        }

        void Forget(int index)
        {
            Destroy(all[index].Root.gameObject);
            all.RemoveAt(index);
        }

        // ---------------------------------------------------------------- saving

        void Write()
        {
            if (all.Count == 0) { world.SavedDrops = null; return; }
            using var memory = new MemoryStream();
            using (var file = new BinaryWriter(memory))
            {
                file.Write(all.Count);
                foreach (Drop d in all) { file.Write(d.Place.x); file.Write(d.Place.y); file.Write(d.Place.z); file.Write(d.Item); file.Write(d.Count); }
            }
            world.SavedDrops = memory.ToArray();
        }

        void Read(byte[] data)
        {
            if (data == null) return;
            using var file = new BinaryReader(new MemoryStream(data));
            for (int n = file.ReadInt32(); n > 0 && file.BaseStream.Length - file.BaseStream.Position >= 20; n--)
            {
                var place = new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
                int item = file.ReadInt32(), count = file.ReadInt32();
                if (item >= 0 && item < BlockTool.Items.Length && count > 0) Add(item, count, place);
            }
        }

        // ---------------------------------------------------------------- the bed of light

        static Mesh Bed()
        {
            const int Sides = 20;
            const float Wide = 0.46f, Veil = 0.36f, High = 0.42f;
            var points = new List<Vector3>();
            var uv = new List<Vector4>();
            var order = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                float x = i == 1 || i == 2 ? 1f : -1f, z = i >= 2 ? 1f : -1f;
                points.Add(new Vector3(x * Wide, 0f, z * Wide));
                uv.Add(new Vector4(x, z, 0f, 0f));
            }
            order.AddRange(new[] { 0, 2, 1, 0, 3, 2 });
            for (int i = 0; i <= Sides; i++)
            {
                float a = i * Mathf.PI * 2f / Sides;
                for (int up = 0; up < 2; up++)
                {
                    points.Add(new Vector3(Mathf.Sin(a) * Veil, up * High, Mathf.Cos(a) * Veil));
                    uv.Add(new Vector4((float)i / Sides, up, 1f, 0f));
                }
                if (i == Sides) break;
                int s = 4 + i * 2;
                order.AddRange(new[] { s, s + 1, s + 2, s + 2, s + 1, s + 3 });
            }
            var mesh = new Mesh { name = "Bed Of Light", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(order, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
