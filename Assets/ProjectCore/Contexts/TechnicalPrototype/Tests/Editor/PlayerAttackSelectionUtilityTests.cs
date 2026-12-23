using System;
using NUnit.Framework;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerAttackSelectionUtilityTests
    {
        [TestCase(1, 0, 0)]
        [TestCase(2, 0, 1)]
        [TestCase(2, 1, 0)]
        [TestCase(3, 0, 1)]
        [TestCase(3, 1, 2)]
        [TestCase(3, 2, 0)]
        public void NextCyclesThroughTheSlots(int count, int current, int expected)
        {
            Assert.That(PlayerAttackSelectionUtility.Next(current, count), Is.EqualTo(expected));
        }

        [Test]
        public void NextRejectsEmptySet()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PlayerAttackSelectionUtility.Next(0, 0));
        }

        [TestCase(PlayerEntityState.Idle, true)]
        [TestCase(PlayerEntityState.Locomotion, true)]
        [TestCase(PlayerEntityState.Dodge, true)]
        [TestCase(PlayerEntityState.Attack, false)]
        [TestCase(PlayerEntityState.Dead, false)]
        public void CanChangeOnlyOutsideAttackAndDead(PlayerEntityState state, bool expected)
        {
            Assert.That(PlayerAttackSelectionUtility.CanChange(state), Is.EqualTo(expected));
        }
    }
}
