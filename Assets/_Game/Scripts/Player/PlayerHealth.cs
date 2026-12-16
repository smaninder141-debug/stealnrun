using System;
using StealAndRun.AI;
using StealAndRun.Combat;
using StealAndRun.Match;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// Health, armor, the Downed state, revives, cuffs and being busted (GDD §4.5, §5, §6.3). The
    /// server owns every value; the owning client only applies the consequences to its own movement.
    /// </summary>
    public sealed class PlayerHealth : NetworkBehaviour, IDamageable, IInteractable
    {
        public const ulong NoOne = ulong.MaxValue;
        /// <summary>Stands in the helper's place while an AI officer cuffs this player (GDD §9.3); not a client id.</summary>
        public const ulong OfficerHolds = ulong.MaxValue - 1;

        /// <summary>What holding Interact next to another player does.</summary>
        public enum HoldKind : byte { None = 0, Revive = 1, Cuff = 2 }

        [SerializeField] Balance balance;
        [SerializeField] PlayerAvatar avatar;
        [SerializeField] PlayerMotor motor;
        [SerializeField] Transform visual;

        readonly NetworkVariable<float> _health = new NetworkVariable<float>(100f);
        readonly NetworkVariable<float> _armor = new NetworkVariable<float>(0f);
        readonly NetworkVariable<bool> _downed = new NetworkVariable<bool>(false);
        readonly NetworkVariable<double> _downedUntil = new NetworkVariable<double>(0);
        readonly NetworkVariable<double> _stunnedUntil = new NetworkVariable<double>(0);
        // Someone is holding Interact on this player: reviving a team-mate or cuffing a robber.
        readonly NetworkVariable<ulong> _helper = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<HoldKind> _holdKind = new NetworkVariable<HoldKind>(HoldKind.None);
        readonly NetworkVariable<double> _holdEndsAt = new NetworkVariable<double>(0);
        // Busted: out of play until the respawn time.
        readonly NetworkVariable<bool> _busted = new NetworkVariable<bool>(false);
        readonly NetworkVariable<double> _bustedUntil = new NetworkVariable<double>(0);

        // Server: the bust is over and the owner was sent to this spawn point; the robber gets up once the server sees
        // them there (ServerEndBust).
        bool _sentBack;
        Vector3 _sentBackTo;

        // Server: the AI officer holding the cuffs while the helper is OfficerHolds, else null (GDD §9.3).
        PoliceUnit _officer;

        double _lastDamageTime = double.NegativeInfinity;
        double _lastCarHitTime = double.NegativeInfinity;
        Vector3 _lastPosition;

        public float Current => _health.Value;
        public float Max => balance.combat.maxHealth;
        public float Armor => _armor.Value;
        public bool IsDowned => _downed.Value;
        public bool IsStunned => IsSpawned && ServerNow < _stunnedUntil.Value;
        /// <summary>Arrested: lying cuffed until the respawn timer ends (GDD §4.5).</summary>
        public bool IsBusted => _busted.Value;
        public bool CanAct => !IsDowned && !IsStunned && !IsBusted;
        public float DownedSecondsLeft => IsDowned ? Mathf.Max(0f, (float)(_downedUntil.Value - ServerNow)) : 0f;
        public float BustedSecondsLeft => IsBusted ? Mathf.Max(0f, (float)(_bustedUntil.Value - ServerNow)) : 0f;
        /// <summary>What is being done to this player right now: nothing, a revive or a cuffing.</summary>
        public HoldKind BeingHeld => _helper.Value == NoOne ? HoldKind.None : _holdKind.Value;
        public bool BeingRevived => BeingHeld == HoldKind.Revive;
        public bool BeingCuffed => BeingHeld == HoldKind.Cuff;
        /// <summary>0..1 while someone is reviving or cuffing this player.</summary>
        public float HoldProgress => BeingHeld == HoldKind.None ? 0f
            : Mathf.Clamp01(1f - (float)(_holdEndsAt.Value - ServerNow) / HoldSeconds(_holdKind.Value));
        /// <summary>The player holding Interact on this one (a team-mate reviving, a cop cuffing), or null: nobody, or an AI officer.</summary>
        public PlayerAvatar Holder
        {
            get
            {
                ulong helper = _helper.Value;
                return helper == NoOne || helper == OfficerHolds ? null : PlayerAvatar.Find(helper);
            }
        }
        /// <summary>Server: the AI officer cuffing this player, or null (GDD §9.3).</summary>
        public PoliceUnit CuffingOfficer => _officer;
        /// <summary>How long the stun (a taser dart, a tackle, a knock from a car) has left; 0 when not stunned.</summary>
        public float StunSecondsLeft => IsStunned ? Mathf.Max(0f, (float)(_stunnedUntil.Value - ServerNow)) : 0f;
        public float Speed { get; private set; }

        /// <summary>Server: (victim, attacker client id or <see cref="NoOne"/>).</summary>
        public static event Action<PlayerHealth, ulong> WentDown;
        /// <summary>Server: (victim, attacker client id, damage dealt).</summary>
        public static event Action<PlayerHealth, ulong, float> Damaged;
        /// <summary>Server: a bullet from (attacker client id) hit this player. Heat listens (GDD §4.3).</summary>
        public static event Action<PlayerHealth, ulong> Shot;
        /// <summary>Server: (driver client id) ran into this player hard enough to hurt or knock them down.</summary>
        public static event Action<PlayerHealth, ulong> RunOver;
        /// <summary>Server: (attacker client id) stunned this player without hurting them (the taser).</summary>
        public static event Action<PlayerHealth, ulong> Stunned;
        public PlayerAvatar Avatar => avatar;

        double ServerNow => NetworkManager.ServerTime.Time;

        public override void OnNetworkSpawn()
        {
            if (IsServer) _health.Value = balance.combat.maxHealth;
            _lastPosition = transform.position;
            Interactables.Register(this);
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner) { motor.Downed = false; motor.Stunned = false; }
            Interactables.Unregister(this);
        }

        float HoldSeconds(HoldKind kind) => kind == HoldKind.Cuff ? balance.match.cuffSeconds : balance.combat.reviveSeconds;

        /// <summary>
        /// What <paramref name="helper"/> holding Interact would do to this player (same answer on every
        /// machine): revive a downed team-mate, or - for a cop - cuff a downed or stunned robber.
        /// </summary>
        public HoldKind HoldFor(PlayerAvatar helper, float rangeSlack = 0f)
        {
            if (helper == null || helper == avatar || IsBusted) return HoldKind.None;
            if (!helper.Health.CanAct || helper.CurrentVehicle != null || avatar.CurrentVehicle != null) return HoldKind.None;

            Team mine = avatar.Match.Team, theirs = helper.Match.Team;
            HoldKind kind = HoldKind.None;
            if (IsDowned && mine == theirs) kind = HoldKind.Revive;
            else if (theirs == Team.Cops && Cuffable) kind = HoldKind.Cuff;
            if (kind == HoldKind.None) return kind;

            float range = kind == HoldKind.Cuff ? balance.match.cuffRange : balance.combat.reviveRange;
            return Vector3.Distance(helper.transform.position, transform.position) <= range + rangeSlack ? kind : HoldKind.None;
        }

        /// <summary>
        /// Whether anyone may cuff this player now, a cop or an AI officer (GDD §4.5, §5, §9.3): a robber, not busted,
        /// on foot, downed or stunned, while combat is allowed. Who cuffs, and from how far, the callers check.
        /// </summary>
        bool Cuffable => avatar.Match.Team == Team.Robbers && !IsBusted && avatar.CurrentVehicle == null
                         && (IsDowned || IsStunned) && MatchManager.CombatAllowedNow;

        /// <summary>
        /// Server: whether AI <paramref name="officer"/> may cuff this player now (GDD §9.3): the officer up and not
        /// knocked over, the match being played, this player cuffable as for a cop (<see cref="HoldFor"/>), and the
        /// officer within cuffing range plus <paramref name="rangeSlack"/>, and this player outside the robbers' base (asked
        /// every frame of a hold, so a robber who crawls into the base is let go at once, not at the officer's next think).
        /// </summary>
        public bool CuffableBy(PoliceUnit officer, float rangeSlack)
        {
            if (officer == null || !officer.CanAct || !MatchManager.PlayingNow || !Cuffable) return false;
            if (officer.InRobberBase(transform.position)) return false;
            return Vector3.Distance(officer.transform.position, transform.position) <= balance.match.cuffRange + rangeSlack;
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
            bool flat = IsDowned || IsStunned || IsBusted;
            var target = Quaternion.Euler(flat ? 82f : 0f, 0f, 0f);
            visual.localRotation = Quaternion.RotateTowards(visual.localRotation, target, 500f * Time.deltaTime);
        }

        // ------------------------------------------------------------ server

        void ServerTick()
        {
            var c = balance.combat;
            double now = ServerNow;

            if (_busted.Value)
            {
                if (now >= _bustedUntil.Value) ServerEndBust(now);
                return;
            }

            if (_helper.Value != NoOne)
            {
                // An AI officer's cuffs first: no player has that id, so the player check below would let go at once.
                if (_helper.Value == OfficerHolds)
                {
                    var officer = _officer;
                    if (officer == null || !CuffableBy(officer, balance.network.interactRangeSlack)) ClearHold();
                    else if (now >= _holdEndsAt.Value)
                    {
                        ClearHold();
                        ServerOut(NoOne, officer);
                    }
                    return;
                }
                ulong helperId = _helper.Value;
                var kind = _holdKind.Value;
                if (HoldFor(PlayerAvatar.Find(helperId), balance.network.interactRangeSlack) != kind) ClearHold();
                else if (now >= _holdEndsAt.Value)
                {
                    ClearHold();
                    if (kind == HoldKind.Revive) GetUp(c.reviveHealth);
                    else ServerOut(helperId);
                }
                return;
            }

            if (!_downed.Value)
            {
                if (_health.Value < c.regenTo && now - _lastDamageTime >= c.regenDelay)
                    _health.Value = Mathf.Min(c.regenTo, _health.Value + c.regenPerSecond * Time.deltaTime);
                return;
            }

            // Nobody came: the match decides what that means for this team.
            if (now >= _downedUntil.Value) ServerOut(NoOne);
        }

        // The server sees other players a moment late, so it is a little generous with reach.


        /// <summary>Cuffed (by a cop, or by AI <paramref name="officer"/>), or left on the ground too long: hand over to the team rules.</summary>
        void ServerOut(ulong copClientId, PoliceUnit officer = null)
        {
            var match = MatchManager.Instance;
            if (match != null) match.ServerPlayerOut(this, copClientId, officer);
            else ServerRespawn();
        }

        /// <summary>Server: nobody is holding this player any more (a revive or a cuffing finished or broke off).</summary>
        void ClearHold()
        {
            _helper.Value = NoOne;
            _officer = null;
        }

        /// <summary>Server: plain damage from any source. Returns true if this put the player down.</summary>
        public bool ApplyDamage(float amount, ulong attackerClientId = NoOne)
        {
            if (!IsServer || amount <= 0f || _downed.Value || _busted.Value) return false;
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
            // A cop who is not revived is back at the Station sooner than a robber is busted (GDD §5).
            float seconds = avatar.Match.Team == Team.Cops ? balance.match.copDownedSeconds : balance.combat.downedSeconds;
            _downedUntil.Value = ServerNow + seconds;
            ClearHold();
            WentDown?.Invoke(this, attackerClientId);
        }

        void GetUp(float health)
        {
            _downed.Value = false;
            _busted.Value = false;
            ClearHold();
            _health.Value = health;
            _lastDamageTime = ServerNow;
        }

        /// <summary>Server: arrested. Lies cuffed where they are, then respawns (GDD §4.5).</summary>
        public void ServerBust(float seconds)
        {
            if (!IsServer) return;
            _sentBack = false;
            avatar.Carry.ServerDrop(Vector3.zero); // GDD §4.5: bags dropped
            _downed.Value = false;
            ClearHold();
            _stunnedUntil.Value = 0;
            _health.Value = 0f;
            _bustedUntil.Value = ServerNow + seconds;
            _busted.Value = true;
        }

        /// <summary>Server: knocked out of action for a while without damage (taser, GDD §8.1).</summary>
        public void ServerStun(float seconds, ulong attackerClientId = NoOne)
        {
            if (!IsServer || seconds <= 0f || _downed.Value || _busted.Value || avatar.CurrentVehicle != null) return;
            _stunnedUntil.Value = System.Math.Max(_stunnedUntil.Value, ServerNow + seconds);
            if (attackerClientId != NoOne) Stunned?.Invoke(this, attackerClientId);
        }

        /// <summary>
        /// Server, the bust over: send the robber to their spawn point still cuffed, and let them up only once the
        /// server has them there. The owner moves them, so the server passes the move on to every other machine
        /// before it lets them up: nobody sees them get up, clean, where they were caught (GDD §4.5, §5). If they have
        /// not arrived after as long again (a spawn point they cannot stand on), they get up wherever they are.
        /// </summary>
        void ServerEndBust(double now)
        {
            var match = MatchManager.Instance;
            if (match == null) { ServerRespawn(); return; }
            if (!_sentBack)
            {
                match.SpawnFor(avatar.Match, out _sentBackTo, out Quaternion rotation);
                _sentBack = true;
                RespawnOwnerRpc(_sentBackTo, rotation);
                return;
            }
            float slack = balance.network.interactRangeSlack;
            bool there = (transform.position - _sentBackTo).sqrMagnitude <= slack * slack;
            if (!there && now < _bustedUntil.Value + balance.match.robberRespawnSeconds) return;
            if (!there) Debug.LogWarning($"[Health] {avatar.PlayerName.Value} never reached their spawn point: up where they are");
            _sentBack = false;
            GetUp(balance.combat.maxHealth);
            _armor.Value = 0f;
            _stunnedUntil.Value = 0;
        }

        /// <summary>Server: whole again, at the spawn point the match gives this player.</summary>
        public void ServerRespawn()
        {
            if (!IsServer) return;
            _sentBack = false;
            GetUp(balance.combat.maxHealth);
            _armor.Value = 0f;
            _stunnedUntil.Value = 0;

            var match = MatchManager.Instance;
            if (match == null) { RespawnAtDefaultRpc(); return; }
            match.SpawnFor(avatar.Match, out Vector3 position, out Quaternion rotation);
            RespawnOwnerRpc(position, rotation);
        }

        [Rpc(SendTo.Owner)]
        void RespawnOwnerRpc(Vector3 position, Quaternion rotation) => avatar.PlaceAt(position, rotation);

        [Rpc(SendTo.Owner)]
        void RespawnAtDefaultRpc() => avatar.PlaceAtSpawnPoint();

        /// <summary>Server: put on an armor vest (gun shop, armory).</summary>
        public void GiveArmor()
        {
            if (IsServer) _armor.Value = balance.combat.armorVest;
        }

        /// <summary>Server: a car ran into this player (GDD §6.3).</summary>
        public void HitByCar(Vector3 carVelocity, ulong driverClientId)
        {
            if (!IsServer || _downed.Value || _busted.Value || avatar.CurrentVehicle != null) return;
            var c = balance.combat;
            double now = ServerNow;
            if (now - _lastCarHitTime < 1.0) return;

            var outcome = WeaponMath.CarHitOutcome(carVelocity.magnitude * 3.6f, c.carHitMinKmh, c.carHitDownKmh, c.carHitMaxDamage, out float damage);
            if (outcome == WeaponMath.CarHit.None) return;
            _lastCarHitTime = now;
            if (driverClientId != NoOne) RunOver?.Invoke(this, driverClientId);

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

        // ------------------------------------------------------------ IInteractable (revive, cuff)

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Hold;
        public int Priority => InteractPriority.Player;

        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = Vector3.Distance(who.transform.position, transform.position);
            return HoldFor(who, rangeSlack) != HoldKind.None;
        }

        public string Prompt(PlayerAvatar who)
        {
            bool cuff = HoldFor(who) == HoldKind.Cuff;
            return BeingHeld != HoldKind.None
                ? $"{(BeingCuffed ? "Cuffing" : "Reviving")}… {HoldProgress * 100f:0}%"
                : $"Hold E — {(cuff ? "cuff" : "revive")} {avatar.PlayerName.Value}";
        }

        public void ServerInteract(PlayerAvatar who) { }

        /// <summary>
        /// Server: someone started or stopped holding Interact on this player. What it means - a revive
        /// or a cuffing - follows from the two teams (<see cref="HoldFor"/>).
        /// </summary>
        public void ServerHold(PlayerAvatar who, bool holding)
        {
            ulong helper = who.OwnerClientId;
            if (!holding)
            {
                if (_helper.Value == helper) ClearHold();
                return;
            }
            if (_helper.Value != NoOne) return; // one at a time: a team-mate, a cop or an AI officer
            var kind = HoldFor(who, balance.network.interactRangeSlack);
            if (kind == HoldKind.None) return;
            _holdKind.Value = kind;
            _holdEndsAt.Value = ServerNow + HoldSeconds(kind);
            _helper.Value = helper;
        }

        /// <summary>
        /// Server: AI <paramref name="officer"/> starts (<paramref name="holding"/>) or stops cuffing this player
        /// (GDD §9.3). Safe to call every think: holding on while it already holds the cuffs changes nothing (the cuff
        /// time runs on), and stopping lets go only of this officer's own hold. Starting is refused while anyone else
        /// holds this player, or when <see cref="CuffableBy"/> says no. Returns whether this officer holds the cuffs now.
        /// The cuffing then runs in <see cref="ServerTick"/>: it breaks as a player's does, and at the end the robber is
        /// busted with nobody credited (<see cref="MatchManager.ServerPlayerOut"/>).
        /// </summary>
        public bool ServerCuffByOfficer(PoliceUnit officer, bool holding)
        {
            if (!IsServer || officer == null) return false;
            bool mine = _helper.Value == OfficerHolds && _officer == officer;
            if (!holding)
            {
                if (mine) ClearHold();
                return false;
            }
            if (mine) return true;
            if (_helper.Value != NoOne || !CuffableBy(officer, 0f)) return false;
            _officer = officer;
            _holdKind.Value = HoldKind.Cuff;
            _holdEndsAt.Value = ServerNow + balance.match.cuffSeconds;
            _helper.Value = OfficerHolds;
            return true;
        }

        // ------------------------------------------------------------ IDamageable

        public bool CanBeHit => IsSpawned && !_downed.Value && !_busted.Value && avatar.CurrentVehicle == null;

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
            if (IsServer && damage > 0f && attackerClientId != NoOne && !_downed.Value && !_busted.Value) Shot?.Invoke(this, attackerClientId);
            return ApplyDamage(critical ? damage * c.headshotMultiplier : damage, attackerClientId);
        }

        // ------------------------------------------------------------ owner

        void OwnerTick()
        {
            bool wasDowned = motor.Downed;
            motor.Downed = IsDowned;
            motor.Stunned = IsStunned || IsBusted;
            if (wasDowned && !IsDowned) motor.StandUp();
        }
    }
}
