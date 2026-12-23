using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyHitstunState : BaseEntityState<EnemyEntityState, EnemyEntityPayload>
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

        public override EnemyEntityState Tick(EnemyEntityPayload payload)
        {
            _body.Velocity = Vector2.zero;
            return _reaction.IsHitstunActive ? EnemyEntityState.Hitstun : EnemyEntityState.Idle;
        }

        public override void Exit() { }

        protected override IReadOnlyList<IStateProcessor<EnemyEntityState, EnemyEntityPayload>>
            CreateProcessors()
        {
            return Array.Empty<IStateProcessor<EnemyEntityState, EnemyEntityPayload>>();
        }

        protected override EnemyEntityState FallbackState => EnemyEntityState.Idle;
    }
}
