using Fusion;

namespace ProjectCore.TechnicalPrototype
{
    public struct EnemyAttackStateModel : INetworkStruct
    {
        public TickTimer ActionTimer;
        public TickTimer CooldownTimer;
    }
}
