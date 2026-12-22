using System;
using System.Linq;
using System.Reflection;
using Fusion;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyPrefabTests
    {
        private const string PrefabPath =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Enemy/" +
            "Assets/Prefabs/Prefab_Enemy_NetworkEntity.prefab";
        private const string DashPrefabPath =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Enemy/" +
            "Assets/Prefabs/Prefab_Enemy_Dash_NetworkEntity.prefab";
        private const string DashAbilityConfigPath =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Enemy/" +
            "Assets/Configs/Config_TechnicalPrototype_Enemy_DashAbility.asset";
        private const string DashMovementConfigPath =
            "Assets/ProjectCore/Contexts/GameCore/Features/Movement/Assets/Configs/" +
            "Config_GameCore_Movement_Dash.asset";
        private const string ConfigDirectory =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Enemy/Assets/Configs/";
        private const string TechnicalPrototypeScenePath =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Assets/Scenes/" +
            "Scene_TechnicalPrototype.unity";

        [Test]
        public void EnemyPrefabComposesNetworkBehaviourFoundation()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(AssetDatabase.GetLabels(prefab), Does.Contain("FusionPrefab"));
            Assert.That(prefab.GetComponent<NetworkObject>(), Is.Not.Null);
            NetworkTransform networkTransform = prefab.GetComponent<NetworkTransform>();
            Assert.That(networkTransform, Is.Not.Null);
            Assert.That(networkTransform.SyncParent, Is.False);
            Assert.That(networkTransform.SyncScale, Is.False);
            EnemyNetworkEntityComponent enemyEntity = prefab.GetComponent<EnemyNetworkEntityComponent>();
            Assert.That(enemyEntity, Is.Not.Null);
            Assert.That(prefab.GetComponent<GameObjectContext>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<EnemyNetworkEntityInstaller>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<EnemyInputSourceComponent>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<EnemyDebugVisualizationComponent>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<TransformMovementBodyComponent>(), Is.Not.Null);
            EnemyAbilityCollectionComponent abilityCollection =
                prefab.GetComponent<EnemyAbilityCollectionComponent>();
            Assert.That(abilityCollection, Is.Not.Null);
            Assert.That(
                prefab.GetComponents<NetworkBehaviour>().Select(component => component.GetType().Name),
                Does.Not.Contain("EnemyMovementStateComponent"));

            SerializedObject serializedEnemyEntity = new(enemyEntity);
            Assert.That(
                serializedEnemyEntity.FindProperty("_inputSourceComponent").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<EnemyInputSourceComponent>()));
            Assert.That(
                serializedEnemyEntity.FindProperty("_behaviourStateMachine").objectReferenceValue,
                Is.Not.Null);
            Assert.That(
                serializedEnemyEntity.FindProperty("_abilityCollectionComponent").objectReferenceValue,
                Is.SameAs(abilityCollection));
            Assert.That(serializedEnemyEntity.FindProperty("_movementStateComponent"), Is.Null);
            Assert.That(serializedEnemyEntity.FindProperty("_movementStateMachine"), Is.Null);
            Assert.That(
                serializedEnemyEntity.FindProperty("_entityStateMachine").objectReferenceValue,
                Is.SameAs(prefab.transform.Find("Movement").GetComponent<EnemyEntityStateMachine>()));
            SerializedObject serializedInstaller =
                new(prefab.GetComponent<EnemyNetworkEntityInstaller>());
            Assert.That(serializedInstaller.FindProperty("_movementStateComponent"), Is.Null);
            Assert.That(
                serializedInstaller.FindProperty("_movementBody").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<TransformMovementBodyComponent>()));
            Assert.That(
                serializedEnemyEntity.FindProperty("_movementBodyComponent").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<TransformMovementBodyComponent>()));

            Transform behaviour = prefab.transform.Find("Behaviour");
            Assert.That(behaviour, Is.Not.Null);
            Assert.That(behaviour.GetComponent<EnemyBehaviourStateMachine>(), Is.Not.Null);
            Assert.That(behaviour.GetComponent<EnemyBehaviourDisabledState>(), Is.Not.Null);
            Assert.That(behaviour.GetComponent<EnemyBehaviourTargetSelectionState>(), Is.Not.Null);
            Assert.That(behaviour.GetComponent<EnemyBehaviourWaitingState>(), Is.Not.Null);
            Assert.That(behaviour.GetComponent<EnemyBehaviourChasingState>(), Is.Not.Null);

            SerializedObject serializedStateMachine = new(
                behaviour.GetComponent<EnemyBehaviourStateMachine>());
            Assert.That(
                serializedStateMachine.FindProperty("_disabledState").objectReferenceValue,
                Is.SameAs(behaviour.GetComponent<EnemyBehaviourDisabledState>()));
            Assert.That(
                serializedStateMachine.FindProperty("_targetSelectionState").objectReferenceValue,
                Is.SameAs(behaviour.GetComponent<EnemyBehaviourTargetSelectionState>()));
            Assert.That(
                serializedStateMachine.FindProperty("_waitingState").objectReferenceValue,
                Is.SameAs(behaviour.GetComponent<EnemyBehaviourWaitingState>()));
            Assert.That(
                serializedStateMachine.FindProperty("_chasingState").objectReferenceValue,
                Is.SameAs(behaviour.GetComponent<EnemyBehaviourChasingState>()));

            Transform movement = prefab.transform.Find("Movement");
            Assert.That(movement, Is.Not.Null);
            EnemyEntityStateMachine entityStateMachine =
                movement.GetComponent<EnemyEntityStateMachine>();
            Assert.That(entityStateMachine, Is.Not.Null);
            Assert.That(movement.GetComponent<EnemyIdleState>(), Is.Not.Null);
            Assert.That(movement.GetComponent<EnemyLocomotionState>(), Is.Not.Null);

            SerializedObject serializedEntityStateMachine = new(entityStateMachine);
            Assert.That(
                serializedEntityStateMachine.FindProperty("_idleState").objectReferenceValue,
                Is.SameAs(movement.GetComponent<EnemyIdleState>()));
            Assert.That(
                serializedEntityStateMachine.FindProperty("_locomotionState").objectReferenceValue,
                Is.SameAs(movement.GetComponent<EnemyLocomotionState>()));
            Assert.That(
                serializedEntityStateMachine.FindProperty("_inputSource").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<EnemyInputSourceComponent>()));
            Assert.That(
                new SerializedObject(movement.GetComponent<EnemyLocomotionState>())
                    .FindProperty("_movementBody"),
                Is.Null);

            SerializedObject serializedAbilityCollection = new(abilityCollection);
            SerializedProperty baseAbilities = serializedAbilityCollection.FindProperty("_abilityComponents");
            Transform shortAttack = prefab.transform.Find("ShortAttackAbility");
            Assert.That(shortAttack, Is.Not.Null);
            Assert.That(baseAbilities.arraySize, Is.EqualTo(1));
            Assert.That(
                baseAbilities.GetArrayElementAtIndex(0).objectReferenceValue,
                Is.SameAs(shortAttack.GetComponent<EnemyShortAttackAbilityComponent>()));

            Assert.That(prefab.transform.childCount, Is.EqualTo(5));
            Transform visual = prefab.transform.GetChild(0);
            Assert.That(visual.name, Is.EqualTo("Visual"));
            Assert.That(visual.GetComponent<SpriteRenderer>().sprite, Is.Not.Null);
            Assert.That(visual.GetComponent<Animator>(), Is.Not.Null);
        }

        [TestCase(PrefabPath)]
        [TestCase(DashPrefabPath)]
        public void EnemyPrefabsComposeCombatAnimation(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            EnemyNetworkEntityComponent entity = prefab.GetComponent<EnemyNetworkEntityComponent>();
            var clock = prefab.GetComponent<CombatAnimationClockComponent>();
            Transform visual = prefab.transform.Find("Visual");
            var presenter = visual.GetComponent<EnemyAnimatorComponent>();
            Animator animator = visual.GetComponent<Animator>();
            Assert.That(clock, Is.Not.Null);
            Assert.That(presenter, Is.Not.Null);
            Assert.That(animator.runtimeAnimatorController.name, Is.EqualTo("AnimatorController_Enemy_Entity"));

            SerializedObject serializedClock = new(clock);
            Assert.That(serializedClock.FindProperty("_config").objectReferenceValue.name,
                Is.EqualTo("Config_TechnicalPrototype_Enemy_Animation"));
            Assert.That(serializedClock.FindProperty("_health").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<CombatHealthComponent>()));
            Assert.That(serializedClock.FindProperty("_hitReaction").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<CombatHitReactionComponent>()));
            Assert.That(serializedClock.FindProperty("_feedback").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<CombatHitFeedbackComponent>()));
            SerializedObject serializedPresenter = new(presenter);
            Assert.That(serializedPresenter.FindProperty("_animator").objectReferenceValue, Is.SameAs(animator));
            Assert.That(serializedPresenter.FindProperty("_animationClock").objectReferenceValue, Is.SameAs(clock));
            SerializedObject serializedEntity = new(entity);
            Assert.That(serializedEntity.FindProperty("_combatAnimationClockComponent").objectReferenceValue, Is.SameAs(clock));
            Assert.That(serializedEntity.FindProperty("_enemyAnimatorComponent").objectReferenceValue, Is.SameAs(presenter));
            Assert.That(
                new SerializedObject(prefab.GetComponent<CombatHitFeedbackComponent>()).FindProperty("_animator"),
                Is.Null);

            // Render order: feedback, then the clock, then its consumer.
            MethodInfo createComponents = typeof(EnemyNetworkEntityComponent).GetMethod(
                "CreateComponents", BindingFlags.Instance | BindingFlags.NonPublic);
            var components = ((System.Collections.IEnumerable)createComponents.Invoke(entity, null)).Cast<object>().ToList();
            int feedback = components.IndexOf(prefab.GetComponent<CombatHitFeedbackComponent>());
            Assert.That(components.IndexOf(clock), Is.GreaterThan(feedback));
            Assert.That(components.IndexOf(presenter), Is.GreaterThan(components.IndexOf(clock)));

            Transform trail = visual.Find("Trail");
            Assert.That(trail, Is.Not.Null);
            SpriteRenderer trailRenderer = trail.GetComponent<SpriteRenderer>();
            Assert.That(trailRenderer.enabled, Is.False);
            Assert.That(trailRenderer.sortingOrder, Is.EqualTo(11));
            Assert.That(trail.localPosition.y, Is.EqualTo(-2.6667f).Within(0.001f));
            Assert.That(visual.GetComponent<SpriteRenderer>().sprite.name, Is.EqualTo("Sprite_Enemy_Idle_SouthWest_000"));
        }

        [TestCase(PrefabPath)]
        [TestCase(DashPrefabPath)]
        public void EnemyPrefabsComposeHealthBar(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            EnemyNetworkEntityComponent entity = prefab.GetComponent<EnemyNetworkEntityComponent>();
            Transform visual = prefab.transform.Find("Visual");
            Transform bar = prefab.transform.Find("HealthBar");

            Assert.That(bar, Is.Not.Null);
            Assert.That(bar.parent, Is.SameAs(prefab.transform));
            Assert.That(bar.IsChildOf(visual), Is.False);
            var component = bar.GetComponent<CombatHealthBarComponent>();
            Assert.That(component, Is.Not.Null);

            CombatHealthComponent health = prefab.GetComponent<CombatHealthComponent>();
            SerializedObject serializedBar = new(component);
            Assert.That(serializedBar.FindProperty("_health").objectReferenceValue, Is.SameAs(health));
            Assert.That(serializedBar.FindProperty("_fill").objectReferenceValue, Is.SameAs(bar.Find("Fill")));
            Assert.That(new SerializedObject(entity).FindProperty("_combatHealthBarComponent").objectReferenceValue,
                Is.SameAs(component));
            Assert.That(health.MaxHealth, Is.GreaterThan(0));

            int visualOrder = visual.GetComponent<SpriteRenderer>().sortingOrder;
            foreach (string name in new[] { "Background", "Fill" })
            {
                SpriteRenderer renderer = bar.Find(name).GetComponent<SpriteRenderer>();
                Assert.That(renderer.sprite.name, Is.EqualTo("Sprite_Combat_HealthBar"));
                Assert.That(renderer.sortingOrder, Is.GreaterThan(visualOrder));
            }

            MethodInfo createComponents = typeof(EnemyNetworkEntityComponent).GetMethod(
                "CreateComponents", BindingFlags.Instance | BindingFlags.NonPublic);
            var components = ((System.Collections.IEnumerable)createComponents.Invoke(entity, null)).Cast<object>().ToList();
            Assert.That(components.Last(), Is.SameAs(component));
        }

        [Test]
        public void EnemyAndDashEnemyDifferByTint()
        {
            Color enemy = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)
                .transform.Find("Visual").GetComponent<SpriteRenderer>().color;
            Color dash = AssetDatabase.LoadAssetAtPath<GameObject>(DashPrefabPath)
                .transform.Find("Visual").GetComponent<SpriteRenderer>().color;
            Assert.That(enemy, Is.EqualTo(Color.white));
            Assert.That(dash, Is.Not.EqualTo(enemy));
            Assert.That(dash.b, Is.GreaterThan(dash.r));
        }

        [TestCase(PrefabPath)]
        [TestCase(DashPrefabPath)]
        public void EnemyPrefabsComposeCombatHitProbeAndShortAttack(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            EnemyNetworkEntityComponent entity = prefab.GetComponent<EnemyNetworkEntityComponent>();
            CombatHitProbeComponent probe = prefab.GetComponent<CombatHitProbeComponent>();
            Assert.That(probe, Is.Not.Null);
            Assert.That(
                new SerializedObject(entity).FindProperty("_combatHitProbeComponent").objectReferenceValue,
                Is.SameAs(probe));
            Assert.That(
                new SerializedObject(prefab.GetComponent<EnemyNetworkEntityInstaller>())
                    .FindProperty("_entityStateMachine").objectReferenceValue,
                Is.SameAs(prefab.transform.Find("Movement").GetComponent<EnemyEntityStateMachine>()));

            // The probe ticks after movement so the hitbox uses the position reached this tick.
            MethodInfo createComponents = typeof(EnemyNetworkEntityComponent).GetMethod(
                "CreateComponents", BindingFlags.Instance | BindingFlags.NonPublic);
            var components = ((System.Collections.IEnumerable)createComponents.Invoke(entity, null))
                .Cast<object>().ToList();
            object movement = prefab.GetComponent<TransformMovementBodyComponent>();
            Assert.That(components.IndexOf(probe), Is.GreaterThan(components.IndexOf(movement)));

            Transform shortAttack = prefab.transform.Find("ShortAttackAbility");
            EnemyShortAttackAbilityComponent ability = shortAttack.GetComponent<EnemyShortAttackAbilityComponent>();
            SerializedObject serializedAbility = new(ability);
            Assert.That(
                serializedAbility.FindProperty("_attackState").objectReferenceValue,
                Is.SameAs(shortAttack.GetComponent<EnemyAttackState>()));
            Assert.That(
                serializedAbility.FindProperty("_attackAbilityConfig").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<EnemyShortAttackAbilityConfig>(
                    ConfigDirectory + "Config_TechnicalPrototype_Enemy_ShortAttackAbility.asset")));

            var health = prefab.GetComponent<CombatHealthComponent>();
            var healthConfig = (CombatHealthConfig)new SerializedObject(health)
                .FindProperty("_config").objectReferenceValue;
            Assert.That(healthConfig, Is.Not.Null);
            Assert.That(healthConfig.MaxHealth, Is.EqualTo(50));
        }

        [Test]
        public void EnemyAttackConfigsAreValidAtTheProjectTickRate()
        {
            const float Dt = 1f / 60f;
            var shortConfig = AssetDatabase.LoadAssetAtPath<EnemyShortAttackAbilityConfig>(
                ConfigDirectory + "Config_TechnicalPrototype_Enemy_ShortAttackAbility.asset");
            var dashAbility = AssetDatabase.LoadAssetAtPath<EnemyDashAbilityConfig>(DashAbilityConfigPath);
            Assert.That(shortConfig, Is.Not.Null);

            ActionTimingData shortTiming = EnemyAttackValidation.ValidateShortAttack(shortConfig, Dt);
            Assert.That(shortTiming.TotalTicks, Is.EqualTo(42));
            Assert.That(shortConfig.AttackProfile.ActionId, Is.EqualTo(100));
            Assert.That(shortConfig.AttackProfile.Damage, Is.EqualTo(5));
            Assert.That(shortConfig.AttackProfile.Hitbox.Radius, Is.EqualTo(0.45f));
            Assert.That(shortConfig.AttackProfile.Hitbox.Offset, Is.EqualTo(new Vector2(0.55f, 0f)));
            Assert.That(shortConfig.TriggerDistance, Is.EqualTo(0.9f));
            Assert.That(shortConfig.CooldownSeconds, Is.EqualTo(1.2f));

            ActionTimingData dashTiming = EnemyAttackValidation.ValidateDashAttack(
                dashAbility.DashMovementConfig, dashAbility.AttackProfile, Dt);
            Assert.That(dashTiming.TotalTicks, Is.EqualTo(75));
            Assert.That(dashAbility.AttackProfile.ActionId, Is.EqualTo(101));
            Assert.That(dashAbility.AttackProfile.Damage, Is.EqualTo(5));
            Assert.That(dashAbility.AttackProfile.Hitbox.Radius, Is.EqualTo(0.45f));
        }

        [Test]
        public void DashEnemyPrefabComposesDashMovement()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DashPrefabPath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(AssetDatabase.GetLabels(prefab), Does.Contain("FusionPrefab"));

            Transform movement = prefab.transform.Find("Movement");
            Assert.That(movement, Is.Not.Null);
            EnemyDashState dashState = movement.GetComponent<EnemyDashState>();
            EnemyNetworkEntityInstaller installer = prefab.GetComponent<EnemyNetworkEntityInstaller>();
            Transform behaviour = prefab.transform.Find("Behaviour");
            Assert.That(behaviour, Is.Not.Null);
            EnemyBehaviourChasingState chasingState = behaviour.GetComponent<EnemyBehaviourChasingState>();
            Transform abilities = prefab.transform.Find("Abilities");
            Assert.That(abilities, Is.Not.Null);
            EnemyAbilityCollectionComponent abilityCollection =
                prefab.GetComponent<EnemyAbilityCollectionComponent>();
            EnemyNetworkEntityComponent networkEntity = prefab.GetComponent<EnemyNetworkEntityComponent>();
            DashMovementConfig dashMovementConfig =
                AssetDatabase.LoadAssetAtPath<DashMovementConfig>(DashMovementConfigPath);
            EnemyDashAbilityConfig dashAbilityConfig =
                AssetDatabase.LoadAssetAtPath<EnemyDashAbilityConfig>(DashAbilityConfigPath);
            EnemyDashAbilityComponent dashAbility = abilities.GetComponent<EnemyDashAbilityComponent>();

            Assert.That(dashState, Is.Not.Null);
            Assert.That(abilityCollection, Is.Not.Null);
            Assert.That(dashMovementConfig, Is.Not.Null);
            Assert.That(dashAbilityConfig, Is.Not.Null);
            Assert.That(dashAbility, Is.Not.Null);

            SerializedObject serializedInstaller = new(installer);
            Assert.That(
                serializedInstaller.FindProperty("_movementBody").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<TransformMovementBodyComponent>()));
            Assert.That(
                serializedInstaller.FindProperty("_abilityCollectionComponent").objectReferenceValue,
                Is.SameAs(abilityCollection));

            SerializedObject serializedNetworkEntity = new(networkEntity);
            Assert.That(
                serializedNetworkEntity.FindProperty("_abilityCollectionComponent")
                    .objectReferenceValue,
                Is.SameAs(abilityCollection));

            SerializedObject serializedAbilityCollection = new(abilityCollection);
            SerializedProperty abilityComponents =
                serializedAbilityCollection.FindProperty("_abilityComponents");
            Assert.That(abilityComponents.arraySize, Is.EqualTo(2));
            Assert.That(
                abilityComponents.GetArrayElementAtIndex(0).objectReferenceValue,
                Is.SameAs(prefab.transform.Find("ShortAttackAbility").GetComponent<EnemyShortAttackAbilityComponent>()));
            Assert.That(
                abilityComponents.GetArrayElementAtIndex(1).objectReferenceValue,
                Is.SameAs(dashAbility));

            SerializedObject serializedDashState = new(dashState);
            Assert.That(serializedDashState.FindProperty("_movementBody"), Is.Null);
            Assert.That(
                serializedDashState.FindProperty("_dashMovementConfig").objectReferenceValue,
                Is.SameAs(dashMovementConfig));

            SerializedObject serializedDashAbility = new(dashAbility);
            Assert.That(
                serializedDashAbility.FindProperty("_dashState").objectReferenceValue,
                Is.SameAs(dashState));
            Assert.That(serializedDashAbility.FindProperty("_movementBody"), Is.Null);
            Assert.That(
                serializedDashAbility.FindProperty("_dashAbilityConfig").objectReferenceValue,
                Is.SameAs(dashAbilityConfig));

            SerializedObject serializedChasingState = new(chasingState);
            Assert.That(serializedChasingState.FindProperty("_chaseAbilityDefinitions"), Is.Null);
        }

        [TestCase(PrefabPath)]
        [TestCase(DashPrefabPath)]
        public void EnemyPrefabsHaveNoMissingScriptsAndMatchingNetworkedBehaviours(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null);

            foreach (Transform transform in prefab.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(
                    GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject),
                    Is.Zero,
                    transform.name);
            }

            NetworkObject networkObject = prefab.GetComponent<NetworkObject>();
            Assert.That(networkObject, Is.Not.Null);
            Assert.That(prefab.GetComponent<EnemyNetworkEntityComponent>(), Is.Not.Null);
            Assert.That(
                prefab.GetComponentsInChildren<NetworkBehaviour>(true).Select(component => component.GetType().Name),
                Does.Not.Contain("EnemyMovementStateComponent"));
            Assert.That(
                networkObject.NetworkedBehaviours,
                Is.EquivalentTo(prefab.GetComponentsInChildren<NetworkBehaviour>(true)));
        }

        [Test]
        public void TechnicalPrototypeSceneConfiguresDashEnemySpawnReference()
        {
            Scene scene = EditorSceneManager.OpenScene(
                TechnicalPrototypeScenePath,
                OpenSceneMode.Additive);

            try
            {
                EnemySpawnComponent spawnComponent = FindEnemySpawnComponent(scene);
                FieldInfo dashPrefabField = typeof(EnemySpawnComponent).GetField(
                    "_dashEnemyPrefab",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                NetworkPrefabRef dashPrefab = (NetworkPrefabRef)dashPrefabField.GetValue(spawnComponent);
                Guid dashPrefabGuid = new(AssetDatabase.AssetPathToGUID(DashPrefabPath));

                Assert.That(dashPrefab.IsValid, Is.True);
                Assert.That((Guid)dashPrefab, Is.EqualTo(dashPrefabGuid));
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void EnemyFactoryRejectsStoppedRunnerAndAllowsRepeatedDespawn()
        {
            var factory = new EnemyNetworkEntityFactory(new NetworkEntityIdFactory());
            var gameObject = new GameObject("EnemyFactoryTestRunner");

            try
            {
                NetworkRunner runner = gameObject.AddComponent<NetworkRunner>();
                Assert.Throws<InvalidOperationException>(() => factory.Spawn(
                    runner, default, null, new EnemySpawnPayload(Vector3.zero, Quaternion.identity)));
                Assert.DoesNotThrow(() => factory.Despawn(null));
                EnemyNetworkEntityComponent unspawned =
                    gameObject.AddComponent<EnemyNetworkEntityComponent>();
                Assert.DoesNotThrow(() => factory.Despawn(unspawned));
                Assert.DoesNotThrow(() => factory.Despawn(unspawned));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        private static EnemySpawnComponent FindEnemySpawnComponent(Scene scene)
        {
            foreach (GameObject rootObject in scene.GetRootGameObjects())
            {
                EnemySpawnComponent spawnComponent =
                    rootObject.GetComponentInChildren<EnemySpawnComponent>(true);

                if (spawnComponent != null)
                {
                    return spawnComponent;
                }
            }

            Assert.Fail("Technical Prototype scene requires an EnemySpawnComponent.");
            return null;
        }
    }
}
