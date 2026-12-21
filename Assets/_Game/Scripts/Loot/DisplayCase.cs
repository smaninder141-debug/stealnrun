using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// One display case in the jewelry store (GDD §4.1): a robber holds Interact at it for a couple of seconds and it
    /// is smashed. One robber per case at a time; several robbers can work different cases together.
    /// </summary>
    public sealed class DisplayCase : NetworkBehaviour, IInteractable
    {
        const ulong NoOne = ulong.MaxValue;

        [SerializeField] Balance balance;
        [SerializeField] JewelryStore store;
        [Tooltip("Where a robber stands to smash it, at floor height.")]
        [SerializeField] Transform front;
        [Tooltip("Shown while the case is whole: the glass and what is in it.")]
        [SerializeField] GameObject whole;

        readonly NetworkVariable<bool> _smashed = new NetworkVariable<bool>(false);
        readonly NetworkVariable<ulong> _user = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<float> _progress = new NetworkVariable<float>(0f);

        public bool Smashed => _smashed.Value;
        public float Progress => _progress.Value;
        public Vector3 Front => front.position;

        public override void OnNetworkSpawn()
        {
            Interactables.Register(this);
            _smashed.OnValueChanged += OnSmashedChanged;
            whole.SetActive(!_smashed.Value);
        }

        public override void OnNetworkDespawn()
        {
            Interactables.Unregister(this);
            _smashed.OnValueChanged -= OnSmashedChanged;
        }

        void OnSmashedChanged(bool was, bool now) => whole.SetActive(!now);

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Hold;
        public int Priority => InteractPriority.Smash;

        /// <summary>A robber on foot at a whole case, while the match is played, and nobody else already on it.</summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = Vector3.Distance(who.transform.position, front.position);
            if (!IsSpawned || _smashed.Value || !MatchManager.PlayingNow) return false;
            if (who.Match.Team != Team.Robbers || who.CurrentVehicle != null || !who.Health.CanAct) return false;
            if (_user.Value != NoOne && _user.Value != who.OwnerClientId) return false;
            return distance <= balance.economy.smashRange + rangeSlack;
        }

        public string Prompt(PlayerAvatar who) => _user.Value == who.OwnerClientId
            ? $"Smashing the case… {Progress * 100f:0}%"
            : $"Hold E — smash the case ({store.SmashedCount} of {store.CaseCount} done)";

        public void ServerInteract(PlayerAvatar who) { }

        public void ServerHold(PlayerAvatar who, bool holding)
        {
            if (holding)
            {
                if (_user.Value != NoOne || _smashed.Value) return;
                _user.Value = who.OwnerClientId;
                _progress.Value = 0f;
                store.ServerCaseStarted(who);
            }
            else if (_user.Value == who.OwnerClientId) Stop();
        }

        void Stop()
        {
            _user.Value = NoOne;
            _progress.Value = 0f;
        }

        /// <summary>Server: whole again (the store re-armed).</summary>
        internal void ServerReset()
        {
            if (!IsServer) return;
            Stop();
            _smashed.Value = false;
        }

        // ------------------------------------------------------------ server

        void Update()
        {
            if (!IsSpawned || !IsServer || _user.Value == NoOne) return;
            var robber = PlayerAvatar.Find(_user.Value);
            if (robber == null || !CanInteract(robber, balance.network.interactRangeSlack, out _)) { Stop(); return; }

            _progress.Value = Mathf.Min(1f, _progress.Value + Time.deltaTime / Mathf.Max(0.01f, store.SecondsPerCase));
            if (_progress.Value < 1f) return;
            Stop();
            _smashed.Value = true;
            store.ServerCaseSmashed(robber);
        }
    }
}
