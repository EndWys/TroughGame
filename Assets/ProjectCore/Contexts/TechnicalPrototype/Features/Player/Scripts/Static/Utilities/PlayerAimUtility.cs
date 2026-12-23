using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public static class PlayerAimUtility
    {
        private const float MinPointDistance = 0.1f;
        private const float MinDirectionLength = 0.001f;

        /// <summary>Unit direction of the aim from the origin; the facing direction if the aim gives none.</summary>
        public static Vector2 ResolveDirection(
            in PlayerAimStateModel aim,
            Vector2 origin,
            PlayerFacingDirection facing)
        {
            (Vector2 offset, float minLength) = aim.Kind switch
            {
                PlayerAimKind.Point => (aim.Value - origin, MinPointDistance),
                PlayerAimKind.Direction => (aim.Value, MinDirectionLength),
                _ => (Vector2.zero, MinDirectionLength),
            };

            float sqrLength = offset.sqrMagnitude;

            // NaN, infinity and overflow also fall back to the facing direction.
            return float.IsFinite(sqrLength) && sqrLength >= minLength * minLength
                ? offset / Mathf.Sqrt(sqrLength)
                : PlayerFacingDirectionUtility.ToVector(facing).normalized;
        }
    }
}
