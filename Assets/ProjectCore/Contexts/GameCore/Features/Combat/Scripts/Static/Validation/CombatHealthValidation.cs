using System;

namespace ProjectCore.GameCore
{
    public static class CombatHealthValidation
    {
        public static void Validate(CombatHealthConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (config.MaxHealth <= 0)
                throw new ArgumentException($"Health config '{config.name}' must have positive max health.", nameof(config));
            if (!(config.DeathSeconds >= 0f) || float.IsInfinity(config.DeathSeconds))
                throw new ArgumentException($"Health config '{config.name}' must have a nonnegative death time.", nameof(config));
        }

        /// <summary>Death duration in ticks, rounded up like the action timings.</summary>
        public static int CompileDeathTicks(CombatHealthConfig config, float tickDeltaSeconds)
        {
            Validate(config);
            if (float.IsNaN(tickDeltaSeconds) || float.IsInfinity(tickDeltaSeconds) || tickDeltaSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(tickDeltaSeconds), CombatHitReactionErrors.InvalidTickDelta);

            double ticks = Math.Ceiling((double)config.DeathSeconds / tickDeltaSeconds);
            if (ticks > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(config), CombatHitReactionErrors.DurationExceedsTickRange);
            return (int)ticks;
        }
    }
}
