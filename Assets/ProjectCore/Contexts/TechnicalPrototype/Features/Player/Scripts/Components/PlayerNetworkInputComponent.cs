using System;
using Fusion;
using ProjectCore.GameCore;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerNetworkInputComponent : BaseNetworkCallbacksBehaviour
    {
        private ILocalInputReader _localInputReader;

        private ILocalCamera _localCamera;

        [Inject]
        private void Construct(ILocalInputReader localInputReader, ILocalCamera localCamera)
        {
            _localInputReader = localInputReader ?? throw new ArgumentNullException(nameof(localInputReader));
            _localCamera = localCamera ?? throw new ArgumentNullException(nameof(localCamera));
        }

        public override void OnInput(NetworkRunner runner, NetworkInput input)
        {
            _localInputReader.Capture();

            Vector2 moveDirection = _localInputReader.ReadValue<Vector2>(PlayerInputActionConstants.Move);
            NetworkButtons buttons = default;
            SetButton(ref buttons, PlayerButton.Dodge, PlayerInputActionConstants.Dodge);
            SetButton(ref buttons, PlayerButton.Attack, PlayerInputActionConstants.Attack);
            SetButton(ref buttons, PlayerButton.CycleAttack, PlayerInputActionConstants.CycleAttack);

            input.Set(new PlayerInputData
            {
                MoveDirection = Vector2.ClampMagnitude(moveDirection, 1f),
                Buttons = buttons,
                Aim = ReadAim(),
            });
        }

        // Read on every poll, so a buffered attack takes the aim of the moment it starts.
        private PlayerAimStateModel ReadAim()
        {
            LocalInputDeviceKind device =
                _localInputReader.ReadButton(PlayerInputActionConstants.Attack).LastPressDevice;

            if (device == LocalInputDeviceKind.KeyboardMouse &&
                _localCamera.TryGetWorldPoint(
                    _localInputReader.ReadValue<Vector2>(PlayerInputActionConstants.AimPoint), out Vector2 point))
            {
                return new PlayerAimStateModel { Kind = PlayerAimKind.Point, Value = point };
            }

            return default;
        }

        private void SetButton(ref NetworkButtons buttons, PlayerButton button, string actionName)
        {
            LocalButtonStateData state = _localInputReader.ReadButton(actionName);

            // A tap shorter than one input poll must still reach the simulation.
            buttons.Set(button, state.IsHeld || state.WasPressed);
        }
    }
}
