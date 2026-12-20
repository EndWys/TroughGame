using UnityEngine;

namespace ProjectCore.GameCore
{
    /// <summary>Debug-only: reports a recent accepted hit seen by this peer, so a hurtbox can flash.</summary>
    public struct CombatHitFlashDebugData
    {
        private const float FlashSeconds = 0.35f;

        private uint _lastReceivedId;
        private bool _hasBaseline;
        private float _activeUntil;

        public bool IsActive => Time.unscaledTime < _activeUntil;

        public void Update(uint receivedHitId)
        {
            if (CombatHitEventUtility.Consume(receivedHitId, ref _hasBaseline, ref _lastReceivedId))
                _activeUntil = Time.unscaledTime + FlashSeconds;
        }
    }
}
