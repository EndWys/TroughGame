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
    }
}
