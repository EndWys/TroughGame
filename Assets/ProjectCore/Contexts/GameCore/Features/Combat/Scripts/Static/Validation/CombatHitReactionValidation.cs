using System;

namespace ProjectCore.GameCore
{
    public static class CombatHitReactionValidation
    {
        public static CombatHitReactionTimingData CompileTiming(CombatHitReactionConfig config, float tickDeltaSeconds)
        {
            if (config == null) throw new ArgumentNullException(nameof(config), CombatHitReactionErrors.MissingConfig);
            if (!IsFinite(tickDeltaSeconds) || tickDeltaSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(tickDeltaSeconds), CombatHitReactionErrors.InvalidTickDelta);
            if (!IsFinite(config.HitstunSeconds) || config.HitstunSeconds <= 0f)
                throw new ArgumentException(CombatHitReactionErrors.HitstunMustBePositive, nameof(config));
            if (!IsFinite(config.HitstunProtectionSeconds) || config.HitstunProtectionSeconds < 0f)
                throw new ArgumentException(CombatHitReactionErrors.ProtectionMustBeNonNegative, nameof(config));

            return new CombatHitReactionTimingData(
                Quantize(config.HitstunSeconds, tickDeltaSeconds),
                Quantize(config.HitstunProtectionSeconds, tickDeltaSeconds));
        }

        public static CombatHitImpactData CompileImpact(CombatActionProfileConfig profile, float tickDeltaSeconds)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (!IsFinite(tickDeltaSeconds) || tickDeltaSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(tickDeltaSeconds), CombatHitReactionErrors.InvalidTickDelta);
            if (!IsFinite(profile.HitstunSeconds) || profile.HitstunSeconds <= 0f)
                throw new ArgumentException(CombatHitReactionErrors.HitstunMustBePositive, nameof(profile));
            if (!IsNonNegative(profile.HitstopSeconds))
                throw new ArgumentException(CombatHitReactionErrors.HitstopMustBeNonNegative, nameof(profile));

            return new CombatHitImpactData(
                Quantize(profile.HitstunSeconds, tickDeltaSeconds),
                Quantize(profile.HitstopSeconds, tickDeltaSeconds));
        }

        public static void Validate(CombatHitFeedbackConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config), CombatHitReactionErrors.MissingFeedbackConfig);
            if (!IsNonNegative(config.FlashSeconds) || !IsNonNegative(config.ShakeSeconds) ||
                !IsNonNegative(config.ShakeAmplitude) || !IsNonNegative(config.ShakeFrequencyHz))
                throw new ArgumentException(CombatHitReactionErrors.FeedbackValueMustBeNonNegative, nameof(config));
            if (config.ShakeSeconds > 0f && config.ShakeFrequencyHz <= 0f)
                throw new ArgumentException(CombatHitReactionErrors.ShakeFrequencyMustBePositive, nameof(config));
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool IsNonNegative(float value) => IsFinite(value) && value >= 0f;

        private static int Quantize(float seconds, float tickDeltaSeconds)
        {
            double ticks = Math.Ceiling((double)seconds / tickDeltaSeconds);
            if (ticks > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(seconds), CombatHitReactionErrors.DurationExceedsTickRange);
            return (int)ticks;
        }
    }
}
