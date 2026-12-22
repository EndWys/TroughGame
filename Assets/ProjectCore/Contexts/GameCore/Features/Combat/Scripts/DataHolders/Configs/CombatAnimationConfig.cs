using System.Collections.Generic;
using UnityEngine;

namespace ProjectCore.GameCore
{
    [CreateAssetMenu(
        fileName = "Config_GameCore_Combat_Animation",
        menuName = "SO/GameCore/Combat/Animation")]
    public sealed class CombatAnimationConfig : ScriptableObject
    {
        [SerializeField] private CombatAnimationClipData[] _actionClips = System.Array.Empty<CombatAnimationClipData>();
        [SerializeField, Min(1)] private int _hitFrames = 2;
        [SerializeField, Min(1)] private int _deathFrames = 5;
        [SerializeField, Range(0.01f, 1f)] private float _deathClipPortion = 0.75f;

        public IReadOnlyList<CombatAnimationClipData> ActionClips => _actionClips;

        public int HitFrames => _hitFrames;

        public int DeathFrames => _deathFrames;

        /// <summary>Share of the death duration over which the death frames are spread; the last frame is then held.</summary>
        public float DeathClipPortion => _deathClipPortion;

        public bool TryGetClip(ushort actionId, out CombatAnimationClipData clip)
        {
            if (_actionClips != null)
            {
                for (int index = 0; index < _actionClips.Length; index++)
                {
                    if (actionId != 0 && _actionClips[index].ActionId == actionId)
                    {
                        clip = _actionClips[index];
                        return true;
                    }
                }
            }

            clip = default;
            return false;
        }
    }
}
