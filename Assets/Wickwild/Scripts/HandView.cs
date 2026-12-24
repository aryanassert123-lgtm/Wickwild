using UnityEngine;
using UnityEngine.Rendering;

namespace Wickwild
{
    /// <summary>The lantern as Wick sees it: held low at the right in first person, bobbing with the steps and thrust out to work.</summary>
    [DefaultExecutionOrder(10)] // after OrbitCamera has moved the view
    [RequireComponent(typeof(OrbitCamera))]
    public class HandView : MonoBehaviour
    {
        [SerializeField] WickController wick;
        [SerializeField] Vector3 hold = new Vector3(0.40f, -0.16f, 0.72f);
        [SerializeField, Range(0f, 2f)] float bob = 1f;

        OrbitCamera orbit;
        Transform lantern, lamp;
        Renderer[] parts;
        float stride, moving, work;
        Vector2 sway;
        Quaternion last;

        void Start()
        {
            orbit = GetComponent<OrbitCamera>();
            // Shares its materials with the real lantern, so both dissolve together in slides and climbs.
            lantern = Instantiate(wick.Lantern, transform);
            lantern.name = "Lantern In Hand";
            lantern.localScale = Vector3.one * 0.72f;
            foreach (Transform t in lantern.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = 0;
                if (t.name == "Lamp Light") lamp = t;
            }
            parts = lantern.GetComponentsInChildren<Renderer>();
            foreach (Renderer part in parts) part.shadowCastingMode = ShadowCastingMode.Off;
            last = transform.rotation;
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            bool show = orbit.FirstPerson;
            foreach (Renderer part in parts) part.enabled = show && wick.LanternShown;
            wick.SeenLamp = show ? lamp : null;
            if (!show || dt <= 0f) return;

            float speed = wick.IsGrounded ? wick.Velocity.magnitude : 0f;
            moving = Mathf.Lerp(moving, Mathf.Clamp01(speed / wick.RunSpeed), 1f - Mathf.Exp(-8f * dt));
            stride += speed * dt * 1.9f;
            work = Mathf.MoveTowards(work, wick.IsWorking ? 1f : 0f, dt * 7f);

            // The lantern lags a little behind when looking around.
            Vector3 turn = (Quaternion.Inverse(last) * transform.rotation).eulerAngles;
            last = transform.rotation;
            var want = new Vector2(Mathf.DeltaAngle(0f, turn.y), Mathf.DeltaAngle(0f, turn.x)) / dt * 0.0004f;
            sway = Vector2.Lerp(sway, Vector2.ClampMagnitude(want, 0.08f), 1f - Mathf.Exp(-10f * dt));

            var step = new Vector3(Mathf.Sin(stride) * 0.03f, -Mathf.Abs(Mathf.Cos(stride)) * 0.03f, 0f) * (moving * bob);
            var reach = new Vector3(-0.12f, 0.07f + 0.012f * Mathf.Sin(Time.time * 26f), 0.16f) * Mathf.SmoothStep(0f, 1f, work);
            lantern.localPosition = hold + step + reach + new Vector3(-sway.x, sway.y, 0f) + Vector3.forward * wick.Thrust * 0.14f;
            // Hangs straight down, whatever the angle of the view, but never tips over completely.
            float pitch = Mathf.DeltaAngle(0f, transform.eulerAngles.x);
            lantern.localRotation = Quaternion.Euler(-Mathf.Clamp(pitch, -35f, 35f), 0f, Mathf.Sin(stride) * 5f * moving + sway.x * 160f);
        }
    }
}
