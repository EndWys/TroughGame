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
            SetField(_dodge, "_dodgeMovementConfig", _dodgeConfig);

            _buffer = new TestBuffer();
            _timer = new TestTimer();
            _facing = new TestFacing();
            _body = new TestBody();
            var container = new DiContainer();
            container.Bind<IClassFactory>().To<ClassFactory>().AsSingle();
            container.Bind<IInputBufferController>().FromInstance(_buffer);
            container.Bind<IEntityStateTimerMutator>().FromInstance(_timer);
            container.Bind<IEntityStateTimerAccessor>().FromInstance(_timer);
            container.Bind<IPlayerFacingDirectionMutator>().FromInstance(_facing);
            container.Bind<IMovementBodyVelocityMutator>().FromInstance(_body);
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
        }

        [Test]
        public void AllStatesInitializeThroughTheClassFactory()
        {
            Assert.DoesNotThrow(_idle.Init);
            Assert.DoesNotThrow(_locomotion.Init);
            Assert.DoesNotThrow(_dodge.Init);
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
        public void DodgeReturnsToLocomotionWhenTimerFinishes()
        {
            _dodge.Init();

            _timer.IsStateTimerFinished = false;
            Assert.That(_dodge.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Dodge));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.right * _dodgeConfig.Speed));

            _timer.IsStateTimerFinished = true;
            Assert.That(_dodge.Tick(Payload(Vector2.right)), Is.EqualTo(PlayerEntityState.Locomotion));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));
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
            public bool IsLocked => false;
            public bool HasBufferedCommand(ushort commandId) => Buffered;
            public void BufferCommand(InputBufferCommandDescriptor command, float lifetimeSeconds) { }
            public bool BeginAction(ushort commandId) => true;
            public void EndAction() { }
        }

        private sealed class TestTimer : IEntityStateTimerMutator
        {
            public bool IsStateTimerFinished { get; set; }
            public void StartStateTimer(float durationSeconds) { }
            public void StopStateTimer() { }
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
