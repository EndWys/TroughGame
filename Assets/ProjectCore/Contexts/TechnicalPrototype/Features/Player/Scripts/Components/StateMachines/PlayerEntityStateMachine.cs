using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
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

        private IPlayerInputAccessor _input;

        [Inject]
        private void Construct(IPlayerInputAccessor input)
        {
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
            };
        }

        protected override bool TryGetPayload(out PlayerEntityPayload payload)
        {
            payload = new PlayerEntityPayload(_input.Input);
            return true;
        }
    }
}
