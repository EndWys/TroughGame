using System.Linq;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerPrefabTests
    {
        private const string PrefabPath =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/" +
            "Player/Assets/Prefabs/" +
            "Prefab_Player_NetworkEntity.prefab";
        private const string AnimationsPath =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/" +
            "Player/Assets/Animations";
        private const float DodgeDurationSeconds = 0.2f;

        [Test]
        public void PlayerPrefabComposesNetworkAndMovementModules()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.name, Is.EqualTo("Prefab_Player_NetworkEntity"));
            Assert.That(AssetDatabase.GetLabels(prefab).Contains("FusionPrefab"), Is.True);
            Assert.That(HasComponentNamed(prefab, "NetworkObject"), Is.True);
            Assert.That(HasComponentNamed(prefab, "NetworkTransform"), Is.True);
            Assert.That(prefab.GetComponent<GameObjectContext>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<PlayerNetworkEntityInstaller>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<PlayerNetworkEntityComponent>(), Is.Not.Null);
            Assert.That(
                prefab.GetComponent<PlayerNetworkEntityComponent>(),
                Is.InstanceOf<IPlayerFacingDirectionAccessor>());
            Assert.That(
                prefab.GetComponent<PlayerNetworkEntityComponent>(),
                Is.InstanceOf<IPlayerFacingDirectionMutator>());
            Assert.That(prefab.GetComponent<PlayerMediatorComponent>(), Is.Not.Null);

            SerializedObject playerEntity = new(prefab.GetComponent<PlayerNetworkEntityComponent>());
            Assert.That(playerEntity.FindProperty("_inputSourceComponent").objectReferenceValue, Is.Not.Null);
            Assert.That(playerEntity.FindProperty("_movementStateMachine"), Is.Null);
            Assert.That(
                playerEntity.FindProperty("_playerMediatorComponent")
                    .objectReferenceValue,
                Is.Not.Null);
            Assert.That(playerEntity.FindProperty("_entityStateMachine").objectReferenceValue, Is.Not.Null);
            Assert.That(
                playerEntity.FindProperty("_movementBodyComponent")
                    .objectReferenceValue,
                Is.Not.Null);
            Assert.That(
                playerEntity.FindProperty("_cameraTargetComponent")
                    .objectReferenceValue,
                Is.Not.Null);

            SerializedObject installer = new(prefab.GetComponent<PlayerNetworkEntityInstaller>());
            Assert.That(
                installer.FindProperty("_inputSource").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<PlayerInputSourceComponent>()));
            Assert.That(
                installer.FindProperty("_movementBody").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<TransformMovementBodyComponent>()));

            SerializedObject playerMediator = new(prefab.GetComponent<PlayerMediatorComponent>());
            Assert.That(
                playerMediator.FindProperty("_playerAnimatorComponent")
                    .objectReferenceValue,
                Is.Not.Null);
            Assert.That(
                playerMediator.FindProperty("_animationClock").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<CombatAnimationClockComponent>()));
            Assert.That(prefab.GetComponent<CameraTargetComponent>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<TargetableNetworkEntityComponent>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<PlayerInputSourceComponent>(), Is.Not.Null);
            PlayerDebugVisualizationComponent playerDebugVisualization =
                prefab.GetComponent<PlayerDebugVisualizationComponent>();
            Assert.That(playerDebugVisualization, Is.Not.Null);

            SerializedObject serializedPlayerDebugVisualization = new(playerDebugVisualization);
            Assert.That(
                serializedPlayerDebugVisualization.FindProperty("_playerNetworkEntity")
                    .objectReferenceValue,
                Is.SameAs(prefab.GetComponent<PlayerNetworkEntityComponent>()));
            Assert.That(
                serializedPlayerDebugVisualization.FindProperty("_inputSource")
                    .objectReferenceValue,
                Is.SameAs(prefab.GetComponent<PlayerInputSourceComponent>()));
            Assert.That(
                serializedPlayerDebugVisualization.FindProperty("_movementBody")
                    .objectReferenceValue,
                Is.SameAs(prefab.GetComponent<TransformMovementBodyComponent>()));

            Transform movement = prefab.transform.Find("Movement");

            Assert.That(movement, Is.Not.Null);
            Assert.That(movement.GetComponent<PlayerEntityStateMachine>(), Is.Not.Null);
            Assert.That(movement.GetComponent<PlayerIdleState>(), Is.Not.Null);
            Assert.That(movement.GetComponent<PlayerLocomotionState>(), Is.Not.Null);
            Assert.That(movement.GetComponent<PlayerDodgeState>(), Is.Not.Null);

            SerializedObject entityStateMachine = new(movement.GetComponent<PlayerEntityStateMachine>());
            Assert.That(entityStateMachine.FindProperty("_idleState").objectReferenceValue, Is.Not.Null);
            Assert.That(entityStateMachine.FindProperty("_locomotionState").objectReferenceValue, Is.Not.Null);
            Assert.That(entityStateMachine.FindProperty("_dodgeState").objectReferenceValue, Is.Not.Null);
            Assert.That(entityStateMachine.FindProperty("_inputSource"), Is.Null);

            PlayerAttackState attackState = movement.GetComponent<PlayerAttackState>();
            Assert.That(attackState, Is.Not.Null);
            Assert.That(entityStateMachine.FindProperty("_attackState").objectReferenceValue,
                Is.SameAs(attackState));
            SerializedObject serializedAttackState = new(attackState);
            Assert.That(serializedAttackState.FindProperty("_actionProfile"), Is.Null);
            var attackSet = serializedAttackState.FindProperty("_attackSet").objectReferenceValue
                as PlayerAttackSetConfig;
            Assert.That(attackSet, Is.Not.Null);
            Assert.That(attackSet.Slots.Count, Is.EqualTo(3));
            Assert.That(attackSet.Slots.Select(slot => (int)slot.Profile.ActionId), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(
                attackSet.Slots.Select(slot => PlayerAttackSetValidation.GetLabel(slot)),
                Is.EqualTo(new[] { "Sword", "Spin", "Thrust" }));
            Assert.That(serializedPlayerDebugVisualization.FindProperty("_entityStateMachine").objectReferenceValue,
                Is.SameAs(movement.GetComponent<PlayerEntityStateMachine>()));

            TransformMovementBodyComponent movementBody =
                prefab.GetComponent<TransformMovementBodyComponent>();

            Assert.That(movementBody, Is.Not.Null);
            Assert.That(movementBody.Offset, Is.EqualTo(new Vector2(0f, 0.2f)));
            Assert.That(movementBody.CollisionRadius, Is.EqualTo(0.2f));
            Assert.That(
                movementBody.CollisionMask.value,
                Is.EqualTo(1 << LayerMask.NameToLayer("LevelCollision")));
            Assert.That(prefab.GetComponent<Rigidbody>(), Is.Null);
            Assert.That(prefab.GetComponent<Rigidbody2D>(), Is.Null);
            Assert.That(playerEntity.FindProperty("_combatAnimationClockComponent").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<CombatAnimationClockComponent>()));
            Assert.That(prefab.transform.childCount, Is.EqualTo(3));
            Assert.That(prefab.transform.GetChild(0).name, Is.EqualTo("Visual"));
            Assert.That(prefab.transform.GetChild(1).name, Is.EqualTo("Movement"));
            Assert.That(prefab.transform.GetChild(2).name, Is.EqualTo("HealthBar"));
            Transform visual = prefab.transform.GetChild(0);
            Assert.That(visual.GetComponent<SpriteRenderer>(), Is.Not.Null);

            PlayerAnimatorComponent playerAnimator = visual.GetComponent<PlayerAnimatorComponent>();
            Animator animator = visual.GetComponent<Animator>();
            Assert.That(playerAnimator, Is.Not.Null);
            Assert.That(animator, Is.Not.Null);
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null);

            SerializedObject serializedPlayerAnimator = new(playerAnimator);
            Assert.That(
                serializedPlayerAnimator.FindProperty("_animator").objectReferenceValue,
                Is.SameAs(animator));
            Assert.That(serializedPlayerAnimator.FindProperty("_positionSource"), Is.Null);

            // The attack trail is a hidden child of Visual drawn in front of it, centred on the entity root.
            Transform trail = visual.Find("Trail");
            Assert.That(trail, Is.Not.Null);
            SpriteRenderer trailRenderer = trail.GetComponent<SpriteRenderer>();
            Assert.That(trailRenderer, Is.Not.Null);
            Assert.That(trailRenderer.enabled, Is.False);
            Assert.That(trailRenderer.sortingOrder, Is.EqualTo(11));
            Assert.That(trailRenderer.sortingOrder, Is.GreaterThan(visual.GetComponent<SpriteRenderer>().sortingOrder));
            Assert.That(trail.localPosition.x, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(trail.localPosition.y, Is.EqualTo(-2.6667f).Within(0.001f));
            Assert.That(trail.localScale, Is.EqualTo(Vector3.one));
            Assert.That(
                prefab.transform.TransformPoint(Vector3.zero).y,
                Is.EqualTo(trail.position.y).Within(0.001f),
                "Trail must sit on the entity root so that its reach matches the hitbox.");

            SerializedObject locomotionState = new(movement.GetComponent<PlayerLocomotionState>());
            Assert.That(
                locomotionState.FindProperty("_locomotionMovementConfig")
                    .objectReferenceValue,
                Is.Not.Null);
            Assert.That(locomotionState.FindProperty("_movementBody"), Is.Null);
            SerializedObject dodgeState = new(movement.GetComponent<PlayerDodgeState>());
            Assert.That(dodgeState.FindProperty("_movementBody"), Is.Null);
            Assert.That(dodgeState.FindProperty("_dodgeMovementConfig").objectReferenceValue, Is.Not.Null);
        }

        [Test]
        public void PlayerPrefabComposesHealthBar()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            PlayerNetworkEntityComponent entity = prefab.GetComponent<PlayerNetworkEntityComponent>();
            Transform visual = prefab.transform.Find("Visual");
            Transform bar = prefab.transform.Find("HealthBar");

            Assert.That(bar, Is.Not.Null);
            Assert.That(bar.parent, Is.SameAs(prefab.transform));
            Assert.That(bar.IsChildOf(visual), Is.False);
            Assert.That(bar.localPosition.y, Is.GreaterThan(0f));
            var component = bar.GetComponent<CombatHealthBarComponent>();
            Assert.That(component, Is.Not.Null);

            SerializedObject serializedBar = new(component);
            Assert.That(serializedBar.FindProperty("_health").objectReferenceValue,
                Is.SameAs(prefab.GetComponent<CombatHealthComponent>()));
            Transform fill = bar.Find("Fill");
            Assert.That(serializedBar.FindProperty("_fill").objectReferenceValue, Is.SameAs(fill));
            Assert.That(new SerializedObject(entity).FindProperty("_combatHealthBarComponent").objectReferenceValue,
                Is.SameAs(component));

            int visualOrder = visual.GetComponent<SpriteRenderer>().sortingOrder;
            foreach (string name in new[] { "Background", "Fill" })
            {
                SpriteRenderer renderer = bar.Find(name).GetComponent<SpriteRenderer>();
                Assert.That(renderer.sprite.name, Is.EqualTo("Sprite_Combat_HealthBar"));
                Assert.That(renderer.sortingOrder, Is.GreaterThan(visualOrder));
            }

            var components = ((System.Collections.IEnumerable)typeof(PlayerNetworkEntityComponent)
                .GetMethod("CreateComponents", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(entity, null)).Cast<object>().ToList();
            Assert.That(components.Last(), Is.SameAs(component));
        }

        [Test]
        public void PlayerAnimationAssetsHaveExpectedSetup()
        {
            string framesPath = AnimationsPath + "/Frames";
            // Idle, Walk and Dodge frames; the combat frames (FEAT-013) are checked by PlayerCombatAnimationAssetTests.
            string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { framesPath })
                .Where(guid => System.Text.RegularExpressions.Regex.IsMatch(
                    System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid)),
                    "^Sprite_Player_(Idle|Walk|Dodge)_"))
                .ToArray();
            Assert.That(textureGuids, Has.Length.EqualTo(87));

            foreach (string textureGuid in textureGuids)
            {
                string texturePath = AssetDatabase.GUIDToAssetPath(textureGuid);
                string frameName = System.IO.Path.GetFileNameWithoutExtension(texturePath);
                string[] frameNameSegments = frameName.Split('_');
                Assert.That(frameNameSegments, Has.Length.EqualTo(5), texturePath);
                Assert.That(frameNameSegments[0], Is.EqualTo("Sprite"), texturePath);
                Assert.That(frameNameSegments[1], Is.EqualTo("Player"), texturePath);
                CollectionAssert.Contains(
                    new[] { "Idle", "Walk", "Dodge" },
                    frameNameSegments[2],
                    texturePath);
                CollectionAssert.Contains(
                    new[] { "NorthEast", "NorthWest", "SouthEast", "SouthWest" },
                    frameNameSegments[3],
                    texturePath);
                Assert.That(frameNameSegments[4], Has.Length.EqualTo(3), texturePath);
                Assert.That(int.TryParse(frameNameSegments[4], out _), Is.True, texturePath);

                TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
                Assert.That(importer, Is.Not.Null, texturePath);
                Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite), texturePath);
                Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Single), texturePath);
                Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(100f), texturePath);
                Assert.That(importer.mipmapEnabled, Is.False, texturePath);
                Assert.That(
                    importer.textureCompression,
                    Is.EqualTo(TextureImporterCompression.Uncompressed),
                    texturePath);
                Assert.That(importer.wrapMode, Is.EqualTo(TextureWrapMode.Clamp), texturePath);
            }

            string[] clipGuids = AssetDatabase.FindAssets(
                "t:AnimationClip",
                new[] { AnimationsPath + "/Clips" });
            Assert.That(clipGuids, Has.Length.EqualTo(32));

            foreach (string clipGuid in clipGuids)
            {
                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(
                    AssetDatabase.GUIDToAssetPath(clipGuid));

                if (!clip.name.Contains("_Dodge"))
                {
                    continue;
                }

                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                Assert.That(clip.length, Is.EqualTo(DodgeDurationSeconds).Within(0.001f), clip.name);
                Assert.That(settings.loopTime, Is.False, clip.name);
            }

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                AnimationsPath + "/AnimatorController_Player_Movement.controller");
            Assert.That(controller, Is.Not.Null);
            Assert.That(controller.parameters.Select(parameter => parameter.name),
                Is.EquivalentTo(new[] { "MovementState", "DirectionX", "DirectionY", "AttackClip", "ActionTime" }));
            Assert.That(controller.layers[0].stateMachine.states.Select(state => state.state.name),
                Is.EquivalentTo(new[]
                {
                    "Idle", "Locomotion", "Dodge", "AttackSword", "AttackSpin", "AttackIce", "Hit", "Death",
                }));
        }

        private static bool HasComponentNamed(GameObject gameObject, string componentTypeName)
        {
            Component[] components = gameObject.GetComponents<Component>();

            for (int index = 0; index < components.Length; index++)
            {
                if (components[index] != null && components[index].GetType().Name == componentTypeName)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
