using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>
    /// Light, pieces and sound for breaking and placing. The pieces move in the vertex shader, so a burst
    /// costs one draw call and no work per piece here.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public class BlockEffects : MonoBehaviour
    {
        const int Pieces = 4, Pool = 12; // Pieces must match PIECES in ToonLight.hlsl
        const float BurstLife = 0.95f, FormTime = 0.38f;

        [SerializeField] Material unravel;
        [SerializeField] Material shards;
        [SerializeField] Material thread;
        [Tooltip("0 turns off the shake when a tree lands.")]
        [SerializeField, Range(0f, 1f)] float shake = 1f;

        static readonly int ProgressId = Shader.PropertyToID("_Progress"), FormId = Shader.PropertyToID("_Form"), MarksId = Shader.PropertyToID("_Marks");
        static readonly int HitId = Shader.PropertyToID("_Hit"), TargetId = Shader.PropertyToID("_Target"), AgeId = Shader.PropertyToID("_Age");
        static readonly int TintId = Shader.PropertyToID("_Tint"), AmountId = Shader.PropertyToID("_Amount"), ForceId = Shader.PropertyToID("_Force");
        static readonly int ScaleId = Shader.PropertyToID("_Scale"), LifeId = Shader.PropertyToID("_Life"), PowerId = Shader.PropertyToID("_Power");
        static readonly int FromId = Shader.PropertyToID("_From"), ToId = Shader.PropertyToID("_To");
        static readonly int PulseId = Shader.PropertyToID("_WickPulse"), PulseColorId = Shader.PropertyToID("_WickPulseColor");

        class Piece
        {
            public MeshRenderer Renderer;
            public MeshFilter Filter;
            public Material Material;
            public Mesh Own; // made for one tree, thrown away afterwards
            public float Start, Life, Full;
        }

        WickController wick;
        WickFeel feel;
        BlockWorld world;
        OrbitCamera orbit;
        AudioSource ticks;
        Mesh cube, blockShards, strip;
        Piece marker, next, loose, beam;
        readonly List<Piece> bursts = new List<Piece>(), forming = new List<Piece>();
        float beamPower, nextTick;
        Vector3 beamFrom;

        Vector3 pulseCentre;
        float pulseStart = -10f, pulseRadius, pulseTime;
        Color pulseColor;
        bool pulsing;

        void Start()
        {
            wick = GetComponent<WickController>();
            feel = GetComponent<WickFeel>();
            world = FindAnyObjectByType<BlockWorld>();
            orbit = FindAnyObjectByType<OrbitCamera>();
            ticks = gameObject.AddComponent<AudioSource>(); // its own source, because its pitch climbs
            ticks.playOnAwake = false;
            ticks.spatialBlend = 0f;

            cube = Box();
            var cells = new List<(Vector3 corner, Color color)> { (Vector3.zero, Color.white) };
            blockShards = Shards(cells, Pieces);
            strip = Strip();
            marker = Make("Aim Mark", cube, unravel);
            // The open box that shows where the next block will go. Its far edges show too, so it reads as empty.
            next = Make("Next Block", cube, unravel);
            next.Material.SetFloat("_Cull", 0f);
            next.Material.SetFloat(MarksId, 0.65f); // thinner than the aimed block
            next.Material.SetColor("_MarkColor", new Color(1f, 0.72f, 0.28f));
            loose = Make("Loose Pieces", blockShards, shards);
            beam = Make("Light Thread", strip, thread);
            for (int i = 0; i < Pool; i++) bursts.Add(Make("Burst", blockShards, shards));
            for (int i = 0; i < 4; i++) forming.Add(Make("Forming Light", cube, unravel));
        }

        void OnDestroy()
        {
            Shader.SetGlobalVector(PulseId, Vector4.zero);
            foreach (Mesh mesh in new[] { cube, blockShards, strip }) if (mesh != null) Destroy(mesh);
            foreach (Piece p in All())
            {
                if (p == null) continue;
                Destroy(p.Material);
                if (p.Own != null) Destroy(p.Own);
                if (p.Renderer != null) Destroy(p.Renderer.gameObject);
            }
        }

        IEnumerable<Piece> All()
        {
            yield return marker;
            yield return next;
            yield return loose;
            yield return beam;
            foreach (Piece p in bursts) yield return p;
            foreach (Piece p in forming) yield return p;
        }

        Piece Make(string label, Mesh mesh, Material material)
        {
            var part = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            var renderer = part.GetComponent<MeshRenderer>();
            var copy = new Material(material);
            renderer.sharedMaterial = copy;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            return new Piece { Renderer = renderer, Filter = part.GetComponent<MeshFilter>(), Material = copy };
        }

        // ---------------------------------------------------------------- called by BlockTool

        public void ShowTarget(bool aimed, Vector3Int cell, bool plant, float progress, Vector3 point)
        {
            if (marker == null) return;
            bool working = aimed && progress > 0f;
            marker.Renderer.enabled = aimed;
            if (marker.Renderer.enabled)
            {
                Transform t = marker.Renderer.transform;
                Vector3 centre = world.CellCenter(cell);
                // A mark around a plant is only as tall as the plant.
                t.position = plant ? centre + Vector3.down * 0.21f : centre;
                t.localScale = plant ? new Vector3(0.7f, 0.58f, 0.7f) : Vector3.one * 1.006f;
                marker.Material.SetFloat(ProgressId, plant ? 0f : progress);
                marker.Material.SetVector(HitId, point - (centre - Vector3.one * 0.5f));
            }

            loose.Renderer.enabled = working;
            if (working)
            {
                Vector3 corner = world.CellCenter(cell) - Vector3.one * 0.5f;
                loose.Renderer.transform.position = corner;
                loose.Material.SetColor(TintId, world.Palette(world.BlockIn(cell)));
                loose.Material.SetVector(HitId, point - corner);
                loose.Material.SetFloat(ProgressId, progress);
                loose.Material.SetFloat(AgeId, -1f);
                beamFrom = point;
                if (Time.time >= nextTick)
                {
                    nextTick = Time.time + Mathf.Lerp(0.15f, 0.07f, progress);
                    ticks.pitch = Mathf.Lerp(0.8f, 1.7f, progress) * Random.Range(0.96f, 1.04f);
                    ticks.PlayOneShot(feel.Sounds.Tick, 0.22f);
                }
            }
            beamPower = Mathf.MoveTowards(beamPower, working ? 1f : 0f, Time.deltaTime * 9f);
        }

        /// <summary>Shows where the next block would go.</summary>
        public void ShowNext(bool shown, Vector3Int cell, bool plant)
        {
            if (next == null) return;
            next.Renderer.enabled = shown;
            if (!shown) return;
            Transform t = next.Renderer.transform;
            t.position = world.CellCenter(cell) + (plant ? Vector3.down * 0.21f : Vector3.zero);
            t.localScale = plant ? new Vector3(0.7f, 0.58f, 0.7f) : Vector3.one * 0.97f;
        }

        public void Burst(Vector3Int cell, Block block, Vector3 point)
        {
            Piece p = NextBurst();
            Place(p, world.CellCenter(cell) - Vector3.one * 0.5f, world.Palette(block), 1f, wick.FirstPerson ? 0.62f : 1f, wick.FirstPerson ? 0.6f : 1f, BurstLife, true);
            feel.PlayBlock(block, 1f);
            feel.PlaySound(feel.Sounds.Burst, 0.55f);
            if (block == Block.Crystal) Pulse(point, 5f, 0.55f, new Color(0.35f, 1f, 1f), 2.2f);
        }

        public void BurstPlant(Vector3Int cell, Block plant, bool silent = false)
        {
            Piece p = NextBurst();
            Vector3 corner = world.CellCenter(cell) - Vector3.one * 0.5f;
            Place(p, corner + Vector3.down * 0.3f, world.Palette(plant), 0.3f, 0.55f, 0.6f, 0.7f, true);
            if (!silent) feel.PlaySound(feel.Sounds.Snip, 0.6f);
        }

        public void OnPlaced(Vector3Int cell, Block block)
        {
            if (block.IsPlant())
            {
                feel.PlaySound(feel.Sounds.Snip, 0.5f);
                Pulse(world.CellCenter(cell) + Vector3.down * 0.5f, 1.6f, 0.4f, new Color(0.7f, 1f, 0.6f), 0.7f);
                return;
            }
            Piece oldest = Oldest(forming);
            oldest.Start = Time.time;
            oldest.Life = FormTime;
            oldest.Full = wick.FirstPerson ? 0.62f : 1f; // close to the eyes, a block of pure light would dazzle
            oldest.Renderer.transform.position = world.CellCenter(cell);
            oldest.Renderer.transform.localScale = Vector3.one * 1.004f;
            oldest.Material.SetFloat(MarksId, 0f);
            oldest.Material.SetFloat(FormId, oldest.Full);
            oldest.Renderer.enabled = true;
            Pulse(world.CellCenter(cell), 2.8f, 0.45f, new Color(1f, 0.72f, 0.3f), 0.9f);
            feel.PlayBlock(block, 0.9f);
            feel.PlaySound(feel.Sounds.Place, 0.6f);
        }

        /// <summary>A small cloud of light cubes, for creatures.</summary>
        public void Scatter(Vector3 centre, Color color, float size, bool silent = false)
        {
            Place(NextBurst(), centre - Vector3.one * 0.5f, color, 0.6f, size, 0.7f, 0.8f, true);
            if (!silent) feel.PlaySound(feel.Sounds.Burst, 0.5f);
        }

        public void OnRefused() => feel.PlaySound(feel.Sounds.Refuse, 0.45f);
        public void OnSelected() => feel.PlaySound(feel.Sounds.Tick, 0.3f);
        public void OnTreeCut(Vector3 position) => feel.PlaySound(feel.Sounds.Creak, 0.9f);

        public void OnTreeLanded(Transform tree, Vector3[] points, Block[] kinds, Vector3 middle)
        {
            var cells = new List<(Vector3, Color)>(points.Length);
            for (int i = 0; i < points.Length; i++) cells.Add((points[i] - Vector3.one * 0.5f, world.Palette(kinds[i])));
            Piece p = NextBurst();
            p.Own = Shards(cells, 2);
            p.Filter.sharedMesh = p.Own;
            Place(p, tree.position, Color.white, 0.75f, 1f, 0.8f, 1.5f, true);
            p.Renderer.transform.rotation = tree.rotation;

            Pulse(middle, 15f, 0.9f, new Color(1f, 0.62f, 0.32f), 3f);
            float near = Mathf.InverseLerp(26f, 5f, Vector3.Distance(middle, transform.position));
            if (orbit != null) orbit.Shake(0.8f * near * shake);
            feel.PlaySound(feel.Sounds.Thud, 0.5f + 0.5f * near);
            feel.PlayBlock(Block.CoralPuff, 1f);
        }

        /// <summary>Sends a ring of light over the ground.</summary>
        public void Pulse(Vector3 centre, float radius, float seconds, Color color, float width)
        {
            // A big ring is not cut short by a small one.
            if (pulsing && pulseRadius > radius * 2f && Time.time - pulseStart < pulseTime * 0.7f) return;
            pulseCentre = centre;
            pulseRadius = radius;
            pulseTime = seconds;
            pulseStart = Time.time;
            pulseColor = color;
            pulseColor.a = width;
            pulsing = true;
        }

        // ---------------------------------------------------------------- moving things along

        void LateUpdate()
        {
            if (marker == null) return;
            float now = Time.time;
            Vector4 lamp = wick.LampPosition;
            lamp.w = 1f;

            beam.Renderer.enabled = beamPower > 0f;
            if (beamPower > 0f)
            {
                beam.Material.SetVector(FromId, beamFrom);
                beam.Material.SetVector(ToId, lamp);
                beam.Material.SetFloat(PowerId, beamPower);
            }
            if (loose.Renderer.enabled) loose.Material.SetVector(TargetId, lamp);

            foreach (Piece p in bursts)
            {
                if (!p.Renderer.enabled) continue;
                float age = now - p.Start;
                if (age >= p.Life)
                {
                    p.Renderer.enabled = false;
                    if (p.Own != null)
                    {
                        Destroy(p.Own);
                        p.Own = null;
                        p.Filter.sharedMesh = blockShards;
                    }
                    continue;
                }
                p.Material.SetFloat(AgeId, age);
                p.Material.SetVector(TargetId, lamp);
            }
            foreach (Piece p in forming)
            {
                if (!p.Renderer.enabled) continue;
                float k = (now - p.Start) / p.Life;
                p.Renderer.enabled = k < 1f;
                p.Material.SetFloat(FormId, p.Full * (1f - k * k));
            }

            if (!pulsing) return;
            float part = (now - pulseStart) / pulseTime;
            pulsing = part < 1f;
            // Runs out fast, slows down and fades. The width narrows, so nothing is left at the end.
            Vector4 ring = pulseCentre;
            ring.w = pulsing ? Mathf.Lerp(0.3f, pulseRadius, 1f - (1f - part) * (1f - part)) : 0f;
            Shader.SetGlobalVector(PulseId, ring);
            Color c = pulseColor * (1f - part);
            c.a = pulseColor.a * Mathf.Lerp(1f, 0.25f, part);
            Shader.SetGlobalVector(PulseColorId, c);
        }

        static Piece Oldest(List<Piece> list)
        {
            Piece best = list[0];
            foreach (Piece p in list)
            {
                if (!p.Renderer.enabled) return p;
                if (p.Own == null && (best.Own != null || p.Start < best.Start)) best = p;
            }
            return best;
        }

        Piece NextBurst()
        {
            Piece p = Oldest(bursts);
            if (p.Own != null) Destroy(p.Own);
            p.Own = null;
            p.Filter.sharedMesh = blockShards;
            return p;
        }

        static void Place(Piece p, Vector3 position, Color tint, float amount, float scale, float force, float life, bool toLantern)
        {
            p.Start = Time.time;
            p.Life = life;
            p.Renderer.transform.SetPositionAndRotation(position, Quaternion.identity);
            p.Material.SetColor(TintId, tint);
            p.Material.SetFloat(AmountId, amount);
            p.Material.SetFloat(ScaleId, scale);
            p.Material.SetFloat(ForceId, force);
            p.Material.SetFloat(LifeId, life);
            p.Material.SetFloat(AgeId, 0f);
            p.Renderer.enabled = true;
        }

        // ---------------------------------------------------------------- meshes

        static readonly Vector3[] Normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        /// <summary>A cube of size 1 around zero, wound to be seen from outside.</summary>
        static void AddBox(List<Vector3> corners, List<Vector3> normals, List<int> indices)
        {
            foreach (Vector3 n in Normals)
            {
                Vector3 u = new Vector3(n.y, n.z, n.x), v = Vector3.Cross(n, u);
                int s = corners.Count;
                corners.Add((n - u - v) * 0.5f);
                corners.Add((n + u - v) * 0.5f);
                corners.Add((n + u + v) * 0.5f);
                corners.Add((n - u + v) * 0.5f);
                for (int i = 0; i < 4; i++) normals.Add(n);
                indices.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
        }

        static Mesh Finish(string label, List<Vector3> corners, List<int> indices, Bounds bounds)
        {
            var mesh = new Mesh { name = label, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(corners);
            mesh.SetTriangles(indices, 0, false);
            mesh.bounds = bounds; // the shader moves things, so Unity cannot work this out itself
            return mesh;
        }

        static Mesh Box()
        {
            var corners = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();
            AddBox(corners, normals, indices);
            Mesh mesh = Finish("Block Cover", corners, indices, new Bounds(Vector3.zero, Vector3.one * 1.1f));
            mesh.SetNormals(normals);
            return mesh;
        }

        /// <summary>Splits blocks into little cubes. Each vertex knows the middle of its piece and of its block.</summary>
        static Mesh Shards(List<(Vector3 corner, Color color)> cells, int split)
        {
            var corners = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();
            var colors = new List<Color>();
            var centres = new List<Vector4>();
            var middles = new List<Vector3>();
            Vector3 whole = Vector3.zero;
            foreach (var (corner, _) in cells) whole += (corner + Vector3.one * 0.5f) / cells.Count;
            foreach (var (corner, color) in cells)
            for (int x = 0; x < split; x++)
            for (int y = 0; y < split; y++)
            for (int z = 0; z < split; z++)
            {
                if (cells.Count > 1 && (x + y + z) % 2 == 1) continue; // half as many for a whole tree
                AddBox(corners, normals, indices);
                Vector4 centre = corner + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) / split;
                centre.w = 0.92f / split;
                Vector3 middle = cells.Count > 1 ? Vector3.Lerp(corner + Vector3.one * 0.5f, whole, 0.15f) : whole;
                for (int i = 0; i < 24; i++)
                {
                    colors.Add(color.linear);
                    centres.Add(centre);
                    middles.Add(middle);
                }
            }
            Mesh mesh = Finish("Shards", corners, indices, new Bounds(whole, Vector3.one * 30f));
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, centres);
            mesh.SetUVs(1, middles);
            return mesh;
        }

        static Mesh Strip()
        {
            const int Steps = 22;
            var points = new List<Vector3>();
            var indices = new List<int>();
            for (int strand = 0; strand < 3; strand++)
            for (int i = 0; i <= Steps; i++)
            {
                int s = points.Count;
                points.Add(new Vector3((float)i / Steps, -1f, strand));
                points.Add(new Vector3((float)i / Steps, 1f, strand));
                if (i < Steps) indices.AddRange(new[] { s, s + 1, s + 2, s + 2, s + 1, s + 3 });
            }
            return Finish("Light Thread", points, indices, new Bounds(Vector3.zero, Vector3.one * 1000f));
        }
    }
}
