using System;
using System.Collections;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectCore.Template
{
    public sealed class CombatFrameRatePlayModeTests : BaseCombatSoloPlayModeTests
    {
        private const int PlayerHitstunTicks = 15;
        private const int ShortAttackTotalTicks = 42;

        [UnityTest]
        public IEnumerator SoloTimingsDoNotDependOnFrameRate()
        {
            yield return StartSolo();

            var results = new TimingResult[2];
            int[] frameRates = { Budgets.LowFrameRate, Budgets.UnlimitedFrameRate };

            for (int i = 0; i < frameRates.Length; i++)
            {
                Application.targetFrameRate = frameRates[i];
                var result = new TimingResult();
                yield return MeasureRates(frameRates[i], result);
                yield return MeasureHitstun(result);
                yield return MeasureEnemyAttack(result);
                results[i] = result;
                Debug.Log($"[CombatFrameRate] target {frameRates[i]}: actual {result.FramesPerSecond:F1} fps, " +
                          $"{result.TicksPerSecond:F2} ticks/s, hitstun timer {result.HitstunTimerTicks}, " +
                          $"hitstun state ticks {result.HitstunStateTicks}, attack ticks {result.AttackTicks}.");

                Assert.That(result.TicksPerSecond, Is.EqualTo(Budgets.SimulationTickRate)
                    .Within(Budgets.SimulationTickRateTolerance));
                Assert.That(result.HitstunTimerTicks, Is.EqualTo(PlayerHitstunTicks));
                Assert.That(result.HitstunStateTicks,
                    Is.InRange(PlayerHitstunTicks - 1, PlayerHitstunTicks + 1));
                Assert.That(result.CompiledAttackTicks, Is.EqualTo(ShortAttackTotalTicks));
                Assert.That(result.AttackTicks, Is.EqualTo(result.CompiledAttackTicks));
            }

            // An unlimited run that is not clearly faster proves nothing about frame-rate independence.
            if (results[1].FramesPerSecond < results[0].FramesPerSecond * 1.5f)
                Assert.Inconclusive($"Unlimited run reached {results[1].FramesPerSecond:F1} fps, " +
                                    $"not clearly above {results[0].FramesPerSecond:F1}.");

            Assert.That(results[1].HitstunStateTicks, Is.EqualTo(results[0].HitstunStateTicks));
            Assert.That(results[1].AttackTicks, Is.EqualTo(results[0].AttackTicks));
        }

        private IEnumerator MeasureRates(int targetFrameRate, TimingResult result)
        {
            yield return new WaitForSecondsRealtime(0.5f);

            float startTime = Time.realtimeSinceStartup;
            int startTick = Runner.Tick;
            int frames = 0;

            while (Time.realtimeSinceStartup - startTime < 2f)
            {
                yield return null;
                frames++;
            }

            float elapsed = Time.realtimeSinceStartup - startTime;
            result.FramesPerSecond = frames / elapsed;
            result.TicksPerSecond = (Runner.Tick - startTick) / elapsed;

            // Without the requested frame rate the comparison proves nothing.
            if (targetFrameRate > 0 &&
                Mathf.Abs(result.FramesPerSecond - targetFrameRate) > targetFrameRate * Budgets.FrameRateTolerance)
            {
                Assert.Inconclusive(
                    $"Requested {targetFrameRate} fps, the Editor ran at {result.FramesPerSecond:F1}.");
            }
        }

        private IEnumerator MeasureHitstun(TimingResult result)
        {
            PlayerNetworkEntityComponent player = FindPlayer();
            var hurtbox = player.GetComponentInChildren<CombatHurtboxComponent>();
            bool hit = false;
            bool finished = false;

            yield return RunTickSequence(() =>
            {
                if (!hit)
                {
                    if (!player.CombatHitReaction.ProtectionTimer.ExpiredOrNotRunning(Runner)) return;

                    Assert.That(hurtbox.TryApplyDamage(1), Is.True);
                    result.HitstunTimerTicks =
                        (player.CombatHitReaction.HitstunTimer.TargetTick ?? 0) - (int)Runner.Tick;
                    hit = true;
                    return;
                }

                if (player.CurrentState == PlayerEntityState.Hitstun)
                {
                    result.HitstunStateTicks++;
                }
                else if (result.HitstunStateTicks > 0)
                {
                    finished = true;
                }
            }, () => finished, 10f);
        }

        private IEnumerator MeasureEnemyAttack(TimingResult result)
        {
            var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
            Assert.That(spawner.SpawnEnemy(), Is.True);
            EnemyNetworkEntityComponent enemy = FindEnemies()[0];
            var machine = enemy.GetComponentInChildren<EnemyEntityStateMachine>();
            PlayerNetworkEntityComponent player = FindPlayer();
            bool placed = false;
            bool finished = false;

            yield return RunTickSequence(() =>
            {
                if (!placed)
                {
                    enemy.transform.position = player.transform.position + new Vector3(0.5f, 0f, 0f);
                    Physics2D.SyncTransforms();
                    placed = true;
                }

                if (enemy.CurrentEntityState == EnemyEntityState.Attack)
                {
                    result.AttackTicks++;

                    if (machine.TryGetRunningTimeline(out ActionTimingData timing, out _))
                    {
                        result.CompiledAttackTicks = timing.TotalTicks;
                    }
                }
                else if (result.AttackTicks > 0)
                {
                    finished = true;
                }
            }, () => finished, 10f);

            spawner.DespawnEnemies();
            yield return null;
        }

        private sealed class TimingResult
        {
            public float FramesPerSecond;
            public float TicksPerSecond;
            public int HitstunTimerTicks;
            public int HitstunStateTicks;
            public int CompiledAttackTicks;
            public int AttackTicks;
        }
    }
}
