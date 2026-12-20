using NUnit.Framework;

namespace ProjectCore.GameCore
{
    public sealed class CombatHitEventUtilityTests
    {
        [TestCase(0u)]
        [TestCase(7u)]
        public void FirstObservationIsOnlyABaseline(uint value)
        {
            bool baseline = false;
            uint last = 0;

            Assert.That(CombatHitEventUtility.Consume(value, ref baseline, ref last), Is.False);
            Assert.That(baseline, Is.True);
            Assert.That(CombatHitEventUtility.Consume(value, ref baseline, ref last), Is.False);
        }

        [Test]
        public void EachChangeFiresOnceAndRepeatedDeliveryDoesNot()
        {
            bool baseline = false;
            uint last = 0;
            CombatHitEventUtility.Consume(3, ref baseline, ref last);

            Assert.That(CombatHitEventUtility.Consume(4, ref baseline, ref last), Is.True);
            Assert.That(CombatHitEventUtility.Consume(4, ref baseline, ref last), Is.False);
            Assert.That(CombatHitEventUtility.Consume(9, ref baseline, ref last), Is.True);
            Assert.That(CombatHitEventUtility.Consume(9, ref baseline, ref last), Is.False);
        }

        [Test]
        public void ResettingTheBaselineSuppressesOldEventsAgain()
        {
            bool baseline = false;
            uint last = 0;
            CombatHitEventUtility.Consume(1, ref baseline, ref last);
            Assert.That(CombatHitEventUtility.Consume(2, ref baseline, ref last), Is.True);

            baseline = false;

            Assert.That(CombatHitEventUtility.Consume(50, ref baseline, ref last), Is.False);
            Assert.That(CombatHitEventUtility.Consume(51, ref baseline, ref last), Is.True);
        }
    }
}
