using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public readonly struct EnemyInputFrameData
    {
        public EnemyInputFrameData(
            Vector2 direction,
            bool isDashRequested,
            Vector2 dashTargetPosition,
            bool isAttackRequested = false)
        {
            Direction = direction;
            IsDashRequested = isDashRequested;
            DashTargetPosition = dashTargetPosition;
            IsAttackRequested = isAttackRequested;
        }

        public Vector2 Direction { get; }
        public bool IsDashRequested { get; }
        public Vector2 DashTargetPosition { get; }
        public bool IsAttackRequested { get; }
    }
}
