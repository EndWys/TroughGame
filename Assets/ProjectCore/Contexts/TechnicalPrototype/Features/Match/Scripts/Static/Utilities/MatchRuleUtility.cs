namespace ProjectCore.TechnicalPrototype
{
    public static class MatchRuleUtility
    {
        public static bool CanStart(MatchState state) => state == MatchState.Waiting;

        public static bool CanRestart(MatchState state) =>
            state == MatchState.Running || state == MatchState.Defeated;

        public static bool IsDefeated(int playerCount, int alivePlayerCount) =>
            playerCount > 0 && alivePlayerCount == 0;

        public static bool IsDashEnemySpawn(int spawnedCount, int everyNth) =>
            everyNth > 0 && (spawnedCount + 1) % everyNth == 0;
    }
}
