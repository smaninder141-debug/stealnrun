using System;
using System.Collections;
using System.Collections.Generic;
using StealAndRun.AI;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>
    /// A networked car: who sits where, and who simulates it.
    /// The server owns the seat list. The driver's client owns the physics (TECH §2); an empty car is
    /// owned by the server.
    /// </summary>
    [RequireComponent(typeof(VehicleMotor))]
    public sealed class Vehicle : NetworkBehaviour, IInteractable
    {
        public const ulong EmptySeat = ulong.MaxValue;

        [SerializeField] VehicleDef def;
        [SerializeField] Balance balance;
        [SerializeField] VehicleMotor motor;
        [SerializeField] VehicleHealth health;

        NetworkList<ulong> _seats;
        float _flipHeld;
        Collider _body;
        TrafficCar _traffic;
        CarTheft _theft;
        PoliceCruiser _police;

        // Hot (GDD §4.3): written by HeatSystem only.
        readonly NetworkVariable<bool> _hot = new NetworkVariable<bool>(false);
        readonly NetworkVariable<bool> _hotInSight = new NetworkVariable<bool>(false);
        readonly NetworkVariable<Vector3> _hotLastSeen = new NetworkVariable<Vector3>(Vector3.zero);
        Vector3 _serverSeenAt;

        static readonly List<Vehicle> s_all = new List<Vehicle>();
        public static IReadOnlyList<Vehicle> All => s_all;

        public VehicleDef Def => def;
        public VehicleMotor Motor => motor;
        public VehicleHealth Health => health;
        Trunk _trunk;
        public Trunk Trunk => _trunk != null ? _trunk : _trunk = GetComponent<Trunk>();
        public int SeatCount => _seats.Count;
        public ulong Occupant(int seat) => _seats[seat];
        public bool HasDriver => _seats.Count > 0 && _seats[0] != EmptySeat;
        public event Action SeatsChanged;
        /// <summary>Server: (car, who) someone just got in.</summary>
        public static event Action<Vehicle, PlayerAvatar> Entered;

        /// <summary>The middle of the car's body.</summary>
        public Vector3 Centre => Body.bounds.center;
        Collider Body => _body != null ? _body : _body = GetComponent<Collider>();
        /// <summary>How far <paramref name="point"/> is from the car's body (0 inside it).</summary>
        public float DistanceFrom(Vector3 point) => Vector3.Distance(Body.ClosestPoint(point), point);
        /// <summary>A parked car nobody has hotwired yet (GDD §7): nobody gets in or opens its trunk.</summary>
        public bool Locked => _theft != null && _theft.Locked;
        /// <summary>An AI officer's own cruiser (GDD §9.3), on every machine: nobody else gets in or uses its trunk.</summary>
        public bool AiPolice => _police != null && _police.IsAI;
        /// <summary>The owner's machine: how many rams from a car it does not simulate have pushed this one (tests and bots).</summary>
        public int ShovesReceived { get; private set; }
        /// <summary>How hard those pushes were in all (N s), for the dev checks.</summary>
        public float ShoveImpulseReceived { get; private set; }
        /// <summary>PITs this car took where it is simulated (GDD §9.3).</summary>
        public int PitsReceived { get; private set; }
        /// <summary>A robber was Spotted in this car (GDD §4.3). Stays hot until a respray or the next match.</summary>
        public bool Hot => IsSpawned && _hot.Value;
        /// <summary>A hot car a cop can see right now.</summary>
        public bool HotInSight => Hot && _hotInSight.Value;
        /// <summary>Where the cops last saw this hot car (where it is now, while they see it).</summary>
        public Vector3 HotLastSeen => HotInSight ? transform.position : _hotLastSeen.Value;

        /// <summary>Server, HeatSystem only: hot or not, and whether a cop sees it (where they last did when not).</summary>
        internal void ServerWriteHot(bool hot, bool inSight)
        {
            if (!IsServer) return;
            if (inSight) _serverSeenAt = transform.position;
            else if (hot && !_hot.Value) _hotLastSeen.Value = transform.position; // made hot where nobody sees the car itself
            else if (hot && _hotInSight.Value) _hotLastSeen.Value = _serverSeenAt; // lost sight of it just now
            if (_hot.Value != hot) _hot.Value = hot;
            if (_hotInSight.Value != inSight) _hotInSight.Value = inSight;
        }

        void Awake()
        {
            _seats = new NetworkList<ulong>(null, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        }

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            Interactables.Register(this);
            _traffic = GetComponent<TrafficCar>();
            _theft = GetComponent<CarTheft>();
            _police = GetComponent<PoliceCruiser>();
            if (IsServer)
            {
                for (int i = 0; i < def.seats; i++) _seats.Add(EmptySeat);
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
            }
            _seats.OnListChanged += OnSeatListChanged;
            PlayerAvatar.Spawned += OnAvatarSpawned;
            motor.Simulate = IsOwner;
            // Pedestrians step round a car and, once it has stood still a moment (parked, or traffic queued over a
            // crossing), path round it: the obstacle carves only while stationary. Only the server runs pedestrians.
            var obstacle = GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (obstacle != null) obstacle.enabled = IsServer;
            ApplySeats();
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            Interactables.Unregister(this);
            _seats.OnListChanged -= OnSeatListChanged;
            PlayerAvatar.Spawned -= OnAvatarSpawned;
            if (IsServer && NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            foreach (var avatar in PlayerAvatar.All)
                if (avatar.CurrentVehicle == this) avatar.SetSeated(null, -1);
        }

        protected override void OnOwnershipChanged(ulong previous, ulong current)
        {
            motor.Simulate = IsOwner;
            if (!IsOwner) motor.ClearInput();
        }

        // ------------------------------------------------------------ seats

        public int SeatOf(ulong clientId)
        {
            for (int i = 0; i < _seats.Count; i++)
                if (_seats[i] == clientId) return i;
            return -1;
        }

        public Vector3 SeatPosition(int seat) => transform.TransformPoint(def.SeatLocalPosition(seat));

        /// <summary>A free spot beside the car for someone leaving <paramref name="seat"/>.</summary>
        public Vector3 ExitPosition(int seat)
        {
            var f = balance.onFoot;
            float side = def.SeatSide(seat);
            Vector3 local = def.SeatLocalPosition(seat);
            foreach (float s in new[] { side, -side })
            {
                Vector3 candidate = transform.TransformPoint(new Vector3(s * (def.size.x * 0.5f + 0.8f), 0f, local.z));
                candidate.y = transform.position.y + 0.15f;
                Vector3 bottom = candidate + Vector3.up * (f.radius + 0.1f);
                Vector3 top = candidate + Vector3.up * (f.standHeight - f.radius);
                if (!Physics.CheckCapsule(bottom, top, f.radius, Layers.SolidMask, QueryTriggerInteraction.Ignore))
                    return candidate;
            }
            return transform.position + Vector3.up * (def.size.y + 0.3f); // boxed in: climb out on the roof
        }

        // ------------------------------------------------------------ IInteractable (getting in)

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Press;
        public int Priority => InteractPriority.CarDoor;

        int FirstFreeSeat()
        {
            var seats = new List<ulong>(_seats.Count);
            foreach (ulong s in _seats) seats.Add(s);
            return VehicleMath.FirstFreeSeat(seats, EmptySeat);
        }

        /// <summary>
        /// A free seat, a car that is not wrecked, locked or driven by an AI (those are stolen through
        /// <see cref="CarTheft"/>), and - with a bag in hand - room in the trunk, because the bag goes in on the
        /// way (GDD §4.2).
        /// </summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = float.MaxValue;
            if (!IsSpawned || who.CurrentVehicle != null || !who.Health.CanAct) return false;
            if (health != null && health.IsDead) return false;
            if (_traffic != null && _traffic.Driving) return false; // an AI is at the wheel: carjack it
            if (AiPolice) return false;                             // an AI officer's own car (GDD §9.3)
            if (Locked) return false;                               // parked: hotwire it
            if (who.Carry.IsCarrying && (Trunk == null || !Trunk.CanLoad)) return false;
            if (FirstFreeSeat() < 0) return false;
            distance = DistanceFrom(who.transform.position + Vector3.up * 0.9f);
            return distance <= balance.vehicles.enterRange + rangeSlack;
        }

        public string Prompt(PlayerAvatar who) =>
            $"E — get in {def.displayName}" + (who.Carry.IsCarrying ? " (the bag goes in the trunk)" : "");

        public void ServerInteract(PlayerAvatar who)
        {
            int seat = FirstFreeSeat();
            if (seat < 0) return;
            var bag = who.Carry.Bag;
            if (bag != null && (Trunk == null || !Trunk.ServerLoad(bag))) return;

            ulong clientId = who.OwnerClientId;
            _seats[seat] = clientId;
            if (seat == 0 && OwnerClientId != clientId) NetworkObject.ChangeOwnership(clientId);
            Entered?.Invoke(this, who);
        }

        public void ServerHold(PlayerAvatar who, bool holding) { }
        /// <summary>The leaving driver reports the car's motion so it keeps rolling under server control.</summary>
        [Rpc(SendTo.Server)]
        public void RequestExitRpc(Vector3 linearVelocity, Vector3 angularVelocity, RpcParams rpc = default)
        {
            int seat = SeatOf(rpc.Receive.SenderClientId);
            if (seat < 0) return;
            float maxSpeed = def.TopSpeed * 1.2f;
            Vacate(seat, Vector3.ClampMagnitude(linearVelocity, maxSpeed), Vector3.ClampMagnitude(angularVelocity, 10f));
        }

        /// <summary>Server: empties every seat (wrecked car, match reset).</summary>
        public void EjectAll()
        {
            if (!IsServer) return;
            Vector3 v = motor.Body.linearVelocity, w = motor.Body.angularVelocity;
            for (int i = _seats.Count - 1; i >= 0; i--)
                if (_seats[i] != EmptySeat) Vacate(i, v, w);
        }

        void Vacate(int seat, Vector3 linearVelocity, Vector3 angularVelocity)
        {
            _seats[seat] = EmptySeat;
            if (seat != 0) return;
            bool handOver = OwnerClientId != NetworkManager.ServerClientId;
            if (handOver) NetworkObject.RemoveOwnership();
            StartCoroutine(KeepRolling(linearVelocity, angularVelocity, handOver));
        }

        IEnumerator KeepRolling(Vector3 linearVelocity, Vector3 angularVelocity, bool wasRemote)
        {
            motor.ClearInput();
            if (!wasRemote) yield break; // server was already simulating: momentum is intact
            yield return new WaitForFixedUpdate();
            if (!motor.Body.isKinematic)
            {
                motor.Body.linearVelocity = linearVelocity;
                motor.Body.angularVelocity = angularVelocity;
            }
        }

        void OnClientDisconnected(ulong clientId)
        {
            int seat = SeatOf(clientId);
            if (seat >= 0) Vacate(seat, Vector3.zero, Vector3.zero);
        }

        void OnSeatListChanged(NetworkListEvent<ulong> change) => ApplySeats();
        void OnAvatarSpawned(PlayerAvatar avatar) => ApplySeats();

        /// <summary>Runs on every machine: makes each avatar match the replicated seat list.</summary>
        void ApplySeats()
        {
            foreach (var avatar in PlayerAvatar.All)
            {
                int seat = SeatOf(avatar.OwnerClientId);
                if (seat >= 0) avatar.SetSeated(this, seat);
                else if (avatar.CurrentVehicle == this) avatar.SetSeated(null, -1);
            }
            SeatsChanged?.Invoke();
        }

        // ------------------------------------------------------------ rams (GDD §7, §9.3)

        /// <summary>
        /// Server: a push from a car that hit this one where this one is not simulated (an AI cruiser's ram: on the server
        /// a player's car is a copy that follows its driver's machine, so the hit moves nothing there). Whoever simulates
        /// the car takes it: the server itself, or the driver's machine.
        /// </summary>
        public void ServerShove(Vector3 impulse, Vector3 point)
        {
            if (!IsServer || !IsSpawned) return;
            // Never more than turning the car's speed round at its top speed: a bad contact must not launch it.
            impulse = Vector3.ClampMagnitude(impulse, def.mass * def.TopSpeed);
            if (IsOwner) Shove(impulse, point);
            else ShoveRpc(impulse, transform.InverseTransformPoint(point));
        }

        [Rpc(SendTo.Owner)]
        void ShoveRpc(Vector3 impulse, Vector3 localPoint) => Shove(impulse, transform.TransformPoint(localPoint));

        /// <summary>
        /// Server: a cruiser PITs this car (GDD §9.3): wherever the car is simulated, a push at <paramref name="point"/>
        /// toward <paramref name="away"/> that sets it turning at <paramref name="spinDegrees"/> deg/s. The server decides
        /// it; the driver's machine sizes the push from the car as it is there, so the turn is the same on every machine.
        /// </summary>
        public void ServerPit(Vector3 point, Vector3 away, float spinDegrees)
        {
            if (!IsServer || !IsSpawned) return;
            if (IsOwner) Pit(point, away, spinDegrees);
            else PitRpc(transform.InverseTransformPoint(point), transform.InverseTransformDirection(away), spinDegrees);
        }

        [Rpc(SendTo.Owner)]
        void PitRpc(Vector3 localPoint, Vector3 localAway, float spinDegrees) =>
            Pit(transform.TransformPoint(localPoint), transform.TransformDirection(localAway), spinDegrees);

        void Pit(Vector3 point, Vector3 away, float spinDegrees)
        {
            var body = motor.Body;
            if (!motor.Simulate || body.isKinematic) return;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-4f) return;
            away.Normalize();
            Vector3 arm = point - body.worldCenterOfMass;
            arm.y = 0f;
            float lever = Mathf.Abs(Vector3.Cross(arm, away).y);
            // The car's inertia about the vertical, from its inertia tensor's principal axes.
            Vector3 up = Quaternion.Inverse(body.rotation * body.inertiaTensorRotation) * Vector3.up;
            Vector3 tensor = body.inertiaTensor;
            float yawInertia = tensor.x * up.x * up.x + tensor.y * up.y * up.y + tensor.z * up.z * up.z;
            float impulse = Mathf.Min(PoliceMath.PitImpulse(spinDegrees * Mathf.Deg2Rad, yawInertia, lever), def.mass * def.TopSpeed);
            if (impulse <= 0f) return;
            body.AddForceAtPosition(away * impulse, point, ForceMode.Impulse);
            PitsReceived++;
        }

        void Shove(Vector3 impulse, Vector3 point)
        {
            if (!motor.Simulate || motor.Body.isKinematic) return;
            motor.Body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
            ShovesReceived++;
            ShoveImpulseReceived += impulse.magnitude;
        }

        // ------------------------------------------------------------ local driver

        /// <summary>Called every frame by the local player while they are in the driver's seat.</summary>
        public void Drive(float throttle, float steer, bool handbrake, bool flipHeld)
        {
            if (!IsOwner) return; // ownership has not arrived yet
            motor.Throttle = throttle;
            motor.Steer = steer;
            motor.Handbrake = handbrake;

            bool stuck = transform.up.y < 0.5f && motor.Body.linearVelocity.magnitude < 3f;
            _flipHeld = flipHeld && stuck ? _flipHeld + Time.deltaTime : 0f;
            if (_flipHeld >= balance.vehicles.flipHoldSeconds)
            {
                _flipHeld = 0f;
                motor.FlipUpright();
            }
        }
    }
}
