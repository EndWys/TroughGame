using UnityEngine;

namespace ProjectCore.GameCore
{
    public static class CombatHealthBarUtility
    {
        /// <summary>Filled share of the bar: health / maxHealth clamped to 0..1; 0 when the maximum is not positive.</summary>
        public static float Fraction(int health, int maxHealth)
        {
            if (maxHealth <= 0) return 0f;
            return Mathf.Clamp01((float)health / maxHealth);
        }

        /// <summary>Shortens the full fill to the fraction keeping its left edge in place.</summary>
        public static void LayoutFill(
            float fraction,
            Vector3 fullScale,
            Vector3 fullPosition,
            out Vector3 scale,
            out Vector3 position)
        {
            fraction = Mathf.Clamp01(fraction);
            scale = fullScale;
            scale.x = fullScale.x * fraction;
            position = fullPosition;
            position.x = fullPosition.x - fullScale.x * (1f - fraction) / 2f;
        }
    }
}
