using System.Collections;
using NUnit.Framework;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>Host-side checks of GDD §7: parked cars, seats, driving, damage.</summary>
    public class VehicleTests : SandboxTestBase
    {
        static Vehicle Find(string id)
        {
            foreach (var v in Vehicle.All)
                if (v.Def.id == id) return v;
            return null;
        }

        IEnumerator WaitForCars()
        {
            yield return WaitUntil(() => Vehicle.All.Count >= 8);
            Assert.AreEqual(8, Vehicle.All.Count, "the Sandbox parks eight cars: the open dev lot and four locked ones");
            yield return new WaitForSeconds(1f); // settle on the suspension
        }

        IEnumerator EnterAsDriver(Vehicle car)
        {
            var avatar = PlayerAvatar.Local;
            avatar.Motor.Teleport(car.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.2f);
            PlayerAvatar.Local.Interactor.Use(car);
            yield return WaitUntil(() => avatar.CurrentVehicle == car);
            Assert.AreSame(car, avatar.CurrentVehicle, "player should be in the car");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Parked_cars_rest_on_four_wheels()
        {
            yield return WaitForCars();
            foreach (var car in Vehicle.All)
            {
                Assert.Greater(car.transform.up.y, 0.995f, car.name + " should sit level");
                Assert.AreEqual(4, car.Motor.GroundedWheels, car.name + " wheels on the ground");
                Assert.Less(car.Motor.Body.linearVelocity.magnitude, 0.2f, car.name + " should be still");
                Assert.Less(Mathf.Abs(car.transform.position.y), 0.15f, car.name + " ride height");
                Assert.AreEqual(car.Def.durability, car.Health.Current, 0.01f);
                Assert.IsFalse(car.HasDriver);
            }
        }

        [UnityTest]
        public IEnumerator Entering_takes_the_driver_seat_and_leaving_puts_you_beside_the_car()
        {
            yield return WaitForCars();
            var car = Find("vehicle.sedan");
            var avatar = PlayerAvatar.Local;
            yield return EnterAsDriver(car);

            Assert.AreEqual(0, avatar.SeatIndex);
            Assert.IsTrue(car.HasDriver);
            Assert.IsTrue(car.IsOwner);
            Assert.IsFalse(avatar.Motor.enabled, "no walking while seated");
            Assert.IsFalse(avatar.GetComponent<CharacterController>().enabled, "no body collider while seated");
            yield return null;
            Assert.Less(Vector3.Distance(avatar.transform.position, car.SeatPosition(0)), 0.3f, "avatar follows its seat");

            Hold(Key.E);
            yield return WaitUntil(() => avatar.CurrentVehicle == null);
            Hold();
            Assert.IsNull(avatar.CurrentVehicle);
            Assert.IsFalse(car.HasDriver);
            Assert.IsTrue(avatar.Motor.enabled);
            Assert.IsTrue(avatar.GetComponent<CharacterController>().enabled);
            yield return new WaitForSeconds(0.3f);
            float gap = Vector3.Distance(avatar.transform.position, car.transform.position);
            Assert.Less(gap, 4f, "should stand next to the car");
            Assert.Greater(gap, 1.2f, "should not be inside the car");
            Assert.IsTrue(avatar.Motor.IsGrounded);
        }

        [UnityTest]
        public IEnumerator Sedan_accelerates_straight_and_respects_its_top_speed()
        {
            yield return WaitForCars();
            var car = Find("vehicle.sedan");
            yield return EnterAsDriver(car);
            float startX = car.transform.position.x;

            Hold(Key.W);
            float max = 0f, at3s = 0f, t0 = Time.time;
            while (Time.time - t0 < 7.5f)
            {
                max = Mathf.Max(max, car.Motor.SpeedKmh);
                if (at3s == 0f && Time.time - t0 >= 3f) at3s = car.Motor.SpeedKmh;
                yield return null;
            }
            Hold();

            Assert.Greater(at3s, 55f, "about 3 s to 60 km/h for a three-dot car");
            Assert.Greater(max, car.Def.topSpeedKmh * 0.85f, "should get close to top speed in 7.5 s");
            Assert.Less(max, car.Def.topSpeedKmh * 1.03f, "must not exceed top speed");
            Assert.Less(Mathf.Abs(car.transform.position.x - startX), 2f, "should track straight");
            Assert.Greater(car.transform.up.y, 0.98f);
        }

        [UnityTest]
        public IEnumerator Steering_turns_the_car_and_brakes_stop_it()
        {
            yield return WaitForCars();
            var car = Find("vehicle.sports");
            yield return EnterAsDriver(car);

            Hold(Key.W);
            yield return new WaitForSeconds(1.5f);
            float yaw0 = car.transform.eulerAngles.y;
            Hold(Key.W, Key.D);
            yield return new WaitForSeconds(1.2f);
            float turned = Mathf.DeltaAngle(yaw0, car.transform.eulerAngles.y);
            Assert.Greater(turned, 20f, "D steers right");
            Assert.Greater(car.transform.up.y, 0.95f, "should not roll over in a turn");

            Hold(Key.S);
            yield return WaitUntil(() => car.Motor.ForwardSpeed < 1f, 4f);
            Assert.Less(car.Motor.ForwardSpeed, 1f, "brakes should stop the car within 4 s");
            Hold();
        }

        [UnityTest]
        public IEnumerator Hitting_a_wall_damages_the_car()
        {
            yield return WaitForCars();
            var car = Find("vehicle.cruiser");
            yield return EnterAsDriver(car);

            // Face the south wall of the 40 m tower (z = -16) from 30 m away.
            car.Motor.Body.position = new Vector3(32f, 0.3f, -48f);
            car.Motor.Body.rotation = Quaternion.identity;
            car.Motor.Body.linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.5f);

            Hold(Key.W);
            yield return WaitUntil(() => car.Health.Current < car.Def.durability, 6f);
            Hold();
            Assert.Less(car.Health.Current, car.Def.durability, "a 60+ km/h wall hit must cost health");
            Assert.Greater(car.Health.Current, 0f, "but one crash should not wreck a cruiser");
        }

        [UnityTest]
        public IEnumerator A_wrecked_car_throws_everyone_out_and_cannot_be_entered()
        {
            yield return WaitForCars();
            var car = Find("vehicle.van");
            var avatar = PlayerAvatar.Local;
            yield return EnterAsDriver(car);

            car.Health.ApplyDamage(car.Def.durability * 0.75f);
            yield return null;
            Assert.IsTrue(car.Health.IsSmoking);
            Assert.AreEqual(0.7f, car.Motor.SpeedFactor, 0.001f, "a smoking engine is slower");

            car.Health.ApplyDamage(99999f);
            yield return WaitUntil(() => avatar.CurrentVehicle == null);
            Assert.IsTrue(car.Health.IsDead);
            Assert.IsNull(avatar.CurrentVehicle, "wreck ejects occupants");
            Assert.IsFalse(car.Motor.EngineOn);

            PlayerAvatar.Local.Interactor.Use(car);
            yield return new WaitForSeconds(0.3f);
            Assert.IsNull(avatar.CurrentVehicle, "cannot get into a wreck");
        }
    }
}
