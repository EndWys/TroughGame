using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>
    /// Short frontal attack: the enemy stands still through all phases. The timeline, cooldown and combat
    /// action are started by <see cref="EnemyAttackTransitionProcessor"/> and ended in <see cref="Exit"/>.
    /// </summary>
    public sealed class EnemyAttackState :
        BaseEntityState<EnemyEntityState, EnemyEntityPayload>,
        IEnemyActionPhaseAccessor,
        ICombatActionTimelineAccessor
    {
        private IEnemyAttackStateMutator _attackState;
        private ICombatActionMutator _combatAction;
        private IMovementBodyVelocityMutator _body;
        private CombatActionProfileConfig _actionProfile;
        private ActionTimingData _timing;

        [Inject]
        private void Construct(
            IEnemyAttackStateMutator attackState,
            ICombatActionMutator combatAction,
            IMovementBodyVelocityMutator body)
        {
            _attackState = attackState ?? throw new ArgumentNullException(nameof(attackState));
            _combatAction = combatAction ?? throw new ArgumentNullException(nameof(combatAction));
            _body = body ?? throw new ArgumentNullException(nameof(body));
        }

        public CombatActionProfileConfig ActionProfile => _actionProfile;

        public ActionPhase Phase => _timing.Evaluate(ElapsedTicks).Phase;

        private int ElapsedTicks => _timing.TotalTicks - _attackState.ActionRemainingTicks;

        public bool TryGetRunningTimeline(out ActionTimingData timing, out int endTick)
        {
            timing = _timing;
            endTick = 0;

            if (_timing.TotalTicks <= 0 || !_attackState.ActionTimer.IsRunning)
            {
                return false;
            }

            endTick = _attackState.ActionTimer.TargetTick.Value;
            return true;
        }

        /// <summary>Called by the ability before <see cref="BaseProcessorsBasedMonoBehaviourState{T,P}.Init"/>.</summary>
        public void ApplyAttackProfile(CombatActionProfileConfig profile)
        {
            _actionProfile = profile;
        }

        public override void Enter()
        {
            _body.Velocity = Vector2.zero;
        }

        public override EnemyEntityState Tick(EnemyEntityPayload payload)
        {
            _body.Velocity = Vector2.zero;
            return _timing.Evaluate(ElapsedTicks).IsComplete
                ? EnemyEntityState.Idle
                : EnemyEntityState.Attack;
        }

        public override void Exit()
        {
            _combatAction.EndCombatAction();
            _attackState.EndAttackTimeline();
        }

        protected override IReadOnlyList<IStateProcessor<EnemyEntityState, EnemyEntityPayload>>
            CreateProcessors()
        {
            if (_attackState == null || _combatAction == null || _body == null)
            {
                throw new InvalidOperationException("Enemy attack state dependencies are not configured.");
            }

            if (_actionProfile == null)
            {
                throw new InvalidOperationException("Enemy attack state requires an action profile.");
            }

            _timing = CombatActionProfileValidation.CompileTiming(_actionProfile, _attackState.TickDeltaSeconds);
            return Array.Empty<IStateProcessor<EnemyEntityState, EnemyEntityPayload>>();
        }

        protected override EnemyEntityState FallbackState => EnemyEntityState.Attack;
    }
}
