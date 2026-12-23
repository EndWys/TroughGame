using UnityEngine;

namespace ProjectCore.GameCore
{
    [CreateAssetMenu(
        fileName = "Config_GameCore_Combat_ActionProfile",
        menuName = "SO/GameCore/Combat/ActionProfile")]
    public sealed class CombatActionProfileConfig : ScriptableObject
    {
        [SerializeField] private ushort _actionId;
        [SerializeField, Min(0f)] private float _preparationSeconds = 0.2f;
        [SerializeField, Min(0f)] private float _activeSeconds = 0.1f;
        [SerializeField, Min(0f)] private float _recoverySeconds = 0.3f;
        [SerializeField, Min(0f)] private float _comboWindowStartSeconds = 0.15f;
        [SerializeField, Min(0f)] private float _comboWindowEndSeconds = 0.25f;
        [SerializeField] private CombatShapeSettings _hitbox = new(CombatShapeType.Box, new Vector2(0.65f, 0f), 0f,
            new Vector2(0.8f, 0.8f), 45f);
        [SerializeField, Range(1, byte.MaxValue)] private int _damage = 10;
        [SerializeField, Min(0.01f)] private float _hitstunSeconds = 0.25f;
        [SerializeField, Min(0f)] private float _hitstopSeconds = 0.08f;

        public ushort ActionId => _actionId;
        public float PreparationSeconds => _preparationSeconds;
        public float ActiveSeconds => _activeSeconds;
        public float RecoverySeconds => _recoverySeconds;
        public float ComboWindowStartSeconds => _comboWindowStartSeconds;
        public float ComboWindowEndSeconds => _comboWindowEndSeconds;
        public CombatShapeSettings Hitbox => _hitbox;
        public int Damage => _damage;

        /// <summary>How long a target hit by this attack loses control.</summary>
        public float HitstunSeconds => _hitstunSeconds;

        /// <summary>How long the animations of the attacker and the target freeze after a confirmed hit. 0 = off.</summary>
        public float HitstopSeconds => _hitstopSeconds;
    }
}
