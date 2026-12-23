using System;
using System.Collections;
using StealAndRun.Combat;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>
    /// Body health and tyres (GDD §7). The server owns the values; whoever simulates the car reports
    /// its crashes.
    /// </summary>
    public sealed class VehicleHealth : NetworkBehaviour, IDamageable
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
        Collider _collider;
        Vector3 _lastPosition, _velocityBeforeStep;
        MaterialPropertyBlock _block;

        public float Current => _health.Value;
        public float Max => def.durability;
        public float Fraction => def.durability <= 0f ? 0f : Mathf.Clamp01(_health.Value / def.durability);
        public bool IsDead => _health.Value <= 0f;
        public bool IsSmoking => !IsDead && Fraction < balance.vehicles.smokeHealthFraction;
        public bool IsTireFlat(int wheel) => (_flatTires.Value & (1 << wheel)) != 0;
        public event Action Changed;
        /// <summary>Speed in m/s on every machine (a remotely driven body is kinematic and reports none).</summary>
        public float Speed { get; private set; }

        void Awake() => _collider = GetComponent<Collider>();

        void FixedUpdate()
        {
            Speed = (transform.position - _lastPosition).magnitude / Time.fixedDeltaTime;
            _lastPosition = transform.position;
            if (!motor.Body.isKinematic) _velocityBeforeStep = motor.Body.linearVelocity;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) _health.Value = def.durability;
            _lastPosition = transform.position;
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

            if (collision.collider.gameObject.layer == Layers.Player)
            {
                HitPlayer(collision);
                return;
            }
            if (collision.collider.gameObject.layer == Layers.AI)
            {
                HitOnFoot(collision);
                return;
            }
            // An AI cruiser ramming this car, simulated on the server: the server passes its rams on, crash damage and all
            // (Vehicle.ServerShove). What touches here is the picture of it, a moment late.
            var cruiser = collision.collider.GetComponentInParent<StealAndRun.AI.PoliceCruiser>();
            if (cruiser != null && cruiser.Rams(vehicle) && collision.rigidbody != null && collision.rigidbody.isKinematic) return;
            // And the cruiser's own side of that ram, on the server: the copy is no wall, and the cruiser works the blow out.
            var mine = GetComponent<StealAndRun.AI.PoliceCruiser>();
            if (mine != null && collision.rigidbody != null && collision.rigidbody.isKinematic
                && mine.Rams(collision.collider.GetComponentInParent<Vehicle>())) return;
            // Only the level part of the blow is a crash: riding up a curb or landing a jump pushes mostly upwards.
            Vector3 level = collision.impulse;
            level.y = 0f;
            float deltaV = level.magnitude / motor.Body.mass;
            if (deltaV <= balance.vehicles.crashMinDeltaV) return;
            if (Time.time - _lastCrashReport < 0.2f) return;
            _lastCrashReport = Time.time;
            ReportCrashRpc(deltaV);
        }

        /// <summary>
        /// On the machine simulating the car: a person on foot is in the way (GDD §6.3). The car drives
        /// on through them; the server decides what happens to the person.
        /// </summary>
        void HitPlayer(Collision collision)
        {
            var victim = collision.collider.GetComponentInParent<PlayerAvatar>();
            if (victim == null || !victim.Health.CanBeHit) return;
            Vector3 velocity = _velocityBeforeStep;
            if (velocity.magnitude * 3.6f < balance.combat.carHitMinKmh) return;

            StartCoroutine(PassThrough(collision.collider));
            motor.Body.linearVelocity = velocity * 0.95f;
            ReportPlayerHitRpc(victim.NetworkObject, velocity);
        }

        /// <summary>
        /// On the machine simulating the car: someone on foot on the AI layer is in the way, a pedestrian or an AI
        /// officer (<see cref="ICarVictim"/>). As for players, the server decides.
        /// </summary>
        void HitOnFoot(Collision collision)
        {
            var victim = collision.collider.GetComponentInParent<ICarVictim>();
            if (victim == null || !victim.CanBeHit) return;
            Vector3 velocity = _velocityBeforeStep;
            if (velocity.magnitude * 3.6f < balance.combat.carHitMinKmh) return;
            StartCoroutine(PassThrough(collision.collider));
            motor.Body.linearVelocity = velocity * 0.95f;
            ReportOnFootHitRpc(victim.NetworkObject, velocity);
        }

        [Rpc(SendTo.Server)]
        void ReportOnFootHitRpc(NetworkObjectReference victimReference, Vector3 carVelocity, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            if (!victimReference.TryGet(out NetworkObject victimObject)) return;
            var victim = victimObject.GetComponent<ICarVictim>();
            if (victim == null) return;

            var c = balance.combat;
            carVelocity = Vector3.ClampMagnitude(carVelocity, def.TopSpeed * 1.1f);
            float gap = Vector3.Distance(_collider.ClosestPoint(victim.transform.position), victim.transform.position);
            if (gap > c.targetTolerance + carVelocity.magnitude * c.lagAllowance) return;

            ulong driver = vehicle.SeatCount > 0 ? vehicle.Occupant(0) : PlayerHealth.NoOne;
            victim.HitByCar(carVelocity, driver);
        }

        IEnumerator PassThrough(Collider person)
        {
            Physics.IgnoreCollision(_collider, person, true);
            yield return new WaitForSeconds(balance.combat.knockdownSeconds);
            if (person != null) Physics.IgnoreCollision(_collider, person, false);
        }

        [Rpc(SendTo.Server)]
        void ReportPlayerHitRpc(NetworkObjectReference victimReference, Vector3 carVelocity, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            if (!victimReference.TryGet(out NetworkObject victimObject)) return;
            var victim = victimObject.GetComponent<PlayerAvatar>();
            if (victim == null || victim.CurrentVehicle != null) return;

            var c = balance.combat;
            carVelocity = Vector3.ClampMagnitude(carVelocity, def.TopSpeed * 1.1f);
            float gap = Vector3.Distance(_collider.ClosestPoint(victim.transform.position), victim.transform.position);
            if (gap > c.targetTolerance + carVelocity.magnitude * c.lagAllowance) return;

            ulong driver = vehicle.SeatCount > 0 ? vehicle.Occupant(0) : PlayerHealth.NoOne;
            victim.Health.HitByCar(carVelocity, driver);
        }

        // ------------------------------------------------------------ IDamageable (bullets)

        public bool CanBeHit => IsSpawned && !IsDead;
        public Vector3 WorldToHitSpace(Vector3 worldPoint) => transform.InverseTransformPoint(worldPoint);

        public bool ResolveHit(Vector3 hitSpacePoint, out Vector3 worldPoint)
        {
            worldPoint = transform.TransformPoint(hitSpacePoint);
            Vector3 half = def.size * 0.5f + Vector3.one * 0.5f;
            return Mathf.Abs(hitSpacePoint.x) <= half.x && Mathf.Abs(hitSpacePoint.z) <= half.z
                   && hitSpacePoint.y >= -0.5f && hitSpacePoint.y <= def.size.y + 0.5f;
        }

        /// <summary>Wheel 0..3 (FL, FR, RL, RR) a local point belongs to, or -1.</summary>
        public int WheelAt(Vector3 localPoint)
        {
            float x = def.Track * 0.5f, z = def.WheelBase * 0.5f;
            if (localPoint.y > 0.75f || Mathf.Abs(localPoint.x) < x - 0.2f) return -1;
            for (int i = 0; i < 4; i++)
                if (Mathf.Abs(localPoint.z - (i < 2 ? z : -z)) <= 0.45f && (localPoint.x < 0f) == (i % 2 == 0)) return i;
            return -1;
        }

        public bool TakeHit(float damage, ulong attackerClientId, Vector3 hitSpacePoint, out bool critical)
        {
            int wheel = WheelAt(hitSpacePoint);
            critical = wheel >= 0 && !IsTireFlat(wheel);
            if (critical) PopTire(wheel);
            // GDD §9.3: a shot that hits an AI cruiser with its officer in it is shooting at police.
            if (damage > 0f && !IsDead) GetComponent<StealAndRun.AI.PoliceCruiser>()?.ServerShotAt(attackerClientId);
            bool wasDead = IsDead;
            ApplyDamage(damage);
            return IsDead && !wasDead;
        }

        [Rpc(SendTo.Server)]
        void ReportCrashRpc(float deltaV, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            ServerCrash(deltaV);
        }

        /// <summary>Server: a crash of <paramref name="deltaV"/> (m/s) hurts the body as crashes do (GDD §7): a reported one,
        /// or a ram from a car the server simulates into one it does not (<see cref="Vehicle.ServerShove"/>).</summary>
        public void ServerCrash(float deltaV)
        {
            if (!IsServer) return;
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
