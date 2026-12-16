using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyDeadState : BaseEntityState<EnemyEntityState, EnemyEntityPayload>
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

        public override EnemyEntityState Tick(EnemyEntityPayload payload)
        {
            _body.Velocity = Vector2.zero;
            return EnemyEntityState.Dead;
        }

        public override void Exit() { }

        protected override IReadOnlyList<IStateProcessor<EnemyEntityState, EnemyEntityPayload>>
            CreateProcessors()
        {
            return Array.Empty<IStateProcessor<EnemyEntityState, EnemyEntityPayload>>();
        }

        protected override EnemyEntityState FallbackState => EnemyEntityState.Dead;
    }
}
