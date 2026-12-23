using System;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>Starts the short attack from Idle/Locomotion when AI requested it and the cooldown is over.</summary>
    public sealed class EnemyAttackTransitionProcessor :
        IStateProcessor<EnemyEntityState, EnemyEntityPayload>
    {
        private readonly IEnemyAttackStateMutator _attackState;
        private readonly ICombatActionMutator _combatAction;
        private readonly CombatActionProfileConfig _profile;
        private readonly int _totalTicks;
        private readonly int _cooldownTicks;

        public EnemyAttackTransitionProcessor(
            IEnemyAttackStateMutator attackState,
            ICombatActionMutator combatAction,
            EnemyShortAttackAbilityConfig config)
        {
            _attackState = attackState ?? throw new ArgumentNullException(nameof(attackState));
            _combatAction = combatAction ?? throw new ArgumentNullException(nameof(combatAction));
            if (config == null) throw new ArgumentNullException(nameof(config));

            ActionTimingData timing = EnemyAttackValidation.ValidateShortAttack(config, attackState.TickDeltaSeconds);
            _profile = config.AttackProfile;
            _totalTicks = timing.TotalTicks;
            _cooldownTicks = EnemyAttackValidation.CountTicks(config.CooldownSeconds, attackState.TickDeltaSeconds);
        }

        public bool Execute(EnemyEntityPayload payload, out EnemyEntityState resultState)
        {
            if (!payload.IsAttackRequested ||
                payload.Direction.sqrMagnitude <= Mathf.Epsilon ||
                !_attackState.IsCooldownFinished)
            {
                resultState = default;
                return false;
            }

            _attackState.BeginAttackTimeline(_totalTicks);
            _attackState.StartAttackCooldown(_cooldownTicks);
            _combatAction.BeginCombatAction(_profile.ActionId, payload.Direction.normalized);
            resultState = EnemyEntityState.Attack;
            return true;
        }
    }
}
