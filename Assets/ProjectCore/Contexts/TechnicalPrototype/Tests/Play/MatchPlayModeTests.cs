using System;
using System.Collections;
using System.Linq;
using System.Reflection;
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
    public sealed class MatchPlayModeTests
    {
        private const byte LethalDamage = byte.MaxValue;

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
        public IEnumerator SoloStartSpawnsEnemiesOnSchedule()
        {
            yield return StartSolo();

            MatchComponent match = FindMatch();
            IEnemySpawner enemies = Resolve<IEnemySpawner>();

            yield return WaitSimulation(3f);
            Assert.That(match.State, Is.EqualTo(MatchState.Waiting));
            Assert.That(enemies.EnemyCount, Is.Zero);
            Assert.That(match.RequestRestart(), Is.False);

            Assert.That(match.RequestStart(), Is.True);
            int startTick = -1;
            int firstSpawnTick = -1;
            int secondSpawnTick = -1;

            yield return RunTickSequence(() =>
            {
                KeepPlayerAlive();

                if (startTick < 0 && match.State == MatchState.Running)
                {
                    startTick = _runner.Tick;
                }

                if (firstSpawnTick < 0 && match.SpawnedEnemyCount == 1)
                {
                    firstSpawnTick = _runner.Tick;
                }

                if (secondSpawnTick < 0 && match.SpawnedEnemyCount == 2)
                {
                    secondSpawnTick = _runner.Tick;
                }
            }, () => match.SpawnedEnemyCount >= 3, timeoutSeconds: 20f);

            float tickRate = _runner.TickRate;
            Assert.That(firstSpawnTick - startTick, Is.EqualTo(tickRate * 1f).Within(1f));
            Assert.That(secondSpawnTick - firstSpawnTick, Is.EqualTo(tickRate * 4f).Within(1f));
            Assert.That(match.RequestStart(), Is.False);
            EnemyNetworkEntityComponent[] spawned = FindEnemies();
            Assert.That(spawned.Length, Is.EqualTo(3));
            Assert.That(spawned.Count(IsDash), Is.EqualTo(1));
            Assert.That(IsDash(spawned[2]), Is.True, "The third spawned enemy must be the Dash Enemy.");
        }

        [UnityTest]
        public IEnumerator SoloDefeatStopsSpawnAndRestartRecreatesCleanPlayer()
        {
            yield return StartSolo();

            MatchComponent match = FindMatch();
            IEnemySpawner enemies = Resolve<IEnemySpawner>();
            PlayerNetworkEntityComponent player = FindPlayer();
            Vector3 startPosition = player.transform.position;
            NetworkEntityIdData oldId = player.EntityId;
            player.SetSelectedAttackIndex(1);

            Assert.That(match.RequestStart(), Is.True);
            yield return RunTickSequence(() => { }, () => match.SpawnedEnemyCount >= 1);

            int damageTick = -1;
            int defeatedTick = -1;

            yield return RunTickSequence(() =>
            {
                if (damageTick < 0)
                {
                    player.transform.position = startPosition + new Vector3(1f, 0f, 0f);
                    Assert.That(
                        player.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(LethalDamage),
                        Is.True);
                    damageTick = _runner.Tick;
                }
                else if (match.State == MatchState.Defeated)
                {
                    defeatedTick = _runner.Tick;
                }
            }, () => defeatedTick >= 0);

            Assert.That(defeatedTick - damageTick, Is.LessThanOrEqualTo(1));
            Assert.That(match.EnemySpawnTimer.IsRunning, Is.False);
            int spawnedCount = match.SpawnedEnemyCount;
            int enemyCount = enemies.EnemyCount;
            yield return WaitSimulation(8f);
            Assert.That(match.SpawnedEnemyCount, Is.EqualTo(spawnedCount));
            Assert.That(enemies.EnemyCount, Is.EqualTo(enemyCount));
            Assert.That(match.RequestStart(), Is.False);

            Assert.That(match.RequestRestart(), Is.True);
            yield return WaitForState(match, MatchState.Waiting);

            Assert.That(enemies.EnemyCount, Is.Zero);
            PlayerNetworkEntityComponent next = FindPlayer();
            Assert.That(next.EntityId, Is.Not.EqualTo(oldId));
            AssertClean(next);
            Assert.That(Vector2.Distance(next.transform.position, startPosition), Is.LessThan(0.01f));
            Assert.That(next.SelectedAttackIndex, Is.EqualTo(1));
            Assert.That(_runner.TryGetPlayerObject(_runner.LocalPlayer, out NetworkObject playerObject), Is.True);
            Assert.That(playerObject, Is.SameAs(next.Object));
            Assert.That(Resolve<ICameraTargetRegistry>().CurrentTarget, Is.Not.Null);

            yield return WaitSimulation(8f);
            Assert.That(match.State, Is.EqualTo(MatchState.Waiting));
            Assert.That(enemies.EnemyCount, Is.Zero);

            // A new attempt starts only manually and repeats the cycle.
            Assert.That(match.RequestStart(), Is.True);
            yield return RunTickSequence(() => { }, () => match.SpawnedEnemyCount >= 1);
            Assert.That(match.State, Is.EqualTo(MatchState.Running));
            Assert.That(enemies.EnemyCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SoloRestartDuringDodgeLeavesNoInvulnerability()
        {
            yield return StartSolo();

            MatchComponent match = FindMatch();
            PlayerNetworkEntityComponent player = FindPlayer();
            NetworkEntityIdData oldId = player.EntityId;
            Assert.That(match.RequestStart(), Is.True);
            yield return WaitForState(match, MatchState.Running);

            ScriptedInputReader input = UseScriptedInput();
            input.Move = Vector2.right;
            input.Dodge = true;
            bool restarted = false;

            yield return RunTickSequence(() =>
            {
                if (player.IsInvulnerable)
                {
                    input.Dodge = false;
                    input.Move = Vector2.zero;
                    restarted = match.RequestRestart();
                }
            }, () => restarted);

            yield return WaitForState(match, MatchState.Waiting);

            PlayerNetworkEntityComponent next = FindPlayer();
            Assert.That(next.EntityId, Is.Not.EqualTo(oldId));
            AssertClean(next);
            bool accepted = false;
            bool damaged = false;

            yield return RunTickSequence(() =>
            {
                accepted = next.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(1);
                damaged = true;
            }, () => damaged);

            Assert.That(accepted, Is.True);
        }

        private static void AssertClean(PlayerNetworkEntityComponent player)
        {
            var health = player.GetComponentInChildren<CombatHealthComponent>();
            Assert.That(health, Is.Not.Null);
            Assert.That(player.Health, Is.EqualTo(health.MaxHealth));
            Assert.That(player.CurrentState, Is.EqualTo(PlayerEntityState.Idle));
            Assert.That(player.IsInvulnerable, Is.False);
            Assert.That(player.InvulnerabilityTimer.IsRunning, Is.False);
            Assert.That(player.IsHitstunActive, Is.False);
            Assert.That(player.CombatAction.ActionId, Is.Zero);
        }

        // Enemies attack the player during the long schedule; a defeat must not stop the spawn.
        private static void KeepPlayerAlive()
        {
            PlayerNetworkEntityComponent player = FindPlayer();
            CombatHealthStateModel health = player.CombatHealth;
            health.Health = Math.Max(health.Health, 100);
            player.SetCombatHealth(health);
        }

        private static bool IsDash(EnemyNetworkEntityComponent enemy) =>
            enemy.GetComponentInChildren<EnemyDashAbilityComponent>(true) != null;

        private static MatchComponent FindMatch() => Object.FindFirstObjectByType<MatchComponent>();

        private static T Resolve<T>()
        {
            return Object.FindFirstObjectByType<SceneContext>().Container.Resolve<T>();
        }

        private static PlayerNetworkEntityComponent FindPlayer()
        {
            return (PlayerNetworkEntityComponent)Resolve<NetworkEntityRegistry>()
                .GetByType(PlayerNetworkEntityConstants.Player).Single();
        }

        private static EnemyNetworkEntityComponent[] FindEnemies()
        {
            return Resolve<NetworkEntityRegistry>().GetByType(EnemyNetworkEntityConstants.Enemy)
                .Cast<EnemyNetworkEntityComponent>().ToArray();
        }

        private static ScriptedInputReader UseScriptedInput()
        {
            var reader = new ScriptedInputReader();
            typeof(PlayerNetworkInputComponent)
                .GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(Object.FindFirstObjectByType<PlayerNetworkInputComponent>(), reader);
            return reader;
        }

        private IEnumerator WaitForState(MatchComponent match, MatchState state)
        {
            float deadline = Time.realtimeSinceStartup + 5f;

            while (match.State != state && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(match.State, Is.EqualTo(state));
        }

        private IEnumerator WaitSimulation(float seconds)
        {
            int targetTick = _runner.Tick + Mathf.CeilToInt(seconds * _runner.TickRate);
            float deadline = Time.realtimeSinceStartup + seconds * 3f + 5f;

            while (_runner.Tick < targetTick && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That((int)_runner.Tick, Is.GreaterThanOrEqualTo(targetTick), "Simulation did not advance.");
        }

        private IEnumerator RunTickSequence(Action work, Func<bool> complete, float timeoutSeconds = 6f)
        {
            Assert.That(_tickDriver, Is.Null);
            _tickDriver = new GameObject("Match forward tick driver").AddComponent<ForwardTickDriver>();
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

        private sealed class ScriptedInputReader : ILocalInputReader
        {
            public Vector2 Move;
            public bool Dodge;

            public LocalInputDeviceKind ActiveDevice => LocalInputDeviceKind.Unknown;

            public void Capture() { }

            public T ReadValue<T>(string actionPath) where T : struct =>
                typeof(T) == typeof(Vector2) ? (T)(object)Move : default;

            public LocalButtonStateData ReadButton(string actionPath)
            {
                bool isHeld = actionPath == PlayerInputActionConstants.Dodge && Dodge;
                return new LocalButtonStateData(isHeld, false, false, false);
            }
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
    }
}
