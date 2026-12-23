using System;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyDashTransitionProcessor :
        IStateProcessor<EnemyEntityState, EnemyEntityPayload>
    {
        private readonly IMovementCollisionBodyAccessor _movementCollisionBodyAccessor;
        private readonly IMovementObstacleProbe _movementObstacleProbe;
        private readonly IEnemyDashStateMutator _dashStateMutator;
        private readonly IEnemyAttackStateMutator _attackState;
        private readonly ICombatActionMutator _combatAction;
        private readonly DashMovementConfig _dashMovementConfig;
        private readonly CombatActionProfileConfig _attackProfile;
        private readonly int _totalTicks;
        private readonly float _flightSeconds;

        public EnemyDashTransitionProcessor(
            IMovementCollisionBodyAccessor movementCollisionBodyAccessor,
            IMovementObstacleProbe movementObstacleProbe,
            IEnemyDashStateMutator dashStateMutator,
            IEnemyAttackStateMutator attackState,
            ICombatActionMutator combatAction,
            DashMovementConfig dashMovementConfig,
            CombatActionProfileConfig attackProfile)
        {
            _movementCollisionBodyAccessor = movementCollisionBodyAccessor ??
                throw new ArgumentNullException(nameof(movementCollisionBodyAccessor));
            _movementObstacleProbe = movementObstacleProbe ??
                throw new ArgumentNullException(nameof(movementObstacleProbe));
            _dashStateMutator = dashStateMutator ??
                throw new ArgumentNullException(nameof(dashStateMutator));
            _attackState = attackState ?? throw new ArgumentNullException(nameof(attackState));
            _combatAction = combatAction ?? throw new ArgumentNullException(nameof(combatAction));
            _dashMovementConfig = dashMovementConfig ??
                throw new ArgumentNullException(nameof(dashMovementConfig));
            _attackProfile = attackProfile ?? throw new ArgumentNullException(nameof(attackProfile));

            float dt = attackState.TickDeltaSeconds;
            ActionTimingData timing = EnemyAttackValidation.ValidateDashAttack(dashMovementConfig, attackProfile, dt);
            _totalTicks = timing.TotalTicks;
            // The dash timer must end with Active (not earlier): Preparation holds the dash back.
            _flightSeconds = timing.ActiveEndTicks * dt;
        }

        public bool Execute(EnemyEntityPayload payload, out EnemyEntityState resultState)
        {
            if (!payload.IsDashRequested ||
                payload.Direction.sqrMagnitude <= Mathf.Epsilon ||
                IsDashPathBlocked(payload.Direction))
            {
                resultState = default;
                return false;
            }

            _attackState.BeginAttackTimeline(_totalTicks);
            _combatAction.BeginCombatAction(_attackProfile.ActionId, payload.Direction.normalized);
            _dashStateMutator.StartDash(
                targetPosition: payload.DashTargetPosition,
                direction: payload.Direction,
                durationSeconds: _flightSeconds,
                cooldownSeconds: _dashMovementConfig.CooldownSeconds);
            resultState = EnemyEntityState.Dash;
            return true;
        }

        private bool IsDashPathBlocked(Vector2 dashDirection)
        {
            return _movementObstacleProbe.TryProbe(
                _movementCollisionBodyAccessor,
                dashDirection,
                _dashMovementConfig.Distance,
                out _);
        }
    }
}
