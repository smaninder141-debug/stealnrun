using System.Collections;
using NUnit.Framework;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// Host-side checks of weapons, server hit validation, health and the Downed state
    /// (GDD §4.5, §6.3, §8.1). Player-versus-player over a real connection is checked with the bot client.
    /// </summary>
    public class CombatTests : SandboxTestBase
    {
        static Vehicle Find(string id)
        {
            foreach (var v in Vehicle.All)
                if (v.Def.id == id) return v;
            return null;
        }

        IEnumerator WaitForCars()
        {
            yield return WaitUntil(() => Vehicle.All.Count >= 4);
            yield return new WaitForSeconds(1f);
        }

        /// <summary>Stand five metres west of a car, facing it.</summary>
        IEnumerator StandBeside(Vehicle car, float zOffset = 0f)
        {
            Vector3 p = car.transform.position + new Vector3(-5f, 0.1f, zOffset);
            p.y = 0.1f;
            PlayerAvatar.Local.Motor.Teleport(p, Quaternion.Euler(0f, 90f, 0f));
            yield return new WaitForSeconds(0.3f);
        }

        [UnityTest]
        public IEnumerator Players_start_holstered_with_full_health_and_the_dev_loadout()
        {
            var avatar = PlayerAvatar.Local;
            yield return null;
            Assert.AreEqual(100f, avatar.Health.Current);
            Assert.AreEqual(0f, avatar.Health.Armor);
            Assert.IsNull(avatar.Weapons.Equipped, "weapons start holstered: a drawn gun is evidence");
            Assert.AreEqual(5, avatar.Weapons.Catalog.Count);
            Assert.IsTrue(avatar.Weapons.Owns(3), "development loadout: every gun");
            Assert.IsFalse(avatar.Weapons.Owns(4), "a player alone is a robber, and the taser is for cops");
            Assert.AreEqual("weapon.pistol", avatar.Weapons.Catalog.Get(0).id);
            Assert.IsTrue(avatar.Weapons.Owns(0));
            Assert.IsFalse(avatar.Weapons.TryFire(avatar.transform.position + avatar.transform.forward * 5f, false), "no gun in hand");
        }

        [UnityTest]
        public IEnumerator A_pistol_shot_damages_a_car_once_the_server_agrees()
        {
            yield return WaitForCars();
            var avatar = PlayerAvatar.Local;
            var weapons = avatar.Weapons;
            var car = Find("vehicle.sedan");
            yield return StandBeside(car);

            weapons.Equip(0);
            yield return null;
            Assert.AreEqual("Pistol", weapons.Equipped.displayName);

            Vector3 door = car.transform.position + Vector3.up * 0.9f;
            Assert.IsTrue(weapons.TryFire(door, true));
            Assert.IsFalse(weapons.TryFire(door, true), "fire rate: no second shot in the same frame");
            yield return new WaitForSeconds(0.3f);

            Assert.AreEqual(car.Def.durability - 22f, car.Health.Current, 0.01f, "one pistol round at five metres");
            Assert.AreEqual(11, weapons.Ammo);
            Assert.AreEqual(1, weapons.ServerShotsAccepted);
            Assert.AreEqual(0, weapons.ServerShotsRejected);
            Assert.AreEqual(1, weapons.HitsConfirmed, "the shooter is told about the hit");
        }

        [UnityTest]
        public IEnumerator An_empty_magazine_reloads_by_itself()
        {
            yield return WaitForCars();
            var weapons = PlayerAvatar.Local.Weapons;
            var car = Find("vehicle.van");
            yield return StandBeside(car);
            weapons.Equip(1); // SMG: 30 rounds at 750 rpm
            yield return null;

            Vector3 side = car.transform.position + Vector3.up * 1.2f;
            int fired = 0;
            float t0 = Time.time;
            while (fired < 30 && Time.time - t0 < 6f)
            {
                if (weapons.TryFire(side, true)) fired++;
                yield return null;
            }
            Assert.AreEqual(30, fired);
            Assert.Less(Time.time - t0, 3.2f, "30 rounds at 750 rpm take about 2.4 s");
            Assert.AreEqual(0, weapons.Ammo);
            Assert.IsTrue(weapons.IsReloading);
            Assert.IsFalse(weapons.TryFire(side, true), "cannot fire while reloading");

            yield return new WaitForSeconds(2.3f);
            Assert.IsFalse(weapons.IsReloading);
            Assert.AreEqual(30, weapons.Ammo);
            Assert.IsTrue(weapons.TryFire(side, true), "the server has reloaded too");
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(31, weapons.ServerShotsAccepted);
            Assert.AreEqual(0, weapons.ServerShotsRejected);
            Assert.AreEqual(car.Def.durability - 31 * 16f, car.Health.Current, 0.01f);
        }

        [UnityTest]
        public IEnumerator Shooting_a_tyre_flattens_it()
        {
            yield return WaitForCars();
            var weapons = PlayerAvatar.Local.Weapons;
            var car = Find("vehicle.sedan");
            float wheelZ = car.Def.WheelBase * 0.5f;
            yield return StandBeside(car, wheelZ);
            weapons.Equip(0);
            yield return null;

            // Front-left wheel: low on the car's left flank, level with the front axle. 0.6 m up: the body's collider
            // starts at 0.45 m (it rides over curbs), and a hit up to 0.75 m counts as the tyre.
            Vector3 wheel = car.transform.TransformPoint(new Vector3(-car.Def.size.x * 0.5f, 0.6f, wheelZ));
            Assert.IsFalse(car.Health.IsTireFlat(0));
            Assert.IsTrue(weapons.TryFire(wheel, true));
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(car.Health.IsTireFlat(0), "front-left tyre should be flat");
            Assert.IsFalse(car.Health.IsTireFlat(1));
            Assert.IsFalse(car.Health.IsTireFlat(2));
        }

        [UnityTest]
        public IEnumerator A_shot_through_a_wall_is_not_reported_as_a_hit()
        {
            yield return WaitForCars();
            var avatar = PlayerAvatar.Local;
            var weapons = avatar.Weapons;
            var car = Find("vehicle.cruiser");
            // South of the 40 m tower (x 24..40, z -16..0); the cruiser is moved to the open ground north of it.
            avatar.Motor.Teleport(new Vector3(32f, 0.1f, -26f), Quaternion.identity);
            car.Motor.Body.position = new Vector3(32f, 0.3f, 10f);
            yield return new WaitForSeconds(0.6f);
            weapons.Equip(3);
            yield return null;

            Assert.IsTrue(weapons.TryFire(car.transform.position + Vector3.up, true));
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(car.Def.durability, car.Health.Current, "the building is in the way");
            Assert.AreEqual(0, weapons.HitsConfirmed);
            Assert.AreEqual(1, weapons.ServerShotsAccepted, "the shot itself is legal; it just hit the wall");
        }

        [UnityTest]
        public IEnumerator Armor_soaks_first_and_health_regenerates_to_half()
        {
            var health = PlayerAvatar.Local.Health;
            health.GiveArmor();
            yield return null;
            Assert.AreEqual(50f, health.Armor);

            health.ApplyDamage(70f);
            yield return null;
            Assert.AreEqual(0f, health.Armor);
            Assert.AreEqual(80f, health.Current, 0.01f);

            health.ApplyDamage(55f);
            yield return null;
            Assert.AreEqual(25f, health.Current, 0.01f);

            yield return new WaitForSeconds(5f);
            Assert.AreEqual(25f, health.Current, 0.01f, "no regeneration for six seconds after damage");
            yield return new WaitForSeconds(4.2f);
            Assert.AreEqual(50f, health.Current, 0.01f, "regenerates to 50 and stops");
            Assert.AreEqual(0f, health.Armor, "armor does not come back");
        }

        [UnityTest]
        public IEnumerator A_downed_player_crawls_cannot_act_and_respawns_whole()
        {
            yield return WaitForCars();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var car = Find("vehicle.sports");
            avatar.Motor.Teleport(car.ExitPosition(0), Quaternion.identity);
            avatar.Weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);

            Assert.IsTrue(health.ApplyDamage(500f), "this much damage puts the player down");
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(health.IsDowned);
            Assert.AreEqual(0f, health.Current);
            Assert.Greater(health.DownedSecondsLeft, 18f);
            Assert.IsNull(avatar.Weapons.Equipped, "a downed player drops their aim");
            Assert.IsFalse(avatar.Weapons.TryFire(car.transform.position, false));

            PlayerAvatar.Local.Interactor.Use(car);
            yield return new WaitForSeconds(0.4f);
            Assert.IsNull(avatar.CurrentVehicle, "a downed player cannot get into a car");

            Hold(Key.W, Key.LeftShift);
            float speed = 0f;
            yield return MeasureSpeed(v => speed = v);
            Hold();
            Assert.AreEqual(1.0f, speed, 0.15f, "crawl speed");
            Assert.IsTrue(avatar.Crouching.Value, "low on the ground while downed");

            health.ServerRespawn();
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(health.IsDowned);
            Assert.AreEqual(100f, health.Current);
            Assert.IsFalse(avatar.Crouching.Value, "back on the feet");
            Assert.Less(Mathf.Abs(avatar.transform.position.z + 17f), 0.6f, "back at the spawn point");
        }

        [UnityTest]
        public IEnumerator A_slow_car_knocks_a_player_over_and_a_fast_one_downs_them()
        {
            yield return WaitForCars();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var car = Find("vehicle.sedan");

            // Stand in front of the parked sedan and send it forward at 36 km/h.
            Vector3 ahead = car.transform.position + car.transform.forward * 10f;
            ahead.y = 0.1f;
            avatar.Motor.Teleport(ahead, Quaternion.identity);
            yield return new WaitForSeconds(0.3f);
            car.Motor.Body.linearVelocity = car.transform.forward * 10f;
            yield return WaitUntil(() => health.Current < 100f, 3f);

            Assert.Less(health.Current, 70f, "about 36 km/h should hurt");
            Assert.Greater(health.Current, 20f, "but not down a healthy player");
            Assert.IsFalse(health.IsDowned);
            Assert.IsTrue(health.IsStunned, "knocked over");
            yield return new WaitForSeconds(0.4f);
            Assert.Greater(Vector3.Distance(avatar.transform.position, ahead), 1f, "shoved along by the car");
            Assert.Greater(car.Motor.ForwardSpeed, 4f, "the car is not stopped dead by a person");

            // Again at 80 km/h.
            yield return new WaitForSeconds(2f);
            Assert.IsFalse(health.IsStunned, "back in control after the knockdown");
            car.Motor.Body.linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.2f);
            ahead = car.transform.position + car.transform.forward * 12f;
            ahead.y = 0.1f;
            avatar.Motor.Teleport(ahead, Quaternion.identity);
            yield return new WaitForSeconds(0.3f);
            car.Motor.Body.linearVelocity = car.transform.forward * 22.5f;
            yield return WaitUntil(() => health.IsDowned, 3f);
            Assert.IsTrue(health.IsDowned, "80 km/h downs outright");
        }

        [UnityTest]
        public IEnumerator The_body_hitbox_covers_the_whole_visible_body()
        {
            var avatar = PlayerAvatar.Local;
            yield return new WaitForSeconds(0.3f);
            int mask = 1 << Layers.Hitbox;
            Vector3 from = avatar.transform.position + new Vector3(5f, 0f, 0f);

            foreach (float y in new[] { 0.1f, 0.9f, 1.5f, 1.72f })
                Assert.IsTrue(Physics.Raycast(from + Vector3.up * y, Vector3.left, 10f, mask, QueryTriggerInteraction.Collide),
                    $"a level shot at {y} m should hit a standing body");
            Assert.IsFalse(Physics.Raycast(from + Vector3.up * 1.9f, Vector3.left, 10f, mask, QueryTriggerInteraction.Collide),
                "over the head");

            Hold(Key.C);
            yield return null;
            Hold();
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(Physics.Raycast(from + Vector3.up * 0.9f, Vector3.left, 10f, mask, QueryTriggerInteraction.Collide));
            Assert.IsFalse(Physics.Raycast(from + Vector3.up * 1.3f, Vector3.left, 10f, mask, QueryTriggerInteraction.Collide),
                "crouching lowers the hitbox");
        }

        [UnityTest]
        public IEnumerator The_driver_cannot_shoot()
        {
            yield return WaitForCars();
            var avatar = PlayerAvatar.Local;
            var car = Find("vehicle.sedan");
            avatar.Weapons.Equip(0);
            avatar.Motor.Teleport(car.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.2f);
            PlayerAvatar.Local.Interactor.Use(car);
            yield return WaitUntil(() => avatar.CurrentVehicle == car);
            yield return new WaitForSeconds(0.2f);

            Assert.AreEqual(0, avatar.SeatIndex);
            Assert.IsNull(avatar.Weapons.Equipped, "the gun is put away when you take the wheel");
            avatar.Weapons.Equip(0);
            yield return null;
            Assert.IsNull(avatar.Weapons.Equipped);
            Assert.IsFalse(avatar.Weapons.TryFire(car.transform.position + car.transform.forward * 20f, false));
        }
    }
}
