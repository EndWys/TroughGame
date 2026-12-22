using NUnit.Framework;

namespace ProjectCore.GameCore
{
    public sealed class CombatAnimationTimeUtilityTests
    {
        // Sword: Preparation 12, Active 6, Recovery 18 ticks; 2/2/2 frames.
        private static readonly ActionTimingData Sword = new(12, 6, 18);
        private static readonly CombatAnimationClipData SwordClip = new(1, 1, 2, 2, 2);

        // Spin: 15/9/21 ticks; 2/4/2 frames.
        private static readonly ActionTimingData Spin = new(15, 9, 21);
        private static readonly CombatAnimationClipData SpinClip = new(2, 2, 2, 4, 2);

        [TestCase(0f, 0)]
        [TestCase(5f, 0)]
        [TestCase(6f, 1)]
        [TestCase(11f, 1)]
        [TestCase(12f, 2)]
        [TestCase(14f, 2)]
        [TestCase(15f, 3)]
        [TestCase(17f, 3)]
        [TestCase(18f, 4)]
        [TestCase(26f, 4)]
        [TestCase(27f, 5)]
        [TestCase(35f, 5)]
        public void SwordFramesChangeExactlyOnPhaseAndFrameBounds(float elapsed, int frame)
        {
            Assert.That(CombatAnimationTimeUtility.EvaluateActionTime(Sword, elapsed, SwordClip),
                Is.EqualTo((frame + 0.5f) / 6f).Within(1e-6f));
        }

        [Test]
        public void TimeBeforeStartAndAfterEndClampsToFirstAndLastFrame()
        {
            Assert.That(CombatAnimationTimeUtility.EvaluateActionTime(Sword, -10f, SwordClip),
                Is.EqualTo(0.5f / 6f).Within(1e-6f));
            Assert.That(CombatAnimationTimeUtility.EvaluateActionTime(Sword, 500f, SwordClip),
                Is.EqualTo(5.5f / 6f).Within(1e-6f));
        }

        [Test]
        public void FractionalElapsedInsideATickGivesTheSameFrameAsItsTick()
        {
            for (int tick = 0; tick < Sword.TotalTicks; tick++)
            {
                float whole = CombatAnimationTimeUtility.EvaluateActionTime(Sword, tick, SwordClip);
                Assert.That(CombatAnimationTimeUtility.EvaluateActionTime(Sword, tick + 0.99f, SwordClip), Is.EqualTo(whole));
            }
        }

        [Test]
        public void SpinActiveFramesAreSpreadOverTheActivePhase()
        {
            // Active is ticks 15..23, four frames: frame length 2.25 ticks, so ticks 15..23 fall on frames 0,0,0,1,1,2,2,3,3.
            float[] expectedFrames = { 2, 2, 2, 3, 3, 4, 4, 5, 5 };
            for (int i = 0; i < 9; i++)
            {
                Assert.That(CombatAnimationTimeUtility.EvaluateActionTime(Spin, 15 + i, SpinClip),
                    Is.EqualTo((expectedFrames[i] + 0.5f) / 8f).Within(1e-6f), $"active tick {i}");
            }
        }

        [Test]
        public void FramesNeverDecreaseAndReachEveryFrame()
        {
            float previous = -1f;
            var seen = new System.Collections.Generic.HashSet<int>();
            for (float elapsed = 0f; elapsed < Spin.TotalTicks; elapsed += 0.25f)
            {
                float time = CombatAnimationTimeUtility.EvaluateActionTime(Spin, elapsed, SpinClip);
                Assert.That(time, Is.GreaterThanOrEqualTo(previous));
                previous = time;
                seen.Add((int)(time * 8f));
            }

            Assert.That(seen.Count, Is.EqualTo(8));
        }

        [Test]
        public void DeathFramesSpreadOverThePortionThenHoldTheLastFrame()
        {
            // 60 ticks, 5 frames over 75 percent (45 ticks): 9 ticks per frame, the last frame is held from tick 36.
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(0f, 60, 5, 0.75f), Is.EqualTo(0.1f).Within(1e-6f));
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(8f, 60, 5, 0.75f), Is.EqualTo(0.1f).Within(1e-6f));
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(9f, 60, 5, 0.75f), Is.EqualTo(0.3f).Within(1e-6f));
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(35f, 60, 5, 0.75f), Is.EqualTo(0.7f).Within(1e-6f));
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(36f, 60, 5, 0.75f), Is.EqualTo(0.9f).Within(1e-6f));
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(59f, 60, 5, 0.75f), Is.EqualTo(0.9f).Within(1e-6f));
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(500f, 60, 5, 0.75f), Is.EqualTo(0.9f).Within(1e-6f));
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(-3f, 60, 5, 0.75f), Is.EqualTo(0.1f).Within(1e-6f));
        }

        [Test]
        public void HitstunSwitchesFramesAtHalfOfItsTicks()
        {
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(11f, 24, 2, 1f), Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(CombatAnimationTimeUtility.EvaluateProgressTime(12f, 24, 2, 1f), Is.EqualTo(0.75f).Within(1e-6f));
        }

        [TestCase(0, 2, 1f)]
        [TestCase(24, 0, 1f)]
        [TestCase(24, 2, 0f)]
        [TestCase(24, 2, 1.5f)]
        public void InvalidProgressInputIsRejected(int duration, int frames, float portion)
        {
            Assert.Throws<System.ArgumentException>(
                () => CombatAnimationTimeUtility.EvaluateProgressTime(1f, duration, frames, portion));
        }
    }
}
