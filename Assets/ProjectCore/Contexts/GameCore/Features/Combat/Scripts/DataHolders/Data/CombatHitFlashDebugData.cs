using UnityEngine;

namespace ProjectCore.GameCore
{
    /// <summary>Debug-only: reports a recent health loss seen by this peer, so a hurtbox can flash.</summary>
    public struct CombatHitFlashDebugData
    {
        private const float FlashSeconds = 0.35f;

        private int _lastHealth;
        private bool _hasLastHealth;
        private float _activeUntil;

        public bool IsActive => Time.unscaledTime < _activeUntil;

        public void Update(int health)
        {
            if (_hasLastHealth && health < _lastHealth)
                _activeUntil = Time.unscaledTime + FlashSeconds;

            _lastHealth = health;
            _hasLastHealth = true;
        }
    }
}
