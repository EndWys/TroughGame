using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, sourceNamespace: "ProjectCore.TechnicalPrototype", sourceAssembly: "ProjectCore.Runtime", sourceClassName: "LocomotionState")]
    public sealed class PlayerLocomotionState : BaseEntityState<PlayerEntityState, PlayerEntityPayload>
    {
        [SerializeField] private LocomotionMovementConfig _locomotionMovementConfig;

        public override void Enter() { }

        public override void Exit() { }

        protected override IReadOnlyList<IStateProcessor<PlayerEntityState, PlayerEntityPayload>>
            CreateProcessors()
        {
            if (_locomotionMovementConfig == null)
            {
                throw new InvalidOperationException(
                    "Locomotion state requires a locomotion movement config reference.");
            }

            return new IStateProcessor<PlayerEntityState, PlayerEntityPayload>[]
            {
                CreateProcessor<PlayerFourDirectionalFacingProcessor<PlayerEntityState, PlayerEntityPayload>>(),
                CreateProcessor<BufferedCommandTransitionProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    InputCommandConstants.DodgeCommandId,
                    PlayerEntityState.Dodge),
                CreateProcessor<BufferedCommandTransitionProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    InputCommandConstants.AttackCommandId,
                    PlayerEntityState.Attack),
                CreateProcessor<LocomotionProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    _locomotionMovementConfig),
                CreateProcessor<NoDirectionTransitionProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    PlayerEntityState.Idle),
            };
        }

        protected override PlayerEntityState FallbackState => PlayerEntityState.Locomotion;
    }
}
