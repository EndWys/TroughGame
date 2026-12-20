using Fusion;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>
    /// Enemy action timeline and short-attack cooldown. Deliberately not an
    /// <c>IEntityStateTimerAccessor</c>: on the enemy root that already means the dash timer.
    /// </summary>
    public interface IEnemyAttackStateAccessor
    {
        TickTimer ActionTimer { get; }
        TickTimer CooldownTimer { get; }
        bool IsCooldownFinished { get; }
        int ActionRemainingTicks { get; }
        float TickDeltaSeconds { get; }
    }
}
