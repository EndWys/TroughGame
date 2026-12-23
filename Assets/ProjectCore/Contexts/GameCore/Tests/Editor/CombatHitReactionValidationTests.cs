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

        [TestCase(0.4f, 0.08f, 24, 5)]
        [TestCase(0.5f, 0.12f, 30, 8)]
        [TestCase(0.25f, 0f, 15, 0)]
        public void ImpactOfAnAttackCompilesToTicks(float stun, float hitstop, int stunTicks, int hitstopTicks)
        {
            CombatActionProfileConfig profile = CreateProfile(stun, hitstop);
            try
            {
                CombatHitImpactData impact = CombatHitReactionValidation.CompileImpact(profile, Dt);

                Assert.That(impact.HitstunTicks, Is.EqualTo(stunTicks));
                Assert.That(impact.HitstopTicks, Is.EqualTo(hitstopTicks));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [TestCase(0f, 0.08f)]
        [TestCase(float.NaN, 0.08f)]
        [TestCase(0.25f, -0.01f)]
        [TestCase(0.25f, float.PositiveInfinity)]
        public void InvalidImpactIsRejectedWithTheActionProfile(float stun, float hitstop)
        {
            CombatActionProfileConfig profile = CreateProfile(stun, hitstop);
            try
            {
                Assert.Throws<ArgumentException>(() => CombatHitReactionValidation.CompileImpact(profile, Dt));
                Assert.Throws<ArgumentException>(() => CombatActionProfileValidation.CompileTiming(profile, Dt));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void FeedbackConfigValidation()
        {
            CombatHitFeedbackConfig config = CreateFeedback(0.12f, 0.15f, 0.04f, 40f);
            try
            {
                Assert.DoesNotThrow(() => CombatHitReactionValidation.Validate(config));
                Assert.Throws<ArgumentNullException>(() => CombatHitReactionValidation.Validate(null));

                Set(config, "_shakeFrequencyHz", 0f);
                Assert.Throws<ArgumentException>(() => CombatHitReactionValidation.Validate(config));

                Set(config, "_shakeSeconds", 0f);
                Assert.DoesNotThrow(() => CombatHitReactionValidation.Validate(config));

                Set(config, "_flashSeconds", -1f);
                Assert.Throws<ArgumentException>(() => CombatHitReactionValidation.Validate(config));

                Set(config, "_flashSeconds", float.NaN);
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

        private static CombatActionProfileConfig CreateProfile(float stun, float hitstop)
        {
            var profile = ScriptableObject.CreateInstance<CombatActionProfileConfig>();
            typeof(CombatActionProfileConfig).GetField("_actionId", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(profile, (ushort)1);
            Set(profile, "_hitstunSeconds", stun);
            Set(profile, "_hitstopSeconds", hitstop);
            return profile;
        }

        private static CombatHitFeedbackConfig CreateFeedback(
            float flash, float shake, float amplitude, float frequency)
        {
            var config = ScriptableObject.CreateInstance<CombatHitFeedbackConfig>();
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
