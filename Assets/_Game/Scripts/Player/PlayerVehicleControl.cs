using StealAndRun.Vehicles;
using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// Owner only: getting into and out of cars, and feeding the wheel when driving.
    /// Entering moves onto the shared interaction path in milestone 5 (TECH §6.3).
    /// </summary>
    public sealed class PlayerVehicleControl : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] InputReader input;
        [SerializeField] PlayerAvatar avatar;

        /// <summary>Test bots set this to drive without a keyboard: x = steer, y = throttle.</summary>
        public Vector2? DriveOverride { get; set; }

        /// <summary>Nearest car the player could get into right now, for the prompt.</summary>
        public Vehicle Candidate { get; private set; }

        void Update()
        {
            var vehicle = avatar.CurrentVehicle;
            if (vehicle == null)
            {
                // Reviving or cuffing someone comes before getting into a car.
                bool free = avatar.Health.CanAct && avatar.Health.HoldCandidate == null && avatar.Carry.Candidate == null
                            && !avatar.Carry.IsCarrying;
                Candidate = free ? FindCandidate() : null;
                if (Candidate != null && input.InteractPressed) Candidate.RequestEnterRpc();
                return;
            }

            Candidate = null;
            if (avatar.SeatIndex == 0)
            {
                Vector2 drive = DriveOverride ?? input.Drive;
                vehicle.Drive(drive.y, drive.x, input.HandbrakeHeld, input.FlipHeld);
            }
            if (input.ExitPressed)
            {
                var body = vehicle.Motor.Body;
                vehicle.RequestExitRpc(body.linearVelocity, body.angularVelocity);
            }
        }

        Vehicle FindCandidate()
        {
            Vehicle best = null;
            float bestDistance = balance.vehicles.enterRange;
            Vector3 position = transform.position + Vector3.up * 0.9f;
            foreach (var vehicle in Vehicle.All)
            {
                if (vehicle.Health != null && vehicle.Health.IsDead) continue;
                Vector3 closest = vehicle.GetComponent<Collider>().ClosestPoint(position);
                float distance = Vector3.Distance(closest, position);
                if (distance < bestDistance) { bestDistance = distance; best = vehicle; }
            }
            return best;
        }
    }
}
