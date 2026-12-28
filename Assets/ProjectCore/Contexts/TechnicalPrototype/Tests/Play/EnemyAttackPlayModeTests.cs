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
    public sealed class EnemyAttackPlayModeTests
    {
        private const int EnemyAttackDamage = 5;
        private const int ShortAttackActionId = 100;
        private const int DashAttackActionId = 101;
        private const int ShortAttackTotalTicks = 42;
        private const int DashAttackTotalTicks = 75;
        private const int DashAttackActiveTicks = 30;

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
        public IEnumerator SoloEnemyHitsStandingPlayerOnlyInActiveOncePerExecutionAndSparesEnemies()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: false);
            EnemyNetworkEntityComponent bystander = SpawnEnemy(dash: false);
            var machine = enemy.GetComponentInChildren<EnemyEntityStateMachine>();
            var probe = enemy.GetComponentInChildren<CombatHitProbeComponent>();
            var input = enemy.GetComponent<EnemyInputSourceComponent>();
            var phasesAtDamage = new List<ActionPhase>();
            var stateAtDamage = new List<EnemyEntityState>();
            bool placed = false;
            int lastHealth = player.Health;
            int maxHitCount = 0;
            int finishedExecutions = 0;
            bool inputEmptyInAttack = true;
            bool wasAttacking = false;
            int attackTicks = 0;
            int attackTicksOfExecution = 0;
            var attackLengths = new List<int>();
            bool damageOutsideAttack = false;
            uint lastExecutionId = 0;
            bool executionIdsConsecutive = true;

            yield return RunTickSequence(() =>
            {
                if (!placed)
                {
                    PlaceEnemy(enemy, player, new Vector2(0.5f, 0f));
                    PlaceEnemy(bystander, player, new Vector2(0.6f, 0.15f));
                    bystander.GetComponent<IEnemyBehaviourStateMutator>().ChangeState(EnemyBehaviourStateType.Disabled);
                    placed = true;
                }

                int health = player.Health;

                if (health != lastHealth)
                {
                    Assert.That(lastHealth - health, Is.EqualTo(EnemyAttackDamage));
                    phasesAtDamage.Add(machine.CurrentActionPhase);
                    stateAtDamage.Add(enemy.CurrentEntityState);
                    lastHealth = health;
                }

                bool attacking = enemy.CurrentEntityState == EnemyEntityState.Attack;

                if (attacking)
                {
                    attackTicks++;
                    attackTicksOfExecution++;
                    maxHitCount = Math.Max(maxHitCount, probe.HitCount);

                    if (!wasAttacking)
                    {
                        Assert.That(enemy.CombatAction.ActionId, Is.EqualTo(ShortAttackActionId));
                        executionIdsConsecutive &= enemy.CombatAction.ExecutionId == lastExecutionId + 1;
                        lastExecutionId = enemy.CombatAction.ExecutionId;
                    }
                    else if (input.TryGetInput(out EnemyInputFrameData frame))
                    {
                        // The AI makes no decisions while an action runs.
                        inputEmptyInAttack &= frame.Direction == Vector2.zero && !frame.IsAttackRequested;
                    }
                }
                else if (wasAttacking)
                {
                    finishedExecutions++;
                    attackLengths.Add(attackTicksOfExecution);
                    attackTicksOfExecution = 0;
                    Assert.That(enemy.CombatAction.ActionId, Is.Zero);
                }

                damageOutsideAttack |= health != player.Health;
                wasAttacking = attacking;
            }, () => finishedExecutions >= 3, timeoutSeconds: 25f);

            Assert.That(phasesAtDamage, Is.EqualTo(Enumerable.Repeat(ActionPhase.Active, 3)));
            Assert.That(stateAtDamage, Is.EqualTo(Enumerable.Repeat(EnemyEntityState.Attack, 3)));
            Assert.That(player.Health, Is.EqualTo(100 - 3 * EnemyAttackDamage));
            Assert.That(maxHitCount, Is.EqualTo(1));
            Assert.That(inputEmptyInAttack, Is.True);
            Assert.That(executionIdsConsecutive, Is.True);
            Assert.That(attackLengths.All(length => length == ShortAttackTotalTicks), Is.True, string.Join(",", attackLengths));
            Assert.That(bystander.Health, Is.EqualTo(50));
            Assert.That(enemy.Health, Is.EqualTo(50));
            Assert.That(damageOutsideAttack, Is.False);
        }

        [UnityTest]
        public IEnumerator SoloInvulnerablePlayerRejectsTheHitAndNextExecutionHitsAgain()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: false);
            var probe = enemy.GetComponentInChildren<CombatHitProbeComponent>();
            bool placed = false;
            bool wasAttacking = false;
            int finishedExecutions = 0;
            int healthAfterFirst = -1;
            int hitCountFirst = -1;
            int hitCountSecond = -1;

            yield return RunTickSequence(() =>
            {
                if (!placed)
                {
                    PlaceEnemy(enemy, player, new Vector2(0.5f, 0f));
                    placed = true;
                }

                bool attacking = enemy.CurrentEntityState == EnemyEntityState.Attack;

                if (attacking && !wasAttacking && finishedExecutions == 0)
                {
                    // Invulnerability covers the whole Active window (18..23) of the first execution.
                    player.GetComponent<ICombatInvulnerabilityMutator>().StartInvulnerability(8, 30);
                }

                if (attacking && finishedExecutions == 1)
                {
                    hitCountSecond = Math.Max(hitCountSecond, probe.HitCount);
                }

                if (!attacking && wasAttacking)
                {
                    finishedExecutions++;

                    if (finishedExecutions == 1)
                    {
                        healthAfterFirst = player.Health;
                        hitCountFirst = probe.HitCount;
                    }
                }

                wasAttacking = attacking;
            }, () => finishedExecutions >= 2, timeoutSeconds: 25f);

            Assert.That(healthAfterFirst, Is.EqualTo(100));
            Assert.That(hitCountFirst, Is.Zero);
            Assert.That(hitCountSecond, Is.EqualTo(1));
            Assert.That(player.Health, Is.EqualTo(100 - EnemyAttackDamage));
        }

        [UnityTest]
        public IEnumerator SoloLethalEnemyHitKillsPlayerAndEnemiesStopAttacking()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: false);
            bool placed = false;
            int ticksAfterDeath = 0;
            int executionsAtDeath = 0;
            int maxHealthAfterDeath = 0;

            yield return RunTickSequence(() =>
            {
                if (!placed)
                {
                    PlaceEnemy(enemy, player, new Vector2(0.5f, 0f));
                    player.GetComponent<ICombatHealthMutator>().SetCombatHealth(new CombatHealthStateModel { Health = EnemyAttackDamage });
                    placed = true;
                }

                if (player.IsDead)
                {
                    if (ticksAfterDeath == 0)
                    {
                        executionsAtDeath = (int)enemy.CombatAction.ExecutionId;
                    }

                    ticksAfterDeath++;
                    maxHealthAfterDeath = Math.Max(maxHealthAfterDeath, player.Health);
                }
            }, () => ticksAfterDeath >= 200, timeoutSeconds: 25f);

            Assert.That(player.IsDead, Is.True);
            Assert.That(player.CurrentState, Is.EqualTo(PlayerEntityState.Dead));
            Assert.That(maxHealthAfterDeath, Is.Zero);
            Assert.That(executionsAtDeath, Is.EqualTo(1));
            Assert.That(enemy.CombatAction.ExecutionId, Is.EqualTo((uint)executionsAtDeath));
            Assert.That(enemy.CurrentBehaviourState, Is.Not.EqualTo(EnemyBehaviourStateType.Chasing));
        }

        [UnityTest]
        public IEnumerator SoloDisabledAiDoesNotAttackAPlayerInRange()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: false);
            int ticks = 0;
            bool placed = false;

            yield return RunTickSequence(() =>
            {
                if (!placed)
                {
                    PlaceEnemy(enemy, player, new Vector2(0.5f, 0f));
                    enemy.GetComponent<IEnemyBehaviourStateMutator>().ChangeState(EnemyBehaviourStateType.Disabled);
                    placed = true;
                }

                ticks++;
                Assert.That(enemy.CurrentEntityState, Is.Not.EqualTo(EnemyEntityState.Attack));
            }, () => ticks >= 180, timeoutSeconds: 15f);

            Assert.That(enemy.CombatAction.ExecutionId, Is.Zero);
            Assert.That(player.Health, Is.EqualTo(100));
        }

        [UnityTest]
        public IEnumerator SoloDashEnemyAttacksOnceThroughTheWholeFlightWithoutGaps()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: true);
            var machine = enemy.GetComponentInChildren<EnemyEntityStateMachine>();
            var probe = enemy.GetComponentInChildren<CombatHitProbeComponent>();
            yield return ArrangeDash(enemy);
            int healthBeforeDash = player.Health;

            var ticks = new List<DashTick>();
            bool leftDash = false;
            EnemyEntityState previous = enemy.CurrentEntityState;
            var healthChanges = new List<int>();
            int lastHealth = player.Health;
            Vector3 beforeDash = enemy.transform.position;

            yield return RunTickSequence(() =>
            {
                EnemyEntityState current = enemy.CurrentEntityState;

                if (player.Health != lastHealth)
                {
                    healthChanges.Add(lastHealth - player.Health);
                    lastHealth = player.Health;
                }

                if (current != EnemyEntityState.Dash && ticks.Count == 0)
                {
                    beforeDash = enemy.transform.position;
                }

                if (current == EnemyEntityState.Dash)
                {
                    ticks.Add(new DashTick
                    {
                        Phase = machine.CurrentActionPhase,
                        HasHitbox = probe.HasHitbox,
                        Root = enemy.transform.position,
                        Center = probe.HasHitbox ? probe.LastHitbox.Center : Vector2.zero,
                        HitCount = probe.HitCount,
                        ActionId = enemy.CombatAction.ActionId,
                    });
                }
                else if (previous == EnemyEntityState.Dash)
                {
                    leftDash = true;
                }

                previous = current;
            }, () => leftDash, timeoutSeconds: 25f);

            Assert.That(ticks.Count, Is.EqualTo(DashAttackTotalTicks));
            // The transition tick already belongs to Preparation, so the approach speed must not move the body.
            Assert.That(Vector3.Distance(beforeDash, ticks[0].Root), Is.LessThan(1e-3f));
            Assert.That(ticks.All(tick => tick.ActionId == DashAttackActionId), Is.True);

            int[] hitboxIndexes = Enumerable.Range(0, ticks.Count).Where(i => ticks[i].HasHitbox).ToArray();
            Assert.That(hitboxIndexes.Length, Is.EqualTo(DashAttackActiveTicks));
            Assert.That(hitboxIndexes[^1] - hitboxIndexes[0], Is.EqualTo(DashAttackActiveTicks - 1));
            Assert.That(hitboxIndexes.All(i => ticks[i].Phase == ActionPhase.Active), Is.True);
            Assert.That(ticks.Where((tick, i) => !tick.HasHitbox && tick.Phase == ActionPhase.Active).Count(), Is.Zero);

            Vector2 anchor = ticks[hitboxIndexes[0]].Center - (Vector2)ticks[hitboxIndexes[0]].Root;
            Assert.That(anchor.magnitude, Is.EqualTo(0.2f).Within(1e-3f));

            for (int n = 0; n < hitboxIndexes.Length; n++)
            {
                DashTick tick = ticks[hitboxIndexes[n]];
                // The hitbox follows the flying body by a constant offset.
                Assert.That((tick.Center - (Vector2)tick.Root - anchor).magnitude, Is.LessThan(1e-3f));

                if (n > 0)
                {
                    DashTick before = ticks[hitboxIndexes[n - 1]];
                    float step = Vector2.Distance(before.Center, tick.Center);
                    Assert.That(step, Is.GreaterThan(0f));
                    Assert.That(step, Is.LessThanOrEqualTo(0.45f));
                }
            }

            for (int i = 1; i < ticks.Count; i++)
            {
                if (!ticks[i].HasHitbox && (i < hitboxIndexes[0] || i > hitboxIndexes[^1] + 1))
                {
                    Assert.That(
                        Vector3.Distance(ticks[i].Root, ticks[i - 1].Root),
                        Is.LessThan(1e-3f),
                        $"The body must stand still outside the flight (tick {i}).");
                }
            }

            Assert.That(Vector3.Distance(ticks[0].Root, ticks[^1].Root), Is.EqualTo(2.5f).Within(0.35f));
            Assert.That(ticks.Max(tick => tick.HitCount), Is.EqualTo(1));
            Assert.That(healthChanges, Is.EqualTo(new[] { EnemyAttackDamage }));
            // Sampled in the tick scenario: the enemy keeps attacking once the dash is over.
            Assert.That(lastHealth, Is.EqualTo(healthBeforeDash - EnemyAttackDamage));
        }

        [UnityTest]
        public IEnumerator SoloDashEnemyAttacksWithShortAttackWhenClose()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: true);
            bool placed = false;
            bool attacked = false;
            bool dashed = false;

            yield return RunTickSequence(() =>
            {
                if (!placed)
                {
                    PlaceEnemy(enemy, player, new Vector2(0.5f, 0f));
                    placed = true;
                }

                dashed |= enemy.CurrentEntityState == EnemyEntityState.Dash;
                attacked |= enemy.CurrentEntityState == EnemyEntityState.Attack &&
                    enemy.CombatAction.ActionId == ShortAttackActionId;
            }, () => attacked, timeoutSeconds: 25f);

            Assert.That(attacked, Is.True);
            Assert.That(dashed, Is.False);
        }

        [UnityTest]
        public IEnumerator SoloEnemyKilledEarlyInPreparationNeverHitsAndClearsTheAction()
        {
            return RunKilledInPreparation(40);
        }

        [UnityTest]
        public IEnumerator SoloEnemyKilledOnLastPreparationTickNeverHitsAndClearsTheAction()
        {
            return RunKilledInPreparation(25);
        }

        private IEnumerator RunKilledInPreparation(int killAtRemainingTicks)
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: false);
            var machine = enemy.GetComponentInChildren<EnemyEntityStateMachine>();
            var probe = enemy.GetComponentInChildren<CombatHitProbeComponent>();
            var hurtbox = enemy.GetComponentInChildren<CombatHurtboxComponent>();
            bool placed = false;
            bool killed = false;
            int ticksAfterKill = 0;
            bool hitboxSeen = false;
            bool actionClearedWhileDead = true;

            yield return RunTickSequence(() =>
            {
                if (!placed)
                {
                    PlaceEnemy(enemy, player, new Vector2(0.5f, 0f));
                    placed = true;
                }

                if (!killed)
                {
                    if (enemy.CurrentEntityState == EnemyEntityState.Attack &&
                        machine.CurrentActionPhase == ActionPhase.Preparation &&
                        enemy.ActionRemainingTicks <= killAtRemainingTicks)
                    {
                        for (int i = 0; i < 5; i++)
                        {
                            hurtbox.TryApplyDamage(10);
                        }

                        Assert.That(enemy.IsDead, Is.True);
                        killed = true;
                    }

                    return;
                }

                ticksAfterKill++;
                hitboxSeen |= probe.HasHitbox;
                actionClearedWhileDead &= enemy.CombatAction.ActionId == 0;
            }, () => ticksAfterKill >= ShortAttackTotalTicks, timeoutSeconds: 25f);

            Assert.That(enemy.CurrentEntityState, Is.EqualTo(EnemyEntityState.Dead));
            Assert.That(actionClearedWhileDead, Is.True);
            Assert.That(hitboxSeen, Is.False);
            Assert.That(player.Health, Is.EqualTo(100));
            Assert.That(enemy.ActionRemainingTicks, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SoloDashEnemyKilledInFlightStopsMovementAndDash()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            EnemyNetworkEntityComponent enemy = SpawnEnemy(dash: true);
            var machine = enemy.GetComponentInChildren<EnemyEntityStateMachine>();
            var probe = enemy.GetComponentInChildren<CombatHitProbeComponent>();
            var hurtbox = enemy.GetComponentInChildren<CombatHurtboxComponent>();
            yield return ArrangeDash(enemy);

            bool killed = false;
            int ticksAfterKill = 0;
            int healthAtKill = 0;
            Vector3 positionAtKill = default;
            bool moved = false;
            bool hitboxSeen = false;
            bool actionClearedWhileDead = true;
            int healthAfter = 0;

            yield return RunTickSequence(() =>
            {
                if (!killed)
                {
                    if (enemy.CurrentEntityState == EnemyEntityState.Dash &&
                        machine.CurrentActionPhase == ActionPhase.Active &&
                        probe.HasHitbox)
                    {
                        for (int i = 0; i < 5; i++)
                        {
                            hurtbox.TryApplyDamage(10);
                        }

                        killed = true;
                        healthAtKill = player.Health;
                        positionAtKill = enemy.transform.position;
                    }

                    return;
                }

                ticksAfterKill++;
                moved |= Vector3.Distance(enemy.transform.position, positionAtKill) > 1e-3f;
                hitboxSeen |= probe.HasHitbox && ticksAfterKill > 1;
                actionClearedWhileDead &= enemy.CombatAction.ActionId == 0;
                healthAfter = player.Health;
            }, () => ticksAfterKill >= 20, timeoutSeconds: 25f);

            Assert.That(enemy.CurrentEntityState, Is.EqualTo(EnemyEntityState.Dead));
            Assert.That(enemy.DashActionTimer.IsRunning, Is.False);
            Assert.That(actionClearedWhileDead, Is.True);
            Assert.That(hitboxSeen, Is.False);
            Assert.That(moved, Is.False);
            Assert.That(healthAfter, Is.EqualTo(healthAtKill));
        }

        private struct DashTick
        {
            public ActionPhase Phase;
            public bool HasHitbox;
            public Vector3 Root;
            public Vector2 Center;
            public int HitCount;
            public ushort ActionId;
        }

        private static void PlaceEnemy(
            EnemyNetworkEntityComponent enemy,
            PlayerNetworkEntityComponent player,
            Vector2 offset)
        {
            enemy.transform.position = player.transform.position + (Vector3)offset;
            Physics2D.SyncTransforms();
        }

        private static IEnumerator WaitSeconds(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;

            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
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
                enemy.transform.position = FindPlayer().transform.position + new Vector3(0.05f, 0.09f, 0f);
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
            BaseNetworkEntityRoot player = FindPlayer();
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

        private static T Resolve<T>()
        {
            return Object.FindFirstObjectByType<SceneContext>().Container.Resolve<T>();
        }

        private static PlayerNetworkEntityComponent FindPlayer()
        {
            return (PlayerNetworkEntityComponent)Resolve<NetworkEntityRegistry>()
                .GetByType(PlayerNetworkEntityConstants.Player).Single();
        }

        private static EnemyNetworkEntityComponent SpawnEnemy(bool dash)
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

        private IEnumerator RunTickSequence(Action work, Func<bool> complete, float timeoutSeconds = 10f)
        {
            Assert.That(_tickDriver, Is.Null);
            _tickDriver = new GameObject("Enemy attack forward tick driver").AddComponent<ForwardTickDriver>();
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
