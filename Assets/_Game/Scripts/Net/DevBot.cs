using System.Collections;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Development only (started with the -bot command-line flag): a scripted player used to test
    /// networking without a second human. It walks to the sedan, drives it north for a few seconds,
    /// stops and gets out, logging each step.
    /// </summary>
    public sealed class DevBot : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        IEnumerator Start()
        {
            while (PlayerAvatar.Local == null) yield return null;
            var avatar = PlayerAvatar.Local;
            var control = avatar.GetComponent<PlayerVehicleControl>();
            Log("spawned");

            Vehicle car = null;
            while (car == null)
            {
                foreach (var v in Vehicle.All)
                    if (v.Def.id == "vehicle.sedan") car = v;
                yield return null;
            }
            yield return new WaitForSeconds(2f);

            avatar.Motor.Teleport(car.ExitPosition(0), Quaternion.identity);
            // The server validates range against the position it has received, so let it catch up.
            yield return new WaitForSeconds(2.5f);
            car.RequestEnterRpc();
            float deadline = Time.time + 5f;
            while (avatar.CurrentVehicle != car && Time.time < deadline) yield return null;
            Log($"entered={avatar.CurrentVehicle == car} seat={avatar.SeatIndex}");
            if (avatar.CurrentVehicle != car) yield break;

            deadline = Time.time + 3f;
            while (!car.IsOwner && Time.time < deadline) yield return null;
            Log($"owns car={car.IsOwner}");

            control.DriveOverride = new Vector2(0f, 1f);
            yield return new WaitForSeconds(4f);
            Log($"driving: speed={car.Motor.SpeedKmh:0} km/h pos={car.transform.position}");

            control.DriveOverride = new Vector2(0f, -1f);
            deadline = Time.time + 6f;
            while (car.Motor.ForwardSpeed > 0.5f && Time.time < deadline) yield return null;
            control.DriveOverride = Vector2.zero;
            Log($"stopped: pos={car.transform.position}");

            // Wait here so a passenger can be tested, then leave.
            yield return new WaitForSeconds(12f);
            control.DriveOverride = new Vector2(0f, 1f);
            yield return new WaitForSeconds(2f);
            var body = car.Motor.Body;
            Log($"bailing out at {car.Motor.SpeedKmh:0} km/h");
            car.RequestExitRpc(body.linearVelocity, body.angularVelocity);
            control.DriveOverride = null;
            deadline = Time.time + 3f;
            while (avatar.CurrentVehicle != null && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.5f);
            Log($"on foot={avatar.CurrentVehicle == null} pos={avatar.transform.position}");
        }

        static void Log(string message) => Debug.Log("[Bot] " + message);
#endif
    }
}
