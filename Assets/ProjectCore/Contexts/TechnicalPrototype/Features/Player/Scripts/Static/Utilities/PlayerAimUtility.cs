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

        /// <summary>Unit direction of a deflected stick; the last direction while the stick is released.</summary>
        public static Vector2 GetStickDirection(Vector2 stick, Vector2 lastDirection)
        {
            return stick.sqrMagnitude >= MinDirectionLength * MinDirectionLength
                ? stick.normalized
                : lastDirection;
        }

        /// <summary>Unit direction for a fraction of the full turn, 0..1, counted from the right.</summary>
        public static Vector2 GetTurnDirection(float turn)
        {
            float angle = turn * 2f * Mathf.PI;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
    }
}
