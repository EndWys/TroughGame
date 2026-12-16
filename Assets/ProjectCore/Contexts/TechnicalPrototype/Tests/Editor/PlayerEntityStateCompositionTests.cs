using System;
using System.Reflection;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.Template;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerEntityStateCompositionTests
    {
        private GameObject _owner;
        private DodgeMovementConfig _dodgeConfig;
        private LocomotionMovementConfig _locomotionConfig;
        private PlayerIdleState _idle;
        private PlayerLocomotionState _locomotion;
        private PlayerDodgeState _dodge;
        private TestBuffer _buffer;
        private TestTimer _timer;
        private PlayerAttackState _attack;
        private CombatActionProfileConfig _attackProfile;
        private TestCombatAction _combatAction;
        private TestInvulnerability _invulnerability;
        private TestFacing _facing;
        private TestBody _body;

        [SetUp]
        public void SetUp()
        {
            _owner = new GameObject("PlayerEntityStateCompositionTest");
            _dodgeConfig = ScriptableObject.CreateInstance<DodgeMovementConfig>();
            _dodgeConfig.name = "TestDodge";
            _locomotionConfig = ScriptableObject.CreateInstance<LocomotionMovementConfig>();
            _idle = _owner.AddComponent<PlayerIdleState>();
            _locomotion = _owner.AddComponent<PlayerLocomotionState>();
            _dodge = _owner.AddComponent<PlayerDodgeState>();
            SetField(_locomotion, "_locomotionMovementConfig", _locomotionConfig);
            _attack = _owner.AddComponent<PlayerAttackState>();
            _attackProfile = ScriptableObject.CreateInstance<CombatActionProfileConfig>();
            SetField(_attackProfile, "_actionId", (ushort)1);
            SetField(_attack, "_actionProfile", _attackProfile);
            _combatAction = new TestCombatAction();
            SetField(_dodge, "_dodgeMovementConfig", _dodgeConfig);

            _buffer = new TestBuffer();
            _timer = new TestTimer();
            _invulnerability = new TestInvulnerability();
            _facing = new TestFacing();
            _body = new TestBody();
            var container = new DiContainer();
            container.Bind<IClassFactory>().To<ClassFactory>().AsSingle();
            container.Bind<IInputBufferController>().FromInstance(_buffer);
            container.Bind<IEntityStateTimerMutator>().FromInstance(_timer);
            container.Bind<IEntityStateTimerAccessor>().FromInstance(_timer);
            container.Bind<ICombatInvulnerabilityMutator>().FromInstance(_invulnerability);
            container.Bind<IPlayerFacingDirectionMutator>().FromInstance(_facing);
            container.Bind<IMovementBodyVelocityMutator>().FromInstance(_body);
            container.Bind<ICombatActionMutator>().FromInstance(_combatAction);
            container.Bind<IPlayerInputStateAccessor>().FromInstance(new TestInputState());
            container.Inject(_attack);
            container.Inject(_idle);
            container.Inject(_locomotion);
            container.Inject(_dodge);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_owner);
            Object.DestroyImmediate(_dodgeConfig);
            Object.DestroyImmediate(_locomotionConfig);
            Object.DestroyImmediate(_attackProfile);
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

            _dodge.Enter();
            Assert.That(_invulnerability.Delay, Is.EqualTo(2));
            Assert.That(_invulnerability.Ticks, Is.EqualTo(12));

            // 60 Hz: 2 Preparation, 12 Active and 6 Recovery ticks.
            for (int elapsed = 0; elapsed < 20; elapsed++)
            {
                _timer.StateTimerRemainingTicks = 20 - elapsed;
                bool isActive = elapsed >= 2 && elapsed < 14;

                Assert.That(_dodge.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Dodge));
                Assert.That(_body.Velocity,
                    Is.EqualTo(isActive ? Vector2.right * _dodgeConfig.Speed : Vector2.zero), $"tick {elapsed}");
            }

            _timer.StateTimerRemainingTicks = 0;
            Assert.That(_dodge.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Locomotion));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));

            _invulnerability.StartInvulnerability(0, 1);
            _dodge.Exit();
            Assert.That(_invulnerability.IsInvulnerable, Is.False);
        }

        [Test]
        public void InvalidDodgeConfigThrowsWithConfigNameOnInit()
        {
            SetField(_dodgeConfig, "_durationSeconds", 0f);

            InvalidOperationException error = Assert.Throws<InvalidOperationException>(_dodge.Init);
            Assert.That(error.Message, Does.Contain("TestDodge"));
        }

        private static PlayerEntityPayload Payload(Vector2 direction) =>
            new(new PlayerInputFrameData(direction));

        private static void SetField<TTarget, TValue>(TTarget target, string field, TValue value)
        {
            typeof(TTarget).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(target, value);
        }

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
            public float TickDeltaSeconds => 1f / 60f;
            public void StartStateTimer(float durationSeconds) { }
            public void StartStateTimerTicks(int durationTicks) { StateTimerRemainingTicks = durationTicks; }
            public void StopStateTimer() { StateTimerRemainingTicks = 0; }
        }

        private sealed class TestInputState : IPlayerInputStateAccessor
        {
            public Fusion.NetworkButtons PreviousButtons => default;
            public Vector2 LatestInputDirection => Vector2.zero;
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

        private sealed class TestBody : IMovementBodyVelocityMutator
        {
            public Vector2 Velocity { get; set; }
        }
    }
}
