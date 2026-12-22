using System.Linq;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>Enemy part of the FEAT-013 combat animation assets: config, clips, frames and controller.</summary>
    public sealed class EnemyCombatAnimationAssetTests
    {
        private const string EnemyRoot =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Enemy/Assets/";
        private const string ConfigPath = EnemyRoot + "Configs/Config_TechnicalPrototype_Enemy_Animation.asset";
        private const string ShortAttackPath = EnemyRoot + "Configs/Config_TechnicalPrototype_Enemy_ShortAttack.asset";
        private const string DashAttackPath = EnemyRoot + "Configs/Config_TechnicalPrototype_Enemy_DashAttack.asset";
        private const string HealthPath = EnemyRoot + "Configs/Config_TechnicalPrototype_Enemy_Health.asset";
        private const string ControllerPath = EnemyRoot + "Animations/AnimatorController_Enemy_Entity.controller";
        private const string ClipsPath = EnemyRoot + "Animations/Clips/";
        private const string FramesPath = EnemyRoot + "Animations/Frames/";
        private const float ClipRate = 12f;

        private static readonly string[] Directions = { "NorthEast", "NorthWest", "SouthEast", "SouthWest" };

        private static readonly (string Action, int Frames, int[] Trail)[] Clips =
        {
            ("Idle", 1, null),
            ("Attack", 6, new[] { -1, -1, 0, 1, 2, -1 }),
            ("AttackDash", 6, new[] { -1, -1, 0, 1, -1, -1 }),
            ("Hit", 2, null),
            ("Death", 5, null),
        };

        [Test]
        public void AnimationConfigCoversBothEnemyAttacksAndIsValid()
        {
            var config = AssetDatabase.LoadAssetAtPath<CombatAnimationConfig>(ConfigPath);
            Assert.That(config, Is.Not.Null);
            Assert.DoesNotThrow(() => CombatAnimationValidation.Validate(config));

            var shortAttack = AssetDatabase.LoadAssetAtPath<CombatActionProfileConfig>(ShortAttackPath);
            var dashAttack = AssetDatabase.LoadAssetAtPath<CombatActionProfileConfig>(DashAttackPath);
            Assert.That(config.TryGetClip(shortAttack.ActionId, out CombatAnimationClipData shortClip), Is.True);
            Assert.That(config.TryGetClip(dashAttack.ActionId, out CombatAnimationClipData dashClip), Is.True);
            Assert.That(shortClip.TotalFrames, Is.EqualTo(6));
            Assert.That(dashClip.TotalFrames, Is.EqualTo(6));
            Assert.That(config.ActionClips.Select(c => (c.ActionId, c.AnimatorClipIndex, c.PreparationFrames, c.ActiveFrames, c.RecoveryFrames)),
                Is.EqualTo(new[] { ((ushort)100, 1, 2, 2, 2), ((ushort)101, 2, 2, 2, 2) }));
            Assert.That(config.HitFrames, Is.EqualTo(2));
            Assert.That(config.DeathFrames, Is.EqualTo(5));
            Assert.That(config.DeathClipPortion, Is.EqualTo(0.75f));
        }

        [Test]
        public void DeathFramesLeaveTimeBeforeTheEnemyIsRemoved()
        {
            var config = AssetDatabase.LoadAssetAtPath<CombatAnimationConfig>(ConfigPath);
            var health = AssetDatabase.LoadAssetAtPath<CombatHealthConfig>(HealthPath);
            Assert.That(health.DeathSeconds * (1f - config.DeathClipPortion), Is.GreaterThanOrEqualTo(0.2f));
        }

        [Test]
        public void EnemyClipsHaveFrameKeysTrailBindingsAndNoEvents()
        {
            foreach ((string action, int frames, int[] trailFrames) in Clips)
            {
                foreach (string direction in Directions)
                {
                    string name = "Animation_Enemy_" + action + "_" + direction;
                    var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipsPath + name + ".anim");
                    Assert.That(clip, Is.Not.Null, name);
                    Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.False, name);
                    Assert.That(clip.events, Is.Empty, name);

                    EditorCurveBinding[] spriteBindings = AnimationUtility.GetObjectReferenceCurveBindings(clip);
                    EditorCurveBinding[] floatBindings = AnimationUtility.GetCurveBindings(clip);
                    EditorCurveBinding visualBinding = spriteBindings.Single(b => b.path == "");
                    Assert.That(visualBinding.propertyName, Is.EqualTo("m_Sprite"), name);
                    Assert.That(visualBinding.type, Is.EqualTo(typeof(SpriteRenderer)), name);
                    ObjectReferenceKeyframe[] visualKeys = AnimationUtility.GetObjectReferenceCurve(clip, visualBinding);
                    Assert.That(visualKeys, Has.Length.EqualTo(frames), name);
                    for (int frame = 0; frame < frames; frame++)
                    {
                        Assert.That(visualKeys[frame].value.name,
                            Is.EqualTo($"Sprite_Enemy_{action}_{direction}_{frame:D3}"), name);
                    }

                    if (trailFrames == null)
                    {
                        Assert.That(spriteBindings, Has.Length.EqualTo(1), name);
                        Assert.That(floatBindings, Is.Empty, name);
                        continue;
                    }

                    Assert.That(spriteBindings.Select(b => b.path), Is.EquivalentTo(new[] { "", "Trail" }), name);
                    Assert.That(floatBindings.Select(b => b.path + "/" + b.propertyName),
                        Is.EquivalentTo(new[] { "Trail/m_Enabled", "Trail/m_SortingOrder" }), name);
                    AnimationCurve enabled = AnimationUtility.GetEditorCurve(
                        clip, EditorCurveBinding.FloatCurve("Trail", typeof(SpriteRenderer), "m_Enabled"));
                    ObjectReferenceKeyframe[] trailKeys = AnimationUtility.GetObjectReferenceCurve(
                        clip, EditorCurveBinding.PPtrCurve("Trail", typeof(SpriteRenderer), "m_Sprite"));
                    for (int frame = 0; frame < frames; frame++)
                    {
                        bool visible = trailFrames[frame] >= 0;
                        Assert.That(enabled.Evaluate(frame / ClipRate + 0.001f), Is.EqualTo(visible ? 1f : 0f), $"{name} frame {frame}");
                        if (visible)
                        {
                            Assert.That(trailKeys[frame].value.name,
                                Is.EqualTo($"Sprite_Enemy_{action}Trail_{direction}_{trailFrames[frame]:D3}"), $"{name} frame {frame}");
                        }
                    }
                }
            }
        }

        [Test]
        public void EnemyFramesAreHalfResolutionSpritesWithCentrePivot()
        {
            int characterFrames = 0;
            int trailFrames = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { FramesPath }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string[] parts = System.IO.Path.GetFileNameWithoutExtension(path).Split('_');
                Assert.That(parts, Has.Length.EqualTo(5), path);
                Assert.That(parts[0] + "_" + parts[1], Is.EqualTo("Sprite_Enemy"), path);
                CollectionAssert.Contains(Directions, parts[3], path);
                bool trail = parts[2].EndsWith("Trail");
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Single), path);
                Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(trail ? 25f : 50f), path);
                Assert.That(importer.alphaIsTransparency, Is.True, path);
                Assert.That(importer.mipmapEnabled, Is.False, path);
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                Assert.That(settings.spriteAlignment, Is.EqualTo((int)SpriteAlignment.Center), path);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.That(texture.width, Is.EqualTo(512), path);
                Assert.That(texture.height, Is.EqualTo(512), path);
                if (trail) trailFrames++;
                else characterFrames++;
            }

            // Idle 4 + Attack 24 + AttackDash 24 + Hit 8 + Death 20 and the trails 12 + 8.
            Assert.That(characterFrames, Is.EqualTo(80));
            Assert.That(trailFrames, Is.EqualTo(20));
        }

        [Test]
        public void ControllerHasTimeDrivenStatesSelectedByEntityState()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            Assert.That(controller, Is.Not.Null);
            Assert.That(controller.parameters.Select(p => (p.name, p.type)), Is.EquivalentTo(new[]
            {
                ("EntityState", AnimatorControllerParameterType.Int),
                ("DirectionX", AnimatorControllerParameterType.Float),
                ("DirectionY", AnimatorControllerParameterType.Float),
                ("ActionTime", AnimatorControllerParameterType.Float),
            }));

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            Assert.That(machine.states.Select(s => s.state.name), Is.EquivalentTo(new[] { "Idle", "Attack", "Dash", "Hit", "Death" }));
            Assert.That(machine.defaultState.name, Is.EqualTo("Idle"));
            foreach (ChildAnimatorState child in machine.states)
            {
                AnimatorState state = child.state;
                bool timed = state.name != "Idle";
                Assert.That(state.timeParameterActive, Is.EqualTo(timed), state.name);
                if (timed) Assert.That(state.timeParameter, Is.EqualTo("ActionTime"), state.name);
                Assert.That(state.writeDefaultValues, Is.True, state.name);
                var tree = (BlendTree)state.motion;
                Assert.That(tree.blendType, Is.EqualTo(BlendTreeType.SimpleDirectional2D), state.name);
                Assert.That(tree.children, Has.Length.EqualTo(4), state.name);
            }

            AssertAny(machine, "Idle", AnimatorConditionMode.Less, 2);
            AssertAny(machine, "Dash", AnimatorConditionMode.Equals, 2);
            AssertAny(machine, "Death", AnimatorConditionMode.Equals, 3);
            AssertAny(machine, "Attack", AnimatorConditionMode.Equals, 4);
            AssertAny(machine, "Hit", AnimatorConditionMode.Equals, 5);
        }

        private static void AssertAny(AnimatorStateMachine machine, string destination, AnimatorConditionMode mode, int value)
        {
            AnimatorStateTransition transition = machine.anyStateTransitions.Single(t => t.destinationState.name == destination);
            Assert.That(transition.hasExitTime, Is.False, destination);
            Assert.That(transition.canTransitionToSelf, Is.False, destination);
            AnimatorCondition condition = transition.conditions.Single();
            Assert.That(condition.parameter, Is.EqualTo("EntityState"), destination);
            Assert.That(condition.mode, Is.EqualTo(mode), destination);
            Assert.That(condition.threshold, Is.EqualTo(value), destination);
        }
    }
}
