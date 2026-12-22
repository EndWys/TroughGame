namespace ProjectCore.TechnicalPrototype
{
    public interface IEnemySpawner
    {
        /// <summary>Registered enemies, dying ones included.</summary>
        int EnemyCount { get; }

        bool SpawnEnemy();

        bool SpawnDashEnemy();

        int DespawnEnemies();
    }
}
