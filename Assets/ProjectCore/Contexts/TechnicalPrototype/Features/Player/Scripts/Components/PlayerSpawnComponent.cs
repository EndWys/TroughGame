using System;
using System.Collections.Generic;
using Fusion;
using ProjectCore.GameCore;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerSpawnComponent : BaseNetworkCallbacksBehaviour, IPlayerSpawner
    {
        [SerializeField] private NetworkPrefabRef _playerPrefab;
        [SerializeField] private Transform[] _spawnPoints = Array.Empty<Transform>();

        // Host-only: the start point of each player is reused by a match restart.
        private readonly Dictionary<PlayerRef, int> _spawnPointIndexByPlayer = new();
        private NetworkEntitySpawner _networkEntitySpawner;
        private int _nextSpawnIndex;

        [Inject]
        private void Construct(NetworkEntitySpawner networkEntitySpawner)
        {
            _networkEntitySpawner = networkEntitySpawner ??
                throw new ArgumentNullException(nameof(networkEntitySpawner));
        }

        public NetworkPrefabRef PlayerPrefab => _playerPrefab;

        public IReadOnlyList<Transform> SpawnPoints => _spawnPoints;

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            _spawnPointIndexByPlayer.Clear();
            base.Despawned(runner, hasState);
        }

        public override void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (!HasStateAuthority || runner.TryGetPlayerObject(player, out _))
            {
                return;
            }

            SpawnPlayer(runner, player, AssignSpawnPointIndex(player), selectedAttackIndex: 0);
        }

        public int RespawnPlayers()
        {
            if (Object == null || !Object.IsValid || !HasStateAuthority)
            {
                return 0;
            }

            int respawnedCount = 0;

            foreach (PlayerRef player in Runner.ActivePlayers)
            {
                if (!Runner.TryGetPlayerObject(player, out NetworkObject current) ||
                    !current.TryGetComponent(out PlayerNetworkEntityComponent entity))
                {
                    continue;
                }

                // The attack selection is not a temporary combat effect and survives a restart.
                int selectedAttackIndex = entity.SelectedAttackIndex;

                if (!_spawnPointIndexByPlayer.TryGetValue(player, out int spawnPointIndex))
                {
                    spawnPointIndex = AssignSpawnPointIndex(player);
                }

                _networkEntitySpawner.Despawn(entity);
                SpawnPlayer(Runner, player, spawnPointIndex, selectedAttackIndex);
                respawnedCount++;
            }

            return respawnedCount;
        }

        public override void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            if (!HasStateAuthority ||
                !runner.TryGetPlayerObject(player, out NetworkObject playerObject) ||
                !playerObject.TryGetComponent(out BaseNetworkEntityRoot playerEntity))
            {
                return;
            }

            _networkEntitySpawner.Despawn(playerEntity);
            _spawnPointIndexByPlayer.Remove(player);
        }

        private int AssignSpawnPointIndex(PlayerRef player)
        {
            PlayerSpawnValidation.ValidateSpawnPoints(_spawnPoints, name);

            int spawnPointIndex = _nextSpawnIndex % _spawnPoints.Length;
            _nextSpawnIndex++;
            _spawnPointIndexByPlayer[player] = spawnPointIndex;

            return spawnPointIndex;
        }

        private void SpawnPlayer(NetworkRunner runner, PlayerRef player, int spawnPointIndex, int selectedAttackIndex)
        {
            Transform spawnPoint = _spawnPoints[spawnPointIndex];
            BaseNetworkEntityRoot playerEntity = _networkEntitySpawner.Spawn(
                runner,
                _playerPrefab,
                new PlayerSpawnPayload(spawnPoint.position, spawnPoint.rotation, selectedAttackIndex),
                player);

            runner.SetPlayerObject(player, playerEntity.Object);
        }
    }
}
