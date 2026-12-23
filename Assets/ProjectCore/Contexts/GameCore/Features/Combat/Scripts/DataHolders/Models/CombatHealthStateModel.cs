using Fusion;

namespace ProjectCore.GameCore
{
    public struct CombatHealthStateModel : INetworkStruct
    {
        public int Health;
        public TickTimer DeathTimer;
    }
}
