using System.Collections.Generic;
using StealAndRun.Loot;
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
    public sealed class Trunk : NetworkBehaviour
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
            if (!CanLoad) return false;
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            return local.z < def.size.z * (balance.loot.trunkCatchFraction - 0.5f);
        }

        /// <summary>The nearest trunk within <paramref name="range"/> of a position, or null.</summary>
        public static Trunk Nearest(Vector3 position, float range, System.Func<Trunk, bool> accept)
        {
            Trunk best = null;
            float bestDistance = range;
            foreach (var v in Vehicle.All)
            {
                var trunk = v.Trunk;
                if (trunk == null || !accept(trunk)) continue;
                float d = trunk.DistanceFrom(position);
                if (d < bestDistance) { bestDistance = d; best = trunk; }
            }
            return best;
        }

        // ------------------------------------------------------------ server

        /// <summary>Server: put a bag in, from someone's hands or from the air.</summary>
        public bool ServerLoad(LootBag bag)
        {
            if (!IsServer || bag == null || bag.IsStowed || !CanLoad) return false;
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

        public override void OnNetworkSpawn() => _id = NetworkObjectId;

        public override void OnNetworkDespawn()
        {
            // A car that leaves the world (match reset) gives its bags back to where they came from.
            if (!IsServer || NetworkManager == null || NetworkManager.ShutdownInProgress) return;
            foreach (var bag in new List<LootBag>(Bags(_scratch)))
                if (bag.IsSpawned) bag.ServerReturnHome();
            _id = LootBag.NoOne;
        }
    }
}
