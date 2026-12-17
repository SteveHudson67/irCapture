using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Input;
using IrCapture.Core.Capture;
using IrCapture.Core.Export;
using IrCapture.Core.Input;
using IrCapture.Core.Model;
using IrCapture.Core.Parsing;
using IrCapture.Core.Settings;
using IrCapture.Core.Storage;

namespace IrCapture.ViewModels;

/// <summary>
/// Everything the main window does, with no UI toolkit in sight: it owns the capture session, the input source,
/// the buttons table and the commands. A front end binds to these properties and commands and supplies an
/// <see cref="IUserInterface"/> for dialogs and file pickers.
/// </summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly IUserInterface _ui;
    private readonly IInputSourceFactory _sources;
    private readonly SettingsStore _settingsStore;
    private readonly Func<DateTime>? _clock;
    private readonly Func<string> _defaultProjectPath;
    private readonly StringBuilder _log = new();
    private readonly Timer _timer;
    private readonly List<ButtonRow> _selected = new();

    private AppSettings _settings;
    private volatile CaptureSession? _session;
    private IInputSource? _source;
    private string _jsonPath = string.Empty;
    private string _yamlPath = string.Empty;
    private bool _updatingUi;
    private bool _namePromptOpen;
    private bool _disableNewCaptures;   // remembered between captures so a run of buttons to ignore is one tick
    private volatile bool _showRaw;
    private bool _disposed;

    private string _remoteLabel = string.Empty;
    private string _stateText = string.Empty;
    private string _discoveryText = string.Empty;
    private string _frameText = "—";
    private string _countText = "—";
    private string _connectionText = "Not connected";
    private string _selectedPort = string.Empty;
    private string _protocolText = string.Empty;
    private string _deviceIdText = string.Empty;
    private int _repeatTimes = 3;
    private int _repeatWaitMs = 25;
    private bool _isCaptureMode;
    private bool _canCancel;
    private bool _isConnected;
    private string? _pushedProtocol;
    private string? _pushedDeviceId;
    private (int Times, int Wait)? _pushedRepeat;

    public MainViewModel(
        IUserInterface ui,
        IInputSourceFactory sources,
        SettingsStore? settingsStore = null,
        Func<DateTime>? clock = null,
        Func<string>? defaultProjectPath = null)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _sources = sources ?? throw new ArgumentNullException(nameof(sources));
        _settingsStore = settingsStore ?? new SettingsStore();
        _clock = clock;
        _defaultProjectPath = defaultProjectPath ?? DefaultProjectPath;
        _settings = _settingsStore.Load();
        _timer = new Timer(_ => _session?.Tick(), null, Timeout.Infinite, Timeout.Infinite);

        OpenProjectCommand = new AsyncRelayCommand(OpenProjectAsync, onError: ReportError);
        NewProjectCommand = new AsyncRelayCommand(NewProjectAsync, onError: ReportError);
        ToggleConnectionCommand = new AsyncRelayCommand(ToggleConnectionAsync, onError: ReportError);
        ReplayFileCommand = new AsyncRelayCommand(ReplayFileAsync, onError: ReportError);
        RefreshPortsCommand = new RelayCommand(RefreshPorts);
        CancelCommand = new RelayCommand(() => _session?.Cancel(), () => CanCancel);
        UseProtocolCommand = new RelayCommand(() => ApplyProtocol(ProtocolText));
        UsePickedProtocolCommand = new RelayCommand<string>(PickProtocol);
        ApplyDeviceIdCommand = new RelayCommand(ApplyDeviceId);
        ResetDiscoveryCommand = new RelayCommand(() => _session?.ResetDiscovery());
        AddManualCommand = new AsyncRelayCommand(AddManualAsync, onError: ReportError);
        DisableSelectedCommand = new RelayCommand(() => SetSelectedDisabled(true), () => _selected.Count > 0);
        EnableSelectedCommand = new RelayCommand(() => SetSelectedDisabled(false), () => _selected.Count > 0);
        DeleteSelectedCommand = new AsyncRelayCommand(DeleteSelectedAsync, () => _selected.Count > 0, ReportError);
        CopyYamlCommand = new AsyncRelayCommand(CopyYamlAsync, onError: ReportError);
        PasteNotesCommand = new AsyncRelayCommand(PasteNotesFromClipboardAsync, () => _selected.Count > 0, ReportError);
        ShowSettingsCommand = new AsyncRelayCommand(ShowSettingsAsync, onError: ReportError);
    }

    // ---- Bindable collections ----------------------------------------------------------------------

    public ObservableCollection<ButtonRow> Buttons { get; } = new();

    public ObservableCollection<string> Ports { get; } = new();

    /// <summary>Protocols that decoded on every press in discovery mode, most preferred first.</summary>
    public ObservableCollection<string> ProtocolChoices { get; } = new();

    /// <summary>True while discovery has suggestions to show.</summary>
    public bool HasProtocolChoices => ProtocolChoices.Count > 0;

    // ---- Commands ----------------------------------------------------------------------------------

    public ICommand OpenProjectCommand { get; }

    public ICommand NewProjectCommand { get; }

    public ICommand ToggleConnectionCommand { get; }

    public ICommand ReplayFileCommand { get; }

    public ICommand RefreshPortsCommand { get; }

    public ICommand CancelCommand { get; }

    public ICommand UseProtocolCommand { get; }

    /// <summary>Takes the protocol from a suggestion button: puts it in the box, selects it and starts capturing.</summary>
    public ICommand UsePickedProtocolCommand { get; }

    public ICommand ApplyDeviceIdCommand { get; }

    public ICommand ResetDiscoveryCommand { get; }

    public ICommand AddManualCommand { get; }

    public ICommand DisableSelectedCommand { get; }

    public ICommand EnableSelectedCommand { get; }

    public ICommand DeleteSelectedCommand { get; }

    public ICommand CopyYamlCommand { get; }

    public ICommand PasteNotesCommand { get; }

    public ICommand ShowSettingsCommand { get; }

    // ---- Bindable state ----------------------------------------------------------------------------

    /// <summary>The remote's name and project file, for the window.</summary>
    public string RemoteLabel { get => _remoteLabel; private set => SetProperty(ref _remoteLabel, value); }

    /// <summary>What to do next, in words.</summary>
    public string StateText { get => _stateText; private set => SetProperty(ref _stateText, value); }

    public string DiscoveryText { get => _discoveryText; private set => SetProperty(ref _discoveryText, value); }

    /// <summary>The last frame seen, in ESPHome's raw form.</summary>
    public string FrameText { get => _frameText; private set => SetProperty(ref _frameText, value); }

    /// <summary>"2 / 3" while counting identical presses.</summary>
    public string CountText { get => _countText; private set => SetProperty(ref _countText, value); }

    public string ConnectionText { get => _connectionText; private set => SetProperty(ref _connectionText, value); }

    public string ConnectButtonText => _isConnected ? "Disconnect" : "Connect";

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (SetProperty(ref _isConnected, value))
            {
                OnPropertyChanged(nameof(ConnectButtonText));
            }
        }
    }

    public string LogText => _log.ToString();

    /// <summary>When true, every line from the input is also written to the log.</summary>
    public bool ShowRaw { get => _showRaw; set { if (_showRaw != value) { _showRaw = value; OnPropertyChanged(); } } }

    /// <summary>The port named in the box. Can be typed, not only picked.</summary>
    public string SelectedPort { get => _selectedPort; set => SetProperty(ref _selectedPort, value ?? string.Empty); }

    /// <summary>The protocol box. Applied by <see cref="UseProtocolCommand"/>.</summary>
    public string ProtocolText { get => _protocolText; set => SetProperty(ref _protocolText, value ?? string.Empty); }

    /// <summary>The device id box. Applied by <see cref="ApplyDeviceIdCommand"/>.</summary>
    public string DeviceIdText { get => _deviceIdText; set => SetProperty(ref _deviceIdText, value ?? string.Empty); }

    public int RepeatTimes
    {
        get => _repeatTimes;
        set
        {
            var clamped = Math.Clamp(value, 1, RemoteProject.MaxRepeatTimes);
            if (SetProperty(ref _repeatTimes, clamped))
            {
                ApplyRepeat();
            }
        }
    }

    public int RepeatWaitMs
    {
        get => _repeatWaitMs;
        set
        {
            var clamped = Math.Clamp(value, 0, RemoteProject.MaxRepeatWaitMs);
            if (SetProperty(ref _repeatWaitMs, clamped))
            {
                ApplyRepeat();
            }
        }
    }

    public int MaxRepeatTimes => RemoteProject.MaxRepeatTimes;

    public int MaxRepeatWaitMs => RemoteProject.MaxRepeatWaitMs;

    /// <summary>The Capture / Discovery radio pair. Choosing one switches the session's mode.</summary>
    public bool IsCaptureMode
    {
        get => _isCaptureMode;
        set
        {
            if (value && !_updatingUi)
            {
                _session?.SetMode(SessionMode.Capture);
            }

            if (SetProperty(ref _isCaptureMode, value))
            {
                OnPropertyChanged(nameof(IsDiscoveryMode));
            }
        }
    }

    public bool IsDiscoveryMode
    {
        get => !_isCaptureMode;
        set
        {
            if (value && !_updatingUi)
            {
                _session?.SetMode(SessionMode.Discovery);
            }

            if (value && SetProperty(ref _isCaptureMode, false, nameof(IsCaptureMode)))
            {
                OnPropertyChanged();
            }
        }
    }

    public bool CanCancel
    {
        get => _canCancel;
        private set
        {
            if (SetProperty(ref _canCancel, value))
            {
                ((RelayCommand)CancelCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public AppSettings Settings => _settings;

    /// <summary>The current capture session, for tests and for front ends that need it.</summary>
    public CaptureSession? Session => _session;

    public string ProjectPath => _jsonPath;

    // ---- Selection ---------------------------------------------------------------------------------

    /// <summary>The front end tells the view model which rows are selected, since toolkit grids differ in how they expose that.</summary>
    public void SetSelection(IEnumerable<ButtonRow> rows)
    {
        _selected.Clear();
        _selected.AddRange(rows);
        ((RelayCommand)DisableSelectedCommand).RaiseCanExecuteChanged();
        ((RelayCommand)EnableSelectedCommand).RaiseCanExecuteChanged();
        ((AsyncRelayCommand)DeleteSelectedCommand).RaiseCanExecuteChanged();
        ((AsyncRelayCommand)PasteNotesCommand).RaiseCanExecuteChanged();
    }

    public IReadOnlyList<ButtonRow> Selection => _selected;

    // ---- Start and stop ----------------------------------------------------------------------------

    /// <summary>Call once the window is up: lists the ports and opens the last project (or a new one).</summary>
    public void Initialize(bool startTimer = true)
    {
        RefreshPorts();

        var path = string.IsNullOrWhiteSpace(_settings.LastProjectPath) ? _defaultProjectPath() : _settings.LastProjectPath;
        if (!OpenProject(path))
        {
            OpenProject(UniqueProjectPath(_defaultProjectPath()));
        }

        if (startTimer)
        {
            _timer.Change(30, 30);
        }
    }

    /// <summary>Call when the window closes: stops the input, saves settings.</summary>
    public void Shutdown()
    {
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        Disconnect();
        Detach();

        _settings.LastProjectPath = string.IsNullOrWhiteSpace(_jsonPath) ? _settings.LastProjectPath : _jsonPath;
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not being able to remember the last project is not worth interrupting shutdown for.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Shutdown();
        _timer.Dispose();
    }

    // ---- Projects ----------------------------------------------------------------------------------

    private static string DefaultProjectPath()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(documents))
        {
            documents = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        return Path.Combine(documents, "IrCapture", "remote.json");
    }

    private static string UniqueProjectPath(string wanted)
    {
        if (!File.Exists(wanted))
        {
            return wanted;
        }

        var directory = Path.GetDirectoryName(wanted) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(wanted);
        for (var i = 2; ; i++)
        {
            var candidate = Path.Combine(directory, $"{stem}-{i}.json");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    private async Task OpenProjectAsync()
    {
        var path = await _ui.PickProjectToOpenAsync(StartFolder());
        if (!string.IsNullOrWhiteSpace(path))
        {
            OpenProject(path);
        }
    }

    private async Task NewProjectAsync()
    {
        var path = await _ui.PickNewProjectAsync(StartFolder(), "remote.json");
        if (!string.IsNullOrWhiteSpace(path))
        {
            OpenProject(path);
        }
    }

    private string? StartFolder() => string.IsNullOrWhiteSpace(_jsonPath) ? null : Path.GetDirectoryName(_jsonPath);

    /// <summary>Opens the project at <paramref name="path"/>, or starts an empty one there when the file does not exist yet.</summary>
    public bool OpenProject(string path)
    {
        var full = Path.GetFullPath(path);
        RemoteProject project;
        try
        {
            // A save dialog may leave an empty file behind; that is a new project, not a broken one.
            project = File.Exists(full) && new FileInfo(full).Length > 0
                ? ProjectStore.Load(full)
                : new RemoteProject { Name = Path.GetFileNameWithoutExtension(full) };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            _ = _ui.ShowMessageAsync($"Could not open {full}:{Environment.NewLine}{ex.Message}");
            return false;
        }

        Attach(project, full);
        return true;
    }

    private void Attach(RemoteProject project, string jsonPath)
    {
        Detach();

        _jsonPath = Path.GetFullPath(jsonPath);
        _yamlPath = Path.ChangeExtension(_jsonPath, ".yaml");

        var writer = new FileProjectWriter(_jsonPath, _yamlPath, _settings.ToYamlOptions());
        var session = new CaptureSession(project, _settings.ToSessionOptions(), _clock, writer);
        session.PressDetected += OnPressDetected;
        session.CountChanged += OnCountChanged;
        session.NameRequested += OnNameRequested;
        session.DiscoveryChanged += OnDiscoveryChanged;
        session.ButtonsChanged += OnButtonsChanged;
        session.StateChanged += OnStateChanged;
        session.Notice += OnNotice;
        _session = session;

        _settings.LastProjectPath = _jsonPath;
        FrameText = "—";
        DiscoveryText = string.Empty;
        _pushedProtocol = null;
        _pushedDeviceId = null;
        _pushedRepeat = null;
        RefreshButtons();
        RefreshState();
        AppendLog($"Project: {_jsonPath}");
    }

    private void Detach()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        session.PressDetected -= OnPressDetected;
        session.CountChanged -= OnCountChanged;
        session.NameRequested -= OnNameRequested;
        session.DiscoveryChanged -= OnDiscoveryChanged;
        session.ButtonsChanged -= OnButtonsChanged;
        session.StateChanged -= OnStateChanged;
        session.Notice -= OnNotice;
        _session = null;
    }

    /// <summary>Rebuilds the session so new settings (press gap, presses needed, YAML layout) take effect.</summary>
    private void ReattachSameProject()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        var mode = session.Mode;
        var project = new RemoteProject
        {
            Name = session.RemoteName,
            Protocol = session.Protocol,
            DeviceId = session.DeviceId,
            RepeatTimes = session.RepeatTimes,
            RepeatWaitMs = session.RepeatWaitMs,
            Buttons = session.GetButtons().ToList(),
        };

        // Apply the new YAML options to the existing file straight away.
        if (File.Exists(_jsonPath))
        {
            try
            {
                new FileProjectWriter(_jsonPath, _yamlPath, _settings.ToYamlOptions()).Write(project);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppendLog($"Could not rewrite the YAML file: {ex.Message}");
            }
        }

        Attach(project, _jsonPath);
        _session?.SetMode(mode);
    }

    // ---- Input -------------------------------------------------------------------------------------

    public void RefreshPorts()
    {
        var current = _selectedPort;
        Ports.Clear();
        foreach (var name in _sources.GetPortNames())
        {
            Ports.Add(name);
        }

        var wanted = string.IsNullOrWhiteSpace(current) ? _settings.LastPortName : current;
        if (!string.IsNullOrWhiteSpace(wanted))
        {
            SelectedPort = wanted;
        }
        else if (Ports.Count > 0)
        {
            SelectedPort = Ports[0];
        }
    }

    private async Task ToggleConnectionAsync()
    {
        if (_source is not null)
        {
            Disconnect();
            return;
        }

        var port = SelectedPort.Trim();
        if (port.Length == 0)
        {
            await _ui.ShowMessageAsync("Choose a serial port first, or use \"Replay file…\" to try the program without hardware.");
            return;
        }

        _settings.LastPortName = port;
        await AttachSourceAsync(_sources.CreateSerial(port, _settings.BaudRate), $"Connected to {port}");
    }

    private async Task ReplayFileAsync()
    {
        var path = await _ui.PickReplayFileAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await AttachSourceAsync(ReplayInputSource.FromFile(path), $"Replaying {Path.GetFileName(path)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _ui.ShowMessageAsync($"Could not read the file:{Environment.NewLine}{ex.Message}");
        }
    }

    /// <summary>Starts reading from <paramref name="source"/>, replacing any current input.</summary>
    public async Task AttachSourceAsync(IInputSource source, string description)
    {
        Disconnect();

        source.LineReceived += OnSourceLine;
        source.Error += OnSourceError;
        try
        {
            source.Open();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            source.LineReceived -= OnSourceLine;
            source.Error -= OnSourceError;
            source.Dispose();
            await _ui.ShowMessageAsync($"Could not start the input:{Environment.NewLine}{ex.Message}");
            return;
        }

        _source = source;
        IsConnected = true;
        ConnectionText = description;
        AppendLog(description);
    }

    public void Disconnect()
    {
        var source = _source;
        _source = null;

        if (source is not null)
        {
            source.LineReceived -= OnSourceLine;
            source.Error -= OnSourceError;
            source.Close();
            source.Dispose();
        }

        IsConnected = false;
        ConnectionText = "Not connected";
    }

    // These two run on the input thread.
    private void OnSourceLine(string line)
    {
        _session?.ProcessLine(line);
        if (_showRaw)
        {
            _ui.Post(() => AppendLog("> " + LogLineParser.StripEscapes(line)));
        }
    }

    private void OnSourceError(string message) => _ui.Post(() =>
    {
        AppendLog($"Input error: {message}");
        Disconnect();
    });

    // ---- Session events (any thread) ---------------------------------------------------------------

    private void OnPressDetected(PressDetectedArgs args) => _ui.Post(() =>
    {
        if (args.Mode == SessionMode.Discovery)
        {
            FrameText = string.Join(Environment.NewLine, args.Press.Frames.Select(FrameFormat.Line));
        }
    });

    private void OnCountChanged(CountChangedArgs args) => _ui.Post(() =>
    {
        FrameText = FrameFormat.Line(args.Frame);
        CountText = $"{args.Count} / {args.Required}";
    });

    private void OnNameRequested(NameRequestedArgs args) => _ui.Post(async () =>
    {
        try
        {
            await PromptForNameAsync(args);
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
    });

    private void OnDiscoveryChanged(DiscoveryChangedArgs args) => _ui.Post(() => ShowDiscovery(args));

    private void OnButtonsChanged() => _ui.Post(RefreshButtons);

    private void OnStateChanged() => _ui.Post(RefreshState);

    private void OnNotice(NoticeArgs args) => _ui.Post(() =>
    {
        var prefix = args.Level switch
        {
            NoticeLevel.Warning => "Warning: ",
            NoticeLevel.Error => "Error: ",
            _ => string.Empty,
        };

        AppendLog(prefix + args.Message);
    });

    // ---- UI updates (UI thread) --------------------------------------------------------------------

    private void RefreshState()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        _updatingUi = true;
        try
        {
            IsCaptureMode = session.Mode == SessionMode.Capture;

            // Boxes the person may be typing in are only overwritten when the session's own value changed.
            if (_pushedProtocol != (session.Protocol ?? string.Empty))
            {
                _pushedProtocol = session.Protocol ?? string.Empty;
                ProtocolText = _pushedProtocol;
            }

            if (_pushedDeviceId != (session.DeviceId ?? string.Empty))
            {
                _pushedDeviceId = session.DeviceId ?? string.Empty;
                DeviceIdText = _pushedDeviceId;
            }

            if (_pushedRepeat != (session.RepeatTimes, session.RepeatWaitMs))
            {
                _pushedRepeat = (session.RepeatTimes, session.RepeatWaitMs);
                RepeatTimes = session.RepeatTimes;
                RepeatWaitMs = session.RepeatWaitMs;
            }

            CountText = session.State == CaptureState.Waiting ? "—" : $"{session.Count} / {session.RequiredPresses}";
            CanCancel = session.State != CaptureState.Waiting;
            RemoteLabel = $"{session.RemoteName}   ({_jsonPath})";

            StateText = session.Mode == SessionMode.Discovery
                ? "Discovery: press a few different buttons to see which protocols decode on every press."
                : session.State switch
                {
                    CaptureState.AwaitingName => "Enter a name for the captured button.",
                    CaptureState.Counting => $"Press the same button again ({session.Count} of {session.RequiredPresses} so far).",
                    _ => string.IsNullOrWhiteSpace(session.Protocol)
                        ? "Choose a protocol first (use Discovery mode to find one)."
                        : $"Press a button {session.RequiredPresses} times.",
                };
        }
        finally
        {
            _updatingUi = false;
        }
    }

    private void RefreshButtons()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        SyncRows(session.GetButtons());
    }

    /// <summary>
    /// Brings the table in line with the session's buttons, reusing rows so the grid keeps its selection and scroll position.
    /// Removed buttons go, new ones are inserted, the rest are updated in place and kept in the session's order.
    /// </summary>
    private void SyncRows(IReadOnlyList<ButtonCode> buttons)
    {
        var wanted = new Dictionary<string, ButtonCode>(StringComparer.OrdinalIgnoreCase);
        foreach (var button in buttons)
        {
            wanted.TryAdd(button.Name, button);
        }

        for (var i = Buttons.Count - 1; i >= 0; i--)
        {
            if (!wanted.ContainsKey(Buttons[i].CommittedName))
            {
                Buttons[i].Edited -= OnRowEdited;
                Buttons.RemoveAt(i);
            }
        }

        var position = 0;
        var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var button in buttons)
        {
            if (!placed.Add(button.Name))
            {
                continue;   // a repeated name (only possible in a hand-edited file) is shown once
            }

            var existingIndex = IndexOfRow(button.Name, position);
            if (existingIndex == position)
            {
                Buttons[position].Load(button);
            }
            else if (existingIndex > position)
            {
                var row = Buttons[existingIndex];
                Buttons.Move(existingIndex, position);
                row.Load(button);
            }
            else
            {
                var row = new ButtonRow();
                row.Load(button);
                row.Edited += OnRowEdited;
                Buttons.Insert(position, row);
            }

            position++;
        }
    }

    private int IndexOfRow(string name, int from)
    {
        for (var i = from; i < Buttons.Count; i++)
        {
            if (string.Equals(Buttons[i].CommittedName, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private void OnRowEdited(ButtonRow row, string property)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        var name = row.CommittedName;
        switch (property)
        {
            case "DisabledByDefault":
                session.SetDisabledByDefault(new[] { name }, row.DisabledByDefault);
                break;

            case "Category":
                session.SetCategory(new[] { name }, EntityCategories.Normalize(row.Category));
                break;

            case "Notes":
                session.SetNotes(name, row.Notes);
                break;

            case "Name":
                // The session raises its "buttons changed" event before Rename returns, so this row must already
                // answer to the new name; that way the refresh reuses it (keeping the grid's selection) and just reorders it.
                row.SetCommittedName(row.Name);
                if (!session.Rename(name, row.Name))
                {
                    row.SetCommittedName(name);
                    _ui.Post(row.RevertName);   // put the old name back
                }

                break;
        }
    }

    private void ShowDiscovery(DiscoveryChangedArgs args)
    {
        if (args.PressesSeen == 0)
        {
            DiscoveryText = string.Empty;
            ProtocolChoices.Clear();   // discovery started over, so old suggestions no longer apply
            OnPropertyChanged(nameof(HasProtocolChoices));
            return;
        }

        var tally = DescribeTally(args);

        var common = args.CommonProtocols.Count > 0
            ? $"Decoded on every press: {string.Join(", ", args.CommonProtocols)}. Choose one and click \"Use protocol\"."
            : "No single protocol has decoded on every press yet.";

        DiscoveryText = $"{args.PressesSeen} press(es) seen. {tally}{Environment.NewLine}{common}";

        ProtocolChoices.Clear();
        foreach (var protocol in args.CommonProtocols)
        {
            ProtocolChoices.Add(protocol);
        }

        OnPropertyChanged(nameof(HasProtocolChoices));
    }

    /// <summary>
    /// "NEC 3/3 (3 different codes), JVC 3/3 (same code every time)". Protocols come in the same order as the
    /// suggestions, so the first one listed is the one to try. A protocol that gives one code for several
    /// presses cannot tell those buttons apart.
    /// </summary>
    public static string DescribeTally(DiscoveryChangedArgs args)
    {
        string Describe(KeyValuePair<string, int> t)
        {
            var text = $"{t.Key} {t.Value}/{args.PressesSeen}";
            if (args.PressesSeen >= 2 && args.Distinct is not null && args.Distinct.TryGetValue(t.Key, out var distinct) && t.Value >= 2)
            {
                text += distinct <= 1 ? " (same code every time)" : $" ({distinct} different codes)";
            }

            return text;
        }

        var ordered = args.CommonProtocols
            .Where(p => args.Tally.ContainsKey(p))
            .Select(p => new KeyValuePair<string, int>(p, args.Tally[p]))
            .Concat(args.Tally
                .Where(t => !args.CommonProtocols.Contains(t.Key, StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(t => t.Value)
                .ThenBy(t => t.Key, StringComparer.OrdinalIgnoreCase));

        return string.Join(", ", ordered.Select(Describe));
    }

    private void PickProtocol(string? protocol)
    {
        if (string.IsNullOrWhiteSpace(protocol))
        {
            return;
        }

        ProtocolText = protocol;
        ApplyProtocol(protocol);
    }

    /// <summary>Adds a line to the log. Long logs keep only their most recent part.</summary>
    public void AppendLog(string text)
    {
        if (_log.Length > 120_000)
        {
            _log.Remove(0, _log.Length - 40_000);
        }

        _log.Append(text).Append('\n');
        OnPropertyChanged(nameof(LogText));
    }

    private void ReportError(Exception ex) => AppendLog($"Error: {ex.Message}");

    // ---- Commands ----------------------------------------------------------------------------------

    private void ApplyProtocol(string? text)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        session.SelectProtocol(text);
        if (!string.IsNullOrWhiteSpace(text))
        {
            session.SetMode(SessionMode.Capture);
        }
    }

    private void ApplyDeviceId()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        session.SetDeviceId(DeviceIdText);
        _pushedDeviceId = session.DeviceId ?? string.Empty;
        DeviceIdText = _pushedDeviceId;
    }

    private void ApplyRepeat()
    {
        if (_updatingUi)
        {
            return;
        }

        _session?.SetRepeat(_repeatTimes, _repeatWaitMs);
    }

    private async Task PromptForNameAsync(NameRequestedArgs args)
    {
        var session = _session;
        if (session is null || _namePromptOpen)
        {
            return;
        }

        _namePromptOpen = true;
        try
        {
            // A code that is already stored keeps its own flag; a new one starts from the last choice made.
            var existing = args.SuggestedName is null
                ? null
                : session.GetButtons().FirstOrDefault(b => string.Equals(b.Name, args.SuggestedName, StringComparison.OrdinalIgnoreCase));
            var initialDisabled = existing?.DisabledByDefault ?? _disableNewCaptures;

            while (session.State == CaptureState.AwaitingName)
            {
                var dialog = new NamePromptViewModel(FrameFormat.ForPrompt(args.Frame), args.SuggestedName, session.RequiredPresses, initialDisabled);
                if (!await _ui.ShowNamePromptAsync(dialog) || !dialog.CanAccept)
                {
                    session.Cancel();
                    return;
                }

                if (session.SubmitName(dialog.ButtonName, dialog.DisabledByDefault))
                {
                    if (existing is null)
                    {
                        _disableNewCaptures = dialog.DisabledByDefault;
                    }

                    return;
                }

                // The name was refused or saving failed; the log says why. Ask again, keeping the tick as it was.
                initialDisabled = dialog.DisabledByDefault;
            }
        }
        finally
        {
            _namePromptOpen = false;
        }
    }

    private async Task AddManualAsync()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        var dialog = new AddButtonViewModel(session.GetButtons(), session.CheckManual);
        if (!await _ui.ShowAddButtonAsync(dialog) || dialog.Frame is null)
        {
            return;
        }

        if (!session.AddManual(dialog.ButtonName, dialog.Frame, dialog.NotesValue, dialog.DisabledByDefault, dialog.CategoryValue, out var message))
        {
            await _ui.ShowMessageAsync(message ?? "The button could not be added.");
        }
    }

    private void SetSelectedDisabled(bool value)
    {
        var names = SelectedNames();
        if (names.Count > 0)
        {
            _session?.SetDisabledByDefault(names, value);
        }
    }

    private async Task DeleteSelectedAsync()
    {
        var names = SelectedNames();
        if (names.Count == 0)
        {
            return;
        }

        var text = names.Count == 1 ? $"Delete \"{names[0]}\"?" : $"Delete {names.Count} buttons?";
        if (await _ui.ConfirmAsync(text))
        {
            _session?.DeleteMany(names);
        }
    }

    private List<string> SelectedNames() => _selected.Select(r => r.CommittedName).ToList();

    private async Task PasteNotesFromClipboardAsync()
    {
        var text = await _ui.GetClipboardTextAsync();
        if (!string.IsNullOrEmpty(text))
        {
            PasteNotes(text);
        }
    }

    /// <summary>Ctrl+V on the table: the text becomes the Notes of every selected row.</summary>
    public void PasteNotes(string text)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        // Notes are one line; join any line breaks with a space.
        var notes = string.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (notes.Length == 0)
        {
            return;
        }

        var names = SelectedNames();
        foreach (var name in names)
        {
            session.SetNotes(name, notes);
        }

        if (names.Count > 0)
        {
            AppendLog(names.Count == 1 ? $"Notes set on \"{names[0]}\"." : $"Notes set on {names.Count} buttons.");
        }
    }

    private async Task CopyYamlAsync()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        var buttons = session.GetButtons();
        if (buttons.Count == 0)
        {
            AppendLog("Nothing to copy yet: no buttons have been captured.");
            return;
        }

        var project = new RemoteProject { Name = session.RemoteName, DeviceId = session.DeviceId, RepeatTimes = session.RepeatTimes, RepeatWaitMs = session.RepeatWaitMs, Buttons = buttons.ToList() };
        try
        {
            await _ui.SetClipboardTextAsync(YamlExporter.Export(project, _settings.ToYamlOptions()));
            AppendLog("YAML copied to the clipboard.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppendLog($"Could not copy to the clipboard: {ex.Message}");
        }
    }

    private async Task ShowSettingsAsync()
    {
        var dialog = new SettingsViewModel(_settings);
        if (!await _ui.ShowSettingsAsync(dialog))
        {
            return;
        }

        _settings = dialog.Build(_settings);
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog($"Could not save the settings: {ex.Message}");
        }

        ReattachSameProject();
    }
}
