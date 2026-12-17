using IrCapture.Core.Model;
using IrCapture.Core.Parsing;
using IrCapture.Core.Storage;

namespace IrCapture.Core.Capture;

/// <summary>
/// The UI-independent heart of the program: feed it serial log lines and call <see cref="Tick"/> regularly;
/// it groups frames into presses, counts repeated presses, asks for a name, and keeps the master list.
///
/// Front ends only call the command methods and listen to the events. Events are raised after the
/// internal lock is released, on whichever thread called <see cref="ProcessLine"/> or <see cref="Tick"/>
/// (usually a background thread), so a front end must marshal them onto its own UI thread.
/// </summary>
public sealed class CaptureSession
{
    private readonly object _gate = new();
    private readonly List<Action> _pending = new();
    private readonly RemoteProject _project;
    private readonly SessionOptions _options;
    private readonly Func<DateTime> _clock;
    private readonly IProjectWriter? _writer;
    private readonly PressGrouper _grouper;
    private readonly LogLineReader _reader = new();
    private bool _warnedMultiFrame;   // the multi-frame warning is shown once per protocol, not on every press
    private readonly Dictionary<string, int> _tally = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<DecodedFrame>> _distinct = new(StringComparer.OrdinalIgnoreCase);

    private SessionMode _mode;
    private CaptureState _state = CaptureState.Waiting;
    private int _count;
    private DecodedFrame? _current;
    private int _pressesSeen;

    public CaptureSession(
        RemoteProject project,
        SessionOptions? options = null,
        Func<DateTime>? clock = null,
        IProjectWriter? writer = null)
    {
        ArgumentNullException.ThrowIfNull(project);

        _project = project;
        _options = options ?? SessionOptions.Default;
        if (_options.RequiredPresses < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "At least one press is required.");
        }

        _clock = clock ?? (() => DateTime.UtcNow);
        _writer = writer;
        _grouper = new PressGrouper(_options.PressGap);

