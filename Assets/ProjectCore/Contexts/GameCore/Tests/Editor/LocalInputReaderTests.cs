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
