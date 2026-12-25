using UnityEngine;

namespace Wickwild
{
    /// <summary>Free flight and jumps across the map, for the cheat panel. Walking knows nothing about it.</summary>
    public partial class WickController
    {
        /// <summary>Wick flies: the keys go where the view looks, Space goes up, C goes down, Shift is three times as fast.</summary>
        public static bool Flying { get; set; }
        public static float FlySpeed { get; set; } = 16f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void StopFlying() { Flying = false; FlySpeed = 16f; }

        Vector3 flight;

        void Fly(Vector2 input, bool fast, bool up, bool down, float dt)
        {
            if (dt <= 0f) return;
            if (mode != Mode.Free) ResetMoves();
            Vector3 way = Vector3.ProjectOnPlane(view.right, Vector3.up).normalized * input.x + view.forward * input.y;
            way += Vector3.up * ((up ? 1f : 0f) - (down ? 1f : 0f));
            flight = Vector3.Lerp(flight, Vector3.ClampMagnitude(way, 1f) * (FlySpeed * (fast ? 3f : 1f)), 1f - Mathf.Exp(-8f * dt));

            var flat = new Vector3(flight.x, 0f, flight.z);
            if (flat.sqrMagnitude > 0.5f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat), 1f - Mathf.Exp(-turnSpeed * dt));
            Vector3 before = transform.position;
            body.stepOffset = 0.05f;
            // In short steps, so that great speed does not carry Wick through a wall.
            Vector3 left = flight * dt;
            for (int i = 0; i < 12 && left.sqrMagnitude > 0.000001f; i++)
            {
                Vector3 step = Vector3.ClampMagnitude(left, 0.5f);
                if (i == 11) step = left;
                body.Move(step);
                left -= step;
            }
            planarVelocity = Vector3.zero;
            verticalSpeed = 0f;
            jumping = false;
            Vector3 moved = transform.position - before;
            moved.y = 0f;
            Velocity = moved / dt;
            actualSpeed = Velocity.magnitude;
            visualY = transform.position.y; // the body keeps up at any speed
        }

        /// <summary>Puts Wick somewhere else at once. The land there is made while they wait.</summary>
        public void JumpTo(Vector3 place)
        {
            flight = Vector3.zero;
            PutAt(place);
            world.LastGround = place;
        }
        public void JumpHome()
        {
            flight = Vector3.zero;
            Respawn();
        }
    }
}
