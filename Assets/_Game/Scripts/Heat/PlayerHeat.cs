using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Heat
{
    /// <summary>
    /// One robber's heat as every machine sees it (GDD §4.3): the level, whether a cop can see them right now
    /// (Spotted) and, when nobody can (Hunted), where they were last known to be and how big the search circle is.
    /// Only <see cref="HeatSystem"/> writes it.
    /// </summary>
    public sealed class PlayerHeat : NetworkBehaviour
    {
        [SerializeField] Balance balance;

        readonly NetworkVariable<int> _level = new NetworkVariable<int>(0);
        readonly NetworkVariable<bool> _spotted = new NetworkVariable<bool>(false);
        readonly NetworkVariable<Vector3> _lastKnown = new NetworkVariable<Vector3>(Vector3.zero);
        // Hunted: the server time the trail went cold and the seconds it then took to cool to 0. Cooling runs
        // at one second a second while Hunted, so every machine can work out the circle without more traffic.
        readonly NetworkVariable<double> _coolingSince = new NetworkVariable<double>(0);
        readonly NetworkVariable<float> _coolingSeconds = new NetworkVariable<float>(0f);

        /// <summary>Server, for <see cref="HeatSystem"/>: how much of the current step down is done.</summary>
        internal float StepProgress;
        /// <summary>Server, for <see cref="HeatSystem"/>: the next line-of-sight check.</summary>
        internal float NextSpotCheck;
        /// <summary>Server, for <see cref="HeatSystem"/>: since when a cop has seen this clean robber's evidence (-1: not now).</summary>
        internal float EvidenceSince = -1f;

        /// <summary>0 (clean) to 5.</summary>
        public int Level => _level.Value;
        /// <summary>A cop can see this robber right now. Only a robber with heat can be Spotted.</summary>
        public bool Spotted => _spotted.Value;
        /// <summary>Has heat, and no cop sees them.</summary>
        public bool Hunted => Level > 0 && !Spotted;
        /// <summary>Where the cops last saw them (or where the crime was reported).</summary>
        public Vector3 LastKnown => _lastKnown.Value;

        /// <summary>Seconds of hiding left until heat 0 (only while Hunted).</summary>
        public float SecondsToCool => !Hunted || !IsSpawned ? 0f
            : Mathf.Max(0f, _coolingSeconds.Value - (float)(NetworkManager.ServerTime.Time - _coolingSince.Value));

        /// <summary>Seconds of hiding left until heat drops one level (only while Hunted): the step timer.</summary>
        public float SecondsToNextStep => !Hunted ? 0f
            : Mathf.Max(0f, SecondsToCool - HeatMath.SecondsToCool(Level - 1, 0f, balance.heat.stepSecondsPerLevel));

        /// <summary>The search circle the cops see around <see cref="LastKnown"/>; 0 when not Hunted.</summary>
        public float SearchRadius => Hunted
            ? HeatMath.SearchRadius(SecondsToCool, _coolingSeconds.Value, balance.heat.searchRadius) : 0f;

        // ------------------------------------------------------------ written by HeatSystem only

        internal void ServerWrite(int level, bool spotted, Vector3 lastKnown)
        {
            if (_level.Value != level) _level.Value = level;
            if (_spotted.Value != spotted) _spotted.Value = spotted;
            if ((_lastKnown.Value - lastKnown).sqrMagnitude > 0.01f) _lastKnown.Value = lastKnown;
        }

        /// <summary>The trail goes cold now: the circle starts full and shrinks to nothing at heat 0.</summary>
        internal void ServerStartCooling(float secondsToCool)
        {
            _coolingSince.Value = NetworkManager.ServerTime.Time;
            _coolingSeconds.Value = secondsToCool;
        }
    }
}
