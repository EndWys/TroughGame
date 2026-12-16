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
        private ActionTimingData _timing;

        public ActionPhase Phase => _timing.Evaluate(ElapsedTicks).Phase;

        private int ElapsedTicks => _timing.TotalTicks - _entityStateTimerMutator.StateTimerRemainingTicks;

        [Inject]
        private void Construct(
            IInputBufferController inputBufferController,
            IEntityStateTimerMutator entityStateTimerMutator,
            ICombatInvulnerabilityMutator invulnerability)
        {
            _invulnerability = invulnerability;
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

            if (!_inputBufferController.BeginAction(InputCommandConstants.DodgeCommandId))
            {
                throw new InvalidOperationException("Dodge state entered without a pending Dodge command.");
            }

            _entityStateTimerMutator.StartStateTimerTicks(_timing.TotalTicks);
        }

        public override PlayerEntityState Tick(PlayerEntityPayload payload)
        {
            int elapsed = ElapsedTicks;

            if (_timing.Evaluate(elapsed).Phase == ActionPhase.Active)
            {
                // The end tick is the same on every call, so resimulation is harmless.
                _invulnerability.StartInvulnerability(_timing.ActiveEndTicks - elapsed);
            }

            return base.Tick(payload);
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
