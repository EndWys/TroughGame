using UnityEngine.InputSystem;

namespace ProjectCore.GameCore
{
    /// <summary>Kind of the device behind an input control.</summary>
    public static class LocalInputDeviceUtility
    {
        public static LocalInputDeviceKind GetKind(InputDevice device)
        {
            return device switch
            {
                Keyboard _ => LocalInputDeviceKind.KeyboardMouse,
                Pointer _ => LocalInputDeviceKind.KeyboardMouse,
                UnityEngine.InputSystem.Gamepad _ => LocalInputDeviceKind.Gamepad,
                _ => LocalInputDeviceKind.Unknown,
            };
        }
    }
}
