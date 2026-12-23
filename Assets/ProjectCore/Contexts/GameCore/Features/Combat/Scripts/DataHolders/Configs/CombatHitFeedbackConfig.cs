using UnityEngine;

namespace ProjectCore.GameCore
{
    [CreateAssetMenu(
        fileName = "Config_GameCore_Combat_HitFeedback",
        menuName = "SO/GameCore/Combat/HitFeedback")]
    public sealed class CombatHitFeedbackConfig : ScriptableObject
    {
        [SerializeField, Min(0f)] private float _flashSeconds = 0.12f;
        [SerializeField, Min(0f)] private float _shakeSeconds = 0.15f;
        [SerializeField, Min(0f)] private float _shakeAmplitude = 0.04f;
        [SerializeField, Min(0f)] private float _shakeFrequencyHz = 40f;

        public float FlashSeconds => _flashSeconds;
        public float ShakeSeconds => _shakeSeconds;
        public float ShakeAmplitude => _shakeAmplitude;
        public float ShakeFrequencyHz => _shakeFrequencyHz;
    }
}
