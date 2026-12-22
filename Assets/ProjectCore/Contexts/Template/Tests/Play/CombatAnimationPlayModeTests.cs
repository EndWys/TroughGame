using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fusion;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Zenject;
using Object = UnityEngine.Object;

namespace ProjectCore.Template
{
    /// <summary>
    /// Player part of the FEAT-013 combat animation checks (Solo, tick-driven). The frame shown is read from the
    /// SpriteRenderer of Visual and Trail after every rendered frame. Enemy scenarios are added with the enemy step.
    /// </summary>
    public sealed class CombatAnimationPlayModeTests
    {
        private static readonly string[] AttackActions = { "AttackSword", "AttackSpin", "AttackIce" };
        // Frame ranges of the Active phase and the frames that show the trail, per attack slot.
        private static readonly (int FrameCount, int ActiveFirst, int ActiveLast, int TrailFirst, int TrailLast)[] AttackFrames =
        {
            (6, 2, 3, 2, 4),
            (8, 2, 5, 2, 6),
            (6, 2, 3, 2, 4),
        };

        private NetworkRunner _runner;
        private ForwardTickDriver _tickDriver;

        private struct Sample
        {
            public PlayerEntityState State;
            public string AnimatorState;
            public string VisualSprite;
            public bool TrailEnabled;
            public string TrailSprite;
            public ActionPhase Phase;
            public bool Held;
            public uint ExecutionId;
        }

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
        public IEnumerator SoloEachAttackShowsItsOwnClipFramesInPhaseOrderWithTrailOnlyOnTrailFrames()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            Animator animator = player.GetComponentInChildren<Animator>();
            var clock = player.GetComponent<CombatAnimationClockComponent>();
            SpriteRenderer visual = animator.GetComponent<SpriteRenderer>();
            SpriteRenderer trail = animator.transform.Find("Trail").GetComponent<SpriteRenderer>();
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            ScriptedInputReader input = UseScriptedInput();

            for (int slot = 0; slot < 3; slot++)
            {
                var samples = new List<Sample>();
                bool started = false;
                bool finished = false;
                string facing = null;
                int selected = slot;

                yield return RunTickSequence(() =>
                {
                    enemy.ChangeState(EnemyBehaviourStateType.Disabled);

                    if (!started)
                    {
                        if (player.CurrentState == PlayerEntityState.Attack)
                        {
                            started = true;
                            input.Attack = false;
                            facing = player.FacingDirection.ToString();
                        }
                        else if (player.CurrentState == PlayerEntityState.Idle)
                        {
                            player.SetSelectedAttackIndex(selected);
                            input.Attack = true;
                        }

                        return;
                    }

                    finished |= player.CurrentState != PlayerEntityState.Attack;
                }, () =>
                {
                    if (started)
                    {
                        samples.Add(Capture(player, animator, clock, visual, trail));
                    }

                    return finished;
                });

                yield return null;

                string action = AttackActions[slot];
                var frames = AttackFrames[slot];
                List<Sample> attackSamples = samples.Where(s => s.State == PlayerEntityState.Attack).ToList();
                Assert.That(attackSamples, Is.Not.Empty, action);
                Assert.That(attackSamples.Any(s => s.AnimatorState == action), Is.True, action + " animator state");

                var frameNumbers = new List<int>();
                foreach (Sample sample in attackSamples.Where(s => s.AnimatorState == action))
                {
                    Assert.That(sample.VisualSprite, Does.StartWith($"Sprite_Player_{action}_{facing}_"), action);
                    int frame = int.Parse(sample.VisualSprite.Substring(sample.VisualSprite.Length - 3));
                    frameNumbers.Add(frame);

                    if (frame >= frames.ActiveFirst && frame <= frames.ActiveLast)
                    {
                        Assert.That(sample.Phase, Is.Not.EqualTo(ActionPhase.Preparation), action + " Active frame during Preparation");
                    }
                    else if (frame < frames.ActiveFirst)
                    {
                        Assert.That(sample.Phase, Is.Not.EqualTo(ActionPhase.Recovery), action + " Preparation frame during Recovery");
                    }

                    bool trailFrame = frame >= frames.TrailFirst && frame <= frames.TrailLast;
                    Assert.That(sample.TrailEnabled, Is.EqualTo(trailFrame), $"{action} frame {frame} trail");
                    if (sample.TrailEnabled)
                    {
                        Assert.That(sample.TrailSprite, Does.StartWith($"Sprite_Player_{action}Trail_{facing}_"), action);
                    }
                }

                Assert.That(frameNumbers, Is.Ordered, action + " frames must not go backwards");
                Assert.That(frameNumbers.Distinct().OrderBy(n => n), Is.EqualTo(Enumerable.Range(0, frames.FrameCount)),
                    action + " must show every frame");

                // Wait for the player to return to Idle before the next slot.
                input.Attack = false;
                float deadline = Time.realtimeSinceStartup + 3f;
                while (player.CurrentState != PlayerEntityState.Idle && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
            }
        }

