using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.GameCore
{
    public sealed class CombatAnimationValidationTests
    {
        private static CombatAnimationClipData Clip(ushort id = 1, int index = 1, int p = 2, int a = 2, int r = 2) =>
            new(id, index, p, a, r);

        [Test]
        public void ValidDataIsAccepted()
        {
            Assert.DoesNotThrow(() => CombatAnimationValidation.Validate(
                new[] { Clip(1, 1), Clip(2, 2, 2, 4, 2) }, 2, 5, 0.75f));
        }

        [Test]
        public void ZeroFramesInAnyPhaseAreRejected()
        {
            Assert.Throws<ArgumentException>(() => CombatAnimationValidation.Validate(new[] { Clip(p: 0) }, 2, 5, 0.75f));
            Assert.Throws<ArgumentException>(() => CombatAnimationValidation.Validate(new[] { Clip(a: 0) }, 2, 5, 0.75f));
            Assert.Throws<ArgumentException>(() => CombatAnimationValidation.Validate(new[] { Clip(r: 0) }, 2, 5, 0.75f));
        }

        [Test]
        public void ZeroOrDuplicateActionIdAreRejected()
        {
            Assert.Throws<ArgumentException>(() => CombatAnimationValidation.Validate(new[] { Clip(0) }, 2, 5, 0.75f));
            Assert.Throws<ArgumentException>(() => CombatAnimationValidation.Validate(
                new[] { Clip(1, 1), Clip(1, 2) }, 2, 5, 0.75f));
        }

        [Test]
        public void NonPositiveOrDuplicateClipIndexAreRejected()
        {
            Assert.Throws<ArgumentException>(() => CombatAnimationValidation.Validate(new[] { Clip(1, 0) }, 2, 5, 0.75f));
            Assert.Throws<ArgumentException>(() => CombatAnimationValidation.Validate(
                new[] { Clip(1, 1), Clip(2, 1) }, 2, 5, 0.75f));
        }

        [TestCase(0, 5, 0.75f)]
        [TestCase(2, 0, 0.75f)]
        [TestCase(2, 5, 0f)]
        [TestCase(2, 5, 1.01f)]
        [TestCase(2, 5, float.NaN)]
        public void InvalidHitDeathAndPortionAreRejected(int hit, int death, float portion)
        {
            Assert.Throws<ArgumentException>(() => CombatAnimationValidation.Validate(new[] { Clip() }, hit, death, portion));
        }

        [Test]
        public void MissingConfigIsRejected()
        {
            Assert.Throws<ArgumentNullException>(() => CombatAnimationValidation.Validate((CombatAnimationConfig)null));
        }

        [Test]
        public void ConfigLookupFindsClipByActionIdAndIgnoresZero()
        {
            var config = ScriptableObject.CreateInstance<CombatAnimationConfig>();
            try
            {
                typeof(CombatAnimationConfig).GetField("_actionClips", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(config, new[] { Clip(1, 1), Clip(100, 2) });

                Assert.That(config.TryGetClip(100, out CombatAnimationClipData clip), Is.True);
                Assert.That(clip.AnimatorClipIndex, Is.EqualTo(2));
                Assert.That(config.TryGetClip(0, out _), Is.False);
                Assert.That(config.TryGetClip(7, out _), Is.False);
                Assert.DoesNotThrow(() => CombatAnimationValidation.Validate(config));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [TestCase(1f, 60)]
        [TestCase(0.5f, 30)]
        [TestCase(0f, 0)]
        public void DeathSecondsCompileToTicks(float seconds, int ticks)
        {
            var config = ScriptableObject.CreateInstance<CombatHealthConfig>();
            try
            {
                typeof(CombatHealthConfig).GetField("_deathSeconds", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(config, seconds);
                Assert.That(CombatHealthValidation.CompileDeathTicks(config, 1f / 60f), Is.EqualTo(ticks));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }
    }
}
