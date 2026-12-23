using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerDeadState : BaseEntityState<PlayerEntityState, PlayerEntityPayload>
    {
        private IMovementBodyVelocityMutator _body;

        [Inject]
        private void Construct(IMovementBodyVelocityMutator body)
        {
            _body = body ?? throw new ArgumentNullException(nameof(body));
        }

        public override void Enter()
        {
            _body.Velocity = Vector2.zero;
        }

        public override PlayerEntityState Tick(PlayerEntityPayload payload)
        {
            _body.Velocity = Vector2.zero;
            return PlayerEntityState.Dead;
        }

        public override void Exit() { }

        protected override IReadOnlyList<IStateProcessor<PlayerEntityState, PlayerEntityPayload>>
            CreateProcessors()
        {
            return Array.Empty<IStateProcessor<PlayerEntityState, PlayerEntityPayload>>();
        }

        protected override PlayerEntityState FallbackState => PlayerEntityState.Dead;
    }
}
