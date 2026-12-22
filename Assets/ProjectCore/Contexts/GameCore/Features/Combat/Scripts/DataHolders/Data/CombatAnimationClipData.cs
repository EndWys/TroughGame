using System;
using UnityEngine;

namespace ProjectCore.GameCore
{
    /// <summary>Frame counts of an action clip per phase; the phase bounds come from the action timing.</summary>
    [Serializable]
    public struct CombatAnimationClipData
    {
        [SerializeField] private ushort _actionId;
        [SerializeField] private int _animatorClipIndex;
        [SerializeField] private int _preparationFrames;
        [SerializeField] private int _activeFrames;
        [SerializeField] private int _recoveryFrames;

        public CombatAnimationClipData(
            ushort actionId, int animatorClipIndex, int preparationFrames, int activeFrames, int recoveryFrames)
        {
            _actionId = actionId;
            _animatorClipIndex = animatorClipIndex;
            _preparationFrames = preparationFrames;
            _activeFrames = activeFrames;
            _recoveryFrames = recoveryFrames;
        }

        public ushort ActionId => _actionId;

        /// <summary>Value of the animator parameter that selects the clip of this action.</summary>
        public int AnimatorClipIndex => _animatorClipIndex;

        public int PreparationFrames => _preparationFrames;

        public int ActiveFrames => _activeFrames;

        public int RecoveryFrames => _recoveryFrames;

        public int TotalFrames => _preparationFrames + _activeFrames + _recoveryFrames;
    }
}
