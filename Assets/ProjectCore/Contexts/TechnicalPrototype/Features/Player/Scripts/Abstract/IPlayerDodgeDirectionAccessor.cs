using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerDodgeDirectionAccessor
    {
        /// <summary>Unit direction of the running Dodge; zero outside one.</summary>
        Vector2 DodgeDirection { get; }
    }
}
