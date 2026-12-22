using System;

namespace ProjectCore.TechnicalPrototype
{
    public static class MatchValidation
    {
        public static void ValidateEnemySpawnConfig(MatchEnemySpawnConfig config)
        {
            if (config == null)
            {
                throw new InvalidOperationException("Match enemy spawn config must be configured.");
            }

            if (!IsFinite(config.FirstSpawnDelaySeconds) || config.FirstSpawnDelaySeconds < 0f)
            {
                throw new InvalidOperationException("Match first spawn delay must be non-negative.");
            }

            if (!IsFinite(config.SpawnIntervalSeconds) || config.SpawnIntervalSeconds <= 0f)
            {
                throw new InvalidOperationException("Match spawn interval must be positive.");
            }

            if (config.DashEnemyEveryNth < 0)
            {
                throw new InvalidOperationException("Match Dash Enemy period must be non-negative.");
            }

            if (config.MaxAliveEnemies < 0)
            {
                throw new InvalidOperationException("Match alive enemy limit must be non-negative.");
            }
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
