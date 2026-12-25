using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerAimPlayModeTests : BaseCombatSoloPlayModeTests
    {
        private const float MaxAngleDegrees = 0.5f;
        private const int SwordSlot = 0;
        private const int ThrustSlot = 2;
        private const float DodgeDistance = 1.6f;
        private const float DodgeDistanceTolerance = 0.05f;
        // West of the central tower: a full Dodge to the north-west, south-east or south-west meets no obstacle.
        private static readonly Vector2 OpenGround = new Vector2(-1.3f, -1.4f);

        [UnityTest]
        public IEnumerator SoloAttackTurnsToTheAimPointStandingAndWhileMovingAway()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();

            // Standing: the character spawns looking south-east and is aimed the opposite way.
            Vector2 point = Position(player) + new Vector2(-3f, 2f);
            input.AimPoint = point;
            yield return WaitTicks(3);
            yield return AttackAndCheck(player, input, point, PlayerFacingDirection.NorthWest);

            // Moving right and up while aiming left and down.
            point = Position(player) + new Vector2(-4f, -1.5f);
            input.AimPoint = point;
            input.Move = new Vector2(1f, 1f).normalized;
            yield return WaitTicks(12);
            Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.SouthWest),
                "the facing follows the aim, not the movement");

            yield return AttackAndCheck(player, input, point, PlayerFacingDirection.SouthWest);
        }

        [UnityTest]
        public IEnumerator SoloShortAndLongAttacksDamageOnlyTheAimedSide()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            EnemyNetworkEntityComponent left = SpawnEnemy();
            EnemyNetworkEntityComponent right = SpawnEnemy();

            // Aim left against the spawn facing first, then right, with the short and the long attack.
            foreach ((int slot, float side) in new[]
                     { (SwordSlot, -1f), (ThrustSlot, -1f), (SwordSlot, 1f), (ThrustSlot, 1f) })
            {
                bool placed = false;

                yield return RunTickSequence(() =>
                {
                    player.SetSelectedAttackIndex(slot);
                    Place(left, player, new Vector2(-0.7f, 0f));
                    Place(right, player, new Vector2(0.7f, 0f));
                    placed = true;
                }, () => placed, 6f);
                yield return WaitTicks(2);

                int leftBefore = left.Health;
                int rightBefore = right.Health;
                input.AimPoint = Position(player) + new Vector2(side * 3f, 0f);
                yield return PerformAttack(player, input, null);
                yield return WaitTicks(60);

                string context = $"slot {slot} side {side}";
                Assert.That(left.Health < leftBefore, Is.EqualTo(side < 0f), context);
                Assert.That(right.Health < rightBefore, Is.EqualTo(side > 0f), context);
            }
        }

        [UnityTest]
        public IEnumerator SoloAimMovedDuringTheAttackAppliesToTheChainedExecutionOnly()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            Vector2 origin = Position(player);
            input.AimPoint = origin + new Vector2(-3f, -2f);
            yield return ChainAndCheck(player, input,
                () => input.AimPoint = origin + new Vector2(2f, 3f), new Vector2(-3f, -2f), new Vector2(2f, 3f));
        }

        [UnityTest]
        public IEnumerator SoloStickMovedDuringTheAttackAppliesToTheChainedExecutionOnly()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.AttackDevice = LocalInputDeviceKind.Gamepad;
            input.AimStick = new Vector2(-0.6f, -0.4f);
            yield return ChainAndCheck(player, input,
                () => input.AimStick = new Vector2(0.4f, 0.6f), new Vector2(-3f, -2f), new Vector2(2f, 3f));
        }

        [UnityTest]
        public IEnumerator SoloAimOnTheCharacterAttacksAlongTheFacing()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.AimPoint = Position(player) + new Vector2(-3f, 3f);
            yield return WaitTicks(3);
            Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));

            input.AimPoint = Position(player) + new Vector2(0.05f, 0f);
            yield return WaitTicks(3);
            var result = new AttackResult();
            yield return PerformAttack(player, input, result);

            AssertAngle(result.Direction, new Vector2(-1f, 1f));
            Assert.That(result.Facing, Is.EqualTo(PlayerFacingDirection.NorthWest));
        }

        [UnityTest]
        public IEnumerator SoloGamepadAttackFollowsTheStickAndKeepsItsLastDirectionAfterRelease()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.AttackDevice = LocalInputDeviceKind.Gamepad;
            input.Move = new Vector2(1f, -1f).normalized;
            input.AimStick = new Vector2(-0.4f, 0.2f);
            yield return WaitTicks(6);

            var result = new AttackResult();
            yield return PerformAttack(player, input, result);
            AssertAngle(result.Direction, new Vector2(-2f, 1f));
            Assert.That(result.Facing, Is.EqualTo(PlayerFacingDirection.NorthWest));

            input.AimStick = Vector2.zero;
            input.Move = new Vector2(1f, -1f).normalized;
            yield return WaitTicks(12);
            Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest),
                "the released stick keeps the facing while walking away from it");

            yield return PerformAttack(player, input, result);
            AssertAngle(result.Direction, new Vector2(-2f, 1f));
            Assert.That(result.Facing, Is.EqualTo(PlayerFacingDirection.NorthWest));
        }

        [UnityTest]
        public IEnumerator SoloStickMovedWhileTheMouseAttacksIsRememberedForTheGamepad()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            Vector2 point = Position(player) + new Vector2(3f, 1f);
            input.AimPoint = point;
            input.AimStick = new Vector2(-0.5f, -0.5f);
            yield return WaitTicks(3);
            yield return AttackAndCheck(player, input, point, PlayerFacingDirection.NorthEast);

            input.AimStick = Vector2.zero;
            input.AttackDevice = LocalInputDeviceKind.Gamepad;
            yield return WaitTicks(3);

            var result = new AttackResult();
            yield return PerformAttack(player, input, result);
            AssertAngle(result.Direction, new Vector2(-1f, -1f));
            Assert.That(result.Facing, Is.EqualTo(PlayerFacingDirection.SouthWest));
        }

        [UnityTest]
        public IEnumerator SoloUntouchedStickGivesOneUnitDirectionUntilItIsDeflected()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.AttackDevice = LocalInputDeviceKind.Gamepad;
            input.Move = Vector2.right;
            yield return WaitTicks(6);

            var first = new AttackResult();
            yield return PerformAttack(player, input, first);
            Assert.That(player.LatestAim.Kind, Is.EqualTo(PlayerAimKind.Direction));
            Assert.That(player.LatestAim.Value.magnitude, Is.EqualTo(1f).Within(0.001f));
            Assert.That(first.Direction.magnitude, Is.EqualTo(1f).Within(0.001f));
            AssertAngle(first.Direction, player.LatestAim.Value);

            input.Move = Vector2.left;
            yield return WaitTicks(12);
            var second = new AttackResult();
            yield return PerformAttack(player, input, second);
            AssertAngle(second.Direction, first.Direction);

            input.AimStick = Vector2.up;
            yield return WaitTicks(3);
            yield return PerformAttack(player, input, second);
            AssertAngle(second.Direction, Vector2.up);
        }

        [UnityTest]
        public IEnumerator SoloWalkingInFourDirectionsFacesTheAimOnTheOppositeSide()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();

            foreach (Vector2 way in new[]
                     { new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(-1f, -1f), new Vector2(1f, -1f) })
            {
                Vector2 start = Position(player);
                input.AimPoint = start - way * 3f;
                input.Move = way.normalized;
                yield return WaitTicks(12);

                Assert.That(player.FacingDirection,
                    Is.EqualTo(PlayerFacingDirectionUtility.FromVector(-way, default, 0f)), way.ToString());
                Assert.That(Vector2.Dot(Position(player) - start, way.normalized), Is.GreaterThan(0.2f),
                    way.ToString());
            }
        }

        [UnityTest]
        public IEnumerator SoloRightStickTurnsTheWalkingCharacterAndKeepsItsLastDirection()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.LookDevice = LocalInputDeviceKind.Gamepad;
            input.Move = Vector2.right;
            input.AimStick = new Vector2(-0.5f, 0.5f);
            yield return WaitTicks(8);
            Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));

            input.AimStick = Vector2.zero;
            input.Move = Vector2.down;
            yield return WaitTicks(8);
            Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));
            AssertAngle(player.LatestLookAim.Value, new Vector2(-1f, 1f));

            input.Move = Vector2.left;
            input.AimStick = new Vector2(0.5f, -0.5f);
            yield return WaitTicks(8);
            Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.SouthEast));
        }

        [UnityTest]
        public IEnumerator SoloUntouchedStickFacesOneUnitDirectionWhileWalking()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.LookDevice = LocalInputDeviceKind.Gamepad;
            input.Move = Vector2.right;
            yield return WaitTicks(8);

            PlayerAimStateModel first = player.LatestLookAim;
            PlayerFacingDirection facing = player.FacingDirection;
            Assert.That(first.Kind, Is.EqualTo(PlayerAimKind.Direction));
            Assert.That(first.Value.magnitude, Is.EqualTo(1f).Within(0.001f));
            Assert.That(PlayerAimUtility.ResolveFacing(first, Position(player), facing), Is.EqualTo(facing));

            input.Move = Vector2.left;
            yield return WaitTicks(8);
            Assert.That(player.LatestLookAim.Value, Is.EqualTo(first.Value));
            Assert.That(player.FacingDirection, Is.EqualTo(facing));
        }

        [UnityTest]
        public IEnumerator SoloBufferedMouseAttackKeepsItsAimWhileTheGamepadTurnsTheCharacter()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            Vector2 point = Position(player) + new Vector2(3f, 2f);
            input.AimPoint = point;
            input.AttackDevice = LocalInputDeviceKind.KeyboardMouse;
            yield return WaitTicks(3);

            uint firstExecution = 0;
            var second = new AttackResult();
            PlayerFacingDirection facingAfter = default;
            int ticksAfter = 0;
            bool started = false;
            bool chained = false;
            input.Attack = true;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState != PlayerEntityState.Attack)
                {
                    if (started && ++ticksAfter == 2)
                    {
                        facingAfter = player.FacingDirection;
                    }

                    return;
                }

                if (!started)
                {
                    started = true;
                    firstExecution = player.CombatAction.ExecutionId;
                    input.Attack = false;
                    input.LookDevice = LocalInputDeviceKind.Gamepad;
                    input.AimStick = new Vector2(-0.5f, -0.5f);
                }

                if (player.CombatAction.ExecutionId == firstExecution)
                {
                    int remaining = player.StateTimerRemainingTicks;
                    input.Attack = remaining >= 4 && remaining <= 8;
                }
                else if (!chained)
                {
                    chained = true;
                    input.Attack = false;
                    second.Direction = player.CombatAction.Direction;
                    second.Origin = Position(player);
                    second.Facing = player.FacingDirection;
                }
            }, () => ticksAfter >= 2, 8f);

            Assert.That(chained, Is.True, "the buffered attack ran");
            AssertAngle(second.Direction, point - second.Origin);
            Assert.That(second.Facing, Is.EqualTo(PlayerFacingDirection.NorthEast));
            Assert.That(facingAfter, Is.EqualTo(PlayerFacingDirection.SouthWest));
        }

        [UnityTest]
        public IEnumerator SoloDodgeGoesToTheAimPointStandingAndAgainstTheMovement()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            yield return PlaceAt(player, OpenGround);
            Vector2 point = Position(player) + new Vector2(-3f, 2f);
            input.AimPoint = point;
            yield return WaitTicks(3);
            var result = new DodgeResult();
            yield return PerformDodge(player, input, result);
            AssertDodge(result, point - result.Origin, PlayerFacingDirection.NorthWest);

            // Walking north-west while aiming back to the south-east.
            point = Position(player) + new Vector2(3f, -1f);
            input.AimPoint = point;
            input.Move = new Vector2(-1f, 1f).normalized;
            yield return WaitTicks(6);
            yield return PerformDodge(player, input, result);
            AssertDodge(result, point - result.Origin, PlayerFacingDirection.SouthEast);
        }

        [UnityTest]
        public IEnumerator SoloGamepadDodgeFollowsTheRightStickItsLastAndItsFirstDirection()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.LookDevice = LocalInputDeviceKind.Gamepad;
            yield return PlaceAt(player, OpenGround);

            // The random direction of the untouched stick may lead into a wall, so only it is checked.
            var result = new DodgeResult();
            yield return PerformDodge(player, input, result);
            Assert.That(result.Direction.magnitude, Is.EqualTo(1f).Within(0.001f));
            AssertAngle(result.Direction, player.LatestLookAim.Value);

            yield return PlaceAt(player, OpenGround);
            input.AimStick = new Vector2(-0.5f, 0.3f);
            yield return WaitTicks(3);
            yield return PerformDodge(player, input, result);
            AssertDodge(result, new Vector2(-5f, 3f), PlayerFacingDirection.NorthWest);

            yield return PlaceAt(player, OpenGround);
            input.AimStick = Vector2.zero;
            input.Move = Vector2.right;
            yield return WaitTicks(3);
            yield return PerformDodge(player, input, result);
            AssertDodge(result, new Vector2(-5f, 3f), PlayerFacingDirection.NorthWest);
        }

        [UnityTest]
        public IEnumerator SoloAimAndMovementChangedDuringTheDodgeApplyAfterIt()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            yield return PlaceAt(player, OpenGround);
            Vector2 start = Position(player);
            Vector2 point = start + new Vector2(-3f, 2f);
            input.AimPoint = point;
            yield return WaitTicks(3);

            var result = new DodgeResult();
            yield return PerformDodge(player, input, result, () =>
            {
                input.AimPoint = start + new Vector2(3f, -2f);
                input.Move = new Vector2(1f, -1f).normalized;
                Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));
            });

            AssertDodge(result, point - result.Origin, PlayerFacingDirection.NorthWest);
            Assert.That(result.FacingAfter, Is.EqualTo(PlayerFacingDirection.SouthEast));
        }

        [UnityTest]
        public IEnumerator SoloStandingDodgeBufferedInTheAttackTakesTheAimOfItsStart()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            yield return PlaceAt(player, OpenGround);
            Vector2 start = Position(player);
            input.AimPoint = start + new Vector2(3f, 2f);
            yield return WaitTicks(3);

            Vector2 point = start + new Vector2(-3f, -1f);
            var result = new DodgeResult();
            bool attacked = false;
            bool pressed = false;
            bool finished = false;
            input.Attack = true;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState == PlayerEntityState.Attack)
                {
                    attacked = true;
                    input.Attack = false;
                    // The sword window opens with 9 ticks left; the press lives 9 ticks.
                    int remaining = player.StateTimerRemainingTicks;
                    input.Dodge = !pressed && remaining <= 14;
                    pressed |= input.Dodge;

                    if (remaining <= 12)
                    {
                        input.AimPoint = point;
                    }
                }
                else if (player.CurrentState == PlayerEntityState.Dodge)
                {
                    result.Record(player);
                }
                else if (attacked)
                {
                    finished = true;
                }
            }, () => finished, 8f);

            Assert.That(pressed, Is.True);
            Assert.That(result.Ticks, Is.GreaterThan(0), "the buffered Dodge ran");
            AssertDodge(result, point - result.Origin, PlayerFacingDirection.SouthWest);
        }

        /// <summary>One Dodge press; lasts until the second tick after the Dodge.</summary>
        private IEnumerator PerformDodge(
            PlayerNetworkEntityComponent player,
            ScriptedPlayerInputReader input,
            DodgeResult result,
            Action duringDodge = null)
        {
            int ticksAfter = 0;
            result.Ticks = 0;
            input.Dodge = true;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState == PlayerEntityState.Dodge)
                {
                    input.Dodge = false;
                    result.Record(player);
                    duringDodge?.Invoke();
                }
                else if (result.Ticks > 0 && ++ticksAfter == 2)
                {
                    result.FacingAfter = player.FacingDirection;
                }
            }, () => ticksAfter >= 2, 8f);

            input.Move = Vector2.zero;
        }

        private IEnumerator PlaceAt(PlayerNetworkEntityComponent player, Vector2 position)
        {
            bool placed = false;

            yield return RunTickSequence(() =>
            {
                player.transform.position = position;
                Physics2D.SyncTransforms();
                placed = true;
            }, () => placed, 6f);
            yield return WaitTicks(3);
        }

        private static void AssertDodge(DodgeResult result, Vector2 expected, PlayerFacingDirection facing)
        {
            AssertAngle(result.Direction, expected);
            Vector2 path = result.End - result.Origin;
            Assert.That(path.magnitude, Is.EqualTo(DodgeDistance).Within(DodgeDistanceTolerance));
            AssertAngle(path, result.Direction);
            Assert.That(result.Facing, Is.EqualTo(facing));
        }

        private IEnumerator AttackAndCheck(
            PlayerNetworkEntityComponent player,
            ScriptedPlayerInputReader input,
            Vector2 point,
            PlayerFacingDirection facing)
        {
            var result = new AttackResult();
            yield return PerformAttack(player, input, result);

            AssertAngle(result.Direction, point - result.Origin);
            Assert.That(result.Facing, Is.EqualTo(facing));
        }

        /// <summary>Two chained sword attacks south-west and north-east; the aim changes during the first.</summary>
        private IEnumerator ChainAndCheck(
            PlayerNetworkEntityComponent player,
            ScriptedPlayerInputReader input,
            Action changeAim,
            Vector2 firstAim,
            Vector2 secondAim)
        {
            yield return WaitTicks(3);

            uint firstExecution = 0;
            Vector2 firstDirection = default;
            Vector2 secondDirection = default;
            PlayerFacingDirection secondFacing = default;
            int firstTicks = 0;
            bool started = false;
            bool chained = false;
            bool finished = false;
            input.Attack = true;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState != PlayerEntityState.Attack)
                {
                    finished = started;
                    return;
                }

                if (!started)
                {
                    started = true;
                    firstExecution = player.CombatAction.ExecutionId;
                    firstDirection = player.CombatAction.Direction;
                    input.Attack = false;
                    changeAim();
                }

                if (player.CombatAction.ExecutionId == firstExecution)
                {
                    firstTicks++;
                    Assert.That(player.CombatAction.Direction, Is.EqualTo(firstDirection));
                    Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.SouthWest));
                    // Sword window: elapsed ticks 27..32 of 36, i.e. 4..9 remain.
                    int remaining = player.StateTimerRemainingTicks;
                    input.Attack = remaining >= 4 && remaining <= 8;
                }
                else if (!chained)
                {
                    chained = true;
                    input.Attack = false;
                    secondDirection = player.CombatAction.Direction;
                    secondFacing = player.FacingDirection;
                }
            }, () => finished, 8f);

            Assert.That(chained, Is.True, "the chained execution ran");
            Assert.That(firstTicks, Is.GreaterThan(20));
            AssertAngle(firstDirection, firstAim);
            AssertAngle(secondDirection, secondAim);
            Assert.That(secondFacing, Is.EqualTo(PlayerFacingDirection.NorthEast));
        }

        /// <summary>One attack press; the result is read on the first tick of the attack.</summary>
        private IEnumerator PerformAttack(
            PlayerNetworkEntityComponent player,
            ScriptedPlayerInputReader input,
            AttackResult result)
        {
            bool started = false;
            bool finished = false;
            input.Attack = true;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState != PlayerEntityState.Attack)
                {
                    finished = started;
                    return;
                }

                if (!started && result != null)
                {
                    result.Direction = player.CombatAction.Direction;
                    result.Origin = Position(player);
                    result.Facing = player.FacingDirection;
                }

                started = true;
                input.Attack = false;
                input.Move = Vector2.zero;
            }, () => finished, 8f);
        }

        private IEnumerator WaitTicks(int count)
        {
            int ticks = 0;
            yield return RunTickSequence(() => ticks++, () => ticks >= count, 6f);
        }

        private static Vector2 Position(PlayerNetworkEntityComponent player) => player.transform.position;

        private static void AssertAngle(Vector2 direction, Vector2 expected)
        {
            Assert.That(Vector2.Angle(direction, expected), Is.LessThanOrEqualTo(MaxAngleDegrees),
                $"direction {direction:F4}, expected {expected.normalized:F4}");
        }

        private static void Place(
            EnemyNetworkEntityComponent enemy,
            PlayerNetworkEntityComponent player,
            Vector2 offset)
        {
            enemy.GetComponent<IEnemyBehaviourStateMutator>().ChangeState(EnemyBehaviourStateType.Disabled);
            enemy.transform.position = player.transform.position + (Vector3)offset;
            Physics2D.SyncTransforms();
        }

        private static ScriptedPlayerInputReader UseScriptedInput()
        {
            var reader = new ScriptedPlayerInputReader();
            typeof(PlayerNetworkInputComponent)
                .GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(Object.FindFirstObjectByType<PlayerNetworkInputComponent>(), reader);
            return reader;
        }

        private static EnemyNetworkEntityComponent SpawnEnemy()
        {
            var spawn = Object.FindFirstObjectByType<EnemySpawnComponent>();
            var registry = Resolve<NetworkEntityRegistry>();
            HashSet<NetworkEntityIdData> known = registry.GetByType(EnemyNetworkEntityConstants.Enemy)
                .Select(enemy => enemy.EntityId)
                .ToHashSet();

            Assert.That(spawn.SpawnEnemy(), Is.True);

            return registry.GetByType(EnemyNetworkEntityConstants.Enemy)
                .OfType<EnemyNetworkEntityComponent>()
                .Single(enemy => !known.Contains(enemy.EntityId));
        }

        private sealed class DodgeResult
        {
            public int Ticks;
            public Vector2 Origin;
            public Vector2 End;
            public Vector2 Direction;
            public PlayerFacingDirection Facing;
            public PlayerFacingDirection FacingAfter;

            /// <summary>Called on every Dodge tick: the first one fixes the values the Dodge must keep.</summary>
            public void Record(PlayerNetworkEntityComponent player)
            {
                if (Ticks++ == 0)
                {
                    Origin = player.transform.position;
                    Direction = player.DodgeDirection;
                    Facing = player.FacingDirection;
                }

                Assert.That(player.DodgeDirection, Is.EqualTo(Direction));
                Assert.That(player.FacingDirection, Is.EqualTo(Facing));
                End = player.transform.position;
            }
        }

        private sealed class AttackResult
        {
            public Vector2 Direction;
            public Vector2 Origin;
            public PlayerFacingDirection Facing;
        }
    }
}
