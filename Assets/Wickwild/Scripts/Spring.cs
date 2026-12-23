using UnityEngine;

namespace Wickwild
{
    /// <summary>A small damped spring for bouncy motion. Stays stable at low frame rates.</summary>
    public struct Spring
    {
        public float Value, Speed;

        public void Kick(float speed) => Speed += speed;

        public float Step(float dt, float stiffness, float damping, float target = 0f)
        {
            dt = Mathf.Min(dt, 0.1f);
            int steps = Mathf.CeilToInt(dt / 0.008f);
            float h = steps > 0 ? dt / steps : 0f;
            for (int i = 0; i < steps; i++)
            {
                Speed += ((target - Value) * stiffness - Speed * damping) * h;
                Value += Speed * h;
            }
            return Value;
        }
    }
}
