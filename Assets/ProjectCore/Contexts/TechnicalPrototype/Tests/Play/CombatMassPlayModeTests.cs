using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.Template;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class CombatMassPlayModeTests : BaseCombatSoloPlayModeTests
    {
        private const int EnemyAttackDamage = 5;

        [UnityTest]
        public IEnumerator SoloWaveSpawnsRequestedEnemies()
        {
            yield return StartSolo();

            IEnemySpawner enemies = Resolve<IEnemySpawner>();

            Assert.That(ExecuteCheat($"enemy_spawn_wave {Budgets.WaveCount} {Budgets.DashEveryNth}", out string output),
                Is.True, output);
            Assert.That(enemies.EnemyCount, Is.EqualTo(Budgets.WaveCount));
            Assert.That(FindEnemies().Count(IsDash), Is.EqualTo(Budgets.ExpectedDashCount));
            Assert.That(output, Is.EqualTo(
                $"Spawned enemies: {Budgets.WaveCount} (dash {Budgets.ExpectedDashCount})."));

            Assert.That(ExecuteCheat($"enemy_spawn_wave {EnemySpawnValidation.MaxWaveCount + 1}", out _), Is.False);
            Assert.That(enemies.EnemyCount, Is.EqualTo(Budgets.WaveCount));
        }

        [UnityTest]
        public IEnumerator SoloMassCombatKeepsHitAccounting()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            Assert.That(ExecuteCheat($"enemy_spawn_wave {Budgets.WaveCount} {Budgets.DashEveryNth}", out string output),
                Is.True, output);
            yield return null;
            float spawnFrameMilliseconds = Time.unscaledDeltaTime * 1000f;

            EnemyEntityStateMachine[] attackers = FindEnemies()
                .Select(enemy => enemy.GetComponentInChildren<EnemyEntityStateMachine>())
                .ToArray();
            Assert.That(attackers.Length, Is.EqualTo(Budgets.WaveCount));
            int maxHealth = player.GetComponentInChildren<CombatHealthComponent>().MaxHealth;
            int startTick = -1;
            int endTick = int.MaxValue;
            int startHealth = 0;
            uint startHitId = 0;
            uint lastHitId = 0;
            int restored = 0;
            int hitstunRun = 0;
            int maxHitstunRun = 0;
            int lastHitstunEntryTick = -1;
            int minHitstunSpacing = int.MaxValue;
            int hitstunEntries = 0;
            int maxHitsPerTick = 0;
            bool finished = false;

            var frameMilliseconds = new List<float>();
            var gcBytes = new List<long>();
            float warmupEnd = Time.realtimeSinceStartup + Budgets.WarmupSeconds;

            using ProfilerRecorder gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");

            yield return RunTickSequence(() =>
            {
                int now = (int)Runner.Tick.Raw;
                uint hitId = player.CombatHitReaction.ReceivedHitId;

                if (startTick < 0)
                {
                    startTick = now;
                    endTick = now + Mathf.CeilToInt(Budgets.SoloCombatSeconds * Runner.TickRate);
                    startHealth = player.Health;
                    startHitId = lastHitId = hitId;
                }

                Assert.That(player.IsDead, Is.False, "Life support must keep the player alive.");
                int hits = (int)(hitId - lastHitId);
                int active = attackers.Count(attacker => attacker.TryGetActiveAttack(out _));
                Assert.That(hits, Is.LessThanOrEqualTo(active), $"Tick {now}: more hits than attackers in Active.");
                Assert.That(startHealth - player.Health + restored,
                    Is.EqualTo(EnemyAttackDamage * (int)(hitId - startHitId)),
                    $"Tick {now}: lost health does not match the accepted hits.");
                maxHitsPerTick = Math.Max(maxHitsPerTick, hits);
                lastHitId = hitId;

                if (player.CurrentState == PlayerEntityState.Hitstun)
                {
                    if (hitstunRun == 0)
                    {
                        hitstunEntries++;

                        if (lastHitstunEntryTick >= 0)
                        {
                            minHitstunSpacing = Math.Min(minHitstunSpacing, now - lastHitstunEntryTick);
                        }

                        lastHitstunEntryTick = now;
                    }

                    hitstunRun++;
                    maxHitstunRun = Math.Max(maxHitstunRun, hitstunRun);
                }
                else
                {
                    hitstunRun = 0;
                }

                if (player.Health < Budgets.RestoreHealthBelow)
                {
                    restored += maxHealth - player.Health;
                    CombatHealthStateModel health = player.CombatHealth;
                    health.Health = maxHealth;
                    player.SetCombatHealth(health);
                }

                finished = now >= endTick;
            }, () => finished, Budgets.SoloCombatSeconds * 3f + 10f, () =>
            {
                if (Time.realtimeSinceStartup >= warmupEnd)
                {
                    frameMilliseconds.Add(Time.unscaledDeltaTime * 1000f);

                    if (gc.Valid)
                    {
                        gcBytes.Add(gc.LastValue);
                    }
                }
            });

            LogPerformance(spawnFrameMilliseconds, frameMilliseconds, gcBytes);
            Debug.Log($"[CombatMass] hits {lastHitId - startHitId}, restored hp {restored}, " +
                      $"max hits per tick {maxHitsPerTick}, hitstun entries {hitstunEntries}, " +
                      $"max hitstun ticks {maxHitstunRun}, min entry spacing {minHitstunSpacing}.");

            Assert.That(hitstunEntries, Is.GreaterThanOrEqualTo(2), "The mass did not press the player enough.");
            Assert.That(maxHitstunRun, Is.LessThanOrEqualTo(Budgets.MaxContinuousHitstunTicks));
            Assert.That(minHitstunSpacing, Is.GreaterThanOrEqualTo(Budgets.MinHitstunSpacingTicks));

            Assert.That(ExecuteCheat("match_digest", out string digest), Is.True, digest);
            Assert.That(digest, Is.EqualTo($"Match {MatchState.Waiting} | " +
                CombatDigestUtility.Format(CombatDigestUtility.Capture(Resolve<NetworkEntityRegistry>()))));
            StringAssert.Contains($"enemies {Budgets.WaveCount} (alive {Budgets.WaveCount}, dead 0)", digest);
            Debug.Log($"[CombatMass] {digest}");
        }

        private static bool ExecuteCheat(string command, out string output)
        {
            var result = Resolve<ICheatService>()
                .ExecuteAsync(command, CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            output = result.IsSuccess
                ? result.Value.Value?.ToString()
                : string.Join("; ", result.Errors.Select(error => error.ToString()));
            return result.IsSuccess;
        }

        private static bool IsDash(EnemyNetworkEntityComponent enemy) =>
            enemy.GetComponentInChildren<EnemyDashAbilityComponent>(true) != null;

        // Editor measurements are observations only (R-4, R-7); they never fail the test.
        private static void LogPerformance(float spawnFrame, List<float> frames, List<long> gcBytes)
        {
            Assert.That(frames, Is.Not.Empty);
            frames.Sort();
            gcBytes.Sort();
            string gcText = gcBytes.Count > 0
                ? $"GC per frame median {gcBytes[gcBytes.Count / 2]} B, max {gcBytes[gcBytes.Count - 1]} B " +
                  $"(attention {Budgets.GcMedianBytes} B)"
                : "GC unavailable";
            Debug.Log($"[CombatMass] spawn frame {spawnFrame:F1} ms (limit {Budgets.SpawnFrameMilliseconds}); " +
                      $"frames {frames.Count}: p50 {Percentile(frames, 0.5f):F1}, " +
                      $"p95 {Percentile(frames, 0.95f):F1} (attention {Budgets.FrameP95Milliseconds}), " +
                      $"p99 {Percentile(frames, 0.99f):F1} (attention {Budgets.FrameP99Milliseconds}), " +
                      $"max {frames[frames.Count - 1]:F1} ms (limit {Budgets.FreezeFrameMilliseconds}); " +
                      $"over limit {frames.Count(frame => frame > Budgets.FreezeFrameMilliseconds)}; {gcText}.");
        }

        private static float Percentile(List<float> sorted, float share) =>
            sorted[Mathf.Clamp(Mathf.CeilToInt(share * sorted.Count) - 1, 0, sorted.Count - 1)];
    }
}
