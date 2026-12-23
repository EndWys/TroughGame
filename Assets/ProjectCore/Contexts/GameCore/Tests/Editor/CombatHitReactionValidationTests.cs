using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.GameCore
{
    public sealed class CombatHitReactionValidationTests
    {
        private const float Dt = 1f / 60f;

        [TestCase(0.25f, 1f, 15, 60)]
        [TestCase(0.40f, 0.20f, 24, 12)]
        [TestCase(0.25f, 0f, 15, 0)]
        public void SecondsCompileToTicksAtSixtyHertz(float stun, float protection, int stunTicks, int protectionTicks)
        {
            CombatHitReactionConfig config = Create(stun, protection);
            try
            {
                CombatHitReactionTimingData timing = CombatHitReactionValidation.CompileTiming(config, Dt);

                Assert.That(timing.HitstunTicks, Is.EqualTo(stunTicks));
                Assert.That(timing.ProtectionTicks, Is.EqualTo(protectionTicks));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [TestCase(0f, 1f)]
        [TestCase(-0.1f, 1f)]
        [TestCase(float.NaN, 1f)]
        [TestCase(float.PositiveInfinity, 1f)]
        [TestCase(0.25f, -1f)]
        [TestCase(0.25f, float.NaN)]
        [TestCase(0.25f, float.PositiveInfinity)]
        public void InvalidHitReactionValuesAreRejected(float stun, float protection)
        {
            CombatHitReactionConfig config = Create(stun, protection);
            try
            {
                Assert.Throws<ArgumentException>(() => CombatHitReactionValidation.CompileTiming(config, Dt));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void MissingConfigAndInvalidTickDeltaAreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => CombatHitReactionValidation.CompileTiming(null, Dt));
            CombatHitReactionConfig config = Create(0.25f, 1f);
            try
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => CombatHitReactionValidation.CompileTiming(config, 0f));
                Assert.Throws<ArgumentOutOfRangeException>(() => CombatHitReactionValidation.CompileTiming(config, float.NaN));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void FeedbackConfigValidation()
        {
            CombatHitFeedbackConfig config = CreateFeedback(0.08f, 0.12f, 0.15f, 0.04f, 40f);
            try
            {
                Assert.DoesNotThrow(() => CombatHitReactionValidation.Validate(config));
                Assert.Throws<ArgumentNullException>(() => CombatHitReactionValidation.Validate(null));

                Set(config, "_shakeFrequencyHz", 0f);
                Assert.Throws<ArgumentException>(() => CombatHitReactionValidation.Validate(config));

                Set(config, "_shakeSeconds", 0f);
                Assert.DoesNotThrow(() => CombatHitReactionValidation.Validate(config));

                Set(config, "_hitstopSeconds", -1f);
                Assert.Throws<ArgumentException>(() => CombatHitReactionValidation.Validate(config));

                Set(config, "_hitstopSeconds", float.NaN);
                Assert.Throws<ArgumentException>(() => CombatHitReactionValidation.Validate(config));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        private static CombatHitReactionConfig Create(float stun, float protection)
        {
            var config = ScriptableObject.CreateInstance<CombatHitReactionConfig>();
            config.name = "TestHitReaction";
            Set(config, "_hitstunSeconds", stun);
            Set(config, "_hitstunProtectionSeconds", protection);
            return config;
        }

        private static CombatHitFeedbackConfig CreateFeedback(
            float hitstop, float flash, float shake, float amplitude, float frequency)
        {
            var config = ScriptableObject.CreateInstance<CombatHitFeedbackConfig>();
            Set(config, "_hitstopSeconds", hitstop);
            Set(config, "_flashSeconds", flash);
            Set(config, "_shakeSeconds", shake);
            Set(config, "_shakeAmplitude", amplitude);
            Set(config, "_shakeFrequencyHz", frequency);
            return config;
        }

        private static void Set(object target, string field, float value)
        {
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }
    }
}
