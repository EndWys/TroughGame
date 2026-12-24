using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerAimUtilityTests
    {
        private static readonly Vector2 Origin = new Vector2(2f, -1f);

        [Test]
        public void PointGivesTheExactUnitDirectionFromTheOrigin()
        {
            AssertDirection(Resolve(PlayerAimKind.Point, Origin + new Vector2(3f, 4f)), new Vector2(0.6f, 0.8f));
        }

        [Test]
        public void PointCloserThanTheThresholdFallsBackToTheFacing()
        {
            AssertFacing(Resolve(PlayerAimKind.Point, Origin + new Vector2(0.09f, 0f)));
            AssertDirection(Resolve(PlayerAimKind.Point, Origin + new Vector2(0.11f, 0f)), Vector2.right);
        }

        [Test]
        public void DirectionIsNormalizedAndAZeroOneFallsBackToTheFacing()
        {
            AssertDirection(Resolve(PlayerAimKind.Direction, new Vector2(0f, 7f)), Vector2.up);
            AssertDirection(Resolve(PlayerAimKind.Direction, new Vector2(0.03f, -0.04f)), new Vector2(0.6f, -0.8f));
            AssertFacing(Resolve(PlayerAimKind.Direction, Vector2.zero));
        }

        [Test]
        public void MissingAndInvalidAimFallsBackToTheFacing()
        {
            AssertFacing(Resolve(PlayerAimKind.None, Origin + Vector2.right));
            AssertFacing(Resolve((PlayerAimKind)99, Origin + Vector2.right));

            foreach (PlayerAimKind kind in new[] { PlayerAimKind.Point, PlayerAimKind.Direction })
            {
                AssertFacing(Resolve(kind, new Vector2(float.NaN, 0f)));
                AssertFacing(Resolve(kind, new Vector2(0f, float.PositiveInfinity)));
                // The squared length overflows.
                AssertFacing(Resolve(kind, new Vector2(float.MaxValue, float.MaxValue)));
            }
        }

        [TestCase(0.3f)]
        [TestCase(1f)]
        public void DeflectedStickGivesItsUnitDirection(float length)
        {
            Vector2 expected = new Vector2(-3f, 1f).normalized;

            AssertDirection(PlayerAimUtility.GetStickDirection(expected * length, Vector2.right), expected);
        }

        [Test]
        public void ReleasedStickKeepsTheLastDirection()
        {
            Vector2 start = PlayerAimUtility.GetTurnDirection(0.37f);
            Vector2 direction = start;

            for (int poll = 0; poll < 100; poll++)
            {
                direction = PlayerAimUtility.GetStickDirection(Vector2.zero, direction);
            }

            Assert.That(direction, Is.EqualTo(start), "never deflected");

            direction = PlayerAimUtility.GetStickDirection(Vector2.up, direction);
            direction = PlayerAimUtility.GetStickDirection(Vector2.zero, direction);

            AssertDirection(direction, Vector2.up);
        }

        [TestCase(0f, 0f)]
        [TestCase(0.25f, 90f)]
        [TestCase(0.6f, 216f)]
        [TestCase(1f, 360f)]
        public void TurnFractionGivesAUnitDirection(float turn, float degrees)
        {
            Vector2 expected = Quaternion.Euler(0f, 0f, degrees) * Vector2.right;

            AssertDirection(PlayerAimUtility.GetTurnDirection(turn), expected);
        }

        private static Vector2 Resolve(PlayerAimKind kind, Vector2 value) => PlayerAimUtility.ResolveDirection(
            new PlayerAimStateModel { Kind = kind, Value = value }, Origin, PlayerFacingDirection.NorthWest);

        private static void AssertFacing(Vector2 direction) =>
            AssertDirection(direction, new Vector2(-1f, 1f).normalized);

        private static void AssertDirection(Vector2 direction, Vector2 expected)
        {
            Assert.That(Vector2.Distance(direction, expected), Is.LessThan(0.0001f), direction.ToString("F4"));
        }
    }
}
