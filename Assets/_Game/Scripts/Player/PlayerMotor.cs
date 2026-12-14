using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// On-foot movement (GDD §6.2). Runs on the owning client only; the result is replicated by an
    /// owner-authoritative NetworkTransform.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] InputReader input;

        CharacterController _cc;
        Stamina _stamina;
        Vector3 _planarVelocity;
        Vector3 _shove;
        float _verticalVelocity;

        /// <summary>Camera whose facing defines "forward" for movement. Set by PlayerCamera.</summary>
        public Transform ViewTransform { get; set; }
        /// <summary>Extra multiplier from gameplay (carrying a bag, injuries).</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        public bool SprintAllowed { get; set; } = true;
        /// <summary>Aiming down the sights: walk speed, body faces the camera.</summary>
        public bool Aiming { get; set; }
        /// <summary>Keep the body facing the camera (just fired from the hip).</summary>
        public bool FaceView { get; set; }
        /// <summary>Downed: crawl only (GDD §4.5).</summary>
        public bool Downed { get; set; }
        /// <summary>Knocked over: no control until it ends.</summary>
        public bool Stunned { get; set; }

        public bool IsCrouching { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsGrounded => _cc.isGrounded;
        public float PlanarSpeed => _planarVelocity.magnitude;
        public float StaminaNormalized => _stamina.Normalized;
        public float CurrentHeight => _cc.height;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            var f = balance.onFoot;
            _stamina = new Stamina(f.staminaSeconds, f.staminaRefillSeconds, f.staminaRefillDelay);
        }

        void Update()
        {
            var f = balance.onFoot;
            float dt = Time.deltaTime;

            Vector3 wish = Stunned ? Vector3.zero : WishDirection(input.Move);
            bool moving = wish.sqrMagnitude > 0.01f;

            if (Downed) IsCrouching = true;
            else if (input.CrouchPressed && !Stunned)
            {
                if (!IsCrouching) IsCrouching = true;
                else if (CanStand(f)) IsCrouching = false;
            }

            bool wantsSprint = input.SprintHeld && moving && !IsCrouching && SprintAllowed && !Aiming && !Downed;
            IsSprinting = _stamina.Tick(dt, wantsSprint);

            float targetSpeed = IsSprinting ? f.sprintSpeed : IsCrouching ? f.walkSpeed : f.runSpeed;
            if (Aiming) targetSpeed = Mathf.Min(targetSpeed, f.walkSpeed);
            targetSpeed *= SpeedMultiplier;
            if (Downed) targetSpeed = balance.combat.crawlSpeed;

            float accel = f.sprintSpeed / Mathf.Max(0.01f, f.accelerationTime);
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, wish * targetSpeed, accel * dt);

            if (_cc.isGrounded)
            {
                if (_verticalVelocity < 0f) _verticalVelocity = -2f;
                if (input.JumpPressed && !Downed && !Stunned)
                {
                    if (IsCrouching) { if (CanStand(f)) IsCrouching = false; }
                    else _verticalVelocity = Mathf.Sqrt(2f * f.gravity * f.jumpHeight);
                }
            }
            _verticalVelocity -= f.gravity * dt;

            ApplyHeight(f, dt);
            var flags = _cc.Move((_planarVelocity + _shove + Vector3.up * _verticalVelocity) * dt);
            if ((flags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f) _verticalVelocity = 0f;
            _shove = Vector3.MoveTowards(_shove, Vector3.zero, (_cc.isGrounded ? 18f : 4f) * dt);

            if ((Aiming || FaceView) && !Downed && !Stunned && ViewTransform != null)
            {
                Vector3 facing = Vector3.ProjectOnPlane(ViewTransform.forward, Vector3.up);
                if (facing.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation,
                        Quaternion.LookRotation(facing, Vector3.up), f.turnSpeedDegrees * 2f * dt);
            }
            else if (moving)
            {
                var target = Quaternion.LookRotation(wish, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, f.turnSpeedDegrees * dt);
            }
        }

        Vector3 WishDirection(Vector2 move)
        {
            Vector3 forward = ViewTransform != null ? ViewTransform.forward : transform.forward;
            forward = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) forward = transform.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return Vector3.ClampMagnitude(forward * move.y + right * move.x, 1f);
        }

        bool CanStand(Balance.OnFoot f)
        {
            float clearance = f.standHeight - _cc.height;
            if (clearance <= 0.01f) return true;
            Vector3 top = transform.position + Vector3.up * (_cc.height - f.radius);
            return !Physics.SphereCast(top, f.radius * 0.9f, Vector3.up, out _, clearance, Layers.SolidMask,
                QueryTriggerInteraction.Ignore);
        }

        void ApplyHeight(Balance.OnFoot f, float dt)
        {
            float target = IsCrouching ? f.crouchHeight : f.standHeight;
            if (Mathf.Approximately(_cc.height, target)) return;
            float h = Mathf.MoveTowards(_cc.height, target, 6f * dt);
            _cc.height = h;
            _cc.center = new Vector3(0f, h * 0.5f, 0f);
        }

        /// <summary>Owner: an outside shove, e.g. being hit by a car. Fades out by itself.</summary>
        public void AddImpulse(Vector3 velocity)
        {
            _shove += Vector3.ProjectOnPlane(velocity, Vector3.up);
            if (velocity.y > 0f) _verticalVelocity = velocity.y;
        }

        /// <summary>Back on the feet after being downed, if there is headroom.</summary>
        public void StandUp()
        {
            if (CanStand(balance.onFoot)) IsCrouching = false;
        }

        /// <summary>Moves instantly, clearing momentum. Owner only.</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            bool wasEnabled = _cc.enabled;
            _cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _cc.enabled = wasEnabled;
            _planarVelocity = Vector3.zero;
            _shove = Vector3.zero;
            _verticalVelocity = 0f;
        }
    }
}
