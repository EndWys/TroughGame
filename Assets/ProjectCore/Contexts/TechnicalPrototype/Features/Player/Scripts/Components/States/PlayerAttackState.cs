using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerAttackState : BaseEntityState<PlayerEntityState, PlayerEntityPayload>
    {
        private const float FacingAxisThreshold = 0.01f;

        [SerializeField] private CombatActionProfileConfig _actionProfile;

        private IInputBufferController _inputBufferController;
        private IEntityStateTimerMutator _entityStateTimerMutator;
        private ICombatActionMutator _combatAction;
        private IPlayerInputStateAccessor _inputState;
        private IPlayerFacingDirectionMutator _facing;
        private IMovementBodyVelocityMutator _body;
        private ActionTimingData _timing;

        public CombatActionProfileConfig ActionProfile => _actionProfile;

        public ActionPhase Phase => _timing.Evaluate(ElapsedTicks).Phase;

        private int ElapsedTicks => _timing.TotalTicks - _entityStateTimerMutator.StateTimerRemainingTicks;

        [Inject]
        private void Construct(
            IInputBufferController inputBufferController,
            IEntityStateTimerMutator entityStateTimerMutator,
            ICombatActionMutator combatAction,
            IPlayerInputStateAccessor inputState,
            IPlayerFacingDirectionMutator facing,
            IMovementBodyVelocityMutator body)
        {
            _inputBufferController = inputBufferController;
            _entityStateTimerMutator = entityStateTimerMutator;
            _combatAction = combatAction;
            _inputState = inputState;
            _facing = facing;
            _body = body;
        }

        public override void Enter()
        {
            StartExecution();
        }

        public override PlayerEntityState Tick(PlayerEntityPayload payload)
        {
            _body.Velocity = Vector2.zero;
            ActionPhaseSnapshotData snapshot = _timing.Evaluate(ElapsedTicks);

            if (snapshot.IsComplete)
            {
                return PlayerEntityState.Idle;
            }

            if (!snapshot.IsRecoveryCancelWindowOpen)
            {
                return PlayerEntityState.Attack;
            }

            if (_inputBufferController.HasBufferedCommand(InputCommandConstants.AttackCommandId))
            {
                // A chained attack is a new execution inside the same state.
                _inputBufferController.EndAction();
                StartExecution();
                return PlayerEntityState.Attack;
            }

            return base.Tick(payload);
        }

        public override void Exit()
        {
            _combatAction?.EndCombatAction();
            _entityStateTimerMutator?.StopStateTimer();
            _inputBufferController?.EndAction();
        }

        protected override IReadOnlyList<IStateProcessor<PlayerEntityState, PlayerEntityPayload>>
            CreateProcessors()
        {
            if (_inputBufferController == null ||
                _entityStateTimerMutator == null ||
                _combatAction == null ||
                _inputState == null ||
                _facing == null ||
                _body == null)
            {
                throw new InvalidOperationException("Attack state dependencies are not configured.");
            }

            if (_actionProfile == null)
            {
                throw new InvalidOperationException("Attack state requires an action profile reference.");
            }

            _timing = CombatActionProfileValidation.CompileTiming(
                _actionProfile, _entityStateTimerMutator.TickDeltaSeconds);

            return new IStateProcessor<PlayerEntityState, PlayerEntityPayload>[]
            {
                CreateProcessor<BufferedCommandTransitionProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    InputCommandConstants.DodgeCommandId,
                    PlayerEntityState.Dodge),
            };
        }

        protected override PlayerEntityState FallbackState => PlayerEntityState.Attack;

        private void StartExecution()
        {
            if (!_inputBufferController.BeginAction(InputCommandConstants.AttackCommandId))
            {
                throw new InvalidOperationException("Attack started without a pending Attack command.");
            }

            Vector2 direction = _inputState.LatestInputDirection;

            if (direction.sqrMagnitude > 0f)
            {
                _facing.SetFacingDirection(PlayerFacingDirectionUtility.FromVector(
                    direction, _facing.FacingDirection, FacingAxisThreshold));
            }
            else
            {
                direction = PlayerFacingDirectionUtility.ToVector(_facing.FacingDirection);
            }

            _body.Velocity = Vector2.zero;
            _combatAction.BeginCombatAction(_actionProfile.ActionId, direction.normalized);
            _entityStateTimerMutator.StartStateTimerTicks(_timing.TotalTicks);
        }
    }
}
