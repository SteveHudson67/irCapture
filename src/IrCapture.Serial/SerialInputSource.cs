using System.IO.Ports;
using System.Text;
using IrCapture.Core.Input;

namespace IrCapture.Serial;

/// <summary>
/// Reads ESPHome log lines from a USB serial port on a background thread.
/// <see cref="LineReceived"/> and <see cref="Error"/> are raised on that thread.
/// </summary>
public sealed class SerialInputSource : IInputSource
{
    private readonly string _portName;
    private readonly int _baudRate;
    private readonly bool _assertDtr;
    private SerialPort? _port;
    private Thread? _thread;
    private volatile bool _stop;

    /// <param name="assertDtr">
    /// Some USB serial devices only send data once DTR is asserted. Leave it off unless no lines arrive:
    /// toggling DTR/RTS can reset some ESP32 boards.
    /// </param>
    public SerialInputSource(string portName, int baudRate = 115200, bool assertDtr = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        _portName = portName;
        _baudRate = baudRate;
        _assertDtr = assertDtr;
    }

    public event Action<string>? LineReceived;

    public event Action<string>? Error;

    public bool IsOpen => _port?.IsOpen == true;

    public static IReadOnlyList<string> GetPortNames() =>
        SerialPort.GetPortNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();

    public void Open()
    {
        if (IsOpen)
        {
            return;
        }

        var port = new SerialPort(_portName, _baudRate)
        {
            NewLine = "\n",
            ReadTimeout = 250,
            Encoding = Encoding.UTF8,
            DtrEnable = _assertDtr,
        };

        port.Open();

        _port = port;
        _stop = false;
        _thread = new Thread(() => ReadLoop(port))
        {
            IsBackground = true,
            Name = "IrCapture serial reader",
        };
        _thread.Start();
    }

    public void Close()
    {
        _stop = true;

        try
        {
            _port?.Close();
        }
        catch (Exception)
        {
            // Closing a port that was unplugged can throw; there is nothing useful to do about it.
        }

        _thread?.Join(500);
        _thread = null;
        _port = null;
    }

    public void Dispose() => Close();

    private void ReadLoop(SerialPort port)
    {
        while (!_stop)
        {
            try
            {
                var line = port.ReadLine();
                LineReceived?.Invoke(line.TrimEnd('\r'));
            }
            catch (TimeoutException)
            {
                // No complete line yet; check the stop flag and try again.
            }
            catch (Exception ex) when (!_stop)
            {
                Error?.Invoke(ex.Message);
                break;
            }
            catch (Exception)
            {
                break;   // closing the port while a read was pending
            }
        }
    }
}
