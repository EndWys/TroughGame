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
        private Vector2 _stickDirection;

        [Inject]
        private void Construct(ILocalInputReader localInputReader, ILocalCamera localCamera)
        {
            _localInputReader = localInputReader ?? throw new ArgumentNullException(nameof(localInputReader));
            _localCamera = localCamera ?? throw new ArgumentNullException(nameof(localCamera));
        }

        public override void Spawned()
        {
            // Random until the stick is first deflected; chosen before any input is collected.
            _stickDirection = PlayerAimUtility.GetTurnDirection(UnityEngine.Random.value);
            base.Spawned();
        }

        public override void OnInput(NetworkRunner runner, NetworkInput input)
        {
            _localInputReader.Capture();
            SendLookToCamera();

            Vector2 moveDirection = _localInputReader.ReadValue<Vector2>(PlayerInputActionConstants.Move);
            // Remembered even while the mouse attacks, so the next gamepad attack knows the last direction.
            _stickDirection = PlayerAimUtility.GetStickDirection(
                _localInputReader.ReadValue<Vector2>(PlayerInputActionConstants.AimStick), _stickDirection);
            NetworkButtons buttons = default;
            SetButton(ref buttons, PlayerButton.Dodge, PlayerInputActionConstants.Dodge);
            SetButton(ref buttons, PlayerButton.Attack, PlayerInputActionConstants.Attack);
            SetButton(ref buttons, PlayerButton.CycleAttack, PlayerInputActionConstants.CycleAttack);

            input.Set(new PlayerInputData
            {
                MoveDirection = Vector2.ClampMagnitude(moveDirection, 1f),
                Buttons = buttons,
                // Read on every poll, so a buffered attack takes the aim of the moment it starts.
                Aim = ReadAim(_localInputReader.ReadButton(PlayerInputActionConstants.Attack).LastPressDevice),
                LookAim = ReadAim(_localInputReader.ActiveDevice),
            });
        }

        // Local presentation only: the camera follows the current stick, not the remembered direction.
        private void SendLookToCamera()
        {
            LocalInputDeviceKind device = _localInputReader.ActiveDevice;

            if (device == LocalInputDeviceKind.KeyboardMouse)
            {
                _localCamera.SetLookPoint(
                    _localInputReader.ReadValue<Vector2>(PlayerInputActionConstants.AimPoint));
                return;
            }

            _localCamera.SetLookStick(device == LocalInputDeviceKind.Gamepad
                ? _localInputReader.ReadValue<Vector2>(PlayerInputActionConstants.AimStick)
                : Vector2.zero);
        }

        private PlayerAimStateModel ReadAim(LocalInputDeviceKind device)
        {
            if (device == LocalInputDeviceKind.KeyboardMouse &&
                _localCamera.TryGetWorldPoint(
                    _localInputReader.ReadValue<Vector2>(PlayerInputActionConstants.AimPoint), out Vector2 point))
            {
                return new PlayerAimStateModel { Kind = PlayerAimKind.Point, Value = point };
            }

            if (device == LocalInputDeviceKind.Gamepad)
            {
                return new PlayerAimStateModel { Kind = PlayerAimKind.Direction, Value = _stickDirection };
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
