using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Heat
{
    /// <summary>
    /// The Safehouse wardrobe (GDD §4.3, §8.3): a robber with heat holds Interact here for 3 s to change clothes,
    /// and all their heat is gone (<see cref="HeatSystem.ServerChangeClothes"/>). Not while Spotted: being seen stops
    /// the change. One robber at a time; only while the match is being played. They come out in another outfit from
    /// the civilians' pool (GDD §9.2), picked beforehand with next / previous (<see cref="IChoice"/>; the pick lives on
    /// <see cref="MatchPlayer"/>), never the one they went in with.
    /// </summary>
    public sealed class Wardrobe : NetworkBehaviour, IInteractable, IChoice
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

        public string Prompt(PlayerAvatar who)
        {
            string outfit = OutfitName(who);
            return _user.Value == who.OwnerClientId
                ? $"Changing into the {outfit}… {Progress * 100f:0}%"
                : $"Hold E — change into the {outfit} (clears heat {HeatSystem.LevelOf(who)}) · scroll for other clothes";
        }

        /// <summary>Owner: the name of the outfit this wardrobe would put on <paramref name="who"/> now.</summary>
        public static string OutfitName(PlayerAvatar who)
        {
            var pool = who.Match.Outfits;
            return pool != null ? pool.NameOf(who.Match.WardrobePick) : "—";
        }

        /// <summary>Owner: next / previous outfit to change into (GDD §4.3).</summary>
        public void Step(PlayerAvatar who, int step)
        {
            if (who != null && who.IsOwner) who.Match.StepWardrobePick(step);
        }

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
            // Heat cleared (HeatSystem's), then the new clothes: the outfit the robber picked, never the old one.
            if (HeatSystem.Instance != null && HeatSystem.Instance.ServerChangeClothes(robber))
            {
                int was = robber.Match.Outfit, now = robber.Match.ServerWardrobePick;
                robber.Match.ServerSetOutfit(now);
                var pool = robber.Match.Outfits;
                if (pool != null) Debug.Log($"[Outfit] {robber.PlayerName.Value} changed from the {pool.NameOf(was)} into the {pool.NameOf(now)}");
            }
        }
    }
}
