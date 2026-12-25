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
        private IPlayerDodgeDirectionMutator _dodgeDirection;
        private IPlayerInputStateAccessor _inputState;
        private IPlayerFacingDirectionMutator _facing;
        private INetworkBehaviourAccessor _networkBehaviourAccessor;
        private ActionTimingData _timing;

        [Inject]
        private void Construct(
            IInputBufferController inputBufferController,
            IEntityStateTimerMutator entityStateTimerMutator,
            ICombatInvulnerabilityMutator invulnerability,
            IMovementBodyVelocityMutator body,
            IPlayerDodgeDirectionMutator dodgeDirection,
            IPlayerInputStateAccessor inputState,
            IPlayerFacingDirectionMutator facing,
            INetworkBehaviourAccessor networkBehaviourAccessor)
        {
            _body = body ?? throw new ArgumentNullException(nameof(body));
            _invulnerability = invulnerability;
            _inputBufferController = inputBufferController;
            _entityStateTimerMutator = entityStateTimerMutator;
            _dodgeDirection = dodgeDirection;
            _inputState = inputState;
            _facing = facing;
            _networkBehaviourAccessor = networkBehaviourAccessor;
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
            FixDirection();
        }

        public override void Exit()
        {
            _invulnerability?.ClearInvulnerability();
            _inputBufferController?.EndAction();
            _entityStateTimerMutator?.StopStateTimer();
            _dodgeDirection?.SetDodgeDirection(Vector2.zero);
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

            if (_dodgeDirection == null ||
                _inputState == null ||
                _facing == null ||
                _networkBehaviourAccessor == null)
            {
                throw new InvalidOperationException("Dodge state dependencies are not configured.");
            }

            _timing = MovementConfigValidation.CompileDodgeTiming(
                _dodgeMovementConfig, _entityStateTimerMutator.TickDeltaSeconds);
            Func<ActionPhaseSnapshotData> phaseSource = () => _timing.Evaluate(ElapsedTicks);

            Func<Vector2> directionSource = () => _dodgeDirection.DodgeDirection;

            return new IStateProcessor<PlayerEntityState, PlayerEntityPayload>[]
            {
                CreateProcessor<DodgeProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    phaseSource,
                    directionSource,
                    _dodgeMovementConfig,
                    PlayerEntityState.Locomotion),
            };
        }

        protected override PlayerEntityState FallbackState => PlayerEntityState.Dodge;

        // Fixed once and networked: later ticks and resimulation must not read the input again.
        private void FixDirection()
        {
            // The body stands until the Active phase, so the Dodge starts from this very point.
            Vector2 origin = _networkBehaviourAccessor.ParentNetworkBehaviour.transform.position;
            PlayerAimStateModel aim = _inputState.LatestLookAim;
            PlayerFacingDirection facing = _facing.FacingDirection;
            _dodgeDirection.SetDodgeDirection(PlayerAimUtility.ResolveDirection(aim, origin, facing));
            _facing.SetFacingDirection(PlayerAimUtility.ResolveFacing(aim, origin, facing));
        }
    }
}