        [UnityTest]
        public IEnumerator SoloChainedAttackRestartsTheClipFromTheFirstFrame()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            Animator animator = player.GetComponentInChildren<Animator>();
            var clock = player.GetComponent<CombatAnimationClockComponent>();
            SpriteRenderer visual = animator.GetComponent<SpriteRenderer>();
            SpriteRenderer trail = animator.transform.Find("Trail").GetComponent<SpriteRenderer>();
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            ScriptedInputReader input = UseScriptedInput();
            input.Attack = true;
            var samples = new List<Sample>();
            uint lastExecution = 0;
            int chains = 0;
            int ticks = 0;

            yield return RunTickSequence(() =>
            {
                enemy.ChangeState(EnemyBehaviourStateType.Disabled);
                ticks++;
                uint execution = player.CombatAction.ExecutionId;
                if (execution != lastExecution && player.CombatAction.ActionId != 0)
                {
                    lastExecution = execution;
                    chains++;
                }
            }, () =>
            {
                samples.Add(Capture(player, animator, clock, visual, trail));
                return chains >= 2 || ticks > 240;
            });

            Assert.That(chains, Is.GreaterThanOrEqualTo(2), "The held attack button must chain the attack.");

            // After the ExecutionId changes, the first frames shown must be the first frames of the clip again.
            for (int i = 1; i < samples.Count; i++)
            {
                if (samples[i].ExecutionId == samples[i - 1].ExecutionId || samples[i].ExecutionId < 2)
                {
                    continue;
                }

                IEnumerable<int> next = samples.Skip(i).Take(4)
                    .Where(s => s.VisualSprite.Contains("_AttackSword_") || s.VisualSprite.Contains("_AttackSpin_") || s.VisualSprite.Contains("_AttackIce_"))
                    .Select(s => int.Parse(s.VisualSprite.Substring(s.VisualSprite.Length - 3)));
                Assert.That(next.Any(frame => frame <= 1), Is.True, "A chained execution must start from frame 000.");
            }
        }

        [UnityTest]
        public IEnumerator SoloHitstopHoldsTheAttackersFrameAndDoesNotChangeTheAttackLength()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            Animator animator = player.GetComponentInChildren<Animator>();
            var clock = player.GetComponent<CombatAnimationClockComponent>();
            SpriteRenderer visual = animator.GetComponent<SpriteRenderer>();
            SpriteRenderer trail = animator.transform.Find("Trail").GetComponent<SpriteRenderer>();
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            ScriptedInputReader input = UseScriptedInput();
            input.Move = Vector2.right;
            input.Attack = true;
            var samples = new List<Sample>();
            bool placed = false;
            bool attacked = false;
            bool finished = false;
            int attackTicks = 0;

            yield return RunTickSequence(() =>
            {
                enemy.ChangeState(EnemyBehaviourStateType.Disabled);

                if (!placed)
                {
                    enemy.transform.position = player.transform.position + new Vector3(0.5f, 0f, 0f);
                    Physics2D.SyncTransforms();
                    placed = true;
                }

                if (player.CurrentState == PlayerEntityState.Attack)
                {
                    attacked = true;
                    attackTicks++;
                    input.Attack = false;
                }
                else if (attacked)
                {
                    finished = true;
                }
            }, () =>
            {
                if (attacked)
                {
                    samples.Add(Capture(player, animator, clock, visual, trail));
                }

                return finished;
            });

            Assert.That(samples.Any(s => s.Held), Is.True, "Hitstop must hold the clip time of the attacker.");

            // While held, the frame shown does not change (the first held frame may still show the previous render).
            for (int i = 2; i < samples.Count; i++)
            {
                if (samples[i].Held && samples[i - 1].Held && samples[i - 2].Held)
                {
                    Assert.That(samples[i].VisualSprite, Is.EqualTo(samples[i - 1].VisualSprite), "Frame changed during hitstop.");
                    Assert.That(samples[i].TrailSprite, Is.EqualTo(samples[i - 1].TrailSprite), "Trail frame changed during hitstop.");
                }
            }

