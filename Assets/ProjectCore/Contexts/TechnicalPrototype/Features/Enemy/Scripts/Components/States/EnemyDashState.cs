using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>
    /// Dash attack: Preparation and Recovery stand still, Active is exactly the flight driven by the
    /// existing <c>DashProcessor</c>. The action is started by <see cref="EnemyDashTransitionProcessor"/>.
    /// </summary>
    public sealed class EnemyDashState :
        BaseEntityState<EnemyEntityState, EnemyEntityPayload>,
        IEnemyActionPhaseAccessor,
        ICombatActionTimelineAccessor
    {
        [SerializeField] private DashMovementConfig _dashMovementConfig;

        private IEnemyDashStateMutator _dashStateMutator;
        private IEnemyAttackStateMutator _attackState;
        private ICombatActionMutator _combatAction;
        private IMovementBodyVelocityMutator _body;
        private CombatActionProfileConfig _actionProfile;
        private ActionTimingData _timing;

        [Inject]
        private void Construct(
            IEnemyDashStateMutator dashStateMutator,
            IEnemyAttackStateMutator attackState,
            ICombatActionMutator combatAction,
            IMovementBodyVelocityMutator body)
        {
            _attackState = attackState ?? throw new ArgumentNullException(nameof(attackState));
            _combatAction = combatAction ?? throw new ArgumentNullException(nameof(combatAction));
            _body = body ?? throw new ArgumentNullException(nameof(body));
            _dashStateMutator = dashStateMutator ??
                throw new ArgumentNullException(nameof(dashStateMutator));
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
            // The body still moves in the transition tick, which already belongs to Preparation.
            _body.Velocity = Vector2.zero;
        }

        public override EnemyEntityState Tick(EnemyEntityPayload payload)
        {
            ActionPhaseSnapshotData snapshot = _timing.Evaluate(ElapsedTicks);

            if (snapshot.IsComplete)
            {
                return EnemyEntityState.Locomotion;
            }

            if (snapshot.Phase != ActionPhase.Active)
            {
                _body.Velocity = Vector2.zero;
                return EnemyEntityState.Dash;
            }

            return base.Tick(payload);
        }

        public override void Exit()
        {
            _dashStateMutator.StopDash();
            _combatAction.EndCombatAction();
            _attackState.EndAttackTimeline();
        }

        protected override IReadOnlyList<IStateProcessor<EnemyEntityState, EnemyEntityPayload>>
            CreateProcessors()
        {
            if (_dashMovementConfig == null)
            {
                throw new InvalidOperationException(
                    "Enemy dash state requires a dash movement config reference.");
            }

            MovementConfigValidation.ValidateDash(_dashMovementConfig);
            _timing = EnemyAttackValidation.ValidateDashAttack(
                _dashMovementConfig,
                _actionProfile,
                _attackState.TickDeltaSeconds);

            return new IStateProcessor<EnemyEntityState, EnemyEntityPayload>[]
            {
                CreateProcessor<DashProcessor<EnemyEntityState, EnemyEntityPayload>>(
                    _dashMovementConfig,
                    (Func<Vector2>)GetDashDirection,
                    (Func<float>)GetSimulationDeltaTime,
                    EnemyEntityState.Locomotion),
            };
        }

        protected override EnemyEntityState FallbackState => EnemyEntityState.Dash;

        private Vector2 GetDashDirection()
        {
            return _dashStateMutator.DashDirection;
        }

        private float GetSimulationDeltaTime()
        {
            return _attackState.TickDeltaSeconds;
        }
    }
}
