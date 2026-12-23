using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Fusion;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.Template;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Zenject;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>
    /// Enemy part of the FEAT-013 combat animation checks (Solo). The frame shown is read from the SpriteRenderer of
    /// Visual and Trail after every rendered frame. Written with the enemy step; run at milestone verification.
    /// </summary>
    public sealed class EnemyCombatAnimationPlayModeTests
    {
        private const float DashStartDistance = 3.4f;

        private NetworkRunner _runner;
        private ForwardTickDriver _tickDriver;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            StopTickDriver();

            if (_runner != null && _runner.IsRunning)
            {
                var shutdown = _runner.Shutdown();

                while (!shutdown.IsCompleted)
                {
                    yield return null;
                }
            }

            _runner = null;
        }

        [UnityTest]
        public IEnumerator SoloEnemyDeathPlaysFramesInOrderAndShowsTheLastFrameBeforeRemoval()
        {
            yield return StartSolo();

            EnemyNetworkEntityComponent enemy = SpawnEnemy(false);
            var hurtbox = enemy.GetComponent<CombatHurtboxComponent>();
            SpriteRenderer visual = enemy.transform.Find("Visual").GetComponent<SpriteRenderer>();
            bool killed = false;

            yield return RunTickSequence(() =>
            {
                enemy.ChangeState(EnemyBehaviourStateType.Disabled);

                if (!killed)
                {
                    killed = true;
                    Assert.That(hurtbox.TryApplyDamage(byte.MaxValue), Is.True);
                }
            }, () => killed && enemy.IsDead);

            var frames = new List<int>();
            var attackSprites = 0;
            float lastFrameSince = -1f;
            float removedAt = -1f;
            float deadline = Time.realtimeSinceStartup + 3f;

            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;

                if (enemy == null)
                {
                    removedAt = Time.realtimeSinceStartup;
                    break;
                }

                string sprite = visual.sprite != null ? visual.sprite.name : "";
                if (sprite.StartsWith("Sprite_Enemy_Death_"))
                {
                    int frame = int.Parse(sprite.Substring(sprite.Length - 3));
                    frames.Add(frame);
                    if (frame == 4 && lastFrameSince < 0f) lastFrameSince = Time.realtimeSinceStartup;
                }
                else if (sprite.Contains("_Attack"))
                {
                    attackSprites++;
                }
            }

            Assert.That(removedAt, Is.GreaterThan(0f), "The enemy must be removed after its death timer.");
            Assert.That(frames, Is.Not.Empty);
            Assert.That(frames, Is.Ordered, "Death frames must not go backwards.");
            Assert.That(frames.Last(), Is.EqualTo(4));
            Assert.That(removedAt - lastFrameSince, Is.GreaterThanOrEqualTo(0.2f), "The last frame must be visible before removal.");
            Assert.That(attackSprites, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SoloHitStartsTheReactionClockAndReturnsToIdleAndAgainRestartsIt()
        {
            yield return StartSolo();

            EnemyNetworkEntityComponent enemy = SpawnEnemy(false);
            var hurtbox = enemy.GetComponent<CombatHurtboxComponent>();
            SpriteRenderer visual = enemy.transform.Find("Visual").GetComponent<SpriteRenderer>();
            var hitFirstFrames = new List<int>();

            for (int hit = 0; hit < 2; hit++)
            {
                bool applied = false;
                var frames = new List<int>();
                float deadline = Time.realtimeSinceStartup + 4f;

                yield return RunTickSequence(() =>
                {
                    enemy.ChangeState(EnemyBehaviourStateType.Disabled);

                    if (!applied && enemy.CurrentEntityState == EnemyEntityState.Idle)
                    {
                        applied = true;
                        Assert.That(hurtbox.TryApplyDamage(1), Is.True);
                    }
                }, () => applied);

                while (Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    string sprite = visual.sprite != null ? visual.sprite.name : "";
                    if (sprite.StartsWith("Sprite_Enemy_Hit_")) frames.Add(int.Parse(sprite.Substring(sprite.Length - 3)));
                    else if (frames.Count > 0 && sprite.StartsWith("Sprite_Enemy_Idle_")) break;
                }

                Assert.That(frames, Is.Not.Empty, "Hit " + hit);
                Assert.That(frames, Is.Ordered);
                hitFirstFrames.Add(frames.First());
                Assert.That(visual.sprite.name, Does.StartWith("Sprite_Enemy_Idle_"), "Back to Idle after the stun.");
                yield return new WaitForSeconds(0.6f);
            }

            Assert.That(hitFirstFrames, Is.EqualTo(new[] { 0, 0 }), "Every reaction clip starts from frame 000.");
        }

        [UnityTest]
        public IEnumerator SoloDashEnemyShowsDashFramesWithTrailAndFacesTheDashDirection()
        {
            yield return StartSolo();

            EnemyNetworkEntityComponent enemy = SpawnEnemy(true);
            Transform visualTransform = enemy.transform.Find("Visual");
            SpriteRenderer visual = visualTransform.GetComponent<SpriteRenderer>();
            SpriteRenderer trail = visualTransform.Find("Trail").GetComponent<SpriteRenderer>();
            var presenter = visualTransform.GetComponent<EnemyAnimatorComponent>();
            var frames = new List<int>();
            var activeTrail = new List<bool>();
            bool sawTrail = false;
            bool wasDashing = false;
            var trace = new List<string>();
            PlaceOnFreeLine(enemy.transform, FindPlayer().transform, DashStartDistance);
            float deadline = Time.realtimeSinceStartup + 20f;

            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                bool dashing = enemy.CurrentEntityState == EnemyEntityState.Dash;

                if (dashing)
                {
                    wasDashing = true;
                    string sprite = visual.sprite.name;
                    trace.Add($"{sprite.Substring(sprite.Length - 3)}/{Time.unscaledDeltaTime * 1000f:F0}ms/{enemy.ActionRemainingTicks}");
                    if (sprite.Contains("_AttackDash_"))
                    {
                        frames.Add(int.Parse(sprite.Substring(sprite.Length - 3)));
                        sawTrail |= trail.enabled && trail.sprite.name.Contains("_AttackDashTrail_");
                        // The trail belongs to the Active frames of the clip only (2/2/2), not to the whole dash.
                        int frame = frames[frames.Count - 1];
                        activeTrail.Add(trail.enabled == (frame >= 2 && frame <= 3));
                        Vector2 facing = presenter.FacingDirection;
                        string expected = (facing.y > 0f ? "North" : "South") + (facing.x > 0f ? "East" : "West");
                        Assert.That(sprite, Does.Contain("_" + expected + "_"), "The dash is shown in its direction.");
                    }
                }
                else if (wasDashing)
                {
                    break;
                }
            }

            Assert.That(wasDashing, Is.True, "The dash enemy must dash at the player.");
            Assert.That(frames, Is.Ordered);
            Assert.That(frames.Distinct().OrderBy(n => n), Is.EqualTo(Enumerable.Range(0, 6)),
                "Sprite, frame time and remaining ticks: " + string.Join(" ", trace));
            Assert.That(sawTrail, Is.True, "Speed lines are shown during the flight.");
            Assert.That(activeTrail, Is.All.True, "Speed lines are shown on the Active frames only.");
        }

        /// <summary>Puts the dash enemy at dash range from the player where no geometry blocks the straight line.</summary>
        private static void PlaceOnFreeLine(Transform enemy, Transform player, float distance)
        {
            for (int angle = 0; angle < 360; angle += 15)
            {
                var direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                Vector2 candidate = (Vector2)player.position + direction * distance;
                bool IsGeometry(Collider2D collider) => collider != null && !collider.isTrigger
                    && !collider.transform.IsChildOf(player) && !collider.transform.IsChildOf(enemy);

                if (Physics2D.OverlapCircleAll(candidate, 0.5f).Any(IsGeometry)
                    || Physics2D.CircleCastAll(candidate, 0.3f, -direction, distance).Any(hit => IsGeometry(hit.collider)))
                {
                    continue;
                }

                enemy.position = candidate;
                Physics2D.SyncTransforms();
                return;
            }

            Assert.Fail("No free line for the dash around the player.");
        }

        private static PlayerNetworkEntityComponent FindPlayer()
        {
            return (PlayerNetworkEntityComponent)Resolve<NetworkEntityRegistry>()
                .GetByType(PlayerNetworkEntityConstants.Player).Single();
        }

        private static T Resolve<T>()
        {
            return Object.FindFirstObjectByType<SceneContext>().Container.Resolve<T>();
        }

        private static EnemyNetworkEntityComponent SpawnEnemy(bool dash)
        {
            var spawn = Object.FindFirstObjectByType<EnemySpawnComponent>();
            var registry = Resolve<NetworkEntityRegistry>();
            HashSet<NetworkEntityIdData> known = registry.GetByType(EnemyNetworkEntityConstants.Enemy)
                .Select(enemy => enemy.EntityId)
                .ToHashSet();

            Assert.That(dash ? spawn.SpawnDashEnemy() : spawn.SpawnEnemy(), Is.True);

            return registry.GetByType(EnemyNetworkEntityConstants.Enemy)
                .OfType<EnemyNetworkEntityComponent>()
                .Single(enemy => !known.Contains(enemy.EntityId));
        }

        private IEnumerator RunTickSequence(Action work, Func<bool> complete, float timeoutSeconds = 6f)
        {
            Assert.That(_tickDriver, Is.Null);
            _tickDriver = new GameObject("Enemy combat animation forward tick driver").AddComponent<ForwardTickDriver>();
            _tickDriver.Work = () =>
            {
                if (!complete())
                {
                    work();
                }
            };
            _runner.AddGlobal(_tickDriver);
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (!complete() && _tickDriver.Error == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(_tickDriver.Error, Is.Null, _tickDriver.Error?.ToString());
            Assert.That(complete(), Is.True, "Tick-driven scenario timed out.");
            StopTickDriver();
        }

        private void StopTickDriver()
        {
            if (_tickDriver == null)
            {
                return;
            }

            if (_runner != null && _runner.IsRunning)
            {
                _runner.RemoveGlobal(_tickDriver);
            }

            if (_tickDriver != null)
            {
                Object.Destroy(_tickDriver.gameObject);
            }

            _tickDriver = null;
        }

        public sealed class ForwardTickDriver : SimulationBehaviour, IAfterTick
        {
            public Action Work;
            public Exception Error;

            public void AfterTick()
            {
                if (Error != null || !Runner.IsForward || !Runner.IsServer)
                {
                    return;
                }

                try
                {
                    Work?.Invoke();
                }
                catch (Exception error)
                {
                    Error = error;
                }
            }
        }

        private IEnumerator StartSolo()
        {
            var loading = SceneManager.LoadSceneAsync("Scene_Preloader", LoadSceneMode.Single);

            while (!loading.isDone)
            {
                yield return null;
            }

            var flow = ProjectContext.Instance.Container.Resolve<ISceneFlowService>();
            var screen = ProjectContext.Instance.Container.Resolve<ILoadingScreenSystem>();
            float deadline = Time.realtimeSinceStartup + 15f;

            while ((flow.CurrentSceneDefinition == null
                    || screen.IsVisible
                    || screen.IsTransitioning
                    || SceneManager.GetActiveScene().name != "Scene_TechnicalPrototype")
                   && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Scene_TechnicalPrototype"));
            var scene = Object.FindFirstObjectByType<SceneContext>();
            _runner = Object.FindFirstObjectByType<NetworkRunner>();
            var start = _runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Single,
                Scene = SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex),
                SceneManager = _runner.GetComponent<INetworkSceneManager>(),
                ObjectProvider = scene.Container.Resolve<INetworkObjectProvider>(),
            });
            deadline = Time.realtimeSinceStartup + 20f;

            while (!start.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(start.IsCompleted, Is.True);
            Assert.That(start.GetAwaiter().GetResult().Ok, Is.True);
            yield return null;
        }
    }
}
