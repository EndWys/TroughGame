using System;
using NUnit.Framework;

namespace ProjectCore.GameCore
{
    public sealed class ActionTimingTests
    {
        private const float TickDelta = 1f / 60f;

        [TestCase(-1, ActionPhase.None, false, false)]
        [TestCase(0, ActionPhase.Preparation, false, false)]
        [TestCase(1, ActionPhase.Preparation, false, false)]
        [TestCase(2, ActionPhase.Active, false, false)]
        [TestCase(4, ActionPhase.Active, false, false)]
        [TestCase(5, ActionPhase.Recovery, false, false)]
        [TestCase(6, ActionPhase.Recovery, false, true)]
        [TestCase(8, ActionPhase.Recovery, false, true)]
        [TestCase(9, ActionPhase.Recovery, false, false)]
        [TestCase(10, ActionPhase.None, true, false)]
        public void PhaseAndWindowBoundariesFollowElapsedTicks(
            int elapsed, ActionPhase phase, bool isComplete, bool isWindowOpen)
        {
            ActionPhaseSnapshotData snapshot = new ActionTimingData(2, 3, 5, 1, 4).Evaluate(elapsed);

            Assert.That(snapshot.Phase, Is.EqualTo(phase));
            Assert.That(snapshot.IsComplete, Is.EqualTo(isComplete));
            Assert.That(snapshot.IsRecoveryCancelWindowOpen, Is.EqualTo(isWindowOpen));
        }

        [Test]
        public void DodgeAndAttackSecondsCompileToTicks()
        {
            ActionTimingData dodge = ActionTimingValidation.Compile(0.03f, 0.2f, 0.1f, TickDelta);
            ActionTimingData attack = ActionTimingValidation.Compile(0.2f, 0.1f, 0.3f, TickDelta, 0.15f, 0.25f);

            Assert.That(new[] { dodge.PreparationTicks, dodge.ActiveTicks, dodge.RecoveryTicks },
                Is.EqualTo(new[] { 2, 12, 6 }));
            Assert.That(new[] { attack.PreparationTicks, attack.ActiveTicks, attack.RecoveryTicks },
                Is.EqualTo(new[] { 12, 6, 18 }));
            Assert.That(attack.ActiveEndTicks + attack.RecoveryCancelWindowStartTicks, Is.EqualTo(27));
            Assert.That(attack.ActiveEndTicks + attack.RecoveryCancelWindowEndTicks, Is.EqualTo(33));
        }

        [TestCase(0f, 0.1f, 0.3f, 0f, 0f)]
        [TestCase(0.2f, -0.1f, 0.3f, 0f, 0f)]
        [TestCase(0.2f, 0.1f, float.NaN, 0f, 0f)]
        [TestCase(0.2f, 0.1f, 0.3f, 0.2f, 0.1f)]
        [TestCase(0.2f, 0.1f, 0.3f, 0f, 0.4f)]
        [TestCase(0.2f, 0.1f, 0.3f, 0.001f, 0.002f)]
        public void InvalidAuthoredTimingsAreRejected(
            float preparation, float active, float recovery, float windowStart, float windowEnd)
        {
            Assert.That(() => ActionTimingValidation.Compile(preparation, active, recovery, TickDelta,
                windowStart, windowEnd), Throws.InstanceOf<ArgumentException>());
        }
    }
}
