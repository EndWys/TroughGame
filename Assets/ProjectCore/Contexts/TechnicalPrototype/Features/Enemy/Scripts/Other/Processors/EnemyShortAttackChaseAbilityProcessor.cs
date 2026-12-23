using System;
using ProjectCore.GameCore;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyShortAttackChaseAbilityProcessor : BaseEnemyChaseAbilityProcessor
    {
        private readonly INetworkBehaviourAccessor _networkBehaviourAccessor;
        private readonly IEnemyAttackStateAccessor _attackStateAccessor;
        private readonly float _triggerDistance;

        public EnemyShortAttackChaseAbilityProcessor(
            INetworkBehaviourAccessor networkBehaviourAccessor,
            IEnemyAttackStateAccessor attackStateAccessor,
            float triggerDistance)
        {
            _networkBehaviourAccessor = networkBehaviourAccessor ??
                throw new ArgumentNullException(nameof(networkBehaviourAccessor));
            _attackStateAccessor = attackStateAccessor ??
                throw new ArgumentNullException(nameof(attackStateAccessor));
            _triggerDistance = triggerDistance;
        }

        public override bool TryCreateInput(
            NetworkEntityIdData targetEntityId,
            Vector2 targetPosition,
            Vector2 approachPosition,
            out EnemyInputData input)
        {
            if (targetEntityId.Type != PlayerNetworkEntityConstants.Player ||
                !_attackStateAccessor.IsCooldownFinished)
            {
                input = default;
                return false;
            }

            Vector2 enemyPosition = _networkBehaviourAccessor.ParentNetworkBehaviour.transform.position;
            Vector2 toTarget = targetPosition - enemyPosition;
            float distanceSqr = toTarget.sqrMagnitude;

            if (distanceSqr <= Mathf.Epsilon || distanceSqr > _triggerDistance * _triggerDistance)
            {
                input = default;
                return false;
            }

            input = new EnemyInputData(toTarget.normalized, isAttackRequested: true);
            return true;
        }
    }
}
