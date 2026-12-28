using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fusion;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.Template;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Zenject;
using Object = UnityEngine.Object;
using ScriptedPlayerInputReader =
    ProjectCore.TechnicalPrototype.BaseCombatSoloPlayModeTests.ScriptedPlayerInputReader;

namespace ProjectCore.TechnicalPrototype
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
        // Total simulation ticks of the attack profiles: Sword 12/6/18, Spin 15/9/21, Thrust 9/6/24.
        private static readonly int[] AttackTicks = { 36, 45, 39 };
        // The shortest sprite frame (Active of Thrust) lasts 3 ticks: two renders further apart may skip it.
        private const float ShortestFrameTicks = 3f;
        private const int MaxAttackAttempts = 5;

        private NetworkRunner _runner;
        private ForwardTickDriver _tickDriver;
        private UnityEngine.Events.UnityAction _frameCapture;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            StopTickDriver();
            StopFrameCapture();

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
            ScriptedPlayerInputReader input = UseScriptedInput();

            for (int slot = 0; slot < 3; slot++)
            {
                string action = AttackActions[slot];
                var frames = AttackFrames[slot];
                bool shownAll = false;

                // An Editor hitch can jump over a whole sprite frame, so such an attack is repeated. Every other
                // check holds for each attempt, and a frame missing from evenly rendered attacks fails at once.
                for (int attempt = 1; !shownAll; attempt++)
                {
                    var samples = new List<Sample>();
                    bool started = false;
                    bool finished = false;
                    string facing = null;
                    int selected = slot;
                    int attackTicks = 0;

                    // Sampled from the press on, so a hitch at the start of the attack is seen too.
                    StartFrameCapture(() => samples.Add(Capture(player, animator, clock, visual, trail)));

                    yield return RunTickSequence(() =>
                    {
                        enemy.ChangeState(EnemyBehaviourStateType.Disabled);
                        // Out of reach of every attack: a confirmed hit holds the frame and then catches up,
                        // which is checked by the hitstop test, not here.
                        enemy.transform.position = player.transform.position + new Vector3(20f, 0f, 0f);

                        if (!started)
                        {
                            if (player.CurrentState == PlayerEntityState.Attack)
                            {
                                started = true;
                                attackTicks = 1;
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
                        if (!finished) attackTicks++;
                    }, () => finished);

                    // One more render closes the gap after the last tick of the attack.
                    yield return null;
                    StopFrameCapture();

                    Assert.That(attackTicks, Is.EqualTo(AttackTicks[slot]), action + " length without a hit");
                    List<Sample> attackSamples = samples.Where(s => s.State == PlayerEntityState.Attack).ToList();
                    bool hitch = HasRenderHitch(samples);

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
                    int[] shown = frameNumbers.Distinct().OrderBy(n => n).ToArray();
                    int[] expected = Enumerable.Range(0, frames.FrameCount).ToArray();
                    shownAll = shown.SequenceEqual(expected);

                    if (!shownAll && (!hitch || attempt == MaxAttackAttempts))
                    {
                        string trace = string.Join(" ", attackSamples.Select(s =>
                            $"{s.VisualSprite.Substring(s.VisualSprite.Length - 3)}@{s.RenderTick:F1}{(s.Held ? "H" : "")}"));
                        Assert.That(shown, Is.EqualTo(expected),
                            $"{action} must show every frame (attempt {attempt}, render hitch: {hitch}): {trace}");
                    }

                    // Wait for the player and the drawn animator state to return to Idle before the next attack: a
                    // repeated attack would otherwise sample the animator still leaving the previous attempt.
                    input.Attack = false;
                    float deadline = Time.realtimeSinceStartup + 3f;
                    while ((player.CurrentState != PlayerEntityState.Idle ||
                            !animator.GetCurrentAnimatorStateInfo(0).IsName("Idle")) &&
                           Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                    }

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
            // No enemy: a hit on the player would interrupt the attack and swallow the press.
            ScriptedPlayerInputReader input = UseScriptedInput();
            var samples = new List<Sample>();
            uint lastExecution = 0;
            int chains = 0;
            int ticks = 0;
            int lastFrame = -1;
            int framesAfterChain = 0;
            bool leftAttack = false;

            // Let the start frames pass: a long frame simulates many ticks at once and would hide the first attack.
            for (int i = 0; i < 10; i++)
            {
                yield return null;
            }

            yield return RunTickSequence(() =>
            {
                ticks++;
                uint execution = player.CombatAction.ExecutionId;
                if (execution != lastExecution && player.CombatAction.ActionId != 0)
                {
                    lastExecution = execution;
                    chains++;
                }

                if (chains == 0)
                {
                    input.Attack = true;
                }
                else if (chains == 1)
                {
                    leftAttack |= player.CurrentState != PlayerEntityState.Attack;
                    // Only a new press is buffered (a held button is one press), for 0.15 s. The second press is made
                    // shortly before the recovery cancel window of the front attack (ticks 27..33 of 36).
                    input.Attack = 36 - player.StateTimerRemainingTicks >= 22;
                }
                else
                {
                    input.Attack = false;
                }
            }, () =>
            {
                // One sample per rendered frame; the second execution is sampled until its first frames are seen.
                if (Time.frameCount != lastFrame)
                {
                    lastFrame = Time.frameCount;
                    samples.Add(Capture(player, animator, clock, visual, trail));
                    if (chains >= 2) framesAfterChain++;
                }

                return framesAfterChain >= 8 || ticks > 240;
            });

            Assert.That(chains, Is.GreaterThanOrEqualTo(2), "A press during the attack must chain the attack.");
            Assert.That(leftAttack, Is.False, "The second execution must be chained, not started from Idle.");

            int chainStart = samples.FindIndex(s => s.ExecutionId == lastExecution);
            Assert.That(chainStart, Is.GreaterThan(0), "The second execution must be rendered.");
            // The animator is one render behind the networked ExecutionId, so the previous clip may still show first.
            List<int> chained = samples.Skip(chainStart)
                .Where(s => s.State == PlayerEntityState.Attack && s.VisualSprite.Contains("_AttackSword_"))
                .Select(s => int.Parse(s.VisualSprite.Substring(s.VisualSprite.Length - 3)))
                .ToList();
            int restart = chained.IndexOf(0);
            string trace = string.Join(",", chained);
            Assert.That(restart, Is.InRange(0, 2), "A chained execution must start from frame 000: " + trace);
            Assert.That(chained.Skip(restart), Is.Ordered, "Frames of the chained execution must not go backwards: " + trace);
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
            ScriptedPlayerInputReader input = UseScriptedInput();
            var samples = new List<Sample>();

            // The hold lasts less than 5 ticks, so an Editor hitch can hide it or move its pose. The poses are judged
            // on an evenly rendered attack; the last attempt is judged in any case.
            for (int attempt = 1; attempt == 1 || (HasRenderHitch(samples) && attempt <= MaxAttackAttempts); attempt++)
            {
                samples.Clear();
                Object.FindFirstObjectByType<EnemySpawnComponent>().DespawnEnemies();
                yield return AttackEnemyInReach(player, input, samples,
                    () => Capture(player, animator, clock, visual, trail));
            }

            samples.RemoveAll(s => s.State != PlayerEntityState.Attack);
            List<Sample> held = samples.Where(s => s.Held).ToList();
            string trace = string.Join(" ", samples.Select(s =>
                $"{s.VisualSprite.Substring(s.VisualSprite.Length - 3)}@{s.RenderTick:F1}{(s.Held ? "H" : "")}"));
            Assert.That(held.Count, Is.GreaterThanOrEqualTo(2),
                "Hitstop must hold the clip time of the attacker over several rendered frames: " + trace);

            // From the first held render on, the contact pose is drawn (Active frames are 002 and 003) and stays.
            int contactFrame = int.Parse(held[0].VisualSprite.Substring(held[0].VisualSprite.Length - 3));
            Assert.That(contactFrame, Is.InRange(2, 3), "Hitstop froze another pose than contact: " + trace);
            Assert.That(held.Select(s => s.VisualSprite).Distinct().Count(), Is.EqualTo(1), "Frame changed during hitstop: " + trace);
            Assert.That(held.Select(s => s.TrailSprite).Distinct().Count(), Is.EqualTo(1), "Trail frame changed during hitstop: " + trace);
            Assert.That(samples.Skip(samples.FindLastIndex(s => s.Held) + 1).Any(s => s.VisualSprite != held[0].VisualSprite),
                Is.True, "The clip must continue after hitstop: " + trace);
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
            ScriptedPlayerInputReader input = UseScriptedInput();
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
                RenderTick = clock.RenderTick,
            };
        }

        private static ScriptedPlayerInputReader UseScriptedInput()
        {
            var reader = new ScriptedPlayerInputReader();
            typeof(PlayerNetworkInputComponent)
                .GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(Object.FindFirstObjectByType<PlayerNetworkInputComponent>(), reader);
            return reader;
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

        /// <summary>One front attack that hits a frozen fresh enemy, sampled per rendered frame from the press on.</summary>
        private IEnumerator AttackEnemyInReach(
            PlayerNetworkEntityComponent player,
            ScriptedPlayerInputReader input,
            List<Sample> samples,
            Func<Sample> capture)
        {
            EnemyNetworkEntityComponent enemy = SpawnEnemy();
            input.Move = Vector2.right;
            input.AimPoint = (Vector2)player.transform.position + Vector2.right * 5f;
            input.Attack = true;
            bool placed = false;
            bool attacked = false;
            bool finished = false;
            int attackTicks = 0;

            // Sampled from the press on, so an attack that passes inside one long frame counts as a hitch.
            StartFrameCapture(() => samples.Add(capture()));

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
            }, () => finished);

            // One more render closes the gap after the last tick of the attack.
            yield return null;
            StopFrameCapture();
            Assert.That(attackTicks, Is.EqualTo(AttackTicks[0]), "Hitstop is presentation only: the attack keeps its length.");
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

        private static bool HasRenderHitch(List<Sample> samples)
        {
            return samples.Zip(samples.Skip(1), (before, after) => after.RenderTick - before.RenderTick)
                .Any(gap => gap >= ShortestFrameTicks);
        }

        /// <summary>
        /// Captures right before drawing: coroutines and ticks run before the animator applies the clip time of the
        /// same frame, so a sample taken there pairs the new clock values with the previous sprite.
        /// </summary>
        private void StartFrameCapture(Action capture)
        {
            StopFrameCapture();
            _frameCapture = () => capture();
            Application.onBeforeRender += _frameCapture;
        }

        private void StopFrameCapture()
        {
            if (_frameCapture != null)
            {
                Application.onBeforeRender -= _frameCapture;
                _frameCapture = null;
            }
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
            public float RenderTick;
        }
    }
}
