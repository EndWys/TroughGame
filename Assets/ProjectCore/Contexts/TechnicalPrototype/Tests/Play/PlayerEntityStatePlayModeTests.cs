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

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerEntityStatePlayModeTests
    {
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
        public IEnumerator SoloSpawnInitializesPlayerEntityComponents()
        {
            yield return StartSolo();

            SceneContext scene = Object.FindFirstObjectByType<SceneContext>();
            var registry = scene.Container.Resolve<NetworkEntityRegistry>();
            var cameraTargets = scene.Container.Resolve<ICameraTargetRegistry>();
            PlayerNetworkEntityComponent player = FindPlayer();
            var machine = player.GetComponentInChildren<PlayerEntityStateMachine>();

            Assert.That(machine, Is.Not.Null);
            Assert.That(machine.IsInitialized, Is.True);
            Assert.That(machine.IsComponentAvailable, Is.True);
            Assert.That(player.CurrentState, Is.EqualTo(PlayerEntityState.Idle));
            Assert.That(registry.TryGet(player.EntityId, out BaseNetworkEntityRoot registered), Is.True);
            Assert.That(registered, Is.SameAs(player));
            Assert.That(cameraTargets.CurrentTarget, Is.SameAs(player.GetComponent<CameraTargetComponent>()));
            Assert.That(
                player.Components.All(component => component.IsInitialized && component.IsComponentAvailable),
                Is.True);
        }

        [UnityTest]
        public IEnumerator SoloBufferedDodgeRunsTimerLocksInputAndReturnsToLocomotion()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            UseDirectionalInput();
            var buffer = player.GetComponent<GameObjectContext>().Container.Resolve<IInputBufferController>();
            float deltaTime = _runner.DeltaTime;
            int step = 0;
            int dodgeTicks = 0;
            bool timerRan = false;
            bool lockedDuringDodge = true;
            Vector3 dodgeStart = default;
            Vector3 dodgeEnd = default;
            Vector3 beforeDodge = default;
            const int walkTicks = 10;
            int walked = 0;
            var states = new List<PlayerEntityState>();

            yield return RunTickSequence(() =>
            {
                if (states.Count == 0 || states[^1] != player.CurrentState)
                {
                    states.Add(player.CurrentState);
                }

                switch (step)
                {
                    case 0:
                        // The Dodge must interrupt a real walk, not its first tick.
                        if (player.CurrentState != PlayerEntityState.Locomotion || ++walked < walkTicks)
                        {
                            break;
                        }

                        buffer.BufferCommand(
                            new InputBufferCommandDescriptor(InputCommandConstants.DodgeCommandId),
                            InputCommandConstants.BufferLifetimeSeconds);
                        step = 1;
                        break;
                    case 1:
                        if (player.CurrentState != PlayerEntityState.Dodge)
                        {
                            break;
                        }

                        dodgeStart = player.transform.position;
                        step = 2;
                        goto case 2;
                    case 2:
                        if (player.CurrentState == PlayerEntityState.Dodge)
                        {
                            dodgeTicks++;
                            timerRan |= player.EntityStateTimer.IsRunning;
                            lockedDuringDodge &= player.IsLocked;
                            dodgeEnd = player.transform.position;
                            break;
                        }

                        step = 3;
                        break;
                }

                if (step < 2)
                {
                    beforeDodge = player.transform.position;
                }
            }, () => step == 3);

            // The transition tick already belongs to Preparation, so the walk speed must not move the body.
            Assert.That(Vector3.Distance(beforeDodge, dodgeStart), Is.LessThan(1e-3f));
            Assert.That(states.Contains(PlayerEntityState.Locomotion), Is.True);
            int dodgeIndex = states.IndexOf(PlayerEntityState.Dodge);
            Assert.That(dodgeIndex, Is.GreaterThan(0));
            Assert.That(states[dodgeIndex - 1], Is.EqualTo(PlayerEntityState.Locomotion));
            Assert.That(states[^1], Is.EqualTo(PlayerEntityState.Locomotion));
            Assert.That(timerRan, Is.True);
            Assert.That(lockedDuringDodge, Is.True);
            Assert.That(player.IsLocked, Is.False);
            Assert.That(player.EntityStateTimer.IsRunning, Is.False);
            Assert.That(
                Vector3.Distance(dodgeStart, dodgeEnd),
                Is.EqualTo(1.6f).Within(0.3f),
                $"Dodge displacement {Vector3.Distance(dodgeStart, dodgeEnd)} from {dodgeStart} to {dodgeEnd}.");
            Assert.That(dodgeTicks * deltaTime, Is.EqualTo(0.33f).Within(deltaTime * 3f));
        }

        [UnityTest]
        public IEnumerator SoloDespawnResetsComponentsAndRespawnRestoresEntity()
        {
            yield return StartSolo();

            SceneContext scene = Object.FindFirstObjectByType<SceneContext>();
            var registry = scene.Container.Resolve<NetworkEntityRegistry>();
            var cameraTargets = scene.Container.Resolve<ICameraTargetRegistry>();
            var spawner = scene.Container.Resolve<NetworkEntitySpawner>();
            PlayerNetworkEntityComponent player = FindPlayer();
            INetworkEntityComponent[] components = player.Components.ToArray();
            NetworkEntityIdData oldId = player.EntityId;
            Vector3 position = player.transform.position;
            Assert.That(components, Is.Not.Empty);

            spawner.Despawn(player);

            Assert.That(registry.TryGet(oldId, out _), Is.False);
            Assert.That(registry.GetByType(PlayerNetworkEntityConstants.Player), Is.Empty);
            Assert.That(cameraTargets.CurrentTarget, Is.Null);
            Assert.That(components.Any(component => component.IsInitialized), Is.False);
            Assert.That(player.Components, Is.Empty);

            var playerSpawn = Object.FindFirstObjectByType<PlayerSpawnComponent>();
            var fresh = (PlayerNetworkEntityComponent)spawner.Spawn(
                _runner,
                playerSpawn.PlayerPrefab,
                new PlayerSpawnPayload(position, Quaternion.identity),
                _runner.LocalPlayer);
            _runner.SetPlayerObject(_runner.LocalPlayer, fresh.Object);

            Assert.That(fresh.EntityId, Is.Not.EqualTo(oldId));
            Assert.That(registry.GetByType(PlayerNetworkEntityConstants.Player).Count, Is.EqualTo(1));
            Assert.That(registry.TryGet(fresh.EntityId, out _), Is.True);
            Assert.That(fresh.CurrentState, Is.EqualTo(PlayerEntityState.Idle));
            Assert.That(fresh.IsLocked, Is.False);
            Assert.That(fresh.EntityStateTimer.IsRunning, Is.False);
            Assert.That(cameraTargets.CurrentTarget, Is.SameAs(fresh.GetComponent<CameraTargetComponent>()));
            Assert.That(fresh.GetComponentInChildren<PlayerEntityStateMachine>().IsComponentAvailable, Is.True);
        }

        [UnityTest]
        public IEnumerator SoloHeldAttackRunsOnceAndKeepsPositionAndFacing()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedInputReader input = UseScriptedInput();
            input.ActiveDevice = LocalInputDeviceKind.Gamepad;
            input.AimStick = new Vector2(1f, 1f).normalized;
            input.Move = Vector2.right;
            input.Attack = true;
            Vector3 position = default;
            PlayerFacingDirection facing = default;
            int attackTicks = 0;
            int idleTicks = 0;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState == PlayerEntityState.Attack)
                {
                    if (attackTicks++ == 0)
                    {
                        position = player.transform.position;
                        facing = player.FacingDirection;
                        input.Move = Vector2.up + Vector2.left;
                        input.AimStick = new Vector2(-1f, -1f).normalized;
                    }

                    Assert.That(player.transform.position, Is.EqualTo(position));
                    Assert.That(player.FacingDirection, Is.EqualTo(facing));
                }
                else if (attackTicks > 0)
                {
                    idleTicks++;
                }
            }, () => idleTicks > 10);

            Assert.That(attackTicks, Is.EqualTo(36).Within(1));
            Assert.That(player.CombatAction.ExecutionId, Is.EqualTo(1u));
            Assert.That(player.CombatAction.ActionId, Is.Zero);
            Assert.That(facing, Is.Not.EqualTo(PlayerFacingDirection.SouthWest));
            // The stick turns the character after the attack, not the walking to the north-west.
            Assert.That(player.FacingDirection, Is.EqualTo(PlayerFacingDirection.SouthWest));
        }

        [UnityTest]
        public IEnumerator SoloAttackChainsInWindowAndDodgeCancelsWithInvulnerabilityOnlyInActive()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            var machine = player.GetComponentInChildren<PlayerEntityStateMachine>();
            ScriptedInputReader input = UseScriptedInput();
            input.Attack = true;
            int chainedAtElapsed = -1;
            int lastElapsed = 0;
            int invulnerableTicks = 0;
            bool dodged = false;
            bool finished = false;

            yield return RunTickSequence(() =>
            {
                int elapsed = 36 - player.StateTimerRemainingTicks;

                if (player.CurrentState == PlayerEntityState.Attack)
                {
                    uint execution = player.CombatAction.ExecutionId;

                    if (execution == 2 && chainedAtElapsed < 0)
                    {
                        chainedAtElapsed = lastElapsed + 1;
                    }

                    lastElapsed = elapsed;
                    // The early press expires before the window; the late one chains.
                    input.Attack = execution == 1 && (elapsed < 2 || (elapsed >= 4 && elapsed < 6) || elapsed >= 22);

                    if (execution == 2 && elapsed >= 22)
                    {
                        input.Move = Vector2.right;
                        input.Dodge = true;
                    }
                }
                else if (player.CurrentState == PlayerEntityState.Dodge)
                {
                    dodged = true;
                    bool isActive = machine.CurrentActionPhase == ActionPhase.Active;
                    Assert.That(player.IsInvulnerable, Is.EqualTo(isActive));
                    invulnerableTicks += isActive ? 1 : 0;
                }
                else if (dodged)
                {
                    Assert.That(player.IsInvulnerable, Is.False);
                    finished = true;
                }
            }, () => finished);

            Assert.That(chainedAtElapsed, Is.InRange(27, 33));
            Assert.That(player.CombatAction.ExecutionId, Is.EqualTo(2u));
            Assert.That(invulnerableTicks, Is.EqualTo(12));
        }

        // AC-002: of two different presses in the blocked period only the last one runs when the Recovery window opens.
        [UnityTest]
        public IEnumerator SoloLastOfTwoCommandsPressedDuringAttackReplacesTheFirst()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedInputReader input = UseScriptedInput();
            input.Move = Vector2.right;
            const int firstPressTick = 22;
            const int secondPressTick = 25;
            var followUps = new List<PlayerEntityState>();
            uint execution = 0;
            int attackTicks = 0;
            int restTicks = 0;
            bool isFirstAttack = false;

            yield return RunTickSequence(() =>
            {
                bool isDodgeLast = followUps.Count == 0;
                PlayerEntityState state = player.CurrentState;
                input.Attack = false;
                input.Dodge = false;

                if (!isFirstAttack)
                {
                    // Long enough for the previous follow-up to end and for its commands to expire.
                    restTicks = state is PlayerEntityState.Idle or PlayerEntityState.Locomotion ? restTicks + 1 : 0;
                    input.Attack = restTicks == 15;

                    if (state == PlayerEntityState.Attack && player.CombatAction.ExecutionId != execution)
                    {
                        execution = player.CombatAction.ExecutionId;
                        isFirstAttack = true;
                        attackTicks = 1;
                    }

                    return;
                }

                if (state == PlayerEntityState.Attack && player.CombatAction.ExecutionId == execution)
                {
                    attackTicks++;
                    bool isFirstPress = attackTicks == firstPressTick;
                    bool isSecondPress = attackTicks == secondPressTick;
                    input.Attack = isDodgeLast ? isFirstPress : isSecondPress;
                    input.Dodge = isDodgeLast ? isSecondPress : isFirstPress;
                    return;
                }

                followUps.Add(state);
                execution = player.CombatAction.ExecutionId;
                isFirstAttack = false;
                restTicks = 0;
            }, () => followUps.Count == 2, timeoutSeconds: 10f);

            Assert.That(followUps, Is.EqualTo(new[] { PlayerEntityState.Dodge, PlayerEntityState.Attack }));
        }

        // AC-007: neither command shortens Dodge; after it only a command that has not expired runs.
        [UnityTest]
        public IEnumerator SoloCommandsPressedDuringDodgeNeverShortenItAndRunOnlyWhileValid()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedInputReader input = UseScriptedInput();
            input.Move = Vector2.right;
            const int restLimit = 12;
            (int pressTick, bool isAttack, PlayerEntityState? followUp)[] trials =
            {
                (3, true, null),
                (3, false, null),
                (16, true, PlayerEntityState.Attack),
                (16, false, PlayerEntityState.Dodge),
            };
            var dodgeTicks = new int[trials.Length];
            var followUps = new PlayerEntityState?[trials.Length];
            int trial = 0;
            int phase = 0;
            int ticks = 0;

            yield return RunTickSequence(() =>
            {
                PlayerEntityState state = player.CurrentState;
                bool isFree = state is PlayerEntityState.Idle or PlayerEntityState.Locomotion;
                input.Attack = false;
                input.Dodge = false;

                switch (phase)
                {
                    case 0:
                        ticks = isFree ? ticks + 1 : 0;
                        input.Dodge = ticks == 15;

                        if (state == PlayerEntityState.Dodge)
                        {
                            dodgeTicks[trial] = 1;
                            phase = 1;
                        }

                        break;
                    case 1:
                        if (state == PlayerEntityState.Dodge)
                        {
                            dodgeTicks[trial]++;
                            bool isPress = dodgeTicks[trial] == trials[trial].pressTick;
                            input.Attack = isPress && trials[trial].isAttack;
                            input.Dodge = isPress && !trials[trial].isAttack;
                            break;
                        }

                        ticks = 0;
                        phase = 2;
                        goto case 2;
                    case 2:
                        if (!isFree)
                        {
                            followUps[trial] = state;
                        }

                        if (!isFree || ++ticks > restLimit)
                        {
                            phase = 3;
                        }

                        break;
                    case 3:
                        // The follow-up action must end before the next trial.
                        if (isFree && ++trial < trials.Length)
                        {
                            ticks = 0;
                            phase = 0;
                        }

                        break;
                }
            }, () => trial >= trials.Length, timeoutSeconds: 10f);

            Assert.That(dodgeTicks, Is.All.EqualTo(20).Within(1));
            Assert.That(followUps, Is.EqualTo(trials.Select(item => item.followUp).ToArray()));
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
            public bool CycleAttack;
            public Vector2 AimStick;
            public LocalInputDeviceKind ActiveDevice { get; set; }

            public void Capture() { }

            public T ReadValue<T>(string actionPath) where T : struct =>
                typeof(T) == typeof(Vector2)
                    ? (T)(object)(actionPath == PlayerInputActionConstants.AimStick ? AimStick : Move)
                    : default;

            public LocalButtonStateData ReadButton(string actionPath)
            {
                bool isHeld = actionPath == PlayerInputActionConstants.Attack ? Attack :
                    actionPath == PlayerInputActionConstants.CycleAttack ? CycleAttack : Dodge;
                return new LocalButtonStateData(isHeld, false, false, false);
            }
        }

        private PlayerNetworkEntityComponent FindPlayer()
        {
            var registry = Object.FindFirstObjectByType<SceneContext>().Container.Resolve<NetworkEntityRegistry>();
            return (PlayerNetworkEntityComponent)registry.GetByType(PlayerNetworkEntityConstants.Player).Single();
        }

        private static void UseDirectionalInput()
        {
            var callbacks = Object.FindFirstObjectByType<PlayerNetworkInputComponent>();
            Assert.That(callbacks, Is.Not.Null);
            typeof(PlayerNetworkInputComponent)
                .GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(callbacks, new DirectionalInputReader());
        }

        private sealed class DirectionalInputReader : ILocalInputReader
        {
            // The right stick reads as deflected right too, so the Dodge goes the way of the walk.
            public LocalInputDeviceKind ActiveDevice => LocalInputDeviceKind.Gamepad;

            public void Capture() { }

            public T ReadValue<T>(string actionPath) where T : struct =>
                typeof(T) == typeof(Vector2) ? (T)(object)Vector2.right : default;

            public LocalButtonStateData ReadButton(string actionPath) => default;
        }

        private IEnumerator RunTickSequence(Action work, Func<bool> complete, float timeoutSeconds = 5f)
        {
            Assert.That(_tickDriver, Is.Null);
            _tickDriver = new GameObject("Entity state forward tick driver").AddComponent<ForwardTickDriver>();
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
