using System;
using System.Collections.Generic;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>
    /// One player's place in the match: team, lobby choices, outfit and score. Lives on the player object.
    /// The server writes everything; the owner only asks.
    /// </summary>
    public sealed class MatchPlayer : NetworkBehaviour
    {
        [SerializeField] PlayerAvatar avatar;
        [Tooltip("The civilians' outfit pool (GDD §9.2), the same asset the pedestrians wear from.")]
        [SerializeField] OutfitCatalog outfits;

        readonly NetworkVariable<Team> _team = new NetworkVariable<Team>(Team.None);
        readonly NetworkVariable<Team> _wish = new NetworkVariable<Team>(Team.None);
        readonly NetworkVariable<bool> _ready = new NetworkVariable<bool>(false);
        readonly NetworkVariable<int> _arrests = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _timesBusted = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _downs = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _wallet = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _fenced = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _recovered = new NetworkVariable<int>(0);
        // The outfit worn as a robber (GDD §9.2), an index into the pool. Cops wear police blue whatever it is.
        readonly NetworkVariable<byte> _outfit = new NetworkVariable<byte>(0);

        // The outfit picked at the wardrobe (GDD §4.3): the owner's, for the prompt, and the copy it sent the server,
        // each with the outfit worn and the match it was picked in, so it lapses on both machines alike once either
        // changes. Both go through OutfitMath.ChangeInto, so the prompt names exactly what the server puts on.
        WardrobeChoice _pick = WardrobeChoice.None, _serverPick = WardrobeChoice.None;

        static readonly List<MatchPlayer> s_all = new List<MatchPlayer>();
        /// <summary>Everyone in the session, in the order they joined.</summary>
        public static IReadOnlyList<MatchPlayer> All => s_all;
        /// <summary>Raised on every machine when anyone joins, leaves or changes team.</summary>
        public static event Action RosterChanged;

        public PlayerAvatar Avatar => avatar;
        public Team Team => _team.Value;
        /// <summary>The team the player asked for in the lobby; None = no preference.</summary>
        public Team Wish => _wish.Value;
        public bool Ready => _ready.Value;
        public int Arrests => _arrests.Value;
        public int TimesBusted => _timesBusted.Value;
        /// <summary>Players this one has put on the ground.</summary>
        public int Downs => _downs.Value;
        /// <summary>Robber's personal money (GDD §3.4). Changed only by <see cref="MatchManager"/>.</summary>
        public int Wallet => _wallet.Value;
        /// <summary>Total this player has fenced in the match.</summary>
        public int Fenced => _fenced.Value;
        /// <summary>Bags this cop has recovered in the match.</summary>
        public int Recovered => _recovered.Value;
        public event Action<Team> TeamChanged;

        /// <summary>The civilians' outfit pool (GDD §9.2).</summary>
        public OutfitCatalog Outfits => outfits;
        /// <summary>The outfit this player wears as a robber: an index into <see cref="Outfits"/>.</summary>
        public int Outfit => _outfit.Value;
        /// <summary>Owner: what the Safehouse wardrobe would put on now (GDD §4.3), never the outfit worn.</summary>
        public int WardrobePick => OutfitMath.ChangeInto(Outfit, _pick.For(Outfit, MatchNumber), outfits != null ? outfits.Count : 0);
        /// <summary>Server: what the wardrobe puts on when this player's change finishes, as their owner last picked.</summary>
        public int ServerWardrobePick => OutfitMath.ChangeInto(Outfit, _serverPick.For(Outfit, MatchNumber), outfits != null ? outfits.Count : 0);

        static int MatchNumber => MatchManager.Instance != null ? MatchManager.Instance.MatchNumber : 0;

        public override void OnNetworkSpawn()
        {
            int at = s_all.Count;
            while (at > 0 && s_all[at - 1].OwnerClientId > OwnerClientId) at--;
            s_all.Insert(at, this);
            _team.OnValueChanged += OnTeamChanged;
            // Something from the pool from the start; each match deals robbers theirs (MatchManager, Prep).
            if (IsServer) ServerSetOutfit(OutfitMath.LeastWorn(CountOutfits(this), -1, UnityEngine.Random.value));
            RosterChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            _team.OnValueChanged -= OnTeamChanged;
            s_all.Remove(this);
            RosterChanged?.Invoke();
        }

        void OnTeamChanged(Team previous, Team current)
        {
            TeamChanged?.Invoke(current);
            RosterChanged?.Invoke();
        }

        /// <summary>This player's position among their team-mates, for picking a spawn point.</summary>
        public int IndexInTeam()
        {
            int index = 0;
            foreach (var other in s_all)
            {
                if (other == this) break;
                if (other.Team == Team) index++;
            }
            return index;
        }

        // ------------------------------------------------------------ requests

        /// <summary>Owner, lobby only: ask for a team (None = balance me).</summary>
        [Rpc(SendTo.Server)]
        public void RequestTeamRpc(Team wish, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            var match = MatchManager.Instance;
            if (match == null || match.Phase != MatchPhase.Lobby) return;
            if (wish != Team.None && wish != Team.Robbers && wish != Team.Cops) return;
            _wish.Value = wish;
            _ready.Value = false; // the line-up changed: confirm again
            match.ServerRosterChanged();
        }

        /// <summary>Owner, lobby only.</summary>
        [Rpc(SendTo.Server)]
        public void RequestReadyRpc(bool ready, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            var match = MatchManager.Instance;
            if (match == null || match.Phase != MatchPhase.Lobby) return;
            _ready.Value = ready;
        }

        /// <summary>
        /// Owner: pick the next (+1) or previous (-1) outfit to change into at the wardrobe (GDD §4.3; next / previous
        /// while the change is offered, <see cref="Heat.Wardrobe"/>). Skips the outfit worn. The server is told at once,
        /// so the hold that follows uses it.
        /// </summary>
        public void StepWardrobePick(int step)
        {
            if (!IsOwner || outfits == null || outfits.Count == 0) return;
            int pick = OutfitMath.Step(WardrobePick, Outfit, step, outfits.Count);
            _pick = new WardrobeChoice(pick, Outfit, MatchNumber);
            RequestWardrobePickRpc((byte)Mathf.Clamp(pick, 0, byte.MaxValue), (byte)Mathf.Clamp(Outfit, 0, byte.MaxValue), MatchNumber);
        }

        /// <summary>
        /// Owner: the outfit to change into at the wardrobe, picked while wearing <paramref name="worn"/> in match
        /// <paramref name="match"/> (it lapses once either is no longer so). Anything that is not another outfit in the
        /// pool falls back to the next one.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestWardrobePickRpc(byte outfit, byte worn, int match, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            _serverPick = new WardrobeChoice(outfit, worn, match);
        }

        // ------------------------------------------------------------ server

        public void ServerSetTeam(Team team) { if (IsServer && _team.Value != team) _team.Value = team; }

        /// <summary>Server: put this player in outfit <paramref name="index"/> of the pool (match start, the wardrobe, a bust). Out-of-range indices are ignored.</summary>
        public void ServerSetOutfit(int index)
        {
            if (!IsServer || outfits == null || index < 0 || index >= outfits.Count || index > byte.MaxValue) return;
            if (_outfit.Value != index) _outfit.Value = (byte)index;
        }

        /// <summary>How many players wear each outfit of the pool, leaving out <paramref name="leaveOut"/> (and players of other teams if <paramref name="team"/> is given).</summary>
        public static int[] CountOutfits(MatchPlayer leaveOut, Team team = Team.None)
        {
            var catalog = leaveOut != null ? leaveOut.outfits : null;
            foreach (var p in s_all) if (catalog == null) catalog = p.outfits;
            var counts = new int[catalog != null ? catalog.Count : 0];
            foreach (var p in s_all)
            {
                if (p == leaveOut || (team != Team.None && p.Team != team)) continue;
                if (p.Outfit >= 0 && p.Outfit < counts.Length) counts[p.Outfit]++;
            }
            return counts;
        }
        public void ServerSetReady(bool ready) { if (IsServer) _ready.Value = ready; }
        public void ServerAddArrest() { if (IsServer) _arrests.Value++; }
        public void ServerAddBusted() { if (IsServer) _timesBusted.Value++; }
        public void ServerAddDown() { if (IsServer) _downs.Value++; }
        /// <summary>Server, <see cref="MatchManager"/> only.</summary>
        public void ServerSetWallet(int amount) { if (IsServer) _wallet.Value = amount; }
        /// <summary>Server, <see cref="MatchManager"/> only.</summary>
        public void ServerAddFenced(int amount) { if (IsServer) _fenced.Value += amount; }
        public void ServerAddRecovered() { if (IsServer) _recovered.Value++; }

        public void ServerResetScore()
        {
            if (!IsServer) return;
            _arrests.Value = 0;
            _timesBusted.Value = 0;
            _downs.Value = 0;
            _wallet.Value = 0;
            _fenced.Value = 0;
            _recovered.Value = 0;
        }
    }
}
