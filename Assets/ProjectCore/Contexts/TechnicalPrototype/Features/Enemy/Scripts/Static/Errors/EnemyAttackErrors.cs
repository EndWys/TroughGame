namespace ProjectCore.TechnicalPrototype
{
    public static class EnemyAttackErrors
    {
        public static string InvalidTriggerDistance(string configName) => $"Short attack config '{configName}' must have a positive trigger distance.";
        public static string ShortAttackCooldownTooShort(string configName) => $"Short attack config '{configName}' cooldown must not be shorter than the action.";
        public static string ActiveDiffersFromFlight(string profileName, int activeTicks, string dashName, int flightTicks) =>
            $"Dash attack '{profileName}' Active ({activeTicks} ticks) must equal the flight of '{dashName}' ({flightTicks} ticks).";
        public static string HitboxSmallerThanDashStep(string profileName, string dashName) =>
            $"Dash attack '{profileName}' hitbox diameter must cover the dash step of '{dashName}'.";
        public static string DashCooldownTooShort(string dashName) => $"Dash '{dashName}' cooldown must not be shorter than the attack action.";
        public static string MissingProfile(string owner) => $"Enemy attack of '{owner}' requires an action profile.";
        public static string HitboxMustBeCircle(string profileName) => $"Enemy attack profile '{profileName}' must use a circle hitbox.";
        public static string RecoveryCancelWindowNotAllowed(string profileName) => $"Enemy attack profile '{profileName}' must not define a recovery cancel window.";
    }
}
