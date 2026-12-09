using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using Fusion;
using ProjectCore.Template;
using Shared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    // Leaves the Fusion session and reloads the gameplay scene through Scene Flow, so the new scene
    // context is initialized by its IGameSceneLifecycle. FusionBootstrap.ShutdownAll reloads the scene
    // with SceneManager directly and leaves the scene features uninitialized (tg-18).
    public sealed class NetworkSessionService : INetworkSessionService
    {
        private readonly ISceneFlowService _sceneFlowService;

        public NetworkSessionService(ISceneFlowService sceneFlowService)
        {
            _sceneFlowService = sceneFlowService ?? throw new ArgumentNullException(nameof(sceneFlowService));
        }

        public bool IsLeaving { get; private set; }

        public async UniTask<Result> LeaveAsync(FusionBootstrap bootstrap)
        {
            if (bootstrap == null)
            {
                throw new ArgumentNullException(nameof(bootstrap));
            }

            if (IsLeaving)
            {
                return Result.Failure(NetworkSessionErrors.LeaveInProgress());
            }

            // Leaving while Fusion is still starting would skip runners that are not running yet.
            if (bootstrap.CurrentStage != FusionBootstrap.Stage.AllConnected)
            {
                return Result.Failure(NetworkSessionErrors.NotConnected(bootstrap.CurrentStage.ToString()));
            }

            // Check before the session is torn down: a refused reload must leave the session intact.
            if (_sceneFlowService.IsTransitioning)
            {
                return Result.Failure(NetworkSessionErrors.SceneTransitionInProgress());
            }

            IsLeaving = true;

            try
            {
                await ShutdownRunnersAsync();
                DestroyBootstrap(bootstrap);

                // The scene container that owns this service is replaced by the reload, so the
                // transition is bound to the application lifetime instead of the scene lifetime.
                return await _sceneFlowService.LoadAsync<TechnicalPrototypeScene, EmptySceneSettings>(
                    EmptySceneSettings.Instance,
                    Application.exitCancellationToken);
            }
            finally
            {
                IsLeaving = false;
            }
        }

        private static async UniTask ShutdownRunnersAsync()
        {
            foreach (NetworkRunner runner in NetworkRunner.Instances.ToList())
            {
                if (runner != null && runner.IsRunning)
                {
                    await runner.Shutdown();
                }
            }
        }

        // After a start FusionBootstrap keeps itself and its runner prefab copy in DontDestroyOnLoad;
        // the reloaded scene brings its own bootstrap.
        private static void DestroyBootstrap(FusionBootstrap bootstrap)
        {
            if (bootstrap.RunnerPrefab != null)
            {
                Object.Destroy(bootstrap.RunnerPrefab.gameObject);
            }

            Object.Destroy(bootstrap.gameObject);
        }
    }
}
