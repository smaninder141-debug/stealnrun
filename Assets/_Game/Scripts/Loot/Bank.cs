using System.Collections.Generic;
using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// The bank (GDD §4.1, tier 3), basic: put a gun on the teller and the robbery starts; the vault opens on its own
    /// once its timer runs out, and its bags of cash wait inside. The alarm is silent (no light, no bell): it trips a
    /// fixed time after the start and only the cops' map shows it. The drill that can jam, and having to hold the
    /// lobby, come later (ROADMAP M23).
    ///
    /// Aiming is an <see cref="InteractKind.Aim"/> interaction, as at the convenience store: the robber's
    /// <see cref="PlayerInteractor"/> says it has a gun on the teller and the server checks it again every frame.
    /// </summary>
    public sealed class Bank : RobberyTarget, IInteractable
    {
        [Tooltip("Where a gun has to point: the teller's chest.")]
        [SerializeField] Transform tellerChest;
        [SerializeField] Transform armLeft;
        [SerializeField] Transform armRight;
        [Tooltip("The vault door: there while the vault is shut, gone once it opens.")]
        [SerializeField] GameObject vaultDoor;

        readonly NetworkVariable<bool> _heldUp = new NetworkVariable<bool>(false);
        readonly List<PlayerAvatar> _aimers = new List<PlayerAvatar>(); // server
        GUIStyle _style;

        public bool HeldUp => _heldUp.Value;
        public Vector3 TellerChest => tellerChest.position;
        public bool VaultOpen => State == TargetState.Emptied;
        /// <summary>Seconds until the vault opens, while it is being robbed.</summary>
        public float VaultSecondsLeft => (1f - Progress) * def.workSeconds;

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

        /// <summary>A robber on foot, gun out, close to the teller and facing them with nothing solid between, vault still shut.</summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            Vector3 eye = who.EyePosition, chest = tellerChest.position;
            distance = Vector3.Distance(eye, chest);
            if (State == TargetState.Emptied) return false;
            if (who.CurrentVehicle != null || !who.Health.CanAct || !MatchManager.CombatAllowedNow) return false;
            if (who.Match.Team == Team.Cops || who.Weapons.Equipped == null) return false;
            if (distance > def.holdUpRange + rangeSlack) return false;

            Vector3 facing = who.transform.forward, toTeller = chest - eye;
            facing.y = 0f; toTeller.y = 0f;
            float allowed = def.holdUpAngle + (rangeSlack > 0f ? balance.network.aimAngleSlack : 0f);
            if (Vector3.Angle(facing, toTeller) > allowed) return false;

            return !Physics.Linecast(eye, chest, Layers.SolidMask, QueryTriggerInteraction.Ignore);
        }

        public string Prompt(PlayerAvatar who) => State == TargetState.Ready
            ? "Keep aiming — the teller is opening the vault…"
            : $"The vault opens in {VaultSecondsLeft:0} s";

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
            float slack = balance.network.interactRangeSlack;
            _aimers.RemoveAll(a => a == null || !a.IsSpawned || !CanInteract(a, slack, out _));
            bool heldUp = _aimers.Count > 0;
            if (_heldUp.Value != heldUp) _heldUp.Value = heldUp;
            foreach (var aimer in _aimers) ServerAddRobber(aimer);
            // A gun on the teller starts it; from then on the vault's timer runs by itself.
            if (State == TargetState.Ready && heldUp) ServerWork(0f);
            else if (State == TargetState.Robbing) ServerWork(Time.deltaTime);
        }

        // ------------------------------------------------------------ every machine

        void Present()
        {
            float armAngle = HeldUp ? -170f : 0f;
            if (armLeft != null) armLeft.localRotation = Quaternion.Euler(armAngle, 0f, 0f);
            if (armRight != null) armRight.localRotation = Quaternion.Euler(armAngle, 0f, 0f);
            if (vaultDoor != null && vaultDoor.activeSelf == VaultOpen) vaultDoor.SetActive(!VaultOpen);
        }

        /// <summary>Robbers near the bank see the vault's countdown (the alarm is silent: they are not told about it).</summary>
        void OnGUI()
        {
            if (State != TargetState.Robbing) return;
            var me = PlayerAvatar.Local;
            if (me == null || me.Match.Team != Team.Robbers) return;
            if (Vector3.Distance(me.transform.position, transform.position) > balance.economy.bankCountdownRange) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(0f, Screen.height * 0.22f, Screen.width, 30f), $"VAULT  {VaultSecondsLeft:0} s", _style);
        }
    }
}
