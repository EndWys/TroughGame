namespace ProjectCore.TechnicalPrototype
{
    public static class MatchErrors
    {
        public const string MissingSpawnConfig = "Match enemy spawn config must be configured.";
        public const string NegativeFirstSpawnDelay = "Match first spawn delay must be non-negative.";
        public const string NonPositiveSpawnInterval = "Match spawn interval must be positive.";
        public const string NegativeDashPeriod = "Match Dash Enemy period must be non-negative.";
        public const string NegativeAliveLimit = "Match alive enemy limit must be non-negative.";
    }
}
