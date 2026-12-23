namespace ProjectCore.GameCore
{
    public readonly struct LocalButtonStateData
    {
        public LocalButtonStateData(
            bool isHeld,
            bool wasPressed,
            bool wasReleased,
            bool wasPerformed,
            LocalInputDeviceKind lastPressDevice = LocalInputDeviceKind.Unknown)
        {
            IsHeld = isHeld;
            WasPressed = wasPressed;
            WasReleased = wasReleased;
            WasPerformed = wasPerformed;
            LastPressDevice = lastPressDevice;
        }

        public bool IsHeld { get; }
        public bool WasPressed { get; }
        public bool WasReleased { get; }
        public bool WasPerformed { get; }

        /// <summary>Device of the latest press; kept after the button is released.</summary>
        public LocalInputDeviceKind LastPressDevice { get; }
    }
}
