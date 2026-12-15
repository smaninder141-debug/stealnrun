using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// Carrying a loot bag on foot (GDD §4.2): pick up, drop, throw. The owner asks, the server decides
    /// and moves the bag. Being carried slows the player, forbids sprinting and big guns.
    /// </summary>
    public sealed class PlayerCarry : NetworkBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] PlayerAvatar avatar;
        [SerializeField] PlayerMotor motor;
        [SerializeField] InputReader input;

        /// <summary>Owner: the loose bag in reach that Interact would pick up.</summary>
        public LootBag Candidate { get; private set; }
        /// <summary>
        /// Owner: the trunk Interact would use right now — load the bag in hand, or (hands empty) take
        /// the newest bag out. Null when not standing at the back of a car that can do that.
        /// </summary>
        public Trunk TrunkCandidate { get; private set; }
        public LootBag Bag => IsSpawned ? LootBag.CarriedBy(OwnerClientId) : null;
        public bool IsCarrying => Bag != null;

        public override void OnNetworkSpawn()
        {
            if (IsServer) PlayerHealth.WentDown += OnWentDown;
        }

        public override void OnNetworkDespawn()
        {
            PlayerHealth.WentDown -= OnWentDown;
            if (IsServer) ServerDrop(Vector3.zero);
            if (IsOwner) { motor.SpeedMultiplier = 1f; motor.SprintAllowed = true; }
        }

        void OnWentDown(PlayerHealth victim, ulong attackerClientId)
        {
            if (victim.Avatar == avatar) ServerDrop(Vector3.zero);
        }

        // ------------------------------------------------------------ owner

        void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            var bag = Bag;

            motor.SpeedMultiplier = bag != null ? balance.onFoot.carrySpeedMultiplier : 1f;
            motor.SprintAllowed = bag == null;

            bool free = CanHandle();
            Candidate = bag == null && free ? FindCandidate() : null;
            TrunkCandidate = free && Candidate == null ? FindTrunk(bag != null) : null;
            if (!input.enabled) return;

            if (input.InteractPressed)
            {
                if (Candidate != null) RequestPickUpRpc(Candidate.NetworkObject);
                else if (TrunkCandidate != null) RequestTrunkRpc(TrunkCandidate.NetworkObject);
            }
            if (bag != null && input.DropPressed) RequestLetGoRpc(input.AimHeld, ForwardForThrow());
        }

        /// <summary>Owner: load the bag in hand into this car's trunk, or take one out (bots call this directly).</summary>
        public void UseTrunk(Trunk trunk) { if (IsOwner && trunk != null) RequestTrunkRpc(trunk.NetworkObject); }

        Trunk FindTrunk(bool loading) =>
            Trunk.Nearest(transform.position + Vector3.up * 0.9f, balance.loot.trunkRange, t => TrunkUsable(t, loading));

        static bool TrunkUsable(Trunk trunk, bool loading) => loading ? trunk.CanLoad : !trunk.IsEmpty;

        /// <summary>Owner: ask to pick a bag up (bots call this directly).</summary>
        public void PickUp(LootBag bag) { if (IsOwner && bag != null) RequestPickUpRpc(bag.NetworkObject); }
        /// <summary>Owner: drop (throw = false) or throw the bag.</summary>
        public void LetGo(bool thrown) { if (IsOwner) RequestLetGoRpc(thrown, ForwardForThrow()); }
        /// <summary>Owner: throw the bag along a direction instead of the camera's (bots and tests).</summary>
        public void Throw(Vector3 direction) { if (IsOwner) RequestLetGoRpc(true, direction); }

        Vector3 ForwardForThrow()
        {
            var cam = avatar.View.Camera;
            Vector3 f = cam != null ? cam.transform.forward : transform.forward;
            return f;
        }

        bool CanHandle() =>
            avatar.Health.CanAct && avatar.CurrentVehicle == null && MatchManager.CombatAllowedNow && avatar.Match.Team != Team.Cops;

        LootBag FindCandidate()
        {
            LootBag best = null;
            float bestDistance = balance.loot.pickupRange;
            foreach (var bag in LootBag.All)
            {
                if (!bag.IsLoose) continue;
                float d = Vector3.Distance(bag.transform.position, transform.position + Vector3.up * 0.6f);
                if (d < bestDistance) { bestDistance = d; best = bag; }
            }
            return best;
        }

        // ------------------------------------------------------------ server

        [Rpc(SendTo.Server)]
        void RequestPickUpRpc(NetworkObjectReference reference, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            if (!reference.TryGet(out NetworkObject networkObject)) return;
            var bag = networkObject.GetComponent<LootBag>();
            if (bag == null || !bag.IsLoose || IsCarrying || !CanHandle()) return;
            float range = balance.loot.pickupRange + 1.5f; // the server sees the player a moment late
            if (Vector3.Distance(bag.transform.position, transform.position + Vector3.up * 0.6f) > range) return;
            bag.ServerPickUp(OwnerClientId);
        }

        /// <summary>Hands full: the bag goes in. Hands empty: the newest bag comes out (GDD §4.2).</summary>
        [Rpc(SendTo.Server)]
        void RequestTrunkRpc(NetworkObjectReference reference, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            if (!reference.TryGet(out NetworkObject networkObject)) return;
            var trunk = networkObject.GetComponent<Trunk>();
            if (trunk == null || !CanHandle()) return;
            float range = balance.loot.trunkRange + 1.5f; // the server sees the player a moment late
            if (trunk.DistanceFrom(transform.position + Vector3.up * 0.9f) > range) return;

            var bag = Bag;
            if (bag != null) trunk.ServerLoad(bag);
            else trunk.ServerUnload(OwnerClientId);
        }

        [Rpc(SendTo.Server)]
        void RequestLetGoRpc(bool thrown, Vector3 direction, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            if (!IsCarrying || avatar.CurrentVehicle != null) return;
            if (!thrown || direction.sqrMagnitude < 0.01f) { ServerDrop(Vector3.zero); return; }

            Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (flat.sqrMagnitude < 0.01f) flat = transform.forward;
            flat.Normalize();
            // Always a lob: the camera's pitch only nudges it.
            float lift = Mathf.Clamp(direction.normalized.y, -0.3f, 0.6f);
            ServerDrop(flat * balance.loot.throwSpeed + Vector3.up * (balance.loot.throwLift + lift * balance.loot.throwSpeed * 0.5f));
        }

        /// <summary>Server: the carried bag leaves the player, dropped or thrown.</summary>
        public void ServerDrop(Vector3 velocity)
        {
            var bag = Bag;
            if (bag == null || !IsServer) return;
            Vector3 origin = transform.position + Vector3.up * (avatar.BodyHeight * 0.6f);
            Vector3 forward = velocity.sqrMagnitude > 0.01f ? Vector3.ProjectOnPlane(velocity, Vector3.up).normalized : transform.forward;
            Vector3 at = origin + forward * 0.7f;
            // Never inside a wall: if something is in the way, put it at the player's feet.
            if (Physics.Linecast(origin, at, Layers.SolidMask, QueryTriggerInteraction.Ignore)) at = origin;
            bag.ServerRelease(at, velocity);
        }
    }
}
