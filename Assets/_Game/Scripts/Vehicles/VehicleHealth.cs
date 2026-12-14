using System;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>
    /// Body health and tyres (GDD §7). The server owns the values; whoever simulates the car reports
    /// its crashes.
    /// </summary>
    public sealed class VehicleHealth : NetworkBehaviour
    {
        [SerializeField] VehicleDef def;
        [SerializeField] Balance balance;
        [SerializeField] VehicleMotor motor;
        [SerializeField] Vehicle vehicle;
        [SerializeField] GameObject smoke;
        [SerializeField] Renderer bodyRenderer;

        readonly NetworkVariable<float> _health = new NetworkVariable<float>(
            1f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<byte> _flatTires = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        float _lastCrashReport;
        MaterialPropertyBlock _block;

        public float Current => _health.Value;
        public float Max => def.durability;
        public float Fraction => def.durability <= 0f ? 0f : Mathf.Clamp01(_health.Value / def.durability);
        public bool IsDead => _health.Value <= 0f;
        public bool IsSmoking => !IsDead && Fraction < balance.vehicles.smokeHealthFraction;
        public bool IsTireFlat(int wheel) => (_flatTires.Value & (1 << wheel)) != 0;
        public event Action Changed;

        public override void OnNetworkSpawn()
        {
            if (IsServer) _health.Value = def.durability;
            _health.OnValueChanged += (_, _) => Apply();
            _flatTires.OnValueChanged += (_, _) => Apply();
            Apply();
        }

        /// <summary>Server: bullets, crashes, anything.</summary>
        public void ApplyDamage(float amount)
        {
            if (!IsServer || amount <= 0f || IsDead) return;
            _health.Value = Mathf.Max(0f, _health.Value - amount);
            if (IsDead) vehicle.EjectAll();
        }

        /// <summary>Server: wheel 0..3 = FL, FR, RL, RR.</summary>
        public void PopTire(int wheel)
        {
            if (!IsServer || wheel < 0 || wheel > 3) return;
            _flatTires.Value = (byte)(_flatTires.Value | (1 << wheel));
        }

        /// <summary>Server: garage repair.</summary>
        public void Repair()
        {
            if (!IsServer) return;
            _health.Value = def.durability;
            _flatTires.Value = 0;
        }

        void OnCollisionEnter(Collision collision)
        {
            // Only the machine simulating this car knows the real impact.
            if (!IsSpawned || !IsOwner || motor.Body.isKinematic) return;
            float deltaV = collision.impulse.magnitude / motor.Body.mass;
            if (deltaV <= balance.vehicles.crashMinDeltaV) return;
            if (Time.time - _lastCrashReport < 0.2f) return;
            _lastCrashReport = Time.time;
            ReportCrashRpc(deltaV);
        }

        [Rpc(SendTo.Server)]
        void ReportCrashRpc(float deltaV, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            var v = balance.vehicles;
            deltaV = Mathf.Min(deltaV, def.TopSpeed * 1.5f);
            ApplyDamage(VehicleMath.CrashDamage(deltaV, v.crashMinDeltaV, v.crashDamagePerMs, v.crashMaxDamage));
        }

        void Apply()
        {
            var v = balance.vehicles;
            motor.EngineOn = !IsDead;
            motor.SpeedFactor = IsSmoking ? v.smokeSpeedFactor : 1f;
            for (int i = 0; i < 4; i++) motor.SetTireGrip(i, IsTireFlat(i) ? v.flatTireGrip : 1f);

            if (smoke != null) smoke.SetActive(IsSmoking || IsDead);
            if (bodyRenderer != null)
            {
                // Greybox damage read-out: the body darkens as it takes damage, black when wrecked.
                _block ??= new MaterialPropertyBlock();
                float shade = IsDead ? 0.08f : Mathf.Lerp(0.45f, 1f, Fraction);
                _block.SetColor("_BaseColor", def.bodyColor * shade);
                bodyRenderer.SetPropertyBlock(_block);
            }
            Changed?.Invoke();
        }
    }
}
