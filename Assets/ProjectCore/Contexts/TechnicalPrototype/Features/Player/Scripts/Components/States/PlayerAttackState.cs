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

        [SerializeField] private PlayerAttackSetConfig _attackSet;

        private IInputBufferController _inputBufferController;
        private IEntityStateTimerMutator _entityStateTimerMutator;
        private ICombatActionMutator _combatAction;
        private IPlayerInputStateAccessor _inputState;
        private IPlayerFacingDirectionMutator _facing;
        private IMovementBodyVelocityMutator _body;
        private IPlayerAttackSelectionAccessor _selection;
        private INetworkBehaviourAccessor _networkBehaviourAccessor;
        private ActionTimingData[] _timings;

        [Inject]
        private void Construct(
            IInputBufferController inputBufferController,
            IEntityStateTimerMutator entityStateTimerMutator,
            ICombatActionMutator combatAction,
            IPlayerInputStateAccessor inputState,
            IPlayerFacingDirectionMutator facing,
            IMovementBodyVelocityMutator body,
            IPlayerAttackSelectionAccessor selection,
            INetworkBehaviourAccessor networkBehaviourAccessor)
        {
            _inputBufferController = inputBufferController;
            _entityStateTimerMutator = entityStateTimerMutator;
            _combatAction = combatAction;
            _inputState = inputState;
            _facing = facing;
            _body = body;
            _selection = selection;
            _networkBehaviourAccessor = networkBehaviourAccessor;
        }

        public int SlotCount => _attackSet.Slots.Count;

        /// <summary>Profile of the running execution, resolved by the networked action id; null outside one.</summary>
        public CombatActionProfileConfig RunningProfile =>
            TryGetRunning(out int slot) ? _attackSet.Slots[slot].Profile : null;

        public ActionPhase Phase =>
            TryGetRunning(out int slot) ? Evaluate(slot).Phase : ActionPhase.None;

        /// <summary>Timing of the running execution and the target tick of the state timer; false if none runs.</summary>
        public bool TryGetRunningTimeline(out ActionTimingData timing, out int endTick)
        {
            timing = default;
            endTick = 0;

            if (!TryGetRunning(out int slot) || !_entityStateTimerMutator.EntityStateTimer.IsRunning)
            {
                return false;
            }

            timing = _timings[slot];
            endTick = _entityStateTimerMutator.EntityStateTimer.TargetTick.Value;
            return true;
        }

        public string GetLabel(int index)
        {
            return index >= 0 && index < _attackSet.Slots.Count
                ? PlayerAttackSetValidation.GetLabel(_attackSet.Slots[index])
                : "?";
        }

        public override void Enter()
        {
            StartExecution();
        }

        public override PlayerEntityState Tick(PlayerEntityPayload payload)
        {
            _body.Velocity = Vector2.zero;

            if (!TryGetRunning(out int slot))
            {
                return PlayerEntityState.Idle;
            }

            ActionPhaseSnapshotData snapshot = Evaluate(slot);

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
                _body == null ||
                _selection == null ||
                _networkBehaviourAccessor == null)
            {
                throw new InvalidOperationException("Attack state dependencies are not configured.");
            }

            _timings = PlayerAttackSetValidation.Compile(_attackSet, _entityStateTimerMutator.TickDeltaSeconds);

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

            // The hitbox is built from the same root position.
            Vector2 origin = _networkBehaviourAccessor.ParentNetworkBehaviour.transform.position;
            Vector2 direction = PlayerAimUtility.ResolveDirection(
                _inputState.LatestAim, origin, _facing.FacingDirection);
            _facing.SetFacingDirection(PlayerFacingDirectionUtility.FromVector(
                direction, _facing.FacingDirection, FacingAxisThreshold));

            _body.Velocity = Vector2.zero;

            // The selection of this tick is already applied: the state machine writes it before the states update.
            int slot = Mathf.Clamp(_selection.SelectedAttackIndex, 0, _timings.Length - 1);
            _combatAction.BeginCombatAction(_attackSet.Slots[slot].Profile.ActionId, direction);
            _entityStateTimerMutator.StartStateTimerTicks(_timings[slot].TotalTicks);
        }

        private ActionPhaseSnapshotData Evaluate(int slot)
        {
            int elapsed = _timings[slot].TotalTicks - _entityStateTimerMutator.StateTimerRemainingTicks;
            return _timings[slot].Evaluate(elapsed);
        }

        // The running attack is found by the networked action id, not by the current selection.
        private bool TryGetRunning(out int slot)
        {
            ushort actionId = _combatAction.CombatAction.ActionId;
            IReadOnlyList<PlayerAttackSlotData> slots = _attackSet.Slots;

            for (int index = 0; actionId != 0 && index < slots.Count; index++)
            {
                if (slots[index].Profile.ActionId == actionId)
                {
                    slot = index;
                    return true;
                }
            }

            slot = -1;
            return false;
        }
    }
}
