using NUnit.Framework;

namespace ProjectCore.GameCore
{
    public sealed class CombatAnimationClockUtilityTests
    {
        private const uint Execution = 7;
        private const ushort ActionId = 1;

        // Sword: Preparation 12, Active 6, Recovery 18 ticks; 2/2/2 frames.
        private static readonly ActionTimingData Sword = new(12, 6, 18);
        private static readonly CombatAnimationClipData SwordClip = new(ActionId, 1, 2, 2, 2);

        private static CombatAnimationFrameData Render(
            CombatAnimationFrameData shown, float elapsed, bool hitstop = false, ushort actionId = ActionId,
            bool receivedHit = false) =>
            CombatAnimationClockUtility.Evaluate(shown, Execution, actionId, Sword, elapsed, hitstop, receivedHit, SwordClip);

        private static float Frame(int frame) => (frame + 0.5f) / 6f;

        [Test]
        public void LaterStartCorrectionDoesNotRewindTheShownFrame()
        {
            CombatAnimationFrameData shown = Render(default, 13f);

            // A later end tick of the state timer makes the elapsed ticks smaller.
            CombatAnimationFrameData corrected = Render(shown, 8f);

            Assert.That(corrected.ActionTime, Is.EqualTo(Frame(2)).Within(1e-6f));
            Assert.That(corrected.ActionPhase, Is.EqualTo(ActionPhase.Active));
            Assert.That(Render(corrected, 18f).ActionTime, Is.EqualTo(Frame(4)).Within(1e-6f));
        }

        [TestCase(0f, 0)]
        [TestCase(2f, 0)]
        [TestCase(7f, 1)]
        [TestCase(9.9f, 1)]
        public void LateHitstopEarlyInPreparationHoldsTheShownFrame(float elapsed, int frame)
        {
            CombatAnimationFrameData shown = Render(default, elapsed);

            CombatAnimationFrameData held = Render(shown, elapsed, true);

            Assert.That(held.IsHeldByHitstop, Is.True);
            Assert.That(held.ActionTime, Is.EqualTo(Frame(frame)).Within(1e-6f));
            Assert.That(held.ActionPhase, Is.EqualTo(ActionPhase.Preparation));
            // The time keeps running into the tolerance window, but the hold has already started.
            Assert.That(Render(held, 11f, true).ActionTime, Is.EqualTo(Frame(frame)).Within(1e-6f));
        }

        [TestCase(10f)]
        [TestCase(11.5f)]
        [TestCase(12.5f)]
        public void HitstopWithinTheToleranceHoldsTheContactFrame(float elapsed)
        {
            CombatAnimationFrameData shown = Render(default, 9f);

            CombatAnimationFrameData held = Render(shown, elapsed, true);

            Assert.That(held.IsHeldByHitstop, Is.True);
            Assert.That(held.ActionTime, Is.EqualTo(Frame(2)).Within(1e-6f));
            Assert.That(held.ActionPhase, Is.EqualTo(ActionPhase.Active));

            CombatAnimationFrameData stillHeld = Render(held, 19f, true);
            Assert.That(stillHeld.ActionTime, Is.EqualTo(Frame(2)).Within(1e-6f));

            CombatAnimationFrameData released = Render(stillHeld, 19f);
            Assert.That(released.IsHeldByHitstop, Is.False);
            Assert.That(released.ActionTime, Is.EqualTo(Frame(4)).Within(1e-6f));
        }

        [Test]
        public void HitstopDoesNotHoldTheFirstRenderOfAnExecution()
        {
            CombatAnimationFrameData first = Render(default, 1f, true);

            Assert.That(first.IsHeldByHitstop, Is.False);
            Assert.That(first.ActionTime, Is.EqualTo(Frame(0)).Within(1e-6f));
        }

        [Test]
        public void ReceivedHitKeepsTheShownPoseWithoutJumpingToContact()
        {
            CombatAnimationFrameData shown = Render(default, 7f);

            CombatAnimationFrameData held = Render(shown, 13f, receivedHit: true);

            Assert.That(held.IsHeldByHitstop, Is.False);
            Assert.That(held.ActionTime, Is.EqualTo(Frame(1)).Within(1e-6f));
            Assert.That(held.ActionPhase, Is.EqualTo(ActionPhase.Preparation));

            // The own hit of the same execution still shows contact, and the clip catches up after the hold.
            Assert.That(Render(held, 13f, true, receivedHit: true).ActionTime, Is.EqualTo(Frame(2)).Within(1e-6f));
            Assert.That(Render(held, 18f).ActionTime, Is.EqualTo(Frame(4)).Within(1e-6f));
        }

        [Test]
        public void ActionIdChangeUnderTheSameExecutionIdStartsOver()
        {
            CombatAnimationFrameData shown = Render(default, 20f);

            CombatAnimationFrameData other = Render(shown, 1f, true, 2);

            Assert.That(other.ActionId, Is.EqualTo(2));
            Assert.That(other.IsHeldByHitstop, Is.False);
            Assert.That(other.ActionTime, Is.EqualTo(Frame(0)).Within(1e-6f));
            Assert.That(other.ActionPhase, Is.EqualTo(ActionPhase.Preparation));
        }
    }
}
