using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// Animates the person model (ProjectSetup.BuildBody), a figure of rigid parts jointed at the hips, knees, shoulders,
    /// elbows and neck. Procedural and local: every machine works the pose out from what it already knows about the body
    /// (how fast it moves over the ground, crouching, sitting in a car, a gun in the hand), so nothing extra is sent over
    /// the network. Poses: idle (breathing), walk and run (stride, knee bend, arm swing, bob, lean), crouch, sit (in a
    /// car seat, hands on the wheel) and aim (right arm raised with the gun). Presentation only, no gameplay numbers.
    /// </summary>
    public sealed class BodyAnimator : MonoBehaviour
    {
        [SerializeField] Transform hips, torso, head;
        [SerializeField] Transform thighLeft, thighRight, shinLeft, shinRight;
        [SerializeField] Transform upperArmLeft, upperArmRight, forearmLeft, forearmRight;
        [Tooltip("Guns in the right hand: while one shows, the right arm is raised forward to hold it.")]
        [SerializeField] GameObject[] held = new GameObject[0];

        /// <summary>In a car seat (set by the avatar on every machine).</summary>
        public bool Seated { get; set; }
        /// <summary>
        /// Fits the sitting pose to a car: hips this high above the body's origin, leaning back this far so the head
        /// clears the roof (set by the avatar when it takes a seat).
        /// </summary>
        public void FitSeat(float hipsAboveOrigin, float reclineDegrees)
        {
            _seatDrop = _hipsRest.y - hipsAboveOrigin;
            _recline = reclineDegrees;
        }

        /// <summary>Crouching (set by the avatar on every machine).</summary>
        public bool Crouched { get; set; }
        /// <summary>Speed over the ground, smoothed (m/s): for tests.</summary>
        public float Speed => _speed;

        // How the walk looks (presentation, not gameplay).
        const float WalkStride = 1.5f, RunStride = 2.5f, RunFrom = 2.4f, RunTo = 5.5f, Blend = 14f;
        const float CrouchDrop = 0.36f;
        float _seatDrop = 0.7f, _recline = 12f;

        Vector3 _last, _hipsRest;
        float _speed, _phase, _gait;
        bool _started;

        void OnEnable() { _last = transform.position; _started = false; }

        void Awake() => _hipsRest = hips.localPosition;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // How fast the body moves over the ground (a seated body moves with its car: that is not walking).
            var delta = transform.position - _last;
            _last = transform.position;
            delta.y = 0f;
            float now = _started && !Seated ? delta.magnitude / dt : 0f;
            _started = true;
            if (now > 15f) now = 0f;                                    // teleported
            _speed = Mathf.Lerp(_speed, now, 1f - Mathf.Exp(-10f * dt));
            float run = Mathf.Clamp01((_speed - RunFrom) / (RunTo - RunFrom));
            _gait = Mathf.MoveTowards(_gait, Mathf.Clamp01(_speed / 1.2f), 4f * dt);
            float stride = Mathf.Lerp(WalkStride, RunStride, run);
            _phase = Mathf.Repeat(_phase + _speed * dt / stride * Mathf.PI * 2f, Mathf.PI * 2f);

            bool aiming = false;
            foreach (var gun in held) aiming |= gun != null && gun.activeSelf;

            float sin = Mathf.Sin(_phase), cos = Mathf.Cos(_phase), g = _gait;
            float t = Time.time;

            // Legs: thighs swing (negative pitch = forward), knees bend while the foot swings through.
            float legSwing = Mathf.Lerp(26f, 46f, run) * g;
            float knee = Mathf.Lerp(38f, 95f, run) * g, kneeBase = Mathf.Lerp(4f, 16f, run) * g;
            float thighL = -legSwing * sin, thighR = legSwing * sin;
            float shinL = kneeBase + knee * Mathf.Max(0f, cos), shinR = kneeBase + knee * Mathf.Max(0f, -cos);

            // Arms swing against the legs; elbows bend more when running.
            float armSwing = Mathf.Lerp(20f, 48f, run) * g;
            float armL = armSwing * sin, armR = -armSwing * sin;
            float elbowL = -(6f + Mathf.Lerp(10f, 80f, run) * g), elbowR = elbowL;
            float armOut = 4f;                                          // arms hang a little away from the body

            // Body: bob down as the legs part, lean into a run, twist against the stride, breathe when still.
            float bob = -Mathf.Lerp(0.025f, 0.07f, run) * g * Mathf.Abs(sin);
            float lean = Mathf.Lerp(3f, 14f, run) * g + Mathf.Sin(t * 1.7f) * 1.2f * (1f - g);
            float twist = sin * Mathf.Lerp(5f, 9f, run) * g;
            float drop = 0f;

            if (Crouched && !Seated)
            {
                drop = CrouchDrop;
                thighL = thighL * 0.5f - 70f; thighR = thighR * 0.5f - 70f;
                shinL = shinL * 0.5f + 100f; shinR = shinR * 0.5f + 100f;
                lean += 22f;
                armL *= 0.5f; armR *= 0.5f;
                elbowL = elbowR = -40f;
                bob *= 0.5f;
            }
            if (Seated)
            {
                drop = _seatDrop; bob = 0f; twist = 0f;
                lean = -_recline;                                       // leaning back in the seat
                thighL = thighR = -86f;
                shinL = shinR = 84f;
                armL = armR = -42f;                                     // hands forward on the wheel
                elbowL = elbowR = -38f;
                armOut = 10f;
            }
            if (aiming)
            {
                armR = -86f - lean;                                     // the gun level with the eyes
                elbowR = 0f;
                twist *= 0.3f;
            }

            float k = 1f - Mathf.Exp(-Blend * dt);
            hips.localPosition = Vector3.Lerp(hips.localPosition, _hipsRest + Vector3.up * (bob - drop), Seated || Crouched ? k : 1f);
            Pose(torso, lean, twist, 0f, k);
            Pose(head, -lean * 0.6f, -twist * 0.6f, 0f, k);
            Pose(thighLeft, thighL, 0f, 0f, k);
            Pose(thighRight, thighR, 0f, 0f, k);
            Pose(shinLeft, shinL, 0f, 0f, k);
            Pose(shinRight, shinR, 0f, 0f, k);
            Pose(upperArmLeft, armL - lean * 0.5f, 0f, -armOut, k);
            Pose(upperArmRight, armR - (aiming ? 0f : lean * 0.5f), 0f, armOut, k);
            Pose(forearmLeft, elbowL, 0f, 0f, k);
            Pose(forearmRight, elbowR, 0f, 0f, k);
        }

        static void Pose(Transform part, float pitch, float yaw, float roll, float k)
        {
            part.localRotation = Quaternion.Slerp(part.localRotation, Quaternion.Euler(pitch, yaw, roll), k);
        }
    }
}
