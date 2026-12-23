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
    public sealed class CombatHitReactionPlayModeTests
    {
        private const int PlayerHitstunTicks = 15;
        private const int EnemyHitstunTicks = 24;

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
        public IEnumerator SoloPlayerHitstunInterruptsAttackProtectsAgainstRepeatsAndDoesNotExtend()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            var hurtbox = player.GetComponentInChildren<CombatHurtboxComponent>();
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            ScriptedInputReader input = UseScriptedInput();
            input.Attack = true;
            int t0 = -1;
            int hitstunTicks = 0;
            int targetTickAfterFirst = 0;
            int targetTickAfterSecond = 0;
            uint idAfterFirst = 0;
            uint idAfterSecond = 0;
            int healthAfterFirst = 0;
            int healthAfterSecond = 0;
            int healthAfterThird = 0;
            ushort actionIdInStun = 99;
            Vector3 positionDuringStunStart = default;
            Vector3 positionDuringStunEnd = default;
            Vector3 positionAfterStun = default;
            bool protectedStunStarted = false;
            bool secondStunStarted = false;
            bool finished = false;

            yield return RunTickSequence(() =>
            {
                enemy.ChangeState(EnemyBehaviourStateType.Disabled);
                int now = (int)_runner.Tick.Raw;

                if (t0 < 0)
                {
                    if (player.CurrentState == PlayerEntityState.Attack && player.CombatAction.ActionId != 0)
                    {
                        input.Attack = false;
                        t0 = now;
                        Assert.That(hurtbox.TryApplyDamage(5), Is.True);
                        targetTickAfterFirst = player.CombatHitReaction.HitstunTimer.TargetTick ?? 0;
                        idAfterFirst = player.CombatHitReaction.ReceivedHitId;
                        healthAfterFirst = player.Health;
                    }

                    return;
                }

                int dt = now - t0;

                if (player.CurrentState == PlayerEntityState.Hitstun && dt < PlayerHitstunTicks + 6)
                {
                    hitstunTicks++;
                    actionIdInStun = player.CombatAction.ActionId;
                }

                if (dt == 2) input.Move = Vector2.right;
                if (dt == 3)
                {
                    positionDuringStunStart = player.transform.position;
                    Assert.That(hurtbox.TryApplyDamage(5), Is.True);
                    targetTickAfterSecond = player.CombatHitReaction.HitstunTimer.TargetTick ?? 0;
                    idAfterSecond = player.CombatHitReaction.ReceivedHitId;
                    healthAfterSecond = player.Health;
                }

                if (dt == 10) positionDuringStunEnd = player.transform.position;
                if (dt == 25) positionAfterStun = player.transform.position;

                if (dt == 26)
                {
                    input.Move = Vector2.zero;
                }

                if (dt == 30)
                {
                    // Hitstun is over but the protection interval (60 ticks) is not.
                    Assert.That(player.CurrentState, Is.Not.EqualTo(PlayerEntityState.Hitstun));
                    Assert.That(hurtbox.TryApplyDamage(5), Is.True);
                    healthAfterThird = player.Health;
                }

                if (dt >= 31 && dt <= 40 && player.CurrentState == PlayerEntityState.Hitstun)
                {
                    protectedStunStarted = true;
                }

                if (dt == 61)
                {
                    Assert.That(hurtbox.TryApplyDamage(5), Is.True);
                }

                if (dt >= 63 && dt <= 66 && player.CurrentState == PlayerEntityState.Hitstun)
                {
                    secondStunStarted = true;
                }

                if (dt >= 70)
                {
                    finished = true;
                }
            }, () => finished, timeoutSeconds: 10f);

            Assert.That(actionIdInStun, Is.Zero, "Hitstun must interrupt the attack and clear the action.");
            Assert.That(hitstunTicks, Is.InRange(PlayerHitstunTicks - 2, PlayerHitstunTicks + 1));
            Assert.That(healthAfterSecond, Is.EqualTo(healthAfterFirst - 5));
            Assert.That(healthAfterThird, Is.EqualTo(healthAfterSecond - 5));
            Assert.That(idAfterSecond, Is.EqualTo(idAfterFirst + 1));
            Assert.That(targetTickAfterSecond, Is.EqualTo(targetTickAfterFirst), "Hitstun inside protection must not extend.");
            Assert.That(positionDuringStunEnd, Is.EqualTo(positionDuringStunStart), "Movement is blocked during hitstun.");
            Assert.That(positionAfterStun.x, Is.GreaterThan(positionDuringStunEnd.x), "Actions return after hitstun.");
            Assert.That(protectedStunStarted, Is.False, "A hit inside protection must not start a new hitstun.");
            Assert.That(secondStunStarted, Is.True, "A hit after protection starts a new hitstun.");
        }

        [UnityTest]
        public IEnumerator SoloHitInDodgePreparationInterruptsTheDodgeAndRemovesItsInvulnerability()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            var hurtbox = player.GetComponentInChildren<CombatHurtboxComponent>();
            ScriptedInputReader input = UseScriptedInput();
            input.Move = Vector2.right;
            input.Dodge = true;
            bool hit = false;
            bool stunnedAfterHit = false;
            bool invulnerableInStun = true;
            bool finished = false;
            int ticksSinceHit = 0;

            yield return RunTickSequence(() =>
            {
                if (!hit)
                {
                    if (player.CurrentState == PlayerEntityState.Dodge)
                    {
                        input.Dodge = false;
                        Assert.That(hurtbox.TryApplyDamage(5), Is.True, "Preparation damage is accepted.");
                        hit = true;
                    }

                    return;
                }

                ticksSinceHit++;
                if (player.CurrentState == PlayerEntityState.Hitstun)
                {
                    stunnedAfterHit = true;
                    invulnerableInStun &= player.IsInvulnerable;
                }

                if (ticksSinceHit > 30)
                {
                    finished = true;
                }
            }, () => finished, timeoutSeconds: 10f);

            Assert.That(stunnedAfterHit, Is.True);
            Assert.That(invulnerableInStun, Is.False);
        }

        [UnityTest]
        public IEnumerator SoloEnemyWithShortProtectionStaysStunnedWhileHitOftenAndThenRecovers()
        {
            yield return StartSolo();

            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            var hurtbox = enemy.GetComponentInChildren<CombatHurtboxComponent>();
            int t0 = -1;
            bool alwaysStunned = true;
            bool recovered = false;
            bool finished = false;
            int lastStunTick = -1;

            yield return RunTickSequence(() =>
            {
                enemy.ChangeState(EnemyBehaviourStateType.Disabled);
                int now = (int)_runner.Tick.Raw;

                if (t0 < 0)
                {
                    t0 = now;
                }

                int dt = now - t0;

                if (dt % 15 == 0 && dt <= 60)
                {
                    Assert.That(hurtbox.TryApplyDamage(1), Is.True);
                }

                bool stunned = enemy.CurrentEntityState == EnemyEntityState.Hitstun;

                if (dt >= 2 && dt <= 60 + EnemyHitstunTicks - 3)
                {
                    alwaysStunned &= stunned;
                }

                if (stunned) lastStunTick = dt;
                if (dt >= 60 + EnemyHitstunTicks + 3)
                {
                    recovered = !stunned;
                    finished = true;
                }
            }, () => finished, timeoutSeconds: 10f);

            Assert.That(alwaysStunned, Is.True);
            Assert.That(recovered, Is.True);
            Assert.That(lastStunTick, Is.InRange(60 + EnemyHitstunTicks - 2, 60 + EnemyHitstunTicks + 1));
            Assert.That(enemy.CurrentEntityState, Is.Not.EqualTo(EnemyEntityState.Hitstun));
        }

        // RQ-002 with RQ-005: a Dodge pressed during Hitstun lives 0.15 s (9 ticks) like any other command. For a hit at
        // tick H the state leaves Hitstun at H+15 and reads the buffer from H+16, so only a press from H+8 on survives.
        [UnityTest]
        public IEnumerator SoloDodgePressedDuringHitstunRunsOnlyWhenItsBufferOutlivesTheReaction()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            var hurtbox = player.GetComponentInChildren<CombatHurtboxComponent>();
            int[] pressOffsets = { 0, 7, 8 };
            var dodged = new bool[pressOffsets.Length];
            int trial = 0;
            int hitTick = -1;

            yield return RunTickSequence(() =>
            {
                int now = (int)_runner.Tick.Raw;

                if (hitTick < 0)
                {
                    Assert.That(player.CurrentState, Is.EqualTo(PlayerEntityState.Idle));
                    Assert.That(hurtbox.TryApplyDamage(1), Is.True);
                    hitTick = now;
                }

                int dt = now - hitTick;

                if (dt == pressOffsets[trial])
                {
                    player.SetBufferedCommand(
                        new InputBufferCommandDescriptor(InputCommandConstants.DodgeCommandId),
                        TickTimer.CreateFromSeconds(_runner, InputCommandConstants.BufferLifetimeSeconds));
                }

                dodged[trial] |= player.CurrentState == PlayerEntityState.Dodge;

                // Past the 60-tick protection and any Dodge: the next hit starts a new Hitstun.
                if (dt >= 70)
                {
                    trial++;
                    hitTick = -1;
                }
            }, () => trial >= pressOffsets.Length, timeoutSeconds: 10f);

            Assert.That(dodged, Is.EqualTo(new[] { false, false, true }));
        }

        [UnityTest]
        public IEnumerator SoloLethalHitKillsWithoutHitstunAndRejectedDamageIsNotAnEvent()
        {
            yield return StartSolo();

            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            var hurtbox = enemy.GetComponentInChildren<CombatHurtboxComponent>();
            bool applied = false;
            bool finished = false;
            uint idAfterLethal = 0;
            bool timerRunningAfterLethal = true;
            bool rejected = true;
            uint idAfterRejected = 0;

            yield return RunTickSequence(() =>
            {
                enemy.ChangeState(EnemyBehaviourStateType.Disabled);

                if (!applied)
                {
                    Assert.That(hurtbox.TryApplyDamage(200), Is.True);
                    idAfterLethal = enemy.CombatHitReaction.ReceivedHitId;
                    timerRunningAfterLethal = enemy.CombatHitReaction.HitstunTimer.IsRunning;
                    rejected = hurtbox.TryApplyDamage(5);
                    idAfterRejected = enemy.CombatHitReaction.ReceivedHitId;
                    applied = true;
                    return;
                }

                if (enemy.CurrentEntityState == EnemyEntityState.Dead)
                {
                    finished = true;
                }
            }, () => finished, timeoutSeconds: 10f);

            Assert.That(idAfterLethal, Is.EqualTo(1u));
            Assert.That(timerRunningAfterLethal, Is.False);
            Assert.That(rejected, Is.False);
            Assert.That(idAfterRejected, Is.EqualTo(1u));
        }

        [UnityTest]
        public IEnumerator SoloPlayerHitsEnemyAndHitFeedbackAppearsOnceAndEndsWithoutChangingTheAttackLength()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            var playerFeedback = player.GetComponentInChildren<CombatHitFeedbackComponent>();
            var playerAnimator = player.GetComponentInChildren<Animator>();
            Vector3 playerVisualPosition = playerAnimator.transform.localPosition;
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            var enemyFeedback = enemy.GetComponentInChildren<CombatHitFeedbackComponent>();
            Transform enemyVisual = enemy.transform.Find("Visual");
            Vector3 enemyVisualPosition = enemyVisual.localPosition;
            ScriptedInputReader input = UseScriptedInput();
            input.Move = Vector2.right;
            input.Attack = true;
            bool placed = false;
            bool attacked = false;
            bool finished = false;
            int attackTicks = 0;
            bool sawFlash = false;
            bool sawShake = false;
            bool sawHitstop = false;
            bool sawReceivedHitstop = false;
            bool frozeOnAnotherPose = false;
            var enemyPresenter = enemy.GetComponentInChildren<EnemyAnimatorComponent>();

            void Sample()
            {
                sawFlash |= enemyFeedback.FlashAmount > 0f;
                sawShake |= enemyFeedback.ShakeOffset.sqrMagnitude > 0f;

                sawReceivedHitstop |= enemyFeedback.IsReceivedHitstopActive;
                frozeOnAnotherPose |= enemyFeedback.IsReceivedHitstopActive &&
                    enemyPresenter.CurrentState != EnemyEntityState.Hitstun;

                if (playerFeedback.IsHitstopActive)
                {
                    sawHitstop = true;
                }
            }

            yield return RunTickSequence(() =>
            {
                enemy.ChangeState(EnemyBehaviourStateType.Disabled);

                if (!placed)
                {
                    enemy.transform.position = player.transform.position + new Vector3(0.5f, 0f, 0f);
                    Physics2D.SyncTransforms();
                    placed = true;
                }

                if (player.CurrentState == PlayerEntityState.Attack)
                {
                    attacked = true;
                    attackTicks++;
                    input.Attack = false;
                }
                else if (attacked)
                {
                    finished = true;
                }
            }, () =>
            {
                Sample();
                return finished;
            });

            yield return new WaitForSeconds(0.5f);

            Assert.That(player.CombatHitReaction.ConfirmedHitId, Is.EqualTo(1u));
            Assert.That(enemy.CombatHitReaction.ReceivedHitId, Is.EqualTo(1u));
            Assert.That(enemyFeedback.ReceivedFeedbackCount, Is.EqualTo(1));
            Assert.That(playerFeedback.HitstopFeedbackCount, Is.EqualTo(1));
            Assert.That(sawFlash, Is.True);
            Assert.That(sawShake, Is.True);
            Assert.That(sawHitstop, Is.True);
            Assert.That(sawReceivedHitstop, Is.True, "The target freezes together with the attacker.");
            Assert.That(frozeOnAnotherPose, Is.False, "The freeze starts on the hit pose, not on the pose before the hit.");

            // Re-rendering the same counters must not replay the feedback.
            for (int i = 0; i < 5; i++)
            {
                enemyFeedback.ClientRender();
                playerFeedback.ClientRender();
            }

            Assert.That(enemyFeedback.ReceivedFeedbackCount, Is.EqualTo(1));
            Assert.That(playerFeedback.HitstopFeedbackCount, Is.EqualTo(1));
            Assert.That(enemyFeedback.FlashAmount, Is.Zero);
            Assert.That(enemyFeedback.ShakeOffset, Is.EqualTo(Vector2.zero));
            Assert.That(enemyVisual.localPosition, Is.EqualTo(enemyVisualPosition));
            Assert.That(playerFeedback.IsHitstopActive, Is.False);
            // The feedback no longer writes Animator.speed: hitstop is held by the animation clock.
            Assert.That(playerAnimator.speed, Is.EqualTo(1f));
            Assert.That(playerAnimator.transform.localPosition, Is.EqualTo(playerVisualPosition));

            // Hitstop is presentation only: the attack lasts its configured number of ticks (front attack: 36).
            Assert.That(attackTicks, Is.InRange(35, 38));
        }

        // Hit clip: 2 frames over a 40-tick hitstun, so the frame would change at tick 20, inside the hold (15..35).
        [UnityTest]
        public IEnumerator SoloReceivedHitstopHoldsTheHitIdleAndDeathPosesOfThePlayerAndThenReleasesThem()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            var hurtbox = player.GetComponentInChildren<CombatHurtboxComponent>();
            var feedback = player.GetComponentInChildren<CombatHitFeedbackComponent>();
            var clock = player.GetComponent<CombatAnimationClockComponent>();
            Animator animator = player.GetComponentInChildren<Animator>();
            var hit = new HoldSamples();
            var idle = new HoldSamples();
            var death = new HoldSamples();
            var presenter = player.GetComponentInChildren<PlayerAnimatorComponent>();
            bool frozeOnAnotherPose = false;
            int t0 = -1;
            int dt = 0;

            void Sample()
            {
                bool held = feedback.IsReceivedHitstopActive;
                if (dt >= 17 && dt <= 38) hit.Add(held, clock.HitTime);
                if (dt >= 84 && dt <= 108) idle.Add(held, animator.speed);
                if (dt >= 112) death.Add(held, clock.DeathTime);
                // Both times are zero until the matching reaction is shown.
                PlayerEntityState expected = clock.DeathTime > 0f ? PlayerEntityState.Dead : PlayerEntityState.Hitstun;
                frozeOnAnotherPose |= held && (clock.DeathTime > 0f || clock.IsHitPoseStarted) &&
                    presenter.CurrentAnimationState != expected;
            }

            yield return RunTickSequence(() =>
            {
                if (t0 < 0) t0 = (int)_runner.Tick.Raw;
                dt = (int)_runner.Tick.Raw - t0;

                if (dt == 0) Assert.That(hurtbox.TryApplyDamage(1, new CombatHitImpactData(40, 5)), Is.True);
                if (dt == 15) Assert.That(hurtbox.TryApplyDamage(1, new CombatHitImpactData(15, 20)), Is.True);
                // A weaker hit during the freeze must not shorten it.
                if (dt == 17) Assert.That(hurtbox.TryApplyDamage(1, new CombatHitImpactData(15, 0)), Is.True);

                // The second hit falls on an idle player that is protected from hitstun.
                if (dt == 70) Assert.That(hurtbox.TryApplyDamage(1, new CombatHitImpactData(3, 0)), Is.True);
                if (dt == 82)
                {
                    Assert.That(player.CurrentState, Is.EqualTo(PlayerEntityState.Idle));
                    Assert.That(hurtbox.TryApplyDamage(1, new CombatHitImpactData(3, 20)), Is.True);
                }

                if (dt == 110) Assert.That(hurtbox.TryApplyDamage(byte.MaxValue, new CombatHitImpactData(3, 20)), Is.True);
            }, () =>
            {
                Sample();
                return dt >= 145;
            }, timeoutSeconds: 10f);

            Assert.That(frozeOnAnotherPose, Is.False, "The freeze starts on the hit or death pose.");
            hit.AssertHeldThenReleased("hit clip", 0.25f, 0.75f);
            idle.AssertHeldThenReleased("idle animator speed", 0f, 1f);
            death.AssertHeldThenReleased("death clip", 0.1f, null);
        }

        [UnityTest]
        public IEnumerator SoloReceivedHitstopPausesAProtectedEnemyAndThenReleasesIt()
        {
            yield return StartSolo();

            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            var hurtbox = enemy.GetComponentInChildren<CombatHurtboxComponent>();
            var feedback = enemy.GetComponentInChildren<CombatHitFeedbackComponent>();
            Animator animator = enemy.GetComponentInChildren<Animator>();
            var samples = new HoldSamples();
            int t0 = -1;
            int dt = 0;

            yield return RunTickSequence(() =>
            {
                enemy.ChangeState(EnemyBehaviourStateType.Disabled);
                if (t0 < 0) t0 = (int)_runner.Tick.Raw;
                dt = (int)_runner.Tick.Raw - t0;

                if (dt == 0) Assert.That(hurtbox.TryApplyDamage(1, new CombatHitImpactData(3, 0)), Is.True);
                if (dt == 8)
                {
                    Assert.That(enemy.CurrentEntityState, Is.Not.EqualTo(EnemyEntityState.Hitstun));
                    Assert.That(hurtbox.TryApplyDamage(1, new CombatHitImpactData(3, 20)), Is.True);
                    Assert.That(hurtbox.TryApplyDamage(1, new CombatHitImpactData(3, 3)), Is.True);
                    Assert.That(enemy.CombatHitReaction.ReceivedHitstopTicks, Is.EqualTo(20),
                        "A weaker hit of the same tick does not replace the longer hitstop.");
                }

                if (dt == 34)
                {
                    Assert.That(hurtbox.TryApplyDamage(1, new CombatHitImpactData(3, 0)), Is.True);
                    Assert.That(enemy.CombatHitReaction.ReceivedHitstopTicks, Is.EqualTo(0),
                        "A hit of a later tick brings its own hitstop.");
                }
            }, () =>
            {
                if (dt >= 10) samples.Add(feedback.IsReceivedHitstopActive, animator.speed);
                return dt >= 40;
            }, timeoutSeconds: 10f);

            samples.AssertHeldThenReleased("enemy animator speed", 0f, 1f);
        }

        private sealed class HoldSamples
        {
            private readonly List<float> _held = new();
            private readonly List<float> _released = new();

            public void Add(bool isHeld, float value)
            {
                if (isHeld) _held.Add(value);
                else if (_held.Count > 0) _released.Add(value);
            }

            public void AssertHeldThenReleased(string name, float heldValue, float? releasedValue)
            {
                Assert.That(_held.Count, Is.GreaterThanOrEqualTo(3), $"{name}: rendered frames during the freeze");
                Assert.That(_held, Is.All.EqualTo(heldValue).Within(1e-4f), $"{name}: during the freeze");
                Assert.That(_released, Is.Not.Empty, $"{name}: rendered frames after the freeze");
                Assert.That(_released[^1], releasedValue.HasValue
                    ? Is.EqualTo(releasedValue.Value).Within(1e-4f)
                    : Is.GreaterThan(heldValue), $"{name}: after the freeze");
            }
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

            public void Capture() { }

            public T ReadValue<T>(string actionPath) where T : struct =>
                typeof(T) == typeof(Vector2) ? (T)(object)Move : default;

            public LocalButtonStateData ReadButton(string actionPath)
            {
                bool isHeld = actionPath == PlayerInputActionConstants.Attack ? Attack :
                    actionPath == PlayerInputActionConstants.Dodge && Dodge;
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
            _tickDriver = new GameObject("Hit reaction forward tick driver").AddComponent<ForwardTickDriver>();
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
