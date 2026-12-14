using System;
using UnityEngine;

namespace StealAndRun
{
    /// <summary>
    /// Every tunable gameplay number. Mirrors the tables in Docs/GDD.md — change both together.
    /// </summary>
    [CreateAssetMenu(menuName = "Steal and Run/Balance", fileName = "Balance")]
    public sealed class Balance : ScriptableObject
    {
        [Serializable]
        public sealed class OnFoot
        {
            [Header("Speeds (m/s) — GDD §6.2")]
            public float walkSpeed = 2.2f;
            public float runSpeed = 5.0f;
            public float sprintSpeed = 7.2f;
            [Tooltip("Seconds to reach full speed from standing.")]
            public float accelerationTime = 0.15f;
            public float turnSpeedDegrees = 720f;

            [Header("Jump")]
            public float jumpHeight = 1.1f;
            public float gravity = 25f;

            [Header("Stamina")]
            public float staminaSeconds = 8f;
            public float staminaRefillSeconds = 5f;
            public float staminaRefillDelay = 1f;

            [Header("Body")]
            public float standHeight = 1.8f;
            public float crouchHeight = 1.1f;
            public float radius = 0.35f;

            [Header("Carrying a loot bag — GDD §4.2")]
            public float carrySpeedMultiplier = 0.75f;
        }

        [Serializable]
        public sealed class ThirdPersonCamera
        {
            public float distance = 3.2f;
            public float aimDistance = 1.6f;
            public float shoulderOffset = 0.55f;
            public float pivotHeight = 1.55f;
            public float minPitch = -35f;
            public float maxPitch = 70f;
            [Tooltip("Degrees per pixel of mouse movement.")]
            public float mouseSensitivity = 0.12f;
            [Tooltip("Degrees per second at full stick.")]
            public float stickSensitivity = 180f;
            public float collisionRadius = 0.2f;
        }

        [Serializable]
        public sealed class Network
        {
            public ushort port = 7777;
            public int maxPlayers = 8;
        }

        public OnFoot onFoot = new OnFoot();
        public ThirdPersonCamera camera = new ThirdPersonCamera();
        public Network network = new Network();
    }
}
