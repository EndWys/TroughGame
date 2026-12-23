using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;

namespace ProjectCore.TechnicalPrototype
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, sourceNamespace: "ProjectCore.TechnicalPrototype", sourceAssembly: "ProjectCore.Runtime", sourceClassName: "IdleState")]
    public sealed class PlayerIdleState : BaseEntityState<PlayerEntityState, PlayerEntityPayload>
    {
        public override void Enter() { }

        public override void Exit() { }

        protected override IReadOnlyList<IStateProcessor<PlayerEntityState, PlayerEntityPayload>>
            CreateProcessors()
        {
            return new IStateProcessor<PlayerEntityState, PlayerEntityPayload>[]
            {
                CreateProcessor<PlayerFourDirectionalFacingProcessor<PlayerEntityState, PlayerEntityPayload>>(),
                CreateProcessor<BufferedCommandTransitionProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    InputCommandConstants.DodgeCommandId,
                    PlayerEntityState.Dodge),
                CreateProcessor<BufferedCommandTransitionProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    InputCommandConstants.AttackCommandId,
                    PlayerEntityState.Attack),
                CreateProcessor<DirectionalLocomotionTransitionProcessor<PlayerEntityState, PlayerEntityPayload>>(
                    PlayerEntityState.Locomotion),
            };
        }

        protected override PlayerEntityState FallbackState => PlayerEntityState.Idle;
    }
}
