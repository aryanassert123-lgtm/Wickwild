using System.Linq;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// How the body goes along with a blow, on top of the animation: it coils up, whips round, steps into a wide stance with
    /// bent knees, and swings out softly. Every part is a spring, so nothing stops dead.
    /// </summary>
    public partial class WickController
    {
        /// <summary>A pose of the body. Angles in degrees; crouch and stance in blocks.</summary>
        public struct Body
        {
            public float Twist, Bend, Side, Crouch, Stance, Arm, Hop;
            public Body(float twist, float bend, float side, float crouch, float stance, float arm, float hop = 0f) { Twist = twist; Bend = bend; Side = side; Crouch = crouch; Stance = stance; Arm = arm; Hop = hop; }
        }

        static readonly int StrideId = Animator.StringToHash("Stride");
        static readonly int BlowRateId = Animator.StringToHash("Blow Rate");
        Body wantedBody;
        float bodyStiff = 200f, bodyUntil = -1f, stanceWeight, capeSwirl;
        Spring twist, bend, side, crouch, stance, arm, hop;
        Transform hipsBone, footL, footR;
        float hipTurn, spin;
        int spinFrame = -9;

        /// <summary>True while the legs walk backwards, because Wick attacks one way and goes the other.</summary>
        public bool StepsBack { get; private set; }

        /// <summary>Turns the whole body once round in a jump, for a blow in the middle of walking. Call it every frame.</summary>
        public void Whirl(float degrees)
        {
            spin = degrees;
            spinFrame = Time.frameCount;
        }

        /// <summary>The hips go where Wick walks while the chest stays on the target.</summary>
        void TurnHips(float dt)
        {
            float to = 0f;
            bool back = false;
            if (Time.time < upperUntil && stepping && mode == Mode.Free && IsGrounded && actualSpeed > 0.8f)
            {
                to = Vector3.SignedAngle(transform.forward, Velocity, Vector3.up);
                back = Mathf.Abs(to) > (StepsBack ? 80f : 100f);
                if (back) to -= Mathf.Sign(to) * 180f;
            }
            if (back != StepsBack)
            {
                StepsBack = back;
                animator.SetFloat(StrideId, back ? -1f : 1f);
            }
            hipTurn = Mathf.Lerp(hipTurn, to, 1f - Mathf.Exp(-14f * dt));
        }

        /// <summary>The pose the body springs to for now. Stiffness decides how fast: about 90 is soft, 600 a whip.</summary>
        public void Lean(Body pose, float stiffness)
        {
            wantedBody = pose;
            bodyStiff = stiffness;
            bodyUntil = Time.time + 0.12f;
        }

        /// <summary>How fast fighting animations run, 1 for their own speed.</summary>
        public void MoveRate(float rate) => animator.SetFloat(BlowRateId, rate);

        void PoseFight(float dt)
        {
            TurnHips(dt);
            bool fighting = Time.time < bodyUntil && mode == Mode.Free;
            Body to = fighting ? wantedBody : default;
            float k = fighting ? bodyStiff : 120f, d = 2f * Mathf.Sqrt(k) * (fighting && k > 300f ? 0.62f : 0.72f); // a little too far, and back
            twist.Step(dt, k, d, to.Twist);
            bend.Step(dt, k, d, to.Bend);
            side.Step(dt, k, d, to.Side);
            crouch.Step(dt, k, d * 1.1f, to.Crouch);
            stance.Step(dt, Mathf.Min(k, 320f), d, to.Stance);
            arm.Step(dt, k * 0.55f, d * 0.6f, to.Arm);
            hop.Step(dt, Mathf.Min(k, 260f), d, to.Hop);
            capeSwirl = Mathf.Lerp(capeSwirl, Mathf.Clamp(-twist.Speed * 0.06f, -48f, 48f), 1f - Mathf.Exp(-13f * dt));
            float most = Mathf.Abs(twist.Value) + Mathf.Abs(bend.Value) + Mathf.Abs(crouch.Value) * 90f + Mathf.Abs(stance.Value) * 60f + Mathf.Abs(hipTurn);
            bool whirling = Time.frameCount - spinFrame <= 1;
            // The legs only join in while Wick stands; walking legs know their own way.
            stanceWeight = Mathf.MoveTowards(stanceWeight, IsGrounded && actualSpeed < 3.4f && !Walking && mode == Mode.Free ? 1f : 0f, dt * 9f);
            if (most < 0.3f && !whirling || mode != Mode.Free) return;

            if (hipsBone == null)
            {
                Transform[] all = animator.GetComponentsInChildren<Transform>(true);
                hipsBone = all.First(t => t.name == "hips");
                footL = all.First(t => t.name == "foot.l");
                footR = all.First(t => t.name == "foot.r");
            }
            Vector3 up = Vector3.up, ahead = transform.forward, right = transform.right;
            Vector3 left0 = footL.position, right0 = footR.position;
            Quaternion leftTurn = footL.rotation, rightTurn = footR.rotation;

            // ---- hips: a third of the turn, and all of the weight
            float w = stanceWeight, bow = bend.Value * Mathf.Lerp(0.4f, 1f, w); // running already leans forward
            hipsBone.position += up * (hop.Value - crouch.Value * w) + ahead * (0.10f * Mathf.Abs(stance.Value) * w);
            Turn(hipsBone, up, twist.Value * 0.34f * w + hipTurn + (whirling ? spin : 0f));
            Turn(spineBone, up, -hipTurn);
            Turn(hipsBone, right, bow * 0.25f);
            // ---- chest: the rest, bent sideways into the blow
            Turn(spineBone, up, twist.Value * (1f - 0.34f * w) * 0.62f);
            Turn(spineBone, right, bow * 0.75f);
            Turn(spineBone, ahead, side.Value);
            // ---- eyes stay on the target
            Turn(headBone, up, -twist.Value * 0.5f);
            Turn(headBone, right, -bow * 0.55f);
            Turn(headBone, ahead, -side.Value * 0.6f);
            // ---- the free arm swings out against the blow
            Turn(upperArmL, ahead, -arm.Value);
            Turn(upperArmL, up, -twist.Value * 0.35f);
            Turn(lowerArmL, ahead, -arm.Value * 0.35f);

            if (w <= 0.01f) return;
            // ---- feet: one step forward, one back, and they stay on the ground
            float step = stance.Value * w, lift = up.y * Mathf.Max(0f, hop.Value);
            Vector3 l = left0 + ahead * step - right * (0.05f * Mathf.Abs(step) * 2f) + up * lift, r = right0 - ahead * step + right * (0.05f * Mathf.Abs(step) * 2f) + up * lift;
            BendLeg(upperLegL, lowerLegL, footL, l, ahead);
            BendLeg(upperLegR, lowerLegR, footR, r, ahead);
            // Heel of the rear foot comes up.
            footL.rotation = Quaternion.AngleAxis(Mathf.Clamp(-step, 0f, 1f) * 70f, right) * leftTurn;
            footR.rotation = Quaternion.AngleAxis(Mathf.Clamp(step, 0f, 1f) * 70f, right) * rightTurn;
        }

        /// <summary>Bends a leg so that its foot stands where it should, with the knee to the front.</summary>
        static void BendLeg(Transform upper, Transform lower, Transform foot, Vector3 target, Vector3 ahead)
        {
            Vector3 a = upper.position;
            float one = Vector3.Distance(a, lower.position), two = Vector3.Distance(lower.position, foot.position);
            Vector3 to = target - a;
            float reach = Mathf.Clamp(to.magnitude, Mathf.Abs(one - two) + 0.01f, (one + two) * 0.995f);
            to = to.normalized;
            float along = (one * one - two * two + reach * reach) / (2f * reach), out_ = Mathf.Sqrt(Mathf.Max(0f, one * one - along * along));
            Vector3 front = Vector3.ProjectOnPlane(ahead, to).normalized, knee = a + to * along + front * out_;
            upper.rotation = Quaternion.FromToRotation(lower.position - a, knee - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(foot.position - lower.position, a + to * reach - lower.position) * lower.rotation;
        }
    }
}
