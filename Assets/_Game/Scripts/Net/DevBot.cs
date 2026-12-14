using System;
using System.Collections;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Development only: a scripted player for testing networking without a second human. Started with
    /// "-bot [mode]" on the command line; every step is logged with a "[Bot]" prefix.
    ///   drive      enter the sedan, drive north, stop, wait, bail out moving (default)
    ///   fight      shoot the other player down with the pistol, revive them, then stand as a target
    ///   passenger  wait for a driver in the sedan, ride along and shoot the sports car from the seat
    ///   runover    drive the sedan into the other player
    ///   idle       just stand there
    /// </summary>
    public sealed class DevBot : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        PlayerAvatar _me;

        IEnumerator Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-bot");
            string mode = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "drive";

            while (PlayerAvatar.Local == null) yield return null;
            _me = PlayerAvatar.Local;
            Log($"spawned, mode={mode}");
            yield return new WaitForSeconds(2f);

            switch (mode)
            {
                case "fight": yield return Fight(); break;
                case "passenger": yield return Passenger(); break;
                case "runover": yield return RunOver(); break;
                case "idle": break;
                default: yield return Drive(); break;
            }
            Log("done");
        }

        // ------------------------------------------------------------ scenarios

        IEnumerator Drive()
        {
            var control = _me.GetComponent<PlayerVehicleControl>();
            Vehicle car = null;
            yield return FindCar("vehicle.sedan", c => car = c);
            yield return Enter(car);
            if (_me.CurrentVehicle != car) yield break;

            control.DriveOverride = new Vector2(0f, 1f);
            yield return new WaitForSeconds(4f);
            Log($"driving: speed={car.Motor.SpeedKmh:0} km/h pos={car.transform.position}");

            control.DriveOverride = new Vector2(0f, -1f);
            float deadline = Time.time + 6f;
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
            while (_me.CurrentVehicle != null && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.5f);
            Log($"on foot={_me.CurrentVehicle == null} pos={_me.transform.position}");
        }

        IEnumerator Fight()
        {
            PlayerAvatar other = null;
            yield return FindOther(o => other = o);

            // Stand six metres to the side of them and let the server learn the new position.
            _me.TeleportTo(other.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2.5f);

            var weapons = _me.Weapons;
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            Log($"equipped={weapons.Equipped?.displayName} owns all={weapons.Owns(3)}; target health={other.Health.Current:0}");

            int fired = 0;
            float deadline = Time.time + 8f;
            while (!other.Health.IsDowned && Time.time < deadline)
            {
                Vector3 chest = other.transform.position + Vector3.up * 1.0f;
                if (weapons.TryFire(chest, true)) fired++;
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            Log($"fired={fired} hits confirmed={weapons.HitsConfirmed} target downed={other.Health.IsDowned} health={other.Health.Current:0} ammo={weapons.Ammo}");

            // Revive them.
            _me.TeleportTo(other.transform.position + new Vector3(1.2f, 0.1f, 0f), Quaternion.identity);
            yield return new WaitForSeconds(2.5f);
            other.Health.RequestReviveRpc(true);
            deadline = Time.time + 8f;
            while (other.Health.IsDowned && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.3f);
            Log($"revived={!other.Health.IsDowned} target health={other.Health.Current:0}");

            // Now be the target: report what happens to this player for a while.
            _me.TeleportTo(other.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.identity);
            float last = _me.Health.Current;
            bool wasDowned = false;
            deadline = Time.time + 40f;
            while (Time.time < deadline)
            {
                if (Mathf.Abs(_me.Health.Current - last) >= 1f && !_me.Health.IsDowned && _me.Health.Current < last)
                    Log($"took damage: health={_me.Health.Current:0}");
                last = _me.Health.Current;
                if (_me.Health.IsDowned != wasDowned)
                {
                    wasDowned = _me.Health.IsDowned;
                    Log(wasDowned
                        ? $"I am downed, {_me.Health.DownedSecondsLeft:0} s left, crawling={_me.Motor.Downed}"
                        : $"I am up again: health={_me.Health.Current:0} pos={_me.transform.position}");
                }
                yield return null;
            }
        }

        IEnumerator Passenger()
        {
            // The sports car is parked right beside the sedan: a clear shot from the right-hand seat.
            Vehicle car = null, cruiser = null;
            yield return FindCar("vehicle.sedan", c => car = c);
            yield return FindCar("vehicle.sports", c => cruiser = c);
            float deadline = Time.time + 30f;
            while (!car.HasDriver && Time.time < deadline) yield return null;
            Log($"sedan has driver={car.HasDriver}");
            yield return Enter(car);
            if (_me.CurrentVehicle != car) yield break;

            var weapons = _me.Weapons;
            weapons.Equip(3);
            yield return new WaitForSeconds(0.3f);
            Log($"rifle in a car allowed={weapons.EquippedIndex == 3}");
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);

            float before = cruiser.Health.Current;
            int fired = 0;
            deadline = Time.time + 3f;
            while (fired < 5 && Time.time < deadline)
            {
                if (weapons.TryFire(cruiser.transform.position + Vector3.up * 0.9f, true)) fired++;
                yield return null;
            }
            yield return new WaitForSeconds(0.6f);
            Log($"from seat {_me.SeatIndex}: fired={fired} hits={weapons.HitsConfirmed} target car health {before:0} -> {cruiser.Health.Current:0}");
            yield return new WaitForSeconds(20f);
        }

        IEnumerator RunOver()
        {
            var control = _me.GetComponent<PlayerVehicleControl>();
            PlayerAvatar other = null;
            Vehicle car = null;
            yield return FindOther(o => other = o);
            yield return FindCar("vehicle.sedan", c => car = c);
            yield return Enter(car);
            if (_me.CurrentVehicle != car) yield break;

            Log($"target at {other.transform.position}, health={other.Health.Current:0}");
            control.DriveOverride = new Vector2(0f, 1f);
            float deadline = Time.time + 8f;
            float startHealth = other.Health.Current;
            while (Time.time < deadline && !other.Health.IsDowned && other.Health.Current >= startHealth) yield return null;
            float speed = car.Motor.SpeedKmh;
            control.DriveOverride = new Vector2(0f, -1f);
            yield return new WaitForSeconds(1f);
            control.DriveOverride = Vector2.zero;
            Log($"after impact: car {speed:0} km/h, target health={other.Health.Current:0} downed={other.Health.IsDowned} stunned={other.Health.IsStunned}");
            yield return new WaitForSeconds(15f);
        }

        // ------------------------------------------------------------ helpers

        IEnumerator FindOther(Action<PlayerAvatar> found)
        {
            PlayerAvatar other = null;
            while (other == null)
            {
                foreach (var avatar in PlayerAvatar.All)
                    if (avatar != _me) other = avatar;
                yield return null;
            }
            found(other);
        }

        IEnumerator FindCar(string id, Action<Vehicle> found)
        {
            Vehicle car = null;
            while (car == null)
            {
                foreach (var v in Vehicle.All)
                    if (v.Def.id == id) car = v;
                yield return null;
            }
            found(car);
        }

        IEnumerator Enter(Vehicle car)
        {
            int seat = car.HasDriver ? 1 : 0;
            _me.TeleportTo(car.ExitPosition(seat), Quaternion.identity);
            // The server validates range against the position it has received, so let it catch up.
            yield return new WaitForSeconds(2.5f);
            car.RequestEnterRpc();
            float deadline = Time.time + 5f;
            while (_me.CurrentVehicle != car && Time.time < deadline) yield return null;
            Log($"entered={_me.CurrentVehicle == car} seat={_me.SeatIndex}");
            if (_me.CurrentVehicle != car || _me.SeatIndex != 0) yield break;
            deadline = Time.time + 3f;
            while (!car.IsOwner && Time.time < deadline) yield return null;
            Log($"owns car={car.IsOwner}");
        }

        static void Log(string message) => Debug.Log("[Bot] " + message);
#endif
    }
}