            Assert.That(attackTicks, Is.InRange(35, 38), "Hitstop is presentation only: the attack keeps its length (front attack: 36).");
        }

        [UnityTest]
        public IEnumerator SoloPlayerDeathPlaysFramesInOrderThenHoldsTheLastFrameAndIgnoresAttackInput()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            Animator animator = player.GetComponentInChildren<Animator>();
            var clock = player.GetComponent<CombatAnimationClockComponent>();
            SpriteRenderer visual = animator.GetComponent<SpriteRenderer>();
            SpriteRenderer trail = animator.transform.Find("Trail").GetComponent<SpriteRenderer>();
            var hurtbox = player.GetComponentInChildren<CombatHurtboxComponent>();
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            ScriptedInputReader input = UseScriptedInput();
            bool killed = false;
            string facing = player.FacingDirection.ToString();

            yield return RunTickSequence(() =>
            {
                enemy.ChangeState(EnemyBehaviourStateType.Disabled);

                if (!killed)
                {
                    killed = true;
                    facing = player.FacingDirection.ToString();
                    Assert.That(hurtbox.TryApplyDamage(byte.MaxValue), Is.True);
                }
            }, () => killed && player.IsDead);

            input.Attack = true;
            var samples = new List<Sample>();
            float start = Time.realtimeSinceStartup;
            string atOneSecond = null;
            string atTwoSeconds = null;

            while (Time.realtimeSinceStartup - start < 2.2f)
            {
                yield return null;
                samples.Add(Capture(player, animator, clock, visual, trail));
                float elapsed = Time.realtimeSinceStartup - start;
                if (atOneSecond == null && elapsed >= 1f) atOneSecond = samples.Last().VisualSprite;
                if (atTwoSeconds == null && elapsed >= 2f) atTwoSeconds = samples.Last().VisualSprite;
            }

            List<int> deathFrames = samples
                .Where(s => s.VisualSprite.StartsWith($"Sprite_Player_Death_{facing}_"))
                .Select(s => int.Parse(s.VisualSprite.Substring(s.VisualSprite.Length - 3)))
                .ToList();
            Assert.That(deathFrames, Is.Not.Empty);
            Assert.That(deathFrames, Is.Ordered, "Death frames must not go backwards.");
            Assert.That(deathFrames.Last(), Is.EqualTo(4));
            Assert.That(atOneSecond, Is.EqualTo($"Sprite_Player_Death_{facing}_004"));
            Assert.That(atTwoSeconds, Is.EqualTo($"Sprite_Player_Death_{facing}_004"));
            Assert.That(samples.All(s => !s.VisualSprite.Contains("_Attack")), Is.True, "Attack input must not change the death clip.");
            Assert.That(samples.All(s => !s.TrailEnabled), Is.True);
        }

        private static Sample Capture(
            PlayerNetworkEntityComponent player,
            Animator animator,
            CombatAnimationClockComponent clock,
            SpriteRenderer visual,
            SpriteRenderer trail)
        {
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            string[] names = { "Idle", "Locomotion", "Dodge", "AttackSword", "AttackSpin", "AttackIce", "Hit", "Death" };
            return new Sample
            {
                State = player.CurrentState,
                AnimatorState = names.FirstOrDefault(info.IsName) ?? "?",
                VisualSprite = visual.sprite != null ? visual.sprite.name : "",
                TrailEnabled = trail.enabled,
                TrailSprite = trail.sprite != null ? trail.sprite.name : "",
                Phase = clock.ActionPhase,
                Held = clock.IsHeldByHitstop,
                ExecutionId = player.CombatAction.ExecutionId,
            };
        }

        private static ScriptedInputReader UseScriptedInput()
        {
            var reader = new ScriptedInputReader();
            typeof(PlayerNetworkInputComponent)
                .GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(Object.FindFirstObjectByType<PlayerNetworkInputComponent>(), reader);
            return reader;
        }

        private sealed class ScriptedInputReader : ILocalInputReader
        {
            public Vector2 Move;
            public bool Attack;
            public bool Dodge;

            public void Capture() { }

            public T ReadValue<T>(string actionPath) where T : struct =>
                typeof(T) == typeof(Vector2) ? (T)(object)Move : default;

            public LocalButtonStateData ReadButton(string actionPath)
            {
                bool isHeld = actionPath == PlayerInputActionConstants.Attack ? Attack :
                    actionPath == PlayerInputActionConstants.Dodge && Dodge;
                return new LocalButtonStateData(isHeld, false, false, false);
            }
        }

        private static T Resolve<T>()
        {
            return Object.FindFirstObjectByType<SceneContext>().Container.Resolve<T>();
        }

        private static PlayerNetworkEntityComponent FindPlayer()
        {
            return (PlayerNetworkEntityComponent)Resolve<NetworkEntityRegistry>()
                .GetByType(PlayerNetworkEntityConstants.Player).Single();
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

        private IEnumerator RunTickSequence(Action work, Func<bool> complete, float timeoutSeconds = 6f)
        {
            Assert.That(_tickDriver, Is.Null);
            _tickDriver = new GameObject("Combat animation forward tick driver").AddComponent<ForwardTickDriver>();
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
