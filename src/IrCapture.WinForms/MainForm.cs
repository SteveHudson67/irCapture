using IrCapture.Core;
using IrCapture.Core.Capture;
using IrCapture.Core.Export;
using IrCapture.Core.Input;
using IrCapture.Core.Model;
using IrCapture.Core.Parsing;
using IrCapture.Core.Settings;
using IrCapture.Core.Storage;
using IrCapture.Serial;

namespace IrCapture.WinForms;

/// <summary>
/// The WinForms front end. It only calls <see cref="CaptureSession"/> commands and listens to its events;
/// everything about capturing lives in the core library. Session events can arrive on the serial thread,
/// so every handler hands its work to the UI thread through <see cref="UiPost"/>.
/// </summary>
internal sealed class MainForm : Form
{
    private readonly SettingsStore _settingsStore = new();
    private AppSettings _settings;
    private volatile CaptureSession? _session;
    private IInputSource? _source;
    private string _jsonPath = string.Empty;
    private string _yamlPath = string.Empty;
    private bool _updatingUi;
    private bool _namePromptOpen;
    private volatile bool _showRaw;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };

    // Connection
    private readonly ComboBox _portCombo = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 150 };
    private readonly Button _refreshPortsButton = new() { Text = "Refresh", AutoSize = true };
    private readonly Button _connectButton = new() { Text = "Connect", AutoSize = true };
    private readonly Button _replayButton = new() { Text = "Replay file…", AutoSize = true };
    private readonly Label _connectionLabel = new() { Text = "Not connected", AutoSize = true };

    // Project and mode
    private readonly Label _remoteLabel = new() { AutoSize = true };
    private readonly Button _openProjectButton = new() { Text = "Open / new project…", AutoSize = true };
    private readonly TextBox _deviceIdBox = new() { Width = 150 };
    private readonly ToolTip _tips = new();
    private bool _disableNewCaptures;   // remembered between captures so a run of buttons to ignore is one tick
    private readonly RadioButton _discoveryRadio = new() { Text = "Discovery", AutoSize = true };
    private readonly RadioButton _captureRadio = new() { Text = "Capture", AutoSize = true };
    private readonly ComboBox _protocolCombo = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 120 };
    private readonly Button _useProtocolButton = new() { Text = "Use protocol", AutoSize = true };

    // Last press
    // A read-only RichTextBox shows its vertical scroll bar only when the text is taller than the box.
    private readonly RichTextBox _frameBox = new()
    {
        Text = "—",
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        BackColor = SystemColors.Control,
        TabStop = false,
        DetectUrls = false,
        ScrollBars = RichTextBoxScrollBars.Vertical,
        Dock = DockStyle.Fill,
        MinimumSize = new Size(0, 92),
        Font = new Font("Consolas", 11f, FontStyle.Bold),
    };

    private readonly Label _countLabel = new()
    {
        Text = "—",
        AutoSize = true,
        Font = new Font("Segoe UI", 26f, FontStyle.Bold),
    };

    private readonly Button _cancelButton = new() { Text = "Cancel this button", AutoSize = true, Enabled = false };
    private readonly Label _stateLabel = new() { Dock = DockStyle.Fill, AutoSize = false, MinimumSize = new Size(0, 24) };
    private readonly Label _discoveryLabel = new() { Dock = DockStyle.Fill, AutoSize = false, MinimumSize = new Size(0, 44) };

    // Repeat (per remote)
    private readonly NumericUpDown _repeatTimes = new() { Minimum = 1, Maximum = RemoteProject.MaxRepeatTimes, Width = 60 };
    private readonly NumericUpDown _repeatWait = new() { Minimum = 0, Maximum = RemoteProject.MaxRepeatWaitMs, Width = 75 };

    // Buttons and log
    private readonly ButtonGrid _grid = new()
    {
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        AllowUserToOrderColumns = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = true,
        BackgroundColor = SystemColors.Window,
        BorderStyle = BorderStyle.FixedSingle,
    };

    private readonly Button _addManualButton = new() { Text = "Add by hand…", AutoSize = true };
    private readonly Button _disableSelectedButton = new() { Text = "Disable selected", AutoSize = true };
    private readonly Button _enableSelectedButton = new() { Text = "Enable selected", AutoSize = true };
    private readonly Button _deleteButton = new() { Text = "Delete selected", AutoSize = true };
    private readonly Button _copyYamlButton = new() { Text = "Copy YAML", AutoSize = true };
    private bool _updatingGrid;

    private readonly RichTextBox _log = new()
    {
        ReadOnly = true,
        DetectUrls = false,
        BackColor = SystemColors.Window,
        ScrollBars = RichTextBoxScrollBars.Vertical,
        Dock = DockStyle.Fill,
        Font = new Font("Consolas", 9.5f),
    };

    private readonly CheckBox _showRawCheck = new() { Text = "Show raw serial lines", AutoSize = true };

    public MainForm()
    {
        _settings = _settingsStore.Load();
        BuildUi();
        WireEvents();
    }

    // ---- Layout ------------------------------------------------------------------------------------

    private void BuildUi()
    {
        Text = AppInfo.Title;
        ClientSize = new Size(1040, 860);
        MinimumSize = new Size(780, 620);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;

        _connectionLabel.Margin = new Padding(12, 8, 3, 3);
        _remoteLabel.Margin = new Padding(12, 8, 3, 3);
        _protocolCombo.Margin = new Padding(3, 4, 3, 3);
        _portCombo.Margin = new Padding(3, 4, 3, 3);
        _deviceIdBox.Margin = new Padding(3, 4, 3, 3);
        _tips.SetToolTip(
            _deviceIdBox,
            "Optional. Adds \"device_id:\" to every exported button so ESPHome and Home Assistant group them as a sub-device. Letters, digits and underscores; declare the same id under esphome: devices:.");

        _repeatTimes.Margin = new Padding(3, 4, 3, 3);
        _repeatWait.Margin = new Padding(3, 4, 3, 3);
        _tips.SetToolTip(
            _repeatTimes,
            "How many times each code is sent. 1 = once, with no repeat block in the YAML. Sony TVs usually need several. Applies to every button of this remote.");
        ConfigureGrid();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 7,
            Padding = new Padding(8),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 65));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 35));

        root.Controls.Add(BuildConnectionRow(), 0, 0);
        root.Controls.Add(BuildProjectRow(), 0, 1);
        root.Controls.Add(BuildRepeatRow(), 0, 2);
        root.Controls.Add(BuildModeRow(), 0, 3);
        root.Controls.Add(BuildLastPressGroup(), 0, 4);
        root.Controls.Add(BuildButtonsGroup(), 0, 5);
        root.Controls.Add(BuildLogGroup(), 0, 6);

        var menu = BuildMenu();
        Controls.Add(root);
        Controls.Add(menu);
        MainMenuStrip = menu;
    }

    private static FlowLayoutPanel NewRow() => new()
    {
        AutoSize = true,
        Dock = DockStyle.Fill,
        WrapContents = false,
        FlowDirection = FlowDirection.LeftToRight,
    };

    private static Label NewLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Margin = new Padding(3, 8, 6, 3),
    };

    private Control BuildConnectionRow()
    {
        var row = NewRow();
        row.Controls.Add(NewLabel("Serial port:"));
        row.Controls.Add(_portCombo);
        row.Controls.Add(_refreshPortsButton);
        row.Controls.Add(_connectButton);
        row.Controls.Add(_replayButton);
        row.Controls.Add(_connectionLabel);
        return row;
    }

    private Control BuildProjectRow()
    {
        var row = NewRow();
        row.Controls.Add(NewLabel("Remote:"));
        row.Controls.Add(_openProjectButton);
        row.Controls.Add(NewLabel("   Device ID:"));
        row.Controls.Add(_deviceIdBox);
        row.Controls.Add(_remoteLabel);
        return row;
    }

    private Control BuildRepeatRow()
    {
        var row = NewRow();
        row.Controls.Add(NewLabel("Send each code"));
        row.Controls.Add(_repeatTimes);
        row.Controls.Add(NewLabel("time(s), waiting"));
        row.Controls.Add(_repeatWait);
        row.Controls.Add(NewLabel("ms between sends   (1 = once; applies to every button of this remote)"));
        return row;
    }

    private Control BuildModeRow()
    {
        var row = NewRow();
        row.Controls.Add(NewLabel("Mode:"));
        row.Controls.Add(_discoveryRadio);
        row.Controls.Add(_captureRadio);
        row.Controls.Add(NewLabel("   Protocol:"));
        row.Controls.Add(_protocolCombo);
        row.Controls.Add(_useProtocolButton);
        return row;
    }

    private Control BuildLastPressGroup()
    {
        var group = new GroupBox { Text = "Last press", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8) };
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 4 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (var i = 0; i < 4; i++)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        table.Controls.Add(_frameBox, 0, 0);
        table.SetColumnSpan(_frameBox, 2);
        table.Controls.Add(_countLabel, 0, 1);
        table.Controls.Add(_cancelButton, 1, 1);
        table.Controls.Add(_stateLabel, 0, 2);
        table.SetColumnSpan(_stateLabel, 2);
        table.Controls.Add(_discoveryLabel, 0, 3);
        table.SetColumnSpan(_discoveryLabel, 2);

        group.Controls.Add(table);
        return group;
    }

    private Control BuildButtonsGroup()
    {
        var group = new GroupBox { Text = "Buttons (sorted by name; edit names, flags and notes in the table)", Dock = DockStyle.Fill };
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _grid.Dock = DockStyle.Fill;
        table.Controls.Add(_grid, 0, 0);

        var row = NewRow();
        row.Controls.Add(_addManualButton);
        row.Controls.Add(_disableSelectedButton);
        row.Controls.Add(_enableSelectedButton);
        row.Controls.Add(_deleteButton);
        row.Controls.Add(_copyYamlButton);
        table.Controls.Add(row, 0, 1);

        group.Controls.Add(table);
        return group;
    }

    private Control BuildLogGroup()
    {
        var group = new GroupBox { Text = "Log", Dock = DockStyle.Fill };
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        table.Controls.Add(_log, 0, 0);
        table.Controls.Add(_showRawCheck, 0, 1);

        group.Controls.Add(table);
        return group;
    }

    private MenuStrip BuildMenu()
    {
        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add(new ToolStripMenuItem("&Open or new project…", null, (_, _) => ChooseProject(), Keys.Control | Keys.O));
        file.DropDownItems.Add(new ToolStripMenuItem("&Copy YAML to clipboard", null, (_, _) => CopyYaml(), Keys.Control | Keys.Shift | Keys.C));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (_, _) => Close()));

        var tools = new ToolStripMenuItem("&Tools");
        tools.DropDownItems.Add(new ToolStripMenuItem("&Settings…", null, (_, _) => ShowSettings()));

        var menu = new MenuStrip();
        menu.Items.Add(file);
        menu.Items.Add(tools);
        return menu;
    }

    private void WireEvents()
    {
        _refreshPortsButton.Click += (_, _) => RefreshPorts();
        _connectButton.Click += (_, _) => ToggleConnection();
        _replayButton.Click += (_, _) => ReplayFile();
        _openProjectButton.Click += (_, _) => ChooseProject();
        _deviceIdBox.Leave += (_, _) => ApplyDeviceId();
        _deviceIdBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                ApplyDeviceId();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };

        _discoveryRadio.CheckedChanged += (_, _) =>
        {
            if (!_updatingUi && _discoveryRadio.Checked)
            {
                _session?.SetMode(SessionMode.Discovery);
            }
        };

        _captureRadio.CheckedChanged += (_, _) =>
        {
            if (!_updatingUi && _captureRadio.Checked)
            {
                _session?.SetMode(SessionMode.Capture);
            }
        };

        _useProtocolButton.Click += (_, _) => ApplyProtocol(_protocolCombo.Text);
        _protocolCombo.SelectionChangeCommitted += (_, _) => ApplyProtocol(_protocolCombo.SelectedItem?.ToString());
        _protocolCombo.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                ApplyProtocol(_protocolCombo.Text);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };

        _cancelButton.Click += (_, _) => _session?.Cancel();
        _addManualButton.Click += (_, _) => AddManual();
        _disableSelectedButton.Click += (_, _) => SetSelectedDisabled(true);
        _enableSelectedButton.Click += (_, _) => SetSelectedDisabled(false);
        _deleteButton.Click += (_, _) => DeleteSelected();
        _copyYamlButton.Click += (_, _) => CopyYaml();

        _repeatTimes.ValueChanged += (_, _) => ApplyRepeat();
        _repeatWait.ValueChanged += (_, _) => ApplyRepeat();

        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell or DataGridViewComboBoxCell)
            {
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _grid.CellValueChanged += OnGridCellValueChanged;
        _grid.DataError += (_, e) => e.ThrowException = false;
        _grid.PasteTextRequested += PasteNotesIntoSelected;
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete && !_grid.IsCurrentCellInEditMode)
            {
                DeleteSelected();
                e.Handled = true;
            }
        };

        _showRawCheck.CheckedChanged += (_, _) => _showRaw = _showRawCheck.Checked;

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                _session?.Cancel();
            }
        };

        _timer.Tick += (_, _) => _session?.Tick();
        Load += (_, _) => OnFormLoad();
        FormClosing += (_, _) => HandleClosing();
    }

    // ---- Startup and shutdown ----------------------------------------------------------------------

    private void OnFormLoad()
    {
        RefreshPorts();

        var path = string.IsNullOrWhiteSpace(_settings.LastProjectPath) ? DefaultProjectPath() : _settings.LastProjectPath;
        if (!OpenProject(path))
        {
            OpenProject(UniqueProjectPath(DefaultProjectPath()));
        }

        _timer.Start();
    }

    private void HandleClosing()
    {
        _timer.Stop();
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

    private static string DefaultProjectPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "IrCapture", "remote.json");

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

    // ---- Projects ----------------------------------------------------------------------------------

    private void ChooseProject()
    {
        // An Open dialog (button says "Open") that also accepts a new name: OpenProject starts an empty remote for it.
        using var dialog = new OpenFileDialog
        {
            Title = "Open or create a remote project",
            Filter = "Remote project (*.json)|*.json",
            CheckFileExists = false,
            AddExtension = true,
            DefaultExt = "json",
            FileName = Path.GetFileName(_jsonPath),
            InitialDirectory = Path.GetDirectoryName(_jsonPath) ?? string.Empty,
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            OpenProject(dialog.FileName);
        }
    }

    private bool OpenProject(string path)
    {
        var full = Path.GetFullPath(path);
        RemoteProject project;
        try
        {
            project = File.Exists(full)
                ? ProjectStore.Load(full)
                : new RemoteProject { Name = Path.GetFileNameWithoutExtension(full) };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            MessageBox.Show(this, $"Could not open {full}:{Environment.NewLine}{ex.Message}", "IrCapture", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
        var session = new CaptureSession(project, _settings.ToSessionOptions(), writer: writer);
        session.PressDetected += OnPressDetected;
        session.CountChanged += OnCountChanged;
        session.NameRequested += OnNameRequested;
        session.DiscoveryChanged += OnDiscoveryChanged;
        session.ButtonsChanged += OnButtonsChanged;
        session.StateChanged += OnStateChanged;
        session.Notice += OnNotice;
        _session = session;

        _settings.LastProjectPath = _jsonPath;
        _frameBox.Text = "—";
        _discoveryLabel.Text = string.Empty;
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

    private void RefreshPorts()
    {
        var current = _portCombo.Text;
        _portCombo.Items.Clear();
        _portCombo.Items.AddRange(SerialInputSource.GetPortNames().Cast<object>().ToArray());

        var wanted = string.IsNullOrWhiteSpace(current) ? _settings.LastPortName : current;
        if (!string.IsNullOrWhiteSpace(wanted))
        {
            _portCombo.Text = wanted;
        }
        else if (_portCombo.Items.Count > 0)
        {
            _portCombo.SelectedIndex = 0;
        }
    }

    private void ToggleConnection()
    {
        if (_source is not null)
        {
            Disconnect();
            return;
        }

        var port = _portCombo.Text.Trim();
        if (port.Length == 0)
        {
            MessageBox.Show(this, "Choose a serial port first, or use \"Replay file…\" to try the program without hardware.", "IrCapture", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _settings.LastPortName = port;
        AttachSource(new SerialInputSource(port, _settings.BaudRate), $"Connected to {port}");
    }

    private void ReplayFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose a replay file",
            Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            AttachSource(ReplayInputSource.FromFile(dialog.FileName), $"Replaying {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Could not read the file:{Environment.NewLine}{ex.Message}", "IrCapture", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void AttachSource(IInputSource source, string description)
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
            MessageBox.Show(this, $"Could not start the input:{Environment.NewLine}{ex.Message}", "IrCapture", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _source = source;
        _connectButton.Text = "Disconnect";
        _connectionLabel.Text = description;
        AppendLog(description);
    }

    private void Disconnect()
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

        _connectButton.Text = "Connect";
        _connectionLabel.Text = "Not connected";
    }

    // These two run on the input thread.
    private void OnSourceLine(string line)
    {
        _session?.ProcessLine(line);
        if (_showRaw)
        {
            UiPost(() => AppendLog("> " + LogLineParser.StripEscapes(line)));
        }
    }

    private void OnSourceError(string message) => UiPost(() =>
    {
        AppendLog($"Input error: {message}");
        Disconnect();
    });

    // ---- Session events (any thread) ---------------------------------------------------------------

    private void OnPressDetected(PressDetectedArgs args) => UiPost(() =>
    {
        if (args.Mode == SessionMode.Discovery)
        {
            _frameBox.Text = string.Join(Environment.NewLine, args.Press.Frames.Select(FormatFrame));
        }
    });

    private void OnCountChanged(CountChangedArgs args) => UiPost(() =>
    {
        _frameBox.Text = FormatFrame(args.Frame);
        _countLabel.Text = $"{args.Count} / {args.Required}";
    });

    private void OnNameRequested(NameRequestedArgs args) => UiPost(() => PromptForName(args));

    private void OnDiscoveryChanged(DiscoveryChangedArgs args) => UiPost(() => ShowDiscovery(args));

    private void OnButtonsChanged() => UiPost(RefreshButtons);

    private void OnStateChanged() => UiPost(RefreshState);

    private void OnNotice(NoticeArgs args) => UiPost(() =>
    {
        var prefix = args.Level switch
        {
            NoticeLevel.Warning => "Warning: ",
            NoticeLevel.Error => "Error: ",
            _ => string.Empty,
        };

        AppendLog(prefix + args.Message);
    });

    private void UiPost(Action action)
    {
        if (IsDisposed || Disposing || !IsHandleCreated)
        {
            return;
        }

        try
        {
            BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // The window is closing; nothing left to update.
        }
    }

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
            if (session.Mode == SessionMode.Discovery)
            {
                _discoveryRadio.Checked = true;
            }
            else
            {
                _captureRadio.Checked = true;
            }

            if (!_protocolCombo.Focused)
            {
                _protocolCombo.Text = session.Protocol ?? string.Empty;
            }

            _countLabel.Text = session.State == CaptureState.Waiting ? "—" : $"{session.Count} / {session.RequiredPresses}";
            _cancelButton.Enabled = session.State != CaptureState.Waiting;
            _remoteLabel.Text = $"{session.RemoteName}   ({_jsonPath})";
            if (!_deviceIdBox.Focused)
            {
                _deviceIdBox.Text = session.DeviceId ?? string.Empty;
            }

            if (!_repeatTimes.ContainsFocus)
            {
                _repeatTimes.Value = Math.Clamp(session.RepeatTimes, (int)_repeatTimes.Minimum, (int)_repeatTimes.Maximum);
            }

            if (!_repeatWait.ContainsFocus)
            {
                _repeatWait.Value = Math.Clamp(session.RepeatWaitMs, (int)_repeatWait.Minimum, (int)_repeatWait.Maximum);
            }

            _stateLabel.Text = session.Mode == SessionMode.Discovery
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

        var selected = new HashSet<string>(SelectedNames(), StringComparer.OrdinalIgnoreCase);
        var firstRow = _grid.FirstDisplayedScrollingRowIndex;

        _updatingGrid = true;
        _grid.SuspendLayout();
        try
        {
            _grid.Rows.Clear();
            foreach (var button in session.GetButtons())
            {
                var code = CodeDescriber.Describe(button);
                var index = _grid.Rows.Add(
                    button.Name,
                    button.DisabledByDefault,
                    CategoryDisplay(button.Category),
                    button.Protocol,
                    code.Text,
                    button.Notes ?? string.Empty,
                    button.Manual ? "Manual" : "Captured");
                _grid.Rows[index].Tag = button.Name;
                _grid.Rows[index].Cells["Code"].ToolTipText = code.Tooltip;
                if (selected.Contains(button.Name))
                {
                    _grid.Rows[index].Selected = true;
                }
            }

            if (selected.Count == 0)
            {
                _grid.ClearSelection();
            }

            if (firstRow >= 0 && firstRow < _grid.RowCount)
            {
                try
                {
                    _grid.FirstDisplayedScrollingRowIndex = firstRow;
                }
                catch (InvalidOperationException)
                {
                    // The row is not scrollable into view; keep the default position.
                }
            }
        }
        finally
        {
            _grid.ResumeLayout();
            _updatingGrid = false;
        }
    }

    private void ConfigureGrid()
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Name", Width = 210 });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Disabled",
            HeaderText = "Disabled by default",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.ColumnHeader,   // wide enough for the title at any DPI
        });

        var category = new DataGridViewComboBoxColumn { Name = "Category", HeaderText = "Category", Width = 100, FlatStyle = FlatStyle.Flat };
        category.Items.AddRange("", "Config", "Diagnostic");
        _grid.Columns.Add(category);

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Protocol", HeaderText = "Protocol", Width = 70, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Code",
            HeaderText = "Code",
            Width = 250,
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells,       // decoded text varies in length
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Notes",
            HeaderText = "Notes",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 120,
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Source", HeaderText = "Source", Width = 70, ReadOnly = true });
    }

    private static string CategoryDisplay(string? category) => category switch
    {
        EntityCategories.Config => "Config",
        EntityCategories.Diagnostic => "Diagnostic",
        _ => string.Empty,
    };

    private List<string> SelectedNames() =>
        _grid.SelectedRows
            .Cast<DataGridViewRow>()
            .OrderBy(r => r.Index)
            .Select(r => r.Tag as string)
            .Where(n => n is not null)
            .Select(n => n!)
            .ToList();

    private void OnGridCellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        var session = _session;
        if (_updatingGrid || session is null || e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        var row = _grid.Rows[e.RowIndex];
        if (row.Tag is not string name)
        {
            return;
        }

        var value = row.Cells[e.ColumnIndex].Value;
        switch (_grid.Columns[e.ColumnIndex].Name)
        {
            case "Disabled":
                session.SetDisabledByDefault(new[] { name }, value is true);
                break;

            case "Category":
                session.SetCategory(new[] { name }, EntityCategories.Normalize(value as string));
                break;

            case "Notes":
                session.SetNotes(name, value as string);
                break;

            case "Name":
                if (!session.Rename(name, value as string))
                {
                    UiPost(RefreshButtons);   // put the old name back
                }

                break;
        }
    }

    /// <summary>Ctrl+V on the table: the clipboard text becomes the Notes of every selected row (or the current row).</summary>
    private void PasteNotesIntoSelected(string text)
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
        if (names.Count == 0 && _grid.CurrentRow?.Tag is string current)
        {
            names.Add(current);
        }

        foreach (var name in names)
        {
            session.SetNotes(name, notes);
        }

        if (names.Count > 0)
        {
            AppendLog(names.Count == 1 ? $"Notes set on \"{names[0]}\"." : $"Notes set on {names.Count} buttons.");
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

    private void ApplyRepeat()
    {
        if (_updatingUi)
        {
            return;
        }

        _session?.SetRepeat((int)_repeatTimes.Value, (int)_repeatWait.Value);
    }

    private void AddManual()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        using var dialog = new AddButtonDialog(session.GetButtons(), session.CheckManual);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Frame is null)
        {
            return;
        }

        if (!session.AddManual(dialog.ButtonName, dialog.Frame, dialog.Notes, dialog.DisabledByDefault, dialog.Category, out var message))
        {
            MessageBox.Show(this, message ?? "The button could not be added.", "IrCapture", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    /// <summary>"NEC 3/3 (3 different codes), JVC 3/3 (same code every time)", in suggestion order.</summary>
    private static string DescribeTally(DiscoveryChangedArgs args)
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

    private void ShowDiscovery(DiscoveryChangedArgs args)
    {
        if (args.PressesSeen == 0)
        {
            _discoveryLabel.Text = string.Empty;
            return;
        }

        var tally = DescribeTally(args);

        var common = args.CommonProtocols.Count > 0
            ? $"Decoded on every press: {string.Join(", ", args.CommonProtocols)}. Choose one and click \"Use protocol\"."
            : "No single protocol has decoded on every press yet.";

        _discoveryLabel.Text = $"{args.PressesSeen} press(es) seen. {tally}{Environment.NewLine}{common}";

        var typed = _protocolCombo.Text;
        _protocolCombo.Items.Clear();
        _protocolCombo.Items.AddRange(args.CommonProtocols.Cast<object>().ToArray());
        _protocolCombo.Text = typed;
    }

    private void AppendLog(string text)
    {
        if (_log.TextLength > 120_000)
        {
            _log.Text = _log.Text[^40_000..];
        }

        _log.AppendText(text + Environment.NewLine);
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }

    /// <summary>The decoded numbers first, then ESPHome's raw values in brackets.</summary>
    private static string DescribeForPrompt(DecodedFrame frame)
    {
        var description = CodeDescriber.Describe(frame);
        if (IsPronto(frame, description))
        {
            return description.Text;   // the full timing is far too long for a prompt
        }

        return description.IsDecoded
            ? description.Text + Environment.NewLine + "(" + frame.Protocol + "   " + description.Raw + ")"
            : frame.Protocol + "   " + description.Raw;
    }

    private static bool IsPronto(DecodedFrame frame, CodeDescription description) =>
        description.IsDecoded && frame.Protocol.Equals("Pronto", StringComparison.OrdinalIgnoreCase);

    private static string FormatFrame(DecodedFrame frame)
    {
        var description = CodeDescriber.Describe(frame);
        return IsPronto(frame, description)
            ? description.Text
            : frame.Protocol + "   " + string.Join("   ", frame.Parameters.Select(p => p.Key + " " + p.Value));
    }

    // ---- Commands ----------------------------------------------------------------------------------

    private void ApplyDeviceId()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        session.SetDeviceId(_deviceIdBox.Text);
        _deviceIdBox.Text = session.DeviceId ?? string.Empty;
    }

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

    private void PromptForName(NameRequestedArgs args)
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
                using var dialog = new NamePromptDialog(DescribeForPrompt(args.Frame), args.SuggestedName, session.RequiredPresses, initialDisabled);
                if (dialog.ShowDialog(this) != DialogResult.OK)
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

    private void DeleteSelected()
    {
        var names = SelectedNames();
        if (names.Count == 0)
        {
            return;
        }

        var text = names.Count == 1 ? $"Delete \"{names[0]}\"?" : $"Delete {names.Count} buttons?";
        var answer = MessageBox.Show(this, text, "IrCapture", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer == DialogResult.Yes)
        {
            _session?.DeleteMany(names);
        }
    }

    private void CopyYaml()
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

        var project = new RemoteProject { Name = session.RemoteName, DeviceId = session.DeviceId, Buttons = buttons.ToList() };
        try
        {
            Clipboard.SetText(YamlExporter.Export(project, _settings.ToYamlOptions()));
            AppendLog("YAML copied to the clipboard.");
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            AppendLog($"Could not copy to the clipboard: {ex.Message}");
        }
    }

    private void ShowSettings()
    {
        using var dialog = new SettingsDialog(_settings);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _settings = dialog.Result;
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
