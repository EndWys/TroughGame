namespace ProjectCore.TechnicalPrototype
{
    public static class EnemySpawnErrors
    {
        public const string NegativeDashInterval = "Dash enemy interval must not be negative.";
        public const string MissingSpawnPoints = "At least one enemy spawn point must be configured.";
        public const string NullSpawnPoint = "Enemy spawn points must not contain null references.";

        public static string WaveCountOutOfRange(int maxWaveCount) => $"Enemy wave count must be between 1 and {maxWaveCount}.";
        public static string MissingPrefab(string enemyName) => $"{enemyName} prefab must be configured.";
    }
}
