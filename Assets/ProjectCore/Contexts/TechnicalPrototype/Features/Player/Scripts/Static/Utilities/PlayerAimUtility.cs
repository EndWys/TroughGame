using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public static class PlayerAimUtility
    {
        private const float MinPointDistance = 0.1f;
        private const float MinDirectionLength = 0.001f;
        // Wide enough to absorb the camera lag of the mouse aim and the hand noise of the stick.
        private const float FacingAxisThreshold = 0.05f;

        /// <summary>Unit direction of the aim from the origin; the facing direction if the aim gives none.</summary>
        public static Vector2 ResolveDirection(
            in PlayerAimStateModel aim,
            Vector2 origin,
            PlayerFacingDirection facing)
        {
            return TryGetOffset(aim, origin, out Vector2 offset)
                ? offset / Mathf.Sqrt(offset.sqrMagnitude)
                : PlayerFacingDirectionUtility.ToVector(facing).normalized;
        }

        /// <summary>Nearest facing of the aim; each axis keeps its half until the aim passes it by the threshold.</summary>
        public static PlayerFacingDirection ResolveFacing(
            in PlayerAimStateModel aim,
            Vector2 origin,
            PlayerFacingDirection facing)
        {
            return TryGetOffset(aim, origin, out Vector2 offset)
                ? PlayerFacingDirectionUtility.FromVector(offset, facing, FacingAxisThreshold)
                : facing;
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

        // World offset of a point aim, unit vector of a direction aim; false if the aim gives no direction.
        private static bool TryGetOffset(in PlayerAimStateModel aim, Vector2 origin, out Vector2 offset)
        {
            (Vector2 value, float minLength) = aim.Kind switch
            {
                PlayerAimKind.Point => (aim.Value - origin, MinPointDistance),
                PlayerAimKind.Direction => (aim.Value, MinDirectionLength),
                _ => (Vector2.zero, MinDirectionLength),
            };

            float sqrLength = value.sqrMagnitude;

            // NaN, infinity and overflow give no direction either.
            if (!float.IsFinite(sqrLength) || sqrLength < minLength * minLength)
            {
                offset = default;
                return false;
            }

            offset = aim.Kind == PlayerAimKind.Direction ? value / Mathf.Sqrt(sqrLength) : value;
            return true;
        }
    }
}
