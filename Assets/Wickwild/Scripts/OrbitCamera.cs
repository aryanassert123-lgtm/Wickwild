using UnityEngine;
using UnityEngine.InputSystem;

namespace Wickwild
{
    /// <summary>
    /// First person through Wick's eyes, or third person from behind; V switches. Move the mouse to look,
    /// Alt + scroll zooms the third-person view, Esc frees the cursor.
    /// </summary>
    public class OrbitCamera : MonoBehaviour
    {
        [SerializeField] WickController target;

        [Header("First Person (V switches)")]
        [SerializeField] bool firstPerson = false;
        [SerializeField, Range(50f, 100f)] float firstPersonFieldOfView = 70f;
        [SerializeField, Range(1f, 1.6f)] float eyeHeight = 1.5f;

        [Header("Third Person")]
        [SerializeField] float distance = 7.5f;
        [SerializeField] float minDistance = 3f;
        [SerializeField] float maxDistance = 14f;
        [SerializeField] float lookHeight = 1.3f;
        [SerializeField] float mouseSensitivity = 0.12f;
        [SerializeField] float stickSensitivity = 150f;
        [SerializeField] float yaw = 40f;
        [SerializeField] float pitch = 20f;

        [Tooltip("Moves the view to the side, so Wick does not stand in front of the crosshair. 0 centres it.")]
        [SerializeField, Range(-1.5f, 1.5f)] float shoulder = 0.85f;

        [Header("Feel")]
        [Tooltip("0 turns off the camera delay, run zoom and landing dip.")]
        [SerializeField, Range(0f, 1f)] float motionAmount = 1f;
        [SerializeField] float followTime = 0.07f;
        [SerializeField] float verticalFollowTime = 0.11f;
        [SerializeField] float runFieldOfView = 6f;

        float currentDistance, baseFieldOfView;
        Vector3 followed;
        Spring dip;
        Camera lens;
        bool diving;
        float shoulderNow, trauma, tilt;
        bool inHole;

        public bool FirstPerson => firstPerson;
        public static bool ZoomKeyHeld => Keyboard.current != null && Keyboard.current.altKey.isPressed;

        void Switch()
        {
            firstPerson = !firstPerson;
            tilt = 0f;
            followed = Focus();
            lens.fieldOfView = firstPerson ? firstPersonFieldOfView : baseFieldOfView;
        }

        /// <summary>Shakes the view: 0.2 is a nudge, 1 is a crash.</summary>
        public void Shake(float amount) => trauma = Mathf.Clamp01(Mathf.Max(trauma, amount * GameOptions.Part(GameOptions.Kind.Shake)));

        void Start()
        {
            currentDistance = distance;
            lens = GetComponent<Camera>();
            baseFieldOfView = lens.fieldOfView;
            if (firstPerson) lens.fieldOfView = firstPersonFieldOfView;
            followed = Focus();
            target.Landed += OnLanded;
            SetCursor(true);
        }

        void OnDestroy()
        {
            if (target != null) target.Landed -= OnLanded;
        }

        void OnLanded(float fallSpeed) => dip.Kick(-Mathf.InverseLerp(5f, 20f, fallSpeed) * 4.5f);

        Vector3 Focus()
        {
            Vector3 p = target.transform.position;
            p.y = target.SmoothedHeight + lookHeight - target.LowPose * 0.65f;
            if (diving) p.y -= 0.45f; // lying in the water, not standing
            return p;
        }

