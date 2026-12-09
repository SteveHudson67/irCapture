namespace IrCapture.Core.Input;

/// <summary>
/// Where log lines come from. v1 has a serial-port implementation; a Home Assistant
/// event source could be added later without touching the rest of the core.
/// Events may be raised on a background thread.
/// </summary>
public interface IInputSource : IDisposable
{
    event Action<string>? LineReceived;

    event Action<string>? Error;

    bool IsOpen { get; }

    void Open();

    void Close();
}
