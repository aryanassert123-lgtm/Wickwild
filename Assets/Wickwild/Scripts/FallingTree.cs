using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>A cut tree: creaks, tips over its stump faster and faster, and bursts into pieces where it lands.</summary>
    public class FallingTree : MonoBehaviour
    {
        const float Pull = 4.6f;       // how strongly gravity tips it
        const float LandedShare = 0.2f; // this share of its blocks in the ground counts as landed

        BlockWorld world;
        BlockTool tool;
        BlockEffects effects;
        Vector3[] points;
        Block[] kinds;
        Mesh mesh;
        Vector3 axis;
        Quaternion upright;
        float angle = 0.07f, speed = 0.12f, nextCheck;

        public void Setup(BlockWorld blockWorld, BlockTool owner, BlockEffects fx, List<Vector3Int> cells, Vector3Int cut, Vector3 direction)
        {
            world = blockWorld;
            tool = owner;
            effects = fx;
            mesh = world.MeshOf(cells);

            // Tips over the far edge of the stump.
            Vector3 pivot = cut + new Vector3(0.5f, 0f, 0.5f) + world.transform.InverseTransformDirection(direction) * 0.45f;
            transform.SetPositionAndRotation(world.transform.TransformPoint(pivot), world.transform.rotation);
            upright = transform.rotation;
            axis = Vector3.Cross(Vector3.up, direction);

            var model = new GameObject("Blocks", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            model.SetParent(transform, false);
            model.localPosition = -pivot;
            model.GetComponent<MeshFilter>().sharedMesh = mesh;
            model.GetComponent<MeshRenderer>().sharedMaterial = world.BlockMaterial;

            points = new Vector3[cells.Count];
            kinds = new Block[cells.Count];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = cells[i] + Vector3.one * 0.5f - pivot;
                kinds[i] = world.BlockIn(cells[i]);
            }
            world.Remove(cells);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            speed += Pull * Mathf.Sin(angle) * dt;
            angle += speed * dt;
            transform.rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis) * upright;
            if (angle < 0.35f || Time.time < nextCheck) return;
            nextCheck = Time.time + 0.03f;

            int inside = 0;
            foreach (Vector3 p in points) if (world.SolidAt(world.CellAt(transform.TransformPoint(p)))) inside++;
            if (inside >= points.Length * LandedShare || angle > 1.75f) Land();
        }

        void Land()
        {
            Vector3 middle = Vector3.zero;
            foreach (Vector3 p in points) middle += transform.TransformPoint(p) / points.Length;
            effects.OnTreeLanded(transform, points, kinds, middle);
            for (int i = 0; i < kinds.Length; i++) tool.Collect(kinds[i]);
            enabled = false;
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
