using UnityEngine;
using UnityEngine.InputSystem;

namespace StealAndRun.Player
{
    /// <summary>
    /// The only place gameplay reads input from. Enabled on the owning client only.
    /// </summary>
    public sealed class InputReader : MonoBehaviour
    {
        [SerializeField] InputActionAsset actions;

        InputActionMap _onFoot;
        InputAction _move, _look, _sprint, _crouch, _jump, _pause;

        public Vector2 Move => _move.ReadValue<Vector2>();
        public Vector2 Look => _look.ReadValue<Vector2>();
        /// <summary>True when Look comes from a mouse (pixels per frame) rather than a stick (-1..1).</summary>
        public bool LookIsPointer => _look.activeControl != null && _look.activeControl.device is Pointer;
        public bool SprintHeld => _sprint.IsPressed();
        public bool CrouchPressed => _crouch.WasPressedThisFrame();
        public bool JumpPressed => _jump.WasPressedThisFrame();
        public bool PausePressed => _pause.WasPressedThisFrame();

        void Awake()
        {
            _onFoot = actions.FindActionMap("Player", true);
            _move = _onFoot.FindAction("Move", true);
            _look = _onFoot.FindAction("Look", true);
            _sprint = _onFoot.FindAction("Sprint", true);
            _crouch = _onFoot.FindAction("Crouch", true);
            _jump = _onFoot.FindAction("Jump", true);
            _pause = _onFoot.FindAction("Pause", true);
        }

        void OnEnable() => _onFoot.Enable();
        void OnDisable() => _onFoot.Disable();
    }
}
