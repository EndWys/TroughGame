using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public static class EnemyFacingUtility
    {
        /// <summary>
        /// Snaps a direction to one of the four diagonals (+-1, +-1) normalized. An axis whose magnitude does not
        /// exceed the threshold keeps the sign of the fallback.
        /// </summary>
        public static Vector2 ToDiagonal(Vector2 direction, Vector2 fallback, float axisThreshold)
        {
            float x = Mathf.Abs(direction.x) > axisThreshold ? Mathf.Sign(direction.x) : (fallback.x >= 0f ? 1f : -1f);
            float y = Mathf.Abs(direction.y) > axisThreshold ? Mathf.Sign(direction.y) : (fallback.y >= 0f ? 1f : -1f);
            return new Vector2(x, y).normalized;
        }
    }
}
