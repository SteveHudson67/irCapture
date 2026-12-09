namespace IrCapture.Core.Input;

/// <summary>
/// Feeds log lines from a text file, so the front ends can be tried without any hardware.
/// A blank line pauses (so the preceding lines form one button press); lines starting with # are comments.
/// Events are raised on a background thread.
/// </summary>
public sealed class ReplayInputSource : IInputSource
{
    private readonly IReadOnlyList<string> _lines;
    private readonly TimeSpan _blankLinePause;
    private readonly TimeSpan _lineDelay;
    private Thread? _thread;
    private volatile bool _stop;
    private volatile bool _running;

    public ReplayInputSource(IEnumerable<string> lines, TimeSpan? blankLinePause = null, TimeSpan? lineDelay = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        _lines = lines.ToArray();
        _blankLinePause = blankLinePause ?? TimeSpan.FromMilliseconds(600);
        _lineDelay = lineDelay ?? TimeSpan.FromMilliseconds(2);
    }

    public event Action<string>? LineReceived;

    public event Action<string>? Error;

    /// <summary>True while lines are still being played.</summary>
    public bool IsOpen => _running;

    public static ReplayInputSource FromFile(string path, TimeSpan? blankLinePause = null, TimeSpan? lineDelay = null) =>
        new(File.ReadAllLines(path), blankLinePause, lineDelay);

    public void Open()
    {
        if (_running)
        {
            return;
        }

        _stop = false;
        _running = true;
        _thread = new Thread(Play)
        {
            IsBackground = true,
            Name = "IrCapture replay",
        };
        _thread.Start();
    }

    public void Close()
    {
        _stop = true;
        _thread?.Join(1000);
        _thread = null;
        _running = false;
    }

    public void Dispose() => Close();

    private void Play()
    {
        try
        {
            foreach (var line in _lines)
            {
                if (_stop)
                {
                    break;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    Wait(_blankLinePause);
                    continue;
                }

                if (line.TrimStart().StartsWith('#'))
                {
                    continue;
                }

                LineReceived?.Invoke(line);
                Wait(_lineDelay);
            }
        }
        catch (Exception ex)
        {
            Error?.Invoke(ex.Message);
        }
        finally
        {
            _running = false;
        }
    }

    // Sleeps in short slices so Close() is noticed quickly.
    private void Wait(TimeSpan total)
    {
        var remaining = total;
        var slice = TimeSpan.FromMilliseconds(25);
        while (remaining > TimeSpan.Zero && !_stop)
        {
            var step = remaining < slice ? remaining : slice;
            Thread.Sleep(step);
            remaining -= step;
        }
    }
}
