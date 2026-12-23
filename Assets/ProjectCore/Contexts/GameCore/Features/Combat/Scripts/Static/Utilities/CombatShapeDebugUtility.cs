using ProjectCore.Template;
using UnityEngine;

namespace ProjectCore.GameCore
{
    public static class CombatShapeDebugUtility
    {
        public const string HurtboxChannel = "Combat/Hurtbox";
        public const string HurtboxHitChannel = "Combat/Hurtbox/Hit";
        public const string HitboxChannel = "Combat/Hitbox";

        public static void Draw(
            DebugVisualizationContextAdapter context,
            in CombatShapeData shape,
            float z,
            string channel)
        {
            var center = new Vector3(shape.Center.x, shape.Center.y, z);
            if (shape.ShapeType == CombatShapeType.Circle)
            {
                context.Radius2D(center, shape.Radius, channel);
                return;
            }

            float angle = shape.RotationDegrees * Mathf.Deg2Rad;
            var forward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * shape.HalfExtents.x;
            var left = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle)) * shape.HalfExtents.y;
            Vector3 a = center + (Vector3)(forward + left);
            Vector3 b = center + (Vector3)(forward - left);
            Vector3 c = center + (Vector3)(-forward - left);
            Vector3 d = center + (Vector3)(-forward + left);
            context.Line(a, b, channel);
            context.Line(b, c, channel);
            context.Line(c, d, channel);
            context.Line(d, a, channel);
        }
    }
}
