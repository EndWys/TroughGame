using System;
using Cysharp.Threading.Tasks;
using Fusion;
using ProjectCore.Template;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    // Replaces the "Shutdown" button of the Fusion debug start window with a project leave through
    // INetworkSessionService: the SDK button reloads the scene outside Scene Flow (tg-18).
    // The SDK window stays responsible for starting a session and is shown only while disconnected.
    public sealed class NetworkSessionDebugGUIComponent : MonoBehaviour
    {
        [SerializeField] private FusionBootstrap _bootstrap;
        [SerializeField] private FusionBootstrapDebugGUI _startGUI;

        private INetworkSessionService _networkSessionService;
        private IDebugLogger<NetworkSessionFeature> _logger;

        [Inject]
        private void Construct(
            INetworkSessionService networkSessionService,
            IDebugLogger<NetworkSessionFeature> logger)
        {
            _networkSessionService = networkSessionService ?? throw new ArgumentNullException(nameof(networkSessionService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        private void Update()
        {
            RefreshStartGUI();
        }

        private void OnGUI()
        {
            // A start from the SDK window changes the stage inside OnGUI; hide its Shutdown in the same frame.
            RefreshStartGUI();

            FusionBootstrap.Stage stage = _bootstrap.CurrentStage;
            if (stage == FusionBootstrap.Stage.Disconnected ||
                !_bootstrap.ShouldShowGUI ||
                (_bootstrap.AutoHideGUI && stage == FusionBootstrap.Stage.AllConnected))
            {
                return;
            }

            GUISkin previousSkin = GUI.skin;
            GUI.skin = FusionScalableIMGUI.GetScaledSkin(
                _startGUI.BaseSkin, out float height, out float width, out _, out int margin, out float leftBoxMargin);

            GUILayout.BeginArea(new Rect(leftBoxMargin, margin, width, Screen.height));
            GUILayout.BeginVertical(GUI.skin.window);
            GUILayout.Label($"Fusion Status: {stage}", GUILayout.Height(height));

            GUI.enabled = stage == FusionBootstrap.Stage.AllConnected && !_networkSessionService.IsLeaving;
            if (GUILayout.Button("Leave Session", GUILayout.Height(height)))
            {
                LeaveAsync().Forget();
            }

            GUI.enabled = true;
            GUILayout.EndVertical();
            GUILayout.EndArea();

            GUI.skin = previousSkin;
        }

        private void RefreshStartGUI()
        {
            _startGUI.enabled = _bootstrap.CurrentStage == FusionBootstrap.Stage.Disconnected;
        }

        private async UniTaskVoid LeaveAsync()
        {
            try
            {
                Result result = await _networkSessionService.LeaveAsync(_bootstrap);
                if (result.IsFailure)
                {
                    _logger.LogError($"Failed to leave the network session: {result.FirstError.Message}");
                }
            }
            catch (Exception exception)
            {
                _logger.LogException(exception, "Failed to leave the network session.");
            }
        }
    }
}
