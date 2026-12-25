namespace ProjectCore.GameCore
{
    public interface ILocalInputReader
    {
        /// <summary>Kind of the device with the last real activity; keyboard and mouse before any input.</summary>
        LocalInputDeviceKind ActiveDevice { get; }

        void Capture();

        T ReadValue<T>(string actionPath) where T : struct;

        LocalButtonStateData ReadButton(string actionPath);
    }
}
