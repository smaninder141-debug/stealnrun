using NUnit.Framework;
using StealAndRun.Vehicles;

namespace StealAndRun.Tests
{
    /// <summary>The pure rules of stealing a car (GDD §7).</summary>
    public class TheftMathTests
    {
        [Test]
        public void A_hold_fills_in_its_time_and_stops_at_done()
        {
            Assert.AreEqual(0.25f, TheftMath.Advance(0f, 1f, 4f), 0.0001f, "a quarter of a 4 s hotwire after 1 s");
            Assert.AreEqual(1f, TheftMath.Advance(0.9f, 1f, 1.5f), "never past done");
            Assert.AreEqual(1f, TheftMath.Advance(0f, 1.5f, 1.5f), 0.0001f, "a carjacking is done after 1.5 s");
            Assert.AreEqual(1f, TheftMath.Advance(0f, 0.1f, 0f), "a zero-length job is done at once");
        }

        [Test]
        public void The_alarm_goes_off_for_rolls_under_the_chance()
        {
            Assert.IsTrue(TheftMath.AlarmTrips(0f, 0.4f));
            Assert.IsTrue(TheftMath.AlarmTrips(0.399f, 0.4f));
            Assert.IsFalse(TheftMath.AlarmTrips(0.4f, 0.4f), "40 % of rolls in [0, 1)");
            Assert.IsFalse(TheftMath.AlarmTrips(0f, 0f), "no chance, no alarm");
            Assert.IsTrue(TheftMath.AlarmTrips(0.999f, 1f));
        }

        [Test]
        public void Only_a_slow_car_can_be_carjacked_either_way()
        {
            Assert.IsTrue(TheftMath.SlowEnoughToCarjack(0f, 3f));
            Assert.IsTrue(TheftMath.SlowEnoughToCarjack(3f, 3f));
            Assert.IsTrue(TheftMath.SlowEnoughToCarjack(-2.5f, 3f), "backing slowly");
            Assert.IsFalse(TheftMath.SlowEnoughToCarjack(3.1f, 3f));
            Assert.IsFalse(TheftMath.SlowEnoughToCarjack(-4f, 3f));
        }

        [Test]
        public void A_robber_is_at_a_ringing_car_when_in_it_or_within_reach()
        {
            Assert.IsTrue(TheftMath.AtTheCar(true, 50f, 3.5f), "in it, wherever it has gone");
            Assert.IsTrue(TheftMath.AtTheCar(false, 3.5f, 3.5f));
            Assert.IsFalse(TheftMath.AtTheCar(false, 3.6f, 3.5f));
        }
    }
}
