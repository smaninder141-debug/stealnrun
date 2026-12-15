using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// Owner only: feeding the wheel when driving, and getting out. Getting in is an interaction on the
    /// car (<see cref="StealAndRun.Vehicles.Vehicle"/> is an <see cref="IInteractable"/>).
    /// </summary>
    public sealed class PlayerVehicleControl : MonoBehaviour
    {
        [SerializeField] InputReader input;
        [SerializeField] PlayerAvatar avatar;

        /// <summary>Test bots set this to drive without a keyboard: x = steer, y = throttle.</summary>
        public Vector2? DriveOverride { get; set; }

        void Update()
        {
            var vehicle = avatar.CurrentVehicle;
            if (vehicle == null) return;

            if (avatar.SeatIndex == 0)
            {
                Vector2 drive = DriveOverride ?? input.Drive;
                vehicle.Drive(drive.y, drive.x, input.HandbrakeHeld, input.FlipHeld);
                if (input.SirenPressed && vehicle.TryGetComponent(out StealAndRun.Vehicles.Siren siren)) siren.RequestToggleRpc();
            }
            if (input.ExitPressed)
            {
                var body = vehicle.Motor.Body;
                vehicle.RequestExitRpc(body.linearVelocity, body.angularVelocity);
            }
        }
    }
}