        // A remote with no protocol yet starts in discovery; otherwise go straight to capturing.
        _mode = string.IsNullOrWhiteSpace(project.Protocol) ? SessionMode.Discovery : SessionMode.Capture;
    }

    // ---- Events -------------------------------------------------------------------------------

    public event Action<PressDetectedArgs>? PressDetected;

    public event Action<CountChangedArgs>? CountChanged;

    public event Action<NameRequestedArgs>? NameRequested;

    public event Action<DiscoveryChangedArgs>? DiscoveryChanged;

    /// <summary>The master list changed and has been saved.</summary>
    public event Action? ButtonsChanged;

    /// <summary>Mode, protocol, state or count changed. Re-read the properties to refresh the display.</summary>
    public event Action? StateChanged;

    public event Action<NoticeArgs>? Notice;

    // ---- State (thread-safe snapshots) --------------------------------------------------------

    public SessionMode Mode { get { lock (_gate) { return _mode; } } }

    public CaptureState State { get { lock (_gate) { return _state; } } }

    public int Count { get { lock (_gate) { return _count; } } }

    public int RequiredPresses => _options.RequiredPresses;

    public string? Protocol { get { lock (_gate) { return _project.Protocol; } } }

    public string RemoteName { get { lock (_gate) { return _project.Name; } } }

    public string? DeviceId { get { lock (_gate) { return _project.DeviceId; } } }

    public int RepeatTimes { get { lock (_gate) { return _project.RepeatTimes; } } }

    public int RepeatWaitMs { get { lock (_gate) { return _project.RepeatWaitMs; } } }

    public IReadOnlyList<ButtonCode> GetButtons()
    {
        lock (_gate)
        {
            return _project.Buttons.Select(b => b.Clone()).ToList();
        }
    }

    // ---- Input --------------------------------------------------------------------------------

    /// <summary>Feeds one line of serial output. Lines that are not decoded frames are ignored.</summary>
    public void ProcessLine(string? line)
    {
        Locked(() =>
        {
            // A Pronto dump spans several lines, so the reader keeps state between calls.
            if (!_reader.TryRead(line, out var frame) || frame is null)
            {
                return;
            }

            var finished = _grouper.Add(frame, _clock());
            if (finished is not null)
            {
                HandlePress(finished);
            }
        });
    }

    /// <summary>Call every 20-50 ms so a finished press is noticed even when no further frame arrives.</summary>
    public void Tick()
    {
        Locked(() =>
        {
            var finished = _grouper.Poll(_clock());
            if (finished is not null)
            {
                HandlePress(finished);
            }
        });
    }

    // ---- Commands -----------------------------------------------------------------------------

    public void SetMode(SessionMode mode)
    {
        Locked(() =>
        {
            if (_mode == mode)
            {
                return;
            }

            _mode = mode;
            ResetCapture();
            if (mode == SessionMode.Discovery)
            {
                ResetDiscoveryCore();
                RaiseDiscovery();
            }

            Changed();
        });
    }

    /// <summary>Chooses the protocol used for captures. Pass null to clear it.</summary>
    public void SelectProtocol(string? protocol)
    {
        Locked(() =>
        {
            var clean = string.IsNullOrWhiteSpace(protocol) ? null : protocol.Trim();
            if (string.Equals(_project.Protocol, clean, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _project.Protocol = clean;
            _warnedMultiFrame = false;
            ResetCapture();
            TryPersist();
            Changed();
        });
    }

    /// <summary>Sets the optional ESPHome sub-device id (cleaned to a valid identifier). Null or blank clears it.</summary>
    public void SetDeviceId(string? deviceId)
    {
        Locked(() =>
        {
            var clean = DeviceIdRules.Clean(deviceId);
            if (string.Equals(_project.DeviceId, clean, StringComparison.Ordinal))
            {
                return;
            }

            _project.DeviceId = clean;
            TryPersist();
            Changed();
        });
    }

    public void ResetDiscovery()
    {
        Locked(() =>
        {
            ResetDiscoveryCore();
            RaiseDiscovery();
        });
    }

    /// <summary>Abandons the button being counted or named.</summary>
    public void Cancel()
    {
        Locked(() =>
        {
            if (_state == CaptureState.Waiting)
            {
                return;
            }

            ResetCapture();
            Changed();
        });
    }

    /// <summary>
    /// Completes a capture. A name that already exists gets the new code (redo); a code that already
    /// exists under another name is renamed. Returns false if nothing was captured, the name is blank,
    /// or saving failed (the capture is kept so you can retry).
    /// </summary>
    /// <param name="name">The button's name.</param>
    /// <param name="disabledByDefault">
    /// When set, the button gets this flag. When null, a redone or renamed button keeps its old flag and a new one is not disabled.
    /// </param>
    public bool SubmitName(string? name, bool? disabledByDefault = null)
    {
        return LockedResult(() =>
        {
            if (_state != CaptureState.AwaitingName || _current is null)
            {
                Say(NoticeLevel.Warning, "There is no captured button waiting for a name.");
                return false;
            }

            var clean = NameRules.Clean(name);
            if (clean is null)
            {
                Say(NoticeLevel.Warning, "Please enter a name for the button.");
                return false;
            }

            var frame = _current;
            var byName = _project.FindByName(clean);
            var byCode = _project.FindByCode(frame);
            var notes = new List<string>();

            if (byCode is not null && !ReferenceEquals(byCode, byName))
            {
                _project.Buttons.Remove(byCode);
                notes.Add($"Renamed \"{byCode.Name}\" to \"{clean}\".");
            }

            if (byName is not null)
            {
                _project.Buttons.Remove(byName);
                if (!byName.HasSameCode(frame))
                {
                    notes.Add($"Replaced the previous code for \"{byName.Name}\".");
                }
            }

            var replacement = ButtonCode.FromFrame(clean, frame);
            var previous = byName ?? byCode;
            if (previous is not null)
            {
                replacement.DisabledByDefault = previous.DisabledByDefault;
                replacement.Category = previous.Category;
                replacement.Notes = previous.Notes;
            }

            if (disabledByDefault.HasValue)
            {
                replacement.DisabledByDefault = disabledByDefault.Value;
            }

            _project.Buttons.Add(replacement);
            _project.SortButtons();

            if (!TryPersist())
            {
                return false;
            }

            ResetCapture();
            _pending.Add(() => ButtonsChanged?.Invoke());
            foreach (var note in notes)
            {
                Say(NoticeLevel.Info, note);
            }

            Changed();
            return true;
        });
    }

    // ---- Editing the button list (all save the project files and raise ButtonsChanged) ------------

    /// <summary>Sets or clears "disabled by default" on the named buttons. Returns how many changed.</summary>
    public int SetDisabledByDefault(IEnumerable<string> names, bool value)
    {
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        return LockedResult(() =>
        {
            var (_, changed) = ProjectEdits.SetDisabledByDefault(_project, wanted.Contains, value);
            if (changed > 0)
            {
                AfterEdit();
            }

            return changed;
        });
    }

    /// <summary>Sets the entity category ("config", "diagnostic" or blank for none) on the named buttons.</summary>
    public int SetCategory(IEnumerable<string> names, string? category)
    {
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        return LockedResult(() =>
        {
            if (!EntityCategories.TryParse(category, out var parsed))
            {
                Say(NoticeLevel.Warning, $"\"{category}\" is not a category. Use config, diagnostic or none.");
                return 0;
            }

            var (_, changed) = ProjectEdits.SetCategory(_project, wanted.Contains, parsed);
            if (changed > 0)
            {
                AfterEdit();
            }

            return changed;
        });
    }

    public bool Rename(string oldName, string? newName)
    {
        return LockedResult(() =>
        {
            var result = ProjectEdits.Rename(_project, oldName, newName);
            if (!result.Ok)
            {
                Say(NoticeLevel.Warning, result.Message ?? "Could not rename the button.");
                return false;
            }

            AfterEdit();
            return true;
        });
    }

    public bool SetNotes(string name, string? notes)
    {
        return LockedResult(() =>
        {
            var result = ProjectEdits.SetNotes(_project, name, notes);
            if (!result.Ok)
            {
                Say(NoticeLevel.Warning, result.Message ?? "Could not save the notes.");
                return false;
            }

            AfterEdit();
            return true;
        });
    }

    /// <summary>Says why a button typed in by hand cannot be added (name or code already used), or null when it can.</summary>
    public string? CheckManual(string? name, DecodedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        lock (_gate)
        {
            return ProjectEdits.CheckManual(_project, name, frame);
        }
    }

    /// <summary>Adds a button typed in by hand, such as a hidden code. <paramref name="message"/> explains a refusal.</summary>
    public bool AddManual(
        string? name,
        DecodedFrame frame,
        string? notes,
        bool disabledByDefault,
        string? category,
        out string? message)
    {
        string? text = null;
        var ok = LockedResult(() =>
        {
            var result = ProjectEdits.AddManual(_project, name, frame, notes, disabledByDefault, category);
            text = result.Message;
            if (!result.Ok)
            {
                Say(NoticeLevel.Warning, result.Message ?? "Could not add the button.");
                return false;
            }

            if (result.Message is not null)
            {
                Say(NoticeLevel.Warning, result.Message);
            }

            AfterEdit();
            return true;
        });

        message = text;
        return ok;
    }

    /// <summary>Deletes the named buttons. Returns how many were removed.</summary>
    public int DeleteMany(IEnumerable<string> names)
    {
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        return LockedResult(() =>
        {
            var removed = ProjectEdits.Delete(_project, wanted.Contains);
            if (removed > 0)
            {
                AfterEdit();
            }

            return removed;
        });
    }

    /// <summary>Sets how often every code is sent (1 = once, no repeat block) and the pause between sends.</summary>
    public void SetRepeat(int times, int waitMs)
    {
        Locked(() =>
        {
            var beforeTimes = _project.RepeatTimes;
            var beforeWait = _project.RepeatWaitMs;
            ProjectEdits.SetRepeat(_project, times, waitMs);
            if (_project.RepeatTimes == beforeTimes && _project.RepeatWaitMs == beforeWait)
            {
                return;
            }

            TryPersist();
            Changed();
        });
    }

    public bool Delete(string name)
    {
        return LockedResult(() =>
        {
            if (!_project.Remove(name))
            {
                return false;
            }

            TryPersist();
            _pending.Add(() => ButtonsChanged?.Invoke());
            Changed();
            return true;
        });
    }

    // ---- Press handling (always called with the lock held) ------------------------------------

    private void HandlePress(Press press)
    {
        var detected = new PressDetectedArgs(press, _mode);
        _pending.Add(() => PressDetected?.Invoke(detected));

        if (_mode == SessionMode.Discovery)
        {
            HandleDiscoveryPress(press);
        }
        else
        {
            HandleCapturePress(press);
        }
    }

    private void HandleDiscoveryPress(Press press)
    {
        _pressesSeen++;
        foreach (var protocol in press.Protocols)
        {
            _tally[protocol] = _tally.TryGetValue(protocol, out var seen) ? seen + 1 : 1;

            // The code capture would use for this protocol on this press, so presses of different buttons can be told apart.
            var first = press.Frames.FirstOrDefault(f => f.Protocol.Equals(protocol, StringComparison.OrdinalIgnoreCase));
            if (first is not null)
            {
                if (!_distinct.TryGetValue(protocol, out var set))
                {
                    _distinct[protocol] = set = new HashSet<DecodedFrame>();
                }

                set.Add(first);
            }
        }

        RaiseDiscovery();
    }

    private void HandleCapturePress(Press press)
    {
        if (string.IsNullOrWhiteSpace(_project.Protocol))
        {
            Say(NoticeLevel.Warning, "Choose a protocol before capturing (use discovery mode to find one).");
            return;
        }

        var frame = press.Frames.FirstOrDefault(
            f => f.Protocol.Equals(_project.Protocol, StringComparison.OrdinalIgnoreCase));
        if (frame is null)
        {
            Say(
                NoticeLevel.Info,
                $"Ignored a press: it did not decode as {_project.Protocol} (it decoded as {string.Join(", ", press.Protocols)}).");
            return;
        }

        var sameProtocol = press.Frames.Count(f => f.Protocol.Equals(_project.Protocol, StringComparison.OrdinalIgnoreCase));
        if (sameProtocol > 1 && !_warnedMultiFrame)
        {
            _warnedMultiFrame = true;
            Say(
                NoticeLevel.Warning,
                $"This press sent {sameProtocol} different {_project.Protocol} codes; only the first is used. If different buttons end up with the same code, the difference may be in a later one (try the Pronto protocol).");
        }

        switch (_state)
        {
            case CaptureState.AwaitingName:
                Say(NoticeLevel.Info, "Enter a name for the captured button first, or cancel.");
                return;

            case CaptureState.Waiting:
                StartCounting(frame);
                return;

            case CaptureState.Counting:
                if (frame.Equals(_current))
                {
                    _count++;
                    if (_count >= _options.RequiredPresses)
                    {
                        RequestName(frame);
                    }
                    else
                    {
                        RaiseCount(frame);
                    }
                }
                else
                {
                    Say(NoticeLevel.Warning, "That press did not match the previous one, so the count starts over.");
                    StartCounting(frame);
                }

                return;
        }
    }

    private void StartCounting(DecodedFrame frame)
    {
        _state = CaptureState.Counting;
        _current = frame;
        _count = 1;

        if (_count >= _options.RequiredPresses)
        {
            RequestName(frame);
        }
        else
        {
            RaiseCount(frame);
        }
    }

    private void RequestName(DecodedFrame frame)
    {
        _state = CaptureState.AwaitingName;
        _current = frame;
        RaiseCount(frame);

        var args = new NameRequestedArgs(frame, _project.FindByCode(frame)?.Name);
        _pending.Add(() => NameRequested?.Invoke(args));
    }

    // ---- Helpers (lock held) ------------------------------------------------------------------

    private void ResetCapture()
    {
        _state = CaptureState.Waiting;
        _count = 0;
        _current = null;
    }

    private void ResetDiscoveryCore()
    {
        _tally.Clear();
        _distinct.Clear();
        _pressesSeen = 0;
    }

    private void RaiseCount(DecodedFrame frame)
    {
        var args = new CountChangedArgs(_count, _options.RequiredPresses, frame);
        _pending.Add(() => CountChanged?.Invoke(args));
        Changed();
    }

    private void RaiseDiscovery()
    {
        var snapshot = new Dictionary<string, int>(_tally, StringComparer.OrdinalIgnoreCase);
        var distinct = _distinct.ToDictionary(d => d.Key, d => d.Value.Count, StringComparer.OrdinalIgnoreCase);
        var mostDistinct = _tally.Where(t => t.Value == _pressesSeen).Select(t => distinct.GetValueOrDefault(t.Key)).DefaultIfEmpty(0).Max();
        var common = _tally
            .Where(t => t.Value == _pressesSeen)
            .Select(t => t.Key)
            .OrderBy(k => string.Equals(k, "Pronto", StringComparison.OrdinalIgnoreCase) ? 1 : 0)   // the raw fallback decodes on every press, so it goes last
            .ThenBy(k => distinct.GetValueOrDefault(k) == mostDistinct ? 0 : 1)                     // protocols that cannot tell the buttons apart come after those that can
            .ThenBy(PreferenceIndex)
            .ThenBy(k => k, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var args = new DiscoveryChangedArgs(_pressesSeen, snapshot, common, distinct);
        _pending.Add(() => DiscoveryChanged?.Invoke(args));
    }

    private int PreferenceIndex(string protocol)
    {
        for (var i = 0; i < _options.ProtocolPreference.Count; i++)
        {
            if (string.Equals(_options.ProtocolPreference[i], protocol, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    private void Say(NoticeLevel level, string message)
    {
        var args = new NoticeArgs(level, message);
        _pending.Add(() => Notice?.Invoke(args));
    }

    private void Changed() => _pending.Add(() => StateChanged?.Invoke());

    private void AfterEdit()
    {
        TryPersist();
        _pending.Add(() => ButtonsChanged?.Invoke());
        Changed();
    }

    private bool TryPersist()
    {
        if (_writer is null)
        {
            return true;
        }

        try
        {
            _writer.Write(_project);
            return true;
        }
        catch (Exception ex)
        {
            Say(NoticeLevel.Error, $"Could not save the project files: {ex.Message}");
            return false;
        }
    }

    // ---- Locking: run under the lock, raise queued events after releasing it -------------------

    private void Locked(Action body)
    {
        List<Action> toRaise;
        lock (_gate)
        {
            try
            {
                body();
            }
            catch
            {
                _pending.Clear();
                throw;
            }

            toRaise = Drain();
        }

        foreach (var raise in toRaise)
        {
            raise();
        }
    }

    private T LockedResult<T>(Func<T> body)
    {
        T result;
        List<Action> toRaise;
        lock (_gate)
        {
            try
            {
                result = body();
            }
            catch
            {
                _pending.Clear();
                throw;
            }

            toRaise = Drain();
        }

        foreach (var raise in toRaise)
        {
            raise();
        }

        return result;
    }

    private List<Action> Drain()
    {
        var copy = new List<Action>(_pending);
        _pending.Clear();
        return copy;
    }
}
