using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>One vehicle class. Mirrors the table in Docs/GDD.md §7.</summary>
    [CreateAssetMenu(menuName = "Steal and Run/Vehicle", fileName = "Vehicle")]
    public sealed class VehicleDef : ScriptableObject
    {
        [Header("Identity")]
        public string id = "vehicle.sedan";
        public string displayName = "Sedan";
        public bool police;
        public Color bodyColor = Color.gray;

        [Header("Body (metres, kg)")]
        public Vector3 size = new Vector3(1.9f, 1.45f, 4.5f);
        public float mass = 1300f;

        [Header("Performance")]
        public float topSpeedKmh = 150f;
        [Tooltip("m/s² at full throttle below the taper speed.")]
        public float acceleration = 6.5f;
        public float brake = 14f;
        [Tooltip("Tyre friction coefficient. Higher = more grip before sliding.")]
        public float grip = 1.9f;
        public float steerAngleLowSpeed = 34f;
        public float steerAngleTopSpeed = 5f;

        [Header("Gameplay")]
        public float durability = 900f;
        [Range(1, 8)] public int seats = 4;
        public int trunkBags = 3;
        public int chopValue = 1400;

        public float TopSpeed => topSpeedKmh / 3.6f;
        public float WheelBase => size.z * 0.62f;
        public float Track => size.x - 0.3f;

        /// <summary>Seat position in vehicle-local space. Seat 0 is the driver (front left).</summary>
        public Vector3 SeatLocalPosition(int seat)
        {
            int row = seat / 2;
            float side = seat % 2 == 0 ? -1f : 1f;
            return new Vector3(side * size.x * 0.24f, 0.3f, size.z * 0.1f - row * size.z * 0.24f);
        }

        /// <summary>Unit direction (local X) a passenger in this seat steps out towards.</summary>
        public float SeatSide(int seat) => seat % 2 == 0 ? -1f : 1f;
    }
}
