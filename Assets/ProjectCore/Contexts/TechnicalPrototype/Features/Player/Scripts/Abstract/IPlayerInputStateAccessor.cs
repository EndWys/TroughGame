using Fusion;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerInputStateAccessor
    {
        NetworkButtons PreviousButtons { get; }

        Vector2 LatestInputDirection { get; }
    }
}
