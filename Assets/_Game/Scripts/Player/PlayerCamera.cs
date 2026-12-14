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

        public Camera Camera => _camera;

        void OnEnable()
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                var go = new GameObject("Player Camera") { tag = "MainCamera" };
                _camera = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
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
                float scale = input.LookIsPointer ? c.mouseSensitivity : c.stickSensitivity * Time.deltaTime;
                _yaw += look.x * scale;
                _pitch = Mathf.Clamp(_pitch - look.y * scale, c.minPitch, c.maxPitch);
            }

            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            float heightScale = motor.CurrentHeight / balance.onFoot.standHeight;
            Vector3 pivot = transform.position + Vector3.up * (c.pivotHeight * heightScale);

            // Shoulder offset, pulled in if a wall is beside the player.
            Vector3 side = rotation * Vector3.right;
            float sideDistance = CastDistance(pivot, side, c.shoulderOffset, c.collisionRadius);
            Vector3 shoulder = pivot + side * sideDistance;

            // Boom, pulled in if something is behind the player.
            Vector3 back = rotation * Vector3.back;
            float boom = CastDistance(shoulder, back, c.distance, c.collisionRadius);

            _camera.transform.SetPositionAndRotation(shoulder + back * boom, rotation);
        }

        static float CastDistance(Vector3 origin, Vector3 direction, float maxDistance, float radius)
        {
            if (Physics.SphereCast(origin, radius, direction, out var hit, maxDistance, Layers.SolidMask,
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
