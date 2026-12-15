using System.Collections.Generic;
using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>
    /// A police car's siren and flashing light bar (GDD §5: AI traffic pulls over for it). A cop at the wheel
    /// switches it; the server keeps the state. The rest of the cop's siren tool comes with roadmap M8.4.
    /// </summary>
    public sealed class Siren : NetworkBehaviour
    {
        [SerializeField] Vehicle vehicle;
        [SerializeField] Renderer lightBar;

        readonly NetworkVariable<bool> _on = new NetworkVariable<bool>(false);

        static readonly List<Siren> s_all = new List<Siren>();
        public static IReadOnlyList<Siren> All => s_all;

        MaterialPropertyBlock _block;
        bool _shownOn;

        public bool IsOn => IsSpawned && _on.Value;
        public Vehicle Vehicle => vehicle;

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            ShowLights(false, 0f);
        }

        public override void OnNetworkDespawn() => s_all.Remove(this);

        /// <summary>The driver switches the siren on or off. Only a cop in the driver's seat can (it is a cop tool).</summary>
        [Rpc(SendTo.Server)]
        public void RequestToggleRpc(RpcParams rpc = default)
        {
            ulong sender = rpc.Receive.SenderClientId;
            if (vehicle.SeatOf(sender) != 0) return;
            var driver = PlayerAvatar.Find(sender);
            if (driver == null || driver.Match == null || driver.Match.Team != Team.Cops) return;
            _on.Value = !_on.Value;
        }

        /// <summary>Server: set the siren directly (AI police, tests, match reset).</summary>
        public void ServerSet(bool on)
        {
            if (IsServer) _on.Value = on;
        }

        void Update()
        {
            bool on = IsOn;
            if (on) ShowLights(true, Time.time);
            else if (_shownOn) ShowLights(false, 0f);
        }

        /// <summary>Red and blue in turn four times a second while on; the bar's own colour when off.</summary>
        void ShowLights(bool on, float time)
        {
            _shownOn = on;
            if (lightBar == null) return;
            _block ??= new MaterialPropertyBlock();
            if (!on)
            {
                lightBar.SetPropertyBlock(null);
                return;
            }
            bool red = Mathf.FloorToInt(time * 8f) % 2 == 0;
            _block.SetColor("_BaseColor", red ? new Color(1f, 0.1f, 0.1f) : new Color(0.15f, 0.35f, 1f));
            lightBar.SetPropertyBlock(_block);
        }
    }
}
