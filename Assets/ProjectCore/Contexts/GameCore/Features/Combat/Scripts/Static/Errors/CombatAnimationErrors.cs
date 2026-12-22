namespace ProjectCore.GameCore
{
    public static class CombatAnimationErrors
    {
        public const string MissingConfig = "Combat animation config is missing.";
        public const string ActionIdMustBeNonZero = "Combat animation clip action id must be nonzero.";
        public const string ActionIdMustBeUnique = "Combat animation clip action ids must be unique.";
        public const string ClipIndexMustBePositive = "Combat animation clip index must be positive.";
        public const string ClipIndexMustBeUnique = "Combat animation clip indices must be unique.";
        public const string PhaseNeedsFrames = "Every combat animation phase needs at least one frame.";
        public const string HitFramesMustBePositive = "Hit frame count must be positive.";
        public const string DeathFramesMustBePositive = "Death frame count must be positive.";
        public const string DeathPortionOutOfRange = "Death clip portion must be in (0; 1].";
        public const string InvalidTimeInput = "Animation duration and frame count must be positive and the portion within (0; 1].";
    }
}
