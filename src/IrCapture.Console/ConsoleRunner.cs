using System.Collections.Concurrent;
using IrCapture.Core.Capture;

namespace IrCapture.ConsoleApp;

/// <summary>
/// The text front end. It only calls <see cref="CaptureSession"/> commands and listens to its events;
/// everything about capturing lives in the core library.
/// </summary>
internal sealed class ConsoleRunner
{
    private readonly CaptureSession _session;
    private readonly string _jsonPath;
    private readonly string _yamlPath;
    private readonly ConcurrentQueue<NameRequestedArgs> _nameRequests = new();
    private readonly object _outputLock = new();
    private volatile bool _quit;
    private volatile bool _serialFailed;
    private volatile bool _readingLine;
    private volatile IReadOnlyList<string> _commonProtocols = Array.Empty<string>();

    public ConsoleRunner(CaptureSession session, string jsonPath, string yamlPath)
    {
        _session = session;
        _jsonPath = jsonPath;
        _yamlPath = yamlPath;

        // Events arrive on the serial thread or this thread, so handlers only print or enqueue.
        _session.PressDetected += OnPressDetected;
        _session.CountChanged += a => Print($"  [{a.Count}/{a.Required}] {a.Frame}");
        _session.NameRequested += a => _nameRequests.Enqueue(a);
        _session.DiscoveryChanged += OnDiscoveryChanged;
        _session.ButtonsChanged += () => Print($"  saved {_session.GetButtons().Count} button(s) to {_yamlPath}");
        _session.Notice += OnNotice;
    }

    public void RequestQuit() => _quit = true;

    public void SerialFailed() => _serialFailed = true;

    public void Print(string text)
    {
        lock (_outputLock)
        {
            Console.WriteLine(text);
        }
    }

    public void Run()
    {
        PrintHelp();
        PrintStatus();

        while (!_quit && !_serialFailed)
        {
            _session.Tick();

            if (_nameRequests.TryDequeue(out var request))
            {
                PromptForName(request);
                while (_nameRequests.TryDequeue(out _))
                {
                    // Drop any stale request left over from before the prompt.
                }

                continue;
            }

            if (Console.KeyAvailable)
            {
                HandleKey(Console.ReadKey(intercept: true).KeyChar);
            }
            else
            {
                Thread.Sleep(30);
            }
        }
    }

    // ---- Events -------------------------------------------------------------------------------

    private void OnPressDetected(PressDetectedArgs args)
    {
        if (args.Mode != SessionMode.Discovery)
        {
            return;   // in capture mode the count lines are the feedback
        }

        foreach (var frame in args.Press.Frames)
        {
            Print($"  {frame}");
        }
    }

    private void OnDiscoveryChanged(DiscoveryChangedArgs args)
    {
        _commonProtocols = args.CommonProtocols;

        if (args.PressesSeen == 0)
        {
            return;
        }

        var tally = string.Join(", ", args.Tally.OrderByDescending(t => t.Value).Select(t => $"{t.Key} {t.Value}/{args.PressesSeen}"));
        Print($"  decoded as: {tally}");
        if (args.CommonProtocols.Count > 0)
        {
            Print($"  on every press so far: {string.Join(", ", args.CommonProtocols)}  (press 'p' to choose one)");
        }
    }

    private void OnNotice(NoticeArgs args)
    {
        if (_readingLine && args.Level == NoticeLevel.Info)
        {
            return;   // don't clutter a prompt the user is typing into
        }

        var prefix = args.Level switch
        {
            NoticeLevel.Warning => "warning: ",
            NoticeLevel.Error => "error: ",
            _ => string.Empty,
        };

        Print($"  {prefix}{args.Message}");
    }

    // ---- Keys ---------------------------------------------------------------------------------

