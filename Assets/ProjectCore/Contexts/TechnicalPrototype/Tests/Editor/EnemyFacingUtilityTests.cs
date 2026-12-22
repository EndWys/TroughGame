using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyFacingUtilityTests
    {
        private static readonly Vector2 Fallback = new Vector2(-1f, -1f);

        [TestCase(1f, -1f, 1f, -1f)]
        [TestCase(-1f, -1f, -1f, -1f)]
        [TestCase(-1f, 1f, -1f, 1f)]
        [TestCase(1f, 1f, 1f, 1f)]
        [TestCase(0.3f, 0.9f, 1f, 1f)]
        public void QuadrantsSnapToTheNormalizedDiagonal(float x, float y, float expectedX, float expectedY)
        {
            Vector2 result = EnemyFacingUtility.ToDiagonal(new Vector2(x, y), Fallback, 0.1f);
            Assert.That(result, Is.EqualTo(new Vector2(expectedX, expectedY).normalized));
        }

        [Test]
        public void AxisBelowTheThresholdKeepsTheFallbackSign()
        {
            Assert.That(EnemyFacingUtility.ToDiagonal(new Vector2(0.05f, 1f), Fallback, 0.1f),
                Is.EqualTo(new Vector2(-1f, 1f).normalized));
            Assert.That(EnemyFacingUtility.ToDiagonal(Vector2.zero, Fallback, 0.1f),
                Is.EqualTo(Fallback.normalized));
        }
    }
}
