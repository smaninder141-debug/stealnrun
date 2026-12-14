using UnityEngine;
using UnityEngine.InputSystem;

namespace StealAndRun.Player
{
    /// <summary>
    /// The only place gameplay reads input from. Enabled on the owning client only.
    /// Exactly one action map is live at a time: on foot or in a vehicle.
    /// </summary>
    public sealed class InputReader : MonoBehaviour
    {
        [SerializeField] InputActionAsset actions;

        InputActionMap _onFoot, _vehicle;
        InputAction _move, _look, _sprint, _crouch, _jump, _interact, _pause;
        InputAction _drive, _vehicleLook, _handbrake, _exit, _flip, _vehiclePause;

        public bool InVehicle { get; private set; }

        // ---- on foot ----
        public Vector2 Move => _move.ReadValue<Vector2>();
        public bool SprintHeld => _sprint.IsPressed();
        public bool CrouchPressed => _crouch.WasPressedThisFrame();
        public bool JumpPressed => _jump.WasPressedThisFrame();
        public bool InteractPressed => _interact.WasPressedThisFrame();

        // ---- vehicle ----
        /// <summary>x = steer (-1 left .. 1 right), y = throttle (-1 reverse/brake .. 1 forward).</summary>
        public Vector2 Drive => _drive.ReadValue<Vector2>();
        public bool HandbrakeHeld => _handbrake.IsPressed();
        public bool ExitPressed => _exit.WasPressedThisFrame();
        public bool FlipHeld => _flip.IsPressed();

        // ---- both ----
        InputAction ActiveLook => InVehicle ? _vehicleLook : _look;
        public Vector2 Look => ActiveLook.ReadValue<Vector2>();
        /// <summary>True when Look comes from a mouse (pixels per frame) rather than a stick (-1..1).</summary>
        public bool LookIsPointer => ActiveLook.activeControl != null && ActiveLook.activeControl.device is Pointer;
        public bool PausePressed => (InVehicle ? _vehiclePause : _pause).WasPressedThisFrame();

        void Awake()
        {
            _onFoot = actions.FindActionMap("Player", true);
            _move = _onFoot.FindAction("Move", true);
            _look = _onFoot.FindAction("Look", true);
            _sprint = _onFoot.FindAction("Sprint", true);
            _crouch = _onFoot.FindAction("Crouch", true);
            _jump = _onFoot.FindAction("Jump", true);
            _interact = _onFoot.FindAction("Interact", true);
            _pause = _onFoot.FindAction("Pause", true);

            _vehicle = actions.FindActionMap("Vehicle", true);
            _drive = _vehicle.FindAction("Drive", true);
            _vehicleLook = _vehicle.FindAction("Look", true);
            _handbrake = _vehicle.FindAction("Handbrake", true);
            _exit = _vehicle.FindAction("Exit", true);
            _flip = _vehicle.FindAction("Flip", true);
            _vehiclePause = _vehicle.FindAction("Pause", true);
        }

        void OnEnable() => Apply();

        void OnDisable()
        {
            _onFoot.Disable();
            _vehicle.Disable();
        }

        public void SetVehicleMode(bool inVehicle)
        {
            InVehicle = inVehicle;
            if (isActiveAndEnabled) Apply();
        }

        void Apply()
        {
            if (InVehicle) { _onFoot.Disable(); _vehicle.Enable(); }
            else { _vehicle.Disable(); _onFoot.Enable(); }
        }
    }
}
