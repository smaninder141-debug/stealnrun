using System;
using System.Collections.Generic;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// A physical duffel bag (GDD §4.2). The server owns it: carrier, value, where it lies and when it
    /// goes home. Carried bags follow the carrier's back on every machine; loose bags are real physics
    /// on the server and are only displayed elsewhere.
    /// </summary>
    public sealed class LootBag : NetworkBehaviour, IInteractable
    {
        public const ulong NoOne = ulong.MaxValue;

        [SerializeField] Balance balance;
        [SerializeField] NetworkRigidbody networkBody;
        [SerializeField] NetworkTransform networkTransform;
        [SerializeField] Rigidbody body;
        [SerializeField] Renderer bodyRenderer;

        readonly NetworkVariable<ulong> _carrier = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<int> _value = new NetworkVariable<int>(0);
        readonly NetworkVariable<LootCategory> _category = new NetworkVariable<LootCategory>(LootCategory.Cash);
        /// <summary>NetworkObjectId of the car whose trunk holds the bag, or <see cref="NoOne"/>.</summary>
        readonly NetworkVariable<ulong> _stowedIn = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<double> _stowedAt = new NetworkVariable<double>(0);

        RobberyTarget _source; // server: the target this bag was taken from, or null for a practice bag
        Vector3 _home;
        Quaternion _homeRotation;
        double _lyingSince;
        double _thrownAt = double.NegativeInfinity;
        MaterialPropertyBlock _block;
        Collider[] _colliders;

        /// <summary>A thrown bag still counts as "in the air" for a trunk catch this long.</summary>
        const double ThrowCatchSeconds = 2.5;

        static readonly List<LootBag> s_all = new List<LootBag>();
        public static IReadOnlyList<LootBag> All => s_all;

        /// <summary>Server: (bag, who was carrying it) — a bag was let go, thrown or dropped.</summary>
        public static event Action<LootBag, ulong> Released;
        /// <summary>Server: a loose bag timed out and went back to where it came from.</summary>
        public static event Action<LootBag> ReturnedHome;

        /// <summary>Tests only: shorter than the design value so a return can be seen without waiting.</summary>
        public static float? GroundSecondsOverride { get; set; }

        public ulong Carrier => _carrier.Value;
        public bool IsCarried => _carrier.Value != NoOne;
        public ulong StowedIn => _stowedIn.Value;
        public double StowedAt => _stowedAt.Value;
        public bool IsStowed => _stowedIn.Value != NoOne;
        /// <summary>Lying in the world: neither in someone's hands nor in a trunk.</summary>
        public bool IsLoose => !IsCarried && !IsStowed;
        public int Value => _value.Value;
        public LootCategory Category => _category.Value;
        public Vector3 Home => _home;
        /// <summary>
        /// Server: a practice bag (taken from no target) lying loose where it was put. It never goes home on its own
        /// (GDD §4.2), and AI officers leave it alone, so the Sandbox keeps its practice loot (TECH §8, practice bags).
        /// </summary>
        public bool IsPracticeAtHome => IsLoose && PracticeAtHomeSpot;

        // Server: a practice bag at the spot it was put: the timer that sends loose bags home leaves it there.
        bool PracticeAtHomeSpot => _source == null && (transform.position - _home).sqrMagnitude <= 0.25f;

        /// <summary>The bag this player is carrying, or null.</summary>
        public static LootBag CarriedBy(ulong clientId)
        {
            foreach (var bag in s_all)
                if (bag.Carrier == clientId) return bag;
            return null;
        }

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            Interactables.Register(this);
            _category.OnValueChanged += OnLookChanged;
            _carrier.OnValueChanged += OnCarrierChanged;
            _stowedIn.OnValueChanged += OnStowedChanged;
            RefreshLook();
            RefreshStowed();
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            Interactables.Unregister(this);
            _category.OnValueChanged -= OnLookChanged;
            _carrier.OnValueChanged -= OnCarrierChanged;
            _stowedIn.OnValueChanged -= OnStowedChanged;
        }

        /// <summary>The target this bag was taken from (server only), or null.</summary>
        public RobberyTarget Source => _source;

        /// <summary>
        /// Server: set what the bag holds and where it returns to. A bag from a target "returns to its
        /// source" (GDD §4.2) by disappearing: the money is the target's again.
        /// </summary>
        public void ServerInit(LootCategory category, int value, RobberyTarget source = null)
        {
            if (!IsServer) return;
            _source = source;
            _category.Value = category;
            _value.Value = value;
            _home = transform.position;
            _homeRotation = transform.rotation;
            _lyingSince = NetworkManager.ServerTime.Time;
        }

        void OnLookChanged(LootCategory previous, LootCategory current) => RefreshLook();
        void OnCarrierChanged(ulong previous, ulong current) { }
        void OnStowedChanged(ulong previous, ulong current) => RefreshStowed();

        void RefreshLook()
        {
            _block ??= new MaterialPropertyBlock();
            _block.SetColor("_BaseColor", LootColors.Of(_category.Value));
            bodyRenderer.SetPropertyBlock(_block, 0); // the canvas; the straps stay dark
        }

        /// <summary>
        /// Every machine: a bag in a trunk is out of sight and out of the physics world, so it neither
        /// shows through the body nor shoves its own car.
        /// </summary>
        void RefreshStowed()
        {
            _colliders ??= GetComponentsInChildren<Collider>(true);
            bool stowed = IsStowed;
            bodyRenderer.enabled = !stowed;
            foreach (var c in _colliders) c.enabled = !stowed;
        }

        /// <summary>The car this bag is in, if it is in one and that car is here.</summary>
        public Vehicle StowedVehicle
        {
            get
            {
                if (!IsStowed || NetworkManager == null) return null;
                return NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(_stowedIn.Value, out var no)
                    ? no.GetComponent<Vehicle>()
                    : null;
            }
        }

        // ------------------------------------------------------------ IInteractable (picking up)

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Press;
        public int Priority => InteractPriority.LootBag;

        /// <summary>A robber with empty hands, within reach of a bag on the ground (GDD §4.2).</summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = Vector3.Distance(transform.position, who.transform.position + Vector3.up * 0.6f);
            if (!IsSpawned || !IsLoose || !who.Carry.CanHandle || who.Carry.IsCarrying) return false;
            return distance <= balance.loot.pickupRange + rangeSlack;
        }

        public string Prompt(PlayerAvatar who) => $"E — pick up the {Category} bag (${Value:N0})";

        public void ServerInteract(PlayerAvatar who) => ServerPickUp(who.OwnerClientId);

        public void ServerHold(PlayerAvatar who, bool holding) { }

        // ------------------------------------------------------------ server

        /// <summary>Server: a robber takes the bag, off the ground or out of a trunk.</summary>
        public void ServerPickUp(ulong clientId)
        {
            if (!IsServer || IsCarried) return;
            _stowedIn.Value = NoOne;
            _carrier.Value = clientId;
            Freeze();
        }

        /// <summary>Server: let go of the bag at a place, with a starting velocity (zero = just drop).</summary>
        public void ServerRelease(Vector3 position, Vector3 velocity)
        {
            if (!IsServer) return;
            ulong previous = _carrier.Value;
            _carrier.Value = NoOne;
            _stowedIn.Value = NoOne;
            _lyingSince = NetworkManager.ServerTime.Time;
            _thrownAt = velocity.sqrMagnitude > 1f ? _lyingSince : double.NegativeInfinity;
            MoveTo(position, Quaternion.Euler(0f, UnityEngine.Random.value * 360f, 0f));
            networkBody.SetIsKinematic(false);
            networkBody.SetLinearVelocity(velocity);
            networkBody.SetAngularVelocity(Vector3.zero);
            if (previous != NoOne) Released?.Invoke(this, previous);
        }

        /// <summary>Server: sold at a fence or recovered by a cop. The bag leaves the game.</summary>
        public void ServerRemove()
        {
            if (!IsServer) return;
            _carrier.Value = NoOne;
            _stowedIn.Value = NoOne;
            NetworkObject.Despawn(true);
        }

        /// <summary>Server: back to where it started, with no payout for anyone (GDD §4.2).</summary>
        public void ServerReturnHome()
        {
            if (!IsServer) return;
            _carrier.Value = NoOne;
            _stowedIn.Value = NoOne;
            if (_source != null)
            {
                ReturnedHome?.Invoke(this);
                NetworkObject.Despawn(true);
                return;
            }
            _lyingSince = NetworkManager.ServerTime.Time;
            _thrownAt = double.NegativeInfinity;
            MoveTo(_home, _homeRotation);
            networkBody.SetIsKinematic(false);
            networkBody.SetLinearVelocity(Vector3.zero);
            networkBody.SetAngularVelocity(Vector3.zero);
            ReturnedHome?.Invoke(this);
        }

        /// <summary>Server: stop the bag and take it out of the physics simulation. Speed first: a kinematic body refuses it.</summary>
        void Freeze()
        {
            if (!body.isKinematic)
            {
                networkBody.SetLinearVelocity(Vector3.zero);
                networkBody.SetAngularVelocity(Vector3.zero);
            }
            networkBody.SetIsKinematic(true);
        }

        /// <summary>Server, through <see cref="Trunk.ServerLoad"/> only: into a car's trunk.</summary>
        public void ServerStow(Trunk trunk)
        {
            if (!IsServer) return;
            ulong previous = _carrier.Value;
            _carrier.Value = NoOne;
            _stowedIn.Value = trunk.NetworkObjectId;
            _stowedAt.Value = NetworkManager.ServerTime.Time;
            _thrownAt = double.NegativeInfinity;
            Freeze();
            MoveTo(trunk.LoadPoint, trunk.transform.rotation);
            if (previous != NoOne) Released?.Invoke(this, previous);
        }

        /// <summary>Server: a thrown bag that hits the back of a car with room goes in (GDD §4.2).</summary>
        void OnCollisionEnter(Collision collision)
        {
            if (!IsSpawned || !IsServer || !IsLoose) return;
            if (NetworkManager.ServerTime.Time - _thrownAt > ThrowCatchSeconds) return;
            var trunk = collision.collider.GetComponentInParent<Trunk>();
            if (trunk == null || collision.contactCount == 0) return;
            if (trunk.CatchesThrowAt(collision.GetContact(0).point)) trunk.ServerLoad(this);
        }

        /// <summary>
        /// Server: jump somewhere. The Rigidbody is moved too, or its interpolation would put the bag
        /// straight back; other machines snap instead of gliding.
        /// </summary>
        void MoveTo(Vector3 position, Quaternion rotation)
        {
            body.position = position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            networkTransform.Teleport(position, rotation, transform.localScale);
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || IsCarried) return;
            if (IsStowed)
            {
                // The car left without despawning its trunk properly: never lose the bag.
                if (StowedVehicle == null) ServerReturnHome();
                return;
            }
            bool lost = transform.position.y < -20f;
            bool expired = NetworkManager.ServerTime.Time - _lyingSince >= (GroundSecondsOverride ?? balance.loot.groundSeconds)
                           && !PracticeAtHomeSpot; // a practice bag at home stays
            if (lost || expired) ServerReturnHome();
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            if (IsStowed)
            {
                // Rides inside the car, so it comes out where the car is.
                var car = StowedVehicle;
                if (car != null && car.Trunk != null)
                    transform.SetPositionAndRotation(car.Trunk.LoadPoint, car.transform.rotation);
                return;
            }
            if (!IsCarried) return;
            var carrier = PlayerAvatar.Find(_carrier.Value);
            if (carrier == null) return;
            // On the back, a little below the shoulders, wherever the body faces.
            var t = carrier.transform;
            float height = carrier.BodyHeight * 0.55f;
            transform.SetPositionAndRotation(t.position + Vector3.up * height - t.forward * 0.38f, t.rotation);
        }
    }
}
