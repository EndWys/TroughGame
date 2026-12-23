using Fusion;

namespace ProjectCore.TechnicalPrototype
{
    public struct MatchStateModel : INetworkStruct
    {
        public MatchState State;
        public TickTimer EnemySpawnTimer;
        public ushort SpawnedEnemyCount;
    }
}
