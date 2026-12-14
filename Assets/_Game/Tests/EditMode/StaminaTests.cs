using NUnit.Framework;

namespace StealAndRun.Tests
{
    public class StaminaTests
    {
        const float Dt = 0.1f;

        static void Run(Stamina s, float seconds, bool sprint)
        {
            for (float t = 0; t < seconds - 0.0001f; t += Dt) s.Tick(Dt, sprint);
        }

        [Test]
        public void Starts_full()
        {
            var s = new Stamina(8f, 5f, 1f);
            Assert.AreEqual(1f, s.Normalized, 0.0001f);
        }

        [Test]
        public void Empties_after_its_duration_and_then_refuses_to_sprint()
        {
            var s = new Stamina(8f, 5f, 1f);
            Run(s, 7.9f, true);
            Assert.IsTrue(s.Tick(Dt, true), "still sprinting just before empty");
            Run(s, 0.5f, true);
            Assert.AreEqual(0f, s.Value, 0.0001f);
            Assert.IsFalse(s.Tick(Dt, true));
        }

        [Test]
        public void Does_not_refill_while_sprint_is_held_on_empty()
        {
            var s = new Stamina(2f, 5f, 1f);
            Run(s, 10f, true);
            Assert.AreEqual(0f, s.Value, 0.0001f);
        }

        [Test]
        public void Refill_waits_for_the_delay_then_takes_refill_time()
        {
            var s = new Stamina(8f, 5f, 1f);
            Run(s, 9f, true);
            Run(s, 0.9f, false);
            Assert.AreEqual(0f, s.Value, 0.0001f, "no refill during the delay");
            Run(s, 5.2f, false);
            Assert.AreEqual(1f, s.Normalized, 0.0001f);
        }
    }
}
