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
            PlayerEntityPayload>
    {
        [SerializeField] private PlayerIdleState _idleState;
        [SerializeField] private PlayerLocomotionState _locomotionState;
        [SerializeField] private PlayerDodgeState _dodgeState;

        [SerializeField] private PlayerAttackState _attackState;

        private IPlayerInputAccessor _input;
        private IStateDataMutator<PlayerEntityState> _stateData;

        public ActionPhase CurrentActionPhase => _stateData.CurrentState switch
        {
            PlayerEntityState.Dodge => _dodgeState.Phase,
            PlayerEntityState.Attack => _attackState.Phase,
            _ => ActionPhase.None,
        };

        [Inject]
        private void Construct(IPlayerInputAccessor input, IStateDataMutator<PlayerEntityState> stateData)
        {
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
            };
        }

        protected override bool TryGetPayload(out PlayerEntityPayload payload)
        {
            payload = new PlayerEntityPayload(_input.Input);
            return true;
        }
    }
}
