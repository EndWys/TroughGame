using Fusion;

namespace ProjectCore.GameCore
{
    public interface ICombatHealthAccessor
    {
        int Health { get; }

        bool IsDead { get; }

        TickTimer DeathTimer { get; }
    }
}
