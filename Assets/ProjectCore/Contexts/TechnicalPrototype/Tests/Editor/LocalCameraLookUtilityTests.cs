using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class LocalCameraLookUtilityTests
    {
        [TestCase(0f, 0f)]
        [TestCase(1f, 0f)]
        [TestCase(1.7f, 0.3f)]
        [TestCase(2.4f, 0.6f)]
        [TestCase(3.4f, 0.6f)]
        public void ShiftGrowsBetweenTheDeadZoneAndTheFullDistance(float distance, float expected)
        {
            Vector2 way = new Vector2(-0.6f, 0.8f);

            Vector2 shift = LocalCameraLookUtility.GetPointShift(way * distance, 1f, 3f, 0.6f);

            Assert.That(Vector2.Distance(shift, way * expected), Is.LessThan(0.0001f), shift.ToString("F4"));
        }

        [TestCase(1f, 1f, 0.6f)]
        [TestCase(3f, 1f, 0.6f)]
        [TestCase(1f, 1.2f, 0.6f)]
        [TestCase(0f, 0f, 0.6f)]
        [TestCase(1f, 3f, 5f)]
        [TestCase(1f, 3f, 0f)]
        public void DegenerateSettingsGiveAFiniteShiftNotAboveTheMaximum(
            float deadZone, float fullDistance, float maxShift)
        {
            foreach (float distance in new[] { 0f, 0.5f, 1f, 1.0001f, 2f, 10f })
            {
                float length = LocalCameraLookUtility
                    .GetPointShift(Vector2.right * distance, deadZone, fullDistance, maxShift).magnitude;

                Assert.That(float.IsFinite(length), Is.True, $"distance {distance}");
                Assert.That(length, Is.LessThanOrEqualTo(maxShift + 0.0001f), $"distance {distance}");
            }
        }
    }
}