        /// <summary>Trails slightly behind Wick. Looking around with the mouse stays instant.</summary>
        Vector3 Follow(float dt, int mask)
        {
            Vector3 focus = Focus();
            if ((focus - followed).sqrMagnitude > 25f) followed = focus; // respawned

            float flat = 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, followTime * motionAmount));
            float up = 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, verticalFollowTime * motionAmount));
            followed = new Vector3(Mathf.Lerp(followed.x, focus.x, flat), Mathf.Lerp(followed.y, focus.y, up), Mathf.Lerp(followed.z, focus.z, flat));

            // Never let the trailing point end up inside a block.
            Vector3 lag = followed + Vector3.up * (dip.Step(dt, 170f, 20f) * motionAmount) - focus;
            float length = lag.magnitude;
            if (length > 0.01f && Physics.SphereCast(focus, 0.2f, lag / length, out RaycastHit hit, length, mask, QueryTriggerInteraction.Ignore))
                lag *= hit.distance / length;
            return focus + lag;
        }

        public void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        /// <summary>Follows a diving Wick below the surface instead of looking down through it.</summary>
        float StayUnder(Vector3 focus, Vector3 back, float wanted)
        {
            // Two depths, so the view does not jump back and forth at the surface.
            diving = target.IsSwimming && target.WaterDepth > (diving ? 1.9f : 2.3f);
            if (!diving || back.y <= 0.01f) return wanted;
            float room = target.transform.position.y + target.WaterDepth - 0.35f - focus.y;
            return Mathf.Clamp(room / back.y, 1.8f, wanted);
        }

        /// <summary>
        /// In a hole with walls all around there is no room behind Wick, so the view swings up and looks in from above.
        /// Returns the extra pitch that gives the best view; 0 everywhere else.
        /// </summary>
        float HoleTilt(Vector3 focus, float wanted, int mask)
        {
            int walls = 0;
            for (int i = 0; i < 4; i++)
                if (Physics.Raycast(focus, Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward, 1.1f, mask, QueryTriggerInteraction.Ignore)) walls++;
            inHole = walls >= (inHole ? 3 : 4);
            if (!inHole) return 0f;

            float best = pitch, most = 0f;
            for (float p = Mathf.Max(pitch, 0f); ; p = Mathf.Min(p + 8f, 88f))
            {
                float free = Physics.SphereCast(focus, 0.2f, Quaternion.Euler(p, yaw, 0f) * Vector3.back, out RaycastHit hit, wanted, mask, QueryTriggerInteraction.Ignore) ? hit.distance : wanted;
                if (free > most + 0.3f) { most = free; best = p; }
                if (p >= 88f || free >= wanted) break;
            }
            return best - pitch;
        }

        /// <summary>How far to the side there is room. Gives way to walls at once and comes back slowly.</summary>
        float Shoulder(Vector3 focus, Vector3 right, int mask)
        {
            float side = Mathf.Sign(shoulder), room = inHole ? 0.01f : Mathf.Abs(shoulder);
            if (Mathf.Abs(shoulder) < 0.01f) return 0f;
            if (Physics.SphereCast(focus, 0.22f, right * side, out RaycastHit hit, room, mask, QueryTriggerInteraction.Ignore)) room = hit.distance;
            shoulderNow = room < shoulderNow ? room : Mathf.Lerp(shoulderNow, room, 1f - Mathf.Exp(-6f * Time.deltaTime));
            return shoulderNow * side;
        }

        void LateUpdate()
        {
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame && !BlockTool.BagOpen && !GameMenu.Open && !CheatPanel.Open) SetCursor(true);
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Vector2 delta = mouse.delta.ReadValue() * (mouseSensitivity * GameOptions.Part(GameOptions.Kind.Mouse));
                    yaw += delta.x;
                    pitch -= delta.y;
                    float scroll = mouse.scroll.ReadValue().y;
                    if (scroll != 0f && ZoomKeyHeld) distance -= Mathf.Sign(scroll) * 0.8f;
                }
            }
            if (Gamepad.current != null)
            {
                Vector2 stick = Gamepad.current.rightStick.ReadValue() * (stickSensitivity * Time.deltaTime);
                yaw += stick.x;
                pitch -= stick.y;
            }
            bool switched = (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame)
                || (Gamepad.current != null && Gamepad.current.rightStickButton.wasPressedThisFrame);
            if (switched && !GameMenu.Open) Switch();
            target.FirstPerson = firstPerson;
            pitch = firstPerson ? Mathf.Clamp(pitch, -88f, 88f) : Mathf.Clamp(pitch, -45f, 75f);
            distance = Mathf.Clamp(distance, minDistance, maxDistance);

            if (firstPerson)
            {
                LookThroughEyes(Time.deltaTime);
                return;
            }
            int mask = ~(1 << target.gameObject.layer);
            Vector3 focus = Follow(Time.deltaTime, mask);
            float room = distance + 2f * target.GlidePose * motionAmount;
            tilt = Mathf.Lerp(tilt, HoleTilt(focus, room, mask), 1f - Mathf.Exp(-9f * Time.deltaTime));
            Quaternion rotation = Quaternion.Euler(pitch + tilt, yaw, 0f);
            Vector3 back = rotation * Vector3.back;
            focus += rotation * Vector3.right * Shoulder(focus, rotation * Vector3.right, mask);

            // Pull in at once when a block is in the way, ease back out afterwards.
            float allowed = room;
            allowed = StayUnder(focus, back, allowed);
            if (Physics.SphereCast(focus, 0.25f, back, out RaycastHit hit, allowed, mask, QueryTriggerInteraction.Ignore))
                allowed = Mathf.Max(0.15f, hit.distance);
            currentDistance = allowed < currentDistance
                ? allowed
                : Mathf.Lerp(currentDistance, allowed, 1f - Mathf.Exp(-6f * Time.deltaTime));

            // Closer than this the view would be inside the hood, so Wick is left out and you look through Wick's eyes.
            int wick = 1 << target.gameObject.layer;
            if (currentDistance < 0.95f) lens.cullingMask &= ~wick; else lens.cullingMask |= wick;

            float running = Mathf.InverseLerp(target.WalkSpeed, target.RunSpeed, target.Velocity.magnitude);
            float view = baseFieldOfView + running * runFieldOfView * motionAmount;
            lens.fieldOfView = Mathf.Lerp(lens.fieldOfView, view, 1f - Mathf.Exp(-5f * Time.deltaTime));

            transform.SetPositionAndRotation(focus + back * currentDistance, rotation * Trembling());
        }

        Quaternion Trembling()
        {
            if (trauma <= 0f) return Quaternion.identity;
            trauma = Mathf.Max(0f, trauma - Time.deltaTime * 1.3f);
            float force = trauma * trauma * motionAmount, clock = Time.time * 26f;
            return Quaternion.Euler((Mathf.PerlinNoise(clock, 1f) - 0.5f) * 7f * force, (Mathf.PerlinNoise(clock, 5f) - 0.5f) * 7f * force, (Mathf.PerlinNoise(clock, 9f) - 0.5f) * 9f * force);
        }

        /// <summary>No delay and no distance: the crosshair is exactly where Wick looks.</summary>
        void LookThroughEyes(float dt)
        {
            Vector3 eye = target.transform.position;
            // Eyes sink in a slide, and stay below the block above the head.
            eye.y = Mathf.Min(target.SmoothedHeight, eye.y + 0.1f) + Mathf.Lerp(eyeHeight, 0.62f, target.LowPose);
            eye.y += Mathf.Min(0f, dip.Step(dt, 170f, 20f)) * motionAmount;
            diving = false;
            lens.cullingMask &= ~(1 << target.gameObject.layer);
            float running = Mathf.InverseLerp(target.WalkSpeed, target.RunSpeed, target.Velocity.magnitude);
            float wide = firstPersonFieldOfView + GameOptions.Get(GameOptions.Kind.View) - 70f + running * runFieldOfView * motionAmount;
            lens.fieldOfView = Mathf.Lerp(lens.fieldOfView, wide, 1f - Mathf.Exp(-5f * dt));
            transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0f) * Trembling());
            currentDistance = 0.95f; // switching back swings out from here
        }
    }
}
