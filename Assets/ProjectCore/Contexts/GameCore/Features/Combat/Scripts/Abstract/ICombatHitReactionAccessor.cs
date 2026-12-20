namespace ProjectCore.GameCore
{
    public interface ICombatHitReactionAccessor
    {
        CombatHitReactionStateModel CombatHitReaction { get; }

        bool IsHitstunActive { get; }

        int HitstunRemainingTicks { get; }
    }
}
