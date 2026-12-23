namespace ProjectCore.GameCore
{
    public static class CombatHitReactionErrors
    {
        public const string MissingConfig = "Combat hit reaction config is missing.";
        public const string InvalidTickDelta = "Tick delta must be a positive finite number.";
        public const string HitstunMustBePositive = "Hitstun duration must be a positive finite number of seconds.";
        public const string HitstopMustBeNonNegative = "Hitstop duration must be a nonnegative finite number of seconds.";
        public const string ProtectionMustBeNonNegative = "Hitstun protection must be a nonnegative finite number of seconds.";
        public const string DurationExceedsTickRange = "Duration exceeds the tick range.";
        public const string MissingFeedbackConfig = "Combat hit feedback config is missing.";
        public const string FeedbackValueMustBeNonNegative = "Hit feedback durations and amplitude must be nonnegative finite numbers.";
        public const string ShakeFrequencyMustBePositive = "Shake frequency must be positive when shake duration is set.";
    }
}
