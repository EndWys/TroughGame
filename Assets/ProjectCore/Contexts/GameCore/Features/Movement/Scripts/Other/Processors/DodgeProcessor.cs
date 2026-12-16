using System;
using UnityEngine;

namespace ProjectCore.GameCore
{
    public sealed class DodgeProcessor<TStateType, TStatePayload> :
        IMovementStateProcessor<TStateType, TStatePayload>
        where TStateType : struct, Enum
        where TStatePayload : struct, ILocomotionPayload
    {
        private readonly IMovementBodyVelocityMutator _movementBodyVelocityMutator;
        private readonly IEntityStateTimerAccessor _entityStateTimerAccessor;
        private readonly DodgeMovementConfig _dodgeMovementConfig;
        private readonly TStateType _locomotionMovementState;

        public DodgeProcessor(
            IMovementBodyVelocityMutator movementBodyVelocityMutator,
            IEntityStateTimerAccessor entityStateTimerAccessor,
            DodgeMovementConfig dodgeMovementConfig,
            TStateType locomotionMovementState)
        {
            _movementBodyVelocityMutator = movementBodyVelocityMutator ??
                throw new ArgumentNullException(nameof(movementBodyVelocityMutator));
            _entityStateTimerAccessor = entityStateTimerAccessor ??
                throw new ArgumentNullException(nameof(entityStateTimerAccessor));
            _dodgeMovementConfig = dodgeMovementConfig ??
                throw new ArgumentNullException(nameof(dodgeMovementConfig));
            _locomotionMovementState = locomotionMovementState;
        }

        public bool Execute(
            TStatePayload payload,
            out TStateType resultState)
        {
            if (_entityStateTimerAccessor.IsStateTimerFinished)
            {
                _movementBodyVelocityMutator.Velocity = Vector2.zero;
                resultState = _locomotionMovementState;
                return true;
            }

            _movementBodyVelocityMutator.Velocity =
                Vector2.ClampMagnitude(payload.Direction, 1f) *
                _dodgeMovementConfig.Speed;
            resultState = default;
            return false;
        }
    }
}
