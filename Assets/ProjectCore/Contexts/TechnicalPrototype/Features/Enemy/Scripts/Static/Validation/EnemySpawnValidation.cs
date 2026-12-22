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
                    nameof(count), count, $"Enemy wave count must be between 1 and {MaxWaveCount}.");
            }

            if (dashEveryNth < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(dashEveryNth), dashEveryNth, "Dash enemy interval must not be negative.");
            }
        }

        public static void ValidatePrefab(NetworkPrefabRef enemyPrefab, string enemyName)
        {
            if (!enemyPrefab.IsValid)
            {
                throw new InvalidOperationException($"{enemyName} prefab must be configured.");
            }
        }

        public static void ValidateSpawnPoints(Transform[] spawnPoints)
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                throw new InvalidOperationException("At least one enemy spawn point must be configured.");
            }

            foreach (Transform spawnPoint in spawnPoints)
            {
                if (spawnPoint == null)
                {
                    throw new InvalidOperationException(
                        "Enemy spawn points must not contain null references.");
                }
            }
        }
    }
}
