using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerDodgeDirectionMutator : IPlayerDodgeDirectionAccessor
    {
        void SetDodgeDirection(Vector2 direction);
    }
}
