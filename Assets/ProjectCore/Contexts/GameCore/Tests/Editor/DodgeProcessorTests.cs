using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.GameCore
{
    public sealed class DodgeProcessorTests
    {
        [Test]
        public void TransitionProcessorDetectsMatchingBufferedCommandWithoutConsumingIt()
        {
            var inputBufferController = new TestInputBufferController();
            inputBufferController.BufferCommand(
                new InputBufferCommandDescriptor(
                    InputCommandConstants.DodgeCommandId),
                0.15f);

            var processor = new BufferedCommandTransitionProcessor<
                TestState,
                TestPayload>(
                inputBufferController: inputBufferController,
                commandId: InputCommandConstants.DodgeCommandId,
                targetState: TestState.Dodge);

            bool transitioned = processor.Execute(
                default,
                out TestState resultState);

            Assert.That(transitioned, Is.True);
            Assert.That(resultState, Is.EqualTo(TestState.Dodge));
            Assert.That(inputBufferController.HasBufferedCommand(
                InputCommandConstants.DodgeCommandId), Is.True);
            Assert.That(inputBufferController.IsLocked, Is.False);
        }

        [Test]
        public void DodgeProcessorWritesVelocityOnlyDuringActive()
        {
            var body = new TestMovementBody();
            var phase = ActionPhase.Active;
            DodgeMovementConfig config =
                ScriptableObject.CreateInstance<DodgeMovementConfig>();

            try
            {
                var processor = new DodgeProcessor<
                    TestState,
                    TestPayload>(
                    movementBodyVelocityMutator: body,
                    phaseSource: new Func<ActionPhaseSnapshotData>(
                        () => new ActionPhaseSnapshotData(phase, false, false)),
                    directionSource: new Func<Vector2>(() => Vector2.up),
                    dodgeMovementConfig: config,
                    locomotionMovementState: TestState.Locomotion);

                bool transitioned = processor.Execute(
                    new TestPayload(Vector2.right),
                    out TestState resultState);

                Assert.That(transitioned, Is.False);
                Assert.That(resultState, Is.EqualTo(default(TestState)));
                // The payload direction plays no part.
                Assert.That(body.Velocity, Is.EqualTo(Vector2.up * config.Speed));

                phase = ActionPhase.Recovery;
                processor.Execute(new TestPayload(Vector2.right), out _);
                Assert.That(body.Velocity, Is.EqualTo(Vector2.zero));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void DodgeProcessorTransitionsWhenActionHasFinished()
        {
            var body = new TestMovementBody
            {
                Velocity = Vector2.up,
            };
            DodgeMovementConfig config =
                ScriptableObject.CreateInstance<DodgeMovementConfig>();

            try
            {
                var processor = new DodgeProcessor<
                    TestState,
                    TestPayload>(
                    movementBodyVelocityMutator: body,
                    phaseSource: new Func<ActionPhaseSnapshotData>(
                        () => new ActionPhaseSnapshotData(ActionPhase.None, true, false)),
                    directionSource: new Func<Vector2>(() => Vector2.up),
                    dodgeMovementConfig: config,
                    locomotionMovementState: TestState.Locomotion);

                bool transitioned = processor.Execute(
                    default,
                    out TestState resultState);

                Assert.That(transitioned, Is.True);
                Assert.That(resultState, Is.EqualTo(TestState.Locomotion));
                Assert.That(body.Velocity, Is.EqualTo(Vector2.zero));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        private enum TestState
        {
            Locomotion,
            Dodge,
        }

        private readonly struct TestPayload : ILocomotionPayload
        {
            public TestPayload(Vector2 direction)
            {
                Direction = direction;
            }

            public Vector2 Direction { get; }
        }

        private sealed class TestInputBufferController :
            IInputBufferController
        {
            public bool IsLocked { get; set; }
            public InputBufferCommandDescriptor BufferedCommand { get; private set; }

            public bool HasBufferedCommand(ushort commandId)
            {
                return BufferedCommand.CommandId == commandId;
            }

            public void BufferCommand(
                InputBufferCommandDescriptor command,
                float lifetimeSeconds)
            {
                BufferedCommand = command;
            }

            public bool BeginAction(ushort commandId)
            {
                if (IsLocked ||
                    !HasBufferedCommand(commandId))
                {
                    return false;
                }

                BufferedCommand = default;
                IsLocked = true;
                return true;
            }

            public void EndAction()
            {
                IsLocked = false;
            }
        }

        private sealed class TestMovementBody : IMovementBodyVelocityMutator
        {
            public Vector2 Velocity { get; set; }
        }
    }
}
