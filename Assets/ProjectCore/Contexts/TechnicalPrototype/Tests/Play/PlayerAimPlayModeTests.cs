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
            input.AimPoint = null;
            input.Move = new Vector2(1f, 1f).normalized;
            yield return WaitTicks(12);
            Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthEast),
                "the facing follows the movement until the attack");

            point = Position(player) + new Vector2(-4f, -1.5f);
            input.AimPoint = point;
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
            Vector2 firstPoint = Position(player) + new Vector2(-3f, -2f);
            Vector2 secondPoint = Position(player) + new Vector2(2f, 3f);
            input.AimPoint = firstPoint;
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
                    input.AimPoint = secondPoint;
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
            AssertAngle(firstDirection, firstPoint - Position(player));
            AssertAngle(secondDirection, secondPoint - Position(player));
            Assert.That(secondFacing, Is.EqualTo(PlayerFacingDirection.NorthEast));
        }

        [UnityTest]
        public IEnumerator SoloAimOnTheCharacterAttacksAlongTheFacing()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.Move = new Vector2(-1f, 1f).normalized;
            yield return WaitTicks(10);
            input.Move = Vector2.zero;
            yield return WaitTicks(3);
            Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.NorthWest));

            input.AimPoint = Position(player) + new Vector2(0.05f, 0f);
            yield return WaitTicks(3);
            var result = new AttackResult();
            yield return PerformAttack(player, input, result);

            AssertAngle(result.Direction, new Vector2(-1f, 1f));
            Assert.That(result.Facing, Is.EqualTo(PlayerFacingDirection.NorthWest));
        }

        private sealed class AttackResult
        {
            public Vector2 Direction;
            public Vector2 Origin;
            public PlayerFacingDirection Facing;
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
    }
}
