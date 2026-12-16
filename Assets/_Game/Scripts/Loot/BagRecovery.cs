using StealAndRun.AI;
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
    /// One cop at a time per bag; only while the match is being played. An AI officer recovers a bag the same way, for
    /// no pay (GDD §9.3: <see cref="ServerRecoverByOfficer"/>).
    /// </summary>
    public sealed class BagRecovery : NetworkBehaviour, IInteractable
    {
        public const ulong NoOne = ulong.MaxValue;
        /// <summary>Stands in the cop's place while an AI officer recovers the bag (GDD §9.3); not a client id.</summary>
        public const ulong OfficerRecovers = ulong.MaxValue - 1;

        [SerializeField] Balance balance;
        [SerializeField] LootBag bag;

        readonly NetworkVariable<ulong> _cop = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<float> _progress = new NetworkVariable<float>(0f);

        // Server: the AI officer recovering the bag while the cop is OfficerRecovers, else null.
        PoliceUnit _officer;

        public LootBag Bag => bag;
        /// <summary>The client id of the cop recovering the bag, <see cref="OfficerRecovers"/> for an AI officer, or <see cref="NoOne"/>.</summary>
        public ulong Cop => _cop.Value;
        public float Progress => _progress.Value;
        /// <summary>Someone, a cop or an AI officer, is recovering this bag.</summary>
        public bool Held => _cop.Value != NoOne;
        /// <summary>Server: the AI officer recovering this bag, or null.</summary>
        public PoliceUnit Officer => _officer;

        public override void OnNetworkSpawn() => Interactables.Register(this);
        public override void OnNetworkDespawn() => Interactables.Unregister(this);

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Hold;
        public int Priority => InteractPriority.LootBag;

        /// <summary>A cop on foot, able to act, within reach of a bag on the ground, and nobody else recovering it.</summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = Reach(who.transform);
            if (!MatchManager.PlayingNow || !bag.IsLoose) return false;
            if (who.Match.Team != Team.Cops || who.CurrentVehicle != null || !who.Health.CanAct) return false;
            if (_cop.Value != NoOne && _cop.Value != who.OwnerClientId) return false;
            return distance <= balance.loot.pickupRange + rangeSlack;
        }

        /// <summary>How far someone standing at <paramref name="root"/> reaches to the bag: from about their waist.</summary>
        float Reach(Transform root) => Vector3.Distance(root.position + Vector3.up * 0.6f, bag.transform.position);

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
            _officer = null;
        }

        // ------------------------------------------------------------ AI officers (GDD §9.3)

        /// <summary>
        /// Server: whether AI <paramref name="officer"/> may recover this bag now: the match being played, the bag lying
        /// loose (and not a practice bag at home), the officer up and not knocked over, nobody else recovering it, and
        /// the officer within reach plus <paramref name="rangeSlack"/> (measured as for a cop).
        /// </summary>
        public bool CanRecover(PoliceUnit officer, float rangeSlack)
        {
            if (!MatchManager.PlayingNow || !bag.IsLoose || bag.IsPracticeAtHome) return false;
            if (officer == null || !officer.CanAct) return false;
            if (_cop.Value != NoOne && _officer != officer) return false;
            return Reach(officer.transform) <= balance.loot.pickupRange + rangeSlack;
        }

        /// <summary>
        /// Server: AI <paramref name="officer"/> starts (<paramref name="holding"/>) or stops recovering this bag. Safe to
        /// call every think: holding on while it already recovers the bag changes nothing, and stopping lets go only of
        /// this officer's own recovery. Starting is refused while anyone else recovers it, or when
        /// <see cref="CanRecover"/> says no. Returns whether this officer is recovering the bag now. Recovery time
        /// later the bag is gone and nobody is paid (<see cref="MatchManager.ServerRecoveredByOfficer"/>).
        /// </summary>
        public bool ServerRecoverByOfficer(PoliceUnit officer, bool holding)
        {
            if (!IsSpawned || !IsServer || officer == null) return false;
            bool mine = _cop.Value == OfficerRecovers && _officer == officer;
            if (!holding)
            {
                if (mine) Stop();
                return false;
            }
            if (mine) return true;
            if (_cop.Value != NoOne || !CanRecover(officer, 0f)) return false;
            _officer = officer;
            _cop.Value = OfficerRecovers;
            _progress.Value = 0f;
            return true;
        }

        /// <summary>Server: an AI officer's recovery runs on while it can carry on; then the bag is gone, for no pay.</summary>
        void ServerOfficerTick()
        {
            var officer = _officer;
            if (officer == null || !CanRecover(officer, balance.network.interactRangeSlack)) { Stop(); return; }

            _progress.Value = Mathf.Min(1f, _progress.Value + Time.deltaTime / Mathf.Max(0.01f, balance.economy.recoverSeconds));
            if (_progress.Value < 1f) return;
            var match = MatchManager.Instance;
            if (match != null) match.ServerRecoveredByOfficer(officer, bag.Value);
            Debug.Log($"[Loot] {officer.OfficerName} recovered the {bag.Category} ${bag.Value:N0} bag");
            Stop();
            bag.ServerRemove();
        }

        // ------------------------------------------------------------ server

        void Update()
        {
            if (!IsSpawned || !IsServer || _cop.Value == NoOne) return;
            // An AI officer first: no player has that id, so the player check below would let go at once.
            if (_cop.Value == OfficerRecovers)
            {
                ServerOfficerTick();
                return;
            }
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
