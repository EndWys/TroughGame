using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public static class LocalCameraLookUtility
    {
        /// <summary>
        /// Camera shift towards a cursor. The cursor is measured from the character with the camera not shifted;
        /// the dead zone and the full distance are the distances the player sees, shift included.
        /// </summary>
        public static Vector2 GetPointShift(Vector2 cursor, float deadZone, float fullDistance, float maxShift)
        {
            float distance = cursor.magnitude;

            if (distance <= deadZone)
            {
                return Vector2.zero;
            }

            // The shift itself moves the cursor point away by maxShift, so the full shift is due that much earlier.
            float fullBase = Mathf.Max(deadZone, fullDistance - maxShift);
            float amount = distance >= fullBase ? 1f : (distance - deadZone) / (fullBase - deadZone);
            return cursor * (amount * maxShift / distance);
        }
    }
}
