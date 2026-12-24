using NUnit.Framework;
using UnityEngine.InputSystem;

namespace ProjectCore.GameCore
{
    public sealed class LocalInputDeviceUtilityTests
    {
        [Test]
        public void MouseAndKeyboardAreOneKind()
        {
            AssertKind<Mouse>(LocalInputDeviceKind.KeyboardMouse);
            AssertKind<Keyboard>(LocalInputDeviceKind.KeyboardMouse);
        }

        [Test]
        public void GamepadIsItsOwnKind()
        {
            AssertKind<Gamepad>(LocalInputDeviceKind.Gamepad);
        }

        [Test]
        public void OtherAndMissingDevicesAreUnknown()
        {
            AssertKind<Joystick>(LocalInputDeviceKind.Unknown);
            Assert.That(LocalInputDeviceUtility.GetKind(null), Is.EqualTo(LocalInputDeviceKind.Unknown));
        }

        private static void AssertKind<TDevice>(LocalInputDeviceKind expected) where TDevice : InputDevice
        {
            TDevice device = InputSystem.AddDevice<TDevice>();

            try
            {
                Assert.That(LocalInputDeviceUtility.GetKind(device), Is.EqualTo(expected));
            }
            finally
            {
                InputSystem.RemoveDevice(device);
            }
        }
    }
}
