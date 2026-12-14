using NUnit.Framework;
using StealAndRun.Vehicles;

namespace StealAndRun.Tests
{
    public class VehicleMathTests
    {
        [Test]
        public void Engine_gives_full_force_until_the_taper_then_fades_to_zero_at_top_speed()
        {
            Assert.AreEqual(1f, VehicleMath.EngineFactor(0f, 40f));
            Assert.AreEqual(1f, VehicleMath.EngineFactor(27.9f, 40f));
            Assert.AreEqual(0.5f, VehicleMath.EngineFactor(34f, 40f), 0.001f);
            Assert.AreEqual(0f, VehicleMath.EngineFactor(40f, 40f));
            Assert.AreEqual(0f, VehicleMath.EngineFactor(55f, 40f));
            Assert.AreEqual(1f, VehicleMath.EngineFactor(-5f, 40f), "reverse uses speed magnitude");
        }

        [Test]
        public void Steering_lock_narrows_with_speed()
        {
            Assert.AreEqual(34f, VehicleMath.SteerAngle(0f, 40f, 34f, 5f), 0.001f);
            Assert.AreEqual(5f, VehicleMath.SteerAngle(40f, 40f, 34f, 5f), 0.001f);
            float mid = VehicleMath.SteerAngle(20f, 40f, 34f, 5f);
            Assert.Less(mid, 19.5f, "most of the reduction happens early");
            Assert.Greater(mid, 5f);
        }

        [Test]
        public void Crash_damage_ignores_bumps_scales_and_is_capped()
        {
            Assert.AreEqual(0f, VehicleMath.CrashDamage(2.9f, 3f, 25f, 600f));
            Assert.AreEqual(175f, VehicleMath.CrashDamage(10f, 3f, 25f, 600f), 0.001f);
            Assert.AreEqual(600f, VehicleMath.CrashDamage(80f, 3f, 25f, 600f));
        }

        [Test]
        public void First_free_seat_prefers_the_driver_seat()
        {
            const ulong e = ulong.MaxValue;
            Assert.AreEqual(0, VehicleMath.FirstFreeSeat(new[] { e, e, e, e }, e));
            Assert.AreEqual(1, VehicleMath.FirstFreeSeat(new ulong[] { 3, e, e, e }, e));
            Assert.AreEqual(2, VehicleMath.FirstFreeSeat(new ulong[] { 3, 0, e, 5 }, e));
            Assert.AreEqual(-1, VehicleMath.FirstFreeSeat(new ulong[] { 3, 0 }, e));
        }
    }
}
