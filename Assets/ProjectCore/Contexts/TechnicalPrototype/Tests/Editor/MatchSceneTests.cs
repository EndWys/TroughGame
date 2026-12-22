using System;
using System.Linq;
using Fusion;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class MatchSceneTests
    {
        private const string ScenePath =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Assets/Scenes/" +
            "Scene_TechnicalPrototype.unity";

        private Scene _scene;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.CloseScene(_scene, true);
        }

        [Test]
        public void SceneConfiguresMatchControllerFeatureAndWindow()
        {
            MatchComponent match = Find<MatchComponent>();
            NetworkObject networkObject = match.GetComponent<NetworkObject>();

            Assert.That(networkObject, Is.Not.Null);
            Assert.That(networkObject.NetworkedBehaviours, Does.Contain(match));
            Assert.That(match.EnemySpawnConfig, Is.Not.Null);
            Assert.That(Reference(Find<MatchFeature>(), "_matchComponent"), Is.SameAs(match));
            Assert.That(Reference(Find<MatchWindowComponent>(), "_skin"), Is.Not.Null);
        }

        [Test]
        public void EnemySpawnControllerIsSpawnerWithoutDebugInput()
        {
            EnemySpawnComponent spawn = Find<EnemySpawnComponent>();

            Assert.That(spawn, Is.InstanceOf<IEnemySpawner>());
            Assert.That(
                typeof(EnemySpawnComponent).GetMethod(
                    "Update",
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic),
                Is.Null);

            SerializedProperty points = new SerializedObject(spawn).FindProperty("_spawnPoints");
            Assert.That(points.arraySize, Is.EqualTo(4));
            Object[] references = Enumerable.Range(0, points.arraySize)
                .Select(i => points.GetArrayElementAtIndex(i).objectReferenceValue)
                .Cast<Object>()
                .ToArray();
            Assert.That(references, Has.All.Not.Null);
            Assert.That(references.Distinct().Count(), Is.EqualTo(4));
        }

        [Test]
        public void EnemySpawnPointsKeepDistanceFromPlayerSpawnPoints()
        {
            const float minimumDistance = 3f;
            Transform[] enemyPoints = SpawnPoints(Find<EnemySpawnComponent>());
            Transform[] playerPoints = SpawnPoints(Find<PlayerSpawnComponent>());

            Assert.That(enemyPoints, Is.Not.Empty);
            Assert.That(playerPoints, Is.Not.Empty);

            foreach (Transform enemyPoint in enemyPoints)
            {
                foreach (Transform playerPoint in playerPoints)
                {
                    Assert.That(
                        Vector2.Distance(enemyPoint.position, playerPoint.position),
                        Is.GreaterThanOrEqualTo(minimumDistance),
                        $"Enemy {enemyPoint.name} is too close to player {playerPoint.name}.");
                }
            }
        }

        private static Transform[] SpawnPoints(Component spawn)
        {
            SerializedProperty points = new SerializedObject(spawn).FindProperty("_spawnPoints");
            return Enumerable.Range(0, points.arraySize)
                .Select(i => (Transform)points.GetArrayElementAtIndex(i).objectReferenceValue)
                .ToArray();
        }

        private static Object Reference(Component component, string field) =>
            new SerializedObject(component).FindProperty(field).objectReferenceValue;

        private T Find<T>() where T : Component
        {
            return _scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true))
                .Single();
        }
    }
}
