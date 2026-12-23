namespace ProjectCore.GameCore
{
    public interface ICombatHitReactionMutator : ICombatHitReactionAccessor
    {
        void SetCombatHitReaction(CombatHitReactionStateModel state);
    }
}
