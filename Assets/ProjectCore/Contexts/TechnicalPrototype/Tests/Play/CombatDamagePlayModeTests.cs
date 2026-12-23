using System;
using System.Collections;
using System.Collections.Generic;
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
    public sealed class CombatDamagePlayModeTests
    {
        private const int EnemyMaxHealth = 50;
        private const int FrontAttackDamage = 10;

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
        public IEnumerator SoloFrontAttackHitsEachEnemyOncePerExecutionAndOnlyInActive()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            var machine = player.GetComponentInChildren<PlayerEntityStateMachine>();
            var probe = player.GetComponentInChildren<CombatHitProbeComponent>();
            EnemyNetworkEntityComponent first = SpawnEnemy();
            EnemyNetworkEntityComponent second = SpawnEnemy();
            ScriptedInputReader input = UseScriptedInput();
            input.Move = Vector2.right;
            input.Attack = true;
            bool placed = false;
            ActionPhase? firstDamagePhase = null;
            int maxHitCount = 0;
            bool finished = false;
            bool attacked = false;

            yield return RunTickSequence(() =>
            {
                if (!placed)
                {
                    // Both enemies stand in front of the player, inside the right-facing hitbox.
                    PlaceEnemy(first, player, new Vector2(0.5f, 0.1f));
                    PlaceEnemy(second, player, new Vector2(0.5f, -0.1f));
                    placed = true;
                }

                if (player.CurrentState == PlayerEntityState.Attack)
                {
                    attacked = true;
                    maxHitCount = Math.Max(maxHitCount, probe.HitCount);

                    if (firstDamagePhase == null &&
                        (first.Health != EnemyMaxHealth || second.Health != EnemyMaxHealth))
                    {
                        firstDamagePhase = machine.CurrentActionPhase;
                    }

                    // Stop holding the button after the first execution starts.
                    input.Attack = false;
                }
                else if (attacked)
                {
                    finished = true;
                }
            }, () => finished);

            Assert.That(firstDamagePhase, Is.EqualTo(ActionPhase.Active));
            Assert.That(maxHitCount, Is.EqualTo(2));
            Assert.That(first.Health, Is.EqualTo(EnemyMaxHealth - FrontAttackDamage));
            Assert.That(second.Health, Is.EqualTo(EnemyMaxHealth - FrontAttackDamage));
        }

        [UnityTest]
        public IEnumerator SoloLethalDamageKillsEnemyStopsAiAndDespawnsAfterDelay()
        {
            yield return StartSolo();

            var registry = Resolve<NetworkEntityRegistry>();
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            var hurtbox = enemy.GetComponentInChildren<CombatHurtboxComponent>();
            NetworkEntityIdData id = enemy.EntityId;
            int accepted = 0;
            bool dead = false;
            bool despawned = false;
            bool deadStateSeen = false;
            bool behaviourDisabled = false;
            bool targetCleared = false;
            int step = 0;

            yield return RunTickSequence(() =>
            {
                switch (step)
                {
                    case 0:
                        for (int i = 0; i < 4; i++)
                        {
                            accepted += hurtbox.TryApplyDamage(FrontAttackDamage) ? 1 : 0;
                        }

                        Assert.That(enemy.Health, Is.EqualTo(EnemyMaxHealth - 4 * FrontAttackDamage));
                        Assert.That(enemy.IsDead, Is.False);
                        accepted += hurtbox.TryApplyDamage(FrontAttackDamage) ? 1 : 0;
                        dead = enemy.IsDead;
                        step = 1;
                        break;
                    case 1:
                        if (!registry.TryGet(id, out _))
                        {
                            despawned = true;
                            break;
                        }

                        // A dead target accepts no more damage.
                        Assert.That(hurtbox.TryApplyDamage(FrontAttackDamage), Is.False);
                        deadStateSeen |= enemy.CurrentEntityState == EnemyEntityState.Dead;
                        behaviourDisabled |= enemy.CurrentBehaviourState == EnemyBehaviourStateType.Disabled;
                        targetCleared |= !enemy.TargetEntityId.IsValid;
                        break;
                }
            }, () => despawned, timeoutSeconds: 10f);

            Assert.That(accepted, Is.EqualTo(5));
            Assert.That(dead, Is.True);
            Assert.That(deadStateSeen, Is.True);
            Assert.That(behaviourDisabled, Is.True);
            Assert.That(targetCleared, Is.True);
            Assert.That(registry.GetByType(EnemyNetworkEntityConstants.Enemy), Is.Empty);
        }

        [UnityTest]
        public IEnumerator SoloTwentyEnemyHitsKillPlayerAndDeadPlayerIsNotTargetable()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            var hurtbox = player.GetComponentInChildren<CombatHurtboxComponent>();
            var targetable = player.GetComponentInChildren<TargetableNetworkEntityComponent>();
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            int accepted = 0;
            bool targetableBefore = false;
            bool finished = false;
            int step = 0;

            yield return RunTickSequence(() =>
            {
                switch (step)
                {
                    case 0:
                        targetableBefore = targetable.IsTargetable;

                        for (int i = 0; i < 19; i++)
                        {
                            accepted += hurtbox.TryApplyDamage(5) ? 1 : 0;
                        }

                        Assert.That(player.IsDead, Is.False);
                        accepted += hurtbox.TryApplyDamage(5) ? 1 : 0;
                        step = 1;
                        break;
                    case 1:
                        if (player.CurrentState == PlayerEntityState.Dead)
                        {
                            Assert.That(hurtbox.TryApplyDamage(5), Is.False);
                            finished = true;
                        }

                        break;
                }
            }, () => finished);

            Assert.That(targetableBefore, Is.True);
            Assert.That(accepted, Is.EqualTo(20));
            Assert.That(player.IsDead, Is.True);
            Assert.That(targetable.IsTargetable, Is.False);
            Assert.That(player.gameObject.activeInHierarchy, Is.True);
            Assert.That(enemy.IsDead, Is.False);
        }

        [UnityTest]
        public IEnumerator SoloDodgeRejectsDamageOnlyInActiveAndForcedExitRestoresDamage()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            var machine = player.GetComponentInChildren<PlayerEntityStateMachine>();
            var hurtbox = player.GetComponentInChildren<CombatHurtboxComponent>();
            ScriptedInputReader input = UseScriptedInput();
            input.Move = Vector2.right;
            input.Dodge = true;
            var accepted = new Dictionary<ActionPhase, int>();
            var rejected = new Dictionary<ActionPhase, int>();
            int health = player.Health;
            bool dodged = false;
            bool finished = false;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState == PlayerEntityState.Dodge)
                {
                    dodged = true;
                    input.Dodge = false;
                    ActionPhase phase = machine.CurrentActionPhase;

                    // Accepted damage interrupts the dodge with hitstun, so hit it only once, in Recovery.
                    if (phase == ActionPhase.Active || (phase == ActionPhase.Recovery && accepted.Count == 0))
                    {
                        Dictionary<ActionPhase, int> bucket = hurtbox.TryApplyDamage(1) ? accepted : rejected;
                        bucket[phase] = bucket.TryGetValue(phase, out int count) ? count + 1 : 1;
                    }
                }
                else if (dodged)
                {
                    finished = true;
                }
            }, () => finished);

            Assert.That(rejected.ContainsKey(ActionPhase.Active), Is.True);
            Assert.That(accepted.ContainsKey(ActionPhase.Active), Is.False);
            Assert.That(accepted.ContainsKey(ActionPhase.Recovery), Is.True);
            Assert.That(rejected.ContainsKey(ActionPhase.Recovery), Is.False);
            Assert.That(player.Health, Is.EqualTo(health - accepted.Values.Sum()));
            Assert.That(hurtbox.TryApplyDamage(1), Is.True);
        }

        private static void PlaceEnemy(
            EnemyNetworkEntityComponent enemy,
            PlayerNetworkEntityComponent player,
            Vector2 offset)
        {
            enemy.transform.position = player.transform.position + (Vector3)offset;
            Physics2D.SyncTransforms();
        }

        private static ScriptedInputReader UseScriptedInput()
        {
            var reader = new ScriptedInputReader();
            typeof(PlayerNetworkInputComponent)
                .GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(Object.FindFirstObjectByType<PlayerNetworkInputComponent>(), reader);
            return reader;
        }

        private sealed class ScriptedInputReader : ILocalInputReader
        {
            public Vector2 Move;
            public bool Attack;
            public bool Dodge;
            public bool CycleAttack;

            public void Capture() { }

            public T ReadValue<T>(string actionPath) where T : struct =>
                typeof(T) == typeof(Vector2) ? (T)(object)Move : default;

            public LocalButtonStateData ReadButton(string actionPath)
            {
                bool isHeld = actionPath == PlayerInputActionConstants.Attack ? Attack :
                    actionPath == PlayerInputActionConstants.CycleAttack ? CycleAttack : Dodge;
                return new LocalButtonStateData(isHeld, false, false, false);
            }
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
            _tickDriver = new GameObject("Combat damage forward tick driver").AddComponent<ForwardTickDriver>();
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
