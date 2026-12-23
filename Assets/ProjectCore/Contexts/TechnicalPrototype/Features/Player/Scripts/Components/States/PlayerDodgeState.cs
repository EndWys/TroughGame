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
        private ICombatInvulnerabilityMutator _invulnerability;
        private IMovementBodyVelocityMutator _body;
        private ActionTimingData _timing;

        [Inject]
        private void Construct(
            IInputBufferController inputBufferController,
            IEntityStateTimerMutator entityStateTimerMutator,
            ICombatInvulnerabilityMutator invulnerability,
            IMovementBodyVelocityMutator body)
        {
            _body = body ?? throw new ArgumentNullException(nameof(body));
            _invulnerability = invulnerability;
            _inputBufferController = inputBufferController;
            _entityStateTimerMutator = entityStateTimerMutator;
        }

        public ActionPhase Phase => _timing.Evaluate(ElapsedTicks).Phase;

        private int ElapsedTicks => _timing.TotalTicks - _entityStateTimerMutator.StateTimerRemainingTicks;

        public override void Enter()
        {
            if (_inputBufferController == null ||
                _entityStateTimerMutator == null ||
                _dodgeMovementConfig == null)
            {
                throw new InvalidOperationException(
                    "Dodge state is not configured for the input command controller.");
            }

            if (!_inputBufferController.BeginAction(InputCommandConstants.DodgeCommandId))
            {
                throw new InvalidOperationException("Dodge state entered without a pending Dodge command.");
            }

            // The body still moves in the transition tick, which already belongs to Preparation.
            _body.Velocity = Vector2.zero;
            _entityStateTimerMutator.StartStateTimerTicks(_timing.TotalTicks);
            // The whole window is scheduled up front, so it does not depend on the entity tick order.
            _invulnerability.StartInvulnerability(_timing.PreparationTicks, _timing.ActiveTicks);
        }

        public override void Exit()
        {
            _invulnerability?.ClearInvulnerability();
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

            _timing = MovementConfigValidation.CompileDodgeTiming(
                _dodgeMovementConfig, _entityStateTimerMutator.TickDeltaSeconds);
            Func<ActionPhaseSnapshotData> phaseSource = () => _timing.Evaluate(ElapsedTicks);

            return new IStateProcessor<PlayerEntityState, PlayerEntityPayload>[]
            {
                CreateProcessor<DodgeProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    phaseSource,
                    _dodgeMovementConfig,
                    PlayerEntityState.Locomotion),
            };
        }

        protected override PlayerEntityState FallbackState => PlayerEntityState.Dodge;
    }
}
