using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(
        true,
        sourceNamespace: "ProjectCore.TechnicalPrototype",
        sourceAssembly: "ProjectCore.Runtime",
        sourceClassName: "PlayerMovementStateMachine")]
    public sealed class PlayerEntityStateMachine : BaseEntityStateMachine<
            PlayerEntityState,
            BaseEntityState<PlayerEntityState, PlayerEntityPayload>,
            PlayerEntityPayload>,
        ICombatActiveAttackAccessor
    {
        [SerializeField] private PlayerIdleState _idleState;
        [SerializeField] private PlayerLocomotionState _locomotionState;
        [SerializeField] private PlayerDodgeState _dodgeState;

        [SerializeField] private PlayerAttackState _attackState;

        [SerializeField] private PlayerDeadState _deadState;

        private IPlayerInputAccessor _input;
        private ICombatHealthAccessor _health;
        private IStateDataMutator<PlayerEntityState> _stateData;

        public ActionPhase CurrentActionPhase => _stateData.CurrentState switch
        {
            PlayerEntityState.Dodge => _dodgeState.Phase,
            PlayerEntityState.Attack => _attackState.Phase,
            _ => ActionPhase.None,
        };

        public bool TryGetActiveAttack(out CombatActionProfileConfig profile)
        {
            bool isActive = _stateData.CurrentState == PlayerEntityState.Attack &&
                _attackState.Phase == ActionPhase.Active;
            profile = isActive ? _attackState.ActionProfile : null;
            return isActive;
        }

        [Inject]
        private void Construct(
            IPlayerInputAccessor input,
            IStateDataMutator<PlayerEntityState> stateData,
            ICombatHealthAccessor health)
        {
            _health = health ?? throw new ArgumentNullException(nameof(health));
            _stateData = stateData ?? throw new ArgumentNullException(nameof(stateData));
            _input = input ?? throw new ArgumentNullException(nameof(input));
        }

        protected override PlayerEntityState InitialState => PlayerEntityState.Idle;

        public override Dictionary<
            PlayerEntityState,
            BaseEntityState<PlayerEntityState, PlayerEntityPayload>>
            CreateStatesDictionary()
        {
            return new Dictionary<
                PlayerEntityState,
                BaseEntityState<PlayerEntityState, PlayerEntityPayload>>
            {
                { PlayerEntityState.Idle, _idleState },
                { PlayerEntityState.Locomotion, _locomotionState },
                { PlayerEntityState.Dodge, _dodgeState },
                { PlayerEntityState.Attack, _attackState },
                { PlayerEntityState.Dead, _deadState },
            };
        }

        protected override void BeforeStateUpdate(PlayerEntityPayload payload)
        {
            if (_health.IsDead && _stateData.CurrentState != PlayerEntityState.Dead)
            {
                ChangeState(PlayerEntityState.Dead);
            }
        }

        protected override bool TryGetPayload(out PlayerEntityPayload payload)
        {
            payload = new PlayerEntityPayload(_input.Input);
            return true;
        }
    }
}
