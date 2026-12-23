namespace ProjectCore.TechnicalPrototype
{
    public interface IEnemyAttackStateMutator : IEnemyAttackStateAccessor
    {
        void BeginAttackTimeline(int totalTicks);

        void StartAttackCooldown(int ticks);

        void EndAttackTimeline();
    }
}
