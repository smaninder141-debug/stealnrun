using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Loot
{
    public enum TargetState : byte
    {
        /// <summary>Can be robbed.</summary>
        Ready,
        /// <summary>A robbery has started and is not finished.</summary>
        Robbing,
        /// <summary>Its bags are out; it waits to re-arm.</summary>
        Emptied,
    }

    /// <summary>
    /// What every robbery target shares (GDD §4.1): it is worked on until it gives up its bags, its alarm
    /// trips some time after the robbery starts, and it re-arms later. The server owns all of it; how the
    /// work is done (a gun on a clerk, a crowbar, a drill) belongs to the target's own script, which calls
    /// <see cref="ServerWork"/>.
    /// </summary>
    public abstract class RobberyTarget : NetworkBehaviour
    {
        [SerializeField] protected RobberyTargetDef def;
        [SerializeField] protected Balance balance;
        [SerializeField] GameObject bagPrefab;
        [Tooltip("Where the bags appear.")]
        [SerializeField] Transform bagPoint;

        readonly NetworkVariable<TargetState> _state = new NetworkVariable<TargetState>(TargetState.Ready);
        readonly NetworkVariable<float> _progress = new NetworkVariable<float>(0f);
        readonly NetworkVariable<bool> _alarm = new NetworkVariable<bool>(false);

        double _alarmAt = double.PositiveInfinity;
        double _rearmAt = double.PositiveInfinity;

        static readonly List<RobberyTarget> s_all = new List<RobberyTarget>();
        public static IReadOnlyList<RobberyTarget> All => s_all;

        /// <summary>Server: an alarm tripped. Heat (M5.7) and the cop map listen to this.</summary>
        public static event Action<RobberyTarget> AlarmTripped;
        /// <summary>Server: a target gave up its bags.</summary>
        public static event Action<RobberyTarget> Emptied;

        /// <summary>Tests only: fixed alarm delay instead of the random one.</summary>
        public static float? AlarmDelayOverride { get; set; }
        /// <summary>Tests only: shorter re-arm than the design value.</summary>
        public static float? RearmSecondsOverride { get; set; }

        public RobberyTargetDef Def => def;
        public TargetState State => _state.Value;
        /// <summary>0 to 1: how much of the work is done.</summary>
        public float Progress => _progress.Value;
        public bool AlarmOn => _alarm.Value;
        public Vector3 BagPoint => bagPoint.position;

        public override void OnNetworkSpawn() => s_all.Add(this);
        public override void OnNetworkDespawn() => s_all.Remove(this);

        /// <summary>Server: everything ready again (a new match).</summary>
        public static void ServerRearmAll()
        {
            foreach (var target in s_all) target.ServerRearm();
        }

        /// <summary>Server: <paramref name="seconds"/> more work on it. Starts the robbery if it is the first.</summary>
        protected void ServerWork(float seconds)
        {
            if (!IsServer || _state.Value == TargetState.Emptied) return;
            if (_state.Value == TargetState.Ready) ServerStart();
            _progress.Value = Mathf.Min(1f, _progress.Value + seconds / Mathf.Max(0.01f, def.workSeconds));
            if (_progress.Value >= 1f) ServerEmpty();
        }

        void ServerStart()
        {
            double now = NetworkManager.ServerTime.Time;
            _state.Value = TargetState.Robbing;
            float delay = AlarmDelayOverride ?? UnityEngine.Random.Range(def.alarmDelayMin, def.alarmDelayMax);
            _alarmAt = now + delay;
            _rearmAt = now + (RearmSecondsOverride ?? def.rearmSeconds);
            if (delay <= 0f) ServerTripAlarm();
        }

        void ServerEmpty()
        {
            _state.Value = TargetState.Emptied;
            for (int i = 0; i < def.bags; i++)
            {
                if (bagPrefab == null || bagPoint == null) break;
                var offset = bagPoint.right * ((i - (def.bags - 1) * 0.5f) * 0.6f);
                var instance = Instantiate(bagPrefab, bagPoint.position + offset, bagPoint.rotation);
                instance.GetComponent<NetworkObject>().Spawn(true);
                instance.GetComponent<LootBag>().ServerInit(def.category, def.bagValue, this);
            }
            Emptied?.Invoke(this);
        }

        void ServerTripAlarm()
        {
            _alarmAt = double.PositiveInfinity;
            if (_alarm.Value) return;
            _alarm.Value = true;
            AlarmTripped?.Invoke(this);
        }

        /// <summary>Server: ready to be robbed again, alarm off.</summary>
        public void ServerRearm()
        {
            if (!IsServer) return;
            _state.Value = TargetState.Ready;
            _progress.Value = 0f;
            _alarm.Value = false;
            _alarmAt = double.PositiveInfinity;
            _rearmAt = double.PositiveInfinity;
            OnServerRearm();
        }

        protected virtual void OnServerRearm() { }

        protected virtual void Update()
        {
            if (!IsSpawned || !IsServer) return;
            double now = NetworkManager.ServerTime.Time;
            if (now >= _alarmAt) ServerTripAlarm();
            if (now >= _rearmAt) ServerRearm();
        }
    }
}
