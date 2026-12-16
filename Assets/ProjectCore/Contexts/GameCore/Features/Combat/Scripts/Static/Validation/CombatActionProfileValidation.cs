using System;

namespace ProjectCore.GameCore
{
    public static class CombatActionProfileValidation
    {
        public static ActionTimingData CompileTiming(CombatActionProfileConfig config, float tickDeltaSeconds)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (config.ActionId == 0)
                throw new ArgumentException(
                    $"Action profile '{config.name}' must have a nonzero gameplay ID.", nameof(config));

            if (config.Damage < 1 || config.Damage > byte.MaxValue)
                throw new ArgumentException($"Action profile '{config.name}' damage must be within 1..255.", nameof(config));
            CombatShapeValidation.ValidateSettings(config.Hitbox);

            return ActionTimingValidation.Compile(config.PreparationSeconds, config.ActiveSeconds,
                config.RecoverySeconds, tickDeltaSeconds, config.ComboWindowStartSeconds, config.ComboWindowEndSeconds);
        }
    }
}
