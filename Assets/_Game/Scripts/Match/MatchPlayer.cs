using System;
using System.Collections.Generic;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>
    /// One player's place in the match: team, lobby choices and score. Lives on the player object.
    /// The server writes everything; the owner only asks.
    /// </summary>
    public sealed class MatchPlayer : NetworkBehaviour
    {
        [SerializeField] PlayerAvatar avatar;

        readonly NetworkVariable<Team> _team = new NetworkVariable<Team>(Team.None);
        readonly NetworkVariable<Team> _wish = new NetworkVariable<Team>(Team.None);
        readonly NetworkVariable<bool> _ready = new NetworkVariable<bool>(false);
        readonly NetworkVariable<int> _arrests = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _timesBusted = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _downs = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _wallet = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _fenced = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _recovered = new NetworkVariable<int>(0);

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

        public override void OnNetworkSpawn()
        {
            int at = s_all.Count;
            while (at > 0 && s_all[at - 1].OwnerClientId > OwnerClientId) at--;
            s_all.Insert(at, this);
            _team.OnValueChanged += OnTeamChanged;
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

        // ------------------------------------------------------------ server

        public void ServerSetTeam(Team team) { if (IsServer && _team.Value != team) _team.Value = team; }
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
