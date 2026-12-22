using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Online sessions (GDD §2, TECH §1): the host makes a private session over Relay and gets a short join code;
    /// friends type the code to join. The session starts Netcode itself (host or client on the NetworkManager), so
    /// everything else — approval, the match object, scenes — is the same as with a direct-IP session.
    /// Lives on the NetworkManager object next to <see cref="ConnectionManager"/>.
    /// </summary>
    [RequireComponent(typeof(ConnectionManager))]
    public sealed class SessionService : MonoBehaviour
    {
        [SerializeField] Balance balance;

        ConnectionManager _connection;
        ISession _session;

        public static SessionService Instance { get; private set; }
        /// <summary>The join code of the current online session; empty when there is none.</summary>
        public string Code => _session != null ? _session.Code : "";
        public bool Busy { get; private set; }

        void Awake()
        {
            if (Instance != null && Instance != this) return;
            Instance = this;
            _connection = GetComponent<ConnectionManager>();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Unity Services up and this player signed in (anonymously: no account needed).</summary>
        static async Task SignIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        /// <summary>Makes an online session and hosts it. True once the session exists (Netcode starts hosting a moment later).</summary>
        public async Task<bool> HostOnline()
        {
            if (Busy || _connection.IsOnline) return false;
            Busy = true;
            _connection.SetStatus("Making an online session...");
            try
            {
                await SignIn();
                var options = new SessionOptions { MaxPlayers = balance.network.maxPlayers, IsPrivate = true }.WithRelayNetwork();
                _session = await MultiplayerService.Instance.CreateSessionAsync(options);
                _connection.SetStatus($"Hosting online · code {_session.Code}");
                Debug.Log($"[Net] Online session, join code {_session.Code}");
                return true; // the session starts Netcode itself, a moment later
            }
            catch (Exception e)
            {
                _session = null;
                _connection.SetStatus("Could not host online: " + Short(e));
                Debug.LogWarning("[Net] Host online failed: " + e.Message);
                return false;
            }
            finally { Busy = false; }
        }

        /// <summary>Joins the session with this code.</summary>
        public async Task<bool> JoinOnline(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (Busy || _connection.IsOnline || code.Length == 0) return false;
            Busy = true;
            _connection.SetStatus($"Joining {code}...");
            try
            {
                await SignIn();
                _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                _connection.SetStatus($"Joined {code}");
                return true;
            }
            catch (Exception e)
            {
                _session = null;
                _connection.SetStatus("Could not join: " + Short(e));
                Debug.LogWarning("[Net] Join online failed: " + e.Message);
                return false;
            }
            finally { Busy = false; }
        }

        /// <summary>Leaves the online session (the host's leaving ends it), then stops Netcode.</summary>
        public async void Leave()
        {
            var session = _session;
            _session = null;
            if (session != null)
            {
                try { await session.LeaveAsync(); }
                catch (Exception e) { Debug.LogWarning("[Net] Leaving the session: " + e.Message); }
            }
            _connection.Leave();
        }

        /// <summary>Netcode has already stopped (a disconnect): leave the online session too, quietly.</summary>
        public async void Forget()
        {
            var session = _session;
            _session = null;
            if (session == null) return;
            try { await session.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning("[Net] Leaving the session: " + e.Message); }
        }

        static string Short(Exception e)
        {
            string message = e.Message ?? e.GetType().Name;
            int line = message.IndexOf('\n');
            if (line > 0) message = message.Substring(0, line);
            return message.Length > 90 ? message.Substring(0, 90) + "..." : message;
        }
    }
}
