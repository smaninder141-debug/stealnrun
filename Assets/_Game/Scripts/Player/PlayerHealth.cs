using System;
using StealAndRun.Combat;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// Health, armor, the Downed state and revives (GDD §4.5, §6.3). The server owns every value;
    /// the owning client only applies the consequences to its own movement.
    /// </summary>
    public sealed class PlayerHealth : NetworkBehaviour, IDamageable
    {
        public const ulong NoOne = ulong.MaxValue;

        [SerializeField] Balance balance;
        [SerializeField] PlayerAvatar avatar;
        [SerializeField] PlayerMotor motor;
        [SerializeField] InputReader input;
        [SerializeField] Transform visual;

        readonly NetworkVariable<float> _health = new NetworkVariable<float>(100f);
        readonly NetworkVariable<float> _armor = new NetworkVariable<float>(0f);
        readonly NetworkVariable<bool> _downed = new NetworkVariable<bool>(false);
        readonly NetworkVariable<double> _downedUntil = new NetworkVariable<double>(0);
        readonly NetworkVariable<double> _stunnedUntil = new NetworkVariable<double>(0);
        readonly NetworkVariable<ulong> _reviver = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<double> _reviveEndsAt = new NetworkVariable<double>(0);

        double _lastDamageTime = double.NegativeInfinity;
        double _lastCarHitTime = double.NegativeInfinity;
        Vector3 _lastPosition;
        PlayerHealth _reviving;

        public float Current => _health.Value;
        public float Max => balance.combat.maxHealth;
        public float Armor => _armor.Value;
        public bool IsDowned => _downed.Value;
        public bool IsStunned => IsSpawned && ServerNow < _stunnedUntil.Value;
        public bool CanAct => !IsDowned && !IsStunned;
        public float DownedSecondsLeft => IsDowned ? Mathf.Max(0f, (float)(_downedUntil.Value - ServerNow)) : 0f;
        public bool BeingRevived => _reviver.Value != NoOne;
        /// <summary>0..1 while someone is reviving this player.</summary>
        public float ReviveProgress => !BeingRevived ? 0f
            : Mathf.Clamp01(1f - (float)(_reviveEndsAt.Value - ServerNow) / balance.combat.reviveSeconds);
        /// <summary>Owner: the downed player in reach that Interact would revive.</summary>
        public PlayerHealth ReviveCandidate { get; private set; }
        public float Speed { get; private set; }

        /// <summary>Server: (victim, attacker client id or <see cref="NoOne"/>).</summary>
        public static event Action<PlayerHealth, ulong> WentDown;
        /// <summary>Server: (victim, attacker client id, damage dealt).</summary>
        public static event Action<PlayerHealth, ulong, float> Damaged;
        public PlayerAvatar Avatar => avatar;

        double ServerNow => NetworkManager.ServerTime.Time;

        public override void OnNetworkSpawn()
        {
            if (IsServer) _health.Value = balance.combat.maxHealth;
            _lastPosition = transform.position;
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner) { motor.Downed = false; motor.Stunned = false; }
        }

        void Update()
        {
            if (!IsSpawned) return;

            float dt = Mathf.Max(Time.deltaTime, 1e-5f);
            float speedNow = (transform.position - _lastPosition).magnitude / dt;
            Speed = Mathf.Lerp(Speed, speedNow, 0.2f);
            _lastPosition = transform.position;

            if (IsServer) ServerTick();
            if (IsOwner) OwnerTick();

            // Greybox: lie flat when downed or knocked over. Animation replaces this in the art pass.
            bool flat = IsDowned || IsStunned;
            var target = Quaternion.Euler(flat ? 82f : 0f, 0f, 0f);
            visual.localRotation = Quaternion.RotateTowards(visual.localRotation, target, 500f * Time.deltaTime);
        }

        // ------------------------------------------------------------ server

        void ServerTick()
        {
            var c = balance.combat;
            double now = ServerNow;

            if (!_downed.Value)
            {
                if (_health.Value < c.regenTo && now - _lastDamageTime >= c.regenDelay)
                    _health.Value = Mathf.Min(c.regenTo, _health.Value + c.regenPerSecond * Time.deltaTime);
                return;
            }

            if (_reviver.Value != NoOne)
            {
                var helper = PlayerAvatar.Find(_reviver.Value);
                if (!CanRevive(helper, 1.5f)) { _reviver.Value = NoOne; }
                else if (now >= _reviveEndsAt.Value) { GetUp(c.reviveHealth); }
                return;
            }

            // Milestone 4 routes this to the team rules (robber: busted, cop: back at the Station).
            if (now >= _downedUntil.Value) Respawn();
        }

        bool CanRevive(PlayerAvatar helper, float slack)
        {
            if (helper == null || helper == avatar) return false;
            if (!helper.Health.CanAct || helper.CurrentVehicle != null) return false;
            return Vector3.Distance(helper.transform.position, transform.position) <= balance.combat.reviveRange + slack;
        }

        /// <summary>Server: plain damage from any source. Returns true if this put the player down.</summary>
        public bool ApplyDamage(float amount, ulong attackerClientId = NoOne)
        {
            if (!IsServer || amount <= 0f || _downed.Value) return false;
            float armor = _armor.Value, health = _health.Value;
            WeaponMath.ApplyDamage(amount, ref armor, ref health);
            _armor.Value = armor;
            _health.Value = health;
            _lastDamageTime = ServerNow;
            Damaged?.Invoke(this, attackerClientId, amount);
            if (health > 0f) return false;
            GoDown(attackerClientId);
            return true;
        }

        void GoDown(ulong attackerClientId)
        {
            _health.Value = 0f;
            _downed.Value = true;
            _downedUntil.Value = ServerNow + balance.combat.downedSeconds;
            _reviver.Value = NoOne;
            WentDown?.Invoke(this, attackerClientId);
        }

        void GetUp(float health)
        {
            _downed.Value = false;
            _reviver.Value = NoOne;
            _health.Value = health;
            _lastDamageTime = ServerNow;
        }

        /// <summary>Server: full health at a spawn point.</summary>
        public void Respawn()
        {
            if (!IsServer) return;
            GetUp(balance.combat.maxHealth);
            _armor.Value = 0f;
            _stunnedUntil.Value = 0;
            RespawnOwnerRpc();
        }

        [Rpc(SendTo.Owner)]
        void RespawnOwnerRpc() => avatar.PlaceAtSpawnPoint();

        /// <summary>Server: put on an armor vest (gun shop, armory).</summary>
        public void GiveArmor()
        {
            if (IsServer) _armor.Value = balance.combat.armorVest;
        }

        /// <summary>Server: a car ran into this player (GDD §6.3).</summary>
        public void HitByCar(Vector3 carVelocity, ulong driverClientId)
        {
            if (!IsServer || _downed.Value || avatar.CurrentVehicle != null) return;
            var c = balance.combat;
            double now = ServerNow;
            if (now - _lastCarHitTime < 1.0) return;

            var outcome = WeaponMath.CarHitOutcome(carVelocity.magnitude * 3.6f, c.carHitMinKmh, c.carHitDownKmh, c.carHitMaxDamage, out float damage);
            if (outcome == WeaponMath.CarHit.None) return;
            _lastCarHitTime = now;

            Vector3 shove = carVelocity * c.carHitShove + Vector3.up * 3f;
            ShoveOwnerRpc(Vector3.ClampMagnitude(shove, 25f));

            if (outcome == WeaponMath.CarHit.Downed)
            {
                _armor.Value = 0f;
                _lastDamageTime = now;
                Damaged?.Invoke(this, driverClientId, _health.Value);
                GoDown(driverClientId);
                return;
            }
            if (!ApplyDamage(damage, driverClientId)) _stunnedUntil.Value = now + c.knockdownSeconds;
        }

        [Rpc(SendTo.Owner)]
        void ShoveOwnerRpc(Vector3 velocity) => motor.AddImpulse(velocity);

        /// <summary>Any player: start (true) or stop (false) reviving this downed player.</summary>
        [Rpc(SendTo.Server)]
        public void RequestReviveRpc(bool start, RpcParams rpc = default)
        {
            ulong sender = rpc.Receive.SenderClientId;
            if (!start)
            {
                if (_reviver.Value == sender) _reviver.Value = NoOne;
                return;
            }
            if (!_downed.Value || _reviver.Value != NoOne) return;
            if (!CanRevive(PlayerAvatar.Find(sender), 1.5f)) return;
            _reviver.Value = sender;
            _reviveEndsAt.Value = ServerNow + balance.combat.reviveSeconds;
        }

        // ------------------------------------------------------------ IDamageable

        public bool CanBeHit => IsSpawned && !_downed.Value && avatar.CurrentVehicle == null;

        public Vector3 WorldToHitSpace(Vector3 worldPoint) => worldPoint - transform.position;

        public bool ResolveHit(Vector3 hitSpacePoint, out Vector3 worldPoint)
        {
            var f = balance.onFoot;
            worldPoint = transform.position + hitSpacePoint;
            if (hitSpacePoint.y < -0.3f || hitSpacePoint.y > f.standHeight + 0.4f) return false;
            return new Vector2(hitSpacePoint.x, hitSpacePoint.z).magnitude <= f.radius + 0.25f;
        }

        public bool TakeHit(float damage, ulong attackerClientId, Vector3 hitSpacePoint, out bool critical)
        {
            var c = balance.combat;
            critical = hitSpacePoint.y >= avatar.BodyHeight - c.headZone;
            return ApplyDamage(critical ? damage * c.headshotMultiplier : damage, attackerClientId);
        }

        // ------------------------------------------------------------ owner

        void OwnerTick()
        {
            bool wasDowned = motor.Downed;
            motor.Downed = IsDowned;
            motor.Stunned = IsStunned;
            if (wasDowned && !IsDowned) motor.StandUp();

            ReviveCandidate = CanAct && avatar.CurrentVehicle == null ? FindReviveCandidate() : null;
            var wanted = ReviveCandidate != null && input.InteractHeld ? ReviveCandidate : null;
            if (wanted == _reviving) return;
            if (_reviving != null && _reviving.IsSpawned) _reviving.RequestReviveRpc(false);
            _reviving = wanted;
            if (_reviving != null) _reviving.RequestReviveRpc(true);
        }

        PlayerHealth FindReviveCandidate()
        {
            PlayerHealth best = null;
            float bestDistance = balance.combat.reviveRange;
            foreach (var other in PlayerAvatar.All)
            {
                if (other == avatar || !other.Health.IsDowned) continue;
                float distance = Vector3.Distance(other.transform.position, transform.position);
                if (distance <= bestDistance) { bestDistance = distance; best = other.Health; }
            }
            return best;
        }
    }
}
