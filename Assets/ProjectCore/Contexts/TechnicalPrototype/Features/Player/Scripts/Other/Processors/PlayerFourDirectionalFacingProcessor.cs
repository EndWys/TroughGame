using System;
using Shared;
using ProjectCore.GameCore;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>Turns the character to its facing aim; the movement direction plays no part.</summary>
    public sealed class PlayerFourDirectionalFacingProcessor<TStateType, TStatePayload> :
        IMovementStateProcessor<TStateType, TStatePayload>
        where TStateType : struct, Enum
        where TStatePayload : struct
    {
        private readonly IPlayerFacingDirectionMutator _facingDirectionMutator;
        private readonly IPlayerInputStateAccessor _inputState;
        private readonly INetworkBehaviourAccessor _networkBehaviourAccessor;

        public PlayerFourDirectionalFacingProcessor(
            IPlayerFacingDirectionMutator facingDirectionMutator,
            IPlayerInputStateAccessor inputState,
            INetworkBehaviourAccessor networkBehaviourAccessor)
        {
            _facingDirectionMutator = facingDirectionMutator ??
                throw new ArgumentNullException(nameof(facingDirectionMutator));
            _inputState = inputState ?? throw new ArgumentNullException(nameof(inputState));
            _networkBehaviourAccessor = networkBehaviourAccessor ??
                throw new ArgumentNullException(nameof(networkBehaviourAccessor));
        }

        public bool Execute(TStatePayload payload, out TStateType resultState)
        {
            Vector2 origin = _networkBehaviourAccessor.ParentNetworkBehaviour.transform.position;
            _facingDirectionMutator.SetFacingDirection(PlayerAimUtility.ResolveFacing(
                _inputState.LatestLookAim, origin, _facingDirectionMutator.FacingDirection));

            resultState = default;
            return false;
        }
    }
}
