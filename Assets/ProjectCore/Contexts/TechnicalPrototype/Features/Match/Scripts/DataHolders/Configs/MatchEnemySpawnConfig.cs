using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    [CreateAssetMenu(
        fileName = "Config_TechnicalPrototype_Match_EnemySpawn",
        menuName = "SO/TechnicalPrototype/Match/EnemySpawn")]
    public sealed class MatchEnemySpawnConfig : ScriptableObject
    {
        [SerializeField, Min(0f)] private float _firstSpawnDelaySeconds = 1f;
        [SerializeField, Min(0.01f)] private float _spawnIntervalSeconds = 4f;
        [Tooltip("Every Nth spawned enemy is a Dash Enemy. 0 disables Dash Enemies.")]
        [SerializeField, Min(0)] private int _dashEnemyEveryNth = 3;
        [Tooltip("A spawn is skipped while this many enemies are alive. 0 removes the limit.")]
        [SerializeField, Min(0)] private int _maxAliveEnemies = 8;

        public float FirstSpawnDelaySeconds => _firstSpawnDelaySeconds;
        public float SpawnIntervalSeconds => _spawnIntervalSeconds;
        public int DashEnemyEveryNth => _dashEnemyEveryNth;
        public int MaxAliveEnemies => _maxAliveEnemies;
    }
}
