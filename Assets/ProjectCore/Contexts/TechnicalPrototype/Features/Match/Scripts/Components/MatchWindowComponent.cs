using System;
using Fusion;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    // Host-only debug-style window of the prototype match; a client never sees it.
    public sealed class MatchWindowComponent : MonoBehaviour
    {
        [SerializeField] private GUISkin _skin;
        [SerializeField] private KeyCode _toggleKey = KeyCode.F6;

        private IMatchController _matchController;
        private MatchState _lastState;
        private bool _isOpen;

        public bool IsOpen => _isOpen;

        /// <summary>True when the last OnGUI call drew the window.</summary>
        public bool IsDrawn { get; private set; }

        [Inject]
        private void Construct(IMatchController matchController)
        {
            _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
        }

        private void Update()
        {
            if (!_matchController.CanControl)
            {
                _isOpen = false;
                IsDrawn = false;
                _lastState = MatchState.Waiting;
                return;
            }

            Refresh(togglePressed: false);
        }

        private void OnGUI()
        {
            IsDrawn = false;

            if (!_matchController.CanControl)
            {
                return;
            }

            Event current = Event.current;

            if (current.type == EventType.KeyDown && current.keyCode == _toggleKey)
            {
                Refresh(togglePressed: true);
                current.Use();
                // The layout pass of this event did not include the new visibility.
                return;
            }

            if (_isOpen)
            {
                Draw();
            }
        }

        private void Refresh(bool togglePressed)
        {
            MatchState state = _matchController.State;
            _isOpen = MatchWindowUtility.ResolveIsOpen(_isOpen, togglePressed, _lastState, state);
            _lastState = state;
        }

        private void Draw()
        {
            GUISkin previousSkin = GUI.skin;
            GUI.skin = FusionScalableIMGUI.GetScaledSkin(
                _skin, out float height, out float width, out _, out int margin, out float leftBoxMargin);

            // Top-right corner: the Fusion session panel occupies the top-left one.
            GUILayout.BeginArea(new Rect(Screen.width - width - leftBoxMargin, margin, width, Screen.height));
            GUILayout.BeginVertical(GUI.skin.window);
            MatchState state = _matchController.State;
            GUILayout.Label($"Match: {state}", GUILayout.Height(height));

            if (state == MatchState.Waiting && GUILayout.Button("Start", GUILayout.Height(height)))
            {
                _matchController.RequestStart();
            }
            else if (state == MatchState.Defeated && GUILayout.Button("Restart", GUILayout.Height(height)))
            {
                _matchController.RequestRestart();
            }

            GUILayout.EndVertical();
            GUILayout.EndArea();

            GUI.skin = previousSkin;
            IsDrawn = true;
        }
    }
}
