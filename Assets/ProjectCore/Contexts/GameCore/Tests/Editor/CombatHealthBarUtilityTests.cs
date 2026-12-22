using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.GameCore
{
    public sealed class CombatHealthBarUtilityTests
    {
        [TestCase(100, 100, 1f)]
        [TestCase(95, 100, 0.95f)]
        [TestCase(40, 50, 0.8f)]
        [TestCase(0, 100, 0f)]
        [TestCase(150, 100, 1f)]
        [TestCase(-5, 100, 0f)]
        [TestCase(10, 0, 0f)]
        [TestCase(10, -1, 0f)]
        public void FractionIsClampedAndSafe(int health, int max, float expected)
        {
            Assert.That(CombatHealthBarUtility.Fraction(health, max), Is.EqualTo(expected).Within(0.0001f));
        }

        [Test]
        public void FullFractionKeepsTheFullLayout()
        {
            var fullScale = new Vector3(0.6f, 0.07f, 1f);
            var fullPosition = new Vector3(0f, 0.01f, -0.5f);

            CombatHealthBarUtility.LayoutFill(1f, fullScale, fullPosition, out Vector3 scale, out Vector3 position);

            Assert.That(scale, Is.EqualTo(fullScale));
            Assert.That(position, Is.EqualTo(fullPosition));
        }

        [Test]
        public void HalfFractionKeepsTheLeftEdge()
        {
            var fullScale = new Vector3(0.6f, 0.07f, 1f);
            var fullPosition = new Vector3(0.1f, 0.01f, -0.5f);

            CombatHealthBarUtility.LayoutFill(0.5f, fullScale, fullPosition, out Vector3 scale, out Vector3 position);

            Assert.That(scale.x, Is.EqualTo(0.3f).Within(0.0001f));
            Assert.That(position.x - scale.x / 2f, Is.EqualTo(fullPosition.x - fullScale.x / 2f).Within(0.0001f));
            Assert.That(scale.y, Is.EqualTo(fullScale.y));
            Assert.That(scale.z, Is.EqualTo(fullScale.z));
            Assert.That(position.y, Is.EqualTo(fullPosition.y));
            Assert.That(position.z, Is.EqualTo(fullPosition.z));
        }

        [Test]
        public void ZeroFractionHasZeroWidth()
        {
            CombatHealthBarUtility.LayoutFill(0f, new Vector3(0.6f, 0.07f, 1f), Vector3.zero, out Vector3 scale, out _);

            Assert.That(scale.x, Is.EqualTo(0f));
        }
    }
}
