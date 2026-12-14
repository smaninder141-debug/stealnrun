using System;
using System.Collections.Generic;
using StealAndRun.Match;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StealAndRun.Player
{
    /// <summary>
    /// The networked player character. Turns local-only parts on for the owner and shows
    /// replicated state (name, crouch) for everyone else.
    /// </summary>
    public sealed class PlayerAvatar : NetworkBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] InputReader input;
        [SerializeField] PlayerMotor motor;
        [SerializeField] PlayerCamera playerCamera;
        [SerializeField] NetworkTransform networkTransform;
        [SerializeField] Transform visual;
        [SerializeField] TextMesh nameTag;

        public readonly NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> Crouching = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        static readonly List<PlayerAvatar> s_all = new List<PlayerAvatar>();
        public static IReadOnlyList<PlayerAvatar> All => s_all;
        public static PlayerAvatar Local { get; private set; }
        public static event Action<PlayerAvatar> Spawned;
        public static event Action<PlayerAvatar> Despawned;

        public PlayerMotor Motor => motor;

        // InputReader, PlayerMotor and PlayerCamera are saved DISABLED in the prefab and are only
        // switched on for the owner, so a remote avatar never touches the local cursor or camera.

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            if (IsOwner) Local = this;
            SetLocalControl(IsOwner);

            if (IsServer) PlayerName.Value = new FixedString32Bytes($"Player {OwnerClientId + 1}");
            PlayerName.OnValueChanged += OnNameChanged;
            RefreshNameTag();

            if (IsOwner && NetworkManager.SceneManager != null)
                NetworkManager.SceneManager.OnLoadComplete += OnSceneLoadComplete;

            Debug.Log($"[Net] Avatar spawned: owner={OwnerClientId} local={IsOwner} total={s_all.Count}");
            Spawned?.Invoke(this);
        }

        protected override void OnNetworkPostSpawn()
        {
            if (IsOwner) PlaceAtSpawnPoint();
        }

        public override void OnNetworkDespawn()
        {
            PlayerName.OnValueChanged -= OnNameChanged;
            if (IsOwner && NetworkManager != null && NetworkManager.SceneManager != null)
                NetworkManager.SceneManager.OnLoadComplete -= OnSceneLoadComplete;
            SetLocalControl(false);
            s_all.Remove(this);
            if (Local == this) Local = null;
            Despawned?.Invoke(this);
        }

        void SetLocalControl(bool on)
        {
            input.enabled = on;
            motor.enabled = on;
            playerCamera.enabled = on;
        }

        void OnSceneLoadComplete(ulong clientId, string sceneName, LoadSceneMode mode)
        {
            if (clientId == NetworkManager.LocalClientId) PlaceAtSpawnPoint();
        }

        /// <summary>Owner only: the owner has authority over its own transform.</summary>
        void PlaceAtSpawnPoint()
        {
            var points = SpawnPoints.Instance;
            if (points == null) return;
            points.Get((int)OwnerClientId, out var position, out var rotation);
            motor.Teleport(position, rotation);
            networkTransform.Teleport(position, rotation, transform.localScale);
            playerCamera.SnapBehind(rotation.eulerAngles.y);
        }

        void Update()
        {
            if (!IsSpawned) return;

            if (IsOwner && Crouching.Value != motor.IsCrouching) Crouching.Value = motor.IsCrouching;

            // Greybox body: squash when crouched. Replaced by animation in the art pass.
            float targetY = Crouching.Value ? balance.onFoot.crouchHeight / balance.onFoot.standHeight : 1f;
            var s = visual.localScale;
            s.y = Mathf.MoveTowards(s.y, targetY, 4f * Time.deltaTime);
            visual.localScale = s;
        }

        void LateUpdate()
        {
            if (nameTag == null || !nameTag.gameObject.activeSelf) return;
            var cam = Camera.main;
            if (cam != null) nameTag.transform.rotation = cam.transform.rotation;
        }

        void OnNameChanged(FixedString32Bytes previous, FixedString32Bytes current) => RefreshNameTag();

        void RefreshNameTag()
        {
            if (nameTag == null) return;
            nameTag.gameObject.SetActive(!IsOwner);
            nameTag.text = PlayerName.Value.ToString();
        }
    }
}
