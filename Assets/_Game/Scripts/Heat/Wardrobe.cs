using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Heat
{
    /// <summary>
    /// The Safehouse wardrobe (GDD §4.3, §8.3): a robber with heat holds Interact here for 3 s to change clothes,
    /// and all their heat is gone (<see cref="HeatSystem.ServerChangeClothes"/>). Not while Spotted: being seen stops
    /// the change. One robber at a time; only while the match is being played. Which outfits there are comes with
    /// the civilians' outfit pool (M7.5).
    /// </summary>
    public sealed class Wardrobe : NetworkBehaviour, IInteractable
    {
        public const ulong NoOne = ulong.MaxValue;

        [SerializeField] Balance balance;
        [Tooltip("Where a robber stands to use it, at floor height.")]
        [SerializeField] Transform front;

        readonly NetworkVariable<ulong> _user = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<float> _progress = new NetworkVariable<float>(0f);

        public ulong User => _user.Value;
        public float Progress => _progress.Value;
        public Vector3 Front => front.position;

        public override void OnNetworkSpawn() => Interactables.Register(this);
        public override void OnNetworkDespawn() => Interactables.Unregister(this);

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Hold;
        public int Priority => InteractPriority.Wardrobe;

        /// <summary>A robber on foot with heat, unseen, at the front, and nobody else changing.</summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = Vector3.Distance(who.transform.position, front.position);
            if (!IsSpawned || !MatchManager.PlayingNow) return false;
            if (who.Match.Team != Team.Robbers || who.CurrentVehicle != null || !who.Health.CanAct) return false;
            if (HeatSystem.LevelOf(who) <= 0 || HeatSystem.IsSpotted(who)) return false;
            if (_user.Value != NoOne && _user.Value != who.OwnerClientId) return false;
            return distance <= balance.heat.wardrobeRange + rangeSlack;
        }

        public string Prompt(PlayerAvatar who) =>
            _user.Value == who.OwnerClientId
                ? $"Changing clothes… {Progress * 100f:0}%"
                : $"Hold E — change clothes (clears heat {HeatSystem.LevelOf(who)})";

        public void ServerInteract(PlayerAvatar who) { }

        public void ServerHold(PlayerAvatar who, bool holding)
        {
            if (holding)
            {
                if (_user.Value != NoOne) return;
                _user.Value = who.OwnerClientId;
                _progress.Value = 0f;
            }
            else if (_user.Value == who.OwnerClientId) Stop();
        }

        void Stop()
        {
            _user.Value = NoOne;
            _progress.Value = 0f;
        }

        // ------------------------------------------------------------ server

        void Update()
        {
            if (!IsSpawned || !IsServer || _user.Value == NoOne) return;
            var robber = PlayerAvatar.Find(_user.Value);
            if (robber == null || !CanInteract(robber, balance.network.interactRangeSlack, out _)) { Stop(); return; }

            _progress.Value = Mathf.Min(1f, _progress.Value + Time.deltaTime / Mathf.Max(0.01f, balance.heat.changeClothesSeconds));
            if (_progress.Value < 1f) return;
            Stop();
            if (HeatSystem.Instance != null) HeatSystem.Instance.ServerChangeClothes(robber);
        }
    }
}
