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
        InputAction _drive, _vehicleLook, _handbrake, _exit, _flip, _siren, _vehiclePause;
        InputAction _attack, _aim, _reload, _vehicleAttack, _vehicleReload;
        readonly InputAction[] _slots = new InputAction[5], _vehicleSlots = new InputAction[5];
        InputAction _next, _previous, _holster, _vehicleNext, _vehiclePrevious, _vehicleHolster;
        InputAction _map, _vehicleMap, _scoreboard, _vehicleScoreboard, _drop, _roadblock, _vehicleRoadblock;

        public bool InVehicle { get; private set; }

        // ---- on foot ----
        public Vector2 Move => _move.ReadValue<Vector2>();
        public bool SprintHeld => _sprint.IsPressed();
        public bool CrouchPressed => _crouch.WasPressedThisFrame();
        public bool JumpPressed => _jump.WasPressedThisFrame();
        public bool InteractPressed => _interact.WasPressedThisFrame();
        public bool InteractHeld => !InVehicle && _interact.IsPressed();
        public bool AimHeld => !InVehicle && _aim.IsPressed();
        /// <summary>Drop the carried bag; with Aim held it is thrown.</summary>
        public bool DropPressed => !InVehicle && _drop.WasPressedThisFrame();

        // ---- vehicle ----
        /// <summary>x = steer (-1 left .. 1 right), y = throttle (-1 reverse/brake .. 1 forward).</summary>
        public Vector2 Drive => _drive.ReadValue<Vector2>();
        public bool HandbrakeHeld => _handbrake.IsPressed();
        public bool ExitPressed => _exit.WasPressedThisFrame();
        public bool FlipHeld => _flip.IsPressed();
        public bool SirenPressed => InVehicle && _siren.WasPressedThisFrame();

        // ---- weapons (both maps) ----
        public bool AttackHeld => (InVehicle ? _vehicleAttack : _attack).IsPressed();
        public bool AttackPressed => (InVehicle ? _vehicleAttack : _attack).WasPressedThisFrame();
        public bool ReloadPressed => (InVehicle ? _vehicleReload : _reload).WasPressedThisFrame();
        public bool NextWeaponPressed => (InVehicle ? _vehicleNext : _next).WasPressedThisFrame();
        public bool PreviousWeaponPressed => (InVehicle ? _vehiclePrevious : _previous).WasPressedThisFrame();
        public bool HolsterPressed => (InVehicle ? _vehicleHolster : _holster).WasPressedThisFrame();
        /// <summary>Slot 0..4 picked with the number keys this frame, or -1.</summary>
        public int SlotPressed
        {
            get
            {
                var slots = InVehicle ? _vehicleSlots : _slots;
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].WasPressedThisFrame()) return i;
                return -1;
            }
        }

        // ---- both ----
        InputAction ActiveLook => InVehicle ? _vehicleLook : _look;
        public Vector2 Look => ActiveLook.ReadValue<Vector2>();
        /// <summary>True when Look comes from a mouse (pixels per frame) rather than a stick (-1..1).</summary>
        public bool LookIsPointer => ActiveLook.activeControl != null && ActiveLook.activeControl.device is Pointer;
        public bool PausePressed => (InVehicle ? _vehiclePause : _pause).WasPressedThisFrame();
        /// <summary>Cops: ask the dispatcher for a roadblock (GDD §5), on foot or in a car.</summary>
        public bool RoadblockPressed => (InVehicle ? _vehicleRoadblock : _roadblock).WasPressedThisFrame();
        /// <summary>Opens and closes the lobby panel and the scoreboard.</summary>
        /// <summary>Opens and closes the full-screen map (GDD §11).</summary>
        public bool MapPressed => (InVehicle ? _vehicleMap : _map).WasPressedThisFrame();
        public bool ScoreboardPressed => (InVehicle ? _vehicleScoreboard : _scoreboard).WasPressedThisFrame();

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
            _siren = _vehicle.FindAction("Siren", true);
            _vehiclePause = _vehicle.FindAction("Pause", true);

            _attack = _onFoot.FindAction("Attack", true);
            _aim = _onFoot.FindAction("Aim", true);
            _reload = _onFoot.FindAction("Reload", true);
            _next = _onFoot.FindAction("Next", true);
            _previous = _onFoot.FindAction("Previous", true);
            _holster = _onFoot.FindAction("Holster", true);
            _vehicleAttack = _vehicle.FindAction("Attack", true);
            _vehicleReload = _vehicle.FindAction("Reload", true);
            _vehicleNext = _vehicle.FindAction("Next", true);
            _vehiclePrevious = _vehicle.FindAction("Previous", true);
            _vehicleHolster = _vehicle.FindAction("Holster", true);
            _drop = _onFoot.FindAction("ThrowBag", true);
            _map = _onFoot.FindAction("Map", true);
            _vehicleMap = _vehicle.FindAction("Map", true);
            _scoreboard = _onFoot.FindAction("Scoreboard", true);
            _vehicleScoreboard = _vehicle.FindAction("Scoreboard", true);
            _roadblock = _onFoot.FindAction("Roadblock", true);
            _vehicleRoadblock = _vehicle.FindAction("Roadblock", true);
            for (int i = 0; i < _slots.Length; i++)
            {
                _slots[i] = _onFoot.FindAction("Slot" + (i + 1), true);
                _vehicleSlots[i] = _vehicle.FindAction("Slot" + (i + 1), true);
            }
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