    private void HandleKey(char key)
    {
        switch (char.ToLowerInvariant(key))
        {
            case 'q':
                _quit = true;
                break;

            case 'h':
            case '?':
                PrintHelp();
                break;

            case 's':
                PrintStatus();
                break;

            case 'd':
                if (_session.Mode == SessionMode.Discovery)
                {
                    _session.ResetDiscovery();
                }
                else
                {
                    _session.SetMode(SessionMode.Discovery);
                }

                Print("Discovery mode: press a few different buttons to see which protocols decode on every press.");
                break;

            case 'p':
                ChooseProtocol();
                break;

            case 'c':
                if (string.IsNullOrWhiteSpace(_session.Protocol))
                {
                    Print("Choose a protocol first: press 'd' to discover, then 'p' to choose.");
                }
                else
                {
                    _session.SetMode(SessionMode.Capture);
                    Print($"Capture mode ({_session.Protocol}): press a button {_session.RequiredPresses} times.");
                }

                break;

            case 'x':
                _session.Cancel();
                Print("  cancelled");
                break;

            case 'l':
                ListButtons();
                break;

            case 'k':
                DeleteButton();
                break;
        }
    }

    private void ChooseProtocol()
    {
        var common = _commonProtocols;
        Print(common.Count > 0
            ? "Protocols that decoded on every press:"
            : "No protocol has decoded on every press yet (press 'd' and try a few buttons). You can still type a name.");

        for (var i = 0; i < common.Count; i++)
        {
            Print($"  {i + 1}. {common[i]}");
        }

        var answer = ReadLine("Number or protocol name (blank to cancel): ");
        if (string.IsNullOrWhiteSpace(answer))
        {
            return;
        }

        var chosen = int.TryParse(answer, out var number) && number >= 1 && number <= common.Count
            ? common[number - 1]
            : answer.Trim();

        _session.SelectProtocol(chosen);
        _session.SetMode(SessionMode.Capture);
        Print($"Capture mode ({chosen}): press a button {_session.RequiredPresses} times.");
    }

    private void ListButtons()
    {
        var buttons = _session.GetButtons();
        if (buttons.Count == 0)
        {
            Print("No buttons yet.");
            return;
        }

        foreach (var button in buttons)
        {
            var parameters = string.Join(", ", button.Parameters.Select(p => $"{p.Key}={p.Value}"));
            Print($"  {button.Name}: {button.Protocol} {parameters}");
        }
    }

    private void DeleteButton()
    {
        var name = ReadLine("Name of the button to delete (blank to cancel): ");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        Print(_session.Delete(name.Trim()) ? "  deleted" : "  no button with that name");
    }

    private void PromptForName(NameRequestedArgs request)
    {
        while (_session.State == CaptureState.AwaitingName)
        {
            var suggestion = request.SuggestedName;
            var prompt = suggestion is null
                ? "Name for this button (/cancel to discard): "
                : $"Name for this button [{suggestion}] (Enter keeps it, /cancel discards): ";

            var typed = ReadLine(prompt);
            if (typed is null || typed.Trim().Equals("/cancel", StringComparison.OrdinalIgnoreCase))
            {
                _session.Cancel();
                Print("  cancelled");
                return;
            }

            var name = string.IsNullOrWhiteSpace(typed) ? suggestion : typed;
            if (name is null)
            {
                continue;   // nothing typed and nothing suggested: ask again
            }

            if (_session.SubmitName(name))
            {
                return;
            }
        }
    }

    // ---- Output -------------------------------------------------------------------------------

    private string? ReadLine(string prompt)
    {
        lock (_outputLock)
        {
            Console.Write(prompt);
        }

        _readingLine = true;
        try
        {
            return Console.ReadLine();
        }
        finally
        {
            _readingLine = false;
        }
    }

    private void PrintHelp()
    {
        Print("Keys:  d discovery   p choose protocol   c capture   x cancel the current button");
        Print("       l list buttons   k delete a button   s status   h help   q quit");
    }

    private void PrintStatus()
    {
        var protocol = _session.Protocol ?? "(none yet)";
        Print($"Remote: {_session.RemoteName}   Mode: {_session.Mode}   Protocol: {protocol}   Buttons: {_session.GetButtons().Count}");
        if (_session.DeviceId is { } deviceId)
        {
            Print($"Device ID: {deviceId}");
        }

        Print($"Files:  {_jsonPath}");
        Print($"        {_yamlPath}");

        Print(_session.Mode == SessionMode.Discovery
            ? "Press a few different buttons on the remote to see which protocols decode."
            : $"Press a button {_session.RequiredPresses} times, then name it.");
    }
}
