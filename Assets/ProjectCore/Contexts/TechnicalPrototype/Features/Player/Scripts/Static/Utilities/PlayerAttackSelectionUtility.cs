using System;

namespace ProjectCore.TechnicalPrototype
{
    public static class PlayerAttackSelectionUtility
    {
        public static bool CanChange(PlayerEntityState state)
        {
            return state != PlayerEntityState.Attack && state != PlayerEntityState.Dead;
        }

        public static int Next(int current, int count)
        {
            if (count <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            return (current + 1) % count;
        }
    }
}
