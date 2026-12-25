using System;
using System.Collections;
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
    /// <summary>Solo session startup and forward-tick observation shared by the mass combat tests.</summary>
    public abstract class BaseCombatSoloPlayModeTests
    {
        /// <summary>
        /// Volumes and budgets of the mass combat and frame rate tests (FEAT-018 R-2..R-7, accepted in DEC-008).
        /// Change them here only.
        /// </summary>
        public static class Budgets
        {
            // R-2: wave shape and life support.
            public const int WaveCount = 24;
            public const int DashEveryNth = 3;
            public const int ExpectedDashCount = WaveCount / DashEveryNth;
            public const float SoloCombatSeconds = 10f;
            public const int RestoreHealthBelow = 30;

            // R-3: frame rates.
            public const int DefaultFrameRate = 60;
            public const int LowFrameRate = 20;
            public const int UnlimitedFrameRate = -1;
            public const float FrameRateTolerance = 0.2f;
            public const float SimulationTickRate = 60f;
            public const float SimulationTickRateTolerance = 2f;

            // R-4: freeze limit of the combat window, reported only in Solo tests.
            public const float FreezeFrameMilliseconds = 250f;
            public const float SpawnFrameMilliseconds = 500f;
            public const float WarmupSeconds = 1f;

            // R-5: control under mass (HitstunTicks + 1; protection of 1 s at 60 Hz).
            public const int MaxContinuousHitstunTicks = 16;
            public const int MinHitstunSpacingTicks = 60;

            // R-7: attention thresholds, never a failure.
            public const float FrameP95Milliseconds = 33f;
            public const float FrameP99Milliseconds = 50f;
            public const long GcMedianBytes = 10 * 1024;
        }

        private ForwardTickDriver _tickDriver;

        protected NetworkRunner Runner { get; private set; }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            StopTickDriver();
            Application.targetFrameRate = Budgets.DefaultFrameRate;

            if (Runner != null && Runner.IsRunning)
            {
                var shutdown = Runner.Shutdown();

                while (!shutdown.IsCompleted)
                {
                    yield return null;
                }
            }

            Runner = null;
        }

        protected static T Resolve<T>()
        {
            return Object.FindFirstObjectByType<SceneContext>().Container.Resolve<T>();
        }

        protected static PlayerNetworkEntityComponent FindPlayer()
        {
            return (PlayerNetworkEntityComponent)Resolve<NetworkEntityRegistry>()
                .GetByType(PlayerNetworkEntityConstants.Player).Single();
        }

        protected static EnemyNetworkEntityComponent[] FindEnemies()
        {
            return Resolve<NetworkEntityRegistry>().GetByType(EnemyNetworkEntityConstants.Enemy)
                .Cast<EnemyNetworkEntityComponent>().ToArray();
        }

        /// <summary>Runs <paramref name="work"/> after every forward tick until <paramref name="complete"/>.</summary>
        protected IEnumerator RunTickSequence(
            Action work,
            Func<bool> complete,
            float timeoutSeconds,
            Action onFrame = null)
        {
            Assert.That(_tickDriver, Is.Null);
            _tickDriver = new GameObject("Combat forward tick driver").AddComponent<ForwardTickDriver>();
            _tickDriver.Work = () =>
            {
                if (!complete())
                {
                    work();
                }
            };
            Runner.AddGlobal(_tickDriver);
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (!complete() && _tickDriver.Error == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                onFrame?.Invoke();
            }

            Assert.That(_tickDriver.Error, Is.Null, _tickDriver.Error?.ToString());
            Assert.That(complete(), Is.True, "Tick-driven scenario timed out.");
            StopTickDriver();
        }

        protected IEnumerator StartSolo()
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
            Runner = Object.FindFirstObjectByType<NetworkRunner>();
            var start = Runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Single,
                Scene = SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex),
                SceneManager = Runner.GetComponent<INetworkSceneManager>(),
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

        private void StopTickDriver()
        {
            if (_tickDriver == null)
            {
                return;
            }

            if (Runner != null && Runner.IsRunning)
            {
                Runner.RemoveGlobal(_tickDriver);
            }

            if (_tickDriver != null)
            {
                Object.Destroy(_tickDriver.gameObject);
            }

            _tickDriver = null;
        }

        /// <summary>Scripted replacement of the local input shared by the combat play tests.</summary>
        public sealed class ScriptedPlayerInputReader : ILocalInputReader
        {
            public Vector2 Move;
            public bool Attack;
            public bool Dodge;
            public bool CycleAttack;
            /// <summary>World point under the scripted mouse; without it the attack has no aim.</summary>
            public Vector2? AimPoint;
            /// <summary>Screen position of the scripted mouse; unlike the world point it does not move with the camera.</summary>
            public Vector2? AimScreenPoint;
            public Vector2 AimStick;
            /// <summary>Device of the attack press; by default the mouse when there is an aim point.</summary>
            public LocalInputDeviceKind? AttackDevice;
            /// <summary>Last active device; by default the attack device, the mouse when there is an aim point.</summary>
            public LocalInputDeviceKind? LookDevice;

            public LocalInputDeviceKind ActiveDevice => LookDevice ?? AttackPressDevice;

            private LocalInputDeviceKind AttackPressDevice => AttackDevice ??
                (AimPoint.HasValue || AimScreenPoint.HasValue
                    ? LocalInputDeviceKind.KeyboardMouse
                    : LocalInputDeviceKind.Unknown);

            public void Capture() { }

            public T ReadValue<T>(string actionPath) where T : struct
            {
                if (typeof(T) != typeof(Vector2))
                {
                    return default;
                }

                return (T)(object)(actionPath switch
                {
                    PlayerInputActionConstants.AimPoint => AimScreenPoint ?? ReadAimScreenPosition(),
                    PlayerInputActionConstants.AimStick => AimStick,
                    _ => Move,
                });
            }

            public LocalButtonStateData ReadButton(string actionPath)
            {
                bool isHeld = actionPath == PlayerInputActionConstants.Attack ? Attack :
                    actionPath == PlayerInputActionConstants.CycleAttack ? CycleAttack : Dodge;
                return new LocalButtonStateData(isHeld, false, false, false, AttackPressDevice);
            }

            // Through the scene camera, so the production conversion back to the world is exercised.
            private Vector2 ReadAimScreenPosition()
            {
                if (!AimPoint.HasValue)
                {
                    return default;
                }

                Camera camera = Object.FindFirstObjectByType<LocalCameraComponent>().GetComponent<Camera>();
                return camera.WorldToScreenPoint(AimPoint.Value);
            }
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
    }
}
