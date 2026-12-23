using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Wickwild
{
    /// <summary>What water does to Wick, and what Wick does with water: currents, wading, and pouring or scooping springs.</summary>
    public partial class WickController
    {
        [Header("Water (F pours and scoops)")]
        [Tooltip("How hard running water pushes, in blocks per second.")]
        [SerializeField] float currentPush = 2.2f;
        [Tooltip("Walking speed in water up to the hips.")]
        [SerializeField, Range(0.3f, 1f)] float wadeSpeed = 0.75f;
        [Tooltip("Speed of being carried down a waterfall, and of swimming up it with Space.")]
        [SerializeField] float fallsSpeed = 3f;

        static readonly int PourState = Animator.StringToHash("Pour");

        /// <summary>Raised after water was poured (true) or scooped (false), with its position.</summary>
        public event Action<Vector3, bool> Poured;
        /// <summary>True with the head under water.</summary>
        public bool IsSubmerged => WaterDepth > playerHeight - 0.1f;
        public Vector3 HeadPosition => headBone.position + headBone.up * 0.3f;

        Vector3 drift;
        float nextPourTime;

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

        void UpdatePour()
        {
            bool asked = (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
                || (Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame);
            if (!asked || Time.time < nextPourTime || (mode != Mode.Free && mode != Mode.Swim)) return;
            nextPourTime = Time.time + 0.3f;

            // The block in front of the feet; one higher if a step is in the way, one lower if the ground drops.
            Vector3 ahead = transform.position + (FirstPerson ? Quaternion.Euler(0f, view.eulerAngles.y, 0f) * Vector3.forward : transform.forward) * (playerRadius + 0.75f);
            Vector3Int cell = world.CellAt(ahead + Vector3.up * (mode == Mode.Swim ? Mathf.Max(0.1f, WaterDepth - 0.2f) : 0.3f));
            if (world.SolidAt(cell)) cell += Vector3Int.up;
            else if (!world.IsSpring(cell) && !world.SolidAt(cell + Vector3Int.down)
                && (world.IsSpring(cell + Vector3Int.down) || world.SolidAt(cell + Vector3Int.down * 2))) cell += Vector3Int.down;
            if (!world.PourOrScoop(cell, out bool scooped)) return;

            if (mode == Mode.Free && IsGrounded && actualSpeed < 1f) animator.CrossFadeInFixedTime(PourState, 0.08f);
            Poured?.Invoke(world.transform.TransformPoint(cell + new Vector3(0.5f, 0.6f, 0.5f)), !scooped);
        }
    }
}
