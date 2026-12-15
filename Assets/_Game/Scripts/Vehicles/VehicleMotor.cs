using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>
    /// Arcade driving physics (GDD §7): four suspension rays and a simple tyre model on one Rigidbody.
    /// Simulates only where this machine has authority over the vehicle (the driver's client, or the
    /// server for an empty car). Everyone else sees the replicated transform.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class VehicleMotor : MonoBehaviour
    {
        [SerializeField] VehicleDef def;
        [SerializeField] Balance balance;

        const float RayStartHeight = 0.6f;
        const float WheelRadius = 0.35f;
        const float SuspensionRest = 0.45f;      // free length below the ray start, excluding the wheel
        const float RestCompression = 0.2f;
        const float DampingRatio = 0.7f;
        const float AntiRoll = 0.8f;             // 1 = tyre forces act at centre-of-mass height

        Rigidbody _rb;
        readonly Vector3[] _wheelLocal = new Vector3[4];   // FL, FR, RL, RR
        readonly float[] _tireGrip = { 1f, 1f, 1f, 1f };
        float _steer;
        Vector3 _lastPosition;
        Vector3 _seenVelocity;
        bool _hasLastPosition;

        // ---- inputs (set by the local driver each frame) ----
        public float Throttle { get; set; }
        public float Steer { get; set; }
        public bool Handbrake { get; set; }

        // ---- state others may change ----
        public bool Simulate { get; set; }
        public bool EngineOn { get; set; } = true;
        public float SpeedFactor { get; set; } = 1f;

        // ---- read-outs ----
        public VehicleDef Def => def;
        public Rigidbody Body => _rb;
        public int GroundedWheels { get; private set; }
        public float ForwardSpeed => Vector3.Dot(_rb.linearVelocity, transform.forward);
        public float SpeedKmh => _rb.linearVelocity.magnitude * 3.6f;
        /// <summary>
        /// The car's speed on any machine: the body's own where this machine simulates it, otherwise measured from
        /// the replicated motion (a car someone else drives is kinematic here and reports no velocity).
        /// </summary>
        public float GroundSpeedKmh => GroundVelocity.magnitude * 3.6f;
        /// <summary>The car's velocity on any machine (see <see cref="GroundSpeedKmh"/>).</summary>
        public Vector3 GroundVelocity => Simulate && !_rb.isKinematic ? _rb.linearVelocity : _seenVelocity;

        public void SetTireGrip(int wheel, float grip) => _tireGrip[wheel] = grip;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.centerOfMass = new Vector3(0f, 0.3f, 0f);
            float x = def.Track * 0.5f, z = def.WheelBase * 0.5f;
            _wheelLocal[0] = new Vector3(-x, RayStartHeight, z);
            _wheelLocal[1] = new Vector3(x, RayStartHeight, z);
            _wheelLocal[2] = new Vector3(-x, RayStartHeight, -z);
            _wheelLocal[3] = new Vector3(x, RayStartHeight, -z);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 position = transform.position;
            if (_hasLastPosition)
            {
                Vector3 measured = (position - _lastPosition) / dt;
                if (measured.sqrMagnitude > 100f * 100f) measured = Vector3.zero; // a teleport is not a speed
                _seenVelocity = Vector3.Lerp(_seenVelocity, measured, 1f - Mathf.Exp(-dt / 0.2f));
            }
            _lastPosition = position;
            _hasLastPosition = true;
        }

        public void ClearInput()
        {
            Throttle = 0f;
            Steer = 0f;
            Handbrake = false;
        }

        void FixedUpdate()
        {
            if (!Simulate || _rb.isKinematic) return;

            float dt = Time.fixedDeltaTime;
            float cornerMass = _rb.mass * 0.25f;
            float springK = cornerMass * Physics.gravity.magnitude / RestCompression;
            float damperC = 2f * Mathf.Sqrt(springK * cornerMass) * DampingRatio;
            float rayLength = SuspensionRest + WheelRadius;

            Vector3 up = transform.up;
            float forwardSpeed = ForwardSpeed;
            float topSpeed = def.TopSpeed * SpeedFactor;

            float maxSteer = VehicleMath.SteerAngle(forwardSpeed, def.TopSpeed, def.steerAngleLowSpeed, def.steerAngleTopSpeed);
            _steer = Mathf.MoveTowards(_steer, Mathf.Clamp(Steer, -1f, 1f), 6f * dt);
            Quaternion steerRotation = Quaternion.AngleAxis(_steer * maxSteer, up);

            float throttle = EngineOn ? Mathf.Clamp(Throttle, -1f, 1f) : 0f;
            bool braking = Mathf.Abs(throttle) > 0.05f && Mathf.Abs(forwardSpeed) > 1f &&
                           Mathf.Sign(throttle) != Mathf.Sign(forwardSpeed);

            int grounded = 0;
            for (int i = 0; i < 4; i++)
            {
                Vector3 origin = transform.TransformPoint(_wheelLocal[i]);
                if (!Physics.Raycast(origin, -up, out var hit, rayLength, Layers.SolidMask & ~(1 << Layers.Vehicle),
                        QueryTriggerInteraction.Ignore))
                    continue;
                grounded++;

                // --- suspension ---
                Vector3 pointVelocity = _rb.GetPointVelocity(hit.point);
                float compression = rayLength - hit.distance;
                float load = Mathf.Max(0f, springK * compression - damperC * Vector3.Dot(pointVelocity, up));
                _rb.AddForceAtPosition(up * load, origin);

                // --- tyre ---
                bool front = i < 2;
                Vector3 forward = Vector3.ProjectOnPlane(front ? steerRotation * transform.forward : transform.forward, hit.normal).normalized;
                Vector3 right = Vector3.Cross(hit.normal, forward);

                float mu = def.grip * _tireGrip[i];
                if (Handbrake && !front) mu *= balance.vehicles.handbrakeRearGrip;
                float limit = mu * load;

                // Sideways: cancel the slide, up to what the tyre can hold.
                float lateralSpeed = Vector3.Dot(pointVelocity, right);
                float lateral = Mathf.Clamp(-lateralSpeed * cornerMass / dt * 0.5f, -limit, limit);

                // Lengthways: engine, brakes, handbrake, rolling resistance.
                float longitudinal;
                float wheelSpeed = Vector3.Dot(pointVelocity, forward);
                if (Handbrake && !front)
                    longitudinal = Mathf.Clamp(-wheelSpeed * cornerMass / dt, -limit, limit);
                else if (braking)
                    longitudinal = -Mathf.Sign(forwardSpeed) * def.brake * cornerMass * Mathf.Abs(throttle);
                else if (Mathf.Abs(throttle) > 0.05f)
                {
                    float top = throttle > 0f ? topSpeed : topSpeed * balance.vehicles.reverseSpeedFactor;
                    longitudinal = throttle * def.acceleration * cornerMass * VehicleMath.EngineFactor(forwardSpeed, top);
                    // Over the limit (damaged engine, downhill): engine drags the car back down.
                    if (Mathf.Abs(forwardSpeed) > top) longitudinal = -Mathf.Sign(forwardSpeed) * 2f * cornerMass;
                }
                else
                    longitudinal = Mathf.Clamp(-wheelSpeed * 2f, -1f, 1f) * balance.vehicles.coastDeceleration * cornerMass;

                // A flat tyre drags.
                if (_tireGrip[i] < 0.99f) longitudinal -= Mathf.Clamp(wheelSpeed, -1f, 1f) * 2.5f * cornerMass;

                // Apply near centre-of-mass height so the body does not roll over in corners.
                float lift = Vector3.Dot(_rb.worldCenterOfMass - hit.point, up) * AntiRoll;
                _rb.AddForceAtPosition(right * lateral + forward * longitudinal, hit.point + up * lift);
            }
            GroundedWheels = grounded;

            // Keeps the car planted at speed and brings it down quickly after a jump.
            float speed = _rb.linearVelocity.magnitude;
            _rb.AddForce(-up * _rb.mass * Mathf.Min(speed * 0.25f, 8f));
        }

        /// <summary>Puts the car back on its wheels where it lies.</summary>
        public void FlipUpright()
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(transform.up, Vector3.up);
            _rb.position += Vector3.up * 1.0f;
            _rb.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
        }
    }
}
