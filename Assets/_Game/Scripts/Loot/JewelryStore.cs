using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// Jewelry store (GDD §4.1, tier 2): smash its display cases, a couple of seconds each; the alarm rings the moment
    /// the first one is touched, and when the last case breaks the bags of jewelry are on the counter. The cases are
    /// <see cref="DisplayCase"/>s on this same object; they do the smashing and report here.
    /// </summary>
    public sealed class JewelryStore : RobberyTarget
    {
        [SerializeField] DisplayCase[] cases = new DisplayCase[0];
        [SerializeField] Renderer alarmBeacon;

        MaterialPropertyBlock _block;

        public int CaseCount => cases.Length;
        public DisplayCase Case(int index) => cases[index];
        /// <summary>Seconds to smash one case: the target's work shared between its cases.</summary>
        public float SecondsPerCase => def.workSeconds / Mathf.Max(1, cases.Length);

        public int SmashedCount
        {
            get
            {
                int n = 0;
                foreach (var c in cases) if (c.Smashed) n++;
                return n;
            }
        }

        /// <summary>Server, from a case: <paramref name="who"/> has started on it. The robbery (and its alarm) starts here.</summary>
        internal void ServerCaseStarted(PlayerAvatar who)
        {
            ServerAddRobber(who);
            ServerWork(0f);
        }

        /// <summary>Server, from a case: it is broken. The last one gives up the bags.</summary>
        internal void ServerCaseSmashed(PlayerAvatar who)
        {
            ServerAddRobber(who);
            // The whole of what is left on the last case, so rounding never leaves the store a hair short of empty.
            ServerWork(SmashedCount >= cases.Length ? def.workSeconds : SecondsPerCase);
        }

        protected override void OnServerRearm()
        {
            foreach (var c in cases) c.ServerReset();
        }

        protected override void Update()
        {
            base.Update();
            if (!IsSpawned || !IsClient || alarmBeacon == null) return;
            bool flashOn = AlarmOn && Mathf.Repeat(Time.time, 0.5f) < 0.25f;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor("_BaseColor", flashOn ? new Color(1f, 0.1f, 0.05f) : new Color(0.35f, 0.08f, 0.08f));
            alarmBeacon.SetPropertyBlock(_block);
        }
    }
}
