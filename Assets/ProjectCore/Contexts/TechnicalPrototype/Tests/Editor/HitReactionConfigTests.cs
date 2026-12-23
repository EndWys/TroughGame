using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEditor;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class HitReactionConfigTests
    {
        private const float Dt = 1f / 60f;
        private const string Features = "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/";
        private const string MaterialPath =
            "Assets/ProjectCore/Contexts/GameCore/Features/Combat/Assets/Materials/Material_Combat_HitFlash.mat";

        private static CombatHitReactionConfig Reaction(string folder, string name) =>
            AssetDatabase.LoadAssetAtPath<CombatHitReactionConfig>(
                $"{Features}{folder}/Assets/Configs/Config_TechnicalPrototype_{name}_HitReaction.asset");

        private static CombatHitFeedbackConfig Feedback(string folder, string name) =>
            AssetDatabase.LoadAssetAtPath<CombatHitFeedbackConfig>(
                $"{Features}{folder}/Assets/Configs/Config_TechnicalPrototype_{name}_HitFeedback.asset");

        [Test]
        public void PlayerProtectionOutlastsHitstunSoACrowdCannotStunLockIt()
        {
            CombatHitReactionTimingData timing = CombatHitReactionValidation.CompileTiming(Reaction("Player", "Player"), Dt);

            Assert.That(timing.HitstunTicks, Is.EqualTo(15));
            Assert.That(timing.ProtectionTicks, Is.EqualTo(60));
            Assert.That(timing.ProtectionTicks, Is.GreaterThan(timing.HitstunTicks));
        }

        [TestCase("Enemy", "Enemy")]
        [TestCase("Enemy", "DashEnemy")]
        public void EnemyHitstunIsLongerThanItsProtectionSoAWeakEnemyCanStayStunned(string folder, string name)
        {
            CombatHitReactionTimingData timing = CombatHitReactionValidation.CompileTiming(Reaction(folder, name), Dt);

            Assert.That(timing.HitstunTicks, Is.EqualTo(24));
            Assert.That(timing.ProtectionTicks, Is.EqualTo(12));
        }

        [TestCase("Player", "Player")]
        [TestCase("Enemy", "Enemy")]
        [TestCase("Enemy", "DashEnemy")]
        public void FeedbackConfigsAreValidWithTheAgreedTestValues(string folder, string name)
        {
            CombatHitFeedbackConfig config = Feedback(folder, name);

            Assert.DoesNotThrow(() => CombatHitReactionValidation.Validate(config));
            Assert.That(config.FlashSeconds, Is.EqualTo(0.12f));
            Assert.That(config.ShakeSeconds, Is.EqualTo(0.15f));
            Assert.That(config.ShakeAmplitude, Is.EqualTo(0.04f));
            Assert.That(config.ShakeFrequencyHz, Is.EqualTo(40f));
        }

        [TestCase("Player", "Player_FrontAttack", 24, 5)]
        [TestCase("Player", "Player_SpinAttack", 18, 3)]
        [TestCase("Player", "Player_ThrustAttack", 30, 8)]
        [TestCase("Enemy", "Enemy_ShortAttack", 15, 5)]
        [TestCase("Enemy", "Enemy_DashAttack", 15, 5)]
        public void AttacksCarryTheirOwnHitstunAndHitstop(string folder, string name, int hitstunTicks, int hitstopTicks)
        {
            var profile = AssetDatabase.LoadAssetAtPath<CombatActionProfileConfig>(
                $"{Features}{folder}/Assets/Configs/Config_TechnicalPrototype_{name}.asset");

            CombatHitImpactData impact = CombatHitReactionValidation.CompileImpact(profile, Dt);

            Assert.That(impact.HitstunTicks, Is.EqualTo(hitstunTicks));
            Assert.That(impact.HitstopTicks, Is.EqualTo(hitstopTicks));
        }

        [Test]
        public void HitFlashMaterialUsesASupportedShaderWithFlashAmount()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader.isSupported, Is.True);
            Assert.That(material.HasProperty("_FlashAmount"), Is.True);
            Assert.That(material.GetFloat("_FlashAmount"), Is.Zero);
        }

        [TestCase("Player/Assets/Prefabs/Prefab_Player_NetworkEntity.prefab", "Player", "Player", true)]
        [TestCase("Enemy/Assets/Prefabs/Prefab_Enemy_NetworkEntity.prefab", "Enemy", "Enemy", false)]
        [TestCase("Enemy/Assets/Prefabs/Prefab_Enemy_Dash_NetworkEntity.prefab", "Enemy", "DashEnemy", false)]
        public void PrefabsWireHitReactionAndFeedback(string prefabPath, string folder, string name, bool hasAnimator)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Features + prefabPath);
            CombatHitReactionComponent reaction = prefab.GetComponent<CombatHitReactionComponent>();
            CombatHitFeedbackComponent feedback = prefab.GetComponent<CombatHitFeedbackComponent>();
            Transform visual = prefab.transform.Find("Visual");

            Assert.That(reaction, Is.Not.Null);
            Assert.That(feedback, Is.Not.Null);
            Assert.That(new SerializedObject(reaction).FindProperty("_config").objectReferenceValue,
                Is.SameAs(Reaction(folder, name)));

            var feedbackObject = new SerializedObject(feedback);
            Assert.That(feedbackObject.FindProperty("_config").objectReferenceValue, Is.SameAs(Feedback(folder, name)));
            Assert.That(feedbackObject.FindProperty("_flashRenderer").objectReferenceValue,
                Is.SameAs(visual.GetComponent<SpriteRenderer>()));
            Assert.That(feedbackObject.FindProperty("_shakeTarget").objectReferenceValue, Is.SameAs(visual));
            Assert.That(feedbackObject.FindProperty("_animator"), Is.Null);
            Assert.That(visual.GetComponent<SpriteRenderer>().sharedMaterial,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>(MaterialPath)));

            Component root = prefab.GetComponent<PlayerNetworkEntityComponent>() != null
                ? prefab.GetComponent<PlayerNetworkEntityComponent>()
                : prefab.GetComponent<EnemyNetworkEntityComponent>();
            var rootObject = new SerializedObject(root);
            Assert.That(rootObject.FindProperty("_combatHitReactionComponent").objectReferenceValue, Is.SameAs(reaction));
            Assert.That(rootObject.FindProperty("_combatHitFeedbackComponent").objectReferenceValue, Is.SameAs(feedback));

            Component installer = prefab.GetComponent<PlayerNetworkEntityInstaller>() != null
                ? prefab.GetComponent<PlayerNetworkEntityInstaller>()
                : prefab.GetComponent<EnemyNetworkEntityInstaller>();
            Assert.That(new SerializedObject(installer).FindProperty("_combatHitReaction").objectReferenceValue,
                Is.SameAs(reaction));

            Assert.That(prefab.GetComponentInChildren<PlayerEntityStateMachine>(true) != null, Is.EqualTo(hasAnimator));
            if (hasAnimator)
            {
                Assert.That(prefab.GetComponentInChildren<PlayerHitstunState>(true), Is.Not.Null);
            }
            else
            {
                Assert.That(prefab.GetComponentInChildren<EnemyHitstunState>(true), Is.Not.Null);
            }
        }
    }
}
