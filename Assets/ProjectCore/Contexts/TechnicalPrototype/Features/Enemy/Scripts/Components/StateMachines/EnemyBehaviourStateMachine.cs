using System.Collections.Generic;
using ProjectCore.GameCore;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyBehaviourStateMachine : BaseNetworkEntityStateMachine<
        EnemyBehaviourStateType,
        BaseEnemyBehaviourState,
        EnemyBehaviourPayload>
    {
        [SerializeField] private EnemyBehaviourDisabledState _disabledState;
        [SerializeField] private EnemyBehaviourTargetSelectionState _targetSelectionState;
        [SerializeField] private EnemyBehaviourWaitingState _waitingState;
        [SerializeField] private EnemyBehaviourChasingState _chasingState;

        private ICombatHealthAccessor _health;
        private IEnemyBehaviourStateAccessor _stateAccessor;

        [Inject]
        private void Construct(ICombatHealthAccessor health, IEnemyBehaviourStateAccessor stateAccessor)
        {
            _health = health;
            _stateAccessor = stateAccessor;
        }

        protected override void OnInitialize()
        {
            InitializeStateMachine();

            foreach (BaseEnemyBehaviourState state in States.Values)
            {
                state.Init();
            }

            if (ParentNetworkBehaviour.HasStateAuthority)
            {
                ChangeState(EnemyBehaviourStateType.TargetSelection);
            }
        }

        public override Dictionary<EnemyBehaviourStateType, BaseEnemyBehaviourState>
            CreateStatesDictionary()
        {
            return new Dictionary<EnemyBehaviourStateType, BaseEnemyBehaviourState>
            {
                { EnemyBehaviourStateType.Disabled, _disabledState },
                { EnemyBehaviourStateType.TargetSelection, _targetSelectionState },
                { EnemyBehaviourStateType.Waiting, _waitingState },
                { EnemyBehaviourStateType.Chasing, _chasingState },
            };
        }

        protected override void OnNetworkTick()
        {
            if (!ParentNetworkBehaviour.HasStateAuthority)
            {
                return;
            }

            if (_health.IsDead && _stateAccessor.CurrentBehaviourState != EnemyBehaviourStateType.Disabled)
            {
                ChangeState(EnemyBehaviourStateType.Disabled);
            }

            UpdateStates(default);
        }
    }
}
