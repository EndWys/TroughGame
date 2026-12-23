using System;
using UnityEngine;

namespace ProjectCore.GameCore
{
    public static class CombatHitFeedbackUtility
    {
        /// <summary>White flash strength: 1 at the start, linearly down to 0 at the end of the window.</summary>
        public static float FlashAmount(float elapsed, float duration)
        {
            if (duration <= 0f || elapsed >= duration) return 0f;
            return Mathf.Clamp01(1f - Mathf.Max(0f, elapsed) / duration);
        }

        /// <summary>Deterministic decaying shake; exactly zero outside the window.</summary>
        public static Vector2 ShakeOffset(float elapsed, float duration, float amplitude, float frequencyHz)
        {
            if (duration <= 0f || amplitude <= 0f || frequencyHz <= 0f || elapsed < 0f || elapsed >= duration)
                return Vector2.zero;

            float decay = 1f - elapsed / duration;
            float phase = elapsed * frequencyHz * 2f * (float)Math.PI;
            var offset = new Vector2(Mathf.Sin(phase), 0.5f * Mathf.Cos(phase * 0.7f)) * (amplitude * decay);
            return Vector2.ClampMagnitude(offset, amplitude * decay);
        }
    }
}
