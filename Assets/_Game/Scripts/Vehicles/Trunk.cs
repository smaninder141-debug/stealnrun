using System.Collections.Generic;
using StealAndRun.Loot;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>
    /// The bags a car holds (GDD §4.2, §7). Capacity comes from <see cref="VehicleDef.trunkBags"/>.
    /// The bags themselves remember which car they are in (<see cref="LootBag.StowedIn"/>), so the
    /// trunk's contents replicate with them; this component only answers questions about them and is
    /// the one place the server loads and unloads.
    /// </summary>
    public sealed class Trunk : NetworkBehaviour, IInteractable
    {
        [SerializeField] VehicleDef def;
        [SerializeField] Vehicle vehicle;
        [SerializeField] Balance balance;

        readonly List<LootBag> _scratch = new List<LootBag>();
        ulong _id = LootBag.NoOne; // kept through despawn, when the bags still need to be found

        public Vehicle Vehicle => vehicle;
        public int Capacity => def.trunkBags;
        public int Count => Bags(_scratch).Count;
        public bool HasRoom => Count < Capacity;
        public bool IsEmpty => Count == 0;
        bool Wrecked => vehicle.Health != null && vehicle.Health.IsDead;

        /// <summary>Where bags go in and come out: the middle of the car's back, at waist height.</summary>
        public Vector3 LoadPoint => transform.TransformPoint(new Vector3(0f, def.size.y * 0.45f, -def.size.z * 0.5f));

        /// <summary>The bags in this car, oldest first.</summary>
        public List<LootBag> Bags(List<LootBag> into)
        {
            into.Clear();
            if (_id == LootBag.NoOne) return into;
            foreach (var bag in LootBag.All)
                if (bag.StowedIn == _id) into.Add(bag);
            into.Sort((a, b) => a.StowedAt.CompareTo(b.StowedAt));
            return into;
        }

        /// <summary>Can a bag go in now? A wreck takes nothing more.</summary>
        public bool CanLoad => HasRoom && !Wrecked;

        public float DistanceFrom(Vector3 position) => Vector3.Distance(LoadPoint, position);

        /// <summary>
        /// A thrown bag touched the car here: does it land in the trunk? Only the back of the car (Balance.loot.trunkCatchFraction of its length)
        /// counts (GDD §4.2: "throw it into a trunk").
        /// </summary>
        public bool CatchesThrowAt(Vector3 worldPoint)
        {
            if (!CanLoad || vehicle.Locked) return false; // a locked car's trunk is shut (GDD §7)
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            return local.z < def.size.z * (balance.loot.trunkCatchFraction - 0.5f);
        }

        /// <summary>"Trunk 2/3: Cash $1,200, Jewelry $3,500" (GDD §11: the vehicle HUD shows trunk contents).</summary>
        public string ContentsLine()
        {
            var bags = Bags(_scratch);
            string line = $"Trunk {bags.Count}/{Capacity}";
            for (int i = 0; i < bags.Count; i++)
                line += (i == 0 ? ": " : ", ") + $"{bags[i].Category} ${bags[i].Value:N0}";
            return line;
        }

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Press;
        public int Priority => InteractPriority.Trunk;

        /// <summary>
        /// A robber at the back of the car: hands full and room inside → load; hands empty and bags
        /// inside → unload (GDD §4.2).
        /// </summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = DistanceFrom(who.transform.position + Vector3.up * 0.9f);
            if (!IsSpawned || !who.Carry.CanHandle || vehicle.Locked || vehicle.AiPolice) return false;
            bool usable = who.Carry.IsCarrying ? CanLoad : !IsEmpty;
            return usable && distance <= balance.loot.trunkRange + rangeSlack;
        }

        public string Prompt(PlayerAvatar who) =>
            $"E — {(who.Carry.IsCarrying ? "put the bag in the trunk" : "take a bag out of the trunk")} · {ContentsLine()}";

        public void ServerInteract(PlayerAvatar who)
        {
            var bag = who.Carry.Bag;
            if (bag != null) ServerLoad(bag);
            else ServerUnload(who.OwnerClientId);
        }

        public void ServerHold(PlayerAvatar who, bool holding) { }
        // ------------------------------------------------------------ server

        /// <summary>Server: put a bag in, from someone's hands or from the air. Not while the car is locked (GDD §7).</summary>
        public bool ServerLoad(LootBag bag)
        {
            if (!IsServer || bag == null || bag.IsStowed || !CanLoad || vehicle.Locked) return false;
            bag.ServerStow(this);
            return true;
        }

        /// <summary>Server: the newest bag comes out into this player's hands.</summary>
        public LootBag ServerUnload(ulong clientId)
        {
            if (!IsServer) return null;
            var bags = Bags(_scratch);
            if (bags.Count == 0) return null;
            var bag = bags[bags.Count - 1];
            bag.ServerPickUp(clientId);
            return bag;
        }

        public override void OnNetworkSpawn()
        {
            _id = NetworkObjectId;
            Interactables.Register(this);
        }

        public override void OnNetworkDespawn()
        {
            Interactables.Unregister(this);
            // A car that leaves the world (match reset) gives its bags back to where they came from.
            if (!IsServer || NetworkManager == null || NetworkManager.ShutdownInProgress) return;
            foreach (var bag in new List<LootBag>(Bags(_scratch)))
                if (bag.IsSpawned) bag.ServerReturnHome();
            _id = LootBag.NoOne;
        }
    }
}
