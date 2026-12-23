using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.GameCore
{
    public sealed class CombatHitFeedbackUtilityTests
    {
        [Test]
        public void FlashDecaysMonotonicallyFromOneToZero()
        {
            Assert.That(CombatHitFeedbackUtility.FlashAmount(0f, 0.12f), Is.EqualTo(1f));

            float previous = 1f;
            for (float t = 0.01f; t < 0.12f; t += 0.01f)
            {
                float value = CombatHitFeedbackUtility.FlashAmount(t, 0.12f);
                Assert.That(value, Is.LessThan(previous));
                previous = value;
            }

            Assert.That(CombatHitFeedbackUtility.FlashAmount(0.12f, 0.12f), Is.Zero);
            Assert.That(CombatHitFeedbackUtility.FlashAmount(5f, 0.12f), Is.Zero);
            Assert.That(CombatHitFeedbackUtility.FlashAmount(0f, 0f), Is.Zero);
        }

        [Test]
        public void ShakeIsDeterministicBoundedAndZeroAtTheEnd()
        {
            for (float t = 0f; t < 0.15f; t += 0.003f)
            {
                Vector2 first = CombatHitFeedbackUtility.ShakeOffset(t, 0.15f, 0.04f, 40f);
                Vector2 second = CombatHitFeedbackUtility.ShakeOffset(t, 0.15f, 0.04f, 40f);

                Assert.That(first, Is.EqualTo(second));
                Assert.That(first.magnitude, Is.LessThanOrEqualTo(0.04f + 1e-6f));
            }

            Assert.That(CombatHitFeedbackUtility.ShakeOffset(0.15f, 0.15f, 0.04f, 40f), Is.EqualTo(Vector2.zero));
            Assert.That(CombatHitFeedbackUtility.ShakeOffset(1f, 0.15f, 0.04f, 40f), Is.EqualTo(Vector2.zero));
            Assert.That(CombatHitFeedbackUtility.ShakeOffset(0.05f, 0f, 0.04f, 40f), Is.EqualTo(Vector2.zero));
            Assert.That(CombatHitFeedbackUtility.ShakeOffset(0.05f, 0.15f, 0.04f, 40f).sqrMagnitude, Is.GreaterThan(0f));
        }
    }
}
