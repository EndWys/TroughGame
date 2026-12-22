using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class MatchValidationTests
    {
        private const string ConfigPath =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Match/" +
            "Assets/Configs/Config_TechnicalPrototype_Match_EnemySpawn.asset";

        [Test]
        public void ProjectConfigIsValidAndKeepsTestBalance()
        {
            var config = AssetDatabase.LoadAssetAtPath<MatchEnemySpawnConfig>(ConfigPath);

            Assert.DoesNotThrow(() => MatchValidation.ValidateEnemySpawnConfig(config));
            Assert.That(config.FirstSpawnDelaySeconds, Is.EqualTo(1f));
            Assert.That(config.SpawnIntervalSeconds, Is.EqualTo(4f));
            Assert.That(config.DashEnemyEveryNth, Is.EqualTo(3));
            Assert.That(config.MaxAliveEnemies, Is.EqualTo(8));
        }

        [TestCase("_firstSpawnDelaySeconds", -1f)]
        [TestCase("_spawnIntervalSeconds", 0f)]
        [TestCase("_spawnIntervalSeconds", -1f)]
        [TestCase("_dashEnemyEveryNth", -1f)]
        [TestCase("_maxAliveEnemies", -1f)]
        public void RejectsInvalidValue(string field, float value)
        {
            var config = ScriptableObject.CreateInstance<MatchEnemySpawnConfig>();

            try
            {
                var serialized = new SerializedObject(config);
                SerializedProperty property = serialized.FindProperty(field);

                if (property.propertyType == SerializedPropertyType.Integer)
                {
                    property.intValue = (int)value;
                }
                else
                {
                    property.floatValue = value;
                }

                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.Throws<InvalidOperationException>(() => MatchValidation.ValidateEnemySpawnConfig(config));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void RejectsMissingConfig()
        {
            Assert.Throws<InvalidOperationException>(() => MatchValidation.ValidateEnemySpawnConfig(null));
        }
    }
}
