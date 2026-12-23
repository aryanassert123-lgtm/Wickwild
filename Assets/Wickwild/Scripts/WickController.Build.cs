using UnityEngine;

namespace Wickwild
{
    /// <summary>Wick's part in breaking and placing: holding the lantern out toward the block. Never changes how Wick moves.</summary>
    public partial class WickController
    {
        /// <summary>False while climbing, sliding, rolling or gliding: both hands are busy.</summary>
        public bool HandsFree => (mode == Mode.Free || mode == Mode.Swim) && body.enabled;
        /// <summary>Where the player sees the lamp: in Wick's hand, or in first person the one in front of the view.</summary>
        public Vector3 LampPosition => SeenLamp != null ? SeenLamp.position : lampPoint.position;
        public Transform SeenLamp { get; set; }
        public Transform Lantern => lantern;
        /// <summary>Seen through Wick's own eyes, so what is ahead is where the player looks.</summary>
        public bool FirstPerson { get; set; }
        public bool IsWorking => Time.time < reachUntil;
        public float Thrust => thrust;
        public float Height => playerHeight;

        float lit = 1f, dousedUntil;

        /// <summary>True while a Snuffer has put the lantern out.</summary>
        public bool IsDoused => Time.time < dousedUntil;
        /// <summary>Puts the lantern out for a while. It lights itself again.</summary>
        public void Douse(float seconds) => dousedUntil = Time.time + seconds;

        Vector3 reachPoint;
        float reachUntil, reachPose, thrust;

        /// <summary>Points the lantern at something for a moment. Call it every frame to keep it there.</summary>
        public void HoldLanternTo(Vector3 point, bool push = false)
        {
            reachPoint = point;
            reachUntil = Time.time + 0.18f;
            if (push) thrust = 1f;
        }

        void PoseReach(float dt)
        {
            bool reaching = Time.time < reachUntil && mode == Mode.Free;
            reachPose = Mathf.MoveTowards(reachPose, reaching ? 1f : 0f, dt * (reaching ? 9f : 5f));
            thrust = Mathf.MoveTowards(thrust, 0f, dt * 5f);
            if (reachPose <= 0f) return;

            Vector3 toward = reachPoint - transform.position;
            toward.y = 0f;
            // Only turns while standing still. While walking, the feet decide where Wick faces.
            if (reaching && planarVelocity.sqrMagnitude < 0.04f && toward.sqrMagnitude > 0.1f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toward), 1f - Mathf.Exp(-turnSpeed * dt));

            float weight = Mathf.SmoothStep(0f, 1f, reachPose);
            Vector3 aim = (reachPoint - upperArmR.position).normalized;
            aim = (aim + transform.right * 0.18f + Vector3.up * (0.22f + 0.05f * Mathf.Sin(Time.time * 23f))).normalized;
            Turn(spineBone, transform.right, (4f + 12f * thrust) * weight);
            Aim(upperArmR, aim, weight);
            Aim(lowerArmR, (aim + Vector3.up * (0.25f - 0.4f * thrust)).normalized, weight);
            Turn(headBone, transform.right, Mathf.Clamp(-aim.y * 22f, -14f, 18f) * weight);
        }
    }
}
