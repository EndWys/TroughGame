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
    public sealed class PlayerAttackSelectionPlayModeTests
    {
        private static readonly int[] Damage = { 10, 8, 15 };
        private static readonly int[] HitstunTicks = { 24, 18, 30 };
        private static readonly int[] HitstopTicks = { 5, 3, 8 };
        // Sword 12+6+18, Spin 15+9+21, Thrust 9+6+24 ticks at 60 Hz.
        private static readonly int[] TotalTicks = { 36, 45, 39 };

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
        public IEnumerator SoloEachSlotStartsItsActionWithItsDurationAndDamageOnlyInActive()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedInputReader input = UseScriptedInput();
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            Assert.That(player.SelectedAttackIndex, Is.Zero);

            for (int slot = 0; slot < 3; slot++)
            {
                if (slot > 0)
                {
                    yield return Cycle(player, input, slot);
                }

                yield return Place(player, new[] { enemy }, new[] { new Vector2(0.7f, 0f) });
                int before = enemy.Health;
                var result = new AttackResult();
                yield return PerformAttack(player, input, result, new[] { enemy });

                Assert.That(result.ActionId, Is.EqualTo(slot + 1), $"slot {slot}");
                Assert.That(result.StateTicks, Is.EqualTo(TotalTicks[slot]), $"slot {slot}");
                Assert.That(before - enemy.Health, Is.EqualTo(Damage[slot]), $"slot {slot}");
                Assert.That(result.DamagePhases, Is.EqualTo(new[] { ActionPhase.Active }), $"slot {slot}");
                Assert.That(result.MaxHitCount, Is.EqualTo(1), $"slot {slot}");
                Assert.That(enemy.CombatHitReaction.HitstunTicks, Is.EqualTo(HitstunTicks[slot]), $"slot {slot}");
                Assert.That(enemy.CombatHitReaction.ReceivedHitstopTicks, Is.EqualTo(HitstopTicks[slot]), $"slot {slot}");
                Assert.That(player.CombatHitReaction.ConfirmedHitstopTicks, Is.EqualTo(HitstopTicks[slot]), $"slot {slot}");
                Assert.That(player.SelectedAttackIndex, Is.EqualTo(slot));
            }

            yield return Cycle(player, input, 0);
            Assert.That(player.SelectedAttackIndex, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SoloAttackZonesMatchTheirShapes()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedInputReader input = UseScriptedInput();
            // Behind, side, close in front, far in front, out of reach.
            Vector2[] offsets =
            {
                new Vector2(-0.8f, 0f), new Vector2(0f, 0.8f), new Vector2(0.7f, 0f),
                new Vector2(1.6f, 0f), new Vector2(2.2f, 0f),
            };
            bool[][] expected =
            {
                new[] { false, false, true, false, false },
                new[] { true, true, true, false, false },
                new[] { false, false, true, true, false },
            };
            EnemyNetworkEntityComponent[] enemies = offsets.Select(_ => SpawnEnemy()).ToArray();
            int[] healthBefore = enemies.Select(enemy => enemy.Health).ToArray();

            for (int slot = 0; slot < 3; slot++)
            {
                if (slot > 0)
                {
                    yield return Cycle(player, input, slot);
                }

                yield return Place(player, enemies, offsets);
                healthBefore = enemies.Select(enemy => enemy.Health).ToArray();
                var result = new AttackResult();
                yield return PerformAttack(player, input, result, enemies);

                for (int index = 0; index < enemies.Length; index++)
                {
                    int lost = healthBefore[index] - enemies[index].Health;
                    Assert.That(lost, Is.EqualTo(expected[slot][index] ? Damage[slot] : 0),
                        $"slot {slot} target {offsets[index]}");
                }

                Assert.That(result.MaxHitCount, Is.EqualTo(expected[slot].Count(hit => hit)), $"slot {slot}");
            }
        }

        [UnityTest]
        public IEnumerator SoloSelectionIsRejectedDuringAttackAndChainKeepsTheAttackType()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedInputReader input = UseScriptedInput();
            yield return Cycle(player, input, 1);
            yield return Cycle(player, input, 2);

            // Thrust: cycle presses every other tick through the whole attack, with a chained second execution.
            var seenPhases = new HashSet<ActionPhase>();
            uint firstExecution = 0;
            uint lastExecution = 0;
            int attackTicks = 0;
            int presses = 0;
            bool started = false;
            bool finished = false;
            bool sawRejection = false;
            var machine = player.GetComponentInChildren<PlayerEntityStateMachine>();
            input.Move = Vector2.right;
            input.Attack = true;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState == PlayerEntityState.Attack)
                {
                    if (!started)
                    {
                        started = true;
                        firstExecution = player.CombatAction.ExecutionId;
                        input.Move = Vector2.zero;
                    }

                    attackTicks++;
                    sawRejection |= player.IsAttackChangeRejected;
                    seenPhases.Add(machine.CurrentActionPhase);
                    lastExecution = player.CombatAction.ExecutionId;
                    Assert.That(player.SelectedAttackIndex, Is.EqualTo(2));
                    Assert.That(player.CombatAction.ActionId, Is.EqualTo((ushort)3));
                    input.CycleAttack = !input.CycleAttack;
                    presses += input.CycleAttack ? 1 : 0;
                    // Thrust Recovery window: ticks 30..35 of 39, i.e. 4..9 ticks remain. The buffer lives 9 ticks.
                    int remaining = player.StateTimerRemainingTicks;
                    input.Attack = remaining >= 4 && remaining <= 8 && lastExecution == firstExecution;
                }
                else if (started)
                {
                    input.CycleAttack = false;
                    input.Attack = false;
                    finished = true;
                }
            }, () => finished, timeoutSeconds: 10f);

            Assert.That(presses, Is.GreaterThan(10));
            Assert.That(sawRejection, Is.True, "a forbidden change gives feedback");
            Assert.That(seenPhases, Is.SupersetOf(new[]
                { ActionPhase.Preparation, ActionPhase.Active, ActionPhase.Recovery }));
            Assert.That(lastExecution, Is.EqualTo(firstExecution + 1), "the chained execution ran");
            Assert.That(attackTicks, Is.GreaterThan(TotalTicks[2]));

            // The feedback ends by itself 1 s (60 ticks) after the last forbidden press.
            int idleTicks = 0;
            bool sawFeedbackAfterAttack = false;
            yield return RunTickSequence(() =>
            {
                sawFeedbackAfterAttack |= player.IsAttackChangeRejected;
                idleTicks++;
            }, () => idleTicks >= 65);
            Assert.That(sawFeedbackAfterAttack, Is.True);
            Assert.That(player.IsAttackChangeRejected, Is.False);

            // After the attack the selection works again.
            yield return Cycle(player, input, 0);
            Assert.That(player.SelectedAttackIndex, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SoloSelectionChangesInDodgeAndIsRejectedWhenDead()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedInputReader input = UseScriptedInput();
            bool dodged = false;
            bool changedInDodge = false;
            bool finished = false;
            input.Move = Vector2.right;
            input.Dodge = true;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState == PlayerEntityState.Dodge)
                {
                    dodged = true;
                    input.Dodge = false;
                    input.CycleAttack = true;
                    changedInDodge |= player.SelectedAttackIndex == 1;
                }
                else if (dodged)
                {
                    input.CycleAttack = false;
                    input.Move = Vector2.zero;
                    finished = true;
                }
            }, () => finished);

            Assert.That(changedInDodge, Is.True);
            Assert.That(player.SelectedAttackIndex, Is.EqualTo(1));

            var hurtbox = player.GetComponentInChildren<CombatHurtboxComponent>();
            bool dead = false;
            int deadTicks = 0;
            input.CycleAttack = false;

            yield return RunTickSequence(() =>
            {
                if (!dead)
                {
                    while (!player.IsDead && hurtbox.TryApplyDamage(50)) { }
                    dead = player.CurrentState == PlayerEntityState.Dead;
                    return;
                }

                // Toggle so that every second tick is a new press edge.
                input.CycleAttack = !input.CycleAttack;
                deadTicks++;
            }, () => deadTicks >= 20);

            Assert.That(player.CurrentState, Is.EqualTo(PlayerEntityState.Dead));
            Assert.That(player.SelectedAttackIndex, Is.EqualTo(1));
        }

        private sealed class AttackResult
        {
            public ushort ActionId;
            public int StateTicks;
            public int MaxHitCount;
            public readonly List<ActionPhase> DamagePhases = new List<ActionPhase>();
        }

        /// <summary>Presses CycleAttack until the target slot is selected, then releases it.</summary>
        private IEnumerator Cycle(PlayerNetworkEntityComponent player, ScriptedInputReader input, int targetSlot)
        {
            input.CycleAttack = true;

            // Toggling gives a fresh press edge every second tick, so several steps are possible.
            yield return RunTickSequence(
                () => input.CycleAttack = !input.CycleAttack,
                () => player.SelectedAttackIndex == targetSlot);

            input.CycleAttack = false;
            yield return WaitTicks(3);
        }

        private IEnumerator WaitTicks(int count)
        {
            int ticks = 0;
            yield return RunTickSequence(() => ticks++, () => ticks >= count);
        }

        private IEnumerator Place(
            PlayerNetworkEntityComponent player,
            EnemyNetworkEntityComponent[] enemies,
            Vector2[] offsets)
        {
            bool done = false;

            yield return RunTickSequence(() =>
            {
                for (int index = 0; index < enemies.Length; index++)
                {
                    PlaceEnemy(enemies[index], player, offsets[index]);
                    enemies[index].GetComponent<IEnemyBehaviourStateMutator>()
                        .ChangeState(EnemyBehaviourStateType.Disabled);
                }

                done = true;
            }, () => done);

            yield return WaitTicks(2);
        }

        private IEnumerator PerformAttack(
            PlayerNetworkEntityComponent player,
            ScriptedInputReader input,
            AttackResult result,
            EnemyNetworkEntityComponent[] enemies)
        {
            var machine = player.GetComponentInChildren<PlayerEntityStateMachine>();
            var probe = player.GetComponentInChildren<CombatHitProbeComponent>();
            int[] last = enemies.Select(enemy => enemy.Health).ToArray();
            bool started = false;
            bool finished = false;
            input.Move = Vector2.right;
            input.Attack = true;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState == PlayerEntityState.Attack)
                {
                    started = true;
                    input.Attack = false;
                    input.Move = Vector2.zero;
                    result.StateTicks++;
                    result.ActionId = player.CombatAction.ActionId;

                    if (machine.CurrentActionPhase == ActionPhase.Active)
                    {
                        // The probe clears its ledger on the first Active tick of a new execution.
                        result.MaxHitCount = Math.Max(result.MaxHitCount, probe.HitCount);
                    }

                    for (int index = 0; index < enemies.Length; index++)
                    {
                        if (enemies[index].Health != last[index])
                        {
                            result.DamagePhases.Add(machine.CurrentActionPhase);
                            last[index] = enemies[index].Health;
                        }
                    }
                }
                else if (started)
                {
                    finished = true;
                }
            }, () => finished, timeoutSeconds: 8f);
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
