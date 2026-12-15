using System.Collections.Generic;
using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// Convenience store (GDD §4.1, tier 1): aim a gun at the clerk and the register empties into one bag
    /// over a few seconds; the clerk trips the alarm a few seconds after the hold-up starts, whatever
    /// happens next. The clerk is a greybox stand-in until the AI civilians exist (M7).
    ///
    /// Aiming is an <see cref="InteractKind.Aim"/> interaction: the robber's <see cref="PlayerInteractor"/>
    /// tells the server it has a gun on the clerk, and the server checks the robber again every frame.
    /// </summary>
    public sealed class ConvenienceStore : RobberyTarget, IInteractable
    {
        [Tooltip("Where a gun has to point: the clerk's chest.")]
        [SerializeField] Transform clerkChest;
        [SerializeField] Transform armLeft;
        [SerializeField] Transform armRight;
        [SerializeField] Renderer alarmBeacon;

        readonly NetworkVariable<bool> _heldUp = new NetworkVariable<bool>(false);
        readonly List<PlayerAvatar> _aimers = new List<PlayerAvatar>(); // server
        MaterialPropertyBlock _block;

        /// <summary>Someone has a gun on the clerk right now.</summary>
        public bool HeldUp => _heldUp.Value;
        public Vector3 ClerkChest => clerkChest.position;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Interactables.Register(this);
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            Interactables.Unregister(this);
            _aimers.Clear();
        }

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Aim;
        public int Priority => InteractPriority.HoldUp;

        /// <summary>
        /// A robber on foot, gun out, close enough, facing the clerk with nothing solid in between, and
        /// the register not yet empty. Same answer on every machine; the server adds slack.
        /// </summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            Vector3 eye = who.EyePosition, chest = clerkChest.position;
            distance = Vector3.Distance(eye, chest);
            if (State == TargetState.Emptied) return false;
            if (who.CurrentVehicle != null || !who.Health.CanAct || !MatchManager.CombatAllowedNow) return false;
            if (who.Match.Team == Team.Cops || who.Weapons.Equipped == null) return false;
            if (distance > def.holdUpRange + rangeSlack) return false;

            Vector3 facing = who.transform.forward, toClerk = chest - eye;
            facing.y = 0f; toClerk.y = 0f;
            float allowed = def.holdUpAngle + (rangeSlack > 0f ? balance.network.aimAngleSlack : 0f);
            if (Vector3.Angle(facing, toClerk) > allowed) return false;

            return !Physics.Linecast(eye, chest, Layers.SolidMask, QueryTriggerInteraction.Ignore);
        }

        public string Prompt(PlayerAvatar who) =>
            $"Keep aiming — the clerk is emptying the register… {Progress * 100f:0}%";

        public void ServerInteract(PlayerAvatar who) { }

        public void ServerHold(PlayerAvatar who, bool holding)
        {
            if (holding) { if (!_aimers.Contains(who)) _aimers.Add(who); }
            else _aimers.Remove(who);
        }

        // ------------------------------------------------------------ server

        protected override void OnServerRearm() => _aimers.Clear();

        protected override void Update()
        {
            base.Update();
            if (!IsSpawned) return;
            if (IsServer) ServerTick();
            if (IsClient) Present();
        }

        void ServerTick()
        {
            // The client said it has a gun on the clerk; keep checking that it still does.
            float slack = balance.network.interactRangeSlack;
            _aimers.RemoveAll(a => a == null || !a.IsSpawned || !CanInteract(a, slack, out _));
            bool heldUp = _aimers.Count > 0;
            if (_heldUp.Value != heldUp) _heldUp.Value = heldUp;
            foreach (var aimer in _aimers) ServerAddRobber(aimer);
            if (heldUp) ServerWork(Time.deltaTime);
        }

        // ------------------------------------------------------------ every machine

        void Present()
        {
            float armAngle = HeldUp ? -170f : 0f;
            if (armLeft != null) armLeft.localRotation = Quaternion.Euler(armAngle, 0f, 0f);
            if (armRight != null) armRight.localRotation = Quaternion.Euler(armAngle, 0f, 0f);

            if (alarmBeacon == null) return;
            bool flashOn = AlarmOn && Mathf.Repeat(Time.time, 0.5f) < 0.25f;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor("_BaseColor", flashOn ? new Color(1f, 0.1f, 0.05f) : new Color(0.35f, 0.08f, 0.08f));
            alarmBeacon.SetPropertyBlock(_block);
        }
    }
}
