using System;

namespace ProjectCore.TechnicalPrototype
{
    public static class MatchValidation
    {
        public static void ValidateEnemySpawnConfig(MatchEnemySpawnConfig config)
        {
            if (config == null)
            {
                throw new InvalidOperationException(MatchErrors.MissingSpawnConfig);
            }

            if (!IsFinite(config.FirstSpawnDelaySeconds) || config.FirstSpawnDelaySeconds < 0f)
            {
                throw new InvalidOperationException(MatchErrors.NegativeFirstSpawnDelay);
            }

            if (!IsFinite(config.SpawnIntervalSeconds) || config.SpawnIntervalSeconds <= 0f)
            {
                throw new InvalidOperationException(MatchErrors.NonPositiveSpawnInterval);
            }

            if (config.DashEnemyEveryNth < 0)
            {
                throw new InvalidOperationException(MatchErrors.NegativeDashPeriod);
            }

            if (config.MaxAliveEnemies < 0)
            {
                throw new InvalidOperationException(MatchErrors.NegativeAliveLimit);
            }
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
