using System;

namespace ProjectCore.GameCore
{
    public static class CombatActionProfileValidation
    {
        public static ActionTimingData CompileTiming(CombatActionProfileConfig config, float tickDeltaSeconds)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (config.ActionId == 0)
                throw new ArgumentException(CombatActionProfileErrors.ZeroActionId(config.name), nameof(config));

            if (config.Damage < 1 || config.Damage > byte.MaxValue)
                throw new ArgumentException(CombatActionProfileErrors.DamageOutOfRange(config.name), nameof(config));
            CombatShapeValidation.ValidateSettings(config.Hitbox);
            // The probe compiles the impact on a hit; compiling it here reports a wrong value at startup.
            CombatHitReactionValidation.CompileImpact(config, tickDeltaSeconds);

            return ActionTimingValidation.Compile(config.PreparationSeconds, config.ActiveSeconds,
                config.RecoverySeconds, tickDeltaSeconds, config.ComboWindowStartSeconds, config.ComboWindowEndSeconds);
        }
    }
}
