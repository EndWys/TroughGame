using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerFacingDirectionProcessorTests
    {
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PlayerFacingDirectionProcessorRoot");
            _root.transform.position = new Vector3(3f, -2f, 0f);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
        }

        [Test]
        public void ProcessorTurnsToTheLookAimFromTheRootAndNotToTheMovement()
        {
            FacingDirectionMutatorStub mutator = new(PlayerFacingDirection.SouthEast);

            bool hasTransition = Execute(mutator, PointFromRoot(new Vector2(-2f, 2f)), new Vector2(1f, -1f),
                out PlayerEntityState resultState);

            Assert.That(hasTransition, Is.False);
            Assert.That(resultState, Is.EqualTo(default(PlayerEntityState)));
            Assert.That(mutator.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));
        }

        [Test]
        public void ProcessorKeepsTheHalfOfTheAxisTheAimHasNotPassed()
        {
            FacingDirectionMutatorStub mutator = new(PlayerFacingDirection.SouthWest);

            Execute(mutator, PointFromRoot(new Vector2(0.03f, 2f)), Vector2.right, out _);

            Assert.That(mutator.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));
        }

        [Test]
        public void ProcessorKeepsTheFacingWithoutALookAim()
        {
            FacingDirectionMutatorStub mutator = new(PlayerFacingDirection.SouthWest);

            Execute(mutator, default, new Vector2(1f, 1f), out _);

            Assert.That(mutator.FacingDirection, Is.EqualTo(PlayerFacingDirection.SouthWest));
        }

        private PlayerAimStateModel PointFromRoot(Vector2 offset) => new PlayerAimStateModel
        {
            Kind = PlayerAimKind.Point,
            Value = (Vector2)_root.transform.position + offset,
        };

        private bool Execute(
            IPlayerFacingDirectionMutator mutator,
            PlayerAimStateModel lookAim,
            Vector2 movement,
            out PlayerEntityState resultState)
        {
            PlayerFourDirectionalFacingProcessor<PlayerEntityState, PlayerEntityPayload> processor = new(
                mutator,
                new InputStateStub(lookAim),
                new NetworkAccessorStub(_root.AddComponent<RootBehaviour>()));

            return processor.Execute(
                new PlayerEntityPayload(new PlayerInputFrameData(movement)), out resultState);
        }

        private sealed class InputStateStub : IPlayerInputStateAccessor
        {
            public InputStateStub(PlayerAimStateModel lookAim)
            {
                LatestLookAim = lookAim;
            }

            public Fusion.NetworkButtons PreviousButtons => default;
            public PlayerAimStateModel LatestAim => default;
            public PlayerAimStateModel LatestLookAim { get; }
        }

        private sealed class NetworkAccessorStub : INetworkBehaviourAccessor
        {
            public NetworkAccessorStub(Fusion.NetworkBehaviour parent)
            {
                ParentNetworkBehaviour = parent;
            }

            public Fusion.NetworkBehaviour ParentNetworkBehaviour { get; }
        }

        private sealed class RootBehaviour : Fusion.NetworkBehaviour { }

        private sealed class FacingDirectionMutatorStub : IPlayerFacingDirectionMutator
        {
            public FacingDirectionMutatorStub(PlayerFacingDirection facingDirection)
            {
                FacingDirection = facingDirection;
            }

            public PlayerFacingDirection FacingDirection { get; private set; }

            public void SetFacingDirection(PlayerFacingDirection facingDirection)
            {
                FacingDirection = facingDirection;
            }
        }
    }
}
