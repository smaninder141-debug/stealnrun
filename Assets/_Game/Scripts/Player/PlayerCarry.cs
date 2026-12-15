using StealAndRun.Loot;
using StealAndRun.Match;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// Carrying a loot bag on foot (GDD §4.2). Being carried slows the player and forbids sprinting and
    /// big guns. Taking a bag (off the ground or out of a trunk) and loading a trunk go through the
    /// interaction path (<see cref="LootBag"/>, <see cref="StealAndRun.Vehicles.Trunk"/>); dropping and
    /// throwing have their own key and stay here.
    /// </summary>
    public sealed class PlayerCarry : NetworkBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] PlayerAvatar avatar;
        [SerializeField] PlayerMotor motor;
        [SerializeField] InputReader input;

        public LootBag Bag => IsSpawned ? LootBag.CarriedBy(OwnerClientId) : null;
        public bool IsCarrying => Bag != null;

        /// <summary>Same answer on every machine: may this player take, carry or stow bags right now?</summary>
        public bool CanHandle =>
            avatar.Health.CanAct && avatar.CurrentVehicle == null && MatchManager.CombatAllowedNow && avatar.Match.Team != Team.Cops;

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

            if (input.enabled && bag != null && input.DropPressed) RequestLetGoRpc(input.AimHeld, ForwardForThrow());
        }

        /// <summary>Owner: drop (throw = false) or throw the bag.</summary>
        public void LetGo(bool thrown) { if (IsOwner) RequestLetGoRpc(thrown, ForwardForThrow()); }
        /// <summary>Owner: throw the bag along a direction instead of the camera's (bots and tests).</summary>
        public void Throw(Vector3 direction) { if (IsOwner) RequestLetGoRpc(true, direction); }

        Vector3 ForwardForThrow()
        {
            var cam = avatar.View.Camera;
            return cam != null ? cam.transform.forward : transform.forward;
        }

        // ------------------------------------------------------------ server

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
