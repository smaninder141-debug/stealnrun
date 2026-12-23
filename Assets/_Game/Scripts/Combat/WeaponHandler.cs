using System;
using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Combat
{
    /// <summary>
    /// A player's guns (GDD §8.1). The owner aims, fires and sees the result at once; every shot is then
    /// reported to the server, which checks fire rate, ammo, range and line of sight before any damage
    /// is applied (TECH §2).
    /// </summary>
    public sealed class WeaponHandler : NetworkBehaviour
    {
        public const byte Holstered = byte.MaxValue;

        [SerializeField] Balance balance;
        [SerializeField] WeaponCatalog catalog;
        [SerializeField] PlayerAvatar avatar;
        [SerializeField] PlayerHealth health;
        [SerializeField] PlayerMotor motor;
        [SerializeField] PlayerCamera playerCamera;
        [SerializeField] InputReader input;
        [SerializeField] Transform gun;
        [SerializeField] Renderer gunRenderer;
        [SerializeField] Material tracerMaterial;

        readonly NetworkVariable<byte> _equipped = new NetworkVariable<byte>(
            Holstered, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<uint> _ownedMask = new NetworkVariable<uint>(0);
        /// <summary>Server time until which no weapon can be used (GDD §5: rules of engagement).</summary>
        readonly NetworkVariable<double> _lockedUntil = new NetworkVariable<double>(0);

        // Owner's prediction.
        int[] _ammo;
        double _nextFireTime, _reloadEndsAt = -1, _faceViewUntil;
        int _reloadingWeapon = -1;

        // Server's truth.
        int[] _serverAmmo;
        double[] _serverLastShot;
        double _serverReloadEndsAt = -1;
        int _serverReloadingWeapon = -1;

        MaterialPropertyBlock _block;

        public WeaponCatalog Catalog => catalog;
        public int EquippedIndex => _equipped.Value == Holstered ? -1 : _equipped.Value;
        public WeaponDef Equipped => catalog.Get(EquippedIndex);
        public bool Owns(int index) => index >= 0 && index < 32 && (_ownedMask.Value & (1u << index)) != 0;
        public int Ammo => EquippedIndex >= 0 ? _ammo[EquippedIndex] : 0;
        public bool IsReloading => _reloadingWeapon >= 0;
        public bool IsAiming { get; private set; }
        /// <summary>Weapons locked after breaking the rules of engagement: holstered, and none can be drawn.</summary>
        public bool IsLocked => IsSpawned && NetworkManager.ServerTime.Time < _lockedUntil.Value;
        public float LockedSecondsLeft => IsLocked ? (float)(_lockedUntil.Value - NetworkManager.ServerTime.Time) : 0f;
        /// <summary>Spread of the next shot in degrees, for the crosshair.</summary>
        public float CurrentSpread => Equipped == null ? 0f : IsAiming ? Equipped.aimSpread : Equipped.hipSpread;
        /// <summary>Owner: Time.time of the last confirmed hit, and whether it was a headshot / a down.</summary>
        public float LastHitTime { get; private set; } = -10f;
        public bool LastHitCritical { get; private set; }
        public bool LastHitDowned { get; private set; }
        /// <summary>Owner: confirmed hits so far (tests and bots).</summary>
        public int HitsConfirmed { get; private set; }
        /// <summary>Server: shots that passed / failed validation (tests and cheat logging).</summary>
        public int ServerShotsAccepted { get; private set; }
        public int ServerShotsRejected { get; private set; }

        /// <summary>Server: a validated shot was fired (the heat system listens in milestone 6).</summary>
        public static event Action<WeaponHandler, WeaponDef> ShotFired;
        public PlayerAvatar Avatar => avatar;

        void Awake()
        {
            _ammo = new int[catalog.Count];
            _serverAmmo = new int[catalog.Count];
            _serverLastShot = new double[catalog.Count];
            for (int i = 0; i < catalog.Count; i++)
            {
                _ammo[i] = _serverAmmo[i] = catalog.weapons[i].magazine;
                _serverLastShot[i] = double.NegativeInfinity;
            }
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                avatar.Match.TeamChanged += ServerGiveLoadout;
                ServerGiveLoadout(avatar.Match.Team);
            }
            _equipped.OnValueChanged += OnEquippedChanged;
            RefreshGun();
        }

        public override void OnNetworkDespawn()
        {
            _equipped.OnValueChanged -= OnEquippedChanged;
            avatar.Match.TeamChanged -= ServerGiveLoadout;
        }

        /// <summary>
        /// Server: what this player carries. Each team gets its free gear (pistol; taser for cops).
        /// Until the gun shop exists (milestone 9) the development switch hands out the paid guns too.
        /// </summary>
        /// <summary>Server: no weapon for <paramref name="seconds"/> (GDD §5: rules of engagement).</summary>
        public void ServerLock(float seconds)
        {
            if (!IsServer || seconds <= 0f) return;
            _lockedUntil.Value = System.Math.Max(_lockedUntil.Value, NetworkManager.ServerTime.Time + seconds);
        }

        /// <summary>
        /// Tests and dev checks, which were written with every gun in hand: everyone owns every weapon their team may
        /// carry, as with <c>combat.devAllWeapons</c>.
        /// </summary>
        public static bool AllWeaponsForDev;

        /// <summary>Server: a weapon bought at a gun shop or the armory (GDD §8.1): theirs until the next match starts.</summary>
        public void ServerGive(int index)
        {
            if (!IsServer || index < 0 || index >= catalog.Count || !catalog.weapons[index].AvailableTo(avatar.Match.Team)) return;
            _ownedMask.Value |= 1u << index;
        }

        /// <summary>Server, match reset: back to the free gear of their team.</summary>
        public void ServerResetLoadout() { if (IsServer) ServerGiveLoadout(avatar.Match.Team); }

        void ServerGiveLoadout(Team team)
        {
            uint mask = 0;
            for (int i = 0; i < catalog.Count; i++)
            {
                var def = catalog.weapons[i];
                if (!def.AvailableTo(team)) continue;
                if (balance.combat.devAllWeapons || AllWeaponsForDev || def.PriceFor(team) == 0) mask |= 1u << i;
            }
            _ownedMask.Value = mask;
        }

        /// <summary>Server: full magazines for a fresh start (match reset).</summary>
        public void ServerRefill()
        {
            if (!IsServer) return;
            for (int i = 0; i < catalog.Count; i++) _serverAmmo[i] = catalog.weapons[i].magazine;
            _serverReloadingWeapon = -1;
            RefillOwnerRpc();
        }

        [Rpc(SendTo.Owner)]
        void RefillOwnerRpc()
        {
            for (int i = 0; i < catalog.Count; i++) _ammo[i] = catalog.weapons[i].magazine;
            _reloadingWeapon = -1;
        }

        void OnEquippedChanged(byte previous, byte current) => RefreshGun();

        static Mesh _box;

        void RefreshGun()
        {
            var def = Equipped;
            gun.gameObject.SetActive(def != null);
            if (def == null) return;
            var filter = gun.GetComponent<MeshFilter>();
            if (_box == null) _box = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            filter.sharedMesh = def.model != null ? def.model : _box;
            gun.localScale = def.model != null ? Vector3.one : def.modelSize;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor("_BaseColor", def.tint);
            gunRenderer.SetPropertyBlock(_block, def.model != null ? 1 : 0); // a model's accent; a box all over
        }

        // ------------------------------------------------------------ owner

        void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            double now = Time.timeAsDouble;

            if (_reloadingWeapon >= 0 && now >= _reloadEndsAt)
            {
                _ammo[_reloadingWeapon] = catalog.weapons[_reloadingWeapon].magazine;
                _reloadingWeapon = -1;
            }

            bool canAct = health.CanAct;
            bool driving = avatar.SeatIndex == 0;
            var def = Equipped;

            // A weapon that is not allowed in a car goes away when you sit down; so does any gun when downed.
            if (def != null && avatar.CurrentVehicle != null && (driving || !def.usableFromVehicle)) { Equip(-1); def = null; }
            if (def != null && (health.IsDowned || health.IsBusted)) { Equip(-1); def = null; }
            // A team change can take a weapon away (the taser belongs to cops).
            if (def != null && !Owns(EquippedIndex)) { Equip(-1); def = null; }
            // Carrying a bag: pistols only (GDD §4.2).
            if (def != null && !def.usableWithBag && avatar.Carry.IsCarrying) { Equip(-1); def = null; }
            // Rules of engagement broken: weapons away until the lock ends (GDD §5).
            if (def != null && IsLocked) { Equip(-1); def = null; }

            if (input.enabled && canAct && !driving)
            {
                int slot = input.SlotPressed;
                if (slot >= 0) Equip(slot == EquippedIndex ? -1 : slot);
                else if (input.HolsterPressed) Equip(-1);
                // At the wardrobe, next / previous pick an outfit instead (GDD §4.3, §6.1).
                else if (!avatar.Interactor.TakesNextPrevious && input.NextWeaponPressed) Cycle(1);
                else if (!avatar.Interactor.TakesNextPrevious && input.PreviousWeaponPressed) Cycle(-1);
                def = Equipped;
            }

            IsAiming = def != null && canAct && input.enabled && input.AimHeld;
            motor.Aiming = IsAiming;
            motor.FaceView = now < _faceViewUntil;
            playerCamera.Aiming = IsAiming;

            if (def == null || !canAct || !input.enabled || !playerCamera.CursorLocked) return;

            if (input.ReloadPressed) StartReload();
            bool trigger = def.automatic ? input.AttackHeld : input.AttackPressed;
            if (trigger) TryFire(CrosshairPoint(def), IsAiming);
        }

        /// <summary>Owner: -1 holsters. Ignored for weapons the player does not own.</summary>
        public void Equip(int index)
        {
            if (!IsOwner) return;
            if (index >= 0)
            {
                var def = catalog.Get(index);
                if (def == null || !Owns(index) || !health.CanAct || IsLocked) return;
                if (!def.usableWithBag && avatar.Carry.IsCarrying) return;
                if (avatar.CurrentVehicle != null && (avatar.SeatIndex == 0 || !def.usableFromVehicle)) return;
            }
            byte value = index < 0 ? Holstered : (byte)index;
            if (_equipped.Value == value) return;
            _reloadingWeapon = -1; // swapping cancels a reload
            _equipped.Value = value;
        }

        void Cycle(int step)
        {
            int count = catalog.Count + 1; // the extra position is "holstered"
            int position = EquippedIndex < 0 ? catalog.Count : EquippedIndex;
            for (int i = 0; i < count; i++)
            {
                position = (position + step + count) % count;
                if (position == catalog.Count) { Equip(-1); return; }
                if (!Owns(position)) continue;
                Equip(position);
                if (EquippedIndex == position) return;
            }
        }

        /// <summary>Owner: begin reloading the weapon in hand.</summary>
        public void StartReload()
        {
            int index = EquippedIndex;
            if (!IsOwner || index < 0 || _reloadingWeapon >= 0) return;
            var def = catalog.weapons[index];
            if (_ammo[index] >= def.magazine) return;
            _reloadingWeapon = index;
            _reloadEndsAt = Time.timeAsDouble + def.reloadSeconds;
            ReloadRpc((byte)index);
        }

        /// <summary>The world point under the crosshair, out to the weapon's range.</summary>
        Vector3 CrosshairPoint(WeaponDef def)
        {
            var cam = playerCamera.Camera.transform;
            // Start the ray level with the player so things between camera and player are ignored.
            float skip = Mathf.Max(0f, Vector3.Dot(avatar.EyePosition - cam.position, cam.forward));
            Vector3 origin = cam.position + cam.forward * skip;
            return Cast(origin, cam.forward, def.maxRange, out var hit) ? hit.point : origin + cam.forward * def.maxRange;
        }

        /// <summary>
        /// Owner: fire the weapon in hand towards a world point. Returns false if it could not fire
        /// (no weapon, empty, reloading, too soon, downed, driving).
        /// </summary>
        public bool TryFire(Vector3 aimPoint, bool aiming)
        {
            int index = EquippedIndex;
            if (!IsOwner || index < 0 || !health.CanAct || avatar.SeatIndex == 0 || IsLocked) return false;
            if (!MatchManager.CombatAllowedNow) return false;
            var def = catalog.weapons[index];
            if (!def.usableWithBag && avatar.Carry.IsCarrying) return false;
            if (avatar.CurrentVehicle != null && !def.usableFromVehicle) return false;

            double now = Time.timeAsDouble;
            if (_reloadingWeapon >= 0 || now < _nextFireTime) return false;
            if (_ammo[index] <= 0) { StartReload(); return false; }

            _ammo[index]--;
            _nextFireTime = now + def.FireInterval;
            _faceViewUntil = now + balance.combat.faceViewAfterShot;

            Vector3 origin = avatar.EyePosition;
            Vector3 forward = aimPoint - origin;
            if (forward.sqrMagnitude < 0.01f) forward = transform.forward;
            float spread = aiming ? def.aimSpread : def.hipSpread;

            var reports = new PelletReport[def.pellets];
            for (int i = 0; i < reports.Length; i++)
            {
                Vector3 direction = WeaponMath.Spread(forward, spread, UnityEngine.Random.value, UnityEngine.Random.value);
                var report = new PelletReport { End = origin + direction * def.maxRange };
                if (Cast(origin, direction, def.maxRange, out var hit))
                {
                    report.End = hit.point;
                    var target = hit.collider.GetComponentInParent<IDamageable>();
                    if (target != null && target.CanBeHit && target is NetworkBehaviour behaviour)
                    {
                        report.HasTarget = true;
                        report.Target = behaviour.NetworkObject;
                        report.HitSpacePoint = target.WorldToHitSpace(hit.point);
                    }
                }
                reports[i] = report;
                ShotEffects.Tracer(origin, report.End, tracerMaterial, def.tint);
            }
            StealAndRun.Audio.Sfx.Shot(origin, def.damage, def.pellets);

            playerCamera.AddRecoil(def.recoilPitch, UnityEngine.Random.Range(-def.recoilYaw, def.recoilYaw));
            FireRpc((byte)index, origin, reports);
            if (_ammo[index] <= 0) StartReload();
            return true;
        }

        /// <summary>Nearest thing on the line that is not the shooter or the car they sit in (<see cref="ShotRay"/>).</summary>
        bool Cast(Vector3 origin, Vector3 direction, float distance, out RaycastHit nearest)
        {
            Transform ownCar = avatar.CurrentVehicle != null ? avatar.CurrentVehicle.transform : null;
            return ShotRay.Cast(origin, direction, distance, transform, ownCar, out nearest);
        }

        [Rpc(SendTo.Owner)]
        void HitConfirmRpc(bool critical, bool downed)
        {
            LastHitTime = Time.time;
            LastHitCritical = critical;
            LastHitDowned = downed;
            HitsConfirmed++;
        }

        [Rpc(SendTo.NotOwner)]
        void ShotEffectRpc(byte weapon, Vector3 origin, Vector3[] ends)
        {
            var def = catalog.Get(weapon);
            if (def == null || IsOwner) return;
            foreach (var end in ends) ShotEffects.Tracer(origin, end, tracerMaterial, def.tint);
            StealAndRun.Audio.Sfx.Shot(origin, def.damage, def.pellets);
        }

        // ------------------------------------------------------------ server

        [Rpc(SendTo.Server)]
        void ReloadRpc(byte weapon, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            var def = catalog.Get(weapon);
            if (def == null || !Owns(weapon)) return;
            ServerFinishReload();
            _serverReloadingWeapon = weapon;
            _serverReloadEndsAt = Time.timeAsDouble + def.reloadSeconds * balance.combat.fireRateSlack;
        }

        void ServerFinishReload()
        {
            if (_serverReloadingWeapon < 0 || Time.timeAsDouble < _serverReloadEndsAt) return;
            _serverAmmo[_serverReloadingWeapon] = catalog.weapons[_serverReloadingWeapon].magazine;
            _serverReloadingWeapon = -1;
        }

        [Rpc(SendTo.Server)]
        void FireRpc(byte weapon, Vector3 origin, PelletReport[] pellets, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            if (!ServerValidateShot(weapon, origin, pellets, out var def)) { ServerShotsRejected++; return; }
            ServerShotsAccepted++;

            var c = balance.combat;
            bool anyHit = false, anyCritical = false, anyDowned = false;
            var ends = new Vector3[pellets.Length];
            for (int i = 0; i < pellets.Length; i++)
            {
                ends[i] = pellets[i].End;
                if (!pellets[i].HasTarget) continue;
                if (!pellets[i].Target.TryGet(out NetworkObject targetObject)) continue;
                if (targetObject == NetworkObject) continue;
                var target = targetObject.GetComponent<IDamageable>();
                if (target == null || !target.CanBeHit) continue;
                if (!target.ResolveHit(pellets[i].HitSpacePoint, out Vector3 point)) continue;

                float distance = Vector3.Distance(origin, point);
                if (distance > def.maxRange + c.targetTolerance) continue;

                // The shot line the client claims must pass close to where the server sees the target.
                float allowed = c.targetTolerance + (target.Speed + health.Speed) * c.lagAllowance;
                if (WeaponMath.DistanceToSegment(point, origin, pellets[i].End) > allowed) continue;

                // Rough line of sight against the static world only; stop a little short of the target.
                Vector3 toTarget = point - origin;
                float reach = toTarget.magnitude - 1f;
                if (reach > 0f && Physics.Raycast(origin, toTarget.normalized, reach, ShotRay.CoverMask, QueryTriggerInteraction.Ignore)) continue;

                bool downed = target.TakeHit(def.DamageAt(distance), OwnerClientId, pellets[i].HitSpacePoint, out bool critical);
                if (def.stunSeconds > 0f && target is PlayerHealth struck) struck.ServerStun(def.stunSeconds, OwnerClientId);
                anyHit = true;
                anyCritical |= critical;
                anyDowned |= downed;
            }

            ShotEffectRpc(weapon, origin, ends);
            if (anyHit) HitConfirmRpc(anyCritical, anyDowned);
            ShotFired?.Invoke(this, def);
        }

        bool ServerValidateShot(byte weapon, Vector3 origin, PelletReport[] pellets, out WeaponDef def)
        {
            var c = balance.combat;
            def = catalog.Get(weapon);
            if (def == null || !Owns(weapon) || pellets == null || pellets.Length == 0 || pellets.Length > def.pellets) return false;
            if (!health.CanAct || avatar.SeatIndex == 0 || IsLocked) return false;
            if (!MatchManager.CombatAllowedNow) return false;
            if (!def.usableWithBag && avatar.Carry.IsCarrying) return false;
            if (avatar.CurrentVehicle != null && !def.usableFromVehicle) return false;

            ServerFinishReload();
            double now = Time.timeAsDouble;
            bool reloading = _serverReloadingWeapon == weapon;
            if (!WeaponMath.FireAllowed(now, _serverLastShot[weapon], def.FireInterval, _serverAmmo[weapon], reloading, c.fireRateSlack))
                return false;

            float carSpeed = avatar.CurrentVehicle != null ? avatar.CurrentVehicle.Health.Speed : 0f;
            float allowedOrigin = c.originTolerance + (health.Speed + carSpeed) * c.lagAllowance;
            if (Vector3.Distance(origin, avatar.EyePosition) > allowedOrigin) return false;

            _serverAmmo[weapon]--;
            _serverLastShot[weapon] = now;
            _serverReloadingWeapon = -1; // firing another gun cancels a reload
            return true;
        }
    }
}
