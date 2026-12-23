using StealAndRun.Vehicles;
using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// Third-person over-the-shoulder camera (GDD §6.2). Local presentation only: enabled for the owner.
    /// </summary>
    public sealed class PlayerCamera : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] InputReader input;
        [SerializeField] PlayerMotor motor;

        Camera _camera;
        float _yaw, _pitch = 12f;
        bool _cursorLocked;
        Vehicle _vehicle;
        float _lastLookTime;
        float _baseFov;

        float _boomLength = -1f;

        public Camera Camera => _camera;
        public bool CursorLocked => _cursorLocked;
        /// <summary>Tightens the camera over the shoulder (GDD §6.2). Set by the weapon handler.</summary>
        public bool Aiming { get; set; }

        /// <summary>Kicks the view up and a little sideways.</summary>
        public void AddRecoil(float pitchDegrees, float yawDegrees)
        {
            _pitch = Mathf.Clamp(_pitch - pitchDegrees, balance.camera.minPitch, balance.camera.maxPitch);
            _yaw += yawDegrees;
        }

        void OnEnable()
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                var go = new GameObject("Player Camera") { tag = "MainCamera" };
                _camera = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            _baseFov = _camera.fieldOfView;
            _yaw = transform.eulerAngles.y;
            motor.ViewTransform = _camera.transform;
            SetCursorLocked(true);
        }

        void OnDisable()
        {
            if (motor != null) motor.ViewTransform = null;
            SetCursorLocked(false);
        }

        /// <summary>Points the camera along a world yaw, e.g. after a respawn.</summary>
        public void SnapBehind(float yawDegrees)
        {
            _yaw = yawDegrees;
            _pitch = 12f;
        }

        /// <summary>Switches between the on-foot shoulder camera and the vehicle chase camera.</summary>
        public void SetVehicle(Vehicle vehicle)
        {
            _vehicle = vehicle;
            if (vehicle != null) SnapBehind(vehicle.transform.eulerAngles.y);
            else if (_camera != null) _camera.fieldOfView = _baseFov;
        }

        /// <summary>A panel with buttons is open: free the mouse and stop turning the view.</summary>
        public void SetPanelOpen(bool open) => SetCursorLocked(!open);

        void Update()
        {
            if (input.PausePressed) SetCursorLocked(!_cursorLocked);
        }

        void LateUpdate()
        {
            if (_camera == null) return;
            var c = balance.camera;

            if (_cursorLocked)
            {
                Vector2 look = input.Look;
                float scale = input.LookIsPointer ? c.mouseSensitivity * GameSettings.MouseScale : c.stickSensitivity * Time.deltaTime;
                if (look.sqrMagnitude > 0.0001f) _lastLookTime = Time.unscaledTime;
                _yaw += look.x * scale;
                _pitch = Mathf.Clamp(_pitch - look.y * scale, c.minPitch, c.maxPitch);
            }

            if (_vehicle != null) UpdateVehicleView(c);
            else UpdateOnFootView(c);
        }

        void UpdateOnFootView(Balance.ThirdPersonCamera c)
        {
            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            float heightScale = motor.CurrentHeight / balance.onFoot.standHeight;
            Vector3 pivot = transform.position + Vector3.up * (c.pivotHeight * heightScale);

            // Shoulder offset, pulled in if a wall is beside the player.
            Vector3 side = rotation * Vector3.right;
            float sideDistance = CastDistance(pivot, side, c.shoulderOffset, c.collisionRadius);
            Vector3 shoulder = pivot + side * sideDistance;

            // Boom, pulled in if something is behind the player.
            Vector3 back = rotation * Vector3.back;
            float wanted = Aiming ? c.aimDistance : c.distance;
            _boomLength = _boomLength < 0f ? wanted : Mathf.Lerp(_boomLength, wanted, 1f - Mathf.Exp(-14f * Time.deltaTime));
            float boom = CastDistance(shoulder, back, _boomLength, c.collisionRadius);

            _camera.transform.SetPositionAndRotation(shoulder + back * boom, rotation);
            float fov = Aiming ? balance.combat.aimFov : _baseFov;
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, fov, 1f - Mathf.Exp(-14f * Time.deltaTime));
        }

        void UpdateVehicleView(Balance.ThirdPersonCamera c)
        {
            var v = balance.vehicles;
            var motorState = _vehicle.Motor;
            float speed = motorState.Body.linearVelocity.magnitude;

            // Swing back behind the car when the player is not looking around.
            if (Time.unscaledTime - _lastLookTime > v.cameraRecenterDelay && speed > 3f)
            {
                float behind = motorState.ForwardSpeed >= -1f
                    ? _vehicle.transform.eulerAngles.y
                    : _vehicle.transform.eulerAngles.y + 180f;
                float t = 1f - Mathf.Exp(-v.cameraRecenterSpeed * Time.deltaTime);
                _yaw = Mathf.LerpAngle(_yaw, behind, t);
                _pitch = Mathf.Lerp(_pitch, 14f, t);
            }

            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = _vehicle.transform.position + Vector3.up * v.cameraPivotHeight;
            Vector3 back = rotation * Vector3.back;
            float distance = v.cameraDistance + _vehicle.Def.size.z * 0.5f;
            float boom = CastDistance(pivot, back, distance, c.collisionRadius);
            _camera.transform.SetPositionAndRotation(pivot + back * boom, rotation);

            // A little extra field of view sells the speed.
            float speedShare = Mathf.Clamp01(speed / Mathf.Max(1f, _vehicle.Def.TopSpeed));
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, _baseFov + 14f * speedShare, 4f * Time.deltaTime);
        }

        static float CastDistance(Vector3 origin, Vector3 direction, float maxDistance, float radius)
        {
            if (Physics.SphereCast(origin, radius, direction, out var hit, maxDistance, Layers.SolidMask & ~(1 << Layers.Vehicle),
                    QueryTriggerInteraction.Ignore))
                return Mathf.Max(0f, hit.distance - 0.02f);
            return maxDistance;
        }

        void SetCursorLocked(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
