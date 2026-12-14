using System;
using UnityEngine;

namespace StealAndRun
{
    /// <summary>
    /// Every tunable gameplay number. Mirrors the tables in Docs/GDD.md â€” change both together.
    /// </summary>
    [CreateAssetMenu(menuName = "Steal and Run/Balance", fileName = "Balance")]
    public sealed class Balance : ScriptableObject
    {
        [Serializable]
        public sealed class OnFoot
        {
            [Header("Speeds (m/s) â€” GDD Â§6.2")]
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

            [Header("Carrying a loot bag â€” GDD Â§4.2")]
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
        public sealed class Vehicles
        {
            [Header("Getting in and out")]
            public float enterRange = 3.5f;
            public float flipHoldSeconds = 0.6f;

            [Header("Handling shared by all cars")]
            [Tooltip("Rear tyre grip multiplier while the handbrake is held.")]
            public float handbrakeRearGrip = 0.35f;
            public float reverseSpeedFactor = 0.3f;
            [Tooltip("m/s² lost when coasting with no throttle.")]
            public float coastDeceleration = 1.5f;

            [Header("Damage — GDD §7")]
            [Tooltip("Crashes that change speed by less than this (m/s) do no damage.")]
            public float crashMinDeltaV = 3f;
            public float crashDamagePerMs = 25f;
            public float crashMaxDamage = 600f;
            public float smokeHealthFraction = 0.3f;
            public float smokeSpeedFactor = 0.7f;
            public float flatTireGrip = 0.45f;

            [Header("Chase camera")]
            public float cameraDistance = 7.5f;
            public float cameraPivotHeight = 1.6f;
            public float cameraRecenterDelay = 1.2f;
            public float cameraRecenterSpeed = 3f;
        }

        [Serializable]
        public sealed class Network
        {
            public ushort port = 7777;
            public int maxPlayers = 8;
        }

        public OnFoot onFoot = new OnFoot();
        public ThirdPersonCamera camera = new ThirdPersonCamera();
        public Vehicles vehicles = new Vehicles();
        public Network network = new Network();
    }
}
