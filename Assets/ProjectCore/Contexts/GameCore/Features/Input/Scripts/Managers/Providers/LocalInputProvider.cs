using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ProjectCore.GameCore
{
    public sealed class LocalInputProvider : ILocalInputReader, IDisposable
    {
        // A nudged desk or a noisy sensor must not take the aim away from the gamepad.
        private const float MinMouseMovePixels = 4f;

        private readonly Dictionary<string, InputAction> _actions =
            new Dictionary<string, InputAction>(StringComparer.Ordinal);
        private readonly Dictionary<Guid, ButtonInputState> _buttonStates =
            new Dictionary<Guid, ButtonInputState>();

        private InputActionAsset _inputActions;
        private bool _hasCapturedSample;
        private InputAction _activity;
        private Vector2 _mouseAnchor;

        public LocalInputDeviceKind ActiveDevice { get; private set; } = LocalInputDeviceKind.KeyboardMouse;

        public void Initialize(InputActionAsset inputActions)
        {
            if (inputActions == null)
            {
                throw new ArgumentNullException(nameof(inputActions));
            }

            if (_inputActions != null)
            {
                throw new InvalidOperationException(
                    "LocalInputProvider is already initialized.");
            }

            _inputActions = inputActions;

            foreach (InputActionMap actionMap in _inputActions.actionMaps)
            {
                foreach (InputAction action in actionMap.actions)
                {
                    string actionPath = GetActionPath(action);
                    if (!_actions.TryAdd(actionPath, action))
                    {
                        throw new InvalidOperationException(
                            $"Input action path '{actionPath}' is duplicated.");
                    }

                    _buttonStates.Add(action.id, new ButtonInputState());
                    action.started += OnActionStarted;
                    action.performed += OnActionPerformed;
                    action.canceled += OnActionCanceled;
                }
            }

            _inputActions.Enable();
            StartActivityTracking();
        }

        public void Capture()
        {
            EnsureInitialized();

            foreach (InputAction action in _actions.Values)
            {
                ButtonInputState buttonState = _buttonStates[action.id];
                buttonState.CapturedState = new LocalButtonStateData(
                    action.IsPressed(),
                    buttonState.WasPressed,
                    buttonState.WasReleased,
                    buttonState.WasPerformed,
                    buttonState.LastPressDevice);
                buttonState.ResetTransitions();
            }

            _hasCapturedSample = true;
        }

        public T ReadValue<T>(string actionPath) where T : struct
        {
            return GetAction(actionPath).ReadValue<T>();
        }

        public LocalButtonStateData ReadButton(string actionPath)
        {
            if (!_hasCapturedSample)
            {
                throw new InvalidOperationException(
                    "LocalInputProvider must capture a sample before reading buttons.");
            }

            InputAction action = GetAction(actionPath);
            return _buttonStates[action.id].CapturedState;
        }

        public void Dispose()
        {
            if (_inputActions == null)
            {
                return;
            }

            foreach (InputAction action in _actions.Values)
            {
                action.started -= OnActionStarted;
                action.performed -= OnActionPerformed;
                action.canceled -= OnActionCanceled;
            }

            // Missing when Initialize failed before the activity tracking started.
            if (_activity != null)
            {
                _activity.performed -= OnActivityPerformed;
                _activity.Disable();
                _activity.Dispose();
                _activity = null;
            }

            _inputActions.Disable();
            _buttonStates.Clear();
            _actions.Clear();
            _inputActions = null;
            _hasCapturedSample = false;
        }

        private InputAction GetAction(string actionPath)
        {
            if (string.IsNullOrWhiteSpace(actionPath))
            {
                throw new ArgumentException(
                    "Input action path must not be empty.",
                    nameof(actionPath));
            }

            if (_inputActions == null)
            {
                throw new InvalidOperationException(
                    "LocalInputProvider is not initialized.");
            }

            return _actions.TryGetValue(actionPath, out InputAction action)
                ? action
                : throw new KeyNotFoundException(
                    $"Input action '{actionPath}' is not registered.");
        }

        private void EnsureInitialized()
        {
            if (_inputActions == null)
            {
                throw new InvalidOperationException(
                    "LocalInputProvider is not initialized.");
            }
        }

        private void OnActionStarted(InputAction.CallbackContext context)
        {
            ButtonInputState buttonState = _buttonStates[context.action.id];
            buttonState.WasPressed = true;
            buttonState.LastPressDevice = LocalInputDeviceUtility.GetKind(context.control?.device);
        }

        private void OnActionPerformed(InputAction.CallbackContext context)
        {
            _buttonStates[context.action.id].WasPerformed = true;
        }

        private void OnActionCanceled(InputAction.CallbackContext context)
        {
            _buttonStates[context.action.id].WasReleased = true;
        }

        // Not a gameplay command: it hears every control, bound to a game action or not.
        private void StartActivityTracking()
        {
            ActiveDevice = LocalInputDeviceKind.KeyboardMouse;
            _activity = new InputAction("DeviceActivity", InputActionType.PassThrough);
            _activity.AddBinding("<Keyboard>/<Key>");
            _activity.AddBinding("<Mouse>/<Button>");
            _activity.AddBinding("<Mouse>/position");
            _activity.AddBinding("<Gamepad>/<Button>");
            _activity.AddBinding("<Gamepad>/<Stick>");
            _activity.AddBinding("<Gamepad>/<Dpad>");
            _activity.performed += OnActivityPerformed;
            _activity.Enable();
        }

        private void OnActivityPerformed(InputAction.CallbackContext context)
        {
            InputControl control = context.control;
            bool isActive = control switch
            {
                // Releases are not activity.
                ButtonControl button => button.isPressed,
                Vector2Control position when control.device is Mouse => HasMouseMoved(position.ReadValue()),
                // The value is already past the stick dead zone, so this doubles it like the game actions do.
                Vector2Control stick => stick.ReadValue().magnitude > InputSystem.settings.defaultDeadzoneMin,
                _ => false,
            };

            if (!isActive)
            {
                return;
            }

            ActiveDevice = LocalInputDeviceUtility.GetKind(control.device);

            if (ActiveDevice == LocalInputDeviceKind.Gamepad)
            {
                _mouseAnchor = Mouse.current?.position.ReadValue() ?? default;
            }
        }

        private bool HasMouseMoved(Vector2 position) =>
            ActiveDevice == LocalInputDeviceKind.KeyboardMouse ||
            (position - _mouseAnchor).sqrMagnitude >= MinMouseMovePixels * MinMouseMovePixels;

        private static string GetActionPath(InputAction action)
        {
            return $"{action.actionMap.name}/{action.name}";
        }

        private sealed class ButtonInputState
        {
            public bool WasPressed { get; set; }
            public bool WasReleased { get; set; }
            public bool WasPerformed { get; set; }
            public LocalInputDeviceKind LastPressDevice { get; set; }
            public LocalButtonStateData CapturedState { get; set; }

            public void ResetTransitions()
            {
                WasPressed = false;
                WasReleased = false;
                WasPerformed = false;
            }
        }
    }
}
