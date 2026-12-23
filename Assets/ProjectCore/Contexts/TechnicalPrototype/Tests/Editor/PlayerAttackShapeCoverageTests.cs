using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEditor;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerAttackShapeCoverageTests
    {
        private const string ConfigsPath =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Player/Assets/Configs/";
        private const float HurtboxRadius = 0.25f;
        private const float HurtboxHeight = 0.2f;

        // Targets (right-facing local space) -> expected attacks that reach it: Sword, Spin, Thrust.
        private static readonly object[] Cases =
        {
            new object[] { -0.8f, 0f, false, true, false },
            new object[] { 0f, 0.8f, false, true, false },
            new object[] { 0.7f, 0f, true, true, true },
            new object[] { 1.6f, 0f, false, false, true },
            new object[] { 2.2f, 0f, false, false, false },
        };

        [TestCaseSource(nameof(Cases))]
        public void ShapesCoverTheExpectedTargetsFacingRight(
            float x, float y, bool sword, bool spin, bool thrust)
        {
            AssertCoverage(Vector2.right, new Vector2(x, y), sword, spin, thrust);
        }

        [TestCaseSource(nameof(Cases))]
        public void ShapesFollowTheDirectionOfTheAttack(float x, float y, bool sword, bool spin, bool thrust)
        {
            Vector2 forward = new Vector2(1f, 1f).normalized;
            Vector2 left = new Vector2(-forward.y, forward.x);
            Vector2 target = forward * x + left * y;
            AssertCoverage(forward, target, sword, spin, thrust);
        }

        [Test]
        public void ProfilesHaveTheAgreedIdsAndDamage()
        {
            Assert.That(Load("FrontAttack").ActionId, Is.EqualTo(1));
            Assert.That(Load("SpinAttack").ActionId, Is.EqualTo(2));
            Assert.That(Load("ThrustAttack").ActionId, Is.EqualTo(3));
            Assert.That(Load("FrontAttack").Damage, Is.EqualTo(10));
            Assert.That(Load("SpinAttack").Damage, Is.EqualTo(8));
            Assert.That(Load("ThrustAttack").Damage, Is.EqualTo(15));
        }

        private static void AssertCoverage(Vector2 forward, Vector2 targetRoot, bool sword, bool spin, bool thrust)
        {
            Assert.That(Hits("FrontAttack", forward, targetRoot), Is.EqualTo(sword), "Sword");
            Assert.That(Hits("SpinAttack", forward, targetRoot), Is.EqualTo(spin), "Spin");
            Assert.That(Hits("ThrustAttack", forward, targetRoot), Is.EqualTo(thrust), "Thrust");
        }

        private static bool Hits(string name, Vector2 forward, Vector2 targetRoot)
        {
            CombatActionProfileConfig profile = Load(name);
            CombatShapeData hitbox = CombatGeometryUtility.CreateWorldShape(profile.Hitbox, Vector2.zero, forward);
            var hurtbox = new CombatShapeData(
                CombatShapeType.Circle,
                targetRoot + new Vector2(0f, HurtboxHeight),
                Vector2.zero,
                HurtboxRadius,
                0f);
            return CombatGeometryUtility.Overlaps(hitbox, hurtbox);
        }

        private static CombatActionProfileConfig Load(string name)
        {
            var profile = AssetDatabase.LoadAssetAtPath<CombatActionProfileConfig>(
                ConfigsPath + "Config_TechnicalPrototype_Player_" + name + ".asset");
            Assert.That(profile, Is.Not.Null, name);
            return profile;
        }
    }
}
