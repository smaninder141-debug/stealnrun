using System;
using System.Collections.Generic;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// A fixed fence (GDD §4.4): hold Interact at the counter to sell, one bag every few seconds — the bag
    /// in your hands first, then the bags in the trunk of a car parked in the fence's bay. Pays more for
    /// its favourite categories, less the more it has just bought (demand). The pay goes through
    /// <see cref="MatchManager.ServerFenced"/>, which owns wallets and the Crew Take.
    ///
    /// One seller at a time per counter. No deals while the seller is Spotted or at heat 2+; at heat 1 it
    /// pays 80 % (<see cref="MoneyMath"/>).
    /// </summary>
    public sealed class Fence : NetworkBehaviour, IInteractable
    {
        public const ulong NoOne = ulong.MaxValue;

        [SerializeField] Balance balance;
        [SerializeField] string displayName = "Fence";
        [Tooltip("Categories this fence pays the bonus on.")]
        [SerializeField] LootCategory[] favourites = Array.Empty<LootCategory>();
        [Tooltip("Where a seller stands: the customer side of the counter.")]
        [SerializeField] Transform counter;
        [Tooltip("Centre of the parking bay; cars whose centre is inside it can be sold from.")]
        [SerializeField] Transform bay;
        [SerializeField] Vector3 baySize = new Vector3(4f, 4f, 7f);

        /// <summary>Demand as it was at <see cref="_demandSince"/>; it recovers from there (MoneyMath.DemandAfter).</summary>
        readonly NetworkVariable<float> _demand = new NetworkVariable<float>(1f);
        readonly NetworkVariable<double> _demandSince = new NetworkVariable<double>(0);
        readonly NetworkVariable<ulong> _seller = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<float> _progress = new NetworkVariable<float>(0f);

        static readonly List<Fence> s_all = new List<Fence>();
        public static IReadOnlyList<Fence> All => s_all;

        /// <summary>Server: (fence, seller, bag category, value, payout) after every sale.</summary>
        public static event Action<Fence, PlayerAvatar, LootCategory, int, int> Sold;

        readonly List<LootBag> _scratch = new List<LootBag>();

        public string DisplayName => displayName;
        public Vector3 CounterPosition => counter.position;
        public Vector3 BayPosition => bay.position;
        public Quaternion BayRotation => bay.rotation;
        public ulong Seller => _seller.Value;
        public float SellProgress => _progress.Value;

        /// <summary>Current demand, 0.6–1: every machine works it out from the last sale.</summary>
        public float Demand
        {
            get
            {
                if (!IsSpawned) return 1f;
                var e = balance.economy;
                return MoneyMath.DemandAfter(_demand.Value, NetworkManager.ServerTime.Time - _demandSince.Value,
                    e.demandRecovery, e.demandRecoverySeconds);
            }
        }

        public bool IsFavourite(LootCategory category) => Array.IndexOf(favourites, category) >= 0;

        /// <summary>What this fence would pay <paramref name="who"/> for that bag right now.</summary>
        public int PriceFor(LootBag bag, PlayerAvatar who)
        {
            var e = balance.economy;
            int heat = HeatSystem.LevelOf(who);
            return MoneyMath.Payout(bag.Value, IsFavourite(bag.Category), e.favouriteBonus, Demand, heat, e.heatOnePay);
        }

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            Interactables.Register(this);
            if (IsServer) _demandSince.Value = NetworkManager.ServerTime.Time;
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            Interactables.Unregister(this);
        }

        // ------------------------------------------------------------ what can be sold

        public bool InBay(Vector3 position)
        {
            var local = bay.InverseTransformPoint(position);
            return Mathf.Abs(local.x) <= baySize.x * 0.5f && Mathf.Abs(local.z) <= baySize.z * 0.5f
                && Mathf.Abs(local.y) <= baySize.y * 0.5f;
        }

        /// <summary>The cars in the bay that have bags in their trunk.</summary>
        public Vehicle CarInBay()
        {
            foreach (var car in Vehicle.All)
                if (car != null && car.IsSpawned && car.Trunk != null && !car.Trunk.IsEmpty && InBay(car.transform.position))
                    return car;
            return null;
        }

        /// <summary>The next bag <paramref name="who"/> would sell: the one in their hands, else the newest in a car in the bay.</summary>
        public LootBag NextBag(PlayerAvatar who)
        {
            var carried = who.Carry.Bag;
            if (carried != null) return carried;
            var car = CarInBay();
            if (car == null) return null;
            var bags = car.Trunk.Bags(_scratch);
            return bags.Count > 0 ? bags[bags.Count - 1] : null;
        }

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Hold;
        public int Priority => InteractPriority.Fence;

        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = Vector3.Distance(who.transform.position, counter.position);
            if (!MatchManager.FencesOpenNow) return false;
            if (who.CurrentVehicle != null || !who.Health.CanAct || who.Match.Team == Team.Cops) return false;
            if (distance > balance.economy.counterRange + rangeSlack) return false;
            if (_seller.Value != NoOne && _seller.Value != who.OwnerClientId) return false; // someone else is at the counter
            if (!WillDealWith(who)) return false;
            return NextBag(who) != null;
        }

        /// <summary>Not while a cop can see you, and not at heat 2+ (GDD §4.4).</summary>
        public bool WillDealWith(PlayerAvatar who) =>
            !HeatSystem.IsSpotted(who) && MoneyMath.FenceWillDeal(HeatSystem.LevelOf(who), balance.economy.refuseAtHeat);

        public string Prompt(PlayerAvatar who)
        {
            var bag = NextBag(who);
            if (bag == null) return "";
            string what = bag.IsCarried ? $"the {bag.Category} bag" : $"a {bag.Category} bag from the trunk";
            string price = $"${PriceFor(bag, who):N0}" + (IsFavourite(bag.Category) ? $" (+{balance.economy.favouriteBonus * 100f:0}% here)" : "");
            if (_seller.Value == who.OwnerClientId)
                return $"Selling {what} to the {displayName}… {SellProgress * 100f:0}% · {price}";
            string demand = Demand < 0.995f ? $" · demand {Demand * 100f:0}%" : "";
            return $"Hold E — sell {what} to the {displayName} for {price}{demand}";
        }

        public void ServerInteract(PlayerAvatar who) { }

        public void ServerHold(PlayerAvatar who, bool holding)
        {
            if (holding)
            {
                if (_seller.Value != NoOne) return;
                _seller.Value = who.OwnerClientId;
                _progress.Value = 0f;
            }
            else if (_seller.Value == who.OwnerClientId) StopSelling();
        }

        void StopSelling()
        {
            _seller.Value = NoOne;
            _progress.Value = 0f;
        }

        // ------------------------------------------------------------ server

        void Update()
        {
            if (!IsSpawned || !IsServer || _seller.Value == NoOne) return;
            var who = PlayerAvatar.Find(_seller.Value);
            if (who == null || !CanInteract(who, balance.network.interactRangeSlack, out _)) { StopSelling(); return; }

            _progress.Value = Mathf.Min(1f, _progress.Value + Time.deltaTime / Mathf.Max(0.01f, balance.economy.sellSeconds));
            if (_progress.Value < 1f) return;
            _progress.Value = 0f; // keep holding to sell the next one (3 s per bag)
            ServerSell(who, NextBag(who));
        }

        void ServerSell(PlayerAvatar who, LootBag bag)
        {
            if (bag == null) return;
            var e = balance.economy;
            int payout = PriceFor(bag, who);
            var category = bag.Category;
            int value = bag.Value;
            if (MatchManager.Instance != null) MatchManager.Instance.ServerFenced(who.Match, payout);

            _demand.Value = MoneyMath.DemandAfterSale(Demand, e.demandDropPerSale, e.demandFloor);
            _demandSince.Value = NetworkManager.ServerTime.Time;
            bag.ServerRemove();
            Debug.Log($"[Fence] {displayName}: {who.PlayerName.Value} sold {category} ${value:N0} for ${payout:N0}; demand now {_demand.Value:P0}");
            Sold?.Invoke(this, who, category, value, payout);
        }

        /// <summary>Server: full demand again (a new match).</summary>
        public void ServerResetDemand()
        {
            if (!IsServer) return;
            _demand.Value = 1f;
            _demandSince.Value = NetworkManager.ServerTime.Time;
            StopSelling();
        }

        public static void ServerResetAll()
        {
            foreach (var fence in s_all) fence.ServerResetDemand();
        }
    }
}
