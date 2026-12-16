using UnityEngine;

namespace ProjectCore.GameCore
{
    public interface ICombatActionMutator : ICombatActionAccessor
    {
        void BeginCombatAction(ushort actionId, Vector2 direction);

        void EndCombatAction();
    }
}
