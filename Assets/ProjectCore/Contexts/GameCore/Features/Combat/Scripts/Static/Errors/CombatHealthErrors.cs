namespace ProjectCore.GameCore
{
    public static class CombatHealthErrors
    {
        public static string NonPositiveMaxHealth(string configName) => $"Health config '{configName}' must have positive max health.";
        public static string InvalidDeathTime(string configName) => $"Health config '{configName}' must have a nonnegative death time.";
    }
}
