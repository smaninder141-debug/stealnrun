using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// A walk for the person model (ProjectSetup.BuildBody), on its Visual: legs and arms swing from the hips and
    /// shoulders in step with how fast the body moves over the ground, and settle when it stops. Every body on every
    /// machine works it out from its own movement, so nothing is sent over the network. While a gun shows in the right
    /// hand (its visibility is already synced), the right arm is raised forward to hold it. Presentation only.
    /// </summary>
    public sealed class BodySwing : MonoBehaviour
    {
        [SerializeField] Transform legLeft, legRight, armLeft, armRight, head;
        [Tooltip("Guns in the right hand: while one shows, the right arm is raised forward to hold it.")]
        [SerializeField] GameObject[] held = new GameObject[0];

        // Look of the walk (not gameplay): metres per full stride, how far the limbs swing, how fast they settle.
        const float StrideMetres = 1.5f, LegSwing = 32f, ArmSwing = 26f, Settle = 10f, RunSpeed = 5f, AimPitch = -85f;

        Vector3 _last;
        float _phase, _amount;
        Quaternion _legL, _legR, _armL, _armR;

        void Awake()
        {
            _legL = legLeft.localRotation; _legR = legRight.localRotation;
            _armL = armLeft.localRotation; _armR = armRight.localRotation;
        }

        void OnEnable() => _last = transform.position;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var delta = transform.position - _last;
            _last = transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            float speed = distance / dt;
            if (speed > 15f) { speed = 0f; distance = 0f; }      // teleported, or carried in a car

            _phase = (_phase + distance / StrideMetres * Mathf.PI * 2f) % (Mathf.PI * 2f);
            float target = Mathf.Clamp01(speed / RunSpeed);
            _amount = Mathf.MoveTowards(_amount, target, Settle * dt * 0.25f);
            if (target < 0.05f) _amount = Mathf.Lerp(_amount, 0f, Settle * dt);

            float s = Mathf.Sin(_phase) * _amount;
            legLeft.localRotation = _legL * Quaternion.Euler(s * LegSwing, 0f, 0f);
            legRight.localRotation = _legR * Quaternion.Euler(-s * LegSwing, 0f, 0f);
            armLeft.localRotation = _armL * Quaternion.Euler(-s * ArmSwing, 0f, 0f);
            bool holding = false;
            foreach (var gun in held) holding |= gun != null && gun.activeSelf;
            armRight.localRotation = _armR * Quaternion.Euler(holding ? AimPitch : s * ArmSwing, 0f, 0f);
        }
    }
}
