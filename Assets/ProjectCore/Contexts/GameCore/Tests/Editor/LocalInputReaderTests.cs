using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ProjectCore.GameCore
{
    public sealed class LocalInputReaderTests
    {
        // Input System internal feature flag: outside Play Mode actions ignore device state without it.
        private const string PlayerUpdatesInEditModeFlag = "RUN_PLAYER_UPDATES_IN_EDIT_MODE";

        private InputActionAsset _inputActions;
        private LocalInputProvider _provider;

        [SetUp]
        public void SetUp()
        {
            _inputActions = ScriptableObject.CreateInstance<InputActionAsset>();
            InputActionMap gameplayMap = _inputActions.AddActionMap("Gameplay");
            gameplayMap.AddAction("Move", InputActionType.Value);
            gameplayMap.AddAction("Dodge", InputActionType.Button);

            _provider = new LocalInputProvider();
        }

        [TearDown]
        public void TearDown()
        {
            _provider.Dispose();
            UnityEngine.Object.DestroyImmediate(_inputActions);
        }

        [Test]
        public void InitializeEnablesConfiguredActions()
        {
            _provider.Initialize(_inputActions);

            Assert.That(_inputActions.enabled, Is.True);
            Assert.That(
                _provider.ReadValue<Vector2>("Gameplay/Move"),
                Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void DisposeAfterAFailedInitializeDoesNotThrow()
        {
            // Both actions get the path "Menu/Main/Open".
            _inputActions.AddActionMap("Menu").AddAction("Main/Open");
            _inputActions.AddActionMap("Menu/Main").AddAction("Open");
            Assert.Throws<InvalidOperationException>(() => _provider.Initialize(_inputActions));

            Assert.DoesNotThrow(() => _provider.Dispose());
        }

        [Test]
        public void ReadValueRejectsUnknownAction()
        {
            _provider.Initialize(_inputActions);

            Assert.Throws<KeyNotFoundException>(() =>
                _provider.ReadValue<Vector2>("Gameplay/Aim"));
        }

        [Test]
        public void CaptureMakesButtonStateReadableWithoutConsumingIt()
        {
            _provider.Initialize(_inputActions);
            _provider.Capture();

            LocalButtonStateData firstRead = _provider.ReadButton("Gameplay/Dodge");
            LocalButtonStateData secondRead = _provider.ReadButton("Gameplay/Dodge");

            Assert.That(firstRead.IsHeld, Is.False);
            Assert.That(firstRead.WasPressed, Is.False);
            Assert.That(secondRead.WasReleased, Is.False);
            Assert.That(firstRead.LastPressDevice, Is.EqualTo(LocalInputDeviceKind.Unknown));
        }

        [Test]
        public void CaptureKeepsTheDeviceOfTheLastPress()
        {
            InputAction attack = _inputActions.FindActionMap("Gameplay")
                .AddAction("Attack", InputActionType.Button);
            attack.AddBinding("<Mouse>/leftButton");
            attack.AddBinding("<Gamepad>/buttonWest");
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            InputSystem.settings.SetInternalFeatureFlag(PlayerUpdatesInEditModeFlag, true);

            try
            {
                _provider.Initialize(_inputActions);

                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                UpdateAndAssertAttack(true, LocalInputDeviceKind.KeyboardMouse);

                InputSystem.QueueStateEvent(mouse, new MouseState());
                UpdateAndAssertAttack(false, LocalInputDeviceKind.KeyboardMouse);

                InputSystem.QueueStateEvent(gamepad, new GamepadState(GamepadButton.West));
                UpdateAndAssertAttack(true, LocalInputDeviceKind.Gamepad);

                InputSystem.QueueStateEvent(gamepad, new GamepadState());
                UpdateAndAssertAttack(false, LocalInputDeviceKind.Gamepad);
            }
            finally
            {
                InputSystem.settings.SetInternalFeatureFlag(PlayerUpdatesInEditModeFlag, false);
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(gamepad);
            }
        }

        [Test]
        public void ActiveDeviceIsKeyboardAndMouseBeforeAnyInput()
        {
            _provider.Initialize(_inputActions);

            Assert.That(_provider.ActiveDevice, Is.EqualTo(LocalInputDeviceKind.KeyboardMouse));
        }

        [Test]
        public void AnyPressOrStickSwitchesTheActiveDevice()
        {
            WithDevices((keyboard, mouse, gamepad) =>
            {
                // Not bound to any game action.
                Send(gamepad, new GamepadState(GamepadButton.LeftShoulder), LocalInputDeviceKind.Gamepad);
                Send(keyboard, new KeyboardState(Key.Q), LocalInputDeviceKind.KeyboardMouse);
                Send(gamepad, new GamepadState(GamepadButton.DpadUp), LocalInputDeviceKind.Gamepad);
                Send(mouse, new MouseState().WithButton(MouseButton.Left), LocalInputDeviceKind.KeyboardMouse);
                Send(gamepad, new GamepadState { rightStick = Vector2.up }, LocalInputDeviceKind.Gamepad);
            });
        }

        [Test]
        public void ReleasesDoNotSwitchTheActiveDevice()
        {
            WithDevices((keyboard, mouse, gamepad) =>
            {
                Send(gamepad, new GamepadState(GamepadButton.South) { rightStick = Vector2.up },
                    LocalInputDeviceKind.Gamepad);
                Send(keyboard, new KeyboardState(Key.Q), LocalInputDeviceKind.KeyboardMouse);
                Send(gamepad, new GamepadState(), LocalInputDeviceKind.KeyboardMouse);
                Send(gamepad, new GamepadState(GamepadButton.South), LocalInputDeviceKind.Gamepad);
                Send(keyboard, new KeyboardState(), LocalInputDeviceKind.Gamepad);
            });
        }

        [Test]
        public void StickDriftInsideTheDeadZoneDoesNotSwitchTheActiveDevice()
        {
            WithDevices((keyboard, mouse, gamepad) =>
            {
                Send(gamepad, new GamepadState { leftStick = new Vector2(0f, 0.2f) },
                    LocalInputDeviceKind.KeyboardMouse);
                Send(gamepad, new GamepadState { rightStick = new Vector2(0.2f, 0f) },
                    LocalInputDeviceKind.KeyboardMouse);
                Send(gamepad, new GamepadState { rightStick = new Vector2(0.25f, 0f) },
                    LocalInputDeviceKind.Gamepad);
            });
        }

        [Test]
        public void MouseTakesOverFromTheGamepadOnlyByAMovementOfSeveralPixels()
        {
            WithDevices((keyboard, mouse, gamepad) =>
            {
                Send(mouse, new MouseState { position = new Vector2(100f, 100f) },
                    LocalInputDeviceKind.KeyboardMouse);
                Send(gamepad, new GamepadState(GamepadButton.South), LocalInputDeviceKind.Gamepad);
                Send(mouse, new MouseState { position = new Vector2(102f, 100f) }, LocalInputDeviceKind.Gamepad);
                Send(mouse, new MouseState { position = new Vector2(110f, 100f) },
                    LocalInputDeviceKind.KeyboardMouse);
            });
        }

        [Test]
        public void DisposedProviderIgnoresInput()
        {
            WithDevices((keyboard, mouse, gamepad) =>
            {
                _provider.Dispose();

                Send(gamepad, new GamepadState(GamepadButton.South), LocalInputDeviceKind.KeyboardMouse);
            });
        }

        [Test]
        public void InitializeRejectsSecondInitialization()
        {
            _provider.Initialize(_inputActions);

            Assert.Throws<InvalidOperationException>(() =>
                _provider.Initialize(_inputActions));
        }

        [Test]
        public void DisposeDisablesConfiguredActions()
        {
            _provider.Initialize(_inputActions);

            _provider.Dispose();

            Assert.That(_inputActions.enabled, Is.False);
        }

        private void WithDevices(Action<Keyboard, Mouse, Gamepad> scenario)
        {
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            InputSystem.settings.SetInternalFeatureFlag(PlayerUpdatesInEditModeFlag, true);

            try
            {
                _provider.Initialize(_inputActions);
                scenario(keyboard, mouse, gamepad);
            }
            finally
            {
                InputSystem.settings.SetInternalFeatureFlag(PlayerUpdatesInEditModeFlag, false);
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(gamepad);
            }
        }

        private void Send<TState>(InputDevice device, TState state, LocalInputDeviceKind expected)
            where TState : struct, IInputStateTypeInfo
        {
            InputSystem.QueueStateEvent(device, state);
            InputSystem.Update();

            Assert.That(_provider.ActiveDevice, Is.EqualTo(expected), $"{device.layout} {state}");
        }

        private void UpdateAndAssertAttack(bool wasPressed, LocalInputDeviceKind device)
        {
            InputSystem.Update();
            _provider.Capture();
            LocalButtonStateData state = _provider.ReadButton("Gameplay/Attack");

            Assert.That(state.WasPressed, Is.EqualTo(wasPressed));
            Assert.That(state.LastPressDevice, Is.EqualTo(device));
        }
    }
}
