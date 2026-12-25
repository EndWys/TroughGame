using Fusion;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public struct PlayerInputData : INetworkInput
    {
        public Vector2 MoveDirection { get; set; }
        public NetworkButtons Buttons { get; set; }
        /// <summary>Attack aim, from the device of the last attack press.</summary>
        public PlayerAimStateModel Aim { get; set; }
        /// <summary>Facing aim, from the last active device.</summary>
        public PlayerAimStateModel LookAim { get; set; }
    }
}
