using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using ProjectCore.Template;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyShortAttackAbilityComponent :
        MonoBehaviour,
        IEnemyEntityStateContributor,
        IEnemyChaseAbilityContributor
    {
        [SerializeField] private EnemyAttackState _attackState;
        [SerializeField] private EnemyShortAttackAbilityConfig _attackAbilityConfig;

        private IClassFactory _classFactory;
        private IEnemyAttackStateAccessor _attackStateAccessor;
        private INetworkBehaviourAccessor _networkBehaviourAccessor;

        [Inject]
        private void Construct(
            IClassFactory classFactory,
            IEnemyAttackStateAccessor attackStateAccessor,
            INetworkBehaviourAccessor networkBehaviourAccessor)
        {
            _classFactory = classFactory ??
                throw new ArgumentNullException(nameof(classFactory));
            _attackStateAccessor = attackStateAccessor ??
                throw new ArgumentNullException(nameof(attackStateAccessor));
            _networkBehaviourAccessor = networkBehaviourAccessor ??
                throw new ArgumentNullException(nameof(networkBehaviourAccessor));
        }

        public void AddEntityStates(
            IDictionary<EnemyEntityState, BaseEntityState<EnemyEntityState, EnemyEntityPayload>>
                entityStates)
        {
            if (entityStates == null)
            {
                throw new ArgumentNullException(nameof(entityStates));
            }

            EnemyAttackState state = _attackState != null
                ? _attackState
                : throw new InvalidOperationException("Enemy short attack ability requires an attack state reference.");
            state.ApplyAttackProfile(RequireConfig().AttackProfile);
            entityStates.Add(EnemyEntityState.Attack, state);
        }

        public void AddTransitionProcessors(
            EnemyEntityState sourceEntityState,
            IList<IStateProcessor<EnemyEntityState, EnemyEntityPayload>> processors)
        {
            if (processors == null)
            {
                throw new ArgumentNullException(nameof(processors));
            }

            if (sourceEntityState != EnemyEntityState.Idle &&
                sourceEntityState != EnemyEntityState.Locomotion)
            {
                return;
            }

            processors.Add(_classFactory.Create<EnemyAttackTransitionProcessor>(
                new object[] { RequireConfig() }));
        }

        public BaseEnemyChaseAbilityProcessor CreateChaseAbilityProcessor()
        {
            return RequireConfig().CreateChaseAbilityProcessor(
                _networkBehaviourAccessor,
                _attackStateAccessor);
        }

        private EnemyShortAttackAbilityConfig RequireConfig()
        {
            return _attackAbilityConfig != null
                ? _attackAbilityConfig
                : throw new InvalidOperationException("Enemy short attack ability requires a config reference.");
        }
    }
}
