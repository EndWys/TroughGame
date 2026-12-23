namespace ProjectCore.GameCore
{
    public static class CombatActionProfileErrors
    {
        public static string ZeroActionId(string profileName) => $"Action profile '{profileName}' must have a nonzero gameplay ID.";
        public static string DamageOutOfRange(string profileName) => $"Action profile '{profileName}' damage must be within 1..255.";
    }
}
