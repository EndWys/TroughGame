using System;
using System.Reflection;
using Fusion;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.Template;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

using Support = ProjectCore.TechnicalPrototype.EnemyAttackValidationTests.Support;
using FakeAttackState = ProjectCore.TechnicalPrototype.EnemyAttackValidationTests.FakeAttackState;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class MovementStateConfigurationTests
    {
        private GameObject _player;
        private GameObject _enemy;
        private DodgeMovementConfig _dodgeConfig;
        private DashMovementConfig _dashConfig;
        private CombatActionProfileConfig _dashProfile;
        private PlayerDodgeState _dodgeState;
        private EnemyDashState _dashState;

        [SetUp]
        public void SetUp()
        {
            _player = new GameObject("DodgeInitializationTest");
            _enemy = new GameObject("DashInitializationTest");
            _dodgeConfig = ScriptableObject.CreateInstance<DodgeMovementConfig>();
            _dodgeConfig.name = "TestDodge";
            _dashConfig = ScriptableObject.CreateInstance<DashMovementConfig>();
            _dashConfig.name = "TestDash";
            _dodgeState = _player.AddComponent<PlayerDodgeState>();
            _dashState = _enemy.AddComponent<EnemyDashState>();

            SetField(_dodgeState, "_dodgeMovementConfig", _dodgeConfig);
            SetField(_dashState, "_dashMovementConfig", _dashConfig);
            _dashProfile = Support.CreateDashProfile();
            _dashState.ApplyAttackProfile(_dashProfile);

            var container = new DiContainer();
            var movementState = new InitializationMovementState();
            container.Bind<IInputBufferController>().FromInstance(new InitializationInputController());
            container.Bind<IClassFactory>().To<ClassFactory>().AsSingle();
            var body = new InitializationBody();
            container.Bind<IMovementBodyVelocityMutator>().FromInstance(body);
            container.Bind<IMovementCollisionBodyAccessor>().FromInstance(body);
            container.Bind<IEntityStateTimerMutator>().FromInstance((IEntityStateTimerMutator)movementState);
            container.Bind<IEntityStateTimerAccessor>().FromInstance((IEntityStateTimerAccessor)movementState);
            container.Bind<IEnemyDashStateMutator>().FromInstance((IEnemyDashStateMutator)movementState);
            container.Bind<IEnemyAttackStateMutator>().FromInstance(new InitializationAttackState());
            container.Bind<ICombatActionMutator>().FromInstance(new InitializationCombatAction());
            container.Bind<IMovementObstacleProbe>().FromInstance(new InitializationObstacleProbe());
            container.Bind<ICombatInvulnerabilityMutator>().FromInstance(new InitializationInvulnerability());
            container.Bind<INetworkBehaviourAccessor>().FromInstance(new InitializationNetworkAccessor());
            container.Bind<IPlayerDodgeDirectionMutator>().FromInstance(new InitializationDodgeDirection());
            container.Bind<IPlayerInputStateAccessor>().FromInstance(new InitializationInputState());
            container.Bind<IPlayerFacingDirectionMutator>().FromInstance(new InitializationFacing());
            container.Inject(_dodgeState);
            container.Inject(_dashState);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_player);
            Object.DestroyImmediate(_enemy);
            Object.DestroyImmediate(_dodgeConfig);
            Object.DestroyImmediate(_dashConfig);
            Object.DestroyImmediate(_dashProfile);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void DodgeRejectsInvalidDurationDuringInit(float duration)
        {
            SetField(_dodgeConfig, "_durationSeconds", duration);
            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(_dodgeState.Init);
            Assert.That(exception.Message, Does.Contain("TestDodge").And.Contain("DurationSeconds"));
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void DashRejectsInvalidDurationDuringInit(float duration)
        {
            SetField(_dashConfig, "_durationSeconds", duration);
            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(_dashState.Init);
            Assert.That(exception.Message, Does.Contain("TestDash").And.Contain("DurationSeconds"));
        }

        [Test]
        public void ValidStatesInitializeBeforeInputOrSimulation()
        {
            Assert.DoesNotThrow(_dodgeState.Init);
            Assert.DoesNotThrow(_dashState.Init);
        }

        private static void SetField<TTarget, TValue>(TTarget target, string field, TValue value)
        {
            typeof(TTarget).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(target, value);
        }

        private sealed class InitializationInputController : IInputBufferController
        {
            public bool IsLocked => throw new InvalidOperationException("Initialization must not read input.");

            public bool HasBufferedCommand(ushort commandId) =>
                throw new InvalidOperationException("Initialization must not read input.");

            public void BufferCommand(InputBufferCommandDescriptor command, float lifetimeSeconds) =>
                throw new InvalidOperationException("Initialization must not buffer input.");

            public bool BeginAction(ushort commandId) =>
                throw new InvalidOperationException("Initialization must not begin an action.");

            public void EndAction() =>
                throw new InvalidOperationException("Initialization must not end an action.");
        }

        private sealed class InitializationBody : IMovementBodyVelocityMutator, IMovementCollisionBodyAccessor
        {
            public Vector2 Velocity
            {
                get => throw new InvalidOperationException("Initialization must not read velocity.");
                set => throw new InvalidOperationException("Initialization must not write velocity.");
            }

            public Vector2 Position => throw new InvalidOperationException("Initialization must not read position.");
            public float CollisionRadius => throw new InvalidOperationException("Initialization must not read collision.");
            public LayerMask CollisionMask => throw new InvalidOperationException("Initialization must not read collision.");
        }

        private sealed class InitializationInvulnerability : ICombatInvulnerabilityMutator
        {
            public bool IsInvulnerable => false;
            public void StartInvulnerability(int delayTicks, int durationTicks) =>
                throw new InvalidOperationException("Initialization must not grant invulnerability.");
            public void ClearInvulnerability() =>
                throw new InvalidOperationException("Initialization must not clear invulnerability.");
        }

        private sealed class InitializationObstacleProbe : IMovementObstacleProbe
        {
            public bool TryProbe(
                IMovementCollisionBodyAccessor body, Vector2 direction, float distance, out Vector2 obstacleNormal) =>
                throw new InvalidOperationException("Initialization must not simulate movement.");
        }

        private sealed class InitializationMovementState : IEntityStateTimerMutator, IEnemyDashStateMutator
        {
            public bool IsStateTimerFinished => throw new InvalidOperationException("Unexpected timer read.");
            public Vector2 DashTargetPosition => throw new InvalidOperationException("Unexpected dash state read.");
            public Vector2 DashDirection => throw new InvalidOperationException("Unexpected dash state read.");
            public bool IsDashActionFinished => throw new InvalidOperationException("Unexpected dash state read.");
            public bool IsDashCooldownFinished => throw new InvalidOperationException("Unexpected dash state read.");
            public TickTimer DashActionTimer => throw new InvalidOperationException("Unexpected dash timer read.");
            public TickTimer DashCooldownTimer => throw new InvalidOperationException("Unexpected dash timer read.");

            public float TickDeltaSeconds => 1f / 60f;
            public TickTimer EntityStateTimer => throw new InvalidOperationException("Unexpected timer read.");
            public int StateTimerRemainingTicks => throw new InvalidOperationException("Unexpected timer read.");

            public void StartStateTimerTicks(int durationTicks) =>
                throw new InvalidOperationException("Initialization must not start a timer.");

            public void StartStateTimer(float durationSeconds) =>
                throw new InvalidOperationException("Initialization must not start a timer.");

            public void StopStateTimer() =>
                throw new InvalidOperationException("Initialization must not stop a timer.");

            public void StartDash(Vector2 targetPosition, Vector2 direction, float durationSeconds, float cooldownSeconds) =>
                throw new InvalidOperationException("Initialization must not start a dash.");

            public void StopDash() =>
                throw new InvalidOperationException("Initialization must not stop a dash.");
        }

        private sealed class InitializationAttackState : IEnemyAttackStateMutator
        {
            public TickTimer ActionTimer => throw new InvalidOperationException("Unexpected attack timer read.");
            public TickTimer CooldownTimer => throw new InvalidOperationException("Unexpected attack timer read.");
            public bool IsCooldownFinished => throw new InvalidOperationException("Unexpected cooldown read.");
            public int ActionRemainingTicks => throw new InvalidOperationException("Unexpected timeline read.");
            public float TickDeltaSeconds => 1f / 60f;

            public void BeginAttackTimeline(int totalTicks) =>
                throw new InvalidOperationException("Initialization must not start an attack.");

            public void StartAttackCooldown(int ticks) =>
                throw new InvalidOperationException("Initialization must not start an attack.");

            public void EndAttackTimeline() =>
                throw new InvalidOperationException("Initialization must not end an attack.");
        }

        private sealed class InitializationCombatAction : ICombatActionMutator
        {
            public CombatActionStateModel CombatAction =>
                throw new InvalidOperationException("Unexpected combat action read.");

            public void BeginCombatAction(ushort actionId, Vector2 direction) =>
                throw new InvalidOperationException("Initialization must not begin an action.");

            public void EndCombatAction() =>
                throw new InvalidOperationException("Initialization must not end an action.");
        }

        private sealed class InitializationDodgeDirection : IPlayerDodgeDirectionMutator
        {
            public Vector2 DodgeDirection => throw new InvalidOperationException("Unexpected dodge state read.");

            public void SetDodgeDirection(Vector2 direction) =>
                throw new InvalidOperationException("Initialization must not start a dodge.");
        }

        private sealed class InitializationInputState : IPlayerInputStateAccessor
        {
            public NetworkButtons PreviousButtons => throw new InvalidOperationException("Unexpected input read.");
            public PlayerAimStateModel LatestAim => throw new InvalidOperationException("Unexpected input read.");
            public PlayerAimStateModel LatestLookAim => throw new InvalidOperationException("Unexpected input read.");
        }

        private sealed class InitializationFacing : IPlayerFacingDirectionMutator
        {
            public PlayerFacingDirection FacingDirection =>
                throw new InvalidOperationException("Unexpected facing read.");

            public void SetFacingDirection(PlayerFacingDirection facingDirection) =>
                throw new InvalidOperationException("Initialization must not turn the character.");
        }

        private sealed class InitializationNetworkAccessor : INetworkBehaviourAccessor
        {
            public NetworkBehaviour ParentNetworkBehaviour =>
                throw new InvalidOperationException("Initialization must not access simulation.");
        }
    }
}
