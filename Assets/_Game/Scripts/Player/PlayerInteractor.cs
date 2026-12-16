using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// The one interaction path (TECH §6.3). The owner finds the best <see cref="IInteractable"/> in reach,
    /// the HUD shows its prompt, and Interact sends one RPC naming it. The server checks the request again
    /// with <see cref="IInteractable.CanInteract"/> before the interactable acts. Runs before the weapons, so a scroll
    /// that steps an <see cref="IChoice"/> never also switches the gun in the same frame.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class PlayerInteractor : NetworkBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] PlayerAvatar avatar;
        [SerializeField] InputReader input;

        IInteractable _holding;
        bool _scripted; // a bot or test started the hold: input does not end it

        /// <summary>Owner: what Interact would use right now, or null.</summary>
        public IInteractable Current { get; private set; }

        /// <summary>Owner: the hold (or aim) being sent to the server, or null.</summary>
        public IInteractable Holding => _holding;

        /// <summary>Owner: what the gun is held on right now (a store clerk), or null.</summary>
        public IInteractable AimTarget { get; private set; }

        /// <summary>Owner: next / previous step a choice (<see cref="IChoice"/>) now, so they must not switch weapons.</summary>
        public bool TakesNextPrevious => Current is IChoice || _holding is IChoice;

        public override void OnNetworkDespawn()
        {
            if (IsOwner) _holding = null;
        }

        void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            bool onFoot = avatar.CurrentVehicle == null;
            Current = onFoot ? Interactables.Best(avatar) : null;
            AimTarget = onFoot && avatar.Weapons.IsAiming ? Interactables.BestAimed(avatar) : null;
            if (!input.enabled) { if (!_scripted) SetHolding(null); return; }

            if (Current != null && Current.Kind == InteractKind.Press && input.InteractPressed)
                Use(Current);

            // A choice to make before using it (the wardrobe's outfits): next / previous step it while not holding.
            if (_holding == null && Current is IChoice choice)
            {
                if (input.NextWeaponPressed) choice.Step(avatar, 1);
                else if (input.PreviousWeaponPressed) choice.Step(avatar, -1);
            }

            if (_scripted) return;
            var wanted = Current != null && Current.Kind == InteractKind.Hold && input.InteractHeld ? Current : AimTarget;
            SetHolding(wanted);
        }

        void SetHolding(IInteractable wanted)
        {
            if (wanted == _holding) return;
            if (_holding != null && _holding.Behaviour != null && _holding.Behaviour.IsSpawned)
                RequestHoldRpc(_holding.Behaviour, false);
            _holding = wanted;
            if (_holding != null) RequestHoldRpc(_holding.Behaviour, true);
        }

        /// <summary>Owner: press Interact on this (bots and tests call it directly).</summary>
        public void Use(IInteractable target)
        {
            if (IsOwner && target != null) RequestInteractRpc(target.Behaviour);
        }

        /// <summary>Owner: start or stop holding Interact (or aiming) on this (bots and tests).</summary>
        public void Hold(IInteractable target, bool holding)
        {
            if (!IsOwner || target == null) return;
            _scripted = holding;
            if (holding) _holding = target;
            else if (_holding == target) _holding = null;
            if (target.Behaviour == null || !target.Behaviour.IsSpawned) return; // gone (sold, recovered): nothing to tell
            RequestHoldRpc(target.Behaviour, holding);
        }

        // ------------------------------------------------------------ server

        IInteractable Resolve(NetworkBehaviourReference reference, RpcParams rpc)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return null;
            if (!reference.TryGet(out NetworkBehaviour behaviour)) return null;
            return behaviour as IInteractable;
        }

        [Rpc(SendTo.Server)]
        void RequestInteractRpc(NetworkBehaviourReference reference, RpcParams rpc = default)
        {
            var target = Resolve(reference, rpc);
            if (target == null || target.Kind != InteractKind.Press) return;
            if (!target.CanInteract(avatar, balance.network.interactRangeSlack, out _)) return;
            target.ServerInteract(avatar);
        }

        [Rpc(SendTo.Server)]
        void RequestHoldRpc(NetworkBehaviourReference reference, bool holding, RpcParams rpc = default)
        {
            var target = Resolve(reference, rpc);
            if (target == null || target.Kind == InteractKind.Press) return;
            if (holding && !target.CanInteract(avatar, balance.network.interactRangeSlack, out _)) return;
            target.ServerHold(avatar, holding);
        }
    }
}
