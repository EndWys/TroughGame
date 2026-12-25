using System;
using System.Reflection;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.Template;
using Shared;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerEntityStateCompositionTests
    {
        private GameObject _owner;
        private GameObject _root;
        private TestInputState _inputState;
        private DodgeMovementConfig _dodgeConfig;
        private LocomotionMovementConfig _locomotionConfig;
        private PlayerIdleState _idle;
        private PlayerLocomotionState _locomotion;
        private PlayerDodgeState _dodge;
        private TestBuffer _buffer;
        private TestTimer _timer;
        private PlayerAttackState _attack;
        private PlayerHitstunState _hitstun;
        private PlayerDeadState _dead;
        private HitstunStateCompositionTests.FakeHitReaction _hitReaction;
        private CombatActionProfileConfig[] _profiles;
        private PlayerAttackSetConfig _attackSet;
        private PlayerEntityStateMachine _machine;
        private TestSelection _selection;
        private TestStateData _stateData;
        private TestInputAccessor _inputAccessor;
        private TestHealth _health;
        private TestCombatAction _combatAction;
        private TestInvulnerability _invulnerability;
        private TestFacing _facing;
        private TestDodgeDirection _dodgeDirection;
        private TestBody _body;

        [SetUp]
        public void SetUp()
        {
            _owner = new GameObject("PlayerEntityStateCompositionTest");
            // The character root stands apart from the states: the aim is measured from the root.
            _root = new GameObject("PlayerEntityStateCompositionRoot");
            _root.transform.position = new Vector3(3f, -2f, 0f);
            _inputState = new TestInputState();
            _dodgeConfig = ScriptableObject.CreateInstance<DodgeMovementConfig>();
            _dodgeConfig.name = "TestDodge";
            _locomotionConfig = ScriptableObject.CreateInstance<LocomotionMovementConfig>();
            _idle = _owner.AddComponent<PlayerIdleState>();
            _locomotion = _owner.AddComponent<PlayerLocomotionState>();
            _dodge = _owner.AddComponent<PlayerDodgeState>();
            SetField(_locomotion, "_locomotionMovementConfig", _locomotionConfig);
            _attack = _owner.AddComponent<PlayerAttackState>();
            _profiles = new[]
            {
                CreateProfile(1, 0.2f, 0.1f, 0.3f, 0.15f, 0.25f, 10),
                CreateProfile(2, 0.25f, 0.15f, 0.35f, 0.2f, 0.3f, 8),
                CreateProfile(3, 0.15f, 0.1f, 0.4f, 0.25f, 0.35f, 15),
            };
            _attackSet = ScriptableObject.CreateInstance<PlayerAttackSetConfig>();
            SetField(_attackSet, "_slots", new[]
            {
                CreateSlot("Sword", _profiles[0]),
                CreateSlot("Spin", _profiles[1]),
                CreateSlot("Thrust", _profiles[2]),
            });
            SetField(_attack, "_attackSet", _attackSet);
            _machine = _owner.AddComponent<PlayerEntityStateMachine>();
            _hitstun = _owner.AddComponent<PlayerHitstunState>();
            _hitReaction = new HitstunStateCompositionTests.FakeHitReaction();
            SetField(_machine, "_hitstunState", _hitstun);
            SetField(_machine, "_idleState", _idle);
            SetField(_machine, "_locomotionState", _locomotion);
            SetField(_machine, "_dodgeState", _dodge);
            _dead = _owner.AddComponent<PlayerDeadState>();
            SetField(_machine, "_deadState", _dead);
            SetField(_machine, "_attackState", _attack);
            _selection = new TestSelection();
            _stateData = new TestStateData();
            _inputAccessor = new TestInputAccessor();
            _health = new TestHealth();
            _combatAction = new TestCombatAction();
            SetField(_dodge, "_dodgeMovementConfig", _dodgeConfig);

            _buffer = new TestBuffer();
            _timer = new TestTimer();
            _invulnerability = new TestInvulnerability();
            _facing = new TestFacing();
            _body = new TestBody();
            _dodgeDirection = new TestDodgeDirection();
            var container = new DiContainer();
            container.Bind<IClassFactory>().To<ClassFactory>().AsSingle();
            container.Bind<IInputBufferController>().FromInstance(_buffer);
            container.Bind<IEntityStateTimerMutator>().FromInstance(_timer);
            container.Bind<IEntityStateTimerAccessor>().FromInstance(_timer);
            container.Bind<ICombatInvulnerabilityMutator>().FromInstance(_invulnerability);
            container.Bind<IPlayerFacingDirectionMutator>().FromInstance(_facing);
            container.Bind<IMovementBodyVelocityMutator>().FromInstance(_body);
            container.Bind<IPlayerDodgeDirectionMutator>().FromInstance(_dodgeDirection);
            container.Bind<ICombatActionMutator>().FromInstance(_combatAction);
            container.Bind<IPlayerInputStateAccessor>().FromInstance(_inputState);
            container.Bind<IPlayerAttackSelectionAccessor>().FromInstance(_selection);
            container.Bind<IPlayerAttackSelectionMutator>().FromInstance(_selection);
            container.Bind<IStateDataMutator<PlayerEntityState>>().FromInstance(_stateData);
            container.Bind<IPlayerInputAccessor>().FromInstance(_inputAccessor);
            container.Bind<ICombatHealthAccessor>().FromInstance(_health);
            container.Bind<ICombatHitReactionAccessor>().FromInstance(_hitReaction);
            container.Bind<INetworkBehaviourAccessor>().FromInstance(
                new TestNetworkAccessor(_root.AddComponent<TestRootBehaviour>()));
            container.Inject(_machine);
            container.Inject(_attack);
            container.Inject(_idle);
            container.Inject(_locomotion);
            container.Inject(_dodge);
            container.Inject(_hitstun);
            container.Inject(_dead);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_owner);
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_dodgeConfig);
            Object.DestroyImmediate(_locomotionConfig);
            Object.DestroyImmediate(_attackSet);

            foreach (CombatActionProfileConfig profile in _profiles)
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void AllStatesInitializeThroughTheClassFactory()
        {
            Assert.DoesNotThrow(_idle.Init);
            Assert.DoesNotThrow(_locomotion.Init);
            Assert.DoesNotThrow(_dodge.Init);
            Assert.DoesNotThrow(_attack.Init);
        }

        [Test]
        public void AttackTimelineIsTheRunningProfileWithTheTimerEndTick()
        {
            _idle.Init();
            _attack.Init();
            _stateData.ChangeState(PlayerEntityState.Attack);
            Assert.That(_machine.TryGetRunningTimeline(out _, out _), Is.False);

            _selection.SelectedAttackIndex = 1;
            _buffer.AttackBuffered = true;
            _attack.Enter();
            _timer.TargetTick = 500;
            _selection.SelectedAttackIndex = 0;

            Assert.That(_machine.TryGetRunningTimeline(out ActionTimingData timing, out int endTick), Is.True);
            // The running profile (slot 1, 0.25 + 0.15 + 0.35 s) wins over the current selection.
            Assert.That(timing.PreparationTicks, Is.EqualTo(15));
            Assert.That(timing.ActiveTicks, Is.EqualTo(9));
            Assert.That(timing.RecoveryTicks, Is.EqualTo(21));
            Assert.That(endTick, Is.EqualTo(500));

            _timer.TargetTick = -1;
            Assert.That(_machine.TryGetRunningTimeline(out _, out _), Is.False);

            _timer.TargetTick = 500;
            _attack.Exit();
            Assert.That(_machine.TryGetRunningTimeline(out _, out _), Is.False);

            _stateData.ChangeState(PlayerEntityState.Idle);
            Assert.That(_machine.TryGetRunningTimeline(out _, out _), Is.False);
        }

        [Test]
        public void AttackChainsAndCancelsOnlyInsideTheRecoveryWindow()
        {
            _idle.Init();
            _attack.Init();
            _buffer.AttackBuffered = true;
            Assert.That(_idle.Tick(Payload(Vector2.zero)), Is.EqualTo(PlayerEntityState.Attack));
            _attack.Enter();
            Assert.That(_combatAction.CombatAction.ExecutionId, Is.EqualTo(1u));

            // 60 Hz: 36 ticks in total, the window covers ticks 27..32.
            foreach (int elapsed in new[] { 0, 26, 33, 35 })
            {
                _timer.StateTimerRemainingTicks = 36 - elapsed;
                _buffer.AttackBuffered = true;
                _buffer.Buffered = true;
                Assert.That(_attack.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Attack));
                Assert.That(_combatAction.CombatAction.ExecutionId, Is.EqualTo(1u), $"tick {elapsed}");
            }

            _timer.StateTimerRemainingTicks = 36 - 27;
            _buffer.Buffered = false;
            Assert.That(_attack.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Attack));
            Assert.That(_combatAction.CombatAction.ExecutionId, Is.EqualTo(2u));
            Assert.That(_timer.StateTimerRemainingTicks, Is.EqualTo(36));

            _timer.StateTimerRemainingTicks = 36 - 32;
            _buffer.AttackBuffered = false;
            _buffer.Buffered = true;
            Assert.That(_attack.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Dodge));

            _timer.StateTimerRemainingTicks = 0;
            Assert.That(_attack.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Idle));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));

            _attack.Exit();
            Assert.That(_combatAction.CombatAction.ActionId, Is.Zero);
        }

        [Test]
        public void AttackStartsWithTheSelectedSlot()
        {
            _attack.Init();
            int[] totals = { 36, 45, 39 };

            for (int slot = 0; slot < 3; slot++)
            {
                _selection.SelectedAttackIndex = slot;
                _buffer.AttackBuffered = true;
                _attack.Enter();

                Assert.That(_combatAction.CombatAction.ActionId, Is.EqualTo((ushort)(slot + 1)));
                Assert.That(_timer.StateTimerRemainingTicks, Is.EqualTo(totals[slot]));
                Assert.That(_attack.RunningProfile, Is.SameAs(_profiles[slot]));
                Assert.That(_attack.Phase, Is.EqualTo(ActionPhase.Preparation));
                _attack.Exit();
                Assert.That(_attack.RunningProfile, Is.Null);
                Assert.That(_attack.Phase, Is.EqualTo(ActionPhase.None));
            }
        }

        [Test]
        public void AttackStartTurnsTheCharacterAndTheActionToTheAimPoint()
        {
            _attack.Init();
            _inputState.LatestAim = AimAt(new Vector2(-3f, 4f));

            _attack.Enter();

            AssertDirection(new Vector2(-0.6f, 0.8f));
            Assert.That(_facing.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));
        }

        [Test]
        public void AimChangedDuringTheAttackAppliesOnlyToTheChainedExecution()
        {
            _attack.Init();
            _inputState.LatestAim = AimAt(new Vector2(-3f, 4f));
            _buffer.AttackBuffered = true;
            _attack.Enter();
            _inputState.LatestAim = AimAt(new Vector2(4f, -3f));
            _buffer.AttackBuffered = false;
            _buffer.Buffered = false;

            _timer.StateTimerRemainingTicks = 36 - 10;
            Assert.That(_attack.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Attack));
            AssertDirection(new Vector2(-0.6f, 0.8f));
            Assert.That(_facing.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));

            _timer.StateTimerRemainingTicks = 36 - 27;
            _buffer.AttackBuffered = true;
            Assert.That(_attack.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Attack));
            Assert.That(_combatAction.CombatAction.ExecutionId, Is.EqualTo(2u));
            AssertDirection(new Vector2(0.8f, -0.6f));
            Assert.That(_facing.FacingDirection, Is.EqualTo(PlayerFacingDirection.SouthEast));
        }

        [TestCase(PlayerEntityState.Idle)]
        [TestCase(PlayerEntityState.Locomotion)]
        public void StandingAndWalkingTurnToTheLookAimAndNotToTheMovement(PlayerEntityState state)
        {
            _idle.Init();
            _locomotion.Init();
            _inputState.LatestLookAim = AimAt(new Vector2(-3f, 4f));
            BaseEntityState<PlayerEntityState, PlayerEntityPayload> current =
                state == PlayerEntityState.Idle ? _idle : _locomotion;

            current.Tick(Payload(new Vector2(1f, -1f)));

            Assert.That(_facing.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));
        }

        [Test]
        public void TheLookAimDoesNotTurnTheCharacterInAttackDodgeHitstunAndDeath()
        {
            _attack.Init();
            _dodge.Init();
            PlayerFacingDirection facing = _facing.FacingDirection;
            _buffer.AttackBuffered = false;
            _hitReaction.IsHitstunActive = true;

            _inputState.LatestLookAim = AimAt(new Vector2(-3f, 4f));
            _attack.Enter();
            _attack.Tick(Payload(Vector2.left));
            _attack.Exit();
            // The Dodge turns to the aim of its start only.
            _inputState.LatestLookAim = default;
            _dodge.Enter();
            _inputState.LatestLookAim = AimAt(new Vector2(-3f, 4f));
            _dodge.Tick(Payload(Vector2.left));
            _hitstun.Tick(Payload(Vector2.left));
            _dead.Tick(Payload(Vector2.left));

            Assert.That(_facing.FacingDirection, Is.EqualTo(facing));
        }

        [Test]
        public void AttackTakesTheAttackAimWhenTheLookAimDiffers()
        {
            _attack.Init();
            _inputState.LatestAim = AimAt(new Vector2(-3f, 4f));
            _inputState.LatestLookAim = AimAt(new Vector2(4f, -3f));

            _attack.Enter();

            AssertDirection(new Vector2(-0.6f, 0.8f));
            Assert.That(_facing.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));
        }

        [Test]
        public void RunningProfileFollowsTheNetworkedActionIdAndNotTheSelection()
        {
            _attack.Init();
            _selection.SelectedAttackIndex = 1;
            _attack.Enter();

            // Spin: Preparation 0..14, Active 15..23 at 60 Hz.
            _timer.StateTimerRemainingTicks = 45 - 15;
            _selection.SelectedAttackIndex = 2;

            Assert.That(_attack.RunningProfile, Is.SameAs(_profiles[1]));
            Assert.That(_attack.Phase, Is.EqualTo(ActionPhase.Active));
            Assert.That(_attack.Tick(Payload(Vector2.zero)), Is.EqualTo(PlayerEntityState.Attack));
            Assert.That(_combatAction.CombatAction.ActionId, Is.EqualTo((ushort)2));
        }

        [Test]
        public void ChainInsideRecoveryKeepsTheSelectedAttackType()
        {
            _attack.Init();
            _selection.SelectedAttackIndex = 2;
            _buffer.AttackBuffered = true;
            _attack.Enter();

            // Thrust: 39 ticks in total, Recovery starts at 15, the window covers ticks 30..35.
            _timer.StateTimerRemainingTicks = 39 - 30;
            _buffer.AttackBuffered = true;
            Assert.That(_attack.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Attack));
            Assert.That(_combatAction.CombatAction.ExecutionId, Is.EqualTo(2u));
            Assert.That(_combatAction.CombatAction.ActionId, Is.EqualTo((ushort)3));
            Assert.That(_timer.StateTimerRemainingTicks, Is.EqualTo(39));
        }

        [Test]
        public void SelectionChangesInAnyStateExceptAttackAndDeadAndWrapsAround()
        {
            foreach (PlayerEntityState state in new[]
                     { PlayerEntityState.Idle, PlayerEntityState.Locomotion, PlayerEntityState.Dodge, PlayerEntityState.Hitstun })
            {
                _stateData.CurrentState = state;
                _selection.SelectedAttackIndex = 0;

                for (int expected = 1; expected <= 3; expected++)
                {
                    PressCycle();
                    Assert.That(_selection.SelectedAttackIndex, Is.EqualTo(expected % 3), state.ToString());
                    Assert.That(_selection.RejectCount, Is.Zero, state.ToString());
                }
            }
        }

        [Test]
        public void SelectionIsRejectedWithFeedbackInAttackAndDead()
        {
            foreach (PlayerEntityState state in new[] { PlayerEntityState.Attack, PlayerEntityState.Dead })
            {
                _stateData.CurrentState = state;
                _selection.SelectedAttackIndex = 1;
                _selection.WriteCount = 0;
                _selection.RejectCount = 0;

                PressCycle();

                Assert.That(_selection.SelectedAttackIndex, Is.EqualTo(1), state.ToString());
                Assert.That(_selection.WriteCount, Is.Zero, state.ToString());
                Assert.That(_selection.RejectCount, Is.EqualTo(1), state.ToString());
            }
        }

        [Test]
        [TestCase(PlayerEntityState.Idle)]
        [TestCase(PlayerEntityState.Locomotion)]
        [TestCase(PlayerEntityState.Dodge)]
        [TestCase(PlayerEntityState.Attack)]
        public void HitstunInterruptsEveryActionAndItsExitClearsTheAction(PlayerEntityState from)
        {
            InitForTransitions();
            _stateData.CurrentState = from;
            _attack.Enter();
            if (from == PlayerEntityState.Dodge)
            {
                _dodge.Enter();
                Assert.That(_dodgeDirection.DodgeDirection, Is.Not.EqualTo(Vector2.zero));
            }

            _invulnerability.StartInvulnerability(0, 10);
            _hitReaction.IsHitstunActive = true;

            PressNothing();

            Assert.That(_stateData.CurrentState, Is.EqualTo(PlayerEntityState.Hitstun));
            if (from == PlayerEntityState.Attack)
            {
                Assert.That(_combatAction.CombatAction.ActionId, Is.Zero);
                Assert.That(_machine.TryGetActiveAttack(out _), Is.False);
            }

            if (from == PlayerEntityState.Dodge)
            {
                Assert.That(_invulnerability.IsInvulnerable, Is.False);
                Assert.That(_dodgeDirection.DodgeDirection, Is.EqualTo(Vector2.zero));
            }
        }

        [Test]
        public void DeathTakesPriorityOverHitstun()
        {
            InitForTransitions();
            _stateData.CurrentState = PlayerEntityState.Idle;
            _hitReaction.IsHitstunActive = true;
            _health.Dead = true;

            PressNothing();

            Assert.That(_stateData.CurrentState, Is.EqualTo(PlayerEntityState.Dead));
        }

        [Test]
        public void HitstunStateStandsStillWhileActiveThenReturnsToIdleWithoutTouchingTheBuffer()
        {
            _body.Velocity = Vector2.one;
            _hitReaction.IsHitstunActive = true;
            _buffer.AttackBuffered = true;

            Assert.That(_hitstun.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Hitstun));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));

            _hitReaction.IsHitstunActive = false;
            Assert.That(_hitstun.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Idle));
            Assert.That(_buffer.AttackBuffered, Is.True);
        }

        [Test]
        public void IdleChoosesDodgeBeforeLocomotionAndLocomotionByDirection()
        {
            _idle.Init();

            Assert.That(_idle.Tick(Payload(Vector2.zero)), Is.EqualTo(PlayerEntityState.Idle));
            Assert.That(_idle.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Locomotion));

            _buffer.Buffered = true;
            Assert.That(_idle.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Dodge));
        }

        [Test]
        public void LocomotionReturnsToIdleWithoutDirectionAndPrefersDodge()
        {
            _locomotion.Init();

            Assert.That(_locomotion.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Locomotion));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.right * _locomotionConfig.MaxSpeed));
            Assert.That(_locomotion.Tick(Payload(Vector2.zero)), Is.EqualTo(PlayerEntityState.Idle));

            _buffer.Buffered = true;
            Assert.That(_locomotion.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Dodge));
        }

        [Test]
        public void DodgeMovesAndProtectsOnlyInActiveAndReturnsAfterRecovery()
        {
            _dodge.Init();
            _inputState.LatestLookAim = Toward(Vector2.right);

            _dodge.Enter();
            Assert.That(_invulnerability.Delay, Is.EqualTo(2));
            Assert.That(_invulnerability.Ticks, Is.EqualTo(12));

            // 60 Hz: 2 Preparation, 12 Active and 6 Recovery ticks.
            for (int elapsed = 0; elapsed < 20; elapsed++)
            {
                _timer.StateTimerRemainingTicks = 20 - elapsed;
                bool isActive = elapsed >= 2 && elapsed < 14;

                Assert.That(_dodge.Tick(Payload(Vector2.zero)), Is.EqualTo(PlayerEntityState.Dodge));
                Assert.That(_body.Velocity,
                    Is.EqualTo(isActive ? Vector2.right * _dodgeConfig.Speed : Vector2.zero), $"tick {elapsed}");
            }

            _timer.StateTimerRemainingTicks = 0;
            Assert.That(_dodge.Tick(Payload(Vector2.zero)), Is.EqualTo(PlayerEntityState.Locomotion));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));

            _invulnerability.StartInvulnerability(0, 1);
            _dodge.Exit();
            Assert.That(_invulnerability.IsInvulnerable, Is.False);
        }

        [Test]
        public void DodgeEnterFixesTheUnitDirectionOfThePointAimAndTurnsToIt()
        {
            _dodge.Init();
            _inputState.LatestLookAim = AimAt(new Vector2(-3f, 4f));

            _dodge.Enter();

            AssertDodgeDirection(new Vector2(-0.6f, 0.8f));
            Assert.That(_facing.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));
        }

        [Test]
        public void DodgeEnterTakesTheStickDirectionAndTheFacingWithoutAnAim()
        {
            _dodge.Init();
            _inputState.LatestLookAim = Toward(new Vector2(-3f, -4f));
            _dodge.Enter();
            AssertDodgeDirection(new Vector2(-0.6f, -0.8f));
            _dodge.Exit();

            _inputState.LatestLookAim = default;
            _dodge.Enter();

            AssertDodgeDirection(new Vector2(-1f, -1f).normalized);
            Assert.That(_facing.FacingDirection, Is.EqualTo(PlayerFacingDirection.SouthWest));
        }

        [Test]
        public void DodgeKeepsItsVelocityAndFacingWhileTheAimAndTheMovementChange()
        {
            _dodge.Init();
            _inputState.LatestLookAim = AimAt(new Vector2(-3f, 4f));
            _dodge.Enter();
            Vector2 expected = _dodgeDirection.DodgeDirection * _dodgeConfig.Speed;

            // 60 Hz: the Active ticks are 2..13; the movement is weak, zero or opposite.
            Vector2[] movements = { Vector2.zero, new Vector2(0.05f, 0f), Vector2.right, Vector2.down };

            for (int elapsed = 2; elapsed < 14; elapsed++)
            {
                _timer.StateTimerRemainingTicks = 20 - elapsed;
                _inputState.LatestLookAim = Toward(movements[elapsed % movements.Length] + Vector2.right * 0.5f);

                _dodge.Tick(Payload(movements[elapsed % movements.Length]));

                Assert.That(_body.Velocity, Is.EqualTo(expected), $"tick {elapsed}");
                Assert.That(_facing.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));
            }
        }

        [Test]
        public void DodgeTakesTheLookAimAndNotTheAttackAim()
        {
            _dodge.Init();
            _inputState.LatestAim = AimAt(new Vector2(-3f, 4f));
            _inputState.LatestLookAim = AimAt(new Vector2(4f, -3f));

            _dodge.Enter();

            AssertDodgeDirection(new Vector2(0.8f, -0.6f));
        }

        [Test]
        public void DodgeExitClearsTheDirection()
        {
            _dodge.Init();
            _dodge.Enter();

            _dodge.Exit();

            Assert.That(_dodgeDirection.DodgeDirection, Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void DodgeEnterStopsTheBodyBeforePreparation()
        {
            _dodge.Init();
            _body.Velocity = Vector2.one;

            _dodge.Enter();

            Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void InvalidDodgeConfigThrowsWithConfigNameOnInit()
        {
            SetField(_dodgeConfig, "_durationSeconds", 0f);

            InvalidOperationException error = Assert.Throws<InvalidOperationException>(_dodge.Init);
            Assert.That(error.Message, Does.Contain("TestDodge"));
        }

        private PlayerAimStateModel AimAt(Vector2 offsetFromRoot) => new PlayerAimStateModel
        {
            Kind = PlayerAimKind.Point,
            Value = (Vector2)_root.transform.position + offsetFromRoot,
        };

        private static PlayerAimStateModel Toward(Vector2 direction) => new PlayerAimStateModel
        {
            Kind = PlayerAimKind.Direction,
            Value = direction,
        };

        private void AssertDodgeDirection(Vector2 expected)
        {
            Assert.That(Vector2.Distance(_dodgeDirection.DodgeDirection, expected), Is.LessThan(0.0001f),
                _dodgeDirection.DodgeDirection.ToString("F4"));
        }

        private void AssertDirection(Vector2 expected)
        {
            Assert.That(Vector2.Distance(_combatAction.CombatAction.Direction, expected), Is.LessThan(0.0001f),
                _combatAction.CombatAction.Direction.ToString("F4"));
        }

        private void InitForTransitions()
        {
            _attack.Init();
            _dodge.Init();
            _idle.Init();
            _locomotion.Init();
            SetField(
                typeof(BaseNetworkEntityStateMachine<
                    PlayerEntityState,
                    BaseEntityState<PlayerEntityState, PlayerEntityPayload>,
                    PlayerEntityPayload>),
                _machine,
                "_states",
                _machine.CreateStatesDictionary());
        }

        private static void SetField(Type type, object target, string field, object value)
        {
            type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private void PressNothing()
        {
            typeof(PlayerEntityStateMachine)
                .GetMethod("BeforeStateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_machine, new object[] { Payload(Vector2.zero) });
        }

        private static PlayerEntityPayload Payload(Vector2 direction) =>
            new(new PlayerInputFrameData(direction));

        private void PressCycle()
        {
            typeof(PlayerEntityStateMachine)
                .GetMethod("BeforeStateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_machine, new object[] { new PlayerEntityPayload(new PlayerInputFrameData(Vector2.zero, true)) });
        }

        private static CombatActionProfileConfig CreateProfile(
            ushort id, float preparation, float active, float recovery, float windowStart, float windowEnd, int damage)
        {
            var profile = ScriptableObject.CreateInstance<CombatActionProfileConfig>();
            SetField(profile, "_actionId", id);
            SetField(profile, "_preparationSeconds", preparation);
            SetField(profile, "_activeSeconds", active);
            SetField(profile, "_recoverySeconds", recovery);
            SetField(profile, "_comboWindowStartSeconds", windowStart);
            SetField(profile, "_comboWindowEndSeconds", windowEnd);
            SetField(profile, "_damage", damage);
            return profile;
        }

        private static PlayerAttackSlotData CreateSlot(string label, CombatActionProfileConfig profile)
        {
            var slot = new PlayerAttackSlotData();
            SetField(slot, "_label", label);
            SetField(slot, "_profile", profile);
            return slot;
        }

        private static void SetField<TTarget, TValue>(TTarget target, string field, TValue value)
        {
            typeof(TTarget).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(target, value);
        }

        private sealed class TestSelection : IPlayerAttackSelectionMutator
        {
            public int WriteCount;
            public int RejectCount;
            public int SelectedAttackIndex { get; set; }
            public bool IsAttackChangeRejected => RejectCount > 0;

            public void RejectAttackChange()
            {
                RejectCount++;
            }

            public void SetSelectedAttackIndex(int index)
            {
                SelectedAttackIndex = index;
                WriteCount++;
            }
        }

        private sealed class TestStateData : IStateDataMutator<PlayerEntityState>
        {
            public PlayerEntityState CurrentState { get; set; }
            public PlayerEntityState PreviousState { get; private set; }

            public void ChangeState(PlayerEntityState newState)
            {
                PreviousState = CurrentState;
                CurrentState = newState;
            }
        }

        private sealed class TestInputAccessor : IPlayerInputAccessor
        {
            public PlayerInputFrameData Input => default;
        }

        private sealed class TestHealth : ICombatHealthAccessor
        {
            public bool Dead;
            public int Health => 1;
            public bool IsDead => Dead;
            public Fusion.TickTimer DeathTimer => Fusion.TickTimer.None;
        }

        private sealed class TestNetworkAccessor : INetworkBehaviourAccessor
        {
            public TestNetworkAccessor(Fusion.NetworkBehaviour parent)
            {
                ParentNetworkBehaviour = parent;
            }

            public Fusion.NetworkBehaviour ParentNetworkBehaviour { get; }
        }

        private sealed class TestRootBehaviour : Fusion.NetworkBehaviour { }

        private sealed class TestBuffer : IInputBufferController
        {
            public bool Buffered;
            public bool AttackBuffered;
            public bool IsLocked => false;
            public bool HasBufferedCommand(ushort commandId) =>
                commandId == InputCommandConstants.AttackCommandId ? AttackBuffered : Buffered;
            public void BufferCommand(InputBufferCommandDescriptor command, float lifetimeSeconds) { }
            public bool BeginAction(ushort commandId) => true;
            public void EndAction() { }
        }

        private sealed class TestTimer : IEntityStateTimerMutator
        {
            public bool IsStateTimerFinished { get; set; }
            public int StateTimerRemainingTicks { get; set; }
            public int TargetTick = -1;
            public Fusion.TickTimer EntityStateTimer =>
                TargetTick < 0 ? Fusion.TickTimer.None : TickTimerTestSupportTests.FromTarget(TargetTick);
            public float TickDeltaSeconds => 1f / 60f;
            public void StartStateTimer(float durationSeconds) { }
            public void StartStateTimerTicks(int durationTicks) { StateTimerRemainingTicks = durationTicks; }
            public void StopStateTimer() { StateTimerRemainingTicks = 0; }
        }

        private sealed class TestInputState : IPlayerInputStateAccessor
        {
            public Fusion.NetworkButtons PreviousButtons => default;
            public PlayerAimStateModel LatestAim { get; set; }
            public PlayerAimStateModel LatestLookAim { get; set; }
        }

        private sealed class TestCombatAction : ICombatActionMutator
        {
            private CombatActionStateModel _state;
            public CombatActionStateModel CombatAction => _state;
            public void BeginCombatAction(ushort actionId, Vector2 direction)
            {
                _state.ActionId = actionId;
                _state.ExecutionId++;
                _state.Direction = direction;
            }

            public void EndCombatAction() { _state.ActionId = 0; }
        }

        private sealed class TestInvulnerability : ICombatInvulnerabilityMutator
        {
            public int Ticks;
            public bool IsInvulnerable => Ticks > 0;
            public int Delay;
            public void StartInvulnerability(int delayTicks, int durationTicks) { Delay = delayTicks; Ticks = durationTicks; }
            public void ClearInvulnerability() { Ticks = 0; }
        }

        private sealed class TestFacing : IPlayerFacingDirectionMutator
        {
            public PlayerFacingDirection FacingDirection { get; private set; }
            public void SetFacingDirection(PlayerFacingDirection facingDirection) { FacingDirection = facingDirection; }
        }

        private sealed class TestDodgeDirection : IPlayerDodgeDirectionMutator
        {
            public Vector2 DodgeDirection { get; private set; }
            public void SetDodgeDirection(Vector2 direction) { DodgeDirection = direction; }
        }

        private sealed class TestBody : IMovementBodyVelocityMutator
        {
            public Vector2 Velocity { get; set; }
        }
    }
}
