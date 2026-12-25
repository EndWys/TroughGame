using System;
using UnityEngine;

namespace ProjectCore.GameCore
{
    /// <summary>Moves the body in the Active phase along the direction source, which must give a unit vector.</summary>
    public sealed class DodgeProcessor<TStateType, TStatePayload> :
        IMovementStateProcessor<TStateType, TStatePayload>
        where TStateType : struct, Enum
        where TStatePayload : struct
    {
        private readonly IMovementBodyVelocityMutator _movementBodyVelocityMutator;
        private readonly Func<ActionPhaseSnapshotData> _phaseSource;
        private readonly Func<Vector2> _directionSource;
        private readonly DodgeMovementConfig _dodgeMovementConfig;
        private readonly TStateType _locomotionMovementState;

        public DodgeProcessor(
            IMovementBodyVelocityMutator movementBodyVelocityMutator,
            Func<ActionPhaseSnapshotData> phaseSource,
            Func<Vector2> directionSource,
            DodgeMovementConfig dodgeMovementConfig,
            TStateType locomotionMovementState)
        {
            _movementBodyVelocityMutator = movementBodyVelocityMutator ??
                throw new ArgumentNullException(nameof(movementBodyVelocityMutator));
            _phaseSource = phaseSource ??
                throw new ArgumentNullException(nameof(phaseSource));
            _directionSource = directionSource ??
                throw new ArgumentNullException(nameof(directionSource));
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
                ? _directionSource() * _dodgeMovementConfig.Speed
                : Vector2.zero;
            resultState = default;
            return false;
        }
    }
}
