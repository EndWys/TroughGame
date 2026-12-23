using System;
using Fusion;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    // Scene object: only the Host simulates it, so it is never resimulated.
    public sealed class MatchComponent : NetworkBehaviour, IMatchController
    {
        [SerializeField] private MatchEnemySpawnConfig _enemySpawnConfig;

        private IEnemySpawner _enemySpawner;
        private IPlayerSpawner _playerSpawner;
        private IPlayerRosterProbe _playerRoster;
        private MatchCommand _pendingCommand;

        [Inject]
        private void Construct(
            IEnemySpawner enemySpawner,
            IPlayerSpawner playerSpawner,
            IPlayerRosterProbe playerRoster)
        {
            _enemySpawner = enemySpawner ?? throw new ArgumentNullException(nameof(enemySpawner));
            _playerSpawner = playerSpawner ?? throw new ArgumentNullException(nameof(playerSpawner));
            _playerRoster = playerRoster ?? throw new ArgumentNullException(nameof(playerRoster));
        }

        [Networked] private MatchStateModel MatchStateValue { get; set; }

        public MatchEnemySpawnConfig EnemySpawnConfig => _enemySpawnConfig;

        public MatchState State => IsSpawned ? MatchStateValue.State : MatchState.Waiting;

        public int SpawnedEnemyCount => IsSpawned ? MatchStateValue.SpawnedEnemyCount : 0;

        public TickTimer EnemySpawnTimer => IsSpawned ? MatchStateValue.EnemySpawnTimer : TickTimer.None;

        public bool CanControl => IsSpawned && Runner.IsRunning && Runner.IsServer && HasStateAuthority;

        private bool IsSpawned => Object != null && Object.IsValid;

        public bool RequestStart()
        {
            if (!CanControl || !MatchRuleUtility.CanStart(State))
            {
                return false;
            }

            _pendingCommand = MatchCommand.Start;
            return true;
        }

        public bool RequestRestart()
        {
            if (!CanControl || !MatchRuleUtility.CanRestart(State))
            {
                return false;
            }

            _pendingCommand = MatchCommand.Restart;
            return true;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !Runner.IsServer)
            {
                return;
            }

            MatchStateModel match = MatchStateValue;
            MatchCommand command = _pendingCommand;
            _pendingCommand = MatchCommand.None;

            if (command == MatchCommand.Restart && MatchRuleUtility.CanRestart(match.State))
            {
                RestartAttempt();
            }
            else if (command == MatchCommand.Start && MatchRuleUtility.CanStart(match.State))
            {
                StartAttempt(match);
            }
            else if (match.State == MatchState.Running)
            {
                TickRunning(match);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            _pendingCommand = MatchCommand.None;
        }

        private void StartAttempt(MatchStateModel match)
        {
            match.State = MatchState.Running;
            match.SpawnedEnemyCount = 0;
            match.EnemySpawnTimer = TickTimer.CreateFromSeconds(Runner, _enemySpawnConfig.FirstSpawnDelaySeconds);
            MatchStateValue = match;
        }

        private void RestartAttempt()
        {
            _enemySpawner.DespawnEnemies();
            _playerSpawner.RespawnPlayers();
            MatchStateValue = new MatchStateModel { State = MatchState.Waiting };
        }

        private void TickRunning(MatchStateModel match)
        {
            if (MatchRuleUtility.IsDefeated(_playerRoster.PlayerCount, _playerRoster.AlivePlayerCount))
            {
                match.State = MatchState.Defeated;
                match.EnemySpawnTimer = TickTimer.None;
                MatchStateValue = match;
                return;
            }

            if (!match.EnemySpawnTimer.Expired(Runner))
            {
                return;
            }

            int maxAliveEnemies = _enemySpawnConfig.MaxAliveEnemies;

            if (maxAliveEnemies == 0 || _enemySpawner.EnemyCount < maxAliveEnemies)
            {
                bool isDash = MatchRuleUtility.IsDashEnemySpawn(
                    match.SpawnedEnemyCount, _enemySpawnConfig.DashEnemyEveryNth);

                if (isDash ? _enemySpawner.SpawnDashEnemy() : _enemySpawner.SpawnEnemy())
                {
                    match.SpawnedEnemyCount++;
                }
            }

            match.EnemySpawnTimer = TickTimer.CreateFromSeconds(Runner, _enemySpawnConfig.SpawnIntervalSeconds);
            MatchStateValue = match;
        }
    }
}
