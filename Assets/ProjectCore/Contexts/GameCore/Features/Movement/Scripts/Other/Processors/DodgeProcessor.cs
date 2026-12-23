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
        private readonly Func<ActionPhaseSnapshotData> _phaseSource;
        private readonly DodgeMovementConfig _dodgeMovementConfig;
        private readonly TStateType _locomotionMovementState;

        public DodgeProcessor(
            IMovementBodyVelocityMutator movementBodyVelocityMutator,
            Func<ActionPhaseSnapshotData> phaseSource,
            DodgeMovementConfig dodgeMovementConfig,
            TStateType locomotionMovementState)
        {
            _movementBodyVelocityMutator = movementBodyVelocityMutator ??
                throw new ArgumentNullException(nameof(movementBodyVelocityMutator));
            _phaseSource = phaseSource ??
                throw new ArgumentNullException(nameof(phaseSource));
            _dodgeMovementConfig = dodgeMovementConfig ??
                throw new ArgumentNullException(nameof(dodgeMovementConfig));
            _locomotionMovementState = locomotionMovementState;
        }

        public bool Execute(
            TStatePayload payload,
            out TStateType resultState)
        {
            ActionPhaseSnapshotData snapshot = _phaseSource();

            if (snapshot.IsComplete)
            {
                _movementBodyVelocityMutator.Velocity = Vector2.zero;
                resultState = _locomotionMovementState;
                return true;
            }

            _movementBodyVelocityMutator.Velocity = snapshot.Phase == ActionPhase.Active
                ? Vector2.ClampMagnitude(payload.Direction, 1f) * _dodgeMovementConfig.Speed
                : Vector2.zero;
            resultState = default;
            return false;
        }
    }
}
