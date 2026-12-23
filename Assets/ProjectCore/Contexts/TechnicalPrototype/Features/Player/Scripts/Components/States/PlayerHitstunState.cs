using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerHitstunState : BaseEntityState<PlayerEntityState, PlayerEntityPayload>
    {
        private IMovementBodyVelocityMutator _body;
        private ICombatHitReactionAccessor _reaction;

        [Inject]
        private void Construct(IMovementBodyVelocityMutator body, ICombatHitReactionAccessor reaction)
        {
            _body = body ?? throw new ArgumentNullException(nameof(body));
            _reaction = reaction ?? throw new ArgumentNullException(nameof(reaction));
        }

        public override void Enter()
        {
            _body.Velocity = Vector2.zero;
        }

        public override PlayerEntityState Tick(PlayerEntityPayload payload)
        {
            _body.Velocity = Vector2.zero;
            return _reaction.IsHitstunActive ? PlayerEntityState.Hitstun : PlayerEntityState.Idle;
        }

        public override void Exit() { }

        protected override IReadOnlyList<IStateProcessor<PlayerEntityState, PlayerEntityPayload>>
            CreateProcessors()
        {
            return Array.Empty<IStateProcessor<PlayerEntityState, PlayerEntityPayload>>();
        }

        protected override PlayerEntityState FallbackState => PlayerEntityState.Idle;
    }
}
