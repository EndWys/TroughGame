using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, sourceNamespace: "ProjectCore.TechnicalPrototype", sourceAssembly: "ProjectCore.Runtime", sourceClassName: "DodgeState")]
    public sealed class PlayerDodgeState : BaseEntityState<PlayerEntityState, PlayerEntityPayload>
    {
        [SerializeField] private DodgeMovementConfig _dodgeMovementConfig;

        private IInputBufferController _inputBufferController;
        private IEntityStateTimerMutator _entityStateTimerMutator;

        [Inject]
        private void Construct(
            IInputBufferController inputBufferController,
            IEntityStateTimerMutator entityStateTimerMutator)
        {
            _inputBufferController = inputBufferController;
            _entityStateTimerMutator = entityStateTimerMutator;
        }

        public override void Enter()
        {
            if (_inputBufferController == null ||
                _entityStateTimerMutator == null ||
                _dodgeMovementConfig == null)
            {
                throw new InvalidOperationException(
                    "Dodge state is not configured for the input command controller.");
            }

            if (!_inputBufferController.BeginAction(MovementInputCommandConstants.DodgeCommandId))
            {
                throw new InvalidOperationException("Dodge state entered without a pending Dodge command.");
            }

            _entityStateTimerMutator.StartStateTimer(_dodgeMovementConfig.DurationSeconds);
        }

        public override void Exit()
        {
            _inputBufferController?.EndAction();
            _entityStateTimerMutator?.StopStateTimer();
        }

        protected override IReadOnlyList<IStateProcessor<PlayerEntityState, PlayerEntityPayload>>
            CreateProcessors()
        {
            if (_inputBufferController == null)
            {
                throw new InvalidOperationException("Dodge state requires an input command controller.");
            }

            if (_entityStateTimerMutator == null)
            {
                throw new InvalidOperationException("Dodge state requires entity state timing.");
            }

            if (_dodgeMovementConfig == null)
            {
                throw new InvalidOperationException(
                    "Dodge state requires a Dodge movement config reference.");
            }

            MovementConfigValidation.ValidateDodge(_dodgeMovementConfig);

            return new IStateProcessor<PlayerEntityState, PlayerEntityPayload>[]
            {
                CreateProcessor<DodgeProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    _dodgeMovementConfig,
                    PlayerEntityState.Locomotion),
            };
        }

        protected override PlayerEntityState FallbackState => PlayerEntityState.Dodge;
    }
}
