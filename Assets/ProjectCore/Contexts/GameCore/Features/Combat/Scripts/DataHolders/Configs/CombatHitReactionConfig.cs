using UnityEngine;

namespace ProjectCore.GameCore
{
    [CreateAssetMenu(
        fileName = "Config_GameCore_Combat_HitReaction",
        menuName = "SO/GameCore/Combat/HitReaction")]
    public sealed class CombatHitReactionConfig : ScriptableObject
    {
        [SerializeField, Min(0.01f)] private float _hitstunSeconds = 0.25f;
        [SerializeField, Min(0f)] private float _hitstunProtectionSeconds = 1f;

        /// <summary>Hitstun of damage that does not come from an attack; attacks bring their own duration.</summary>
        public float HitstunSeconds => _hitstunSeconds;

        /// <summary>Interval from the start of an applied hitstun during which no new hitstun is applied. 0 = none.</summary>
        public float HitstunProtectionSeconds => _hitstunProtectionSeconds;
    }
}
