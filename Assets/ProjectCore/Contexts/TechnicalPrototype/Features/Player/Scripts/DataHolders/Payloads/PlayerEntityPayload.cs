using ProjectCore.GameCore;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public readonly struct PlayerEntityPayload : ILocomotionPayload
    {
        public PlayerEntityPayload(PlayerInputFrameData input)
        {
            Input = input;
        }

        public PlayerInputFrameData Input { get; }

        Vector2 ILocomotionPayload.Direction => Input.Direction;
    }
}
