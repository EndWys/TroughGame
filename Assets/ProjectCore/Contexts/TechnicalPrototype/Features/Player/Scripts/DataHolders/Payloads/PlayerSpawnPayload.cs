using ProjectCore.GameCore;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public readonly struct PlayerSpawnPayload : INetworkEntitySpawnPayload
    {
        public PlayerSpawnPayload(Vector3 position, Quaternion rotation, int selectedAttackIndex = 0)
        {
            Position = position;
            Rotation = rotation;
            SelectedAttackIndex = selectedAttackIndex;
        }

        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
        public int SelectedAttackIndex { get; }
    }
}
