using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>Player part of the FEAT-013 combat animation assets: config, clips, frames and controller.</summary>
    public sealed class PlayerCombatAnimationAssetTests
    {
        private const string PlayerRoot =
            "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Player/Assets/";
        private const string ConfigPath = PlayerRoot + "Configs/Config_TechnicalPrototype_Player_Animation.asset";
        private const string AttackSetPath = PlayerRoot + "Configs/Config_TechnicalPrototype_Player_AttackSet.asset";
        private const string ControllerPath = PlayerRoot + "Animations/AnimatorController_Player_Movement.controller";
        private const string ClipsPath = PlayerRoot + "Animations/Clips/";
        private const string FramesPath = PlayerRoot + "Animations/Frames/";
        private const float ClipRate = 12f;

        private static readonly string[] Directions = { "NorthEast", "NorthWest", "SouthEast", "SouthWest" };

        // Action, frames per clip (phase frames for attacks) and the trail frame index per clip frame (-1: hidden).
        private static readonly (string Action, int Frames, int[] Trail)[] Clips =
        {
            ("AttackSword", 6, new[] { -1, -1, 0, 1, 2, -1 }),
            ("AttackSpin", 8, new[] { -1, -1, 0, 1, 2, 3, 4, -1 }),
            ("AttackIce", 6, new[] { -1, -1, 0, 1, 2, -1 }),
            ("Hit", 2, null),
            ("Death", 5, null),
        };

        // Clips of Idle, Walk and Dodge that existed before FEAT-013; the controller must keep referencing them.
        private static readonly Dictionary<string, string[]> LegacyClipGuids = new()
        {
            ["Idle"] = new[]
            {
                "5c6a55d93d734154a8894d8212a703d7", "cf4e29daa7d9c3442839f1a7d026f86e",
                "4335ea963d2bc0e43858d71e42aafaa4", "bd8258df4b360b346b5d2fe747b6c46a",
            },
            ["Locomotion"] = new[]
            {
                "e529c7ee447896244b47f9d3e0f6d974", "59af5b283cfd6d748bc78020211be9ca",
                "517ab01c2d150d74ab479c7390a98d84", "82228b4dfc374d94ab4fafc66314483e",
            },
            ["Dodge"] = new[]
            {
                "b9648e6fea6f428468e669b3d915459e", "c1fa0f43fdc95c34fae9412cd051a1d1",
                "b292f7d19cdf5374192c0e44a370e921", "9236c0f004be9744090f842e811e6a56",
            },
        };

        [Test]
        public void AnimationConfigCoversEveryPlayerAttackAndIsValid()
        {
            var config = AssetDatabase.LoadAssetAtPath<CombatAnimationConfig>(ConfigPath);
            Assert.That(config, Is.Not.Null);
            Assert.DoesNotThrow(() => CombatAnimationValidation.Validate(config));

            var attackSet = AssetDatabase.LoadAssetAtPath<PlayerAttackSetConfig>(AttackSetPath);
            Assert.That(attackSet, Is.Not.Null);
            foreach (PlayerAttackSlotData slot in attackSet.Slots)
            {
                Assert.That(config.TryGetClip(slot.Profile.ActionId, out CombatAnimationClipData clip), Is.True,
                    "No animation clip data for ActionId " + slot.Profile.ActionId);
                Assert.That(clip.PreparationFrames, Is.GreaterThan(0));
            }

            Assert.That(config.ActionClips.Select(c => (c.ActionId, c.AnimatorClipIndex, c.PreparationFrames, c.ActiveFrames, c.RecoveryFrames)),
                Is.EqualTo(new[] { ((ushort)1, 1, 2, 2, 2), ((ushort)2, 2, 2, 4, 2), ((ushort)3, 3, 2, 2, 2) }));
            Assert.That(config.HitFrames, Is.EqualTo(2));
            Assert.That(config.DeathFrames, Is.EqualTo(5));
            Assert.That(config.DeathClipPortion, Is.EqualTo(0.75f));
        }

        [Test]
        public void ClipFrameCountsMatchTheConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<CombatAnimationConfig>(ConfigPath);
            int[] attackFrames = config.ActionClips.Select(c => c.TotalFrames).ToArray();
            Assert.That(attackFrames, Is.EqualTo(new[] { Clips[0].Frames, Clips[1].Frames, Clips[2].Frames }));
            Assert.That(config.HitFrames, Is.EqualTo(Clips[3].Frames));
            Assert.That(config.DeathFrames, Is.EqualTo(Clips[4].Frames));
        }

        [Test]
        public void PlayerCombatClipsHaveFrameKeysTrailBindingsAndNoEvents()
        {
            foreach ((string action, int frames, int[] trailFrames) in Clips)
            {
                foreach (string direction in Directions)
                {
                    string name = "Animation_Player_" + action + "_" + direction;
                    var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipsPath + name + ".anim");
                    Assert.That(clip, Is.Not.Null, name);
                    Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.False, name);
                    Assert.That(clip.events, Is.Empty, name);
                    Assert.That(clip.length, Is.EqualTo(frames / ClipRate).Within(0.001f),
                        name + ": frame f must own the normalized range [f / frames, (f + 1) / frames)");

                    EditorCurveBinding[] spriteBindings = AnimationUtility.GetObjectReferenceCurveBindings(clip);
                    EditorCurveBinding[] floatBindings = AnimationUtility.GetCurveBindings(clip);
                    EditorCurveBinding visualBinding = spriteBindings.Single(b => b.path == "");
                    Assert.That(visualBinding.propertyName, Is.EqualTo("m_Sprite"), name);
                    Assert.That(visualBinding.type, Is.EqualTo(typeof(SpriteRenderer)), name);
                    ObjectReferenceKeyframe[] visualKeys = AnimationUtility.GetObjectReferenceCurve(clip, visualBinding);
                    Assert.That(visualKeys, Has.Length.EqualTo(frames), name);
                    for (int frame = 0; frame < frames; frame++)
                    {
                        Assert.That(visualKeys[frame].time, Is.EqualTo(frame / ClipRate).Within(0.0001f), name);
                        Assert.That(visualKeys[frame].value.name,
                            Is.EqualTo($"Sprite_Player_{action}_{direction}_{frame:D3}"), name);
                    }

                    if (trailFrames == null)
                    {
                        Assert.That(spriteBindings, Has.Length.EqualTo(1), name);
                        Assert.That(floatBindings, Is.Empty, name);
                        continue;
                    }

                    // Only Visual and Trail are animated.
                    Assert.That(spriteBindings.Select(b => b.path), Is.EquivalentTo(new[] { "", "Trail" }), name);
                    Assert.That(
                        floatBindings.Select(b => b.path + "/" + b.propertyName),
                        Is.EquivalentTo(new[] { "Trail/m_Enabled", "Trail/m_SortingOrder" }), name);

                    AnimationCurve enabled = AnimationUtility.GetEditorCurve(
                        clip, EditorCurveBinding.FloatCurve("Trail", typeof(SpriteRenderer), "m_Enabled"));
                    AnimationCurve order = AnimationUtility.GetEditorCurve(
                        clip, EditorCurveBinding.FloatCurve("Trail", typeof(SpriteRenderer), "m_SortingOrder"));
                    bool south = direction.StartsWith("South");
                    Assert.That(order.Evaluate(0f), Is.EqualTo(south ? 11f : 9f), name + ": trail behind the body for the north directions");

                    ObjectReferenceKeyframe[] trailKeys = AnimationUtility.GetObjectReferenceCurve(
                        clip, EditorCurveBinding.PPtrCurve("Trail", typeof(SpriteRenderer), "m_Sprite"));
                    Assert.That(trailKeys, Has.Length.EqualTo(frames), name);
                    for (int frame = 0; frame < frames; frame++)
                    {
                        float time = frame / ClipRate;
                        bool trailVisible = trailFrames[frame] >= 0;
                        Assert.That(enabled.Evaluate(time + 0.001f), Is.EqualTo(trailVisible ? 1f : 0f), $"{name} frame {frame}");
                        if (trailVisible)
                        {
                            Assert.That(trailKeys[frame].value.name,
                                Is.EqualTo($"Sprite_Player_{action}Trail_{direction}_{trailFrames[frame]:D3}"), $"{name} frame {frame}");
                        }
                    }
                }
            }
        }

        [Test]
        public void CombatFramesAreHalfResolutionSpritesWithCentrePivot()
        {
            int characterFrames = 0;
            int trailFrames = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { FramesPath }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = System.IO.Path.GetFileNameWithoutExtension(path);
                string[] parts = file.Split('_');
                if (parts[2] == "Idle" || parts[2] == "Walk" || parts[2] == "Dodge")
                {
                    continue;
                }

                Assert.That(parts, Has.Length.EqualTo(5), path);
                Assert.That(parts[0] + "_" + parts[1], Is.EqualTo("Sprite_Player"), path);
                CollectionAssert.Contains(Directions, parts[3], path);
                Assert.That(parts[4], Has.Length.EqualTo(3), path);

                bool trail = parts[2].EndsWith("Trail");
                float expectedPpu = !trail ? 50f : parts[2] == "AttackIceTrail" ? 12.5f : 25f;
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite), path);
                Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Single), path);
                Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(expectedPpu), path);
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

            // Sword 24 + Spin 32 + Ice 24 + Hit 8 + Death 20 and the trails 12 + 20 + 12.
            Assert.That(characterFrames, Is.EqualTo(108));
            Assert.That(trailFrames, Is.EqualTo(44));
        }

        [Test]
        public void ControllerKeepsLegacyStatesAndAddsTimeDrivenCombatStates()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            Assert.That(controller, Is.Not.Null);
            Assert.That(AssetDatabase.AssetPathToGUID(ControllerPath), Is.EqualTo("f75c28a3a513ba741b2f273f8c17d970"));
            Assert.That(controller.parameters.Select(p => (p.name, p.type)), Is.EquivalentTo(new[]
            {
                ("MovementState", AnimatorControllerParameterType.Int),
                ("DirectionX", AnimatorControllerParameterType.Float),
                ("DirectionY", AnimatorControllerParameterType.Float),
                ("AttackClip", AnimatorControllerParameterType.Int),
                ("ActionTime", AnimatorControllerParameterType.Float),
            }));

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            foreach (KeyValuePair<string, string[]> legacy in LegacyClipGuids)
            {
                AnimatorState state = machine.states.Single(s => s.state.name == legacy.Key).state;
                Assert.That(state.timeParameterActive, Is.False, legacy.Key);
                var tree = (BlendTree)state.motion;
                Assert.That(
                    tree.children.Select(c => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(c.motion))),
                    Is.EquivalentTo(legacy.Value), legacy.Key + " must keep its original clips");
            }

            foreach (string action in new[] { "AttackSword", "AttackSpin", "AttackIce", "Hit", "Death" })
            {
                AnimatorState state = machine.states.Single(s => s.state.name == action).state;
                Assert.That(state.timeParameterActive, Is.True, action);
                Assert.That(state.timeParameter, Is.EqualTo("ActionTime"), action);
                Assert.That(state.writeDefaultValues, Is.True, action);
                var tree = (BlendTree)state.motion;
                Assert.That(tree.blendType, Is.EqualTo(BlendTreeType.SimpleDirectional2D), action);
                Assert.That(tree.blendParameter, Is.EqualTo("DirectionX"), action);
                Assert.That(tree.blendParameterY, Is.EqualTo("DirectionY"), action);
                Assert.That(tree.children, Has.Length.EqualTo(4), action);
                foreach (ChildMotion child in tree.children)
                {
                    string direction = child.position.y > 0
                        ? (child.position.x > 0 ? "NorthEast" : "NorthWest")
                        : (child.position.x > 0 ? "SouthEast" : "SouthWest");
                    Assert.That(child.motion.name, Is.EqualTo("Animation_Player_" + action + "_" + direction), action);
                }
            }

            // Any State transitions: no exit time, no blend, no self transition, selected by MovementState and AttackClip.
            AnimatorStateTransition[] anyTransitions = machine.anyStateTransitions;
            AssertAnyTransition(anyTransitions, "AttackSword", (3, 1));
            AssertAnyTransition(anyTransitions, "AttackSpin", (3, 2));
            AssertAnyTransition(anyTransitions, "AttackIce", (3, 3));
            AssertAnyTransition(anyTransitions, "Death", (4, -1));
            AssertAnyTransition(anyTransitions, "Hit", (5, -1));
            AssertAnyTransition(anyTransitions, "Idle", (0, -1));
            AssertAnyTransition(anyTransitions, "Locomotion", (1, -1));
            AssertAnyTransition(anyTransitions, "Dodge", (2, -1));
        }

        private static void AssertAnyTransition(
            AnimatorStateTransition[] transitions, string destination, (int movementState, int attackClip) values)
        {
            AnimatorStateTransition transition = transitions.Single(t => t.destinationState.name == destination);
            Assert.That(transition.hasExitTime, Is.False, destination);
            Assert.That(transition.canTransitionToSelf, Is.False, destination);
            AnimatorCondition movement = transition.conditions.Single(c => c.parameter == "MovementState");
            Assert.That(movement.mode, Is.EqualTo(AnimatorConditionMode.Equals), destination);
            Assert.That(movement.threshold, Is.EqualTo(values.movementState), destination);
            AnimatorCondition[] clipConditions = transition.conditions.Where(c => c.parameter == "AttackClip").ToArray();
            if (values.attackClip < 0)
            {
                Assert.That(clipConditions, Is.Empty, destination);
                return;
            }

            Assert.That(clipConditions, Has.Length.EqualTo(1), destination);
            Assert.That(clipConditions[0].threshold, Is.EqualTo(values.attackClip), destination);
        }
    }
}
