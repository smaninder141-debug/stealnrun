using System;
using System.Collections.Generic;
using StealAndRun.Combat;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Vehicles;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StealAndRun.Player
{
    /// <summary>
    /// The networked player character. Turns local-only parts on for the owner and shows
    /// replicated state (name, crouch) for everyone else.
    /// </summary>
    public sealed class PlayerAvatar : NetworkBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] InputReader input;
        [SerializeField] PlayerMotor motor;
        [SerializeField] PlayerCamera playerCamera;
        [SerializeField] NetworkTransform networkTransform;
        [SerializeField] Transform visual;
        [SerializeField] TextMesh nameTag;
        [SerializeField] PlayerVehicleControl vehicleControl;
        [SerializeField] DevHud devHud;
        [SerializeField] CharacterController body;
        [SerializeField] PlayerHealth health;
        [SerializeField] WeaponHandler weapons;
        [SerializeField] CapsuleCollider hitbox;
        [SerializeField] MatchPlayer match;
        [SerializeField] PlayerCarry carry;
        [SerializeField] CopTools copTools;
        [SerializeField] PlayerInteractor interactor;
        [SerializeField] PlayerHeat heat;
        [SerializeField] OutfitView outfitView;

        public readonly NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> Crouching = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        static readonly List<PlayerAvatar> s_all = new List<PlayerAvatar>();
        public static IReadOnlyList<PlayerAvatar> All => s_all;
        public static PlayerAvatar Local { get; private set; }
        public static event Action<PlayerAvatar> Spawned;
        public static event Action<PlayerAvatar> Despawned;

        public PlayerMotor Motor => motor;
        public PlayerCamera View => playerCamera;
        public PlayerHealth Health => health;
        public WeaponHandler Weapons => weapons;
        public InputReader Input => input;
        /// <summary>Team, lobby state and score.</summary>
        public MatchPlayer Match => match;
        /// <summary>Loot bag in hand.</summary>
        public PlayerCarry Carry => carry;
        /// <summary>A cop's tools (GDD §5).</summary>
        public CopTools CopTools => copTools;
        public PlayerInteractor Interactor => interactor;
        /// <summary>This player's heat (only robbers ever have any).</summary>
        public PlayerHeat Heat => heat;
        /// <summary>Height of the body right now, on every machine.</summary>
        public float BodyHeight => Crouching.Value ? balance.onFoot.crouchHeight : balance.onFoot.standHeight;
        /// <summary>Where shots leave from: the eyes on foot, head height in a seat.</summary>
        public Vector3 EyePosition => CurrentVehicle != null
            ? CurrentVehicle.SeatPosition(SeatIndex) + CurrentVehicle.transform.up * 0.9f
            : transform.position + Vector3.up * (BodyHeight * balance.combat.eyeHeightFraction);

        /// <summary>The car this player sits in, or null on foot. Set on every machine by <see cref="Vehicle"/>.</summary>
        public Vehicle CurrentVehicle { get; private set; }
        public int SeatIndex { get; private set; } = -1;

        BodyAnimator _animator;

        public static PlayerAvatar Find(ulong ownerClientId)
        {
            foreach (var avatar in s_all)
                if (avatar.OwnerClientId == ownerClientId) return avatar;
            return null;
        }

        // InputReader, PlayerMotor and PlayerCamera are saved DISABLED in the prefab and are only
        // switched on for the owner, so a remote avatar never touches the local cursor or camera.

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            if (IsOwner) Local = this;
            SetLocalControl(IsOwner);

            if (IsServer) PlayerName.Value = new FixedString32Bytes($"Player {OwnerClientId + 1}");
            PlayerName.OnValueChanged += OnNameChanged;
            RefreshNameTag();
            match.TeamChanged += OnTeamChanged;
            OnTeamChanged(match.Team);

            if (IsOwner && NetworkManager.SceneManager != null)
                NetworkManager.SceneManager.OnLoadComplete += OnSceneLoadComplete;

            Debug.Log($"[Net] Avatar spawned: owner={OwnerClientId} local={IsOwner} total={s_all.Count}");
            Spawned?.Invoke(this);
        }

        protected override void OnNetworkPostSpawn()
        {
            if (IsOwner) PlaceAtSpawnPoint();
        }

        public override void OnNetworkDespawn()
        {
            PlayerName.OnValueChanged -= OnNameChanged;
            match.TeamChanged -= OnTeamChanged;
            if (IsOwner && NetworkManager != null && NetworkManager.SceneManager != null)
                NetworkManager.SceneManager.OnLoadComplete -= OnSceneLoadComplete;
            SetLocalControl(false);
            s_all.Remove(this);
            if (Local == this) Local = null;
            Despawned?.Invoke(this);
        }

        void SetLocalControl(bool on)
        {
            input.enabled = on;
            motor.enabled = on && CurrentVehicle == null;
            playerCamera.enabled = on;
            vehicleControl.enabled = on;
            devHud.enabled = on;
        }

        /// <summary>
        /// Called on every machine when the replicated seat list changes. A seated avatar has no body
        /// collider and simply follows its seat.
        /// </summary>
        public void SetSeated(Vehicle vehicle, int seat)
        {
            if (CurrentVehicle == vehicle && SeatIndex == seat) return;
            var previous = CurrentVehicle;
            int previousSeat = SeatIndex;
            CurrentVehicle = vehicle;
            SeatIndex = vehicle != null ? seat : -1;

            body.enabled = vehicle == null;
            hitbox.enabled = vehicle == null;
            if (!IsOwner) return;

            input.SetVehicleMode(vehicle != null);
            motor.enabled = vehicle == null;
            playerCamera.SetVehicle(vehicle);

            if (vehicle == null && previous != null)
            {
                Vector3 exit = previous.ExitPosition(previousSeat);
                var rotation = Quaternion.Euler(0f, previous.transform.eulerAngles.y, 0f);
                TeleportTo(exit, rotation);
            }
        }

        /// <summary>
        /// Owner only: jump to a new place. Other machines snap too instead of gliding there, so the
        /// body is never swept through cars and walls on the way.
        /// </summary>
        public void TeleportTo(Vector3 position, Quaternion rotation)
        {
            if (!IsOwner) return;
            motor.Teleport(position, rotation);
            networkTransform.Teleport(position, rotation, transform.localScale);
        }

        void OnSceneLoadComplete(ulong clientId, string sceneName, LoadSceneMode mode)
        {
            if (clientId == NetworkManager.LocalClientId) PlaceAtSpawnPoint();
        }

        /// <summary>Owner only: the shared spawn ring, used on joining and after a scene change.</summary>
        public void PlaceAtSpawnPoint()
        {
            var points = SpawnPoints.Instance;
            if (points == null) return;
            points.Get((int)OwnerClientId, out var position, out var rotation);
            PlaceAt(position, rotation);
        }

        /// <summary>Owner only: appear somewhere, looking the way the body faces.</summary>
        public void PlaceAt(Vector3 position, Quaternion rotation)
        {
            if (!IsOwner) return;
            TeleportTo(position, rotation);
            playerCamera.SnapBehind(rotation.eulerAngles.y);
        }

        /// <summary>What this machine draws the body in, read back from its renderers (tests and bots).</summary>
        public Look Look => outfitView.Rendered();
        /// <summary>The body's clothes (tests compare it with a pedestrian's).</summary>
        public OutfitView OutfitView => outfitView;
        /// <summary>Whether this player's nameplate shows on this machine.</summary>
        public bool NameTagShown => nameTag != null && nameTag.gameObject.activeSelf;

        void OnTeamChanged(Team team) => ApplyLook();

        // GDD §5, §9.2: a clean robber wears their outfit on the cops' screens and on their own, exactly like a pedestrian
        // in it; otherwise the body wears the team colour head to foot. Runs every frame: the viewer's team, this
        // player's heat, outfit and the match phase all change it.
        void ApplyLook()
        {
            var viewer = Local != null ? Local.Match.Team : Team.None;
            int level = heat != null ? heat.Level : 0;
            var manager = MatchManager.Instance;
            bool lobby = manager != null && manager.IsSpawned && manager.Phase == MatchPhase.Lobby;
            bool busted = health.IsBusted;
            bool disguised = OutfitMath.Disguised(viewer, IsOwner, match.Team, level, lobby, busted);
            // A disguised robber has no nameplate on a cop's screen, like any pedestrian.
            if (nameTag != null)
            {
                bool show = !IsOwner && !disguised;
                if (nameTag.gameObject.activeSelf != show) nameTag.gameObject.SetActive(show);
            }
            var def = match.Outfits != null ? match.Outfits.Get(match.Outfit) : null;
            var outfit = def != null ? def.Look : Look.Plain(TeamColors.Unassigned);
            outfitView.Show(OutfitMath.SeenBy(viewer, IsOwner, match.Team, level, lobby, busted, outfit));
        }

        void Update()
        {
            if (!IsSpawned) return;
            ApplyLook(); // the viewer's team and this player's heat both change what it looks like

            bool crouched = CurrentVehicle == null && motor.IsCrouching;
            if (IsOwner && Crouching.Value != crouched) Crouching.Value = crouched;

            // The body's pose (BodyAnimator): crouched, or sitting in a car seat.
            if (_animator == null) _animator = visual.GetComponent<BodyAnimator>();
            if (_animator != null)
            {
                _animator.Crouched = Crouching.Value;
                bool seated = CurrentVehicle != null;
                if (seated && !_animator.Seated)
                {
                    // Sit as a person would in this car: higher in tall ones, leaning back in low ones so the head
                    // stays under the roof. The body's origin is at the seat point, on the car's floor.
                    var def = CurrentVehicle.Def;
                    float floor = def.SeatLocalPosition(SeatIndex).y;
                    float hips = Mathf.Clamp(def.size.y * 0.38f, 0.5f, 0.85f);
                    float room = def.size.y - 0.08f - hips;            // hips to the inside of the roof
                    float upright = 0.9f;                               // hips to the top of the head, sitting up
                    _animator.FitSeat(hips - floor, Mathf.Max(10f, Mathf.Acos(Mathf.Clamp01(room / upright)) * Mathf.Rad2Deg));
                }
                _animator.Seated = seated;
            }

            float height = BodyHeight;
            if (!Mathf.Approximately(hitbox.height, height))
            {
                hitbox.height = height;
                hitbox.center = new Vector3(0f, height * 0.5f, 0f);
            }
        }

        void LateUpdate()
        {
            if (CurrentVehicle != null)
                transform.SetPositionAndRotation(CurrentVehicle.SeatPosition(SeatIndex), CurrentVehicle.transform.rotation);

            if (nameTag == null || !nameTag.gameObject.activeSelf) return;
            var cam = Camera.main;
            if (cam != null) nameTag.transform.rotation = cam.transform.rotation;
        }

        void OnNameChanged(FixedString32Bytes previous, FixedString32Bytes current) => RefreshNameTag();

        void RefreshNameTag()
        {
            if (nameTag == null) return;
            if (IsOwner) nameTag.gameObject.SetActive(false); // others: ApplyLook decides each frame
            nameTag.text = PlayerName.Value.ToString();
        }
    }
}
