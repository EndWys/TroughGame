using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public readonly struct PlayerInputFrameData
    {
        public PlayerInputFrameData(Vector2 direction, bool cycleAttackPressed = false)
        {
            Direction = direction;
            CycleAttackPressed = cycleAttackPressed;
        }

        public Vector2 Direction { get; }

        public bool CycleAttackPressed { get; }
    }
}
