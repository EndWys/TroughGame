using UnityEngine;

namespace ProjectCore.GameCore
{
    [CreateAssetMenu(
        fileName = "Config_GameCore_Combat_Health",
        menuName = "SO/GameCore/Combat/Health")]
    public sealed class CombatHealthConfig : ScriptableObject
    {
        [SerializeField] private CombatTeam _team;
        [SerializeField, Min(1)] private int _maxHealth = 100;
        [SerializeField, Min(0f)] private float _deathSeconds = 1f;

        public CombatTeam Team => _team;
        public int MaxHealth => _maxHealth;
        public float DeathSeconds => _deathSeconds;
    }
}
