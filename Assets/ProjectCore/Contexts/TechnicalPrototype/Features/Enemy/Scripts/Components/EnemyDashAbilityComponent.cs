using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using ProjectCore.Template;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyDashAbilityComponent :
        MonoBehaviour,
        IEnemyEntityStateContributor,
        IEnemyChaseAbilityContributor
    {
        [SerializeField] private EnemyDashState _dashState;
        [SerializeField] private EnemyDashAbilityConfig _dashAbilityConfig;

        private IClassFactory _classFactory;
        private IEnemyDashStateAccessor _dashStateAccessor;
        private INetworkBehaviourAccessor _networkBehaviourAccessor;

        [Inject]
        private void Construct(
            IClassFactory classFactory,
            IEnemyDashStateAccessor dashStateAccessor,
            INetworkBehaviourAccessor networkBehaviourAccessor)
        {
            _classFactory = classFactory ??
                throw new ArgumentNullException(nameof(classFactory));
            _dashStateAccessor = dashStateAccessor ??
                throw new ArgumentNullException(nameof(dashStateAccessor));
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

            EnemyDashState dashState = RequireDashState();
            dashState.ApplyAttackProfile(RequireDashAbilityConfig().AttackProfile);
            entityStates.Add(EnemyEntityState.Dash, dashState);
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

            processors.Add(_classFactory.Create<EnemyDashTransitionProcessor>(
                new object[]
                {
                    RequireDashAbilityConfig().DashMovementConfig,
                    RequireDashAbilityConfig().AttackProfile,
                }));
        }

        public BaseEnemyChaseAbilityProcessor CreateChaseAbilityProcessor()
        {
            return RequireDashAbilityConfig().CreateChaseAbilityProcessor(
                _networkBehaviourAccessor,
                _dashStateAccessor);
        }

        private EnemyDashState RequireDashState()
        {
            return _dashState != null
                ? _dashState
                : throw new InvalidOperationException("Enemy dash ability requires a dash state reference.");
        }

        private EnemyDashAbilityConfig RequireDashAbilityConfig()
        {
            return _dashAbilityConfig != null
                ? _dashAbilityConfig
                : throw new InvalidOperationException("Enemy dash ability requires a config reference.");
        }
    }
}
