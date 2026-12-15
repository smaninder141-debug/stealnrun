using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// The cops' side of a loot bag (GDD §4.2): hold Interact on a bag lying loose for a couple of seconds and
    /// it is removed, and the department earns a share of its value. A separate interactable from
    /// <see cref="LootBag"/> itself (a press, robbers only), because a cop holds where a robber taps.
    /// One cop at a time per bag; only while the match is being played.
    /// </summary>
    public sealed class BagRecovery : NetworkBehaviour, IInteractable
    {
        public const ulong NoOne = ulong.MaxValue;

        [SerializeField] Balance balance;
        [SerializeField] LootBag bag;

        readonly NetworkVariable<ulong> _cop = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<float> _progress = new NetworkVariable<float>(0f);

        public LootBag Bag => bag;
        public ulong Cop => _cop.Value;
        public float Progress => _progress.Value;

        public override void OnNetworkSpawn() => Interactables.Register(this);
        public override void OnNetworkDespawn() => Interactables.Unregister(this);

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Hold;
        public int Priority => InteractPriority.LootBag;

        /// <summary>A cop on foot, able to act, within reach of a bag on the ground, and nobody else recovering it.</summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = Vector3.Distance(who.transform.position + Vector3.up * 0.6f, bag.transform.position);
            if (!MatchManager.PlayingNow || !bag.IsLoose) return false;
            if (who.Match.Team != Team.Cops || who.CurrentVehicle != null || !who.Health.CanAct) return false;
            if (_cop.Value != NoOne && _cop.Value != who.OwnerClientId) return false;
            return distance <= balance.loot.pickupRange + rangeSlack;
        }

        public string Prompt(PlayerAvatar who)
        {
            int pay = MoneyMath.RecoverPay(bag.Value, balance.economy.recoverShare);
            return _cop.Value == who.OwnerClientId
                ? $"Recovering the {bag.Category} bag… {Progress * 100f:0}%"
                : $"Hold E — recover the {bag.Category} bag (${pay:N0} to the department)";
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

            _progress.Value = Mathf.Min(1f, _progress.Value + Time.deltaTime / Mathf.Max(0.01f, balance.economy.recoverSeconds));
            if (_progress.Value < 1f) return;
            if (MatchManager.Instance != null) MatchManager.Instance.ServerRecovered(cop.Match, bag.Value);
            Debug.Log($"[Loot] {cop.PlayerName.Value} recovered the {bag.Category} ${bag.Value:N0} bag");
            Stop();
            bag.ServerRemove();
        }
    }
}
