using IrCapture.Core.Input;
using IrCapture.Serial;
using IrCapture.ViewModels;

namespace IrCapture.AvaloniaUI;

/// <summary>Real serial ports for the view model. On Linux the user needs permission to read them (often the "dialout" group).</summary>
internal sealed class SerialSourceFactory : IInputSourceFactory
{
    public IReadOnlyList<string> GetPortNames() => SerialInputSource.GetPortNames();

    public IInputSource CreateSerial(string portName, int baudRate) => new SerialInputSource(portName, baudRate);
}
