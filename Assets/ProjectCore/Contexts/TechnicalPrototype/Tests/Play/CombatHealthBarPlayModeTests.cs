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
    public sealed class CombatHealthBarPlayModeTests
    {
        private const int EnemyDamage = 10;
        private const int PlayerDamage = 5;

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
        public IEnumerator SoloHealthBarsShowFullThenFollowDamageAndDeath()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            NetworkEntityIdData enemyId = enemy.EntityId;
            var registry = Resolve<NetworkEntityRegistry>();
            CombatHealthBarComponent playerBar = player.GetComponentInChildren<CombatHealthBarComponent>();
            CombatHealthBarComponent enemyBar = enemy.GetComponentInChildren<CombatHealthBarComponent>();
            int playerMax = player.GetComponent<CombatHealthComponent>().MaxHealth;
            int enemyMax = enemy.GetComponent<CombatHealthComponent>().MaxHealth;
            // The spawn point is within the enemy's reach: with the AI running it damages the player at once.
            yield return RunOnce(() => enemy.ChangeState(EnemyBehaviourStateType.Disabled));

            yield return WaitFor(() => playerBar.DisplayedHealth == playerMax && enemyBar.DisplayedHealth == enemyMax,
                () => $"spawn: player {playerBar.DisplayedHealth}/{playerMax}, enemy {enemyBar.DisplayedHealth}/{enemyMax}");

            Assert.That(playerBar.DisplayedFraction, Is.EqualTo(1f));
            Assert.That(enemyBar.DisplayedFraction, Is.EqualTo(1f));
            Transform bar = enemyBar.transform;
            Assert.That(bar.position.y, Is.GreaterThan(enemy.transform.position.y));

            Transform fill = enemyBar.transform.Find("Fill");
            float fullWidth = fill.localScale.x;
            float leftEdge = fill.localPosition.x - fullWidth / 2f;

            yield return RunOnce(() =>
            {
                enemy.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(EnemyDamage);
                player.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(PlayerDamage);
            });
            yield return WaitFor(() => enemyBar.DisplayedHealth == enemyMax - EnemyDamage
                                       && playerBar.DisplayedHealth <= playerMax - PlayerDamage,
                () => $"damage: player {playerBar.DisplayedHealth}/{playerMax}, enemy {enemyBar.DisplayedHealth}/{enemyMax}");

            float expectedEnemy = (enemyMax - EnemyDamage) / (float)enemyMax;
            Assert.That(enemyBar.DisplayedFraction, Is.EqualTo(expectedEnemy).Within(0.0001f));
            Assert.That(fill.localScale.x, Is.EqualTo(fullWidth * expectedEnemy).Within(0.0001f));
            Assert.That(fill.localPosition.x - fill.localScale.x / 2f, Is.EqualTo(leftEdge).Within(0.0001f));
            Assert.That(playerBar.DisplayedHealth, Is.EqualTo(playerMax - PlayerDamage));
            Assert.That(playerBar.DisplayedFraction,
                Is.EqualTo(playerBar.DisplayedHealth / (float)playerMax).Within(0.0001f));

            // Lethal damage: the fill is empty until the enemy despawns together with its bar.
            yield return RunOnce(() =>
            {
                var hurtbox = enemy.GetComponentInChildren<CombatHurtboxComponent>();
                for (int i = 0; i < enemyMax; i++) hurtbox.TryApplyDamage(EnemyDamage);
            });
            yield return WaitFor(() => enemyBar.DisplayedHealth == 0,
                () => $"death: enemy bar {enemyBar.DisplayedHealth}, health {enemy.Health}");
            Assert.That(enemyBar.DisplayedFraction, Is.EqualTo(0f));
            Assert.That(fill.localScale.x, Is.EqualTo(0f));

            yield return WaitFor(() => !registry.TryGet(enemyId, out _), () => "removal", 10f);
        }

        private static IEnumerator WaitFor(Func<bool> condition, Func<string> describe, float timeoutSeconds = 5f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (!condition() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(condition(), Is.True, "Health bar did not reach the expected state in time. " + describe());
        }

        private IEnumerator RunOnce(Action action)
        {
            bool done = false;
            yield return RunTickSequence(() =>
            {
                action();
                done = true;
            }, () => done);
        }

        private static T Resolve<T>()
        {
            return Object.FindFirstObjectByType<SceneContext>().Container.Resolve<T>();
        }

        private static PlayerNetworkEntityComponent FindPlayer()
        {
            return (PlayerNetworkEntityComponent)Resolve<NetworkEntityRegistry>()
                .GetByType(PlayerNetworkEntityConstants.Player).Single();
        }

        private static EnemyNetworkEntityComponent SpawnEnemy()
        {
            var spawn = Object.FindFirstObjectByType<EnemySpawnComponent>();
            var registry = Resolve<NetworkEntityRegistry>();
            HashSet<NetworkEntityIdData> known = registry.GetByType(EnemyNetworkEntityConstants.Enemy)
                .Select(enemy => enemy.EntityId)
                .ToHashSet();

            Assert.That(spawn.SpawnEnemy(), Is.True);

            return registry.GetByType(EnemyNetworkEntityConstants.Enemy)
                .OfType<EnemyNetworkEntityComponent>()
                .Single(enemy => !known.Contains(enemy.EntityId));
        }

        private IEnumerator RunTickSequence(Action work, Func<bool> complete, float timeoutSeconds = 6f)
        {
            Assert.That(_tickDriver, Is.Null);
            _tickDriver = new GameObject("Health bar forward tick driver").AddComponent<ForwardTickDriver>();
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
            Assert.That(complete(), Is.True, "Tick-driven scenario timed out.");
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
