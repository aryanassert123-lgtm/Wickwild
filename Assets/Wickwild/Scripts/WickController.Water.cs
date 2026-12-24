using UnityEngine;

namespace Wickwild
{
    /// <summary>What water does to Wick: currents, falls and wading.</summary>
    public partial class WickController
    {
        [Header("Water")]
        [Tooltip("How hard running water pushes, in blocks per second.")]
        [SerializeField] float currentPush = 2.2f;
        [Tooltip("Walking speed in water up to the hips.")]
        [SerializeField, Range(0.3f, 1f)] float wadeSpeed = 0.75f;
        [Tooltip("Speed of being carried down a waterfall, and of swimming up it with Space.")]
        [SerializeField] float fallsSpeed = 3f;

        /// <summary>True with the head under water.</summary>
        public bool IsSubmerged => WaterDepth > playerHeight - 0.1f;
        public Vector3 HeadPosition => headBone.position + headBone.up * 0.3f;

        Vector3 drift;

        /// <summary>The water's own movement, added on top of Wick's.</summary>
        Vector3 Drift(float dt)
        {
            Vector3 push = Vector3.zero;
            if (WaterDepth > 0.1f)
            {
                // A swimmer is carried by the surface, and in a waterfall only the water right here counts.
                Vector3 at = transform.position + Vector3.up * (inFalls ? 0.3f : Mathf.Max(0f, WaterDepth - 0.15f));
                push = Vector3.ProjectOnPlane(world.FlowAt(at), Vector3.up) * (currentPush * Mathf.Clamp01(WaterDepth / 0.6f));
            }
            drift = Vector3.MoveTowards(drift, push, 8f * dt);
            return drift;
        }
    }
}
