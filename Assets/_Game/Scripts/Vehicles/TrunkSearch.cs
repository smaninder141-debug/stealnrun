using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>
    /// The cops' side of a car's trunk (GDD §5: search a trunk): hold Interact at the back of a stopped car for
    /// 3 s. Bags inside, and everyone in the car gets heat 3 (<see cref="HeatSystem.ServerTrunkSearched"/>).
    /// A separate interactable from <see cref="Trunk"/> (a press, robbers only), because a cop holds where a
    /// robber taps. One cop at a time per car; only while the match is being played.
    /// </summary>
    public sealed class TrunkSearch : NetworkBehaviour, IInteractable
    {
        public const ulong NoOne = ulong.MaxValue;

        [SerializeField] Balance balance;
        [SerializeField] Vehicle vehicle;
        [SerializeField] Trunk trunk;

        readonly NetworkVariable<ulong> _cop = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<float> _progress = new NetworkVariable<float>(0f);
        readonly NetworkVariable<int> _lastFound = new NetworkVariable<int>(-1);

        public Vehicle Vehicle => vehicle;
        public ulong Cop => _cop.Value;
        public float Progress => _progress.Value;
        /// <summary>Bags the last finished search found; -1 before any search this match.</summary>
        public int LastFound => _lastFound.Value;

        public override void OnNetworkSpawn() => Interactables.Register(this);
        public override void OnNetworkDespawn() => Interactables.Unregister(this);

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Hold;
        public int Priority => InteractPriority.Trunk;

        /// <summary>A cop on foot, able to act, at the back of a car that has stopped, and nobody else searching it.</summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = trunk.DistanceFrom(who.transform.position + Vector3.up * 0.9f);
            if (!IsSpawned || !MatchManager.PlayingNow || vehicle.Locked) return false; // a locked trunk is shut and empty
            if (vehicle.AiPolice) return false; // an AI officer's own car (GDD §9.3)
            if (who.Match.Team != Team.Cops || who.CurrentVehicle != null || !who.Health.CanAct) return false;
            if (_cop.Value != NoOne && _cop.Value != who.OwnerClientId) return false;
            if (vehicle.Motor.GroundSpeedKmh > balance.heat.searchMaxSpeedKmh) return false;
            return distance <= balance.loot.trunkRange + rangeSlack;
        }

        public string Prompt(PlayerAvatar who)
        {
            if (_cop.Value == who.OwnerClientId) return $"Searching the {vehicle.Def.displayName}'s trunk… {Progress * 100f:0}%";
            string last = LastFound < 0 ? "" : LastFound == 0 ? " · searched: empty" : $" · searched: {LastFound} bag{(LastFound == 1 ? "" : "s")}";
            return $"Hold E — search the {vehicle.Def.displayName}'s trunk{last}";
        }

        public void ServerInteract(PlayerAvatar who) { }

        public void ServerHold(PlayerAvatar who, bool holding)
        {
            if (holding)
            {
                if (_cop.Value != NoOne) return;
                _cop.Value = who.OwnerClientId;
                _progress.Value = 0f;
            }
            else if (_cop.Value == who.OwnerClientId) Stop();
        }

        void Stop()
        {
            _cop.Value = NoOne;
            _progress.Value = 0f;
        }

        // ------------------------------------------------------------ server

        void Update()
        {
            if (!IsSpawned || !IsServer || _cop.Value == NoOne) return;
            var cop = PlayerAvatar.Find(_cop.Value);
            if (cop == null || !CanInteract(cop, balance.network.interactRangeSlack, out _)) { Stop(); return; }

            _progress.Value = Mathf.Min(1f, _progress.Value + Time.deltaTime / Mathf.Max(0.01f, balance.heat.searchSeconds));
            if (_progress.Value < 1f) return;
            _lastFound.Value = trunk.Count;
            Stop();
            if (HeatSystem.Instance != null) HeatSystem.Instance.ServerTrunkSearched(vehicle, cop, trunk.Count);
        }
    }
}
