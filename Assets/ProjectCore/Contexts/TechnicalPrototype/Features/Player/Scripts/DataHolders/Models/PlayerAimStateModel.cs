using Fusion;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>Aim of the owner: a world point or a direction, as told by the kind.</summary>
    public struct PlayerAimStateModel : INetworkStruct
    {
        public PlayerAimKind Kind;
        public Vector2 Value;
    }
}
