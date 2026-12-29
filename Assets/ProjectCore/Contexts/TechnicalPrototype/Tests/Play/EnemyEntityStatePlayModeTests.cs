using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Fusion;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.Template;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Zenject;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyEntityStatePlayModeTests
    {
        private NetworkRunner _runner;
        private ForwardTickDriver _tickDriver;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            StopTickDriver();

            if (_runner != null && _runner.IsRunning)
            {
                var shutdown = _runner.Shutdown();

                while (!shutdown.IsCompleted)
                {
                    yield return null;
                }
            }

            _runner = null;
        }

        [UnityTest]
        public IEnumerator SoloEnemyInitializesAndPassesFromIdleToLocomotion()
        {
            yield return StartSolo();

            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: false);
            var machine = enemy.GetComponentInChildren<EnemyEntityStateMachine>();
            var registry = Resolve<NetworkEntityRegistry>();

            Assert.That(machine, Is.Not.Null);
            Assert.That(machine.IsInitialized, Is.True);
            Assert.That(machine.IsComponentAvailable, Is.True);
            Assert.That(registry.TryGet(enemy.EntityId, out BaseNetworkEntityRoot registered), Is.True);
            Assert.That(registered, Is.SameAs(enemy));
            Assert.That(
                enemy.Components.All(component => component.IsInitialized && component.IsComponentAvailable),
                Is.True);
            Assert.That(enemy.CurrentEntityState, Is.EqualTo(EnemyEntityState.Idle));

            var states = new List<EnemyEntityState> { enemy.CurrentEntityState };
            yield return RunTickSequence(
                () => Record(states, enemy.CurrentEntityState),
                () => states.Contains(EnemyEntityState.Locomotion));

            Assert.That(states[0], Is.EqualTo(EnemyEntityState.Idle));
            Assert.That(states, Does.Contain(EnemyEntityState.Locomotion));
            Assert.That(states.Contains(EnemyEntityState.Dash), Is.False);
        }

        [UnityTest]
        public IEnumerator SoloDashEnemyDashesOnceThenReturnsToLocomotionAndHonoursCooldown()
        {
            yield return StartSolo();

            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: true);
            NetworkRunner runner = _runner;
            yield return ArrangeDash(enemy);

            var states = new List<EnemyEntityState> { enemy.CurrentEntityState };
            bool timerRanInDash = true;
            bool leftDash = false;
            Vector3 dashStart = default;
            Vector3 dashEnd = default;
            int dashEntries = 0;
            int dashTicks = 0;
            EnemyEntityState previous = enemy.CurrentEntityState;

            yield return RunTickSequence(() =>
            {
                EnemyEntityState current = enemy.CurrentEntityState;
                Record(states, current);

                if (current == EnemyEntityState.Dash)
                {
                    if (previous != EnemyEntityState.Dash)
                    {
                        dashEntries++;
                        dashStart = enemy.transform.position;
                    }

                    dashTicks++;
                    dashEnd = enemy.transform.position;
                    timerRanInDash &= enemy.DashActionTimer.IsRunning;
                }
                else if (previous == EnemyEntityState.Dash)
                {
                    leftDash = true;
                }

                previous = current;
            }, () => leftDash, timeoutSeconds: 20f, describe: () =>
                $"states={string.Join(",", states)} enemy={enemy.transform.position} beh={enemy.CurrentBehaviourState} cooldownFinished={enemy.IsDashCooldownFinished} player={Resolve<NetworkEntityRegistry>().GetByType(PlayerNetworkEntityConstants.Player).Single().transform.position}");

            Assert.That(dashEntries, Is.EqualTo(1));
            Assert.That(timerRanInDash, Is.True);
            Assert.That(enemy.DashActionTimer.IsRunning, Is.False);
            Assert.That(enemy.IsDashCooldownFinished, Is.False);
            int dashIndex = states.IndexOf(EnemyEntityState.Dash);
            Assert.That(dashIndex, Is.GreaterThan(0));
            Assert.That(states[dashIndex - 1], Is.EqualTo(EnemyEntityState.Locomotion));
            Assert.That(states[^1], Is.EqualTo(EnemyEntityState.Locomotion));
            Assert.That(
                Vector3.Distance(dashStart, dashEnd),
                Is.EqualTo(2.44f).Within(0.35f),
                $"Dash displacement from {dashStart} to {dashEnd}.");
            // Dash is an attack: 0.25 s Preparation + 0.5 s flight + 0.5 s Recovery, all in the Dash state.
            Assert.That(dashTicks * runner.DeltaTime, Is.EqualTo(1.25f).Within(runner.DeltaTime * 3f));

            // The cooldown is 10 s: no second dash may start shortly after the first.
            int dashCountAfter = 0;
            EnemyEntityState last = enemy.CurrentEntityState;
            float observeUntil = Time.realtimeSinceStartup + 3f;
            yield return RunTickSequence(() =>
            {
                if (enemy.CurrentEntityState == EnemyEntityState.Dash && last != EnemyEntityState.Dash)
                {
                    dashCountAfter++;
                }

                last = enemy.CurrentEntityState;
            }, () => Time.realtimeSinceStartup >= observeUntil, timeoutSeconds: 6f);

            Assert.That(dashCountAfter, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SoloDespawnResetsEnemyAndRespawnRestoresStates()
        {
            yield return StartSolo();

            var registry = Resolve<NetworkEntityRegistry>();
            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: false);
            INetworkEntityComponent[] components = enemy.Components.ToArray();
            NetworkEntityIdData oldId = enemy.EntityId;
            Assert.That(components, Is.Not.Empty);

            var spawn = Object.FindFirstObjectByType<EnemySpawnComponent>();
            Assert.That(spawn.DespawnEnemies(), Is.EqualTo(1));

            Assert.That(registry.TryGet(oldId, out _), Is.False);
            Assert.That(registry.GetByType(EnemyNetworkEntityConstants.Enemy), Is.Empty);
            Assert.That(components.Any(component => component.IsInitialized), Is.False);
            Assert.That(enemy.Components, Is.Empty);

            EnemyNetworkEntityComponent fresh = SpawnEnemy(dash: false);
            Assert.That(fresh.EntityId, Is.Not.EqualTo(oldId));
            Assert.That(registry.GetByType(EnemyNetworkEntityConstants.Enemy).Count, Is.EqualTo(1));
            Assert.That(fresh.CurrentEntityState, Is.EqualTo(EnemyEntityState.Idle));

            var states = new List<EnemyEntityState> { fresh.CurrentEntityState };
            yield return RunTickSequence(
                () => Record(states, fresh.CurrentEntityState),
                () => states.Contains(EnemyEntityState.Locomotion));

            Assert.That(states, Does.Contain(EnemyEntityState.Locomotion));
        }

        private static void Record(List<EnemyEntityState> states, EnemyEntityState current)
        {
            if (states[^1] != current)
            {
                states.Add(current);
            }
        }

        private static T Resolve<T>()
        {
            return Object.FindFirstObjectByType<SceneContext>().Container.Resolve<T>();
        }

        private EnemyNetworkEntityComponent SpawnEnemy(bool dash)
        {
            var spawn = Object.FindFirstObjectByType<EnemySpawnComponent>();
            var registry = Resolve<NetworkEntityRegistry>();
            HashSet<NetworkEntityIdData> known = registry.GetByType(EnemyNetworkEntityConstants.Enemy)
                .Select(enemy => enemy.EntityId)
                .ToHashSet();

            Assert.That(dash ? spawn.SpawnDashEnemy() : spawn.SpawnEnemy(), Is.True);

            return registry.GetByType(EnemyNetworkEntityConstants.Enemy)
                .OfType<EnemyNetworkEntityComponent>()
                .Single(enemy => !known.Contains(enemy.EntityId));
        }

        /// <summary>
        /// Puts the player at dash range from the enemy before the AI may act. The enemy is frozen and placed next
        /// to the player's own spawn spot, so the arrangement does not depend on the enemy spawn points. Positions are
        /// written inside a tick: Fusion may restore the networked position over a write made between ticks.
        /// </summary>
        private IEnumerator ArrangeDash(EnemyNetworkEntityComponent enemy)
        {
            var behaviour = enemy.GetComponent<IEnemyBehaviourStateMutator>();
            bool isEnemyPlaced = false;
            bool isPlayerMoved = false;

            yield return RunTickSequence(() =>
            {
                behaviour.ChangeState(EnemyBehaviourStateType.Disabled);
                enemy.transform.position = Resolve<NetworkEntityRegistry>().GetByType(PlayerNetworkEntityConstants.Player).Single()
                    .transform.position + new Vector3(0.05f, 0.09f, 0f);
                Physics2D.SyncTransforms();
                isEnemyPlaced = true;
            }, () => isEnemyPlaced);
            yield return WaitSeconds(1.5f);
            Assert.That(enemy.CurrentEntityState, Is.Not.EqualTo(EnemyEntityState.Dash));
            yield return RunTickSequence(() =>
            {
                MovePlayerToFreeSpot(enemy, 3.4f);
                behaviour.ChangeState(EnemyBehaviourStateType.TargetSelection);
                isPlayerMoved = true;
            }, () => isPlayerMoved);
        }

        private void MovePlayerToFreeSpot(EnemyNetworkEntityComponent enemy, float separation)
        {
            var registry = Resolve<NetworkEntityRegistry>();
            BaseNetworkEntityRoot player = registry.GetByType(PlayerNetworkEntityConstants.Player).Single();
            Vector3 enemyPosition = enemy.transform.position;
            var body = enemy.GetComponentInChildren<TransformMovementBodyComponent>();

            for (int angle = 0; angle < 360; angle += 15)
            {
                var direction = new Vector2(
                    Mathf.Cos(angle * Mathf.Deg2Rad),
                    Mathf.Sin(angle * Mathf.Deg2Rad));
                Vector2 candidate = (Vector2)enemyPosition + direction * separation;
                bool blocked = false;

                // Cast the enemy's own movement body, as the dash path probe does.
                foreach (RaycastHit2D hit in Physics2D.CircleCastAll(
                             body.Position, body.CollisionRadius, direction, separation))
                {
                    blocked |= IsObstacle(hit.collider, player, enemy);
                }

                foreach (Collider2D collider in Physics2D.OverlapCircleAll(candidate, 0.5f))
                {
                    blocked |= IsObstacle(collider, player, enemy);
                }

                if (!blocked)
                {
                    player.transform.position = (Vector3)candidate;
                    Physics2D.SyncTransforms();
                    return;
                }
            }

            Assert.Fail("No free spot found for the stationary player.");
        }

        private static bool IsObstacle(Collider2D collider, Component player, Component enemy)
        {
            return collider != null &&
                   !collider.isTrigger &&
                   !collider.transform.IsChildOf(player.transform) &&
                   !collider.transform.IsChildOf(enemy.transform);
        }

        private static IEnumerator WaitSeconds(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;

            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
        }

        private IEnumerator RunTickSequence(Action work, Func<bool> complete, float timeoutSeconds = 10f, Func<string> describe = null)
        {
            Assert.That(_tickDriver, Is.Null);
            _tickDriver = new GameObject("Enemy entity state forward tick driver").AddComponent<ForwardTickDriver>();
            _tickDriver.Work = () =>
            {
                if (!complete())
                {
                    work();
                }
            };
            _runner.AddGlobal(_tickDriver);
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (!complete() && _tickDriver.Error == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(_tickDriver.Error, Is.Null, _tickDriver.Error?.ToString());
            Assert.That(complete(), Is.True, "Tick-driven scenario timed out. " + describe?.Invoke());
            StopTickDriver();
        }

        private void StopTickDriver()
        {
            if (_tickDriver == null)
            {
                return;
            }

            if (_runner != null && _runner.IsRunning)
            {
                _runner.RemoveGlobal(_tickDriver);
            }

            if (_tickDriver != null)
            {
                Object.Destroy(_tickDriver.gameObject);
            }
            _tickDriver = null;
        }

        public sealed class ForwardTickDriver : SimulationBehaviour, IAfterTick
        {
            public Action Work;
            public Exception Error;

            public void AfterTick()
            {
                if (Error != null || !Runner.IsForward || !Runner.IsServer)
                {
                    return;
                }

                try
                {
                    Work?.Invoke();
                }
                catch (Exception error)
                {
                    Error = error;
                }
            }
        }

        private IEnumerator StartSolo()
        {
            var loading = SceneManager.LoadSceneAsync("Scene_Preloader", LoadSceneMode.Single);

            while (!loading.isDone)
            {
                yield return null;
            }

            var flow = ProjectContext.Instance.Container.Resolve<ISceneFlowService>();
            var screen = ProjectContext.Instance.Container.Resolve<ILoadingScreenSystem>();
            float deadline = Time.realtimeSinceStartup + 15f;

            while ((flow.CurrentSceneDefinition == null
                    || screen.IsVisible
                    || screen.IsTransitioning
                    || SceneManager.GetActiveScene().name != "Scene_TechnicalPrototype")
                   && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Scene_TechnicalPrototype"));
            var scene = Object.FindFirstObjectByType<SceneContext>();
            _runner = Object.FindFirstObjectByType<NetworkRunner>();
            var start = _runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Single,
                Scene = SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex),
                SceneManager = _runner.GetComponent<INetworkSceneManager>(),
                ObjectProvider = scene.Container.Resolve<INetworkObjectProvider>(),
            });
            deadline = Time.realtimeSinceStartup + 20f;

            while (!start.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(start.IsCompleted, Is.True);
            Assert.That(start.GetAwaiter().GetResult().Ok, Is.True);
            yield return null;
        }
    }
}
