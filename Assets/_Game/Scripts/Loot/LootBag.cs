using System;
using System.Collections.Generic;
using StealAndRun.Player;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// A physical duffel bag (GDD §4.2). The server owns it: carrier, value, where it lies and when it
    /// goes home. Carried bags follow the carrier's back on every machine; loose bags are real physics
    /// on the server and are only displayed elsewhere.
    /// </summary>
    public sealed class LootBag : NetworkBehaviour
    {
        public const ulong NoOne = ulong.MaxValue;

        [SerializeField] Balance balance;
        [SerializeField] NetworkRigidbody networkBody;
        [SerializeField] NetworkTransform networkTransform;
        [SerializeField] Rigidbody body;
        [SerializeField] Renderer bodyRenderer;

        readonly NetworkVariable<ulong> _carrier = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<int> _value = new NetworkVariable<int>(0);
        readonly NetworkVariable<LootCategory> _category = new NetworkVariable<LootCategory>(LootCategory.Cash);

        Vector3 _home;
        Quaternion _homeRotation;
        double _lyingSince;
        MaterialPropertyBlock _block;

        static readonly List<LootBag> s_all = new List<LootBag>();
        public static IReadOnlyList<LootBag> All => s_all;

        /// <summary>Server: (bag, who was carrying it) — a bag was let go, thrown or dropped.</summary>
        public static event Action<LootBag, ulong> Released;
        /// <summary>Server: a loose bag timed out and went back to where it came from.</summary>
        public static event Action<LootBag> ReturnedHome;

        /// <summary>Tests only: shorter than the design value so a return can be seen without waiting.</summary>
        public static float? GroundSecondsOverride { get; set; }

        public ulong Carrier => _carrier.Value;
        public bool IsCarried => _carrier.Value != NoOne;
        public int Value => _value.Value;
        public LootCategory Category => _category.Value;
        public Vector3 Home => _home;

        /// <summary>The bag this player is carrying, or null.</summary>
        public static LootBag CarriedBy(ulong clientId)
        {
            foreach (var bag in s_all)
                if (bag.Carrier == clientId) return bag;
            return null;
        }

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            _category.OnValueChanged += OnLookChanged;
            _carrier.OnValueChanged += OnCarrierChanged;
            RefreshLook();
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            _category.OnValueChanged -= OnLookChanged;
            _carrier.OnValueChanged -= OnCarrierChanged;
        }

        /// <summary>Server: set what the bag holds and where it returns to.</summary>
        public void ServerInit(LootCategory category, int value)
        {
            if (!IsServer) return;
            _category.Value = category;
            _value.Value = value;
            _home = transform.position;
            _homeRotation = transform.rotation;
            _lyingSince = NetworkManager.ServerTime.Time;
        }

        void OnLookChanged(LootCategory previous, LootCategory current) => RefreshLook();
        void OnCarrierChanged(ulong previous, ulong current) { }

        void RefreshLook()
        {
            _block ??= new MaterialPropertyBlock();
            _block.SetColor("_BaseColor", LootColors.Of(_category.Value));
            bodyRenderer.SetPropertyBlock(_block);
        }

        // ------------------------------------------------------------ server

        /// <summary>Server: a robber takes the bag.</summary>
        public void ServerPickUp(ulong clientId)
        {
            if (!IsServer || IsCarried) return;
            _carrier.Value = clientId;
            networkBody.SetIsKinematic(true);
            networkBody.SetLinearVelocity(Vector3.zero);
            networkBody.SetAngularVelocity(Vector3.zero);
        }

        /// <summary>Server: let go of the bag at a place, with a starting velocity (zero = just drop).</summary>
        public void ServerRelease(Vector3 position, Vector3 velocity)
        {
            if (!IsServer) return;
            ulong previous = _carrier.Value;
            _carrier.Value = NoOne;
            _lyingSince = NetworkManager.ServerTime.Time;
            MoveTo(position, Quaternion.Euler(0f, UnityEngine.Random.value * 360f, 0f));
            networkBody.SetIsKinematic(false);
            networkBody.SetLinearVelocity(velocity);
            networkBody.SetAngularVelocity(Vector3.zero);
            if (previous != NoOne) Released?.Invoke(this, previous);
        }

        /// <summary>Server: back to where it started, with no payout for anyone (GDD §4.2).</summary>
        public void ServerReturnHome()
        {
            if (!IsServer) return;
            _carrier.Value = NoOne;
            _lyingSince = NetworkManager.ServerTime.Time;
            MoveTo(_home, _homeRotation);
            networkBody.SetIsKinematic(false);
            networkBody.SetLinearVelocity(Vector3.zero);
            networkBody.SetAngularVelocity(Vector3.zero);
            ReturnedHome?.Invoke(this);
        }

        /// <summary>
        /// Server: jump somewhere. The Rigidbody is moved too, or its interpolation would put the bag
        /// straight back; other machines snap instead of gliding.
        /// </summary>
        void MoveTo(Vector3 position, Quaternion rotation)
        {
            body.position = position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            networkTransform.Teleport(position, rotation, transform.localScale);
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || IsCarried) return;
            bool lost = transform.position.y < -20f;
            bool expired = NetworkManager.ServerTime.Time - _lyingSince >= (GroundSecondsOverride ?? balance.loot.groundSeconds)
                           && (transform.position - _home).sqrMagnitude > 0.25f;
            if (lost || expired) ServerReturnHome();
        }

        void LateUpdate()
        {
            if (!IsSpawned || !IsCarried) return;
            var carrier = PlayerAvatar.Find(_carrier.Value);
            if (carrier == null) return;
            // On the back, a little below the shoulders, wherever the body faces.
            var t = carrier.transform;
            float height = carrier.BodyHeight * 0.55f;
            transform.SetPositionAndRotation(t.position + Vector3.up * height - t.forward * 0.38f, t.rotation);
        }
    }
}
