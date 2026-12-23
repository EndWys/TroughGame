using System;
using ProjectCore.GameCore;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    [CreateAssetMenu(
        fileName = "Config_TechnicalPrototype_Enemy_ShortAttackAbility",
        menuName = "SO/TechnicalPrototype/Enemy/Short Attack Ability")]
    public sealed class EnemyShortAttackAbilityConfig : ScriptableObject
    {
        [SerializeField] private CombatActionProfileConfig _attackProfile;
        [SerializeField, Min(0.01f)] private float _triggerDistance = 0.9f;
        [SerializeField, Min(0f)] private float _cooldownSeconds = 1.2f;

        public CombatActionProfileConfig AttackProfile => _attackProfile;
        public float TriggerDistance => _triggerDistance;
        public float CooldownSeconds => _cooldownSeconds;

        public BaseEnemyChaseAbilityProcessor CreateChaseAbilityProcessor(
            INetworkBehaviourAccessor networkBehaviourAccessor,
            IEnemyAttackStateAccessor attackStateAccessor)
        {
            if (_attackProfile == null)
            {
                throw new InvalidOperationException(
                    "Enemy short attack ability requires an attack profile reference.");
            }

            return new EnemyShortAttackChaseAbilityProcessor(
                networkBehaviourAccessor ?? throw new ArgumentNullException(nameof(networkBehaviourAccessor)),
                attackStateAccessor ?? throw new ArgumentNullException(nameof(attackStateAccessor)),
                _triggerDistance);
        }
    }
}
