using Fusion;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerInputStateMutator : IPlayerInputStateAccessor
    {
        void SetPreviousButtons(NetworkButtons buttons);

        void SetLatestInputDirection(Vector2 direction);
    }
}
