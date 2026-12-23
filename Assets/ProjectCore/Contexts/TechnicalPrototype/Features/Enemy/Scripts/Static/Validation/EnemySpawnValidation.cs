using System;
using Fusion;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public static class EnemySpawnValidation
    {
        // Protects the Fusion heap and keeps the single spawn frame bounded.
        public const int MaxWaveCount = 64;

        public static void ValidateWave(int count, int dashEveryNth)
        {
            if (count < 1 || count > MaxWaveCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(count), count, EnemySpawnErrors.WaveCountOutOfRange(MaxWaveCount));
            }

            if (dashEveryNth < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(dashEveryNth), dashEveryNth, EnemySpawnErrors.NegativeDashInterval);
            }
        }

        public static void ValidatePrefab(NetworkPrefabRef enemyPrefab, string enemyName)
        {
            if (!enemyPrefab.IsValid)
            {
                throw new InvalidOperationException(EnemySpawnErrors.MissingPrefab(enemyName));
            }
        }

        public static void ValidateSpawnPoints(Transform[] spawnPoints)
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                throw new InvalidOperationException(EnemySpawnErrors.MissingSpawnPoints);
            }

            foreach (Transform spawnPoint in spawnPoints)
            {
                if (spawnPoint == null)
                {
                    throw new InvalidOperationException(EnemySpawnErrors.NullSpawnPoint);
                }
            }
        }
    }
}
